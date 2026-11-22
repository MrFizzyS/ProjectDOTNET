using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Platform.EventBus;

public abstract class RabbitMqConsumerBase(
    IConnection connection, IServiceScopeFactory scopes, ILogger logger, string queue) : BackgroundService
{
    private IChannel? _channel;

    protected virtual ushort Prefetch => 10;
    protected virtual int MaxRetries => 3;
    protected virtual TimeSpan RetryDelay(int attempt) => TimeSpan.FromSeconds(5 * attempt);

    protected abstract Task HandleAsync(string eventType, ReadOnlyMemory<byte> body,
        IServiceProvider services, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await MessagingTopology.DeclareAsync(_channel, stoppingToken);
                await _channel.BasicQosAsync(0, Prefetch, false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(_channel);
                consumer.ReceivedAsync += (_, ea) => OnMessageAsync(ea, stoppingToken);
                await _channel.BasicConsumeAsync(queue, autoAck: false, consumer, stoppingToken);

                logger.LogInformation("Consumer started on queue {Queue}", queue);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cannot start consumer on queue {Queue}, retry in 5s", queue);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try { if (_channel is not null) await _channel.DisposeAsync(); } catch { /* shutdown */ }
    }

    private async Task OnMessageAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        try { await ProcessAsync(ea, stoppingToken); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled consumer failure for message {MessageId} on {Queue}",
                ea.BasicProperties.MessageId, queue);
        }
    }

    private async Task ProcessAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        var props = ea.BasicProperties;
        var eventType = props.Type ?? ea.RoutingKey;
        var correlationId = AmqpHeaders.Read(props.Headers, "x-correlation-id");

        using var activity = TracePropagation.StartConsumerActivity(ea, queue, eventType);
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["EventId"] = props.MessageId,
            ["EventType"] = eventType,
            ["CorrelationId"] = correlationId,
            ["Queue"] = queue
        });

        logger.LogInformation("Received {EventType} {EventId} from {Queue}", eventType, props.MessageId, queue);

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await HandleAsync(eventType, ea.Body, scope.ServiceProvider, CancellationToken.None);

            await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false);
            logger.LogInformation("Acked {EventType} {EventId}", eventType, props.MessageId);
        }
        catch (Exception ex) when (ex is JsonException or PermanentMessageException)
        {
            logger.LogError(ex, "Permanent failure for {EventType} {EventId}, sending to DLQ", eventType, props.MessageId);
            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        }
        catch (Exception ex)
        {
            await RetryOrDeadLetterAsync(ea, ex, stoppingToken);
        }
    }

    private async Task RetryOrDeadLetterAsync(BasicDeliverEventArgs ea, Exception ex, CancellationToken ct)
    {
        var headers = ea.BasicProperties.Headers;
        var attempt = headers is not null && headers.TryGetValue("x-retry-count", out var v) ? Convert.ToInt32(v) : 0;

        if (attempt >= MaxRetries)
        {
            logger.LogError(ex, "Message {MessageId} failed after {Attempts} retries, sending to DLQ",
                ea.BasicProperties.MessageId, attempt);
            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        logger.LogWarning(ex, "Message {MessageId} transient failure, retry {Attempt}/{Max} in {Delay}s",
            ea.BasicProperties.MessageId, attempt + 1, MaxRetries, RetryDelay(attempt + 1).TotalSeconds);
        await Task.Delay(RetryDelay(attempt + 1), ct);

        var newHeaders = headers is null
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?>(headers);
        newHeaders["x-retry-count"] = attempt + 1;

        var props = new BasicProperties(ea.BasicProperties) { Headers = newHeaders };

        await _channel!.BasicPublishAsync(exchange: "", routingKey: queue, mandatory: false, props, ea.Body);
        await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
}
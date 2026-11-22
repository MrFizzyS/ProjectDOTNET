using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Platform.EventBus.Events;
using RabbitMQ.Client;

namespace Platform.EventBus;

public sealed class RabbitMqEventPublisher(IConnection connection, ILogger<RabbitMqEventPublisher> logger)
    : IEventPublisher
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _topologyReady;

    public async Task PublishAsync<T>(T @event, string exchange, string routingKey, CancellationToken ct = default)
        where T : IntegrationEvent
    {
        var eventType = @event.GetType().Name;

        using var activity = TracePropagation.Source.StartActivity($"{exchange} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.operation", "publish");
        activity?.SetTag("messaging.destination.name", exchange);
        activity?.SetTag("messaging.rabbitmq.destination.routing_key", routingKey);
        activity?.SetTag("messaging.message.id", @event.EventId.ToString());
        activity?.SetTag("messaging.event.type", eventType);

        await EnsureTopologyAsync(ct);

        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        var headers = new Dictionary<string, object?> { ["x-schema-version"] = @event.SchemaVersion };
        if (@event.CorrelationId is not null) headers["x-correlation-id"] = @event.CorrelationId;

        var props = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = @event.EventId.ToString(),
            Type = eventType,
            Headers = headers
        };
        TracePropagation.Inject(props);

        var body = JsonSerializer.SerializeToUtf8Bytes(@event, @event.GetType(), JsonDefaults.Options);
        await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, props, body, ct);

        logger.LogInformation(
            "Published {EventType} {EventId} to {Exchange}/{RoutingKey} (CorrelationId {CorrelationId})",
            eventType, @event.EventId, exchange, routingKey, @event.CorrelationId);
    }

    private async Task EnsureTopologyAsync(CancellationToken ct)
    {
        if (_topologyReady) return;
        await _gate.WaitAsync(ct);
        try
        {
            if (_topologyReady) return;
            await using var ch = await connection.CreateChannelAsync(cancellationToken: ct);
            await MessagingTopology.DeclareAsync(ch, ct);
            _topologyReady = true;
        }
        finally { _gate.Release(); }
    }
}
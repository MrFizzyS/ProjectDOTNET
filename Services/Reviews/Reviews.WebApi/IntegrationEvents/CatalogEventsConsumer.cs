using Platform.EventBus;
using Platform.EventBus.Events;
using RabbitMQ.Client;

namespace Reviews.WebApi.IntegrationEvents;

public sealed class CatalogEventsConsumer(
    IConnection connection, IServiceScopeFactory scopes, ILogger<CatalogEventsConsumer> logger)
    : RabbitMqConsumerBase(connection, scopes, logger, MessagingTopology.ReviewsCatalogSyncQueue)
{
    protected override async Task HandleAsync(string eventType, ReadOnlyMemory<byte> body,
        IServiceProvider services, CancellationToken ct)
    {
        switch (eventType)
        {
            case nameof(ProductRenamedEvent) or CatalogRoutingKeys.Renamed:
                await services.GetRequiredService<ProductRenamedHandler>()
                    .HandleAsync(JsonDefaults.Read<ProductRenamedEvent>(body), ct);
                break;
            default:
                throw new PermanentMessageException($"Unknown event type '{eventType}'");
        }
    }
}
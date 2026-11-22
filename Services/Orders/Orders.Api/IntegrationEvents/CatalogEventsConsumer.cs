using Platform.EventBus;
using Platform.EventBus.Events;
using RabbitMQ.Client;

namespace Orders.Api.IntegrationEvents;

public sealed class CatalogEventsConsumer(
    IConnection connection, IServiceScopeFactory scopes, ILogger<CatalogEventsConsumer> logger)
    : RabbitMqConsumerBase(connection, scopes, logger, MessagingTopology.OrdersCatalogSyncQueue)
{
    protected override async Task HandleAsync(string eventType, ReadOnlyMemory<byte> body,
        IServiceProvider services, CancellationToken ct)
    {
        var handler = services.GetRequiredService<ProductSyncHandler>();
        switch (eventType)
        {
            case nameof(ProductCreatedEvent) or CatalogRoutingKeys.Created:
                await handler.HandleAsync(JsonDefaults.Read<ProductCreatedEvent>(body), ct); break;
            case nameof(ProductPriceChangedEvent) or CatalogRoutingKeys.PriceChanged:
                await handler.HandleAsync(JsonDefaults.Read<ProductPriceChangedEvent>(body), ct); break;
            case nameof(ProductRenamedEvent) or CatalogRoutingKeys.Renamed:
                await handler.HandleAsync(JsonDefaults.Read<ProductRenamedEvent>(body), ct); break;
            case nameof(ProductDeletedEvent) or CatalogRoutingKeys.Deleted:
                await handler.HandleAsync(JsonDefaults.Read<ProductDeletedEvent>(body), ct); break;
            default:
                throw new PermanentMessageException($"Unknown event type '{eventType}'");
        }
    }
}
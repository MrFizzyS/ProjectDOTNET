namespace Platform.EventBus.Events;

public record ProductCreatedEvent(Guid ProductId, string Sku, string ProductName, decimal UnitPrice)
    : IntegrationEvent;

public record ProductPriceChangedEvent(Guid ProductId, string Sku, string ProductName, decimal OldPrice, decimal NewPrice)
    : IntegrationEvent;

public record ProductRenamedEvent(Guid ProductId, string Sku, string OldName, string NewName, decimal UnitPrice)
    : IntegrationEvent;

public record ProductDeletedEvent(Guid ProductId) : IntegrationEvent;

public static class CatalogRoutingKeys
{
    public const string Created = "product.created";
    public const string PriceChanged = "product.price_changed";
    public const string Renamed = "product.renamed";
    public const string Deleted = "product.deleted";
}
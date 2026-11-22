using Orders.Dal;
using Platform.EventBus;
using Platform.EventBus.Events;

namespace Orders.Api.IntegrationEvents;

public sealed class ProductSyncHandler(IUnitOfWork uow, ILogger<ProductSyncHandler> logger)
{
    public Task HandleAsync(ProductCreatedEvent e, CancellationToken ct) =>
        ApplyOnceAsync(e, e.ProductId, ct,
            () => uow.ProductSync.UpsertAsync(e.ProductId, e.Sku, e.ProductName, e.UnitPrice, e.OccurredAt, ct));

    public Task HandleAsync(ProductPriceChangedEvent e, CancellationToken ct) =>
        ApplyOnceAsync(e, e.ProductId, ct,
            () => uow.ProductSync.UpsertAsync(e.ProductId, e.Sku, e.ProductName, e.NewPrice, e.OccurredAt, ct));

    public Task HandleAsync(ProductRenamedEvent e, CancellationToken ct) =>
        ApplyOnceAsync(e, e.ProductId, ct,
            () => uow.ProductSync.UpsertAsync(e.ProductId, e.Sku, e.NewName, e.UnitPrice, e.OccurredAt, ct));

    public Task HandleAsync(ProductDeletedEvent e, CancellationToken ct) =>
        ApplyOnceAsync(e, e.ProductId, ct,
            () => uow.ProductSync.MarkDeletedAsync(e.ProductId, e.OccurredAt, ct));

    private async Task ApplyOnceAsync(IntegrationEvent e, Guid productId, CancellationToken ct, Func<Task> apply)
    {
        if (e.EventId == Guid.Empty || productId == Guid.Empty)
            throw new PermanentMessageException($"{e.GetType().Name} has empty EventId or ProductId");

        await uow.BeginAsync(ct: ct);
        try
        {
            if (!await uow.ProcessedEvents.TryAddAsync(e.EventId, e.GetType().Name, ct))
            {
                logger.LogInformation("Duplicate event {EventId} ({EventType}) skipped", e.EventId, e.GetType().Name);
                await uow.RollbackAsync(ct);
                return;
            }

            await apply();
            await uow.CommitAsync(ct);

            logger.LogInformation(
                "Applied {EventType} {EventId} to product snapshot {ProductId} (CorrelationId {CorrelationId})",
                e.GetType().Name, e.EventId, productId, e.CorrelationId);
        }
        catch
        {
            try { await uow.RollbackAsync(CancellationToken.None); } catch { /* ignore */ }
            throw;
        }
    }
}
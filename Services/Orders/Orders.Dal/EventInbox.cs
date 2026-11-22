using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Orders.Dal;

public interface IProcessedEventRepository
{
    Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default);
}

public interface IProductSyncRepository
{
    Task UpsertAsync(Guid productId, string sku, string name, decimal price, DateTime occurredAt, CancellationToken ct = default);
    Task<int> MarkDeletedAsync(Guid productId, DateTime occurredAt, CancellationToken ct = default);
}

public sealed class ProcessedEventRepository(SqlSession session) : IProcessedEventRepository
{
    public async Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default)
    {
        const string sql = """
            INSERT dbo.ProcessedEvents (EventId, EventType)
            SELECT @eventId, @eventType
            WHERE NOT EXISTS (SELECT 1 FROM dbo.ProcessedEvents WITH (UPDLOCK, HOLDLOCK) WHERE EventId = @eventId);
            """;
        try
        {
            var rows = await session.Connection.ExecuteAsync(
                new CommandDefinition(sql, new { eventId, eventType }, session.Transaction, cancellationToken: ct));
            return rows == 1;
        }
        catch (SqlException e) when (e.Number is 2627 or 2601) { return false; }   // гонка двох споживачів
    }
}

public sealed class ProductSyncRepository(SqlSession session) : IProductSyncRepository
{
    public async Task UpsertAsync(Guid productId, string sku, string name, decimal price, DateTime occurredAt, CancellationToken ct = default)
    {
        const string sql = """
            MERGE dbo.ProductSnapshot WITH (HOLDLOCK) AS t
            USING (SELECT @productId AS ProductId) AS s ON t.ProductId = s.ProductId
            WHEN MATCHED AND (t.SourceUpdatedAt IS NULL OR t.SourceUpdatedAt <= CAST(@occurredAt AS datetime2(3))) THEN
                UPDATE SET ProductName = @name, Sku = @sku, CurrentPrice = @price, IsDeleted = 0,
                           SourceUpdatedAt = CAST(@occurredAt AS datetime2(3)),
                           UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'catalog-events'
            WHEN NOT MATCHED THEN
                INSERT (ProductId, ProductName, Sku, CurrentPrice, SourceUpdatedAt, CreatedBy, UpdatedBy)
                VALUES (@productId, @name, @sku, @price, CAST(@occurredAt AS datetime2(3)), N'catalog-events', N'catalog-events');
            """;
        var p = new DynamicParameters();
        p.Add("productId", productId);
        p.Add("name", name, DbType.String, size: 200);
        p.Add("sku", sku, DbType.String, size: 40);
        p.Add("price", price);
        p.Add("occurredAt", occurredAt, DbType.DateTime2);
        await session.Connection.ExecuteAsync(new CommandDefinition(sql, p, session.Transaction, cancellationToken: ct));
    }

    public async Task<int> MarkDeletedAsync(Guid productId, DateTime occurredAt, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.ProductSnapshot
            SET IsDeleted = 1, SourceUpdatedAt = CAST(@occurredAt AS datetime2(3)),
                UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'catalog-events'
            WHERE ProductId = @productId AND IsDeleted = 0
              AND (SourceUpdatedAt IS NULL OR SourceUpdatedAt <= CAST(@occurredAt AS datetime2(3)));
            """;
        var p = new DynamicParameters();
        p.Add("productId", productId);
        p.Add("occurredAt", occurredAt, DbType.DateTime2);
        return await session.Connection.ExecuteAsync(new CommandDefinition(sql, p, session.Transaction, cancellationToken: ct));
    }
}
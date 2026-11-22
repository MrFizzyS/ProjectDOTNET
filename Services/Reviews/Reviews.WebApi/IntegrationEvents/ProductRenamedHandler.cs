using MongoDB.Bson;
using MongoDB.Driver;
using Platform.EventBus;
using Platform.EventBus.Events;
using Reviews.Domain.Entities;
using Reviews.Infrastructure.Persistence;

namespace Reviews.WebApi.IntegrationEvents;

public sealed class ProductRenamedHandler(MongoDbContext db, ILogger<ProductRenamedHandler> logger)
{
    private readonly IMongoCollection<BsonDocument> _processed =
        db.Database.GetCollection<BsonDocument>("processedEvents");
    private readonly IMongoCollection<BsonDocument> _state =
        db.Database.GetCollection<BsonDocument>("productSyncState");

    public async Task HandleAsync(ProductRenamedEvent e, CancellationToken ct)
    {
        if (e.EventId == Guid.Empty || e.ProductId == Guid.Empty || string.IsNullOrWhiteSpace(e.NewName))
            throw new PermanentMessageException("Invalid ProductRenamedEvent");

        var eventId = e.EventId.ToString();
        var productId = e.ProductId.ToString();  
        var occurredAt = DateTime.SpecifyKind(e.OccurredAt, DateTimeKind.Utc);

        if (await _processed.Find(Builders<BsonDocument>.Filter.Eq("_id", eventId)).AnyAsync(ct))
        {
            logger.LogInformation("Duplicate event {EventId} skipped", eventId);
            return;
        }

        try
        {
            var gate = Builders<BsonDocument>.Filter.Eq("_id", productId)
                     & Builders<BsonDocument>.Filter.Lte("occurredAt", occurredAt);
            await _state.UpdateOneAsync(gate,
                Builders<BsonDocument>.Update.Set("occurredAt", occurredAt).Set("eventId", eventId),
                new UpdateOptions { IsUpsert = true }, ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            logger.LogInformation("Stale event {EventId} for product {ProductId} skipped (newer already applied)",
                eventId, productId);
            await MarkProcessedAsync(eventId, ct);
            return;
        }

        var result = await db.Reviews.UpdateManyAsync(
            Builders<Review>.Filter.Eq(r => r.ProductId, productId),
            Builders<Review>.Update.Set(r => r.ProductName, e.NewName),
            cancellationToken: ct);

        await MarkProcessedAsync(eventId, ct);

        logger.LogInformation(
            "Renamed product {ProductId} to '{NewName}' in {Modified} reviews (EventId {EventId}, CorrelationId {CorrelationId})",
            productId, e.NewName, result.ModifiedCount, eventId, e.CorrelationId);
    }

    private async Task MarkProcessedAsync(string eventId, CancellationToken ct)
    {
        try
        {
            await _processed.InsertOneAsync(
                new BsonDocument { { "_id", eventId }, { "eventType", nameof(ProductRenamedEvent) }, { "processedAt", DateTime.UtcNow } },
                cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
    }
}
using Platform.EventBus.Events;
using RabbitMQ.Client;

namespace Platform.EventBus;

public sealed record ConsumerQueue(string Name, string[] RoutingKeys);

public static class MessagingTopology
{
    public const string CatalogExchange = "catalog-events";
    public const string CatalogDlx = "catalog-events.dlx";
    public const string OrdersCatalogSyncQueue = "orders.catalog-sync";
    public const string ReviewsCatalogSyncQueue = "reviews.catalog-sync";

    public static readonly IReadOnlyList<ConsumerQueue> CatalogConsumers =
    [
        new(OrdersCatalogSyncQueue, ["product.*"]),
        new(ReviewsCatalogSyncQueue, [CatalogRoutingKeys.Renamed])
    ];

    public static async Task DeclareAsync(IChannel ch, CancellationToken ct)
    {
        await ch.ExchangeDeclareAsync(CatalogExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(CatalogDlx, ExchangeType.Direct, durable: true, cancellationToken: ct);

        foreach (var q in CatalogConsumers)
        {
            var dlq = q.Name + ".dlq";

            await ch.QueueDeclareAsync(q.Name, durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-dead-letter-exchange"] = CatalogDlx,
                    ["x-dead-letter-routing-key"] = q.Name
                },
                cancellationToken: ct);

            foreach (var key in q.RoutingKeys)
                await ch.QueueBindAsync(q.Name, CatalogExchange, routingKey: key, cancellationToken: ct);

            await ch.QueueDeclareAsync(dlq, durable: true, exclusive: false, autoDelete: false,
                cancellationToken: ct);
            await ch.QueueBindAsync(dlq, CatalogDlx, routingKey: q.Name, cancellationToken: ct);
        }
    }
}
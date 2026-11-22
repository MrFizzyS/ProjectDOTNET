using Microsoft.Extensions.DependencyInjection;

namespace Platform.EventBus;

public static class EventBusExtensions
{
    public static IServiceCollection AddEventBusPublisher(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<ICorrelationIdProvider, HttpCorrelationIdProvider>();
        services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        return services;
    }
}
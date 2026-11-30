using FieldEvents.Application.Auth;
using FieldEvents.Application.Events;
using FieldEvents.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace FieldEvents.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IEventIngestionService, EventIngestionService>();
        services.AddScoped<IEventQueryService, EventQueryService>();
        services.AddScoped<IEventCommandService, EventCommandService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}

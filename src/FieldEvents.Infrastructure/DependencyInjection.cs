using FieldEvents.Application.Abstractions;
using FieldEvents.Infrastructure.Persistence;
using FieldEvents.Infrastructure.Presence;
using FieldEvents.Infrastructure.Push;
using FieldEvents.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FieldEvents.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("FieldEvents")
                               ?? throw new InvalidOperationException("Connection string 'FieldEvents' is not configured.");

        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));

        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IPresenceTracker, InMemoryPresenceTracker>();

        services.Configure<PushOptions>(configuration.GetSection(PushOptions.SectionName));
        services.AddSingleton<VapidKeyProvider>();
        services.AddScoped<IPushNotifier, WebPushNotifier>();

        return services;
    }
}

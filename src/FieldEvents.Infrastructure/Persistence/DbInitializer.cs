using FieldEvents.Application.Abstractions;
using FieldEvents.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FieldEvents.Infrastructure.Persistence;

public static class DbInitializer
{
    /// <summary>
    /// Creates the schema and seeds demo users.
    /// EnsureCreated keeps the assignment runnable with zero setup steps. In production this would be
    /// replaced by EF migrations applied in the deployment pipeline (dotnet ef migrations add / database update).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var config = sp.GetRequiredService<IConfiguration>();

        await db.Database.EnsureCreatedAsync();

        if (!config.GetValue("Seed:Enabled", false) || await db.Users.AnyAsync())
            return;

        var hasher = sp.GetRequiredService<IPasswordHasher>();
        var password = config["Seed:DefaultPassword"] ?? throw new InvalidOperationException("Seed:DefaultPassword is not configured.");
        var hash = hasher.Hash(password);

        db.Users.AddRange(
            User.Create("dispatcher", "Dana (Dispatcher)", hash, UserRole.Dispatcher),
            User.Create("tech1", "Tom (Technician)", hash, UserRole.Technician),
            User.Create("tech2", "Rina (Technician)", hash, UserRole.Technician));
        await db.SaveChangesAsync();

        logger.LogInformation("Seeded demo users: dispatcher, tech1, tech2");
    }
}

using FieldEvents.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldEvents.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<FieldEvent> Events => Set<FieldEvent>();
    public DbSet<EventStatusHistory> StatusHistory => Set<EventStatusHistory>();
    public DbSet<EventAssignment> Assignments => Set<EventAssignment>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPushSubscription> PushSubscriptions => Set<UserPushSubscription>();
    public DbSet<EventComment> Comments => Set<EventComment>();
    public DbSet<ClaimRequest> ClaimRequests => Set<ClaimRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}

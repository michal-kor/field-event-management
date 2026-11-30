using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FieldEvents.Infrastructure.Persistence;

internal sealed class EventRepository(AppDbContext db) : IEventRepository
{
    public Task<FieldEvent?> GetAsync(Guid id, bool includeHistory, CancellationToken ct)
    {
        IQueryable<FieldEvent> query = db.Events;
        if (includeHistory)
            query = query.Include(e => e.StatusHistory).Include(e => e.Assignments).AsSplitQuery();
        return query.FirstOrDefaultAsync(e => e.Id == id, ct);
    }

    public async Task<bool> TryAddAsync(FieldEvent fieldEvent, CancellationToken ct)
    {
        db.Events.Add(fieldEvent);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueKeyViolation(ex))
        {
            // Duplicate primary key (same EventId retried by the Agent) or duplicate (SourceId, ExternalId).
            // Relying on the DB constraint - not on a "check then insert" - is what makes this safe under concurrency.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<IReadOnlyList<FieldEvent>> ListActiveAsync(CancellationToken ct) =>
        await db.Events.AsNoTracking()
            .Where(e => e.Status != EventStatus.Completed && e.Status != EventStatus.Cancelled)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FieldEvent>> ListActiveByTechnicianAsync(Guid technicianId, CancellationToken ct) =>
        await db.Events.AsNoTracking()
            .Where(e => e.AssignedTechnicianId == technicianId
                        && e.Status != EventStatus.Completed && e.Status != EventStatus.Cancelled)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException("The event was modified by another user. Reload and try again.");
        }
    }

    // 2627 = PRIMARY KEY / UNIQUE constraint violation, 2601 = unique index violation
    private static bool IsUniqueKeyViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2627 or 2601 };
}

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByUserNameAsync(string userName, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.UserName == userName, ct);

    public async Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Role == role && u.IsActive).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return new Dictionary<Guid, string>();
        return await db.Users.AsNoTracking()
            .Where(u => idList.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
    }
}

internal sealed class PushSubscriptionRepository(AppDbContext db, TimeProvider clock) : IPushSubscriptionRepository
{
    public async Task UpsertAsync(Guid userId, string endpoint, string p256dh, string auth, CancellationToken ct)
    {
        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);
        if (existing is null)
            db.PushSubscriptions.Add(new UserPushSubscription(userId, endpoint, p256dh, auth, clock.GetUtcNow()));
        else
            existing.Rebind(userId, p256dh, auth);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveByEndpointAsync(string endpoint, CancellationToken ct) =>
        await db.PushSubscriptions.Where(s => s.Endpoint == endpoint).ExecuteDeleteAsync(ct);

    public async Task RemoveAsync(Guid subscriptionId, CancellationToken ct) =>
        await db.PushSubscriptions.Where(s => s.Id == subscriptionId).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<UserPushSubscription>> ListForUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.PushSubscriptions.AsNoTracking().Where(s => userIds.Contains(s.UserId)).ToListAsync(ct);
}

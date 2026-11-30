using FieldEvents.Domain;

namespace FieldEvents.Application.Abstractions;

public interface IEventRepository
{
    Task<FieldEvent?> GetAsync(Guid id, bool includeHistory, CancellationToken ct);

    /// <summary>
    /// Inserts and saves the event immediately.
    /// Returns false if an event with the same id (or same source + external id) already exists.
    /// This is what makes ingestion idempotent, including under concurrent retries (enforced by DB unique keys).
    /// </summary>
    Task<bool> TryAddAsync(FieldEvent fieldEvent, CancellationToken ct);

    Task<IReadOnlyList<FieldEvent>> ListActiveAsync(CancellationToken ct);
    Task<IReadOnlyList<FieldEvent>> ListActiveByTechnicianAsync(Guid technicianId, CancellationToken ct);

    /// <summary>Persists changes to tracked entities. Throws ConcurrencyConflictException on a concurrent update.</summary>
    Task SaveChangesAsync(CancellationToken ct);
}

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<User?> GetByUserNameAsync(string userName, CancellationToken ct);
    Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IEnumerable<Guid> ids, CancellationToken ct);
}

public interface IPushSubscriptionRepository
{
    Task UpsertAsync(Guid userId, string endpoint, string p256dh, string auth, CancellationToken ct);
    Task RemoveByEndpointAsync(string endpoint, CancellationToken ct);
    Task RemoveAsync(Guid subscriptionId, CancellationToken ct);
    Task<IReadOnlyList<UserPushSubscription>> ListForUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}

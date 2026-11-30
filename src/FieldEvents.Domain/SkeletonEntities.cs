namespace FieldEvents.Domain;

/// <summary>
/// Browser Web Push subscription of a user (one per browser/device).
/// Used to notify users whose browser is closed.
/// </summary>
public class UserPushSubscription
{
    private UserPushSubscription() { } // EF Core

    public UserPushSubscription(Guid userId, string endpoint, string p256dh, string auth, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Endpoint { get; private set; } = default!;
    public string P256dh { get; private set; } = default!;
    public string Auth { get; private set; } = default!;
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The same browser can be used by a different user after logout/login.</summary>
    public void Rebind(Guid userId, string p256dh, string auth)
    {
        UserId = userId;
        P256dh = p256dh;
        Auth = auth;
    }
}

// ---------------------------------------------------------------------------
// SKELETON: entities below are part of the model (and the DB schema) but their
// business flows are not implemented in this assignment. See docs/ARCHITECTURE.md.
// ---------------------------------------------------------------------------

/// <summary>Note / update sent by a technician to the dispatcher about an active event.</summary>
public class EventComment
{
    private EventComment() { } // EF Core

    public EventComment(Guid eventId, Guid authorUserId, string text, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        AuthorUserId = authorUserId;
        Text = text;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public string Text { get; private set; } = default!;
    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>A technician's request to take an unassigned event. Approved by a dispatcher, then AssignTo is called.</summary>
public class ClaimRequest
{
    private ClaimRequest() { } // EF Core

    public ClaimRequest(Guid eventId, Guid technicianId, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        TechnicianId = technicianId;
        Status = ClaimRequestStatus.Pending;
        RequestedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid TechnicianId { get; private set; }
    public ClaimRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Guid? DecidedByUserId { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
}

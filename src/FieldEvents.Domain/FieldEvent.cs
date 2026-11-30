namespace FieldEvents.Domain;

/// <summary>
/// Aggregate root for a field event. All state changes go through methods on this class,
/// which validate them against <see cref="EventStateMachine"/> and record history.
/// Properties have private setters so the state cannot be changed from outside.
/// </summary>
public class FieldEvent
{
    public const int TitleMaxLength = 200;

    private readonly List<EventStatusHistory> _statusHistory = [];
    private readonly List<EventAssignment> _assignments = [];

    private FieldEvent() { } // EF Core

    public Guid Id { get; private set; }
    public string SourceId { get; private set; } = default!;
    public string? ExternalId { get; private set; }
    public string Title { get; private set; } = default!;
    public string? Description { get; private set; }
    public string? LocationText { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public EventPriority Priority { get; private set; }
    public EventStatus Status { get; private set; }
    public Guid? AssignedTechnicianId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<EventStatusHistory> StatusHistory => _statusHistory;
    public IReadOnlyCollection<EventAssignment> Assignments => _assignments;

    public bool IsTerminal => EventStateMachine.IsTerminal(Status);

    /// <summary>Creates a new event coming from an external source. Initial state is always <see cref="EventStatus.New"/>.</summary>
    public static FieldEvent CreateFromSource(
        Guid id,
        string sourceId,
        string? externalId,
        string title,
        string? description,
        string? locationText,
        double? latitude,
        double? longitude,
        EventPriority priority,
        DateTimeOffset occurredAt,
        DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new DomainException("Event id is required.");
        if (string.IsNullOrWhiteSpace(sourceId)) throw new DomainException("Source id is required.");
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("Title is required.");
        if (title.Length > TitleMaxLength) throw new DomainException($"Title cannot exceed {TitleMaxLength} characters.");

        var ev = new FieldEvent
        {
            Id = id,
            SourceId = sourceId.Trim(),
            ExternalId = string.IsNullOrWhiteSpace(externalId) ? null : externalId.Trim(),
            Title = title.Trim(),
            Description = description,
            LocationText = locationText,
            Latitude = latitude,
            Longitude = longitude,
            Priority = priority,
            Status = EventStatus.New,
            OccurredAt = occurredAt,
            CreatedAt = now,
            UpdatedAt = now
        };

        // The initial state is recorded too, so the history always starts at creation.
        ev._statusHistory.Add(new EventStatusHistory(id, fromStatus: null, toStatus: EventStatus.New,
            changedByUserId: null, changedAt: now, note: $"Received from source '{ev.SourceId}'"));
        return ev;
    }

    /// <summary>
    /// Assigns the event to a technician, or transfers it if it is already assigned.
    /// The dispatcher can assign regardless of the technician's connection state.
    /// </summary>
    public void AssignTo(Guid technicianId, Guid actorUserId, UserRole actorRole, DateTimeOffset now)
    {
        if (technicianId == Guid.Empty) throw new DomainException("Technician id is required.");
        if (IsTerminal) throw new InvalidStateTransitionException(Status, EventStatus.Assigned);
        if (actorRole != UserRole.Dispatcher)
            throw new TransitionForbiddenException("Only a dispatcher can assign or transfer events.");
        if (AssignedTechnicianId == technicianId)
            throw new DomainException("The event is already assigned to this technician.");

        var previousTechnician = AssignedTechnicianId;

        // Assigned -> Assigned (transfer before work started) keeps the status; every other case is a real transition.
        if (Status != EventStatus.Assigned)
        {
            EventStateMachine.EnsureCanTransition(Status, EventStatus.Assigned, actorRole);
            RecordStatusChange(EventStatus.Assigned, actorUserId, now,
                previousTechnician is null ? "Assigned" : "Transferred to another technician");
        }

        AssignedTechnicianId = technicianId;
        _assignments.Add(new EventAssignment(Id, previousTechnician, technicianId, actorUserId, now));
        UpdatedAt = now;
    }

    /// <summary>Changes the status according to the state machine. Every change is recorded with time and user.</summary>
    public void ChangeStatus(EventStatus newStatus, Guid actorUserId, UserRole actorRole, DateTimeOffset now, string? note = null)
    {
        if (newStatus == EventStatus.Assigned)
            throw new DomainException("Use AssignTo to assign an event - it requires a technician.");

        // A technician may only act on events assigned to them.
        if (actorRole == UserRole.Technician && AssignedTechnicianId != actorUserId)
            throw new TransitionForbiddenException("Technicians can only update events assigned to them.");

        EventStateMachine.EnsureCanTransition(Status, newStatus, actorRole);
        RecordStatusChange(newStatus, actorUserId, now, note);
        UpdatedAt = now;
    }

    public void ChangePriority(EventPriority priority, UserRole actorRole, DateTimeOffset now)
    {
        if (actorRole != UserRole.Dispatcher)
            throw new TransitionForbiddenException("Only a dispatcher can change priority.");
        if (IsTerminal) throw new DomainException("Cannot change priority of a closed event.");
        Priority = priority;
        UpdatedAt = now;
    }

    private void RecordStatusChange(EventStatus newStatus, Guid actorUserId, DateTimeOffset now, string? note)
    {
        _statusHistory.Add(new EventStatusHistory(Id, Status, newStatus, actorUserId, now, note));
        Status = newStatus;
    }
}

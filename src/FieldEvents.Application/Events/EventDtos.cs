using FieldEvents.Domain;

namespace FieldEvents.Application.Events;

public sealed record EventSummaryDto(
    Guid Id,
    string Title,
    string? Description,
    string SourceId,
    EventStatus Status,
    EventPriority Priority,
    Guid? AssignedTechnicianId,
    string? LocationText,
    DateTimeOffset OccurredAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record StatusHistoryDto(
    EventStatus? FromStatus,
    EventStatus ToStatus,
    Guid? ChangedByUserId,
    string ChangedByName,
    DateTimeOffset ChangedAt,
    string? Note);

public sealed record AssignmentDto(
    string? FromTechnicianName,
    string ToTechnicianName,
    string AssignedByName,
    DateTimeOffset AssignedAt);

public sealed record EventDetailsDto(
    EventSummaryDto Event,
    double? Latitude,
    double? Longitude,
    string? AssignedTechnicianName,
    IReadOnlyList<StatusHistoryDto> StatusHistory,
    IReadOnlyList<AssignmentDto> Assignments,
    // Status changes the current user may perform now (drives the UI buttons; the server still enforces them).
    IReadOnlyList<EventStatus> AvailableStatusChanges);

public sealed record TechnicianDto(Guid Id, string DisplayName, bool IsOnline, int ActiveEventCount);

// Requests
public sealed record AssignEventRequest(Guid TechnicianId);
public sealed record ChangeStatusRequest(EventStatus Status, string? Note);
public sealed record ChangePriorityRequest(EventPriority Priority);
public sealed record AddCommentRequest(string Text);

internal static class EventMappings
{
    public static EventSummaryDto ToSummary(this FieldEvent e) => new(
        e.Id, e.Title, e.Description, e.SourceId, e.Status, e.Priority, e.AssignedTechnicianId,
        e.LocationText, e.OccurredAt, e.CreatedAt, e.UpdatedAt);
}

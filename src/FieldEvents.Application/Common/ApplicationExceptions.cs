namespace FieldEvents.Application.Common;

public sealed class NotFoundException(string message) : Exception(message);

/// <summary>The user is authenticated but not allowed to access the resource (e.g. technician reading another technician's event).</summary>
public sealed class ForbiddenAccessException(string message) : Exception(message);

public sealed class ValidationException(string message) : Exception(message);

/// <summary>The entity was changed by someone else since it was read (optimistic concurrency).</summary>
public sealed class ConcurrencyConflictException(string message) : Exception(message);

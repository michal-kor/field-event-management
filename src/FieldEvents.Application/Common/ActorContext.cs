using FieldEvents.Domain;

namespace FieldEvents.Application.Common;

/// <summary>The authenticated user performing an operation. Built by the API from the JWT claims.</summary>
public sealed record ActorContext(Guid UserId, UserRole Role);

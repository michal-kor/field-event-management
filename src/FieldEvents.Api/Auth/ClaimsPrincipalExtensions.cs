using System.Security.Claims;
using FieldEvents.Application.Common;
using FieldEvents.Domain;
using Microsoft.AspNetCore.SignalR;

namespace FieldEvents.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    public static ActorContext ToActor(this ClaimsPrincipal user)
    {
        var sub = user.FindFirst(AppClaims.Subject)?.Value;
        var role = user.FindFirst(AppClaims.Role)?.Value;

        if (!Guid.TryParse(sub, out var userId) || !Enum.TryParse<UserRole>(role, out var userRole))
            throw new UnauthorizedAccessException("The token does not identify a valid user.");

        return new ActorContext(userId, userRole);
    }
}

/// <summary>SignalR addresses users by the JWT "sub" claim (Clients.User(userId)).</summary>
public sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User?.FindFirst(AppClaims.Subject)?.Value;
}

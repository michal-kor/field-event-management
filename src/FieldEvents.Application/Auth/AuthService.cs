using FieldEvents.Application.Abstractions;
using FieldEvents.Domain;

namespace FieldEvents.Application.Auth;

public sealed record LoginRequest(string UserName, string Password);
public sealed record UserDto(Guid Id, string UserName, string DisplayName, UserRole Role);
public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

public interface IAuthService
{
    /// <returns>null when the credentials are invalid.</returns>
    Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct);
}

public sealed class AuthService(IUserRepository users, IPasswordHasher hasher, ITokenService tokens) : IAuthService
{
    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
            return null;

        var user = await users.GetByUserNameAsync(request.UserName.Trim(), ct);
        if (user is null || !user.IsActive || !hasher.Verify(user.PasswordHash, request.Password))
            return null; // same response for "no such user" and "wrong password" - no user enumeration

        var token = tokens.CreateToken(user);
        return new LoginResponse(token.Token, token.ExpiresAt,
            new UserDto(user.Id, user.UserName, user.DisplayName, user.Role));
    }
}

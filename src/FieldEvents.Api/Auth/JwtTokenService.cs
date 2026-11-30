using System.Security.Claims;
using System.Text;
using FieldEvents.Application.Abstractions;
using FieldEvents.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FieldEvents.Api.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "FieldEvents.Api";
    public string Audience { get; set; } = "FieldEvents.Client";

    /// <summary>HMAC-SHA256 key, at least 32 bytes. Must come from a secret store outside development.</summary>
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 480;

    public SymmetricSecurityKey CreateSigningKey()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes long.");
        return new SymmetricSecurityKey(bytes);
    }
}

/// <summary>
/// Issues the API's own JWTs for users.
/// In production the same API would validate tokens from the organization's IdP (Entra ID / Keycloak via OIDC)
/// instead of issuing them - only this class and the JwtBearer configuration would change;
/// the role-based policies stay the same.
/// </summary>
public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    private static readonly JsonWebTokenHandler Handler = new();

    public AccessToken CreateToken(User user)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var expiresAt = now.AddMinutes(o.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Subject = new ClaimsIdentity(new Claim[]
            {
                new(AppClaims.Subject, user.Id.ToString()),
                new(AppClaims.Name, user.UserName),
                new(AppClaims.Role, user.Role.ToString()),
                new(AppClaims.DisplayName, user.DisplayName)
            }),
            SigningCredentials = new SigningCredentials(o.CreateSigningKey(), SecurityAlgorithms.HmacSha256)
        };

        return new AccessToken(Handler.CreateToken(descriptor), expiresAt);
    }
}

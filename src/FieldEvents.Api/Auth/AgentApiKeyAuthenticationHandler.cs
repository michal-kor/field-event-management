using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using FieldEvents.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace FieldEvents.Api.Auth;

public sealed class AgentAuthOptions
{
    public const string SectionName = "AgentAuth";

    /// <summary>Several keys may be active at once - allows rotating a key without downtime.</summary>
    public List<AgentCredential> Agents { get; set; } = [];
}

public sealed class AgentCredential
{
    public string AgentId { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>
/// Authenticates the Agent (machine client) with a pre-shared API key over TLS.
/// Implemented as a real authentication scheme (not an ad-hoc header check in the controller), so the
/// ingestion endpoint is protected by the standard [Authorize(Policy = ...)] pipeline like everything else.
/// Production upgrade path: mTLS (client certificate per agent) or OAuth2 client-credentials.
/// </summary>
public sealed class AgentApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptionsMonitor<AgentAuthOptions> agentOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AgentApiKey";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var provided = Request.Headers[AgentHeaders.ApiKey].FirstOrDefault();
        if (string.IsNullOrEmpty(provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        var agent = agentOptions.CurrentValue.Agents.FirstOrDefault(a => KeysEqual(a.ApiKey, provided));
        if (agent is null)
            return Task.FromResult(AuthenticateResult.Fail("Invalid agent key."));

        var identity = new ClaimsIdentity(
            new Claim[]
            {
                new(AppClaims.Subject, agent.AgentId),
                new(AppClaims.ClientType, "agent")
            },
            SchemeName);

        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    /// <summary>Constant-time comparison (hashing first also hides the key length).</summary>
    private static bool KeysEqual(string expected, string provided) =>
        !string.IsNullOrEmpty(expected) &&
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
}

using System.Security.Cryptography;
using System.Text;
using FieldEvents.Agent.Configuration;

namespace FieldEvents.Agent.Security;

public sealed record SourceAuthResult(bool Succeeded, string? FailureReason)
{
    public static readonly SourceAuthResult Success = new(true, null);
    public static SourceAuthResult Fail(string reason) => new(false, reason);
}

public interface ISourceAuthenticator
{
    SourceAuthResult Authenticate(SourceOptions source, string? timestampHeader, string? signatureHeader, byte[] body);
}

/// <summary>
/// Verifies that a request really comes from the registered source and was not modified or replayed.
///
/// Scheme (same idea as GitHub / Stripe webhooks):
///   X-Source-Timestamp: unix seconds
///   X-Source-Signature: sha256=hex( HMAC-SHA256( sourceSecret, "{timestamp}.{rawBody}" ) )
///
/// - Integrity + authenticity: only a holder of the source's secret can produce a valid signature over this exact body.
/// - Replay protection: the timestamp is part of the signed data and must be within the tolerance window.
/// - The secret itself never travels over the wire (unlike a plain API key).
/// </summary>
public sealed class HmacSourceAuthenticator(TimeProvider clock, TimeSpan tolerance) : ISourceAuthenticator
{
    private const string Prefix = "sha256=";

    public SourceAuthResult Authenticate(SourceOptions source, string? timestampHeader, string? signatureHeader, byte[] body)
    {
        if (string.IsNullOrEmpty(source.Secret))
            return SourceAuthResult.Fail("Source has no secret configured");

        if (string.IsNullOrWhiteSpace(timestampHeader) || string.IsNullOrWhiteSpace(signatureHeader))
            return SourceAuthResult.Fail("Missing signature headers");

        if (!long.TryParse(timestampHeader, out var unixSeconds))
            return SourceAuthResult.Fail("Invalid timestamp");

        var age = Math.Abs(clock.GetUtcNow().ToUnixTimeSeconds() - unixSeconds);
        if (age > tolerance.TotalSeconds)
            return SourceAuthResult.Fail("Timestamp outside the allowed window");

        var hex = signatureHeader.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            ? signatureHeader[Prefix.Length..]
            : signatureHeader;

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return SourceAuthResult.Fail("Invalid signature format");
        }

        var expected = ComputeSignature(source.Secret, timestampHeader, body);
        return CryptographicOperations.FixedTimeEquals(expected, provided)
            ? SourceAuthResult.Success
            : SourceAuthResult.Fail("Signature mismatch");
    }

    public static byte[] ComputeSignature(string secret, string timestamp, byte[] body)
    {
        var prefix = Encoding.UTF8.GetBytes(timestamp + ".");
        var data = new byte[prefix.Length + body.Length];
        prefix.CopyTo(data, 0);
        body.CopyTo(data, prefix.Length);
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data);
    }
}

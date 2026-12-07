using System.Globalization;

namespace MicroERP.Application.Common.Security;

/// <summary>
/// Server-side HMAC-SHA-256 key material for public application-tracking
/// challenge codes. The key must never be committed to configuration files
/// or source control. Supply it through user secrets (development) or the
/// "TrackingSecurity__HmacKey" environment variable (deployment).
/// </summary>
public class TrackingSecurityOptions
{
    public const string SectionName = "TrackingSecurity";

    /// <summary>Minimum accepted key length in bytes.</summary>
    public const int MinimumKeyLength = 32;

    /// <summary>
    /// Base64-encoded HMAC key. Must decode to at least
    /// <see cref="MinimumKeyLength"/> bytes.
    /// </summary>
    public string? HmacKey { get; set; }

    /// <summary>
    /// Fail-closed key decoding: returns false for missing, malformed,
    /// or too-short keys. Never includes key material in any output.
    /// </summary>
    public static bool TryDecodeKey(string? base64Key, out byte[] key)
    {
        key = Array.Empty<byte>();

        if (string.IsNullOrWhiteSpace(base64Key))
        {
            return false;
        }

        byte[] decoded;

        try
        {
            decoded = Convert.FromBase64String(base64Key.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length < MinimumKeyLength)
        {
            return false;
        }

        key = decoded;

        return true;
    }
}

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PCConsole.Core.Security;

/// <summary>
/// Canonical SHA-256 certificate fingerprint normalization and visual check-code formatting.
/// </summary>
public static class CertificateFingerprint
{
    public const int Sha256HexLength = 64;

    public static string FromCertificate(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var hash = SHA256.HashData(certificate.RawData);
        return string.Join(":", hash.Select(b => b.ToString("X2")));
    }

    public static string? TryNormalizeCompactHex(string? fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            return null;
        }

        Span<char> buffer = stackalloc char[Sha256HexLength];
        int count = 0;

        foreach (char c in fingerprint)
        {
            if (c == ':' || c == '-' || char.IsWhiteSpace(c))
            {
                continue;
            }

            if (!Uri.IsHexDigit(c) || count >= Sha256HexLength)
            {
                return null;
            }

            buffer[count++] = char.ToUpperInvariant(c);
        }

        return count == Sha256HexLength ? new string(buffer) : null;
    }

    public static string? TryNormalizeColonHex(string? fingerprint)
    {
        var compact = TryNormalizeCompactHex(fingerprint);
        if (compact == null) return null;

        return string.Join(":", Enumerable.Range(0, 32).Select(i => compact.Substring(i * 2, 2)));
    }

    /// <summary>
    /// Formats the first 8 hex characters as "AB12 CD34" for human verification.
    /// </summary>
    public static string FormatCheckCode(string? fingerprint)
    {
        var compact = TryNormalizeCompactHex(fingerprint);
        if (compact == null)
        {
            return "INVALID";
        }

        return $"{compact[..4]} {compact[4..8]}";
    }
}

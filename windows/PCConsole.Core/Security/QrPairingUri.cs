using System.Net;
using PCConsole.Core.Connectivity;

namespace PCConsole.Core.Security;

public record QrPairingUriData(
    int Version,
    string PcId,
    string PcName,
    string Fingerprint,
    string CheckCode,
    int Port,
    IReadOnlyList<string> Addresses,
    string OneTimeCode,
    long ExpiresAtUnixMs
);

/// <summary>
/// Builds and validates local custom-scheme QR pairing URIs:
/// <c>pcconsole://pair#v=1&amp;pcId=...&amp;pc=...&amp;fp=...&amp;port=...&amp;h=...&amp;c=...&amp;exp=...</c>.
/// </summary>
public static class QrPairingUri
{
    public const string Scheme = "pcconsole";
    public const string Host = "pair";
    public const int CurrentVersion = 1;

    public static string Build(
        string pcId,
        string pcName,
        string fingerprint,
        int port,
        IReadOnlyList<string> addresses,
        string oneTimeCode,
        DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(pcId))
        {
            throw new ArgumentException("PC ID is required.", nameof(pcId));
        }

        string compactFp = CertificateFingerprint.TryNormalizeCompactHex(fingerprint)
            ?? throw new ArgumentException("Valid SHA-256 certificate fingerprint is required.", nameof(fingerprint));

        if (port <= 0 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(oneTimeCode))
        {
            throw new ArgumentException("One-time pairing code is required.", nameof(oneTimeCode));
        }

        var validAddresses = addresses
            .Where(a => IPAddress.TryParse(a, out var ip) && NetworkAddressResolver.IsUsablePrivateIPv4(ip))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (validAddresses.Count == 0)
        {
            throw new ArgumentException("At least one usable private IPv4 address is required for QR pairing.", nameof(addresses));
        }

        long expMs = expiresAt.ToUnixTimeMilliseconds();
        string safeName = string.IsNullOrWhiteSpace(pcName) ? Environment.MachineName : pcName.Trim();

        return $"{Scheme}://{Host}#v={CurrentVersion}" +
               $"&pcId={Uri.EscapeDataString(pcId.Trim())}" +
               $"&pc={Uri.EscapeDataString(safeName)}" +
               $"&fp={compactFp}" +
               $"&port={port}" +
               $"&h={string.Join(",", validAddresses.Select(Uri.EscapeDataString))}" +
               $"&c={Uri.EscapeDataString(oneTimeCode)}" +
               $"&exp={expMs}";
    }

    public static bool TryParse(
        string? rawUri,
        DateTimeOffset now,
        out QrPairingUriData? data,
        out string? error)
    {
        data = null;
        error = null;

        if (string.IsNullOrWhiteSpace(rawUri) || !Uri.TryCreate(rawUri.Trim(), UriKind.Absolute, out var uri))
        {
            error = "INVALID_QR_URI";
            return false;
        }

        if (!string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase))
        {
            error = "UNSUPPORTED_QR_SCHEME";
            return false;
        }

        string fragment = uri.Fragment.TrimStart('#');
        if (string.IsNullOrWhiteSpace(fragment))
        {
            error = "MISSING_QR_FRAGMENT";
            return false;
        }

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in fragment.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int idx = part.IndexOf('=');
            if (idx <= 0) continue;
            var key = Uri.UnescapeDataString(part[..idx]);
            var val = Uri.UnescapeDataString(part[(idx + 1)..]);
            fields[key] = val;
        }

        if (!fields.TryGetValue("v", out var versionStr) || !int.TryParse(versionStr, out int version) || version != CurrentVersion)
        {
            error = "UNSUPPORTED_QR_VERSION";
            return false;
        }

        if (!fields.TryGetValue("pcId", out var pcId) || string.IsNullOrWhiteSpace(pcId))
        {
            error = "MISSING_PC_ID";
            return false;
        }

        string pcName = fields.TryGetValue("pc", out var nameVal) && !string.IsNullOrWhiteSpace(nameVal)
            ? nameVal
            : pcId;

        if (!fields.TryGetValue("fp", out var fpRaw) ||
            CertificateFingerprint.TryNormalizeColonHex(fpRaw) is not { } normalizedColonFp)
        {
            error = "INVALID_FINGERPRINT";
            return false;
        }

        if (!fields.TryGetValue("port", out var portRaw) || !int.TryParse(portRaw, out int port) || port <= 0 || port > 65535)
        {
            error = "INVALID_PORT";
            return false;
        }

        if (!fields.TryGetValue("h", out var hostsRaw) || string.IsNullOrWhiteSpace(hostsRaw))
        {
            error = "MISSING_HOSTS";
            return false;
        }

        var hosts = hostsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(h => IPAddress.TryParse(h, out var ip) && NetworkAddressResolver.IsUsablePrivateIPv4(ip))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (hosts.Count == 0)
        {
            error = "NO_VALID_PRIVATE_HOSTS";
            return false;
        }

        if (!fields.TryGetValue("c", out var code) || string.IsNullOrWhiteSpace(code) || code.Length < 12)
        {
            error = "INVALID_PAIRING_CODE";
            return false;
        }

        if (!fields.TryGetValue("exp", out var expRaw) || !long.TryParse(expRaw, out long expiresAtMs))
        {
            error = "INVALID_EXPIRATION";
            return false;
        }

        if (now.ToUnixTimeMilliseconds() >= expiresAtMs)
        {
            error = "QR_CODE_EXPIRED";
            return false;
        }

        data = new QrPairingUriData(
            Version: version,
            PcId: pcId,
            PcName: pcName,
            Fingerprint: normalizedColonFp,
            CheckCode: CertificateFingerprint.FormatCheckCode(normalizedColonFp),
            Port: port,
            Addresses: hosts,
            OneTimeCode: code,
            ExpiresAtUnixMs: expiresAtMs
        );
        return true;
    }
}

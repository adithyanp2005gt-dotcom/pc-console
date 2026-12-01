using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;

namespace PCConsole.Core.Security;

public class CertificateManager : ICertificateManager
{
    private readonly string _certificateFilePath;
    private readonly string _pcIdentityFilePath;
    private readonly ILogger<CertificateManager>? _logger;
    private readonly object _lock = new();
    private X509Certificate2? _cachedCertificate;
    private string? _cachedPcId;

    public CertificateManager(string? customFilePath = null, ILogger<CertificateManager>? logger = null)
    {
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            _certificateFilePath = customFilePath;
            _pcIdentityFilePath = customFilePath + ".pcid";
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var folder = Path.Combine(appData, "PCConsole");
            Directory.CreateDirectory(folder);
            _certificateFilePath = Path.Combine(folder, "pc_console_cert.dat");
            _pcIdentityFilePath = Path.Combine(folder, "pc_identity.dat");
        }
    }

    public string GetOrCreatePcId()
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(_cachedPcId))
            {
                return _cachedPcId;
            }

            try
            {
                if (File.Exists(_pcIdentityFilePath))
                {
                    var stored = File.ReadAllText(_pcIdentityFilePath).Trim();
                    if (!string.IsNullOrWhiteSpace(stored))
                    {
                        _cachedPcId = stored;
                        return stored;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not read persisted PC identity file.");
            }

            var generated = Guid.NewGuid().ToString("N");
            try
            {
                var dir = Path.GetDirectoryName(_pcIdentityFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(_pcIdentityFilePath, generated);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not persist PC identity file.");
            }

            _cachedPcId = generated;
            return generated;
        }
    }

    public X509Certificate2 GetOrCreateServerCertificate()
    {
        lock (_lock)
        {
            if (_cachedCertificate != null)
            {
                // Verify validity
                if (DateTimeOffset.UtcNow < _cachedCertificate.NotAfter.AddDays(-1) &&
                    DateTimeOffset.UtcNow >= _cachedCertificate.NotBefore)
                {
                    return _cachedCertificate;
                }

                _logger?.LogInformation("Existing server certificate has expired or is expiring soon. Regenerating...");
                _cachedCertificate.Dispose();
                _cachedCertificate = null;
            }

            if (File.Exists(_certificateFilePath))
            {
                try
                {
                    var encryptedBytes = File.ReadAllBytes(_certificateFilePath);
                    var pfxBytes = ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.CurrentUser);
                    var cert = new X509Certificate2(
                        pfxBytes,
                        (string?)null,
                        X509KeyStorageFlags.Exportable | X509KeyStorageFlags.PersistKeySet);

                    if (DateTimeOffset.UtcNow < cert.NotAfter.AddDays(-1) &&
                        DateTimeOffset.UtcNow >= cert.NotBefore)
                    {
                        _cachedCertificate = cert;
                        _logger?.LogInformation("Loaded valid server certificate. Fingerprint: {Fingerprint}", GetSha256Fingerprint());
                        return cert;
                    }

                    _logger?.LogWarning("Saved certificate on disk is expired. Generating a new certificate.");
                    cert.Dispose();
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to load encrypted server certificate. A new one will be generated.");
                }
            }

            var newCert = GenerateAndSaveCertificate();
            _cachedCertificate = newCert;
            return newCert;
        }
    }

    public ServerCertificateInfo GetCertificateInfo()
    {
        var cert = GetOrCreateServerCertificate();
        return new ServerCertificateInfo(
            Subject: cert.Subject,
            Sha256Fingerprint: GetSha256Fingerprint(),
            NotBefore: cert.NotBefore,
            NotAfter: cert.NotAfter
        );
    }

    public string GetSha256Fingerprint()
    {
        var cert = GetOrCreateServerCertificate();
        return CertificateFingerprint.FromCertificate(cert);
    }

    private X509Certificate2 GenerateAndSaveCertificate()
    {
        _logger?.LogInformation("Generating new self-signed RSA-2048 X.509 server certificate...");

        using var rsa = RSA.Create(2048);
        var machineName = Environment.MachineName;
        var distinguishedName = new X500DistinguishedName($"CN=PCConsoleAgent, OU={machineName}, O=PC Console");

        var request = new CertificateRequest(distinguishedName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        // Subject Alternative Names (SAN)
        var sanBuilder = new SubjectAlternativeNameBuilder();
        sanBuilder.AddDnsName("localhost");
        sanBuilder.AddDnsName(machineName);
        sanBuilder.AddIpAddress(IPAddress.Loopback);
        sanBuilder.AddIpAddress(IPAddress.IPv6Loopback);

        // Add usable private IPv4 addresses (Ethernet and Wi-Fi) to SAN
        try
        {
            foreach (var addressText in NetworkAddressResolver.GetUsablePrivateIPv4Addresses())
            {
                if (IPAddress.TryParse(addressText, out var ip))
                {
                    sanBuilder.AddIpAddress(ip);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Could not enumerate usable private IPv4 addresses for SANs.");
        }

        request.CertificateExtensions.Add(sanBuilder.Build());

        // Enhanced Key Usage: Server Authentication (1.3.6.1.5.5.7.3.1)
        var serverAuthOid = new Oid("1.3.6.1.5.5.7.3.1", "Server Authentication");
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { serverAuthOid }, critical: false));

        // Key Usage: Digital Signature and Key Encipherment
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
            critical: false));

        // Basic Constraints: End Entity (Not a CA)
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));

        // Subject Key Identifier
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        var notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
        var notAfter = DateTimeOffset.UtcNow.AddYears(5);

        using var selfSignedCert = request.CreateSelfSigned(notBefore, notAfter);

        // Export to PKCS#12 (PFX) with private key
        var pfxBytes = selfSignedCert.Export(X509ContentType.Pfx);

        // Encrypt using Windows DPAPI
        var encryptedBytes = ProtectedData.Protect(pfxBytes, null, DataProtectionScope.CurrentUser);

        // Ensure directory exists
        var dir = Path.GetDirectoryName(_certificateFilePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllBytes(_certificateFilePath, encryptedBytes);

        _logger?.LogInformation("Successfully saved DPAPI-encrypted server certificate to {Path}", _certificateFilePath);

        // Return a fresh X509Certificate2 loaded with private key
        return new X509Certificate2(
            pfxBytes,
            (string?)null,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.PersistKeySet);
    }
}

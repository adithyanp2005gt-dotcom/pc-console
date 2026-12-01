using System.Security.Cryptography.X509Certificates;

namespace PCConsole.Core.Interfaces;

public record ServerCertificateInfo(
    string Subject,
    string Sha256Fingerprint,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter
);

public interface ICertificateManager
{
    X509Certificate2 GetOrCreateServerCertificate();
    ServerCertificateInfo GetCertificateInfo();
    string GetSha256Fingerprint();
    string GetOrCreatePcId() => Environment.MachineName;
}

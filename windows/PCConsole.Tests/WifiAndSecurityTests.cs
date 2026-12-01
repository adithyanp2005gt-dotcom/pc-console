using System.Security.Cryptography.X509Certificates;
using PCConsole.Agent.Discovery;
using PCConsole.Core.Security;
using Xunit;

namespace PCConsole.Tests;

public class WifiAndSecurityTests
{
    [Fact]
    public void CertificateManager_GeneratesValidServerCertificate()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"pc_console_test_cert_{Guid.NewGuid():N}.dat");
        try
        {
            var manager = new CertificateManager(tempFile);
            var cert = manager.GetOrCreateServerCertificate();

            Assert.NotNull(cert);
            Assert.Contains("CN=PCConsoleAgent", cert.Subject);
            Assert.True(cert.HasPrivateKey);

            // Verify Key Usage and Enhanced Key Usage
            var eku = cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
            Assert.NotNull(eku);
            var serverAuthOid = eku.EnhancedKeyUsages["1.3.6.1.5.5.7.3.1"];
            Assert.NotNull(serverAuthOid);

            // Verify SHA-256 Fingerprint format
            var fingerprint = manager.GetSha256Fingerprint();
            Assert.NotNull(fingerprint);
            var parts = fingerprint.Split(':');
            Assert.Equal(32, parts.Length); // 32 bytes for SHA-256

            // Verify DPAPI Round-trip: Loading cached certificate from disk
            var manager2 = new CertificateManager(tempFile);
            var loadedCert = manager2.GetOrCreateServerCertificate();
            Assert.NotNull(loadedCert);
            Assert.Equal(cert.Thumbprint, loadedCert.Thumbprint);
            Assert.Equal(fingerprint, manager2.GetSha256Fingerprint());
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task MdnsDiscoveryService_LifecycleStartAndStop()
    {
        var mdnsService = new MdnsDiscoveryService();
        Assert.False(mdnsService.IsAdvertising);
        Assert.Equal("_pcconsole._tcp", MdnsDiscoveryService.ServiceType);

        await mdnsService.StartAdvertisingAsync(48920, "AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99");
        Assert.True(mdnsService.IsAdvertising);

        await mdnsService.StopAdvertisingAsync();
        Assert.False(mdnsService.IsAdvertising);
    }
}

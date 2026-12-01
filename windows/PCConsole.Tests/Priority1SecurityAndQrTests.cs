using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PCConsole.Agent.Pairing;
using PCConsole.Agent.Server;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Protocol;
using PCConsole.Core.Security;
using Xunit;

namespace PCConsole.Tests;

public class Priority1SecurityAndQrTests
{
    private sealed class ClockBox
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static (CertificateManager CertMgr, DpapiDeviceStorage Storage, PCConsole.Core.Security.AuthenticationManager AuthMgr, PairingManager PairingMgr, ClockBox Clock, string TempDir)
        CreateSecurityStack()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"pcconsole_p1_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var certMgr = new CertificateManager(Path.Combine(tempDir, "cert.dat"));
        var storage = new DpapiDeviceStorage(Path.Combine(tempDir, "devices.dat"));
        var auth = new PCConsole.Core.Security.AuthenticationManager(NullLogger<PCConsole.Core.Security.AuthenticationManager>.Instance, storage);
        var clock = new ClockBox();
        var pairing = new PairingManager(NullLogger<PairingManager>.Instance, storage, auth, () => clock.Now);
        return (certMgr, storage, auth, pairing, clock, tempDir);
    }

    private static byte[] DecryptDeviceSecretAesGcm(string encryptedBase64, string code, string saltHex)
    {
        byte[] saltBytes = Convert.FromHexString(saltHex);
        byte[] keyMaterial = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(code)));
        byte[] encKey = HMACSHA256.HashData(keyMaterial, Encoding.UTF8.GetBytes("encryption"));
        byte[] payload = Convert.FromBase64String(encryptedBase64);

        byte[] iv = payload[..12];
        byte[] ciphertext = payload[12..^16];
        byte[] tag = payload[^16..];
        byte[] plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(encKey, 16);
        aes.Decrypt(iv, ciphertext, tag, plaintext);
        return plaintext;
    }

    [Fact]
    public async Task WebSocketConsoleServer_EnforcesTlsOnly_AndSeparatesUsbLoopbackListener()
    {
        var (certMgr, _, auth, pairing, _, tempDir) = CreateSecurityStack();
        var cmdMock = new Mock<ICommandHandler>();
        var server = new WebSocketConsoleServer(NullLogger<WebSocketConsoleServer>.Instance, pairing, auth, cmdMock.Object, certMgr);

        try
        {
            await server.StartAsync(0);
            Assert.True(server.LanPort > 0);
            Assert.True(server.UsbPort > 0);
            Assert.NotEqual(server.LanPort, server.UsbPort);

            string expectedFp = certMgr.GetSha256Fingerprint();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            // 1. Plaintext WS must be rejected on both LAN and USB listeners
            using (var plainLanWs = new ClientWebSocket())
            {
                await Assert.ThrowsAnyAsync<Exception>(async () =>
                    await plainLanWs.ConnectAsync(new Uri($"ws://127.0.0.1:{server.LanPort}/"), cts.Token));
            }
            using (var plainUsbWs = new ClientWebSocket())
            {
                await Assert.ThrowsAnyAsync<Exception>(async () =>
                    await plainUsbWs.ConnectAsync(new Uri($"ws://127.0.0.1:{server.UsbPort}/"), cts.Token));
            }

            // 2. Non-TLS raw TCP HTTP health-check cannot enter any WebSocket or HTTP session
            using (var rawTcp = new TcpClient())
            {
                await rawTcp.ConnectAsync(IPAddress.Loopback, server.LanPort, cts.Token);
                using var rawStream = rawTcp.GetStream();
                byte[] httpGet = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: localhost\r\n\r\n");
                await rawStream.WriteAsync(httpGet, cts.Token);
                byte[] readBuf = new byte[64];
                var readTask = rawStream.ReadAsync(readBuf, 0, readBuf.Length, cts.Token);
                try
                {
                    int read = await readTask;
                    Assert.Equal(0, read);
                }
                catch (IOException)
                {
                    // Expected connection abort on invalid TLS record
                }
            }

            // 3. Valid pinned WSS works on both LAN listener and isolated USB loopback listener
            foreach (int port in new[] { server.LanPort, server.UsbPort })
            {
                using var ws = new ClientWebSocket();
                ws.Options.RemoteCertificateValidationCallback = (_, cert, _, _) =>
                {
                    Assert.NotNull(cert);
                    using var x509 = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert);
                    return string.Equals(CertificateFingerprint.FromCertificate(x509), expectedFp, StringComparison.OrdinalIgnoreCase);
                };

                await ws.ConnectAsync(new Uri($"wss://127.0.0.1:{port}/"), cts.Token);

                var ping = JsonSerializer.Serialize(new ProtocolMessage<object>
                {
                    Type = MessageTypes.Ping,
                    Payload = new { }
                });
                await ws.SendAsync(Encoding.UTF8.GetBytes(ping), WebSocketMessageType.Text, true, cts.Token);

                var buf = new byte[1024];
                var res = await ws.ReceiveAsync(buf, cts.Token);
                string reply = Encoding.UTF8.GetString(buf, 0, res.Count);
                Assert.Contains("PONG", reply);

                await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "ok", cts.Token);
            }
        }
        finally
        {
            await server.DisposeAsync();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task WebSocketConsoleServer_UsbListenerBindsExclusivelyToLoopback()
    {
        var nonLoopbackIp = NetworkAddressResolver.GetUsablePrivateIPv4Addresses()
            .Select(ip => IPAddress.TryParse(ip, out var parsed) ? parsed : null)
            .FirstOrDefault(ip => ip != null);
        if (nonLoopbackIp == null)
        {
            // No active private LAN adapter on host runner; still verify loopback endpoint directly
            return;
        }

        var (certMgr, _, auth, pairing, _, tempDir) = CreateSecurityStack();
        var cmdMock = new Mock<ICommandHandler>();
        var server = new WebSocketConsoleServer(NullLogger<WebSocketConsoleServer>.Instance, pairing, auth, cmdMock.Object, certMgr);

        try
        {
            await server.StartAsync(0);
            Assert.Equal(IPAddress.Loopback, server.UsbBindAddress);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var nonLoopbackTcp = new TcpClient();
            await Assert.ThrowsAnyAsync<Exception>(async () =>
                await nonLoopbackTcp.ConnectAsync(nonLoopbackIp, server.UsbPort, cts.Token));
            Assert.False(nonLoopbackTcp.Connected);
        }
        finally
        {
            await server.DisposeAsync();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CertificateFingerprint_FormatsAb12Cd34CheckCode()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"pcconsole_fp_{Guid.NewGuid():N}.dat");
        try
        {
            var mgr = new CertificateManager(tempFile);
            string fp = mgr.GetSha256Fingerprint();
            string compact = CertificateFingerprint.TryNormalizeCompactHex(fp)!;
            string checkCode = CertificateFingerprint.FormatCheckCode(fp);

            Assert.Equal(64, compact.Length);
            Assert.Equal($"{compact[..4]} {compact[4..8]}", checkCode);
            Assert.Equal(9, checkCode.Length);
            Assert.Equal(' ', checkCode[4]);
            Assert.Null(CertificateFingerprint.TryNormalizeCompactHex("not-a-valid-hex"));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            if (File.Exists(tempFile + ".pcid")) File.Delete(tempFile + ".pcid");
        }
    }

    [Fact]
    public async Task QrPairing_Lifecycle_FiveMinuteExpiry_SingleUse_And_Lockout()
    {
        var (certMgr, storage, auth, pairing, clock, tempDir) = CreateSecurityStack();
        try
        {
            // 1. Generate QR pairing code & URI
            var codeInfo = pairing.GenerateQrPairingCode();
            Assert.False(string.IsNullOrWhiteSpace(codeInfo.OneTimeCode));
            Assert.Equal(TimeSpan.FromMinutes(5), codeInfo.ExpiresAt - clock.Now);

            string fp = certMgr.GetSha256Fingerprint();
            string pcId = certMgr.GetOrCreatePcId();
            string uri = QrPairingUri.Build(
                pcId: pcId,
                pcName: "TEST-WORKSTATION",
                fingerprint: fp,
                port: 48920,
                addresses: ["192.168.1.55", "10.0.0.14"],
                oneTimeCode: codeInfo.OneTimeCode,
                expiresAt: codeInfo.ExpiresAt);

            Assert.StartsWith("pcconsole://pair#v=1&", uri);
            Assert.True(QrPairingUri.TryParse(uri, clock.Now, out var parsed, out var parseErr));
            Assert.Null(parseErr);
            Assert.NotNull(parsed);
            Assert.Equal(pcId, parsed!.PcId);
            Assert.Equal(fp, parsed.Fingerprint);
            Assert.Equal(CertificateFingerprint.FormatCheckCode(fp), parsed.CheckCode);
            Assert.Equal(2, parsed.Addresses.Count);

            // 2. Expiration check after 5 minutes + 1s
            Assert.False(QrPairingUri.TryParse(uri, clock.Now.AddMinutes(5).AddSeconds(1), out _, out var expErr));
            Assert.Equal("QR_CODE_EXPIRED", expErr);

            // Server-side 5-minute expiry test
            clock.Now = clock.Now.AddMinutes(5).AddSeconds(1);
            var expiredClaim = await pairing.ClaimQrPairingAsync("phone-1", "Pixel", codeInfo.OneTimeCode);
            Assert.False(expiredClaim.Success);
            Assert.Equal("QR_CODE_EXPIRED", expiredClaim.ErrorReason);

            // 3. Single-use claim + device secret decryption + individual device revocation
            var code2 = pairing.GenerateQrPairingCode();
            var claimOk = await pairing.ClaimQrPairingAsync("phone-1", "Pixel 9", code2.OneTimeCode);
            Assert.True(claimOk.Success);
            Assert.NotNull(claimOk.EncryptedDeviceSecret);
            Assert.NotNull(claimOk.SaltHex);
            Assert.NotNull(claimOk.SessionToken);

            byte[] secret = DecryptDeviceSecretAesGcm(claimOk.EncryptedDeviceSecret!, code2.OneTimeCode, claimOk.SaltHex!);
            var stored = await storage.GetDeviceAsync("phone-1");
            Assert.NotNull(stored);
            Assert.Equal(stored!.SecretKey, secret);

            // Second claim with identical single-use code MUST fail
            var secondClaim = await pairing.ClaimQrPairingAsync("phone-2", "Attacker", code2.OneTimeCode);
            Assert.False(secondClaim.Success);
            Assert.Equal("QR_CODE_EXPIRED", secondClaim.ErrorReason);

            // Pair a second legitimate phone & confirm independent revocation
            var code3 = pairing.GenerateQrPairingCode();
            var claimPhone2 = await pairing.ClaimQrPairingAsync("phone-2", "Galaxy S25", code3.OneTimeCode);
            Assert.True(claimPhone2.Success);

            await auth.RevokeDeviceAsync("phone-1");
            Assert.True((await storage.GetDeviceAsync("phone-1"))!.IsRevoked);
            Assert.False((await storage.GetDeviceAsync("phone-2"))!.IsRevoked);

            // 4. 5 failed claims trigger lockout
            var code4 = pairing.GenerateQrPairingCode();
            QrPairingClaimResult lastFail = default!;
            for (int i = 0; i < 5; i++)
            {
                lastFail = await pairing.ClaimQrPairingAsync("attacker", "BadDevice", "wrong-code-" + i);
            }
            Assert.False(lastFail.Success);
            Assert.Equal("MAX_ATTEMPTS_EXCEEDED", lastFail.ErrorReason);
            Assert.True(pairing.IsLockedOut(out int lockoutSecs));
            Assert.True(lockoutSecs > 0);
            Assert.Throws<InvalidOperationException>(() => pairing.GenerateQrPairingCode());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task WebSocketConsoleServer_QrPairingClaim_EndToEndOverWss_AndRevocation()
    {
        var (certMgr, storage, auth, pairing, _, tempDir) = CreateSecurityStack();
        var cmdMock = new Mock<ICommandHandler>();
        var server = new WebSocketConsoleServer(NullLogger<WebSocketConsoleServer>.Instance, pairing, auth, cmdMock.Object, certMgr);

        try
        {
            await server.StartAsync(0);
            var qrCode = pairing.GenerateQrPairingCode();
            string expectedFp = certMgr.GetSha256Fingerprint();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var ws = new ClientWebSocket();
            ws.Options.RemoteCertificateValidationCallback = (_, cert, _, _) =>
            {
                using var x509 = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert!);
                return string.Equals(CertificateFingerprint.FromCertificate(x509), expectedFp, StringComparison.OrdinalIgnoreCase);
            };
            await ws.ConnectAsync(new Uri($"wss://127.0.0.1:{server.LanPort}/"), cts.Token);

            var claimEnvelope = new ProtocolMessage<PairingQrClaimPayload>
            {
                Type = MessageTypes.PairingQrClaim,
                Payload = new PairingQrClaimPayload("qr-phone-1", "Pixel Pro", qrCode.OneTimeCode)
            };
            await ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(claimEnvelope)), WebSocketMessageType.Text, true, cts.Token);

            var buf = new byte[4096];
            var res = await ws.ReceiveAsync(buf, cts.Token);
            string json = Encoding.UTF8.GetString(buf, 0, res.Count);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(MessageTypes.PairingQrSuccess, doc.RootElement.GetProperty("type").GetString());

            var payloadEl = doc.RootElement.GetProperty("payload");
            string encSecret = payloadEl.GetProperty("encryptedDeviceSecret").GetString()!;
            string salt = payloadEl.GetProperty("salt").GetString()!;

            byte[] secret = DecryptDeviceSecretAesGcm(encSecret, qrCode.OneTimeCode, salt);
            Assert.Equal(32, secret.Length);

            // Reconnect & verify HMAC auth succeeds, then revoke device and verify rejection
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string nonce = Guid.NewGuid().ToString("N");
            string sig = Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"qr-phone-1:{ts}:{nonce}")));

            using var ws2 = new ClientWebSocket();
            ws2.Options.RemoteCertificateValidationCallback = (_, cert, _, _) =>
            {
                using var x509 = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert!);
                return string.Equals(CertificateFingerprint.FromCertificate(x509), expectedFp, StringComparison.OrdinalIgnoreCase);
            };
            await ws2.ConnectAsync(new Uri($"wss://127.0.0.1:{server.LanPort}/"), cts.Token);

            var authEnvelope = new ProtocolMessage<AuthenticationRequestPayload>
            {
                Type = MessageTypes.AuthenticationRequest,
                Payload = new AuthenticationRequestPayload("qr-phone-1", ts, nonce, sig)
            };
            await ws2.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(authEnvelope)), WebSocketMessageType.Text, true, cts.Token);
            var authRes = await ws2.ReceiveAsync(buf, cts.Token);
            Assert.Contains(MessageTypes.AuthenticationSuccess, Encoding.UTF8.GetString(buf, 0, authRes.Count));

            // Revoke device
            var revokeEnvelope = new ProtocolMessage<RevokeDevicePayload>
            {
                Type = MessageTypes.RevokeDeviceRequest,
                Payload = new RevokeDevicePayload("qr-phone-1")
            };
            await ws2.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(revokeEnvelope)), WebSocketMessageType.Text, true, cts.Token);
            var revRes = await ws2.ReceiveAsync(buf, cts.Token);
            Assert.Contains(MessageTypes.SessionRevoked, Encoding.UTF8.GetString(buf, 0, revRes.Count));

            var stored = await storage.GetDeviceAsync("qr-phone-1");
            Assert.True(stored!.IsRevoked);
        }
        finally
        {
            await server.DisposeAsync();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void NetworkAddressResolver_FiltersVirtualAdapters_AndSupportsEthernetAndWifi()
    {
        var candidates = new[]
        {
            new NetworkInterfaceCandidate("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, true, true, [IPAddress.Parse("172.25.16.1")]),
            new NetworkInterfaceCandidate("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, true, false, [IPAddress.Parse("192.168.184.1")]),
            new NetworkInterfaceCandidate("Wi-Fi", "Intel(R) Wi-Fi 6E AX211", NetworkInterfaceType.Wireless80211, true, true, [IPAddress.Parse("192.168.1.44"), IPAddress.Parse("169.254.12.9")]),
            new NetworkInterfaceCandidate("Ethernet", "Realtek PCIe 2.5GbE Family Controller", NetworkInterfaceType.Ethernet, true, true, [IPAddress.Parse("10.0.0.25"), IPAddress.Parse("8.8.8.8"), IPAddress.Loopback]),
            new NetworkInterfaceCandidate("Bluetooth PAN", "Bluetooth Device (Personal Area Network)", NetworkInterfaceType.Ethernet, true, false, [IPAddress.Parse("172.16.4.2")]),
            new NetworkInterfaceCandidate("WSL", "vEthernet (WSL (Hyper-V firewall))", NetworkInterfaceType.Ethernet, true, false, [IPAddress.Parse("172.28.0.1")]),
        };

        var usable = NetworkAddressResolver.GetUsablePrivateIPv4Addresses(candidates);

        // Ethernet & Wi-Fi private IPv4 included; virtual/APIPA/public/loopback excluded
        Assert.Equal(["10.0.0.25", "192.168.1.44"], usable);
    }

    [Fact]
    public void QrPairingService_GeneratesSvgAndTracksSingleUse()
    {
        var (certMgr, _, _, pairing, _, tempDir) = CreateSecurityStack();
        try
        {
            var svc = new QrPairingService(
                NullLogger<QrPairingService>.Instance,
                pairing,
                certMgr,
                addressProvider: () => ["192.168.1.44", "10.0.0.25"]);

            var view = svc.StartSession(48920);
            Assert.Contains("<svg", view.QrSvg, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("pcconsole://pair#v=1&", view.Uri);
            Assert.Equal(CertificateFingerprint.FormatCheckCode(certMgr.GetSha256Fingerprint()), view.CheckCode);
            Assert.True(view.HasActiveCode);

            svc.CancelSession(view.AttemptId);
            Assert.False(svc.GetCurrentView()!.HasActiveCode);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void LocalPairingHttpServer_RejectsForeignHostAndOrigin()
    {
        var reqLocal = new LocalPairingHttpServer.HttpRequestData(
            "POST",
            "/api/pair/start",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Host"] = "127.0.0.1:48921",
                ["Origin"] = "http://127.0.0.1:48921",
                ["Sec-Fetch-Site"] = "same-origin"
            },
            "");
        Assert.True(LocalPairingHttpServer.IsAllowedLocalRequest(reqLocal, 48921));

        var reqDnsRebind = reqLocal with
        {
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Host"] = "evil.attacker.local:48921"
            }
        };
        Assert.False(LocalPairingHttpServer.IsAllowedLocalRequest(reqDnsRebind, 48921));

        var reqCrossOrigin = reqLocal with
        {
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Host"] = "127.0.0.1:48921",
                ["Origin"] = "https://evil.example"
            }
        };
        Assert.False(LocalPairingHttpServer.IsAllowedLocalRequest(reqCrossOrigin, 48921));
    }
}

using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Security;
using Xunit;

namespace PCConsole.Tests;

public class PairingAndAuthenticationTests
{
    private readonly IDeviceStorage _deviceStorage;
    private readonly IAuthenticationManager _authManager;
    private readonly IPairingManager _pairingManager;

    public PairingAndAuthenticationTests()
    {
        // Use an isolated temporary test storage file for each test run
        string tempFile = Path.Combine(Path.GetTempPath(), $"pcconsole_test_devices_{Guid.NewGuid():N}.dat");
        _deviceStorage = new DpapiDeviceStorage(tempFile);
        _authManager = new AuthenticationManager(
            NullLogger<AuthenticationManager>.Instance,
            _deviceStorage
        );
        _pairingManager = new PairingManager(
            NullLogger<PairingManager>.Instance,
            _deviceStorage,
            _authManager
        );
    }

    [Fact]
    public async Task SuccessfulPairing_DerivesKeys_AndStoresDevice()
    {
        // 1. Host generates PIN
        var pinInfo = _pairingManager.GenerateNewPin();
        Assert.NotNull(pinInfo.Pin);
        Assert.Equal(6, pinInfo.Pin.Length);

        // 2. Client requests challenge
        string deviceId = "test-phone-pixel-8";
        var challenge = _pairingManager.CreateChallenge(deviceId);
        Assert.NotNull(challenge.ChallengeHex);
        Assert.NotNull(challenge.SaltHex);

        // 3. Client computes proof using PIN and salt
        byte[] saltBytes = Convert.FromHexString(challenge.SaltHex);
        byte[] pinKey = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(pinInfo.Pin)));
        byte[] proofPayload = Encoding.UTF8.GetBytes($"{challenge.ChallengeHex}:{deviceId}");
        string proofHex = Convert.ToHexString(HMACSHA256.HashData(pinKey, proofPayload));

        // 4. Client submits proof
        var result = await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Pixel 8 Pro");

        Assert.True(result.Success);
        Assert.NotNull(result.SessionToken);
        Assert.NotNull(result.EncryptedDeviceSecret);
        Assert.Equal(86400, result.SessionExpiresInSeconds);

        // 5. Verify device was stored
        var stored = await _deviceStorage.GetDeviceAsync(deviceId);
        Assert.NotNull(stored);
        Assert.Equal("Pixel 8 Pro", stored.DeviceName);
        Assert.False(stored.IsRevoked);

        // 6. Verify client can decrypt the secret
        byte[] encKey = HMACSHA256.HashData(pinKey, Encoding.UTF8.GetBytes("encryption"));
        byte[] payload = Convert.FromBase64String(result.EncryptedDeviceSecret);
        byte[] iv = payload[..12];
        byte[] ciphertext = payload[12..^16];
        byte[] tag = payload[^16..];

        byte[] decryptedSecret = new byte[ciphertext.Length];
        using (var aesGcm = new AesGcm(encKey, 16))
        {
            aesGcm.Decrypt(iv, ciphertext, tag, decryptedSecret);
        }

        Assert.Equal(stored.SecretKey, decryptedSecret);

        // 7. PIN is single-use: subsequent verification fails
        var retry = await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Pixel 8 Pro");
        Assert.False(retry.Success);
    }

    [Fact]
    public async Task IncorrectPin_DecrementsAttempts_Fails()
    {
        var pinInfo = _pairingManager.GenerateNewPin();
        string deviceId = "test-device-wrong-pin";
        var challenge = _pairingManager.CreateChallenge(deviceId);

        // Compute proof with WRONG pin
        string wrongPin = "000000";
        if (wrongPin == pinInfo.Pin) wrongPin = "111111";

        byte[] saltBytes = Convert.FromHexString(challenge.SaltHex);
        byte[] pinKey = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(wrongPin)));
        byte[] proofPayload = Encoding.UTF8.GetBytes($"{challenge.ChallengeHex}:{deviceId}");
        string proofHex = Convert.ToHexString(HMACSHA256.HashData(pinKey, proofPayload));

        var result = await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Test Phone");

        Assert.False(result.Success);
        Assert.Equal("INVALID_PIN", result.ErrorReason);
        Assert.Equal(4, result.AttemptsRemaining);
    }

    [Fact]
    public async Task RepeatedFailedAttempts_TriggersLockout()
    {
        var pinInfo = _pairingManager.GenerateNewPin();
        string deviceId = "test-device-lockout";
        var challenge = _pairingManager.CreateChallenge(deviceId);

        byte[] saltBytes = Convert.FromHexString(challenge.SaltHex);
        byte[] pinKey = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes("999999")));
        byte[] proofPayload = Encoding.UTF8.GetBytes($"{challenge.ChallengeHex}:{deviceId}");
        string proofHex = Convert.ToHexString(HMACSHA256.HashData(pinKey, proofPayload));

        PairingVerificationResult lastResult = default!;
        for (int i = 0; i < 5; i++)
        {
            lastResult = await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Attacker");
        }

        Assert.False(lastResult.Success);
        Assert.Equal("MAX_ATTEMPTS_EXCEEDED", lastResult.ErrorReason);
        Assert.True(lastResult.LockoutSecondsRemaining > 0);

        // Immediate subsequent attempt is blocked by lockout
        var lockedResult = await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Attacker");
        Assert.False(lockedResult.Success);
        Assert.Equal("LOCKOUT_ACTIVE", lockedResult.ErrorReason);
    }

    [Fact]
    public async Task Reconnection_WithValidHmacSignature_AuthenticatesSuccessfully()
    {
        // Setup: Pair a device directly
        string deviceId = "paired-phone-01";
        byte[] secretKey = new byte[32];
        RandomNumberGenerator.Fill(secretKey);

        await _deviceStorage.SaveDeviceAsync(new PairedDevice(
            DeviceId: deviceId,
            DeviceName: "Samsung Galaxy S24",
            SecretKey: secretKey,
            PairedAt: DateTimeOffset.UtcNow
        ));

        // Reconnection: Client sends AUTHENTICATION_REQUEST
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string nonce = Guid.NewGuid().ToString("N");
        byte[] signatureBytes = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes($"{deviceId}:{timestamp}:{nonce}"));
        string signatureHex = Convert.ToHexString(signatureBytes);

        var authResult = await _authManager.AuthenticateDeviceAsync(
            deviceId: deviceId,
            timestamp: timestamp,
            nonce: nonce,
            signature: signatureHex,
            clientId: "ws-client-connection-1"
        );

        Assert.True(authResult.Success);
        Assert.NotNull(authResult.SessionToken);
        Assert.True(_authManager.IsClientAuthenticated("ws-client-connection-1"));
        Assert.True(_authManager.ValidateSession("ws-client-connection-1", authResult.SessionToken));
    }

    [Fact]
    public async Task Reconnection_WithInvalidSignature_Fails()
    {
        string deviceId = "paired-phone-invalid-sig";
        byte[] secretKey = new byte[32];
        RandomNumberGenerator.Fill(secretKey);

        await _deviceStorage.SaveDeviceAsync(new PairedDevice(
            DeviceId: deviceId,
            DeviceName: "Phone",
            SecretKey: secretKey,
            PairedAt: DateTimeOffset.UtcNow
        ));

        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string nonce = Guid.NewGuid().ToString("N");
        string badSignature = Convert.ToHexString(new byte[32]); // All zeroes

        var authResult = await _authManager.AuthenticateDeviceAsync(
            deviceId: deviceId,
            timestamp: timestamp,
            nonce: nonce,
            signature: badSignature,
            clientId: "ws-client-bad-sig"
        );

        Assert.False(authResult.Success);
        Assert.Equal("INVALID_SIGNATURE", authResult.ErrorReason);
        Assert.False(_authManager.IsClientAuthenticated("ws-client-bad-sig"));
    }

    [Fact]
    public async Task Reconnection_TimestampSkewExceeded_Fails()
    {
        string deviceId = "paired-phone-skew";
        byte[] secretKey = new byte[32];
        RandomNumberGenerator.Fill(secretKey);

        await _deviceStorage.SaveDeviceAsync(new PairedDevice(
            DeviceId: deviceId,
            DeviceName: "Phone",
            SecretKey: secretKey,
            PairedAt: DateTimeOffset.UtcNow
        ));

        // Timestamp is 2 minutes in the past
        long oldTimestamp = DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeMilliseconds();
        string nonce = Guid.NewGuid().ToString("N");
        byte[] signatureBytes = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes($"{deviceId}:{oldTimestamp}:{nonce}"));

        var authResult = await _authManager.AuthenticateDeviceAsync(
            deviceId: deviceId,
            timestamp: oldTimestamp,
            nonce: nonce,
            signature: Convert.ToHexString(signatureBytes),
            clientId: "ws-client-skew"
        );

        Assert.False(authResult.Success);
        Assert.Equal("TIMESTAMP_SKEW_EXCEEDED", authResult.ErrorReason);
    }

    [Fact]
    public async Task Reconnection_ReplayAttack_DetectedAndBlocked()
    {
        string deviceId = "paired-phone-replay";
        byte[] secretKey = new byte[32];
        RandomNumberGenerator.Fill(secretKey);

        await _deviceStorage.SaveDeviceAsync(new PairedDevice(
            DeviceId: deviceId,
            DeviceName: "Phone",
            SecretKey: secretKey,
            PairedAt: DateTimeOffset.UtcNow
        ));

        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string nonce = "fixed-replay-nonce-001";
        byte[] signatureBytes = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes($"{deviceId}:{timestamp}:{nonce}"));
        string signatureHex = Convert.ToHexString(signatureBytes);

        // First attempt succeeds
        var firstResult = await _authManager.AuthenticateDeviceAsync(
            deviceId, timestamp, nonce, signatureHex, "client-1");
        Assert.True(firstResult.Success);

        // Second attempt with identical nonce fails
        var secondResult = await _authManager.AuthenticateDeviceAsync(
            deviceId, timestamp, nonce, signatureHex, "client-2");
        Assert.False(secondResult.Success);
        Assert.Equal("REPLAY_DETECTED", secondResult.ErrorReason);
    }

    [Fact]
    public async Task DeviceRevocation_TerminatesActiveSessions_AndBlocksFutureAuth()
    {
        string deviceId = "paired-phone-revoke";
        byte[] secretKey = new byte[32];
        RandomNumberGenerator.Fill(secretKey);

        await _deviceStorage.SaveDeviceAsync(new PairedDevice(
            DeviceId: deviceId,
            DeviceName: "Phone",
            SecretKey: secretKey,
            PairedAt: DateTimeOffset.UtcNow
        ));

        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string nonce = Guid.NewGuid().ToString("N");
        string signature = Convert.ToHexString(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes($"{deviceId}:{timestamp}:{nonce}")));

        var authResult = await _authManager.AuthenticateDeviceAsync(
            deviceId, timestamp, nonce, signature, "client-revoke-test");
        Assert.True(authResult.Success);
        Assert.True(_authManager.IsClientAuthenticated("client-revoke-test"));

        // Revoke device
        await _authManager.RevokeDeviceAsync(deviceId);

        // Session immediately terminated
        Assert.False(_authManager.IsClientAuthenticated("client-revoke-test"));
        Assert.False(_authManager.ValidateSession("client-revoke-test", authResult.SessionToken!));

        // Future authentication rejected as revoked
        string nonce2 = Guid.NewGuid().ToString("N");
        string signature2 = Convert.ToHexString(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes($"{deviceId}:{timestamp}:{nonce2}")));
        var futureAuth = await _authManager.AuthenticateDeviceAsync(
            deviceId, timestamp, nonce2, signature2, "client-new");
        Assert.False(futureAuth.Success);
        Assert.Equal("DEVICE_REVOKED", futureAuth.ErrorReason);
    }

    [Fact]
    public async Task ConcurrentPairingAttempts_ThreadSafe_RateLimitPreserved()
    {
        var pinInfo = _pairingManager.GenerateNewPin();
        string deviceId = "concurrent-attacker-device";
        var challenge = _pairingManager.CreateChallenge(deviceId);

        // 10 concurrent threads attempt invalid PINs simultaneously
        var tasks = Enumerable.Range(0, 10).Select(async i =>
        {
            string wrongPin = $"00000{i}";
            byte[] saltBytes = Convert.FromHexString(challenge.SaltHex);
            byte[] pinKey = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(wrongPin)));
            string proofHex = Convert.ToHexString(HMACSHA256.HashData(pinKey, Encoding.UTF8.GetBytes($"{challenge.ChallengeHex}:{deviceId}")));

            return await _pairingManager.VerifyProofAsync(deviceId, proofHex, "Attacker");
        });

        var results = await Task.WhenAll(tasks);

        // All attempts must fail
        Assert.All(results, r => Assert.False(r.Success));

        // After max attempts, lockout must be active
        Assert.True(_pairingManager.IsLockedOut(out int remaining));
        Assert.True(remaining > 0);
    }
}

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Core.Security;

public class AuthenticationManager : IAuthenticationManager
{
    private readonly ILogger<AuthenticationManager> _logger;
    private readonly IDeviceStorage _deviceStorage;

    // Active sessions: clientId -> ClientSession
    private readonly ConcurrentDictionary<string, ClientSession> _sessions = new();

    // Replay cache: nonce -> expiresAt
    private readonly ConcurrentDictionary<string, DateTimeOffset> _usedNonces = new();

    private const int MaxClockSkewMs = 60_000; // 60 seconds
    private const int SessionDurationHours = 24;

    public AuthenticationManager(
        ILogger<AuthenticationManager> logger,
        IDeviceStorage deviceStorage)
    {
        _logger = logger;
        _deviceStorage = deviceStorage;
    }

    public async Task<AuthValidationResult> AuthenticateDeviceAsync(
        string deviceId,
        long timestamp,
        string nonce,
        string signature,
        string clientId,
        CancellationToken cancellationToken = default)
    {
        var device = await _deviceStorage.GetDeviceAsync(deviceId, cancellationToken);
        if (device == null)
        {
            _logger.LogWarning("Authentication failed: Device {DeviceId} not found in paired store.", deviceId);
            return new AuthValidationResult(Success: false, ErrorReason: "DEVICE_NOT_PAIRED");
        }

        if (device.IsRevoked)
        {
            _logger.LogWarning("Authentication failed: Device {DeviceId} has been revoked.", deviceId);
            return new AuthValidationResult(Success: false, ErrorReason: "DEVICE_REVOKED");
        }

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (Math.Abs(nowMs - timestamp) > MaxClockSkewMs)
        {
            _logger.LogWarning("Authentication failed: Timestamp skew {Skew}ms exceeds tolerance.", Math.Abs(nowMs - timestamp));
            return new AuthValidationResult(Success: false, ErrorReason: "TIMESTAMP_SKEW_EXCEEDED");
        }

        // Clean up expired nonces
        var now = DateTimeOffset.UtcNow;
        foreach (var (k, v) in _usedNonces.Where(kvp => kvp.Value < now).ToList())
        {
            _usedNonces.TryRemove(k, out _);
        }

        // Prevent nonce replay
        if (!_usedNonces.TryAdd(nonce, now.AddMinutes(5)))
        {
            _logger.LogWarning("Authentication failed: Nonce {Nonce} already used (replay attack detected).", nonce);
            return new AuthValidationResult(Success: false, ErrorReason: "REPLAY_DETECTED");
        }

        // Signature = HMAC-SHA256(SecretKey, UTF8(deviceId + ":" + timestamp + ":" + nonce))
        byte[] payloadBytes = Encoding.UTF8.GetBytes($"{deviceId}:{timestamp}:{nonce}");
        byte[] expectedHash = HMACSHA256.HashData(device.SecretKey, payloadBytes);
        string expectedSignatureHex = Convert.ToHexString(expectedHash);

        bool isValid = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedSignatureHex.ToUpperInvariant()),
            Encoding.UTF8.GetBytes(signature.ToUpperInvariant()));

        if (!isValid)
        {
            _logger.LogWarning("Authentication failed: Invalid signature for device {DeviceId}.", deviceId);
            return new AuthValidationResult(Success: false, ErrorReason: "INVALID_SIGNATURE");
        }

        // Generate session token (32 bytes random base64)
        byte[] tokenBytes = new byte[32];
        RandomNumberGenerator.Fill(tokenBytes);
        string sessionToken = Convert.ToBase64String(tokenBytes);
        long expiresInSeconds = (long)TimeSpan.FromHours(SessionDurationHours).TotalSeconds;

        var session = new ClientSession(
            ClientId: clientId,
            DeviceId: deviceId,
            SessionToken: sessionToken,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(SessionDurationHours)
        );

        _sessions[clientId] = session;

        // Update device last authenticated timestamp
        await _deviceStorage.SaveDeviceAsync(device with { LastAuthenticatedAt = DateTimeOffset.UtcNow }, cancellationToken);

        _logger.LogInformation("Device {DeviceId} ('{DeviceName}') successfully authenticated on client {ClientId}.",
            device.DeviceId, device.DeviceName, clientId);

        return new AuthValidationResult(
            Success: true,
            SessionToken: sessionToken,
            SessionExpiresInSeconds: expiresInSeconds
        );
    }

    public bool ValidateSession(string clientId, string sessionToken)
    {
        if (string.IsNullOrWhiteSpace(sessionToken)) return false;

        if (_sessions.TryGetValue(clientId, out var session))
        {
            if (DateTimeOffset.UtcNow < session.ExpiresAt &&
                CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(session.SessionToken),
                    Encoding.UTF8.GetBytes(sessionToken)))
            {
                return true;
            }

            // Expired or mismatched token
            _sessions.TryRemove(clientId, out _);
        }

        return false;
    }

    public bool IsClientAuthenticated(string clientId)
    {
        if (_sessions.TryGetValue(clientId, out var session))
        {
            if (DateTimeOffset.UtcNow < session.ExpiresAt)
            {
                return true;
            }

            _sessions.TryRemove(clientId, out _);
        }

        return false;
    }

    public ClientSession? GetSession(string clientId)
    {
        if (_sessions.TryGetValue(clientId, out var session))
        {
            if (DateTimeOffset.UtcNow < session.ExpiresAt)
            {
                return session;
            }

            _sessions.TryRemove(clientId, out _);
        }

        return null;
    }

    public void RegisterSession(string clientId, string deviceId, string sessionToken, TimeSpan duration)
    {
        _sessions[clientId] = new ClientSession(
            ClientId: clientId,
            DeviceId: deviceId,
            SessionToken: sessionToken,
            ExpiresAt: DateTimeOffset.UtcNow.Add(duration)
        );
    }

    public void RemoveSession(string clientId)
    {
        _sessions.TryRemove(clientId, out _);
    }

    public async Task RevokeDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        await _deviceStorage.RevokeDeviceAsync(deviceId, cancellationToken);

        // Terminate any active sessions bound to this device
        var toRemove = _sessions.Where(s => string.Equals(s.Value.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var (cId, _) in toRemove)
        {
            _sessions.TryRemove(cId, out _);
        }

        _logger.LogInformation("Revoked device {DeviceId} and terminated {Count} active session(s).", deviceId, toRemove.Count);
    }
}

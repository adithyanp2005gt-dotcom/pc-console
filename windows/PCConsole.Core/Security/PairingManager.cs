using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Core.Security;

public class PairingManager : IPairingManager
{
    private readonly ILogger<PairingManager> _logger;
    private readonly IDeviceStorage _deviceStorage;
    private readonly IAuthenticationManager _authManager;
    private readonly Func<DateTimeOffset> _utcNow;

    private readonly object _lock = new();

    // Active PIN state
    private string? _activePin;
    private DateTimeOffset _pinExpiresAt = DateTimeOffset.MinValue;
    private int _failedAttempts;
    private DateTimeOffset _lockedOutUntil = DateTimeOffset.MinValue;

    // Active QR pairing one-time code state
    private byte[]? _activeQrCodeBytes;
    private DateTimeOffset _qrExpiresAt = DateTimeOffset.MinValue;
    private long _qrAttemptId;
    private int _qrClaimsCount;

    private const int MaxAttemptsPerWindow = 5;
    private const int PinValiditySeconds = 60;
    private const int QrValiditySeconds = 300; // 5 minutes
    private const int LockoutDurationSeconds = 300; // 5 minutes

    // Active challenges: deviceId -> (challenge, salt, expiresAt)
    private readonly Dictionary<string, (byte[] Challenge, byte[] Salt, DateTimeOffset ExpiresAt)> _challenges = new(StringComparer.OrdinalIgnoreCase);

    public PairingManager(
        ILogger<PairingManager> logger,
        IDeviceStorage deviceStorage,
        IAuthenticationManager authManager,
        Func<DateTimeOffset>? utcNow = null)
    {
        _logger = logger;
        _deviceStorage = deviceStorage;
        _authManager = authManager;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public ActivePinInfo GenerateNewPin()
    {
        lock (_lock)
        {
            if (IsLockedOutInternal(out int remaining))
            {
                throw new InvalidOperationException($"Pairing is temporarily locked out. Please try again in {remaining} seconds.");
            }

            // Cryptographically secure 6-digit PIN
            int pinNumber = RandomNumberGenerator.GetInt32(100000, 1000000);
            _activePin = pinNumber.ToString();
            _pinExpiresAt = _utcNow().AddSeconds(PinValiditySeconds);
            _failedAttempts = 0;
            _challenges.Clear();

            // Security: Never log the actual PIN!
            _logger.LogInformation("Generated new pairing PIN. Expires in {Seconds}s.", PinValiditySeconds);

            return new ActivePinInfo(_activePin, _pinExpiresAt);
        }
    }

    public ActivePinInfo? GetActivePinInfo()
    {
        lock (_lock)
        {
            if (_activePin == null || _utcNow() > _pinExpiresAt)
            {
                _activePin = null;
                return null;
            }

            return new ActivePinInfo(_activePin, _pinExpiresAt);
        }
    }

    public bool IsLockedOut(out int lockoutSecondsRemaining)
    {
        lock (_lock)
        {
            return IsLockedOutInternal(out lockoutSecondsRemaining);
        }
    }

    private bool IsLockedOutInternal(out int lockoutSecondsRemaining)
    {
        var now = _utcNow();
        if (now < _lockedOutUntil)
        {
            lockoutSecondsRemaining = (int)Math.Ceiling((_lockedOutUntil - now).TotalSeconds);
            return true;
        }

        lockoutSecondsRemaining = 0;
        return false;
    }

    public PairingChallengeResult CreateChallenge(string deviceId)
    {
        lock (_lock)
        {
            // 32-byte challenge, 16-byte salt
            byte[] challenge = new byte[32];
            byte[] salt = new byte[16];
            RandomNumberGenerator.Fill(challenge);
            RandomNumberGenerator.Fill(salt);

            var expiresAt = _utcNow().AddSeconds(PinValiditySeconds);
            _challenges[deviceId] = (challenge, salt, expiresAt);

            return new PairingChallengeResult(
                ChallengeHex: Convert.ToHexString(challenge),
                SaltHex: Convert.ToHexString(salt),
                ExpiresInSeconds: PinValiditySeconds
            );
        }
    }

    public async Task<PairingVerificationResult> VerifyProofAsync(
        string deviceId,
        string proof,
        string deviceName,
        CancellationToken cancellationToken = default)
    {
        string? activePin;
        byte[] challengeBytes;
        byte[] saltBytes;

        lock (_lock)
        {
            if (IsLockedOutInternal(out int lockoutSecs))
            {
                _logger.LogWarning("Pairing attempt blocked: lockout active for device {DeviceId}.", deviceId);
                return new PairingVerificationResult(
                    Success: false,
                    ErrorReason: "LOCKOUT_ACTIVE",
                    AttemptsRemaining: 0,
                    LockoutSecondsRemaining: lockoutSecs
                );
            }

            if (_activePin == null || _utcNow() > _pinExpiresAt)
            {
                _activePin = null;
                _logger.LogWarning("Pairing attempt failed: PIN expired or inactive.");
                return new PairingVerificationResult(
                    Success: false,
                    ErrorReason: "PIN_EXPIRED",
                    AttemptsRemaining: Math.Max(0, MaxAttemptsPerWindow - _failedAttempts)
                );
            }

            if (!_challenges.TryGetValue(deviceId, out var challengeInfo) || _utcNow() > challengeInfo.ExpiresAt)
            {
                _challenges.Remove(deviceId);
                _logger.LogWarning("Pairing attempt failed: Challenge expired or not found for device {DeviceId}.", deviceId);
                return new PairingVerificationResult(
                    Success: false,
                    ErrorReason: "CHALLENGE_EXPIRED",
                    AttemptsRemaining: Math.Max(0, MaxAttemptsPerWindow - _failedAttempts)
                );
            }

            activePin = _activePin;
            challengeBytes = challengeInfo.Challenge;
            saltBytes = challengeInfo.Salt;
        }

        // Compute expected proof using HMAC-SHA256
        // pinKey = SHA256(HMAC-SHA256(salt, UTF8(PIN)))
        byte[] pinKey = SHA256.HashData(
            HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(activePin)));

        // proof = HMAC-SHA256(pinKey, UTF8(challengeHex + ":" + deviceId))
        string challengeHex = Convert.ToHexString(challengeBytes);
        byte[] proofPayload = Encoding.UTF8.GetBytes($"{challengeHex}:{deviceId}");
        byte[] expectedProofBytes = HMACSHA256.HashData(pinKey, proofPayload);
        string expectedProofHex = Convert.ToHexString(expectedProofBytes);

        bool isValid = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedProofHex.ToUpperInvariant()),
            Encoding.UTF8.GetBytes(proof.ToUpperInvariant()));

        lock (_lock)
        {
            if (!isValid)
            {
                _failedAttempts++;
                int remaining = MaxAttemptsPerWindow - _failedAttempts;

                if (_failedAttempts >= MaxAttemptsPerWindow)
                {
                    _lockedOutUntil = _utcNow().AddSeconds(LockoutDurationSeconds);
                    _activePin = null;
                    _activeQrCodeBytes = null;
                    _challenges.Clear();
                    _logger.LogWarning("Pairing locked out for {Seconds}s after {Attempts} failed attempts.",
                        LockoutDurationSeconds, _failedAttempts);

                    return new PairingVerificationResult(
                        Success: false,
                        ErrorReason: "MAX_ATTEMPTS_EXCEEDED",
                        AttemptsRemaining: 0,
                        LockoutSecondsRemaining: LockoutDurationSeconds
                    );
                }

                _logger.LogWarning("Pairing verification failed. Attempts remaining: {Remaining}", remaining);
                return new PairingVerificationResult(
                    Success: false,
                    ErrorReason: "INVALID_PIN",
                    AttemptsRemaining: remaining
                );
            }

            // PIN is single-use: invalidate immediately upon success
            _activePin = null;
            _failedAttempts = 0;
            _challenges.Remove(deviceId);

            try
            {
                var pinPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCConsole", "active_pin.txt");
                if (File.Exists(pinPath)) File.Delete(pinPath);
            }
            catch { }
        }

        var (encryptedSecretBase64, sessionToken, sessionExpiresSeconds) =
            await CreateDeviceAndEncryptSecretAsync(deviceId, deviceName, pinKey, cancellationToken);

        return new PairingVerificationResult(
            Success: true,
            SessionToken: sessionToken,
            EncryptedDeviceSecret: encryptedSecretBase64,
            SessionExpiresInSeconds: sessionExpiresSeconds
        );
    }

    public QrPairingCodeInfo GenerateQrPairingCode()
    {
        lock (_lock)
        {
            if (IsLockedOutInternal(out int remaining))
            {
                throw new InvalidOperationException($"Pairing is temporarily locked out. Please try again in {remaining} seconds.");
            }

            byte[] randomBytes = RandomNumberGenerator.GetBytes(16);
            string code = Convert.ToBase64String(randomBytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

            _activeQrCodeBytes = Encoding.UTF8.GetBytes(code);
            _qrExpiresAt = _utcNow().AddSeconds(QrValiditySeconds);
            _failedAttempts = 0;
            _qrAttemptId++;

            // Security: Never log the pairing code or QR URI!
            _logger.LogInformation("Generated QR one-time pairing attempt #{AttemptId} (expires in {Seconds}s).", _qrAttemptId, QrValiditySeconds);

            return new QrPairingCodeInfo(code, _qrExpiresAt, _qrAttemptId);
        }
    }

    public QrPairingStatusInfo GetQrPairingStatus()
    {
        lock (_lock)
        {
            bool lockedOut = IsLockedOutInternal(out int lockoutSecs);
            if (_activeQrCodeBytes != null && _utcNow() > _qrExpiresAt)
            {
                _activeQrCodeBytes = null;
            }

            return new QrPairingStatusInfo(
                HasActiveCode: _activeQrCodeBytes != null,
                ExpiresAt: _activeQrCodeBytes != null ? _qrExpiresAt : null,
                AttemptId: _qrAttemptId,
                ClaimsCount: _qrClaimsCount,
                IsLockedOut: lockedOut,
                LockoutSecondsRemaining: lockoutSecs
            );
        }
    }

    public void CancelQrPairingCode(long attemptId)
    {
        lock (_lock)
        {
            if (attemptId == _qrAttemptId)
            {
                _activeQrCodeBytes = null;
                _logger.LogInformation("Cancelled active QR pairing attempt #{AttemptId}.", attemptId);
            }
        }
    }

    public async Task<QrPairingClaimResult> ClaimQrPairingAsync(
        string deviceId,
        string deviceName,
        string oneTimeCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return new QrPairingClaimResult(Success: false, ErrorReason: "DEVICE_ID_REQUIRED");
        }

        lock (_lock)
        {
            if (IsLockedOutInternal(out int lockoutSecs))
            {
                _logger.LogWarning("QR pairing attempt blocked: lockout active for device {DeviceId}.", deviceId);
                return new QrPairingClaimResult(
                    Success: false,
                    ErrorReason: "LOCKOUT_ACTIVE",
                    AttemptsRemaining: 0,
                    LockoutSecondsRemaining: lockoutSecs
                );
            }

            if (_activeQrCodeBytes == null || _utcNow() > _qrExpiresAt)
            {
                _activeQrCodeBytes = null;
                _logger.LogWarning("QR pairing claim rejected: no active or unexpired QR pairing code.");
                return new QrPairingClaimResult(
                    Success: false,
                    ErrorReason: "QR_CODE_EXPIRED",
                    AttemptsRemaining: Math.Max(0, MaxAttemptsPerWindow - _failedAttempts)
                );
            }

            byte[] candidateBytes = string.IsNullOrEmpty(oneTimeCode)
                ? Array.Empty<byte>()
                : Encoding.UTF8.GetBytes(oneTimeCode.Trim());

            bool matches = candidateBytes.Length == _activeQrCodeBytes.Length &&
                           CryptographicOperations.FixedTimeEquals(candidateBytes, _activeQrCodeBytes);

            if (!matches)
            {
                _failedAttempts++;
                int remaining = MaxAttemptsPerWindow - _failedAttempts;
                if (_failedAttempts >= MaxAttemptsPerWindow)
                {
                    _lockedOutUntil = _utcNow().AddSeconds(LockoutDurationSeconds);
                    _activeQrCodeBytes = null;
                    _activePin = null;
                    _challenges.Clear();
                    _logger.LogWarning("QR pairing locked out for {Seconds}s after {Attempts} failed attempts.",
                        LockoutDurationSeconds, _failedAttempts);
                    return new QrPairingClaimResult(
                        Success: false,
                        ErrorReason: "MAX_ATTEMPTS_EXCEEDED",
                        AttemptsRemaining: 0,
                        LockoutSecondsRemaining: LockoutDurationSeconds
                    );
                }

                _logger.LogWarning("QR pairing claim rejected (invalid code). Attempts remaining: {Remaining}", remaining);
                return new QrPairingClaimResult(
                    Success: false,
                    ErrorReason: "INVALID_QR_CODE",
                    AttemptsRemaining: remaining
                );
            }

            // Single-use: consume the active QR pairing code immediately
            _activeQrCodeBytes = null;
            _failedAttempts = 0;
            _qrClaimsCount++;
        }

        byte[] saltBytes = new byte[16];
        RandomNumberGenerator.Fill(saltBytes);
        byte[] codeKey = SHA256.HashData(HMACSHA256.HashData(saltBytes, Encoding.UTF8.GetBytes(oneTimeCode.Trim())));

        var (encryptedSecretBase64, sessionToken, sessionExpiresSeconds) =
            await CreateDeviceAndEncryptSecretAsync(deviceId, string.IsNullOrWhiteSpace(deviceName) ? "Android Device" : deviceName, codeKey, cancellationToken);

        return new QrPairingClaimResult(
            Success: true,
            SessionToken: sessionToken,
            EncryptedDeviceSecret: encryptedSecretBase64,
            SaltHex: Convert.ToHexString(saltBytes),
            SessionExpiresInSeconds: sessionExpiresSeconds
        );
    }

    private async Task<(string EncryptedSecretBase64, string SessionToken, long SessionExpiresInSeconds)> CreateDeviceAndEncryptSecretAsync(
        string deviceId,
        string deviceName,
        byte[] keyMaterial,
        CancellationToken cancellationToken)
    {
        // Generate permanent device secret (32 bytes)
        byte[] deviceSecret = new byte[32];
        RandomNumberGenerator.Fill(deviceSecret);

        // Persist paired device record securely
        var now = _utcNow();
        var pairedDevice = new PairedDevice(
            DeviceId: deviceId,
            DeviceName: deviceName,
            SecretKey: deviceSecret,
            PairedAt: now,
            LastAuthenticatedAt: now,
            IsRevoked: false
        );

        await _deviceStorage.SaveDeviceAsync(pairedDevice, cancellationToken);
        _logger.LogInformation("Successfully paired device '{Name}' ({Id}).", deviceName, deviceId);

        // Derive AES encryption key: encryptionKey = HMAC-SHA256(keyMaterial, "encryption")
        byte[] encKey = HMACSHA256.HashData(keyMaterial, Encoding.UTF8.GetBytes("encryption"));

        // Encrypt deviceSecret using AES-256-GCM
        byte[] iv = new byte[12];
        RandomNumberGenerator.Fill(iv);
        byte[] ciphertext = new byte[deviceSecret.Length];
        byte[] tag = new byte[16];

        using (var aesGcm = new AesGcm(encKey, tagSizeInBytes: 16))
        {
            aesGcm.Encrypt(iv, deviceSecret, ciphertext, tag);
        }

        // Format: Base64(iv[12] + ciphertext[32] + tag[16])
        byte[] payload = new byte[iv.Length + ciphertext.Length + tag.Length];
        Buffer.BlockCopy(iv, 0, payload, 0, iv.Length);
        Buffer.BlockCopy(ciphertext, 0, payload, iv.Length, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, payload, iv.Length + ciphertext.Length, tag.Length);
        string encryptedSecretBase64 = Convert.ToBase64String(payload);

        // Generate session token (32 bytes base64)
        byte[] sessionBytes = new byte[32];
        RandomNumberGenerator.Fill(sessionBytes);
        string sessionToken = Convert.ToBase64String(sessionBytes);
        long sessionExpiresSeconds = 86400; // 24 hours

        return (encryptedSecretBase64, sessionToken, sessionExpiresSeconds);
    }

    public void InvalidatePin()
    {
        lock (_lock)
        {
            _activePin = null;
            _activeQrCodeBytes = null;
            _challenges.Clear();
            _logger.LogInformation("Pairing PIN and active QR codes manually invalidated.");
        }
    }
}

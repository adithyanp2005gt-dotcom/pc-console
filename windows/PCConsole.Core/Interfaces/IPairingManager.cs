namespace PCConsole.Core.Interfaces;

public record ActivePinInfo(
    string Pin,
    DateTimeOffset ExpiresAt
);

public record PairingChallengeResult(
    string ChallengeHex,
    string SaltHex,
    int ExpiresInSeconds
);

public record PairingVerificationResult(
    bool Success,
    string? ErrorReason = null,
    string? SessionToken = null,
    string? EncryptedDeviceSecret = null,
    long SessionExpiresInSeconds = 0,
    int AttemptsRemaining = 5,
    int LockoutSecondsRemaining = 0
);

public record QrPairingCodeInfo(
    string OneTimeCode,
    DateTimeOffset ExpiresAt,
    long AttemptId
);

public record QrPairingStatusInfo(
    bool HasActiveCode,
    DateTimeOffset? ExpiresAt,
    long AttemptId,
    int ClaimsCount,
    bool IsLockedOut,
    int LockoutSecondsRemaining
);

public record QrPairingClaimResult(
    bool Success,
    string? ErrorReason = null,
    string? SessionToken = null,
    string? EncryptedDeviceSecret = null,
    string? SaltHex = null,
    long SessionExpiresInSeconds = 0,
    int AttemptsRemaining = 5,
    int LockoutSecondsRemaining = 0
);

public interface IPairingManager
{
    ActivePinInfo GenerateNewPin();
    ActivePinInfo? GetActivePinInfo();
    bool IsLockedOut(out int lockoutSecondsRemaining);
    PairingChallengeResult CreateChallenge(string deviceId);
    Task<PairingVerificationResult> VerifyProofAsync(string deviceId, string proof, string deviceName, CancellationToken cancellationToken = default);
    void InvalidatePin();

    QrPairingCodeInfo GenerateQrPairingCode();
    QrPairingStatusInfo GetQrPairingStatus();
    void CancelQrPairingCode(long attemptId);
    Task<QrPairingClaimResult> ClaimQrPairingAsync(string deviceId, string deviceName, string oneTimeCode, CancellationToken cancellationToken = default);
}

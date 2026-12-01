namespace PCConsole.Core.Interfaces;

public record AuthValidationResult(
    bool Success,
    string? ErrorReason = null,
    string? SessionToken = null,
    long SessionExpiresInSeconds = 0
);

public record ClientSession(
    string ClientId,
    string DeviceId,
    string SessionToken,
    DateTimeOffset ExpiresAt
);

public interface IAuthenticationManager
{
    Task<AuthValidationResult> AuthenticateDeviceAsync(string deviceId, long timestamp, string nonce, string signature, string clientId, CancellationToken cancellationToken = default);
    bool ValidateSession(string clientId, string sessionToken);
    bool IsClientAuthenticated(string clientId);
    ClientSession? GetSession(string clientId);
    void RegisterSession(string clientId, string deviceId, string sessionToken, TimeSpan duration);
    void RemoveSession(string clientId);
    Task RevokeDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
}

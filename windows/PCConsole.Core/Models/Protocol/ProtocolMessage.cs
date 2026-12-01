using System.Text.Json.Serialization;

namespace PCConsole.Core.Models.Protocol;

public class ProtocolMessage<T>
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0";

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonPropertyName("payload")]
    public T Payload { get; set; } = default!;
}

public static class MessageTypes
{
    public const string HandshakeRequest = "HANDSHAKE_REQUEST";
    public const string HandshakeResponse = "HANDSHAKE_RESPONSE";
    public const string PairingRequest = "PAIRING_REQUEST";
    public const string PairingChallenge = "PAIRING_CHALLENGE";
    public const string PairingVerify = "PAIRING_VERIFY";
    public const string PairingQrClaim = "PAIRING_QR_CLAIM";
    public const string PairingQrSuccess = "PAIRING_QR_SUCCESS";
    public const string PairingSuccess = "PAIRING_SUCCESS";
    public const string PairingFailed = "PAIRING_FAILED";
    public const string AuthenticationRequest = "AUTHENTICATION_REQUEST";
    public const string AuthenticationSuccess = "AUTHENTICATION_SUCCESS";
    public const string AuthenticationFailed = "AUTHENTICATION_FAILED";
    public const string SessionRevoked = "SESSION_REVOKED";
    public const string RevokeDeviceRequest = "REVOKE_DEVICE_REQUEST";
    public const string MetricsSubscription = "METRICS_SUBSCRIPTION";
    public const string MetricsUpdate = "METRICS_UPDATE";
    public const string ProcessListRequest = "PROCESS_LIST_REQUEST";
    public const string ProcessListResponse = "PROCESS_LIST_RESPONSE";
    public const string ProcessKillCommand = "PROCESS_KILL_COMMAND";
    public const string ProcessKillResponse = "PROCESS_KILL_RESPONSE";
    public const string PowerAction = "POWER_ACTION";
    public const string LockPc = "LOCK_PC";
    public const string SetVolume = "SET_VOLUME";
    public const string GetVolume = "GET_VOLUME";
    public const string SetBrightness = "SET_BRIGHTNESS";
    public const string GetBrightness = "GET_BRIGHTNESS";
    public const string ApplicationLaunch = "APPLICATION_LAUNCH";
    public const string CommandSuccess = "COMMAND_SUCCESS";
    public const string CommandFailed = "COMMAND_FAILED";
    public const string CommandRejected = "COMMAND_REJECTED";
    public const string SystemCommand = "SYSTEM_COMMAND";
    public const string SystemCommandResponse = "SYSTEM_COMMAND_RESPONSE";
    public const string Ping = "PING";
    public const string Pong = "PONG";
    public const string Error = "ERROR";
}

public record HandshakePayload(
    [property: JsonPropertyName("clientName")] string ClientName,
    [property: JsonPropertyName("clientVersion")] string ClientVersion,
    [property: JsonPropertyName("connectionMode")] string ConnectionMode // USB or WIFI
);

public record HandshakeResponsePayload(
    [property: JsonPropertyName("serverName")] string ServerName,
    [property: JsonPropertyName("serverVersion")] string ServerVersion,
    [property: JsonPropertyName("protocolVersion")] string ProtocolVersion,
    [property: JsonPropertyName("requiresAuth")] bool RequiresAuth,
    [property: JsonPropertyName("pcId")] string? PcId = null,
    [property: JsonPropertyName("addresses")] IReadOnlyList<string>? Addresses = null
);

public record PairingRequestPayload(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("deviceName")] string DeviceName,
    [property: JsonPropertyName("clientVersion")] string ClientVersion = "1.0.0"
);

public record PairingChallengePayload(
    [property: JsonPropertyName("challenge")] string Challenge,
    [property: JsonPropertyName("salt")] string Salt,
    [property: JsonPropertyName("expiresInSeconds")] int ExpiresInSeconds
);

public record PairingVerifyPayload(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("proof")] string Proof
);

public record PairingQrClaimPayload(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("deviceName")] string DeviceName,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("clientVersion")] string ClientVersion = "1.0.0"
);

public record PairingQrSuccessPayload(
    [property: JsonPropertyName("sessionToken")] string SessionToken,
    [property: JsonPropertyName("encryptedDeviceSecret")] string EncryptedDeviceSecret,
    [property: JsonPropertyName("salt")] string Salt,
    [property: JsonPropertyName("sessionExpiresInSeconds")] long SessionExpiresInSeconds,
    [property: JsonPropertyName("serverName")] string? ServerName = null,
    [property: JsonPropertyName("pcId")] string? PcId = null,
    [property: JsonPropertyName("addresses")] IReadOnlyList<string>? Addresses = null
);

public record PairingSuccessPayload(
    [property: JsonPropertyName("sessionToken")] string SessionToken,
    [property: JsonPropertyName("encryptedDeviceSecret")] string EncryptedDeviceSecret,
    [property: JsonPropertyName("sessionExpiresInSeconds")] long SessionExpiresInSeconds,
    [property: JsonPropertyName("serverName")] string? ServerName = null,
    [property: JsonPropertyName("pcId")] string? PcId = null,
    [property: JsonPropertyName("addresses")] IReadOnlyList<string>? Addresses = null
);

public record PairingFailedPayload(
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("attemptsRemaining")] int AttemptsRemaining,
    [property: JsonPropertyName("lockoutSeconds")] int LockoutSeconds
);

public record AuthenticationRequestPayload(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("timestamp")] long Timestamp,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("signature")] string Signature
);

public record AuthenticationSuccessPayload(
    [property: JsonPropertyName("sessionToken")] string SessionToken,
    [property: JsonPropertyName("sessionExpiresInSeconds")] long SessionExpiresInSeconds,
    [property: JsonPropertyName("serverName")] string? ServerName = null,
    [property: JsonPropertyName("pcId")] string? PcId = null,
    [property: JsonPropertyName("addresses")] IReadOnlyList<string>? Addresses = null
);

public record AuthenticationFailedPayload(
    [property: JsonPropertyName("reason")] string Reason
);

public record SessionRevokedPayload(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("reason")] string Reason
);

public record RevokeDevicePayload(
    [property: JsonPropertyName("deviceId")] string DeviceId
);

public record PowerActionPayload(
    [property: JsonPropertyName("action")] string Action, // shutdown, restart, sleep, lock
    [property: JsonPropertyName("confirmed")] bool Confirmed
);

public record LockPcPayload();

public record VolumePayload(
    [property: JsonPropertyName("volumePercent")] float VolumePercent,
    [property: JsonPropertyName("isMuted")] bool? IsMuted
);

public record BrightnessPayload(
    [property: JsonPropertyName("brightnessPercent")] int BrightnessPercent
);

public record ApplicationLaunchPayload(
    [property: JsonPropertyName("appKey")] string AppKey
);

public record ProcessKillPayload(
    [property: JsonPropertyName("pid")] int Pid,
    [property: JsonPropertyName("force")] bool Force
);

public record CommandResultPayload(
    [property: JsonPropertyName("commandType")] string CommandType,
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("data")] object? Data = null
);

public record CommandResponsePayload(
    bool Success,
    string Message
);


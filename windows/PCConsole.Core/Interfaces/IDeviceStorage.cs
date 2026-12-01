namespace PCConsole.Core.Interfaces;

public record PairedDevice(
    string DeviceId,
    string DeviceName,
    byte[] SecretKey,
    DateTimeOffset PairedAt,
    DateTimeOffset? LastAuthenticatedAt = null,
    bool IsRevoked = false
);

public interface IDeviceStorage
{
    Task<PairedDevice?> GetDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PairedDevice>> GetAllDevicesAsync(CancellationToken cancellationToken = default);
    Task SaveDeviceAsync(PairedDevice device, CancellationToken cancellationToken = default);
    Task RevokeDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
    Task DeleteDeviceAsync(string deviceId, CancellationToken cancellationToken = default);
}

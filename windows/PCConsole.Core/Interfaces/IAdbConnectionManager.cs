using PCConsole.Core.Models.Connectivity;

namespace PCConsole.Core.Interfaces;

public interface IAdbConnectionManager
{
    Task<bool> CheckAdbAvailableAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AdbDevice>> GetConnectedDevicesAsync(CancellationToken cancellationToken = default);
    Task<AdbReverseResult> SetupReversePortForwardAsync(int port = 48920, string? deviceSerial = null, CancellationToken cancellationToken = default);
    Task<AdbReverseResult> SetupReversePortForwardAsync(int remotePort, int localPort, string? certificateFingerprint, string? deviceSerial = null, CancellationToken cancellationToken = default)
        => SetupReversePortForwardAsync(remotePort, deviceSerial, cancellationToken);
    Task<AdbReverseResult> RemoveReversePortForwardAsync(int port = 48920, string? deviceSerial = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListReversePortForwardsAsync(string? deviceSerial = null, CancellationToken cancellationToken = default);
    Task<AdbStatus> GetCurrentStatusAsync(int port = 48920, CancellationToken cancellationToken = default);
    Task<AdbStatus> GetCurrentStatusAsync(int remotePort, int localPort, CancellationToken cancellationToken = default)
        => GetCurrentStatusAsync(remotePort, cancellationToken);
}

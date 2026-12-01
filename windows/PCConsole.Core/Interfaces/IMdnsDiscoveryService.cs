namespace PCConsole.Core.Interfaces;

public interface IMdnsDiscoveryService : IDisposable
{
    Task StartAdvertisingAsync(int port, string fingerprint, CancellationToken cancellationToken = default);
    Task StopAdvertisingAsync(CancellationToken cancellationToken = default);
    bool IsAdvertising { get; }
}

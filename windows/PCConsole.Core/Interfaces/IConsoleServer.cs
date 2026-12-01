namespace PCConsole.Core.Interfaces;

public interface IConsoleServer : IAsyncDisposable
{
    Task StartAsync(int port, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task BroadcastMetricsAsync<T>(T payload, CancellationToken cancellationToken = default);
    int ConnectedClientsCount { get; }
    int AuthenticatedClientsCount { get; }
    int LanPort => 0;
    int UsbPort => 0;
}


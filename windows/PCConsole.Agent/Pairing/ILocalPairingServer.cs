namespace PCConsole.Agent.Pairing;

public interface ILocalPairingServer : IAsyncDisposable
{
    int Port { get; }
    Task StartAsync(int wssLanPort, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
}

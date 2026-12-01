using Makaretu.Dns;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Agent.Discovery;

public class MdnsDiscoveryService : IMdnsDiscoveryService
{
    private readonly ILogger<MdnsDiscoveryService>? _logger;
    private MulticastService? _mdns;
    private ServiceDiscovery? _serviceDiscovery;
    private ServiceProfile? _profile;
    private readonly object _lock = new();
    private bool _isAdvertising;

    public bool IsAdvertising
    {
        get
        {
            lock (_lock)
            {
                return _isAdvertising;
            }
        }
    }

    public const string ServiceType = "_pcconsole._tcp";

    public MdnsDiscoveryService(ILogger<MdnsDiscoveryService>? logger = null)
    {
        _logger = logger;
    }

    public Task StartAdvertisingAsync(int port, string fingerprint, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_isAdvertising)
            {
                _logger?.LogDebug("mDNS service advertisement is already active.");
                return Task.CompletedTask;
            }

            try
            {
                var instanceName = $"PCConsole-{Environment.MachineName}";
                _profile = new ServiceProfile(instanceName, ServiceType, (ushort)port);
                _profile.AddProperty("version", "1.0");
                _profile.AddProperty("tls", "true");
                _profile.AddProperty("fingerprint", fingerprint);
                _profile.AddProperty("host", Environment.MachineName);

                _mdns = new MulticastService();
                _serviceDiscovery = new ServiceDiscovery(_mdns);
                _serviceDiscovery.Advertise(_profile);
                _mdns.Start();

                _isAdvertising = true;
                _logger?.LogInformation(
                    "mDNS advertisement started for {ServiceType} on port {Port}. Instance: {Instance}, Fingerprint: {Fingerprint}",
                    ServiceType, port, instanceName, fingerprint);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to start mDNS service advertisement.");
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAdvertisingAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (!_isAdvertising)
            {
                return Task.CompletedTask;
            }

            try
            {
                if (_serviceDiscovery != null && _profile != null)
                {
                    _serviceDiscovery.Unadvertise(_profile);
                    _serviceDiscovery.Dispose();
                    _serviceDiscovery = null;
                }

                if (_mdns != null)
                {
                    _mdns.Stop();
                    _mdns.Dispose();
                    _mdns = null;
                }

                _profile = null;
                _isAdvertising = false;
                _logger?.LogInformation("mDNS advertisement stopped.");
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Error stopping mDNS advertisement.");
            }
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        StopAdvertisingAsync().GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }
}

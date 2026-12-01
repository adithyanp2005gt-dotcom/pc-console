using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PCConsole.Agent.Pairing;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Protocol;
using PCConsole.Core.Security;

namespace PCConsole.Agent;

public record AgentStartupOptions(
    bool AutoOpenPairingBrowser = false,
    bool ForceOpenPairingBrowser = false);

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IHardwareMonitor _hardwareMonitor;
    private readonly IProcessManager _processManager;
    private readonly IEventStorage _eventStorage;
    private readonly IConsoleServer _consoleServer;
    private readonly ICertificateManager? _certificateManager;
    private readonly IMdnsDiscoveryService? _mdnsDiscoveryService;
    private readonly IAdbConnectionManager? _adbManager;
    private readonly ILocalPairingServer? _pairingServer;
    private readonly IDeviceStorage? _deviceStorage;
    private readonly AgentStartupOptions? _startupOptions;

    private const int ServerPort = 48920;
    private const int TelemetryIntervalMs = 1000;
    private const int ProcessPollDivisor = 2; // Poll processes every 2 seconds (every 2nd tick)
    private int _usbPort = ServerPort;
    private int _lanPort = ServerPort;
    private string? _certificateFingerprint;

    public Worker(
        ILogger<Worker> logger,
        IHardwareMonitor hardwareMonitor,
        IProcessManager processManager,
        IEventStorage eventStorage,
        IConsoleServer consoleServer,
        ICertificateManager? certificateManager = null,
        IMdnsDiscoveryService? mdnsDiscoveryService = null,
        IAdbConnectionManager? adbManager = null,
        ILocalPairingServer? pairingServer = null,
        IDeviceStorage? deviceStorage = null,
        AgentStartupOptions? startupOptions = null)
    {
        _logger = logger;
        _hardwareMonitor = hardwareMonitor;
        _processManager = processManager;
        _eventStorage = eventStorage;
        _consoleServer = consoleServer;
        _certificateManager = certificateManager;
        _mdnsDiscoveryService = mdnsDiscoveryService;
        _adbManager = adbManager;
        _pairingServer = pairingServer;
        _deviceStorage = deviceStorage;
        _startupOptions = startupOptions;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PC Console Agent Service starting...");

        try
        {
            await _eventStorage.InitializeAsync(stoppingToken);
            await _hardwareMonitor.InitializeAsync(stoppingToken);
            await _consoleServer.StartAsync(ServerPort, stoppingToken);

            _lanPort = _consoleServer.LanPort > 0 ? _consoleServer.LanPort : ServerPort;
            _usbPort = _consoleServer.UsbPort > 0 ? _consoleServer.UsbPort : ServerPort;
            _certificateFingerprint = _certificateManager?.GetSha256Fingerprint();
            string checkCode = CertificateFingerprint.FormatCheckCode(_certificateFingerprint);

            if (_pairingServer != null)
            {
                await _pairingServer.StartAsync(_lanPort, stoppingToken);
            }

            if (_mdnsDiscoveryService != null && !string.IsNullOrEmpty(_certificateFingerprint))
            {
                await _mdnsDiscoveryService.StartAdvertisingAsync(_lanPort, _certificateFingerprint, stoppingToken);
            }

            await _eventStorage.LogEventAsync(
                level: "INFO",
                source: "AGENT_SERVICE",
                eventType: "SERVICE_START",
                message: $"PC Console Agent WSS running on LAN port {_lanPort} / USB loopback {_usbPort} (Check Code: {checkCode})",
                cancellationToken: stoppingToken);

            _logger.LogInformation(
                "PC Console Agent initialized. WSS LAN port: {LanPort}, USB loopback TLS port: {UsbPort}, CheckCode: {CheckCode}, Pairing UI: {PairingUrl}",
                _lanPort,
                _usbPort,
                checkCode,
                _pairingServer != null && _pairingServer.Port > 0 ? $"http://127.0.0.1:{_pairingServer.Port}/" : "disabled");

            await TryHandleInteractiveStartupBannerAsync(checkCode, stoppingToken);

            await RunTelemetryLoopAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("PC Console Agent Service stopping due to cancellation.");
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "PC Console Agent Service encountered a fatal error.");
        }
        finally
        {
            if (_pairingServer != null)
            {
                try
                {
                    await _pairingServer.StopAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to stop local pairing server during shutdown.");
                }
            }

            if (_mdnsDiscoveryService != null)
            {
                try
                {
                    await _mdnsDiscoveryService.StopAdvertisingAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to stop mDNS advertisement during shutdown.");
                }
            }

            if (_adbManager != null)
            {
                try
                {
                    await _adbManager.RemoveReversePortForwardAsync(ServerPort, cancellationToken: CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to remove reverse port forward during shutdown.");
                }
            }
            await _consoleServer.StopAsync(CancellationToken.None);
            _logger.LogInformation("PC Console Agent Service stopped.");
        }
    }

    private async Task TryHandleInteractiveStartupBannerAsync(string checkCode, CancellationToken token)
    {
        if (_startupOptions == null || _pairingServer == null || _pairingServer.Port <= 0)
        {
            return;
        }

        string pairingUrl = $"http://127.0.0.1:{_pairingServer.Port}/";
        var lanAddresses = NetworkAddressResolver.GetUsablePrivateIPv4Addresses();
        string lanSummary = lanAddresses.Count > 0 ? string.Join(", ", lanAddresses) : "none detected";

        _logger.LogInformation(
            "Pair Android App -> Open {Url} | Check Code: {CheckCode} | LAN IP(s): {Ips} | Port: {Port}",
            pairingUrl, checkCode, lanSummary, _lanPort);

        bool shouldOpenBrowser = _startupOptions.ForceOpenPairingBrowser;
        if (!shouldOpenBrowser && _startupOptions.AutoOpenPairingBrowser && _deviceStorage != null)
        {
            var devices = await _deviceStorage.GetAllDevicesAsync(token);
            shouldOpenBrowser = devices.Count == 0;
        }

        if (shouldOpenBrowser)
        {
            try
            {
                Process.Start(new ProcessStartInfo(pairingUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not auto-open browser to {Url}", pairingUrl);
            }
        }
    }

    private async Task RunTelemetryLoopAsync(CancellationToken stoppingToken)
    {
        int tick = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            var loopStart = DateTimeOffset.UtcNow;
            tick++;

            // ── Manage ADB USB Reverse Port Forwarding ──────────────────
            if (tick % 3 == 1 && _adbManager != null)
            {
                try
                {
                    var adbStatus = await _adbManager.GetCurrentStatusAsync(ServerPort, _usbPort, stoppingToken);
                    if (adbStatus.IsAdbAvailable && adbStatus.Devices.Any(d => d.State == PCConsole.Core.Models.Connectivity.AdbDeviceState.Device))
                    {
                        if (!adbStatus.IsForwarded)
                        {
                            var fwdResult = await _adbManager.SetupReversePortForwardAsync(
                                remotePort: ServerPort,
                                localPort: _usbPort,
                                certificateFingerprint: _certificateFingerprint,
                                cancellationToken: stoppingToken);
                            if (fwdResult.Success)
                            {
                                _logger.LogInformation("ADB reverse port forward established for USB TLS: {Msg}", fwdResult.Message);
                            }
                        }
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "Background ADB status check encountered error.");
                }
            }

            // ── Skip broadcast when no authenticated clients are connected ──
            if (_consoleServer.AuthenticatedClientsCount == 0)
            {
                await DelayUntilNextTick(loopStart, stoppingToken);
                continue;
            }

            // ── Collect hardware metrics ──────────────────────────────────
            try
            {
                var metrics = await _hardwareMonitor.GetCurrentMetricsAsync(stoppingToken);

                // ── Collect process list (every ProcessPollDivisor ticks) ─
                if (tick % ProcessPollDivisor == 0)
                {
                    try
                    {
                        var processes = await _processManager.GetProcessesAsync(stoppingToken);

                        // Broadcast process list under its own message type
                        await _consoleServer.BroadcastMetricsAsync(processes, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        _logger.LogWarning(ex, "Process list collection failed on tick {Tick}.", tick);
                    }
                }

                // ── Broadcast metrics payload ─────────────────────────────
                await _consoleServer.BroadcastMetricsAsync(metrics, stoppingToken);

                _logger.LogDebug(
                    "Tick {Tick}: CPU={Cpu:F1}% RAM={Ram:F1}% Clients={Clients}",
                    tick, metrics.Cpu.TotalLoadPercent, metrics.Memory.UsedPercent,
                    _consoleServer.ConnectedClientsCount);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Telemetry collection error on tick {Tick}. Continuing.", tick);
            }

            await DelayUntilNextTick(loopStart, stoppingToken);
        }
    }

    /// <summary>
    /// Waits for the remainder of the interval so each cycle takes exactly
    /// TelemetryIntervalMs regardless of how long collection took.
    /// </summary>
    private static async Task DelayUntilNextTick(DateTimeOffset loopStart, CancellationToken token)
    {
        var elapsed = (int)(DateTimeOffset.UtcNow - loopStart).TotalMilliseconds;
        var remaining = TelemetryIntervalMs - elapsed;
        if (remaining > 0)
        {
            try { await Task.Delay(remaining, token); }
            catch (OperationCanceledException) { /* expected on shutdown */ }
        }
    }
}

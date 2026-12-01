using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Connectivity;
using PCConsole.Core.Security;

namespace PCConsole.Agent.Connectivity;

public partial class AdbConnectionManager : IAdbConnectionManager
{
    public const string AndroidPackageName = "com.pcconsole.app";
    public const string UsbPinContentUri = "content://com.pcconsole.app.usb/pin";

    private readonly ILogger<AdbConnectionManager> _logger;
    private readonly IAdbProcessRunner _runner;
    private readonly TimeSpan _defaultTimeout = TimeSpan.FromSeconds(6);

    [GeneratedRegex(
        @"^\s*\[com\.pcconsole\.app\.usb\]:\s*\r?\n\s*Provider\{[0-9a-f]+\s+com\.pcconsole\.app/(?:\.|com\.pcconsole\.app\.)(?:data\.security\.)?UsbKeyProvider\}",
        RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex OwnedProviderRegex();

    public static bool IsUsbPinProviderOwnedByApp(string dumpsysOutput)
    {
        if (string.IsNullOrWhiteSpace(dumpsysOutput)) return false;
        return OwnedProviderRegex().IsMatch(dumpsysOutput);
    }

    private string? _cachedAdbPath;
    private bool _adbPathResolved;
    private readonly object _pathLock = new();

    public AdbConnectionManager(
        ILogger<AdbConnectionManager> logger,
        IAdbProcessRunner runner)
    {
        _logger = logger;
        _runner = runner;
    }

    private string? GetAdbPath()
    {
        lock (_pathLock)
        {
            if (!_adbPathResolved)
            {
                _cachedAdbPath = _runner.FindAdbPath();
                _adbPathResolved = true;
                if (_cachedAdbPath != null)
                {
                    _logger.LogInformation("Located ADB executable at: {Path}", _cachedAdbPath);
                }
                else
                {
                    _logger.LogWarning("ADB executable not found in PATH or standard Android SDK directories.");
                }
            }
            return _cachedAdbPath;
        }
    }

    public async Task<bool> CheckAdbAvailableAsync(CancellationToken cancellationToken = default)
    {
        string? adbPath = GetAdbPath();
        if (adbPath == null) return false;

        var result = await _runner.RunAdbAsync(
            adbPath,
            new[] { "version" },
            _defaultTimeout,
            cancellationToken
        );

        return result.ExitCode == 0;
    }

    public async Task<IReadOnlyList<AdbDevice>> GetConnectedDevicesAsync(CancellationToken cancellationToken = default)
    {
        string? adbPath = GetAdbPath();
        if (adbPath == null) return Array.Empty<AdbDevice>();

        var result = await _runner.RunAdbAsync(
            adbPath,
            new[] { "devices", "-l" },
            _defaultTimeout,
            cancellationToken
        );

        if (result.ExitCode != 0)
        {
            _logger.LogWarning("Failed to query ADB devices. ExitCode={Code}, Error={Err}", result.ExitCode, result.StandardError);
            return Array.Empty<AdbDevice>();
        }

        return ParseAdbDevicesOutput(result.StandardOutput);
    }

    public static IReadOnlyList<AdbDevice> ParseAdbDevicesOutput(string output)
    {
        var devices = new List<AdbDevice>();
        if (string.IsNullOrWhiteSpace(output)) return devices;

        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            // Skip the header line: "List of devices attached"
            if (line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parts = Regex.Split(line, @"\s+");
            if (parts.Length < 2) continue;

            string serial = parts[0];
            string rawState = parts[1].ToLowerInvariant();

            AdbDeviceState state = rawState switch
            {
                "device" => AdbDeviceState.Device,
                "unauthorized" => AdbDeviceState.Unauthorized,
                "offline" => AdbDeviceState.Offline,
                _ => AdbDeviceState.Unknown
            };

            string? model = null;
            string? product = null;

            for (int i = 2; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                    model = parts[i].Substring("model:".Length);
                else if (parts[i].StartsWith("product:", StringComparison.OrdinalIgnoreCase))
                    product = parts[i].Substring("product:".Length);
            }

            devices.Add(new AdbDevice(serial, state, model, product));
        }

        return devices;
    }

    public Task<AdbReverseResult> SetupReversePortForwardAsync(
        int port = 48920,
        string? deviceSerial = null,
        CancellationToken cancellationToken = default)
        => SetupReversePortForwardInternalAsync(
            remotePort: port,
            localPort: port,
            certificateFingerprint: null,
            deviceSerial: deviceSerial,
            cancellationToken: cancellationToken);

    public Task<AdbReverseResult> SetupReversePortForwardAsync(
        int remotePort,
        int localPort,
        string? certificateFingerprint,
        string? deviceSerial = null,
        CancellationToken cancellationToken = default)
        => SetupReversePortForwardInternalAsync(
            remotePort: remotePort,
            localPort: localPort,
            certificateFingerprint: certificateFingerprint,
            deviceSerial: deviceSerial,
            cancellationToken: cancellationToken);

    private async Task<AdbReverseResult> SetupReversePortForwardInternalAsync(
        int remotePort,
        int localPort,
        string? certificateFingerprint,
        string? deviceSerial,
        CancellationToken cancellationToken)
    {
        string? adbPath = GetAdbPath();
        if (adbPath == null)
        {
            return new AdbReverseResult(false, "ADB executable not found on Windows host. Please ensure Android SDK platform-tools or ADB is installed and on PATH.");
        }

        var devices = await GetConnectedDevicesAsync(cancellationToken);
        if (devices.Count == 0)
        {
            return new AdbReverseResult(false, "No Android device detected over USB.");
        }

        // If serial not specified, find an authorized device or report unauthorized
        AdbDevice? targetDevice = null;
        if (!string.IsNullOrWhiteSpace(deviceSerial))
        {
            targetDevice = devices.FirstOrDefault(d => d.Serial.Equals(deviceSerial, StringComparison.OrdinalIgnoreCase));
            if (targetDevice == null)
            {
                return new AdbReverseResult(false, $"Target device '{deviceSerial}' was not found in connected devices.");
            }
        }
        else
        {
            targetDevice = devices.FirstOrDefault(d => d.State == AdbDeviceState.Device)
                           ?? devices.FirstOrDefault();
        }

        if (targetDevice == null)
        {
            return new AdbReverseResult(false, "No connected Android devices available.");
        }

        if (targetDevice.State == AdbDeviceState.Unauthorized)
        {
            return new AdbReverseResult(
                false,
                $"Device '{targetDevice.Serial}' is connected but unauthorized. Please unlock your phone and tap 'Allow USB debugging' on the prompt.",
                targetDevice.Serial
            );
        }

        if (targetDevice.State != AdbDeviceState.Device)
        {
            return new AdbReverseResult(
                false,
                $"Device '{targetDevice.Serial}' is not ready (State: {targetDevice.State}).",
                targetDevice.Serial
            );
        }

        // Execute: adb [-s serial] reverse tcp:<remotePort> tcp:<localPort>
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(targetDevice.Serial))
        {
            args.Add("-s");
            args.Add(targetDevice.Serial);
        }
        args.Add("reverse");
        args.Add($"tcp:{remotePort}");
        args.Add($"tcp:{localPort}");

        _logger.LogInformation("Setting up ADB reverse port forward tcp:{RemotePort} -> tcp:{LocalPort} for device {Serial}",
            remotePort, localPort, targetDevice.Serial);
        var result = await _runner.RunAdbAsync(adbPath, args, _defaultTimeout, cancellationToken);

        if (result.ExitCode == 0)
        {
            if (!string.IsNullOrWhiteSpace(certificateFingerprint))
            {
                await TryPushPinnedCertificateAsync(adbPath, targetDevice.Serial, certificateFingerprint, cancellationToken);
            }

            return new AdbReverseResult(
                true,
                $"ADB reverse port forward tcp:{remotePort} -> tcp:{localPort} successfully configured for device '{targetDevice.Serial}'.",
                targetDevice.Serial
            );
        }

        _logger.LogWarning("ADB reverse port forward failed. ExitCode={Code}, Stderr={Err}", result.ExitCode, result.StandardError);
        return new AdbReverseResult(
            false,
            $"Failed to configure reverse port forward: {result.StandardError}",
            targetDevice.Serial
        );
    }

    private async Task TryPushPinnedCertificateAsync(
        string adbPath,
        string serial,
        string rawFingerprint,
        CancellationToken cancellationToken)
    {
        var normalized = CertificateFingerprint.TryNormalizeColonHex(rawFingerprint);
        if (normalized == null) return;

        try
        {
            var dumpArgs = new List<string>();
            if (!string.IsNullOrWhiteSpace(serial))
            {
                dumpArgs.Add("-s");
                dumpArgs.Add(serial);
            }
            dumpArgs.AddRange(["shell", "dumpsys", "package", AndroidPackageName]);

            var dumpResult = await _runner.RunAdbAsync(adbPath, dumpArgs, _defaultTimeout, cancellationToken);
            if (dumpResult.ExitCode != 0 || !IsUsbPinProviderOwnedByApp(dumpResult.StandardOutput))
            {
                _logger.LogDebug("Skipping ADB pin push: {Package} UsbKeyProvider not verified on device {Serial}.",
                    AndroidPackageName, serial);
                return;
            }

            var insertArgs = new List<string>();
            if (!string.IsNullOrWhiteSpace(serial))
            {
                insertArgs.Add("-s");
                insertArgs.Add(serial);
            }
            insertArgs.AddRange(["shell", "content", "insert", "--uri", UsbPinContentUri, "--bind", $"fp:s:{normalized}"]);

            var insertResult = await _runner.RunAdbAsync(adbPath, insertArgs, _defaultTimeout, cancellationToken);
            if (insertResult.ExitCode == 0)
            {
                _logger.LogInformation("Synchronized TLS certificate fingerprint to USB provider on device {Serial} ({CheckCode}).",
                    serial, CertificateFingerprint.FormatCheckCode(normalized));
            }
            else
            {
                _logger.LogDebug("ADB content insert for USB pin returned ExitCode={Code}: {Err}",
                    insertResult.ExitCode, insertResult.StandardError);
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Non-fatal error synchronizing USB certificate pin via ADB.");
        }
    }

    public async Task<AdbReverseResult> RemoveReversePortForwardAsync(
        int port = 48920,
        string? deviceSerial = null,
        CancellationToken cancellationToken = default)
    {
        string? adbPath = GetAdbPath();
        if (adbPath == null)
        {
            return new AdbReverseResult(false, "ADB executable not found.");
        }

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(deviceSerial))
        {
            args.Add("-s");
            args.Add(deviceSerial);
        }
        args.Add("reverse");
        args.Add("--remove");
        args.Add($"tcp:{port}");

        _logger.LogInformation("Removing ADB reverse port forward tcp:{Port}", port);
        var result = await _runner.RunAdbAsync(adbPath, args, _defaultTimeout, cancellationToken);

        if (result.ExitCode == 0)
        {
            return new AdbReverseResult(true, $"ADB reverse port forward tcp:{port} removed.");
        }

        return new AdbReverseResult(false, $"Failed to remove reverse port forward: {result.StandardError}");
    }

    public async Task<IReadOnlyList<string>> ListReversePortForwardsAsync(
        string? deviceSerial = null,
        CancellationToken cancellationToken = default)
    {
        string? adbPath = GetAdbPath();
        if (adbPath == null) return Array.Empty<string>();

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(deviceSerial))
        {
            args.Add("-s");
            args.Add(deviceSerial);
        }
        args.Add("reverse");
        args.Add("--list");

        var result = await _runner.RunAdbAsync(adbPath, args, _defaultTimeout, cancellationToken);
        if (result.ExitCode != 0) return Array.Empty<string>();

        return result.StandardOutput
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }

    public Task<AdbStatus> GetCurrentStatusAsync(int port = 48920, CancellationToken cancellationToken = default)
        => GetCurrentStatusAsync(remotePort: port, localPort: port, cancellationToken: cancellationToken);

    public async Task<AdbStatus> GetCurrentStatusAsync(int remotePort, int localPort, CancellationToken cancellationToken = default)
    {
        bool isAvailable = await CheckAdbAvailableAsync(cancellationToken);
        if (!isAvailable)
        {
            return new AdbStatus(
                IsAdbAvailable: false,
                AdbPath: null,
                Devices: Array.Empty<AdbDevice>(),
                IsForwarded: false,
                StatusMessage: "ADB is unavailable or not found on Windows host."
            );
        }

        var devices = await GetConnectedDevicesAsync(cancellationToken);
        if (devices.Count == 0)
        {
            return new AdbStatus(
                IsAdbAvailable: true,
                AdbPath: GetAdbPath(),
                Devices: devices,
                IsForwarded: false,
                StatusMessage: "No Android devices connected over USB."
            );
        }

        bool hasAuthorized = devices.Any(d => d.State == AdbDeviceState.Device);
        bool hasUnauthorized = devices.Any(d => d.State == AdbDeviceState.Unauthorized);

        var forwards = await ListReversePortForwardsAsync(null, cancellationToken);
        bool isForwarded = forwards.Any(f =>
            f.Contains($"tcp:{remotePort}", StringComparison.OrdinalIgnoreCase) &&
            f.Contains($"tcp:{localPort}", StringComparison.OrdinalIgnoreCase));

        string msg;
        if (isForwarded)
        {
            msg = $"USB Active: Port {remotePort} -> loopback:{localPort} reverse forwarded to authorized device.";
        }
        else if (hasAuthorized)
        {
            msg = $"Authorized USB device detected. Ready to configure port forwarding.";
        }
        else if (hasUnauthorized)
        {
            msg = "USB device detected, but USB debugging is unauthorized. Please tap 'Allow USB debugging' on your phone.";
        }
        else
        {
            msg = "USB device connected in offline state.";
        }

        return new AdbStatus(
            IsAdbAvailable: true,
            AdbPath: GetAdbPath(),
            Devices: devices,
            IsForwarded: isForwarded,
            StatusMessage: msg
        );
    }
}

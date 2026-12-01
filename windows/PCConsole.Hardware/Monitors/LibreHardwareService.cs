using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Metrics;

namespace PCConsole.Hardware.Monitors;

/// <summary>
/// Real hardware telemetry provider using LibreHardwareMonitorLib.
/// Traverses all hardware, reads available sensors, and maps to domain models.
/// Sensors unavailable on the current hardware are represented as null.
/// </summary>
public class LibreHardwareService : IHardwareMonitor
{
    private readonly ILogger<LibreHardwareService> _logger;
    private readonly Computer _computer;
    private bool _isInitialized;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public LibreHardwareService(ILogger<LibreHardwareService> logger)
    {
        _logger = logger;
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = false, // Reduces noise; enable if fan controllers needed
            IsNetworkEnabled = true,
            IsStorageEnabled = true
        };
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_isInitialized) return Task.CompletedTask;

        try
        {
            _computer.Open();
            _isInitialized = true;
            _logger.LogInformation("LibreHardwareMonitor initialized. Hardware devices discovered: {Count}",
                _computer.Hardware.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize LibreHardwareMonitor. Hardware telemetry will be unavailable.");
        }

        return Task.CompletedTask;
    }

    public async Task<SystemMetrics> GetCurrentMetricsAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return BuildMetrics();
        }
        finally
        {
            _lock.Release();
        }
    }

    private SystemMetrics BuildMetrics()
    {
        if (!_isInitialized)
        {
            // Return minimal real system info even when LHM is unavailable
            return new SystemMetrics(
                Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                MachineName: Environment.MachineName,
                OsVersion: Environment.OSVersion.VersionString,
                UptimeSeconds: Environment.TickCount64 / 1000,
                Cpu: new CpuMetrics(
                    Name: Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU",
                    TotalLoadPercent: 0f,
                    CoreCount: Environment.ProcessorCount),
                Gpu: new GpuMetrics("GPU", 0f, 0, 0),
                Memory: new MemoryMetrics(0, 0, 0f, 0),
                StorageList: Array.Empty<StorageMetrics>(),
                NetworkList: Array.Empty<NetworkMetrics>()
            );
        }

        // Update all hardware sensors before reading
        foreach (var hardware in _computer.Hardware)
        {
            try { hardware.Update(); } catch { /* non-fatal */ }
            foreach (var sub in hardware.SubHardware)
            {
                try { sub.Update(); } catch { /* non-fatal */ }
            }
        }

        CpuMetrics? cpuMetrics = null;
        GpuMetrics? gpuMetrics = null;
        MemoryMetrics? memMetrics = null;
        var storageList = new List<StorageMetrics>();
        var networkList = new List<NetworkMetrics>();

        foreach (var hardware in _computer.Hardware)
        {
            try
            {
                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        cpuMetrics = ReadCpu(hardware);
                        break;

                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        // Use first GPU only; multi-GPU not in scope for v1
                        gpuMetrics ??= ReadGpu(hardware);
                        break;

                    case HardwareType.Memory:
                        // Prefer physical RAM (/ram) over virtual memory/paging file (/vram)
                        if (hardware.Identifier.ToString().Contains("ram", StringComparison.OrdinalIgnoreCase)
                            || hardware.Name.Contains("Total", StringComparison.OrdinalIgnoreCase)
                            || memMetrics == null)
                        {
                            memMetrics = ReadMemory(hardware);
                        }
                        break;

                    case HardwareType.Storage:
                        var storage = ReadStorage(hardware);
                        if (storage != null) storageList.Add(storage);
                        break;

                    case HardwareType.Network:
                        var network = ReadNetwork(hardware);
                        if (network != null) networkList.Add(network);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading hardware {Name} ({Type})", hardware.Name, hardware.HardwareType);
            }
        }

        // Fallback for Storage: if LHM didn't detect SMART drives (e.g. non-admin process),
        // query Windows DriveInfo so storage cards always show real drives and capacity.
        if (storageList.Count == 0)
        {
            try
            {
                foreach (var di in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
                {
                    long total = di.TotalSize;
                    long used = total - di.AvailableFreeSpace;
                    float usedPct = total > 0 ? (float)used / total * 100f : 0f;
                    string driveName = di.Name.TrimEnd('\\');
                    string label = !string.IsNullOrWhiteSpace(di.VolumeLabel) ? di.VolumeLabel : $"Local Disk ({driveName})";

                    storageList.Add(new StorageMetrics(
                        DriveLetter: driveName,
                        Label: label,
                        UsedBytes: used,
                        TotalBytes: total,
                        UsedPercent: usedPct,
                        FreeBytes: di.AvailableFreeSpace,
                        ReadBytesPerSec: 0,
                        WriteBytesPerSec: 0
                    ));
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to enumerate DriveInfo fallback.");
            }
        }

        return new SystemMetrics(
            Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            MachineName: Environment.MachineName,
            OsVersion: Environment.OSVersion.VersionString,
            UptimeSeconds: Environment.TickCount64 / 1000,
            Cpu: cpuMetrics ?? new CpuMetrics(
                Name: Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU",
                TotalLoadPercent: 0f,
                CoreCount: Environment.ProcessorCount),
            Gpu: gpuMetrics ?? new GpuMetrics("GPU", 0f, 0, 0),
            Memory: memMetrics ?? new MemoryMetrics(0, 0, 0f, 0),
            StorageList: storageList,
            NetworkList: networkList
        );
    }

    // ─── CPU ────────────────────────────────────────────────────────────────

    private CpuMetrics ReadCpu(IHardware hw)
    {
        float totalLoad = 0f;
        float? avgTemp = null;
        float? powerWatts = null;
        float? clockMhz = null;
        var temps = new List<float>();
        var clocks = new List<float>();

        ReadSensors(hw, sensor =>
        {
            switch (sensor.SensorType)
            {
                case SensorType.Load when sensor.Name.Contains("Total", StringComparison.OrdinalIgnoreCase):
                    totalLoad = sensor.Value ?? 0f;
                    break;

                case SensorType.Temperature:
                    if (sensor.Value.HasValue && sensor.Value.Value > 0)
                        temps.Add(sensor.Value.Value);
                    break;

                case SensorType.Power when (sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
                                        || sensor.Name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase)):
                    if (sensor.Value.HasValue && sensor.Value.Value > 0)
                        powerWatts = sensor.Value;
                    break;

                case SensorType.Clock when !sensor.Name.Contains("Bus", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value.HasValue && sensor.Value.Value > 0)
                        clocks.Add(sensor.Value.Value);
                    break;
            }
        });

        if (temps.Count > 0)
            avgTemp = temps.Average();

        if (clocks.Count > 0)
            clockMhz = clocks.Max(); // Report maximum (boost) clock

        return new CpuMetrics(
            Name: hw.Name,
            TotalLoadPercent: totalLoad,
            CoreCount: Environment.ProcessorCount,
            AverageTemperatureCelsius: avgTemp,
            PowerWatts: powerWatts,
            ClockMhz: clockMhz
        );
    }

    // ─── GPU ────────────────────────────────────────────────────────────────

    private GpuMetrics ReadGpu(IHardware hw)
    {
        float coreLoad = 0f;
        float? temp = null;
        float? powerWatts = null;
        float? fanPercent = null;
        float? coreClock = null;
        float? memClock = null;
        long memUsedMb = 0;
        long memTotalMb = 0;

        ReadSensors(hw, sensor =>
        {
            switch (sensor.SensorType)
            {
                case SensorType.Load when sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase)
                                       || sensor.Name.Contains("GPU Core", StringComparison.OrdinalIgnoreCase)
                                       || (sensor.Name.Equals("GPU", StringComparison.OrdinalIgnoreCase)):
                    coreLoad = sensor.Value ?? coreLoad;
                    break;

                case SensorType.Temperature:
                    if (sensor.Value.HasValue && sensor.Value.Value > 0)
                        temp ??= sensor.Value;
                    break;

                case SensorType.Power when sensor.Name.Contains("GPU", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value.HasValue && sensor.Value.Value > 0)
                        powerWatts ??= sensor.Value;
                    break;

                case SensorType.Fan:
                    fanPercent ??= sensor.Value;
                    break;

                case SensorType.Control when sensor.Name.Contains("Fan", StringComparison.OrdinalIgnoreCase):
                    fanPercent ??= sensor.Value;
                    break;

                case SensorType.Clock when sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase):
                    coreClock ??= sensor.Value;
                    break;

                case SensorType.Clock when sensor.Name.Contains("Memory", StringComparison.OrdinalIgnoreCase):
                    memClock ??= sensor.Value;
                    break;

                case SensorType.SmallData when sensor.Name.Contains("Memory Used", StringComparison.OrdinalIgnoreCase)
                                            || sensor.Name.Contains("GPU Memory Used", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value.HasValue)
                        memUsedMb = (long)sensor.Value.Value;
                    break;

                case SensorType.SmallData when sensor.Name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase)
                                            || sensor.Name.Contains("GPU Memory Total", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value.HasValue)
                        memTotalMb = (long)sensor.Value.Value;
                    break;
            }
        });

        return new GpuMetrics(
            Name: hw.Name,
            CoreLoadPercent: coreLoad,
            MemoryUsedMb: memUsedMb,
            MemoryTotalMb: memTotalMb,
            TemperatureCelsius: temp,
            PowerWatts: powerWatts,
            FanSpeedPercent: fanPercent,
            CoreClockMhz: coreClock,
            MemoryClockMhz: memClock
        );
    }

    // ─── Memory ─────────────────────────────────────────────────────────────

    private MemoryMetrics ReadMemory(IHardware hw)
    {
        float usedGb = 0f;
        float availGb = 0f;

        ReadSensors(hw, sensor =>
        {
            if (sensor.SensorType == SensorType.Data)
            {
                if (sensor.Name.Contains("Used", StringComparison.OrdinalIgnoreCase))
                    usedGb = sensor.Value ?? usedGb;
                else if (sensor.Name.Contains("Available", StringComparison.OrdinalIgnoreCase)
                      || sensor.Name.Contains("Free", StringComparison.OrdinalIgnoreCase))
                    availGb = sensor.Value ?? availGb;
            }
        });

        // LHM reports memory in GB (SensorType.Data)
        const long bytesPerGb = 1024L * 1024L * 1024L;
        long usedBytes = (long)(usedGb * bytesPerGb);
        long availBytes = (long)(availGb * bytesPerGb);
        long totalBytes = usedBytes + availBytes;
        float usedPercent = totalBytes > 0 ? (float)usedBytes / totalBytes * 100f : 0f;

        return new MemoryMetrics(
            UsedBytes: usedBytes,
            TotalBytes: totalBytes,
            UsedPercent: usedPercent,
            AvailableBytes: availBytes
        );
    }

    // ─── Storage ────────────────────────────────────────────────────────────

    private StorageMetrics? ReadStorage(IHardware hw)
    {
        // Drive letter / label come from DriveInfo, matched to LHM device name
        string driveLetter = "";
        string label = hw.Name;
        long usedBytes = 0;
        long totalBytes = 0;
        long freeBytes = 0;
        float usedPercent = 0f;

        try
        {
            // Best-effort: match drive letter from Windows DriveInfo by device path heuristic
            foreach (var di in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                if (hw.Name.Contains(di.VolumeLabel, StringComparison.OrdinalIgnoreCase)
                 || hw.Name.Contains(di.Name.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    driveLetter = di.Name.TrimEnd('\\');
                    label = di.VolumeLabel.Length > 0 ? di.VolumeLabel : hw.Name;
                    totalBytes = di.TotalSize;
                    freeBytes = di.AvailableFreeSpace;
                    usedBytes = di.TotalSize - di.AvailableFreeSpace;
                    usedPercent = totalBytes > 0 ? (float)usedBytes / totalBytes * 100f : 0f;
                    break;
                }
            }

            // If we didn't match a drive, still report what we can from DriveInfo for each drive
            if (driveLetter == "")
            {
                // Fall back: just report name from LHM without drive-level capacity
                label = hw.Name;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not read DriveInfo for storage {Name}", hw.Name);
        }

        // Read throughput sensors
        float readSpeedMbs = 0f;
        float writeSpeedMbs = 0f;

        ReadSensors(hw, sensor =>
        {
            if (sensor.SensorType == SensorType.Throughput)
            {
                if (sensor.Name.Contains("Read", StringComparison.OrdinalIgnoreCase))
                    readSpeedMbs = sensor.Value ?? readSpeedMbs;
                else if (sensor.Name.Contains("Write", StringComparison.OrdinalIgnoreCase))
                    writeSpeedMbs = sensor.Value ?? writeSpeedMbs;
            }
        });

        // Convert MB/s → bytes/s
        long readBps = (long)(readSpeedMbs * 1_000_000f);
        long writeBps = (long)(writeSpeedMbs * 1_000_000f);

        return new StorageMetrics(
            DriveLetter: driveLetter,
            Label: label,
            UsedBytes: usedBytes,
            TotalBytes: totalBytes,
            UsedPercent: usedPercent,
            FreeBytes: freeBytes,
            ReadBytesPerSec: readBps,
            WriteBytesPerSec: writeBps
        );
    }

    // ─── Network ────────────────────────────────────────────────────────────

    private NetworkMetrics? ReadNetwork(IHardware hw)
    {
        // Skip loopback and virtual adapters by heuristic
        if (hw.Name.Contains("Loopback", StringComparison.OrdinalIgnoreCase)
         || hw.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
         || hw.Name.Contains("Teredo", StringComparison.OrdinalIgnoreCase))
            return null;

        float downloadBps = 0f;
        float uploadBps = 0f;

        ReadSensors(hw, sensor =>
        {
            if (sensor.SensorType == SensorType.Throughput)
            {
                if (sensor.Name.Contains("Download", StringComparison.OrdinalIgnoreCase)
                 || sensor.Name.Contains("Received", StringComparison.OrdinalIgnoreCase))
                    downloadBps = sensor.Value ?? downloadBps;
                else if (sensor.Name.Contains("Upload", StringComparison.OrdinalIgnoreCase)
                      || sensor.Name.Contains("Sent", StringComparison.OrdinalIgnoreCase))
                    uploadBps = sensor.Value ?? uploadBps;
            }
        });

        return new NetworkMetrics(
            AdapterName: hw.Name,
            BytesReceivedPerSec: (long)downloadBps,
            BytesSentPerSec: (long)uploadBps
        );
    }

    // ─── Helpers ────────────────────────────────────────────────────────────

    /// <summary>Traverse hardware and all subhardware, calling action for each sensor.</summary>
    private static void ReadSensors(IHardware hardware, Action<ISensor> action)
    {
        foreach (var sensor in hardware.Sensors)
        {
            try { action(sensor); } catch { /* non-fatal */ }
        }

        foreach (var sub in hardware.SubHardware)
        {
            foreach (var sensor in sub.Sensors)
            {
                try { action(sensor); } catch { /* non-fatal */ }
            }
        }
    }

    public void Dispose()
    {
        _lock.Dispose();
        if (_isInitialized)
        {
            try { _computer.Close(); } catch { /* best-effort */ }
            _isInitialized = false;
        }

        GC.SuppressFinalize(this);
    }
}


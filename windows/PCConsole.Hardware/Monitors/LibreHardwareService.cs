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
    private readonly WindowsNativeTelemetryProvider _nativeTelemetry;
    private bool _isInitialized;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public LibreHardwareService(ILogger<LibreHardwareService> logger)
    {
        _logger = logger;
        _nativeTelemetry = new WindowsNativeTelemetryProvider(logger);
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = true,
            IsNetworkEnabled = true,
            IsStorageEnabled = true
        };
    }

    public static bool IsRunningAsAdministrator() =>
        OperatingSystem.IsWindows() && WindowsNativeTelemetryProvider.IsRunningAsAdministrator();

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_isInitialized) return Task.CompletedTask;

        try
        {
            _computer.Open();
            _isInitialized = true;
            _logger.LogInformation("LibreHardwareMonitor initialized. Hardware devices discovered: {Count}",
                _computer.Hardware.Count);

            if (OperatingSystem.IsWindows() && !WindowsNativeTelemetryProvider.IsRunningAsAdministrator())
            {
                _logger.LogInformation(
                    "Agent is running without Administrator privileges. OS fallbacks will provide CPU clocks, base clock, and thermal zone temp; run elevated or as Windows Service with PawnIO for CPU package power and EC/ASUS fan RPMs.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize LibreHardwareMonitor. Falling back to native Windows telemetry.");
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
        var (coreCount, threadCount, baseClockMhz, fallbackClockMhz) = OperatingSystem.IsWindows()
            ? _nativeTelemetry.ReadCpuTopologyAndClocks()
            : (Environment.ProcessorCount, Environment.ProcessorCount, (float?)null, (float?)null);

        if (!_isInitialized)
        {
            float? fallbackTemp = OperatingSystem.IsWindows() ? _nativeTelemetry.ReadFallbackThermalCelsius() : null;
            FanTelemetrySnapshot fans = OperatingSystem.IsWindows() ? _nativeTelemetry.ReadFallbackFans() : default;

            return new SystemMetrics(
                Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                MachineName: Environment.MachineName,
                OsVersion: Environment.OSVersion.VersionString,
                UptimeSeconds: Environment.TickCount64 / 1000,
                Cpu: new CpuMetrics(
                    Name: Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU",
                    TotalLoadPercent: 0f,
                    CoreCount: coreCount,
                    AverageTemperatureCelsius: fallbackTemp,
                    PowerWatts: null,
                    ClockMhz: fallbackClockMhz,
                    BaseClockMhz: baseClockMhz,
                    ThreadCount: threadCount,
                    FanRpm: fans.CpuFanRpm,
                    FanSpeedPercent: fans.CpuFanPercent),
                Gpu: new GpuMetrics(
                    Name: "GPU",
                    CoreLoadPercent: 0f,
                    MemoryUsedMb: 0,
                    MemoryTotalMb: 0,
                    FanSpeedPercent: fans.GpuFanPercent,
                    FanRpm: fans.GpuFanRpm),
                Memory: new MemoryMetrics(0, 0, 0f, 0),
                StorageList: Array.Empty<StorageMetrics>(),
                NetworkList: Array.Empty<NetworkMetrics>()
            );
        }

        // Update all hardware sensors recursively before reading
        foreach (var hardware in _computer.Hardware)
        {
            UpdateRecursive(hardware);
        }

        CpuMetrics? cpuMetrics = null;
        GpuMetrics? gpuMetrics = null;
        MemoryMetrics? memMetrics = null;
        var storageList = new List<StorageMetrics>();
        var networkList = new List<NetworkMetrics>();
        var boardFanCandidates = new List<(string Name, SensorType Type, float Value)>();
        float? boardCpuTemp = null;

        foreach (var hardware in _computer.Hardware)
        {
            try
            {
                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        cpuMetrics = ReadCpu(hardware, coreCount, threadCount, baseClockMhz);
                        break;

                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        // Use first GPU only; multi-GPU not in scope for v1
                        gpuMetrics ??= ReadGpu(hardware);
                        break;

                    case HardwareType.Motherboard:
                    case HardwareType.SuperIO:
                    case HardwareType.EmbeddedController:
                    case HardwareType.Cooler:
                        CollectMotherboardOrCoolerTelemetry(hardware, boardFanCandidates, ref boardCpuTemp);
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

        var (boardCpuFanRpm, boardCpuFanPct, boardGpuFanRpm, boardGpuFanPct) = ResolveBoardFans(boardFanCandidates);

        cpuMetrics ??= new CpuMetrics(
            Name: Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU",
            TotalLoadPercent: 0f,
            CoreCount: coreCount,
            BaseClockMhz: baseClockMhz,
            ThreadCount: threadCount);

        gpuMetrics ??= new GpuMetrics("GPU", 0f, 0, 0);

        float? resolvedCpuTemp = cpuMetrics.AverageTemperatureCelsius ?? boardCpuTemp;
        if (!resolvedCpuTemp.HasValue && OperatingSystem.IsWindows())
            resolvedCpuTemp = _nativeTelemetry.ReadFallbackThermalCelsius();

        float? resolvedCpuClock = cpuMetrics.ClockMhz ?? fallbackClockMhz;
        int? resolvedCpuFanRpm = cpuMetrics.FanRpm ?? boardCpuFanRpm;
        float? resolvedCpuFanPct = cpuMetrics.FanSpeedPercent ?? boardCpuFanPct;
        int? resolvedGpuFanRpm = gpuMetrics.FanRpm ?? boardGpuFanRpm;
        float? resolvedGpuFanPct = gpuMetrics.FanSpeedPercent ?? boardGpuFanPct;

        if ((!resolvedCpuFanRpm.HasValue || !resolvedGpuFanRpm.HasValue) && OperatingSystem.IsWindows())
        {
            var nativeFans = _nativeTelemetry.ReadFallbackFans();
            resolvedCpuFanRpm ??= nativeFans.CpuFanRpm;
            resolvedCpuFanPct ??= nativeFans.CpuFanPercent;
            resolvedGpuFanRpm ??= nativeFans.GpuFanRpm;
            resolvedGpuFanPct ??= nativeFans.GpuFanPercent;
        }

        cpuMetrics = cpuMetrics with
        {
            CoreCount = cpuMetrics.CoreCount > 0 ? cpuMetrics.CoreCount : coreCount,
            ThreadCount = cpuMetrics.ThreadCount ?? threadCount,
            BaseClockMhz = cpuMetrics.BaseClockMhz ?? baseClockMhz,
            ClockMhz = resolvedCpuClock,
            AverageTemperatureCelsius = resolvedCpuTemp,
            FanRpm = resolvedCpuFanRpm,
            FanSpeedPercent = resolvedCpuFanPct
        };

        gpuMetrics = gpuMetrics with
        {
            FanRpm = resolvedGpuFanRpm,
            FanSpeedPercent = resolvedGpuFanPct
        };

        return new SystemMetrics(
            Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            MachineName: Environment.MachineName,
            OsVersion: Environment.OSVersion.VersionString,
            UptimeSeconds: Environment.TickCount64 / 1000,
            Cpu: cpuMetrics,
            Gpu: gpuMetrics,
            Memory: memMetrics ?? new MemoryMetrics(0, 0, 0f, 0),
            StorageList: storageList,
            NetworkList: networkList
        );
    }

    // ─── CPU ────────────────────────────────────────────────────────────────

    private CpuMetrics ReadCpu(IHardware hw, int coreCount, int threadCount, float? baseClockMhz)
    {
        float totalLoad = 0f;
        float? preferredTemp = null;
        float? packagePower = null;
        float? coresPower = null;
        float smuCorePowerSum = 0f;
        int smuCorePowerCount = 0;
        int? fanRpm = null;
        float? fanPercent = null;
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
                    if (sensor.Value is > 0 and < 130)
                    {
                        temps.Add(sensor.Value.Value);
                        if (sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
                            || sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
                            || sensor.Name.Contains("Average", StringComparison.OrdinalIgnoreCase))
                        {
                            preferredTemp ??= sensor.Value.Value;
                        }
                    }
                    break;

                case SensorType.Power:
                    if (sensor.Value is > 0)
                    {
                        if (sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
                            || sensor.Name.Contains("PPT", StringComparison.OrdinalIgnoreCase)
                            || sensor.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
                        {
                            packagePower ??= sensor.Value;
                        }
                        else if (sensor.Name.Contains("Cores", StringComparison.OrdinalIgnoreCase))
                        {
                            coresPower ??= sensor.Value;
                        }
                        else if (sensor.Name.Contains("Core #", StringComparison.OrdinalIgnoreCase))
                        {
                            smuCorePowerSum += sensor.Value.Value;
                            smuCorePowerCount++;
                        }
                    }
                    break;

                case SensorType.Clock when !sensor.Name.Contains("Bus", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value is > 0)
                        clocks.Add(sensor.Value.Value);
                    break;

                case SensorType.Fan:
                    if (sensor.Value is >= 0 and < 25000)
                        fanRpm ??= (int)MathF.Round(sensor.Value.Value);
                    break;

                case SensorType.Control when sensor.Name.Contains("Fan", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value is >= 0 and <= 100)
                        fanPercent ??= sensor.Value.Value;
                    break;
            }
        });

        float? avgTemp = preferredTemp ?? (temps.Count > 0 ? temps.Average() : null);
        float? clockMhz = clocks.Count > 0 ? clocks.Max() : null; // Report maximum (boost) clock
        float? powerWatts = packagePower ?? coresPower ?? (smuCorePowerCount > 0 ? smuCorePowerSum : null);

        return new CpuMetrics(
            Name: hw.Name,
            TotalLoadPercent: totalLoad,
            CoreCount: coreCount,
            AverageTemperatureCelsius: avgTemp,
            PowerWatts: powerWatts,
            ClockMhz: clockMhz,
            BaseClockMhz: baseClockMhz,
            ThreadCount: threadCount,
            FanRpm: fanRpm,
            FanSpeedPercent: fanPercent
        );
    }

    // ─── GPU ────────────────────────────────────────────────────────────────

    private GpuMetrics ReadGpu(IHardware hw)
    {
        float coreLoad = 0f;
        float? temp = null;
        float? powerWatts = null;
        float? fanPercent = null;
        int? fanRpm = null;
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
                    if (sensor.Value is >= 0 and < 25000)
                        fanRpm ??= (int)MathF.Round(sensor.Value.Value);
                    break;

                case SensorType.Control when sensor.Name.Contains("Fan", StringComparison.OrdinalIgnoreCase):
                    if (sensor.Value is >= 0 and <= 100)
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
            MemoryClockMhz: memClock,
            FanRpm: fanRpm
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

    // ─── Motherboard / SuperIO / Cooler ─────────────────────────────────────

    private static void CollectMotherboardOrCoolerTelemetry(
        IHardware hw,
        List<(string Name, SensorType Type, float Value)> fanCandidates,
        ref float? boardCpuTemp)
    {
        float? candidateTemp = boardCpuTemp;
        ReadSensors(hw, sensor =>
        {
            if (!sensor.Value.HasValue) return;
            float val = sensor.Value.Value;

            switch (sensor.SensorType)
            {
                case SensorType.Fan when val is >= 0 and < 25000:
                    fanCandidates.Add((sensor.Name ?? string.Empty, SensorType.Fan, val));
                    break;

                case SensorType.Control when val is >= 0 and <= 100
                    && sensor.Name.Contains("Fan", StringComparison.OrdinalIgnoreCase):
                    fanCandidates.Add((sensor.Name ?? string.Empty, SensorType.Control, val));
                    break;

                case SensorType.Temperature when val is > 10 and < 125
                    && (sensor.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase)
                        || sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
                        || sensor.Name.Contains("PECI", StringComparison.OrdinalIgnoreCase)):
                    candidateTemp ??= val;
                    break;
            }
        });
        boardCpuTemp = candidateTemp;
    }

    internal static (int? CpuFanRpm, float? CpuFanPercent, int? GpuFanRpm, float? GpuFanPercent) ResolveBoardFans(
        IReadOnlyList<(string Name, SensorType Type, float Value)> candidates)
    {
        if (candidates.Count == 0) return default;

        int? cpuRpm = null;
        float? cpuPct = null;
        int? gpuRpm = null;
        float? gpuPct = null;
        int? firstNonGpuRpm = null;
        float? firstNonGpuPct = null;

        foreach (var (name, type, value) in candidates)
        {
            bool isGpu = name.Contains("GPU", StringComparison.OrdinalIgnoreCase)
                      || name.Contains("VGA", StringComparison.OrdinalIgnoreCase);

            bool isExplicitCpu = name.Contains("CPU", StringComparison.OrdinalIgnoreCase);

            if (isGpu)
            {
                if (type == SensorType.Fan) gpuRpm ??= (int)MathF.Round(value);
                else if (type == SensorType.Control) gpuPct ??= value;
                continue;
            }

            if (isExplicitCpu)
            {
                if (type == SensorType.Fan && (cpuRpm == null || name.Contains("Fan", StringComparison.OrdinalIgnoreCase)))
                    cpuRpm = (int)MathF.Round(value);
                else if (type == SensorType.Control)
                    cpuPct ??= value;
            }
            else
            {
                if (type == SensorType.Fan && firstNonGpuRpm == null && value > 0)
                    firstNonGpuRpm = (int)MathF.Round(value);
                else if (type == SensorType.Control && firstNonGpuPct == null)
                    firstNonGpuPct = value;
            }
        }

        return (
            cpuRpm ?? firstNonGpuRpm,
            cpuPct ?? firstNonGpuPct,
            gpuRpm,
            gpuPct
        );
    }

    // ─── Helpers ────────────────────────────────────────────────────────────

    private static void UpdateRecursive(IHardware hardware)
    {
        try { hardware.Update(); } catch { /* non-fatal */ }
        foreach (var sub in hardware.SubHardware)
        {
            UpdateRecursive(sub);
        }
    }

    /// <summary>Traverse hardware and all nested subhardware, calling action for each sensor.</summary>
    private static void ReadSensors(IHardware hardware, Action<ISensor> action)
    {
        foreach (var sensor in hardware.Sensors)
        {
            try { action(sensor); } catch { /* non-fatal */ }
        }

        foreach (var sub in hardware.SubHardware)
        {
            ReadSensors(sub, action);
        }
    }

    public void Dispose()
    {
        _lock.Dispose();
        _nativeTelemetry.Dispose();
        if (_isInitialized)
        {
            try { _computer.Close(); } catch { /* best-effort */ }
            _isInitialized = false;
        }

        GC.SuppressFinalize(this);
    }
}


using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Extensions.Logging;

namespace PCConsole.Hardware.Monitors;

public readonly record struct FanTelemetrySnapshot(
    int? CpuFanRpm,
    float? CpuFanPercent,
    int? GpuFanRpm,
    float? GpuFanPercent
);

/// <summary>
/// Provides OS-level telemetry fallbacks (powrprof.dll CPU clocks/base clock,
/// Windows Performance Counter / ACPI thermal zones, Win32_Processor topology,
/// and read-only ASUS ATK ACPI WMI fan telemetry when running elevated).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsNativeTelemetryProvider : IDisposable
{
    private const int ProcessorInformationLevel = 11;
    private const uint AsusCpuFanDeviceId = 0x00110013;
    private const uint AsusGpuFanDeviceId = 0x00110014;

    private readonly ILogger _logger;
    private bool _staticCpuProbed;
    private int _physicalCoreCount = Environment.ProcessorCount;
    private int _logicalThreadCount = Environment.ProcessorCount;
    private float? _cachedBaseClockMhz;

    private ManagementObjectSearcher? _thermalPerfSearcher;
    private bool _thermalPerfDisabled;

    private ManagementObjectSearcher? _acpiThermalSearcher;
    private bool _acpiThermalDisabled;

    private ManagementObject? _asusWmiInstance;
    private bool _asusWmiInitialized;
    private bool _asusWmiDisabled;

    private bool _win32FanChecked;
    private bool _win32FanSupported;
    private ManagementObjectSearcher? _win32FanSearcher;

    public WindowsNativeTelemetryProvider(ILogger logger)
    {
        _logger = logger;
    }

    public static bool IsRunningAsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public (int CoreCount, int ThreadCount, float? BaseClockMhz, float? CurrentClockMhz) ReadCpuTopologyAndClocks()
    {
        EnsureStaticCpuMetadata();

        var (ntMaxMhz, ntCurrentMhz) = ReadNtPowerInfo();
        float? baseClock = _cachedBaseClockMhz ?? ntMaxMhz;
        if (_cachedBaseClockMhz == null && ntMaxMhz is > 0)
            _cachedBaseClockMhz = ntMaxMhz;

        return (_physicalCoreCount, _logicalThreadCount, baseClock, ntCurrentMhz);
    }

    public float? ReadFallbackThermalCelsius()
    {
        if (!OperatingSystem.IsWindows()) return null;

        // 1. Non-admin OS performance counter: Win32_PerfFormattedData_Counters_ThermalZoneInformation
        if (!_thermalPerfDisabled)
        {
            try
            {
                _thermalPerfSearcher ??= new ManagementObjectSearcher(
                    @"root\cimv2",
                    "SELECT HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");

                using var results = _thermalPerfSearcher.Get();
                var readings = new List<float>();
                foreach (ManagementObject obj in results)
                {
                    using (obj)
                    {
                        float? celsius = ConvertThermalReadingToCelsius(obj["HighPrecisionTemperature"], obj["Temperature"]);
                        if (celsius.HasValue)
                            readings.Add(celsius.Value);
                    }
                }

                if (readings.Count > 0)
                    return readings.Max();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "ThermalZoneInformation performance counter unavailable; disabling fallback.");
                _thermalPerfDisabled = true;
            }
        }

        // 2. Elevated ACPI fallback: root\wmi MSAcpi_ThermalZoneTemperature
        if (!_acpiThermalDisabled)
        {
            try
            {
                _acpiThermalSearcher ??= new ManagementObjectSearcher(
                    @"root\wmi",
                    "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");

                using var results = _acpiThermalSearcher.Get();
                var readings = new List<float>();
                foreach (ManagementObject obj in results)
                {
                    using (obj)
                    {
                        float? celsius = ConvertTenthsKelvinToCelsius(obj["CurrentTemperature"]);
                        if (celsius.HasValue)
                            readings.Add(celsius.Value);
                    }
                }

                if (readings.Count > 0)
                    return readings.Max();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "MSAcpi_ThermalZoneTemperature unavailable ({Message}); disabling fallback.", ex.Message);
                _acpiThermalDisabled = true;
            }
        }

        return null;
    }

    public FanTelemetrySnapshot ReadFallbackFans()
    {
        if (!OperatingSystem.IsWindows()) return default;

        // 1. ASUS ATK ACPI WMI BIOS (available on ASUS TUF/ROG laptops when running elevated or as LocalSystem service)
        if (!_asusWmiDisabled)
        {
            var asusFans = ReadAsusWmiFans();
            if (asusFans.CpuFanRpm.HasValue || asusFans.GpuFanRpm.HasValue)
                return asusFans;
        }

        // 2. Generic Win32_Fan fallback (only keep querying if BIOS populates rows)
        if (!_win32FanChecked || _win32FanSupported)
        {
            _win32FanChecked = true;
            try
            {
                _win32FanSearcher ??= new ManagementObjectSearcher(
                    @"root\cimv2",
                    "SELECT DesiredSpeed FROM Win32_Fan");

                using var results = _win32FanSearcher.Get();
                foreach (ManagementObject obj in results)
                {
                    using (obj)
                    {
                        var speedObj = obj["DesiredSpeed"];
                        if (speedObj != null && ulong.TryParse(speedObj.ToString(), out var rpm) && rpm is > 0 and < 20000)
                        {
                            _win32FanSupported = true;
                            return new FanTelemetrySnapshot((int)rpm, null, null, null);
                        }
                    }
                }

                _win32FanSupported = false;
            }
            catch
            {
                _win32FanSupported = false;
            }
        }

        return default;
    }

    internal static int? ParseAsusDstsFanRpm(uint rawStatus)
    {
        // DSTS sets bit 16 (0x10000) when the sensor/feature is present.
        if (rawStatus == 0 || rawStatus == uint.MaxValue || (rawStatus & 0x10000u) == 0)
            return null;

        int raw = (int)(rawStatus & 0xFFFFu);
        if (raw >= 0xFFFF)
            return null;

        if (raw == 0)
            return 0;

        // Most ASUS ACPI firmware reports fan speed in units of 100 RPM (e.g. 24 => 2400 RPM),
        // while some newer BIOS versions report direct RPM (e.g. 2400).
        return raw <= 150 ? raw * 100 : raw;
    }

    internal static float? ConvertTenthsKelvinToCelsius(object? tenthsKelvinObj)
    {
        if (tenthsKelvinObj == null || !double.TryParse(tenthsKelvinObj.ToString(), out double raw) || raw <= 0)
            return null;

        float celsius = (float)(raw / 10.0 - 273.15);
        return celsius is >= 10f and <= 125f ? MathF.Round(celsius, 1) : null;
    }

    private static float? ConvertThermalReadingToCelsius(object? highPrecisionObj, object? wholeKelvinObj)
    {
        var hiPrecision = ConvertTenthsKelvinToCelsius(highPrecisionObj);
        if (hiPrecision.HasValue)
            return hiPrecision;

        if (wholeKelvinObj != null && double.TryParse(wholeKelvinObj.ToString(), out double kelvin) && kelvin > 200)
        {
            float celsius = (float)(kelvin - 273.15);
            return celsius is >= 10f and <= 125f ? MathF.Round(celsius, 1) : null;
        }

        return null;
    }

    private void EnsureStaticCpuMetadata()
    {
        if (_staticCpuProbed) return;
        _staticCpuProbed = true;

        if (!OperatingSystem.IsWindows()) return;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\cimv2",
                "SELECT MaxClockSpeed, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            using var results = searcher.Get();
            int totalCores = 0;
            int totalThreads = 0;
            float maxClock = 0f;

            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    if (obj["NumberOfCores"] != null && int.TryParse(obj["NumberOfCores"].ToString(), out int cores) && cores > 0)
                        totalCores += cores;
                    if (obj["NumberOfLogicalProcessors"] != null && int.TryParse(obj["NumberOfLogicalProcessors"].ToString(), out int threads) && threads > 0)
                        totalThreads += threads;
                    if (obj["MaxClockSpeed"] != null && float.TryParse(obj["MaxClockSpeed"].ToString(), out float mhz) && mhz > maxClock)
                        maxClock = mhz;
                }
            }

            if (totalCores > 0)
                _physicalCoreCount = totalCores;
            if (totalThreads > 0)
                _logicalThreadCount = totalThreads;
            if (maxClock > 0)
                _cachedBaseClockMhz = maxClock;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Win32_Processor query failed; falling back to Environment.ProcessorCount.");
        }
    }

    private FanTelemetrySnapshot ReadAsusWmiFans()
    {
        try
        {
            if (!_asusWmiInitialized)
            {
                _asusWmiInitialized = true;
                using var searcher = new ManagementObjectSearcher(
                    @"root\wmi",
                    "SELECT * FROM AsusAtkWmi_WMNB");
                using var results = searcher.Get();
                foreach (ManagementObject obj in results)
                {
                    _asusWmiInstance = obj;
                    break;
                }

                if (_asusWmiInstance == null)
                {
                    _asusWmiDisabled = true;
                    return default;
                }
            }

            if (_asusWmiInstance == null)
            {
                _asusWmiDisabled = true;
                return default;
            }

            int? cpuRpm = InvokeAsusDstsFan(_asusWmiInstance, AsusCpuFanDeviceId);
            int? gpuRpm = InvokeAsusDstsFan(_asusWmiInstance, AsusGpuFanDeviceId);
            return new FanTelemetrySnapshot(cpuRpm, null, gpuRpm, null);
        }
        catch (ManagementException ex) when (
            ex.ErrorCode is ManagementStatus.AccessDenied or ManagementStatus.InvalidClass or ManagementStatus.NotFound)
        {
            _logger.LogDebug("ASUS WMI fan interface unavailable ({Status}); disabling fallback.", ex.ErrorCode);
            _asusWmiDisabled = true;
        }
        catch (UnauthorizedAccessException)
        {
            _logger.LogDebug("ASUS WMI fan interface requires elevated privileges; disabling fallback.");
            _asusWmiDisabled = true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "ASUS WMI fan query failed; disabling fallback.");
            _asusWmiDisabled = true;
        }

        return default;
    }

    private static int? InvokeAsusDstsFan(ManagementObject instance, uint deviceId)
    {
        using var inParams = instance.GetMethodParameters("DSTS");
        inParams["Device_ID"] = deviceId;
        using var outParams = instance.InvokeMethod("DSTS", inParams, null);
        if (outParams?["device_status"] == null)
            return null;

        uint status = Convert.ToUInt32(outParams["device_status"]);
        return ParseAsusDstsFanRpm(status);
    }

    private static (float? MaxMhz, float? CurrentMhz) ReadNtPowerInfo()
    {
        if (!OperatingSystem.IsWindows())
            return (null, null);

        int count = Math.Max(1, Environment.ProcessorCount);
        int structSize = Marshal.SizeOf<ProcessorPowerInformation>();
        int bufferSize = structSize * count;
        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);

        try
        {
            uint status = CallNtPowerInformation(ProcessorInformationLevel, IntPtr.Zero, 0, buffer, (uint)bufferSize);
            if (status != 0)
                return (null, null);

            uint maxMhz = 0;
            uint maxCurrentMhz = 0;

            for (int i = 0; i < count; i++)
            {
                IntPtr ptr = IntPtr.Add(buffer, i * structSize);
                var info = Marshal.PtrToStructure<ProcessorPowerInformation>(ptr);
                if (info.MaxMhz > maxMhz) maxMhz = info.MaxMhz;
                if (info.CurrentMhz > maxCurrentMhz) maxCurrentMhz = info.CurrentMhz;
            }

            return (
                maxMhz > 0 ? maxMhz : null,
                maxCurrentMhz > 0 ? maxCurrentMhz : null
            );
        }
        catch
        {
            return (null, null);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPowerInformation
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint CallNtPowerInformation(
        int InformationLevel,
        IntPtr InputBuffer,
        uint InputBufferLength,
        IntPtr OutputBuffer,
        uint OutputBufferLength
    );

    public void Dispose()
    {
        _thermalPerfSearcher?.Dispose();
        _acpiThermalSearcher?.Dispose();
        _asusWmiInstance?.Dispose();
        _win32FanSearcher?.Dispose();
    }
}

using System.Management;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Hardware.Commands;

public class WindowsDisplayManager : IDisplayManager
{
    private readonly ILogger<WindowsDisplayManager> _logger;

    public WindowsDisplayManager(ILogger<WindowsDisplayManager> logger)
    {
        _logger = logger;
    }

    public (bool Supported, int Brightness, string? Error) GetBrightness()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightness"));
            using var collection = searcher.Get();

            foreach (ManagementObject mo in collection)
            {
                using (mo)
                {
                    if (mo["CurrentBrightness"] != null)
                    {
                        int brightness = Convert.ToInt32(mo["CurrentBrightness"]);
                        return (true, Math.Clamp(brightness, 0, 100), null);
                    }
                }
            }

            return (false, 0, "No supported internal or DDC-compatible display monitors found via WMI.");
        }
        catch (ManagementException ex)
        {
            _logger.LogDebug(ex, "WMI query for brightness returned management exception (monitor likely unsupported).");
            return (false, 0, $"Display brightness control unsupported: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error reading display brightness.");
            return (false, 0, $"Error querying display brightness: {ex.Message}");
        }
    }

    public (bool Success, string Message) SetBrightness(int brightnessPercent)
    {
        int clamped = Math.Clamp(brightnessPercent, 0, 100);

        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods"));
            using var collection = searcher.Get();

            bool updatedAny = false;
            foreach (ManagementObject mo in collection)
            {
                using (mo)
                {
                    // WmiSetBrightness takes uint32 Timeout, uint8 Brightness
                    mo.InvokeMethod("WmiSetBrightness", new object[] { 1, (byte)clamped });
                    updatedAny = true;
                }
            }

            if (updatedAny)
            {
                return (true, $"Brightness set to {clamped}%");
            }

            return (false, "External or desktop monitor does not support software brightness control via WMI.");
        }
        catch (ManagementException ex)
        {
            _logger.LogWarning(ex, "Display brightness method unsupported on current display.");
            return (false, $"Display brightness control unsupported on this monitor: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to set display brightness to {Percent}%", clamped);
            return (false, $"Failed to set display brightness: {ex.Message}");
        }
    }
}

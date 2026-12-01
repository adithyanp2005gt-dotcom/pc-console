using PCConsole.Core.Models.Protocol;

namespace PCConsole.Hardware.Commands;

public class CommandValidator
{
    private static readonly HashSet<string> ValidPowerActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "shutdown",
        "restart",
        "sleep",
        "lock"
    };

    public static (bool IsValid, string? ErrorReason) ValidatePowerAction(PowerActionPayload? payload)
    {
        if (payload == null)
            return (false, "Missing power action payload.");

        if (string.IsNullOrWhiteSpace(payload.Action))
            return (false, "Power action cannot be empty.");

        string action = payload.Action.Trim().ToLowerInvariant();
        if (!ValidPowerActions.Contains(action))
            return (false, $"Invalid power action '{payload.Action}'. Allowed: shutdown, restart, sleep, lock.");

        if ((action == "shutdown" || action == "restart") && !payload.Confirmed)
            return (false, $"Action '{action}' requires explicit confirmation (confirmed: true).");

        return (true, null);
    }

    public static (bool IsValid, string? ErrorReason) ValidateVolume(VolumePayload? payload)
    {
        if (payload == null)
            return (false, "Missing volume payload.");

        if (payload.VolumePercent < 0f || payload.VolumePercent > 100f)
            return (false, $"Volume percent must be between 0 and 100 (got {payload.VolumePercent}).");

        return (true, null);
    }

    public static (bool IsValid, string? ErrorReason) ValidateBrightness(BrightnessPayload? payload)
    {
        if (payload == null)
            return (false, "Missing brightness payload.");

        if (payload.BrightnessPercent < 0 || payload.BrightnessPercent > 100)
            return (false, $"Brightness percent must be between 0 and 100 (got {payload.BrightnessPercent}).");

        return (true, null);
    }

    public static (bool IsValid, string? ErrorReason) ValidateProcessKill(ProcessKillPayload? payload)
    {
        if (payload == null)
            return (false, "Missing process kill payload.");

        if (payload.Pid <= 4)
            return (false, $"Cannot kill System or root process (PID {payload.Pid}).");

        if (payload.Pid == Environment.ProcessId)
            return (false, "PC Console Agent cannot kill its own process.");

        return (true, null);
    }

    public static (bool IsValid, string? ErrorReason) ValidateAppLaunch(ApplicationLaunchPayload? payload, IReadOnlyList<string> allowlist)
    {
        if (payload == null || string.IsNullOrWhiteSpace(payload.AppKey))
            return (false, "Missing application launch key.");

        if (!allowlist.Contains(payload.AppKey.Trim(), StringComparer.OrdinalIgnoreCase))
            return (false, $"Application key '{payload.AppKey}' is not on the permitted allowlist.");

        return (true, null);
    }
}

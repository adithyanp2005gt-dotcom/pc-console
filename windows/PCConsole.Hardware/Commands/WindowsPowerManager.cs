using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Hardware.Commands;

public class WindowsPowerManager : IPowerManager
{
    private readonly ILogger<WindowsPowerManager> _logger;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public WindowsPowerManager(ILogger<WindowsPowerManager> logger)
    {
        _logger = logger;
    }

    public Task<CommandResult> ExecutePowerActionAsync(string action, bool confirmed, CancellationToken cancellationToken = default)
    {
        string normalized = action.Trim().ToLowerInvariant();

        switch (normalized)
        {
            case "lock":
                return Task.FromResult(LockWorkstation());

            case "sleep":
                return Task.FromResult(Sleep());

            case "shutdown":
                if (!confirmed)
                {
                    _logger.LogWarning("Shutdown rejected: Explicit user confirmation required.");
                    return Task.FromResult(new CommandResult(false, "Explicit user confirmation required for shutdown."));
                }
                return Task.FromResult(ExecuteShutdown(restart: false));

            case "restart":
                if (!confirmed)
                {
                    _logger.LogWarning("Restart rejected: Explicit user confirmation required.");
                    return Task.FromResult(new CommandResult(false, "Explicit user confirmation required for restart."));
                }
                return Task.FromResult(ExecuteShutdown(restart: true));

            default:
                _logger.LogWarning("Unknown power action requested: {Action}", action);
                return Task.FromResult(new CommandResult(false, $"Unknown power action '{action}'. Supported actions: shutdown, restart, sleep, lock."));
        }
    }

    public CommandResult LockWorkstation()
    {
        try
        {
            _logger.LogInformation("Executing Workstation Lock via user32.dll...");
            bool success = LockWorkStation();
            if (success)
            {
                return new CommandResult(true, "Workstation locked successfully.");
            }
            int err = Marshal.GetLastWin32Error();
            return new CommandResult(false, $"Failed to lock workstation. Win32 error code: {err}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while locking workstation.");
            return new CommandResult(false, $"Exception locking workstation: {ex.Message}");
        }
    }

    private CommandResult Sleep()
    {
        try
        {
            _logger.LogInformation("Entering system sleep via powrprof.dll...");
            bool success = SetSuspendState(false, true, false);
            if (success)
            {
                return new CommandResult(true, "System entering sleep state.");
            }
            int err = Marshal.GetLastWin32Error();
            return new CommandResult(false, $"Failed to enter sleep state. Win32 error code: {err}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception during sleep transition.");
            return new CommandResult(false, $"Exception putting system to sleep: {ex.Message}");
        }
    }

    private CommandResult ExecuteShutdown(bool restart)
    {
        try
        {
            string flag = restart ? "/r" : "/s";
            string desc = restart ? "Restart" : "Shutdown";
            _logger.LogInformation("Initiating verified system {Action}...", desc);

            // Directly invoke standard Windows shutdown executable without shell string execution
            var psi = new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = $"{flag} /t 5 /c \"Initiated from authenticated PC Console\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            return new CommandResult(true, $"{desc} command initiated successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to invoke shutdown executable.");
            return new CommandResult(false, $"Failed to invoke shutdown: {ex.Message}");
        }
    }
}

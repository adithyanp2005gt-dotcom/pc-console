using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Hardware.Commands;

public class WindowsAppLauncher : IAppLauncher
{
    private readonly ILogger<WindowsAppLauncher> _logger;

    // Strict allowlist of safe system tools and applications
    private static readonly Dictionary<string, (string ExePath, string Arguments, string DisplayName)> Allowlist =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["calc"] = ("calc.exe", "", "Calculator"),
            ["calculator"] = ("calc.exe", "", "Calculator"),
            ["notepad"] = ("notepad.exe", "", "Notepad"),
            ["taskmgr"] = ("taskmgr.exe", "", "Task Manager"),
            ["taskmanager"] = ("taskmgr.exe", "", "Task Manager"),
            ["cmd"] = ("cmd.exe", "", "Command Prompt"),
            ["terminal"] = ("cmd.exe", "", "Command Prompt"),
            ["explorer"] = ("explorer.exe", "", "File Explorer"),
            ["browser"] = ("https://www.google.com", "", "Default Web Browser")
        };

    public WindowsAppLauncher(ILogger<WindowsAppLauncher> logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<string> GetAllowlistedAppKeys()
    {
        return Allowlist.Keys.ToList();
    }

    public bool LaunchApplication(string appKey, out string message)
    {
        if (string.IsNullOrWhiteSpace(appKey))
        {
            message = "Application key cannot be empty.";
            return false;
        }

        string trimmed = appKey.Trim();

        if (!Allowlist.TryGetValue(trimmed, out var entry))
        {
            _logger.LogWarning("Rejected launch request for non-allowlisted application key: '{Key}'", appKey);
            message = $"Application '{appKey}' is not on the permitted allowlist.";
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            message = "Application launching is only supported on Windows.";
            return false;
        }

        var desktopName = GetCurrentDesktopName();
        using var currentProcess = Process.GetCurrentProcess();
        string? desktopIssue = ValidateInteractiveDesktop(
            Environment.UserInteractive,
            currentProcess.SessionId,
            desktopName);
        if (desktopIssue != null)
        {
            _logger.LogWarning(
                "Blocked launching '{DisplayName}' ({Target}): {Reason}",
                entry.DisplayName,
                entry.ExePath,
                desktopIssue);
            message = desktopIssue;
            return false;
        }

        try
        {
            _logger.LogInformation("Launching allowlisted application '{DisplayName}' ({Target})", entry.DisplayName, entry.ExePath);

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var psi = new ProcessStartInfo
            {
                FileName = entry.ExePath,
                Arguments = entry.Arguments,
                UseShellExecute = true,
                WorkingDirectory = Directory.Exists(userProfile) ? userProfile : Environment.CurrentDirectory
            };

            StartShellExecuteOnStaThread(psi);
            message = $"Successfully launched {entry.DisplayName}.";
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to launch application '{DisplayName}'", entry.DisplayName);
            message = $"Error launching {entry.DisplayName}: {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Validates whether the current process can display GUI applications on the user's interactive desktop.
    /// Returns null if interactive; otherwise returns a diagnostic error message.
    /// </summary>
    public static string? ValidateInteractiveDesktop(bool isUserInteractive, int sessionId, string? desktopName)
    {
        if (!isUserInteractive || sessionId == 0)
        {
            return $"PC Console Agent is running in a non-interactive Windows session (Session {sessionId}). " +
                   "Start PCConsole.Agent directly in your signed-in Windows desktop session so launched apps appear on screen.";
        }

        if (!string.IsNullOrWhiteSpace(desktopName) &&
            !string.Equals(desktopName, "Default", StringComparison.OrdinalIgnoreCase))
        {
            return $"PC Console Agent is running on isolated desktop '{desktopName}' instead of the interactive 'Default' desktop. " +
                   "Close this agent instance and start PCConsole.Agent directly from your Windows desktop (e.g. Start-PCConsoleAgent.bat).";
        }

        return null;
    }

    private static void StartShellExecuteOnStaThread(ProcessStartInfo psi)
    {
        Exception? startError = null;
        var completed = new ManualResetEventSlim(false);

        // ShellExecuteEx (URL handlers, packaged Store aliases, UAC manifests, Explorer delegation)
        // requires an STA thread for full Windows Shell/COM compatibility.
        var staThread = new Thread(() =>
        {
            try
            {
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                startError = ex;
            }
            finally
            {
                completed.Set();
            }
        })
        {
            IsBackground = true,
            Name = "PCConsole-AppLaunch-STA"
        };

        if (OperatingSystem.IsWindows())
        {
            staThread.SetApartmentState(ApartmentState.STA);
        }

        staThread.Start();

        if (!completed.Wait(TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException($"Timed out waiting for Windows Shell to start '{psi.FileName}'.");
        }

        if (startError != null)
        {
            ExceptionDispatchInfo.Capture(startError).Throw();
        }
    }

    private static string? GetCurrentDesktopName()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        IntPtr hDesktop = GetThreadDesktop(GetCurrentThreadId());
        if (hDesktop == IntPtr.Zero)
        {
            return null;
        }

        const int uoiName = 2;
        byte[] buffer = new byte[512];
        if (!GetUserObjectInformation(hDesktop, uoiName, buffer, buffer.Length, out int bytesNeeded))
        {
            return null;
        }

        int charLength = Math.Min(bytesNeeded, buffer.Length);
        return Encoding.Unicode.GetString(buffer, 0, charLength).TrimEnd('\0');
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserObjectInformation(
        IntPtr hObj,
        int nIndex,
        [Out] byte[] pvInfo,
        int nLength,
        out int lpnLengthNeeded);
}

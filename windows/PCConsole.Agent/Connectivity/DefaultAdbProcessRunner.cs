using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace PCConsole.Agent.Connectivity;

public class DefaultAdbProcessRunner : IAdbProcessRunner
{
    private readonly ILogger<DefaultAdbProcessRunner> _logger;

    public DefaultAdbProcessRunner(ILogger<DefaultAdbProcessRunner> logger)
    {
        _logger = logger;
    }

    public string? FindAdbPath()
    {
        // 1. Check explicit environment override
        string? envAdb = Environment.GetEnvironmentVariable("ADB_PATH");
        if (!string.IsNullOrWhiteSpace(envAdb) && File.Exists(envAdb))
        {
            return envAdb;
        }

        // 2. Check alongside executable (portable / bundled platform-tools)
        string baseDir = AppContext.BaseDirectory;
        string bundledDirect = Path.Combine(baseDir, "adb.exe");
        if (File.Exists(bundledDirect)) return bundledDirect;
        string bundledPlatformTools = Path.Combine(baseDir, "platform-tools", "adb.exe");
        if (File.Exists(bundledPlatformTools)) return bundledPlatformTools;

        // 2. Check ANDROID_HOME / ANDROID_SDK_ROOT
        string? androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME") 
                              ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        if (!string.IsNullOrWhiteSpace(androidHome))
        {
            string candidate = Path.Combine(androidHome, "platform-tools", "adb.exe");
            if (File.Exists(candidate)) return candidate;
        }

        // 3. Check standard Windows LocalAppData path
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string defaultSdkAdb = Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe");
        if (File.Exists(defaultSdkAdb)) return defaultSdkAdb;

        // 4. Check Program Files
        string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string progFilesAdb = Path.Combine(progFiles, "Android", "platform-tools", "adb.exe");
        if (File.Exists(progFilesAdb)) return progFilesAdb;

        string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string progFilesX86Adb = Path.Combine(progFilesX86, "Android", "android-sdk", "platform-tools", "adb.exe");
        if (File.Exists(progFilesX86Adb)) return progFilesX86Adb;

        // 5. Search directories in PATH
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            var paths = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var dir in paths)
            {
                try
                {
                    string candidate = Path.Combine(dir, "adb.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch
                {
                    // Ignore invalid path entries in PATH
                }
            }
        }

        return null;
    }

    public async Task<ProcessRunResult> RunAdbAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = adbPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linkedCts.CancelAfter(timeout);

        try
        {
            process.Start();

            var readStdoutTask = Task.Run(async () =>
            {
                var buffer = new char[4096];
                int read;
                while ((read = await process.StandardOutput.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    stdoutBuilder.Append(buffer, 0, read);
                }
            });

            var readStderrTask = Task.Run(async () =>
            {
                var buffer = new char[4096];
                int read;
                while ((read = await process.StandardError.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    stderrBuilder.Append(buffer, 0, read);
                }
            });

            await process.WaitForExitAsync(linkedCts.Token);
            await Task.WhenAll(readStdoutTask, readStderrTask);

            return new ProcessRunResult(process.ExitCode, stdoutBuilder.ToString().Trim(), stderrBuilder.ToString().Trim());
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to kill timed out ADB process.");
            }

            return new ProcessRunResult(-1, stdoutBuilder.ToString().Trim(), "ADB command timed out or was cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to execute ADB command.");
            return new ProcessRunResult(-1, string.Empty, $"Execution error: {ex.Message}");
        }
    }
}

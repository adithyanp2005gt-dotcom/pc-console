using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Processes;

namespace PCConsole.Hardware.Processes;

/// <summary>
/// Windows process monitor using System.Diagnostics.Process.
/// CPU percentage is calculated from successive TotalProcessorTime samples
/// divided by elapsed wall-clock time, normalized across all logical processors.
/// </summary>
public class WindowsProcessService : IProcessManager
{
    private readonly ILogger<WindowsProcessService> _logger;
    private readonly int _logicalProcessorCount;

    // PID → (lastCpuTime, lastSampleTime)
    private readonly ConcurrentDictionary<int, (TimeSpan CpuTime, DateTime SampleTime)> _cpuSamples = new();

    // Denylist of protected system processes that must NEVER be terminated
    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system",
        "idle",
        "registry",
        "smss",
        "csrss",
        "wininit",
        "services",
        "lsass",
        "winlogon",
        "svchost",
        "fontdrvhost",
        "dwm",
        "explorer",
        "securityhealthservice",
        "spoolsv",
        "runtimebroker"
    };

    public WindowsProcessService(ILogger<WindowsProcessService> logger)
    {
        _logger = logger;
        _logicalProcessorCount = Math.Max(1, Environment.ProcessorCount);
    }

    public Task<IReadOnlyList<ProcessItem>> GetProcessesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        Process[] snapshot;
        try
        {
            snapshot = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate processes.");
            return Task.FromResult<IReadOnlyList<ProcessItem>>(Array.Empty<ProcessItem>());
        }

        var items = new List<ProcessItem>(snapshot.Length);

        foreach (var p in snapshot)
        {
            try
            {
                long workingSet = 0;
                int threadCount = 0;
                float cpuPercent = 0f;
                string priority = "Normal";

                try { workingSet = p.WorkingSet64; } catch { /* access denied */ }
                try { threadCount = p.Threads.Count; } catch { /* access denied */ }
                try { priority = p.PriorityClass.ToString(); } catch { /* access denied */ }

                cpuPercent = CalculateCpuPercent(p, now);

                items.Add(new ProcessItem(
                    Pid: p.Id,
                    Name: p.ProcessName,
                    CpuPercent: cpuPercent,
                    MemoryWorkingSetBytes: workingSet,
                    ThreadCount: threadCount,
                    PriorityClass: priority
                ));
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or UnauthorizedAccessException)
            {
                // Process exited between snapshot and read — skip silently
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Unexpected error reading process {Pid}", p.Id);
            }
            finally
            {
                p.Dispose();
            }
        }

        // Clean up stale cache entries for processes that no longer exist
        var activePids = new HashSet<int>(items.Select(i => i.Pid));
        foreach (var pid in _cpuSamples.Keys.Where(k => !activePids.Contains(k)).ToList())
            _cpuSamples.TryRemove(pid, out _);

        // Sort by CPU descending, then by memory descending
        items.Sort((a, b) =>
        {
            int cmp = b.CpuPercent.CompareTo(a.CpuPercent);
            return cmp != 0 ? cmp : b.MemoryWorkingSetBytes.CompareTo(a.MemoryWorkingSetBytes);
        });

        return Task.FromResult<IReadOnlyList<ProcessItem>>(items);
    }

    public Task<bool> KillProcessAsync(int pid, bool force = false, CancellationToken cancellationToken = default)
    {
        // 1. Guard against non-positive PIDs and core System processes (PID 0, 4)
        if (pid <= 4)
        {
            _logger.LogWarning("Termination rejected: Cannot terminate System or Idle process (PID: {Pid}).", pid);
            return Task.FromResult(false);
        }

        // 2. Prevent the agent from terminating itself
        int selfPid = Environment.ProcessId;
        if (pid == selfPid)
        {
            _logger.LogWarning("Termination rejected: PC Console Agent cannot terminate its own process (PID: {Pid}).", pid);
            return Task.FromResult(false);
        }

        try
        {
            // 3. Validate process ID immediately before termination
            using var process = Process.GetProcessById(pid);

            // 4. Verify process has not already exited
            if (process.HasExited)
            {
                _logger.LogInformation("Process {Pid} has already exited.", pid);
                _cpuSamples.TryRemove(pid, out _);
                return Task.FromResult(true);
            }

            // 5. Guard against critical Windows system processes by process name
            string procName = process.ProcessName;
            if (ProtectedProcessNames.Contains(procName))
            {
                _logger.LogWarning("Termination rejected: Protected system process '{ProcName}' (PID: {Pid}) cannot be terminated.", procName, pid);
                return Task.FromResult(false);
            }

            // 6. Terminate process
            if (force)
            {
                process.Kill(entireProcessTree: true);
            }
            else
            {
                bool closed = process.CloseMainWindow();
                if (!closed)
                {
                    process.Kill(entireProcessTree: false);
                }
            }

            _cpuSamples.TryRemove(pid, out _);
            _logger.LogInformation("Successfully terminated process '{ProcName}' (PID: {Pid}, Force: {Force})", procName, pid, force);
            return Task.FromResult(true);
        }
        catch (ArgumentException)
        {
            // Process does not exist or has already exited
            _logger.LogInformation("Process {Pid} does not exist or has already exited.", pid);
            _cpuSamples.TryRemove(pid, out _);
            return Task.FromResult(false);
        }
        catch (Win32Exception ex)
        {
            _logger.LogWarning(ex, "Access denied or Win32 error terminating process {Pid}", pid);
            return Task.FromResult(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to kill process {Pid}", pid);
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// Calculate CPU % for the given process by diffing TotalProcessorTime
    /// against the previous sample. First sample always returns 0.
    /// </summary>
    private float CalculateCpuPercent(Process p, DateTime now)
    {
        try
        {
            var currentCpu = p.TotalProcessorTime;
            if (_cpuSamples.TryGetValue(p.Id, out var prev))
            {
                var elapsed = (now - prev.SampleTime).TotalSeconds;
                if (elapsed > 0)
                {
                    var cpuUsed = (currentCpu - prev.CpuTime).TotalSeconds;
                    float percent = (float)(cpuUsed / elapsed / _logicalProcessorCount * 100.0);
                    _cpuSamples[p.Id] = (currentCpu, now);
                    return Math.Clamp(percent, 0f, 100f);
                }
            }

            // First sample — store baseline, return 0
            _cpuSamples[p.Id] = (currentCpu, now);
        }
        catch
        {
            // TotalProcessorTime may throw for system/protected processes
        }

        return 0f;
    }
}


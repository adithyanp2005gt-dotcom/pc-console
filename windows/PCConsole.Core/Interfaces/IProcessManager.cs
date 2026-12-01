using PCConsole.Core.Models.Processes;

namespace PCConsole.Core.Interfaces;

public interface IProcessManager
{
    Task<IReadOnlyList<ProcessItem>> GetProcessesAsync(CancellationToken cancellationToken = default);
    Task<bool> KillProcessAsync(int pid, bool force = false, CancellationToken cancellationToken = default);
}


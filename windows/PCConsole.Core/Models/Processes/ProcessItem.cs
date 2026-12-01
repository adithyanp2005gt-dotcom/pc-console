namespace PCConsole.Core.Models.Processes;

public record ProcessItem(
    int Pid,
    string Name,
    float CpuPercent,
    long MemoryWorkingSetBytes,
    int ThreadCount,
    string PriorityClass
);


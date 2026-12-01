using Microsoft.Extensions.Logging.Abstractions;
using PCConsole.Hardware.Processes;
using Xunit;

namespace PCConsole.Tests;

public class ProcessManagerTests
{
    [Fact]
    public async Task WindowsProcessService_ReturnsActiveProcesses()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.NotEmpty(processes);
        Assert.Contains(processes, p => p.Pid > 0 && !string.IsNullOrWhiteSpace(p.Name));
    }

    [Fact]
    public async Task WindowsProcessService_AllProcessesHaveValidPid()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.True(p.Pid >= 0));
    }

    [Fact]
    public async Task WindowsProcessService_AllProcessesHaveNonNullName()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.False(string.IsNullOrWhiteSpace(p.Name)));
    }

    [Fact]
    public async Task WindowsProcessService_CpuPercentIsZeroOnFirstCall()
    {
        // First call always returns 0% CPU (no previous sample baseline)
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.Equal(0f, p.CpuPercent));
    }

    [Fact]
    public async Task WindowsProcessService_CpuPercentIsNonNegativeOnSecondCall()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        await service.GetProcessesAsync(); // baseline

        await Task.Delay(500); // wait for measurable CPU time

        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.True(p.CpuPercent >= 0f, $"CPU% negative on PID {p.Pid}"));
        Assert.All(processes, p => Assert.True(p.CpuPercent <= 100f, $"CPU% > 100 on PID {p.Pid}: {p.CpuPercent}"));
    }

    [Fact]
    public async Task WindowsProcessService_SortedByCpuThenMemory()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        await service.GetProcessesAsync(); // baseline
        await Task.Delay(300);
        var processes = await service.GetProcessesAsync();

        for (int i = 0; i < processes.Count - 1; i++)
        {
            var a = processes[i];
            var b = processes[i + 1];

            if (a.CpuPercent == b.CpuPercent)
            {
                Assert.True(a.MemoryWorkingSetBytes >= b.MemoryWorkingSetBytes,
                    $"Sort violation at index {i}: {a.Name} RAM {a.MemoryWorkingSetBytes} < {b.Name} RAM {b.MemoryWorkingSetBytes}");
            }
            else
            {
                Assert.True(a.CpuPercent >= b.CpuPercent,
                    $"Sort violation at index {i}: {a.Name} CPU {a.CpuPercent} < {b.Name} CPU {b.CpuPercent}");
            }
        }
    }

    [Fact]
    public async Task WindowsProcessService_MemoryIsNonNegative()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.True(p.MemoryWorkingSetBytes >= 0));
    }

    [Fact]
    public async Task WindowsProcessService_ThreadCountIsNonNegative()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var processes = await service.GetProcessesAsync();

        Assert.All(processes, p => Assert.True(p.ThreadCount >= 0));
    }

    [Fact]
    public async Task WindowsProcessService_KillNonExistentProcess_ReturnsFalse()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);
        var result = await service.KillProcessAsync(999999999);
        Assert.False(result);
    }

    [Fact]
    public async Task WindowsProcessService_MultipleCallsDoNotThrow()
    {
        var service = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);

        var ex = await Record.ExceptionAsync(async () =>
        {
            await service.GetProcessesAsync();
            await Task.Delay(100);
            await service.GetProcessesAsync();
            await Task.Delay(100);
            await service.GetProcessesAsync();
        });

        Assert.Null(ex);
    }
}

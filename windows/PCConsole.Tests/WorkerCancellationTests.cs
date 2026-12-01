using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PCConsole.Agent;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Metrics;
using PCConsole.Core.Models.Processes;
using Xunit;

namespace PCConsole.Tests;

/// <summary>
/// Tests that the Worker background service starts, broadcasts metrics, and
/// shuts down cleanly on cancellation — without requiring real hardware.
/// </summary>
public class WorkerCancellationTests
{
    private static SystemMetrics MakeMetrics() => new(
        Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        MachineName: "TEST-PC",
        OsVersion: "Windows 11",
        UptimeSeconds: 100,
        Cpu: new CpuMetrics("Test CPU", 10f, 4),
        Gpu: new GpuMetrics("Test GPU", 20f, 512, 4096),
        Memory: new MemoryMetrics(2_000_000_000, 8_000_000_000, 25f, 6_000_000_000),
        StorageList: Array.Empty<StorageMetrics>(),
        NetworkList: Array.Empty<NetworkMetrics>()
    );

    [Fact]
    public async Task Worker_StartsAndStopsCleanly()
    {
        // Arrange
        var mockHardware = new Mock<IHardwareMonitor>();
        mockHardware.Setup(h => h.InitializeAsync(It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
        mockHardware.Setup(h => h.GetCurrentMetricsAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(MakeMetrics());

        var mockProcesses = new Mock<IProcessManager>();
        mockProcesses.Setup(p => p.GetProcessesAsync(It.IsAny<CancellationToken>()))
                     .ReturnsAsync(Array.Empty<ProcessItem>());

        var mockStorage = new Mock<IEventStorage>();
        mockStorage.Setup(s => s.InitializeAsync(It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);
        mockStorage.Setup(s => s.LogEventAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        var mockServer = new Mock<IConsoleServer>();
        mockServer.Setup(s => s.StartAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.StopAsync(It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.BroadcastMetricsAsync(It.IsAny<SystemMetrics>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.SetupGet(s => s.ConnectedClientsCount).Returns(1);
        mockServer.SetupGet(s => s.AuthenticatedClientsCount).Returns(1);

        var worker = new Worker(
            NullLogger<Worker>.Instance,
            mockHardware.Object,
            mockProcesses.Object,
            mockStorage.Object,
            mockServer.Object
        );

        using var cts = new CancellationTokenSource();

        // Act — start worker, let it run briefly, then cancel
        var workerTask = worker.StartAsync(cts.Token);
        await Task.Delay(1500); // let at least one tick run
        cts.Cancel();

        var stopTask = worker.StopAsync(CancellationToken.None);
        var completed = await Task.WhenAny(stopTask, Task.Delay(5000));

        // Assert
        Assert.Equal(stopTask, completed); // must stop within 5 s
        mockHardware.Verify(h => h.InitializeAsync(It.IsAny<CancellationToken>()), Times.Once);
        mockServer.Verify(s => s.StartAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
        mockServer.Verify(s => s.StopAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Worker_BroadcastsMetrics_WhenClientsConnected()
    {
        // Arrange
        var mockHardware = new Mock<IHardwareMonitor>();
        mockHardware.Setup(h => h.InitializeAsync(It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
        mockHardware.Setup(h => h.GetCurrentMetricsAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(MakeMetrics());

        var mockProcesses = new Mock<IProcessManager>();
        mockProcesses.Setup(p => p.GetProcessesAsync(It.IsAny<CancellationToken>()))
                     .ReturnsAsync(Array.Empty<ProcessItem>());

        var mockStorage = new Mock<IEventStorage>();
        mockStorage.Setup(s => s.InitializeAsync(It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);
        mockStorage.Setup(s => s.LogEventAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        int broadcastCount = 0;
        var mockServer = new Mock<IConsoleServer>();
        mockServer.Setup(s => s.StartAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.StopAsync(It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.BroadcastMetricsAsync(It.IsAny<SystemMetrics>(), It.IsAny<CancellationToken>()))
                  .Callback(() => Interlocked.Increment(ref broadcastCount))
                  .Returns(Task.CompletedTask);
        mockServer.SetupGet(s => s.ConnectedClientsCount).Returns(1);
        mockServer.SetupGet(s => s.AuthenticatedClientsCount).Returns(1);

        var worker = new Worker(
            NullLogger<Worker>.Instance,
            mockHardware.Object,
            mockProcesses.Object,
            mockStorage.Object,
            mockServer.Object
        );

        using var cts = new CancellationTokenSource();

        // Act
        var workerTask = worker.StartAsync(cts.Token);
        await Task.Delay(2200); // ~2 ticks at 1 s each
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        // Assert: at least 1 broadcast happened
        Assert.True(broadcastCount >= 1,
            $"Expected at least 1 broadcast but got {broadcastCount}");
    }

    [Fact]
    public async Task Worker_SkipsBroadcast_WhenNoClientsConnected()
    {
        // Arrange
        var mockHardware = new Mock<IHardwareMonitor>();
        mockHardware.Setup(h => h.InitializeAsync(It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
        mockHardware.Setup(h => h.GetCurrentMetricsAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(MakeMetrics());

        var mockProcesses = new Mock<IProcessManager>();
        var mockStorage = new Mock<IEventStorage>();
        mockStorage.Setup(s => s.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        mockStorage.Setup(s => s.LogEventAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        int broadcastCount = 0;
        var mockServer = new Mock<IConsoleServer>();
        mockServer.Setup(s => s.StartAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.StopAsync(It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.BroadcastMetricsAsync(It.IsAny<SystemMetrics>(), It.IsAny<CancellationToken>()))
                  .Callback(() => Interlocked.Increment(ref broadcastCount))
                  .Returns(Task.CompletedTask);
        // No connected clients
        mockServer.SetupGet(s => s.ConnectedClientsCount).Returns(0);
        mockServer.SetupGet(s => s.AuthenticatedClientsCount).Returns(0);

        var worker = new Worker(
            NullLogger<Worker>.Instance,
            mockHardware.Object,
            mockProcesses.Object,
            mockStorage.Object,
            mockServer.Object
        );

        using var cts = new CancellationTokenSource();

        // Act
        var workerTask = worker.StartAsync(cts.Token);
        await Task.Delay(2200);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        // Assert: no broadcasts when no clients
        Assert.Equal(0, broadcastCount);
    }

    [Fact]
    public async Task Worker_ContinuesAfterHardwareException()
    {
        // Arrange — hardware throws on every call; worker must not crash
        int callCount = 0;
        var mockHardware = new Mock<IHardwareMonitor>();
        mockHardware.Setup(h => h.InitializeAsync(It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
        mockHardware.Setup(h => h.GetCurrentMetricsAsync(It.IsAny<CancellationToken>()))
                    .Callback(() => Interlocked.Increment(ref callCount))
                    .ThrowsAsync(new InvalidOperationException("Simulated hardware failure"));

        var mockProcesses = new Mock<IProcessManager>();
        var mockStorage = new Mock<IEventStorage>();
        mockStorage.Setup(s => s.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        mockStorage.Setup(s => s.LogEventAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        var mockServer = new Mock<IConsoleServer>();
        mockServer.Setup(s => s.StartAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.Setup(s => s.StopAsync(It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        mockServer.SetupGet(s => s.ConnectedClientsCount).Returns(1);
        mockServer.SetupGet(s => s.AuthenticatedClientsCount).Returns(1);

        var worker = new Worker(
            NullLogger<Worker>.Instance,
            mockHardware.Object,
            mockProcesses.Object,
            mockStorage.Object,
            mockServer.Object
        );

        using var cts = new CancellationTokenSource();

        var workerTask = worker.StartAsync(cts.Token);
        await Task.Delay(2500); // at least 2 ticks
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        // Worker survived — hardware was attempted at least twice
        Assert.True(callCount >= 2,
            $"Expected hardware to be called at least 2 times despite errors, got {callCount}");
    }
}


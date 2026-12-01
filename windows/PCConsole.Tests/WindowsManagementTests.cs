using Microsoft.Extensions.Logging.Abstractions;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Processes;
using PCConsole.Core.Models.Protocol;
using PCConsole.Hardware.Commands;
using PCConsole.Hardware.Processes;
using Xunit;

namespace PCConsole.Tests;

public class WindowsManagementTests
{
    [Theory]
    [InlineData("shutdown", false, false)]
    [InlineData("shutdown", true, true)]
    [InlineData("restart", false, false)]
    [InlineData("restart", true, true)]
    [InlineData("sleep", false, true)]
    [InlineData("lock", false, true)]
    [InlineData("format_c", true, false)]
    [InlineData("", true, false)]
    public void CommandValidator_ValidatePowerAction(string action, bool confirmed, bool expectedValid)
    {
        var payload = new PowerActionPayload(action, confirmed);
        var (isValid, _) = CommandValidator.ValidatePowerAction(payload);
        Assert.Equal(expectedValid, isValid);
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(50f, true)]
    [InlineData(100f, true)]
    [InlineData(-1f, false)]
    [InlineData(101f, false)]
    public void CommandValidator_ValidateVolume(float volume, bool expectedValid)
    {
        var payload = new VolumePayload(volume, null);
        var (isValid, _) = CommandValidator.ValidateVolume(payload);
        Assert.Equal(expectedValid, isValid);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50, true)]
    [InlineData(100, true)]
    [InlineData(-5, false)]
    [InlineData(105, false)]
    public void CommandValidator_ValidateBrightness(int brightness, bool expectedValid)
    {
        var payload = new BrightnessPayload(brightness);
        var (isValid, _) = CommandValidator.ValidateBrightness(payload);
        Assert.Equal(expectedValid, isValid);
    }

    [Fact]
    public void CommandValidator_ValidateProcessKill_RejectsSystemAndSelfPid()
    {
        // PID 0 (Idle)
        var (v0, _) = CommandValidator.ValidateProcessKill(new ProcessKillPayload(0, true));
        Assert.False(v0);

        // PID 4 (System)
        var (v4, _) = CommandValidator.ValidateProcessKill(new ProcessKillPayload(4, true));
        Assert.False(v4);

        // Agent Self PID
        var (vSelf, _) = CommandValidator.ValidateProcessKill(new ProcessKillPayload(Environment.ProcessId, true));
        Assert.False(vSelf);

        // Safe user PID
        var (vUser, _) = CommandValidator.ValidateProcessKill(new ProcessKillPayload(99999, true));
        Assert.True(vUser);
    }

    [Fact]
    public void CommandValidator_ValidateAppLaunch_EnforcesAllowlist()
    {
        var launcher = new WindowsAppLauncher(NullLogger<WindowsAppLauncher>.Instance);
        var allowlist = launcher.GetAllowlistedAppKeys();

        // Allowed keys
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("calc"), allowlist).IsValid);
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("notepad"), allowlist).IsValid);
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("taskmgr"), allowlist).IsValid);
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("cmd"), allowlist).IsValid);
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("explorer"), allowlist).IsValid);
        Assert.True(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("browser"), allowlist).IsValid);

        // Disallowed / arbitrary command
        Assert.False(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("powershell.exe -enc ..."), allowlist).IsValid);
        Assert.False(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload("malware.exe"), allowlist).IsValid);
        Assert.False(CommandValidator.ValidateAppLaunch(new ApplicationLaunchPayload(""), allowlist).IsValid);
    }

    [Fact]
    public void WindowsAppLauncher_ValidateInteractiveDesktop_DetectsSessionAndIsolatedDesktop()
    {
        Assert.Null(WindowsAppLauncher.ValidateInteractiveDesktop(true, 1, "Default"));
        Assert.Null(WindowsAppLauncher.ValidateInteractiveDesktop(true, 2, "default"));

        string? session0Error = WindowsAppLauncher.ValidateInteractiveDesktop(false, 0, null);
        Assert.NotNull(session0Error);
        Assert.Contains("Session 0", session0Error);

        string? isolatedError = WindowsAppLauncher.ValidateInteractiveDesktop(true, 1, "exebox-test");
        Assert.NotNull(isolatedError);
        Assert.Contains("exebox-test", isolatedError);
    }

    [Fact]
    public async Task WindowsProcessService_KillProcessAsync_GuardsSystemProcessesAndSelf()
    {
        var procService = new WindowsProcessService(NullLogger<WindowsProcessService>.Instance);

        // Cannot kill PID 0
        bool k0 = await procService.KillProcessAsync(0);
        Assert.False(k0);

        // Cannot kill PID 4
        bool k4 = await procService.KillProcessAsync(4);
        Assert.False(k4);

        // Cannot kill self PID
        bool kSelf = await procService.KillProcessAsync(Environment.ProcessId);
        Assert.False(kSelf);

        // Non-existent PID handles gracefully and returns false
        bool kNonExistent = await procService.KillProcessAsync(9999999);
        Assert.False(kNonExistent);
    }

    [Fact]
    public async Task WindowsCommandService_RoutesCommands_AndWritesAuditLog()
    {
        var memoryStorage = new InMemoryTestEventStorage();
        var powerManager = new MockPowerManager();
        var audioManager = new MockAudioManager();
        var displayManager = new MockDisplayManager();
        var processManager = new MockProcessManager();
        var appLauncher = new WindowsAppLauncher(NullLogger<WindowsAppLauncher>.Instance);

        var service = new WindowsCommandService(
            NullLogger<WindowsCommandService>.Instance,
            powerManager,
            audioManager,
            displayManager,
            processManager,
            appLauncher,
            memoryStorage
        );

        // 1. Power Action without confirmation -> Fails
        var powerFail = await service.HandleCommandAsync(
            MessageTypes.PowerAction,
            "{\"action\":\"shutdown\",\"confirmed\":false}",
            "client-1",
            "device-1"
        );
        Assert.False(powerFail.Success);

        // 2. Power Action with confirmation -> Success
        var powerOk = await service.HandleCommandAsync(
            MessageTypes.PowerAction,
            "{\"action\":\"shutdown\",\"confirmed\":true}",
            "client-1",
            "device-1"
        );
        Assert.True(powerOk.Success);

        // 3. Set Volume
        var volRes = await service.HandleCommandAsync(
            MessageTypes.SetVolume,
            "{\"volumePercent\":80,\"isMuted\":false}",
            "client-1",
            "device-1"
        );
        Assert.True(volRes.Success);
        Assert.Equal(80f, audioManager.GetMasterVolume());

        // 4. Set Brightness
        var brightRes = await service.HandleCommandAsync(
            MessageTypes.SetBrightness,
            "{\"brightnessPercent\":70}",
            "client-1",
            "device-1"
        );
        Assert.True(brightRes.Success);
        Assert.Equal(70, displayManager.CurrentBrightness);

        // 5. App Launch Disallowed
        var appFail = await service.HandleCommandAsync(
            MessageTypes.ApplicationLaunch,
            "{\"appKey\":\"format_disk\"}",
            "client-1",
            "device-1"
        );
        Assert.False(appFail.Success);

        // 6. Verify SQLite audit logs were recorded
        var events = await memoryStorage.GetRecentEventsAsync(100);
        Assert.True(events.Count >= 5);
        Assert.All(events, ev => Assert.Equal("Management", ev.Source));
        Assert.All(events, ev => Assert.DoesNotContain("secret", ev.Message.ToLower()));
    }

    private class MockPowerManager : IPowerManager
    {
        public Task<CommandResult> ExecutePowerActionAsync(string action, bool confirmed, CancellationToken cancellationToken = default)
        {
            if ((action == "shutdown" || action == "restart") && !confirmed)
                return Task.FromResult(new CommandResult(false, "Confirmation required."));
            return Task.FromResult(new CommandResult(true, $"Mock {action} executed"));
        }

        public CommandResult LockWorkstation() => new(true, "Mock locked");
    }

    private class MockAudioManager : IAudioManager
    {
        private float _volume = 50f;
        private bool _isMuted = false;

        public float GetMasterVolume() => _volume;
        public bool IsMuted() => _isMuted;
        public bool SetMasterVolume(float percent) { _volume = percent; return true; }
        public bool SetMute(bool mute) { _isMuted = mute; return true; }
        public (float Volume, bool IsMuted) ToggleMute() { _isMuted = !_isMuted; return (_volume, _isMuted); }
    }

    private class MockDisplayManager : IDisplayManager
    {
        public int CurrentBrightness { get; private set; } = 50;

        public (bool Supported, int Brightness, string? Error) GetBrightness() => (true, CurrentBrightness, null);
        public (bool Success, string Message) SetBrightness(int brightnessPercent)
        {
            CurrentBrightness = brightnessPercent;
            return (true, $"Brightness set to {brightnessPercent}%");
        }
    }

    private class MockProcessManager : IProcessManager
    {
        public Task<IReadOnlyList<ProcessItem>> GetProcessesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ProcessItem>>(Array.Empty<ProcessItem>());

        public Task<bool> KillProcessAsync(int pid, bool force = false, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    private class InMemoryTestEventStorage : IEventStorage
    {
        private readonly List<ConsoleEvent> _events = new();
        private long _id = 0;

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task LogEventAsync(string level, string source, string eventType, string message, string? detailsJson = null, CancellationToken cancellationToken = default)
        {
            _events.Add(new ConsoleEvent(++_id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), level, source, eventType, message, detailsJson));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ConsoleEvent>> GetRecentEventsAsync(int limit = 100, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ConsoleEvent>>(_events.ToList());

        public Task PruneEventsAsync(long olderThanTimestamp, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose() { }
    }
}

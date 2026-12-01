using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PCConsole.Agent.Connectivity;
using PCConsole.Core.Models.Connectivity;
using Xunit;

namespace PCConsole.Tests;

public class AdbConnectionManagerTests
{
    [Fact]
    public async Task CheckAdbAvailable_ReturnsFalse_WhenAdbNotFound()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns((string?)null);

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        bool available = await manager.CheckAdbAvailableAsync();
        Assert.False(available);
    }

    [Fact]
    public async Task CheckAdbAvailable_ReturnsTrue_WhenAdbExecutesSuccessfully()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("version")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "Android Debug Bridge version 1.0.41", string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        bool available = await manager.CheckAdbAvailableAsync();
        Assert.True(available);
    }

    [Fact]
    public void ParseAdbDevicesOutput_CorrectlyParsesAuthorizedAndUnauthorized()
    {
        string rawOutput = """
            List of devices attached
            emulator-5554          device product:sdk_gphone64_x86_64 model:sdk_gphone64_x86_64 device:emu64x
            R5CT10XXXXX            unauthorized transport_id:2
            192.168.1.100:5555     offline
            """;

        var devices = AdbConnectionManager.ParseAdbDevicesOutput(rawOutput);

        Assert.Equal(3, devices.Count);

        // Device 1: Authorized
        Assert.Equal("emulator-5554", devices[0].Serial);
        Assert.Equal(AdbDeviceState.Device, devices[0].State);
        Assert.Equal("sdk_gphone64_x86_64", devices[0].Model);

        // Device 2: Unauthorized
        Assert.Equal("R5CT10XXXXX", devices[1].Serial);
        Assert.Equal(AdbDeviceState.Unauthorized, devices[1].State);

        // Device 3: Offline
        Assert.Equal("192.168.1.100:5555", devices[2].Serial);
        Assert.Equal(AdbDeviceState.Offline, devices[2].State);
    }

    [Fact]
    public async Task SetupReversePortForward_Fails_WhenNoDevicesConnected()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("devices")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "List of devices attached\n\n", string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        var result = await manager.SetupReversePortForwardAsync(48920);
        Assert.False(result.Success);
        Assert.Contains("No Android device detected", result.Message);
    }

    [Fact]
    public async Task SetupReversePortForward_Fails_WhenDeviceIsUnauthorized()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("devices")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "List of devices attached\nDEV123 unauthorized\n", string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        var result = await manager.SetupReversePortForwardAsync(48920);
        Assert.False(result.Success);
        Assert.Contains("unauthorized", result.Message.ToLower());
    }

    [Fact]
    public async Task SetupReversePortForward_Succeeds_WhenDeviceIsAuthorized()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("devices")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "List of devices attached\nDEV123 device model:Pixel_8\n", string.Empty));

        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("reverse") && args.Contains("tcp:48920")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "48920", string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        var result = await manager.SetupReversePortForwardAsync(48920);
        Assert.True(result.Success);
        Assert.Contains("successfully configured", result.Message);
    }

    [Fact]
    public async Task RemoveReversePortForward_ExecutesCorrectArguments()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("--remove") && args.Contains("tcp:48920")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, string.Empty, string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        var result = await manager.RemoveReversePortForwardAsync(48920);
        Assert.True(result.Success);
    }

    [Fact]
    public async Task GetCurrentStatus_ReturnsCorrectStatusMessage()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("version")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "1.0.41", string.Empty));

        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("devices")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "List of devices attached\nDEV123 device\n", string.Empty));

        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("--list")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "(reverse) tcp:48920 tcp:48920", string.Empty));

        var manager = new AdbConnectionManager(
            NullLogger<AdbConnectionManager>.Instance,
            mockRunner.Object
        );

        var status = await manager.GetCurrentStatusAsync(48920);
        Assert.True(status.IsAdbAvailable);
        Assert.True(status.IsForwarded);
        Assert.Single(status.Devices);
        Assert.Contains("USB Active", status.StatusMessage);
    }

    [Fact]
    public async Task SetupReversePortForward_TargetsDedicatedUsbLoopbackPort_AndPushesPinOnOwnedProvider()
    {
        var mockRunner = new Mock<IAdbProcessRunner>();
        mockRunner.Setup(r => r.FindAdbPath()).Returns(@"C:\Android\platform-tools\adb.exe");
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("devices")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "List of devices attached\nDEV999 device model:Pixel\n", string.Empty));

        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("reverse") && args.Contains("tcp:48920") && args.Contains("tcp:55123")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0, "48920", string.Empty));

        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("dumpsys") && args.Contains("com.pcconsole.app")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).ReturnsAsync(new ProcessRunResult(0,
            "ContentProvider Authorities:\n  [com.pcconsole.app.usb]:\n    Provider{abc123 com.pcconsole.app/.data.security.UsbKeyProvider}",
            string.Empty));

        string? pushedFp = null;
        mockRunner.Setup(r => r.RunAdbAsync(
            It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(args => args.Contains("content") && args.Contains("insert")),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()
        )).Callback<string, IReadOnlyList<string>, TimeSpan, CancellationToken>((_, args, _, _) =>
        {
            pushedFp = args.LastOrDefault();
        }).ReturnsAsync(new ProcessRunResult(0, string.Empty, string.Empty));

        var manager = new AdbConnectionManager(NullLogger<AdbConnectionManager>.Instance, mockRunner.Object);
        const string sampleFp = "AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89";

        var res = await manager.SetupReversePortForwardAsync(48920, 55123, sampleFp);
        Assert.True(res.Success);
        Assert.Contains("tcp:48920 -> tcp:55123", res.Message);
        Assert.Equal($"fp:s:{sampleFp}", pushedFp);

        // Verify ownership check accepts full and shorthand class names, and rejects spoofed provider
        Assert.True(AdbConnectionManager.IsUsbPinProviderOwnedByApp(
            "  [com.pcconsole.app.usb]:\n    Provider{abc123 com.pcconsole.app/com.pcconsole.app.data.security.UsbKeyProvider}"));
        Assert.False(AdbConnectionManager.IsUsbPinProviderOwnedByApp(
            "  [com.pcconsole.app.usb]:\n    Provider{dead com.evil.app/.UsbKeyProvider}"));
    }
}

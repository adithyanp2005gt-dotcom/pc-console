using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using PCConsole.Agent;
using PCConsole.Agent.Connectivity;
using PCConsole.Agent.Discovery;
using PCConsole.Agent.Logging;
using PCConsole.Agent.Pairing;
using PCConsole.Agent.Server;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Security;
using PCConsole.Core.Storage;
using PCConsole.Hardware.Commands;
using PCConsole.Hardware.Monitors;
using PCConsole.Hardware.Processes;

bool isServiceFlag = args.Contains("--service", StringComparer.OrdinalIgnoreCase);
bool isNoBrowserFlag = args.Contains("--no-browser", StringComparer.OrdinalIgnoreCase);
bool isForceOpenPairing = args.Contains("--open-pairing", StringComparer.OrdinalIgnoreCase);
bool isElevatedFlag = args.Contains("--elevated", StringComparer.OrdinalIgnoreCase);
bool isConsoleFlag = args.Contains("--console", StringComparer.OrdinalIgnoreCase);
bool isStopFlag = args.Contains("--stop", StringComparer.OrdinalIgnoreCase);
bool isInteractiveConsole = Environment.UserInteractive && !WindowsServiceHelpers.IsWindowsService() && !isServiceFlag;

if (isStopFlag)
{
    StopOtherAgentInstances();
    return;
}

if (isInteractiveConsole && isConsoleFlag && OperatingSystem.IsWindows())
{
    NativeConsole.EnsureConsoleWindow();
}

if (isInteractiveConsole && isElevatedFlag && !LibreHardwareService.IsRunningAsAdministrator())
{
    if (TryRelaunchAsAdministrator(args))
        return;
}

if (isInteractiveConsole)
{
    if (isConsoleFlag)
    {
        try { Console.Title = "PC Console Agent"; } catch { }
    }

    if (IsLoopbackPortInUse(48920))
    {
        const string pairingUrl = "http://127.0.0.1:48921/";
        if (isConsoleFlag)
            Console.WriteLine("PC Console Agent is already running on port 48920.");

        if (!isNoBrowserFlag && IsLoopbackPortInUse(48921))
        {
            if (isConsoleFlag)
                Console.WriteLine($"Opening QR Pairing Portal: {pairingUrl}");
            try { Process.Start(new ProcessStartInfo(pairingUrl) { UseShellExecute = true }); } catch { }
        }
        return;
    }
}

var builder = Host.CreateApplicationBuilder(args);

string agentLogPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "PCConsole",
    "agent.log");
builder.Logging.AddProvider(new SimpleFileLoggerProvider(agentLogPath));

// Enable running as a native Windows Background Service
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "PCConsoleAgent";
});

// Register Core & Hardware abstractions
builder.Services.AddSingleton(new AgentStartupOptions(
    AutoOpenPairingBrowser: isInteractiveConsole && !isNoBrowserFlag,
    ForceOpenPairingBrowser: isInteractiveConsole && isForceOpenPairing));
builder.Services.AddSingleton<IDeviceStorage, DpapiDeviceStorage>();
builder.Services.AddSingleton<IAuthenticationManager, AuthenticationManager>();
builder.Services.AddSingleton<IPairingManager, PairingManager>();
builder.Services.AddSingleton<ICertificateManager, CertificateManager>();
builder.Services.AddSingleton<IMdnsDiscoveryService, MdnsDiscoveryService>();
builder.Services.AddSingleton<IHardwareMonitor, LibreHardwareService>();
builder.Services.AddSingleton<IProcessManager, WindowsProcessService>();
builder.Services.AddSingleton<IPowerManager, WindowsPowerManager>();
builder.Services.AddSingleton<IAudioManager, WindowsAudioManager>();
builder.Services.AddSingleton<IDisplayManager, WindowsDisplayManager>();
builder.Services.AddSingleton<IAppLauncher, WindowsAppLauncher>();
builder.Services.AddSingleton<ICommandHandler, WindowsCommandService>();
builder.Services.AddSingleton<IAdbProcessRunner, DefaultAdbProcessRunner>();
builder.Services.AddSingleton<IAdbConnectionManager, AdbConnectionManager>();
builder.Services.AddSingleton<IEventStorage>(_ => new SqliteEventStorage());
builder.Services.AddSingleton<QrPairingService>();
builder.Services.AddSingleton<ILocalPairingServer, LocalPairingHttpServer>();
builder.Services.AddSingleton<IConsoleServer, WebSocketConsoleServer>();

// Register Background Worker
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();

static bool IsLoopbackPortInUse(int port)
{
    try
    {
        using var client = new TcpClient();
        return client.ConnectAsync(System.Net.IPAddress.Loopback, port).Wait(TimeSpan.FromMilliseconds(350));
    }
    catch
    {
        return false;
    }
}

static bool TryRelaunchAsAdministrator(string[] rawArgs)
{
    string? exePath = Environment.ProcessPath;
    if (string.IsNullOrWhiteSpace(exePath))
        return false;

    string forwardedArgs = string.Join(" ", rawArgs
        .Where(a => !a.Equals("--elevated", StringComparison.OrdinalIgnoreCase))
        .Select(a => a.Contains(' ') ? $"\"{a.Replace("\"", "\\\"")}\"" : a));

    try
    {
        var psi = new ProcessStartInfo(exePath, forwardedArgs)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory
        };
        var started = Process.Start(psi);
        return started != null;
    }
    catch (Win32Exception)
    {
        return false;
    }
    catch
    {
        return false;
    }
}

static void StopOtherAgentInstances()
{
    int currentPid = Environment.ProcessId;
    foreach (var proc in Process.GetProcessesByName("PCConsole.Agent"))
    {
        if (proc.Id == currentPid) continue;
        try { proc.Kill(entireProcessTree: true); } catch { }
    }
}

internal static partial class NativeConsole
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    public static void EnsureConsoleWindow()
    {
        if (GetConsoleWindow() != IntPtr.Zero) return;
        if (!AttachConsole(AttachParentProcess))
            AllocConsole();
    }
}

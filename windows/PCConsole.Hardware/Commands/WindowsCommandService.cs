using System.Text.Json;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Protocol;

namespace PCConsole.Hardware.Commands;

public class WindowsCommandService : ICommandHandler
{
    private readonly ILogger<WindowsCommandService> _logger;
    private readonly IPowerManager _powerManager;
    private readonly IAudioManager _audioManager;
    private readonly IDisplayManager _displayManager;
    private readonly IProcessManager _processManager;
    private readonly IAppLauncher _appLauncher;
    private readonly IEventStorage _eventStorage;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public WindowsCommandService(
        ILogger<WindowsCommandService> logger,
        IPowerManager powerManager,
        IAudioManager audioManager,
        IDisplayManager displayManager,
        IProcessManager processManager,
        IAppLauncher appLauncher,
        IEventStorage eventStorage)
    {
        _logger = logger;
        _powerManager = powerManager;
        _audioManager = audioManager;
        _displayManager = displayManager;
        _processManager = processManager;
        _appLauncher = appLauncher;
        _eventStorage = eventStorage;
    }

    public async Task<CommandResultPayload> HandleCommandAsync(
        string commandType,
        string? payloadJson,
        string clientId,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            CommandResultPayload result = commandType switch
            {
                MessageTypes.PowerAction => await HandlePowerActionAsync(payloadJson, cancellationToken),
                MessageTypes.LockPc => HandleLockPc(),
                MessageTypes.SetVolume => HandleSetVolume(payloadJson),
                MessageTypes.GetVolume => HandleGetVolume(),
                MessageTypes.SetBrightness => HandleSetBrightness(payloadJson),
                MessageTypes.GetBrightness => HandleGetBrightness(),
                MessageTypes.ProcessListRequest => await HandleProcessListRequestAsync(cancellationToken),
                MessageTypes.ProcessKillCommand => await HandleProcessKillCommandAsync(payloadJson, cancellationToken),
                MessageTypes.ApplicationLaunch => HandleApplicationLaunch(payloadJson),
                _ => new CommandResultPayload(commandType, false, $"Unsupported command type: '{commandType}'")
            };

            // Audit log command execution to SQLite (never logs PINs or session secrets)
            string level = result.Success ? "INFO" : "WARN";
            string logMsg = $"Device '{deviceId}' executed '{commandType}': {result.Message}";
            string detailsJson = JsonSerializer.Serialize(new
            {
                commandType,
                deviceId,
                success = result.Success,
                message = result.Message
            }, JsonOptions);

            try
            {
                await _eventStorage.LogEventAsync(
                    level: level,
                    source: "Management",
                    eventType: result.Success ? MessageTypes.CommandSuccess : MessageTypes.CommandFailed,
                    message: logMsg,
                    detailsJson: detailsJson,
                    cancellationToken: cancellationToken
                );
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write audit log event to SQLite.");
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception while executing command '{Type}'", commandType);
            return new CommandResultPayload(commandType, false, $"Execution error: {ex.Message}");
        }
    }

    private async Task<CommandResultPayload> HandlePowerActionAsync(string? payloadJson, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new CommandResultPayload(MessageTypes.PowerAction, false, "Empty power action payload.");

        PowerActionPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<PowerActionPayload>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CommandResultPayload(MessageTypes.PowerAction, false, $"Invalid JSON: {ex.Message}");
        }

        var (isValid, error) = CommandValidator.ValidatePowerAction(payload);
        if (!isValid)
        {
            return new CommandResultPayload(MessageTypes.PowerAction, false, error ?? "Invalid power action.");
        }

        var result = await _powerManager.ExecutePowerActionAsync(payload!.Action, payload.Confirmed, ct);
        return new CommandResultPayload(MessageTypes.PowerAction, result.Success, result.Message, result.Data);
    }

    private CommandResultPayload HandleLockPc()
    {
        var result = _powerManager.LockWorkstation();
        return new CommandResultPayload(MessageTypes.LockPc, result.Success, result.Message);
    }

    private CommandResultPayload HandleSetVolume(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new CommandResultPayload(MessageTypes.SetVolume, false, "Empty volume payload.");

        VolumePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<VolumePayload>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CommandResultPayload(MessageTypes.SetVolume, false, $"Invalid JSON: {ex.Message}");
        }

        var (isValid, error) = CommandValidator.ValidateVolume(payload);
        if (!isValid)
            return new CommandResultPayload(MessageTypes.SetVolume, false, error ?? "Invalid volume parameters.");

        bool success = _audioManager.SetMasterVolume(payload!.VolumePercent);
        if (payload.IsMuted.HasValue)
        {
            _audioManager.SetMute(payload.IsMuted.Value);
        }

        float currentVolume = _audioManager.GetMasterVolume();
        bool isMuted = _audioManager.IsMuted();

        return new CommandResultPayload(
            MessageTypes.SetVolume,
            success,
            success ? $"Master volume set to {currentVolume:F0}%" : "Failed to set master volume.",
            new VolumePayload(currentVolume, isMuted)
        );
    }

    private CommandResultPayload HandleGetVolume()
    {
        float currentVolume = _audioManager.GetMasterVolume();
        bool isMuted = _audioManager.IsMuted();
        return new CommandResultPayload(
            MessageTypes.GetVolume,
            true,
            $"Current volume: {currentVolume:F0}%",
            new VolumePayload(currentVolume, isMuted)
        );
    }

    private CommandResultPayload HandleSetBrightness(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new CommandResultPayload(MessageTypes.SetBrightness, false, "Empty brightness payload.");

        BrightnessPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<BrightnessPayload>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CommandResultPayload(MessageTypes.SetBrightness, false, $"Invalid JSON: {ex.Message}");
        }

        var (isValid, error) = CommandValidator.ValidateBrightness(payload);
        if (!isValid)
            return new CommandResultPayload(MessageTypes.SetBrightness, false, error ?? "Invalid brightness.");

        var (success, message) = _displayManager.SetBrightness(payload!.BrightnessPercent);
        var (supported, current, _) = _displayManager.GetBrightness();

        return new CommandResultPayload(
            MessageTypes.SetBrightness,
            success,
            message,
            new BrightnessPayload(supported ? current : payload.BrightnessPercent)
        );
    }

    private CommandResultPayload HandleGetBrightness()
    {
        var (supported, brightness, error) = _displayManager.GetBrightness();
        if (!supported)
        {
            return new CommandResultPayload(
                MessageTypes.GetBrightness,
                false,
                error ?? "Display brightness control is not supported on this monitor."
            );
        }

        return new CommandResultPayload(
            MessageTypes.GetBrightness,
            true,
            $"Current brightness: {brightness}%",
            new BrightnessPayload(brightness)
        );
    }

    private async Task<CommandResultPayload> HandleProcessListRequestAsync(CancellationToken ct)
    {
        var processes = await _processManager.GetProcessesAsync(ct);
        return new CommandResultPayload(
            MessageTypes.ProcessListRequest,
            true,
            $"Retrieved {processes.Count} processes.",
            processes
        );
    }

    private async Task<CommandResultPayload> HandleProcessKillCommandAsync(string? payloadJson, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new CommandResultPayload(MessageTypes.ProcessKillCommand, false, "Empty process kill payload.");

        ProcessKillPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<ProcessKillPayload>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CommandResultPayload(MessageTypes.ProcessKillCommand, false, $"Invalid JSON: {ex.Message}");
        }

        var (isValid, error) = CommandValidator.ValidateProcessKill(payload);
        if (!isValid)
            return new CommandResultPayload(MessageTypes.ProcessKillCommand, false, error ?? "Invalid process PID.");

        bool success = await _processManager.KillProcessAsync(payload!.Pid, payload.Force, ct);
        string msg = success
            ? $"Process {payload.Pid} terminated successfully."
            : $"Failed to terminate process {payload.Pid}. It may be protected or already terminated.";

        return new CommandResultPayload(
            MessageTypes.ProcessKillCommand,
            success,
            msg,
            new { pid = payload.Pid }
        );
    }

    private CommandResultPayload HandleApplicationLaunch(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new CommandResultPayload(MessageTypes.ApplicationLaunch, false, "Empty app launch payload.");

        ApplicationLaunchPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<ApplicationLaunchPayload>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CommandResultPayload(MessageTypes.ApplicationLaunch, false, $"Invalid JSON: {ex.Message}");
        }

        var allowlist = _appLauncher.GetAllowlistedAppKeys();
        var (isValid, error) = CommandValidator.ValidateAppLaunch(payload, allowlist);
        if (!isValid)
            return new CommandResultPayload(MessageTypes.ApplicationLaunch, false, error ?? "Application launch rejected.");

        bool launched = _appLauncher.LaunchApplication(payload!.AppKey, out string message);
        return new CommandResultPayload(
            MessageTypes.ApplicationLaunch,
            launched,
            message,
            new { appKey = payload.AppKey }
        );
    }
}

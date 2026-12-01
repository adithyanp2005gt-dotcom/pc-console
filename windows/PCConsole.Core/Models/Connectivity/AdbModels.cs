namespace PCConsole.Core.Models.Connectivity;

public enum AdbDeviceState
{
    Device,        // Authorized and ready for communication
    Unauthorized,  // Device connected but USB debugging authorization prompt pending
    Offline,       // Device offline
    NoDevice,      // No devices connected
    Unknown
}

public record AdbDevice(
    string Serial,
    AdbDeviceState State,
    string? Model = null,
    string? Product = null
);

public record AdbReverseResult(
    bool Success,
    string Message,
    string? Details = null
);

public record AdbStatus(
    bool IsAdbAvailable,
    string? AdbPath,
    IReadOnlyList<AdbDevice> Devices,
    bool IsForwarded,
    string StatusMessage
);

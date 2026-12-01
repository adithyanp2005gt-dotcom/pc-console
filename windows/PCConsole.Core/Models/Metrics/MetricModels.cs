using System.Text.Json.Serialization;

namespace PCConsole.Core.Models.Metrics;

public record CpuMetrics(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("totalLoadPercent")] float TotalLoadPercent,
    [property: JsonPropertyName("coreCount")] int CoreCount,
    [property: JsonPropertyName("averageTemperatureCelsius")] float? AverageTemperatureCelsius = null,
    [property: JsonPropertyName("powerWatts")] float? PowerWatts = null,
    [property: JsonPropertyName("clockMhz")] float? ClockMhz = null,
    [property: JsonPropertyName("baseClockMhz")] float? BaseClockMhz = null,
    [property: JsonPropertyName("threadCount")] int? ThreadCount = null,
    [property: JsonPropertyName("fanRpm")] int? FanRpm = null,
    [property: JsonPropertyName("fanSpeedPercent")] float? FanSpeedPercent = null
);

public record GpuMetrics(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("coreLoadPercent")] float CoreLoadPercent,
    [property: JsonPropertyName("memoryUsedMb")] long MemoryUsedMb,
    [property: JsonPropertyName("memoryTotalMb")] long MemoryTotalMb,
    [property: JsonPropertyName("temperatureCelsius")] float? TemperatureCelsius = null,
    [property: JsonPropertyName("powerWatts")] float? PowerWatts = null,
    [property: JsonPropertyName("fanSpeedPercent")] float? FanSpeedPercent = null,
    [property: JsonPropertyName("coreClockMhz")] float? CoreClockMhz = null,
    [property: JsonPropertyName("memoryClockMhz")] float? MemoryClockMhz = null,
    [property: JsonPropertyName("fanRpm")] int? FanRpm = null
);

public record MemoryMetrics(
    [property: JsonPropertyName("usedBytes")] long UsedBytes,
    [property: JsonPropertyName("totalBytes")] long TotalBytes,
    [property: JsonPropertyName("usedPercent")] float UsedPercent,
    [property: JsonPropertyName("availableBytes")] long AvailableBytes
);

public record StorageMetrics(
    [property: JsonPropertyName("driveLetter")] string DriveLetter,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("usedBytes")] long UsedBytes,
    [property: JsonPropertyName("totalBytes")] long TotalBytes,
    [property: JsonPropertyName("usedPercent")] float UsedPercent,
    [property: JsonPropertyName("freeBytes")] long FreeBytes = 0,
    [property: JsonPropertyName("readBytesPerSec")] long ReadBytesPerSec = 0,
    [property: JsonPropertyName("writeBytesPerSec")] long WriteBytesPerSec = 0
);

public record NetworkMetrics(
    [property: JsonPropertyName("adapterName")] string AdapterName,
    [property: JsonPropertyName("bytesReceivedPerSec")] long BytesReceivedPerSec,
    [property: JsonPropertyName("bytesSentPerSec")] long BytesSentPerSec
);

public record SystemMetrics(
    [property: JsonPropertyName("timestamp")] long Timestamp,
    [property: JsonPropertyName("machineName")] string MachineName,
    [property: JsonPropertyName("osVersion")] string OsVersion,
    [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds,
    [property: JsonPropertyName("cpu")] CpuMetrics Cpu,
    [property: JsonPropertyName("gpu")] GpuMetrics Gpu,
    [property: JsonPropertyName("memory")] MemoryMetrics Memory,
    [property: JsonPropertyName("storageList")] IReadOnlyList<StorageMetrics> StorageList,
    [property: JsonPropertyName("networkList")] IReadOnlyList<NetworkMetrics> NetworkList
);


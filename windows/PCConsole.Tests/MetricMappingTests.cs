using System.Text.Json;
using PCConsole.Core.Models.Metrics;
using PCConsole.Core.Models.Protocol;
using Xunit;
using Xunit.Abstractions;

namespace PCConsole.Tests;

/// <summary>
/// Tests that MetricModels serialize to camelCase JSON that matches
/// the Android Gson field names, and that null sensors are omitted.
/// </summary>
public class MetricMappingTests
{
    private readonly ITestOutputHelper _output;

    public MetricMappingTests(ITestOutputHelper output)
    {
        _output = output;
    }
    [Fact]
    public void CpuMetrics_SerializesToCamelCase()
    {
        var cpu = new CpuMetrics(
            Name: "Intel Core i9",
            TotalLoadPercent: 42.5f,
            CoreCount: 16,
            AverageTemperatureCelsius: 68.2f,
            PowerWatts: 95.0f,
            ClockMhz: 5100f
        );

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var json = JsonSerializer.Serialize(cpu, options);

        Assert.Contains("\"name\"", json);
        Assert.Contains("\"totalLoadPercent\"", json);
        Assert.Contains("\"coreCount\"", json);
        Assert.Contains("\"averageTemperatureCelsius\"", json);
        Assert.Contains("\"powerWatts\"", json);
        Assert.Contains("\"clockMhz\"", json);
        Assert.DoesNotContain("\"Name\"", json);
        Assert.DoesNotContain("\"TotalLoadPercent\"", json);
    }

    [Fact]
    public void CpuMetrics_OmitsNullSensors_WhenNotAvailable()
    {
        var cpu = new CpuMetrics(
            Name: "CPU",
            TotalLoadPercent: 10f,
            CoreCount: 4
            // No temperature, power, or clock provided
        );

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
        var json = JsonSerializer.Serialize(cpu, options);

        // Null sensors must be omitted so Android doesn't receive them as zeroes
        Assert.DoesNotContain("\"averageTemperatureCelsius\"", json);
        Assert.DoesNotContain("\"powerWatts\"", json);
        Assert.DoesNotContain("\"clockMhz\"", json);
        Assert.Contains("\"name\"", json);
    }

    [Fact]
    public void GpuMetrics_NullFieldsOmittedWhenUnavailable()
    {
        var gpu = new GpuMetrics(
            Name: "GPU",
            CoreLoadPercent: 0f,
            MemoryUsedMb: 0,
            MemoryTotalMb: 0
        );

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
        var json = JsonSerializer.Serialize(gpu, options);

        Assert.DoesNotContain("\"temperatureCelsius\"", json);
        Assert.DoesNotContain("\"powerWatts\"", json);
        Assert.DoesNotContain("\"fanSpeedPercent\"", json);
        Assert.DoesNotContain("\"coreClockMhz\"", json);
        Assert.DoesNotContain("\"memoryClockMhz\"", json);
    }

    [Fact]
    public void SystemMetrics_WrappedInProtocolMessage_SerializesCorrectly()
    {
        var metrics = new SystemMetrics(
            Timestamp: 1700000000000L,
            MachineName: "TEST-PC",
            OsVersion: "Windows 11",
            UptimeSeconds: 3600,
            Cpu: new CpuMetrics("Intel", 25f, 8),
            Gpu: new GpuMetrics("NVIDIA", 50f, 2048, 8192, 65f),
            Memory: new MemoryMetrics(8_000_000_000L, 16_000_000_000L, 50f, 8_000_000_000L),
            StorageList: new List<StorageMetrics>
            {
                new("C:", "System", 500_000_000_000L, 1_000_000_000_000L, 50f)
            },
            NetworkList: new List<NetworkMetrics>
            {
                new("Ethernet", 1_000_000L, 500_000L)
            }
        );

        var message = new ProtocolMessage<SystemMetrics>
        {
            Type = MessageTypes.MetricsUpdate,
            Payload = metrics
        };

        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
        var json = JsonSerializer.Serialize(message, options);

        // Protocol envelope fields (already have [JsonPropertyName] lowercase)
        Assert.Contains("\"version\"", json);
        Assert.Contains("\"type\"", json);
        Assert.Contains("\"METRICS_UPDATE\"", json);
        Assert.Contains("\"payload\"", json);

        // Payload fields must be camelCase for Android Gson compat
        Assert.Contains("\"machineName\"", json);
        Assert.Contains("\"osVersion\"", json);
        Assert.Contains("\"uptimeSeconds\"", json);
        Assert.Contains("\"cpu\"", json);
        Assert.Contains("\"gpu\"", json);
        Assert.Contains("\"memory\"", json);
        Assert.Contains("\"storageList\"", json);
        Assert.Contains("\"networkList\"", json);
        Assert.Contains("\"TEST-PC\"", json);
    }

    [Fact]
    public void StorageMetrics_IncludesReadWriteSpeedFields()
    {
        var storage = new StorageMetrics(
            DriveLetter: "D:",
            Label: "Games",
            UsedBytes: 500_000_000_000L,
            TotalBytes: 2_000_000_000_000L,
            UsedPercent: 25f,
            ReadBytesPerSec: 500_000_000L,
            WriteBytesPerSec: 200_000_000L
        );

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var json = JsonSerializer.Serialize(storage, options);

        Assert.Contains("\"driveLetter\"", json);
        Assert.Contains("\"readBytesPerSec\"", json);
        Assert.Contains("\"writeBytesPerSec\"", json);
    }

    [Fact]
    public async Task LiveHardware_DiscoverAndReportSensors()
    {
        var service = new PCConsole.Hardware.Monitors.LibreHardwareService(Microsoft.Extensions.Logging.Abstractions.NullLogger<PCConsole.Hardware.Monitors.LibreHardwareService>.Instance);
        await service.InitializeAsync();
        var metrics = await service.GetCurrentMetricsAsync();

        Assert.NotNull(metrics);
        Assert.False(string.IsNullOrWhiteSpace(metrics.MachineName));
        Assert.False(string.IsNullOrWhiteSpace(metrics.Cpu.Name));

        // Output information to verify real sensor detection
        _output.WriteLine($"Machine: {metrics.MachineName}");
        _output.WriteLine($"OS: {metrics.OsVersion}");
        _output.WriteLine($"CPU: {metrics.Cpu.Name}, Load: {metrics.Cpu.TotalLoadPercent:F1}%, Clock: {metrics.Cpu.ClockMhz} MHz, Temp: {metrics.Cpu.AverageTemperatureCelsius} C, Power: {metrics.Cpu.PowerWatts} W");
        _output.WriteLine($"GPU: {metrics.Gpu.Name}, Load: {metrics.Gpu.CoreLoadPercent:F1}%, MemUsed: {metrics.Gpu.MemoryUsedMb} MB, MemTotal: {metrics.Gpu.MemoryTotalMb} MB, Temp: {metrics.Gpu.TemperatureCelsius} C, CoreClock: {metrics.Gpu.CoreClockMhz} MHz");
        _output.WriteLine($"RAM: Used {metrics.Memory.UsedBytes / 1024 / 1024} MB / {metrics.Memory.TotalBytes / 1024 / 1024} MB ({metrics.Memory.UsedPercent:F1}%), Available: {metrics.Memory.AvailableBytes / 1024 / 1024} MB");
        _output.WriteLine($"Storage count: {metrics.StorageList.Count}");
        foreach (var s in metrics.StorageList)
        {
            _output.WriteLine($"  Storage: {s.Label} ({s.DriveLetter}) - {s.UsedPercent:F1}% used, Read: {s.ReadBytesPerSec / 1024 / 1024} MB/s, Write: {s.WriteBytesPerSec / 1024 / 1024} MB/s");
        }
        _output.WriteLine($"Network count: {metrics.NetworkList.Count}");
        foreach (var n in metrics.NetworkList)
        {
            _output.WriteLine($"  Network: {n.AdapterName} - Down: {n.BytesReceivedPerSec} B/s, Up: {n.BytesSentPerSec} B/s");
        }
    }
}


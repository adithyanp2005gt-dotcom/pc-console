using LibreHardwareMonitor.Hardware;
using Xunit;
using Xunit.Abstractions;

namespace PCConsole.Tests;

public class SensorDiscoveryDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    public SensorDiscoveryDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void PrintAllHardwareAndSensors()
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = true,
            IsNetworkEnabled = true,
            IsStorageEnabled = true
        };

        computer.Open();
        try
        {
            _output.WriteLine($"Hardware Count: {computer.Hardware.Count}");
            foreach (var hw in computer.Hardware)
            {
                hw.Update();
                _output.WriteLine($"[HW] Name='{hw.Name}', Type={hw.HardwareType}, Id={hw.Identifier}");
                foreach (var sensor in hw.Sensors)
                {
                    _output.WriteLine($"    [Sensor] Name='{sensor.Name}', Type={sensor.SensorType}, Value={sensor.Value}");
                }
                foreach (var sub in hw.SubHardware)
                {
                    sub.Update();
                    _output.WriteLine($"    [SubHW] Name='{sub.Name}', Type={sub.HardwareType}, Id={sub.Identifier}");
                    foreach (var sensor in sub.Sensors)
                    {
                        _output.WriteLine($"        [Sensor] Name='{sensor.Name}', Type={sensor.SensorType}, Value={sensor.Value}");
                    }
                }
            }
        }
        finally
        {
            computer.Close();
        }
    }
}

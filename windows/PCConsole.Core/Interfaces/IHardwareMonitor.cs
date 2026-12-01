using PCConsole.Core.Models.Metrics;

namespace PCConsole.Core.Interfaces;

public interface IHardwareMonitor : IDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<SystemMetrics> GetCurrentMetricsAsync(CancellationToken cancellationToken = default);
}


namespace PCConsole.Core.Interfaces;

public record ConsoleEvent(
    long Id,
    long Timestamp,
    string Level,
    string Source,
    string EventType,
    string Message,
    string? DetailsJson = null
);

public interface IEventStorage : IDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task LogEventAsync(string level, string source, string eventType, string message, string? detailsJson = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConsoleEvent>> GetRecentEventsAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task PruneEventsAsync(long olderThanTimestamp, CancellationToken cancellationToken = default);
}


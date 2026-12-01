using Microsoft.Data.Sqlite;
using PCConsole.Core.Interfaces;

namespace PCConsole.Core.Storage;

public class SqliteEventStorage : IEventStorage
{
    private readonly string _connectionString;
    private SqliteConnection? _connection;

    public SqliteEventStorage(string? connectionString = null)
    {
        _connectionString = string.IsNullOrWhiteSpace(connectionString)
            ? $"Data Source={GetDefaultDatabasePath()}"
            : connectionString;
    }

    public static string GetDefaultDatabasePath()
    {
        string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PCConsole");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "pc_console_events.db");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _connection = new SqliteConnection(_connectionString);
        await _connection.OpenAsync(cancellationToken);

        const string createTableSql = """
            CREATE TABLE IF NOT EXISTS ConsoleEvents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp INTEGER NOT NULL,
                Level TEXT NOT NULL,
                Source TEXT NOT NULL,
                EventType TEXT NOT NULL,
                Message TEXT NOT NULL,
                DetailsJson TEXT
            );
            CREATE INDEX IF NOT EXISTS IX_ConsoleEvents_Timestamp ON ConsoleEvents(Timestamp);
        """;

        using var command = _connection.CreateCommand();
        command.CommandText = createTableSql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task LogEventAsync(
        string level,
        string source,
        string eventType,
        string message,
        string? detailsJson = null,
        CancellationToken cancellationToken = default)
    {
        if (_connection == null) return;

        const string insertSql = """
            INSERT INTO ConsoleEvents (Timestamp, Level, Source, EventType, Message, DetailsJson)
            VALUES (@timestamp, @level, @source, @eventType, @message, @detailsJson);
        """;

        using var command = _connection.CreateCommand();
        command.CommandText = insertSql;
        command.Parameters.AddWithValue("@timestamp", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("@level", level);
        command.Parameters.AddWithValue("@source", source);
        command.Parameters.AddWithValue("@eventType", eventType);
        command.Parameters.AddWithValue("@message", message);
        command.Parameters.AddWithValue("@detailsJson", (object?)detailsJson ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ConsoleEvent>> GetRecentEventsAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        if (_connection == null) return Array.Empty<ConsoleEvent>();

        const string selectSql = """
            SELECT Id, Timestamp, Level, Source, EventType, Message, DetailsJson
            FROM ConsoleEvents
            ORDER BY Timestamp DESC
            LIMIT @limit;
        """;

        using var command = _connection.CreateCommand();
        command.CommandText = selectSql;
        command.Parameters.AddWithValue("@limit", limit);

        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<ConsoleEvent>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new ConsoleEvent(
                Id: reader.GetInt64(0),
                Timestamp: reader.GetInt64(1),
                Level: reader.GetString(2),
                Source: reader.GetString(3),
                EventType: reader.GetString(4),
                Message: reader.GetString(5),
                DetailsJson: reader.IsDBNull(6) ? null : reader.GetString(6)
            ));
        }

        return results;
    }

    public async Task PruneEventsAsync(long olderThanTimestamp, CancellationToken cancellationToken = default)
    {
        if (_connection == null) return;

        const string deleteSql = "DELETE FROM ConsoleEvents WHERE Timestamp < @olderThanTimestamp;";
        using var command = _connection.CreateCommand();
        command.CommandText = deleteSql;
        command.Parameters.AddWithValue("@olderThanTimestamp", olderThanTimestamp);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
        GC.SuppressFinalize(this);
    }
}


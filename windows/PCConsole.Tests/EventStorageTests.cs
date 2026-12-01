using PCConsole.Core.Storage;
using Xunit;

namespace PCConsole.Tests;

public class EventStorageTests
{
    [Fact]
    public async Task SqliteEventStorage_InitializesAndStoresEvents()
    {
        using var storage = new SqliteEventStorage("Data Source=InMemorySample;Mode=Memory;Cache=Shared");
        await storage.InitializeAsync();

        await storage.LogEventAsync(
            level: "INFO",
            source: "TEST",
            eventType: "UNIT_TEST",
            message: "Testing in-memory sqlite storage"
        );

        var events = await storage.GetRecentEventsAsync(10);
        Assert.NotEmpty(events);
        Assert.Equal("UNIT_TEST", events[0].EventType);
        Assert.Equal("Testing in-memory sqlite storage", events[0].Message);
    }

    [Fact]
    public void SqliteEventStorage_DefaultDatabasePath_UsesLocalApplicationData()
    {
        string path = SqliteEventStorage.GetDefaultDatabasePath();
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.StartsWith(localAppData, path, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(Path.Combine("PCConsole", "pc_console_events.db"), path, StringComparison.OrdinalIgnoreCase);
    }
}


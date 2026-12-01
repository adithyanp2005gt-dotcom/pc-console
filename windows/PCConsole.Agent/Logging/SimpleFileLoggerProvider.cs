using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PCConsole.Agent.Logging;

/// <summary>
/// Lightweight single-file rolling log writer in %LOCALAPPDATA%\PCConsole\agent.log
/// so silent background runs retain startup and diagnostic logs without a console window.
/// </summary>
internal sealed class SimpleFileLoggerProvider : ILoggerProvider
{
    private readonly StreamWriter _writer;
    private readonly object _sync = new();
    private readonly ConcurrentDictionary<string, SimpleFileLogger> _loggers = new();

    public SimpleFileLoggerProvider(string logFilePath)
    {
        string? dir = Path.GetDirectoryName(logFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        // Rotate previous log if larger than 2 MB so disk usage stays bounded
        if (File.Exists(logFilePath) && new FileInfo(logFilePath).Length > 2 * 1024 * 1024)
        {
            string backup = logFilePath + ".old";
            File.Move(logFilePath, backup, overwrite: true);
        }

        var stream = new FileStream(logFilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        _writer = new StreamWriter(stream) { AutoFlush = true };
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new SimpleFileLogger(name, this));

    internal void WriteLine(string message)
    {
        lock (_sync)
        {
            try { _writer.WriteLine(message); } catch { /* ignore file I/O errors */ }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            try { _writer.Dispose(); } catch { }
        }
    }

    private sealed class SimpleFileLogger(string category, SimpleFileLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string line = $"{timestamp} [{logLevel}] {category}: {formatter(state, exception)}";
            if (exception != null)
                line += Environment.NewLine + exception;

            provider.WriteLine(line);
        }
    }
}

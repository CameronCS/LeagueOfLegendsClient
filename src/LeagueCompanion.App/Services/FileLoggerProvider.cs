using System.Text;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.App.Services;

/// <summary>
/// Writes logs to <c>%LOCALAPPDATA%\LeagueCompanion\logs\app.log</c> so problems from a real session
/// can be diagnosed after the fact. The previous run is kept as app.previous.log.
/// Nothing in the app logs the lockfile password or auth header, so the file is safe to share.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly StreamWriter _writer;
    private readonly Lock _lock = new();

    public FileLoggerProvider()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeagueCompanion", "logs");
        Directory.CreateDirectory(dir);

        // A second copy of the app (e.g. one from VS, one from a build) can't share app.log, and must
        // not crash over it: it logs to its own file instead.
        try
        {
            _writer = Open(dir, "app.log", keepPrevious: true);
        }
        catch (IOException)
        {
            _writer = Open(dir, $"app.{Environment.ProcessId}.log", keepPrevious: false);
        }
    }

    private static StreamWriter Open(string dir, string name, bool keepPrevious)
    {
        var path = Path.Combine(dir, name);
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);

        // Copy through our own handle, once we own the file: copying before opening could grab another
        // running copy's half-written log.
        if (keepPrevious && stream.Length > 0)
        {
            using var previous = new FileStream(Path.Combine(dir, "app.previous.log"), FileMode.Create, FileAccess.Write);
            stream.CopyTo(previous);
        }

        stream.SetLength(0);

        // FileShare.Read so the log can be opened while the app is running.
        return new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        lock (_lock)
            _writer.Dispose();
    }

    private void Write(string line)
    {
        lock (_lock)
            _writer.WriteLine(line);
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        // "LeagueCompanion.Core.ChampSelect.ChampSelectService" -> "ChampSelectService"
        private readonly string _shortCategory = category[(category.LastIndexOf('.') + 1)..];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var line = $"{DateTime.Now:HH:mm:ss.fff} {logLevel,-11} {_shortCategory}: {formatter(state, exception)}";
            if (exception is not null)
                line += Environment.NewLine + exception;
            provider.Write(line);
        }
    }
}

using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Gaze.Core.Logging;

/// <summary>
/// Lightweight, allocation-conscious rolling file logger (§3, §11 SEC-09).
/// Writes sanitized operational events to %LOCALAPPDATA%\GAZE\logs\ with size rotation.
/// Never logs pixels, raw landmarks, or biometric templates.
/// </summary>
public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    private readonly string _logDir;
    private readonly string _prefix;
    private readonly LogLevel _minLevel;
    private readonly long _maxFileBytes;
    private readonly int _maxFiles;
    private readonly Lock _writeLock = new();
    private readonly ConcurrentDictionary<string, RollingFileLogger> _loggers = new();
    private StreamWriter? _writer;
    private string _currentPath = "";
    private long _currentBytes;
    private bool _disposed;

    public RollingFileLoggerProvider(
        string? logDirectory = null,
        string prefix = "gaze",
        LogLevel minLevel = LogLevel.Information,
        long maxFileBytes = 2 * 1024 * 1024,
        int maxFiles = 5)
    {
        _logDir = logDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GAZE", "logs");
        _prefix = prefix;
        _minLevel = minLevel;
        _maxFileBytes = maxFileBytes;
        _maxFiles = Math.Max(1, maxFiles);
        Directory.CreateDirectory(_logDir);
        OpenNewWriter();
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, c => new RollingFileLogger(this, c));

    internal bool IsEnabled(LogLevel level) => !_disposed && level >= _minLevel && level != LogLevel.None;

    internal void WriteEntry(LogLevel level, string category, EventId eventId, string message, Exception? exception)
    {
        if (_disposed) return;

        // Compact single-line format: ISO-8601 UTC | LVL | Category | Message
        var ts = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
        var lvl = level switch
        {
            LogLevel.Trace => "TRC",
            LogLevel.Debug => "DBG",
            LogLevel.Information => "INF",
            LogLevel.Warning => "WRN",
            LogLevel.Error => "ERR",
            LogLevel.Critical => "CRT",
            _ => "UNK",
        };
        var shortCat = category;
        int lastDot = category.LastIndexOf('.');
        if (lastDot >= 0 && lastDot < category.Length - 1)
            shortCat = category[(lastDot + 1)..];

        var line = exception is null
            ? $"{ts} | {lvl} | {shortCat} | {Sanitize(message)}"
            : $"{ts} | {lvl} | {shortCat} | {Sanitize(message)} | {exception.GetType().Name}: {Sanitize(exception.Message)}";

        lock (_writeLock)
        {
            if (_disposed || _writer is null) return;
            _writer.WriteLine(line);
            _writer.Flush();
            _currentBytes += Encoding.UTF8.GetByteCount(line) + 2;
            if (_currentBytes >= _maxFileBytes)
            {
                Rotate();
            }
        }
    }

    private static string Sanitize(string s) =>
        s.Replace('\r', ' ').Replace('\n', ' ');

    private void OpenNewWriter()
    {
        string date = DateTimeOffset.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        _currentPath = Path.Combine(_logDir, $"{_prefix}-{date}.log");
        var stream = new FileStream(_currentPath, FileMode.Append, FileAccess.Write, FileShare.Read);
        _currentBytes = stream.Length;
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };
        PruneOldFiles();
    }

    private void Rotate()
    {
        _writer?.Dispose();
        _writer = null;
        string stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
        string rotated = Path.Combine(_logDir, $"{_prefix}-{stamp}.log");
        try
        {
            if (File.Exists(_currentPath))
                File.Move(_currentPath, rotated, overwrite: true);
        }
        catch { /* best effort */ }
        OpenNewWriter();
    }

    private void PruneOldFiles()
    {
        try
        {
            var files = new DirectoryInfo(_logDir)
                .GetFiles($"{_prefix}-*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(_maxFiles);
            foreach (var f in files)
            {
                try { f.Delete(); } catch { /* ignore in-use */ }
            }
        }
        catch { /* best effort */ }
    }

    public void Dispose()
    {
        lock (_writeLock)
        {
            if (_disposed) return;
            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
        _loggers.Clear();
    }

    private sealed class RollingFileLogger(RollingFileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => provider.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            string msg = formatter(state, exception);
            provider.WriteEntry(logLevel, category, eventId, msg, exception);
        }
    }
}

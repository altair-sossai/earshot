using System.Globalization;
using Earshot.Core.Configuration;

namespace Earshot.Core.Diagnostics;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message);

/// <summary>
/// Minimal file logger. By design it only receives operational metadata:
/// never write transcript text or audio content here.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _directory;

    public static event Action<LogEntry>? Written;

    /// <summary>Info by default; set EARSHOT_LOG_LEVEL=Debug to troubleshoot (e.g. why a GPU runtime was skipped).</summary>
    public static LogLevel MinimumLevel { get; set; } =
        Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;

    public static string Directory => _directory ??= EarshotPaths.LogsDir;

    public static void Configure(string directory) => _directory = directory;

    public static void Debug(string message) => Write(LogLevel.Debug, message);

    public static void Info(string message) => Write(LogLevel.Info, message);

    public static void Warning(string message) => Write(LogLevel.Warning, message);

    public static void Error(string message, Exception? exception = null) =>
        Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");

    /// <summary>Writes the full exception (with stack trace) to the log file only, for troubleshooting.</summary>
    public static void Exception(string message, Exception exception) =>
        Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);

    public static void Write(LogLevel level, string message) => Write(level, message, force: false);

    private static void Write(LogLevel level, string message, bool force)
    {
        if (level < MinimumLevel && !force)
        {
            return;
        }

        var entry = new LogEntry(DateTimeOffset.Now, level, message);
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
                File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
            }
        }
        catch (IOException)
        {
            // Logging must never break recording.
        }
        catch (UnauthorizedAccessException)
        {
        }

        if (!force)
        {
            Written?.Invoke(entry);
        }
    }

    /// <summary>Deletes log files older than <paramref name="keepDays"/>.</summary>
    public static void Prune(int keepDays = 14)
    {
        try
        {
            if (!System.IO.Directory.Exists(Directory))
            {
                return;
            }

            foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "earshot-*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-keepDays))
                {
                    File.Delete(file);
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

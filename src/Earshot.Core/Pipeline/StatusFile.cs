using System.Text.Json;
using System.Text.Json.Serialization;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Pipeline;

public sealed record StatusEvent(DateTimeOffset Time, LogLevel Level, string Message);

/// <summary>
/// What the background process is doing, published every second so that separate processes
/// (the dashboard window, the tray menu) can show it. Contains metadata only, never transcript text.
/// </summary>
public sealed record StatusSnapshot(
    string Version,
    int ProcessId,
    DateTimeOffset UpdatedAt,
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    double RecordingSeconds,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    string Model,
    string Language,
    string TranscriptsDir,
    IReadOnlyList<StatusEvent> Events,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null,
    TaskDetection.TaskDetectionStatus? Tasks = null,
    IReadOnlyDictionary<string, string>? AppNames = null,
    string? AvailableUpdate = null)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);

    public TimeSpan RecordingElapsed => TimeSpan.FromSeconds(RecordingSeconds);

    public bool IsStale(DateTimeOffset now) => now - UpdatedAt > StaleAfter;

    public static StatusSnapshot From(EngineStatus status, EarshotOptions options, IEnumerable<LogEntry> events, DateTimeOffset now, TaskDetection.TaskDetectionStatus? tasks = null, string? availableUpdate = null) => new(
        AppInfo.Version,
        Environment.ProcessId,
        now,
        status.State,
        status.Mode,
        status.CurrentApp,
        status.RecordingElapsed.TotalSeconds,
        status.MicLevel,
        status.SystemLevel,
        status.QueueLength,
        status.TranscribingSession,
        status.TranscribingProgress,
        status.LastTranscript,
        status.LastError,
        options.Model.Name,
        options.Transcription.Language,
        options.Output.ExpandedTranscriptsDir,
        events.Select(e => new StatusEvent(e.Time, e.Level, e.Message)).ToList(),
        status.Queue,
        status.Failed,
        status.PausedUntil,
        tasks,
        options.Output.AppNames,
        availableUpdate);
}

public static class StatusFile
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath => Path.Combine(EarshotPaths.LocalDir, "status.json");

    public static void Write(StatusSnapshot snapshot, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(snapshot, Json));
    }

    /// <summary>Returns null when there is no (valid) status, e.g. Earshot is not running.</summary>
    public static StatusSnapshot? Read(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void Delete(string? path = null)
    {
        try
        {
            File.Delete(path ?? DefaultPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

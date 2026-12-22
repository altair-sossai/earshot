using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;

namespace Earshot.Core.Pipeline;

[JsonConverter(typeof(JsonStringEnumConverter<SessionStatus>))]
public enum SessionStatus
{
    Recording,
    Pending,
    Transcribing,
    Done,
    Failed,
}

/// <summary>Metadata of one recording, stored as "session.json" next to its audio tracks.</summary>
public sealed class SessionInfo
{
    public required string Id { get; init; }

    public required string App { get; init; }

    /// <summary>The meeting's name, read from the meeting app's window while recording (null when unknown).</summary>
    public string? Title { get; set; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>
    /// How much of the tracks is the meeting: what was recorded after it is cut off before the transcription (see
    /// <see cref="SessionTranscriber"/>). Null keeps them whole.
    /// </summary>
    public TimeSpan? CutTo { get; set; }

    public SessionStatus Status { get; set; }

    public int Attempts { get; set; }

    /// <summary>True for chunks recorded by <see cref="TriggerMode.Continuous"/> (silent chunks produce no file).</summary>
    public bool Continuous { get; init; }

    public List<SessionTrack> Tracks { get; init; } = [];

    /// <summary>Screenshots taken during the recording.</summary>
    public List<SessionScreenshot> Screenshots { get; init; } = [];

    /// <summary>
    /// Transcript path without extension, reserved in the transcripts folder by the first screenshot:
    /// screenshots go straight to the folder of that name and the transcript is written next to it.
    /// </summary>
    public string? OutputBase { get; set; }

    public string? TranscriptPath { get; set; }

    public string? Error { get; set; }

    [JsonIgnore]
    public string Directory { get; set; } = "";

    [JsonIgnore]
    public TimeSpan Duration => (EndedAt ?? DateTimeOffset.Now) - StartedAt;

    /// <summary>How long the meeting was recorded: zero while it is still being recorded (unlike <see cref="Duration"/>).</summary>
    [JsonIgnore]
    public TimeSpan RecordedLength => (EndedAt ?? StartedAt) - StartedAt;

    /// <summary>Where <paramref name="track"/>'s audio file is (in the session's folder).</summary>
    public string TrackPath(SessionTrack track) => Path.Combine(Directory, track.FileName);
}

public sealed record SessionTrack(
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrackKind>))] TrackKind Kind,
    string FileName);

/// <summary>A screenshot taken <paramref name="Offset"/> into the recording (same clock as the transcript times).</summary>
/// <param name="FileName">Full path of the image (in the transcripts folder); relative to the session directory in 0.1.10.</param>
/// <param name="Window">Title of the captured window, when known.</param>
public sealed record SessionScreenshot(TimeSpan Offset, string FileName, string? Window)
{
    public string FullPath(SessionInfo session) => Path.IsPathRooted(FileName) ? FileName : Path.Combine(session.Directory, FileName);
}

public sealed class SessionStore(string audioDir)
{
    public const string FileName = "session.json";
    public const int MaxAttempts = 3;

    public string AudioDir { get; } = audioDir;

    public SessionInfo Create(string app, DateTimeOffset startedAt, bool continuous = false)
    {
        var safeApp = FileNameTemplate.SanitizeSegment(app);
        var id = startedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + safeApp;
        var directory = UniqueDirectory(AudioDir, id);
        System.IO.Directory.CreateDirectory(directory);
        var session = new SessionInfo
        {
            Id = Path.GetFileName(directory),
            App = app,
            StartedAt = startedAt,
            Status = SessionStatus.Recording,
            Continuous = continuous,
            Directory = directory,
        };
        Save(session);
        return session;
    }

    public void Save(SessionInfo session)
    {
        var path = Path.Combine(session.Directory, FileName);
        SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(session, ConfigStore.JsonOptions));
    }

    /// <summary>
    /// Saves a PNG taken <paramref name="offset"/> into the recording straight to the transcripts folder
    /// (e.g. "2026-12-02/1510-chrome/00-12-34.png", next to the future "1510-chrome.md").
    /// </summary>
    public SessionScreenshot AddScreenshot(SessionInfo session, OutputOptions output, TimeSpan offset, byte[] png, string? window)
    {
        session.OutputBase ??= Output.TranscriptWriter.ReserveBasePath(output, session.App, session.StartedAt, session.Title);
        System.IO.Directory.CreateDirectory(session.OutputBase);
        var basePath = Path.Combine(session.OutputBase, ScreenshotFileName(offset));
        var path = FileNameTemplate.MakeUnique(basePath, ".png");
        File.WriteAllBytes(path, png);

        var screenshot = new SessionScreenshot(offset, path, string.IsNullOrWhiteSpace(window) ? null : window.Trim());
        session.Screenshots.Add(screenshot);
        Save(session);
        return screenshot;
    }

    /// <summary>"00-12-34": the transcript timestamp, usable as a file name.</summary>
    public static string ScreenshotFileName(TimeSpan offset) => Output.TranscriptWriter.FormatTime(offset).Replace(':', '-');

    public SessionInfo? Load(string directory)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var session = JsonSerializer.Deserialize<SessionInfo>(File.ReadAllText(path), ConfigStore.JsonOptions);
            if (session is not null)
            {
                session.Directory = directory;
            }

            return session;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Sessions that still need transcription (including ones interrupted by a crash).</summary>
    public IReadOnlyList<SessionInfo> FindUnfinished() =>
        All().Where(s => s.Status is SessionStatus.Recording or SessionStatus.Pending or SessionStatus.Transcribing).ToList();

    /// <summary>The meetings whose transcription failed every attempt (kept, with their audio, until retried).</summary>
    public IReadOnlyList<SessionInfo> FindFailed() => All().Where(s => s.Status == SessionStatus.Failed).ToList();

    /// <summary>The folder <paramref name="name"/> in <paramref name="parent"/>, or "-2", "-3"... when that one exists.</summary>
    private static string UniqueDirectory(string parent, string name)
    {
        var directory = Path.Combine(parent, name);
        for (var i = 2; System.IO.Directory.Exists(directory); i++)
        {
            directory = Path.Combine(parent, $"{name}-{i}");
        }

        return directory;
    }

    public IReadOnlyList<SessionInfo> All()
    {
        if (!System.IO.Directory.Exists(AudioDir))
        {
            return [];
        }

        return System.IO.Directory.EnumerateDirectories(AudioDir)
            .Select(Load)
            .OfType<SessionInfo>()
            .OrderBy(s => s.StartedAt)
            .ToList();
    }

    /// <summary>
    /// Moves every session (finished or still to be transcribed) to <paramref name="destination"/>, keeping each
    /// folder name ("-2", "-3"... on a clash), and points the transcripts' audio links to the new folders.
    /// Works across drives. Earshot must not be recording while this runs.
    /// </summary>
    public IReadOnlyList<SessionInfo> MoveAll(string destination, Action<string>? progress = null)
    {
        var target = Path.GetFullPath(destination);
        if (EarshotPaths.SameFolder(AudioDir, target))
        {
            return [];
        }

        System.IO.Directory.CreateDirectory(target);
        var moved = new List<SessionInfo>();
        foreach (var session in All())
        {
            progress?.Invoke(session.Id);
            var newDirectory = UniqueDirectory(target, Path.GetFileName(session.Directory));
            MoveDirectory(session.Directory, newDirectory);
            if (session.TranscriptPath is { } transcript)
            {
                Output.TranscriptWriter.RelinkAudio(transcript, session.Directory, newDirectory);
            }

            session.Directory = newDirectory;
            moved.Add(session);
        }

        return moved;
    }

    private static void MoveDirectory(string source, string destination)
    {
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(source)), Path.GetPathRoot(Path.GetFullPath(destination)), StringComparison.OrdinalIgnoreCase))
        {
            System.IO.Directory.Move(source, destination);
            return;
        }

        // Another drive: copy everything first, delete the original only once the copy is complete.
        foreach (var file in System.IO.Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(destination, Path.GetRelativePath(source, file));
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        System.IO.Directory.CreateDirectory(destination);
        System.IO.Directory.Delete(source, recursive: true);
    }

    public static void Delete(SessionInfo session)
    {
        try
        {
            System.IO.Directory.Delete(session.Directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

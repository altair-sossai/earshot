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

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? EndedAt { get; set; }

    public SessionStatus Status { get; set; }

    public int Attempts { get; set; }

    /// <summary>True for chunks recorded by <see cref="TriggerMode.Continuous"/> (silent chunks produce no file).</summary>
    public bool Continuous { get; init; }

    public List<SessionTrack> Tracks { get; init; } = [];

    public string? TranscriptPath { get; set; }

    public string? Error { get; set; }

    [JsonIgnore]
    public string Directory { get; set; } = "";

    [JsonIgnore]
    public TimeSpan Duration => (EndedAt ?? DateTimeOffset.Now) - StartedAt;
}

public sealed record SessionTrack(
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrackKind>))] TrackKind Kind,
    string FileName);

public sealed class SessionStore(string audioDir)
{
    public const string FileName = "session.json";
    public const int MaxAttempts = 3;

    public string AudioDir { get; } = audioDir;

    public SessionInfo Create(string app, DateTimeOffset startedAt, bool continuous = false)
    {
        var safeApp = FileNameTemplate.SanitizeSegment(app);
        var id = startedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + safeApp;
        var directory = Path.Combine(AudioDir, id);
        for (var i = 2; System.IO.Directory.Exists(directory); i++)
        {
            directory = Path.Combine(AudioDir, $"{id}-{i}");
        }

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
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(session, ConfigStore.JsonOptions));
        File.Move(temp, path, overwrite: true);
    }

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

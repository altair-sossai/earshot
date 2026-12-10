using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Earshot.Core.Configuration;

namespace Earshot.Core.TaskDetection;

/// <summary>Where a detected task stands: just found, handed to an agent, or set aside by the user.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TaskState>))]
public enum TaskState
{
    New,
    Sent,
    Dismissed,
}

/// <summary>
/// A task found in a meeting: what to do, what was said about it and when, who asked, the project it seems to belong to,
/// and what is still missing to do it. Nothing is done with it until the user sends it to an agent.
/// </summary>
public sealed class DetectedTask
{
    /// <summary>Short unique ID ("a3f9c2"), also what an agent passes to the MCP tool "get_task".</summary>
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    /// <summary>What was said, as transcribed.</summary>
    public string Quote { get; set; } = "";

    /// <summary>Who asked for it, as the transcript names them ("Eu", "Pessoa 2", "Ana"); empty when unknown.</summary>
    public string RequestedBy { get; set; } = "";

    /// <summary>When it was said, from the start of the meeting ("00:12:34").</summary>
    public string At { get; set; } = "";

    /// <summary>The project it seems to belong to (one of the settings' projects), or null.</summary>
    public string? Project { get; set; }

    /// <summary>The folder the agent should work in: the project's, the default one, or null (the agent asks).</summary>
    public string? Folder { get; set; }

    /// <summary>What is still unclear to do it ("which sheet?"): the agent asks before doing anything.</summary>
    public List<string> Questions { get; set; } = [];

    /// <summary>"high" or "medium".</summary>
    public string Confidence { get; set; } = "high";

    public TaskState State { get; set; }

    /// <summary>"codex" or "claude", once sent.</summary>
    public string? SentTo { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public DateTimeOffset DetectedAt { get; set; }

    /// <summary>Seconds between the moment it was said and the moment it was found.</summary>
    public double? DelaySeconds { get; set; }

    /// <summary>Marked by the user with the shortcut ("there is a task here").</summary>
    public bool Marked { get; set; }

    /// <summary>Found when the meeting ended, in its final transcript.</summary>
    public bool Final { get; set; }

    /// <summary>The time of <see cref="At"/>, or zero.</summary>
    [JsonIgnore]
    public TimeSpan Offset => TimeSpan.TryParse(At, System.Globalization.CultureInfo.InvariantCulture, out var time) ? time : TimeSpan.Zero;
}

/// <summary>What the detection of a meeting is doing: following it live, reading its final transcript, or done.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TaskFileState>))]
public enum TaskFileState
{
    Live,
    Finishing,
    Done,
}

/// <summary>
/// The tasks of one meeting: "tasks.json" in the meeting's recording folder while it goes on, then
/// "&lt;transcript name&gt;.tasks.json" next to its transcript. The recorder writes it as it finds tasks; the app marks them
/// sent or dismissed. Both change it only through <see cref="TaskStore.Update"/>.
/// </summary>
public sealed class TaskFile
{
    public string SessionId { get; set; } = "";

    public string App { get; set; } = "";

    public string? Title { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public TaskFileState State { get; set; }

    /// <summary>The user turned detection off for this meeting only.</summary>
    public bool Paused { get; set; }

    /// <summary>How far the meeting has been read, in seconds from its start.</summary>
    public double ReadSeconds { get; set; }

    /// <summary>How many times the model was asked.</summary>
    public int Checks { get; set; }

    /// <summary>How long the model took to answer, in all (seconds): divided by <see cref="Checks"/>, the usual wait.</summary>
    public double CheckSeconds { get; set; }

    /// <summary>The meeting's transcript, once written.</summary>
    public string? TranscriptPath { get; set; }

    /// <summary>Why the last check failed, or null.</summary>
    public string? Error { get; set; }

    /// <summary>Grows with each change, so readers know when to read it again.</summary>
    public int Revision { get; set; }

    public List<DetectedTask> Tasks { get; set; } = [];

    public DetectedTask? Find(string id) => Tasks.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads and writes task files, one writer at a time across processes (the recorder and the app), and always whole
/// (written aside, then moved in place).
/// </summary>
public static class TaskStore
{
    public const string SessionFileName = "tasks.json";

    public const string Suffix = ".tasks.json";

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The task file of a meeting still being recorded or transcribed (in its recording folder).</summary>
    public static string SessionPath(string sessionDirectory) => Path.Combine(sessionDirectory, SessionFileName);

    /// <summary>"&lt;transcript name&gt;.tasks.json" next to the transcript.</summary>
    public static string PathOf(string transcriptPath) =>
        Path.Combine(Path.GetDirectoryName(transcriptPath) ?? "", Path.GetFileNameWithoutExtension(transcriptPath) + Suffix);

    public static bool IsTaskFile(string path) => path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The file at <paramref name="path"/>, or null when it is missing or unreadable.</summary>
    public static TaskFile? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<TaskFile>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the file (or starts from <paramref name="create"/> when there is none), applies <paramref name="change"/>,
    /// and writes it back with a new revision, while no other process does the same. Returns the file as written, or
    /// null when there was none and nothing to create from.
    /// </summary>
    public static TaskFile? Update(string path, Action<TaskFile> change, Func<TaskFile>? create = null) => Locked(() =>
    {
        var file = Load(path) ?? create?.Invoke();
        if (file is null)
        {
            return null;
        }

        change(file);
        Write(path, file);
        return file;
    });

    /// <summary>
    /// Like <see cref="Update"/>, for a meeting's file that may have just moved next to its transcript: when
    /// <paramref name="path"/> is gone, the file of the same meeting (<paramref name="sessionId"/>) in
    /// <paramref name="transcriptsDir"/> is changed instead. Null when neither is found.
    /// </summary>
    public static TaskFile? UpdateMeeting(string path, string sessionId, string transcriptsDir, Action<TaskFile> change)
    {
        if (Update(path, change) is { } file)
        {
            return file;
        }

        var moved = sessionId.Length == 0 ? null : All(transcriptsDir).FirstOrDefault(p => Load(p)?.SessionId == sessionId);
        return moved is null ? null : Update(moved, change);
    }

    /// <summary>
    /// Moves a meeting's file from <paramref name="from"/> (its recording folder) to <paramref name="to"/> (next to its
    /// transcript), applying <paramref name="change"/>, while no other process writes it: a task the app marks sent at
    /// that moment is not lost. Starts from <paramref name="fallback"/> when <paramref name="from"/> cannot be read.
    /// </summary>
    public static TaskFile Move(string from, string to, Action<TaskFile> change, TaskFile fallback) => Locked(() =>
    {
        var file = Load(from) ?? fallback;
        change(file);
        file.Revision = Math.Max(file.Revision, Load(to)?.Revision ?? 0);
        Write(to, file);
        SafeFile.TryDelete(from);
        return file;
    });

    private static void Write(string path, TaskFile file)
    {
        file.Revision++;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(file, Json));
    }

    /// <summary>Runs <paramref name="action"/> while no other process (the recorder, the app) changes a task file.</summary>
    private static T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, EarshotPaths.KernelObjectName("Tasks"));
        bool owned;
        try
        {
            owned = mutex.WaitOne(TimeSpan.FromSeconds(30));
        }
        catch (AbandonedMutexException)
        {
            owned = true; // the other process died while writing: the file is whole anyway (written aside first)
        }

        if (!owned)
        {
            // Never write without the lock: the other writer's change would be lost. Callers handle IOException.
            throw new IOException("The task files are busy: another Earshot process did not let go of them.");
        }

        try
        {
            return action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>A new short ID, unlikely to repeat among the tasks of all meetings.</summary>
    public static string NewId() => Convert.ToHexStringLower(Guid.NewGuid().ToByteArray().AsSpan(0, 4));

    /// <summary>
    /// The task files of the meetings in <paramref name="transcriptsDir"/> (newest first), and the one of the meeting being
    /// recorded (<paramref name="current"/>), for the MCP tools.
    /// </summary>
    public static IReadOnlyList<string> All(string transcriptsDir, string? current = null)
    {
        var files = new List<string>();
        if (current is not null && File.Exists(current))
        {
            files.Add(current);
        }

        if (Directory.Exists(transcriptsDir))
        {
            // A folder that cannot be read (System Volume Information at a drive's root) is skipped, never fatal.
            files.AddRange(new DirectoryInfo(transcriptsDir)
                .EnumerateFiles("*" + Suffix, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => f.FullName));
        }

        return files;
    }

    /// <summary>The task with <paramref name="id"/> and its meeting, searching the newest meetings first.</summary>
    public static (TaskFile File, DetectedTask Task)? FindTask(string transcriptsDir, string id, string? current = null)
    {
        foreach (var path in All(transcriptsDir, current))
        {
            if (Load(path) is { } file && file.Find(id) is { } task)
            {
                return (file, task);
            }
        }

        return null;
    }
}

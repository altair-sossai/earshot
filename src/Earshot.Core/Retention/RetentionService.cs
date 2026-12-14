using System.Text.RegularExpressions;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;

namespace Earshot.Core.Retention;

public sealed record RetentionResult(IReadOnlyList<string> Transcripts, IReadOnlyList<string> Sessions, long Bytes, IReadOnlyList<string>? Tasks = null, IReadOnlyList<string>? Audio = null)
{
    /// <summary>The task lists deleted on their own (older than TaskDetection.KeepDays); those of a transcript deleted go with it.</summary>
    public IReadOnlyList<string> TaskLists => Tasks ?? [];

    /// <summary>The audio files deleted next to transcripts that were kept (Retention.DeleteTranscriptAudio); those of a transcript deleted go with it.</summary>
    public IReadOnlyList<string> AudioFiles => Audio ?? [];

    public int Count => Transcripts.Count + Sessions.Count + TaskLists.Count + AudioFiles.Count;
}

/// <summary>
/// Deletes data older than <see cref="RetentionOptions.Days"/>, and task lists older than
/// <see cref="TaskDetectionOptions.KeepDays"/>. Safety rules: only transcript files that carry Earshot's marker are touched
/// (anything else in the folder is left alone), recordings that were not transcribed yet are never deleted, and a task
/// list goes only once its meeting has ended.
/// </summary>
public static partial class RetentionService
{
    public static RetentionResult Run(EarshotOptions options, DateTimeOffset now, bool dryRun = false)
    {
        var retention = options.Retention;
        var deleter = new Deleter(dryRun);
        var tasks = new List<string>();
        long bytes = 0;
        if (options.TaskDetection.KeepDays > 0)
        {
            try
            {
                bytes += DeleteOldTaskLists(options.Output.ExpandedTranscriptsDir, now - TimeSpan.FromDays(options.TaskDetection.KeepDays), deleter, tasks);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The task lists are a side matter: the transcripts and recordings below are still cleaned up.
                Log.Warning($"Retention: could not go through the task lists: {ex.Message}");
            }
            if (!dryRun && tasks.Count > 0)
            {
                Log.Info($"Retention: deleted the tasks of {tasks.Count} meeting(s) older than {options.TaskDetection.KeepDays} day(s).");
            }
        }

        if (retention.Days <= 0)
        {
            return new RetentionResult([], [], bytes, tasks);
        }

        var cutoff = now - TimeSpan.FromDays(retention.Days);
        var transcripts = new List<string>();
        var sessions = new List<string>();
        var audio = new List<string>();
        if (retention.DeleteTranscripts)
        {
            bytes += DeleteOldTranscripts(options.Output.ExpandedTranscriptsDir, cutoff, deleter, transcripts);
        }
        else if (retention.DeleteTranscriptAudio)
        {
            bytes += DeleteOldTranscriptAudio(options.Output.ExpandedTranscriptsDir, cutoff, deleter, audio);
        }

        if (retention.DeleteAudio)
        {
            bytes += DeleteOldRecordings(options.Output.ExpandedAudioDir, cutoff, deleter, sessions);
        }

        if (!dryRun)
        {
            Log.Prune(retention.Days);
            if (transcripts.Count + sessions.Count + audio.Count > 0)
            {
                Log.Info($"Retention: deleted {transcripts.Count} transcript(s), {audio.Count} audio file(s) of kept transcripts and {sessions.Count} recording(s) older than {retention.Days} day(s).");
            }
        }

        return new RetentionResult(transcripts, sessions, bytes, tasks, audio);
    }

    /// <summary>
    /// Deletes the task lists ("&lt;name&gt;.tasks.json") of meetings that started before <paramref name="cutoff"/> and have
    /// ended; the transcript stays. Only files Earshot can read as a task list are touched. Returns the bytes.
    /// </summary>
    private static long DeleteOldTaskLists(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
    {
        long bytes = 0;
        foreach (var path in TaskDetection.TaskStore.All(root))
        {
            var file = new FileInfo(path);
            if (!file.Exists || TaskDetection.TaskStore.Load(path) is not { } list || list.State != TaskDetection.TaskFileState.Done)
            {
                continue;
            }

            var started = list.StartedAt != default ? list.StartedAt : new DateTimeOffset(file.LastWriteTimeUtc);
            if (started >= cutoff)
            {
                continue;
            }

            var size = file.Length;
            if (deleter.Delete(file))
            {
                deleted.Add(path);
                bytes += size;
            }
        }

        return bytes;
    }

    /// <summary>
    /// Deletes Earshot's transcripts last written before <paramref name="cutoff"/>, with what belongs to each (screenshots,
    /// audio, summary, details), then the folders left empty. Adds each transcript to <paramref name="deleted"/>; returns the bytes.
    /// </summary>
    private static long DeleteOldTranscripts(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
    {
        long bytes = 0;
        foreach (var file in OldTranscripts(root, cutoff))
        {
            var size = file.Length;
            if (deleter.Delete(file))
            {
                deleted.Add(file.FullName);
                bytes += size + DeleteScreenshots(file.FullName, deleter) + DeleteAudioFiles(file.FullName, deleter) + deleter.DeleteIfExists(MeetingSummary.PathOf(file.FullName)) + deleter.DeleteIfExists(MeetingDetailsFile.PathOf(file.FullName)) + deleter.DeleteIfExists(TaskDetection.TaskStore.PathOf(file.FullName));
            }
        }

        if (!deleter.DryRun)
        {
            RemoveEmptyDirectories(root);
        }

        return bytes;
    }

    /// <summary>
    /// Deletes the audio next to the transcripts last written before <paramref name="cutoff"/>, which stay without the
    /// links to it. Adds each file to <paramref name="deleted"/>; returns the bytes.
    /// </summary>
    private static long DeleteOldTranscriptAudio(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
    {
        if (!Directory.Exists(root))
        {
            return 0;
        }

        long bytes = 0;
        foreach (var transcript in TranscriptFiles.Enumerate(root, skipInaccessible: true).Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime).ToList())
        {
            // The audio first: every transcript ever kept is looked at each time, and few of them still have any.
            var files = MeetingAudioExporter.FilesOf(transcript.FullName).Select(f => new FileInfo(f)).ToList();
            if (files.Count == 0 || !IsEarshotTranscript(transcript.FullName))
            {
                continue;
            }

            // The links first: a transcript that cannot be changed now (open in another program) keeps its audio until next time.
            if (!deleter.DryRun && !SafeFile.Try(() => TranscriptWriter.UnlinkAudioFiles(transcript.FullName)))
            {
                Log.Warning($"Retention: {transcript.Name} could not be changed; its audio stays for now.");
                continue;
            }

            foreach (var file in files)
            {
                var size = file.Length;
                if (deleter.Delete(file))
                {
                    deleted.Add(file.FullName);
                    bytes += size;
                }
            }
        }

        return bytes;
    }

    /// <summary>
    /// Deletes the recordings of meetings transcribed and ended before <paramref name="cutoff"/>. Adds each folder to
    /// <paramref name="deleted"/>; returns the bytes.
    /// </summary>
    private static long DeleteOldRecordings(string audioDir, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
    {
        long bytes = 0;
        foreach (var session in new SessionStore(audioDir).All())
        {
            // Failed meetings have no transcript yet: their audio is all there is, so it waits for a retry
            // ("earshot retry") or an explicit discard ("earshot retry --discard").
            if (session.Status != SessionStatus.Done || (session.EndedAt ?? session.StartedAt) >= cutoff)
            {
                continue;
            }

            var size = DirectorySize(session.Directory);
            if (deleter.DeleteDirectory(session.Directory))
            {
                deleted.Add(session.Directory);
                bytes += size;
            }
        }

        return bytes;
    }

    /// <summary>
    /// True when the file was written by Earshot, by the same rule as the meeting list (the marker in the front matter,
    /// or a text transcript's header and closing marker); never a meeting summary, nor notes that only mention the marker.
    /// </summary>
    public static bool IsEarshotTranscript(string path)
    {
        if (MeetingSummary.IsSummary(path))
        {
            return false; // an agent may copy the transcript's front matter into it
        }

        try
        {
            return TranscriptLibrary.IsEarshotTranscript(new FileInfo(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return false;
        }
    }

    private static IEnumerable<FileInfo> OldTranscripts(string root, DateTimeOffset cutoff)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        return TranscriptFiles.Enumerate(root, skipInaccessible: true)
            .Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime && IsEarshotTranscript(f.FullName))
            .ToList();
    }

    /// <summary>
    /// Deletes the screenshots that belong to a transcript ("1400-teams/00-12-34.png" next to "1400-teams.md").
    /// Only PNG files named after a timestamp are touched; the folder goes only when it ends up empty.
    /// </summary>
    private static long DeleteScreenshots(string transcriptPath, Deleter deleter)
    {
        var directory = TranscriptWriter.ImagesDirectory(transcriptPath);
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var bytes = deleter.DeleteAll(new DirectoryInfo(directory).EnumerateFiles("*.png").Where(f => ScreenshotName().IsMatch(f.Name)).ToList());
        if (!deleter.DryRun && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            SafeFile.Try(() => Directory.Delete(directory));
        }

        return bytes;
    }

    /// <summary>Deletes the audio saved next to a transcript ("1400-teams.mp3", "1400-teams.me.mp3"...).</summary>
    private static long DeleteAudioFiles(string transcriptPath, Deleter deleter) =>
        deleter.DeleteAll(MeetingAudioExporter.FilesOf(transcriptPath).Select(f => new FileInfo(f)).ToList());

    [GeneratedRegex(@"^\d{2,}-\d{2}-\d{2}(-\d+)?\.png$", RegexOptions.IgnoreCase)]
    private static partial Regex ScreenshotName();

    private static void RemoveEmptyDirectories(string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                SafeFile.Try(() => Directory.Delete(directory));
            }
        }
    }

    private static long DirectorySize(string directory) =>
        Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0;

    /// <summary>Deletes files and folders, or with <see cref="DryRun"/> only says it would: each call returns as if it had.</summary>
    private sealed class Deleter(bool dryRun)
    {
        public bool DryRun { get; } = dryRun;

        public bool Delete(FileInfo file) => DryRun || SafeFile.Try(file.Delete);

        public bool DeleteDirectory(string directory) => DryRun || SafeFile.Try(() => Directory.Delete(directory, recursive: true));

        /// <summary>The bytes of the files deleted (each one's size is read before it goes).</summary>
        public long DeleteAll(IEnumerable<FileInfo> files)
        {
            long bytes = 0;
            foreach (var file in files)
            {
                var size = file.Length;
                if (Delete(file))
                {
                    bytes += size;
                }
            }

            return bytes;
        }

        /// <summary>Deletes the file at <paramref name="path"/>, if there is one ("1400-teams.summary.md", "1400-teams.details.json"); returns its bytes.</summary>
        public long DeleteIfExists(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return 0;
            }

            var size = file.Length;
            return Delete(file) ? size : 0;
        }
    }
}

using System.Text.RegularExpressions;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;

namespace Earshot.Core.Retention;

public sealed record RetentionResult(IReadOnlyList<string> Transcripts, IReadOnlyList<string> Sessions, long Bytes)
{
    public int Count => Transcripts.Count + Sessions.Count;
}

/// <summary>
/// Deletes data older than <see cref="RetentionOptions.Days"/>. Safety rules:
/// only transcript files that carry Earshot's marker are touched (anything else in the folder is
/// left alone), and recordings that were not transcribed yet are never deleted.
/// </summary>
public static partial class RetentionService
{
    public static RetentionResult Run(EarshotOptions options, DateTimeOffset now, bool dryRun = false)
    {
        var retention = options.Retention;
        if (retention.Days <= 0)
        {
            return new RetentionResult([], [], 0);
        }

        var cutoff = now - TimeSpan.FromDays(retention.Days);
        var deleter = new Deleter(dryRun);
        long bytes = 0;
        var transcripts = new List<string>();
        var sessions = new List<string>();
        if (retention.DeleteTranscripts)
        {
            bytes += DeleteOldTranscripts(options.Output.ExpandedTranscriptsDir, cutoff, deleter, transcripts);
        }

        if (retention.DeleteAudio)
        {
            bytes += DeleteOldRecordings(options.Output.ExpandedAudioDir, cutoff, deleter, sessions);
        }

        if (!dryRun)
        {
            Log.Prune(retention.Days);
            if (transcripts.Count + sessions.Count > 0)
            {
                Log.Info($"Retention: deleted {transcripts.Count} transcript(s) and {sessions.Count} recording(s) older than {retention.Days} day(s).");
            }
        }

        return new RetentionResult(transcripts, sessions, bytes);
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
                bytes += size + DeleteScreenshots(file.FullName, deleter) + DeleteAudioFiles(file.FullName, deleter) + deleter.DeleteIfExists(MeetingSummary.PathOf(file.FullName)) + deleter.DeleteIfExists(MeetingDetailsFile.PathOf(file.FullName));
            }
        }

        if (!deleter.DryRun)
        {
            RemoveEmptyDirectories(root);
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

    /// <summary>True when the file was written by Earshot (front matter or footer marker); never a meeting summary.</summary>
    public static bool IsEarshotTranscript(string path)
    {
        if (MeetingSummary.IsSummary(path))
        {
            return false; // an agent may copy the transcript's front matter into it
        }

        try
        {
            using var reader = new StreamReader(path);
            var buffer = new char[4096];
            var head = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            if (head.Contains(TranscriptWriter.MarkdownMarker, StringComparison.Ordinal))
            {
                return true;
            }

            // Text transcripts carry the marker in their last line.
            var info = new FileInfo(path);
            if (info.Length <= buffer.Length)
            {
                return head.Contains(TranscriptWriter.TextMarker, StringComparison.Ordinal);
            }

            reader.BaseStream.Seek(-Math.Min(info.Length, 512), SeekOrigin.End);
            reader.DiscardBufferedData();
            return reader.ReadToEnd().Contains(TranscriptWriter.TextMarker, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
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

        return new DirectoryInfo(root)
            .EnumerateFiles("*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => f.Extension is ".md" or ".txt" && f.LastWriteTimeUtc < cutoff.UtcDateTime && IsEarshotTranscript(f.FullName))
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

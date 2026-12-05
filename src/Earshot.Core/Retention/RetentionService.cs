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
        long bytes = 0;
        var transcripts = new List<string>();
        var sessions = new List<string>();

        if (retention.DeleteTranscripts)
        {
            var root = Environment.ExpandEnvironmentVariables(options.Output.TranscriptsDir);
            foreach (var file in OldTranscripts(root, cutoff))
            {
                var size = file.Length;
                if (dryRun || TryDelete(() => file.Delete()))
                {
                    transcripts.Add(file.FullName);
                    bytes += size + DeleteScreenshots(file.FullName, dryRun) + DeleteAudioFiles(file.FullName, dryRun) + DeleteSummary(file.FullName, dryRun) + DeleteDetails(file.FullName, dryRun);
                }
            }

            if (!dryRun)
            {
                RemoveEmptyDirectories(root);
            }
        }

        if (retention.DeleteAudio)
        {
            var store = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
            foreach (var session in store.All())
            {
                // Failed meetings have no transcript yet: their audio is all there is, so it waits for a retry
                // ("earshot retry") or an explicit discard ("earshot retry --discard").
                if (session.Status != SessionStatus.Done || (session.EndedAt ?? session.StartedAt) >= cutoff)
                {
                    continue;
                }

                var size = DirectorySize(session.Directory);
                if (dryRun || TryDelete(() => Directory.Delete(session.Directory, recursive: true)))
                {
                    sessions.Add(session.Directory);
                    bytes += size;
                }
            }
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
    private static long DeleteScreenshots(string transcriptPath, bool dryRun)
    {
        var directory = TranscriptWriter.ImagesDirectory(transcriptPath);
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        long bytes = 0;
        foreach (var image in new DirectoryInfo(directory).EnumerateFiles("*.png").Where(f => ScreenshotName().IsMatch(f.Name)).ToList())
        {
            var size = image.Length;
            if (dryRun || TryDelete(image.Delete))
            {
                bytes += size;
            }
        }

        if (!dryRun && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            TryDelete(() => Directory.Delete(directory));
        }

        return bytes;
    }

    /// <summary>Deletes the audio saved next to a transcript ("1400-teams.mp3", "1400-teams.me.mp3"...).</summary>
    private static long DeleteAudioFiles(string transcriptPath, bool dryRun)
    {
        long bytes = 0;
        foreach (var audio in MeetingAudioExporter.FilesOf(transcriptPath).Select(f => new FileInfo(f)).ToList())
        {
            var size = audio.Length;
            if (dryRun || TryDelete(audio.Delete))
            {
                bytes += size;
            }
        }

        return bytes;
    }

    /// <summary>Deletes the summary an agent wrote next to a transcript ("1400-teams.summary.md").</summary>
    private static long DeleteSummary(string transcriptPath, bool dryRun)
    {
        var summary = new FileInfo(MeetingSummary.PathOf(transcriptPath));
        if (!summary.Exists)
        {
            return 0;
        }

        var size = summary.Length;
        return dryRun || TryDelete(summary.Delete) ? size : 0;
    }

    /// <summary>Deletes the details a local model wrote next to a transcript ("1400-teams.details.json").</summary>
    private static long DeleteDetails(string transcriptPath, bool dryRun)
    {
        var details = new FileInfo(MeetingDetailsFile.PathOf(transcriptPath));
        if (!details.Exists)
        {
            return 0;
        }

        var size = details.Length;
        return dryRun || TryDelete(details.Delete) ? size : 0;
    }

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
                TryDelete(() => Directory.Delete(directory));
            }
        }
    }

    private static long DirectorySize(string directory) =>
        Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0;

    private static bool TryDelete(Action delete)
    {
        try
        {
            delete();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}

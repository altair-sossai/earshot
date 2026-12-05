namespace Earshot.Core.Output;

/// <summary>The transcript files of a transcripts folder: what the library, the recent list and the retention look through.</summary>
internal static class TranscriptFiles
{
    /// <summary>
    /// The .md and .txt files under <paramref name="root"/>, in every folder (meeting summaries too: see
    /// <see cref="Meetings"/>). Read as they are enumerated, so an error comes up there: each caller handles it its own
    /// way. With <paramref name="skipInaccessible"/>, folders that cannot be read are skipped, and so are hidden and
    /// system files; without it, every file is listed and an unreadable folder throws.
    /// </summary>
    public static IEnumerable<FileInfo> Enumerate(string root, bool skipInaccessible = false) =>
        (skipInaccessible
            ? new DirectoryInfo(root).EnumerateFiles("*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            : new DirectoryInfo(root).EnumerateFiles("*.*", SearchOption.AllDirectories))
        .Where(f => f.Extension is ".md" or ".txt");

    /// <summary>The transcripts under <paramref name="root"/>, without the meeting summaries next to them (see <see cref="Enumerate"/>).</summary>
    public static IEnumerable<FileInfo> Meetings(string root) => Enumerate(root).Where(f => !MeetingSummary.IsSummary(f.Name));
}

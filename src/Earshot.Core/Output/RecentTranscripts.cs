namespace Earshot.Core.Output;

/// <summary>The transcripts in the transcripts folder, newest first (meeting summaries and other files left out).</summary>
public static class RecentTranscripts
{
    public static IReadOnlyList<FileInfo> List(string transcriptsDir, int count)
    {
        if (!Directory.Exists(transcriptsDir))
        {
            return [];
        }

        try
        {
            return new DirectoryInfo(transcriptsDir).EnumerateFiles("*.*", SearchOption.AllDirectories)
                .Where(f => f.Extension is ".md" or ".txt" && !MeetingSummary.IsSummary(f.Name))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(count)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static string? Latest(string transcriptsDir) => List(transcriptsDir, 1).FirstOrDefault()?.FullName;
}

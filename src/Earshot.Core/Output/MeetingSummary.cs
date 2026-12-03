namespace Earshot.Core.Output;

/// <summary>
/// The human-readable summary an AI agent writes next to a transcript after analyzing it (the
/// "analyze-meeting" skill): "1400-teams.md" gets "1400-teams.summary.md". Earshot never writes it,
/// but treats it as part of the meeting: it is not a transcript, and retention deletes it with one.
/// </summary>
public static class MeetingSummary
{
    public const string Suffix = ".summary.md";

    public static string PathOf(string transcriptPath) =>
        Path.Combine(Path.GetDirectoryName(transcriptPath) ?? "", Path.GetFileNameWithoutExtension(transcriptPath) + Suffix);

    public static bool IsSummary(string path) => path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);
}

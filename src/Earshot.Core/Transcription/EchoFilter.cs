namespace Earshot.Core.Transcription;

/// <summary>
/// Without headphones the microphone also picks up the other participants from the speakers, so
/// the same sentence shows up in both tracks. A "me" segment that overlaps in time with an
/// "others" segment and says (almost) the same words is treated as echo and dropped.
/// </summary>
public static class EchoFilter
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1.5);
    private const double SimilarityThreshold = 0.6;

    public static IReadOnlyList<TranscriptSegment> Remove(IReadOnlyList<TranscriptSegment> segments, string meLabel, string othersLabel)
    {
        var others = segments.Where(s => s.Speaker == othersLabel).Select(s => (Segment: s, Words: Words(s.Text))).ToList();
        if (others.Count == 0)
        {
            return segments;
        }

        return segments.Where(segment =>
        {
            if (segment.Speaker != meLabel)
            {
                return true;
            }

            var words = Words(segment.Text);
            return !others.Any(other =>
                segment.Start <= other.Segment.End + Tolerance &&
                other.Segment.Start <= segment.End + Tolerance &&
                Similarity(words, other.Words) >= SimilarityThreshold);
        }).ToList();
    }

    /// <summary>Share of the "me" words that also appear in the "others" segment (0..1).</summary>
    internal static double Similarity(IReadOnlyCollection<string> me, IReadOnlyCollection<string> others)
    {
        if (me.Count == 0)
        {
            return 0;
        }

        var set = others.ToHashSet(StringComparer.Ordinal);
        return (double)me.Count(set.Contains) / me.Count;
    }

    private static List<string> Words(string text) =>
        HallucinationFilter.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
}

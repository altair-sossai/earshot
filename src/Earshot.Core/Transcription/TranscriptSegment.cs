namespace Earshot.Core.Transcription;

/// <param name="Language">Language Whisper wrote this segment in (ISO code), when known.</param>
public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Speaker, string Text, string? Language = null);

public static class TranscriptLanguage
{
    /// <summary>
    /// The language of a transcript: the configured one, or with "auto" the language most of the text was
    /// written in (by characters), so the front matter says "pt" rather than "auto".
    /// </summary>
    public static string Resolve(string configured, IEnumerable<TranscriptSegment> segments)
    {
        if (!string.Equals(configured, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return configured;
        }

        return segments
            .Where(s => !string.IsNullOrWhiteSpace(s.Language))
            .GroupBy(s => s.Language!.Trim().ToLowerInvariant())
            .OrderByDescending(g => g.Sum(s => s.Text.Length))
            .Select(g => g.Key)
            .FirstOrDefault() ?? configured;
    }
}

public static class TranscriptMerger
{
    /// <summary>
    /// Interleaves the segments of every track by start time and joins consecutive segments of the
    /// same speaker that are less than <paramref name="joinGap"/> apart into a single paragraph.
    /// </summary>
    public static IReadOnlyList<TranscriptSegment> Merge(IEnumerable<TranscriptSegment> segments, TimeSpan joinGap)
    {
        var result = new List<TranscriptSegment>();
        foreach (var segment in segments.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Start).ThenBy(s => s.Speaker, StringComparer.Ordinal))
        {
            var text = segment.Text.Trim();
            if (result.Count > 0 && result[^1] is var last && last.Speaker == segment.Speaker && segment.Start - last.End <= joinGap)
            {
                result[^1] = last with { End = segment.End > last.End ? segment.End : last.End, Text = $"{last.Text} {text}" };
                continue;
            }

            result.Add(segment with { Text = text });
        }

        return result;
    }
}

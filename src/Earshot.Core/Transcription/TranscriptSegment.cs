namespace Earshot.Core.Transcription;

public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Speaker, string Text);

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

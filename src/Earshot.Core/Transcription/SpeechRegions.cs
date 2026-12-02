namespace Earshot.Core.Transcription;

public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;
}

/// <summary>Pure helpers that turn voice-activity ranges into chunks worth sending to Whisper.</summary>
public static class SpeechRegions
{
    /// <summary>
    /// Sorts, merges overlapping or close ranges (gap below <paramref name="maxGap"/>) and splits
    /// the result so that no chunk is longer than <paramref name="maxLength"/>.
    /// </summary>
    public static IReadOnlyList<TimeRange> Group(IEnumerable<TimeRange> ranges, TimeSpan maxGap, TimeSpan maxLength)
    {
        var result = new List<TimeRange>();
        TimeRange? current = null;

        foreach (var range in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
        {
            if (current is { } c && range.Start - c.End <= maxGap && range.End - c.Start <= maxLength)
            {
                current = new TimeRange(c.Start, range.End > c.End ? range.End : c.End);
                continue;
            }

            if (current is { } done)
            {
                result.Add(done);
            }

            current = range;
        }

        if (current is { } last)
        {
            result.Add(last);
        }

        // A single VAD range can itself be longer than maxLength: split it.
        return result.SelectMany(range => Split(range, maxLength)).ToList();
    }

    /// <summary>Adds <paramref name="padding"/> around each range, clamped to [0, duration].</summary>
    public static IReadOnlyList<TimeRange> Pad(IEnumerable<TimeRange> ranges, TimeSpan padding, TimeSpan duration) =>
        ranges.Select(r => new TimeRange(
                r.Start - padding < TimeSpan.Zero ? TimeSpan.Zero : r.Start - padding,
                r.End + padding > duration ? duration : r.End + padding))
            .Where(r => r.End > r.Start)
            .ToList();

    private static IEnumerable<TimeRange> Split(TimeRange range, TimeSpan maxLength)
    {
        var start = range.Start;
        while (range.End - start > maxLength)
        {
            yield return new TimeRange(start, start + maxLength);
            start += maxLength;
        }

        yield return new TimeRange(start, range.End);
    }
}

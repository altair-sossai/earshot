using System.Globalization;
using Earshot.Core.Transcription;

namespace Earshot.Core.Diarization;

/// <summary>Labels transcript segments with the diarized speaker that overlaps them the most.</summary>
public static class SpeakerAssigner
{
    private static readonly TimeSpan NearbyTolerance = TimeSpan.FromSeconds(1);

    /// <param name="segments">Segments of one track.</param>
    /// <param name="turns">Diarization result for the same track.</param>
    /// <param name="labelTemplate">Label template; "{n}" is the speaker number (1 = first to speak).</param>
    /// <param name="names">Speakers recognized by voice: they get their name, and the others are numbered without them.</param>
    public static IReadOnlyList<TranscriptSegment> Assign(
        IReadOnlyList<TranscriptSegment> segments,
        IReadOnlyList<SpeakerTurn> turns,
        string labelTemplate,
        IReadOnlyDictionary<int, string>? names = null)
    {
        if (turns.Count == 0)
        {
            return segments;
        }

        var labels = Labels(segments, turns, labelTemplate, names);
        return segments.Select(segment => BestSpeaker(segment, turns) is { } speaker ? segment with { Speaker = labels[speaker] } : segment).ToList();
    }

    /// <summary>The label each diarized speaker heard in <paramref name="segments"/> gets (see <see cref="Assign"/>).</summary>
    public static IReadOnlyDictionary<int, string> Labels(
        IReadOnlyList<TranscriptSegment> segments,
        IReadOnlyList<SpeakerTurn> turns,
        string labelTemplate,
        IReadOnlyDictionary<int, string>? names = null)
    {
        var speakerOf = segments.Select(segment => BestSpeaker(segment, turns)).ToList();

        // Number speakers in order of first appearance in the transcript.
        var numbers = new Dictionary<int, int>();
        foreach (var speaker in speakerOf.OfType<int>())
        {
            if (names?.ContainsKey(speaker) != true && !numbers.ContainsKey(speaker))
            {
                numbers[speaker] = numbers.Count + 1;
            }
        }

        return speakerOf.OfType<int>().Distinct().ToDictionary(
            speaker => speaker,
            speaker => names is not null && names.TryGetValue(speaker, out var name) ? name : Label(labelTemplate, numbers[speaker]));
    }

    public static string Label(string template, int number) =>
        (string.IsNullOrWhiteSpace(template) ? "Speaker {n}" : template)
        .Replace("{n}", number.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

    private static int? BestSpeaker(TranscriptSegment segment, IReadOnlyList<SpeakerTurn> turns)
    {
        var overlapBySpeaker = new Dictionary<int, double>();
        foreach (var turn in turns)
        {
            var overlap = Overlap(segment.Start, segment.End, turn.Start, turn.End);
            if (overlap > 0)
            {
                overlapBySpeaker[turn.Speaker] = overlapBySpeaker.GetValueOrDefault(turn.Speaker) + overlap;
            }
        }

        if (overlapBySpeaker.Count > 0)
        {
            return overlapBySpeaker.MaxBy(pair => pair.Value).Key;
        }

        // No overlap (segment boundaries are approximate): use the closest turn if it is near.
        var closest = turns.MinBy(turn => Distance(segment, turn));
        return Distance(segment, closest) <= NearbyTolerance ? closest.Speaker : null;
    }

    private static double Overlap(TimeSpan aStart, TimeSpan aEnd, TimeSpan bStart, TimeSpan bEnd)
    {
        var start = aStart > bStart ? aStart : bStart;
        var end = aEnd < bEnd ? aEnd : bEnd;
        return Math.Max(0, (end - start).TotalSeconds);
    }

    private static TimeSpan Distance(TranscriptSegment segment, SpeakerTurn turn)
    {
        if (turn.End < segment.Start)
        {
            return segment.Start - turn.End;
        }

        return turn.Start > segment.End ? turn.Start - segment.End : TimeSpan.Zero;
    }
}

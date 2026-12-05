namespace Earshot.Core.Diarization;

/// <summary>A speaker found in one window of a track, with their voice print (null when they spoke too little for one).</summary>
public readonly record struct LocalSpeaker(int Window, float[]? Print);

/// <summary>
/// Joins the speakers of a track's windows, each diarized on its own, into the meeting's speakers: the most
/// alike pair of groups first (average cosine similarity of their voice prints), never two speakers of the same
/// window (diarization already told them apart there).
/// </summary>
public static class SpeakerLinker
{
    /// <param name="speakers">Every window's speakers, in window order.</param>
    /// <param name="minSimilarity">Groups less alike than this stay apart (ignored when <paramref name="count"/> is set).</param>
    /// <param name="count">The number of speakers when it is known; 0 = decide by <paramref name="minSimilarity"/>.</param>
    /// <returns>The meeting speaker of each local speaker, numbered from 0 in the order they first appear.</returns>
    public static int[] Link(IReadOnlyList<LocalSpeaker> speakers, float minSimilarity, int count = 0)
    {
        var prints = speakers.Select(s => s.Print is null ? null : Normalize(s.Print)).ToList();
        var groups = Enumerable.Range(0, speakers.Count).Select(i => new List<int> { i }).ToList();
        while (count <= 0 || groups.Count > count)
        {
            var best = double.NegativeInfinity;
            (int A, int B)? pair = null;
            for (var a = 0; a < groups.Count; a++)
            {
                for (var b = a + 1; b < groups.Count; b++)
                {
                    if (!CanJoin(groups[a], groups[b], speakers, prints))
                    {
                        continue;
                    }

                    var similarity = groups[a].SelectMany(i => groups[b].Select(j => (double)Dot(prints[i]!, prints[j]!))).Average();
                    if (similarity > best)
                    {
                        best = similarity;
                        pair = (a, b);
                    }
                }
            }

            if (pair is not { } join || (count <= 0 && best < minSimilarity))
            {
                break;
            }

            groups[join.A].AddRange(groups[join.B]);
            groups.RemoveAt(join.B);
        }

        var result = new int[speakers.Count];
        var number = 0;
        foreach (var group in groups.OrderBy(g => g.Min()))
        {
            foreach (var i in group)
            {
                result[i] = number;
            }

            number++;
        }

        return result;
    }

    private static bool CanJoin(List<int> a, List<int> b, IReadOnlyList<LocalSpeaker> speakers, List<float[]?> prints) =>
        a.All(i => prints[i] is not null) &&
        b.All(i => prints[i] is not null) &&
        !a.Any(i => b.Any(j => speakers[i].Window == speakers[j].Window));

    private static float[] Normalize(float[] v)
    {
        var norm = (float)Math.Sqrt(v.Sum(x => (double)x * x));
        return norm == 0 ? v : v.Select(x => x / norm).ToArray();
    }

    private static float Dot(float[] a, float[] b)
    {
        var sum = 0f;
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }
}

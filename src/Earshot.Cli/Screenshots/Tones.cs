namespace Earshot.Cli.Screenshots;

/// <summary>Short, quiet feedback sounds generated in memory (no sound files to ship).</summary>
internal static class Tones
{
    private const int SampleRate = 44100;

    /// <summary>Two soft, rising blips: "saved".</summary>
    public static byte[] Success() => Wav([(1568, 0.04), (0, 0.025), (2093, 0.06)], volume: 0.12);

    /// <summary>Two lower, falling notes: "not saved".</summary>
    public static byte[] Failure() => Wav([(392, 0.09), (0, 0.035), (262, 0.16)], volume: 0.2);

    /// <summary>16-bit mono PCM WAV with each note faded in and out (no clicks). A frequency of 0 is silence.</summary>
    internal static byte[] Wav(IReadOnlyList<(double Hz, double Seconds)> notes, double volume)
    {
        var samples = new List<short>();
        foreach (var (hz, seconds) in notes)
        {
            var count = (int)(seconds * SampleRate);
            var fade = Math.Min(count / 2, SampleRate / 200); // 5 ms
            for (var i = 0; i < count; i++)
            {
                if (hz <= 0)
                {
                    samples.Add(0);
                    continue;
                }

                var envelope = Math.Min(1, Math.Min(i, count - 1 - i) / (double)Math.Max(fade, 1));
                var decay = Math.Exp(-3.0 * i / count);
                samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / SampleRate) * envelope * decay * volume * short.MaxValue));
            }
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var dataBytes = samples.Count * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }
}

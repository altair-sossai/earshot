using NAudio.Wave;

namespace Earshot.Tests.Support;

/// <summary>Synthetic audio only: tests never use real recordings.</summary>
public static class AudioFactory
{
    public static float[] Sine(int sampleRate, TimeSpan duration, float amplitude = 0.5f, double frequency = 440)
    {
        var samples = new float[(int)(sampleRate * duration.TotalSeconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / sampleRate));
        }

        return samples;
    }

    public static byte[] ToFloatStereoBytes(float[] mono)
    {
        var bytes = new byte[mono.Length * 8];
        for (var i = 0; i < mono.Length; i++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 8), mono[i]);
            BitConverter.TryWriteBytes(bytes.AsSpan((i * 8) + 4), mono[i]);
        }

        return bytes;
    }

    /// <summary>Writes a 16 kHz mono 16-bit WAV: silence, then a tone, then silence.</summary>
    public static void WriteSpeechLikeWav(string path, TimeSpan leadingSilence, TimeSpan tone, TimeSpan trailingSilence)
    {
        using var writer = new WaveFileWriter(path, new WaveFormat(16000, 16, 1));
        WriteSamples(writer, new float[(int)(16000 * leadingSilence.TotalSeconds)]);
        WriteSamples(writer, Sine(16000, tone));
        WriteSamples(writer, new float[(int)(16000 * trailingSilence.TotalSeconds)]);
    }

    public static void WriteSilentWav(string path, TimeSpan duration)
    {
        using var writer = new WaveFileWriter(path, new WaveFormat(16000, 16, 1));
        WriteSamples(writer, new float[(int)(16000 * duration.TotalSeconds)]);
    }

    private static void WriteSamples(WaveFileWriter writer, float[] samples)
    {
        var shorts = samples.Select(s => (short)(s * 32767)).ToArray();
        writer.WriteSamples(shorts, 0, shorts.Length);
    }
}

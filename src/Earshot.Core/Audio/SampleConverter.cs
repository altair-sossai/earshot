using System.Buffers.Binary;
using NAudio.Wave;

namespace Earshot.Core.Audio;

/// <summary>Converts raw interleaved capture buffers into mono float samples.</summary>
public static class SampleConverter
{
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    public static bool IsFloat(WaveFormat format) =>
        format.Encoding == WaveFormatEncoding.IeeeFloat ||
        (format is WaveFormatExtensible extensible && extensible.SubFormat == IeeeFloatSubFormat);

    /// <summary>Downmixes <paramref name="data"/> to mono. Returns the number of samples written to <paramref name="output"/>.</summary>
    public static int ToMono(ReadOnlySpan<byte> data, WaveFormat format, Span<float> output)
    {
        var channels = Math.Max(1, format.Channels);
        var bytesPerSample = format.BitsPerSample / 8;
        var frameSize = bytesPerSample * channels;
        if (bytesPerSample == 0 || frameSize == 0)
        {
            return 0;
        }

        var frames = Math.Min(data.Length / frameSize, output.Length);
        var isFloat = IsFloat(format);

        for (var frame = 0; frame < frames; frame++)
        {
            var sum = 0f;
            var offset = frame * frameSize;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += ReadSample(data.Slice(offset + (channel * bytesPerSample), bytesPerSample), bytesPerSample, isFloat);
            }

            output[frame] = sum / channels;
        }

        return frames;
    }

    public static int FrameCount(int byteCount, WaveFormat format)
    {
        var frameSize = format.BitsPerSample / 8 * Math.Max(1, format.Channels);
        return frameSize == 0 ? 0 : byteCount / frameSize;
    }

    private static float ReadSample(ReadOnlySpan<byte> bytes, int bytesPerSample, bool isFloat) => bytesPerSample switch
    {
        4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
        8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
        2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
        3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
        4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
        1 => (bytes[0] - 128) / 128f,
        _ => 0f,
    };
}

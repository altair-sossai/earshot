using System.Buffers.Binary;
using System.Text;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Earshot.Core.Audio;

public static class WavFile
{
    /// <summary>
    /// Fixes RIFF/data sizes from the real file length. Needed when the process died while
    /// recording and the header was not finalized. Returns true when the header was changed.
    /// </summary>
    public static bool RepairHeader(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (stream.Length < 44)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8))
        {
            return false;
        }

        Span<byte> chunk = stackalloc byte[8];
        while (stream.Position + 8 <= stream.Length)
        {
            var chunkStart = stream.Position;
            stream.ReadExactly(chunk);
            var id = Encoding.ASCII.GetString(chunk[..4]);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);

            if (id == "data")
            {
                var dataStart = chunkStart + 8;
                var actualData = stream.Length - dataStart;
                actualData -= actualData % 2; // whole 16-bit samples
                var actualRiff = stream.Length - 8;
                var changed = size != actualData;

                Span<byte> value = stackalloc byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualData, uint.MaxValue));
                stream.Position = chunkStart + 4;
                stream.Write(value);

                stream.Position = 4;
                BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualRiff, uint.MaxValue));
                stream.Write(value);
                return changed;
            }

            stream.Position = chunkStart + 8 + size + (size % 2);
        }

        return false;
    }

    /// <summary>Converts any audio file Windows can decode (wav, mp3, m4a, ...) into 16 kHz mono 16-bit WAV.</summary>
    /// <summary>
    /// Cuts a PCM WAV file down to its first <paramref name="duration"/> (no-op when it is already shorter).
    /// Returns true when the file was shortened.
    /// </summary>
    public static bool Truncate(string path, TimeSpan duration)
    {
        long newLength;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (stream.Length < 44)
            {
                return false;
            }

            Span<byte> header = stackalloc byte[12];
            stream.ReadExactly(header);
            if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8))
            {
                return false;
            }

            uint byteRate = 0;
            int blockAlign = 0;
            Span<byte> chunk = stackalloc byte[8];
            Span<byte> format = stackalloc byte[16];
            while (true)
            {
                if (stream.Position + 8 > stream.Length)
                {
                    return false;
                }

                var chunkStart = stream.Position;
                stream.ReadExactly(chunk);
                var id = Encoding.ASCII.GetString(chunk[..4]);
                var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
                if (id == "fmt " && size >= 16)
                {
                    stream.ReadExactly(format);
                    byteRate = BinaryPrimitives.ReadUInt32LittleEndian(format[8..12]);
                    blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(format[12..14]);
                }
                else if (id == "data")
                {
                    if (byteRate == 0 || blockAlign == 0)
                    {
                        return false;
                    }

                    var dataStart = chunkStart + 8;
                    var keep = (long)(duration.TotalSeconds * byteRate);
                    keep -= keep % blockAlign;
                    if (dataStart + keep >= stream.Length)
                    {
                        return false;
                    }

                    newLength = dataStart + Math.Max(0, keep);
                    break;
                }

                stream.Position = chunkStart + 8 + size + (size % 2);
            }

            stream.SetLength(newLength);
        }

        RepairHeader(path);
        return true;
    }

    public static void ConvertToWhisperFormat(string input, string output)
    {
        // WAV is decoded directly; other formats (mp3, m4a, ...) need Windows Media Foundation.
        using WaveStream reader = Path.GetExtension(input).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            ? new WaveFileReader(input)
            : new MediaFoundationReader(input);
        ISampleProvider samples = new MonoMixProvider(reader.ToSampleProvider());
        if (samples.WaveFormat.SampleRate != TrackWriter.SampleRate)
        {
            samples = new WdlResamplingSampleProvider(samples, TrackWriter.SampleRate);
        }

        WaveFileWriter.CreateWaveFile16(output, samples);
    }

    /// <summary>
    /// Copies the part of a PCM WAV between <paramref name="from"/> and <paramref name="to"/> (the end when null)
    /// and returns where the clip really starts (aligned to a sample).
    /// </summary>
    public static TimeSpan WriteClip(string input, string output, TimeSpan from, TimeSpan? to)
    {
        using var reader = new WaveFileReader(input);
        var format = reader.WaveFormat;
        long Offset(TimeSpan time) =>
            Math.Clamp((long)(Math.Max(0, time.TotalSeconds) * format.AverageBytesPerSecond) / format.BlockAlign * format.BlockAlign, 0, reader.Length);

        var start = Offset(from);
        var end = Math.Max(start, to is { } t ? Offset(t) : reader.Length);
        reader.Position = start;
        using (var writer = new WaveFileWriter(output, format))
        {
            var buffer = new byte[64 * 1024];
            for (var remaining = end - start; remaining > 0;)
            {
                var read = reader.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read == 0)
                {
                    break;
                }

                writer.Write(buffer, 0, read);
                remaining -= read;
            }
        }

        return TimeSpan.FromSeconds((double)start / format.AverageBytesPerSecond);
    }

    /// <summary>Returns true when the file already is 16 kHz mono 16-bit PCM.</summary>
    public static bool IsWhisperFormat(string path)
    {
        try
        {
            using var reader = new WaveFileReader(path);
            var format = reader.WaveFormat;
            return format.Encoding == WaveFormatEncoding.Pcm && format.SampleRate == TrackWriter.SampleRate &&
                   format.Channels == 1 && format.BitsPerSample == 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed class MonoMixProvider(ISampleProvider source) : ISampleProvider
    {
        private float[] _buffer = [];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);

        public int Read(Span<float> buffer)
        {
            var channels = source.WaveFormat.Channels;
            if (channels == 1)
            {
                return source.Read(buffer);
            }

            var needed = buffer.Length * channels;
            if (_buffer.Length < needed)
            {
                _buffer = new float[needed];
            }

            var read = source.Read(_buffer.AsSpan(0, needed));
            var frames = read / channels;
            for (var frame = 0; frame < frames; frame++)
            {
                var sum = 0f;
                for (var channel = 0; channel < channels; channel++)
                {
                    sum += _buffer[(frame * channels) + channel];
                }

                buffer[frame] = sum / channels;
            }

            return frames;
        }
    }
}

/// <summary>Random access to a 16 kHz mono 16-bit WAV as float samples.</summary>
public sealed class PcmTrackReader : IDisposable
{
    private readonly FileStream _stream;
    private readonly WaveFileReader _reader;

    /// <summary>
    /// Opens a track, also while it is still being recorded: then only what the last header update
    /// (every few seconds) covers is read.
    /// </summary>
    public PcmTrackReader(string path)
    {
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            _reader = new WaveFileReader(_stream);
        }
        catch
        {
            _stream.Dispose();
            throw;
        }

        var format = _reader.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels != 1)
        {
            _reader.Dispose();
            _stream.Dispose();
            throw new InvalidDataException($"'{Path.GetFileName(path)}' must be 16-bit mono PCM.");
        }

        SampleRate = format.SampleRate;
        SampleCount = _reader.Length / 2;
    }

    public int SampleRate { get; }

    public long SampleCount { get; }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)SampleCount / SampleRate);

    public float[] Read(long startSample, int count)
    {
        startSample = Math.Clamp(startSample, 0, SampleCount);
        count = (int)Math.Clamp(count, 0, SampleCount - startSample);
        var bytes = new byte[count * 2];
        _reader.Position = startSample * 2;
        var read = 0;
        while (read < bytes.Length)
        {
            var n = _reader.Read(bytes, read, bytes.Length - read);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        var samples = new float[read / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2)) / 32768f;
        }

        return samples;
    }

    public void Dispose()
    {
        _reader.Dispose();
        _stream.Dispose();
    }
}

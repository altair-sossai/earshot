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
        if (!TryReadRiffHeader(stream))
        {
            return false;
        }

        foreach (var chunk in ReadChunks(stream))
        {
            if (chunk.Id == "data")
            {
                var actualData = stream.Length - chunk.Body;
                actualData -= actualData % 2; // whole 16-bit samples
                var actualRiff = stream.Length - 8;
                var changed = chunk.Size != actualData;

                Span<byte> value = stackalloc byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualData, uint.MaxValue));
                stream.Position = chunk.Start + 4;
                stream.Write(value);

                stream.Position = 4;
                BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualRiff, uint.MaxValue));
                stream.Write(value);
                return changed;
            }
        }

        return false;
    }

    /// <summary>
    /// Cuts a PCM WAV file down to its first <paramref name="duration"/> (no-op when it is already shorter).
    /// Returns true when the file was shortened.
    /// </summary>
    public static bool Truncate(string path, TimeSpan duration)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (!TryReadRiffHeader(stream) || NewLength(stream, duration) is not { } newLength)
            {
                return false;
            }

            stream.SetLength(newLength);
        }

        RepairHeader(path);
        return true;
    }

    /// <summary>The length of the file cut to <paramref name="duration"/>, or null when it is shorter or has no format before its data.</summary>
    private static long? NewLength(FileStream stream, TimeSpan duration)
    {
        uint byteRate = 0;
        int blockAlign = 0;
        Span<byte> format = stackalloc byte[16];
        foreach (var chunk in ReadChunks(stream))
        {
            if (chunk.Id == "fmt " && chunk.Size >= 16)
            {
                stream.ReadExactly(format);
                byteRate = BinaryPrimitives.ReadUInt32LittleEndian(format[8..12]);
                blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(format[12..14]);
            }
            else if (chunk.Id == "data")
            {
                if (byteRate == 0 || blockAlign == 0)
                {
                    return null;
                }

                var keep = (long)(duration.TotalSeconds * byteRate);
                keep -= keep % blockAlign;
                return chunk.Body + keep >= stream.Length ? null : chunk.Body + Math.Max(0, keep);
            }
        }

        return null;
    }

    /// <summary>
    /// True when <paramref name="stream"/> holds a RIFF/WAVE file at least as long as a plain header (44 bytes); it is
    /// then at its first chunk.
    /// </summary>
    private static bool TryReadRiffHeader(FileStream stream)
    {
        if (stream.Length < 44)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        return header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8);
    }

    /// <summary>
    /// The chunks from the stream's position on, each with the stream at its body: the caller may read it, and the
    /// stream moves to the next chunk (past the pad byte of an odd size) when the next one is asked for.
    /// </summary>
    private static IEnumerable<RiffChunk> ReadChunks(FileStream stream)
    {
        var header = new byte[8];
        while (stream.Position + 8 <= stream.Length)
        {
            var start = stream.Position;
            stream.ReadExactly(header);
            var chunk = new RiffChunk(Encoding.ASCII.GetString(header, 0, 4), start, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
            yield return chunk;
            stream.Position = chunk.Start + 8 + chunk.Size + (chunk.Size % 2);
        }
    }

    /// <summary>A chunk of a RIFF file: its id, where its header starts and the size its header gives.</summary>
    private readonly record struct RiffChunk(string Id, long Start, uint Size)
    {
        /// <summary>Where its body starts, after the 8-byte header.</summary>
        public long Body => Start + 8;
    }

    /// <summary>Converts any audio file Windows can decode (wav, mp3, m4a, ...) into 16 kHz mono 16-bit WAV.</summary>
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
    /// <summary>
    /// The end of a track still being recorded is left alone for this long, by the transcription and the speaker
    /// diarization that run while recording: it is still being written, and speech that goes on may lengthen what
    /// ends there. Longer than the gap, padding and chunk length that decide where a transcription chunk ends.
    /// </summary>
    internal static readonly TimeSpan LiveMargin = TimeSpan.FromSeconds(30);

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

    /// <summary>Opens a track Earshot recorded or converted for Whisper: 16 kHz (<see cref="TrackWriter.SampleRate"/>), or it throws.</summary>
    public static PcmTrackReader OpenWhisperTrack(string path)
    {
        var reader = new PcmTrackReader(path);
        if (reader.SampleRate != TrackWriter.SampleRate)
        {
            reader.Dispose();
            throw new InvalidDataException($"Expected {TrackWriter.SampleRate} Hz audio.");
        }

        return reader;
    }

    /// <summary>
    /// The samples from <paramref name="start"/>, <paramref name="length"/> long (both rounded down to a sample), as
    /// many as the track holds.
    /// </summary>
    public float[] Read(TimeSpan start, TimeSpan length)
    {
        var count = (long)(length.TotalSeconds * SampleRate);
        return Read((long)(start.TotalSeconds * SampleRate), (int)Math.Min(count, int.MaxValue));
    }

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

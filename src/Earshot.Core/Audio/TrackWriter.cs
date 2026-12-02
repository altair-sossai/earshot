using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Earshot.Core.Audio;

/// <summary>
/// Writes one audio track as 16 kHz mono 16-bit PCM (the format Whisper expects).
/// Keeps the track aligned to a shared wall clock: WASAPI loopback delivers nothing while the
/// computer is silent, so gaps are filled with silence to keep "me" and "others" in sync.
/// </summary>
public sealed class TrackWriter : IDisposable
{
    public const int SampleRate = 16000;

    private static readonly WaveFormat OutputFormat = new(SampleRate, 16, 1);
    private static readonly TimeSpan GapTolerance = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Func<TimeSpan> _clock;
    private readonly WaveFileWriter _writer;
    private WaveFormat _inputFormat;
    private SampleQueue _queue;
    private ISampleProvider _resampled;
    private float[] _mono = [];
    private readonly float[] _resampleBuffer = new float[SampleRate];
    private readonly byte[] _pcmBuffer = new byte[SampleRate * 2];
    private TimeSpan _lastFlush;
    private bool _disposed;

    public TrackWriter(string path, WaveFormat inputFormat, Func<TimeSpan> clock)
    {
        _clock = clock;
        (_inputFormat, _queue, _resampled) = CreatePipeline(inputFormat);
        Path = path;
        _writer = new WaveFileWriter(path, OutputFormat);
    }

    /// <summary>Switches the input format (e.g. capture restarted on another device).</summary>
    public void ChangeInputFormat(WaveFormat inputFormat)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            Drain();
            (_inputFormat, _queue, _resampled) = CreatePipeline(inputFormat);
        }
    }

    private static (WaveFormat, SampleQueue, ISampleProvider) CreatePipeline(WaveFormat inputFormat)
    {
        var queue = new SampleQueue(WaveFormat.CreateIeeeFloatWaveFormat(inputFormat.SampleRate, 1));
        ISampleProvider resampled = inputFormat.SampleRate == SampleRate ? queue : new WdlResamplingSampleProvider(queue, SampleRate);
        return (inputFormat, queue, resampled);
    }

    public string Path { get; }

    public long SamplesWritten { get; private set; }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)SamplesWritten / SampleRate);

    /// <summary>Peak level (0..1) of the most recent buffer, for UI meters.</summary>
    public float Level { get; private set; }

    public void Write(ReadOnlySpan<byte> data)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var frames = SampleConverter.FrameCount(data.Length, _inputFormat);
            if (frames == 0)
            {
                return;
            }

            if (_mono.Length < frames)
            {
                _mono = new float[frames];
            }

            var count = SampleConverter.ToMono(data, _inputFormat, _mono);
            var peak = 0f;
            for (var i = 0; i < count; i++)
            {
                peak = Math.Max(peak, Math.Abs(_mono[i]));
            }

            Level = peak;

            // Fill a gap (e.g. loopback was silent) before appending the new audio.
            var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
            var expected = (long)(_clock().TotalSeconds * SampleRate);
            var gap = expected - (SamplesWritten + incoming);
            if (gap > GapTolerance.TotalSeconds * SampleRate)
            {
                WriteSilence(gap);
            }

            _queue.Enqueue(_mono.AsSpan(0, count));
            Drain();
            FlushPeriodically();
        }
    }

    /// <summary>Pads the track with silence up to the current clock time.</summary>
    public void PadToClock()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            Drain();
            var expected = (long)(_clock().TotalSeconds * SampleRate);
            WriteSilence(expected - SamplesWritten);
            FlushPeriodically();
        }
    }

    private void Drain()
    {
        int read;
        while ((read = _resampled.Read(_resampleBuffer)) > 0)
        {
            WritePcm(_resampleBuffer.AsSpan(0, read));
        }
    }

    private void WriteSilence(long samples)
    {
        if (samples <= 0)
        {
            return;
        }

        Array.Clear(_pcmBuffer);
        while (samples > 0)
        {
            var chunk = (int)Math.Min(samples, _pcmBuffer.Length / 2);
            _writer.Write(_pcmBuffer, 0, chunk * 2);
            SamplesWritten += chunk;
            samples -= chunk;
        }
    }

    private void WritePcm(ReadOnlySpan<float> samples)
    {
        var bytes = 0;
        foreach (var sample in samples)
        {
            var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
            _pcmBuffer[bytes++] = (byte)value;
            _pcmBuffer[bytes++] = (byte)(value >> 8);
        }

        _writer.Write(_pcmBuffer, 0, bytes);
        SamplesWritten += samples.Length;
    }

    private void FlushPeriodically()
    {
        var now = _clock();
        if (now - _lastFlush >= FlushInterval)
        {
            // Updates the RIFF header so the file stays valid if the process dies.
            _writer.Flush();
            _lastFlush = now;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            Drain();
            _writer.Dispose();
            _disposed = true;
        }
    }

    /// <summary>Unbounded FIFO of float samples exposed as an <see cref="ISampleProvider"/>.</summary>
    private sealed class SampleQueue(WaveFormat format) : ISampleProvider
    {
        private float[] _buffer = new float[SampleRate * 4];
        private int _start;
        private int _count;

        public WaveFormat WaveFormat { get; } = format;

        public void Enqueue(ReadOnlySpan<float> samples)
        {
            if (_start + _count + samples.Length > _buffer.Length)
            {
                // Compact, growing if needed.
                var size = Math.Max(_buffer.Length, (_count + samples.Length) * 2);
                var next = size == _buffer.Length ? _buffer : new float[size];
                Array.Copy(_buffer, _start, next, 0, _count);
                _buffer = next;
                _start = 0;
            }

            samples.CopyTo(_buffer.AsSpan(_start + _count));
            _count += samples.Length;
        }

        public int Read(Span<float> buffer)
        {
            var read = Math.Min(buffer.Length, _count);
            _buffer.AsSpan(_start, read).CopyTo(buffer);
            _start += read;
            _count -= read;
            if (_count == 0)
            {
                _start = 0;
            }

            return read;
        }
    }
}

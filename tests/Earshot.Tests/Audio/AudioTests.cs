using System.Buffers.Binary;
using Earshot.Core.Audio;
using Earshot.Tests.Support;
using NAudio.Wave;

namespace Earshot.Tests.Audio;

public class SampleConverterTests
{
    [Fact]
    public void Downmixes_float_stereo()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var bytes = new byte[16];
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(0), 0.5f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), -0.5f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 0f);
        var output = new float[2];

        Assert.Equal(2, SampleConverter.ToMono(bytes, format, output));
        Assert.Equal([0f, 0.5f], output);
    }

    [Fact]
    public void Converts_pcm16_and_pcm24()
    {
        var pcm16 = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(pcm16, 16384);
        BinaryPrimitives.WriteInt16LittleEndian(pcm16.AsSpan(2), -16384);
        var output = new float[2];
        SampleConverter.ToMono(pcm16, new WaveFormat(16000, 16, 1), output);
        Assert.Equal(0.5f, output[0], 3);
        Assert.Equal(-0.5f, output[1], 3);

        // 24-bit: 0x400000 = half scale
        byte[] pcm24 = [0x00, 0x00, 0x40];
        var one = new float[1];
        SampleConverter.ToMono(pcm24, new WaveFormat(16000, 24, 1), one);
        Assert.Equal(0.5f, one[0], 3);
    }

    [Fact]
    public void Recognizes_extensible_float()
    {
        var extensible = new WaveFormatExtensible(48000, 32, 2);
        Assert.True(SampleConverter.IsFloat(extensible));
        Assert.False(SampleConverter.IsFloat(new WaveFormat(48000, 16, 2)));
    }
}

public class TrackWriterTests
{
    [Fact]
    public void Resamples_48k_stereo_to_16k_mono()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("track.wav");
        var clock = TimeSpan.Zero;
        using (var writer = new TrackWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), () => clock))
        {
            var second = AudioFactory.ToFloatStereoBytes(AudioFactory.Sine(48000, TimeSpan.FromSeconds(1)));
            for (var i = 0; i < 10; i++)
            {
                clock += TimeSpan.FromMilliseconds(100);
                writer.Write(second.AsSpan(i * (second.Length / 10), second.Length / 10));
            }

            Assert.True(writer.Level > 0.4f);
        }

        using var reader = new WaveFileReader(path);
        Assert.Equal(16000, reader.WaveFormat.SampleRate);
        Assert.Equal(1, reader.WaveFormat.Channels);
        Assert.InRange(reader.TotalTime.TotalSeconds, 0.95, 1.01);
    }

    [Fact]
    public void Fills_gaps_with_silence_to_stay_aligned_with_the_clock()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("loopback.wav");
        var clock = TimeSpan.FromMilliseconds(100);
        using (var writer = new TrackWriter(path, new WaveFormat(16000, 16, 1), () => clock))
        {
            writer.Write(new byte[3200]); // 100 ms
            clock = TimeSpan.FromSeconds(5.1); // nothing delivered for 5 s (loopback while silent)
            writer.Write(new byte[3200]);
            Assert.InRange(writer.Duration.TotalSeconds, 5.0, 5.2);

            clock = TimeSpan.FromSeconds(8);
            writer.PadToClock();
            Assert.InRange(writer.Duration.TotalSeconds, 7.99, 8.01);
        }

        using var reader = new WaveFileReader(path);
        Assert.InRange(reader.TotalTime.TotalSeconds, 7.99, 8.01);
    }

    [Fact]
    public void Accepts_a_new_input_format_mid_track()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("track.wav");
        var clock = TimeSpan.Zero;
        using (var writer = new TrackWriter(path, new WaveFormat(16000, 16, 1), () => clock))
        {
            clock = TimeSpan.FromSeconds(0.5);
            writer.Write(new byte[16000]); // 0.5 s pcm16 mono 16k
            writer.ChangeInputFormat(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));
            clock = TimeSpan.FromSeconds(1);
            writer.Write(AudioFactory.ToFloatStereoBytes(AudioFactory.Sine(48000, TimeSpan.FromSeconds(0.5))));
        }

        using var reader = new WaveFileReader(path);
        Assert.InRange(reader.TotalTime.TotalSeconds, 0.95, 1.01);
    }
}

public class WavFileTests
{
    [Fact]
    public void Truncate_keeps_only_the_start_of_the_track()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("others.wav");
        AudioFactory.WriteSilentWav(path, TimeSpan.FromSeconds(10));

        Assert.True(WavFile.Truncate(path, TimeSpan.FromSeconds(4)));
        using (var reader = new WaveFileReader(path))
        {
            Assert.Equal(4, reader.TotalTime.TotalSeconds, 2);
        }

        Assert.False(WavFile.Truncate(path, TimeSpan.FromSeconds(20)));
        var notWav = temp.Combine("not-a-wav.wav");
        File.WriteAllText(notWav, "this is not audio");
        Assert.False(WavFile.Truncate(notWav, TimeSpan.Zero));
    }

    [Fact]
    public void Repairs_a_header_left_unfinished_by_a_crash()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("crash.wav");
        AudioFactory.WriteSilentWav(path, TimeSpan.FromSeconds(2));

        // Simulate a process killed before the header was finalized: sizes still zero.
        using (var stream = File.Open(path, FileMode.Open))
        {
            stream.Position = 4;
            stream.Write(new byte[4]);
            stream.Position = 40;
            stream.Write(new byte[4]);
        }

        Assert.True(WavFile.RepairHeader(path));
        Assert.False(WavFile.RepairHeader(path));
        using var reader = new PcmTrackReader(path);
        Assert.Equal(32000, reader.SampleCount);
    }

    [Fact]
    public void Reader_returns_requested_slice_and_clamps()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("tone.wav");
        AudioFactory.WriteSpeechLikeWav(path, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        using var reader = new PcmTrackReader(path);
        Assert.Equal(TimeSpan.FromSeconds(3), reader.Duration);
        Assert.All(reader.Read(0, 8000), s => Assert.Equal(0f, s));
        Assert.Contains(reader.Read(16000, 8000), s => Math.Abs(s) > 0.3f);
        Assert.Equal(1000, reader.Read(47000, 5000).Length);
    }

    [Fact]
    public void Detects_whisper_format()
    {
        using var temp = new TempDirectory();
        var good = temp.Combine("good.wav");
        AudioFactory.WriteSilentWav(good, TimeSpan.FromSeconds(1));
        var stereo = temp.Combine("stereo.wav");
        using (var writer = new WaveFileWriter(stereo, new WaveFormat(44100, 16, 2)))
        {
            writer.Write(new byte[4410 * 4]);
        }

        Assert.True(WavFile.IsWhisperFormat(good));
        Assert.False(WavFile.IsWhisperFormat(stereo));
    }

    [Fact]
    public void Converts_any_wav_to_16k_mono()
    {
        using var temp = new TempDirectory();
        var input = temp.Combine("input.wav");
        using (var writer = new WaveFileWriter(input, WaveFormat.CreateIeeeFloatWaveFormat(44100, 2)))
        {
            var bytes = AudioFactory.ToFloatStereoBytes(AudioFactory.Sine(44100, TimeSpan.FromSeconds(2)));
            writer.Write(bytes, 0, bytes.Length);
        }

        var output = temp.Combine("output.wav");
        WavFile.ConvertToWhisperFormat(input, output);

        Assert.True(WavFile.IsWhisperFormat(output));
        using var reader = new PcmTrackReader(output);
        Assert.InRange(reader.Duration.TotalSeconds, 1.98, 2.02);
    }
}

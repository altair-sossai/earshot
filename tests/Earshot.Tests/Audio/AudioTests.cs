using System.Buffers.Binary;
using System.Text;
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
    public void Repair_and_truncate_skip_other_chunks_with_their_padding()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("list.wav");
        File.WriteAllBytes(path, Riff(("LIST", "abcde"u8.ToArray(), null), ("fmt ", Format(), null), ("data", new byte[96000], 0u)));
        var dataSizeAt = 12 + 14 + 24 + 4;

        Assert.True(WavFile.RepairHeader(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(96000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(dataSizeAt)));
        Assert.Equal((uint)bytes.Length - 8, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));

        Assert.True(WavFile.Truncate(path, TimeSpan.FromSeconds(1.00004))); // 32001 bytes, down to a whole sample
        bytes = File.ReadAllBytes(path);
        Assert.Equal(dataSizeAt + 4 + 32000, bytes.Length);
        Assert.Equal(32000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(dataSizeAt)));
        Assert.Equal((uint)bytes.Length - 8, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
    }

    [Fact]
    public void Repair_counts_whole_samples_only()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("odd.wav");
        File.WriteAllBytes(path, Riff(("fmt ", Format(), null), ("data", new byte[32001], 0u)));

        Assert.True(WavFile.RepairHeader(path));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(32000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)));
        Assert.Equal((uint)bytes.Length - 8, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        Assert.False(WavFile.RepairHeader(path));
    }

    [Fact]
    public void Files_they_cannot_read_are_left_as_they_are()
    {
        using var temp = new TempDirectory();
        var dataFirst = temp.Combine("data-first.wav");
        var noData = temp.Combine("no-data.wav");
        var tooShort = temp.Combine("short.wav");
        var notWave = temp.Combine("avi.wav");
        File.WriteAllBytes(dataFirst, Riff(("data", new byte[32000], null), ("fmt ", Format(), null)));
        File.WriteAllBytes(noData, Riff(("fmt ", Format(), null), ("LIST", new byte[40], null)));
        File.WriteAllBytes(tooShort, Riff(("fmt ", Format(), null), ("data", new byte[100], null))[..43]);
        var avi = Riff(("fmt ", Format(), null), ("data", new byte[100], 0u));
        "AVI "u8.CopyTo(avi.AsSpan(8));
        File.WriteAllBytes(notWave, avi);

        foreach (var path in new[] { dataFirst, noData, tooShort, notWave })
        {
            var before = File.ReadAllBytes(path);
            Assert.False(WavFile.Truncate(path, TimeSpan.Zero), path);
            Assert.Equal(before, File.ReadAllBytes(path));
            if (path != dataFirst)
            {
                Assert.False(WavFile.RepairHeader(path), path);
                Assert.Equal(before, File.ReadAllBytes(path));
            }
        }
    }

    /// <summary>16 kHz mono 16-bit PCM.</summary>
    private static byte[] Format()
    {
        var format = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(format, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(4), 16000);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(8), 32000);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(12), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(14), 16);
        return format;
    }

    /// <summary>A RIFF/WAVE file of these chunks (an odd body padded, but data); a size given is written instead of the real one.</summary>
    private static byte[] Riff(params (string Id, byte[] Body, uint? Size)[] chunks)
    {
        using var file = new MemoryStream();
        file.Write("RIFF\0\0\0\0WAVE"u8);
        foreach (var (id, body, size) in chunks)
        {
            file.Write(Encoding.ASCII.GetBytes(id));
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(length, size ?? (uint)body.Length);
            file.Write(length);
            file.Write(body);
            if (body.Length % 2 == 1 && id != "data") // a recording cut short is not padded
            {
                file.WriteByte(0);
            }
        }

        var bytes = file.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length - 8);
        return bytes;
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

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(1.23456789, 0.98765432)]
    [InlineData(0.00003, 0.00006)] // under a sample: rounds down to none
    [InlineData(2.9, 5)] // past the end: what the track holds
    public void Reading_by_time_rounds_down_to_whole_samples_as_before(double from, double seconds)
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("ramp.wav");
        using (var writer = new WaveFileWriter(path, new WaveFormat(16000, 16, 1)))
        {
            var ramp = new byte[48000 * 2];
            for (var i = 0; i < 48000; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(ramp.AsSpan(i * 2), (short)(i % 30000));
            }

            writer.Write(ramp, 0, ramp.Length);
        }

        using var reader = PcmTrackReader.OpenWhisperTrack(path);
        var start = TimeSpan.FromSeconds(from);
        var length = TimeSpan.FromSeconds(seconds);

        // The sums each caller wrote before (the whisper chunks, the diarized windows, the voice prints).
        var before = reader.Read((long)(start.TotalSeconds * reader.SampleRate), (int)(length.TotalSeconds * reader.SampleRate));
        Assert.Equal(before, reader.Read(start, length));
        Assert.Equal(before, reader.Read(start, start + length - start));
    }

    [Fact]
    public void A_track_for_whisper_must_be_16_khz()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("8k.wav");
        using (var writer = new WaveFileWriter(path, new WaveFormat(8000, 16, 1)))
        {
            writer.Write(new byte[8000], 0, 8000);
        }

        var error = Assert.Throws<InvalidDataException>(() => PcmTrackReader.OpenWhisperTrack(path));
        Assert.Equal("Expected 16000 Hz audio.", error.Message);
        File.Delete(path); // the reader let go of it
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

    [Fact]
    public void Writes_a_clip_of_a_recording()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("others.wav");
        AudioFactory.WriteSilentWav(source, TimeSpan.FromSeconds(3));

        var start = WavFile.WriteClip(source, temp.Combine("clip.wav"), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2));
        Assert.Equal(TimeSpan.FromSeconds(0.5), start);
        using (var clip = new PcmTrackReader(temp.Combine("clip.wav")))
        {
            Assert.Equal(TimeSpan.FromSeconds(1.5), clip.Duration);
        }

        // Past the end and open-ended ranges are clamped.
        WavFile.WriteClip(source, temp.Combine("tail.wav"), TimeSpan.FromSeconds(2.5), null);
        using var tail = new PcmTrackReader(temp.Combine("tail.wav"));
        Assert.Equal(TimeSpan.FromSeconds(0.5), tail.Duration);
    }
}

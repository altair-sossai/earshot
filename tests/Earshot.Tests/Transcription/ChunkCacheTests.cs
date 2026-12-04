using Earshot.Core.Audio;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;
using NAudio.Wave;

namespace Earshot.Tests.Transcription;

public class ChunkCacheTests
{
    private static TimeRange Range(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));

    [Fact]
    public void Keeps_windows_and_chunks_for_the_same_settings()
    {
        using var temp = new TempDirectory();
        var wav = temp.Combine("me.wav");
        var key = ChunkCache.KeyFor("model", "pt", null);
        var cache = ChunkCache.Load(wav, key);
        cache.SetWindow(0, [Range(1, 4), Range(10, 12.5)]);
        cache.SetChunk(Range(0.75, 4.25), [new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "", "Bom dia.", "pt")]);
        cache.SetChunk(Range(9.75, 12.75), []);
        cache.Save();

        var loaded = ChunkCache.Load(wav, key);
        Assert.Equal(2, loaded.ChunkCount);
        Assert.Equal([Range(1, 4), Range(10, 12.5)], loaded.Window(0));
        Assert.Null(loaded.Window(1));
        var segment = Assert.Single(loaded.Chunk(Range(0.75, 4.25), "Me")!);
        Assert.Equal(new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "Me", "Bom dia.", "pt"), segment);
        Assert.Empty(loaded.Chunk(Range(9.75, 12.75), "Me")!); // transcribed, no speech
        Assert.Null(loaded.Chunk(Range(0.75, 4.3), "Me")); // only an exact match counts
    }

    [Fact]
    public void Drops_everything_made_with_other_settings_or_unreadable()
    {
        using var temp = new TempDirectory();
        var wav = temp.Combine("me.wav");
        var cache = ChunkCache.Load(wav, ChunkCache.KeyFor("model", "pt"));
        cache.SetWindow(0, [Range(1, 4)]);
        cache.SetChunk(Range(1, 4), []);
        cache.Save();

        Assert.Equal(0, ChunkCache.Load(wav, ChunkCache.KeyFor("model", "en")).ChunkCount);
        Assert.Null(ChunkCache.Load(wav, ChunkCache.KeyFor("model", "en")).Window(0));

        File.WriteAllText(ChunkCache.PathFor(wav), "{ broken");
        Assert.Equal(0, ChunkCache.Load(wav, ChunkCache.KeyFor("model", "pt")).ChunkCount);
    }

    [Fact]
    public void A_track_can_be_read_while_it_is_being_recorded()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("me.wav");
        using var writer = new WaveFileWriter(path, new WaveFormat(TrackWriter.SampleRate, 16, 1));
        var second = new byte[TrackWriter.SampleRate * 2];
        writer.Write(second, 0, second.Length);
        writer.Write(second, 0, second.Length);
        writer.Flush();

        using (var reader = new PcmTrackReader(path))
        {
            Assert.Equal(TimeSpan.FromSeconds(2), reader.Duration);
        }

        writer.Write(second, 0, second.Length);
        writer.Flush();
        using (var reader = new PcmTrackReader(path))
        {
            Assert.Equal(TimeSpan.FromSeconds(3), reader.Duration);
            Assert.Equal(TrackWriter.SampleRate, reader.Read(TrackWriter.SampleRate * 2, TrackWriter.SampleRate).Length);
        }
    }
}

using Earshot.Core;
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
        var key = CacheKey.For("model", "pt", null);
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
        var cache = ChunkCache.Load(wav, CacheKey.For("model", "pt"));
        cache.SetWindow(0, [Range(1, 4)]);
        cache.SetChunk(Range(1, 4), []);
        cache.Save();

        Assert.Equal(0, ChunkCache.Load(wav, CacheKey.For("model", "en")).ChunkCount);
        Assert.Null(ChunkCache.Load(wav, CacheKey.For("model", "en")).Window(0));

        File.WriteAllText(ChunkCache.PathFor(wav), "{ broken");
        Assert.Equal(0, ChunkCache.Load(wav, CacheKey.For("model", "pt")).ChunkCount);
    }

    [Fact]
    public void The_key_depends_on_every_setting_and_stays_the_same_across_versions()
    {
        Assert.Equal("A58671AD14EE9862", CacheKey.For("model", "pt", null)); // caches written by earlier versions stay valid
        Assert.Equal(CacheKey.For("model", "pt", null), CacheKey.For("model", "pt", ""));
        Assert.NotEqual(CacheKey.For("model", "pt"), CacheKey.For("model", "en"));
        Assert.NotEqual(CacheKey.For("ab", "c"), CacheKey.For("a", "bc"));
    }

    [Fact]
    public void The_file_keeps_its_format_and_is_written_only_when_something_changed()
    {
        using var temp = new TempDirectory();
        var wav = temp.Combine("me.wav");
        var cache = ChunkCache.Load(wav, "k");
        cache.Save();
        Assert.False(File.Exists(ChunkCache.PathFor(wav))); // nothing to save yet

        cache.SetWindow(0, [Range(1, 4)]);
        cache.SetChunk(Range(1, 4), [new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), "", "Oi.", "pt")]);
        cache.Save();
        Assert.Equal(
            "{\"Key\":\"k\",\"Windows\":[{\"Index\":0,\"Ranges\":[[10000000,40000000]]}],\"Chunks\":[{\"Start\":10000000,\"End\":40000000,\"Segments\":[{\"Start\":10000000,\"End\":20000000,\"Text\":\"Oi.\",\"Language\":\"pt\"}]}]}",
            File.ReadAllText(ChunkCache.PathFor(wav)));

        File.Delete(ChunkCache.PathFor(wav));
        cache.Save();
        Assert.False(File.Exists(ChunkCache.PathFor(wav))); // saved already: not written again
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

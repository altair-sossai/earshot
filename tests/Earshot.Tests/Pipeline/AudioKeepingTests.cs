using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class AudioKeepingTests
{
    [Fact]
    public void Audio_and_transcripts_are_kept_for_30_days_by_default()
    {
        var options = new EarshotOptions();
        Assert.Equal(30, options.Retention.Days);
        Assert.True(options.Audio.KeepAudio);
        Assert.True(options.Retention.DeleteAudio);
        Assert.True(options.Retention.DeleteTranscripts);
    }

    [Theory]
    [InlineData("754", 754)]
    [InlineData("12:34", 754)]
    [InlineData("1:02:34", 3754)]
    [InlineData("00:00:05.5", 5.5)]
    [InlineData(" 0 ", 0)]
    public void Parses_positions_in_a_recording(string text, double seconds)
    {
        Assert.True(TranscriptWriter.TryParseTime(text, out var time));
        Assert.Equal(TimeSpan.FromSeconds(seconds), time);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1:60")]
    [InlineData("-5")]
    [InlineData("1:2:3:4")]
    [InlineData("1.5:00")]
    [InlineData("12:")]
    public void Rejects_invalid_positions(string text) => Assert.False(TranscriptWriter.TryParseTime(text, out _));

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

    [Fact]
    public void Moving_recordings_keeps_unfinished_sessions_and_relinks_transcripts()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("C", "recordings");
        var newDir = temp.Combine("E", "Earshot", "recordings");
        var store = new SessionStore(oldDir);
        var start = new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

        var done = store.Create("ms-teams", start);
        AudioFactory.WriteSilentWav(Path.Combine(done.Directory, "others.wav"), TimeSpan.FromSeconds(1));
        var output = new OutputOptions { TranscriptsDir = temp.Combine("E", "Earshot") };
        var metadata = new TranscriptMetadata("ms-teams", start, start.AddMinutes(30), "pt", "m", null, done.Directory);
        done.TranscriptPath = TranscriptWriter.Write(output, metadata, []);
        done.Status = SessionStatus.Done;
        store.Save(done);

        var pending = store.Create("chrome", start.AddHours(1));
        pending.Status = SessionStatus.Pending;
        store.Save(pending);

        var moved = store.MoveAll(newDir);

        Assert.Equal(2, moved.Count);
        Assert.Empty(Directory.GetDirectories(oldDir));
        var after = new SessionStore(newDir);
        Assert.Single(after.FindUnfinished());
        var newDone = Path.Combine(newDir, Path.GetFileName(done.Directory));
        Assert.True(File.Exists(Path.Combine(newDone, "others.wav")));
        var text = File.ReadAllText(done.TranscriptPath);
        Assert.Contains(newDone.Replace(@"\", @"\\"), text, StringComparison.Ordinal);
        Assert.DoesNotContain(done.Directory.Replace(@"\", @"\\"), text, StringComparison.Ordinal);

        Assert.Empty(after.MoveAll(newDir)); // already there
    }

    [Fact]
    public void Text_transcripts_link_the_audio_too()
    {
        var start = new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.Zero);
        var text = TranscriptWriter.RenderText(new TranscriptMetadata("zoom", start, start.AddMinutes(5), "en", "m", null, @"E:\rec\1"), []);
        Assert.Contains(@"Audio: E:\rec\1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Audio:", TranscriptWriter.RenderText(new TranscriptMetadata("zoom", start, start, "en", "m", null), []), StringComparison.Ordinal);
    }
}

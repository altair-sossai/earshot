using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Retention;
using Earshot.Tests.Support;
using NAudio.Wave;

namespace Earshot.Tests.Output;

public class TranscriptAudioTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3));

    private static SessionInfo Session(TempDirectory temp)
    {
        var session = new SessionInfo
        {
            Id = "20261203-090200-ms-teams",
            App = "ms-teams",
            StartedAt = Start,
            EndedAt = Start.AddSeconds(3),
            Status = SessionStatus.Done,
            Directory = temp.Combine("recordings", "20261203-090200-ms-teams"),
            Tracks = [new SessionTrack(TrackKind.Me, "me.wav"), new SessionTrack(TrackKind.Others, "others.wav")],
        };
        Directory.CreateDirectory(session.Directory);
        AudioFactory.WriteSpeechLikeWav(Path.Combine(session.Directory, "me.wav"), TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        AudioFactory.WriteSpeechLikeWav(Path.Combine(session.Directory, "others.wav"), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1), TimeSpan.Zero);
        return session;
    }

    [Fact]
    public void The_meeting_audio_is_saved_next_to_the_transcript_by_default()
    {
        var output = new OutputOptions();
        Assert.Equal([TranscriptAudioKinds.Meeting], output.TranscriptAudio);
        Assert.Equal(AudioFileFormat.Mp3, output.TranscriptAudioFormat);
    }

    [Fact]
    public void Audio_kinds_are_read_from_a_comma_separated_list_in_any_case()
    {
        Assert.True(TranscriptAudioKinds.TryParse(" meeting, Me ,,OTHERS ", out var kinds));
        Assert.Equal(["meeting", "Me", "OTHERS"], kinds); // as written
        Assert.True(TranscriptAudioKinds.TryParse(" , ", out var none));
        Assert.Empty(none);
        Assert.False(TranscriptAudioKinds.TryParse("Me,Both", out var unknown));
        Assert.Equal(["Me", "Both"], unknown);
        Assert.True(TranscriptAudioKinds.IsKnown("others"));
        Assert.False(TranscriptAudioKinds.IsKnown("Meeting "));
    }

    [Fact]
    public void Meeting_audio_mixes_both_sides_on_the_same_clock()
    {
        using var temp = new TempDirectory();
        var session = Session(temp);
        var basePath = temp.Combine("2026-12-03", "0902-ms-teams");
        Directory.CreateDirectory(Path.GetDirectoryName(basePath)!);

        var files = MeetingAudioExporter.Export(session, basePath, ["Meeting", "me", "Others"], AudioFileFormat.Wav);

        Assert.Equal([basePath + ".wav", basePath + ".me.wav", basePath + ".others.wav"], files);
        using var reader = new WaveFileReader(basePath + ".wav");
        Assert.Equal(16000, reader.WaveFormat.SampleRate);
        Assert.Equal(TimeSpan.FromSeconds(3), reader.TotalTime);
        var samples = reader.ToSampleProvider();
        var buffer = new float[48000];
        Assert.Equal(48000, samples.Read(buffer.AsSpan()));
        Assert.True(Peak(buffer, 0, 16000) > 0.4, "my voice (first second) is in the mix");
        Assert.True(Peak(buffer, 16000, 32000) < 0.01, "silence in the middle");
        Assert.True(Peak(buffer, 32000, 48000) > 0.4, "the others' voice (last second) is in the mix");
        Assert.Equal(files, MeetingAudioExporter.FilesOf(basePath + ".md"));
    }

    [Fact]
    public void The_mix_lasts_as_long_as_the_longest_track()
    {
        using var temp = new TempDirectory();
        var session = Session(temp);
        AudioFactory.WriteSpeechLikeWav(Path.Combine(session.Directory, "others.wav"), TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4));

        var file = Assert.Single(MeetingAudioExporter.Export(session, temp.Combine("x"), ["Meeting"], AudioFileFormat.Wav));

        using var reader = new WaveFileReader(file);
        Assert.Equal(TimeSpan.FromSeconds(5), reader.TotalTime);
    }

    [Fact]
    public void Mp3_audio_is_much_smaller_than_wav()
    {
        using var temp = new TempDirectory();
        var session = Session(temp);
        var basePath = temp.Combine("0902-ms-teams");

        var file = Assert.Single(MeetingAudioExporter.Export(session, basePath, ["Meeting"], AudioFileFormat.Mp3));

        Assert.Equal(basePath + ".mp3", file);
        using var reader = new MediaFoundationReader(file);
        Assert.InRange(reader.TotalTime.TotalSeconds, 2.9, 3.2);
        Assert.InRange(new FileInfo(file).Length, 1_000, 40_000); // 48 kbps: ~18 KB for 3 s (WAV: 96 KB)
    }

    [Fact]
    public void Missing_tracks_and_unknown_kinds_are_skipped()
    {
        using var temp = new TempDirectory();
        var session = Session(temp);
        File.Delete(Path.Combine(session.Directory, "others.wav"));

        var files = MeetingAudioExporter.Export(session, temp.Combine("x"), ["Others", "Video", "Meeting"], AudioFileFormat.Wav);

        Assert.Equal([temp.Combine("x") + ".wav"], files); // the meeting is just my side
    }

    [Fact]
    public void Writer_links_the_audio_saved_under_the_final_name()
    {
        using var temp = new TempDirectory();
        var session = Session(temp);
        var output = new OutputOptions { TranscriptsDir = temp.Combine("transcripts") };
        var metadata = new TranscriptMetadata("ms-teams", Start, Start.AddMinutes(10), "pt", "m", null);
        var first = TranscriptWriter.Write(output, metadata, [], writeAudio: b => MeetingAudioExporter.Export(session, b, ["Meeting"], AudioFileFormat.Wav));
        var second = TranscriptWriter.Write(output, metadata, [], writeAudio: b => MeetingAudioExporter.Export(session, b, ["Meeting"], AudioFileFormat.Wav));

        Assert.EndsWith("0902-ms-teams-2.md", second, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.ChangeExtension(first, ".wav")));
        Assert.True(File.Exists(Path.ChangeExtension(second, ".wav")));
        var text = File.ReadAllText(second);
        Assert.Contains("audio_files: [0902-ms-teams-2.wav]", text, StringComparison.Ordinal);
        Assert.Contains("Audio: [0902-ms-teams-2.wav](0902-ms-teams-2.wav)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Audio_saved_later_is_linked_once_keeping_the_line_endings()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("0902-ms-teams.md");
        var markdown = TranscriptWriter.RenderMarkdown(new TranscriptMetadata("ms-teams", Start, Start.AddMinutes(10), "pt", "m", "Vulkan", @"E:\rec\1"), [])
            .ReplaceLineEndings("\r\n");
        File.WriteAllText(path, markdown);

        Assert.True(TranscriptWriter.LinkAudioFiles(path, [temp.Combine("0902-ms-teams.mp3")]));
        Assert.False(TranscriptWriter.LinkAudioFiles(path, [temp.Combine("0902-ms-teams.mp3")]));

        var text = File.ReadAllText(path);
        Assert.DoesNotContain("\n", text.Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal);
        var lines = text.Split("\r\n");
        var marker = Array.FindIndex(lines, l => l.StartsWith(TranscriptWriter.MarkdownMarker, StringComparison.Ordinal));
        Assert.Equal("audio_files: [0902-ms-teams.mp3]", lines[marker - 1]);
        var heading = Array.FindIndex(lines, l => l.StartsWith("# Transcript", StringComparison.Ordinal));
        Assert.Equal(["", "Audio: [0902-ms-teams.mp3](0902-ms-teams.mp3)", ""], lines[(heading + 1)..(heading + 4)]);
        Assert.True(RetentionService.IsEarshotTranscript(path));

        var txt = temp.Combine("0902-ms-teams.txt");
        File.WriteAllText(txt, TranscriptWriter.RenderText(new TranscriptMetadata("ms-teams", Start, Start, "pt", "m", null, @"E:\rec\1"), []));
        Assert.True(TranscriptWriter.LinkAudioFiles(txt, ["0902-ms-teams.mp3"]));
        Assert.Equal("Audio files: 0902-ms-teams.mp3", File.ReadAllLines(txt)[2]);

        var foreign = temp.Combine("notes.md");
        File.WriteAllText(foreign, "# My notes");
        Assert.False(TranscriptWriter.LinkAudioFiles(foreign, ["a.mp3"]));
    }

    [Fact]
    public void Retention_deletes_the_audio_next_to_old_transcripts_only()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.AudioDir = temp.Combine("recordings");
        var day = Directory.CreateDirectory(temp.Combine("transcripts", "2026-10-01")).FullName;
        var transcript = Path.Combine(day, "0902-ms-teams.md");
        File.WriteAllText(transcript, TranscriptWriter.RenderMarkdown(new TranscriptMetadata("ms-teams", Start, Start, "pt", "m", null), []));
        File.SetLastWriteTimeUtc(transcript, new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc));
        var transcriptSize = new FileInfo(transcript).Length;
        string[] audio = ["0902-ms-teams.mp3", "0902-ms-teams.me.wav", "0902-ms-teams.others.mp3"];
        foreach (var name in audio)
        {
            File.WriteAllBytes(Path.Combine(day, name), new byte[100]);
        }

        File.WriteAllBytes(Path.Combine(day, "my-own.mp3"), new byte[100]);

        var result = RetentionService.Run(options, Start);

        Assert.Single(result.Transcripts);
        Assert.Equal(transcriptSize + 300, result.Bytes);
        Assert.All(audio, name => Assert.False(File.Exists(Path.Combine(day, name))));
        Assert.True(File.Exists(Path.Combine(day, "my-own.mp3")));
    }

    [Theory]
    [InlineData("Meeting,Me,Others", true)]
    [InlineData("", true)]
    [InlineData("meeting", true)]
    [InlineData("Video", false)]
    public void Validates_the_audio_kinds(string kinds, bool valid)
    {
        var options = new EarshotOptions();
        ConfigPath.Set(options, "Output.TranscriptAudio", kinds);
        Assert.Equal(valid, ConfigValidator.Validate(options).Count == 0);
    }

    private static float Peak(float[] samples, int from, int to) => samples[from..to].Max(Math.Abs);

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
    public void Text_transcripts_link_the_audio_too()
    {
        var start = new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.Zero);
        var text = TranscriptWriter.RenderText(new TranscriptMetadata("zoom", start, start.AddMinutes(5), "en", "m", null, @"E:\rec\1"), []);
        Assert.Contains(@"Audio: E:\rec\1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Audio:", TranscriptWriter.RenderText(new TranscriptMetadata("zoom", start, start, "en", "m", null), []), StringComparison.Ordinal);
    }
}

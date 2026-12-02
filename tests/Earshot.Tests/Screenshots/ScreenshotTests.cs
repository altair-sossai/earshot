using Earshot.Cli.Screenshots;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Platform;
using Earshot.Core.Retention;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Screenshots;

public class HotkeyTests
{
    [Theory]
    [InlineData("Shift+Win+X", HotkeyModifiers.Shift | HotkeyModifiers.Win, 'X', "Shift+Win+X")]
    [InlineData("win + shift + x", HotkeyModifiers.Shift | HotkeyModifiers.Win, 'X', "Shift+Win+X")]
    [InlineData("Ctrl+Alt+S", HotkeyModifiers.Control | HotkeyModifiers.Alt, 'S', "Ctrl+Alt+S")]
    [InlineData("Control+Windows+5", HotkeyModifiers.Control | HotkeyModifiers.Win, '5', "Ctrl+Win+5")]
    [InlineData("Ctrl+Shift+F9", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x78, "Ctrl+Shift+F9")]
    [InlineData("Alt+PrtSc", HotkeyModifiers.Alt, 0x2C, "Alt+PrintScreen")]
    [InlineData("PrintScreen", HotkeyModifiers.None, 0x2C, "PrintScreen")]
    [InlineData("F13", HotkeyModifiers.None, 0x7C, "F13")]
    public void Parses_shortcuts(string text, HotkeyModifiers modifiers, int key, string normalized)
    {
        Assert.True(Hotkey.TryParse(text, out var hotkey, out var error), error);
        Assert.Equal(modifiers, hotkey.Modifiers);
        Assert.Equal(key, hotkey.VirtualKey);
        Assert.Equal(normalized, hotkey.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Shift+")]
    [InlineData("Shift+Win")]
    [InlineData("Hyper+X")]
    [InlineData("Shift+Shift+X")]
    [InlineData("Ctrl+Comma")]
    [InlineData("X")]
    [InlineData("F5")]
    [InlineData("Ctrl+F25")]
    public void Rejects_invalid_shortcuts(string? text)
    {
        Assert.False(Hotkey.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Validator_checks_the_shortcut_only_when_screenshots_are_enabled()
    {
        var options = new EarshotOptions();
        options.Screenshots.Hotkey = "Shift+Win";
        Assert.Contains(ConfigValidator.Validate(options), e => e.StartsWith("Screenshots.Hotkey", StringComparison.Ordinal));

        options.Screenshots.Enabled = false;
        Assert.Empty(ConfigValidator.Validate(options));
    }
}

public class ScreenshotTranscriptTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

    private static readonly TranscriptMetadata Metadata = new("teams", Start, Start.AddMinutes(30), "pt", "m", null);

    private static readonly TranscriptSegment[] Segments =
    [
        new(TimeSpan.FromSeconds(750), TimeSpan.FromSeconds(760), "Others", "Essa é a tela de conciliação."),
        new(TimeSpan.FromSeconds(761), TimeSpan.FromSeconds(765), "Me", "O filtro fica aqui em cima?"),
    ];

    [Fact]
    public void Markdown_places_each_screenshot_before_the_next_paragraph()
    {
        var markdown = TranscriptWriter.RenderMarkdown(Metadata, Segments,
        [
            new TranscriptImage(TimeSpan.FromSeconds(900), "1400-teams/00-15-00.png", null),
            new TranscriptImage(TimeSpan.FromSeconds(754), "1400-teams/00-12-34.png", "Conciliação [beta]\nChrome"),
        ]).ReplaceLineEndings("\n");

        Assert.Contains(
            "**[00:12:30] Others:** Essa é a tela de conciliação.\n\n" +
            "![Screenshot 00:12:34 - Conciliação \\[beta\\] Chrome](1400-teams/00-12-34.png)\n\n" +
            "**[00:12:41] Me:** O filtro fica aqui em cima?\n\n" +
            "![Screenshot 00:15:00](1400-teams/00-15-00.png)\n",
            markdown,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Links_with_spaces_use_angle_brackets()
    {
        var markdown = TranscriptWriter.RenderMarkdown(Metadata, [], [new TranscriptImage(TimeSpan.Zero, "14 00 (teams)/00-00-00.png", null)]);
        Assert.Contains("_No speech detected._", markdown, StringComparison.Ordinal);
        Assert.Contains("![Screenshot 00:00:00](<14 00 (teams)/00-00-00.png>)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Text_lists_screenshots_in_order()
    {
        var text = TranscriptWriter.RenderText(Metadata, Segments, [new TranscriptImage(TimeSpan.FromSeconds(754), "1400-teams/00-12-34.png", "Chrome")]);
        Assert.Contains(
            "[00:12:30] Others: Essa é a tela de conciliação." + Environment.NewLine +
            "[00:12:34] Screenshot: 1400-teams/00-12-34.png (Chrome)" + Environment.NewLine +
            "[00:12:41] Me:",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Write_copies_screenshots_into_a_folder_named_after_the_transcript()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("00-12-34.png");
        File.WriteAllBytes(source, [7, 7]);
        var output = new OutputOptions { TranscriptsDir = temp.Combine("transcripts") };

        var path = TranscriptWriter.Write(output, Metadata, Segments,
        [
            new TranscriptImage(TimeSpan.FromSeconds(754), source, null),
            new TranscriptImage(TimeSpan.FromSeconds(800), temp.Combine("missing.png"), null),
        ]);

        Assert.Equal(temp.Combine("transcripts", "2026-12-02", "1400-teams.md"), path);
        Assert.Equal([7, 7], File.ReadAllBytes(temp.Combine("transcripts", "2026-12-02", "1400-teams", "00-12-34.png")));
        var markdown = File.ReadAllText(path);
        Assert.Contains("](1400-teams/00-12-34.png)", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("missing", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Retention_deletes_the_screenshots_of_old_transcripts_but_not_other_files()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.AudioDir = temp.Combine("audio");
        var now = Start.AddDays(60);

        var shot = temp.Combine("00-12-34.png");
        File.WriteAllBytes(shot, new byte[100]);
        var old = TranscriptWriter.Write(options.Output, Metadata, Segments, [new TranscriptImage(TimeSpan.FromSeconds(754), shot, null)]);
        File.SetLastWriteTimeUtc(old, Start.UtcDateTime);
        var oldSize = new FileInfo(old).Length;

        var recentStart = now.AddDays(-1);
        var recent = TranscriptWriter.Write(options.Output, Metadata with { Start = recentStart, End = recentStart.AddMinutes(5) }, Segments,
            [new TranscriptImage(TimeSpan.FromSeconds(754), shot, null)]);
        File.SetLastWriteTimeUtc(recent, recentStart.UtcDateTime);

        var oldImages = TranscriptWriter.ImagesDirectory(old);
        var notes = Path.Combine(oldImages, "my-notes.txt");
        File.WriteAllText(notes, "mine");

        var result = RetentionService.Run(options, now);

        Assert.Equal([old], result.Transcripts);
        Assert.Equal(oldSize + 100, result.Bytes);
        Assert.False(File.Exists(Path.Combine(oldImages, "00-12-34.png")));
        Assert.True(File.Exists(notes), "files Earshot did not write are kept");
        Assert.True(File.Exists(Path.Combine(TranscriptWriter.ImagesDirectory(recent), "00-12-34.png")));

        File.Delete(notes);
        RetentionService.Run(options, now);
        Assert.False(Directory.Exists(oldImages), "the emptied screenshots folder is removed");
    }
}

public class ToneTests
{
    [Fact]
    public void Feedback_sounds_are_short_valid_wav_files()
    {
        foreach (var wav in new[] { Tones.Success(), Tones.Failure() })
        {
            Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
            Assert.Equal("WAVE"u8.ToArray(), wav[8..12]);
            Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
            Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
            var seconds = (wav.Length - 44) / 2 / 44100.0;
            Assert.InRange(seconds, 0.05, 0.5);
        }
    }
}

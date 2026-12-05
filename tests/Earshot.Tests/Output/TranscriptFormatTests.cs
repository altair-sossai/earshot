using Earshot.Core.Output;
using Earshot.Core.Transcription;

namespace Earshot.Tests.Output;

/// <summary>What <see cref="TranscriptWriter"/> writes, <see cref="TranscriptFormat"/> reads back.</summary>
public class TranscriptFormatTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

    private static readonly IReadOnlyList<TranscriptSegment> Segments =
    [
        new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9), "Me", "Bom dia: tudo certo?"),
        new(TimeSpan.FromMinutes(12.5), TimeSpan.FromMinutes(13), "Me / Speaker 1", "Screenshot: not a screenshot, just words."),
        new(TimeSpan.FromHours(1.5), TimeSpan.FromHours(1.6), "Ana Souza", "**bold** [brackets]"),
    ];

    private static readonly IReadOnlyList<TranscriptImage> Images = [new(TimeSpan.FromMinutes(1), "1400-chrome/00-01-00.png", "Board - Sprint 12")];

    private static readonly TranscriptMetadata Metadata = new("chrome", Start, Start.AddHours(2), "pt", "large-v3-q5_0", "Vulkan", Title: "Planning \"Q1\"");

    [Fact]
    public void Every_spoken_line_of_a_markdown_transcript_is_read_back()
    {
        var spoken = Spoken(TranscriptWriter.RenderMarkdown(Metadata, Segments, Images));

        Assert.Equal(
            [("00:00:05", "Me", "Bom dia: tudo certo?"), ("00:12:30", "Me / Speaker 1", "Screenshot: not a screenshot, just words."), ("01:30:00", "Ana Souza", "**bold** [brackets]")],
            spoken);
    }

    [Fact]
    public void Every_spoken_line_of_a_text_transcript_is_read_back_and_its_screenshots_are_not_speech()
    {
        var text = TranscriptWriter.RenderText(Metadata, Segments, Images);

        Assert.Equal(Spoken(TranscriptWriter.RenderMarkdown(Metadata, Segments, Images)), Spoken(text));
        Assert.Contains(text.Split(Environment.NewLine), l => l.StartsWith("[00:01:00] Screenshot: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_markdown_screenshot_gives_its_time_and_window()
    {
        var line = TranscriptWriter.RenderMarkdown(Metadata, Segments, Images).Split(Environment.NewLine).Single(l => l.StartsWith("![", StringComparison.Ordinal));

        var match = TranscriptFormat.MarkdownScreenshot().Match(line);

        Assert.True(match.Success, line);
        Assert.Equal("00:01:00", match.Groups[1].Value);
        Assert.Equal("Board - Sprint 12", match.Groups[2].Value);
        Assert.False(TranscriptFormat.TryParseLine(line, out _, out _, out _));
    }

    [Fact]
    public void The_header_of_a_text_transcript_gives_the_meeting()
    {
        var header = TranscriptWriter.RenderText(Metadata, Segments).Split(Environment.NewLine)[0];

        var match = TranscriptFormat.TextHeader().Match(header);

        Assert.True(match.Success, header);
        Assert.Equal(
            ("2026-12-02 14:00", "16:00", "chrome", "pt", "Planning \"Q1\""),
            (match.Groups["start"].Value, match.Groups["end"].Value, match.Groups["app"].Value, match.Groups["language"].Value, match.Groups["title"].Value));
    }

    [Theory]
    [InlineData("ms-teams", "ms-teams")]
    [InlineData("large-v3_q5.0", "large-v3_q5.0")]
    [InlineData("", "\"\"")]
    [InlineData("Planning \"Q1\"", "\"Planning \\\"Q1\\\"\"")]
    [InlineData(@"C:\Earshot\audio", "\"C:\\\\Earshot\\\\audio\"")]
    [InlineData("a: b", "\"a: b\"")]
    public void Front_matter_values_are_quoted_only_when_needed_and_read_back(string value, string yaml)
    {
        Assert.Equal(yaml, TranscriptFormat.YamlQuote(value));
        Assert.Equal(value, TranscriptFormat.YamlUnquote(TranscriptFormat.YamlQuote(value)));
    }

    [Theory]
    [InlineData("Plain line")]
    [InlineData("[00:12:34] Screenshot: 1400-teams/00-12-34.png (Board)")]
    [InlineData("**[0:12:34] Ana:** one digit hours are not ours")]
    [InlineData("[00:12:34] Ana:no space")]
    public void Other_lines_are_not_speech(string line) =>
        Assert.False(TranscriptFormat.TryParseLine(line, out _, out _, out _));

    private static List<(string Time, string Speaker, string Text)> Spoken(string transcript)
    {
        var lines = new List<(string, string, string)>();
        foreach (var line in transcript.Split(Environment.NewLine))
        {
            if (TranscriptFormat.TryParseLine(line, out var time, out var speaker, out var text))
            {
                lines.Add((time, speaker, text));
            }
        }

        return lines;
    }
}

using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Output;

public class TranscriptWriterTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

    private static readonly TranscriptMetadata Metadata = new("chrome", Start, Start.AddMinutes(42), "pt", "large-v3-q5_0", "Vulkan");

    [Fact]
    public void Markdown_has_front_matter_and_speaker_lines()
    {
        var markdown = TranscriptWriter.RenderMarkdown(Metadata,
        [
            new TranscriptSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(8), "Me", "Bom dia."),
            new TranscriptSegment(TimeSpan.FromSeconds(3725), TimeSpan.FromSeconds(3730), "Others", "Até logo: \"fim\"."),
        ]);

        Assert.StartsWith("---\napp: chrome\n", markdown.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("duration: 00:42:00", markdown, StringComparison.Ordinal);
        Assert.Contains("runtime: Vulkan", markdown, StringComparison.Ordinal);
        Assert.Contains("**[00:00:05] Me:** Bom dia.", markdown, StringComparison.Ordinal);
        Assert.Contains("**[01:02:05] Others:** Até logo: \"fim\".", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_transcripts_say_so()
    {
        Assert.Contains("_No speech detected._", TranscriptWriter.RenderMarkdown(Metadata, []), StringComparison.Ordinal);
        Assert.Contains("(no speech detected)", TranscriptWriter.RenderText(Metadata, []), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "00:00:00")]
    [InlineData(59.9, "00:00:59")]
    [InlineData(90061, "25:01:01")]
    [InlineData(-5, "00:00:00")]
    public void Formats_time(double seconds, string expected) =>
        Assert.Equal(expected, TranscriptWriter.FormatTime(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Write_uses_template_and_never_overwrites()
    {
        using var temp = new TempDirectory();
        var output = new OutputOptions { TranscriptsDir = temp.Path, Format = OutputFormat.Text };

        var first = TranscriptWriter.Write(output, Metadata, []);
        var second = TranscriptWriter.Write(output, Metadata, []);

        Assert.Equal(temp.Combine("2026-12-02", "1400-chrome.txt"), first);
        Assert.Equal(temp.Combine("2026-12-02", "1400-chrome-2.txt"), second);
    }
}

using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Transcription;

public class SpeechRegionsTests
{
    private static TimeRange R(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));

    [Fact]
    public void Merges_close_ranges_and_keeps_distant_ones()
    {
        var groups = SpeechRegions.Group([R(10, 12), R(0, 2), R(2.5, 4)], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
        Assert.Equal([R(0, 4), R(10, 12)], groups);
    }

    [Fact]
    public void Does_not_merge_beyond_max_length()
    {
        var groups = SpeechRegions.Group([R(0, 20), R(20.5, 35)], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(28));
        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void Splits_ranges_longer_than_max_length()
    {
        var groups = SpeechRegions.Group([R(0, 70)], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
        Assert.Equal([R(0, 30), R(30, 60), R(60, 70)], groups);
    }

    [Fact]
    public void Ignores_empty_ranges() =>
        Assert.Empty(SpeechRegions.Group([R(5, 5), R(6, 4)], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)));

    [Fact]
    public void Pad_clamps_to_audio_bounds()
    {
        var padded = SpeechRegions.Pad([R(0.1, 9.9)], TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(10));
        Assert.Equal([R(0, 10)], padded);
    }
}

public class EnergySpeechDetectorTests
{
    [Fact]
    public void Silence_has_no_speech() =>
        Assert.Empty(EnergySpeechDetector.Detect(new float[16000 * 3], 16000, TimeSpan.Zero));

    [Fact]
    public void Detects_a_loud_region_with_offset()
    {
        var samples = new float[16000 * 3];
        AudioFactory.Sine(16000, TimeSpan.FromSeconds(1)).CopyTo(samples, 16000);

        var ranges = EnergySpeechDetector.Detect(samples, 16000, TimeSpan.FromMinutes(5));

        var range = Assert.Single(ranges);
        Assert.InRange(range.Start.TotalSeconds, 300.9, 301.05);
        Assert.InRange(range.End.TotalSeconds, 301.95, 302.1);
    }
}

public class HallucinationFilterTests
{
    [Theory]
    [InlineData("Thanks for watching!")]
    [InlineData("Obrigado por assistir.")]
    [InlineData("Legendas pela comunidade Amara.org")]
    [InlineData("  ")]
    [InlineData("...")]
    [InlineData("[Música]")]
    public void Drops_known_hallucinations(string text) => Assert.True(HallucinationFilter.IsHallucination(text));

    [Theory]
    [InlineData("Obrigado!")]
    [InlineData("Thank you.")]
    [InlineData("Tchau, pessoal.")]
    [InlineData("Precisamos entregar a API até sexta.")]
    public void Keeps_real_speech(string text) => Assert.False(HallucinationFilter.IsHallucination(text));

    [Fact]
    public void Normalizes_accents_case_and_punctuation() =>
        Assert.Equal("musica e acao", HallucinationFilter.Normalize("  Música, E... AÇÃO! "));
}

public class TranscriptMergerTests
{
    private static TranscriptSegment S(double start, double end, string speaker, string text) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), speaker, text);

    [Fact]
    public void Interleaves_tracks_by_time_and_joins_consecutive_speaker_segments()
    {
        var merged = TranscriptMerger.Merge(
            [S(0, 2, "Me", "Hello."), S(2.5, 4, "Me", "Can you hear me?"), S(5, 7, "Others", "Yes."), S(30, 31, "Me", "Bye.")],
            TimeSpan.FromSeconds(2));

        Assert.Equal(3, merged.Count);
        Assert.Equal("Hello. Can you hear me?", merged[0].Text);
        Assert.Equal(TimeSpan.FromSeconds(4), merged[0].End);
        Assert.Equal("Others", merged[1].Speaker);
        Assert.Equal("Bye.", merged[2].Text);
    }

    [Fact]
    public void Drops_blank_segments() =>
        Assert.Empty(TranscriptMerger.Merge([S(0, 1, "Me", "  ")], TimeSpan.FromSeconds(2)));
}

public class EchoFilterTests
{
    private static TranscriptSegment S(double start, double end, string speaker, string text) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), speaker, text);

    [Fact]
    public void Drops_me_segments_that_repeat_what_others_said_at_the_same_time()
    {
        var result = EchoFilter.Remove(
        [
            S(2, 8, "Me", "O cliente precisa de uma integração com a API de pagamentos no final de janeiro."),
            S(2, 8, "Others", "O cliente precisa de uma integração com a API de pagamentos a fim de janeiro."),
            S(10, 12, "Me", "Perfeito, eu cuido disso."),
        ], "Me", "Others");

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, s => s.Speaker == "Me" && s.Text.StartsWith("O cliente", StringComparison.Ordinal));
        Assert.Contains(result, s => s.Text == "Perfeito, eu cuido disso.");
    }

    [Fact]
    public void Keeps_similar_text_said_at_a_different_time()
    {
        var result = EchoFilter.Remove([S(0, 2, "Others", "Vamos usar fila."), S(60, 62, "Me", "Vamos usar fila.")], "Me", "Others");
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Keeps_overlapping_but_different_speech()
    {
        var result = EchoFilter.Remove([S(0, 4, "Others", "Qual é o prazo do projeto?"), S(1, 3, "Me", "Acho que sexta-feira.")], "Me", "Others");
        Assert.Equal(2, result.Count);
    }
}

public class ModelCatalogTests
{
    [Fact]
    public void Finds_models_by_name_or_file_name()
    {
        Assert.Equal("ggml-large-v3-q5_0.bin", ModelCatalog.Find("LARGE-V3-Q5_0")?.FileName);
        Assert.Equal("large-v3-turbo-q5_0", ModelCatalog.Find("ggml-large-v3-turbo-q5_0.bin")?.Name);
        Assert.Null(ModelCatalog.Find("gigantic"));
    }

    [Fact]
    public void Explicit_path_wins_over_catalog_name()
    {
        var options = new Earshot.Core.Configuration.ModelOptions { Name = "tiny", Path = @"C:\models\custom.bin" };
        Assert.Equal(@"C:\models\custom.bin", ModelCatalog.ResolvePath(options));
    }

    [Fact]
    public void Download_urls_point_to_the_official_repository() =>
        Assert.All(ModelCatalog.Models, m => Assert.StartsWith("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-", m.DownloadUri.ToString(), StringComparison.Ordinal));
}

public class TranscriptLanguageTests
{
    private static TranscriptSegment Segment(string text, string? language) => new(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Me", text, language);

    [Fact]
    public void Configured_language_wins()
    {
        Assert.Equal("pt", TranscriptLanguage.Resolve("pt", [Segment("Hello there", "en")]));
    }

    [Fact]
    public void Auto_reports_the_language_most_of_the_text_is_in()
    {
        var segments = new[]
        {
            Segment("Ok.", "en"),
            Segment("Vamos começar pela integração de pagamentos.", "pt"),
            Segment("A API precisa ficar pronta até janeiro.", "PT"),
        };

        Assert.Equal("pt", TranscriptLanguage.Resolve("auto", segments));
    }

    [Fact]
    public void Auto_without_detection_stays_auto()
    {
        Assert.Equal("auto", TranscriptLanguage.Resolve("auto", [Segment("Hi", null)]));
        Assert.Equal("auto", TranscriptLanguage.Resolve("auto", []));
    }
}

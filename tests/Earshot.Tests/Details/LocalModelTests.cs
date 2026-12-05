using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Details;

/// <summary>
/// Runs the real language model. Needs a models folder with llama.cpp and the default model, given in
/// EARSHOT_TEST_LLM_DIR (e.g. after "earshot details download"); without it these tests are skipped.
/// </summary>
public class LocalModelTests
{
    internal static string? ModelsDir => Environment.GetEnvironmentVariable("EARSHOT_TEST_LLM_DIR") is { Length: > 0 } dir ? dir : null;

    private static (EarshotOptions Options, string Transcript, TempDirectory Temp) Setup(int repeat)
    {
        var dir = ModelsDir!;
        var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Model.Directory = dir;
        options.Output.TranscriptsDir = temp.Path;
        options.Transcription.Vocabulary = ["Braskem", "Progress Tracker", "Bruna"];
        Assert.Empty(DetailsCatalog.Missing(options));

        var start = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(-3));
        var lines = new List<TranscriptSegment>();
        var second = 0;
        for (var i = 0; i < repeat; i++)
        {
            foreach (var (speaker, text) in Script)
            {
                lines.Add(new TranscriptSegment(TimeSpan.FromSeconds(second), TimeSpan.FromSeconds(second + 4), speaker, text));
                second += 5;
            }
        }

        var path = TranscriptWriter.Write(options.Output, new TranscriptMetadata("ms-teams", start, start.AddSeconds(second), "pt", "large-v3", "Cuda"), lines);
        return (options, path, temp);
    }

    private static readonly (string Speaker, string Text)[] Script =
    [
        ("Me", "Bom dia, Eduardo. Vamos falar do Progress Tracker da Braskem?"),
        ("Speaker 1", "Bom dia, Altair. Sim, o cliente quer usar o Progress Tracker offline em campo."),
        ("Me", "Então precisamos guardar os dados no navegador, com IndexedDB, e sincronizar depois."),
        ("Speaker 1", "Isso. E a chave única vai ser o Object ID que vem do Primavera."),
        ("Me", "Combinado. Eu começo pela refatoração do job de sincronização esta semana."),
        ("Speaker 1", "Perfeito. Na sexta a gente revisa o que ficou pronto."),
    ];

    [LocalModelFact]
    public async Task Describes_a_meeting_with_the_real_model()
    {
        var (options, transcript, temp) = Setup(1);

        using (temp)
        {
            var results = await DetailsGenerator.DescribeAllAsync(options, [transcript], null, CancellationToken.None);

            var details = Assert.Single(results).Details;
            Assert.NotNull(details);
            Assert.NotNull(details.Subject);
            Assert.NotNull(details.Summary);
            Assert.Contains(details.Tags, t => t.Contains("Progress Tracker", StringComparison.OrdinalIgnoreCase) || t.Contains("Braskem", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("Bruna", details.People); // only in the vocabulary, never said
            Assert.DoesNotContain(details.People, p => p.StartsWith("Speaker", StringComparison.Ordinal) || p == "Me");
            Assert.Equal(details.Subject, MeetingDetailsFile.Read(transcript)!.Subject);
        }
    }

    [LocalModelFact]
    public async Task Reads_a_meeting_too_long_for_the_context_in_parts()
    {
        var (options, transcript, temp) = Setup(60);

        using (temp)
        {
            await using var generator = await DetailsGenerator.StartAsync(options, CancellationToken.None, contextSize: 4096);
            var details = await generator.DescribeAsync(transcript, CancellationToken.None);

            Assert.NotNull(details.Subject);
            Assert.NotNull(details.Summary);
        }
    }
}

/// <summary>A test of the real language model: skipped, and shown as skipped, when EARSHOT_TEST_LLM_DIR is not set.</summary>
internal sealed class LocalModelFactAttribute : FactAttribute
{
    public LocalModelFactAttribute()
    {
        if (LocalModelTests.ModelsDir is null)
        {
            Skip = "Set EARSHOT_TEST_LLM_DIR to a models folder with llama.cpp and the default language model.";
        }
    }
}

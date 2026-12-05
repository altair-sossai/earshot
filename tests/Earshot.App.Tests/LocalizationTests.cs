using System.Text.RegularExpressions;
using Earshot.App.Localization;

namespace Earshot.App.Tests;

/// <summary>Every text the app shows exists in English, Portuguese and Spanish, with the same placeholders.</summary>
[Collection("Language")]
public sealed partial class LocalizationTests
{
    [Fact]
    public void EveryKeyUsedByTheAppIsTranslated()
    {
        var source = Path.Combine(RepositoryRoot(), "src", "Earshot.App");
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(source, "*.xaml", SearchOption.AllDirectories))
        {
            foreach (Match match in XamlKey().Matches(File.ReadAllText(file)))
            {
                used.Add(match.Groups[1].Value);
            }
        }

        foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            foreach (Match match in CodeKey().Matches(File.ReadAllText(file)))
            {
                used.Add(match.Groups[1].Value);
            }
        }

        Assert.NotEmpty(used);
        var missing = used.Where(k => !Strings.Table.ContainsKey(k)).ToList();
        Assert.True(missing.Count == 0, "Missing strings: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryStringHasAllThreeLanguagesAndTheSamePlaceholders()
    {
        foreach (var (key, (en, pt, es)) in Strings.Table)
        {
            Assert.False(string.IsNullOrWhiteSpace(pt), key + " (pt)");
            Assert.False(string.IsNullOrWhiteSpace(es), key + " (es)");
            if (!key.StartsWith("model.", StringComparison.Ordinal))
            {
                // Model descriptions in English come from the model catalog.
                Assert.False(string.IsNullOrWhiteSpace(en), key + " (en)");
            }

            var expected = Placeholders(en.Length > 0 ? en : pt);
            Assert.True(expected == Placeholders(pt), $"{key}: placeholders differ (pt)");
            Assert.True(expected == Placeholders(es), $"{key}: placeholders differ (es)");
        }
    }

    [Fact]
    public void EveryModelHasADescriptionInEveryLanguage()
    {
        foreach (var model in Earshot.Core.Transcription.ModelCatalog.Models)
        {
            Assert.True(Strings.Table.ContainsKey("model." + model.Name), model.Name);
        }
    }

    [Fact]
    public void LanguageFollowsTheSwitch()
    {
        var before = Loc.Language;
        try
        {
            Loc.Language = AppLanguage.Portuguese;
            Assert.Equal("Início", Loc.T("nav.home"));
            Assert.Equal("Reuniões na fila: 2", Loc.F("state.working.detail", 2));
            Loc.Language = AppLanguage.Spanish;
            Assert.Equal("Inicio", Loc.T("nav.home"));
            Assert.Equal("Reuniones en cola: 2", Loc.F("state.working.detail", 2));
            Loc.Language = AppLanguage.English;
            Assert.Equal("Home", Loc.T("nav.home"));
            Assert.Equal("no.such.key", Loc.T("no.such.key"));
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Fact]
    public void AFailedDownloadIsSaidInTheAppLanguageWithoutGaps()
    {
        var before = Loc.Language;
        try
        {
            Loc.Language = AppLanguage.Portuguese;
            Assert.Equal("Falha ao baixar os modelos de pessoas: offline", Earshot.App.ViewModels.ModelsViewModel.DownloadFailed(Loc.T("models.speakers.name"), "offline"));
            Assert.Equal("Falha ao baixar: offline", Earshot.App.ViewModels.ModelsViewModel.DownloadFailed(null, "offline"));
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Portuguese, AppLanguage.Spanish })
            {
                Loc.Language = language;
                Assert.DoesNotContain("  ", Earshot.App.ViewModels.ModelsViewModel.DownloadFailed(null, "offline"), StringComparison.Ordinal);
                Assert.DoesNotContain("  ", Earshot.App.ViewModels.ModelsViewModel.DownloadFailed(Loc.T("models.speakers.name"), "offline"), StringComparison.Ordinal);
            }
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Fact]
    public void WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage()
    {
        var before = Loc.Language;
        try
        {
            var noLines = Earshot.Core.Diarization.VoiceLesson.Failed(Earshot.Core.Diarization.VoiceProblem.NoLines, "No lines of \"Speaker 2\" in this transcript. Speakers: Speaker 1.");
            var silent = Earshot.Core.Diarization.VoiceLesson.Failed(Earshot.Core.Diarization.VoiceProblem.NoSpeech, "The lines of \"Pessoa 3\" are almost silent.");
            Loc.Language = AppLanguage.Portuguese;
            Assert.Equal("\"Speaker 2\" não fala na transcrição dessa reunião.", Earshot.App.ViewModels.VoicesViewModel.Describe(noLines));
            Assert.StartsWith("As falas de \"Pessoa 3\"", Earshot.App.ViewModels.VoicesViewModel.Describe(silent), StringComparison.Ordinal);
            Loc.Language = AppLanguage.Spanish;
            Assert.StartsWith("Las frases de \"Pessoa 3\"", Earshot.App.ViewModels.VoicesViewModel.Describe(silent), StringComparison.Ordinal);
            foreach (var problem in Enum.GetValues<Earshot.Core.Diarization.VoiceProblem>().Where(p => p != Earshot.Core.Diarization.VoiceProblem.None))
            {
                Assert.NotNull(Earshot.App.ViewModels.VoicesViewModel.Problem(Earshot.Core.Diarization.VoiceLesson.Failed(problem, "english")));
            }
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Fact]
    public void ModelDescriptionsFallBackToTheCatalogInEnglish()
    {
        var before = Loc.Language;
        try
        {
            Loc.Language = AppLanguage.English;
            Assert.Null(Loc.Optional("model.base"));
            Loc.Language = AppLanguage.Spanish;
            Assert.Equal("Muy rápido, para pruebas.", Loc.Optional("model.base"));
            Assert.Null(Loc.Optional("no.such.key"));
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Theory]
    [InlineData("pt", AppLanguage.Portuguese)]
    [InlineData("PT", AppLanguage.Portuguese)]
    [InlineData("es", AppLanguage.Spanish)]
    [InlineData(" en ", AppLanguage.English)]
    [InlineData("fr", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void LanguageCodes(string? code, AppLanguage? expected) => Assert.Equal(expected, Loc.FromCode(code));

    [Fact]
    public void AChosenLanguageWinsOverWindows()
    {
        if (Environment.GetEnvironmentVariable(Loc.Variable) is { Length: > 0 })
        {
            return; // the variable overrides every choice (it is how tests pick a language)
        }

        Assert.Equal(AppLanguage.Spanish, Loc.Resolve(LanguageChoice.Spanish));
        Assert.Equal(AppLanguage.Portuguese, Loc.Resolve(LanguageChoice.Portuguese));
        Assert.Equal(AppLanguage.English, Loc.Resolve(LanguageChoice.English));

        // "Same as Windows": the display language when the app speaks it, else English.
        var windows = Loc.FromCode(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English;
        Assert.Equal(windows, Loc.Resolve(LanguageChoice.System));
    }

    [Fact]
    public void WindowsInAnotherLanguageMeansEnglish()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("de-DE");
            if (Environment.GetEnvironmentVariable(Loc.Variable) is not { Length: > 0 })
            {
                Assert.Equal(AppLanguage.English, Loc.Resolve(LanguageChoice.System));
            }

            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("es-MX");
            if (Environment.GetEnvironmentVariable(Loc.Variable) is not { Length: > 0 })
            {
                Assert.Equal(AppLanguage.Spanish, Loc.Resolve(LanguageChoice.System));
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Earshot.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static string Placeholders(string text) =>
        string.Join(",", PlaceholderRegex().Matches(text).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    [GeneratedRegex(@"\{l:T ([a-z0-9.]+)")]
    private static partial Regex XamlKey();

    [GeneratedRegex(@"Loc\.[TF]\(""([a-z0-9.]+[a-z0-9])""")]
    private static partial Regex CodeKey();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderRegex();
}

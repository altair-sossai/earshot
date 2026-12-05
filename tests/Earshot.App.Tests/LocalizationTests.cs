using System.Text.RegularExpressions;
using Earshot.App.Localization;

namespace Earshot.App.Tests;

/// <summary>Every text the app shows exists in both languages, with the same placeholders.</summary>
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
    public void EveryStringHasBothLanguagesAndTheSamePlaceholders()
    {
        foreach (var (key, (en, pt)) in Strings.Table)
        {
            Assert.False(string.IsNullOrWhiteSpace(pt), key);
            if (!key.StartsWith("model.", StringComparison.Ordinal))
            {
                // Model descriptions only need Portuguese: English comes from the model catalog.
                Assert.False(string.IsNullOrWhiteSpace(en), key);
            }

            if (en.Length > 0)
            {
                Assert.True(Placeholders(en) == Placeholders(pt), $"{key}: placeholders differ");
            }
        }
    }

    [Fact]
    public void EveryModelHasAPortugueseDescription()
    {
        foreach (var model in Earshot.Core.Transcription.ModelCatalog.Models)
        {
            Assert.True(Strings.Table.ContainsKey("model." + model.Name), model.Name);
        }
    }

    [Fact]
    public void LanguageFollowsTheSwitch()
    {
        var before = Loc.Portuguese;
        try
        {
            Loc.Portuguese = true;
            Assert.Equal("Geral", Loc.T("nav.general"));
            Assert.Equal("Reuniões na fila: 2", Loc.F("state.working.detail", 2));
            Loc.Portuguese = false;
            Assert.Equal("General", Loc.T("nav.general"));
            Assert.Equal("no.such.key", Loc.T("no.such.key"));
        }
        finally
        {
            Loc.Portuguese = before;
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

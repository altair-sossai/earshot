using System.Windows.Media;
using Earshot.App.Localization;
using Earshot.App.Services;

namespace Earshot.App.Tests;

/// <summary>Light or dark, the accent color and the interface language: remembered, and always readable.</summary>
public sealed class ThemeTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "earshot-app-tests", Guid.NewGuid().ToString("N"));

    public ThemeTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void EverythingFollowsWindowsUntilTheUserPicks()
    {
        var preferences = AppPreferences.Load(Path.Combine(_directory, "missing.json"));

        Assert.Equal(ThemeChoice.System, preferences.Theme);
        Assert.Equal(AccentChoice.System, preferences.Accent);
        Assert.Equal(LanguageChoice.System, preferences.Language);
    }

    [Fact]
    public void ChoicesAreRemembered()
    {
        var path = Path.Combine(_directory, "app.json");
        new AppPreferences { Theme = ThemeChoice.Light, Accent = AccentChoice.Teal, Language = LanguageChoice.Spanish }.Save(path);

        var loaded = AppPreferences.Load(path);

        Assert.Equal(ThemeChoice.Light, loaded.Theme);
        Assert.Equal(AccentChoice.Teal, loaded.Accent);
        Assert.Equal(LanguageChoice.Spanish, loaded.Language);
        Assert.Contains("\"Spanish\"", File.ReadAllText(path), StringComparison.Ordinal); // readable by a person
    }

    [Fact]
    public void ADamagedFileMeansTheDefaults()
    {
        var path = Path.Combine(_directory, "app.json");
        File.WriteAllText(path, "{ not json");

        Assert.Equal(ThemeChoice.System, AppPreferences.Load(path).Theme);
    }

    public static TheoryData<string> Accents() =>
    [
        "#1784B4", // Earshot blue
        "#FFD700", // a pale yellow Windows offers
        "#FFFFFF",
        "#00FF7F",
        "#001E50", // a deep navy
        "#000000",
        "#C73E3A",
        "#5D6B7A",
    ];

    [Theory]
    [MemberData(nameof(Accents))]
    public void AnyAccentStaysReadable(string hex)
    {
        var accent = (Color)ColorConverter.ConvertFromString(hex);
        foreach (var dark in new[] { true, false })
        {
            var brushes = ThemeService.AccentBrushes(accent, dark).ToDictionary(b => b.Key, b => b.Color);
            var background = dark ? Color.FromRgb(0x2B, 0x2B, 0x2E) : Color.FromRgb(0xF4, 0xF5, 0xF7);

            Assert.True(ThemeService.Contrast(brushes["E.AccentFill"], brushes["E.OnAccent"]) >= 4.5, $"{hex} button text");
            Assert.True(ThemeService.Contrast(brushes["E.Accent"], background) >= 4.5, $"{hex} accent text ({(dark ? "dark" : "light")})");
        }
    }

    [Fact]
    public void ContrastMatchesWcag()
    {
        Assert.Equal(21, ThemeService.Contrast(Colors.Black, Colors.White), 1);
        Assert.Equal(1, ThemeService.Contrast(Colors.Red, Colors.Red), 3);
    }

    [Fact]
    public void PresetAccentsAreTheirOwnColors()
    {
        Assert.Equal(ThemeService.EarshotBlue, ThemeService.AccentColor(AccentChoice.Blue));
        Assert.NotEqual(ThemeService.AccentColor(AccentChoice.Teal), ThemeService.AccentColor(AccentChoice.Orange));
    }

    [Fact]
    public void ThePaletteIsFoundHoweverItIsNamed()
    {
        // The app starts with the palette App.xaml names; switching theme must replace that very dictionary.
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // "pack://" is known once WPF registers it, whatever ran first
        var appXaml = File.ReadAllText(Path.Combine(LocalizationTests.RepositoryRoot(), "src", "Earshot.App", "App.xaml"));
        var first = System.Text.RegularExpressions.Regex.Match(appXaml, @"Source=""([^""]*Themes/(Dark|Light)\.xaml)""").Groups[1].Value;
        Assert.True(ThemeService.IsPalette(new Uri(first, UriKind.RelativeOrAbsolute)), first);

        Assert.True(ThemeService.IsPalette(new Uri("pack://application:,,,/earshot-app;component/Themes/Light.xaml")));
        Assert.False(ThemeService.IsPalette(new Uri("pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml")));
        Assert.False(ThemeService.IsPalette(null));
    }
}

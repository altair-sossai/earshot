using System.Globalization;
using System.Windows.Markup;

namespace Earshot.App.Localization;

/// <summary>The languages the app speaks.</summary>
public enum AppLanguage
{
    English,
    Portuguese,
    Spanish,
}

/// <summary>The interface language the user picked: Windows' own, or one of the app's.</summary>
public enum LanguageChoice
{
    System,
    English,
    Portuguese,
    Spanish,
}

/// <summary>
/// The app's texts in English, Portuguese (Brazil) and Spanish. It follows the Windows display language and
/// falls back to English; the Preferences page can pick one, and EARSHOT_LANG=en|pt|es overrides both (tests).
/// Strings live in <see cref="Strings"/>; a missing key shows the key itself (and a test fails).
/// </summary>
public static class Loc
{
    public const string Variable = "EARSHOT_LANG";

    public static AppLanguage Language { get; set; } = Resolve(LanguageChoice.System);

    public static CultureInfo Culture => CultureFor(Language);

    /// <summary>The language to use for a choice: the variable wins, then the choice, then Windows, then English.</summary>
    public static AppLanguage Resolve(LanguageChoice choice) =>
        FromCode(Environment.GetEnvironmentVariable(Variable)) ?? choice switch
        {
            LanguageChoice.English => AppLanguage.English,
            LanguageChoice.Portuguese => AppLanguage.Portuguese,
            LanguageChoice.Spanish => AppLanguage.Spanish,
            _ => FromCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English,
        };

    /// <summary>"pt", "es" or "en" (any other code is not a language of the app).</summary>
    public static AppLanguage? FromCode(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "en" => AppLanguage.English,
        "pt" => AppLanguage.Portuguese,
        "es" => AppLanguage.Spanish,
        _ => null,
    };

    /// <summary>The two-letter code of a language ("en", "pt", "es"), as transcription settings use it.</summary>
    public static string Code(AppLanguage language) => language switch
    {
        AppLanguage.Portuguese => "pt",
        AppLanguage.Spanish => "es",
        _ => "en",
    };

    public static string T(string key)
    {
        if (!Strings.Table.TryGetValue(key, out var text))
        {
            return key;
        }

        var value = Language switch
        {
            AppLanguage.Portuguese => text.Pt,
            AppLanguage.Spanish => text.Es,
            _ => text.En,
        };
        return value.Length > 0 ? value : text.En;
    }

    public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);

    /// <summary>The text of <paramref name="key"/> in the current language when it has one, else null.</summary>
    public static string? Optional(string key) => Strings.Table.ContainsKey(key) && T(key) is { Length: > 0 } text ? text : null;

    /// <summary>Dates and numbers: Windows' own format when it is in that language (pt-PT, es-MX...), else the usual one.</summary>
    private static CultureInfo CultureFor(AppLanguage language)
    {
        var windows = CultureInfo.CurrentCulture;
        if (windows.TwoLetterISOLanguageName == Code(language))
        {
            return windows;
        }

        return CultureInfo.GetCultureInfo(language switch
        {
            AppLanguage.Portuguese => "pt-BR",
            AppLanguage.Spanish => "es-ES",
            _ => "en-US",
        });
    }
}

/// <summary>XAML: <c>Text="{l:T home.title}"</c>; <c>Upper=True</c> for section headers.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public bool Upper { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        Upper ? Loc.T(Key).ToUpper(Loc.Culture) : Loc.T(Key);
}

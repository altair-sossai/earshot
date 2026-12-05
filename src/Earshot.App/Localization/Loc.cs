using System.Globalization;
using System.Windows.Markup;

namespace Earshot.App.Localization;

/// <summary>
/// The app speaks Portuguese on a Portuguese Windows and English otherwise (EARSHOT_LANG=pt|en overrides).
/// Strings live in <see cref="Strings"/>; a missing key shows the key itself (and a test fails).
/// </summary>
public static class Loc
{
    public static bool Portuguese { get; set; } = Environment.GetEnvironmentVariable("EARSHOT_LANG") switch
    {
        "pt" => true,
        "en" => false,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt",
    };

    public static CultureInfo Culture => Portuguese ? CultureInfo.GetCultureInfo("pt-BR") : CultureInfo.GetCultureInfo("en-US");

    public static string T(string key) =>
        Strings.Table.TryGetValue(key, out var text) ? (Portuguese ? text.Pt : text.En) : key;

    public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);
}

/// <summary>XAML: <c>Text="{l:T general.title}"</c>; <c>Upper=True</c> for section headers.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public bool Upper { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        Upper ? Loc.T(Key).ToUpper(Loc.Culture) : Loc.T(Key);
}

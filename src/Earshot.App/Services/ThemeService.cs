using System.Windows;
using System.Windows.Media;
using ControlzEx.Theming;
using Microsoft.Win32;

namespace Earshot.App.Services;

/// <summary>
/// Light or dark and the accent color, following Windows (the app mode and the accent color of Windows' color
/// settings) unless the user picks their own. When following Windows, a change there shows up right away.
/// </summary>
public static class ThemeService
{
    /// <summary>Earshot's own blue, used when Windows has no accent color to offer.</summary>
    public static readonly Color EarshotBlue = Color.FromRgb(0x17, 0x84, 0xB4);

    private static readonly Dictionary<AccentChoice, Color> Presets = new()
    {
        [AccentChoice.Blue] = EarshotBlue,
        [AccentChoice.Teal] = Color.FromRgb(0x00, 0x83, 0x8F),
        [AccentChoice.Green] = Color.FromRgb(0x2E, 0x8B, 0x57),
        [AccentChoice.Purple] = Color.FromRgb(0x7B, 0x4F, 0xC9),
        [AccentChoice.Pink] = Color.FromRgb(0xC2, 0x3B, 0x80),
        [AccentChoice.Red] = Color.FromRgb(0xC7, 0x3E, 0x3A),
        [AccentChoice.Orange] = Color.FromRgb(0xC8, 0x6A, 0x10),
        [AccentChoice.Graphite] = Color.FromRgb(0x5D, 0x6B, 0x7A),
    };

    private static AppPreferences? _current;

    public static bool IsDark(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Dark => true,
        ThemeChoice.Light => false,
        _ => WindowsUsesDarkApps(),
    };

    /// <summary>The accent for a choice: a preset, or Windows' accent color (Earshot blue when it cannot be read).</summary>
    public static Color AccentColor(AccentChoice choice) =>
        choice == AccentChoice.System ? WindowsAccent() ?? EarshotBlue : Presets.GetValueOrDefault(choice, EarshotBlue);

    /// <summary>Applies the preferences, and keeps following Windows' changes for whatever is set to "Same as Windows".</summary>
    public static void Apply(Application app, AppPreferences preferences)
    {
        var dark = IsDark(preferences.Theme);
        var accent = AccentColor(preferences.Accent);
        var theme = ThemeManager.Current.AddTheme(RuntimeThemeGenerator.Current.GenerateRuntimeTheme(dark ? "Dark" : "Light", accent)!);
        ThemeManager.Current.ChangeTheme(app, theme);

        var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/earshot-app;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
        var merged = app.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => IsPalette(d.Source));
        if (old is not null)
        {
            merged[merged.IndexOf(old)] = palette;
        }
        else
        {
            merged.Insert(0, palette);
        }

        foreach (var (key, color) in AccentBrushes(accent, dark))
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            app.Resources[key] = brush;
        }

        Follow(app, preferences);
    }

    /// <summary>
    /// The accent's brushes: the fill of buttons and the selected page (dark enough for its text), the text color on
    /// it, and the accent used as text and icons on the window (lighter on dark, darker on light, to stay readable).
    /// </summary>
    internal static IEnumerable<(string Key, Color Color)> AccentBrushes(Color accent, bool dark)
    {
        // Any accent Windows offers (a pale yellow, a deep navy) stays readable: white text on the fill, and the
        // accent as text on the cards and the window, both at WCAG AA contrast (4.5:1) at least.
        var fill = Readable(accent, Colors.Black, Colors.White);
        var text = dark ? Readable(accent, Colors.White, DarkCard) : Readable(accent, Colors.Black, LightWindow);
        yield return ("E.AccentFill", fill);
        yield return ("E.OnAccent", Colors.White);
        yield return ("E.Accent", text);
    }

    /// <summary>The darkest card / lightest window of the palettes (Dark.xaml E.Card, Light.xaml E.Window).</summary>
    private static readonly Color DarkCard = Color.FromRgb(0x2B, 0x2B, 0x2E);

    private static readonly Color LightWindow = Color.FromRgb(0xF4, 0xF5, 0xF7);

    /// <summary>The color mixed toward <paramref name="toward"/> just enough to reach 4.5:1 against <paramref name="against"/>.</summary>
    private static Color Readable(Color color, Color toward, Color against)
    {
        for (var amount = 0.0; amount <= 1.0; amount += 0.05)
        {
            var candidate = Mix(color, toward, amount);
            if (Contrast(candidate, against) >= 4.5)
            {
                return candidate;
            }
        }

        return toward;
    }

    /// <summary>
    /// Whether a merged dictionary is Earshot's palette: App.xaml names it "Themes/Dark.xaml", a later switch
    /// "pack://.../Themes/Light.xaml" (MahApps' own "Themes/Dark.Blue.xaml" is not).
    /// </summary>
    internal static bool IsPalette(Uri? source) =>
        source?.OriginalString is { } path &&
        (path.EndsWith("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase) || path.EndsWith("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase));

    internal static double Contrast(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Relative luminance (WCAG), 0 = black, 1 = white.</summary>
    internal static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static Color Mix(Color color, Color with, double amount) => Color.FromRgb(
        (byte)Math.Round(color.R + ((with.R - color.R) * amount)),
        (byte)Math.Round(color.G + ((with.G - color.G) * amount)),
        (byte)Math.Round(color.B + ((with.B - color.B) * amount)));

    private static void Follow(Application app, AppPreferences preferences)
    {
        var subscribed = _current is not null;
        _current = preferences;
        if (subscribed)
        {
            return;
        }

        // Windows reports a new app mode or accent color as a "General" or "Color" preference change.
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle &&
                _current is { } current && (current.Theme == ThemeChoice.System || current.Accent == AccentChoice.System))
            {
                app.Dispatcher.BeginInvoke(() => Apply(app, current));
            }
        };
    }

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    /// <summary>Windows' accent color (Settings → Personalization → Colors), when it can be read.</summary>
    internal static Color? WindowsAccent()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        if (key?.GetValue("AccentColor") is int abgr)
        {
            return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }

        if (key?.GetValue("ColorizationColor") is int argb)
        {
            return Color.FromRgb((byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF));
        }

        return null;
    }
}

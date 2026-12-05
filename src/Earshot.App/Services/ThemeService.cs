using System.Windows;
using System.Windows.Media;
using ControlzEx.Theming;
using Microsoft.Win32;

namespace Earshot.App.Services;

/// <summary>Light or dark, following Windows unless the user picks one; Earshot's blue as the accent.</summary>
public static class ThemeService
{
    private static readonly Color Accent = Color.FromRgb(0x17, 0x84, 0xB4);

    public static bool IsDark(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Dark => true,
        ThemeChoice.Light => false,
        _ => WindowsUsesDarkApps(),
    };

    public static void Apply(Application app, ThemeChoice choice)
    {
        var dark = IsDark(choice);
        var theme = ThemeManager.Current.AddTheme(RuntimeThemeGenerator.Current.GenerateRuntimeTheme(dark ? "Dark" : "Light", Accent)!);
        ThemeManager.Current.ChangeTheme(app, theme);

        var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/earshot-app;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
        var merged = app.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains("/Themes/Dark.xaml", StringComparison.Ordinal) == true ||
                                             d.Source?.OriginalString.Contains("/Themes/Light.xaml", StringComparison.Ordinal) == true);
        if (old is not null)
        {
            merged[merged.IndexOf(old)] = palette;
        }
        else
        {
            merged.Insert(0, palette);
        }
    }

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }
}

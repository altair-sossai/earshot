using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>An accent color in the list, with a swatch.</summary>
public sealed record AccentOption(AccentChoice Value, string Label, Brush Swatch)
{
    public override string ToString() => Label; // what a screen reader says for the item
}

/// <summary>"Preferences": how the window looks and speaks, notifications, updates and integrations.</summary>
public sealed partial class PreferencesViewModel : SettingsPage
{
    private readonly AppPreferences _preferences;

    public PreferencesViewModel(SettingsService settings, Notifier notifier, AppPreferences preferences)
        : base(settings, notifier)
    {
        _preferences = preferences;
        Accents = Enum.GetValues<AccentChoice>()
            .Select(a => new AccentOption(a, AccentLabel(a), Swatch(ThemeService.AccentColor(a))))
            .ToList();
    }

    public IReadOnlyList<Choice<LanguageChoice>> Languages { get; } =
    [
        new(LanguageChoice.System, Loc.T("prefs.system")),
        new(LanguageChoice.Portuguese, "Português (Brasil)"),
        new(LanguageChoice.English, "English"),
        new(LanguageChoice.Spanish, "Español"),
    ];

    public IReadOnlyList<Choice<ThemeChoice>> Themes { get; } =
    [
        new(ThemeChoice.System, Loc.T("prefs.system")),
        new(ThemeChoice.Light, Loc.T("prefs.theme.light")),
        new(ThemeChoice.Dark, Loc.T("prefs.theme.dark")),
    ];

    public IReadOnlyList<AccentOption> Accents { get; }

    /// <summary>Raised when the window must reopen to show another language.</summary>
    public event Action? ReopenRequested;

    public LanguageChoice UiLanguage
    {
        get => _preferences.Language;
        set
        {
            if (value == _preferences.Language)
            {
                return;
            }

            _preferences.Language = value;
            _preferences.Save();
            OnPropertyChanged();
            if (Loc.Resolve(value) != Loc.Language)
            {
                ReopenRequested?.Invoke();
            }
        }
    }

    public ThemeChoice Theme
    {
        get => _preferences.Theme;
        set
        {
            _preferences.Theme = value;
            ApplyLook();
            OnPropertyChanged();
        }
    }

    public AccentChoice Accent
    {
        get => _preferences.Accent;
        set
        {
            _preferences.Accent = value;
            ApplyLook();
            OnPropertyChanged();
        }
    }

    public bool Notifications
    {
        get => O.Output.Notifications;
        set => Set(o => o.Output.Notifications = value);
    }

    public bool AutoCheck
    {
        get => O.Updates.AutoCheck;
        set => Set(o => o.Updates.AutoCheck = value);
    }

    public bool AutoInstall
    {
        get => O.Updates.AutoInstall;
        set => Set(o => o.Updates.AutoInstall = value);
    }

    public string OnSessionComplete
    {
        get => O.Output.OnSessionComplete ?? "";
        set => Set(o => o.Output.OnSessionComplete = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public string McpCommand => $"claude mcp add earshot --scope user -- \"{Executables.FindCli() ?? Executables.CliFileName}\" mcp";

    [RelayCommand]
    private void CopyMcp()
    {
        Clipboard.SetText(McpCommand);
        Notifier.Info(Loc.T("prefs.mcp.copied"));
    }

    private void ApplyLook()
    {
        _preferences.Save();
        if (Application.Current is { } app)
        {
            ThemeService.Apply(app, _preferences);
        }
    }

    private static string AccentLabel(AccentChoice accent) => accent switch
    {
        AccentChoice.System => Loc.T("prefs.system"),
        _ => Loc.T("prefs.accent." + accent.ToString().ToLowerInvariant()),
    };

    private static SolidColorBrush Swatch(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

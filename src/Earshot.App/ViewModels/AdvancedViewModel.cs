using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>"Advanced": everything else the configuration file holds, for those who want to fine-tune.</summary>
public sealed partial class AdvancedViewModel : SettingsPage
{
    private readonly AppPreferences _preferences;

    [ObservableProperty]
    private string _newTerm = "";

    public AdvancedViewModel(SettingsService settings, Notifier notifier, AppPreferences preferences)
        : base(settings, notifier)
    {
        _preferences = preferences;
        settings.Reloaded += LoadVocabulary;
        LoadVocabulary();
    }

    public ObservableCollection<string> Vocabulary { get; } = [];

    public IReadOnlyList<Choice<ThemeChoice>> Themes { get; } =
    [
        new(ThemeChoice.System, Loc.T("advanced.theme.system")),
        new(ThemeChoice.Light, Loc.T("advanced.theme.light")),
        new(ThemeChoice.Dark, Loc.T("advanced.theme.dark")),
    ];

    public ThemeChoice Theme
    {
        get => _preferences.Theme;
        set
        {
            _preferences.Theme = value;
            _preferences.Save();
            if (Application.Current is { } app)
            {
                ThemeService.Apply(app, value);
            }

            OnPropertyChanged();
        }
    }

    // ---- Transcription ----

    public string InitialPrompt
    {
        get => O.Transcription.InitialPrompt ?? "";
        set => Set(o => o.Transcription.InitialPrompt = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public bool FilterHallucinations
    {
        get => O.Transcription.FilterHallucinations;
        set => Set(o => o.Transcription.FilterHallucinations = value);
    }

    public bool RemoveEcho
    {
        get => O.Transcription.RemoveEcho;
        set => Set(o => o.Transcription.RemoveEcho = value);
    }

    // ---- Speakers ----

    public string SpeakerLabel
    {
        get => O.Output.SpeakerLabelTemplate;
        set => Set(o => o.Output.SpeakerLabelTemplate = value);
    }

    public string MeLabel
    {
        get => O.Output.MeLabel;
        set => Set(o => o.Output.MeLabel = value);
    }

    public bool DiarizeMicrophone
    {
        get => O.Transcription.DiarizeMicrophone;
        set => Set(o => o.Transcription.DiarizeMicrophone = value);
    }

    public double DiarizationThreshold
    {
        get => O.Transcription.DiarizationThreshold;
        set => Set(o => o.Transcription.DiarizationThreshold = (float)Math.Round(value, 2));
    }

    public double VoiceThreshold
    {
        get => O.Transcription.VoiceThreshold;
        set => Set(o => o.Transcription.VoiceThreshold = (float)Math.Round(value, 2));
    }

    // ---- Detection ----

    public double StartSeconds
    {
        get => O.Trigger.StartSeconds;
        set => Set(o => o.Trigger.StartSeconds = (int)value);
    }

    public double GraceSeconds
    {
        get => O.Trigger.GraceSeconds;
        set => Set(o => o.Trigger.GraceSeconds = (int)value);
    }

    public double MinSessionSeconds
    {
        get => O.Trigger.MinSessionSeconds;
        set => Set(o => o.Trigger.MinSessionSeconds = (int)value);
    }

    public string IgnoredApps
    {
        get => string.Join(", ", O.Trigger.IgnoredApps);
        set => Set(o => o.Trigger.IgnoredApps = Split(value));
    }

    // ---- Retention ----

    public double RetentionDays
    {
        get => O.Retention.Days;
        set => Set(o => o.Retention.Days = (int)value);
    }

    public bool DeleteTranscripts
    {
        get => O.Retention.DeleteTranscripts;
        set => Set(o => o.Retention.DeleteTranscripts = value);
    }

    public bool DeleteAudio
    {
        get => O.Retention.DeleteAudio;
        set => Set(o => o.Retention.DeleteAudio = value);
    }

    // ---- Screenshots ----

    public bool ScreenshotsEnabled
    {
        get => O.Screenshots.Enabled;
        set => Set(o => o.Screenshots.Enabled = value);
    }

    public string ScreenshotHotkey
    {
        get => O.Screenshots.Hotkey;
        set => Set(o => o.Screenshots.Hotkey = value.Trim());
    }

    public bool ScreenshotSound
    {
        get => O.Screenshots.Sound;
        set => Set(o => o.Screenshots.Sound = value);
    }

    // ---- Updates ----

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

    // ---- Integrations ----

    public string OnSessionComplete
    {
        get => O.Output.OnSessionComplete ?? "";
        set => Set(o => o.Output.OnSessionComplete = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public string McpCommand => $"claude mcp add earshot --scope user -- \"{Executables.FindCli() ?? Executables.CliFileName}\" mcp";

    // ---- Actions ----

    [RelayCommand]
    private void AddTerm()
    {
        var term = NewTerm.Trim();
        if (term.Length == 0 || O.Transcription.Vocabulary.Contains(term, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        Set(o => o.Transcription.Vocabulary = [.. o.Transcription.Vocabulary, term], nameof(Vocabulary));
        NewTerm = "";
        LoadVocabulary();
    }

    [RelayCommand]
    private void RemoveTerm(string? term)
    {
        if (term is null)
        {
            return;
        }

        Set(o => o.Transcription.Vocabulary = o.Transcription.Vocabulary.Where(t => !t.Equals(term, StringComparison.OrdinalIgnoreCase)).ToList(), nameof(Vocabulary));
        LoadVocabulary();
    }

    [RelayCommand]
    private void CopyMcp()
    {
        Clipboard.SetText(McpCommand);
        Notifier.Info(Loc.T("advanced.mcp.copied"));
    }

    [RelayCommand]
    private void OpenConfig() => Shell.Open(Settings.Path);

    [RelayCommand]
    private void OpenLogs() => Shell.OpenFolder(EarshotPaths.LogsDir);

    [RelayCommand]
    private void OpenRecordings() => Shell.OpenFolder(Environment.ExpandEnvironmentVariables(O.Output.AudioDir));

    private void LoadVocabulary()
    {
        Vocabulary.Clear();
        foreach (var term in O.Transcription.Vocabulary)
        {
            Vocabulary.Add(term);
        }
    }

    private static List<string> Split(string value) =>
        value.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}

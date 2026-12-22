using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;

namespace Earshot.App.ViewModels;

/// <summary>"Transcription": whether and how meetings become text, and everything that makes the text more accurate.</summary>
public sealed partial class TranscriptionViewModel : SettingsPage, IPageShown
{
    public static IReadOnlyList<Choice<string>> Languages =>
    [
        new("auto", "🌐 " + Loc.T("language.auto")), new("pt", "Português"), new("en", "English"), new("es", "Español"),
        new("fr", "Français"), new("de", "Deutsch"), new("it", "Italiano"), new("ja", "日本語"), new("zh", "中文"),
    ];

    [ObservableProperty]
    private string _newTerm = "";

    public TranscriptionViewModel(SettingsService settings, Notifier notifier)
        : base(settings, notifier)
    {
        settings.Reloaded += LoadVocabulary;
        LoadVocabulary();
    }

    public IReadOnlyList<Choice<string>> LanguageChoices { get; } = Languages;

    public ObservableCollection<string> Vocabulary { get; } = [];

    public bool TranscribeMeetings
    {
        get => O.Transcription.Enabled;
        set
        {
            Set(o => o.Transcription.Enabled = value);
            OnPropertyChanged(nameof(TranscribesWhileRecording));
        }
    }

    public string Language
    {
        get => O.Transcription.Language;
        set => Set(o => o.Transcription.Language = value);
    }

    public bool WhileRecording
    {
        get => O.Transcription.WhileRecording;
        set
        {
            Set(o => o.Transcription.WhileRecording = value);
            OnPropertyChanged(nameof(TranscribesWhileRecording));
        }
    }

    /// <summary>Whether the battery option means anything: meetings are transcribed, and while they are recorded.</summary>
    public bool TranscribesWhileRecording => TranscribeMeetings && WhileRecording;

    public bool WhileRecordingOnBattery
    {
        get => O.Transcription.WhileRecordingOnBattery;
        set => Set(o => o.Transcription.WhileRecordingOnBattery = value);
    }

    public string ModelName => string.IsNullOrWhiteSpace(O.Model.Path) ? O.Model.Name : Path.GetFileName(O.Model.Path);

    public string InitialPrompt
    {
        get => O.Transcription.InitialPrompt ?? "";
        set => Set(o => o.Transcription.InitialPrompt = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public bool UseVad
    {
        get => O.Model.UseVad;
        set => Set(o => o.Model.UseVad = value);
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

    /// <summary>The model may have changed on the "Models" page.</summary>
    public void Refresh() => OnPropertyChanged(nameof(ModelName));

    void IPageShown.OnShown() => Refresh();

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

    private void LoadVocabulary()
    {
        Vocabulary.Clear();
        foreach (var term in O.Transcription.Vocabulary)
        {
            Vocabulary.Add(term);
        }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;

namespace Earshot.App.ViewModels;

/// <summary>First run: the same questions as "earshot config" (the main ones), then the downloads and the recorder.</summary>
public sealed partial class SetupViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly EngineClient _engine;
    private readonly IDialogs _dialogs;

    [ObservableProperty]
    private string _language;

    [ObservableProperty]
    private string _model;

    [ObservableProperty]
    private string _transcriptsDir;

    [ObservableProperty]
    private bool _diarization;

    [ObservableProperty]
    private bool _startWithWindows = true;

    [ObservableProperty]
    private bool _isWorking;

    [ObservableProperty]
    private string? _progressText;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string? _error;

    public SetupViewModel(SettingsService settings, EngineClient engine, IDialogs dialogs)
    {
        _settings = settings;
        _engine = engine;
        _dialogs = dialogs;
        var options = settings.Options;
        _language = Loc.Portuguese && options.Transcription.Language == "auto" ? "pt" : options.Transcription.Language;
        _model = options.Model.Name;
        _transcriptsDir = options.Output.TranscriptsDir;
        _diarization = true;
        Models = ModelCatalog.Models
            .Select(m => new Choice<string>(m.Name, $"{m.Name} · {m.Size}"))
            .ToList();
    }

    public IReadOnlyList<Choice<string>> Languages => GeneralViewModel.Languages;

    public IReadOnlyList<Choice<string>> Models { get; }

    public string ModelDescription => ModelCatalog.Find(Model) is { } m
        ? (Loc.Portuguese && Loc.T("model." + m.Name) is var pt && pt != "model." + m.Name ? pt : m.Description)
        : "";

    /// <summary>Raised when everything is set up and the recorder runs.</summary>
    public event Action? Completed;

    partial void OnModelChanged(string value) => OnPropertyChanged(nameof(ModelDescription));

    [RelayCommand]
    private void ChooseFolder()
    {
        if (_dialogs.PickFolder(Environment.ExpandEnvironmentVariables(TranscriptsDir)) is { } folder)
        {
            TranscriptsDir = folder;
        }
    }

    /// <summary>
    /// Names in the transcripts in the meetings' language ("Eu", "Pessoa 1"...) when they are still the defaults.
    /// </summary>
    internal static void UseLabelsFor(EarshotOptions options, bool portuguese)
    {
        var defaults = new OutputOptions();
        var output = options.Output;
        if (!portuguese || output.MeLabel != defaults.MeLabel || output.OthersLabel != defaults.OthersLabel ||
            output.SpeakerLabelTemplate != defaults.SpeakerLabelTemplate)
        {
            return;
        }

        output.MeLabel = "Eu";
        output.OthersLabel = "Outros";
        output.SpeakerLabelTemplate = "Pessoa {n}";
    }

    [RelayCommand]
    private async Task Finish()
    {
        Error = null;
        var result = _settings.Edit(o =>
        {
            o.Transcription.Language = Language;
            o.Model.Name = Model;
            o.Model.Path = null;
            o.Output.TranscriptsDir = TranscriptsDir;
            o.Transcription.Diarization = Diarization;
            UseLabelsFor(o, Language == "pt" || (Language == "auto" && Loc.Portuguese));
        });
        if (!result.Saved)
        {
            Error = string.Join(" ", result.Errors);
            return;
        }

        IsWorking = true;
        try
        {
            await ModelSetup.DownloadMissingAsync(_settings.Options, new Progress<(string Step, double Value)>(p =>
            {
                ProgressText = p.Step switch
                {
                    "vad" => Loc.T("setup.download.vad"),
                    "diarization" => Loc.T("setup.download.speakers"),
                    _ => Loc.F("setup.download.model", p.Step),
                };
                Progress = p.Value;
            }), CancellationToken.None);

            if (StartWithWindows && _engine.CliPath is { } cli)
            {
                StartupRegistration.Enable(cli);
            }

            ProgressText = Loc.T("general.starting");
            if (!await Task.Run(_engine.Start))
            {
                Error = Loc.T("general.start.failed");
                return;
            }

            Completed?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Error = Loc.F("setup.download.failed", ex.Message);
        }
        finally
        {
            IsWorking = false;
        }
    }
}

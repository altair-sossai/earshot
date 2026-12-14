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
    private readonly DownloadMissing _download;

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

    /// <summary>Downloads what a configuration needs (<see cref="ModelSetup.DownloadMissingAsync"/>, or a test's own).</summary>
    internal delegate Task DownloadMissing(EarshotOptions options, IProgress<(string Step, double Value)>? progress, CancellationToken cancellationToken);

    public SetupViewModel(SettingsService settings, EngineClient engine, IDialogs dialogs)
        : this(settings, engine, dialogs, ModelSetup.DownloadMissingAsync)
    {
    }

    internal SetupViewModel(SettingsService settings, EngineClient engine, IDialogs dialogs, DownloadMissing download)
    {
        _download = download;
        _settings = settings;
        _engine = engine;
        _dialogs = dialogs;
        var options = settings.Options;
        _language = options.Transcription.Language == "auto" && Loc.Language != AppLanguage.English ? Loc.Code(Loc.Language) : options.Transcription.Language;
        _model = options.Model.Name;
        _transcriptsDir = options.Output.TranscriptsDir;
        _diarization = true;
        Models = ModelCatalog.Models
            .Select(m => new Choice<string>(m.Name, $"{m.Name} · {m.Size}"))
            .ToList();
    }

    public IReadOnlyList<Choice<string>> Languages => TranscriptionViewModel.Languages;

    public IReadOnlyList<Choice<string>> Models { get; }

    public string ModelDescription => ModelCatalog.Find(Model) is { } m ? Loc.Optional("model." + m.Name) ?? m.Description : "";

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
    /// Names in the transcripts in the meetings' language ("Eu", "Pessoa 1"; "Yo", "Persona 1"...) when they are
    /// still the defaults (English).
    /// </summary>
    internal static void UseLabelsFor(EarshotOptions options, string language)
    {
        var defaults = new OutputOptions();
        var output = options.Output;
        if (output.MeLabel != defaults.MeLabel || output.OthersLabel != defaults.OthersLabel ||
            output.SpeakerLabelTemplate != defaults.SpeakerLabelTemplate)
        {
            return;
        }

        (output.MeLabel, output.OthersLabel, output.SpeakerLabelTemplate) = language switch
        {
            "pt" => ("Eu", "Outros", "Pessoa {n}"),
            "es" => ("Yo", "Otros", "Persona {n}"),
            _ => (output.MeLabel, output.OthersLabel, output.SpeakerLabelTemplate),
        };
    }

    private void Apply(EarshotOptions o)
    {
        o.Transcription.Language = Language;
        o.Model.Name = Model;
        o.Model.Path = null;
        o.Output.TranscriptsDir = TranscriptsDir;
        o.Transcription.Diarization = Diarization;
        UseLabelsFor(o, Language == "auto" ? Loc.Code(Loc.Language) : Language);
    }

    [RelayCommand]
    private async Task Finish()
    {
        Error = null;
        var (options, errors) = _settings.Preview(Apply);
        if (errors.Count > 0)
        {
            Error = string.Join(" ", errors);
            return;
        }

        IsWorking = true;
        try
        {
            await _download(options, new Progress<(string Step, double Value)>(p =>
            {
                ProgressText = p.Step switch
                {
                    "vad" => Loc.T("setup.download.vad"),
                    "diarization" => Loc.T("setup.download.speakers"),
                    _ => Loc.F("setup.download.model", p.Step),
                };
                Progress = p.Value;
            }), CancellationToken.None);

            // Saved only now: a setup closed or interrupted before this comes back the next time the app opens.
            _settings.Edit(Apply);
            if (StartWithWindows && _engine.CliPath is { } cli)
            {
                StartupRegistration.Enable(cli);
            }

            ProgressText = Loc.T("home.starting");
            if (!await Task.Run(_engine.Start))
            {
                Error = Loc.T("home.start.failed");
                return;
            }

            Completed?.Invoke();
        }
        catch (Exception ex) when (DownloadProblem.Is(ex))
        {
            Error = Loc.F("setup.download.failed", DownloadProblem.Describe(ex));
        }
        finally
        {
            IsWorking = false;
        }
    }
}

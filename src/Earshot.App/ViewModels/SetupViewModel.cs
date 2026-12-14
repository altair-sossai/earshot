using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Agents;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;
using Earshot.Core.TaskDetection;
using Earshot.Core.Transcription;
using MahApps.Metro.IconPacks;

namespace Earshot.App.ViewModels;

/// <summary>An AI assistant the user may have, as a card of the setup.</summary>
public sealed record AssistantChoice(string Id, string Label, string Note, PackIconMaterialKind Icon)
{
    public override string ToString() => Label; // what a screen reader says for the card
}

/// <summary>
/// First run, in three short steps: the languages (the app's and the meetings'), the AI assistant and what is kept. The
/// speech recognition downloads in the background from the first step on. Nothing is saved until everything is ready: a
/// setup closed halfway comes back the next time, and its download continues where it stopped.
/// </summary>
public sealed partial class SetupViewModel : ObservableObject
{
    public const string ChatGpt = "chatgpt";
    public const string Other = "other";
    public const string None = "none";

    private const string ChatGptName = "ChatGPT";
    private const string ChatGptLink = "https://chatgpt.com/?q={prompt}";
    private const int LastStep = 2;

    private readonly SettingsService _settings;
    private readonly EngineClient _engine;
    private readonly IDialogs _dialogs;
    private readonly AppPreferences _preferences;
    private string _language;
    private bool _languageChosen;
    private string _model;
    private string _assistant = None;
    private int _audioDays;
    private bool _keepTranscripts;
    private DownloadProgress _lastProgress;
    private TimeSpan? _left;

    /// <summary>The download under way or done, what it is for, and how to stop it.</summary>
    private (Task Task, string For, CancellationTokenSource Stop)? _download;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack), nameof(NextText), nameof(StepText), nameof(FooterText))]
    private int _step;

    [ObservableProperty]
    private string _transcriptsDir;

    [ObservableProperty]
    private bool _diarization = true;

    [ObservableProperty]
    private bool _summaries;

    [ObservableProperty]
    private bool _startWithWindows = true;

    /// <summary>The last button was pressed: waiting for the download, then starting.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack), nameof(FooterText))]
    private bool _isWorking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FooterText))]
    private bool _isDownloading;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string? _error;

    public SetupViewModel(SettingsService settings, EngineClient engine, IDialogs dialogs, AppPreferences? preferences = null)
    {
        _settings = settings;
        _engine = engine;
        _dialogs = dialogs;
        _preferences = preferences ?? new AppPreferences();
        var options = settings.Options;
        _language = options.Transcription.Language;
        _languageChosen = _language != "auto";
        _model = ModelRecommendation.ForThisComputer();
        _transcriptsDir = options.Output.TranscriptsDir;
        _audioDays = options.Retention.Days;
        _keepTranscripts = !options.Retention.DeleteTranscripts;
        FollowLanguage();
    }

    /// <summary>Raised when everything is set up and the recorder runs.</summary>
    public event Action? Completed;

    /// <summary>Raised when the app's language changed: the texts are read once, so the window shows them again.</summary>
    public event Action? LanguageChanged;

    /// <summary>What did not work at the end without stopping the setup (an assistant not connected); the main window says it.</summary>
    public string? Notice { get; private set; }

    // ---- What tests replace, so nothing is downloaded, saved or read outside their folder ----

    /// <summary>Downloads what a configuration needs.</summary>
    internal Func<EarshotOptions, IProgress<DownloadProgress>?, CancellationToken, Task> Download { get; set; } = ModelSetup.DownloadMissingAsync;

    internal AgentConnector Connector { get; set; } = AgentConnector.ForThisUser();

    internal Func<string, bool> IsAppInstalled { get; set; } = AgentHandoff.IsInstalled;

    internal Action<AppPreferences> SavePreferences { get; set; } = p => p.Save();

    // ---- Steps ----

    public string StepText => Loc.F("setup.step", Step + 1, LastStep + 1);

    public bool CanGoBack => Step > 0 && !IsWorking;

    public string NextText => Step == LastStep ? Loc.T("setup.finish") : Loc.T("setup.next");

    [RelayCommand]
    private void Back()
    {
        if (CanGoBack)
        {
            Error = null;
            Step--;
        }
    }

    /// <summary>The main button: the next step, or on the last one everything that is left.</summary>
    [RelayCommand]
    private async Task Next()
    {
        Error = null;
        if (Step < LastStep)
        {
            _ = DownloadSpeechAsync();
            Step++;
            return;
        }

        await FinishAsync();
    }

    // ---- 1. Languages ----

    public IReadOnlyList<Choice<LanguageChoice>> UiLanguages { get; } =
    [
        new(LanguageChoice.Portuguese, "Português (Brasil)"),
        new(LanguageChoice.English, "English"),
        new(LanguageChoice.Spanish, "Español"),
    ];

    /// <summary>The language of the app. Changing it shows the window in that language at once.</summary>
    public LanguageChoice UiLanguage
    {
        get => Loc.Language switch
        {
            AppLanguage.Portuguese => LanguageChoice.Portuguese,
            AppLanguage.Spanish => LanguageChoice.Spanish,
            _ => LanguageChoice.English,
        };
        set
        {
            if (value == UiLanguage || value == LanguageChoice.System)
            {
                return;
            }

            _preferences.Language = value;
            SavePreferences(_preferences);
            Loc.Language = Loc.Resolve(value);
            FollowLanguage();
            LanguageChanged?.Invoke();
        }
    }

    public static IReadOnlyList<Choice<string>> Languages => TranscriptionViewModel.Languages;

    /// <summary>The language spoken in the meetings: the app's until the user picks one.</summary>
    public string Language
    {
        get => _language;
        set
        {
            // A list that is going away says "nothing".
            if (value is not null && SetProperty(ref _language, value))
            {
                _languageChosen = true;
            }
        }
    }

    /// <summary>
    /// English is what Windows speaks on many computers whose meetings are in another language, so there the language is
    /// detected; an app set to Portuguese or Spanish says more.
    /// </summary>
    private void FollowLanguage()
    {
        if (!_languageChosen)
        {
            _language = Loc.Language == AppLanguage.English ? "auto" : Loc.Code(Loc.Language);
            OnPropertyChanged(nameof(Language));
        }
    }

    public IReadOnlyList<Choice<string>> Models { get; } = ModelCatalog.Models.Select(m => new Choice<string>(m.Name, $"{m.Name} · {m.Size}")).ToList();

    /// <summary>The speech recognition: the one that suits this computer, unless the user picks another ("Advanced").</summary>
    public string Model
    {
        get => _model;
        set
        {
            if (value is not null && SetProperty(ref _model, value))
            {
                OnPropertyChanged(nameof(ModelDescription));
                OnPropertyChanged(nameof(FooterText));
            }
        }
    }

    public string ModelDescription => ModelCatalog.Find(Model) is { } m ? Loc.Optional("model." + m.Name) ?? m.Description : "";

    // ---- 2. The AI assistant ----

    public IReadOnlyList<AssistantChoice> Assistants =>
    [
        new(AgentConnector.Claude, "Claude", Found(AgentConnector.Claude), PackIconMaterialKind.CreationOutline),
        new(AgentConnector.Codex, "Codex", Found(AgentConnector.Codex), PackIconMaterialKind.CodeBraces),
        new(ChatGpt, ChatGptName, Loc.T("setup.assistant.chatgpt"), PackIconMaterialKind.ChatOutline),
        new(Other, Loc.T("setup.assistant.other"), Loc.T("setup.assistant.other.note"), PackIconMaterialKind.DotsHorizontalCircleOutline),
        new(None, Loc.T("setup.assistant.none"), Loc.T("setup.assistant.none.note"), PackIconMaterialKind.MinusCircleOutline),
    ];

    /// <summary>The assistant the user works with. None until chosen: an assistant that can read the meetings is never assumed.</summary>
    public string Assistant
    {
        get => _assistant;
        set
        {
            if (value is not null && SetProperty(ref _assistant, value))
            {
                OnPropertyChanged(nameof(AssistantText));
            }
        }
    }

    /// <summary>What the choice does, said before it is done.</summary>
    public string AssistantText => Assistant switch
    {
        AgentConnector.Claude or AgentConnector.Codex => Loc.F(Connector.IsFound(Assistant) ? "setup.assistant.connects" : "setup.assistant.missing", Name(Assistant)),
        ChatGpt => Loc.T("setup.assistant.chatgpt.does"),
        Other => Loc.T("setup.assistant.other.does"),
        _ => Loc.T("setup.assistant.none.does"),
    };

    public string SummariesText => Loc.T(ModelRecommendation.HasStrongGraphics() ? "setup.summaries.note" : "setup.summaries.note.slow");

    private string Found(string agent) => Loc.T(Connector.IsFound(agent) ? "setup.assistant.found" : "setup.assistant.notfound");

    private static string Name(string agent) => agent == AgentConnector.Claude ? "Claude" : "Codex";

    // ---- 3. What is kept ----

    public static IReadOnlyList<Choice<int>> AudioChoices =>
    [
        new(30, Loc.T("setup.keep.month")),
        new(90, Loc.T("setup.keep.quarter")),
        new(365, Loc.T("setup.keep.year")),
        new(0, Loc.T("setup.keep.forever")),
    ];

    public static IReadOnlyList<Choice<bool>> TranscriptChoices =>
    [
        new(true, Loc.T("setup.keep.forever")),
        new(false, Loc.T("setup.keep.asaudio")),
    ];

    /// <summary>Days the audio is kept; 0 = forever (and then so is everything).</summary>
    public int AudioDays
    {
        get => _audioDays;
        set
        {
            if (SetProperty(ref _audioDays, value))
            {
                OnPropertyChanged(nameof(CanDeleteTranscripts));
                if (value == 0)
                {
                    KeepTranscripts = true;
                }
            }
        }
    }

    public bool KeepTranscripts
    {
        get => _keepTranscripts;
        set => SetProperty(ref _keepTranscripts, value);
    }

    public bool CanDeleteTranscripts => AudioDays > 0;

    [RelayCommand]
    private void ChooseFolder()
    {
        if (_dialogs.PickFolder(Environment.ExpandEnvironmentVariables(TranscriptsDir)) is { } folder)
        {
            TranscriptsDir = folder;
        }
    }

    // ---- The download ----

    /// <summary>The line at the bottom: what will be downloaded, how far it is, or that it is ready.</summary>
    public string FooterText
    {
        get
        {
            if (IsDownloading)
            {
                return DescribeDownload(_lastProgress, _left);
            }

            if (_download is { Task.IsCompletedSuccessfully: true } || ModelSetup.Missing(SpeechOptions()).Count == 0)
            {
                return IsWorking ? Loc.T("home.starting") : Loc.T("setup.download.ready");
            }

            var size = ModelCatalog.Find(Model)?.Size.Replace(".", Loc.Culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);
            return Step == 0 && !IsWorking ? Loc.F("setup.download.will", size) : "";
        }
    }

    internal static string DescribeDownload(DownloadProgress progress, TimeSpan? left) => progress.Total > 0
        ? Loc.F("setup.download.speech", DownloadEstimate.Size(progress.Received), DownloadEstimate.Size(progress.Total)) + (left is { } time ? " · " + DownloadEstimate.Describe(time) : "")
        : progress.Step is "vad" or "diarization" ? Loc.T("setup.download.rest") : Loc.T("setup.download.starting");

    /// <summary>Only what transcribes: the summaries' 3 GB wait for the main window.</summary>
    private EarshotOptions SpeechOptions() => _settings.Preview(o =>
    {
        o.Model.Name = Model;
        o.Model.Path = null;
        o.Transcription.Diarization = Diarization;
        o.Details.Generate = false;
    }).Options;

    /// <summary>
    /// The download of what is chosen now: the one under way when it is for the same choice, else a new one (a choice
    /// changed in the meantime stops the old one). True when everything is there; else <see cref="Error"/> says why.
    /// </summary>
    private async Task<bool> DownloadSpeechAsync()
    {
        var wanted = $"{Model}|{Diarization}";
        if (_download is not { } download || download.For != wanted || download.Task.IsFaulted || download.Task.IsCanceled)
        {
            _download?.Stop.Cancel();
            var stop = new CancellationTokenSource();
            var estimate = new DownloadEstimate();
            _lastProgress = default;
            _left = null;
            Progress = 0;
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (!stop.IsCancellationRequested)
                {
                    _lastProgress = p;
                    _left = p.Total > 0 ? estimate.Add(DateTimeOffset.Now, p.Received, p.Total) : null;
                    Progress = p.Value;
                    OnPropertyChanged(nameof(FooterText));
                }
            });
            download = (StartAsync(SpeechOptions(), progress, stop.Token), wanted, stop);
            _download = download;
            IsDownloading = !download.Task.IsCompleted;
        }

        try
        {
            await download.Task;
        }
        catch (OperationCanceledException) when (download.Stop.IsCancellationRequested)
        {
            return false; // another choice replaced this one
        }
        catch (Exception ex) when (DownloadProblem.Is(ex))
        {
            if (_download?.Stop == download.Stop)
            {
                IsDownloading = false;
                Error = Loc.F("setup.download.failed", DownloadProblem.Describe(ex));
            }

            return false;
        }

        if (_download?.Stop != download.Stop)
        {
            return false;
        }

        IsDownloading = false;
        OnPropertyChanged(nameof(FooterText));
        return true;
    }

    /// <summary>An error thrown before the first wait is the task's, like any other.</summary>
    private async Task StartAsync(EarshotOptions options, IProgress<DownloadProgress> progress, CancellationToken cancellationToken) =>
        await Download(options, progress, cancellationToken);

    // ---- The end ----

    private async Task FinishAsync()
    {
        var (_, errors) = _settings.Preview(Apply);
        if (errors.Count > 0)
        {
            Error = string.Join(" ", errors);
            return;
        }

        IsWorking = true;
        try
        {
            if (!await DownloadSpeechAsync())
            {
                return;
            }

            // Saved only now: a setup closed or interrupted before this comes back the next time the app opens.
            _settings.Edit(Apply);
            if (StartWithWindows && _engine.CliPath is { } cli)
            {
                StartupRegistration.Enable(cli);
            }

            if (!await Task.Run(_engine.Start))
            {
                Error = Loc.T("home.start.failed");
                return;
            }

            await ConnectAssistantAsync();
            Completed?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the settings: {ex.Message}");
            Error = Loc.T("setup.save.failed");
        }
        finally
        {
            IsWorking = false;
        }
    }

    /// <summary>
    /// Claude or Codex can search the meetings from now on. Not working is not a reason to stop: the AI page connects it
    /// later (the step already said so about one that is not on this computer).
    /// </summary>
    private async Task ConnectAssistantAsync()
    {
        if (Assistant is AgentConnector.Claude or AgentConnector.Codex && Connector.IsFound(Assistant) && !await AgentLink.ConnectAsync(_engine, Assistant))
        {
            Notice = Loc.F("setup.assistant.later", Name(Assistant));
        }
    }

    private void Apply(EarshotOptions o)
    {
        o.Transcription.Language = Language;
        o.Transcription.Diarization = Diarization;
        o.Model.Name = Model;
        o.Model.Path = null;
        o.Output.TranscriptsDir = TranscriptsDir;
        o.Details.Generate = Summaries;
        o.Retention.Days = AudioDays;
        o.Retention.DeleteAudio = true;
        o.Retention.DeleteTranscriptAudio = true;
        o.Retention.DeleteTranscripts = AudioDays > 0 && !KeepTranscripts;
        UseLabelsFor(o, Language == "auto" ? Loc.Code(Loc.Language) : Language);
        UseAssistant(o.TaskDetection, Assistant, IsAppInstalled);
    }

    /// <summary>
    /// The buttons of the tasks found in meetings (off until the user turns them on): the assistant chosen first, and
    /// only the apps that are on this computer.
    /// </summary>
    internal static void UseAssistant(TaskDetectionOptions tasks, string assistant, Func<string, bool> isInstalled)
    {
        if (assistant == None)
        {
            return;
        }

        tasks.ShowClaude = assistant == AgentConnector.Claude || (assistant != Other && isInstalled(AgentConnector.Claude));
        tasks.ShowCodex = assistant == AgentConnector.Codex || (assistant != Other && isInstalled(AgentConnector.Codex));
        if (assistant == ChatGpt)
        {
            if (tasks.FindTool(ChatGptName) is null)
            {
                tasks.Tools.Add(new TaskTool { Name = ChatGptName, Link = ChatGptLink });
            }

            tasks.Target = ChatGptName;
        }
        else if (assistant != Other)
        {
            tasks.Target = assistant;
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
}

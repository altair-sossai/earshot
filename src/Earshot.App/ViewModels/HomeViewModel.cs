using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;

namespace Earshot.App.ViewModels;

/// <summary>One meeting waiting for, or going through, transcription.</summary>
public sealed record QueueItem(string Title, string Detail, double Progress, bool IsActive);

/// <summary>
/// "Home": what Earshot is doing right now (with the controls that act on it: pause, discard, start), the
/// meetings being transcribed, and the latest transcripts. No settings: those live on their own pages.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject, IPageShown
{
    private const int RecentCount = 5;

    private readonly SettingsService _settings;
    private readonly Notifier _notifier;
    private readonly StatusMonitor _monitor;
    private readonly IDialogs _dialogs;
    private string? _recentFor;

    [ObservableProperty]
    private string _stateTitle = "";

    [ObservableProperty]
    private string _stateDetail = "";

    [ObservableProperty]
    private EngineKind _kind;

    [ObservableProperty]
    private double _micLevel;

    [ObservableProperty]
    private double _systemLevel;

    [ObservableProperty]
    private int _failedCount;

    [ObservableProperty]
    private string? _lastTranscript;

    public HomeViewModel(SettingsService settings, Notifier notifier, StatusMonitor monitor, IDialogs dialogs)
    {
        _settings = settings;
        _notifier = notifier;
        _monitor = monitor;
        _dialogs = dialogs;
        monitor.Updated += Refresh;
        settings.Reloaded += () => _ = LoadRecentAsync();
        Refresh();
    }

    public ObservableCollection<QueueItem> Queue { get; } = [];

    public ObservableCollection<MeetingItem> Recent { get; } = [];

    public bool IsRecording => Kind == EngineKind.Recording;

    public bool IsPaused => Kind == EngineKind.Paused;

    public bool IsStopped => Kind == EngineKind.Stopped;

    public bool CanPause => Kind is EngineKind.Listening or EngineKind.Recording or EngineKind.Working;

    public bool HasFailed => FailedCount > 0;

    public bool HasQueue => Queue.Count > 0;

    public bool HasRecent => Recent.Count > 0;

    public string FailedText => Loc.F("home.failed", FailedCount);

    private string TranscriptsDir => _settings.Options.Output.ExpandedTranscriptsDir;

    [RelayCommand]
    private void Pause() => _monitor.Engine.Pause(TimeSpan.FromHours(1));

    [RelayCommand]
    private void Resume() => _monitor.Engine.Resume();

    [RelayCommand]
    private async Task Skip()
    {
        if (await _dialogs.ConfirmAsync(Loc.T("home.skip.title"), Loc.T("home.skip.message"), Loc.T("home.skip.yes")))
        {
            _monitor.Engine.Skip();
        }
    }

    [RelayCommand]
    private async Task Start()
    {
        _notifier.Info(Loc.T("home.starting"));
        var started = await Task.Run(_monitor.Engine.Start);
        if (!started)
        {
            _notifier.Error(Loc.T("home.start.failed"));
        }

        _monitor.Refresh();
    }

    [RelayCommand]
    private void Retry()
    {
        _monitor.Engine.RetryFailed();
        _notifier.Info(Loc.T("home.retrying"));
    }

    [RelayCommand]
    private void OpenLastTranscript()
    {
        if (LastTranscript is { } path && File.Exists(path))
        {
            Shell.Open(path);
        }
    }

    [RelayCommand]
    private void OpenTranscriptsFolder() => Shell.OpenFolder(TranscriptsDir);

    void IPageShown.OnShown() => _ = LoadRecentAsync();

    /// <summary>The latest transcripts, newest first.</summary>
    public async Task LoadRecentAsync()
    {
        var dir = TranscriptsDir;
        try
        {
            var meetings = await Task.Run(() => TranscriptLibrary.List(dir, MeetingsViewModel.WithDetails(new MeetingFilter(Limit: RecentCount), _settings.Options)));
            Recent.Clear();
            foreach (var meeting in meetings)
            {
                Recent.Add(new MeetingItem(meeting, [], 0, _settings.Options.Output.AppNames));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Recent.Clear();
        }

        OnPropertyChanged(nameof(HasRecent));
    }

    private void Refresh()
    {
        var status = _monitor.Status;
        Kind = _monitor.Kind;
        MicLevel = status?.MicLevel ?? 0;
        SystemLevel = status?.SystemLevel ?? 0;
        FailedCount = status?.Failed?.Count ?? 0;
        LastTranscript = status?.LastTranscript ?? RecentTranscripts.Latest(TranscriptsDir);
        (StateTitle, StateDetail) = Describe(Kind, status, Kind == EngineKind.Starting && IsDownloadingModel(_settings.Options));
        UpdateQueue(status);
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(IsStopped));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(HasFailed));
        OnPropertyChanged(nameof(FailedText));

        // A new transcript: show it in the list.
        if (LastTranscript != _recentFor)
        {
            _recentFor = LastTranscript;
            _ = LoadRecentAsync();
        }
    }

    private void UpdateQueue(StatusSnapshot? status)
    {
        var items = (status?.Queue ?? []).Select((q, i) => new QueueItem(
            $"{q.StartedAt.ToString("g", Loc.Culture)} · {AppNames.Display(q.App, status!.AppNames)}",
            Phase(q.Phase) + (q.Remaining(DateTimeOffset.Now) is { } left ? " · " + Loc.F("home.left", Durations.Short(left)) : ""),
            q.Phase == TranscriptionPhase.Waiting ? 0 : new TranscriptionProgress(q.Phase, q.Progress, q.Step, q.Steps).Overall,
            i == 0 && q.Phase != TranscriptionPhase.Waiting)).ToList();
        if (items.SequenceEqual(Queue))
        {
            return;
        }

        Queue.Clear();
        foreach (var item in items)
        {
            Queue.Add(item);
        }

        OnPropertyChanged(nameof(HasQueue));
    }

    /// <summary>The recorder downloads the speech recognition before anything else when it is missing.</summary>
    private static bool IsDownloadingModel(EarshotOptions options) =>
        options.Transcription.Enabled && ModelRequirements.IsMissing(options, RequiredModel.Whisper);

    internal static (string Title, string Detail) Describe(EngineKind kind, StatusSnapshot? status, bool downloading = false) => kind switch
    {
        EngineKind.Stopped => (Loc.T("state.stopped"), Loc.T("state.stopped.detail")),
        EngineKind.Starting => (Loc.T("state.starting"), downloading ? Loc.T("state.starting.download") : ""),
        EngineKind.Recording => (Loc.F("state.recording", status!.CurrentApp is { } app ? AppNames.Display(app, status.AppNames) : "?"), Durations.Short(status.RecordingElapsed)),
        EngineKind.Paused => (Loc.T("state.paused"), status?.PausedUntil is { } until ? Loc.F("state.paused.until", until.ToString("t", Loc.Culture)) : ""),
        EngineKind.Working => (Loc.T("state.working"), Loc.F("state.working.detail", status!.QueueLength)),
        _ => (Loc.T("state.listening"), status?.Mode == TriggerMode.Continuous ? Loc.T("state.listening.continuous") : Loc.T("state.listening.detail")),
    };

    private static string Phase(TranscriptionPhase phase) => phase switch
    {
        TranscriptionPhase.Waiting => Loc.T("phase.waiting"),
        TranscriptionPhase.Transcribing => Loc.T("phase.transcribing"),
        TranscriptionPhase.Diarizing => Loc.T("phase.diarizing"),
        _ => Loc.T("phase.saving"),
    };
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>One meeting waiting for, or going through, transcription.</summary>
public sealed record QueueItem(string Title, string Detail, double Progress, bool IsActive);

/// <summary>"General": what Earshot is doing now, and the settings most people change.</summary>
public sealed partial class GeneralViewModel : SettingsPage
{
    public static readonly IReadOnlyList<Choice<string>> Languages =
    [
        new("auto", "🌐 " + Loc.T("language.auto")), new("pt", "Português"), new("en", "English"), new("es", "Español"),
        new("fr", "Français"), new("de", "Deutsch"), new("it", "Italiano"), new("ja", "日本語"), new("zh", "中文"),
    ];

    private readonly StatusMonitor _monitor;
    private readonly IDialogs _dialogs;
    private bool _startWithWindows;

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

    public GeneralViewModel(SettingsService settings, Notifier notifier, StatusMonitor monitor, IDialogs dialogs)
        : base(settings, notifier)
    {
        _monitor = monitor;
        _dialogs = dialogs;
        _startWithWindows = StartupRegistration.IsEnabled;
        Microphones = [new Choice<string?>(null, Loc.T("general.mic.default")), .. SafeInputs().Select(d => new Choice<string?>(d.Name, d.Name))];
        monitor.Updated += Refresh;
        Refresh();
    }

    public ObservableCollection<QueueItem> Queue { get; } = [];

    public IReadOnlyList<Choice<TriggerMode>> TriggerModes { get; } =
    [
        new(TriggerMode.MicActivity, Loc.T("general.trigger.mic")),
        new(TriggerMode.Continuous, Loc.T("general.trigger.continuous")),
    ];

    public IReadOnlyList<Choice<string>> AudioChoices { get; } =
    [
        new("meeting", Loc.T("general.audio.meeting")),
        new("tracks", Loc.T("general.audio.tracks")),
        new("all", Loc.T("general.audio.all")),
        new("none", Loc.T("general.audio.none")),
    ];

    public IReadOnlyList<Choice<string?>> Microphones { get; }

    public bool IsRecording => Kind == EngineKind.Recording;

    public bool IsPaused => Kind == EngineKind.Paused;

    public bool IsStopped => Kind == EngineKind.Stopped;

    public bool CanPause => Kind is EngineKind.Listening or EngineKind.Recording or EngineKind.Working;

    public bool HasFailed => FailedCount > 0;

    public bool HasQueue => Queue.Count > 0;

    public string FailedText => Loc.F("general.failed", FailedCount);

    public bool CliAvailable => _monitor.Engine.CliPath is not null;

    // ---- Settings ----

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (_monitor.Engine.CliPath is not { } cli)
            {
                return;
            }

            if (value)
            {
                StartupRegistration.Enable(cli);
            }
            else
            {
                StartupRegistration.Disable();
            }

            _startWithWindows = StartupRegistration.IsEnabled;
            OnPropertyChanged();
        }
    }

    public TriggerMode TriggerMode
    {
        get => O.Trigger.Mode;
        set => Set(o => o.Trigger.Mode = value);
    }

    public string? Microphone
    {
        get => O.Audio.MicDevice;
        set => Set(o => o.Audio.MicDevice = value);
    }

    public bool CaptureSystemAudio
    {
        get => O.Audio.CaptureSystemAudio;
        set => Set(o => o.Audio.CaptureSystemAudio = value);
    }

    public bool TranscribeMeetings
    {
        get => O.Transcription.Enabled;
        set => Set(o => o.Transcription.Enabled = value);
    }

    public string Language
    {
        get => O.Transcription.Language;
        set => Set(o => o.Transcription.Language = value);
    }

    public bool WhileRecording
    {
        get => O.Transcription.WhileRecording;
        set => Set(o => o.Transcription.WhileRecording = value);
    }

    public bool Diarization
    {
        get => O.Transcription.Diarization;
        set
        {
            Set(o => o.Transcription.Diarization = value);
            if (value)
            {
                ModelsNeeded?.Invoke();
            }
        }
    }

    public double Speakers
    {
        get => O.Transcription.Speakers;
        set => Set(o => o.Transcription.Speakers = (int)Math.Round(value));
    }

    public string TranscriptsDir
    {
        get => O.Output.TranscriptsDir;
        set => Set(o => o.Output.TranscriptsDir = value);
    }

    public bool KeepAudio
    {
        get => O.Audio.KeepAudio;
        set => Set(o => o.Audio.KeepAudio = value);
    }

    public string TranscriptAudio
    {
        get => O.Output.TranscriptAudio.Count switch
        {
            0 => "none",
            3 => "all",
            1 when O.Output.TranscriptAudio[0] == TranscriptAudioKinds.Meeting => "meeting",
            _ => "tracks",
        };
        set => Set(o => o.Output.TranscriptAudio = value switch
        {
            "none" => [],
            "all" => [.. TranscriptAudioKinds.All],
            "tracks" => [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others],
            _ => [TranscriptAudioKinds.Meeting],
        });
    }

    public bool Notifications
    {
        get => O.Output.Notifications;
        set => Set(o => o.Output.Notifications = value);
    }

    /// <summary>Raised when a change needs models that may not be downloaded yet.</summary>
    public event Action? ModelsNeeded;

    // ---- Actions ----

    [RelayCommand]
    private void Pause() => _monitor.Engine.Pause(TimeSpan.FromHours(1));

    [RelayCommand]
    private void Resume() => _monitor.Engine.Resume();

    [RelayCommand]
    private async Task Skip()
    {
        if (await _dialogs.ConfirmAsync(Loc.T("general.skip.title"), Loc.T("general.skip.message"), Loc.T("general.skip.yes")))
        {
            _monitor.Engine.Skip();
        }
    }

    [RelayCommand]
    private async Task Start()
    {
        Notifier.Info(Loc.T("general.starting"));
        var started = await Task.Run(_monitor.Engine.Start);
        if (!started)
        {
            Notifier.Error(Loc.T("general.start.failed"));
        }

        _monitor.Refresh();
    }

    [RelayCommand]
    private async Task Stop()
    {
        if (!await _dialogs.ConfirmAsync(Loc.T("general.stop.title"), Loc.T("general.stop.message"), Loc.T("general.stop.yes")))
        {
            return;
        }

        await Task.Run(_monitor.Engine.Stop);
        _monitor.Refresh();
    }

    [RelayCommand]
    private void Retry()
    {
        _monitor.Engine.RetryFailed();
        Notifier.Info(Loc.T("general.retrying"));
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
    private void OpenTranscriptsFolder() => Shell.OpenFolder(Environment.ExpandEnvironmentVariables(O.Output.TranscriptsDir));

    [RelayCommand]
    private void ChooseTranscriptsDir()
    {
        if (_dialogs.PickFolder(Environment.ExpandEnvironmentVariables(O.Output.TranscriptsDir)) is { } folder)
        {
            TranscriptsDir = folder;
        }
    }

    private void Refresh()
    {
        var status = _monitor.Status;
        Kind = _monitor.Kind;
        MicLevel = status?.MicLevel ?? 0;
        SystemLevel = status?.SystemLevel ?? 0;
        FailedCount = status?.Failed?.Count ?? 0;
        LastTranscript = status?.LastTranscript ?? RecentTranscripts.Latest(Environment.ExpandEnvironmentVariables(O.Output.TranscriptsDir));
        (StateTitle, StateDetail) = Describe(Kind, status);
        UpdateQueue(status);
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(IsStopped));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(HasFailed));
        OnPropertyChanged(nameof(FailedText));
    }

    private void UpdateQueue(StatusSnapshot? status)
    {
        var items = (status?.Queue ?? []).Select((q, i) => new QueueItem(
            $"{q.StartedAt.ToString("g", Loc.Culture)} · {q.App}",
            Phase(q.Phase) + (q.Remaining(DateTimeOffset.Now) is { } left ? " · " + Loc.F("general.left", Format(left)) : ""),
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

    internal static (string Title, string Detail) Describe(EngineKind kind, StatusSnapshot? status) => kind switch
    {
        EngineKind.Stopped => (Loc.T("state.stopped"), Loc.T("state.stopped.detail")),
        EngineKind.Starting => (Loc.T("state.starting"), ""),
        EngineKind.Recording => (Loc.F("state.recording", status!.CurrentApp ?? "?"), Format(status.RecordingElapsed)),
        EngineKind.Paused => (Loc.T("state.paused"), status?.PausedUntil is { } until ? Loc.F("state.paused.until", until.ToString("t", Loc.Culture)) : ""),
        EngineKind.Working => (Loc.T("state.working"), Loc.F("state.working.detail", status!.QueueLength)),
        _ => (Loc.T("state.listening"), status?.Mode == TriggerMode.Continuous ? Loc.T("state.listening.continuous") : Loc.T("state.listening.detail")),
    };

    internal static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes:00}:{time.Seconds:00}";

    private static string Phase(TranscriptionPhase phase) => phase switch
    {
        TranscriptionPhase.Waiting => Loc.T("phase.waiting"),
        TranscriptionPhase.Transcribing => Loc.T("phase.transcribing"),
        TranscriptionPhase.Diarizing => Loc.T("phase.diarizing"),
        _ => Loc.T("phase.saving"),
    };

    private static IReadOnlyList<AudioDeviceInfo> SafeInputs()
    {
        try
        {
            return AudioDevices.List().Where(d => d.IsInput).ToList();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return [];
        }
    }
}

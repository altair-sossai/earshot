using System.Runtime.CompilerServices;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;

namespace Earshot.App.ViewModels;

/// <summary>An option of a list (combo box): the value saved and the text shown.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>How the recorder is doing, as the dot in the footer and the status card show it.</summary>
public enum EngineKind
{
    Stopped,
    Starting,
    Listening,
    Recording,
    Working,
    Paused,
}

/// <summary>Reads what the recorder publishes, twice a second, for every page.</summary>
public sealed partial class StatusMonitor : ObservableObject
{
    private readonly EngineClient _engine;
    private readonly DispatcherTimer? _timer;

    [ObservableProperty]
    private StatusSnapshot? _status;

    [ObservableProperty]
    private bool _running;

    public StatusMonitor(EngineClient engine, bool poll = true)
    {
        _engine = engine;
        if (poll)
        {
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
            _timer.Start();
        }
    }

    public EngineClient Engine => _engine;

    /// <summary>Raised after each reading.</summary>
    public event Action? Updated;

    public EngineKind Kind => Describe(Running, Status);

    public void Refresh()
    {
        Running = _engine.IsRunning;
        Status = Running ? _engine.Status() : null;
        OnPropertyChanged(nameof(Kind));
        Updated?.Invoke();
    }

    public static EngineKind Describe(bool running, StatusSnapshot? status) => (running, status) switch
    {
        (false, _) => EngineKind.Stopped,
        (true, null) => EngineKind.Starting,
        (true, { State: EngineState.Recording }) => EngineKind.Recording,
        (true, { PausedUntil: not null }) or (true, { State: EngineState.Paused }) => EngineKind.Paused,
        (true, { TranscribingSession: not null }) or (true, { QueueLength: > 0 }) => EngineKind.Working,
        _ => EngineKind.Listening,
    };
}

/// <summary>Messages at the bottom of the window ("Saved", errors) and the "restart needed" banner.</summary>
public sealed partial class Notifier : ObservableObject
{
    private readonly DispatcherTimer _hide;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private bool _restartPending;

    public Notifier()
    {
        _hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _hide.Tick += (_, _) =>
        {
            _hide.Stop();
            Message = null;
        };
    }

    public void Info(string message) => Show(message, error: false);

    public void Error(string message) => Show(message, error: true);

    private void Show(string message, bool error)
    {
        Message = message;
        IsError = error;
        _hide.Stop();
        _hide.Start();
    }
}

/// <summary>A page that brings itself up to date each time it is opened.</summary>
public interface IPageShown
{
    void OnShown();
}

/// <summary>A page of settings: each change is checked and saved right away, like "earshot config set".</summary>
public abstract class SettingsPage : ObservableObject
{
    protected SettingsPage(SettingsService settings, Notifier notifier)
    {
        Settings = settings;
        Notifier = notifier;
        settings.Reloaded += () => OnPropertyChanged(string.Empty);
    }

    protected SettingsService Settings { get; }

    protected internal Notifier Notifier { get; }

    protected internal EarshotOptions O => Settings.Options;

    /// <summary>Saves a change; an invalid value is undone and explained.</summary>
    protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
    {
        Save(edit);
        OnPropertyChanged(property);
    }

    /// <summary>Like <see cref="Set"/>, for a part of the page that says itself what changed.</summary>
    protected internal void Save(Action<EarshotOptions> edit)
    {
        var result = Settings.Edit(edit);
        if (!result.Saved)
        {
            Notifier.Error(Loc.T("settings.invalid") + " " + string.Join(" ", result.Errors));
        }
        else if (result.NeedsRestart)
        {
            Notifier.RestartPending = true;
        }
    }
}

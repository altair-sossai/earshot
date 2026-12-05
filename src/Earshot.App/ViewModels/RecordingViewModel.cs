using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>"Recording": when a recording starts and ends, what is recorded, and screenshots during a meeting.</summary>
public sealed class RecordingViewModel : SettingsPage
{
    private readonly EngineClient _engine;
    private bool _startWithWindows;

    public RecordingViewModel(SettingsService settings, Notifier notifier, EngineClient engine)
        : base(settings, notifier)
    {
        _engine = engine;
        _startWithWindows = StartupRegistration.IsEnabled;
        Microphones = [new Choice<string?>(null, Loc.T("recording.mic.default")), .. SafeInputs().Select(d => new Choice<string?>(d.Name, d.Name))];
    }

    public IReadOnlyList<Choice<TriggerMode>> TriggerModes { get; } =
    [
        new(TriggerMode.MicActivity, Loc.T("recording.trigger.mic")),
        new(TriggerMode.Continuous, Loc.T("recording.trigger.continuous")),
    ];

    public IReadOnlyList<Choice<string?>> Microphones { get; }

    public bool CliAvailable => _engine.CliPath is not null;

    // ---- When to record ----

    /// <summary>The same Run entry and command as "earshot startup enable" (the recorder in the background).</summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (_engine.CliPath is not { } cli)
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

    // ---- What to record ----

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

    internal static List<string> Split(string value) =>
        value.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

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

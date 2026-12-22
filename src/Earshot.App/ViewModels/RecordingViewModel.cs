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
        var inputs = SafeInputs();
        Microphones = [new Choice<string?>(null, Loc.T("recording.mic.default")), .. inputs.Select(d => new Choice<string?>(d.Name, d.Name))];

        // A microphone set by id or part of its name ("earshot config set Audio.MicDevice jabra") shows as the device
        // it picks; one that is not connected stays in the list, marked, instead of looking like the default.
        _configuredMic = O.Audio.MicDevice is { Length: > 0 } mic
            ? inputs.FirstOrDefault(d => d.Id.Equals(mic, StringComparison.OrdinalIgnoreCase) || d.Name.Contains(mic, StringComparison.OrdinalIgnoreCase))?.Name ?? mic
            : null;
        if (_configuredMic is not null && !Microphones.Any(c => c.Value == _configuredMic))
        {
            Microphones = [.. Microphones, new Choice<string?>(_configuredMic, Loc.F("recording.mic.missing", _configuredMic))];
        }
    }

    private readonly string? _configuredMic;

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

    public bool CutAfterRelease
    {
        get => O.Trigger.CutAfterRelease;
        set => Set(o => o.Trigger.CutAfterRelease = value);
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
        // Set by part of a name: the device in the list it picks.
        get => O.Audio.MicDevice is { Length: > 0 } mic && !Microphones.Any(m => m.Value == mic) ? _configuredMic : O.Audio.MicDevice;
        set => Set(o => o.Audio.MicDevice = value);
    }

    public bool CaptureSystemAudio
    {
        get => O.Audio.CaptureSystemAudio;
        set => Set(o => o.Audio.CaptureSystemAudio = value);
    }

    public bool FollowAppOutput
    {
        get => O.Audio.FollowAppOutput;
        set => Set(o => o.Audio.FollowAppOutput = value);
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

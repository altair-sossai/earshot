namespace Earshot.Core.Detection;

public enum MicActivityEvent
{
    None,
    Started,
    Ended,

    /// <summary>The app that started the session let go of the mic while another one holds it: a new meeting.</summary>
    Switched,
}

/// <summary>
/// Turns periodic microphone-usage snapshots into session start/end events, applying the
/// ignore/only filters and a grace period so short mic drops (mute, device switch) do not
/// split a meeting in two, and an optional start delay so a mic test does not start one.
/// Pure logic: no I/O, easy to test.
/// </summary>
public sealed class MicActivityTracker
{
    private IReadOnlyList<string> _ignored = [];
    private IReadOnlyList<string> _only = [];
    private TimeSpan _grace;
    private TimeSpan _start;
    private readonly string? _ownExecutable;
    private DateTimeOffset? _firstSeen;
    private DateTimeOffset? _lastSeen;
    private DateTimeOffset? _currentLastSeen;

    /// <summary>
    /// How long the app must make sound only on another of the outputs it plays on before the recording moves
    /// there: a notification on the speakers during a quiet moment of the call does not move it.
    /// </summary>
    internal static readonly TimeSpan OutputSettle = TimeSpan.FromSeconds(5);

    private string? _outputCandidate;
    private DateTimeOffset _outputCandidateSince;

    /// <param name="start">How long an app must hold the microphone before a session starts (zero = right away).</param>
    public MicActivityTracker(IEnumerable<string> ignoredApps, IEnumerable<string> onlyApps, TimeSpan grace, string? ownExecutable, TimeSpan start = default)
    {
        Configure(ignoredApps, onlyApps, grace, start);
        _ownExecutable = ownExecutable;
    }

    /// <summary>Changes the filters, the grace period and the start delay (configuration reloaded while running).</summary>
    public void Configure(IEnumerable<string> ignoredApps, IEnumerable<string> onlyApps, TimeSpan grace, TimeSpan start = default)
    {
        _ignored = ignoredApps.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
        _only = onlyApps.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
        _grace = grace;
        _start = start;
    }

    public bool IsActive { get; private set; }

    /// <summary>The application that started the current session.</summary>
    public string? CurrentApp { get; private set; }

    /// <summary>The application that started the current session, as last seen (to read its window titles).</summary>
    public MicUsage? CurrentUsage { get; private set; }

    /// <summary>The microphone that application captures from, when known (kept up to date while it is seen).</summary>
    public string? CurrentDeviceId { get; private set; }

    /// <summary>
    /// The output that application plays the other participants on, when known (kept up to date while it is seen;
    /// the last one is kept while the app plays nowhere).
    /// </summary>
    public string? CurrentOutputDeviceId { get; private set; }

    /// <summary>
    /// When the microphone was last held before <see cref="MicActivityEvent.Ended"/>: set with that event, null
    /// otherwise. The meeting ended there, not a grace period later.
    /// </summary>
    public DateTimeOffset? ReleasedAt { get; private set; }

    public bool IsRelevant(MicUsage usage)
    {
        if (_ownExecutable is not null && usage.ExecutablePath is { } path &&
            string.Equals(path, _ownExecutable, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (_ignored.Any(ignored => Matches(usage, ignored)))
        {
            return false;
        }

        return _only.Count == 0 || _only.Any(only => Matches(usage, only));
    }

    public MicActivityEvent Update(DateTimeOffset now, IReadOnlyList<MicUsage> active)
    {
        ReleasedAt = null;
        var relevant = active.Where(IsRelevant).ToList();

        if (relevant.Count > 0)
        {
            _lastSeen = now;
            if (!IsActive)
            {
                _firstSeen ??= now;
                if (now - _firstSeen < _start)
                {
                    return MicActivityEvent.None;
                }

                _firstSeen = null;
                IsActive = true;
                Follow(relevant, now);
                return MicActivityEvent.Started;
            }

            if (relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } current)
            {
                _currentLastSeen = now;
                CurrentUsage = current[0];

                // The app may move to another microphone mid-meeting (chosen in its settings, headset connected).
                if (current.Select(u => u.DeviceId).FirstOrDefault(id => id is not null) is { } deviceId)
                {
                    CurrentDeviceId = deviceId;
                }

                // And to another output (speakers to headset).
                CurrentOutputDeviceId = PickOutput(current, CurrentOutputDeviceId, now);

                return MicActivityEvent.None;
            }

            // Only other apps hold the mic. Within the grace period it may still be a mic drop of the
            // current app; after it, the user left that meeting and joined another one.
            if (_currentLastSeen is { } currentLastSeen && now - currentLastSeen >= _grace)
            {
                Follow(relevant, now);
                return MicActivityEvent.Switched;
            }

            return MicActivityEvent.None;
        }

        _firstSeen = null; // released before the start delay: a mic test, not a meeting
        if (IsActive && _lastSeen is { } lastSeen && now - lastSeen >= _grace)
        {
            ReleasedAt = lastSeen;
            IsActive = false;
            CurrentApp = null;
            CurrentUsage = null;
            CurrentDeviceId = null;
            CurrentOutputDeviceId = null;
            _outputCandidate = null;
            _lastSeen = null;
            _currentLastSeen = null;
            return MicActivityEvent.Ended;
        }

        return MicActivityEvent.None;
    }

    private void Follow(IReadOnlyList<MicUsage> relevant, DateTimeOffset now)
    {
        CurrentApp = relevant[0].AppName;
        CurrentUsage = relevant[0];
        CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
        _outputCandidate = null;
        CurrentOutputDeviceId = PickOutput(relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList(), current: null, now);
        _currentLastSeen = now;
    }

    /// <summary>
    /// The output the app plays the other participants on. Where it plays on one output only, that one. Where it
    /// plays on several (a ringtone or notifications on the speakers, the call on the headset), the one it makes
    /// sound on, and nothing until it makes sound on one (null: the Windows default is recorded meanwhile). The
    /// current one is kept while the app still plays there, unless for <see cref="OutputSettle"/> it sounds only on
    /// another; and while the app plays nowhere (it will most likely come back to it).
    /// </summary>
    private string? PickOutput(IReadOnlyList<MicUsage> app, string? current, DateTimeOffset now)
    {
        var outputs = Distinct(app.SelectMany(u => u.OutputDeviceIds));
        var sounding = Distinct(app.SelectMany(u => u.SoundingOutputDeviceIds));
        if (current is null || !outputs.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            // The first choice, or the app left the output being recorded (the user picked another one in it).
            _outputCandidate = null;
            return outputs.Count switch
            {
                0 => current,
                1 => outputs[0],
                _ => sounding.FirstOrDefault() ?? current,
            };
        }

        if (sounding.Count == 0 || sounding.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            _outputCandidate = null;
            return current;
        }

        // Plays on the current output too, but sounds only on another one: move only if that lasts.
        var candidate = sounding[0];
        if (!string.Equals(candidate, _outputCandidate, StringComparison.OrdinalIgnoreCase))
        {
            _outputCandidate = candidate;
            _outputCandidateSince = now;
            return current;
        }

        if (now - _outputCandidateSince < OutputSettle)
        {
            return current;
        }

        _outputCandidate = null;
        return candidate;

        static List<string> Distinct(IEnumerable<string> ids) => ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The pattern must start a word of the app name or path, so "steam" matches "Steam\steamapps\game.exe"
    /// and "steamwebhelper.exe" but not "MSTeams" (which "teams" does match). Any name of a known app matches its others.
    /// </summary>
    public static bool Matches(MicUsage usage, string pattern) =>
        ContainsWord(usage.AppName, pattern) || ContainsWord(usage.Key, pattern) || AppNames.AreSameApp(usage.AppName, pattern);

    internal static bool ContainsWord(string text, string pattern)
    {
        for (var i = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(pattern, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (IsWordStart(text, i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Start of the text, after a separator or digit/letter change, or a camel-case hump ("MS|Teams", "Whats|App").</summary>
    private static bool IsWordStart(string text, int index)
    {
        if (index == 0)
        {
            return true;
        }

        var previous = text[index - 1];
        var current = text[index];
        if (!char.IsLetterOrDigit(previous) || !char.IsLetterOrDigit(current) || char.IsDigit(previous) != char.IsDigit(current))
        {
            return true;
        }

        return char.IsUpper(current) &&
               (char.IsLower(previous) || (index + 1 < text.Length && char.IsLower(text[index + 1])));
    }
}

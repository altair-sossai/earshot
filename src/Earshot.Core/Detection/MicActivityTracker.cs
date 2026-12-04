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
    private readonly IReadOnlyList<string> _ignored;
    private readonly IReadOnlyList<string> _only;
    private readonly TimeSpan _grace;
    private readonly TimeSpan _start;
    private readonly string? _ownExecutable;
    private DateTimeOffset? _firstSeen;
    private DateTimeOffset? _lastSeen;
    private DateTimeOffset? _currentLastSeen;

    /// <param name="start">How long an app must hold the microphone before a session starts (zero = right away).</param>
    public MicActivityTracker(IEnumerable<string> ignoredApps, IEnumerable<string> onlyApps, TimeSpan grace, string? ownExecutable, TimeSpan start = default)
    {
        _ignored = ignoredApps.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
        _only = onlyApps.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
        _grace = grace;
        _start = start;
        _ownExecutable = ownExecutable;
    }

    public bool IsActive { get; private set; }

    /// <summary>The application that started the current session.</summary>
    public string? CurrentApp { get; private set; }

    /// <summary>The microphone that application captures from, when known.</summary>
    public string? CurrentDeviceId { get; private set; }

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

            if (relevant.Any(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)))
            {
                _currentLastSeen = now;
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
            IsActive = false;
            CurrentApp = null;
            CurrentDeviceId = null;
            _lastSeen = null;
            _currentLastSeen = null;
            return MicActivityEvent.Ended;
        }

        return MicActivityEvent.None;
    }

    private void Follow(IReadOnlyList<MicUsage> relevant, DateTimeOffset now)
    {
        CurrentApp = relevant[0].AppName;
        CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
        _currentLastSeen = now;
    }

    /// <summary>
    /// The pattern must start a word of the app name or path, so "steam" matches "Steam\steamapps\game.exe"
    /// and "steamwebhelper.exe" but not "MSTeams" (which "teams" does match).
    /// </summary>
    internal static bool Matches(MicUsage usage, string pattern) =>
        ContainsWord(usage.AppName, pattern) || ContainsWord(usage.Key, pattern);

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

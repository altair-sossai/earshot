namespace Earshot.Core.Detection;

public enum MicActivityEvent
{
    None,
    Started,
    Ended,
}

/// <summary>
/// Turns periodic microphone-usage snapshots into session start/end events, applying the
/// ignore/only filters and a grace period so short mic drops (mute, device switch) do not
/// split a meeting in two. Pure logic: no I/O, easy to test.
/// </summary>
public sealed class MicActivityTracker
{
    private readonly IReadOnlyList<string> _ignored;
    private readonly IReadOnlyList<string> _only;
    private readonly TimeSpan _grace;
    private readonly string? _ownExecutable;
    private DateTimeOffset? _lastSeen;

    public MicActivityTracker(IEnumerable<string> ignoredApps, IEnumerable<string> onlyApps, TimeSpan grace, string? ownExecutable)
    {
        _ignored = ignoredApps.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        _only = onlyApps.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        _grace = grace;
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
                IsActive = true;
                CurrentApp = relevant[0].AppName;
                CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
                return MicActivityEvent.Started;
            }

            return MicActivityEvent.None;
        }

        if (IsActive && _lastSeen is { } lastSeen && now - lastSeen >= _grace)
        {
            IsActive = false;
            CurrentApp = null;
            CurrentDeviceId = null;
            _lastSeen = null;
            return MicActivityEvent.Ended;
        }

        return MicActivityEvent.None;
    }

    private static bool Matches(MicUsage usage, string pattern) =>
        usage.AppName.Contains(pattern, StringComparison.OrdinalIgnoreCase) ||
        usage.Key.Contains(pattern, StringComparison.OrdinalIgnoreCase);
}

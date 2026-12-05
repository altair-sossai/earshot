namespace Earshot.Core.Audio;

/// <summary>
/// How many times a lost capture may restart: <paramref name="max"/> in a row, so a device that keeps dropping right
/// away is given up; a capture that ran for <paramref name="stableAfter"/> since its last start begins a new count, so a
/// long meeting survives any number of drops that are far apart.
/// </summary>
internal sealed class RestartBudget(int max, TimeSpan stableAfter)
{
    private int _used;
    private TimeSpan? _startedAt;

    /// <summary>The capture (re)started at <paramref name="now"/>.</summary>
    public void Started(TimeSpan now) => _startedAt = now;

    /// <summary>The capture stopped at <paramref name="now"/>: true when it may restart once more.</summary>
    public bool TryTake(TimeSpan now)
    {
        if (_startedAt is { } started && now - started >= stableAfter)
        {
            _used = 0;
        }

        _startedAt = null;
        return _used++ < max;
    }
}

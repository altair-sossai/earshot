using Earshot.App.Localization;

namespace Earshot.App.Services;

/// <summary>How much longer a download takes, from its speed in the last seconds.</summary>
internal sealed class DownloadEstimate
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Enough = TimeSpan.FromSeconds(2);

    private readonly Queue<(DateTimeOffset At, long Bytes)> _samples = new();

    /// <summary>Adds what was received until <paramref name="now"/>; the time left, or null while it is too early to say.</summary>
    public TimeSpan? Add(DateTimeOffset now, long received, long total)
    {
        _samples.Enqueue((now, received));
        while (_samples.Count > 2 && now - _samples.Peek().At > Window)
        {
            _samples.Dequeue();
        }

        var (since, from) = _samples.Peek();
        var elapsed = now - since;
        return elapsed < Enough || received <= from ? null : elapsed * ((double)(total - received) / (received - from));
    }

    /// <summary>"less than a minute left", "about 5 min left".</summary>
    public static string Describe(TimeSpan left) =>
        left < TimeSpan.FromMinutes(1) ? Loc.T("download.left.soon") : Loc.F("download.left", (int)Math.Ceiling(left.TotalMinutes));

    /// <summary>"1.1 GB", "574 MB", with the language's decimal separator.</summary>
    public static string Size(long bytes) =>
        bytes >= 1_000_000_000 ? string.Format(Loc.Culture, "{0:0.0} GB", bytes / 1e9) : string.Format(Loc.Culture, "{0:0} MB", bytes / 1e6);
}

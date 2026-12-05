using System.Runtime.InteropServices;
using Earshot.Core.Detection;

namespace Earshot.Core.Pipeline;

/// <summary>
/// Reads the meeting's name from the windows of the app that holds the microphone, every few seconds while recording,
/// and keeps the name seen most often (window titles change: a chat opens, a slide is shared).
/// </summary>
internal sealed class MeetingTitleSampler(IMeetingTitleSource? source)
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly List<string> _samples = [];
    private DateTimeOffset _last = DateTimeOffset.MinValue;

    /// <summary>Forgets the names of the meeting before: a new one is being recorded.</summary>
    public void Reset()
    {
        _samples.Clear();
        _last = DateTimeOffset.MinValue;
    }

    /// <summary>
    /// The meeting names in the windows of <paramref name="app"/>, or null when there is no app, no way to read its
    /// windows, it was read less than <see cref="Interval"/> ago, or they could not be read.
    /// </summary>
    public IReadOnlyList<string>? Read(DateTimeOffset now, MicUsage? app)
    {
        if (source is null || app is null || now - _last < Interval)
        {
            return null;
        }

        _last = now;
        IReadOnlyList<string> windows;
        try
        {
            windows = source.WindowTitles(app);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
        {
            return null;
        }

        return windows.Select(w => MeetingTitle.FromWindowTitle(app.AppName, w)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Adds the names just read and returns the one seen most often in this meeting.</summary>
    public string? Add(IReadOnlyList<string> titles)
    {
        _samples.AddRange(titles);
        return MeetingTitle.MostSeen(_samples);
    }
}

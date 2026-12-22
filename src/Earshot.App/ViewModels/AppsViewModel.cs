using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Services;
using Earshot.Core.Detection;
using Earshot.Core.Output;

namespace Earshot.App.ViewModels;

/// <summary>"Apps": the apps Earshot met on the microphone, the name each one is shown by and whether it is recorded.</summary>
public sealed partial class AppsViewModel : SettingsPage, IPageShown
{
    private readonly StatusMonitor _monitor;

    /// <summary>The apps of the meetings recorded so far, as last read from the transcripts.</summary>
    private IReadOnlyList<MicUsage> _met = [];

    [ObservableProperty]
    private string _newApp = "";

    public AppsViewModel(SettingsService settings, Notifier notifier, StatusMonitor monitor)
        : base(settings, notifier)
    {
        _monitor = monitor;
        settings.Reloaded += ShowApps;
        ShowApps();
    }

    /// <summary>The apps Windows remembers for the microphone; replaced in tests.</summary>
    internal Func<IReadOnlyList<MicUsage>> Remembered { get; init; } = RegistryMicUsageSource.GetRemembered;

    /// <summary>The recorded ones first, then the ignored ones, each by name.</summary>
    public ObservableCollection<AppRow> Apps { get; } = [];

    public bool HasApps => Apps.Count > 0;

    void IPageShown.OnShown() => _ = LoadAsync();

    /// <summary>Reads again which apps had meetings (when the page is opened).</summary>
    public async Task LoadAsync()
    {
        var dir = O.Output.ExpandedTranscriptsDir;
        try
        {
            _met = await Task.Run(() => Met(dir));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The transcripts folder is not reachable now (a disk that was removed): keep what was read before.
        }

        ShowApps();
    }

    internal void Rename(string app, string name)
    {
        var names = O.Output.AppNames.Where(n => !n.Key.Equals(app, StringComparison.OrdinalIgnoreCase)).ToDictionary();
        if (name.Length > 0 && name != AppNames.Display(app))
        {
            names[app] = name;
        }

        Save(o => o.Output.AppNames = names);
    }

    internal void Record(string app, bool record)
    {
        var ignored = O.Trigger.IgnoredApps.Where(i => !i.Trim().Equals(app, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!record)
        {
            ignored.Add(app);
        }

        Save(o => o.Trigger.IgnoredApps = ignored);

        // An entry may decide for other lines too ("steam"). They keep their places until the page is opened again.
        foreach (var row in Apps)
        {
            row.Refresh();
        }
    }

    [RelayCommand]
    private void IgnoreApp()
    {
        var app = NewApp.Trim();
        if (app.Length == 0)
        {
            return;
        }

        Record(app, record: false);
        NewApp = "";
        ShowApps();
    }

    /// <summary>
    /// The apps of the transcripts in <paramref name="dir"/>. Audio transcribed by hand is there too, under its file's
    /// name: only apps that Windows remembers for the microphone, or that Earshot knows, count.
    /// </summary>
    private List<MicUsage> Met(string dir)
    {
        var remembered = Remembered().DistinctBy(u => u.AppName, StringComparer.OrdinalIgnoreCase).ToDictionary(u => u.AppName, StringComparer.OrdinalIgnoreCase);
        return TranscriptLibrary.List(dir, new MeetingFilter(Limit: int.MaxValue, AgentDetails: false, LocalDetails: false))
            .Select(m => m.App)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(app => remembered.ContainsKey(app) || AppNames.IsKnown(app))
            .Select(app => remembered.GetValueOrDefault(app) ?? new MicUsage(app, app, IsPackaged: false))
            .ToList();
    }

    private void ShowApps()
    {
        var recording = _monitor.Status is { Mode: Core.Configuration.TriggerMode.MicActivity, CurrentApp: { } current } ? [current] : Array.Empty<string>();
        var rows = _met
            .Concat(recording.Concat(O.Output.AppNames.Keys).Concat(O.Trigger.IgnoredApps).Select(app => new MicUsage(app.Trim(), app.Trim(), IsPackaged: false)))
            .Where(usage => usage.AppName.Length > 0)
            .DistinctBy(usage => usage.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(usage => new AppRow(this, usage))
            .OrderByDescending(row => row.IsRecorded)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        Apps.Clear();
        foreach (var row in rows)
        {
            Apps.Add(row);
        }

        OnPropertyChanged(nameof(HasApps));
    }
}

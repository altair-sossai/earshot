using CommunityToolkit.Mvvm.ComponentModel;
using Earshot.App.Localization;
using Earshot.Core.Detection;

namespace Earshot.App.ViewModels;

/// <summary>An app on the "Apps" page: the name Earshot shows for it and whether its meetings are recorded.</summary>
public sealed class AppRow(AppsViewModel page, MicUsage usage) : ObservableObject
{
    /// <summary>The short name detection gives the app ("ms-teams"), or what the user typed to ignore ("steam").</summary>
    public string App => usage.AppName;

    /// <summary>The name shown; empty, or the one Earshot already uses, goes back to Earshot's own.</summary>
    public string Name
    {
        get => AppNames.Display(App, page.O.Output.AppNames);
        set
        {
            page.Rename(App, value.Trim());
            Refresh();
        }
    }

    public bool IsRecorded
    {
        get => IsAllowed && !page.O.Trigger.IgnoredApps.Any(ignored => MicActivityTracker.Matches(usage, ignored));
        set => page.Record(App, value);
    }

    /// <summary>Why the switch cannot change the app here: another entry decides for it. Null when the switch decides.</summary>
    public string? DecidedBy =>
        !IsAllowed ? Loc.T("apps.only")
        : page.O.Trigger.IgnoredApps.FirstOrDefault(ignored => !IsNamed(ignored) && MicActivityTracker.Matches(usage, ignored)) is { } wider ? Loc.F("apps.covered", wider)
        : null;

    public bool CanSwitch => DecidedBy is null;

    /// <summary>What screen readers say for the name's box and for the switch.</summary>
    public string NameLabel => Loc.F("apps.name.of", App);

    public string RecordLabel => Loc.F("apps.record.of", Name);

    /// <summary>The settings changed: everything the line shows is read again.</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    private bool IsAllowed => page.O.Trigger.OnlyApps.Count == 0 || page.O.Trigger.OnlyApps.Any(only => MicActivityTracker.Matches(usage, only));

    private bool IsNamed(string ignored) => ignored.Trim().Equals(App, StringComparison.OrdinalIgnoreCase);
}

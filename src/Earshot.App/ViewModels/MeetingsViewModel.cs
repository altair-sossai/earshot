using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Detection;
using Earshot.Core.Output;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>A line of a transcript that matched the search.</summary>
public sealed record FoundLine(string Where, string Text);

/// <summary>A past meeting in the list; <paramref name="appNames"/> are the names the user gave apps.</summary>
public sealed partial class MeetingItem(MeetingEntry meeting, IReadOnlyList<FoundLine> lines, int matches, IReadOnlyDictionary<string, string> appNames)
{
    public MeetingEntry Meeting { get; } = meeting;

    /// <summary>The subject from the meeting's details, else the title the app showed, else the app.</summary>
    public string Title { get; } = meeting.Details?.Subject ?? (meeting.Title is { Length: > 0 } title ? title : AppNames.Display(meeting.App, appNames));

    public string Detail { get; } = string.Join(" · ", new[]
    {
        meeting.Start.ToString("g", Loc.Culture),
        (meeting.Details?.Subject, meeting.Title) switch
        {
            (not null, { Length: > 0 } shown) => $"{AppNames.Display(meeting.App, appNames)}: {shown}", // the subject is the title: keep the one the app showed here
            (not null, _) or (null, { Length: > 0 }) => AppNames.Display(meeting.App, appNames),
            _ => null, // the app is the title
        },
        meeting.Duration is { } d ? Durations.Short(d) : null,
    }.Where(s => s is not null));

    public IReadOnlyList<FoundLine> Lines { get; } = lines;

    public bool HasLines => Lines.Count > 0;

    public string? MoreText { get; } = matches > lines.Count ? Loc.F("meetings.more", matches - lines.Count) : null;

    public bool HasSummary => Meeting.SummaryPath is not null;

    /// <summary>The short summary from the meeting's details.</summary>
    public string? About => Meeting.Details?.Summary;

    public bool HasAbout => About is not null;

    public IReadOnlyList<string> Tags => Meeting.Details?.Tags ?? [];

    public bool HasTags => Tags.Count > 0;

    public string? PeopleText => Meeting.Details is { People.Count: > 0 } details ? string.Join(", ", details.People) : null;

    public bool HasPeople => PeopleText is not null;

    /// <summary>Where the details came from, for the tooltip.</summary>
    public string? DetailsSource => Meeting.Details switch
    {
        null => null,
        { Source: Earshot.Core.Output.DetailsSource.Agent } => Loc.T("meetings.details.agent"),
        { Source: Earshot.Core.Output.DetailsSource.Local } d => Loc.F("meetings.details.local", d.Model ?? ""),
        var d => Loc.F("meetings.details.api", ApiCatalog.Find(d.Source)?.Name ?? d.Source, d.Model ?? ""),
    };

    /// <summary>What a screen reader says for the meeting in the list.</summary>
    public override string ToString() => string.Join(", ", new[] { Title, Detail, About }.Where(s => s is { Length: > 0 }));

    [RelayCommand]
    private void Open() => Shell.Open(Meeting.Path);

    [RelayCommand]
    private void Reveal() => Shell.Reveal(Meeting.Path);

    [RelayCommand]
    private void OpenSummary()
    {
        if (Meeting.SummaryPath is { } summary)
        {
            Shell.Open(summary);
        }
    }
}

/// <summary>"Meetings": every transcript, newest first, and a search over what was said.</summary>
public sealed partial class MeetingsViewModel : ObservableObject, IPageShown
{
    private readonly SettingsService _settings;
    private readonly DetailsService _details;
    private CancellationTokenSource? _pending;

    [ObservableProperty]
    private string _query = "";

    [ObservableProperty]
    private string _period = "all";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _summary = "";

    public MeetingsViewModel(SettingsService settings, DetailsService? details = null)
    {
        _settings = settings;
        _details = details ?? new DetailsService();
        _details.Described += path => _ = LoadAsync();
        _details.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DetailsService.IsRunning))
            {
                OnPropertyChanged(nameof(CanDescribe));
            }
        };
    }

    /// <summary>
    /// Whether a meeting's details can be written now: none are being written, and the chosen provider is ready (the local
    /// model is downloaded, or the AI provider has an API key).
    /// </summary>
    public bool CanDescribe => !_details.IsRunning && DetailsService.Ready(_settings.Options);

    public DetailsService Details => _details;

    public ObservableCollection<MeetingItem> Items { get; } = [];

    public IReadOnlyList<Choice<string>> Periods { get; } =
    [
        new("all", Loc.T("meetings.period.all")),
        new("today", Loc.T("meetings.period.today")),
        new("7d", Loc.T("meetings.period.week")),
        new("30d", Loc.T("meetings.period.month")),
    ];

    public bool IsEmpty => !IsLoading && Items.Count == 0;

    /// <summary>Raised when the user wants to teach a voice from a meeting (opens the Voices page).</summary>
    public event Action<MeetingEntry>? TeachVoiceRequested;

    partial void OnQueryChanged(string value) => _ = LoadAsync(delay: true);

    partial void OnPeriodChanged(string value) => _ = LoadAsync();

    [RelayCommand]
    public Task Refresh() => LoadAsync();

    void IPageShown.OnShown() => _ = LoadAsync();

    [RelayCommand]
    private void OpenFolder() => Shell.OpenFolder(TranscriptsDir);

    /// <summary>Looks for the meetings with this tag (a click on a tag).</summary>
    [RelayCommand]
    private void SearchTag(string? tag)
    {
        if (tag is { Length: > 0 })
        {
            Query = tag.Contains(' ', StringComparison.Ordinal) ? $"\"{tag}\"" : tag;
        }
    }

    /// <summary>Writes (again) the details of one meeting with the local language model.</summary>
    [RelayCommand]
    private async Task Describe(MeetingItem? item)
    {
        if (item is null || !CanDescribe)
        {
            return;
        }

        var (_, failed, error) = await _details.RunAsync(_settings.Options, [item.Meeting.Path]);
        DescribeError = error ?? (failed > 0 ? Loc.T("details.failed") : null);
    }

    /// <summary>Why the last "write details" failed, shown above the list.</summary>
    [ObservableProperty]
    private string? _describeError;

    [RelayCommand]
    private void TeachVoice(MeetingItem? item)
    {
        if (item is not null)
        {
            TeachVoiceRequested?.Invoke(item.Meeting);
        }
    }

    private string TranscriptsDir => _settings.Options.Output.ExpandedTranscriptsDir;

    public async Task LoadAsync(bool delay = false)
    {
        _pending?.Cancel();
        var cancel = _pending = new CancellationTokenSource();
        try
        {
            if (delay)
            {
                await Task.Delay(300, cancel.Token);
            }

            IsLoading = true;
            OnPropertyChanged(nameof(IsEmpty));
            var query = Query.Trim();
            var filter = WithDetails(new MeetingFilter(Since(Period), Limit: query.Length > 0 ? 50 : 200), _settings.Options);
            OnPropertyChanged(nameof(CanDescribe));
            var dir = TranscriptsDir;
            var appNames = _settings.Options.Output.AppNames;
            var items = await Task.Run(() => query.Length > 0
                ? TranscriptLibrary.Search(dir, query, filter, linesPerMeeting: 3)
                    .Select(hit => new MeetingItem(
                        hit.Meeting,
                        hit.Lines.Select(l => new FoundLine(Where(l), l.Text)).ToList(),
                        hit.TotalMatches,
                        appNames))
                    .ToList()
                : TranscriptLibrary.List(dir, filter).Select(m => new MeetingItem(m, [], 0, appNames)).ToList(), cancel.Token);
            if (cancel.IsCancellationRequested)
            {
                return;
            }

            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            Summary = query.Length > 0 ? Loc.F("meetings.found", items.Count) : Loc.F("meetings.count", items.Count);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Summary = ex.Message;
        }
        finally
        {
            if (_pending == cancel)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    /// <summary>Reads the meetings' details as the settings say (none when the list does not show them).</summary>
    internal static MeetingFilter WithDetails(MeetingFilter filter, EarshotOptions options) =>
        filter with { AgentDetails = options.Details.ShowInList && options.Details.FromSummary, LocalDetails = options.Details.ShowInList };

    private static DateTimeOffset? Since(string period) => period switch
    {
        "today" => DateTimeOffset.Now.Date,
        "7d" => DateTimeOffset.Now.AddDays(-7),
        "30d" => DateTimeOffset.Now.AddDays(-30),
        _ => null,
    };

    private static string Where(MatchedLine line) =>
        (line.FromSummary ? Loc.T("meetings.summary") : string.Join(" ", new[] { line.Time, line.Speaker }.Where(s => s is not null)));
}

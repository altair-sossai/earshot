using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Output;

namespace Earshot.App.ViewModels;

/// <summary>A line of a transcript that matched the search.</summary>
public sealed record FoundLine(string Where, string Text);

/// <summary>A past meeting in the list.</summary>
public sealed partial class MeetingItem(MeetingEntry meeting, IReadOnlyList<FoundLine> lines, int matches)
{
    public MeetingEntry Meeting { get; } = meeting;

    public string Title { get; } = meeting.Title is { Length: > 0 } title ? title : meeting.App;

    public string Detail { get; } = string.Join(" · ", new[]
    {
        meeting.Start.ToString("g", Loc.Culture),
        meeting.Title is { Length: > 0 } ? meeting.App : null,
        meeting.Duration is { } d ? HomeViewModel.Format(d) : null,
    }.Where(s => s is not null));

    public IReadOnlyList<FoundLine> Lines { get; } = lines;

    public bool HasLines => Lines.Count > 0;

    public string? MoreText { get; } = matches > lines.Count ? Loc.F("meetings.more", matches - lines.Count) : null;

    public bool HasSummary => Meeting.SummaryPath is not null;

    /// <summary>What a screen reader says for the meeting in the list.</summary>
    public override string ToString() => $"{Title}, {Detail}";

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
public sealed partial class MeetingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private CancellationTokenSource? _pending;

    [ObservableProperty]
    private string _query = "";

    [ObservableProperty]
    private string _period = "all";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _summary = "";

    public MeetingsViewModel(SettingsService settings)
    {
        _settings = settings;
    }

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

    [RelayCommand]
    private void OpenFolder() => Shell.OpenFolder(TranscriptsDir);

    [RelayCommand]
    private void TeachVoice(MeetingItem? item)
    {
        if (item is not null)
        {
            TeachVoiceRequested?.Invoke(item.Meeting);
        }
    }

    private string TranscriptsDir => Environment.ExpandEnvironmentVariables(_settings.Options.Output.TranscriptsDir);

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
            var filter = new MeetingFilter(Since(Period), Limit: query.Length > 0 ? 50 : 200);
            var dir = TranscriptsDir;
            var items = await Task.Run(() => query.Length > 0
                ? TranscriptLibrary.Search(dir, query, filter, linesPerMeeting: 3)
                    .Select(hit => new MeetingItem(
                        hit.Meeting,
                        hit.Lines.Select(l => new FoundLine(Where(l), l.Text)).ToList(),
                        hit.TotalMatches))
                    .ToList()
                : TranscriptLibrary.List(dir, filter).Select(m => new MeetingItem(m, [], 0)).ToList(), cancel.Token);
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

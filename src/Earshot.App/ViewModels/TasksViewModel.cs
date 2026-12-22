using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Detection;
using Earshot.Core.Pipeline;
using Earshot.Core.TaskDetection;

namespace Earshot.App.ViewModels;

/// <summary>Whether task detection runs, as the line at the top of the page says it.</summary>
public enum TasksState
{
    Off,
    NeedsSetup,
    Ready,
    Listening,
}

/// <summary>
/// A detected task, as a card: what to do, what was said, what is still unclear, and the buttons that send it to the
/// Codex or Claude app (with the prompt written, never sent by itself), copy the prompt, or set it aside.
/// </summary>
public sealed partial class TaskCard : ObservableObject
{
    private readonly TasksViewModel _owner;

    public TaskCard(TasksViewModel owner, string filePath, TaskFile meeting, DetectedTask task)
    {
        _owner = owner;
        FilePath = filePath;
        Meeting = meeting;
        Task = task;
        SendButtons = [.. owner.SendTargets().Select((target, i) =>
        {
            var name = owner.DisplayName(target);
            return new SendButton(name, Loc.F("tasks.send.to", name), i == 0, new RelayCommand(() => owner.Send(this, target)));
        })];
    }

    /// <summary>One button per app or tool shown, the main one (highlighted) first.</summary>
    public IReadOnlyList<SendButton> SendButtons { get; }

    public string FilePath { get; }

    public TaskFile Meeting { get; }

    public DetectedTask Task { get; }

    public string Id => Task.Id;

    public string Title => Task.Marked && Task.Quote.Length == 0 ? Loc.F("tasks.card.marked", Task.At) : Task.Title;

    /// <summary>"00:12:34 · asked by Ana · Financeiro · found 18 s after".</summary>
    public string Meta
    {
        get
        {
            var parts = new List<string> { Task.At };
            if (Task.RequestedBy.Length > 0)
            {
                parts.Add(Loc.F("tasks.card.by", Task.RequestedBy));
            }

            if (Task.Project is { } project)
            {
                parts.Add(project);
            }

            if (Task.Final)
            {
                parts.Add(Loc.T("tasks.card.final"));
            }
            else if (Task.DelaySeconds is { } delay)
            {
                parts.Add(Loc.F("tasks.card.delay", Math.Round(delay).ToString(CultureInfo.InvariantCulture)));
            }

            if (Task.Confidence == "medium")
            {
                parts.Add(Loc.T("tasks.card.likely"));
            }

            return string.Join("  ·  ", parts);
        }
    }

    public string Description => Task.Description;

    public string Quote => Task.Quote.Length > 0 ? $"“{Task.Quote}”" : "";

    public bool HasQuote => Task.Quote.Length > 0;

    public string Questions => string.Join("\n", Task.Questions.Select(q => "• " + q));

    public bool HasQuestions => Task.Questions.Count > 0;

    public string? Folder => Task.Folder;

    public bool HasFolder => !string.IsNullOrEmpty(Task.Folder);

    public bool IsNew => Task.State == TaskState.New;

    public bool IsDismissed => Task.State == TaskState.Dismissed;

    /// <summary>"Sent to Codex at 10:32", "Set aside".</summary>
    public string StateText => Task.State switch
    {
        TaskState.Sent => Loc.F(
            Task.SentTo is TaskDetectionOptions.CodexTarget or TaskDetectionOptions.ClaudeTarget ? "tasks.card.sent" : "tasks.card.sent.tool",
            Task.SentTo is { } to ? _owner.DisplayName(to) : "", Task.SentAt?.LocalDateTime.ToString("HH:mm", Loc.Culture) ?? ""),
        TaskState.Dismissed => Loc.T("tasks.card.dismissed"),
        _ => "",
    };

    [RelayCommand]
    private void CopyPrompt() => _owner.Copy(this);

    [RelayCommand]
    private void Dismiss() => _owner.SetState(this, TaskState.Dismissed);

    [RelayCommand]
    private void Restore() => _owner.SetState(this, TaskState.New);
}

/// <summary>A send button of a task card: "Codex", "Claude" or one of the user's tools, and what it does ("Send to Codex").</summary>
public sealed record SendButton(string Text, string Tip, bool IsMain, IRelayCommand Command);

/// <summary>The tasks of one meeting: being recorded now, or recent.</summary>
public sealed partial class TaskMeeting : ObservableObject
{
    private readonly TasksViewModel _owner;

    public TaskMeeting(TasksViewModel owner, string filePath, TaskFile file, IReadOnlyList<TaskCard> cards)
    {
        _owner = owner;
        FilePath = filePath;
        File = file;
        Cards = cards;
    }

    public string FilePath { get; }

    public TaskFile File { get; }

    public IReadOnlyList<TaskCard> Cards { get; }

    public bool IsLive => File.State != TaskFileState.Done;

    public string Title => string.IsNullOrWhiteSpace(File.Title) ? AppNames.Display(File.App, _owner.O.Output.AppNames) : File.Title;

    /// <summary>"Now, 3 tasks" / "Dec 9, 09:00 · 2 tasks".</summary>
    public string Subtitle
    {
        get
        {
            var count = Loc.F(Cards.Count == 1 ? "tasks.meeting.one" : "tasks.meeting.many", Cards.Count);
            var when = IsLive ? Loc.T(File.Paused ? "tasks.meeting.paused" : "tasks.meeting.live") : File.StartedAt.LocalDateTime.ToString("g", Loc.Culture);
            var error = IsLive && File.Error is { } problem ? "  ·  " + Loc.F("tasks.meeting.error", problem) : "";
            return $"{when}  ·  {count}{error}";
        }
    }

    public bool HasNoTasks => Cards.Count == 0;

    /// <summary>Detection on for this meeting (the user may pause it for this meeting only).</summary>
    public bool Following
    {
        get => !File.Paused;
        set => _owner.SetPaused(this, !value);
    }
}

/// <summary>Whether task detection can run, as the line at the top of both task pages says it.</summary>
internal static class TasksStatus
{
    /// <summary>What keeps detection from running, in the app's language (null when it can run, or when it is off).</summary>
    public static string? Problem(EarshotOptions o) =>
        !o.TaskDetection.Enabled ? null
        : !o.Transcription.Enabled ? Loc.T("tasks.state.notranscription")
        : TaskModels.Problem(o) is null ? null
        : ApiCatalog.Find(TaskModels.Provider(o)) is { } api ? Loc.F("tasks.state.nokey", api.Name)
        : Loc.F("tasks.state.nomodel", string.Join(", ", DetailsCatalog.Missing(o).Select(m => m.Name)));

    public static (TasksState State, string Text) Describe(EarshotOptions o, string? problem, TaskDetectionStatus? status) => o.TaskDetection.Enabled switch
    {
        false => (TasksState.Off, Loc.T("tasks.state.off")),
        true when problem is not null => (TasksState.NeedsSetup, Loc.F("tasks.state.setup", problem)),
        true when status is { State: "listening" or "finishing" or "error" or "paused" } => (TasksState.Listening, Loc.F("tasks.state.listening", status.Model ?? TaskModels.ModelId(o))),
        _ => (TasksState.Ready, Loc.F("tasks.state.ready", TaskModels.ModelId(o))),
    };
}

/// <summary>
/// "Tasks": the tasks found in the meeting being recorded and in recent ones, each one sent to the Codex or Claude app
/// (or a tool of the user's) only when the user clicks. Its settings are on their own page ("AI tasks").
/// </summary>
public sealed partial class TasksViewModel : SettingsPage, IPageShown
{
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);
    private const int MaxMeetings = 12;

    private readonly StatusMonitor? _monitor;
    private (string? File, int Revision) _seen;
    private string? _shown;
    private string? _problem;

    [ObservableProperty]
    private TasksState _state;

    [ObservableProperty]
    private string _stateText = "";

    public TasksViewModel(SettingsService settings, Notifier notifier, StatusMonitor? monitor = null)
        : base(settings, notifier)
    {
        _monitor = monitor;
        settings.Reloaded += Refresh;
        if (monitor is not null)
        {
            monitor.Updated += OnStatus;
        }

        Refresh();
    }

    /// <summary>Opens a link (tests replace it so nothing opens).</summary>
    internal Action<string> OpenLink { get; set; } = AgentHandoff.Open;

    /// <summary>Copies text (tests replace it).</summary>
    internal Action<string> CopyText { get; set; } = text => System.Windows.Clipboard.SetText(text);

    /// <summary>Whether an app is installed (tests replace it).</summary>
    internal Func<string, bool> IsInstalled { get; set; } = AgentHandoff.IsInstalled;

    /// <summary>Whether one of the user's tools can open: a web link, or an app whose scheme is registered (tests replace it).</summary>
    internal Func<string, bool>? CanOpenToolOverride { get; set; }

    private bool CanOpenTool(string target) => CanOpenToolOverride?.Invoke(target) ?? AgentHandoff.CanOpen(target, O.TaskDetection);

    public ObservableCollection<TaskMeeting> Meetings { get; } = [];

    public bool HasMeetings => Meetings.Count > 0;

    /// <summary>The language of the prompt sent to the agent: the meetings' (the task is written in it), else the app's.</summary>
    private string Language => AgentHandoff.PromptLanguage(O.Transcription.Language, Loc.Code(Loc.Language));

    /// <summary>The send buttons of each card, the main one first.</summary>
    internal IReadOnlyList<string> SendTargets() => O.TaskDetection.SendTargets();

    internal string DisplayName(string target) => AgentHandoff.DisplayName(target, O.TaskDetection);

    void IPageShown.OnShown() => Refresh();

    private void OnStatus()
    {
        var tasks = _monitor?.Status?.Tasks;
        var seen = (tasks?.File, tasks?.Revision ?? 0);
        if (seen != _seen)
        {
            Refresh();
        }
        else
        {
            (State, StateText) = TasksStatus.Describe(O, _problem, tasks);
        }
    }

    /// <summary>Reads the tasks again: the meeting being recorded, then the recent ones.</summary>
    public void Refresh()
    {
        var tasks = _monitor?.Status?.Tasks;
        _seen = (tasks?.File, tasks?.Revision ?? 0);
        var files = new List<(string Path, TaskFile File)>();
        try
        {
            var since = DateTimeOffset.Now - Recent;
            foreach (var path in TaskStore.All(O.Output.ExpandedTranscriptsDir, tasks?.File).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (TaskStore.Load(path) is { } file && (file.State != TaskFileState.Done || file.StartedAt >= since))
                {
                    files.Add((path, file));
                }

                if (files.Count >= MaxMeetings)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The transcripts folder is not reachable now (a disk that was removed): show what there is.
        }

        var shown = files.OrderByDescending(f => f.File.State != TaskFileState.Done).ThenByDescending(f => f.File.StartedAt)
            .Where(f => f.File.State != TaskFileState.Done || f.File.Tasks.Count > 0) // a meeting with no task says nothing
            .ToList();

        // Each check of a meeting changes its file; the cards are made again only when what they show changed, so a
        // tooltip, the focus or the button under the mouse is not lost every few seconds.
        var key = Shown(shown);
        if (key != _shown)
        {
            _shown = key;
            Meetings.Clear();
            foreach (var (path, file) in shown)
            {
                var cards = file.Tasks.OrderBy(t => t.State == TaskState.Dismissed).ThenByDescending(t => t.Offset).Select(t => new TaskCard(this, path, file, t)).ToList();
                Meetings.Add(new TaskMeeting(this, path, file, cards));
            }

            OnPropertyChanged(nameof(HasMeetings));
        }

        _problem = TasksStatus.Problem(O);
        (State, StateText) = TasksStatus.Describe(O, _problem, tasks);
    }

    /// <summary>What the page shows of the meetings (and the settings their cards depend on), to tell when it changed.</summary>
    private string Shown(List<(string Path, TaskFile File)> files) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            Files = files.Select(f => new { f.Path, f.File.Title, f.File.App, f.File.State, f.File.Paused, f.File.StartedAt, f.File.Error, f.File.Tasks }),
            Targets = SendTargets().Select(DisplayName),
            Language,
            O.Output.AppNames,
        });

    /// <summary>Opens the task in <paramref name="target"/> with the prompt written (not sent), and copies the prompt too.</summary>
    internal void Send(TaskCard card, string target)
    {
        var prompt = PromptFor(card);
        var name = DisplayName(target);
        var builtIn = target is TaskDetectionOptions.CodexTarget or TaskDetectionOptions.ClaudeTarget;
        TryCopy(prompt);
        if (builtIn ? !IsInstalled(target) : !CanOpenTool(target))
        {
            Notifier.Error(Loc.F("tasks.send.missing", name));
            return;
        }

        if (AgentHandoff.LinkFor(target, prompt, card.Task.Folder, card.Task.Title, O.TaskDetection) is not { } link)
        {
            Notifier.Error(Loc.F("tasks.send.failed", name, Loc.T("tasks.tools.badlink")));
            return;
        }

        try
        {
            OpenLink(link);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Notifier.Error(Loc.F("tasks.send.failed", name, ex.Message));
            return;
        }

        Change(card.FilePath, card.Meeting, f => AgentHandoff.MarkSent(f, card.Id, target));
        var trustNote = target == TaskDetectionOptions.CodexTarget && card.Task.Folder is { } folder && !AgentHandoff.CodexTrusts(folder)
            ? " " + Loc.T("tasks.send.trust")
            : "";
        Notifier.Info(Loc.F("tasks.send.done", name) + trustNote);
        Refresh();
    }

    internal void Copy(TaskCard card)
    {
        if (TryCopy(PromptFor(card)))
        {
            Notifier.Info(Loc.T("tasks.copied"));
        }
    }

    internal void SetState(TaskCard card, TaskState state)
    {
        Change(card.FilePath, card.Meeting, f =>
        {
            if (f.Find(card.Id) is { } task)
            {
                task.State = state;
            }
        });
        Refresh();
    }

    internal void SetPaused(TaskMeeting meeting, bool paused)
    {
        Change(meeting.FilePath, meeting.File, f => f.Paused = paused);
        Notifier.Info(Loc.T(paused ? "tasks.meeting.paused.done" : "tasks.meeting.resumed.done"));
        Refresh();
    }

    /// <summary>
    /// Changes a meeting's task file: where the page read it, or next to its transcript when it moved there meanwhile
    /// (the meeting just ended). A failure is said, never thrown.
    /// </summary>
    private void Change(string path, TaskFile meeting, Action<TaskFile> change)
    {
        try
        {
            if (TaskStore.UpdateMeeting(path, meeting.SessionId, O.Output.ExpandedTranscriptsDir, change) is null)
            {
                Notifier.Error(Loc.T("tasks.gone"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notifier.Error(ex.Message);
        }
    }

    private string PromptFor(TaskCard card) => AgentHandoff.Prompt(card.Task, card.Meeting, O.TaskDetection, Language);

    private bool TryCopy(string text)
    {
        try
        {
            CopyText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false; // the clipboard is busy: the link still carries the prompt
        }
    }
}

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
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
        SendButtons = [.. owner.SendTargets().Select((target, i) => new SendButton(owner.ButtonText(target), i == 0, new RelayCommand(() => owner.Send(this, target))))];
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

/// <summary>A send button of a task card: "Send to Codex", "Send to Claude" or one of the user's tools.</summary>
public sealed record SendButton(string Text, bool IsMain, IRelayCommand Command);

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

    public string Title => string.IsNullOrWhiteSpace(File.Title) ? File.App : File.Title;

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

/// <summary>A project of the user: name, folder, and words that tell a task belongs to it.</summary>
public sealed partial class ProjectRow(TasksViewModel owner, TaskProject project) : ObservableObject
{
    public TaskProject Project { get; } = project;

    public string Name
    {
        get => Project.Name;
        set
        {
            Project.Name = value?.Trim() ?? "";
            owner.SaveProjects();
        }
    }

    public string Path
    {
        get => Project.Path;
        set
        {
            Project.Path = value?.Trim() ?? "";
            owner.SaveProjects();
        }
    }

    public string Keywords
    {
        get => string.Join(", ", Project.Keywords);
        set
        {
            Project.Keywords = [.. (value ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
            owner.SaveProjects();
        }
    }

    [RelayCommand]
    private void Browse()
    {
        if (owner.Dialogs?.PickFolder(Path.Length > 0 ? Path : null) is { } folder)
        {
            Path = folder;
            OnPropertyChanged(nameof(Path));
        }
    }

    [RelayCommand]
    private void Remove() => owner.RemoveProject(this);
}

/// <summary>A tool of the user's own: a button's name and the link that opens it with the prompt.</summary>
public sealed partial class ToolRow(TasksViewModel owner, TaskTool tool) : ObservableObject
{
    public TaskTool Tool { get; } = tool;

    public string Name
    {
        get => Tool.Name;
        set
        {
            Tool.Name = value?.Trim() ?? "";
            owner.SaveTools();
        }
    }

    public string Link
    {
        get => Tool.Link;
        set
        {
            Tool.Link = value?.Trim() ?? "";
            owner.SaveTools();
        }
    }

    /// <summary>What is wrong with the row, once it has something in it ("" when it is fine or still empty).</summary>
    [ObservableProperty]
    private string _problem = "";

    public bool IsComplete => Problem.Length == 0 && Tool.Name.Length > 0 && Tool.Link.Length > 0;

    [RelayCommand]
    private void Remove() => owner.RemoveTool(this);
}

/// <summary>
/// "Task detection": the tasks found in the meeting being recorded and in recent ones, each one sent to the Codex or
/// Claude app only when the user clicks; and the settings (off by default: with it off, Earshot works as without it).
/// </summary>
public sealed partial class TasksViewModel : SettingsPage, IPageShown
{
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);
    private const int MaxMeetings = 12;

    private readonly StatusMonitor? _monitor;
    private (string? File, int Revision) _seen;
    private string? _problem;

    [ObservableProperty]
    private TasksState _state;

    [ObservableProperty]
    private string _stateText = "";

    public TasksViewModel(SettingsService settings, Notifier notifier, StatusMonitor? monitor = null, IDialogs? dialogs = null)
        : base(settings, notifier)
    {
        _monitor = monitor;
        Dialogs = dialogs;
        Providers =
        [
            new(TaskDetectionOptions.SummariesProvider, Loc.T("tasks.provider.summaries")),
            new(ApiCatalog.Local, Loc.T("tasks.provider.local")),
            .. ApiCatalog.Providers.Select(p => new Choice<string>(p.Id, p.Name)),
        ];
        Sensitivities = [.. TaskDetectionOptions.Sensitivities.Select(s => new Choice<string>(s, Loc.T("tasks.sensitivity." + s)))];
        NotifyModes = [.. TaskDetectionOptions.NotifyModes.Select(s => new Choice<string>(s, Loc.T("tasks.notify." + s)))];
        ClaudeApps = [new(TaskDetectionOptions.ClaudeCode, Loc.T("tasks.claudeapp.code")), new(TaskDetectionOptions.ClaudeChat, Loc.T("tasks.claudeapp.chat"))];
        LoadProjects();
        LoadTools();
        LoadTargets();
        settings.Reloaded += () =>
        {
            LoadProjects();
            LoadTools();
            LoadTargets();
            Refresh();
        };
        if (monitor is not null)
        {
            monitor.Updated += OnStatus;
        }

        Refresh();
    }

    internal IDialogs? Dialogs { get; }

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

    public ObservableCollection<ProjectRow> Projects { get; } = [];

    public ObservableCollection<ToolRow> Tools { get; } = [];

    public bool CanAddTool => Tools.Count < TaskDetectionOptions.MaxTools;

    public bool HasMeetings => Meetings.Count > 0;

    public IReadOnlyList<Choice<string>> Providers { get; }

    public IReadOnlyList<Choice<string>> Sensitivities { get; }

    public IReadOnlyList<Choice<string>> NotifyModes { get; }

    /// <summary>The buttons that can be the main one: those shown.</summary>
    public ObservableCollection<Choice<string>> Targets { get; } = [];

    /// <summary>Whether any send button is shown (otherwise the prompt can only be copied).</summary>
    public bool HasTargets => Targets.Count > 0;

    /// <summary>Under "Main button": a warning when no send button is shown.</summary>
    public string? TargetText => HasTargets ? null : Loc.T("tasks.target.none");

    public IReadOnlyList<Choice<string>> ClaudeApps { get; }

    public bool Enabled
    {
        get => O.TaskDetection.Enabled;
        set
        {
            Set(o => o.TaskDetection.Enabled = value);
            Refresh();
        }
    }

    public string Provider
    {
        get => O.TaskDetection.Provider;
        set
        {
            Set(o => o.TaskDetection.Provider = value);
            OnPropertyChanged(nameof(Model));
            OnPropertyChanged(nameof(UsesApi));
            Refresh();
        }
    }

    /// <summary>The provider that reads the meetings ("anthropic"... or "local").</summary>
    private string Resolved => TaskModels.Provider(O);

    public bool UsesApi => ApiCatalog.Find(Resolved) is not null;

    /// <summary>The model of the provider in use (a fast and cheap one by default).</summary>
    public string Model
    {
        get => UsesApi ? O.TaskDetection.ApiModel(Resolved) : O.Details.Model;
        set
        {
            if (!UsesApi || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var model = value.Trim();
            Set(o =>
            {
                switch (Resolved)
                {
                    case ApiCatalog.AnthropicId: o.TaskDetection.AnthropicModel = model; break;
                    case ApiCatalog.OpenAIId: o.TaskDetection.OpenAIModel = model; break;
                    default: o.TaskDetection.GoogleModel = model; break;
                }
            });
        }
    }

    /// <summary>The provider's best-known models, cheapest first (a fast one suits detection).</summary>
    public IReadOnlyList<string> Models => ApiCatalog.Find(Resolved)?.Models.OrderBy(m => m.InputPrice).Select(m => m.Id).ToList() ?? [];

    /// <summary>What is sent where, for the privacy note.</summary>
    public string PrivacyText => UsesApi
        ? Loc.F("tasks.privacy.api", ApiCatalog.Find(Resolved)!.Name)
        : Loc.T("tasks.privacy.local");

    public string Sensitivity
    {
        get => O.TaskDetection.Sensitivity;
        set => Set(o => o.TaskDetection.Sensitivity = value);
    }

    public string Notify
    {
        get => O.TaskDetection.Notify;
        set => Set(o => o.TaskDetection.Notify = value);
    }

    public string Target
    {
        get => O.TaskDetection.SendTargets().FirstOrDefault() ?? O.TaskDetection.Target;
        set
        {
            if (value is null || value == Target)
            {
                return;
            }

            Set(o => o.TaskDetection.Target = value);
            Refresh();
        }
    }

    public bool ShowCodex
    {
        get => O.TaskDetection.ShowCodex;
        set
        {
            Set(o => o.TaskDetection.ShowCodex = value);
            TargetsChanged();
        }
    }

    public bool ShowClaude
    {
        get => O.TaskDetection.ShowClaude;
        set
        {
            Set(o => o.TaskDetection.ShowClaude = value);
            TargetsChanged();
        }
    }

    public string ClaudeApp
    {
        get => O.TaskDetection.ClaudeApp;
        set => Set(o => o.TaskDetection.ClaudeApp = value);
    }

    public string DefaultFolder
    {
        get => O.TaskDetection.DefaultFolder ?? "";
        set => Set(o => o.TaskDetection.DefaultFolder = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public string Hotkey
    {
        get => O.TaskDetection.Hotkey;
        set => Set(o => o.TaskDetection.Hotkey = value?.Trim() ?? "");
    }

    public int IntervalSeconds
    {
        get => O.TaskDetection.IntervalSeconds;
        set => Set(o => o.TaskDetection.IntervalSeconds = value);
    }

    public int ContextMinutes
    {
        get => O.TaskDetection.ContextMinutes;
        set => Set(o => o.TaskDetection.ContextMinutes = value);
    }

    public bool FastMargin
    {
        get => O.TaskDetection.FastMargin;
        set => Set(o => o.TaskDetection.FastMargin = value);
    }

    /// <summary>The prompt sent to the agent: the settings' own, or the default one in the app's language.</summary>
    public string PromptTemplate
    {
        get => O.TaskDetection.PromptTemplate ?? AgentHandoff.DefaultTemplate(Language);
        set => Set(o => o.TaskDetection.PromptTemplate = string.IsNullOrWhiteSpace(value) || value.Trim() == AgentHandoff.DefaultTemplate(Language).Trim() ? null : value);
    }

    private static string Language => Loc.Code(Loc.Language);

    /// <summary>The send buttons of each card, the main one first.</summary>
    internal IReadOnlyList<string> SendTargets() => O.TaskDetection.SendTargets();

    internal string DisplayName(string target) => AgentHandoff.DisplayName(target, O.TaskDetection);

    /// <summary>"Send to Codex", "Send to Claude", or the tool's own name.</summary>
    internal string ButtonText(string target) =>
        target == TaskDetectionOptions.CodexTarget ? Loc.T("tasks.send.codex")
        : target == TaskDetectionOptions.ClaudeTarget ? Loc.T("tasks.send.claude")
        : DisplayName(target);

    public string CodexText => Loc.T(IsInstalled(TaskDetectionOptions.CodexTarget) ? "tasks.app.installed" : "tasks.app.missing");

    public string ClaudeText => Loc.T(IsInstalled(TaskDetectionOptions.ClaudeTarget) ? "tasks.app.installed" : "tasks.app.missing");

    [RelayCommand]
    private void ResetPrompt()
    {
        Set(o => o.TaskDetection.PromptTemplate = null, nameof(PromptTemplate));
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        if (Dialogs?.PickFolder(DefaultFolder.Length > 0 ? DefaultFolder : null) is { } folder)
        {
            DefaultFolder = folder;
            OnPropertyChanged(nameof(DefaultFolder));
        }
    }

    [RelayCommand]
    private void AddProject()
    {
        Projects.Add(new ProjectRow(this, new TaskProject()));
    }

    internal void RemoveProject(ProjectRow row)
    {
        Projects.Remove(row);
        SaveProjects();
    }

    /// <summary>Saves the projects that have a name and a folder (a new row waits until it has both).</summary>
    internal void SaveProjects()
    {
        var complete = Projects.Select(p => p.Project).Where(p => p.Name.Length > 0 && p.Path.Length > 0)
            .Select(p => new TaskProject { Name = p.Name, Path = p.Path, Keywords = [.. p.Keywords] }).ToList();
        Save(o => o.TaskDetection.Projects = complete);
    }

    [RelayCommand]
    private void AddTool()
    {
        if (CanAddTool)
        {
            Tools.Add(new ToolRow(this, new TaskTool()));
            OnPropertyChanged(nameof(CanAddTool));
        }
    }

    internal void RemoveTool(ToolRow row)
    {
        Tools.Remove(row);
        OnPropertyChanged(nameof(CanAddTool));
        SaveTools();
    }

    /// <summary>Saves the tools whose name and link are fine; a row with a problem says what it is and waits.</summary>
    internal void SaveTools()
    {
        var names = new HashSet<string>(TaskDetectionOptions.Targets, StringComparer.OrdinalIgnoreCase);
        foreach (var row in Tools)
        {
            var tool = row.Tool;
            row.Problem = tool.Name.Length == 0 && tool.Link.Length == 0 ? ""
                : tool.Name.Length is 0 or > 40 ? Loc.T("tasks.tools.noname")
                : !names.Add(tool.Name) ? Loc.T("tasks.tools.samename")
                : tool.Link.Length > 0 && AgentHandoff.LinkProblem(tool.Link) is not null ? Loc.T("tasks.tools.badlink")
                : "";
            OnPropertyChanged(nameof(row.IsComplete));
        }

        var complete = Tools.Where(r => r.IsComplete).Select(r => new TaskTool { Name = r.Tool.Name, Link = r.Tool.Link }).ToList();
        Save(o => o.TaskDetection.Tools = complete);
        TargetsChanged();
    }

    private void LoadTools()
    {
        Tools.Clear();
        foreach (var tool in O.TaskDetection.Tools)
        {
            Tools.Add(new ToolRow(this, new TaskTool { Name = tool.Name, Link = tool.Link }));
        }

        OnPropertyChanged(nameof(CanAddTool));
    }

    /// <summary>The main button's choices follow the buttons shown; when the main one is hidden, the first shown takes its place.</summary>
    private void TargetsChanged()
    {
        var shown = SendTargets();
        if (shown.Count > 0 && !shown[0].Equals(O.TaskDetection.Target, StringComparison.OrdinalIgnoreCase))
        {
            Save(o => o.TaskDetection.Target = shown[0]);
        }

        LoadTargets();
        Refresh();
    }

    private void LoadTargets()
    {
        var o = O.TaskDetection;
        var shown = new List<Choice<string>>();
        if (o.ShowCodex)
        {
            shown.Add(new(TaskDetectionOptions.CodexTarget, "Codex"));
        }

        if (o.ShowClaude)
        {
            shown.Add(new(TaskDetectionOptions.ClaudeTarget, "Claude"));
        }

        shown.AddRange(o.Tools.Select(t => new Choice<string>(t.Name, t.Name)));
        if (!shown.Select(c => c.Value).SequenceEqual(Targets.Select(c => c.Value)) || !shown.Select(c => c.Label).SequenceEqual(Targets.Select(c => c.Label)))
        {
            Targets.Clear();
            foreach (var choice in shown)
            {
                Targets.Add(choice);
            }
        }

        OnPropertyChanged(nameof(HasTargets));
        OnPropertyChanged(nameof(TargetText));
        OnPropertyChanged(nameof(Target));
    }

    private void LoadProjects()
    {
        Projects.Clear();
        foreach (var project in O.TaskDetection.Projects)
        {
            Projects.Add(new ProjectRow(this, new TaskProject { Name = project.Name, Path = project.Path, Keywords = [.. project.Keywords] }));
        }
    }

    void IPageShown.OnShown()
    {
        OnPropertyChanged(nameof(CodexText));
        OnPropertyChanged(nameof(ClaudeText));
        Refresh();
    }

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
            UpdateState();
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

        Meetings.Clear();
        foreach (var (path, file) in files.OrderByDescending(f => f.File.State != TaskFileState.Done).ThenByDescending(f => f.File.StartedAt))
        {
            if (file.State == TaskFileState.Done && file.Tasks.Count == 0)
            {
                continue; // a meeting with no task says nothing
            }

            var cards = file.Tasks.OrderBy(t => t.State == TaskState.Dismissed).ThenByDescending(t => t.Offset).Select(t => new TaskCard(this, path, file, t)).ToList();
            Meetings.Add(new TaskMeeting(this, path, file, cards));
        }

        OnPropertyChanged(nameof(HasMeetings));
        _problem = !O.TaskDetection.Enabled ? null
            : !O.Transcription.Enabled ? Loc.T("tasks.state.notranscription")
            : TaskModels.Problem(O);
        UpdateState();
    }

    private void UpdateState()
    {
        var status = _monitor?.Status?.Tasks;
        var problem = _problem;
        (State, StateText) = O.TaskDetection.Enabled switch
        {
            false => (TasksState.Off, Loc.T("tasks.state.off")),
            true when problem is not null => (TasksState.NeedsSetup, Loc.F("tasks.state.setup", problem)),
            true when status is { State: "listening" or "finishing" or "error" or "paused" } => (TasksState.Listening, Loc.F("tasks.state.listening", status.Model ?? TaskModels.ModelId(O))),
            _ => (TasksState.Ready, Loc.F("tasks.state.ready", TaskModels.ModelId(O))),
        };
    }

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

        AgentHandoff.MarkSent(card.FilePath, card.Id, target);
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
        TaskStore.Update(card.FilePath, f =>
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
        TaskStore.Update(meeting.FilePath, f => f.Paused = paused);
        Notifier.Info(Loc.T(paused ? "tasks.meeting.paused.done" : "tasks.meeting.resumed.done"));
        Refresh();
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

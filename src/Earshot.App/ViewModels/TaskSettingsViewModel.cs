using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.TaskDetection;

namespace Earshot.App.ViewModels;

/// <summary>A project of the user: name, folder, and words that tell a task belongs to it.</summary>
public sealed partial class ProjectRow(TaskSettingsViewModel owner, TaskProject project) : ObservableObject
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
public sealed partial class ToolRow(TaskSettingsViewModel owner, TaskTool tool) : ObservableObject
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
/// "AI tasks": the settings of task detection (off by default: with it off, Earshot works as without it). Who reads the
/// meeting, which buttons each task shows and where they open it, and how fast. The tasks themselves are on "Tasks".
/// </summary>
public sealed partial class TaskSettingsViewModel : SettingsPage, IPageShown
{
    private readonly StatusMonitor? _monitor;
    private string? _problem;

    [ObservableProperty]
    private TasksState _state;

    [ObservableProperty]
    private string _stateText = "";

    public TaskSettingsViewModel(SettingsService settings, Notifier notifier, StatusMonitor? monitor = null, IDialogs? dialogs = null)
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
            RefreshState();
        };
        if (monitor is not null)
        {
            monitor.Updated += UpdateState;
        }

        RefreshState();
    }

    internal IDialogs? Dialogs { get; }

    /// <summary>Whether an app is installed (tests replace it).</summary>
    internal Func<string, bool> IsInstalled { get; set; } = AgentHandoff.IsInstalled;

    public ObservableCollection<ProjectRow> Projects { get; } = [];

    public bool HasProjects => Projects.Count > 0;

    public ObservableCollection<ToolRow> Tools { get; } = [];

    public bool HasTools => Tools.Count > 0;

    public bool CanAddTool => Tools.Count < TaskDetectionOptions.MaxTools;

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
            RefreshState();
        }
    }

    public string Provider
    {
        get => O.TaskDetection.Provider;
        set
        {
            Set(o => o.TaskDetection.Provider = value);
            OnPropertyChanged(nameof(Model));
            OnPropertyChanged(nameof(Models));
            OnPropertyChanged(nameof(UsesApi));
            OnPropertyChanged(nameof(PrivacyText));
            RefreshState();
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
        ? Loc.F("tasks.privacy.api", ApiCatalog.Find(Resolved)!.Name, O.TaskDetection.ContextMinutes)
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

    public int KeepDays
    {
        get => O.TaskDetection.KeepDays;
        set => Set(o => o.TaskDetection.KeepDays = value);
    }

    public int ContextMinutes
    {
        get => O.TaskDetection.ContextMinutes;
        set
        {
            Set(o => o.TaskDetection.ContextMinutes = value);
            OnPropertyChanged(nameof(PrivacyText)); // it says how many minutes are sent
        }
    }

    public bool FastMargin
    {
        get => O.TaskDetection.FastMargin;
        set => Set(o => o.TaskDetection.FastMargin = value);
    }

    /// <summary>The prompt sent to the agent: the settings' own, or the default one in the meetings' language.</summary>
    public string PromptTemplate
    {
        get => O.TaskDetection.PromptTemplate ?? AgentHandoff.DefaultTemplate(Language);
        set => Set(o => o.TaskDetection.PromptTemplate = string.IsNullOrWhiteSpace(value) || value.Trim() == AgentHandoff.DefaultTemplate(Language).Trim() ? null : value);
    }

    /// <summary>The language of the prompt sent to the agent: the meetings' (the task is written in it), else the app's.</summary>
    private string Language => AgentHandoff.PromptLanguage(O.Transcription.Language, Loc.Code(Loc.Language));

    /// <summary>The buttons of each card, the main one first.</summary>
    private IReadOnlyList<string> SendTargets() => O.TaskDetection.SendTargets();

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
        OnPropertyChanged(nameof(HasProjects));
    }

    internal void RemoveProject(ProjectRow row)
    {
        Projects.Remove(row);
        OnPropertyChanged(nameof(HasProjects));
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
            OnPropertyChanged(nameof(HasTools));
        }
    }

    internal void RemoveTool(ToolRow row)
    {
        Tools.Remove(row);
        OnPropertyChanged(nameof(CanAddTool));
        OnPropertyChanged(nameof(HasTools));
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
        OnPropertyChanged(nameof(HasTools));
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

        OnPropertyChanged(nameof(HasProjects));
    }

    void IPageShown.OnShown()
    {
        OnPropertyChanged(nameof(CodexText));
        OnPropertyChanged(nameof(ClaudeText));
        RefreshState();
    }

    private void RefreshState()
    {
        _problem = TasksStatus.Problem(O);
        UpdateState();
    }

    private void UpdateState() => (State, StateText) = TasksStatus.Describe(O, _problem, _monitor?.Status?.Tasks);
}

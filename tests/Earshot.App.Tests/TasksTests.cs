using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.TaskDetection;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>The task pages: the cards, sending a task to the Codex or Claude app only on a click, and the settings ("AI tasks").</summary>
public sealed class TasksTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private SettingsService? _settings;

    /// <summary>The settings page, over the same settings as the tasks page of <see cref="Page"/>.</summary>
    private TaskSettingsViewModel Settings() => new(_settings!, new Notifier()) { IsInstalled = _ => true };

    private (TasksViewModel Page, List<string> Links, List<string> Copied, string File) Page(bool enabled = true, string target = "codex")
    {
        var store = new ConfigStore(_temp.Combine("config.json"));
        var settings = _settings = new SettingsService(store);
        settings.Load();
        settings.Options.Output.TranscriptsDir = _temp.Combine("transcripts");
        settings.Options.TaskDetection.Enabled = enabled;
        settings.Options.TaskDetection.Target = target;
        settings.Options.TaskDetection.Provider = "local"; // no key needed to show the page
        settings.Save();

        var transcript = _temp.Combine("transcripts", "2026-12-09", "0900-teams.md");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        File.WriteAllText(transcript, "# Daily");
        var file = TaskStore.PathOf(transcript);
        TaskStore.Update(file, f =>
        {
            f.Title = "Daily";
            f.State = TaskFileState.Done;
            f.StartedAt = DateTimeOffset.Now.AddHours(-1);
            f.Tasks.Add(new DetectedTask { Id = "t1", Title = "Adicionar coluna", Description = "Na planilha.", Quote = "adiciona", RequestedBy = "Ana", At = "00:12:34", Folder = @"D:\Financeiro", Questions = ["Qual planilha?"], DelaySeconds = 18 });
        }, () => new TaskFile());

        var links = new List<string>();
        var copied = new List<string>();
        var page = new TasksViewModel(settings, new Notifier())
        {
            OpenLink = links.Add,
            CopyText = copied.Add,
            IsInstalled = _ => true,
        };
        page.Refresh();
        return (page, links, copied, file);
    }

    [Fact]
    public void A_check_that_changes_nothing_shown_keeps_the_cards()
    {
        var (page, _, _, file) = Page();
        var before = Assert.Single(page.Meetings);
        TaskStore.Update(file, f => f.Checks++); // what each check of a meeting does to its file
        page.Refresh();
        Assert.Same(before, Assert.Single(page.Meetings));

        TaskStore.Update(file, f => f.Find("t1")!.Title = "Outra");
        page.Refresh();
        Assert.NotSame(before, Assert.Single(page.Meetings));
    }

    [Fact]
    public void Shows_the_tasks_of_recent_meetings_as_cards()
    {
        var (page, _, _, _) = Page();
        var meeting = Assert.Single(page.Meetings);
        var card = Assert.Single(meeting.Cards);
        Assert.Equal("Daily", meeting.Title);
        Assert.Contains("00:12:34", card.Meta, StringComparison.Ordinal);
        Assert.Contains("Ana", card.Meta, StringComparison.Ordinal);
        Assert.True(card.HasQuestions);
        Assert.True(card.IsNew);
        Assert.Equal(TasksState.NeedsSetup, page.State); // the local model is not downloaded in this test
        Assert.Contains("qwen", page.StateText, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(Loc.F("tasks.state.setup", "").TrimEnd('.').TrimEnd(), page.StateText, StringComparison.Ordinal);
        Assert.Contains(Loc.F("tasks.state.nomodel", "").Split('(')[0].Trim(), page.StateText, StringComparison.Ordinal); // in the app's language
    }

    [Fact]
    public void The_prompt_is_written_in_the_meetings_language_whatever_the_apps()
    {
        var (page, _, copied, _) = Page();
        _settings!.Options.Transcription.Language = "pt";
        page.Meetings[0].Cards[0].CopyPromptCommand.Execute(null);
        Assert.StartsWith("Tarefa que surgiu na reunião \"Daily\"", Assert.Single(copied), StringComparison.Ordinal);
        Assert.StartsWith("Tarefa que surgiu", Settings().PromptTemplate, StringComparison.Ordinal);
    }

    [Fact]
    public void Sending_opens_the_chosen_app_with_the_prompt_copies_it_and_marks_the_task_sent()
    {
        var (page, links, copied, file) = Page();
        page.Meetings[0].Cards[0].SendButtons[0].Command.Execute(null);

        var link = Assert.Single(links);
        Assert.StartsWith("codex://new?prompt=", link, StringComparison.Ordinal);
        Assert.Contains("&path=D%3A%5CFinanceiro", link, StringComparison.Ordinal);
        Assert.Contains("Adicionar coluna", Assert.Single(copied), StringComparison.Ordinal);
        var task = TaskStore.Load(file)!.Find("t1")!;
        Assert.Equal(TaskState.Sent, task.State);
        Assert.Equal("codex", task.SentTo);
        Assert.False(page.Meetings[0].Cards[0].IsNew);
    }

    [Fact]
    public void The_second_button_sends_to_the_other_app()
    {
        var (page, links, _, file) = Page(target: "claude");
        page.Meetings[0].Cards[0].SendButtons[1].Command.Execute(null);
        Assert.StartsWith("codex://", Assert.Single(links), StringComparison.Ordinal);

        TaskStore.Update(file, f => f.Find("t1")!.State = TaskState.New);
        page.Refresh();
        page.Meetings[0].Cards[0].SendButtons[0].Command.Execute(null);
        Assert.StartsWith("claude://code/new?", links[1], StringComparison.Ordinal);
        Assert.Equal("claude", TaskStore.Load(file)!.Find("t1")!.SentTo);
    }

    [Fact]
    public void The_buttons_follow_the_settings_and_the_main_one_comes_first()
    {
        var (page, _, _, _) = Page(target: "claude");
        Assert.Equal(["Claude", "Codex"], Texts(page));
        Assert.True(page.Meetings[0].Cards[0].SendButtons[0].IsMain);
        Assert.Equal(Loc.F("tasks.send.to", "Claude"), page.Meetings[0].Cards[0].SendButtons[0].Tip);

        var settings = Settings();
        settings.ShowClaude = false; // the main one is hidden: the next one shown takes its place
        page.Refresh();
        Assert.Equal(["Codex"], Texts(page));
        Assert.Equal("codex", settings.Target);
        Assert.Equal("codex", new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Target);

        settings.ShowCodex = false;
        page.Refresh();
        Assert.Empty(page.Meetings[0].Cards[0].SendButtons);
        Assert.False(settings.HasTargets);
        Assert.NotNull(settings.TargetText);
    }

    [Fact]
    public void A_tool_of_the_user_becomes_a_button_that_opens_its_link_with_the_prompt()
    {
        var (page, links, _, file) = Page();
        page.CanOpenToolOverride = _ => true;
        var settings = Settings();
        settings.AddToolCommand.Execute(null);
        Assert.True(settings.HasTools);
        var row = settings.Tools[0];
        row.Name = "ChatGPT";
        row.Link = @"C:\Windows
otepad.exe {prompt}"; // a program, not a link: refused
        Assert.NotEqual("", row.Problem);
        Assert.Empty(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Tools);

        row.Link = "https://chatgpt.com/?q={prompt}";
        Assert.Equal("", row.Problem);
        Assert.Equal("ChatGPT", Assert.Single(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Tools).Name);
        page.Refresh();
        Assert.Equal(["Codex", "Claude", "ChatGPT"], Texts(page));

        settings.Target = "ChatGPT";
        page.Refresh();
        Assert.Equal("ChatGPT", Texts(page)[0]);
        page.Meetings[0].Cards[0].SendButtons[0].Command.Execute(null);
        Assert.StartsWith("https://chatgpt.com/?q=", Assert.Single(links), StringComparison.Ordinal);
        Assert.Contains("Adicionar%20coluna", links[0], StringComparison.Ordinal);
        Assert.Equal("ChatGPT", TaskStore.Load(file)!.Find("t1")!.SentTo);
        Assert.Contains("ChatGPT", page.Meetings[0].Cards[0].StateText, StringComparison.Ordinal);
    }

    private static string[] Texts(TasksViewModel page) => [.. page.Meetings[0].Cards[0].SendButtons.Select(b => b.Text)];

    [Fact]
    public void Without_the_app_only_the_prompt_is_copied()
    {
        var (page, links, copied, file) = Page();
        page.IsInstalled = _ => false;
        page.Meetings[0].Cards[0].SendButtons[0].Command.Execute(null);
        Assert.Empty(links);
        Assert.Single(copied);
        Assert.Equal(TaskState.New, TaskStore.Load(file)!.Find("t1")!.State);
    }

    [Fact]
    public void Dismissing_and_restoring_a_task_is_saved()
    {
        var (page, _, _, file) = Page();
        page.Meetings[0].Cards[0].DismissCommand.Execute(null);
        Assert.Equal(TaskState.Dismissed, TaskStore.Load(file)!.Find("t1")!.State);
        page.Meetings[0].Cards[0].RestoreCommand.Execute(null);
        Assert.Equal(TaskState.New, TaskStore.Load(file)!.Find("t1")!.State);
    }

    [Fact]
    public void Off_it_says_so_and_turning_it_on_is_saved()
    {
        var (page, _, _, _) = Page(enabled: false);
        Assert.Equal(TasksState.Off, page.State);
        var settings = Settings();
        Assert.Equal(TasksState.Off, settings.State);
        settings.Enabled = true;
        Assert.True(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Enabled);
        Assert.NotEqual(TasksState.Off, settings.State);
        page.Refresh();
        Assert.NotEqual(TasksState.Off, page.State);
    }

    [Fact]
    public void A_project_is_saved_once_it_has_a_name_and_a_folder()
    {
        Page();
        var settings = Settings();
        Assert.False(settings.HasProjects);
        settings.AddProjectCommand.Execute(null);
        var row = Assert.Single(settings.Projects);
        row.Name = "Financeiro";
        Assert.Empty(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Projects);
        row.Path = @"D:\Financeiro";
        row.Keywords = "faturamento, boleto";
        var saved = Assert.Single(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Projects);
        Assert.Equal(["faturamento", "boleto"], saved.Keywords);
    }
}

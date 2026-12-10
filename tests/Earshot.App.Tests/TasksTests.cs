using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.TaskDetection;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>The task detection page: its cards, and sending a task to the Codex or Claude app only on a click.</summary>
public sealed class TasksTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private (TasksViewModel Page, List<string> Links, List<string> Copied, string File) Page(bool enabled = true, string target = "codex")
    {
        var store = new ConfigStore(_temp.Combine("config.json"));
        var settings = new SettingsService(store);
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
    }

    [Fact]
    public void Sending_opens_the_chosen_app_with_the_prompt_copies_it_and_marks_the_task_sent()
    {
        var (page, links, copied, file) = Page();
        page.Meetings[0].Cards[0].SendMainCommand.Execute(null);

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
        page.Meetings[0].Cards[0].SendOtherCommand.Execute(null);
        Assert.StartsWith("codex://", Assert.Single(links), StringComparison.Ordinal);

        TaskStore.Update(file, f => f.Find("t1")!.State = TaskState.New);
        page.Refresh();
        page.Meetings[0].Cards[0].SendMainCommand.Execute(null);
        Assert.StartsWith("claude://code/new?", links[1], StringComparison.Ordinal);
        Assert.Equal("claude", TaskStore.Load(file)!.Find("t1")!.SentTo);
    }

    [Fact]
    public void Without_the_app_only_the_prompt_is_copied()
    {
        var (page, links, copied, file) = Page();
        page.IsInstalled = _ => false;
        page.Meetings[0].Cards[0].SendMainCommand.Execute(null);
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
        page.Enabled = true;
        Assert.True(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Enabled);
        Assert.NotEqual(TasksState.Off, page.State);
    }

    [Fact]
    public void A_project_is_saved_once_it_has_a_name_and_a_folder()
    {
        var (page, _, _, _) = Page();
        page.AddProjectCommand.Execute(null);
        var row = Assert.Single(page.Projects);
        row.Name = "Financeiro";
        Assert.Empty(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Projects);
        row.Path = @"D:\Financeiro";
        row.Keywords = "faturamento, boleto";
        var saved = Assert.Single(new ConfigStore(_temp.Combine("config.json")).Load().TaskDetection.Projects);
        Assert.Equal(["faturamento", "boleto"], saved.Keywords);
    }
}

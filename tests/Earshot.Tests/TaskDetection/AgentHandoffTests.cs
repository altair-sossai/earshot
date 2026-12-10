using Earshot.Core.Configuration;
using Earshot.Core.TaskDetection;
using Earshot.Tests.Support;

namespace Earshot.Tests.TaskDetection;

/// <summary>The prompt and the links that open the Codex and Claude apps with it.</summary>
public class AgentHandoffTests
{
    private static readonly DetectedTask Task = new()
    {
        Id = "a3f9c2b1",
        Title = "Adicionar coluna 'último vencimento'",
        Description = "Na planilha de faturamento.",
        Quote = "adiciona uma coluna",
        RequestedBy = "Ana",
        At = "00:12:34",
        Folder = @"D:\Financeiro",
        Questions = ["Qual planilha?"],
    };

    private static readonly TaskFile Meeting = new() { Title = "Daily", App = "ms-teams" };

    [Fact]
    public void The_default_prompt_has_the_task_the_questions_and_its_id()
    {
        var prompt = AgentHandoff.Prompt(Task, Meeting, new TaskDetectionOptions(), "pt");
        Assert.Contains("reunião \"Daily\", às 00:12:34, pedida por Ana", prompt, StringComparison.Ordinal);
        Assert.Contains("Pergunte-me antes de começar:\n- Qual planilha?", prompt.Replace("\r\n", "\n"), StringComparison.Ordinal);
        Assert.Contains("get_task com o id a3f9c2b1", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pt", "en", "pt")] // meetings in Portuguese, Windows in English: the prompt in Portuguese
    [InlineData("es", "pt", "es")]
    [InlineData("pt-BR", "en", "pt")]
    [InlineData("auto", "pt", "pt")] // no known meeting language: the app's
    [InlineData("de", "en", "en")] // no default prompt in German: the app's
    [InlineData(null, "es", "es")]
    public void The_prompt_is_in_the_meetings_language_when_there_is_one(string? meeting, string app, string expected) =>
        Assert.Equal(expected, AgentHandoff.PromptLanguage(meeting, app));

    [Fact]
    public void The_model_is_told_the_meetings_language_by_name()
    {
        Assert.Equal("Portuguese (pt)", TaskPrompt.LanguageName("pt"));
        Assert.Contains("the meeting's language: Portuguese (pt)", TaskPrompt.System(new TaskDetectionOptions(), new OutputOptions(), "pt"), StringComparison.Ordinal);
        Assert.Equal("xx-nope", TaskPrompt.LanguageName("xx-nope"));
    }

    [Fact]
    public void A_template_of_the_settings_wins()
    {
        var options = new TaskDetectionOptions { PromptTemplate = "Faça: {title} em {folder} ({id})" };
        Assert.Equal(@"Faça: Adicionar coluna 'último vencimento' em D:\Financeiro (a3f9c2b1)", AgentHandoff.Prompt(Task, Meeting, options, "pt"));
    }

    [Fact]
    public void Links_open_codex_in_the_folder_and_claude_in_its_code_tab_or_a_chat()
    {
        Assert.Equal("codex://new?prompt=Fa%C3%A7a%20isso&path=D%3A%5CFinanceiro", AgentHandoff.Link("codex", "Faça isso", @"D:\Financeiro"));
        Assert.Equal("codex://new?prompt=x", AgentHandoff.Link("codex", "x", null));
        Assert.Equal("claude://code/new?q=x&prompt=x&folder=D%3A%5CF", AgentHandoff.Link("claude", "x", @"D:\F"));
        Assert.Equal("claude://claude.ai/new?q=x", AgentHandoff.Link("claude", "x", @"D:\F", "chat"));
        Assert.True(AgentHandoff.Link("codex", new string('é', 10_000), null).Length <= AgentHandoff.MaxLinkLength);
    }

    [Fact]
    public void Knows_the_folders_codex_trusts()
    {
        using var temp = new TempDirectory();
        var config = temp.Combine("config.toml");
        File.WriteAllText(config, "model = \"x\"\n\n[projects.'D:\\LockBem']\ntrust_level = \"trusted\"\n\n[projects.'D:\\Outro']\ntrust_level = \"untrusted\"\n");
        Assert.True(AgentHandoff.CodexTrusts(@"D:\LockBem", config));
        Assert.True(AgentHandoff.CodexTrusts(@"d:\lockbem\", config));
        Assert.False(AgentHandoff.CodexTrusts(@"D:\Outro", config));
        Assert.False(AgentHandoff.CodexTrusts(@"D:\Nada", config));
    }

    [Fact]
    public void What_the_model_wrote_is_never_taken_for_a_placeholder()
    {
        var task = new DetectedTask { Id = "abc", Title = "Documentar o campo {quote}", Quote = "o que foi dito", At = "00:01:00" };
        var prompt = AgentHandoff.Prompt(task, new TaskFile { Title = "Daily" }, new TaskDetectionOptions { PromptTemplate = "{title} | {quote} | {unknown}" }, "pt");
        Assert.Equal("Documentar o campo {quote} | o que foi dito | {unknown}", prompt);
    }

    [Fact]
    public void A_long_prompt_is_shortened_without_splitting_an_emoji()
    {
        var prompt = string.Concat(Enumerable.Repeat("tarefa 🚀 ", 3000));
        for (var extra = 0; extra < 12; extra++)
        {
            var link = AgentHandoff.Link("codex", new string('x', extra) + prompt, null);
            Assert.True(link.Length <= AgentHandoff.MaxLinkLength);
        }
    }

    [Fact]
    public void Marking_a_task_sent_keeps_where_it_went()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("x.tasks.json");
        TaskStore.Update(path, f => f.Tasks.Add(new DetectedTask { Id = "abc" }), () => new TaskFile());
        TaskStore.Update(path, f => AgentHandoff.MarkSent(f, "abc", "claude"));
        var task = TaskStore.Load(path)!.Find("abc")!;
        Assert.Equal(TaskState.Sent, task.State);
        Assert.Equal("claude", task.SentTo);
        Assert.Equal(2, TaskStore.Load(path)!.Revision);
    }
}

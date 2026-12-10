using Earshot.Core.Configuration;
using Earshot.Core.TaskDetection;

namespace Earshot.Tests.TaskDetection;

/// <summary>Which send buttons a task shows, and the user's own tools: their links and what is refused.</summary>
public sealed class TaskToolsTests
{
    [Fact]
    public void The_main_button_comes_first_and_hidden_ones_are_left_out()
    {
        var options = new TaskDetectionOptions { Target = "claude", Tools = [new TaskTool { Name = "ChatGPT", Link = "https://chatgpt.com/?q={prompt}" }] };
        Assert.Equal(["claude", "codex", "ChatGPT"], options.SendTargets());

        options.Target = "chatgpt";
        Assert.Equal(["ChatGPT", "codex", "claude"], options.SendTargets());

        options.ShowCodex = false;
        options.ShowClaude = false;
        Assert.Equal(["ChatGPT"], options.SendTargets());

        options.Tools.Clear();
        Assert.Empty(options.SendTargets());
    }

    [Fact]
    public void The_task_shortcut_cannot_be_the_screenshot_one()
    {
        var options = new EarshotOptions();
        options.Screenshots.Enabled = true;
        options.Screenshots.Hotkey = "Shift+Win+X";
        options.TaskDetection.Hotkey = "win+shift+x";
        Assert.Contains(ConfigValidator.Validate(options), e => e.StartsWith("TaskDetection.Hotkey must differ", StringComparison.Ordinal));

        options.TaskDetection.Hotkey = "Shift+Win+K";
        Assert.DoesNotContain(ConfigValidator.Validate(options), e => e.StartsWith("TaskDetection.Hotkey", StringComparison.Ordinal));

        options.TaskDetection.Hotkey = "Shift+Win+X";
        options.Screenshots.Enabled = false; // the screenshot shortcut is not registered then
        Assert.DoesNotContain(ConfigValidator.Validate(options), e => e.StartsWith("TaskDetection.Hotkey", StringComparison.Ordinal));
    }

    [Fact]
    public void A_tool_link_gets_the_prompt_folder_and_title_encoded()
    {
        var options = new TaskDetectionOptions { Tools = [new TaskTool { Name = "Mine", Link = "myapp://new?text={prompt}&dir={folder}&t={title}" }] };
        var link = AgentHandoff.LinkFor("Mine", "Faça isto & aquilo", @"D:\Financeiro", "Coluna nova", options);
        Assert.Equal("myapp://new?text=Fa%C3%A7a%20isto%20%26%20aquilo&dir=D%3A%5CFinanceiro&t=Coluna%20nova", link);
        Assert.StartsWith("codex://new?prompt=", AgentHandoff.LinkFor("codex", "x", null, "t", options), StringComparison.Ordinal);
        Assert.Null(AgentHandoff.LinkFor("Unknown", "x", null, "t", options));
    }

    [Theory]
    [InlineData("https://chatgpt.com/?q={prompt}", true)]
    [InlineData("myapp:new?{prompt}", true)]
    [InlineData("https://chatgpt.com/", false)] // no {prompt}
    [InlineData(@"C:\Windows\notepad.exe {prompt}", false)] // a program
    [InlineData("file:///C:/x.bat?{prompt}", false)]
    [InlineData("notepad.exe {prompt}", false)]
    [InlineData("", false)]
    public void Only_links_with_the_prompt_are_allowed(string link, bool allowed)
    {
        Assert.Equal(allowed, AgentHandoff.LinkProblem(link) is null);
    }

    [Fact]
    public void The_settings_check_the_tools()
    {
        var options = new EarshotOptions();
        options.TaskDetection.Tools = [new TaskTool { Name = "Codex", Link = "https://x/?q={prompt}" }, new TaskTool { Name = "Web", Link = @"C:\a.exe {prompt}" }];
        options.TaskDetection.Target = "Nothing";
        var errors = ConfigValidator.Validate(options);
        Assert.Contains(errors, e => e.Contains("already a button", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("link of 'Web'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("TaskDetection.Target", StringComparison.Ordinal));

        options.TaskDetection.Tools = [new TaskTool { Name = "Web", Link = "https://x/?q={prompt}" }];
        options.TaskDetection.Target = "web";
        Assert.DoesNotContain(ConfigValidator.Validate(options), e => e.StartsWith("TaskDetection", StringComparison.Ordinal));
    }
}

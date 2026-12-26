using Earshot.App.Services;
using Earshot.Core.Pipeline;

namespace Earshot.App.Tests.Support;

/// <summary>An engine that is not running and never starts: nothing reaches a real Earshot.</summary>
internal sealed class StoppedEngine : EngineClient
{
    public override string? CliPath => null;

    public override bool IsRunning => false;

    public override bool Start() => false;
}

/// <summary>A running recorder that publishes <see cref="Published"/>.</summary>
internal sealed class PublishingEngine : EngineClient
{
    public override string? CliPath => null;

    public override bool IsRunning => true;

    public StatusSnapshot? Published { get; set; }

    public override StatusSnapshot? Status() => Published;

    public override bool Start() => false;
}

/// <summary>Dialogs a test never sees: every question is answered "no", every picker cancelled.</summary>
internal sealed class NoDialogs : IDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string yes) => Task.FromResult(false);

    public Task AlertAsync(string title, string message) => Task.CompletedTask;

    public string? PickFolder(string? initial) => null;

    public string? PickFile(string filter) => null;
}

/// <summary>An engine that says it started, without starting anything.</summary>
internal sealed class StartingEngine : EngineClient
{
    public override string? CliPath => null;

    public override bool IsRunning => Starts > 0;

    public int Starts { get; private set; }

    public override bool Start()
    {
        Starts++;
        return true;
    }
}

/// <summary>An engine whose command line only writes down what it was asked, and answers <see cref="Answer"/>.</summary>
internal sealed class RecordingCli(string cliPath) : EngineClient
{
    public override string? CliPath => cliPath;

    public override bool IsRunning => false;

    public List<string> Calls { get; } = [];

    public Func<string, bool> Answer { get; set; } = _ => true;

    public override bool Start()
    {
        Calls.Add("start");
        return Answer("start");
    }

    public override bool RunCli(params string[] arguments)
    {
        var call = string.Join(' ', arguments);
        Calls.Add(call);
        return Answer(call);
    }
}

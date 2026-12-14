using Earshot.App.Services;

namespace Earshot.App.Tests.Support;

/// <summary>An engine that is not running and never starts: nothing reaches a real Earshot.</summary>
internal sealed class StoppedEngine : EngineClient
{
    public override string? CliPath => null;

    public override bool IsRunning => false;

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

using Earshot.Core.Platform;

namespace Earshot.Cli.Infrastructure;

/// <summary>Prevents two recorders (this command line or the Earshot app) from recording the same meeting twice.</summary>
internal static class SingleInstance
{
    /// <summary>True when another Earshot process is recording/watching (holds the lock).</summary>
    public static bool IsRunningElsewhere() => EngineControl.IsRunningElsewhere();

    public static bool TryAcquire() => EngineControl.TryAcquire();

    public static void Release() => EngineControl.Release();
}

/// <summary>Set by "run" when a downloaded update should be installed after shutdown.</summary>
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}

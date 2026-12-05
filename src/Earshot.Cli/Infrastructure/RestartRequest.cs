namespace Earshot.Cli.Infrastructure;

/// <summary>Set by "run" when a downloaded update should be installed after shutdown.</summary>
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}

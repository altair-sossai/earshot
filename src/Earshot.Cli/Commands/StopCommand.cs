using Earshot.Cli.Background;
using Earshot.Cli.Infrastructure;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>Stops the background recorder (the current recording is finalized and transcribed on next start).</summary>
public sealed class StopCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!SingleInstance.IsRunningElsewhere() || !BackgroundMode.RequestStop())
        {
            Ui.Info("Earshot is not running.");
            return 0;
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (SingleInstance.IsRunningElsewhere() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(250);
        }

        if (SingleInstance.IsRunningElsewhere())
        {
            Ui.Warning("Earshot is still finishing; it will stop in a moment.");
            return 1;
        }

        Ui.Success("Earshot stopped.");
        return 0;
    }
}

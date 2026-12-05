using Earshot.Cli.Infrastructure;
using Earshot.Core.Platform;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class StartupEnableCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var exe = Environment.ProcessPath;
        if (exe is null || !Path.GetFileNameWithoutExtension(exe).Equals("earshot", StringComparison.OrdinalIgnoreCase))
        {
            Ui.Error("Run this from the installed earshot.exe (not via 'dotnet run').");
            return 1;
        }

        StartupRegistration.Enable(exe);
        Ui.Success("Earshot will start in the background (icon near the clock) when you log on to Windows.");
        return 0;
    }
}

public sealed class StartupDisableCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        StartupRegistration.Disable();
        Ui.Success("Earshot will no longer start with Windows.");
        return 0;
    }
}

public sealed class StartupStatusCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var command = StartupRegistration.GetCommand();
        AnsiConsole.MarkupLine(command is null
            ? "Start with Windows: [grey]disabled[/] (enable with 'earshot startup enable')"
            : $"Start with Windows: [green]enabled[/] [grey]{Markup.Escape(command)}[/]");
        return 0;
    }
}

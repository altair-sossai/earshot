using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class DevicesCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var table = new Table().Border(TableBorder.Rounded).AddColumn("Type").AddColumn("Name").AddColumn("Default").AddColumn("Id");
        foreach (var device in AudioDevices.List())
        {
            table.AddRow(
                device.IsInput ? "Microphone" : "Speakers",
                Markup.Escape(device.Name),
                device.IsDefault ? "[green]yes[/]" : "",
                $"[grey]{Markup.Escape(device.Id)}[/]");
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[grey]Use part of a name with 'earshot config set Audio.MicDevice <name>'.[/]");
        return 0;
    }
}

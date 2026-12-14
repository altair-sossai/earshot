using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>"earshot status": the settings that matter most, meetings not transcribed yet and the latest transcripts.</summary>
public sealed class StatusCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var configStore = new ConfigStore();
        var options = configStore.Load();
        ShowOverview(configStore, options);
        ShowPendingSessions(options);
        ShowRecentTranscripts(options);
        return 0;
    }

    private static void ShowOverview(ConfigStore configStore, EarshotOptions options)
    {
        var modelPath = ModelCatalog.ResolvePath(options.Model);
        var grid = new Grid().AddColumn(new GridColumn().PadRight(2)).AddColumn();
        grid.AddRow("[grey]Version[/]", AppInfo.Version);
        grid.AddRow("[grey]Config[/]", Markup.Escape(configStore.Exists ? configStore.Path : "(defaults, not saved yet)"));
        grid.AddRow("[grey]Mode[/]", options.Trigger.Mode.ToString());
        grid.AddRow("[grey]Language[/]", Markup.Escape(options.Transcription.Language));
        grid.AddRow("[grey]Model[/]", Markup.Escape(options.Model.Name) + (File.Exists(modelPath) ? " [green](downloaded)[/]" : " [red](missing)[/]"));
        grid.AddRow("[grey]Transcripts[/]", Markup.Escape(options.Output.TranscriptsDir));
        grid.AddRow("[grey]Start with Windows[/]", StartupRegistration.IsEnabled ? "[green]yes[/]" : "no");
        grid.AddRow("[grey]Speakers[/]", options.Transcription.Diarization
            ? "told apart" + (ModelCatalog.DiarizationModelsPresent(options.Model) ? "" : " [yellow](models not downloaded yet)[/]")
            : "Me / Others");
        grid.AddRow("[grey]Retention[/]", DescribeRetention(options.Retention));
        AnsiConsole.Write(new Panel(grid).Header("Earshot").Border(BoxBorder.Rounded));
    }

    /// <summary>What is deleted and when: "audio after 30 day(s), transcripts kept", "keep forever"...</summary>
    internal static string DescribeRetention(RetentionOptions retention)
    {
        var audio = retention.DeleteAudio || retention.DeleteTranscriptAudio;
        return retention.Days <= 0 || (!retention.DeleteTranscripts && !audio) ? "keep forever"
            : !retention.DeleteTranscripts ? $"delete audio after {retention.Days} day(s), keep transcripts"
            : $"delete after {retention.Days} day(s)";
    }

    private static void ShowPendingSessions(EarshotOptions options)
    {
        var sessions = new SessionStore(options.Output.ExpandedAudioDir).All()
            .Where(s => s.Status != SessionStatus.Done)
            .ToList();
        if (sessions.Count == 0)
        {
            return;
        }

        var table = new Table().Border(TableBorder.Rounded).Title("Sessions not transcribed yet").AddColumn("Session").AddColumn("Status").AddColumn("Duration").AddColumn("Error");
        foreach (var session in sessions)
        {
            table.AddRow(Markup.Escape(session.Id), session.Status.ToString(), Durations.Short(session.Duration), Markup.Escape(session.Error ?? ""));
        }

        AnsiConsole.Write(table);
        if (sessions.Any(s => s.Status == SessionStatus.Failed))
        {
            AnsiConsole.MarkupLine("[grey]Failed meetings keep their audio: 'earshot retry' transcribes them again ('--discard' deletes them).[/]");
        }
    }

    private static void ShowRecentTranscripts(EarshotOptions options)
    {
        var transcriptsDir = options.Output.ExpandedTranscriptsDir;
        var recent = RecentTranscripts.List(transcriptsDir, 5);
        if (recent.Count == 0)
        {
            return;
        }

        AnsiConsole.MarkupLine("[bold]Recent transcripts[/]");
        foreach (var file in recent)
        {
            AnsiConsole.MarkupLine($"  [grey]{file.LastWriteTime:yyyy-MM-dd HH:mm}[/] {Markup.Escape(file.FullName)}");
        }
    }
}

using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Retention;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class CleanupSettings : CommandSettings
{
    [CommandOption("--dry-run")]
    [Description("Only list what would be deleted.")]
    public bool DryRun { get; init; }

    [CommandOption("--days <DAYS>")]
    [Description("Override Retention.Days for this run.")]
    public int? Days { get; init; }

    public override ValidationResult Validate() =>
        Days is < 1 ? ValidationResult.Error("--days must be at least 1.") : ValidationResult.Success();
}

/// <summary>Deletes transcripts and recordings older than the retention period, and task lists older than TaskDetection.KeepDays.</summary>
public sealed class CleanupCommand : Command<CleanupSettings>
{
    public override int Execute(CommandContext context, CleanupSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (settings.Days is { } days)
        {
            options.Retention.Days = days;
        }

        if (options.Retention.Days <= 0 && options.TaskDetection.KeepDays <= 0)
        {
            Ui.Info("Retention is disabled (Retention.Days = 0 and TaskDetection.KeepDays = 0): nothing is deleted.");
            return 0;
        }

        var result = RetentionService.Run(options, DateTimeOffset.Now, settings.DryRun);
        foreach (var path in result.Transcripts.Concat(result.AudioFiles).Concat(result.Sessions).Concat(result.TaskLists))
        {
            AnsiConsole.MarkupLine($"  [grey]{(settings.DryRun ? "would delete" : "deleted")}[/] {Markup.Escape(path)}");
        }

        var summary = (options.Retention.Days > 0 ? $"{result.Transcripts.Count} transcript(s){(result.AudioFiles.Count > 0 ? $", {result.AudioFiles.Count} audio file(s)" : "")} and {result.Sessions.Count} recording(s) older than {options.Retention.Days} day(s), " : "")
            + (options.TaskDetection.KeepDays > 0 ? $"the tasks of {result.TaskLists.Count} meeting(s) older than {options.TaskDetection.KeepDays} day(s), " : "")
            + $"{result.Bytes / (1024d * 1024):0.0} MB";
        if (settings.DryRun)
        {
            Ui.Info($"Would delete {summary}.");
        }
        else
        {
            Ui.Success($"Deleted {summary}.");
        }

        return 0;
    }
}

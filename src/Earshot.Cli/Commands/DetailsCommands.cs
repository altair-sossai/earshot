using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>Lists the language models for meeting details: size, downloaded, in use.</summary>
public sealed class DetailsModelsCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumns("Model", "Size", "", "Description");
        foreach (var model in DetailsCatalog.Models)
        {
            var downloaded = File.Exists(DetailsCatalog.ModelPath(options.Model, model));
            var state = (model.Name == options.Details.Model ? "[green]in use[/] " : "") + (downloaded ? "downloaded" : "[grey]not downloaded[/]");
            table.AddRow(Markup.Escape(model.Name), model.SizeText, state, Markup.Escape(model.Description));
        }

        AnsiConsole.Write(table);
        Ui.Info($"llama.cpp: {(DetailsCatalog.RuntimeInstalled(options.Model) ? "installed" : "not installed")} ({DetailsCatalog.RuntimeFolder}). " +
                $"Writing details after each meeting: {(options.Details.Generate ? "on" : "off")} (Details.Generate).");
        return 0;
    }
}

public sealed class DetailsDownloadSettings : CommandSettings
{
    [CommandArgument(0, "[model]")]
    [Description("Language model to download (default: the configured one, Details.Model). It also becomes the one in use.")]
    public string? Model { get; init; }
}

/// <summary>Downloads llama.cpp and a language model, checking their SHA-256.</summary>
public sealed class DetailsDownloadCommand : AsyncCommand<DetailsDownloadSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, DetailsDownloadSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        if (settings.Model is { } name)
        {
            if (DetailsCatalog.Find(name) is not { } chosen)
            {
                Ui.Error($"Unknown language model '{name}'. Valid: {string.Join(", ", DetailsCatalog.Models.Select(m => m.Name))}.");
                return 1;
            }

            options.Details.Model = chosen.Name;
        }

        var missing = DetailsCatalog.Missing(options);
        if (missing.Count == 0)
        {
            Ui.Info($"Everything for {options.Details.Model} is already downloaded.");
        }
        else
        {
            Ui.Info("Downloading " + string.Join(" and ", missing.Select(m => $"{m.Name} ({m.SizeText}, {m.Uri.Host})")) + ".");
            using var cts = Ui.CancelOnCtrlC(cancellationToken);
            try
            {
                await AnsiConsole.Progress()
                    .AutoClear(false)
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new RemainingTimeColumn())
                    .StartAsync(async progress =>
                    {
                        var tasks = missing.ToDictionary(m => m, m => progress.AddTask(Markup.Escape(m.Name), maxValue: 1));
                        await DetailsSetup.DownloadMissingAsync(options, new InlineProgress<(LanguageModel File, double Value)>(p => tasks[p.File].Value = p.Value), cts.Token);
                    });
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Ui.Error($"Could not download: {ex.Message}");
                return 1;
            }
        }

        if (settings.Model is not null)
        {
            var saved = store.Load();
            saved.Details.Model = options.Details.Model;
            store.Save(saved);
        }

        Ui.Info(options.Details.Generate
            ? "Earshot writes the details of each new meeting. For older ones: earshot details run"
            : "To write the details of each new meeting: earshot config set Details.Generate true. For older ones: earshot details run");
        return 0;
    }
}

public sealed class DetailsRunSettings : CommandSettings
{
    [CommandArgument(0, "[transcripts]")]
    [Description("Transcript files. Default: every meeting without details (see --since).")]
    public string[] Transcripts { get; init; } = [];

    [CommandOption("--since <WHEN>")]
    [Description("Only meetings since a date (2026-12-01) or period (7d, 2w, 1m).")]
    public string? Since { get; init; }

    [CommandOption("--force")]
    [Description("Write them again for meetings that already have them.")]
    public bool Force { get; init; }

    [CommandOption("--model <NAME>")]
    [Description("Language model to use this time (default: Details.Model).")]
    public string? Model { get; init; }

    [CommandOption("--cpu")]
    [Description("Run on the processor only, even when Details.UseGpu is on.")]
    public bool Cpu { get; init; }
}

/// <summary>Writes the details of meetings with the local language model (older meetings, or again).</summary>
public sealed class DetailsRunCommand : AsyncCommand<DetailsRunSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, DetailsRunSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (settings.Model is { } name)
        {
            if (DetailsCatalog.Find(name) is not { } chosen)
            {
                Ui.Error($"Unknown language model '{name}'. Valid: {string.Join(", ", DetailsCatalog.Models.Select(m => m.Name))}.");
                return 1;
            }

            options.Details.Model = chosen.Name;
        }

        if (settings.Cpu)
        {
            options.Details.UseGpu = false;
        }

        if (DetailsCatalog.Missing(options) is { Count: > 0 } missing)
        {
            Ui.Error($"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded: run 'earshot details download{(settings.Model is null ? "" : " " + options.Details.Model)}'.");
            return 1;
        }

        var dir = Environment.ExpandEnvironmentVariables(options.Output.TranscriptsDir);
        List<string> transcripts;
        if (settings.Transcripts.Length > 0)
        {
            transcripts = [];
            foreach (var path in settings.Transcripts.Select(Path.GetFullPath))
            {
                if (TranscriptLibrary.Describe(path) is null)
                {
                    Ui.Error($"{path} is not an Earshot transcript.");
                    return 1;
                }

                transcripts.Add(path);
            }
        }
        else
        {
            var since = settings.Since is null ? null : TranscriptLibrary.ParseWhen(settings.Since, DateTimeOffset.Now);
            if (settings.Since is not null && since is null)
            {
                Ui.Error("--since must be a date (2026-12-01), 'today', 'yesterday' or a period such as '7d'.");
                return 1;
            }

            transcripts = TranscriptLibrary.List(dir, new MeetingFilter(since, Limit: 100_000, AgentDetails: false))
                .Where(m => settings.Force || m.Details is null)
                .Select(m => m.Path)
                .Reverse() // oldest first, like they were recorded
                .ToList();
        }

        if (transcripts.Count == 0)
        {
            Ui.Info("Every meeting already has its details (use --force to write them again).");
            return 0;
        }

        Ui.Info($"Writing the details of {transcripts.Count} meeting(s) with {options.Details.Model} ({(options.Details.UseGpu ? "graphics card" : "processor")}).");
        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        var done = 0;
        var failed = 0;
        try
        {
            await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
            {
                done++;
                var name = Markup.Escape(Path.GetRelativePath(dir, result.TranscriptPath));
                if (result.Details is { } details)
                {
                    AnsiConsole.MarkupLine($"[grey]{done}/{transcripts.Count}[/] {name} [grey]({result.Elapsed.TotalSeconds:0}s)[/]");
                    AnsiConsole.MarkupLine($"  [green]{Markup.Escape(MeetingDetailsFile.Describe(details))}[/]");
                    if (details.People.Count > 0)
                    {
                        AnsiConsole.MarkupLine($"  [grey]People:[/] {Markup.Escape(string.Join(", ", details.People))}");
                    }

                    if (details.Summary is { } summary)
                    {
                        AnsiConsole.MarkupLine($"  {Markup.Escape(summary)}");
                    }
                }
                else
                {
                    failed++;
                    AnsiConsole.MarkupLine($"[grey]{done}/{transcripts.Count}[/] {name} [red]{Markup.Escape(result.Error ?? "failed")}[/]");
                }
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            Ui.Info("Stopped.");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException)
        {
            Ui.Error($"Could not run the language model: {ex.Message}");
            return 1;
        }

        return failed == 0 ? 0 : 1;
    }
}


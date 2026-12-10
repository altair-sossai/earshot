using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Pipeline;
using Earshot.Core.TaskDetection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class TasksReplaySettings : CommandSettings
{
    [CommandArgument(0, "<meeting>")]
    [Description("A recorded meeting: its folder in the recordings folder, or its ID (20261209-090057-ms-teams).")]
    public string Meeting { get; init; } = "";

    [CommandOption("--speed <N>")]
    [Description("How many times faster than real time (default 1: delays are exactly those of a live meeting).")]
    public double Speed { get; init; } = 1;

    [CommandOption("--minutes <N>")]
    [Description("Only the first N minutes (then the final transcript is not read).")]
    public int? Minutes { get; init; }

    [CommandOption("--out <FOLDER>")]
    [Description("Where to write the replay (default: a new folder in the temporary folder).")]
    public string? Out { get; init; }

    [CommandOption("--provider <ID>")]
    [Description("Who reads the meeting this time: summaries, local, anthropic, openai or google (default: TaskDetection.Provider).")]
    public string? Provider { get; init; }

    [CommandOption("--model <ID>")]
    [Description("The provider's model ID to use this time (default: the configured one).")]
    public string? Model { get; init; }

    [CommandOption("--sensitivity <LEVEL>")]
    [Description("strict, normal or broad (default: TaskDetection.Sensitivity).")]
    public string? Sensitivity { get; init; }
}

/// <summary>
/// Tries task detection on a recorded meeting, as if it were happening now: its audio is written again little by
/// little, transcribed live and read by the language model. The meeting itself, its transcript and the settings are
/// not changed; the tasks and a report go to another folder.
/// </summary>
public sealed class TasksReplayCommand : AsyncCommand<TasksReplaySettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, TasksReplaySettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        options.TaskDetection.Enabled = true; // this run only: the file is not changed
        if (settings.Provider is { } provider)
        {
            options.TaskDetection.Provider = provider;
        }

        if (settings.Sensitivity is { } sensitivity)
        {
            options.TaskDetection.Sensitivity = sensitivity;
        }

        if (settings.Model is { } model)
        {
            switch (TaskModels.Provider(options))
            {
                case ApiCatalog.AnthropicId: options.TaskDetection.AnthropicModel = model; break;
                case ApiCatalog.OpenAIId: options.TaskDetection.OpenAIModel = model; break;
                case ApiCatalog.GoogleId: options.TaskDetection.GoogleModel = model; break;
                default: options.Details.Model = model; break;
            }
        }

        var errors = ConfigValidator.Validate(options);
        if (errors.Count > 0 || settings.Speed is <= 0 or > 20)
        {
            Ui.Error(errors.Count > 0 ? string.Join(" ", errors) : "--speed must be more than 0 and at most 20.");
            return 1;
        }

        var store = new SessionStore(options.Output.ExpandedAudioDir);
        var folder = Directory.Exists(settings.Meeting) ? settings.Meeting : Path.Combine(store.AudioDir, settings.Meeting);
        if (store.Load(folder) is not { } session)
        {
            Ui.Error($"No recorded meeting at '{settings.Meeting}'. See 'earshot recordings' or the recordings folder ({store.AudioDir}).");
            return 1;
        }

        var outDir = settings.Out ?? Path.Combine(Path.GetTempPath(), "earshot-replay", session.Id + "-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(outDir);
        Ui.Info($"Replaying {session.Title ?? session.App} ({session.Id}) at {settings.Speed}x with {TaskModels.ModelId(options)} via {TaskModels.Provider(options)}, sensitivity {options.TaskDetection.Sensitivity}, into {outDir}.");

        ReplayResult result;
        try
        {
            result = await TaskReplay.RunAsync(
                options,
                session,
                outDir,
                settings.Speed,
                settings.Minutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null,
                new Progress<string>(line => AnsiConsole.MarkupLine($"[grey]{Markup.Escape(line)}[/]")),
                cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            Ui.Error(ex.Message);
            return 1;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumns("Said at", "Found after", "Task", "Asked by", "Project", "Questions");
        foreach (var task in result.Tasks.Tasks.OrderBy(t => t.Offset))
        {
            table.AddRow(
                task.At,
                task.Final ? "at the end" : task.DelaySeconds is { } delay ? $"{delay:0}s" : "",
                Markup.Escape(task.Title + (task.Description.Length > 0 ? "\n" + task.Description : "")),
                Markup.Escape(task.RequestedBy),
                Markup.Escape(task.Project ?? ""),
                Markup.Escape(string.Join("\n", task.Questions)));
        }

        AnsiConsole.Write(table);
        var live = result.Tasks.Tasks.Where(t => t.DelaySeconds is not null).Select(t => t.DelaySeconds!.Value).ToList();
        var whisper = result.Passes.Where(p => p.WhisperSeconds > 0).Select(p => p.WhisperSeconds).DefaultIfEmpty().Average();
        Ui.Info($"{result.Tasks.Tasks.Count} task(s) in {result.Length.TotalMinutes:0.#} min of meeting, {result.Tasks.Checks} check(s) of the model ({(result.Tasks.Checks > 0 ? result.Tasks.CheckSeconds / result.Tasks.Checks : 0):0.0}s each on average), {result.Passes.Count} live pass(es) (Whisper {whisper:0.0}s on average)" +
                (live.Count > 0 ? $"; found {live.Average():0}s after being said on average (at most {live.Max():0}s)." : "."));

        var report = Path.Combine(outDir, "replay.json");
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new
        {
            meeting = session.Id,
            title = session.Title,
            model = TaskModels.ModelId(options),
            provider = TaskModels.Provider(options),
            sensitivity = options.TaskDetection.Sensitivity,
            speed = settings.Speed,
            minutes = result.Length.TotalMinutes,
            tasksFile = result.TasksPath,
            passes = result.Passes,
            tasks = result.Tasks.Tasks,
            checks = result.Tasks.Checks,
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), cancellationToken);
        Ui.Info($"Tasks: {result.TasksPath}\nReport: {report}");
        return 0;
    }
}

using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Earshot.Core.Updates;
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

public sealed class ModelsListCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = new ConfigStore().Load();
        var table = new Table().Border(TableBorder.Rounded).AddColumn("Name").AddColumn("Size").AddColumn("Status").AddColumn("Description");
        foreach (var model in ModelCatalog.Models)
        {
            var downloaded = File.Exists(ModelCatalog.FilePath(options.Model, model));
            var active = string.IsNullOrWhiteSpace(options.Model.Path) && model.Name.Equals(options.Model.Name, StringComparison.OrdinalIgnoreCase);
            table.AddRow(
                active ? $"[bold green]{model.Name}[/]" : model.Name,
                model.Size,
                (downloaded ? "[green]downloaded[/]" : "[grey]-[/]") + (active ? " [bold](active)[/]" : ""),
                Markup.Escape(model.Description));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Models folder: {Markup.Escape(ModelCatalog.Directory(options.Model))}[/]");
        return 0;
    }
}

public sealed class ModelsDownloadSettings : CommandSettings
{
    [CommandArgument(0, "[NAME]")]
    [Description("Catalog name (see 'earshot models list'). Default: the configured model.")]
    public string? Name { get; init; }

    [CommandOption("--use")]
    [Description("Also make it the configured model.")]
    public bool Use { get; init; }

    [CommandOption("--diarization")]
    [Description("Also download the speaker-diarization models.")]
    public bool Diarization { get; init; }
}

public sealed class ModelsDownloadCommand : AsyncCommand<ModelsDownloadSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, ModelsDownloadSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = store.Load();
        var model = ModelCatalog.Find(settings.Name ?? options.Model.Name);
        if (model is null)
        {
            Ui.Error($"Unknown model '{settings.Name ?? options.Model.Name}'. See 'earshot models list'.");
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        var path = ModelCatalog.FilePath(options.Model, model);
        if (File.Exists(path))
        {
            Ui.Info($"{model.Name} is already downloaded.");
        }
        else
        {
            await Ui.DownloadModelAsync(model, path, cts.Token);
        }

        if (settings.Use)
        {
            options.Model.Name = model.Name;
            options.Model.Path = null;
            store.Save(options);
            Ui.Success($"Now using {model.Name}.");
        }

        if (!File.Exists(ModelCatalog.VadPath(options.Model)))
        {
            await AnsiConsole.Status().StartAsync("Downloading voice-activity model...", _ => ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cts.Token));
            Ui.Success("Voice-activity model downloaded.");
        }

        if ((settings.Diarization || options.Transcription.Diarization || options.Transcription.DiarizeMicrophone) && !ModelCatalog.DiarizationModelsPresent(options.Model))
        {
            await AnsiConsole.Status().StartAsync("Downloading speaker-diarization models (~32 MB)...", _ => ModelDownloader.DownloadDiarizationModelsAsync(options.Model, cts.Token));
            Ui.Success("Speaker-diarization models downloaded.");
        }

        return 0;
    }
}

public sealed class ModelsMoveSettings : CommandSettings
{
    [CommandArgument(0, "<FOLDER>")]
    [Description("New models folder, e.g. E:\\Earshot\\models. Environment variables are allowed.")]
    public string Folder { get; init; } = "";
}

public sealed class ModelsMoveCommand : Command<ModelsMoveSettings>
{
    public override int Execute(CommandContext context, ModelsMoveSettings settings, CancellationToken cancellationToken)
    {
        if (SingleInstance.IsRunningElsewhere())
        {
            Ui.Error("Close Earshot first (the models may be in use), then run this command again.");
            return 1;
        }

        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var from = ModelCatalog.Directory(options.Model);
        var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Folder));
        IReadOnlyList<MovedModel> moved = [];
        try
        {
            AnsiConsole.Status().Start("Moving models...", status =>
            {
                moved = ModelMover.Move(from, to, file => status.Status($"Moving {Markup.Escape(file)}..."));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error($"Could not move the models: {ex.Message}");
            return 1;
        }

        options.Model.Directory = settings.Folder;
        store.Save(options);
        foreach (var model in moved)
        {
            AnsiConsole.MarkupLine($"  [grey]moved[/] {Markup.Escape(model.FileName)} [grey]({model.Bytes / (1024d * 1024):0} MB)[/]");
        }

        Ui.Success($"Models folder is now {to} ({moved.Count} file(s) moved, {moved.Sum(m => m.Bytes) / (1024d * 1024 * 1024):0.00} GB).");
        return 0;
    }
}

public sealed class RecordingsMoveSettings : CommandSettings
{
    [CommandArgument(0, "<FOLDER>")]
    [Description(@"New recordings folder, e.g. E:\Earshot\recordings. Environment variables are allowed.")]
    public string Folder { get; init; } = "";
}

/// <summary>Moves the recordings (including ones still to be transcribed) and sets Output.AudioDir.</summary>
public sealed class RecordingsMoveCommand : Command<RecordingsMoveSettings>
{
    public override int Execute(CommandContext context, RecordingsMoveSettings settings, CancellationToken cancellationToken)
    {
        if (SingleInstance.IsRunningElsewhere())
        {
            Ui.Error("Close Earshot first (it may be recording), then run this command again.");
            return 1;
        }

        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var sessions = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
        var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Folder));
        IReadOnlyList<SessionInfo> moved = [];
        try
        {
            AnsiConsole.Status().Start("Moving recordings...", status =>
            {
                moved = sessions.MoveAll(to, id => status.Status($"Moving {Markup.Escape(id)}..."));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error($"Could not move the recordings: {ex.Message}. Those already moved are in {to}; run the command again to move the rest.");
            return 1;
        }

        options.Output.AudioDir = settings.Folder;
        store.Save(options);
        Ui.Success($"Recordings folder is now {to} ({moved.Count} recording(s) moved).");
        return 0;
    }
}

public sealed class RecordingsExportSettings : CommandSettings
{
    [CommandOption("--audio <KINDS>")]
    [Description("What to save, comma-separated: Meeting (both sides mixed), Me, Others. Default: Output.TranscriptAudio.")]
    public string? Audio { get; init; }

    [CommandOption("--format <FORMAT>")]
    [Description("Mp3 or Wav. Default: Output.TranscriptAudioFormat.")]
    public AudioFileFormat? Format { get; init; }
}

/// <summary>Saves the audio of meetings transcribed earlier next to their transcripts and links it from them.</summary>
public sealed class RecordingsExportCommand : Command<RecordingsExportSettings>
{
    public override int Execute(CommandContext context, RecordingsExportSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var kinds = settings.Audio is null
            ? options.Output.TranscriptAudio
            : settings.Audio.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        var unknown = kinds.FirstOrDefault(k => !TranscriptAudioKinds.All.Contains(k, StringComparer.OrdinalIgnoreCase));
        if (unknown is not null || kinds.Count == 0)
        {
            Ui.Error($"Choose the audio to save: {string.Join(", ", TranscriptAudioKinds.All)}.");
            return 1;
        }

        var format = settings.Format ?? options.Output.TranscriptAudioFormat;
        var sessions = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir)).All()
            .Where(s => s.Status == SessionStatus.Done && s.TranscriptPath is not null && File.Exists(s.TranscriptPath))
            .Where(s => !MeetingAudioExporter.FilesOf(s.TranscriptPath!).Any())
            .ToList();
        if (sessions.Count == 0)
        {
            Ui.Success("Every transcript with a recording already has its audio next to it.");
            return 0;
        }

        var exported = 0;
        AnsiConsole.Status().Start("Saving audio...", status =>
        {
            foreach (var session in sessions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var transcript = session.TranscriptPath!;
                status.Status($"Saving the audio of {Markup.Escape(Path.GetFileName(transcript))}...");
                foreach (var track in session.Tracks)
                {
                    WavFile.RepairHeader(Path.Combine(session.Directory, track.FileName));
                }

                var basePath = Path.Combine(Path.GetDirectoryName(transcript)!, Path.GetFileNameWithoutExtension(transcript));
                var files = MeetingAudioExporter.Export(session, basePath, kinds, format);
                if (files.Count > 0)
                {
                    TranscriptWriter.LinkAudioFiles(transcript, files);
                    exported++;
                    AnsiConsole.MarkupLine($"  {Markup.Escape(transcript)} [grey]->[/] {Markup.Escape(string.Join(", ", files.Select(Path.GetFileName)))}");
                }
            }
        });

        Ui.Success($"Saved the audio of {exported} meeting(s) next to their transcripts.");
        return 0;
    }
}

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

public sealed class UpdateSettings : CommandSettings
{
    [CommandOption("--check")]
    [Description("Only check, do not install.")]
    public bool CheckOnly { get; init; }
}

public sealed class UpdateCommand : AsyncCommand<UpdateSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, UpdateSettings settings, CancellationToken cancellationToken)
    {
        var options = new ConfigStore().Load();
        var updater = new UpdateService();
        var current = AppInfo.ParsedVersion ?? new Version(0, 0);
        AnsiConsole.MarkupLine($"Current version: [bold]{AppInfo.Version}[/]");

        UpdateInfo? update;
        try
        {
            update = await AnsiConsole.Status().StartAsync("Checking GitHub Releases...", _ =>
                updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cancellationToken));
        }
        catch (HttpRequestException ex)
        {
            Ui.Error($"Could not check for updates: {ex.Message}");
            return 1;
        }

        if (update is null)
        {
            Ui.Success("You have the latest version.");
            return 0;
        }

        AnsiConsole.MarkupLine($"New version available: [green bold]{update.Version}[/] [grey]{update.ReleasePage}[/]");
        if (settings.CheckOnly)
        {
            return 0;
        }

        if (!updater.CanSelfUpdate)
        {
            Ui.Warning("This build cannot update itself (running from source). Download it from the release page.");
            return 0;
        }

        string file = "";
        await AnsiConsole.Progress()
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new DownloadedColumn())
            .StartAsync(async progressContext =>
            {
                var task = progressContext.AddTask($"Downloading {update.Tag}", maxValue: 1);
                file = await updater.DownloadAsync(update, (received, total) =>
                {
                    if (total is { } t)
                    {
                        task.MaxValue = t;
                    }

                    task.Value = received;
                }, cancellationToken);
            });

        var result = updater.Install(file);
        if (result != InstallResult.Installed)
        {
            Ui.Error($"Update failed: {result}. Download it manually from {update.ReleasePage}");
            return 1;
        }

        Ui.Success($"Updated to {update.Version}. A running 'earshot run' switches to it on its next restart.");
        return 0;
    }
}

public sealed class StatusCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var configStore = new ConfigStore();
        var options = configStore.Load();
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
        grid.AddRow("[grey]Retention[/]", options.Retention.Days > 0 ? $"delete after {options.Retention.Days} day(s)" : "keep forever");
        AnsiConsole.Write(new Panel(grid).Header("Earshot").Border(BoxBorder.Rounded));

        var sessions = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir)).All()
            .Where(s => s.Status != SessionStatus.Done)
            .ToList();
        if (sessions.Count > 0)
        {
            var table = new Table().Border(TableBorder.Rounded).Title("Sessions not transcribed yet").AddColumn("Session").AddColumn("Status").AddColumn("Duration").AddColumn("Error");
            foreach (var session in sessions)
            {
                table.AddRow(Markup.Escape(session.Id), session.Status.ToString(), Ui.FormatDuration(session.Duration), Markup.Escape(session.Error ?? ""));
            }

            AnsiConsole.Write(table);
            if (sessions.Any(s => s.Status == SessionStatus.Failed))
            {
                AnsiConsole.MarkupLine("[grey]Failed meetings keep their audio: 'earshot retry' transcribes them again ('--discard' deletes them).[/]");
            }
        }

        var transcriptsDir = Environment.ExpandEnvironmentVariables(options.Output.TranscriptsDir);
        if (Directory.Exists(transcriptsDir))
        {
            var recent = new DirectoryInfo(transcriptsDir).EnumerateFiles("*.*", SearchOption.AllDirectories)
                .Where(f => f.Extension is ".md" or ".txt" && !MeetingSummary.IsSummary(f.Name))
                .OrderByDescending(f => f.LastWriteTime)
                .Take(5)
                .ToList();
            if (recent.Count > 0)
            {
                AnsiConsole.MarkupLine("[bold]Recent transcripts[/]");
                foreach (var file in recent)
                {
                    AnsiConsole.MarkupLine($"  [grey]{file.LastWriteTime:yyyy-MM-dd HH:mm}[/] {Markup.Escape(file.FullName)}");
                }
            }
        }

        return 0;
    }
}

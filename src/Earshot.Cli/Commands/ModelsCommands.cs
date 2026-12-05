using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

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

        // Unlike the other commands, this one fetches silence detection even while Model.UseVad is off.
        if (ModelRequirements.IsMissing(options, RequiredModel.Vad))
        {
            await AnsiConsole.Status().StartAsync("Downloading voice-activity model...", _ => ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cts.Token));
            Ui.Success("Voice-activity model downloaded.");
        }

        if ((settings.Diarization || ModelRequirements.UsesDiarization(options)) && ModelRequirements.IsMissing(options, RequiredModel.Diarization))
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

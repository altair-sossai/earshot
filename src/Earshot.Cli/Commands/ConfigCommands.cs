using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Earshot.Core.Updates;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class ConfigWizardCommand : AsyncCommand<EmptyCommandSettings>
{
    private static readonly (string Code, string Name)[] Languages =
    [
        ("auto", "Detect automatically"), ("pt", "Português"), ("en", "English"), ("es", "Español"),
        ("fr", "Français"), ("de", "Deutsch"), ("it", "Italiano"), ("ja", "日本語"), ("zh", "中文"),
    ];

    public override async Task<int> ExecuteAsync(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!Ui.Interactive)
        {
            Ui.Error("The wizard needs an interactive console. Use 'earshot config set <key> <value>' instead.");
            return 1;
        }

        var store = new ConfigStore();
        var options = RunWizard(store);
        if (options is not null)
        {
            await Ui.EnsureModelsAsync(options, askFirst: true, cancellationToken);
        }

        return 0;
    }

    /// <summary>Asks the main questions and saves the result. Returns the saved options.</summary>
    public static EarshotOptions? RunWizard(ConfigStore store)
    {
        EarshotOptions options;
        try
        {
            options = store.Load();
        }
        catch (InvalidOperationException ex)
        {
            Ui.Warning($"{ex.Message} Starting from defaults.");
            options = new EarshotOptions();
        }

        AnsiConsole.Write(new Rule("[bold]Earshot setup[/]").LeftJustified());

        var language = AnsiConsole.Prompt(new SelectionPrompt<(string Code, string Name)>()
            .Title("Which [green]language[/] are your meetings in?")
            .AddChoices(Languages.OrderByDescending(l => l.Code == options.Transcription.Language))
            .UseConverter(l => $"{l.Name} ({l.Code})"));
        options.Transcription.Language = language.Code;

        var model = AnsiConsole.Prompt(new SelectionPrompt<ModelInfo>()
            .Title("Which [green]Whisper model[/]? Bigger = more accurate and slower.")
            .PageSize(12)
            .AddChoices(ModelCatalog.Models.OrderByDescending(m => m.Name == options.Model.Name))
            .UseConverter(m => $"{m.Name,-20} {m.Size,8}  {m.Description}" +
                               (File.Exists(ModelCatalog.FilePath(options.Model, m)) ? " [downloaded]" : "")));
        options.Model.Name = model.Name;
        options.Model.Path = null;

        var currentModels = ModelCatalog.Directory(options.Model);
        var modelsFolder = AnsiConsole.Prompt(new TextPrompt<string>("Folder for [green]models[/] (~1 GB; pick a drive with free space):")
            .DefaultValue(currentModels)
            .Validate(path => string.IsNullOrWhiteSpace(path) ? ValidationResult.Error("Required") : ValidationResult.Success()));
        if (!string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(modelsFolder)), currentModels, StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(currentModels) && Directory.EnumerateFiles(currentModels).Any(f => ModelCatalog.IsModelFile(Path.GetFileName(f))))
            {
                if (SingleInstance.IsRunningElsewhere())
                {
                    Ui.Warning("Earshot is running; move the existing models later with 'earshot models move'.");
                }
                else
                {
                    var moved = AnsiConsole.Status().Start("Moving existing models...", _ =>
                        ModelMover.Move(currentModels, Environment.ExpandEnvironmentVariables(modelsFolder)));
                    Ui.Success($"Moved {moved.Count} model file(s).");
                }
            }

            options.Model.Directory = modelsFolder;
        }

        options.Trigger.Mode = AnsiConsole.Prompt(new SelectionPrompt<TriggerMode>()
            .Title("When should Earshot [green]record[/]?")
            .AddChoices(new[] { TriggerMode.MicActivity, TriggerMode.Continuous }.OrderByDescending(m => m == options.Trigger.Mode))
            .UseConverter(m => m == TriggerMode.MicActivity
                ? "Automatically, while an app (Teams, Meet, Zoom...) uses the microphone"
                : "All the time, in chunks (silent chunks are discarded)"));

        var inputs = AudioDevices.List().Where(d => d.IsInput).ToList();
        var mic = AnsiConsole.Prompt(new SelectionPrompt<MicChoice>()
            .Title("Which [green]microphone[/]?")
            .AddChoices(new[] { new MicChoice(null) }.Concat(inputs.Select(d => new MicChoice(d))))
            .UseConverter(c => c.Device is null
                ? "Windows default (follows your default communications device)"
                : Markup.Escape(c.Device.Name) + (c.Device.IsDefault ? " (default)" : "")));
        options.Audio.MicDevice = mic.Device?.Name;

        options.Audio.CaptureSystemAudio = AnsiConsole.Confirm("Also record what the computer plays (the other participants)?", options.Audio.CaptureSystemAudio);

        options.Transcription.Diarization = AnsiConsole.Confirm(
            "Tell the other participants apart (\"Speaker 1\", \"Speaker 2\"...)? Downloads ~32 MB of models.",
            options.Transcription.Diarization);
        if (options.Transcription.Diarization)
        {
            options.Output.SpeakerLabelTemplate = AnsiConsole.Prompt(new TextPrompt<string>("Speaker label ({n} = number):")
                .DefaultValue(options.Output.SpeakerLabelTemplate)
                .Validate(t => t.Contains("{n}", StringComparison.OrdinalIgnoreCase) ? ValidationResult.Success() : ValidationResult.Error("Must contain {n}")));
        }

        options.Output.TranscriptsDir = AnsiConsole.Prompt(new TextPrompt<string>("Folder for [green]transcripts[/]:")
            .DefaultValue(options.Output.TranscriptsDir)
            .Validate(path => string.IsNullOrWhiteSpace(path) ? ValidationResult.Error("Required") : ValidationResult.Success()));

        options.Output.AudioDir = AnsiConsole.Prompt(new TextPrompt<string>("Folder for [green]recordings[/] (audio is written there during the meeting, e.g. a \"recordings\" folder next to the transcripts):")
            .DefaultValue(options.Output.AudioDir)
            .Validate(path => string.IsNullOrWhiteSpace(path) ? ValidationResult.Error("Required") : ValidationResult.Success()));

        var prompt = AnsiConsole.Prompt(new TextPrompt<string>("Vocabulary hint for Whisper (names, products, jargon; optional):")
            .DefaultValue(options.Transcription.InitialPrompt ?? "")
            .AllowEmpty()
            .HideDefaultValue());
        options.Transcription.InitialPrompt = string.IsNullOrWhiteSpace(prompt) ? null : prompt.Trim();

        var audio = AnsiConsole.Prompt(new TextPrompt<string>("Audio to save [green]next to each transcript[/], same name (Meeting = both sides mixed, Me, Others; comma-separated, empty = none):")
            .DefaultValue(string.Join(",", options.Output.TranscriptAudio))
            .AllowEmpty()
            .Validate(text => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .All(k => TranscriptAudioKinds.All.Contains(k, StringComparer.OrdinalIgnoreCase))
                    ? ValidationResult.Success()
                    : ValidationResult.Error("Use Meeting, Me and/or Others")));
        options.Output.TranscriptAudio = audio.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        options.Audio.KeepAudio = AnsiConsole.Confirm("Also keep the original recordings (me.wav, others.wav) to re-transcribe a passage?", options.Audio.KeepAudio);
        options.Retention.Days = AnsiConsole.Prompt(new TextPrompt<int>("Delete transcripts and recordings after how many [green]days[/]? (0 = never)")
            .DefaultValue(options.Retention.Days)
            .Validate(days => days >= 0 ? ValidationResult.Success() : ValidationResult.Error("Use 0 or more")));
        options.Updates.AutoInstall = AnsiConsole.Confirm("Install updates automatically?", options.Updates.AutoInstall);
        options.Updates.AutoCheck = options.Updates.AutoCheck || options.Updates.AutoInstall;

        var errors = ConfigValidator.Validate(options);
        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                Ui.Error(error);
            }

            return null;
        }

        store.Save(options);
        Ui.Success($"Saved {store.Path}");

        var updater = new UpdateService();
        if (updater.ExecutablePath is { } exe && !StartupRegistration.IsEnabled &&
            AnsiConsole.Confirm("Start Earshot automatically when you log on to Windows?"))
        {
            StartupRegistration.Enable(exe);
            Ui.Success("Earshot will start in the background (icon near the clock) at logon.");
        }

        return options;
    }

    private sealed record MicChoice(AudioDeviceInfo? Device);
}

public sealed class ConfigShowCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        EarshotOptions options;
        try
        {
            options = store.Load();
        }
        catch (InvalidOperationException ex)
        {
            Ui.Error(ex.Message);
            return 1;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumn("Key").AddColumn("Value");
        foreach (var (key, value) in ConfigPath.List(options))
        {
            table.AddRow(Markup.Escape(key), Markup.Escape(value));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(store.Exists ? $"[grey]{Markup.Escape(store.Path)}[/]" : "[grey](defaults; no configuration file yet)[/]");
        return 0;
    }
}

public sealed class ConfigSetSettings : CommandSettings
{
    [CommandArgument(0, "<KEY>")]
    [Description("Setting key, e.g. Transcription.Language (see 'earshot config show').")]
    public string Key { get; init; } = "";

    [CommandArgument(1, "[VALUE]")]
    [Description("New value. Lists are comma-separated. Omit to clear.")]
    public string Value { get; init; } = "";
}

public sealed class ConfigSetCommand : Command<ConfigSetSettings>
{
    public override int Execute(CommandContext context, ConfigSetSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        try
        {
            var before = store.Load();
            var options = store.Load();
            ConfigPath.Set(options, settings.Key, settings.Value);
            var errors = ConfigValidator.Validate(options);
            if (errors.Count > 0)
            {
                foreach (var error in errors)
                {
                    Ui.Error(error);
                }

                return 1;
            }

            store.Save(options);
            Ui.Success($"{settings.Key} = {ConfigPath.Get(options, settings.Key)}");
            var restart = LiveConfig.Changed(before, options).Where(LiveConfig.IsRestartOnly).ToList();
            Ui.Info(restart.Count > 0
                ? "Restart Earshot (tray icon → Exit Earshot, then open it again) for this change to take effect."
                : "A running Earshot applies it within a few seconds (from the next meeting or transcription).");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Ui.Error(ex.Message);
            return 1;
        }
    }
}

public sealed class ConfigPathCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        AnsiConsole.WriteLine(new ConfigStore().Path);
        return 0;
    }
}

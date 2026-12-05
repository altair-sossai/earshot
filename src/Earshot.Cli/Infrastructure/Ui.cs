using Earshot.Core.Configuration;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Spectre.Console;

namespace Earshot.Cli.Infrastructure;

internal static class Ui
{
    public static bool Interactive => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;

    public static void Error(string message) => AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(message)}");

    public static void Success(string message) => AnsiConsole.MarkupLine($"[green]✓[/] {Markup.Escape(message)}");

    public static void Info(string message) => AnsiConsole.MarkupLine($"[grey]•[/] {Markup.Escape(message)}");

    public static void Warning(string message) => AnsiConsole.MarkupLine($"[yellow]![/] {Markup.Escape(message)}");

    /// <summary>
    /// True when no other Earshot is running; otherwise says "Close Earshot first (<paramref name="reason"/>), then run
    /// this command again." and returns false.
    /// </summary>
    public static bool RequireEarshotClosed(string reason)
    {
        if (!EngineControl.IsRunningElsewhere())
        {
            return true;
        }

        Error($"Close Earshot first ({reason}), then run this command again.");
        return false;
    }

    /// <summary>Loads the configuration and prints validation errors. Returns null when invalid.</summary>
    public static EarshotOptions? LoadValidConfig(ConfigStore store)
    {
        EarshotOptions options;
        try
        {
            options = store.Load();
        }
        catch (InvalidOperationException ex)
        {
            Error(ex.Message);
            return null;
        }

        var errors = ConfigValidator.Validate(options);
        if (errors.Count == 0)
        {
            return options;
        }

        Error($"Invalid configuration ({store.Path}):");
        foreach (var error in errors)
        {
            AnsiConsole.MarkupLine($"   [red]-[/] {Markup.Escape(error)}");
        }

        return null;
    }

    /// <summary>Makes sure the configured model (and the small VAD model) are on disk, downloading if needed.</summary>
    public static async Task<bool> EnsureModelsAsync(EarshotOptions options, bool askFirst, CancellationToken cancellationToken)
    {
        var modelPath = ModelCatalog.ResolvePath(options.Model);
        if (ModelRequirements.IsMissing(options, RequiredModel.Whisper))
        {
            var model = string.IsNullOrWhiteSpace(options.Model.Path) ? ModelCatalog.Find(options.Model.Name) : null;
            if (model is null)
            {
                Error($"Model file not found: {modelPath}");
                return false;
            }

            if (askFirst && Interactive && !AnsiConsole.Confirm($"Model [bold]{model.Name}[/] ({model.Size}) is not downloaded yet. Download it now?"))
            {
                return false;
            }

            await DownloadModelAsync(model, modelPath, cancellationToken);
        }

        if (options.Model.UseVad && ModelRequirements.IsMissing(options, RequiredModel.Vad))
        {
            try
            {
                await AnsiConsole.Status().StartAsync("Downloading voice-activity model...", _ =>
                    ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cancellationToken));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                Warning($"Could not download the VAD model ({ex.Message}); silence detection will use the energy fallback.");
            }
        }

        if (ModelRequirements.UsesDiarization(options) && ModelRequirements.IsMissing(options, RequiredModel.Diarization))
        {
            try
            {
                await AnsiConsole.Status().StartAsync("Downloading speaker-diarization models (~32 MB)...", _ =>
                    ModelDownloader.DownloadDiarizationModelsAsync(options.Model, cancellationToken));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                Warning($"Could not download the diarization models ({ex.Message}); speakers will not be told apart.");
            }
        }

        return true;
    }

    /// <summary>A progress bar for work that takes a while: what is done, how much, and for how long.</summary>
    public static Progress TaskProgress() =>
        AnsiConsole.Progress().Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn());

    /// <summary>A progress bar for downloads, left on screen: how much, how fast, and how long is left.</summary>
    public static Progress DownloadProgress() =>
        AnsiConsole.Progress()
            .AutoClear(false)
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new DownloadedColumn(), new TransferSpeedColumn(), new RemainingTimeColumn());

    public static async Task DownloadModelAsync(ModelInfo model, string path, CancellationToken cancellationToken)
    {
        await DownloadProgress()
            .StartAsync(async context =>
            {
                var task = context.AddTask($"Downloading {model.Name}", maxValue: 1);
                await ModelDownloader.DownloadAsync(model, path, (received, total) =>
                {
                    if (total is { } t && task.MaxValue != t)
                    {
                        task.MaxValue = t;
                    }

                    task.Value = received;
                }, cancellationToken);
                task.Value = task.MaxValue;
            });
        Success($"Model saved to {path}");
    }

    public static string Meter(float level, int width = 12)
    {
        var filled = (int)Math.Round(Math.Clamp(Math.Sqrt(level), 0, 1) * width);
        return $"[green]{new string('█', filled)}[/][grey]{new string('░', width - filled)}[/]";
    }

    /// <summary>Creates a token cancelled by Ctrl+C (first press) in addition to <paramref name="token"/>.</summary>
    public static CancellationTokenSource CancelOnCtrlC(CancellationToken token)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        Console.CancelKeyPress += (_, e) =>
        {
            if (!cts.IsCancellationRequested)
            {
                e.Cancel = true;
                cts.Cancel();
            }
        };
        return cts;
    }
}

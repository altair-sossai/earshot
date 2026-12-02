using System.Collections.Concurrent;
using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Core.Retention;
using Earshot.Core.Transcription;
using Earshot.Core.Updates;
using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Rendering;

namespace Earshot.Cli.Commands;

public sealed class RunSettings : CommandSettings
{
    [CommandOption("-m|--minimized")]
    [Description("Minimize the console window (used when starting with Windows).")]
    public bool Minimized { get; init; }
}

public sealed class RunCommand : AsyncCommand<RunSettings>
{
    private const int EventLines = 8;
    private static readonly TimeSpan FirstUpdateCheckDelay = TimeSpan.FromMinutes(1);

    private readonly ConcurrentQueue<LogEntry> _events = new();

    public override async Task<int> ExecuteAsync(CommandContext context, RunSettings settings, CancellationToken cancellationToken)
    {
        if (!SingleInstance.TryAcquire())
        {
            Ui.Warning("Earshot is already running.");
            return 1;
        }

        var store = new ConfigStore();
        if (!store.Exists)
        {
            if (Ui.Interactive && !settings.Minimized)
            {
                AnsiConsole.MarkupLine("[bold]Welcome to Earshot![/] Let's configure it first.");
                ConfigWizardCommand.RunWizard(store);
            }
            else
            {
                store.Save(new EarshotOptions());
                Log.Info($"Created default configuration at {store.Path}.");
            }
        }

        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        var stopped = new ManualResetEventSlim();
        ConsoleWindow.OnClose(() =>
        {
            // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
            cts.Cancel();
            stopped.Wait(TimeSpan.FromSeconds(4));
        });

        if (!await Ui.EnsureModelsAsync(options, askFirst: !settings.Minimized, cts.Token))
        {
            Ui.Error("A Whisper model is required. Run 'earshot models download'.");
            return 1;
        }

        if (settings.Minimized)
        {
            ConsoleWindow.Minimize();
        }

        Log.Written += OnLog;
        var engine = new RecordingEngine(
            options,
            new CompositeMicUsageSource(new AudioSessionMicUsageSource(), new RegistryMicUsageSource()),
            () => new DualTrackRecorder(options.Audio),
            () => new WhisperTranscriber(options.Model, options.Transcription));

        var engineTask = engine.RunAsync(cts.Token);
        var updateTask = UpdateLoopAsync(options, engine, cts);
        var retentionTask = RetentionLoopAsync(options, cts.Token);

        try
        {
            if (Ui.Interactive)
            {
                await AnsiConsole.Live(Render(engine, options))
                    .AutoClear(false)
                    .Overflow(VerticalOverflow.Ellipsis)
                    .StartAsync(async live =>
                    {
                        while (!engineTask.IsCompleted)
                        {
                            live.UpdateTarget(Render(engine, options));
                            UpdateTitle(engine.Status);
                            await Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None));
                        }

                        live.UpdateTarget(Render(engine, options));
                    });
            }
            else
            {
                AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
                while (!engineTask.IsCompleted)
                {
                    UpdateTitle(engine.Status);
                    await Task.WhenAny(engineTask, Task.Delay(1000, CancellationToken.None));
                }
            }

            await engineTask;
            await updateTask;
            await retentionTask;
        }
        finally
        {
            Log.Written -= OnLog;
            stopped.Set();
        }

        return 0;
    }

    private void OnLog(LogEntry entry)
    {
        _events.Enqueue(entry);
        while (_events.Count > EventLines && _events.TryDequeue(out _))
        {
        }
    }

    private static void UpdateTitle(EngineStatus status) =>
        Console.Title = status.State == EngineState.Recording
            ? $"● REC {Ui.FormatDuration(status.RecordingElapsed)} - Earshot"
            : $"Earshot {AppInfo.Version}";

    private IRenderable Render(EngineStatus status, EarshotOptions options)
    {
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();

        var state = status.State switch
        {
            EngineState.Recording => $"[red bold]● Recording[/] {Markup.Escape(status.CurrentApp ?? "")} [bold]{Ui.FormatDuration(status.RecordingElapsed)}[/]",
            EngineState.Listening => options.Trigger.Mode == TriggerMode.MicActivity
                ? "[green]● Listening[/] [grey](waiting for an app to use the microphone)[/]"
                : "[green]● Listening[/]",
            EngineState.Stopped => "[grey]■ Stopped[/]",
            _ => "[grey]… Starting[/]",
        };
        grid.AddRow(new Markup("[grey]State[/]"), new Markup(state));

        if (status.State == EngineState.Recording)
        {
            grid.AddRow(new Markup("[grey]Levels[/]"), new Markup($"Me {Ui.Meter(status.MicLevel)}  Others {Ui.Meter(status.SystemLevel)}"));
        }

        var queue = status.TranscribingSession is not null
            ? $"Transcribing [bold]{Markup.Escape(status.TranscribingSession)}[/] {status.TranscribingProgress:P0}" + (status.QueueLength > 0 ? $" (+{status.QueueLength} waiting)" : "")
            : status.QueueLength > 0 ? $"{status.QueueLength} session(s) waiting" : "[grey]idle[/]";
        grid.AddRow(new Markup("[grey]Transcription[/]"), new Markup(queue));
        grid.AddRow(new Markup("[grey]Model[/]"), new Markup(Markup.Escape($"{options.Model.Name} · language {options.Transcription.Language}")));
        grid.AddRow(new Markup("[grey]Transcripts[/]"), new Markup($"[link]{Markup.Escape(options.Output.TranscriptsDir)}[/]"));

        if (status.LastTranscript is not null)
        {
            grid.AddRow(new Markup("[grey]Last[/]"), new Markup($"[green]{Markup.Escape(status.LastTranscript)}[/]"));
        }

        if (status.LastError is not null)
        {
            grid.AddRow(new Markup("[grey]Error[/]"), new Markup($"[red]{Markup.Escape(status.LastError)}[/]"));
        }

        var events = new Rows(_events.ToArray().Select(e => new Markup(
            $"[grey]{e.Time:HH:mm:ss}[/] {LevelColor(e.Level)}{Markup.Escape(e.Message)}[/]")).DefaultIfEmpty(new Markup("[grey]No events yet.[/]")));

        return new Rows(
            new Panel(grid)
                .Header($"[bold]Earshot[/] [grey]{AppInfo.Version} · {options.Trigger.Mode}[/]")
                .Border(BoxBorder.Rounded)
                .Expand(),
            new Panel(events).Header("[grey]Events[/]").Border(BoxBorder.Rounded).Expand(),
            new Markup("[grey]Ctrl+C to stop. Closing the window also stops safely.[/]"));
    }

    private IRenderable Render(RecordingEngine engine, EarshotOptions options) => Render(engine.Status, options);

    private static string LevelColor(Core.Diagnostics.LogLevel level) => level switch
    {
        Core.Diagnostics.LogLevel.Error => "[red]",
        Core.Diagnostics.LogLevel.Warning => "[yellow]",
        _ => "[white]",
    };

    /// <summary>Deletes data older than Retention.Days at start-up and then every hour.</summary>
    private static async Task RetentionLoopAsync(EarshotOptions options, CancellationToken cancellationToken)
    {
        if (options.Retention.Days <= 0)
        {
            return;
        }

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Run(() => RetentionService.Run(options, DateTimeOffset.Now), cancellationToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warning($"Retention cleanup failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromHours(1), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Periodically checks GitHub Releases; installs only when nothing is being recorded or transcribed.</summary>
    private static async Task UpdateLoopAsync(EarshotOptions options, RecordingEngine engine, CancellationTokenSource cts)
    {
        var updater = new UpdateService();
        if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
        {
            return;
        }

        try
        {
            await Task.Delay(FirstUpdateCheckDelay, cts.Token);
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
                    if (update is not null)
                    {
                        Log.Info($"Version {update.Version} is available.");
                        if (options.Updates.AutoInstall)
                        {
                            var file = await updater.DownloadAsync(update, null, cts.Token);
                            while (engine.IsBusy)
                            {
                                await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                            }

                            Log.Info($"Restarting to install {update.Version}.");
                            RestartRequest.Pending = new RestartRequest(file);
                            await cts.CancelAsync();
                            return;
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    Log.Warning($"Update check failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}

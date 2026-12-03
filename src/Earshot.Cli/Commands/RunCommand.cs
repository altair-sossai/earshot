using System.Collections.Concurrent;
using System.ComponentModel;
using Earshot.Cli.Background;
using Earshot.Cli.Infrastructure;
using Earshot.Cli.Screenshots;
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
    [CommandOption("-b|--background")]
    [Description("Run without a window, as an icon in the notification area (used when starting with Windows).")]
    public bool Background { get; init; }

    [CommandOption("-m|--minimized")]
    [Description("Same as --background (kept for compatibility).")]
    public bool Minimized { get; init; }

    [CommandOption("--foreground")]
    [Description("Record inside this console window instead (closing it stops recording).")]
    public bool Foreground { get; init; }
}

/// <summary>
/// "earshot run" has three shapes:
/// - default (interactive): make sure the background recorder runs, then show its live dashboard;
///   closing or minimizing the window never stops recording;
/// - --background: the invisible recorder itself (tray icon); when started from a console window
///   (e.g. at logon) it hands over to an invisible copy of itself and exits;
/// - --foreground (or non-interactive output): record inside this process, like a classic CLI.
/// </summary>
public sealed class RunCommand : AsyncCommand<RunSettings>
{
    private const int EventLines = 8;
    private static readonly TimeSpan FirstUpdateCheckDelay = TimeSpan.FromMinutes(1);

    private readonly ConcurrentQueue<LogEntry> _events = new();

    public override async Task<int> ExecuteAsync(CommandContext context, RunSettings settings, CancellationToken cancellationToken)
    {
        if (settings.Background || settings.Minimized)
        {
            if (BackgroundMode.IsBackgroundProcess)
            {
                return await RunEngineAsync(tray: true, liveUi: false, cancellationToken);
            }

            if (SingleInstance.IsRunningElsewhere())
            {
                return 0;
            }

            EnsureConfigExists(interactive: false);
            return BackgroundMode.Start() ? 0 : 1;
        }

        if (settings.Foreground || !Ui.Interactive)
        {
            return await RunEngineAsync(tray: false, liveUi: Ui.Interactive, cancellationToken);
        }

        // Interactive default: background recorder + dashboard in this window.
        EnsureConfigExists(interactive: true);
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        if (!await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
        {
            Ui.Error("A Whisper model is required. Run 'earshot models download'.");
            return 1;
        }

        if (!SingleInstance.IsRunningElsewhere())
        {
            Ui.Info("Starting Earshot in the background...");
            if (!BackgroundMode.Start() || !BackgroundMode.WaitUntilRunning(TimeSpan.FromSeconds(20)))
            {
                Ui.Error("Earshot could not start in the background. Try 'earshot run --foreground' and check the logs.");
                return 1;
            }
        }

        await DashboardAsync(cts.Token);
        return 0;
    }

    private static void EnsureConfigExists(bool interactive)
    {
        var store = new ConfigStore();
        if (store.Exists)
        {
            return;
        }

        if (interactive)
        {
            AnsiConsole.MarkupLine("[bold]Welcome to Earshot![/] Let's configure it first.");
            ConfigWizardCommand.RunWizard(store);
        }

        if (!store.Exists)
        {
            store.Save(new EarshotOptions());
            Log.Info($"Created default configuration at {store.Path}.");
        }
    }

    /// <summary>Shows the live status published by the recorder until the user closes the window.</summary>
    private static async Task DashboardAsync(CancellationToken cancellationToken)
    {
        var footer = "[grey]Earshot keeps running as an icon near the clock: close or minimize this window anytime.\n" +
                     "To stop recording: right-click the icon → Exit Earshot, or run 'earshot stop'.[/]";
        await AnsiConsole.Live(RenderSnapshot(StatusFile.Read(), footer))
            .AutoClear(false)
            .Overflow(VerticalOverflow.Ellipsis)
            .StartAsync(async live =>
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var snapshot = StatusFile.Read();
                    live.UpdateTarget(RenderSnapshot(snapshot, footer));
                    UpdateTitle(snapshot);
                    try
                    {
                        await Task.Delay(500, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            });
    }

    /// <summary>The recorder: detection, recording, transcription, updates and retention.</summary>
    private async Task<int> RunEngineAsync(bool tray, bool liveUi, CancellationToken cancellationToken)
    {
        if (!SingleInstance.TryAcquire())
        {
            if (liveUi)
            {
                Ui.Warning("Earshot is already running.");
            }

            return 1;
        }

        EnsureConfigExists(interactive: liveUi);
        var options = Ui.LoadValidConfig(new ConfigStore());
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
        using var stopListener = BackgroundMode.ListenForStop(() =>
        {
            Log.Info("Stop requested.");
            cts.Cancel();
        });

        if (!await Ui.EnsureModelsAsync(options, askFirst: liveUi, cts.Token))
        {
            Log.Error("A Whisper model is required but missing.");
            return 1;
        }

        Log.Written += OnLog;
        var engine = new RecordingEngine(
            options,
            new CompositeMicUsageSource(new AudioSessionMicUsageSource(), new RegistryMicUsageSource()),
            () => new DualTrackRecorder(options.Audio),
            () => new WhisperTranscriber(options.Model, WithCurrentVocabulary(options.Transcription)));

        StatusSnapshot Snapshot() => StatusSnapshot.From(engine.Status, options, _events.ToArray(), DateTimeOffset.Now);

        var engineTask = engine.RunAsync(cts.Token);
        var updateTask = UpdateLoopAsync(options, engine, cts);
        var retentionTask = RetentionLoopAsync(options, cts.Token);
        var statusTask = PublishStatusAsync(Snapshot, engineTask);
        using var trayIcon = tray ? new TrayIcon(() => StatusFile.Read(), options.Output.Notifications, () => cts.Cancel()) : null;
        trayIcon?.Start();
        using var screenshots = ScreenshotHotkey.Start(options.Screenshots, engine.SaveScreenshot, trayIcon is null ? null : trayIcon.ShowWarning);

        try
        {
            if (liveUi)
            {
                const string footer = "[grey]Ctrl+C to stop. Closing the window also stops safely.[/]";
                await AnsiConsole.Live(RenderSnapshot(Snapshot(), footer))
                    .AutoClear(false)
                    .Overflow(VerticalOverflow.Ellipsis)
                    .StartAsync(async live =>
                    {
                        while (!engineTask.IsCompleted)
                        {
                            var snapshot = Snapshot();
                            live.UpdateTarget(RenderSnapshot(snapshot, footer));
                            UpdateTitle(snapshot);
                            await Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None));
                        }

                        live.UpdateTarget(RenderSnapshot(Snapshot(), footer));
                    });
            }
            else
            {
                if (!tray)
                {
                    AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
                }

                await engineTask;
            }

            await engineTask;
            await updateTask;
            await retentionTask;
            await statusTask;
        }
        finally
        {
            Log.Written -= OnLog;
            StatusFile.Delete();
            stopped.Set();
        }

        return 0;
    }

    private static async Task PublishStatusAsync(Func<StatusSnapshot> snapshot, Task engineTask)
    {
        while (!engineTask.IsCompleted)
        {
            try
            {
                StatusFile.Write(snapshot());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Transient (e.g. a reader has the file open); try again next second.
            }

            await Task.WhenAny(engineTask, Task.Delay(1000));
        }
    }

    private void OnLog(LogEntry entry)
    {
        _events.Enqueue(entry);
        while (_events.Count > EventLines && _events.TryDequeue(out _))
        {
        }
    }

    private static void UpdateTitle(StatusSnapshot? status) =>
        Console.Title = status is { State: EngineState.Recording }
            ? $"● REC {Ui.FormatDuration(status.RecordingElapsed)} - Earshot"
            : $"Earshot {AppInfo.Version}";

    internal static IRenderable RenderSnapshot(StatusSnapshot? status, string footer)
    {
        if (status is null || status.IsStale(DateTimeOffset.Now))
        {
            return new Rows(
                new Panel(new Markup("[yellow]Earshot is not running.[/]\n[grey]Start it with 'earshot' or 'earshot run --background'.[/]"))
                    .Header("[bold]Earshot[/]")
                    .Border(BoxBorder.Rounded)
                    .Expand(),
                new Markup(footer));
        }

        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();
        var state = status.State switch
        {
            EngineState.Recording => $"[red bold]● Recording[/] {Markup.Escape(status.CurrentApp ?? "")} [bold]{Ui.FormatDuration(status.RecordingElapsed)}[/]",
            EngineState.Listening => status.Mode == TriggerMode.MicActivity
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
        grid.AddRow(new Markup("[grey]Model[/]"), new Markup(Markup.Escape($"{status.Model} · language {status.Language}")));
        grid.AddRow(new Markup("[grey]Transcripts[/]"), new Markup($"[link]{Markup.Escape(status.TranscriptsDir)}[/]"));

        if (status.LastTranscript is not null)
        {
            grid.AddRow(new Markup("[grey]Last[/]"), new Markup($"[green]{Markup.Escape(status.LastTranscript)}[/]"));
        }

        if (status.LastError is not null)
        {
            grid.AddRow(new Markup("[grey]Error[/]"), new Markup($"[red]{Markup.Escape(status.LastError)}[/]"));
        }

        var events = new Rows(status.Events.Select(e => new Markup(
            $"[grey]{e.Time:HH:mm:ss}[/] {LevelColor(e.Level)}{Markup.Escape(e.Message)}[/]")).DefaultIfEmpty(new Markup("[grey]No events yet.[/]")));

        return new Rows(
            new Panel(grid)
                .Header($"[bold]Earshot[/] [grey]{Markup.Escape(status.Version)} · {status.Mode}[/]")
                .Border(BoxBorder.Rounded)
                .Expand(),
            new Panel(events).Header("[grey]Events[/]").Border(BoxBorder.Rounded).Expand(),
            new Markup(footer));
    }

    private static string LevelColor(Core.Diagnostics.LogLevel level) => level switch
    {
        Core.Diagnostics.LogLevel.Error => "[red]",
        Core.Diagnostics.LogLevel.Warning => "[yellow]",
        _ => "[white]",
    };

    /// <summary>
    /// Rereads the vocabulary and prompt before each transcription, so "earshot vocabulary add" applies to the
    /// next meeting without restarting. The other settings keep the values read at start-up.
    /// </summary>
    private static TranscriptionOptions WithCurrentVocabulary(TranscriptionOptions transcription)
    {
        try
        {
            var current = new ConfigStore().Load().Transcription;
            transcription.Vocabulary = current.Vocabulary;
            transcription.InitialPrompt = current.InitialPrompt;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Warning($"Could not reread the vocabulary ({ex.Message}); using the one read at start-up.");
        }

        return transcription;
    }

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

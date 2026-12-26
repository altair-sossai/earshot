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
using Earshot.Core.TaskDetection;
using Earshot.Core.Platform;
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

/// <summary>How the recorder runs: invisible with an icon near the clock, or in this console, plain or with the live status.</summary>
internal enum EngineHostMode
{
    /// <summary>"earshot run --background": no window, an icon in the notification area.</summary>
    Tray,

    /// <summary>In this process without a live console (output redirected): one line, then nothing but the log.</summary>
    Console,

    /// <summary>"earshot run --foreground" in a console: the live status, redrawn twice a second.</summary>
    LiveConsole,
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
    private const string DashboardHandoverVariable = "EARSHOT_DASHBOARD_HANDOVER";
    private static readonly TimeSpan FirstUpdateCheckDelay = TimeSpan.FromMinutes(1);

    private readonly ConcurrentQueue<LogEntry> _events = new();

    public override async Task<int> ExecuteAsync(CommandContext context, RunSettings settings, CancellationToken cancellationToken)
    {
        if (settings.Background || settings.Minimized)
        {
            if (BackgroundMode.IsBackgroundProcess)
            {
                return await RunEngineAsync(EngineHostMode.Tray, cancellationToken);
            }

            if (EngineControl.IsRunningElsewhere())
            {
                return 0;
            }

            EnsureConfigExists(interactive: false);
            return BackgroundMode.Start() ? 0 : 1;
        }

        if (settings.Foreground || !Ui.Interactive)
        {
            return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
        }

        // Interactive default: background recorder + dashboard in this window.
        EnsureConfigExists(interactive: true);
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
        {
            Ui.Error("A Whisper model is required. Run 'earshot models download'.");
            return 1;
        }

        if (!EngineControl.IsRunningElsewhere())
        {
            Ui.Info("Starting Earshot in the background...");
            if (!BackgroundMode.Start() || !EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20)))
            {
                Ui.Error("Earshot could not start in the background. Try 'earshot run --foreground' and check the logs.");
                return 1;
            }
        }

        // One dashboard window: if one is open, bring it to the front instead of opening another.
        var handover = Environment.GetEnvironmentVariable(DashboardHandoverVariable) == "1";
        if (!DashboardWindow.TryClaim(handover ? TimeSpan.FromSeconds(10) : TimeSpan.Zero))
        {
            Ui.Info("Earshot is already open in another window (the Earshot app or a dashboard): it was brought to the front.");
            return 0;
        }

        // The Earshot app opened: it shows the same recorder, so this window gives way (one window at a time).
        var gaveWay = false;
        void GiveWay()
        {
            gaveWay = true;
            cts.Cancel();
        }

        DashboardWindow.CloseRequested += GiveWay;
        await DashboardAsync(cts.Token);
        DashboardWindow.CloseRequested -= GiveWay;
        DashboardWindow.Release();
        if (gaveWay)
        {
            Ui.Info("Earshot is open in its app window. Recording goes on in the background.");
        }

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
            store.Save(EarshotOptions.ForNewInstall());
            Log.Info($"Created default configuration at {store.Path}.");
        }
    }

    /// <summary>Shows the live status published by the recorder until the user closes the window.</summary>
    private static async Task DashboardAsync(CancellationToken cancellationToken)
    {
        var footer = "[grey]Earshot keeps running as an icon near the clock: close or minimize this window anytime.\n" +
                     "To stop recording: right-click the icon → Exit Earshot, or run 'earshot stop'.[/]";
        await ShowLiveAsync(
            AnsiConsole.Console,
            footer,
            () => StatusFile.Read(),
            done: () => cancellationToken.IsCancellationRequested,
            wait: async () =>
            {
                try
                {
                    await Task.Delay(500, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                }
            },
            leave: snapshot =>
            {
                if (snapshot is null || snapshot.IsStale(DateTimeOffset.Now) || !DashboardWindow.IsOutdated(snapshot.Version))
                {
                    return false;
                }

                // Earshot was updated and restarted while this window stayed open: reopen as the new version.
                Environment.SetEnvironmentVariable(DashboardHandoverVariable, "1");
                DashboardWindow.ReopenWithNewVersion();
                return true;
            });
    }

    /// <summary>
    /// Shows the recorder's status in <paramref name="console"/>, read and redrawn after each <paramref name="wait"/>, until
    /// <paramref name="done"/>. <paramref name="leave"/> can end it on a snapshot, which is then not shown; with
    /// <paramref name="showLast"/>, the status once done is drawn last. Each status shown is handed to <paramref name="shown"/>
    /// (by default, the window's title).
    /// </summary>
    internal static Task ShowLiveAsync(
        IAnsiConsole console,
        string footer,
        Func<StatusSnapshot?> read,
        Func<bool> done,
        Func<Task> wait,
        Func<StatusSnapshot?, bool>? leave = null,
        bool showLast = false,
        Action<StatusSnapshot?>? shown = null) =>
        console.Live(RenderSnapshot(read(), footer))
            .AutoClear(false)
            .Overflow(VerticalOverflow.Ellipsis)
            .StartAsync(async live =>
            {
                while (!done())
                {
                    var snapshot = read();
                    if (leave?.Invoke(snapshot) == true)
                    {
                        return;
                    }

                    live.UpdateTarget(RenderSnapshot(snapshot, footer));
                    (shown ?? UpdateTitle)(snapshot);
                    await wait();
                }

                if (showLast)
                {
                    live.UpdateTarget(RenderSnapshot(read(), footer));
                }
            });

    /// <summary>The recorder: detection, recording, transcription, updates and retention.</summary>
    private async Task<int> RunEngineAsync(EngineHostMode mode, CancellationToken cancellationToken)
    {
        var liveUi = mode == EngineHostMode.LiveConsole;
        if (!EngineControl.TryAcquire())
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
        using var stopListener = EngineControl.ListenForStop(() =>
        {
            Log.Info("Stop requested.");
            cts.Cancel();
        });

        if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: liveUi, cts.Token))
        {
            Log.Error("A Whisper model is required but missing.");
            return 1;
        }

        Log.Written += OnLog;

        // Task detection: does nothing unless turned on (TaskDetection.Enabled), and can be turned on and off live.
        await using var tasks = new TaskDetector(options);
        // A test copy may play a recorded meeting again as the meeting being recorded (EARSHOT_REPLAY): never the real install.
        var replay = ReplayRecording.FromEnvironment();
        var engine = new RecordingEngine(
            options,
            replay ?? (IMicUsageSource)new CompositeMicUsageSource(
                // The outputs are only read when the meeting app's output is followed (off by default).
                new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
                new RegistryMicUsageSource()),
            replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
            () => new WhisperTranscriber(options.Model, options.Transcription),
            stateDirectory: EarshotPaths.LocalDir,
            titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
            voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
        {
            Companion = tasks,
        };

        string? availableUpdate = null;
        StatusSnapshot Snapshot() => StatusSnapshot.From(engine.Status, options, _events.ToArray(), DateTimeOffset.Now, TasksStatus(tasks), availableUpdate);

        // "earshot vocabulary add", "earshot config set" or an edit by hand apply without restarting.
        var reloader = new ConfigReloader(new ConfigStore(), options);
        var reloadTask = reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token);
        var engineTask = engine.RunAsync(cts.Token);
        var updateTask = UpdateLoopAsync(options, engine, version => availableUpdate = version, cts);
        var retentionTask = RetentionLoopAsync(options, cts.Token);
        var statusTask = PublishStatusAsync(Snapshot, engineTask);
        using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
        using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
        using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
        using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
                () => cts.Cancel(),
                () => engine.RetryFailed(),
                () => engine.DiscardCurrent(),
                engine.Pause,
                engine.Resume)) : null;
        trayIcon?.Start();
        using var screenshots = ScreenshotHotkey.Start(options.Screenshots, engine.SaveScreenshot, trayIcon is null ? null : trayIcon.ShowWarning);
        // The shortcut "there is a task here" exists only while task detection is on, and follows its settings live.
        GlobalHotkey? taskHotkey = null;
        string? taskKeys = null;
        void UpdateTaskHotkey()
        {
            var keys = options.TaskDetection.Enabled ? options.TaskDetection.Hotkey : null;
            if (keys == taskKeys)
            {
                return;
            }

            taskHotkey?.Dispose();
            taskKeys = keys;
            taskHotkey = GlobalHotkey.Start(keys, "task", () => MarkTask(tasks, trayIcon), trayIcon is null ? null : trayIcon.ShowWarning);
        }

        UpdateTaskHotkey();
        reloader.Applied += _ => UpdateTaskHotkey();
        tasks.Found += (_, task) =>
        {
            if (options.TaskDetection.Notify == "each")
            {
                trayIcon?.ShowForPage("Task detected" + (task.At.Length > 0 ? $" ({task.At})" : ""), task.Title, "tasks");
            }
        };
        tasks.Finished += (file, _) =>
        {
            var open = file.Tasks.Count(t => t.State == TaskState.New);
            if (options.TaskDetection.Notify != "off" && open > 0)
            {
                trayIcon?.ShowForPage("Tasks from the meeting", $"{open} task(s) detected in {file.Title ?? AppNames.Display(file.App, options.Output.AppNames)}, waiting for you.", "tasks");
            }
        };

        try
        {
            if (liveUi)
            {
                const string footer = "[grey]Ctrl+C to stop. Closing the window also stops safely.[/]";
                await ShowLiveAsync(
                    AnsiConsole.Console,
                    footer,
                    Snapshot,
                    done: () => engineTask.IsCompleted,
                    wait: () => Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None)),
                    showLast: true);
            }
            else if (mode == EngineHostMode.Console)
            {
                AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
            }

            await engineTask;
            await updateTask;
            await retentionTask;
            await statusTask;
            await reloadTask;
        }
        finally
        {
            taskHotkey?.Dispose();
            Log.Written -= OnLog;
            StatusFile.Delete();
            stopped.Set();
        }

        return 0;
    }

    /// <summary>The shortcut "there is a task here", during a meeting followed by task detection.</summary>
    private static void MarkTask(TaskDetector tasks, TrayIcon? tray)
    {
        if (tasks.MarkHere() is { } marked)
        {
            tray?.ShowForPage("Task marked", $"Earshot will read what was said just before {marked.At}.", "tasks");
        }
        else
        {
            tray?.ShowWarning("Task not marked", "No meeting is being followed by task detection right now.");
        }
    }

    private static TaskDetectionStatus? TasksStatus(TaskDetector tasks)
    {
        try
        {
            return tasks.Status();
        }
        catch (Exception ex)
        {
            Log.Debug($"Task detection status unavailable: {ex.Message}");
            return null;
        }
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
            ? $"● REC {Durations.Short(status.RecordingElapsed)} - Earshot"
            : $"Earshot {AppInfo.Version}";

    internal static IRenderable RenderSnapshot(StatusSnapshot? status, string footer) => Dashboard.Render(status, footer, DateTimeOffset.Now);

    /// <summary>Deletes data older than Retention.Days, and task lists older than TaskDetection.KeepDays, at start-up and then every hour (0 days = keep forever).</summary>
    private static async Task RetentionLoopAsync(EarshotOptions options, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (options.Retention.Days > 0 || options.TaskDetection.KeepDays > 0)
                    {
                        await Task.Run(() => RetentionService.Run(options, DateTimeOffset.Now), cancellationToken);
                    }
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

    /// <summary>
    /// Periodically checks GitHub Releases; installs only when nothing is being recorded or transcribed.
    /// A version the user has to ask for goes to <paramref name="publish"/> (null when there is none), and the app shows it.
    /// </summary>
    private static async Task UpdateLoopAsync(EarshotOptions options, RecordingEngine engine, Action<string?> publish, CancellationTokenSource cts)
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
                    publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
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

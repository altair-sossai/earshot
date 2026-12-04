using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Cli.Screenshots;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class RecordSettings : CommandSettings
{
    [CommandOption("-l|--label <LABEL>")]
    [Description("Name used in the transcript file name (default: \"manual\").")]
    public string Label { get; init; } = "manual";

    [CommandOption("-s|--seconds <SECONDS>")]
    [Description("Stop automatically after this many seconds.")]
    public int? Seconds { get; init; }

    [CommandOption("--no-transcribe")]
    [Description("Only record; 'earshot run' will transcribe it later.")]
    public bool NoTranscribe { get; init; }

    public override ValidationResult Validate() =>
        Seconds is <= 0 ? ValidationResult.Error("--seconds must be positive.") : ValidationResult.Success();
}

public sealed class RecordCommand : AsyncCommand<RecordSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, RecordSettings settings, CancellationToken cancellationToken)
    {
        // Same single-instance lock as "run": two recorders would capture the same meeting twice.
        if (!SingleInstance.TryAcquire())
        {
            Ui.Warning("Earshot is already running and records meetings automatically. Close it to record manually.");
            return 1;
        }

        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        if (!settings.NoTranscribe && options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
        {
            return 1;
        }

        var store = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
        var session = store.Create(settings.Label, DateTimeOffset.Now);
        using (var recorder = new DualTrackRecorder(options.Audio))
        {
            try
            {
                session.Tracks.AddRange(recorder.Start(session.Directory).Select(t => new SessionTrack(t.Kind, t.FileName)));
            }
            catch (Exception ex)
            {
                SessionStore.Delete(session);
                Ui.Error($"Could not start recording: {ex.Message}");
                return 1;
            }

            store.Save(session);
            var gate = new Lock();
            var recording = true;
            using var screenshots = ScreenshotHotkey.Start(options.Screenshots, (png, window) =>
            {
                lock (gate)
                {
                    return recording ? store.AddScreenshot(session, options.Output, recorder.Elapsed, png, window) : null;
                }
            }, notify: null);
            var stopOnEnter = Ui.Interactive
                ? Task.Run(() => Console.ReadLine(), CancellationToken.None)
                : Task.Delay(Timeout.Infinite, cts.Token);
            var limit = settings.Seconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

            bool KeepRecording() => !cts.IsCancellationRequested && !stopOnEnter.IsCompleted && (limit is null || recorder.Elapsed < limit);

            if (Ui.Interactive)
            {
                await AnsiConsole.Live(new Markup("")).StartAsync(async live =>
                {
                    while (KeepRecording())
                    {
                        live.UpdateTarget(new Markup(
                            $"[red bold]● REC[/] [bold]{Ui.FormatDuration(recorder.Elapsed)}[/]  Me {Ui.Meter(recorder.MicLevel)}  Others {Ui.Meter(recorder.SystemLevel)}\n" +
                            (limit is null ? "[grey]Press Enter to stop.[/]" : $"[grey]Stopping after {limit.Value.TotalSeconds:0}s (Enter to stop now).[/]")));
                        await Task.Delay(200, CancellationToken.None);
                    }
                });
            }
            else
            {
                AnsiConsole.WriteLine(limit is null ? "Recording... press Ctrl+C to stop." : $"Recording for {limit.Value.TotalSeconds:0}s...");
                while (KeepRecording())
                {
                    await Task.Delay(200, CancellationToken.None);
                }
            }

            lock (gate)
            {
                recording = false;
            }

            recorder.Stop();
        }

        session.EndedAt = DateTimeOffset.Now;
        session.Status = SessionStatus.Pending;
        store.Save(session);
        Ui.Success($"Recorded {Ui.FormatDuration(session.Duration)}.");

        if (settings.NoTranscribe)
        {
            Ui.Info($"Audio kept in {session.Directory}. 'earshot run' will transcribe it.");
            return 0;
        }

        var transcriber = new SessionTranscriber(options, store, () => new WhisperTranscriber(options.Model, options.Transcription), voices: () => Earshot.Core.Diarization.VoiceLibrary.Load());
        string? path = null;
        await AnsiConsole.Progress()
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn())
            .StartAsync(async progressContext =>
            {
                var task = progressContext.AddTask("Transcribing", maxValue: 1);
                var report = new InlineProgress<TranscriptionProgress>(p =>
                {
                    task.Description = TranscriptionProgress.Describe(p.Phase);
                    task.Value = p.Overall;
                });
                path = await transcriber.TranscribeAsync(session, writeWhenEmpty: true, report, cancellationToken);
                task.Value = 1;
            });

        Ui.Success(path is null && !options.Transcription.Enabled
            ? $"Transcription is off. Audio saved in {session.Directory}."
            : $"Transcript: {path}");
        return 0;
    }
}

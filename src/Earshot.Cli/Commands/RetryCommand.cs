using System.ComponentModel;
using Earshot.Cli.Background;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class RetrySettings : CommandSettings
{
    [CommandOption("--discard")]
    [Description("Delete the audio of the failed meetings instead of transcribing them again.")]
    public bool Discard { get; init; }
}

/// <summary>
/// Meetings whose transcription failed every attempt keep their audio (retention leaves them alone).
/// "earshot retry" transcribes them again: through the running recorder when there is one, here otherwise.
/// </summary>
public sealed class RetryCommand : AsyncCommand<RetrySettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, RetrySettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var store = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
        var failed = store.All().Where(s => s.Status == SessionStatus.Failed).ToList();
        if (failed.Count == 0)
        {
            Ui.Success("No failed transcriptions.");
            return 0;
        }

        foreach (var session in failed)
        {
            AnsiConsole.MarkupLine($"  [grey]{session.StartedAt:yyyy-MM-dd HH:mm}[/] {Markup.Escape(session.App)} " +
                                   $"[grey]({Ui.FormatDuration(session.Duration)})[/] [red]{Markup.Escape(session.Error ?? "")}[/]");
        }

        if (settings.Discard)
        {
            foreach (var session in failed)
            {
                SessionStore.Delete(session);
            }

            Ui.Success($"Deleted the audio of {failed.Count} failed meeting(s).");
            return 0;
        }

        if (SingleInstance.IsRunningElsewhere())
        {
            if (!BackgroundMode.RequestRetry())
            {
                Ui.Error("Earshot is running but did not answer. Restart it and try again.");
                return 1;
            }

            Ui.Success($"Earshot is transcribing {failed.Count} meeting(s) again; the tray icon and 'earshot' show the progress.");
            return 0;
        }

        if (!SingleInstance.TryAcquire())
        {
            Ui.Warning("Earshot is starting; run 'earshot retry' again in a moment.");
            return 1;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        if (!await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
        {
            return 1;
        }

        var transcriber = new SessionTranscriber(options, store, () => new WhisperTranscriber(options.Model, options.Transcription), voices: () => Earshot.Core.Diarization.VoiceLibrary.Load());
        var errors = 0;
        foreach (var session in failed)
        {
            session.Attempts = 0;
            session.Status = SessionStatus.Pending;
            store.Save(session);
            try
            {
                string? path = null;
                await AnsiConsole.Progress()
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn())
                    .StartAsync(async progressContext =>
                    {
                        var task = progressContext.AddTask($"{session.StartedAt:HH:mm} {Markup.Escape(session.App)}", maxValue: 1);
                        var report = new InlineProgress<TranscriptionProgress>(p => task.Value = p.Overall);
                        path = await transcriber.TranscribeAsync(session, writeWhenEmpty: !session.Continuous, report, cts.Token);
                        task.Value = 1;
                    });
                Ui.Success(path is null ? $"{session.Id}: no speech." : $"Transcript: {path}");
            }
            catch (OperationCanceledException)
            {
                Ui.Warning("Stopped. The rest stays pending: 'earshot run' transcribes it.");
                return 1;
            }
            catch (Exception ex)
            {
                errors++;
                Ui.Error($"{session.Id}: {ex.Message}");
            }
        }

        return errors == 0 ? 0 : 1;
    }
}

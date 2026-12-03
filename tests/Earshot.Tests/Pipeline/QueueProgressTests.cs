using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Diarization;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Earshot.Tests.Pipeline;

public class QueueProgressTests
{
    [Fact]
    public void Overall_progress_gives_speech_recognition_a_third_when_speakers_are_identified()
    {
        Assert.Equal(0, new TranscriptionProgress(TranscriptionPhase.Waiting, 1).Overall);
        Assert.Equal(0.49, new TranscriptionProgress(TranscriptionPhase.Transcribing, 0.5).Overall, 3);
        Assert.Equal(1d / 3, new TranscriptionProgress(TranscriptionPhase.Transcribing, 1, 1, 2).Overall, 3);
        Assert.Equal(1d / 3, new TranscriptionProgress(TranscriptionPhase.Diarizing, 0, 2, 2).Overall, 3);
        Assert.Equal(0.98, new TranscriptionProgress(TranscriptionPhase.Diarizing, 1, 2, 2).Overall, 3);
        Assert.Equal(1, new TranscriptionProgress(TranscriptionPhase.Saving, 1, 2, 2).Overall, 3);
        Assert.Equal(1d / 3, new TranscriptionProgress(TranscriptionPhase.Transcribing, 7, 1, 2).Overall, 3); // clamped
    }

    [Fact]
    public void Time_left_is_estimated_from_the_current_phase_once_it_has_progressed()
    {
        var now = DateTimeOffset.Now;
        QueueEntry Entry(double progress, TranscriptionPhase phase = TranscriptionPhase.Diarizing) =>
            new("id", "ms-teams", now, 600, phase, progress, 2, 2, now.AddMinutes(-2));

        Assert.Equal(TimeSpan.FromMinutes(6), Entry(0.25).Remaining(now));
        Assert.Null(Entry(0.01).Remaining(now)); // too early to tell
        Assert.Null(Entry(1).Remaining(now));
        Assert.Null(Entry(0.5, TranscriptionPhase.Waiting).Remaining(now));
        Assert.Equal("<1 min left", Dashboard.Left(TimeSpan.FromSeconds(20)));
        Assert.Equal("~4 min left", Dashboard.Left(TimeSpan.FromMinutes(3.2)));
        Assert.Equal("~2 h left", Dashboard.Left(TimeSpan.FromHours(2)));
    }

    [Fact]
    public async Task Session_transcription_reports_its_phases_in_order()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Output.AudioDir = temp.Combine("audio");
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Transcription.Diarization = true;
        var store = new SessionStore(options.Output.AudioDir);
        var session = store.Create("teams", DateTimeOffset.Now);
        session.EndedAt = session.StartedAt.AddMinutes(1);
        foreach (var (kind, file) in new[] { (TrackKind.Me, "me.wav"), (TrackKind.Others, "others.wav") })
        {
            session.Tracks.Add(new SessionTrack(kind, file));
            AudioFactory.WriteSilentWav(Path.Combine(session.Directory, file), TimeSpan.FromSeconds(1));
        }

        var reports = new List<TranscriptionProgress>();
        await new SessionTranscriber(options, store, () => new Transcriber(), () => new Diarizer())
            .TranscribeAsync(session, writeWhenEmpty: true, new InlineProgress<TranscriptionProgress>(reports.Add), CancellationToken.None);

        var phases = reports.Select(r => r.Phase).Distinct().ToList();
        Assert.Equal([TranscriptionPhase.Transcribing, TranscriptionPhase.Diarizing, TranscriptionPhase.Saving], phases);
        Assert.All(reports, r => Assert.Equal(2, r.Steps));
        Assert.Contains(reports, r => r is { Phase: TranscriptionPhase.Diarizing, Value: 0.5 });
        var overall = reports.Select(r => r.Overall).ToList();
        Assert.Equal(overall.Order().ToList(), overall); // never goes backwards
    }

    [Fact]
    public async Task The_engine_lists_the_meeting_being_transcribed_then_the_ones_waiting()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Output.AudioDir = temp.Combine("audio");
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Trigger.PollSeconds = 1;
        var store = new SessionStore(options.Output.AudioDir);
        foreach (var minutes in new[] { 50, 20 })
        {
            var crashed = store.Create("zoom", DateTimeOffset.Now.AddMinutes(-minutes));
            crashed.EndedAt = crashed.StartedAt.AddMinutes(minutes / 10);
            crashed.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
            store.Save(crashed);
            AudioFactory.WriteSilentWav(Path.Combine(crashed.Directory, "me.wav"), TimeSpan.FromSeconds(1));
        }

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new RecordingEngine(options, new NoMic(), () => throw new InvalidOperationException("no recording here"), () => new Transcriber(gate.Task));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);

        while (engine.Status.Queue is not [{ Progress: > 0 }, _])
        {
            await Task.Delay(20, cts.Token);
        }

        var queue = engine.Status.Queue!;
        Assert.Equal(TranscriptionPhase.Transcribing, queue[0].Phase);
        Assert.Equal(300, queue[0].AudioSeconds); // 5 minutes
        Assert.Equal(0.5, queue[0].Progress, 3); // the phase
        Assert.Equal(0.49, engine.Status.TranscribingProgress, 3); // the whole job, for the tray icon
        Assert.NotNull(queue[0].PhaseStartedAt);
        Assert.Equal(TranscriptionPhase.Waiting, queue[1].Phase);
        Assert.Equal(120, queue[1].AudioSeconds);
        Assert.Equal(1, engine.Status.QueueLength);

        gate.SetResult();
        while (engine.IsBusy)
        {
            await Task.Delay(20, cts.Token);
        }

        Assert.Empty(engine.Status.Queue!);
        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public void The_queue_survives_the_status_file_and_older_status_files_still_read()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("status.json");
        var entry = new QueueEntry("20261203-141619-ms-teams", "ms-teams", DateTimeOffset.Now, 2845, TranscriptionPhase.Diarizing, 0.63, 2, 2, DateTimeOffset.Now);
        var status = new EngineStatus(EngineState.Listening, TriggerMode.MicActivity, null, TimeSpan.Zero, 0, 0, 0, entry.Id, 0.75, null, null, [entry]);
        StatusFile.Write(StatusSnapshot.From(status, new EarshotOptions(), [], DateTimeOffset.Now), path);

        var read = StatusFile.Read(path)!;
        Assert.Equal(entry, Assert.Single(read.Queue!));

        var older = File.ReadAllText(path);
        older = older[..older.IndexOf(",\"Queue\"", StringComparison.Ordinal)] + "}";
        File.WriteAllText(path, older);
        Assert.Null(StatusFile.Read(path)!.Queue);
    }

    [Fact]
    public void Dashboard_shows_one_progress_bar_per_meeting()
    {
        var now = DateTimeOffset.Now;
        var queue = new[]
        {
            new QueueEntry("a", "ms-teams", now.AddMinutes(-60), 2845, TranscriptionPhase.Diarizing, 0.5, 2, 2, now.AddMinutes(-2)),
            new QueueEntry("b", "chrome", now.AddMinutes(-10), 244, TranscriptionPhase.Waiting, 0, 0, 0, null),
        };
        var status = Snapshot(now, queue) with { State = EngineState.Recording, CurrentApp = "zoom", RecordingSeconds = 38 };

        var text = Plain(Dashboard.Render(status, "footer", now));

        Assert.Contains("Transcription queue · 2 meetings, 1 waiting", text, StringComparison.Ordinal);
        Assert.Contains("ms-teams", text, StringComparison.Ordinal);
        Assert.Contains("47:25", text, StringComparison.Ordinal);
        Assert.Contains("Identifying speakers 2/2", text, StringComparison.Ordinal);
        Assert.Contains("50%", text, StringComparison.Ordinal);
        Assert.Contains("~2 min left", text, StringComparison.Ordinal);
        Assert.Contains("━━━━━━━━━━━━━━━━━━━━━━━━", text, StringComparison.Ordinal); // the bars
        Assert.Contains("04:04", text, StringComparison.Ordinal);
        Assert.Contains("Waiting", text, StringComparison.Ordinal);
        Assert.Contains("Recording", text, StringComparison.Ordinal);
        Assert.DoesNotContain("idle", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboard_reads_an_older_recorder_and_an_idle_one()
    {
        var now = DateTimeOffset.Now;
        var older = Snapshot(now, null) with { TranscribingSession = "20261203-141619-ms-teams", TranscribingProgress = 1, QueueLength = 2 };
        var text = Plain(Dashboard.Render(older, "footer", now));
        Assert.Contains("20261203-141619-ms-teams", text, StringComparison.Ordinal);
        Assert.Contains("100%", text, StringComparison.Ordinal);
        Assert.Contains("3 meetings, 2 waiting", text, StringComparison.Ordinal);

        var idle = Plain(Dashboard.Render(Snapshot(now, []), "footer", now));
        Assert.Contains("idle, nothing waiting", idle, StringComparison.Ordinal);
        Assert.DoesNotContain("Transcription queue", idle, StringComparison.Ordinal);
    }

    private static StatusSnapshot Snapshot(DateTimeOffset now, IReadOnlyList<QueueEntry>? queue) => new(
        "0.1.22", 1, now, EngineState.Listening, TriggerMode.MicActivity, null, 0, 0.3f, 0.2f,
        queue?.Count(e => e.Phase == TranscriptionPhase.Waiting) ?? 0, null, 0, "E:\\Earshot\\2026-12-03\\1402-ms-teams.md", null,
        "large-v3-q5_0", "pt", "E:\\Earshot", [], queue);

    private static string Plain(IRenderable renderable)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = 140;
        console.Write(renderable);
        return writer.ToString();
    }

    private sealed class NoMic : IMicUsageSource
    {
        public IReadOnlyList<MicUsage> GetActive() => [];
    }

    private sealed class Transcriber(Task? gate = null) : ITranscriber
    {
        public string? LoadedRuntime => "Fake";

        public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            progress?.Report(0.5);
            if (gate is not null)
            {
                await gate.WaitAsync(cancellationToken);
            }

            progress?.Report(1);
            return [new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), speaker, "Olá.")];
        }

        public void Dispose()
        {
        }
    }

    private sealed class Diarizer : ISpeakerDiarizer
    {
        public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            progress?.Report(0.5);
            return [new(TimeSpan.Zero, TimeSpan.FromSeconds(3), 0)];
        }

        public void Dispose()
        {
        }
    }
}

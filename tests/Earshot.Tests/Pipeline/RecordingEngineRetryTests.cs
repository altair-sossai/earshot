using Earshot.Core.Audio;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>Meetings left unfinished (a crash, a failed transcription) are picked up again, but not forever.</summary>
public class RecordingEngineRetryTests
{
    [Fact]
    public async Task Resumes_sessions_interrupted_by_a_crash()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var crashed = store.Create("zoom", DateTimeOffset.Now.AddMinutes(-10));
        crashed.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
        store.Save(crashed);
        AudioFactory.WriteSilentWav(Path.Combine(crashed.Directory, "me.wav"), TimeSpan.FromSeconds(1));

        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        await using var harness = Start(engine, mic);
        var path = await harness.NextTranscriptAsync();
        Assert.Contains("zoom", Path.GetFileName(path), StringComparison.Ordinal);

        await harness.StopAsync();
    }

    [Fact]
    public async Task A_meeting_that_keeps_crashing_the_transcription_is_marked_failed_instead_of_retried_forever()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var session = StoredSession(store, SessionStatus.Transcribing, attempts: SessionStore.MaxAttempts);
        var transcriber = new FakeTranscriber();
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => transcriber);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Listening);
        await Task.Delay(300, harness.Token);

        Assert.Equal(0, transcriber.Calls);
        Assert.Equal(SessionStatus.Failed, store.Load(session.Directory)!.Status);
        Assert.Equal(session.Id, Assert.Single(engine.Status.Failed!).Id);
        Assert.False(engine.IsBusy);

        await harness.StopAsync();
    }

    [Fact]
    public async Task Retrying_transcribes_failed_meetings_again()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var session = StoredSession(store, SessionStatus.Failed, attempts: SessionStore.MaxAttempts);
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.Failed is { Count: 1 });

        Assert.Equal(1, engine.RetryFailed());
        Assert.Empty(engine.Status.Failed!);
        var path = await harness.NextTranscriptAsync();

        Assert.Contains("deployment", await File.ReadAllTextAsync(path, harness.Token), StringComparison.Ordinal);
        var reloaded = store.Load(session.Directory)!;
        Assert.Equal(SessionStatus.Done, reloaded.Status);
        Assert.Equal(1, reloaded.Attempts);
        Assert.Equal(0, engine.RetryFailed());

        await harness.StopAsync();
    }

    private static SessionInfo StoredSession(SessionStore store, SessionStatus status, int attempts)
    {
        var session = store.Create("zoom", DateTimeOffset.Now.AddHours(-1));
        session.EndedAt = session.StartedAt.AddMinutes(30);
        session.Status = status;
        session.Attempts = attempts;
        session.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
        session.Tracks.Add(new SessionTrack(TrackKind.Others, "others.wav"));
        AudioFactory.WriteSilentWav(Path.Combine(session.Directory, "me.wav"), TimeSpan.FromSeconds(1));
        AudioFactory.WriteSilentWav(Path.Combine(session.Directory, "others.wav"), TimeSpan.FromSeconds(1));
        store.Save(session);
        return session;
    }
}

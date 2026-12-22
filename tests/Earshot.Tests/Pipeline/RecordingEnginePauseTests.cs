using Earshot.Core.Audio;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>
/// Breaks in a recording: the user's pause, a discarded meeting, the computer going to sleep, and the grace period after
/// the meeting app lets go of the microphone.
/// </summary>
public class RecordingEnginePauseTests
{
    [Fact]
    public async Task Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var time = new JumpingTime();
        var starts = 0;
        var engine = new RecordingEngine(options, mic, () => { Interlocked.Increment(ref starts); return new FakeRecorder(); }, () => ScriptedTranscriber.Meeting(), time);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(1);
        var beforeSleep = time.GetLocalNow();

        time.Offset = TimeSpan.FromMinutes(45); // the laptop lid was closed for 45 minutes
        await harness.WaitUntil(() => Volatile.Read(ref starts) == 2);
        await harness.NextTranscriptAsync();

        var first = new SessionStore(options.Output.AudioDir).All().First(s => s.Status == SessionStatus.Done);
        Assert.True(first.EndedAt <= beforeSleep.AddSeconds(2), $"ended {first.EndedAt}, slept at {beforeSleep}");
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await harness.StopAsync();
    }

    [Fact]
    public async Task The_meeting_ends_when_the_app_let_go_of_the_microphone_not_after_the_grace_period()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Trigger.GraceSeconds = 15;
        options.Trigger.CutAfterRelease = true;
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var time = new JumpingTime();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(5)), () => ScriptedTranscriber.Meeting(), time);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(1);
        var released = time.GetLocalNow();
        harness.EndMeeting();
        await harness.WaitForPolls(1);

        time.Offset = TimeSpan.FromSeconds(20); // the grace period runs out with nobody on the microphone
        await harness.NextTranscriptAsync();

        var meeting = new SessionStore(options.Output.AudioDir).All().Single(s => s.Status == SessionStatus.Done);
        Assert.True(meeting.EndedAt <= released, $"ended {meeting.EndedAt}, released at {released}");
        Assert.InRange(meeting.CutTo!.Value, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(20));

        await harness.StopAsync();
    }

    [Fact]
    public async Task The_grace_period_stays_in_the_recording_by_default()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Trigger.GraceSeconds = 15;
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var time = new JumpingTime();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(5)), () => ScriptedTranscriber.Meeting(), time);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(1);
        var released = time.GetLocalNow();
        harness.EndMeeting();
        await harness.WaitForPolls(1);

        time.Offset = TimeSpan.FromSeconds(20);
        await harness.NextTranscriptAsync();

        var meeting = new SessionStore(options.Output.AudioDir).All().Single(s => s.Status == SessionStatus.Done);
        Assert.True(meeting.EndedAt >= released.AddSeconds(15), $"ended {meeting.EndedAt}, released at {released}");
        Assert.Null(meeting.CutTo);

        await harness.StopAsync();
    }

    [Fact]
    public async Task The_next_meeting_is_recorded_while_the_one_before_waits_to_be_cut()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Trigger.GraceSeconds = 15;
        options.Trigger.CutAfterRelease = true;
        options.Transcription.Diarization = true;
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var time = new JumpingTime();
        var diarizer = new SlowLiveDiarizer();
        var engine = new RecordingEngine(
            options,
            mic,
            () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(5)),
            () => new LiveFakeTranscriber([], 1),
            time,
            diarizerFactory: () => diarizer);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => diarizer.Diarizing); // a window of the first meeting, with its track open
        await harness.WaitForPolls(1);
        harness.EndMeeting();
        await harness.WaitForPolls(1);
        time.Offset = TimeSpan.FromSeconds(20);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Listening);

        await harness.StartMeeting(TestApps.Teams);
        Assert.True(diarizer.Diarizing);
        Assert.NotNull(engine.Status.TranscribingSession);
        Assert.Empty(harness.Written);

        diarizer.Finish();
        await harness.NextTranscriptAsync();
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await harness.StopAsync();
    }

    [Fact]
    public async Task What_was_recorded_after_the_meeting_is_cut_before_the_transcription()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var session = TestSessions.Create(store, "zoom", DateTimeOffset.Now, TimeSpan.FromMinutes(1), TrackKind.Me, TrackKind.Others);
        session.CutTo = TimeSpan.FromMilliseconds(400);
        store.Save(session);
        var whole = new FileInfo(session.TrackPath(session.Tracks[0])).Length;

        // Read back from disk, as after a crash or a restart before the transcription.
        var pending = Assert.Single(store.FindUnfinished());
        await new SessionTranscriber(options, store, () => ScriptedTranscriber.Meeting())
            .TranscribeAsync(pending, writeWhenEmpty: true, null, CancellationToken.None);

        Assert.All(pending.Tracks, track => Assert.InRange(new FileInfo(pending.TrackPath(track)).Length, whole * 0.35, whole * 0.45));
    }

    [Fact]
    public async Task Discarding_deletes_the_meeting_and_records_nothing_until_the_next_one()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var starts = 0;
        var transcriber = ScriptedTranscriber.Meeting();
        var engine = new RecordingEngine(options, mic, () => { Interlocked.Increment(ref starts); return new FakeRecorder(); }, () => transcriber);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

        Assert.True(engine.DiscardCurrent());
        Assert.Equal(EngineState.Listening, engine.Status.State);
        await harness.WaitForPolls(2); // the app still holds the microphone: no new session
        Assert.Equal(1, Volatile.Read(ref starts));
        Assert.Empty(new SessionStore(options.Output.AudioDir).All());
        Assert.False(engine.DiscardCurrent());

        harness.EndMeeting();
        await harness.WaitForPolls(2);
        await harness.StartMeeting(TestApps.Zoom); // the next meeting is recorded again
        Assert.Equal(2, Volatile.Read(ref starts));
        Assert.Equal(0, transcriber.Calls);

        await harness.StopAsync();
    }

    [Fact]
    public async Task Pausing_keeps_what_was_recorded_and_records_nothing_until_resumed()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), stateDirectory: temp.Path);
        await using (var harness = Start(engine, mic))
        {
            await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

            engine.Pause(TimeSpan.FromHours(1));
            await harness.NextTranscriptAsync(); // the part before the pause is transcribed
            await harness.WaitForPolls(2);
            Assert.Equal(EngineState.Paused, engine.Status.State);
            Assert.NotNull(engine.Status.PausedUntil);
            Assert.True(File.Exists(Path.Combine(temp.Path, "pause.json")));

            await harness.StopAsync();
        }

        // A restart (e.g. an update) stays paused.
        var restarted = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), stateDirectory: temp.Path);
        await using var again = Start(restarted, mic);
        await again.WaitForPolls(2);
        Assert.Equal(EngineState.Paused, restarted.Status.State);

        restarted.Resume();
        await again.WaitUntil(() => restarted.Status.State == EngineState.Recording);
        Assert.Null(restarted.Status.PausedUntil);
        Assert.False(File.Exists(Path.Combine(temp.Path, "pause.json")));

        await again.StopAsync();
    }

    [Fact]
    public async Task A_pause_ends_by_itself()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var time = new JumpingTime();
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), time);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        engine.Pause(TimeSpan.FromMinutes(30));
        await harness.WaitForPolls(2);
        Assert.Equal(EngineState.Paused, engine.Status.State);

        time.Offset = TimeSpan.FromMinutes(31);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

        await harness.StopAsync();
    }
}

using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>Breaks in a recording: the user's pause, a discarded meeting, and the computer going to sleep.</summary>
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
        await Task.Delay(1500, harness.Token);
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
        await Task.Delay(2500, harness.Token); // the app still holds the microphone: no new session
        Assert.Equal(1, Volatile.Read(ref starts));
        Assert.Empty(new SessionStore(options.Output.AudioDir).All());
        Assert.False(engine.DiscardCurrent());

        harness.EndMeeting();
        await Task.Delay(2500, harness.Token);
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
            await Task.Delay(2500, harness.Token);
            Assert.Equal(EngineState.Paused, engine.Status.State);
            Assert.NotNull(engine.Status.PausedUntil);
            Assert.True(File.Exists(Path.Combine(temp.Path, "pause.json")));

            await harness.StopAsync();
        }

        // A restart (e.g. an update) stays paused.
        var restarted = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), stateDirectory: temp.Path);
        await using var again = Start(restarted, mic);
        await Task.Delay(2500, again.Token);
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
        await Task.Delay(1500, harness.Token);
        Assert.Equal(EngineState.Paused, engine.Status.State);

        time.Offset = TimeSpan.FromMinutes(31);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

        await harness.StopAsync();
    }
}

using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>A companion (task detection) beside the engine: the pace it asks for, what it hears, and that it never gets in the way.</summary>
public class RecordingEngineCompanionTests
{
    private sealed class FakeCompanion(LivePace? pace, bool throws = false) : IMeetingCompanion
    {
        public List<string> Events { get; } = [];

        public LivePace? Pace(SessionInfo session) => throws ? throw new InvalidOperationException("broken") : pace;

        public void OnLivePass(SessionInfo session, LiveTranscript transcript) => Add(throws ? throw new InvalidOperationException("broken") : "pass");

        public void OnRecordingEnded(SessionInfo session, bool discarded) => Add(discarded ? "discarded" : "ended");

        public Task OnTranscribedAsync(SessionInfo session, string transcriptPath, CancellationToken cancellationToken)
        {
            Add("transcribed " + Path.GetExtension(transcriptPath));
            return throws ? Task.FromException(new InvalidOperationException("broken")) : Task.CompletedTask;
        }

        public int Count(string name)
        {
            lock (Events)
            {
                return Events.Count(e => e == name);
            }
        }

        private void Add(string entry)
        {
            lock (Events)
            {
                Events.Add(entry);
            }
        }
    }

    private static int Live(List<string> events)
    {
        lock (events)
        {
            return events.Count(e => e.StartsWith("live", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Transcribes_at_the_companions_pace_from_the_start_and_tells_it_everything()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.WhileRecording = false; // the companion's pace does not depend on it
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var recorded = TimeSpan.FromSeconds(20);
        var events = new List<string>();
        var companion = new FakeCompanion(new LivePace(TimeSpan.FromSeconds(15), TimeSpan.Zero, TimeSpan.FromSeconds(3)));
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => recorded), () => new LiveFakeTranscriber(events, 1))
        {
            Companion = companion,
        };

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => Live(events) == 2 && companion.Count("pass") == 1); // right away, not after 2 minutes
        await harness.WaitForPolls(2);
        Assert.Equal(2, Live(events));

        recorded += TimeSpan.FromSeconds(15);
        await harness.WaitUntil(() => Live(events) == 4 && companion.Count("pass") == 2);

        harness.EndMeeting();
        await harness.NextTranscriptAsync();
        await harness.WaitUntil(() => companion.Count("transcribed .md") == 1);
        await harness.StopAsync();
        Assert.Equal(1, companion.Count("ended"));
    }

    [Fact]
    public async Task Without_a_pace_the_engine_keeps_its_own()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var events = new List<string>();
        var companion = new FakeCompanion(pace: null);
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromSeconds(90)), () => new LiveFakeTranscriber(events, 1))
        {
            Companion = companion,
        };

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(3);
        Assert.Equal(0, Live(events)); // under 2 minutes: no pass, as without a companion

        harness.EndMeeting();
        await harness.NextTranscriptAsync();
        await harness.StopAsync();
    }

    [Fact]
    public async Task A_failing_companion_never_stops_the_recording_or_the_transcript()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var events = new List<string>();
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(3)), () => new LiveFakeTranscriber(events, 1))
        {
            Companion = new FakeCompanion(new LivePace(TimeSpan.FromSeconds(15), TimeSpan.Zero, TimeSpan.FromSeconds(3)), throws: true),
        };

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => Live(events) >= 2); // its own pace, since the companion's failed
        harness.EndMeeting();
        var transcript = await harness.NextTranscriptAsync();
        await harness.StopAsync();
        Assert.True(File.Exists(transcript));
    }
}

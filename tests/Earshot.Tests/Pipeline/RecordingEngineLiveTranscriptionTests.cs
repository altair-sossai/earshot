using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>Transcribing a long meeting while it is still being recorded, and when not to.</summary>
public class RecordingEngineLiveTranscriptionTests
{
    [Fact]
    public async Task Transcribes_a_long_meeting_while_recording_and_unloads_before_the_final_pass()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var recorded = TimeSpan.FromMinutes(3);
        var events = new List<string>();
        var created = 0;
        var engine = new RecordingEngine(
            Options(temp),
            mic,
            () => new FakeRecorder(elapsed: () => recorded),
            () => new LiveFakeTranscriber(events, Interlocked.Increment(ref created)));
        int Live()
        {
            lock (events)
            {
                return events.Count(e => e.StartsWith("live", StringComparison.Ordinal));
            }
        }

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => Live() == 2); // both tracks, right away
        await Task.Delay(2500, harness.Token);
        Assert.Equal(2, Live()); // the next pass waits for the interval

        recorded += RecordingEngine.LivePassInterval;
        await harness.WaitUntil(() => Live() == 4);

        harness.EndMeeting();
        await harness.NextTranscriptAsync();
        await harness.StopAsync();

        List<string> order;
        lock (events)
        {
            order = [.. events];
        }

        Assert.Equal(["live#1 me.wav", "live#1 others.wav", "live#1 me.wav", "live#1 others.wav", "dispose#1"], order.Take(5));
        Assert.Equal(["final#2 me.wav", "final#2 others.wav", "dispose#2"], order.Skip(5));
    }

    [Fact]
    public async Task Does_not_transcribe_while_recording_when_turned_off_or_for_short_meetings()
    {
        foreach (var (whileRecording, transcribe, elapsed) in new[]
                 {
                     (false, true, TimeSpan.FromMinutes(3)),
                     (true, true, TimeSpan.FromSeconds(90)),
                     (true, false, TimeSpan.FromMinutes(3)), // record only: no Whisper at all
                 })
        {
            using var temp = new TempDirectory();
            var options = Options(temp);
            options.Transcription.WhileRecording = whileRecording;
            options.Transcription.Enabled = transcribe;
            var mic = new FakeMicSource { Active = [TestApps.Zoom] };
            var events = new List<string>();
            var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => elapsed), () => new LiveFakeTranscriber(events, 1));

            await using var harness = Start(engine, mic);
            await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
            await Task.Delay(2500, harness.Token);
            await harness.StopAsync();

            lock (events)
            {
                Assert.DoesNotContain(events, e => e.StartsWith("live", StringComparison.Ordinal));
            }
        }
    }
}

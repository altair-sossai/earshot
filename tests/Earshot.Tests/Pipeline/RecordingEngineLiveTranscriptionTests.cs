using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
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
        await harness.WaitForPolls(2);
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
    public async Task On_battery_waits_until_plugged_in_and_then_catches_up_when_asked_to()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.WhileRecordingOnBattery = false;
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var events = new List<string>();
        var power = new FakePower { OnBattery = true };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(3)), () => new LiveFakeTranscriber(events, 1))
        {
            Power = power,
        };
        int Live()
        {
            lock (events)
            {
                return events.Count(e => e.StartsWith("live", StringComparison.Ordinal));
            }
        }

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(2);
        Assert.Equal(0, Live()); // on battery: nothing transcribed during the meeting

        power.OnBattery = false; // plugged in: the next check starts a pass over everything so far
        await harness.WaitUntil(() => Live() == 2);

        await harness.StopAsync();
    }

    [Fact]
    public async Task On_battery_keeps_transcribing_by_default()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var events = new List<string>();
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(elapsed: () => TimeSpan.FromMinutes(3)), () => new LiveFakeTranscriber(events, 1))
        {
            Power = new FakePower { OnBattery = true },
        };

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() =>
        {
            lock (events)
            {
                return events.Count(e => e.StartsWith("live", StringComparison.Ordinal)) == 2;
            }
        });

        await harness.StopAsync();
    }

    private sealed class FakePower : IPowerSource
    {
        private volatile bool _onBattery;

        public bool OnBattery
        {
            get => _onBattery;
            set => _onBattery = value;
        }
    }

    [Theory]
    [InlineData(false, true, 180)]
    [InlineData(true, true, 90)] // too short so far
    [InlineData(true, false, 180)] // record only: no Whisper at all
    public async Task Does_not_transcribe_while_recording_when_turned_off_or_for_short_meetings(bool whileRecording, bool transcribe, int recordedSeconds)
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.WhileRecording = whileRecording;
        options.Transcription.Enabled = transcribe;
        var mic = new FakeMicSource { Active = [TestApps.Zoom] };
        var events = new List<string>();
        var elapsed = TimeSpan.FromSeconds(recordedSeconds);
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => elapsed), () => new LiveFakeTranscriber(events, 1));

        await using var harness = Start(engine, mic);
        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(2);
        await harness.StopAsync();

        lock (events)
        {
            Assert.DoesNotContain(events, e => e.StartsWith("live", StringComparison.Ordinal));
        }
    }
}

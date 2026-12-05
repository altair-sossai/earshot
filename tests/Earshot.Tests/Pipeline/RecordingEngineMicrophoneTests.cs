using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>The engine records from the microphone the meeting app is using, and follows it to another one.</summary>
public class RecordingEngineMicrophoneTests
{
    [Fact]
    public async Task Records_from_the_microphone_the_meeting_app_uses()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Zoom with { DeviceId = "{headset}" }] };
        FakeRecorder? recorder = null;
        var engine = new RecordingEngine(Options(temp), mic, () => recorder = new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        Assert.Equal("{headset}", recorder?.LastMicDeviceId);
        await harness.StopAsync();
    }

    [Fact]
    public async Task Follows_the_meeting_app_to_another_microphone_without_a_new_session()
    {
        using var temp = new TempDirectory();
        var zoom = TestApps.Zoom;
        var mic = new FakeMicSource { Active = [zoom with { DeviceId = "{laptop}" }] };
        FakeRecorder? recorder = null;
        var starts = 0;
        var engine = new RecordingEngine(Options(temp), mic, () => { starts++; return recorder = new FakeRecorder(); }, () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

        mic.Active = [zoom with { DeviceId = "{headset}" }];
        await harness.WaitUntil(() => recorder!.Switches.Count > 0);
        Assert.Equal(["{headset}"], recorder!.Switches);
        Assert.Equal(1, starts);
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await harness.StopAsync();
    }
}

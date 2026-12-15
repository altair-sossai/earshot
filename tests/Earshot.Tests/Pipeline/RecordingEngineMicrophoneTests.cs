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

    [Fact]
    public async Task Records_the_other_participants_from_the_output_the_meeting_app_uses()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Teams with { OutputDeviceIds = ["{headphones}"] }] };
        FakeRecorder? recorder = null;
        var engine = new RecordingEngine(FollowingAppOutput(temp), mic, () => recorder = new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        Assert.Equal("{headphones}", recorder?.LastOutputDeviceId);
        await harness.StopAsync();
    }

    [Fact]
    public async Task By_default_the_other_participants_come_from_the_Windows_default_output_as_always()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Teams with { OutputDeviceIds = ["{speakers}"] }] };
        FakeRecorder? recorder = null;
        var engine = new RecordingEngine(Options(temp), mic, () => recorder = new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        Assert.Null(recorder!.LastOutputDeviceId);

        // The app moves to another output: the recording stays on the Windows default.
        mic.Active = [TestApps.Teams with { DeviceId = "{headset-mic}", OutputDeviceIds = ["{headphones}"] }];
        await harness.WaitUntil(() => recorder.Switches.Count > 0);
        Assert.Empty(recorder.OutputSwitches);

        await harness.StopAsync();
    }

    [Fact]
    public async Task Follows_the_meeting_app_to_another_output_without_a_new_session()
    {
        using var temp = new TempDirectory();
        var teams = TestApps.Teams with { DeviceId = "{desk-mic}" };
        var mic = new FakeMicSource { Active = [teams with { OutputDeviceIds = ["{speakers}"] }] };
        FakeRecorder? recorder = null;
        var starts = 0;
        var engine = new RecordingEngine(FollowingAppOutput(temp), mic, () => { starts++; return recorder = new FakeRecorder(); }, () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);

        // Mid-call the user puts on the headset: its microphone and its headphones.
        mic.Active = [teams with { DeviceId = "{headset-mic}", OutputDeviceIds = ["{headphones}"] }];
        await harness.WaitUntil(() => recorder!.OutputSwitches.Count > 0 && recorder.Switches.Count > 0);
        Assert.Equal(["{headphones}"], recorder!.OutputSwitches);
        Assert.Equal(["{headset-mic}"], recorder.Switches);
        Assert.Equal(1, starts);
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await harness.StopAsync();
    }

    /// <summary>The test settings with <c>Audio.FollowAppOutput</c> on (it is off by default).</summary>
    private static Earshot.Core.Configuration.EarshotOptions FollowingAppOutput(TempDirectory temp)
    {
        var options = Options(temp);
        options.Audio.FollowAppOutput = true;
        return options;
    }
}

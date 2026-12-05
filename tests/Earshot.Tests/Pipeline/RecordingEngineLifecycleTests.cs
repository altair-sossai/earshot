using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>A meeting from start to transcript: when recording starts and ends, what is kept and what is thrown away.</summary>
public class RecordingEngineLifecycleTests
{
    [Fact]
    public async Task Records_while_the_mic_is_in_use_then_writes_a_merged_transcript()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Audio.KeepAudio = false;
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.StartMeeting(TestApps.Teams);
        Assert.Equal("MSTeams", engine.Status.CurrentApp);
        Assert.True(engine.IsBusy);

        harness.EndMeeting();
        var path = await harness.NextTranscriptAsync();

        var text = await File.ReadAllTextAsync(path, harness.Token);
        Assert.StartsWith(temp.Combine("transcripts", "MSTeams-"), path, StringComparison.Ordinal);
        Assert.Contains("**[00:00:01] Me:** I will handle the deployment.", text, StringComparison.Ordinal);
        Assert.Contains("**[00:00:02] Others:** Please send the report tomorrow.", text, StringComparison.Ordinal);

        await harness.WaitUntil(() => !engine.IsBusy);
        Assert.Empty(Directory.GetDirectories(options.Output.AudioDir)); // audio deleted (KeepAudio = false)

        await harness.StopAsync();
        Assert.Equal(EngineState.Stopped, engine.Status.State);
    }

    [Fact]
    public async Task Kept_audio_is_linked_from_the_transcript()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        Assert.True(options.Audio.KeepAudio); // default
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.StartMeeting(TestApps.Teams);
        harness.EndMeeting();
        var path = await harness.NextTranscriptAsync();
        await harness.StopAsync();

        var session = Assert.Single(Directory.GetDirectories(options.Output.AudioDir));
        Assert.True(File.Exists(Path.Combine(session, "others.wav")));
        var text = await File.ReadAllTextAsync(path, CancellationToken.None);
        Assert.Contains("audio: \"" + session.Replace("\\", "\\\\") + "\"", text, StringComparison.Ordinal);
        var mp3 = Path.ChangeExtension(path, ".mp3");
        Assert.True(new FileInfo(mp3).Length > 0, "the meeting's audio is saved next to the transcript");
        Assert.Contains($"audio_files: [{Path.GetFileName(mp3)}]", text, StringComparison.Ordinal);
        Assert.Contains($"Audio: [{Path.GetFileName(mp3)}]({Path.GetFileName(mp3)})", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switching_from_one_meeting_app_to_another_writes_two_transcripts()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        mic.Active = [MicUsage.FromRegistryKey("C:#Program Files#Google#Chrome#Application#chrome.exe", false)];
        await harness.WaitUntil(() => engine.Status.CurrentApp == "chrome");

        mic.Active = [TestApps.Teams];
        await harness.WaitUntil(() => engine.Status.CurrentApp == "MSTeams");
        Assert.Equal(EngineState.Recording, engine.Status.State);

        harness.EndMeeting();
        await harness.WaitUntil(() => harness.Written.Count == 2);
        Assert.Equal(["MSTeams", "chrome"], harness.Written.Select(p => Path.GetFileName(p).Split('-')[0]).Order(StringComparer.Ordinal));

        await harness.StopAsync();
    }

    [Fact]
    public async Task Screenshots_are_saved_in_the_transcripts_folder_while_recording_and_keep_short_meetings()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(Options(temp, minSession: 3600), mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting()); // would be discarded without the screenshot
        await using var harness = Start(engine, mic);
        Assert.Null(engine.SaveScreenshot([1, 2, 3], "Before the meeting"));

        await harness.StartMeeting(TestApps.Teams);
        var screenshot = engine.SaveScreenshot([1, 2, 3], "Sprint board");
        Assert.NotNull(screenshot);
        Assert.StartsWith(temp.Combine("transcripts", "MSTeams-"), screenshot.FileName, StringComparison.Ordinal);
        Assert.True(File.Exists(screenshot.FileName), "saved right away, before the meeting ends");

        harness.EndMeeting();
        var path = await harness.NextTranscriptAsync();

        var text = await File.ReadAllTextAsync(path, harness.Token);
        var image = Path.GetFileNameWithoutExtension(path) + "/" + Path.GetFileName(screenshot.FileName);
        Assert.Contains($"![Screenshot {TranscriptWriter.FormatTime(screenshot.Offset)} - Sprint board]({image})", text, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(path)!, image), harness.Token));
        Assert.Equal(Path.GetDirectoryName(screenshot.FileName) + ".md", path); // written next to the folder
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(screenshot.FileName)!)); // linked, not copied

        await harness.WaitUntil(() => !engine.IsBusy);
        await harness.StopAsync();
    }

    [Fact]
    public async Task Discards_sessions_shorter_than_the_minimum()
    {
        using var temp = new TempDirectory();
        var options = Options(temp, minSession: 3600);
        var mic = new FakeMicSource();
        var transcriber = ScriptedTranscriber.Meeting();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => transcriber);
        await using var harness = Start(engine, mic);

        await harness.StartMeeting(TestApps.Chrome);
        harness.EndMeeting();
        await harness.WaitUntil(() => engine.Status.State == EngineState.Listening);
        await harness.WaitUntil(() => !engine.IsBusy);

        await harness.StopAsync();
        Assert.Equal(0, transcriber.Calls);
        Assert.Empty(Directory.GetDirectories(options.Output.AudioDir));
    }

    [Fact]
    public async Task Stopping_mid_recording_keeps_the_session_pending_for_next_start()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [TestApps.Chrome] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.StopAsync();

        var pending = Assert.Single(new SessionStore(options.Output.AudioDir).FindUnfinished());
        Assert.Equal(SessionStatus.Pending, pending.Status);
        Assert.NotNull(pending.EndedAt);
    }

    [Fact]
    public async Task Continuous_mode_records_without_the_mic_trigger_and_does_not_block_updates()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(Options(temp, TriggerMode.Continuous), mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        Assert.Equal("continuous", engine.Status.CurrentApp);
        Assert.False(engine.IsBusy);
        await harness.StopAsync();
    }

    [Fact]
    public async Task Names_the_transcript_after_the_meeting_window()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Output.FileNameTemplate = "{time:HHmm}-{app}-{title}";
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#ms-teams.exe", false)] };
        var titles = new FakeTitles { Titles = ["Chat | Microsoft Teams", "Sprint Review | Microsoft Teams"] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), titleSource: titles);
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.State == EngineState.Recording);
        await harness.WaitForPolls(1); // the meeting window is read while recording
        harness.EndMeeting();
        var path = await harness.NextTranscriptAsync();

        Assert.EndsWith("-ms-teams-sprint-review.md", path, StringComparison.Ordinal);
        Assert.Contains("title: \"Sprint Review\"", await File.ReadAllTextAsync(path, harness.Token), StringComparison.Ordinal);

        await harness.StopAsync();
    }

    [Fact]
    public async Task Recorder_failures_are_reported_without_crashing()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [TestApps.Chrome] };
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(fail: true), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.WaitUntil(() => engine.Status.LastError is not null);
        Assert.Contains("no microphone", engine.Status.LastError, StringComparison.Ordinal);
        Assert.Equal(EngineState.Listening, engine.Status.State);
        await harness.StopAsync();
    }
}

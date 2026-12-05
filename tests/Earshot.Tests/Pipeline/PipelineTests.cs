using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class SessionStoreTests
{
    [Fact]
    public void Creates_saves_and_finds_unfinished_sessions()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Path);
        var start = new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);

        var a = store.Create("chrome", start);
        var b = store.Create("chrome", start); // same second: unique directory
        b.Status = SessionStatus.Done;
        store.Save(b);

        Assert.NotEqual(a.Directory, b.Directory);
        var unfinished = Assert.Single(store.FindUnfinished());
        Assert.Equal(a.Id, unfinished.Id);
        Assert.Equal(SessionStatus.Recording, unfinished.Status);

        SessionStore.Delete(a);
        Assert.Empty(store.FindUnfinished());
    }

    [Fact]
    public void Screenshots_go_straight_to_the_transcripts_folder_and_are_persisted()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Combine("audio"));
        var output = new OutputOptions { TranscriptsDir = temp.Combine("transcripts") };
        var session = store.Create("teams", new DateTimeOffset(2026, 12, 2, 15, 10, 0, TimeSpan.Zero));

        // A transcript of an earlier meeting with the same name already exists: the folder gets "-2".
        Directory.CreateDirectory(temp.Combine("transcripts", "2026-12-02"));
        File.WriteAllText(temp.Combine("transcripts", "2026-12-02", "1510-teams.md"), "earlier");

        var first = store.AddScreenshot(session, output, TimeSpan.FromSeconds(754.6), [1], "  Sprint board  ");
        var second = store.AddScreenshot(session, output, TimeSpan.FromSeconds(754.9), [2], "");

        var folder = temp.Combine("transcripts", "2026-12-02", "1510-teams-2");
        Assert.Equal(folder, session.OutputBase);
        Assert.Equal(Path.Combine(folder, "00-12-34.png"), first.FullPath(session));
        Assert.Equal(Path.Combine(folder, "00-12-34-2.png"), second.FullPath(session));
        Assert.Equal("Sprint board", first.Window);
        Assert.Null(second.Window);
        Assert.Equal([2], File.ReadAllBytes(second.FullPath(session)));

        var loaded = store.Load(session.Directory)!;
        Assert.Equal([first, second], loaded.Screenshots);
        Assert.Equal(folder, loaded.OutputBase);
    }

    [Fact]
    public void Screenshots_saved_by_0_1_10_are_relative_to_the_session()
    {
        var session = new SessionInfo { Id = "x", App = "teams", Directory = @"C:\rec\x" };
        Assert.Equal(@"C:\rec\x\screenshots\00-00-11.png", new SessionScreenshot(TimeSpan.Zero, "screenshots/00-00-11.png", null).FullPath(session).Replace('/', '\\'));
    }

    [Fact]
    public void Ignores_folders_without_valid_metadata()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("random"));
        Directory.CreateDirectory(temp.Combine("broken"));
        File.WriteAllText(temp.Combine("broken", SessionStore.FileName), "{");
        Assert.Empty(new SessionStore(temp.Path).All());
    }
}

public class RecordingEngineTests
{
    private static EarshotOptions Options(TempDirectory temp, TriggerMode mode = TriggerMode.MicActivity, int minSession = 0)
    {
        var options = new EarshotOptions();
        options.Output.AudioDir = temp.Combine("audio");
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.FileNameTemplate = "{app}-{time:HHmmss}";
        options.Trigger.Mode = mode;
        options.Trigger.PollSeconds = 1;
        options.Trigger.GraceSeconds = 0;
        options.Trigger.MinSessionSeconds = minSession;
        options.Trigger.ChunkMinutes = 1;
        return options;
    }

    [Fact]
    public async Task Records_while_the_mic_is_in_use_then_writes_a_merged_transcript()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Audio.KeepAudio = false;
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);

        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        Assert.Equal("MSTeams", engine.Status.CurrentApp);
        Assert.True(engine.IsBusy);

        mic.Active = [];
        var path = await written.Task.WaitAsync(cts.Token);

        var text = await File.ReadAllTextAsync(path, cts.Token);
        Assert.StartsWith(temp.Combine("transcripts", "MSTeams-"), path, StringComparison.Ordinal);
        Assert.Contains("**[00:00:01] Me:** I will handle the deployment.", text, StringComparison.Ordinal);
        Assert.Contains("**[00:00:02] Others:** Please send the report tomorrow.", text, StringComparison.Ordinal);

        await WaitUntil(() => !engine.IsBusy, cts.Token);
        Assert.Empty(Directory.GetDirectories(options.Output.AudioDir)); // audio deleted (KeepAudio = false)

        await cts.CancelAsync();
        await run;
        Assert.Equal(EngineState.Stopped, engine.Status.State);
    }

    [Fact]
    public async Task Kept_audio_is_linked_from_the_transcript()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        Assert.True(options.Audio.KeepAudio); // default
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        mic.Active = [];
        var path = await written.Task.WaitAsync(cts.Token);
        await cts.CancelAsync();
        await run;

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
        var options = Options(temp);
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new System.Collections.Concurrent.ConcurrentQueue<string>();
        engine.TranscriptWritten += written.Enqueue;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);

        mic.Active = [MicUsage.FromRegistryKey("C:#Program Files#Google#Chrome#Application#chrome.exe", false)];
        await WaitUntil(() => engine.Status.CurrentApp == "chrome", cts.Token);

        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.CurrentApp == "MSTeams", cts.Token);
        Assert.Equal(EngineState.Recording, engine.Status.State);

        mic.Active = [];
        await WaitUntil(() => written.Count == 2, cts.Token);
        Assert.Equal(["MSTeams", "chrome"], written.Select(p => Path.GetFileName(p).Split('-')[0]).Order(StringComparer.Ordinal));

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Screenshots_are_saved_in_the_transcripts_folder_while_recording_and_keep_short_meetings()
    {
        using var temp = new TempDirectory();
        var options = Options(temp, minSession: 3600); // would be discarded without the screenshot
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        Assert.Null(engine.SaveScreenshot([1, 2, 3], "Before the meeting"));

        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        var screenshot = engine.SaveScreenshot([1, 2, 3], "Sprint board");
        Assert.NotNull(screenshot);
        Assert.StartsWith(temp.Combine("transcripts", "MSTeams-"), screenshot.FileName, StringComparison.Ordinal);
        Assert.True(File.Exists(screenshot.FileName), "saved right away, before the meeting ends");

        mic.Active = [];
        var path = await written.Task.WaitAsync(cts.Token);

        var text = await File.ReadAllTextAsync(path, cts.Token);
        var image = Path.GetFileNameWithoutExtension(path) + "/" + Path.GetFileName(screenshot.FileName);
        Assert.Contains($"![Screenshot {TranscriptWriter.FormatTime(screenshot.Offset)} - Sprint board]({image})", text, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(path)!, image), cts.Token));
        Assert.Equal(Path.GetDirectoryName(screenshot.FileName) + ".md", path); // written next to the folder
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(screenshot.FileName)!)); // linked, not copied

        await WaitUntil(() => !engine.IsBusy, cts.Token);
        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Discards_sessions_shorter_than_the_minimum()
    {
        using var temp = new TempDirectory();
        var options = Options(temp, minSession: 3600);
        var mic = new FakeMicSource();
        var transcriber = new FakeTranscriber();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => transcriber);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        mic.Active = [MicUsage.FromRegistryKey("C:#x#chrome.exe", false)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        mic.Active = [];
        await WaitUntil(() => engine.Status.State == EngineState.Listening, cts.Token);
        await WaitUntil(() => !engine.IsBusy, cts.Token);

        await cts.CancelAsync();
        await run;
        Assert.Equal(0, transcriber.Calls);
        Assert.Empty(Directory.GetDirectories(options.Output.AudioDir));
    }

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

        var engine = new RecordingEngine(options, new FakeMicSource(), () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        var path = await written.Task.WaitAsync(cts.Token);
        Assert.Contains("zoom", Path.GetFileName(path), StringComparison.Ordinal);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Stopping_mid_recording_keeps_the_session_pending_for_next_start()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#chrome.exe", false)] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        await cts.CancelAsync();
        await run;

        var pending = Assert.Single(new SessionStore(options.Output.AudioDir).FindUnfinished());
        Assert.Equal(SessionStatus.Pending, pending.Status);
        Assert.NotNull(pending.EndedAt);
    }

    [Fact]
    public async Task Continuous_mode_records_without_the_mic_trigger_and_does_not_block_updates()
    {
        using var temp = new TempDirectory();
        var engine = new RecordingEngine(Options(temp, TriggerMode.Continuous), new FakeMicSource(), () => new FakeRecorder(), () => new FakeTranscriber());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        Assert.Equal("continuous", engine.Status.CurrentApp);
        Assert.False(engine.IsBusy);
        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Records_from_the_microphone_the_meeting_app_uses()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#zoom.exe", false) with { DeviceId = "{headset}" }] };
        FakeRecorder? recorder = null;
        var engine = new RecordingEngine(Options(temp), mic, () => recorder = new FakeRecorder(), () => new FakeTranscriber());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        Assert.Equal("{headset}", recorder?.LastMicDeviceId);
        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Follows_the_meeting_app_to_another_microphone_without_a_new_session()
    {
        using var temp = new TempDirectory();
        var zoom = MicUsage.FromRegistryKey("C:#x#zoom.exe", false);
        var mic = new FakeMicSource { Active = [zoom with { DeviceId = "{laptop}" }] };
        FakeRecorder? recorder = null;
        var starts = 0;
        var engine = new RecordingEngine(Options(temp), mic, () => { starts++; return recorder = new FakeRecorder(); }, () => new FakeTranscriber());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);

        mic.Active = [zoom with { DeviceId = "{headset}" }];
        await WaitUntil(() => recorder!.Switches.Count > 0, cts.Token);
        Assert.Equal(["{headset}"], recorder!.Switches);
        Assert.Equal(1, starts);
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task A_meeting_that_keeps_crashing_the_transcription_is_marked_failed_instead_of_retried_forever()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var session = StoredSession(store, SessionStatus.Transcribing, attempts: SessionStore.MaxAttempts);
        var transcriber = new FakeTranscriber();
        var engine = new RecordingEngine(options, new FakeMicSource(), () => new FakeRecorder(), () => transcriber);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Listening, cts.Token);
        await Task.Delay(300, cts.Token);

        Assert.Equal(0, transcriber.Calls);
        Assert.Equal(SessionStatus.Failed, store.Load(session.Directory)!.Status);
        Assert.Equal(session.Id, Assert.Single(engine.Status.Failed!).Id);
        Assert.False(engine.IsBusy);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Retrying_transcribes_failed_meetings_again()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var session = StoredSession(store, SessionStatus.Failed, attempts: SessionStore.MaxAttempts);
        var engine = new RecordingEngine(options, new FakeMicSource(), () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.Failed is { Count: 1 }, cts.Token);

        Assert.Equal(1, engine.RetryFailed());
        Assert.Empty(engine.Status.Failed!);
        var path = await written.Task.WaitAsync(cts.Token);

        Assert.Contains("deployment", await File.ReadAllTextAsync(path, cts.Token), StringComparison.Ordinal);
        var reloaded = store.Load(session.Directory)!;
        Assert.Equal(SessionStatus.Done, reloaded.Status);
        Assert.Equal(1, reloaded.Attempts);
        Assert.Equal(0, engine.RetryFailed());

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var zoom = MicUsage.FromRegistryKey("C:#x#zoom.exe", false);
        var mic = new FakeMicSource { Active = [zoom] };
        var time = new JumpingTime();
        var starts = 0;
        var engine = new RecordingEngine(options, mic, () => { Interlocked.Increment(ref starts); return new FakeRecorder(); }, () => new FakeTranscriber(), time);
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        await Task.Delay(1500, cts.Token);
        var beforeSleep = time.GetLocalNow();

        time.Offset = TimeSpan.FromMinutes(45); // the laptop lid was closed for 45 minutes
        await WaitUntil(() => Volatile.Read(ref starts) == 2, cts.Token);
        await written.Task.WaitAsync(cts.Token);

        var first = new SessionStore(options.Output.AudioDir).All().First(s => s.Status == SessionStatus.Done);
        Assert.True(first.EndedAt <= beforeSleep.AddSeconds(2), $"ended {first.EndedAt}, slept at {beforeSleep}");
        Assert.Equal(EngineState.Recording, engine.Status.State);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Discarding_deletes_the_meeting_and_records_nothing_until_the_next_one()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var zoom = MicUsage.FromRegistryKey("C:#x#zoom.exe", false);
        var mic = new FakeMicSource { Active = [zoom] };
        var starts = 0;
        var transcriber = new FakeTranscriber();
        var engine = new RecordingEngine(options, mic, () => { Interlocked.Increment(ref starts); return new FakeRecorder(); }, () => transcriber);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);

        Assert.True(engine.DiscardCurrent());
        Assert.Equal(EngineState.Listening, engine.Status.State);
        await Task.Delay(2500, cts.Token); // the app still holds the microphone: no new session
        Assert.Equal(1, Volatile.Read(ref starts));
        Assert.Empty(new SessionStore(options.Output.AudioDir).All());
        Assert.False(engine.DiscardCurrent());

        mic.Active = [];
        await Task.Delay(2500, cts.Token);
        mic.Active = [zoom]; // the next meeting is recorded again
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        Assert.Equal(2, Volatile.Read(ref starts));
        Assert.Equal(0, transcriber.Calls);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Pausing_keeps_what_was_recorded_and_records_nothing_until_resumed()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#zoom.exe", false)] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber(), stateDirectory: temp.Path);
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);

        engine.Pause(TimeSpan.FromHours(1));
        await written.Task.WaitAsync(cts.Token); // the part before the pause is transcribed
        await Task.Delay(2500, cts.Token);
        Assert.Equal(EngineState.Paused, engine.Status.State);
        Assert.NotNull(engine.Status.PausedUntil);
        Assert.True(File.Exists(Path.Combine(temp.Path, "pause.json")));

        // A restart (e.g. an update) stays paused.
        await cts.CancelAsync();
        await run;
        var restarted = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber(), stateDirectory: temp.Path);
        using var cts2 = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run2 = restarted.RunAsync(cts2.Token);
        await Task.Delay(2500, cts2.Token);
        Assert.Equal(EngineState.Paused, restarted.Status.State);

        restarted.Resume();
        await WaitUntil(() => restarted.Status.State == EngineState.Recording, cts2.Token);
        Assert.Null(restarted.Status.PausedUntil);
        Assert.False(File.Exists(Path.Combine(temp.Path, "pause.json")));

        await cts2.CancelAsync();
        await run2;
    }

    [Fact]
    public async Task A_pause_ends_by_itself()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#zoom.exe", false)] };
        var time = new JumpingTime();
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(), () => new FakeTranscriber(), time);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        engine.Pause(TimeSpan.FromMinutes(30));
        await Task.Delay(1500, cts.Token);
        Assert.Equal(EngineState.Paused, engine.Status.State);

        time.Offset = TimeSpan.FromMinutes(31);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Names_the_transcript_after_the_meeting_window()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Output.FileNameTemplate = "{time:HHmm}-{app}-{title}";
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#ms-teams.exe", false)] };
        var titles = new FakeTitles { Titles = ["Chat | Microsoft Teams", "Sprint Review | Microsoft Teams"] };
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber(), titleSource: titles);
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        await Task.Delay(1500, cts.Token);
        mic.Active = [];
        var path = await written.Task.WaitAsync(cts.Token);

        Assert.EndsWith("-ms-teams-sprint-review.md", path, StringComparison.Ordinal);
        Assert.Contains("title: \"Sprint Review\"", await File.ReadAllTextAsync(path, cts.Token), StringComparison.Ordinal);

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Transcribes_a_long_meeting_while_recording_and_unloads_before_the_final_pass()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#zoom.exe", false)] };
        var recorded = TimeSpan.FromMinutes(3);
        var events = new List<string>();
        var created = 0;
        var engine = new RecordingEngine(
            Options(temp),
            mic,
            () => new FakeRecorder(elapsed: () => recorded),
            () => new LiveFakeTranscriber(events, Interlocked.Increment(ref created)));
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);
        int Live()
        {
            lock (events)
            {
                return events.Count(e => e.StartsWith("live", StringComparison.Ordinal));
            }
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => Live() == 2, cts.Token); // both tracks, right away
        await Task.Delay(2500, cts.Token);
        Assert.Equal(2, Live()); // the next pass waits for the interval

        recorded += RecordingEngine.LivePassInterval;
        await WaitUntil(() => Live() == 4, cts.Token);

        mic.Active = [];
        await written.Task.WaitAsync(cts.Token);
        await cts.CancelAsync();
        await run;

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
            var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#zoom.exe", false)] };
            var events = new List<string>();
            var engine = new RecordingEngine(options, mic, () => new FakeRecorder(elapsed: () => elapsed), () => new LiveFakeTranscriber(events, 1));

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var run = engine.RunAsync(cts.Token);
            await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
            await Task.Delay(2500, cts.Token);
            await cts.CancelAsync();
            await run;

            lock (events)
            {
                Assert.DoesNotContain(events, e => e.StartsWith("live", StringComparison.Ordinal));
            }
        }
    }

    private sealed class LiveFakeTranscriber(List<string> events, int id) : ITranscriber
    {
        public string? LoadedRuntime => "Fake";

        public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Add($"final#{id} {Path.GetFileName(wavPath)}");
            return Task.FromResult<IReadOnlyList<TranscriptSegment>>([new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), speaker, "Hello.")]);
        }

        public Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken)
        {
            Add($"live#{id} {Path.GetFileName(wavPath)}");
            return Task.FromResult(TimeSpan.FromMinutes(1));
        }

        public void Dispose() => Add($"dispose#{id}");

        private void Add(string entry)
        {
            lock (events)
            {
                events.Add(entry);
            }
        }
    }

    private sealed class FakeTitles : IMeetingTitleSource
    {
        public IReadOnlyList<string> Titles { get; set; } = [];

        public IReadOnlyList<string> WindowTitles(MicUsage app) => Titles;
    }

    private sealed class JumpingTime : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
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

    [Fact]
    public async Task Recorder_failures_are_reported_without_crashing()
    {
        using var temp = new TempDirectory();
        var mic = new FakeMicSource { Active = [MicUsage.FromRegistryKey("C:#x#chrome.exe", false)] };
        var engine = new RecordingEngine(Options(temp), mic, () => new FakeRecorder(fail: true), () => new FakeTranscriber());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        await WaitUntil(() => engine.Status.LastError is not null, cts.Token);
        Assert.Contains("no microphone", engine.Status.LastError, StringComparison.Ordinal);
        Assert.Equal(EngineState.Listening, engine.Status.State);
        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Record_only_saves_compressed_tracks_in_the_session_and_runs_the_hook()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.Enabled = false;
        options.Audio.KeepAudio = false;
        options.Output.TranscriptAudio = [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others];
        var report = temp.Combine("hook.txt");
        options.Output.OnSessionComplete = $"set EARSHOT_> \"{report}\"";
        var mic = new FakeMicSource();
        var transcriber = new FakeTranscriber();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => transcriber);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        mic.Active = [];
        await WaitUntil(() => ReadShared(report).Contains("EARSHOT_STARTED_AT=", StringComparison.Ordinal), cts.Token);
        await cts.CancelAsync();
        await run;

        Assert.Equal(0, transcriber.Calls);
        Assert.False(Directory.Exists(options.Output.TranscriptsDir) &&
                     Directory.EnumerateFiles(options.Output.TranscriptsDir, "*.md", SearchOption.AllDirectories).Any());
        var session = Assert.Single(Directory.GetDirectories(options.Output.AudioDir));
        Assert.True(new FileInfo(Path.Combine(session, "meeting.me.mp3")).Length > 0);
        Assert.True(new FileInfo(Path.Combine(session, "meeting.others.mp3")).Length > 0);
        Assert.Empty(Directory.GetFiles(session, "*.wav")); // replaced by the MP3s (KeepAudio = false)

        var hook = ReadShared(report);
        Assert.Contains($"EARSHOT_SESSION_DIR={session}", hook, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EARSHOT_APP=MSTeams", hook, StringComparison.Ordinal);
        Assert.DoesNotContain("EARSHOT_TRANSCRIPT=", hook, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_hook_gets_the_transcript_of_a_finished_meeting()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var report = temp.Combine("hook.txt");
        options.Output.OnSessionComplete = $"set EARSHOT_> \"{report}\"";
        var mic = new FakeMicSource();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber());
        var written = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.TranscriptWritten += path => written.TrySetResult(path);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
        await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
        mic.Active = [];
        var path = await written.Task.WaitAsync(cts.Token);
        await WaitUntil(() => ReadShared(report).Contains("EARSHOT_TRANSCRIPT=", StringComparison.Ordinal), cts.Token);
        await cts.CancelAsync();
        await run;

        Assert.Contains($"EARSHOT_TRANSCRIPT={path}", ReadShared(report), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads a file another process may still be writing; empty until it can.</summary>
    private static string ReadShared(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Writes_the_meetings_details_after_its_transcript_when_asked(bool generate)
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Details.Generate = generate;
        var mic = new FakeMicSource();
        var described = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => new FakeTranscriber(), describe: (path, _) =>
        {
            Assert.True(File.Exists(path)); // the transcript is written first
            described.Enqueue(path);
            if (described.Count > 1)
            {
                throw new IOException("a failure never stops the queue");
            }

            return Task.CompletedTask;
        });
        var written = new System.Collections.Concurrent.ConcurrentQueue<string>();
        engine.TranscriptWritten += written.Enqueue;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = engine.RunAsync(cts.Token);
        for (var i = 0; i < 2; i++)
        {
            mic.Active = [MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true)];
            await WaitUntil(() => engine.Status.State == EngineState.Recording, cts.Token);
            mic.Active = [];
            await WaitUntil(() => written.Count == i + 1 && !engine.IsBusy, cts.Token);
            await Task.Delay(1100, cts.Token); // a new file name (the template has seconds)
        }

        await WaitUntil(() => !generate || described.Count == 2, cts.Token);
        await cts.CancelAsync();
        await run;

        Assert.Equal(generate ? written.ToArray() : [], described.ToArray());
    }

    private static async Task WaitUntil(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition())
        {
            await Task.Delay(50, cancellationToken);
        }
    }

    private sealed class FakeMicSource : IMicUsageSource
    {
        public volatile IReadOnlyList<MicUsage> Active = [];

        public IReadOnlyList<MicUsage> GetActive() => Active;
    }

    private sealed class FakeRecorder(bool fail = false, Func<TimeSpan>? elapsed = null) : IAudioRecorder
    {
        private readonly System.Diagnostics.Stopwatch _clock = new();
        private string? _directory;

        public bool IsRecording { get; private set; }

        public TimeSpan Elapsed => elapsed?.Invoke() ?? _clock.Elapsed;

        public float MicLevel => 0.5f;

        public float SystemLevel => 0.1f;

        public string? LastMicDeviceId { get; private set; }

        public List<string> Switches { get; } = [];

        public void SwitchMicrophone(string micDeviceId) => Switches.Add(micDeviceId);

        public IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null)
        {
            if (fail)
            {
                throw new InvalidOperationException("no microphone");
            }

            LastMicDeviceId = micDeviceId;
            _directory = directory;
            if (elapsed is not null)
            {
                // A recording that has been going on for a while: its tracks already exist.
                AudioFactory.WriteSilentWav(Path.Combine(directory, "me.wav"), TimeSpan.FromSeconds(1));
                AudioFactory.WriteSilentWav(Path.Combine(directory, "others.wav"), TimeSpan.FromSeconds(1));
            }

            _clock.Start();
            IsRecording = true;
            return [new RecordedTrack(TrackKind.Me, "me.wav"), new RecordedTrack(TrackKind.Others, "others.wav")];
        }

        public void Stop()
        {
            if (_directory is null || !IsRecording)
            {
                return;
            }

            AudioFactory.WriteSilentWav(Path.Combine(_directory, "me.wav"), TimeSpan.FromSeconds(1));
            AudioFactory.WriteSilentWav(Path.Combine(_directory, "others.wav"), TimeSpan.FromSeconds(1));
            IsRecording = false;
        }

        public void Dispose() => Stop();
    }

    private sealed class FakeTranscriber : ITranscriber
    {
        public int Calls;

        public string? LoadedRuntime => "Fake";

        public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            var text = Path.GetFileName(wavPath) == "me.wav" ? "I will handle the deployment." : "Please send the report tomorrow.";
            var start = TimeSpan.FromSeconds(speaker == "Me" ? 1 : 2);
            progress?.Report(1);
            return Task.FromResult<IReadOnlyList<TranscriptSegment>>([new TranscriptSegment(start, start + TimeSpan.FromSeconds(0.5), speaker, text)]);
        }

        public void Dispose()
        {
        }
    }
}

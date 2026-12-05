using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;
using static Earshot.Tests.Support.EngineHarness;

namespace Earshot.Tests.Pipeline;

/// <summary>What happens after a meeting: record-only output, the user's hook and the meeting's details.</summary>
public class RecordingEngineHandOffTests
{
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
        var transcriber = ScriptedTranscriber.Meeting();
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => transcriber);
        await using var harness = Start(engine, mic);

        await harness.StartMeeting(TestApps.Teams);
        harness.EndMeeting();
        await harness.WaitUntil(() => ReadShared(report).Contains("EARSHOT_STARTED_AT=", StringComparison.Ordinal));
        await harness.StopAsync();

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
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting());
        await using var harness = Start(engine, mic);

        await harness.StartMeeting(TestApps.Teams);
        harness.EndMeeting();
        var path = await harness.NextTranscriptAsync();
        await harness.WaitUntil(() => ReadShared(report).Contains("EARSHOT_TRANSCRIPT=", StringComparison.Ordinal));
        await harness.StopAsync();

        Assert.Contains($"EARSHOT_TRANSCRIPT={path}", ReadShared(report), StringComparison.OrdinalIgnoreCase);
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
        var engine = new RecordingEngine(options, mic, () => new FakeRecorder(), () => ScriptedTranscriber.Meeting(), describe: (path, _) =>
        {
            Assert.True(File.Exists(path)); // the transcript is written first
            described.Enqueue(path);
            if (described.Count > 1)
            {
                throw new IOException("a failure never stops the queue");
            }

            return Task.CompletedTask;
        });
        await using var harness = Start(engine, mic);

        for (var i = 0; i < 2; i++)
        {
            await harness.StartMeeting(TestApps.Teams);
            harness.EndMeeting();
            await harness.WaitUntil(() => harness.Written.Count == i + 1 && !engine.IsBusy);
            await Task.Delay(1100, harness.Token); // a new file name (the template has seconds)
        }

        await harness.WaitUntil(() => !generate || described.Count == 2);
        await harness.StopAsync();

        Assert.Equal(generate ? harness.Written.ToArray() : [], described.ToArray());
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
}

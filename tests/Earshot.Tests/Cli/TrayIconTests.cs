using Earshot.Cli.Background;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;

namespace Earshot.Tests.Cli;

public class TrayIconTests
{
    [Fact]
    public void Shows_a_progress_badge_while_transcribing()
    {
        var look = TrayIcon.Describe(Status(EngineState.Listening, transcribing: "20261203-105009-ms-teams", progress: 0.4));
        Assert.Equal(TrayBadge.Transcribing, look.Badge);
        Assert.Equal(3, look.Step); // 40% is three eighths
        Assert.Equal("Earshot - transcribing 40%", look.Text.Replace(" %", "%", StringComparison.Ordinal));

        Assert.Equal(0, TrayIcon.Describe(Status(EngineState.Listening, transcribing: "x", progress: 0)).Step);
        Assert.Equal(TrayIcon.ProgressSteps, TrayIcon.Describe(Status(EngineState.Listening, transcribing: "x", progress: 1.2)).Step);
    }

    [Fact]
    public void Queued_meetings_keep_the_badge_and_are_counted()
    {
        var waiting = TrayIcon.Describe(Status(EngineState.Listening, queue: 2));
        Assert.Equal(TrayBadge.Transcribing, waiting.Badge);
        Assert.Equal("Earshot - 2 meeting(s) waiting to be transcribed", waiting.Text);

        var both = TrayIcon.Describe(Status(EngineState.Listening, transcribing: "x", progress: 0.5, queue: 1));
        Assert.EndsWith("+1 waiting", both.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Recording_wins_over_transcribing_but_the_tooltip_mentions_both()
    {
        var look = TrayIcon.Describe(Status(EngineState.Recording, transcribing: "x", progress: 0.5) with { CurrentApp = "ms-teams", RecordingSeconds = 65 });
        Assert.Equal(TrayBadge.Recording, look.Badge);
        Assert.StartsWith("Earshot - recording ms-teams (01:05); transcribing 50", look.Text, StringComparison.Ordinal);

        Assert.Equal("Earshot - recording ms-teams (01:05)",
            TrayIcon.Describe(Status(EngineState.Recording) with { CurrentApp = "ms-teams", RecordingSeconds = 65 }).Text);
    }

    [Fact]
    public void Idle_shows_the_plain_icon()
    {
        var look = TrayIcon.Describe(Status(EngineState.Listening));
        Assert.Equal(TrayBadge.None, look.Badge);
        Assert.Equal("Earshot - listening", look.Text);
    }

    [Fact]
    public void Tooltip_mentions_failed_transcriptions()
    {
        var failed = new FailedEntry("20261204-090000-ms-teams", "ms-teams", DateTimeOffset.Now, 600, "boom");
        var look = TrayIcon.Describe(Status(EngineState.Listening) with { Failed = [failed] });

        Assert.Equal(TrayBadge.None, look.Badge);
        Assert.Contains("1 transcription(s) failed", look.Text, StringComparison.Ordinal);
    }

    private static StatusSnapshot Status(EngineState state, string? transcribing = null, double progress = 0, int queue = 0) => new(
        "0.0.0", 1, DateTimeOffset.UnixEpoch, state, TriggerMode.MicActivity, null, 0, 0, 0,
        queue, transcribing, progress, null, null, "large-v3-q5_0", "pt", "Transcripts", []);
}

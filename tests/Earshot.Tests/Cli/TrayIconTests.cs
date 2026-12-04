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

    [Fact]
    public void Menu_offers_what_applies_to_the_current_state()
    {
        var recording = TrayIcon.MenuState(Status(EngineState.Recording));
        Assert.True(recording.Discard);
        Assert.True(recording.Pause);
        Assert.False(recording.Resume);
        Assert.False(recording.Retry);

        var until = new DateTimeOffset(2026, 12, 4, 15, 30, 0, TimeSpan.FromHours(-3));
        var paused = TrayIcon.MenuState(Status(EngineState.Paused) with { PausedUntil = until });
        Assert.False(paused.Discard);
        Assert.False(paused.Pause);
        Assert.True(paused.Resume);
        Assert.Contains("15:30", paused.ResumeText, StringComparison.Ordinal);

        Assert.False(TrayIcon.MenuState(null).OpenLast);
    }

    [Fact]
    public void Paused_icon_and_tooltip()
    {
        var until = new DateTimeOffset(2026, 12, 4, 15, 30, 0, TimeSpan.FromHours(-3));
        var look = TrayIcon.Describe(Status(EngineState.Paused) with { PausedUntil = until });
        Assert.Equal(TrayBadge.Paused, look.Badge);
        Assert.Contains("paused until 15:30", look.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Badges_are_drawn_in_their_colors()
    {
        using var plain = (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        using var paused = TrayIcon.WithPausedBadge(plain);
        using var recording = TrayIcon.WithRecordingDot(plain);
        using var pausedBitmap = paused.ToBitmap();
        using var recordingBitmap = recording.ToBitmap();

        // Badge rim (left of the two white bars) is grey when paused, red when recording.
        var grey = pausedBitmap.GetPixel(19, 23);
        Assert.InRange(grey.R, 100, 140);
        Assert.Equal(grey.R, grey.G);
        Assert.Equal(grey.G, grey.B);
        Assert.True(pausedBitmap.GetPixel(21, 23).R > 240, "pause bar should be white");
        var red = recordingBitmap.GetPixel(23, 23);
        Assert.True(red.R > 200 && red.G < 60, $"recording dot should be red, was {red}");

        var preview = Path.Combine(Path.GetTempPath(), "earshot-tests", "tray-badges.png");
        Directory.CreateDirectory(Path.GetDirectoryName(preview)!);
        using var sheet = new System.Drawing.Bitmap(96, 32);
        using (var g = System.Drawing.Graphics.FromImage(sheet))
        {
            g.DrawImage(recordingBitmap, 0, 0);
            g.DrawImage(pausedBitmap, 32, 0);
            using var transcribing = TrayIcon.WithTranscribingBadge(plain, 4);
            using var transcribingBitmap = transcribing.ToBitmap();
            g.DrawImage(transcribingBitmap, 64, 0);
        }

        sheet.Save(preview);
    }

    private static StatusSnapshot Status(EngineState state, string? transcribing = null, double progress = 0, int queue = 0) => new(
        "0.0.0", 1, DateTimeOffset.UnixEpoch, state, TriggerMode.MicActivity, null, 0, 0, 0,
        queue, transcribing, progress, null, null, "large-v3-q5_0", "pt", "Transcripts", []);
}

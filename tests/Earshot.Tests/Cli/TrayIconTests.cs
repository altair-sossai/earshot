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
    public void A_long_tooltip_is_cut_to_what_windows_accepts()
    {
        var fits = new string('a', 120);
        var tooLong = new string('b', 130);

        Assert.Same(fits, TrayIcon.Truncate(fits));
        Assert.Equal(new string('b', 117) + "...", TrayIcon.Truncate(tooLong));
        Assert.True(TrayIcon.Truncate(tooLong).Length < 128);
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

    [Fact]
    public void Nothing_is_announced_about_what_was_already_so_when_the_tray_first_looks()
    {
        var failed = new FailedEntry("20261204-090000-ms-teams", "ms-teams", DateTimeOffset.Now, 600, "boom");
        var status = Status(EngineState.Recording) with { CurrentApp = "ms-teams", LastTranscript = @"C:\t\a.md", LastError = "no mic", Failed = [failed] };

        Assert.Empty(TrayIcon.Notices(default, status));
        Assert.Empty(TrayIcon.Notices(TrayMemory.Of(status), status)); // and nothing twice
    }

    [Fact]
    public void A_recording_that_starts_and_a_transcript_that_is_ready_are_announced_in_that_order()
    {
        var listening = TrayMemory.Of(Status(EngineState.Listening));
        var now = Status(EngineState.Recording) with { CurrentApp = "ms-teams", LastTranscript = @"C:\t\1505-ms-teams.md" };

        var notices = TrayIcon.Notices(listening, now);

        Assert.Equal(["Recording started", "Transcript ready"], notices.Select(n => n.Title));
        Assert.Equal("ms-teams is using the microphone. Earshot is recording this meeting.", notices[0].Text);
        Assert.Null(notices[0].File);
        Assert.Equal("1505-ms-teams.md (click to open)", notices[1].Text);
        Assert.Equal(@"C:\t\1505-ms-teams.md", notices[1].File); // clicking the balloon opens it
        Assert.Equal(System.Windows.Forms.ToolTipIcon.Info, notices[1].Kind);

        Assert.Empty(TrayIcon.Notices(TrayMemory.Of(Status(EngineState.Recording)), Status(EngineState.Recording))); // still recording
    }

    [Fact]
    public void A_failed_transcription_is_announced_instead_of_a_new_problem()
    {
        var first = new FailedEntry("20261204-090000-ms-teams", "ms-teams", new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero), 600, "boom");
        var second = first with { Id = "20261204-140000-chrome", App = "chrome", StartedAt = new DateTimeOffset(2026, 12, 4, 14, 0, 0, TimeSpan.Zero) };
        var before = TrayMemory.Of(Status(EngineState.Listening) with { Failed = [first] });

        var notice = Assert.Single(TrayIcon.Notices(before, Status(EngineState.Listening) with { Failed = [first, second], LastError = "disk full" }));

        Assert.Equal("Transcription failed", notice.Title);
        Assert.Contains($"{second.StartedAt:dd/MM HH:mm} (chrome)", notice.Text, StringComparison.Ordinal);
        Assert.Equal(System.Windows.Forms.ToolTipIcon.Error, notice.Kind);

        // Fewer failures (one was retried) say nothing of themselves; a new problem is announced as a warning, once.
        var problem = Assert.Single(TrayIcon.Notices(before, Status(EngineState.Listening) with { Failed = [], LastError = "disk full" }));
        Assert.Equal(("Earshot problem", "disk full", System.Windows.Forms.ToolTipIcon.Warning), (problem.Title, problem.Text, problem.Kind));
        var known = Status(EngineState.Listening) with { LastError = "disk full" };
        Assert.Empty(TrayIcon.Notices(TrayMemory.Of(known), known));
    }

    private static StatusSnapshot Status(EngineState state, string? transcribing = null, double progress = 0, int queue = 0) => new(
        "0.0.0", 1, DateTimeOffset.UnixEpoch, state, TriggerMode.MicActivity, null, 0, 0, 0,
        queue, transcribing, progress, null, null, "large-v3-q5_0", "pt", "Transcripts", []);
}

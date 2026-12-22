using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Detection;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;

namespace Earshot.Cli.Background;

/// <summary>
/// The notification-area icon of the background process: shows the state in its tooltip,
/// shows a red dot while recording and an orange progress badge while transcribing, notifies when a recording starts or a transcript is ready,
/// and offers a small menu (show status, open the last transcript or the folder, skip this meeting, pause,
/// retry failed transcriptions, exit).
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Func<StatusSnapshot?> _status;
    private readonly Func<bool> _notifications;
    private readonly TrayActions _actions;
    private readonly StaMessageLoop _loop;
    private NotifyIcon? _icon;
    private Icon? _idleIcon;
    private Icon? _recordingIcon;
    private Icon? _pausedIcon;
    private readonly Icon?[] _transcribingIcons = new Icon?[ProgressSteps + 1];
    private TrayMemory _last;
    private string? _balloonFile;
    private string? _balloonPage;

    /// <summary>How long a notification balloon asks to stay (Windows may show it for longer or shorter).</summary>
    private const int BalloonMs = 5000;

    /// <summary>Longest tooltip kept whole: Windows refuses a notification icon text of 128 characters or more.</summary>
    internal const int TooltipMax = 120;

    /// <summary>The badges are drawn on the icon at 32x32, in its bottom-right corner.</summary>
    private const int IconSize = 32;

    /// <summary>The white ring that sets a badge apart from the icon under it.</summary>
    private static readonly Rectangle BadgeHalo = new(15, 15, 17, 17);

    /// <summary>The colored circle of a badge (red, grey or orange).</summary>
    private static readonly Rectangle BadgeBounds = new(17, 17, 13, 13);

    /// <summary>The white pie inside the transcribing badge, as full as the progress.</summary>
    private static readonly Rectangle ProgressBounds = new(19, 19, 9, 9);

    /// <summary>The white dot of a transcription that has just started.</summary>
    private static readonly Rectangle StartedDot = new(22, 22, 3, 3);

    /// <summary>The two white bars of the paused badge.</summary>
    private static readonly Rectangle[] PauseBars = [new(20, 20, 3, 7), new(24, 20, 3, 7)];

    public TrayIcon(Func<StatusSnapshot?> status, Func<bool> notifications, TrayActions actions)
    {
        _status = status;
        _notifications = notifications;
        _actions = actions;
        _loop = new StaMessageLoop("Earshot tray", Run);
    }

    public void Start() => _loop.Start();

    private void Run()
    {
        try
        {
            Application.EnableVisualStyles();
            _loop.CreateInvoker();

            _idleIcon = LoadAppIcon();
            _recordingIcon = WithRecordingDot(_idleIcon);
            _pausedIcon = WithPausedBadge(_idleIcon);

            var menu = BuildMenu();

            _icon = new NotifyIcon
            {
                Icon = _idleIcon,
                Text = "Earshot",
                ContextMenuStrip = menu,
                Visible = true,
            };
            _icon.DoubleClick += (_, _) => ShowStatus();
            _icon.BalloonTipClicked += (_, _) => OpenBalloonTarget();

            var timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (_, _) => Refresh();
            timer.Start();

            _loop.Run();

            timer.Dispose();
            _icon.Visible = false;
            _icon.Dispose();
        }
        catch (Exception ex)
        {
            // The tray is a convenience: recording keeps working without it.
            Log.Error("Tray icon unavailable.", ex);
            _loop.Release();
        }
    }

    /// <summary>The right-click menu; what it offers follows the state each time it opens (<see cref="MenuState"/>).</summary>
    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        var show = new ToolStripMenuItem(Executables.FindApp() is null ? "Show status" : "Open Earshot", null, (_, _) => ShowStatus()) { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
        menu.Items.Add(show);
        var last = new ToolStripMenuItem("Open last transcript", null, (_, _) => OpenLastTranscript());
        menu.Items.Add(last);
        menu.Items.Add(new ToolStripMenuItem("Open transcripts folder", null, (_, _) => OpenTranscripts()));
        menu.Items.Add(new ToolStripSeparator());
        var discard = new ToolStripMenuItem("Don't record this meeting", null, (_, _) => ConfirmDiscard());
        var pause = new ToolStripMenuItem("Pause recording for 1 hour", null, (_, _) => Task.Run(() => _actions.Pause(TimeSpan.FromHours(1))));
        var resume = new ToolStripMenuItem("Resume recording", null, (_, _) => Task.Run(_actions.Resume));
        var retry = new ToolStripMenuItem("Retry failed transcriptions", null, (_, _) => Task.Run(_actions.RetryFailed));
        menu.Items.AddRange([discard, pause, resume, retry]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit Earshot", null, (_, _) => _actions.Exit()));
        menu.Opening += (_, _) =>
        {
            var status = _status();
            var items = MenuState(status);
            last.Enabled = items.OpenLast;
            discard.Visible = items.Discard;
            pause.Visible = items.Pause;
            resume.Visible = items.Resume;
            resume.Text = items.ResumeText;
            retry.Visible = items.Retry;
            retry.Text = items.RetryText;
        };

        return menu;
    }

    private void Refresh()
    {
        if (_icon is null || _status() is not { } status)
        {
            return;
        }

        var look = Describe(status);
        _icon.Icon = look.Badge switch
        {
            TrayBadge.Recording => _recordingIcon,
            TrayBadge.Paused => _pausedIcon,
            TrayBadge.Transcribing => _transcribingIcons[look.Step] ??= WithTranscribingBadge(_idleIcon!, look.Step),
            _ => _idleIcon,
        };
        _icon.Text = Truncate(look.Text);

        if (_notifications())
        {
            foreach (var notice in Notices(_last, status))
            {
                Notify(notice.Title, notice.Text, notice.File, notice.Kind);
            }
        }

        _last = TrayMemory.Of(status);
    }

    /// <summary>
    /// The balloons a new status calls for, in the order they are shown (a later one replaces an earlier one): a recording
    /// that started, a transcript that is ready, then a transcription that failed or else a new problem. Nothing is said
    /// about what was already so when the tray first looked (<paramref name="previous"/> is empty then).
    /// </summary>
    internal static IReadOnlyList<TrayNotice> Notices(TrayMemory previous, StatusSnapshot current)
    {
        var notices = new List<TrayNotice>();
        if (current.State == EngineState.Recording && previous.State is not null and not EngineState.Recording)
        {
            notices.Add(new("Recording started", $"{AppNames.Display(current.CurrentApp, current.AppNames)} is using the microphone. Earshot is recording this meeting.", null, ToolTipIcon.Info));
        }

        if (current.LastTranscript is { } transcript && transcript != previous.Transcript && previous.State is not null)
        {
            notices.Add(new("Transcript ready", Path.GetFileName(transcript) + " (click to open)", transcript, ToolTipIcon.Info));
        }

        var failed = current.Failed?.Count ?? 0;
        if (failed > (previous.Failed ?? failed) && current.Failed is { Count: > 0 } list)
        {
            var meeting = list[^1];
            notices.Add(new(
                "Transcription failed",
                $"The meeting of {meeting.StartedAt:dd/MM HH:mm} ({AppNames.Display(meeting.App, current.AppNames)}) could not be transcribed. Its audio is kept: right-click this icon and choose Retry.",
                null,
                ToolTipIcon.Error));
        }
        else if (current.LastError is { } error && error != previous.Error && previous.State is not null)
        {
            notices.Add(new("Earshot problem", error, null, ToolTipIcon.Warning));
        }

        return notices;
    }

    /// <summary>Shows a warning balloon from any thread (ignored when notifications are off).</summary>
    public void ShowWarning(string title, string text)
    {
        if (!_notifications() || _loop.Invoker is not { IsHandleCreated: true } invoker)
        {
            return;
        }

        try
        {
            invoker.BeginInvoke(() => Notify(title, text, null, ToolTipIcon.Warning));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// Shows a balloon from any thread (ignored when notifications are off) that opens the app on <paramref name="page"/>
    /// when clicked: a task found during a meeting opens the task detection page.
    /// </summary>
    public void ShowForPage(string title, string text, string page)
    {
        if (!_notifications() || _loop.Invoker is not { IsHandleCreated: true } invoker)
        {
            return;
        }

        try
        {
            invoker.BeginInvoke(() =>
            {
                Notify(title, text, null, ToolTipIcon.Info);
                _balloonPage = page;
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    private void Notify(string title, string text, string? file, ToolTipIcon kind)
    {
        _balloonFile = file;
        _balloonPage = null;
        _icon?.ShowBalloonTip(BalloonMs, title, text, kind);
    }

    private void OpenBalloonTarget()
    {
        if (_balloonPage is { } page)
        {
            OpenApp(page);
        }
        else if (_balloonFile is { } file && File.Exists(file))
        {
            Shell.Open(file);
        }
    }

    /// <summary>Opens the Earshot app (or brings it forward) on <paramref name="page"/>.</summary>
    internal static void OpenApp(string page)
    {
        AppPageRequest.Write(page);
        ShowStatus();
    }

    private static void ShowStatus()
    {
        // The Earshot app when it is installed; otherwise a new console window running "earshot" shows the live
        // dashboard of this process. Either way an open window comes to the front instead of a second one.
        if (Executables.FindApp() is { } app)
        {
            Shell.Open(app);
        }
        else if (Environment.ProcessPath is { } exe)
        {
            Shell.Open(exe);
        }
    }

    /// <summary>Which menu items apply to the recorder's current state.</summary>
    internal static TrayMenuState MenuState(StatusSnapshot? status)
    {
        var failed = status?.Failed?.Count ?? 0;
        var paused = status?.PausedUntil is not null;
        return new TrayMenuState(
            OpenLast: status is not null,
            Discard: status?.State == EngineState.Recording,
            Pause: status is not null && !paused,
            Resume: paused,
            ResumeText: status?.PausedUntil is { } until ? $"Resume recording (paused until {until:HH:mm})" : "Resume recording",
            Retry: failed > 0,
            RetryText: $"Retry failed transcriptions ({failed})");
    }

    private void ConfirmDiscard()
    {
        if (_status() is not { State: EngineState.Recording } status)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Stop recording this meeting ({AppNames.Display(status.CurrentApp, status.AppNames)}, {Durations.Short(status.RecordingElapsed)}) and delete what was recorded?\n\n" +
            "It will not be transcribed. Earshot records again when the next meeting starts.",
            "Earshot",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        if (answer == DialogResult.Yes)
        {
            Task.Run(_actions.DiscardCurrent);
        }
    }

    private void OpenLastTranscript()
    {
        if (_status() is not { } status)
        {
            return;
        }

        var path = status.LastTranscript is { } last && File.Exists(last) ? last : Earshot.Core.Output.RecentTranscripts.Latest(status.TranscriptsDir);
        if (path is null)
        {
            ShowWarning("No transcript yet", "Earshot has not written any transcript in the transcripts folder yet.");
            return;
        }

        Shell.Open(path);
    }

    private void OpenTranscripts()
    {
        if (_status() is { } status)
        {
            Shell.OpenFolder(status.TranscriptsDir);
        }
    }

    private static Icon LoadAppIcon()
    {
        if (Environment.ProcessPath is { } exe && Icon.ExtractAssociatedIcon(exe) is { } icon)
        {
            return icon;
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    /// <summary>Progress is shown in eighths, so at most 9 transcribing icons are ever drawn.</summary>
    internal const int ProgressSteps = 8;

    /// <summary>
    /// What the icon shows for a status: recording wins (red dot), then transcribing (an orange badge that fills
    /// with the progress, also while sessions wait in the queue), otherwise the plain icon.
    /// </summary>
    internal static (TrayBadge Badge, int Step, string Text) Describe(StatusSnapshot status)
    {
        var transcribing = status.TranscribingSession is not null;
        var waiting = status.QueueLength > 0 ? $", +{status.QueueLength} waiting" : "";
        var transcribingText = transcribing
            ? $"transcribing {status.TranscribingProgress.ToString("P0", System.Globalization.CultureInfo.InvariantCulture)}{PhaseNote(status)}{waiting}"
            : status.QueueLength > 0 ? $"{status.QueueLength} meeting(s) waiting to be transcribed" : null;

        if (status.PausedUntil is { } pausedUntil && status.State != EngineState.Recording)
        {
            var text = $"Earshot - paused until {pausedUntil:HH:mm} (right-click to resume)";
            return (TrayBadge.Paused, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
        }

        if (status.State == EngineState.Recording)
        {
            var text = $"Earshot - recording {AppNames.Display(status.CurrentApp, status.AppNames)} ({Durations.Short(status.RecordingElapsed)})";
            return (TrayBadge.Recording, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
        }

        if (transcribingText is not null)
        {
            var step = transcribing ? (int)Math.Floor(Math.Clamp(status.TranscribingProgress, 0, 1) * ProgressSteps) : 0;
            return (TrayBadge.Transcribing, step, $"Earshot - {transcribingText}");
        }

        return (TrayBadge.None, 0, status.Failed is { Count: > 0 } failed
            ? $"Earshot - listening; {failed.Count} transcription(s) failed (right-click to retry)"
            : "Earshot - listening");
    }

    /// <summary>" (identifying speakers)" while diarizing; nothing during plain transcription or for an older recorder.</summary>
    private static string PhaseNote(StatusSnapshot status) =>
        status.Queue?.FirstOrDefault(e => e.Phase != TranscriptionPhase.Waiting) is { Phase: not TranscriptionPhase.Transcribing } current
            ? $" ({TranscriptionProgress.Describe(current.Phase).ToLowerInvariant()})"
            : "";

    /// <summary>The app icon with a red "recording" dot in the bottom-right corner.</summary>
    internal static Icon WithRecordingDot(Icon icon) => WithBadge(icon, g =>
    {
        using var red = new SolidBrush(Color.FromArgb(230, 32, 32));
        g.FillEllipse(red, BadgeBounds);
    });

    /// <summary>The app icon with a grey "paused" badge (two bars).</summary>
    internal static Icon WithPausedBadge(Icon icon) => WithBadge(icon, g =>
    {
        using var grey = new SolidBrush(Color.FromArgb(120, 120, 120));
        g.FillEllipse(grey, BadgeBounds);
        g.FillRectangles(Brushes.White, PauseBars);
    });

    /// <summary>The app icon with an orange "transcribing" badge whose white pie grows with the progress.</summary>
    internal static Icon WithTranscribingBadge(Icon icon, int step) => WithBadge(icon, g =>
    {
        using var orange = new SolidBrush(Color.FromArgb(240, 120, 0));
        g.FillEllipse(orange, BadgeBounds);
        var sweep = 360f * step / ProgressSteps;
        if (sweep >= 360)
        {
            g.FillEllipse(Brushes.White, ProgressBounds);
        }
        else if (sweep > 0)
        {
            g.FillPie(Brushes.White, ProgressBounds, -90, sweep);
        }
        else
        {
            g.FillEllipse(Brushes.White, StartedDot); // just started: a dot, so the badge never looks empty
        }
    });

    private static Icon WithBadge(Icon icon, Action<Graphics> badge)
    {
        using var bitmap = new Bitmap(IconSize, IconSize);
        using (var g = Graphics.FromImage(bitmap))
        using (var sized = new Icon(icon, IconSize, IconSize))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawIcon(sized, new Rectangle(0, 0, IconSize, IconSize));
            g.FillEllipse(Brushes.White, BadgeHalo);
            badge(g);
        }

        return Icon.FromHandle(bitmap.GetHicon());
    }

    internal static string Truncate(string text) => text.Length <= TooltipMax ? text : text[..(TooltipMax - 3)] + "...";

    public void Dispose() => _loop.Dispose();
}

/// <summary>What the tray menu can ask the recorder to do.</summary>
internal sealed record TrayActions(Action Exit, Action RetryFailed, Action DiscardCurrent, Action<TimeSpan> Pause, Action Resume);

internal sealed record TrayMenuState(bool OpenLast, bool Discard, bool Pause, bool Resume, string ResumeText, bool Retry, string RetryText);

internal enum TrayBadge
{
    None,
    Recording,
    Transcribing,
    Paused,
}

/// <summary>What the tray remembers of the last status it showed, to tell what is new in the next one.</summary>
internal readonly record struct TrayMemory(EngineState? State, string? Transcript, string? Error, int? Failed)
{
    public static TrayMemory Of(StatusSnapshot status) => new(status.State, status.LastTranscript, status.LastError, status.Failed?.Count ?? 0);
}

/// <summary>A balloon of the tray icon; clicking it opens <see cref="File"/> when there is one.</summary>
internal sealed record TrayNotice(string Title, string Text, string? File, ToolTipIcon Kind);

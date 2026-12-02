using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;

namespace Earshot.Cli.Background;

/// <summary>
/// The notification-area icon of the background process: shows the state in its tooltip,
/// turns red while recording, notifies when a recording starts or a transcript is ready,
/// and offers a small menu (show status, open transcripts folder, exit).
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Func<StatusSnapshot?> _status;
    private readonly bool _notifications;
    private readonly Action _exit;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;
    private Control? _invoker;
    private NotifyIcon? _icon;
    private Icon? _idleIcon;
    private Icon? _recordingIcon;
    private EngineState? _lastState;
    private string? _lastTranscript;
    private string? _lastError;
    private string? _balloonFile;

    public TrayIcon(Func<StatusSnapshot?> status, bool notifications, Action exit)
    {
        _status = status;
        _notifications = notifications;
        _exit = exit;
        _thread = new Thread(Run) { IsBackground = true, Name = "Earshot tray" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public void Start()
    {
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(10));
    }

    private void Run()
    {
        try
        {
            Application.EnableVisualStyles();
            _invoker = new Control();
            _invoker.CreateControl();

            _idleIcon = LoadAppIcon();
            _recordingIcon = WithRecordingDot(_idleIcon);

            var menu = new ContextMenuStrip();
            var show = new ToolStripMenuItem("Show status", null, (_, _) => ShowStatus()) { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
            menu.Items.Add(show);
            menu.Items.Add(new ToolStripMenuItem("Open transcripts folder", null, (_, _) => OpenTranscripts()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit Earshot", null, (_, _) => _exit()));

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

            _context = new ApplicationContext();
            _ready.Set();
            Application.Run(_context);

            timer.Dispose();
            _icon.Visible = false;
            _icon.Dispose();
        }
        catch (Exception ex)
        {
            // The tray is a convenience: recording keeps working without it.
            Log.Error("Tray icon unavailable.", ex);
            _ready.Set();
        }
    }

    private void Refresh()
    {
        if (_icon is null || _status() is not { } status)
        {
            return;
        }

        var recording = status.State == EngineState.Recording;
        _icon.Icon = recording ? _recordingIcon : _idleIcon;
        _icon.Text = Truncate(recording
            ? $"Earshot - recording {status.CurrentApp} ({Ui.FormatDuration(status.RecordingElapsed)})"
            : status.TranscribingSession is not null
                ? $"Earshot - transcribing ({status.TranscribingProgress:P0})"
                : "Earshot - listening");

        if (_notifications)
        {
            if (recording && _lastState is not null and not EngineState.Recording)
            {
                Notify("Recording started", $"{status.CurrentApp} is using the microphone. Earshot is recording this meeting.", null, ToolTipIcon.Info);
            }

            if (status.LastTranscript is { } transcript && transcript != _lastTranscript && _lastState is not null)
            {
                Notify("Transcript ready", Path.GetFileName(transcript) + " (click to open)", transcript, ToolTipIcon.Info);
            }

            if (status.LastError is { } error && error != _lastError && _lastState is not null)
            {
                Notify("Earshot problem", error, null, ToolTipIcon.Warning);
            }
        }

        _lastState = status.State;
        _lastTranscript = status.LastTranscript;
        _lastError = status.LastError;
    }

    /// <summary>Shows a warning balloon from any thread (ignored when notifications are off).</summary>
    public void ShowWarning(string title, string text)
    {
        if (!_notifications || _invoker is not { IsHandleCreated: true } invoker)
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

    private void Notify(string title, string text, string? file, ToolTipIcon kind)
    {
        _balloonFile = file;
        _icon?.ShowBalloonTip(5000, title, text, kind);
    }

    private void OpenBalloonTarget()
    {
        if (_balloonFile is { } file && File.Exists(file))
        {
            Open(file);
        }
    }

    private static void ShowStatus()
    {
        // A new console window running "earshot" shows the live dashboard of this process.
        if (Environment.ProcessPath is { } exe)
        {
            Open(exe);
        }
    }

    private void OpenTranscripts()
    {
        if (_status() is { } status)
        {
            Directory.CreateDirectory(status.TranscriptsDir);
            Open(status.TranscriptsDir);
        }
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warning($"Could not open '{target}': {ex.Message}");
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

    /// <summary>The app icon with a red "recording" dot in the bottom-right corner.</summary>
    private static Icon WithRecordingDot(Icon icon)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawIcon(new Icon(icon, 32, 32), new Rectangle(0, 0, 32, 32));
            g.FillEllipse(Brushes.White, 15, 15, 17, 17);
            g.FillEllipse(new SolidBrush(Color.FromArgb(230, 32, 32)), 17, 17, 13, 13);
        }

        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static string Truncate(string text) => text.Length <= 120 ? text : text[..117] + "...";

    public void Dispose()
    {
        try
        {
            if (_invoker is { IsHandleCreated: true } invoker && _context is { } context)
            {
                invoker.Invoke(context.ExitThread);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }
}

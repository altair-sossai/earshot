using System.Drawing;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Earshot.Cli.Screenshots;

/// <summary>
/// Discreet confirmation that never takes the focus: a short sound and a brief outline around the
/// captured area (blue = saved, red = failed). Must be used from the screenshot UI thread.
/// </summary>
internal sealed class CaptureFeedback(bool sound, bool flash) : IDisposable
{
    private static readonly Color SavedColor = Color.FromArgb(0, 120, 212);
    private static readonly Color FailedColor = Color.FromArgb(214, 40, 40);

    private readonly SoundPlayer? _saved = sound ? Load(Tones.Success()) : null;
    private readonly SoundPlayer? _failed = sound ? Load(Tones.Failure()) : null;
    private FlashForm? _flash;

    public void Saved(Rectangle area)
    {
        Play(_saved);
        Flash(area, SavedColor);
    }

    public void Failed(Rectangle? area)
    {
        Play(_failed);
        if (area is { } bounds)
        {
            Flash(bounds, FailedColor);
        }
    }

    /// <summary>Removes the outline at once, so it never shows up in the next screenshot.</summary>
    public void Dismiss()
    {
        if (_flash is null)
        {
            return;
        }

        _flash.Dispose();
        _flash = null;
        DwmFlush(); // wait until the screen no longer shows it
    }

    private void Flash(Rectangle area, Color color)
    {
        if (!flash)
        {
            return;
        }

        Dismiss();
        var form = new FlashForm(area, color);
        form.Finished += () =>
        {
            if (_flash == form)
            {
                _flash = null;
            }

            form.Dispose();
        };
        _flash = form;
        form.Start();
    }

    private static SoundPlayer Load(byte[] wav)
    {
        var player = new SoundPlayer(new MemoryStream(wav));
        player.Load();
        return player;
    }

    private static void Play(SoundPlayer? player)
    {
        try
        {
            player?.Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
        {
            // No audio output: the outline is still shown.
        }
    }

    public void Dispose()
    {
        _flash?.Dispose();
        _saved?.Dispose();
        _failed?.Dispose();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    /// <summary>A click-through, never-activated, top-most frame that fades out by itself.</summary>
    private sealed class FlashForm : Form
    {
        private const int WsExTopmost = 0x8;
        private const int WsExTransparent = 0x20;
        private const int WsExToolWindow = 0x80;
        private const int WsExNoActivate = 0x08000000;
        private const int WmDpiChanged = 0x02E0;
        private const int Thickness = 4;
        private const int HoldMs = 250;
        private const int FadeMs = 350;
        private const double StartOpacity = 0.95;

        private readonly Rectangle _area;
        private readonly Color _color;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private DateTime _started;

        public FlashForm(Rectangle area, Color color)
        {
            _area = area;
            _color = color;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta; // the inside stays see-through
            Opacity = StartOpacity;
            Bounds = area;
            _timer.Tick += (_, _) => Tick();
        }

        public event Action? Finished;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= WsExTopmost | WsExTransparent | WsExToolWindow | WsExNoActivate;
                return parameters;
            }
        }

        public void Start()
        {
            Show();
            Bounds = _area; // physical pixels; never rescaled by Windows Forms
            _started = DateTime.UtcNow;
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var border = new SolidBrush(_color);
            var size = ClientSize;
            e.Graphics.FillRectangle(border, 0, 0, size.Width, Thickness);
            e.Graphics.FillRectangle(border, 0, size.Height - Thickness, size.Width, Thickness);
            e.Graphics.FillRectangle(border, 0, 0, Thickness, size.Height);
            e.Graphics.FillRectangle(border, size.Width - Thickness, 0, Thickness, size.Height);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmDpiChanged)
            {
                return; // the bounds are already in physical pixels
            }

            base.WndProc(ref m);
        }

        private void Tick()
        {
            var elapsed = (DateTime.UtcNow - _started).TotalMilliseconds;
            if (elapsed < HoldMs)
            {
                return;
            }

            var opacity = StartOpacity * (1 - ((elapsed - HoldMs) / FadeMs));
            if (opacity <= 0)
            {
                _timer.Stop();
                Finished?.Invoke();
                return;
            }

            Opacity = opacity;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

# Screen capture

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** capturing a window on Windows means finding its rectangle in **physical pixels** and copying
> those pixels from the screen's *device context* into a bitmap, which you then save as a PNG.

## The problem it solves

During a meeting someone shares a slide or a diagram. The transcript says "as you can see here…", but "here" is
lost. Earshot's screenshot shortcut keeps the picture: it copies the window in front at that moment and stores it
next to the transcript, at the right time.

That sounds trivial, but there are traps:

- **Which pixels?** Windows 10/11 windows have *invisible* resize borders, so the "window rectangle" is a few
  pixels larger than what you see.
- **Which units?** With display scaling (125 %, 150 %…), a program that is not DPI aware gets *scaled* coordinates
  that do not match the real pixels.
- **Which monitors?** With several monitors the desktop is one big coordinate space, and coordinates can be
  negative.
- **Which method?** Asking a window to paint itself (`PrintWindow`) gives a black or empty image for many
  GPU-rendered apps, such as Chromium-based ones.
- **Which moment?** Earshot draws an outline around captured windows; the outline from the previous capture must
  not appear in the next picture.

## Analogy

> 💡 **Analogy.** The screen is a big printed photo wall. Capturing a window is placing a cardboard frame on the wall
> and photocopying what is inside the frame. You must measure the frame in the wall's real centimetres (physical
> pixels), not in a shrunken sketch of the wall (scaled coordinates), and take your own sticky note (the outline)
> off the wall before copying.
> Where it stops working: a wall shows only what is on top. If another window covers part of the captured one, the
> copy shows the cover too. Earshot accepts that, because it captures the window **in front**.

## How it works

### Device contexts and BitBlt

A **device context** (DC) is a GDI handle to "something you can draw on or read from": a window, a printer, a
bitmap in memory, or the whole screen (`GetDC(NULL)`). `BitBlt` ("bit block transfer") copies a rectangle of
pixels from one DC to another. The last parameter is a *raster operation*:

| Value | Name | Meaning |
|---|---|---|
| `0x00CC0020` | `SRCCOPY` | Copy the source pixels as they are. |
| `0x40000000` | `CAPTUREBLT` | Also include *layered* windows (menus, tooltips, translucent overlays) as they appear on screen. |

### DPI awareness

A process or thread tells Windows how it handles display scaling. If it says nothing, Windows lies to it: it
reports coordinates as if the screen were at 100 %, and stretches its windows. A thread that is **per-monitor DPI
aware (v2)** gets real physical pixels on every monitor, even when monitors use different scales. Earshot's
screenshot thread sets this first thing:

```csharp
// Physical pixels for window bounds, screen copy and the outline, on every monitor.
SetThreadDpiAwarenessContext(PerMonitorAwareV2);
```

(`PerMonitorAwareV2` is `-4`, the value of `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`.)

### The virtual screen

All monitors together form the **virtual screen**. The primary monitor's top-left is (0, 0); a monitor to its left
has negative X. `GetSystemMetrics` gives the virtual screen's left (76), top (77), width (78) and height (79).

### The visible frame

`GetWindowRect` includes the invisible resize borders. The Desktop Window Manager (DWM, the compositor that draws
all windows) knows the visible frame: `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)`. Earshot asks DWM
first and falls back to `GetWindowRect`.

### Earshot's capture, step by step

```mermaid
flowchart TD
    A[GetForegroundWindow] --> B{"window ok?<br/>not minimized (IsIconic)<br/>not the desktop/taskbar<br/>bounds found"}
    B -- yes --> C[bounds = DWM extended frame bounds<br/>title = window text]
    B -- no --> D[bounds = monitor under the mouse<br/>GetCursorPos + MonitorFromPoint]
    C --> E[intersect with the virtual screen]
    D --> E
    E --> F{empty?}
    F -- yes --> X[InvalidOperationException:<br/>not on screen]
    F -- no --> G[new 24-bit Bitmap<br/>BitBlt from GetDC NULL<br/>SRCCOPY + CAPTUREBLT]
    G --> H[CapturedImage: bitmap, bounds, title]
    H --> I[on the thread pool: PNG bytes, saved with the meeting]
```

The heart of it, from [`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs):

```csharp
var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
try
{
    using (var graphics = Graphics.FromImage(bitmap))
    {
        var target = graphics.GetHdc();
        var screen = GetDC(IntPtr.Zero);
        try
        {
            // CAPTUREBLT includes layered windows (menus, tooltips, overlays) as they are shown.
            // (Graphics.CopyFromScreen rejects that flag combination.)
            if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt))
            {
                throw new Win32Exception();
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
            graphics.ReleaseHdc(target);
        }
    }

    return new CapturedImage(bitmap, bounds, title);
}
catch
{
    bitmap.Dispose();
    throw;
}
```

Points to notice:

- Both DCs are released in `finally`. A DC is a limited GDI resource; leaking one per screenshot would slowly break
  drawing in the whole process.
- `bounds.X` and `bounds.Y` are **source** coordinates in the virtual screen, so they can be negative.
- 24-bit RGB: screenshots need no transparency, and the PNG is smaller without an alpha channel.
- The bitmap is disposed if anything fails; otherwise ownership moves to `CapturedImage`.

### Worked example

*Illustrative numbers.* Two monitors: a 2560×1440 primary at 150 % and a 1920×1080 secondary placed to its left.

| Value | |
|---|---|
| Virtual screen | X = -1920, Y = 0, width = 4480, height = 1440 |
| Teams window on the secondary, `GetWindowRect` | (-1607, 93) – (-293, 1007) |
| DWM extended frame bounds | (-1600, 100) – (-300, 1000) → 1300×900 |
| `BitBlt` | copies 1300×900 pixels starting at screen (-1600, 100) into bitmap (0, 0) |

Without per-monitor awareness the same window could be reported in scaled units, and the copy would cut off part of
the window or include part of its neighbour.

### Why copy the screen and not ask the window?

`PrintWindow` asks a window to paint itself into your DC. Many apps that draw with the GPU (Chromium, Electron,
WebView2 — Teams, WhatsApp, browsers) return a black or blank picture that way. Copying what is **on screen** works
for every app, because DWM has already composed the final pixels. The class comment says so: "Copying the screen
(instead of asking the window to paint itself) works with every kind of app, including GPU-rendered
Chromium/WebView2 windows such as Teams, WhatsApp and browsers."

The trade-off: covered parts are copied as they look (covered), and a window must be on screen.

### Keeping the outline out of the picture

After a capture Earshot draws a brief coloured outline around the area (blue `RGB(0,120,212)` = saved, red
`RGB(214,40,40)` = failed). It is a top-most, click-through, non-activating window. Before the next capture,
`CaptureFeedback.Dismiss` closes it and waits for DWM:

```csharp
_flash.Dispose();
_flash = null;
DwmFlush(); // wait until the screen no longer shows it
```

`DwmFlush` returns after DWM's next composition pass, so the screen no longer shows the outline when `BitBlt` runs.

## Where it appears in Earshot

| Class | What it does |
|---|---|
| [`WindowCapture`](../03-modules/cli-screenshots.md#windowcapture-and-capturedimage) | Picks the area, intersects with the virtual screen, `BitBlt`s into a bitmap. |
| [`CapturedImage`](../03-modules/cli-screenshots.md#windowcapture-and-capturedimage) | The bitmap, its bounds and the window title; `ToPng()` encodes with `ImageFormat.Png`. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Sets per-monitor DPI awareness on its thread; captures on that thread, encodes and saves on the pool. |
| [`CaptureFeedback`](../03-modules/cli-screenshots.md#capturefeedback-and-flashform) | The outline (`FlashForm`) and the tone; `Dismiss` + `DwmFlush` before each capture. |
| `SessionStore.AddScreenshot` ([core-pipeline.md](../03-modules/core-pipeline.md)) | Stores the PNG with the meeting; it is copied next to the transcript (for example `1400-teams/00-12-34.png`, from commit `6799fa8`). |

## 🧪 Try it

This PowerShell snippet captures the primary screen with .NET's `CopyFromScreen` (simpler than Earshot's `BitBlt`,
without `CAPTUREBLT`) into a temporary folder. It does not touch Earshot.

```powershell
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
"Primary screen as this process sees it: $($b.Width) x $($b.Height)"
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$out = Join-Path $env:TEMP "earshot-capture-test.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"Saved $out"
```

If your display scaling is above 100 %, compare the reported size with your real resolution: PowerShell may not be
per-monitor DPI aware, so the numbers (and the picture) can be scaled or cut. That is exactly why Earshot calls
`SetThreadDpiAwarenessContext` first.

## Going deeper

- 📚 [`BitBlt` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/wingdi/nf-wingdi-bitblt)
- 📚 [Device contexts](https://learn.microsoft.com/windows/win32/gdi/device-contexts)
- 📚 [High DPI desktop application development](https://learn.microsoft.com/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows)
- 📚 [The virtual screen](https://learn.microsoft.com/windows/win32/gdi/the-virtual-screen)
- 📚 [`DwmGetWindowAttribute` and `DWMWA_EXTENDED_FRAME_BOUNDS`](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)
- 📚 [`DwmFlush`](https://learn.microsoft.com/windows/win32/api/dwmapi/nf-dwmapi-dwmflush)
- 📚 [Windows Graphics Capture](https://learn.microsoft.com/windows/uwp/audio-video-camera/screen-capture), the modern API Earshot does not use

## Self-check

1. Why does Earshot use `DWMWA_EXTENDED_FRAME_BOUNDS` before `GetWindowRect`?
   <details><summary>Answer</summary><code>GetWindowRect</code> includes the invisible resize borders of Windows 10/11; DWM's extended frame bounds are the visible frame, so the picture has no strip of background around it.</details>
2. What goes wrong without per-monitor DPI awareness at 150 % scaling?
   <details><summary>Answer</summary>Windows reports scaled coordinates, which do not match the physical pixels <code>BitBlt</code> copies, so the picture is cut or shifted.</details>
3. When does Earshot capture a whole monitor instead of a window?
   <details><summary>Answer</summary>When there is no foreground window, it is minimized, it is the desktop or taskbar (Progman, WorkerW, Shell_TrayWnd, Shell_SecondaryTrayWnd), or its bounds cannot be read. It takes the monitor under the mouse.</details>
4. Why copy the screen rather than use `PrintWindow`?
   <details><summary>Answer</summary>GPU-rendered apps (Chromium, WebView2) often paint nothing through <code>PrintWindow</code>; the composed screen always has their pixels.</details>
5. What would appear in the picture without `DwmFlush` in `Dismiss`?
   <details><summary>Answer</summary>Possibly the coloured outline from the previous screenshot, because the screen may not have been redrawn yet when <code>BitBlt</code> runs.</details>
6. Why can `bounds.X` be negative?
   <details><summary>Answer</summary>Virtual-screen coordinates start at the primary monitor's top-left; a monitor placed to its left or above has negative coordinates.</details>

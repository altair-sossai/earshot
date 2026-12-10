# CLI: capturas de pantalla durante una reunión

[← CLI: segundo plano e icono junto al reloj](cli-background-and-tray.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [App: shell y servicios →](app-shell-and-services.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Cli/Screenshots`](../../../../src/Earshot.Cli/Screenshots)

```
src/Earshot.Cli/Screenshots/
├── ScreenshotHotkey.cs   ← registra el atajo global (RegisterHotKey) en su propio thread STA; captura → guardado → respuesta
│                           (+ delegado ScreenshotSink, HotkeyWindow privada)
├── WindowCapture.cs      ← copia de la pantalla la ventana en primer plano (o el monitor bajo el ratón) con BitBlt
│                           (+ record CapturedImage)
├── CaptureFeedback.cs    ← un tono corto y un contorno de color que deja pasar los clics y se desvanece (azul guardada, rojo falló)
│                           (+ FlashForm privada)
└── Tones.cs              ← genera los dos tonos como archivos WAV PCM de 16 bits en memoria
```

Piezas fuera de la carpeta que participan en la misma función:

| Pieza | Papel |
|---|---|
| [`Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Convierte `"Shift+Win+X"` en flags de modificadores y un código de tecla virtual; también lo usan `ConfigValidator` y el atajo de tareas ([`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs)). |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) (`ScreenshotOptions`) | `Screenshots.Enabled`, `Hotkey`, `Sound`, `Flash`. |
| [`Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) `SaveScreenshot` | El destino (sink) que usa `run`: adjunta el PNG a la reunión que se está grabando, o devuelve null. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) `SessionStore.AddScreenshot`, `SessionScreenshot` | Escribe el PNG en la carpeta de transcripciones, con el nombre del instante de la grabación, y lo registra en `session.json`. |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | `ReserveBasePath` (la carpeta con el nombre de la futura transcripción), la inserción de las imágenes en la transcripción. Ver [core-output.md](core-output.md). |
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs), [`RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | Inician el atajo. |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) `ShowWarning` | Globos de aviso de fallo (cuando hay icono junto al reloj). |
| [`Infrastructure/StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs) | El thread y el bucle de mensajes donde vive el atajo. |
| Pruebas | [`tests/Earshot.Tests/Screenshots/ScreenshotTests.cs`](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs), `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting`. |
| Documentación para el usuario | README "Screenshots during a meeting". |

## Para qué sirve

Durante una llamada, lo más importante suele estar **en la pantalla**: el sistema del que se habla, una hoja de
cálculo, un mensaje de error. La transcripción dice "este campo de aquí", lo que no significa nada una semana después.
Así que, mientras se graba una reunión, pulsar **`Shift+Win+X`** (configurable) captura la ventana que está delante,
al instante, sin diálogos, y la adjunta a la reunión en ese segundo. La transcripción muestra entonces la imagen entre
las líneas habladas alrededor:

```markdown
**[00:12:30] Speaker 1:** This is the reconciliation screen with today's refunds...

![Screenshot 00:12:34 - Reconciliation - Google Chrome](1400-ms-teams/00-12-34.png)
```

La respuesta visual y sonora no debe molestar en la reunión: ninguna ventana toma el foco, no se hace clic en nada.
Un tic suave y un breve contorno azul dicen "guardada"; un tono más grave y un contorno rojo (y un globo junto al
reloj) dicen "no guardada".

El commit `6799fa8` ("Capture the foreground window during a meeting with a global shortcut") añadió la función, con
esta lista de objetivos: capturar la ventana de delante, o el monitor bajo el ratón cuando el escritorio o la barra de
tareas están delante; respuesta discreta; imágenes guardadas con la sesión en el instante de la grabación e insertadas
donde se tomaron; funcionar en `run` y en `record`; la retención las borra con su transcripción.

> 📖 **Desde cero:** [Atajos de teclado globales](../08-concepts/global-hotkeys.md), [Captura de pantalla](../08-concepts/screen-capture.md),
> [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md), [P/Invoke](../08-concepts/p-invoke.md) y
> [Formato de archivo WAV](../08-concepts/wav-file-format.md).

## El recorrido de una captura

```mermaid
sequenceDiagram
    participant K as Teclado
    participant W as Windows (user32)
    participant H as HotkeyWindow (thread STA)
    participant C as WindowCapture
    participant P as Pool de threads
    participant S as Sink (RecordingEngine.SaveScreenshot)
    participant F as CaptureFeedback
    K->>W: Shift+Win+X
    W->>H: WM_HOTKEY (id 0x4553)
    H->>F: Dismiss() (quita el contorno anterior, DwmFlush)
    H->>C: CaptureForeground()
    C-->>H: CapturedImage (bitmap, bounds, title)
    H->>P: Task.Run: ToPng(), sink(png, title)
    P->>S: SaveScreenshot(png, window)
    S-->>P: SessionScreenshot o null
    P->>H: BeginInvoke (de vuelta al thread STA)
    alt guardada
        H->>F: Saved(bounds): tic + contorno azul
    else null (sin reunión) o error
        H->>F: Failed(bounds): tono grave + contorno rojo
        H->>W: globo junto al reloj (notify)
    end
```

## ScreenshotSink

```csharp
/// <summary>Saves a screenshot (PNG) into the meeting being recorded; returns null when nothing is being recorded.</summary>
internal delegate SessionScreenshot? ScreenshotSink(byte[] png, string? window);
```

El atajo no sabe adónde van las capturas. Recibe una función:

| Quién llama | Sink |
|---|---|
| `run` (`RunCommand.RunEngineAsync`) | `engine.SaveScreenshot` (method group): bajo el lock del motor, null cuando no se graba; si no, `SessionStore.AddScreenshot(current, output, recorder.Elapsed, png, window)`. |
| `record` (`RecordCommand`) | Una lambda que toma un lock local y devuelve null en cuanto la grabación se está deteniendo; si no, `store.AddScreenshot(session, ...)`. |

`SessionStore.AddScreenshot` (Core) reserva la futura ruta base de la transcripción una vez por sesión
(`TranscriptWriter.ReserveBasePath(output, app, start, title)` → p. ej. `<TranscriptsDir>\2026-12-02\1400-ms-teams`,
creada como carpeta), escribe allí `00-12-34.png` (`MakeUnique` añade un sufijo si hay dos capturas en el mismo
segundo), agrega un `SessionScreenshot(offset, fullPath, window title)` a la sesión y guarda `session.json`. Así la
imagen está en disco **en la carpeta de transcripciones de inmediato**, aunque Earshot se caiga antes de escribir la
transcripción; y una reunión con capturas siempre se conserva, aunque sea más corta que `Trigger.MinSessionSeconds`
(README).

## ScreenshotHotkey

[`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs).

### Constantes y campos

| Miembro | Valor | Significado |
|---|---|---|
| `HotkeyId` | `0x4553` | Un id elegido por nosotros para `RegisterHotKey`; `0x45 0x53` son los códigos ASCII de "ES" (Earshot). `WM_HOTKEY` lo devuelve en `wParam`. |
| `ModNoRepeat` | `0x4000` | `MOD_NOREPEAT`: mantener las teclas pulsadas no dispara el atajo repetidamente. |
| `PerMonitorAwareV2` | `-4` | `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`, un valor de pseudo-handle. |
| `_hotkey` | `Hotkey` | El atajo ya interpretado. |
| `_options` | `ScreenshotOptions` | Aquí se leen `Sound` y `Flash`. |
| `_save` | `ScreenshotSink` | Adónde va el PNG. |
| `_notify` | `Action<string,string>?` | `(title, message)` en caso de fallo: el `ShowWarning` del icono junto al reloj, o null. |
| `_loop` | `StaMessageLoop("Earshot screenshots", Run)` | El thread dueño de la ventana del atajo. |
| `_feedback` | `CaptureFeedback?` | Se crea en el thread del bucle. |
| `_busy` | `bool` | True mientras se codifica y guarda un PNG; solo se toca en el thread del bucle. |

### Start

```csharp
public static ScreenshotHotkey? Start(ScreenshotOptions options, ScreenshotSink save, Action<string, string>? notify)
{
    if (!options.Enabled)
    {
        return null;
    }

    if (!Hotkey.TryParse(options.Hotkey, out var hotkey, out var error))
    {
        Log.Warning($"Screenshots disabled: Screenshots.Hotkey is invalid ({error}).");
        return null;
    }

    var listener = new ScreenshotHotkey(hotkey, options, save, notify);
    listener._loop.Start();
    return listener;
}
```

Una fábrica estática que puede devolver `null`, algo que quien llama maneja con `using var screenshots = ...` (un
`using` sobre null está permitido y no hace nada). `Start` se bloquea hasta que el bucle arranca o el cuerpo se rinde
(`StaMessageLoop.Start` espera hasta 10 s). La rama del atajo inválido es una red de seguridad: `ConfigValidator` ya
rechaza un `Screenshots.Hotkey` inválido cuando las capturas están activadas, así que `run` y `record` no llegarían
hasta aquí.

### Run: el cuerpo del thread

```csharp
private void Run()
{
    HotkeyWindow? window = null;
    try
    {
        // Physical pixels for window bounds, screen copy and the outline, on every monitor.
        SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        _loop.CreateInvoker();
        _feedback = new CaptureFeedback(_options.Sound, _options.Flash);

        window = new HotkeyWindow(OnHotkey);
        if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
        {
            var message = $"The screenshot shortcut {_hotkey} is already used by another app. Choose another one with 'earshot config set Screenshots.Hotkey <keys>'.";
            Log.Warning(message);
            _notify?.Invoke("Screenshot shortcut unavailable", message);
            return;
        }

        Log.Info($"Screenshot shortcut: {_hotkey}.");
        _loop.Run();
        UnregisterHotKey(window.Handle, HotkeyId);
    }
    catch (Exception ex)
    {
        // Screenshots are a convenience: recording keeps working without them.
        Log.Error("Screenshot shortcut unavailable.", ex);
    }
    finally
    {
        window?.DestroyHandle();
        _feedback?.Dispose();
        _loop.Invoker?.Dispose();
        _loop.Release();
    }
}
```

Línea por línea:

1. **`SetThreadDpiAwarenessContext(PerMonitorAwareV2)`.** En una pantalla al 150 %, un thread que *no* es consciente
   del DPI ve un sistema de coordenadas virtualizado y reducido: los rectángulos de las ventanas serían incorrectos y
   la copia saldría borrosa o recortada. Hacer que *este thread* sea consciente del DPI por monitor significa que todo
   rectángulo que lee (límites de ventanas, límites de monitores) y toda ventana que crea (el contorno) está en
   **píxeles físicos**, en todos los monitores, incluso con escalas distintas. Se define por thread, así que el resto
   de Earshot no se ve afectado. Ver [captura de pantalla](../08-concepts/screen-capture.md).
2. `CreateInvoker()`: permite que la continuación del pool de threads vuelva a este thread más tarde.
3. `CaptureFeedback` carga los dos tonos ahora, una sola vez.
4. `HotkeyWindow`: una ventana *solo de mensajes* (ver abajo) que recibirá `WM_HOTKEY`.
5. **`RegisterHotKey(hwnd, id, modifiers | MOD_NOREPEAT, vk)`**. A partir de ahí Windows envía `WM_HOTKEY` a esa
   ventana cada vez que se pulsa la combinación, **sea cual sea la aplicación que tenga el foco**, y la pulsación no
   se pasa a esa aplicación. Falla cuando otro programa ya registró la misma combinación; entonces se avisa al usuario
   (log, y un globo cuando hay icono junto al reloj), y el cuerpo retorna **sin** ejecutar ningún bucle. Ver
   [atajos de teclado globales](../08-concepts/global-hotkeys.md).
6. `_loop.Run()` procesa mensajes hasta que se libera (dispose); después, `UnregisterHotKey`.
7. `finally`: destruye la ventana, libera la respuesta (los reproductores de sonido), libera el invoker y llama a
   `Release()` para que `Start` retorne incluso cuando el cuerpo terminó antes de tiempo. La prueba
   `A_screenshot_shortcut_already_taken_is_reported_without_waiting` registra `Ctrl+Alt+Shift+F24` dos veces: el
   segundo inicio debe avisar "Screenshot shortcut unavailable" y retornar en menos de 5 s.

> ⚠️ **Cuidado.** Un atajo se registra para una **ventana**, y `WM_HOTKEY` se envía al thread dueño de esa ventana.
> Por eso la ventana, el registro y el bucle de mensajes viven todos en el mismo thread dedicado.

### HotkeyWindow

```csharp
private sealed class HotkeyWindow : NativeWindow
{
    private const int WmHotkey = 0x0312;
    private static readonly IntPtr MessageOnly = -3; // HWND_MESSAGE
    private readonly Action _pressed;

    public HotkeyWindow(Action pressed)
    {
        _pressed = pressed;
        CreateHandle(new CreateParams { Parent = MessageOnly });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam == HotkeyId)
        {
            _pressed();
            return;
        }

        base.WndProc(ref m);
    }
}
```

`NativeWindow` es el envoltorio de Windows Forms más fino que existe alrededor de un handle de ventana: sin
formulario, sin pintado. Una ventana cuyo padre es `HWND_MESSAGE` (`-3`) es una **ventana solo de mensajes**:
invisible, no enumerable, no aparece en Alt+Tab; existe solo para recibir mensajes. `WndProc` es el procedimiento de
ventana: Windows Forms lo llama por cada mensaje que el bucle despacha a esta ventana. `WM_HOTKEY = 0x0312`; `wParam`
es el id que registramos.

### OnHotkey

```csharp
private void OnHotkey()
{
    if (_busy || _feedback is not { } feedback)
    {
        return; // the previous screenshot is still being saved
    }

    CapturedImage captured;
    try
    {
        feedback.Dismiss();
        captured = WindowCapture.CaptureForeground();
    }
    catch (Exception ex) when (ex is InvalidOperationException or ExternalException or ArgumentException)
    {
        Fail(null, $"Could not capture the screen: {ex.Message}");
        return;
    }

    // Encoding and writing the PNG takes a moment: keep the shortcut responsive meanwhile.
    _busy = true;
    Task.Run(() =>
    {
        using (captured)
        {
            return _save(captured.ToPng(), captured.Window);
        }
    }).ContinueWith(task => _loop.Invoker?.BeginInvoke(() =>
    {
        _busy = false;
        if (task.IsFaulted)
        {
            var error = task.Exception?.GetBaseException();
            Log.Error("Could not save the screenshot.", error);
            Fail(captured.Bounds, $"Could not save the screenshot: {error?.Message}");
        }
        else if (task.Result is null)
        {
            Log.Info("Screenshot not saved: no meeting is being recorded.");
            Fail(captured.Bounds, "No meeting is being recorded, so the screenshot was not saved.");
        }
        else
        {
            feedback.Saved(captured.Bounds);
        }
    }), TaskScheduler.Default);
}
```

El diseño reparte el trabajo según lo que debe ser rápido y dónde:

| Paso | Thread | Por qué |
|---|---|---|
| Comprobación de `_busy` | STA | Una pulsación mientras la captura anterior todavía se está guardando se ignora (no hay cola de capturas). |
| `feedback.Dismiss()` | STA | El contorno anterior se quita **y la pantalla se actualiza** (`DwmFlush`) antes de copiar; si no, el marco azul de la última captura aparecería en esta. |
| `CaptureForeground()` | STA | Copia los píxeles **de inmediato**, mientras la pantalla aún muestra lo que el usuario veía al pulsar. También debe ejecutarse en el thread consciente del DPI. |
| `ToPng()` + `_save(...)` | pool de threads (`Task.Run`) | La codificación PNG de una ventana 4K y la escritura en disco llevan decenas de milisegundos (*ilustrativo*); hacerlas en el thread STA bloquearía el bucle de mensajes (el temporizador de desvanecimiento del contorno, el siguiente atajo). |
| resultado → respuesta | STA otra vez (`BeginInvoke`) | `CaptureFeedback` crea y anima una ventana de Windows Forms: debe ejecutarse en el thread que es su dueño. |

Detalles:

- `using (captured)` libera el bitmap en cuanto existen los bytes del PNG. `captured.Bounds` es un `Rectangle`
  (un valor), que sigue siendo utilizable después del dispose.
- `ContinueWith(..., TaskScheduler.Default)`: la continuación en sí se ejecuta en el pool; solo publica en el thread
  STA. Pasar el scheduler explícitamente evita ejecutarse en el scheduler que resulte ser el actual.
- Los tres resultados: una excepción (registrada en el log, rojo), `null` (no se está grabando ninguna reunión: un log
  `Info`, contorno rojo, un globo "No meeting is being recorded, so the screenshot was not saved."), o una captura
  guardada (tic y contorno azul).
- Las excepciones de captura que se atrapan son las que pueden lanzar `WindowCapture` y GDI+:
  `InvalidOperationException` ("The foreground window is not on screen."), `ExternalException` (la base de
  `Win32Exception` de `BitBlt`, y de los errores de GDI+), `ArgumentException` (GDI+ rechaza un bitmap enorme).

### Fail y Dispose

`Fail(area, message)` reproduce la respuesta de fallo (el contorno solo cuando se conoce un área) y llama a
`_notify("Screenshot not saved", message)`. `Dispose()` es `_loop.Dispose()`: termina el bucle, y el código de `Run`
que sigue a `_loop.Run()` anula el registro del atajo y limpia.

### Las declaraciones P/Invoke

| Función | DLL | Uso |
|---|---|---|
| `RegisterHotKey(HWND, int, uint, uint)` | user32 | Registrar el atajo para todo el sistema. `SetLastError = true` para que `Marshal.GetLastWin32Error` pudiera decir por qué (no se usa: todo fallo se informa de la misma manera). |
| `UnregisterHotKey(HWND, int)` | user32 | Liberarlo. |
| `SetThreadDpiAwarenessContext(IntPtr)` | user32 | Conciencia del DPI por monitor para este thread (Windows 10 1607+). |

## Hotkey (Core)

[`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) vive en Core porque `ConfigValidator` también lo
necesita (un atajo incorrecto es un error de configuración que `earshot config set` rechaza de inmediato). El mismo
analizador comprueba `TaskDetection.Hotkey` (`Shift+Win+K` por defecto, cuando no está vacío) y lo usa
`GlobalHotkey`, el atajo de tareas, que sigue el mismo patrón que `ScreenshotHotkey` con su propio id `0x4554`
("ET"). Ver [atajos globales](../08-concepts/global-hotkeys.md).

```csharp
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8 }

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

Los valores del enum son exactamente `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN`, así que
`(uint)_hotkey.Modifiers` se puede pasar a `RegisterHotKey` tal cual. `[Flags]` permite combinarlos con `|`.

### TryParse

```csharp
var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
if (parts.Length == 0 || parts.Any(p => p.Length == 0))
{
    error = "expected a shortcut such as \"Shift+Win+X\"";
    return false;
}

var modifiers = HotkeyModifiers.None;
foreach (var part in parts[..^1])
{
    if (!ModifierNames.TryGetValue(part, out var modifier))
    {
        error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
        return false;
    }

    if (modifiers.HasFlag(modifier))
    {
        error = $"modifier '{part}' is repeated";
        return false;
    }

    modifiers |= modifier;
}

if (!TryParseKey(parts[^1], out var code, out var name))
{
    error = ModifierNames.ContainsKey(parts[^1])
        ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
        : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
    return false;
}

var candidate = new Hotkey(modifiers, code, name);
if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
{
    error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
    return false;
}
```

- Divide por `+`, recortando espacios (`"win + shift + x"` funciona). Una parte vacía (`"Shift+"`, `""`) se rechaza.
- Todo salvo la última parte debe ser un modificador: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`, sin
  distinguir mayúsculas y minúsculas (`StringComparer.OrdinalIgnoreCase`). Las repeticiones se rechazan.
- La última parte es la tecla. El mensaje de error distingue "terminaste con un modificador" de "tecla desconocida".
- **Una tecla sola se rechaza** salvo que nunca se escriba en el uso normal: `CanStandAlone` es `PrintScreen (0x2C)`,
  `Pause (0x13)` o `F13`–`F24 (0x7C–0x87)`. Registrar `X` a secas robaría cada "x" que el usuario escribiera en
  cualquier aplicación.

### TryParseKey

| Entrada | Código de tecla virtual | Por qué ese código |
|---|---|---|
| Una letra o dígito ASCII | El propio carácter en mayúscula (`'X'` = `0x58`, `'5'` = `0x35`) | Los códigos de tecla virtual de Windows para A–Z y 0–9 son iguales a sus códigos ASCII. |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `VK_F1` es `0x70`, consecutivos. |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, flechas, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | de la tabla `NamedKeys` | Valores `VK_` fijos. |

`ToString()` reconstruye una forma canónica en un orden fijo (`Ctrl+Alt+Shift+Win+Key`), así que `"win + shift + x"`
se muestra y se registra en el log como `Shift+Win+X`, y `PrtSc` como `PrintScreen`.

## WindowCapture y CapturedImage

[`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs).

```csharp
internal sealed record CapturedImage(Bitmap Image, Rectangle Bounds, string? Window) : IDisposable
{
    public byte[] ToPng()
    {
        using var stream = new MemoryStream();
        Image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public void Dispose() => Image.Dispose();
}
```

`Bounds` es dónde estaba la imagen en la pantalla, en píxeles físicos (se usa para dibujar el contorno en el mismo
sitio); `Window` es el título de la ventana (se muestra en la transcripción), null para un monitor entero.

### ¿Por qué copiar la pantalla?

El comentario de la clase explica la decisión principal: **copiar la pantalla** (en lugar de pedirle a la ventana que
se pinte a sí misma, como hace `PrintWindow`) funciona con cualquier tipo de app, incluidas las ventanas de
Chromium/WebView2 renderizadas por GPU como Teams, WhatsApp y los navegadores. Esas ventanas a menudo se pintan en
negro o vacías cuando se les pide que se dibujen fuera de la pantalla. El coste: lo que tape la ventana (una
notificación, otra ventana encima) también sale en la imagen. Para un botón de "captura lo que estoy mirando", es el
intercambio correcto.

### CaptureForeground

```csharp
public static CapturedImage CaptureForeground()
{
    var window = GetForegroundWindow();
    string? title = null;
    Rectangle bounds;
    if (window != IntPtr.Zero && !IsIconic(window) && !IsShell(window) && TryGetBounds(window, out bounds))
    {
        title = GetTitle(window);
    }
    else
    {
        bounds = MonitorUnderCursor();
    }

    bounds.Intersect(VirtualScreen());
    if (bounds.Width <= 0 || bounds.Height <= 0)
    {
        throw new InvalidOperationException("The foreground window is not on screen.");
    }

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
}
```

1. **Qué capturar.** La ventana en primer plano (`GetForegroundWindow`), salvo que no haya ninguna, esté minimizada
   (`IsIconic`), sea el escritorio o la barra de tareas (`IsShell`), o no se puedan leer sus límites. En esos casos:
   el **monitor bajo el ratón** entero. Pulsar el atajo con el escritorio delante significa "la pantalla que estoy
   mirando".
2. **Recortar a la pantalla virtual.** La *pantalla virtual* es el rectángulo que contiene todos los monitores
   (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN` = 76–79). Una ventana
   maximizada se extiende unos píxeles más allá de su monitor; una ventana arrastrada a medias fuera de la pantalla
   tiene partes que no existen como píxeles. `Intersect` se queda con lo que se puede copiar. Las coordenadas pueden
   ser negativas (un monitor a la izquierda del principal).
3. **Un bitmap de 24 bits** (sin alfa: la pantalla no lo tiene, y el PNG sale más pequeño).
4. **`BitBlt` desde el DC de la pantalla.** `GetDC(NULL)` es un contexto de dispositivo (device context) para la
   pantalla entera. `graphics.GetHdc()` da el DC del bitmap. `BitBlt` copia un rectángulo de uno a otro con la
   operación raster `SRCCOPY | CAPTUREBLT`. `CAPTUREBLT (0x40000000)` pide incluir las **ventanas en capas** (layered
   windows: menús abiertos, tooltips, superposiciones), que de otro modo se omiten. El `Graphics.CopyFromScreen` de
   .NET sería más sencillo, pero rechaza esa combinación de flags (comentario en el código).
5. **Liberar en `finally`.** Los DC de pantalla son un recurso limitado del sistema: `ReleaseDC` y `ReleaseHdc` se
   ejecutan siempre.
6. **`catch { bitmap.Dispose(); throw; }`**: si algo falla después de crear el bitmap, se libera antes de que la
   excepción siga su camino (quien llama nunca lo recibió, así que nadie más lo liberaría).

### TryGetBounds: el marco visible

```csharp
private static bool TryGetBounds(IntPtr window, out Rectangle bounds)
{
    if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out var rect, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(window, out rect))
    {
        bounds = Rectangle.Empty;
        return false;
    }

    bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
    return bounds.Width > 0 && bounds.Height > 0;
}
```

En Windows 10 y 11, `GetWindowRect` incluye un **borde de redimensionado invisible** de varios píxeles alrededor de
cada ventana (la zona donde el ratón se convierte en una flecha de redimensionar). Capturar ese rectángulo incluiría
una franja de lo que haya detrás. `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)` le pide el marco visible al
Desktop Window Manager. Devuelve un `HRESULT` (0 = éxito); solo si falla el código recurre a `GetWindowRect`.

### Funciones auxiliares

| Auxiliar | Comportamiento |
|---|---|
| `MonitorUnderCursor()` | `GetCursorPos`, `MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST = 2)`, `GetMonitorInfo` → el rectángulo completo del monitor (`rcMonitor`, no el área de trabajo, así que la barra de tareas queda incluida). Si falla, usa la pantalla virtual. |
| `VirtualScreen()` | `GetSystemMetrics(76..79)`. |
| `IsShell(window)` | El nombre de clase (`GetClassName`) es `Progman` o `WorkerW` (escritorio), `Shell_TrayWnd` o `Shell_SecondaryTrayWnd` (barras de tareas). |
| `GetTitle(window)` | `GetWindowTextLength` + `GetWindowText`; null si está vacío. |
| `Rect`, `NativePoint`, `MonitorInfo` | Structs `[StructLayout(LayoutKind.Sequential)]` que coinciden campo por campo con `RECT`, `POINT`, `MONITORINFO` de Win32. `MonitorInfo.Size` debe valer `Marshal.SizeOf<MonitorInfo>()` antes de la llamada: Win32 lo usa para saber qué versión del struct recibió. |

## CaptureFeedback y FlashForm

[`CaptureFeedback.cs`](../../../../src/Earshot.Cli/Screenshots/CaptureFeedback.cs). El comentario fija la regla:
"Discreet confirmation that never takes the focus" (confirmación discreta que nunca toma el foco). Debe usarse desde
el thread de interfaz de las capturas.

```csharp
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

    // ...
}
```

`RGB(0, 120, 212)` es el azul del color de énfasis predeterminado de Windows (`#0078D4`).

Usa un *constructor primario* de C# 12 (`(bool sound, bool flash)`): los parámetros están disponibles en toda la
clase. Con `Sound = false` ni siquiera se crea ningún reproductor.

| Miembro | Comportamiento |
|---|---|
| `Load(wav)` | `new SoundPlayer(new MemoryStream(wav))` y `Load()` ya, para que reproducir después sea instantáneo. |
| `Play(player)` | `player?.Play()` (asíncrono, retorna enseguida). `InvalidOperationException` / `TimeoutException` (sin dispositivo de audio) se ignoran: "the outline is still shown" (el contorno se muestra igual). |
| `Flash(area, color)` | Si el destello está activado: quita cualquier contorno anterior, crea un `FlashForm`, se suscribe a su `Finished` (lo libera, y limpia `_flash` si sigue siendo el actual) y lo inicia. |
| `Dismiss()` | Libera el contorno actual de inmediato y llama a `DwmFlush()`, que espera hasta que el Desktop Window Manager haya compuesto el siguiente fotograma, es decir, hasta que el contorno haya desaparecido de verdad de la pantalla. Se llama antes de cada captura. |
| `Dispose()` | Libera el contorno y ambos reproductores. |

### FlashForm

Un `Form` que **deja pasar los clics, nunca se activa, está siempre encima y se desvanece solo**:

```csharp
private const int WsExTopmost = 0x8;
private const int WsExTransparent = 0x20;
private const int WsExToolWindow = 0x80;
private const int WsExNoActivate = 0x08000000;
private const int Thickness = 4;
private const int HoldMs = 250;
private const int FadeMs = 350;
private const double StartOpacity = 0.95;

// ...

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
```

| Ajuste | Efecto |
|---|---|
| `FormBorderStyle.None`, `ShowInTaskbar = false` | Sin barra de título, sin botón en la barra de tareas. |
| `BackColor = TransparencyKey = Magenta` | Todo píxel magenta es totalmente transparente: solo se ve el borde de 4 píxeles pintado en `OnPaint`. |
| `Opacity = 0.95` | La ventana pasa a ser *en capas* (layered); así la opacidad se puede animar. |
| `WS_EX_TOPMOST` | Por encima de las ventanas normales. |
| `WS_EX_TRANSPARENT` | Los clics del ratón la **atraviesan** hasta la ventana de abajo. |
| `WS_EX_TOOLWINDOW` | No aparece en Alt+Tab. |
| `WS_EX_NOACTIVATE` + `ShowWithoutActivation` | Mostrarla nunca le roba el foco a la app de la reunión (escribir en un chat no se interrumpe). |
| `AutoScaleMode.None`, `WndProc` ignorando `WM_DPICHANGED (0x02E0)` | Los límites ya están en píxeles físicos (el thread es consciente del DPI por monitor): Windows Forms no debe reescalar ni mover el formulario cuando cae en un monitor con otro DPI. |

`Start()` muestra el formulario, vuelve a fijar los límites **otra vez** después de `Show()` (píxeles físicos;
mostrarlo puede ajustarlos) e inicia un temporizador de 15 ms. `OnPaint` rellena cuatro rectángulos (arriba, abajo,
izquierda, derecha) de `Thickness = 4`. `Tick` mantiene la opacidad completa durante 250 ms y luego la reduce
linealmente durante 350 ms:

```csharp
var opacity = StartOpacity * (1 - ((elapsed - HoldMs) / FadeMs));
```

y lanza `Finished` cuando llega a 0. El contorno entero dura 600 ms.

## Tones

[`Tones.cs`](../../../../src/Earshot.Cli/Screenshots/Tones.cs): "Short, quiet feedback sounds generated in memory
(no sound files to ship)" (sonidos de respuesta cortos y suaves generados en memoria, sin archivos de sonido que
distribuir).

```csharp
private const int SampleRate = 44100;

public static byte[] Success() => Wav([(1568, 0.04), (0, 0.025), (2093, 0.06)], volume: 0.12);
public static byte[] Failure() => Wav([(392, 0.09), (0, 0.035), (262, 0.16)], volume: 0.2);
```

| Tono | Notas | Carácter |
|---|---|---|
| Éxito | 1568 Hz (G6) durante 40 ms, 25 ms de silencio, 2093 Hz (C7) durante 60 ms; volumen 12 % | Dos pitidos suaves, agudos, *ascendentes*. |
| Fallo | 392 Hz (G4) durante 90 ms, 35 ms de silencio, 262 Hz (≈ C4) durante 160 ms; volumen 20 % | Dos notas más graves, *descendentes*. |

(Los nombres de las notas son los nombres estándar en temperamento igual de esas frecuencias.) Ascendente = bien,
descendente = mal es una convención habitual del diseño de sonido; el fallo es más fuerte y más largo porque necesita
atención.

### Wav: síntesis

```csharp
foreach (var (hz, seconds) in notes)
{
    var count = (int)(seconds * SampleRate);
    var fade = Math.Min(count / 2, SampleRate / 200); // 5 ms
    for (var i = 0; i < count; i++)
    {
        if (hz <= 0)
        {
            samples.Add(0);
            continue;
        }

        var envelope = Math.Min(1, Math.Min(i, count - 1 - i) / (double)Math.Max(fade, 1));
        var decay = Math.Exp(-3.0 * i / count);
        samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / SampleRate) * envelope * decay * volume * short.MaxValue));
    }
}
```

Cada muestra es una onda senoidal `sin(2π·f·t)` con `t = i / 44100`, multiplicada por:

- una **envolvente**: una rampa lineal de subida durante los primeros 5 ms (`SampleRate / 200` = 220 muestras) y de
  bajada durante los últimos 5 ms. Empezar o detener una senoide de golpe produce un **clic** audible (un salto
  repentino en la forma de onda);
- un **decaimiento** `e^(-3·i/count)`: la nota se apaga hasta un 5 % aproximadamente al final (`e^-3 ≈ 0.05`), como
  una campana golpeada, lo que suena más suave que un pitido plano;
- el **volumen** y `short.MaxValue` (32767) para escalar a enteros de 16 bits.

Ejemplo resuelto: el tono de éxito tiene `0.04 × 44100 = 1764` + `0.025 × 44100 = 1102` + `0.06 × 44100 = 2646` =
**5512 muestras** (125 ms), es decir, `5512 × 2 = 11024` bytes de datos, 11068 bytes con la cabecera. La prueba
comprueba que cada tono dura entre 0.05 y 0.5 s.

### Wav: la cabecera del archivo

```csharp
var dataBytes = samples.Count * 2;
writer.Write("RIFF"u8);
writer.Write(36 + dataBytes);
writer.Write("WAVE"u8);
writer.Write("fmt "u8);
writer.Write(16);
writer.Write((short)1); // PCM
writer.Write((short)1); // mono
writer.Write(SampleRate);
writer.Write(SampleRate * 2);
writer.Write((short)2);
writer.Write((short)16);
writer.Write("data"u8);
writer.Write(dataBytes);
```

| Escritura | Campo | Valor aquí |
|---|---|---|
| `"RIFF"`, `36 + dataBytes` | Id del chunk RIFF y tamaño de todo lo que sigue a este campo | Cabecera de 44 bytes menos los 8 primeros, más los datos |
| `"WAVE"` | Tipo de formulario (form type) | |
| `"fmt "`, `16` | Id del chunk de formato y su tamaño | 16 bytes para PCM |
| `(short)1` | Formato de audio | 1 = PCM (enteros, sin compresión) |
| `(short)1` | Canales | mono |
| `SampleRate` | Muestras por segundo | 44100 |
| `SampleRate * 2` | Bytes por segundo | 88200 (frecuencia × alineación de bloque) |
| `(short)2` | Alineación de bloque (block align) | canales × 2 bytes |
| `(short)16` | Bits por muestra | 16 |
| `"data"`, `dataBytes` | Id del chunk de datos y tamaño | muestras × 2 |

La cabecera canónica de 44 bytes de un WAV PCM, escrita a mano. `"RIFF"u8` es un literal de cadena UTF-8 (un
`ReadOnlySpan<byte>`), así que los cuatro bytes ASCII se escriben sin paso de codificación. `BinaryWriter` escribe
enteros little-endian, que es lo que espera WAV. Ver [Formato de archivo WAV](../08-concepts/wav-file-format.md) y
[muestreo y PCM](../08-concepts/sampling-and-pcm.md). Los tonos suenan a 44,1 kHz, a diferencia de las grabaciones, que
son de 16 kHz (lo que quiere Whisper); un pitido de respuesta es para oídos humanos.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Se pulsa el atajo sin ninguna reunión en grabación | El sink devuelve null: tono grave, contorno rojo, globo "No meeting is being recorded, so the screenshot was not saved." (si hay icono junto al reloj), log Info. |
| Otra app ya usa `Shift+Win+X` | `RegisterHotKey` falla: log de advertencia, globo "Screenshot shortcut unavailable" con la sugerencia de `config set`; la grabación no se ve afectada. |
| Se cambia `Screenshots.Hotkey` con Earshot en marcha | `Screenshots.*` solo se aplica al reiniciar (`LiveConfig`): el nuevo atajo vale después de un reinicio (el README lo dice). |
| El atajo es inválido en `config.json` | `ConfigValidator` rechaza toda la configuración ("Screenshots.Hotkey is invalid: ..."), así que Earshot no arranca hasta que se corrija o `Screenshots.Enabled` sea false. |
| El escritorio o la barra de tareas está delante | Se captura el monitor entero bajo el ratón, sin título de ventana. |
| La ventana en primer plano está minimizada | Igual: el monitor bajo el ratón. |
| La ventana está en parte fuera de la pantalla | Solo se captura la parte visible (recortada a la pantalla virtual); el contorno se dibuja ahí. |
| La ventana está entera fuera de la pantalla | `InvalidOperationException("The foreground window is not on screen.")` → "Could not capture the screen", sin contorno (no hay área). |
| Dos pulsaciones seguidas muy rápido | La segunda se ignora mientras se guarda el primer PNG (`_busy`). |
| Dos capturas en el mismo segundo | `FileNameTemplate.MakeUnique` le da otro nombre al segundo archivo. |
| No hay dispositivo de salida de audio | El tono falla en silencio; el contorno se muestra. |
| Una pantalla con escala al 150 %, o dos monitores con escalas distintas | El thread es consciente del DPI por monitor: límites, copia y contorno están en píxeles físicos. |
| Compartir la pantalla *con el sonido del equipo* | El tic suena por los altavoces y los demás pueden oírlo (README); `Screenshots.Sound = false` lo desactiva. |
| Disco lleno al guardar | El sink lanza una excepción; `task.IsFaulted` → log de error, contorno rojo, "Could not save the screenshot: ...". |
| Contenido protegido (vídeo con DRM) | No se trata de forma especial: copiar la pantalla da lo que el compositor devuelva para él (a menudo negro). *No verificado en el código.* |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Validación | ¿En vivo? |
|---|---|---|---|
| `Screenshots.Enabled` | `true` | — | Reinicio (`Screenshots.*` solo se aplica al reiniciar). |
| `Screenshots.Hotkey` | `"Shift+Win+X"` | `Hotkey.TryParse` cuando está activado | Reinicio. |
| `Screenshots.Sound` | `true` | — | Reinicio. |
| `Screenshots.Flash` | `true` | — | Reinicio. |
| `Output.Notifications` | `true` | — | En vivo (solo afecta a los globos de fallo, a través del icono junto al reloj). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | — | Adónde van las imágenes (se lee en cada captura a través de las opciones). |

## Pruebas

| Prueba | Qué demuestra |
|---|---|
| `HotkeyTests.Parses_shortcuts` (8 casos) | Mayúsculas y espacios, alias `Control`/`Windows`, teclas F, `PrtSc` → `PrintScreen`, `PrintScreen` y `F13` solas; `ToString` canónico. |
| `HotkeyTests.Rejects_invalid_shortcuts` (10 casos) | null, vacío, `+` al final, termina en modificador, modificador desconocido, modificador repetido, tecla desconocida, `X` sola, `F5` sola, `F25`. |
| `HotkeyTests.Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | `ConfigValidator` informa de `Screenshots.Hotkey` solo cuando están activadas. |
| `ScreenshotTranscriptTests.Markdown_places_each_screenshot_before_the_next_paragraph` | Imágenes ordenadas por tiempo y colocadas entre párrafos; el `[beta]` del título escapado y el salto de línea aplanado. |
| `ScreenshotTranscriptTests.Links_with_spaces_use_angle_brackets` | `![...](<14 00 (teams)/00-00-00.png>)`. |
| `ScreenshotTranscriptTests.Text_lists_screenshots_in_order` | La línea `[00:12:34] Screenshot: ... (title)` del formato `.txt`. |
| `ScreenshotTranscriptTests.Write_copies_screenshots_into_a_folder_named_after_the_transcript` | Carpeta con el nombre de la transcripción; una imagen que falta se salta. |
| `ScreenshotTranscriptTests.Retention_deletes_the_screenshots_of_old_transcripts_but_not_other_files` | La retención quita las imágenes de Earshot (y cuenta sus bytes), pero conserva un archivo del usuario, y quita la carpeta cuando queda vacía. |
| `ToneTests.Feedback_sounds_are_short_valid_wav_files` | `RIFF`/`WAVE`, tamaños correctos en la cabecera, 0.05–0.5 s. |
| `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting` | Un atajo ocupado se informa a través de `notify` y `Start` retorna enseguida. |

La captura en sí (`WindowCapture`) y el contorno no tienen pruebas unitarias: necesitan un escritorio real. El
comentario del csproj dice que el atajo se verificó a mano en un build con trimming.

## Autoevaluación

1. ¿Por qué la ventana del atajo, `RegisterHotKey` y el bucle de mensajes tienen que estar en el mismo thread?
   <details><summary>Respuesta</summary>Un atajo se registra para una ventana, y Windows envía <code>WM_HOTKEY</code> a la cola de mensajes del thread dueño de esa ventana. Solo un bucle de mensajes en ese thread lo recogerá y lo despachará al <code>WndProc</code> de la ventana.</details>
2. ¿Por qué el thread de capturas llama a `SetThreadDpiAwarenessContext(PER_MONITOR_AWARE_V2)`?
   <details><summary>Respuesta</summary>Para que los límites de ventanas, los límites de monitores y la ventana del contorno estén todos en píxeles físicos en todos los monitores. Un thread que no es consciente del DPI recibiría coordenadas escaladas y virtualizadas, y capturaría el área equivocada o una imagen borrosa en pantallas con escala.</details>
3. ¿Por qué la imagen se captura en el thread STA, pero se codifica y guarda en el pool de threads?
   <details><summary>Respuesta</summary>La copia debe ocurrir de inmediato, mientras la pantalla todavía muestra lo que el usuario veía, y en el thread consciente del DPI. La codificación PNG y la escritura en disco son más lentas y bloquearían el bucle de mensajes (animación del contorno, siguiente atajo), así que van al pool; el resultado vuelve con <code>BeginInvoke</code> porque la ventana de respuesta pertenece al thread STA.</details>
4. ¿Qué da `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` que `GetWindowRect` no da?
   <details><summary>Respuesta</summary>El marco visible de la ventana. En Windows 10/11, <code>GetWindowRect</code> incluye bordes de redimensionado invisibles, que añadirían a la captura una franja del fondo.</details>
5. ¿Qué hace que el contorno deje pasar los clics y no pueda robar el foco?
   <details><summary>Respuesta</summary><code>WS_EX_TRANSPARENT</code> (el ratón lo atraviesa), <code>WS_EX_NOACTIVATE</code> y <code>ShowWithoutActivation</code> (nunca se activa), además de <code>WS_EX_TOOLWINDOW</code> (no aparece en Alt+Tab) y una clave de transparencia magenta para que solo se vea el borde de 4 píxeles.</details>
6. ¿Por qué los tonos suben y bajan gradualmente durante 5 ms?
   <details><summary>Respuesta</summary>Empezar o detener una onda senoidal de golpe produce un salto repentino en la forma de onda, que se oye como un clic. Una rampa lineal corta en ambos extremos lo elimina.</details>
7. ¿Por qué se permite `Shift+Win+X` pero se rechaza `X` sola, mientras que `F13` sola sí se permite?
   <details><summary>Respuesta</summary>Un atajo global se traga la tecla en todas partes. Una tecla que se usa al escribir normalmente debe llevar un modificador; si no, el usuario ya no podría escribirla. PrintScreen, Pause y F13–F24 no se escriben en el uso normal, así que pueden ir solas.</details>

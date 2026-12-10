# Atajos de teclado globales

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** un *atajo de teclado global* (global hotkey) es una combinación de teclas que un programa le pide
> a Windows que le reserve, para que se le avise cuando el usuario la pulsa, aunque otra app tenga el foco.

## El problema que resuelve

Normalmente las pulsaciones de teclas van a la ventana que tiene el **foco del teclado**. Durante una reunión esa
ventana es Teams, un navegador o una presentación, nunca Earshot (que quizá ni siquiera tenga una ventana visible).
Aun así, el usuario quiere una combinación de teclas que, pulsada en cualquier sitio, haga una captura de pantalla y
la adjunte a la reunión, y, con la detección de tareas activada, otra que diga "aquí hay una tarea".

Hay dos formas de ver las teclas pulsadas en otras apps:

| Forma | Cómo | Coste |
|---|---|---|
| **Hook de teclado de bajo nivel** (`SetWindowsHookEx(WH_KEYBOARD_LL)`) | Windows te llama en **cada** pulsación de tecla de cada app. | Ves todo lo que escribe el usuario (huele mal en privacidad y seguridad), ralentizas la escritura si eres lento y los antivirus desconfían. |
| **Atajo registrado** (`RegisterHotKey`) | Nombras **una** combinación; Windows te envía un mensaje solo cuando se pulsa. | Solo una app puede ser dueña de una combinación; tienes que elegir teclas que no use nadie más. |

Earshot usa la segunda: se entera exactamente de las combinaciones que registró y de nada más.

## Analogía

> 💡 **Analogía.** La recepción de un edificio. Un hook de bajo nivel es como pedir a recepción que te lea todas las
> cartas que llegan para cualquiera. Un atajo registrado es como reservar un buzón: "todo lo que vaya dirigido a
> *Shift+Win+X* es para mí". Solo un inquilino puede tener un buzón concreto; si ya está ocupado, recepción dice que
> no.
> Dónde deja de funcionar: un buzón real guarda las cartas hasta que las recoges, mientras que la pulsación de un
> atajo es un mensaje en la cola de tu thread: si tu thread no ejecuta un bucle de mensajes, nunca te enteras.

## Cómo funciona

### 1. Registrar

```c
BOOL RegisterHotKey(HWND hWnd, int id, UINT fsModifiers, UINT vk);
```

- `hWnd`: la ventana que recibirá el mensaje. Puede ser invisible.
- `id`: tu propio número para este atajo, para que una ventana pueda tener varios.
- `fsModifiers`: una máscara de bits: `MOD_ALT` 0x1, `MOD_CONTROL` 0x2, `MOD_SHIFT` 0x4, `MOD_WIN` 0x8, más
  `MOD_NOREPEAT` 0x4000 (no volver a enviarlo mientras la tecla siga pulsada).
- `vk`: el **código de tecla virtual** (virtual-key code) de la tecla principal.

Devuelve `FALSE` si otro programa (o el propio Windows) ya registró esa combinación.

### 2. Recibir

Cuando el usuario pulsa la combinación, Windows publica `WM_HOTKEY` (0x0312) en el thread dueño de `hWnd`, con
`wParam` = el `id`. El [bucle de mensajes](message-loop-and-sta.md) del thread lo despacha al procedimiento de
ventana.

### 3. Anular el registro

`UnregisterHotKey(hWnd, id)` libera la combinación. Windows también la libera cuando se destruye la ventana o termina
el proceso, pero liberarla de forma explícita es de buena educación.

### Códigos de tecla virtual

Un código de tecla virtual nombra el **significado de una tecla física**, no un carácter. Algunos valores que usa
Earshot:

| Tecla | Código | Regla |
|---|---|---|
| `A`–`Z`, `0`–`9` | El código ASCII de la letra mayúscula o del dígito (`X` = 0x58) | `code = c` |
| `F1`–`F24` | 0x70–0x87 | `0x70 + number - 1` |
| `Space` | 0x20 | tabla de nombres |
| `PrintScreen` | 0x2C | tabla de nombres |
| `Pause` | 0x13 | tabla de nombres |

### Ejemplo práctico: `Shift+Win+X`

El atajo predeterminado de Earshot es `Shift+Win+X`.

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'X'                              = 0x58
RegisterHotKey(hwnd, 0x4553, 0x400C, 0x58)
```

`0x4553` es el id de Earshot: los bytes ASCII de "ES".

El atajo de tareas, `Shift+Win+K` por defecto (`TaskDetection.Hotkey`), funciona igual, en un thread y una ventana
propios, con otro id:

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'K'                              = 0x4B
RegisterHotKey(hwnd, 0x4554, 0x400C, 0x4B)   // 0x4554 = "ET"
```

```mermaid
sequenceDiagram
    participant U as Usuario (en Teams)
    participant W as Windows
    participant Q as "Thread Earshot screenshots"
    participant H as HotkeyWindow (solo mensajes)
    Note over Q,H: al arrancar: RegisterHotKey(H, 0x4553, 0x400C, 0x58)
    U->>W: pulsa Shift+Win+X
    W->>Q: publica WM_HOTKEY (wParam = 0x4553)
    Q->>H: DispatchMessage
    H->>H: WndProc: Msg == 0x0312 y WParam == 0x4553 → OnHotkey()
    Note over U: Teams nunca ve la pulsación
```

### Adónde va el mensaje: una ventana solo de mensajes

`RegisterHotKey` necesita una ventana, pero Earshot no muestra ninguna. La respuesta es una **ventana solo de
mensajes** (message-only window): una ventana cuyo padre es `HWND_MESSAGE` (-3). Nunca se dibuja y no aparece entre
las ventanas de primer nivel; solo recibe mensajes. En Earshot es un `NativeWindow` diminuto:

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

(de [`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs)). Pasar `0` (sin ventana) a
`RegisterHotKey` también está permitido; entonces `WM_HOTKEY` va a la cola del thread sin ventana, y un bucle de
WinForms no lo despacharía a ningún `WndProc`. Una ventana es más sencillo.

### El registro y su fallo

```csharp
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
```

Fíjate en el orden: registrar, ejecutar el bucle (que se bloquea hasta el cierre), anular el registro. Las tres cosas
ocurren en el mismo thread, porque el atajo pertenece al thread dueño de la ventana. Un fallo no detiene la
grabación: las capturas de pantalla son una comodidad.

[`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) es el mismo código hecho genérico: un
nombre (`"task"`) y una `Action` en lugar de la lógica de capturas. `GlobalHotkey.Start(keys, name, pressed, notify)`
devuelve null para teclas vacías, y para teclas que `Hotkey.TryParse` rechaza (advertencia "The task shortcut is
invalid (...)"). Cuando `RegisterHotKey` falla, lo registra en el log y muestra "Shortcut unavailable" con "The task
shortcut Shift+Win+K is already used by another app. Choose another one in the Earshot app."; cuando funciona, el
log dice "Task shortcut: Shift+Win+K.". Una excepción lanzada por la acción se captura y se registra ("The task
shortcut failed."), así que el bucle sigue funcionando. La acción es `TaskDetector.MarkHere()`: una tarjeta
provisional al instante, y la siguiente verificación vuelve a leer los últimos 90 segundos (ver
[core-task-detection.md](../03-modules/core-task-detection.md)).

### Elegir combinaciones seguras

Un atajo global le roba las teclas a todas las demás apps. Por eso el parser de Earshot rechaza una letra sola:

```csharp
/// <summary>Keys that may be used without a modifier (they are not typed in normal use).</summary>
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

Solo `PrintScreen`, `Pause` y `F13`–`F24` pueden ir solas. Todo lo demás necesita al menos un modificador, "para no
capturar la escritura normal". El propio Windows es dueño de muchas combinaciones `Win+…`; elegir `Shift+Win+…`
reduce la probabilidad de un choque, pero cualquier app puede seguir quedándose una antes.

## Dónde aparece en Earshot

| Clase | Qué hace |
|---|---|
| [`Hotkey`](../03-modules/cli-screenshots.md#hotkey-core) (Core) | Convierte un texto como `Shift+Win+X` en modificadores (con los valores `MOD_*`) y un código de tecla virtual; lo vuelve a escribir en un orden fijo. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Es dueño del thread, de la ventana solo de mensajes, de `RegisterHotKey`/`UnregisterHotKey` y de `OnHotkey`. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | El bucle de mensajes que entrega `WM_HOTKEY`. |
| [`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | El atajo de tareas: el mismo thread, ventana y registro, ejecutando cualquier `Action`. Lo inicia `RunCommand` solo mientras `TaskDetection.Enabled`. |
| `ConfigValidator` ([core-configuration.md](../03-modules/core-configuration.md)) | Rechaza un `Screenshots.Hotkey` no válido cuando las capturas de pantalla están activadas, un `TaskDetection.Hotkey` no válido cuando no está vacío, y un `TaskDetection.Hotkey` con las mismas teclas que `Screenshots.Hotkey` mientras las capturas están activadas. |
| `TrayIcon` ([cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#trayicon)) | Muestra los globos "Screenshot shortcut unavailable" y "Shortcut unavailable" a través del callback `notify`. |

Los ajustes `Screenshots.*` se leen al arrancar, así que un atajo de capturas nuevo necesita reiniciar el grabador.
El atajo de tareas sigue sus ajustes en vivo: `RunCommand.UpdateTaskHotkey` se ejecuta tras cada recarga aplicada de
la configuración y vuelve a registrar `TaskDetection.Hotkey` cuando cambiaron las teclas o `TaskDetection.Enabled`
(ver [cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runengineasync-el-grabador-en-sí)).
Los dos atajos tienen que ser distintos: solo uno de ellos podría registrarse (el de capturas, que arranca primero),
así que, mientras `Screenshots.Enabled` está activado, `ConfigValidator` rechaza un `TaskDetection.Hotkey` con las
mismas teclas, escritas en cualquier orden ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (Shift+Win+X).").

## 🧪 Pruébalo

Un programa diminuto (`dotnet run app.cs`, SDK de .NET 10+) que registra `Ctrl+Alt+Shift+F24` (es muy improbable que
esté ocupada; es la misma combinación que usan las pruebas de Earshot) e imprime cuándo se dispara. La mayoría de los
teclados no tienen tecla F24, así que también muestra qué pasa cuando la combinación está libre pero no se usa.
Cambia `0x87` por `0x4B` (`K`) para probar una tecla que puedas pulsar.

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Runtime.InteropServices;
using System.Windows.Forms;

var window = new HotWindow();
bool ok = RegisterHotKey(window.Handle, 1, 0x2 | 0x1 | 0x4 | 0x4000, 0x87);
Console.WriteLine(ok ? "Registered. Press it, close with Ctrl+C." : $"Taken (error {Marshal.GetLastWin32Error()}).");
if (ok) Application.Run();

[DllImport("user32.dll", SetLastError = true)]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);

class HotWindow : NativeWindow
{
    public HotWindow() => CreateHandle(new CreateParams { Parent = -3 });
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) Console.WriteLine($"WM_HOTKEY id={m.WParam} at {DateTime.Now:T}");
        base.WndProc(ref m);
    }
}
```

Ejecútalo dos veces a la vez: la segunda copia imprime "Taken". Ese es exactamente el caso que Earshot notifica como
"Screenshot shortcut unavailable". (Programa genérico; no toca Earshot.)

## Para profundizar

- 📚 [`RegisterHotKey` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)
- 📚 [`WM_HOTKEY`](https://learn.microsoft.com/windows/win32/inputdev/wm-hotkey)
- 📚 [Códigos de tecla virtual](https://learn.microsoft.com/windows/win32/inputdev/virtual-key-codes)
- 📚 [Ventanas solo de mensajes](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)
- 📚 [Hooks de teclado de bajo nivel (`LowLevelKeyboardProc`)](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc), el enfoque que Earshot evita

## Autoevaluación

1. ¿Por qué Earshot usa `RegisterHotKey` en lugar de un hook de teclado?
   <details><summary>Respuesta</summary>Solo se entera de una combinación, nunca de lo que el usuario escribe en otros sitios, y no se interpone en el camino de cada pulsación.</details>
2. ¿Cuál es el valor de `fsModifiers` para `Ctrl+Shift+S` con `MOD_NOREPEAT`, y cuál el `vk`?
   <details><summary>Respuesta</summary>0x2 | 0x4 | 0x4000 = 0x4006; vk = 'S' = 0x53.</details>
3. ¿Por qué falla `RegisterHotKey`, y qué ve el usuario?
   <details><summary>Respuesta</summary>La combinación ya la registró otra app (o Windows). Earshot escribe un aviso en el log y muestra el aviso "Screenshot shortcut unavailable"; la grabación continúa.</details>
4. ¿Por qué `F13` se puede usar sola pero `F5` no?
   <details><summary>Respuesta</summary>F13–F24 no se teclean en el uso normal (la mayoría de los teclados no las tienen), así que quedárselas solas no le roba nada a nadie. F5 la usan los navegadores y muchas apps.</details>
5. ¿Qué pasaría si el thread que llamó a `RegisterHotKey` no ejecutara ningún bucle de mensajes?
   <details><summary>Respuesta</summary><code>WM_HOTKEY</code> se quedaría en su cola sin leer, así que no pasaría nada cuando el usuario pulsara las teclas.</details>
6. ¿Por qué un `TaskDetection.Hotkey` nuevo se aplica sin reiniciar y un `Screenshots.Hotkey` nuevo no?
   <details><summary>Respuesta</summary><code>RunCommand</code> escucha <code>ConfigReloader.Applied</code> y, cuando cambiaron las teclas de tareas, libera el <code>GlobalHotkey</code> anterior (que anula el registro en su propio thread) e inicia uno nuevo. <code>Screenshots.*</code> solo se aplica tras reiniciar, así que <code>ScreenshotHotkey</code> se inicia una sola vez.</details>

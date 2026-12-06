# Bucle de mensajes y STA

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un thread de interfaz gráfica de Windows pasa la vida en un *bucle de mensajes* (message loop),
> tomando de su cola los mensajes (clics, temporizadores, atajos de teclado, "por favor, ejecuta esto") de uno en
> uno y entregando cada uno a la ventana correcta, y ese thread debe vivir en un *apartamento de un solo thread*
> (STA, *single-threaded apartment*).

## El problema que resuelve

Windows no llama directamente a tu código cuando se mueve el ratón o se pulsa una tecla. No puede: tu programa puede
estar ocupado, y muchos threads pueden querer reaccionar. En su lugar, cada evento se convierte en un **mensaje**
(un registro pequeño: ventana destino, número de mensaje, dos parámetros) que se coloca en la **cola de mensajes**
del thread dueño de la ventana destino. Ese thread decide cuándo leerlo.

Esto da un modelo simple y seguro: todo el código que toca una ventana se ejecuta en **un** thread, un mensaje cada
vez, así que las ventanas no necesitan locks. El precio: alguien tiene que seguir leyendo la cola (el bucle), y el
código de otros threads debe **pedirle** a ese thread que haga el trabajo de interfaz en lugar de hacerlo él mismo.

Earshot se encuentra con esto dos veces en la línea de comandos: el **icono junto al reloj** y el **atajo de
captura de pantalla** son objetos de Windows Forms dentro de un programa de consola cuyo thread principal está
ocupado con código async. Cada uno recibe un thread propio que ejecuta un bucle:
[`StaMessageLoop`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs).

## Analogía

> 💡 **Analogía.** La cocina de un restaurante con un solo chef y un riel de comandas. Los camareros (Windows,
> otros threads) nunca cocinan: enganchan las comandas en el riel (`PostMessage`). El chef toma la siguiente
> comanda, la cocina, toma la siguiente. Nadie más toca los fogones, así que no hay choques. Si el chef deja de
> tomar comandas (una tarea larga dentro de un mensaje), los pedidos se acumulan y el restaurante "no responde".
> Dónde deja de funcionar: un chef real puede cocinar dos platos a la vez; un bucle de mensajes procesa
> estrictamente un mensaje cada vez, y un manejador de mensajes que se bloquea congela todo lo de ese thread.

## Cómo funciona

### El bucle

En el fondo, cada thread de interfaz ejecuta esto (Win32, simplificado):

```c
MSG msg;
while (GetMessage(&msg, NULL, 0, 0) > 0)   // wait for the next message; 0 means WM_QUIT
{
    TranslateMessage(&msg);                 // turn key presses into characters
    DispatchMessage(&msg);                  // call the target window's procedure (WndProc)
}
```

Windows Forms lo envuelve: `Application.Run(context)` ejecuta el bucle hasta `context.ExitThread()`, y el
`WndProc(ref Message m)` de cada ventana se llama para sus mensajes.

```mermaid
sequenceDiagram
    participant OS as Windows
    participant Q as Cola del thread de capturas
    participant L as Bucle de mensajes (Application.Run)
    participant W as Ventanas de ese thread
    OS->>Q: WM_HOTKEY (Shift+Win+X)
    L->>Q: GetMessage
    Q-->>L: WM_HOTKEY
    L->>W: HotkeyWindow.WndProc → OnHotkey copia la pantalla, el guardado va al pool
    Note over Q: cuando se guarda el PNG, el pool publica "muestra el contorno" (BeginInvoke)
    L->>Q: GetMessage
    Q-->>L: el delegado publicado
    L->>W: lo ejecuta: aparece FlashForm
    OS->>Q: WM_TIMER (temporizador de FlashForm, cada 15 ms)
    L->>W: FlashForm se desvanece un paso
```

El icono junto al reloj tiene el mismo esquema en **su propio** thread, con `WM_TIMER` cada 1000 ms llamando a
`Refresh`. Los dos bucles son threads separados ("Earshot tray" y "Earshot screenshots") que comparten la clase
`StaMessageLoop`. El título del commit `6bd4874` dice que "share one message loop thread" (comparten un thread de
bucle de mensajes); léelo como "comparten una clase de bucle de mensajes".

### Afinidad de thread

Una ventana pertenece al thread que la **creó**. Sus mensajes van a la cola de ese thread, y Windows Forms lanza
`InvalidOperationException` ("Cross-thread operation not valid") si otro thread toca un control. Por eso en Earshot
el `NotifyIcon`, el menú y el temporizador del icono se crean todos dentro de `TrayIcon.Run`, en el thread del
icono.

### Marshalling: Invoke y BeginInvoke

Para ejecutar código en el thread del bucle desde otro lugar, se publica un mensaje a una de sus ventanas:
`Control.BeginInvoke(action)` (vuelve enseguida) o `Control.Invoke(action)` (espera el resultado).
`StaMessageLoop.CreateInvoker()` crea un `Control` oculto exactamente para eso. Usos reales:

| Código | Desde | Hacia |
|---|---|---|
| `TrayIcon.ShowWarning` → `invoker.BeginInvoke(() => Notify(...))` | Thread de capturas o del pool | Thread del icono |
| `ScreenshotHotkey.OnHotkey` → `_loop.Invoker?.BeginInvoke(...)` | Continuación en el thread pool | Thread de capturas |
| `StaMessageLoop.Dispose` → `invoker.Invoke(context.ExitThread)` | Thread principal | El thread del bucle (solo él puede terminar su bucle) |

### Apartamentos y STA

Los *apartamentos* son un concepto de COM (consulta [COM interop](com-interop.md)): reglas sobre qué threads
pueden llamar a un objeto COM. Un thread de **apartamento de un solo thread** (STA) promete que los objetos que crea
solo se llaman en él, y ejecuta un bucle de mensajes para que las llamadas desde otros apartamentos se puedan
entregar como mensajes. El icono de notificación del shell, arrastrar y soltar, el portapapeles, muchos diálogos y
el propio Windows Forms requieren STA. En .NET el apartamento de un thread debe fijarse **antes** de que arranque:

```csharp
_thread = new Thread(body) { IsBackground = true, Name = name };
_thread.SetApartmentState(ApartmentState.STA);
```

(de `StaMessageLoop`). Un `Main` de WPF o WinForms lo obtiene de `[STAThread]`; el thread principal de una app de
consola es MTA (apartamento multithread) por defecto, de ahí el thread dedicado.

### Temporizadores que son mensajes

`System.Windows.Forms.Timer` no usa otro thread: le pide a Windows mensajes `WM_TIMER`, así que su `Tick` se
ejecuta **en el thread del bucle**, donde se permite tocar el icono. Por eso `TrayIcon` lo usa (1000 ms) y
`FlashForm` lo usa para el desvanecimiento (15 ms). Un `System.Threading.Timer` se dispararía en el thread pool.

### Ventanas solo de mensajes

Una ventana no tiene por qué ser visible. Una cuyo padre es `HWND_MESSAGE` existe solo para recibir mensajes: el
`HotkeyWindow` de Earshot es una, el destino de `WM_HOTKEY` (consulta [Atajos de teclado globales](global-hotkeys.md)).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | Crea el thread STA en segundo plano, ejecuta `Application.Run(ApplicationContext)`, ofrece un `Invoker`, termina el bucle desde su propio thread. |
| [`TrayIcon`](../03-modules/cli-background-and-tray.md#trayicon) | Crea el icono, el menú y un temporizador de WinForms en el thread del bucle; las acciones van al pool con `Task.Run` para que el bucle nunca se bloquee. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Ventana solo de mensajes + `RegisterHotKey` en el thread de su bucle; el trabajo pesado en el pool; el resultado vuelve por marshalling. |
| [`CaptureFeedback.FlashForm`](../03-modules/cli-screenshots.md#capturefeedback-y-flashform) | Una ventana animada por un temporizador de WinForms en el thread de capturas. |
| App WPF ([app-shell-and-services.md](../03-modules/app-shell-and-services.md)) | El `Dispatcher` de WPF es la misma idea: `Dispatcher.BeginInvoke(BringToFront)` desde el thread del lock de la ventana. |

## 🧪 Pruébalo

Un programa diminuto (`dotnet run app.cs` con el SDK de .NET 10 o posterior) que muestra la afinidad de thread y el
marshalling:

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Windows.Forms;

var ready = new ManualResetEventSlim();
Control? invoker = null;
var ui = new Thread(() =>
{
    invoker = new Control();
    invoker.CreateControl();
    ready.Set();
    Application.Run();                       // the message loop
});
ui.SetApartmentState(ApartmentState.STA);
ui.IsBackground = true;
ui.Start();
ready.Wait();

Console.WriteLine($"main thread: {Environment.CurrentManagedThreadId}");
invoker!.Invoke(() => Console.WriteLine($"ran on UI thread: {Environment.CurrentManagedThreadId}, {Thread.CurrentThread.GetApartmentState()}"));
invoker.Invoke(Application.ExitThread);       // end the loop from its own thread
ui.Join();
```

Deberías ver dos ids de thread distintos y `STA`. Quita la línea `SetApartmentState` e intenta mostrar un
`MessageBox` desde el thread de interfaz para ver qué rompe MTA (el comportamiento varía según el control).

## Para profundizar

- 📚 [About messages and message queues (Microsoft Learn)](https://learn.microsoft.com/windows/win32/winmsg/about-messages-and-message-queues)
- 📚 [`Application.Run(ApplicationContext)`](https://learn.microsoft.com/dotnet/api/system.windows.forms.application.run)
- 📚 [`Control.Invoke` / `BeginInvoke`](https://learn.microsoft.com/dotnet/api/system.windows.forms.control.begininvoke)
- 📚 [Processes, threads and apartments (COM)](https://learn.microsoft.com/windows/win32/com/processes--threads--and-apartments)
- 📚 [Message-only windows](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)

## Autoevaluación

1. ¿Por qué el `Refresh` del icono junto al reloj no puede ejecutarse en un `System.Threading.Timer`?
   <details><summary>Respuesta</summary>Ese temporizador se dispara en threads del thread pool, pero el <code>NotifyIcon</code> pertenece al thread del icono. Un <code>System.Windows.Forms.Timer</code> entrega <code>WM_TIMER</code> al bucle, así que <code>Tick</code> se ejecuta en el thread correcto.</details>
2. ¿Qué le pasa al icono si un manejador de clic del menú se bloquea durante 10 segundos?
   <details><summary>Respuesta</summary>El bucle no puede leer otros mensajes: el icono deja de actualizarse y el menú deja de responder. Por eso Earshot ejecuta las acciones con <code>Task.Run</code>.</details>
3. ¿Cuándo hay que llamar a `SetApartmentState(ApartmentState.STA)`?
   <details><summary>Respuesta</summary>Antes de que arranque el thread; el apartamento no se puede cambiar después.</details>
4. ¿Por qué `StaMessageLoop.Dispose` usa `Invoke(context.ExitThread)` en lugar de llamar a `ExitThread` directamente?
   <details><summary>Respuesta</summary>Terminar un bucle de mensajes tiene que ocurrir en el thread que lo ejecuta; <code>Invoke</code> publica la llamada en ese thread.</details>
5. ¿Para qué sirve el `Control` oculto que crea `CreateInvoker`?
   <details><summary>Respuesta</summary>Tiene un handle de ventana en el thread del bucle, así que otros threads pueden publicar delegados en ese thread con <code>Invoke</code>/<code>BeginInvoke</code>.</details>

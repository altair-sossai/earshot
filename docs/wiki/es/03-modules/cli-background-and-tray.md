# CLI: modo en segundo plano, icono junto al reloj e infraestructura de consola

[← CLI: Program y comandos](cli-program-and-commands.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [CLI: capturas de pantalla →](cli-screenshots.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpetas: [`src/Earshot.Cli/Background`](../../../../src/Earshot.Cli/Background) y
[`src/Earshot.Cli/Infrastructure`](../../../../src/Earshot.Cli/Infrastructure)

```
src/Earshot.Cli/
├── Background/
│   ├── BackgroundMode.cs     ← inicia "earshot run --background" oculto (CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1)
│   └── TrayIcon.cs           ← icono del área de notificación: insignias, tooltip, globos, menú del clic derecho
│                               (+ TrayActions, TrayMenuState, TrayBadge, TrayMemory, TrayNotice)
└── Infrastructure/
    ├── AfterUpdate.cs        ← quita "--after-update <pid>" de los argumentos
    ├── ConsoleWindow.cs      ← consola Win32: QuickEdit desactivado, manejador de cierre/cierre de sesión/apagado, traer al frente
    ├── CtrlCCancellation.cs  ← Ctrl+C como un CancellationTokenSource, uno por ámbito abierto
    ├── Dashboard.cs          ← dibuja un StatusSnapshot como paneles de Spectre (estado, cola, eventos)
    ├── DashboardWindow.cs    ← "una sola ventana de Earshot": reclamar, ceder el paso a la app, reabrir tras una actualización
    ├── GlobalHotkey.cs       ← un atajo global que ejecuta una acción (el atajo de tareas); ver global-hotkeys.md
    ├── RestartRequest.cs     ← "instala esta actualización y reinicia después del cierre"
    ├── StaMessageLoop.cs     ← un thread con un bucle de mensajes de Windows Forms (icono junto al reloj, atajos de capturas y de tareas)
    └── Ui.cs                 ← mensajes ✓ ✗ • !, configuración válida, descargas de modelos, barras de progreso, medidores
```

Piezas fuera de estas carpetas que participan:

| Pieza | Papel aquí |
|---|---|
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Crea el icono junto al reloj, el bucle del panel, el manejador de cierre; ver [cli-program-and-commands.md](cli-program-and-commands.md#runcommand). |
| [`Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Llama a `ConsoleWindow.DisableQuickEdit`, `AfterUpdate.Strip`, lee `RestartRequest.Pending`. |
| [`Core/Platform/FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) | Los objetos del kernel detrás de `DashboardWindow`, compartidos con la app WPF. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | El lock y las señales del grabador (`IsRunningElsewhere`, `ListenForStop`...). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `StatusSnapshot` y `status.json`, que leen el icono junto al reloj y el panel. |
| [`Core/Platform/Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs), [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Abrir un archivo/carpeta; encontrar `earshot-app.exe` junto a `earshot.exe`. |
| [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | La parte de la app en la regla de una sola ventana (`FrontWindow.RequestClose`, `TryClaim`), y la página que pide un globo de tarea (`AppPageRequest.Take`). Ver [app-shell-and-services.md](app-shell-and-services.md). |
| [`Core/Platform/AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs) | `open-page.txt` en la carpeta de datos local: la página que un clic en un globo le pide a la app que muestre. |
| `Output.Notifications` | Globos activados o desactivados (se lee en vivo). |
| `TaskDetection.Notify` | Qué globos de tareas pide `RunCommand` (`each`, `quiet`, `off`). |
| Pruebas | [`TrayIconTests`](../../../../tests/Earshot.Tests/Cli/TrayIconTests.cs), [`StaMessageLoopTests`](../../../../tests/Earshot.Tests/Cli/StaMessageLoopTests.cs), [`CtrlCCancellationTests`](../../../../tests/Earshot.Tests/Cli/CtrlCCancellationTests.cs), [`DashboardWindowTests`](../../../../tests/Earshot.Tests/Cli/DashboardWindowTests.cs). |

## Para qué sirve

Earshot graba todo el día, así que debe vivir **sin ventana**: un iconito junto al reloj, un tooltip que dice qué
está haciendo, un punto rojo mientras graba, un globo cuando una transcripción está lista, un menú para pausar o
saltar. Eso es el proceso en segundo plano y su icono junto al reloj (área de notificación).

Pero Earshot también es un programa de consola. Ejecutar `earshot` en un terminal debe mostrar un panel en vivo de
ese grabador invisible; cerrar el panel no debe detener la grabación; abrir Earshot dos veces no debe apilar dos
ventanas; la app WPF y el panel no deben estar abiertos a la vez. Y la propia consola tiene trampas en Windows: hacer
clic en ella puede congelar el programa (QuickEdit), cerrarla mata el programa en pocos segundos, Ctrl+C lo mata al
instante. Este módulo reúne las piezas pequeñas que se ocupan de todo eso.

> 📖 **Desde cero:** [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md),
> [Consola y terminal](../08-concepts/console-and-terminal.md), [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md),
> [Proceso y thread](../08-concepts/process-and-thread.md), [P/Invoke](../08-concepts/p-invoke.md) y
> [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md).

## Cómo encajan los procesos

```mermaid
sequenceDiagram
    participant U as Usuario (menú Inicio / terminal)
    participant D as earshot (panel)
    participant R as earshot run --background (oculto)
    participant T as Thread del icono (STA)
    participant F as status.json
    participant A as earshot-app.exe
    U->>D: earshot
    D->>R: BackgroundMode.Start() (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1)
    R->>R: EngineControl.TryAcquire() (Local\Earshot.Run)
    R->>T: TrayIcon.Start() → StaMessageLoop
    loop cada segundo
        R->>F: StatusFile.Write(snapshot)
        T->>F: StatusFile.Read() → icono, tooltip, globos
    end
    D->>D: DashboardWindow.TryClaim() (Local\Earshot.Dashboard)
    loop cada 500 ms
        D->>F: StatusFile.Read() → Dashboard.Render
    end
    U->>A: abre la app
    A->>D: FrontWindow.RequestClose() (evento ...Dashboard.Close)
    D-->>D: CloseRequested → salir, Release()
    A->>A: FrontWindow.TryClaim()
    U->>T: clic derecho → Exit Earshot
    T->>R: TrayActions.Exit → cts.Cancel()
    R->>F: StatusFile.Delete()
```

## BackgroundMode

[`BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), una clase estática.

```csharp
internal static class BackgroundMode
{
    public const string Variable = "EARSHOT_BACKGROUND";

    public static bool IsBackgroundProcess => Environment.GetEnvironmentVariable(Variable) == "1";

    public static bool Start()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        var info = CreateStartInfo(exe, ["run", "--background"]);
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("Could not start Earshot in the background.", ex);
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment[Variable] = "1";
        return info;
    }
}
```

Línea por línea:

- `Environment.ProcessPath`: la ruta completa del `earshot.exe` en ejecución. La copia en segundo plano es el
  **mismo ejecutable**, iniciado otra vez.
- `UseShellExecute = false`: inicia el proceso directamente con `CreateProcess` (no a través del shell de Windows), lo
  que es necesario para definir variables de entorno y `CreateNoWindow`.
- `CreateNoWindow = true`: el flag `CREATE_NO_WINDOW`. Un programa de consola normalmente recibe una ventana de
  consola; con este flag recibe una consola **sin ventana**. No parpadea nada en la pantalla.
- `WorkingDirectory`: la carpeta de instalación, no donde estuviera el terminal del usuario. Un grabador que funciona
  durante semanas no debería mantener una carpeta cualquiera "en uso" (Windows se niega a borrar una carpeta que es
  el directorio actual de algún proceso).
- `ArgumentList.Add`: .NET pone comillas correctamente a cada argumento (sin entrecomillar a mano rutas con espacios).
- `info.Environment[Variable] = "1"`: el hijo hereda el entorno del padre **más** esta variable. Así sabe el hijo cuál
  es su papel: `run --background` con la variable definida significa "sé el grabador"; sin ella, "inicia una copia
  oculta". Ver [variables de entorno](../08-concepts/environment-variables.md).
- `using var process`: no esperamos al hijo; liberar el objeto `Process` solo cierra nuestro handle hacia él, el hijo
  sigue funcionando.

Quién llama: `RunCommand` (los caminos por defecto y `--background`) e, indirectamente, la app WPF, que inicia ella
misma `earshot.exe run --background`. `Program.cs` lee `IsBackgroundProcess` para reiniciar oculto un grabador en
segundo plano después de una actualización.

## TrayIcon

[`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs). Lo crea `RunCommand.RunEngineAsync` solo en
`EngineHostMode.Tray`:

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
```

Los cinco delegados rellenan, en orden, `TrayActions(Exit, RetryFailed, DiscardCurrent, Pause, Resume)`.

El icono junto al reloj nunca habla con el motor para *leer* su estado: lee `status.json`, exactamente igual que el
panel y la app. Solo *llama* al motor para las acciones, a través del record `TrayActions`. Todo lo que necesita le
llega como delegados, lo que lo mantiene libre del tipo del motor.

### Campos y constantes

| Miembro | Significado |
|---|---|
| `_status`, `_notifications`, `_actions` | Los tres delegados de arriba. |
| `_loop` | `StaMessageLoop("Earshot tray", Run)`: el thread dueño de todos los objetos de Windows Forms del icono. |
| `_icon` | El `NotifyIcon` (el icono real junto al reloj). |
| `_idleIcon`, `_recordingIcon`, `_pausedIcon` | Iconos dibujados de antemano. |
| `_transcribingIcons` | `Icon?[ProgressSteps + 1]` = 9 posiciones, dibujadas bajo demanda, una por cada octavo de progreso. |
| `_last` | `TrayMemory`: lo que decía el último estado, para detectar qué es *nuevo*. |
| `_balloonFile` | El archivo que abre un clic en el globo actual (la transcripción que está lista). |
| `_balloonPage` | La página de la app que abre un clic en el globo actual (`"tasks"` para un globo de tarea); tiene prioridad sobre `_balloonFile`. |
| `BalloonMs = 5000` | Cuánto tiempo pide un globo quedarse; al final decide Windows. |
| `TooltipMax = 120` | Windows rechaza un texto de icono de notificación de 128 caracteres o más (`NotifyIcon.Text` lanza una excepción). |
| `IconSize = 32` | Las insignias se dibujan sobre una copia de 32×32 del icono. |
| `BadgeHalo (15,15,17,17)`, `BadgeBounds (17,17,13,13)`, `ProgressBounds (19,19,9,9)`, `StartedDot (22,22,3,3)`, `PauseBars` | La geometría de las insignias, en píxeles, esquina inferior derecha. El commit `6d7a9ea` les dio nombres. |
| `ProgressSteps = 8` | El progreso se muestra en octavos. |

### Run: el cuerpo del thread del icono

```csharp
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
```

- Esto se ejecuta en el thread STA que crea `StaMessageLoop`. **Todos** los objetos de Windows Forms (icono, menú,
  temporizador) se crean aquí, porque una ventana pertenece al thread que la creó y solo ese thread puede tocarla.
- `Application.EnableVisualStyles()`: el menú usa el tema actual de Windows en lugar del aspecto de Windows 95.
- `_loop.CreateInvoker()`: un `Control` oculto cuyo handle permite que *otros* threads publiquen trabajo en este
  (`ShowWarning` y `ShowForPage` lo usan).
- `System.Windows.Forms.Timer` (no `System.Threading.Timer`): su `Tick` es un mensaje `WM_TIMER`, así que `Refresh`
  se ejecuta **en este thread**, donde se permite tocar `_icon`.
- `_loop.Run()` se bloquea, procesando mensajes, hasta el `Dispose`. Cuando retorna, el icono se oculta y se libera:
  sin `Visible = false` puede quedar un icono "fantasma" junto al reloj hasta que el ratón pase por encima.
- `catch`: si algo falla (no hay shell, se agotaron los handles de GDI...), el error se registra en el log y
  `Release()` desbloquea `Start()`. La grabación no se ve afectada.

### BuildMenu

```csharp
var menu = new ContextMenuStrip();
var show = new ToolStripMenuItem(Executables.FindApp() is null ? "Show status" : "Open Earshot", null, (_, _) => ShowStatus())
    { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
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
```

- El primer elemento va en negrita: por convención de Windows, el elemento en negrita es lo que hace un doble clic.
- Dice "Open Earshot" cuando `earshot-app.exe` está instalado junto a `earshot.exe`, y "Show status" en caso
  contrario.
- **Las acciones se ejecutan en el pool de threads** (`Task.Run`): pausar detiene una grabación y puede tardar un
  momento; hacerlo en el thread del icono congelaría el icono y el menú.
- `menu.Opening` recalcula el menú **cada vez que se abre**, a partir de un estado recién leído. La decisión en sí es
  la función pura `MenuState`, que las pruebas llaman directamente.

### MenuState y TrayMenuState

```csharp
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
```

`TrayMenuState` es un record de siete valores: qué elementos están habilitados o visibles, y dos textos. "Don't
record this meeting" solo aparece mientras se graba; "Pause" y "Resume" son excluyentes; "Retry" muestra el número.

### Refresh

```csharp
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
```

Una vez por segundo: leer el estado, decidir el aspecto (`Describe`), poner el icono y el tooltip, mostrar los globos
que el cambio requiera (`Notices`) y recordar este estado. `??=` dibuja un icono de transcripción solo la primera vez
que hace falta ese paso y luego lo reutiliza: como mucho se dibujan 9. Como el estado se lee del archivo, un archivo
que falta (`null`) deja el icono como estaba.

### Describe: icono y tooltip

```csharp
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
        var text = $"Earshot - recording {status.CurrentApp} ({Durations.Short(status.RecordingElapsed)})";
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
```

Prioridad: **en pausa** (cuando no está grabando) > **grabando** > **transcribiendo** (también cuando hay reuniones
que solo esperan) > **inactivo**. La insignia muestra lo más importante; el tooltip menciona todo (`recording
ms-teams (01:05); transcribing 50%`). El paso es `floor(progress × 8)` limitado a 0..8: 40 % es el paso 3 (tres
octavos), 120 % es el paso 8. `PhaseNote` añade ` (identifying speakers)` durante la diarización, leído de la primera
entrada activa de la cola (los grabadores antiguos sin cola no reciben nada).

### Insignias: WithBadge, WithRecordingDot, WithPausedBadge, WithTranscribingBadge

```csharp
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
```

1. Un bitmap transparente de 32×32; `new Icon(icon, 32, 32)` elige la imagen de 32 píxeles del `.ico` (un archivo de
   icono contiene varios tamaños).
2. Antialiasing para que los círculos tengan bordes suaves.
3. Dibujar el icono de la app, luego un **halo blanco** (para que la insignia destaque sobre cualquier color de
   icono) y luego la insignia en sí.
4. `bitmap.GetHicon()` lo convierte en un handle de icono de Win32; `Icon.FromHandle` lo envuelve.

| Insignia | Dibujo |
|---|---|
| Grabando | Círculo rojo `RGB(230,32,32)` en `BadgeBounds`. |
| En pausa | Círculo gris `RGB(120,120,120)` y dos barras blancas. |
| Transcribiendo | Círculo naranja `RGB(240,120,0)` con un sector blanco de `360 × step / 8` grados empezando arriba (`-90°`); círculo completo en el paso 8; un punto blanco de 3 píxeles en el paso 0 "so the badge never looks empty" (para que la insignia nunca parezca vacía). |

`LoadAppIcon` extrae el icono incrustado en `earshot.exe` (`Icon.ExtractAssociatedIcon`, el `favicon.ico` definido
por `<ApplicationIcon>` en el csproj) y, si falla, usa el icono genérico de aplicación de Windows.

### Notices, TrayMemory y TrayNotice: globos

```csharp
internal static IReadOnlyList<TrayNotice> Notices(TrayMemory previous, StatusSnapshot current)
{
    var notices = new List<TrayNotice>();
    if (current.State == EngineState.Recording && previous.State is not null and not EngineState.Recording)
    {
        notices.Add(new("Recording started", $"{current.CurrentApp} is using the microphone. Earshot is recording this meeting.", null, ToolTipIcon.Info));
    }

    if (current.LastTranscript is { } transcript && transcript != previous.Transcript && previous.State is not null)
    {
        notices.Add(new("Transcript ready", Path.GetFileName(transcript) + " (click to open)", transcript, ToolTipIcon.Info));
    }

    var failed = current.Failed?.Count ?? 0;
    if (failed > (previous.Failed ?? failed) && current.Failed is { Count: > 0 } list)
    {
        var meeting = list[^1];
        notices.Add(new("Transcription failed", $"The meeting of {meeting.StartedAt:dd/MM HH:mm} ({meeting.App}) could not be transcribed. Its audio is kept: right-click this icon and choose Retry.", null, ToolTipIcon.Error));
    }
    else if (current.LastError is { } error && error != previous.Error && previous.State is not null)
    {
        notices.Add(new("Earshot problem", error, null, ToolTipIcon.Warning));
    }

    return notices;
}
```

- `TrayMemory(State, Transcript, Error, Failed)` es un `readonly record struct` con las cuatro cosas que importan.
  `default(TrayMemory)` tiene `State == null`: representa "el icono todavía no ha mirado".
- **Detección de flancos, no de niveles.** Se muestra un globo cuando algo *cambia*: empieza una grabación (estado
  anterior conocido y que no era de grabación), una última transcripción distinta, más fallos que antes. En la
  primerísima mirada (`previous.State is null`) no se anuncia nada, así que arrancar Earshot no repite noticias viejas.
- Un número de fallos que baja (un reintento funcionó) no dice nada; un fallo sustituye a un globo genérico de
  "problema" (`else if`), porque una transcripción fallida normalmente también define `LastError`.
- Los globos se devuelven en orden; Windows los muestra uno tras otro, y uno posterior sustituye a uno anterior.
- `TrayNotice(Title, Text, File, Kind)` es el globo; `Kind` es `ToolTipIcon.Info/Warning/Error`.

El commit `f1de999` ("CLI: the tray decides its balloons in a pure function") sacó esto de `Refresh` para poder
probarlo sin icono.

### Notify, ShowWarning, ShowForPage y OpenBalloonTarget

| Método | Comportamiento |
|---|---|
| `Notify(title, text, file, kind)` | Recuerda `file` en `_balloonFile`, borra `_balloonPage` y llama a `ShowBalloonTip(5000, ...)`. Solo en el thread del icono. |
| `ShowWarning(title, text)` | **Desde cualquier thread** (lo usan los atajos de capturas y de tareas). Se ignora cuando las notificaciones están desactivadas o el invoker no está listo; si no, `invoker.BeginInvoke(() => Notify(...))` lo publica en el thread del icono. Las excepciones de un bucle que se está cerrando se descartan. |
| `ShowForPage(title, text, page)` | **Desde cualquier thread**, con las mismas protecciones que `ShowWarning`. Publica un globo `Info` y después fija `_balloonPage = page` (tras `Notify`, que lo había borrado). Lo usan los globos de tareas. |
| `OpenBalloonTarget()` | Al hacer clic en el globo: con un `_balloonPage`, `OpenApp(page)`; si no, abre `_balloonFile` si todavía existe (`Shell.Open`, es decir, la app predeterminada para `.md`). |
| `OpenApp(page)` | `internal static`. `AppPageRequest.Write(page)` escribe la página en `open-page.txt`, y luego `ShowStatus()` abre la app o la trae al frente. La app toma la petición (`AppPageRequest.Take`) cuando arranca o pasa al frente, y muestra esa página; una petición de más de un minuto se ignora. Sin la app, se abre el panel y la petición caduca. |

Los globos de tareas vienen de `RunCommand` (ver [cli-program-and-commands.md](cli-program-and-commands.md#runengineasync-el-grabador-en-sí)),
no de `Notices`: son eventos del detector de tareas, no cambios en `status.json`.

| Globo | Cuándo | Con `TaskDetection.Notify` |
|---|---|---|
| "Task detected (12:34)", texto = el título de la tarea | `TaskDetector.Found`: se encontró una tarea durante la reunión | solo `each` |
| "Tasks from the meeting", "N task(s) detected in ..., waiting for you." | `TaskDetector.Finished`: la lista se movió junto a la transcripción, y N > 0 tareas siguen *New* | `each` y `quiet` |
| "Task marked", "Earshot will read what was said just before 12:34." | El atajo de tareas, con una reunión seguida | cualquier valor |
| "Task not marked" (advertencia) | El atajo de tareas, sin ninguna reunión seguida | cualquier valor (`ShowWarning`) |

Todos necesitan además `Output.Notifications` y un icono junto al reloj (`run --background`). Un clic en cualquiera,
salvo el último, abre la app en su página Tareas.

### ShowStatus, ConfirmDiscard, OpenLastTranscript, OpenTranscripts, Truncate, Dispose

| Método | Comportamiento |
|---|---|
| `ShowStatus()` | La app si está instalada; si no, `Shell.Open(earshot.exe)`, que abre una consola que ejecuta `earshot` = el panel. En ambos casos, la regla de una sola ventana trae al frente una ventana ya abierta en lugar de abrir una segunda. |
| `ConfirmDiscard()` | Un `MessageBox` (Sí/No, **No es el botón por defecto**: `MessageBoxDefaultButton.Button2`) que nombra la app y la duración; con Sí, `DiscardCurrent` en el pool de threads. Una acción destructiva nunca está a un solo clic. |
| `OpenLastTranscript()` | La última transcripción del estado si el archivo existe; si no, `RecentTranscripts.Latest(dir)`; si no, un globo de advertencia "No transcript yet". |
| `OpenTranscripts()` | `Shell.OpenFolder(status.TranscriptsDir)` (la crea si hace falta). |
| `Truncate(text)` | Conserva 120 caracteres; si no, 117 + `...`. |
| `Dispose()` | `_loop.Dispose()`: termina el bucle de mensajes; `Run` entonces oculta y libera el icono. |

### TrayActions y TrayBadge

```csharp
internal sealed record TrayActions(Action Exit, Action RetryFailed, Action DiscardCurrent, Action<TimeSpan> Pause, Action Resume);

internal enum TrayBadge { None, Recording, Transcribing, Paused }
```

## StaMessageLoop

[`StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs). El icono junto al reloj, el
atajo de capturas y el atajo de tareas (`GlobalHotkey`) necesitan todos lo que necesita cualquier interfaz gráfica de
Windows: un thread en el **single-threaded apartment** (STA) que ejecute un **bucle de mensajes**. El thread principal
de Earshot está ocupado con código async y no es STA, así que cada uno recibe su propio thread. El commit `6bd4874`
extrajo esta clase de las dos copias del mismo código que tenían los dos primeros.

```csharp
internal sealed class StaMessageLoop : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;

    public StaMessageLoop(string name, ThreadStart body)
    {
        _thread = new Thread(body) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public Control? Invoker { get; private set; }

    public void Start()
    {
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(10));
    }

    public Control CreateInvoker()
    {
        Invoker = new Control();
        Invoker.CreateControl();
        return Invoker;
    }

    public void Run()
    {
        _context = new ApplicationContext();
        _ready.Set();
        Application.Run(_context);
    }

    public void Release() => _ready.Set();

    public void Dispose()
    {
        try
        {
            if (Invoker is { IsHandleCreated: true } invoker && _context is { } context)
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
```

| Línea | Por qué |
|---|---|
| `IsBackground = true` | Un thread de segundo plano no mantiene vivo el proceso. Si el grabador retorna, el proceso puede terminar aunque el bucle esté atascado. |
| `SetApartmentState(ApartmentState.STA)` | Debe llamarse **antes** de `Start`. Windows Forms (y el icono de notificación del shell, el portapapeles, arrastrar y soltar, COM) requieren STA. |
| `_ready.Wait(10 s)` en `Start` | `Start` solo retorna cuando el cuerpo está en su bucle (o se rindió), así quien llama sabe que el icono existe o que el atajo está registrado. El límite de 10 s evita que un cuerpo atascado congele el arranque. |
| `CreateInvoker` | Un `Control` con un handle de ventana real en este thread. `Control.Invoke/BeginInvoke` desde otro thread publica un mensaje en esa ventana, así que el delegado se ejecuta en el thread del bucle. Es la forma estándar en WinForms de serializar llamadas entre threads (marshal). |
| `Run` | `ApplicationContext` es un bucle de mensajes sin formulario principal; `Application.Run(context)` procesa mensajes hasta `context.ExitThread()`. `_ready.Set()` justo antes: el bucle está a punto de arrancar. |
| `Release` | Para un cuerpo que falla o decide no entrar en el bucle (atajo ya ocupado): `Start` deja de esperar de inmediato en lugar de tras 10 s. |
| `Dispose` | `invoker.Invoke(context.ExitThread)` le pide al bucle **desde su propio thread** que termine (no se permite terminar un bucle de mensajes desde otro thread). Después espera hasta 3 s al thread. Los errores si el bucle ya no existe se ignoran. |

## AfterUpdate

```csharp
public static string[] Strip(string[] args, out int? previousProcessId)
{
    previousProcessId = null;
    var result = new List<string>(args.Length);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] != UpdateService.AfterUpdateArgument)
        {
            result.Add(args[i]);
            continue;
        }

        previousProcessId = 0;
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
        {
            previousProcessId = pid;
            i++;
        }
    }

    return [.. result];
}
```

`--after-update` puede aparecer en cualquier posición (`UpdateService.Restart` lo añade al final, después de los
argumentos originales). Cuando se encuentra, el resultado es como mínimo `0` (que significa "después de una
actualización, pid desconocido") y el pid se consume si se puede interpretar. `CultureInfo.InvariantCulture`: un pid
son dígitos, sea cual sea la configuración regional del usuario. Los argumentos restantes van a Spectre.

## RestartRequest

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

Un buzón de una sola posición entre `RunCommand.UpdateLoopAsync` (lo rellena) y el final de `Program.cs` (lo lee). Un
static está bien: hay un grabador por proceso. `NewExecutable` es el archivo descargado que hay que instalar; un
`null` significaría "solo reiniciar". Recibió su propio archivo en el commit `efa30b8`.

## ConsoleWindow

[`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs): tres auxiliares de Win32 a través
de [P/Invoke](../08-concepts/p-invoke.md) (`kernel32.dll`, `user32.dll`).

### DisableQuickEdit

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`StdInputHandle` es la constante `-10` (`STD_INPUT_HANDLE`). En la consola clásica de Windows (conhost), el *modo
QuickEdit* permite seleccionar texto con el ratón. Mientras hay una selección activa, la consola **deja de leer la
salida del programa**: cualquier `Console.Write` se bloquea. Para un panel en vivo (y el comentario de la clase dice:
"our UI thread", nuestro thread de interfaz) eso significa una pantalla congelada tras un clic despistado. El método
lee el modo de entrada, quita `ENABLE_QUICK_EDIT_MODE (0x40)` y pone `ENABLE_EXTENDED_FLAGS (0x80)`, que Windows exige
para tener en cuenta el bit de QuickEdit. Cuando stdin no es una consola (redirigida), `GetConsoleMode` falla y no
pasa nada. Ver [consola y terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Cuidado.** El modo de la consola pertenece a la consola, no al proceso. Earshot no restaura el modo anterior
> al salir, así que en una ventana de consola clásica QuickEdit queda desactivado después de cualquier comando
> `earshot` (Windows Terminal tiene su propia selección y no se ve afectado).

### OnClose

```csharp
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

// ...

public static void OnClose(Action onClose)
{
    _closeHandler = controlType =>
    {
        // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
        if (controlType is 2 or 5 or 6)
        {
            onClose();
            return true;
        }

        return false;
    };
    SetConsoleCtrlHandler(_closeHandler, true);
}
```

- `SetConsoleCtrlHandler` registra una función que Windows llama **en un thread nuevo** cuando llega un evento de
  consola. Para cierre/cierre de sesión/apagado, Windows espera a que el manejador retorne, pero solo unos segundos
  (unos 5 s para un cierre), y luego mata el proceso. El manejador de `RunCommand` cancela el grabador y espera hasta
  4 s a que termine de cerrar los archivos WAV.
- `return true` = "manejado". `false` para Ctrl+C (0) y Ctrl+Break (1) deja que el siguiente manejador (el de .NET,
  que lanza `Console.CancelKeyPress`) se ocupe de ellos.
- **¿Por qué un campo estático?** El delegado se convierte en un puntero a función nativa. Si nada en .NET mantuviera
  una referencia al delegado, el recolector de basura podría liberarlo mientras Windows todavía guarda el puntero; el
  siguiente evento de consola haría caer el proceso. Guardarlo en un campo estático lo mantiene vivo.

> ⚠️ **Cuidado.** La documentación de Microsoft de `SetConsoleCtrlHandler` dice que un proceso que carga `user32.dll`
> o `gdi32.dll` se trata como aplicación gráfica y su manejador **no** se llama al cerrar sesión ni al apagar. El
> grabador con icono junto al reloj usa Windows Forms, así que en la práctica el manejador cubre el cierre de una
> ventana de consola (`run --foreground`); un apagado durante una reunión depende de que Earshot recupere las
> grabaciones sin terminar en el siguiente arranque (`RecoverUnfinished`, reparación de la cabecera WAV; ver
> [core-pipeline.md](core-pipeline.md)).

### BringToFront

```csharp
public static void BringToFront()
{
    var console = GetConsoleWindow();
    if (console == IntPtr.Zero)
    {
        return;
    }

    var owner = GetWindow(console, 4); // GW_OWNER
    var window = owner != IntPtr.Zero ? owner : console;
    if (IsIconic(window))
    {
        ShowWindow(window, 9); // SW_RESTORE
    }

    SetForegroundWindow(window);
}
```

Se llama cuando otro `earshot` le pide a este panel que pase al frente. En la consola clásica, `GetConsoleWindow` es
la ventana visible. En **Windows Terminal** es una ventana sustituta oculta ("pseudo console window") cuyo *dueño*
(owner) es la ventana real del terminal, así que se trae al frente al dueño. `IsIconic` = minimizada; `SW_RESTORE` la
restaura. `SetForegroundWindow` solo funciona si Windows permite que este proceso pase a primer plano; el proceso que
lo pidió llamó antes a `AllowSetForegroundWindow(ASFW_ANY)` justo por eso (ver `FrontWindow.Signal`).

## CtrlCCancellation

[`CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs), creado a través de
`Ui.CancelOnCtrlC(token)`.

Por defecto, Ctrl+C **mata** un programa de consola .NET de inmediato. Los comandos largos de Earshot quieren "primer
Ctrl+C = detenerse limpiamente" (cerrar la grabación, conservar el audio). .NET lo expone mediante
`Console.CancelKeyPress`: un manejador que pone `e.Cancel = true` mantiene vivo el proceso.

```csharp
public sealed class CtrlCCancellation : CancellationTokenSource
{
    private static readonly Lock Gate = new();
    private static readonly List<CtrlCCancellation> Open = [];
    private static bool _hooked;

    private readonly CancellationTokenRegistration _link;

    public CtrlCCancellation(CancellationToken token)
    {
        lock (Gate)
        {
            if (!_hooked)
            {
                Console.CancelKeyPress += (_, e) => e.Cancel |= Press();
                _hooked = true;
            }

            Open.Add(this);
        }

        _link = token.Register(static state => ((CtrlCCancellation)state!).CancelQuietly(), this);
    }

    internal static bool Press()
    {
        CtrlCCancellation[] open;
        lock (Gate)
        {
            open = [.. Open.Where(c => !c.IsCancellationRequested)];
        }

        foreach (var scope in open)
        {
            scope.CancelQuietly();
        }

        return open.Length > 0;
    }
    private void CancelQuietly()
    {
        try
        {
            Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the lookup and the cancel: it no longer has anyone to stop.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (Gate)
            {
                Open.Remove(this);
            }

            _link.Dispose();
        }

        base.Dispose(disposing);
    }
}
```

Cómo funciona:

1. La clase **es** un `CancellationTokenSource`, así que quien llama la usa como cualquier otro (`cts.Token`,
   `using`).
2. **Un único** manejador `CancelKeyPress` para todo el proceso, enganchado la primera vez que se crea un ámbito
   (`_hooked`). Cada ámbito se añade a `Open`.
3. Una pulsación cancela **todos los ámbitos abiertos que aún no estén cancelados** y le dice a .NET que mantenga vivo
   el proceso (`e.Cancel |= true`) si canceló al menos uno. Si todos los ámbitos abiertos ya están cancelados (el
   usuario pulsó Ctrl+C por segunda vez) o no hay ninguno abierto, `Press` devuelve false, `e.Cancel` sigue en false y
   **el proceso termina**. Es el contrato habitual de la consola: primera pulsación = parada amable, segunda pulsación
   = parada forzada.
4. `token.Register(...)` enlaza un token externo: cuando se cancela, el ámbito también se cancela (como
   `CreateLinkedTokenSource`). `static state => ...` evita capturar `this` en un closure.
5. `Dispose` quita el ámbito de `Open`, de modo que un ámbito terminado ya no "se queda" con la tecla.

La razón de este diseño está en el commit `5ad55f3`. Antes, `Ui.CancelOnCtrlC` creaba un origen enlazado y añadía un
manejador `CancelKeyPress` más en cada llamada; los manejadores nunca se quitaban. En `earshot record`, el manejador de
la grabación seguía registrado durante la transcripción: cuando el usuario pulsaba Ctrl+C para detener la
transcripción, el manejador viejo (ya cancelado, pero aún el que respondía) se la tragaba. Ahora el ámbito de la
grabación se libera después de grabar, y la siguiente pulsación llega al ámbito de la transcripción.

```mermaid
sequenceDiagram
    participant U as Usuario
    participant H as Manejador CancelKeyPress
    participant R as Ámbito de grabación
    participant T as Ámbito de transcripción
    Note over R: abierto
    U->>H: Ctrl+C
    H->>R: Cancel() → la grabación se detiene
    Note over R: liberado (quitado de Open)
    Note over T: abierto
    U->>H: Ctrl+C
    H->>T: Cancel() → la transcripción se detiene, el audio se conserva
    U->>H: Ctrl+C
    H-->>U: ningún ámbito abierto → e.Cancel = false → el proceso termina
```

## Ui

[`Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs), un auxiliar estático que usan todos los comandos.

| Miembro | Comportamiento |
|---|---|
| `Interactive` | `AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`: una consola real donde se pueden responder preguntas. False en las pruebas, en los pipes y en el grabador oculto. |
| `Error(message)` | `[red]✗[/] message`; **el mensaje se escapa** (`Markup.Escape`), así que cualquier texto (rutas, mensajes de excepción) es seguro. |
| `Success`, `Info`, `Warning` | Lo mismo con `[green]✓[/]`, `[grey]•[/]`, `[yellow]![/]`. Estos cuatro símbolos son todo el vocabulario de respuesta de Earshot. |
| `RequireEarshotClosed(reason)` | True cuando no hay ningún grabador en marcha; si no, `✗ Close Earshot first (<reason>), then run this command again.` |
| `LoadValidConfig(store)` | `store.Load()` (una `InvalidOperationException` por JSON roto se convierte en `✗` + null), luego `ConfigValidator.Validate`; imprime `Invalid configuration (path):` y una línea `-` por error. Null significa "salir con 1". |
| `EnsureModelsAsync(options, askFirst, token)` | Ver abajo. |
| `TaskProgress()` | Una visualización `Progress` con descripción, barra, porcentaje y tiempo transcurrido (se borra al terminar). |
| `DownloadProgress()` | Descripción, barra, porcentaje, bytes descargados, velocidad, tiempo restante; `AutoClear(false)` para que quede en pantalla. |
| `DownloadModelAsync(model, path, token)` | Una barra de progreso de descarga alimentada por el callback `(received, total)` de `ModelDownloader.DownloadAsync`; `MaxValue` se define cuando se conoce el total (empieza en 1). |
| `Meter(level, width = 12)` | Una barra de nivel `█████░░░░░░░` a partir de un nivel RMS de 0..1, usando `sqrt(level)` para que el habla suave también mueva la barra (la sonoridad percibida no es lineal; ver [RMS y decibelios](../08-concepts/rms-and-decibels.md)). |
| `CancelOnCtrlC(token)` | `new CtrlCCancellation(token)`. |

`EnsureModelsAsync` se asegura de que lo que necesita la transcripción esté en disco:

1. **Modelo Whisper** (`ModelRequirements.IsMissing(options, RequiredModel.Whisper)`): solo se puede descargar un
   modelo del catálogo (un `Model.Path` personalizado que falta es un error). Con `askFirst` en una consola
   interactiva pregunta `Model large-v3... (size) is not downloaded yet. Download it now?`; si se rechaza, devuelve
   false.
2. **Modelo VAD** (detección de actividad de voz, cuando `Model.UseVad`): se descarga con un spinner; ante un error de
   red solo hay una advertencia, porque el código recurre a un detector basado en energía. Ver
   [detección de actividad de voz](../08-concepts/voice-activity-detection.md).
3. **Modelos de diarización** (~32 MB) cuando se usa la diarización; un fallo es una advertencia ("speakers will not
   be told apart", no se distinguirá a las personas que hablan).

## Dashboard

[`Dashboard.cs`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs) convierte un `StatusSnapshot` en
*renderables* de Spectre (objetos que saben dibujarse a sí mismos). Es puro: mismo estado y mismo `now` de entrada,
mismo dibujo de salida.

```mermaid
flowchart TD
    S["StatusSnapshot?"] --> N{"¿null o desactualizado?"}
    N -- sí --> P0["Panel: Earshot is not running + pie"]
    N -- no --> O["Panel de resumen (grid)"]
    O --> Q{"¿cola o grabación?"}
    Q -- sí --> QP["Panel de cola (tabla, una barra por reunión)"]
    Q -- no --> E["Panel de eventos (últimas 8 líneas del log)"]
    QP --> E
    E --> FT["markup del pie"]
```

### Render

```csharp
public static IRenderable Render(StatusSnapshot? status, string footer, DateTimeOffset now)
{
    if (status is null || status.IsStale(now))
    {
        return new Rows(
            new Panel(new Markup("[yellow]Earshot is not running.[/]\n[grey]Start it with 'earshot' or 'earshot run --background'.[/]"))
                .Header("[bold]Earshot[/]")
                .Border(BoxBorder.Rounded)
                .Expand(),
            new Markup(footer));
    }

    var queue = QueueOf(status);
    var parts = new List<IRenderable> { Overview(status, queue.Count) };
    if (queue.Count > 0 || status.State == EngineState.Recording)
    {
        parts.Add(QueuePanel(status, queue, now));
    }

    parts.Add(EventsPanel(status));
    parts.Add(new Markup(footer));
    return new Rows(parts);
}
```

`Rows` apila renderables en vertical; `Panel` dibuja una caja con cabecera; `.Expand()` la hace tan ancha como la
consola.

### Overview

Un `Grid` de dos columnas (etiqueta en gris, valor): **State** (`● Recording ms-teams 12:34` en rojo, `● Listening`
en verde con "(waiting for an app to use the microphone)" en el modo de actividad del micrófono, `❚❚ Paused until
15:30`, `■ Stopped`, `… Starting`), **Levels** mientras se graba (`Me █████░░ Others ███░░░`), **Transcription**
"idle, nothing waiting" cuando la cola está vacía, **Model** e idioma, la carpeta **Transcripts** como un `[link]` (un
hipervínculo clicable en los terminales que lo soportan), **Last** transcripción (relativa a la carpeta de
transcripciones cuando está dentro de ella), **Error**, reuniones **Failed** con la sugerencia `earshot retry`. La
cabecera muestra la versión y el modo de activación.

Todo valor que viene de fuera (nombre de la app, rutas, mensajes de error, nombre del modelo) pasa por
`Markup.Escape`.

### QueuePanel

Una `Table` sin bordes con siete columnas: icono, reunión (hora + app), duración del audio, estado, barra de progreso,
porcentaje, tiempo restante. Las entradas en espera van en gris con la barra vacía; la activa usa el color de la fase
(`deepskyblue1` transcribiendo, `mediumpurple1` diarizando, `green` guardando) y muestra `step/steps` cuando hay
varias fases. Mientras se graba, una última fila roja dice "queued when the call ends". La cabecera cuenta las
reuniones y cuántas esperan.

### EventsPanel y EventColor

Las últimas líneas del log con su hora; errores en rojo, advertencias en amarillo, "transcript written" en verde,
"session starting" en rojo, las demás en blanco. `EngineEvents.IsTranscriptWritten/IsSessionStarting` reconocen esos
mensajes; el commit `fcd216b` puso en un único lugar de Core la escritura y el reconocimiento de esos mensajes del log.

### Funciones auxiliares

| Auxiliar | Comportamiento |
|---|---|
| `QueueOf(status)` | La cola publicada; para un **grabador antiguo** (sin `Queue` en su JSON) reconstruye una a partir de `TranscribingSession` y `QueueLength`. Un panel de una versión nueva puede mostrar un grabador antiguo durante una actualización. |
| `Bar(value, color, width = 24)` | `━` repetido: la parte llena en el color, el resto en `grey23`. |
| `Percent(value)` | `P0` en cultura invariante sin espacios (`40%`, no `40 %`). |
| `Left(left)` | `<1 min left`, `~12 min left` (hasta 90 min), `~1.5 h left`. |
| `When(time, now)` | `HH:mm` hoy, `dd/MM HH:mm` otro día. |
| `Relative(path, root)` | Ruta relativa a la carpeta de transcripciones, salvo que esté fuera de ella. |

## DashboardWindow

[`DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) es la cara en la CLI de
[`FrontWindow`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) (Core). La regla (README, "The app and the
command line"): **una sola ventana de Earshot a la vez**, la app o el panel del terminal.

| Miembro | Comportamiento |
|---|---|
| `Name` | Nombre base del objeto del kernel, reenviado a `FrontWindow.Name` (`Local\Earshot.Dashboard`, con sufijo para `EARSHOT_HOME`). Las pruebas definen uno único. |
| `CloseRequested` | Evento lanzado (en el thread que retiene el mutex) cuando la app le pide al panel que se cierre. |
| `TryClaim(wait)` | `FrontWindow.TryClaim(ConsoleWindow.BringToFront, () => CloseRequested?.Invoke(), wait)`. |
| `IsOutdated(recorderVersion)` | True cuando la versión del grabador es más nueva que este proceso **y** el `earshot.exe` en disco (su `ProductVersion`) es al menos esa versión, es decir, la actualización se instaló en el mismo lugar. |
| `ReopenWithNewVersion()` | Suelta el papel y vuelve a iniciar `earshot.exe` con `UseShellExecute = true` (una nueva ventana de consola). |
| `Release()` | `FrontWindow.Release()`. |

### Por dentro de FrontWindow

```csharp
public static bool TryClaim(Action bringToFront, Action? onCloseRequested = null, TimeSpan wait = default)
{
    // A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
    // threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
    var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var stop = new ManualResetEventSlim();
    var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
    holder.Start();
    if (claimed.Task.GetAwaiter().GetResult())
    {
        _holder = holder;
        _stop = stop;
        return true;
    }

    stop.Dispose();
    AskToShow();
    return false;
}

private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop, Action bringToFront, Action? onCloseRequested)
{
    using var mutex = new Mutex(initiallyOwned: false, Name);
    try
    {
        if (!mutex.WaitOne(wait))
        {
            claimed.SetResult(false);
            return;
        }
    }
    catch (AbandonedMutexException)
    {
        // The previous window was closed abruptly (or handed over and exited): the role is ours.
    }

    using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
    using var close = onCloseRequested is null ? null : new EventWaitHandle(false, EventResetMode.AutoReset, CloseEventName);
    claimed.SetResult(true);
    WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
    int signaled;
    while ((signaled = WaitHandle.WaitAny(handles)) != 0)
    {
        if (signaled == 1)
        {
            bringToFront();
        }
        else
        {
            onCloseRequested!();
        }
    }

    mutex.ReleaseMutex();
}
```

Los puntos clave (ver [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md)):

- **¿Por qué un thread dedicado?** Un mutex pertenece a un *thread*, y solo ese thread puede liberarlo. El código del
  panel es `async` y puede continuar en cualquier thread después de un `await`. Así que un thread de segundo plano
  toma el mutex, sigue vivo esperando eventos y libera el mutex él mismo. También explica la prueba: un segundo
  `TryClaim` en el mismo proceso falla, porque su nuevo thread retenedor no es el dueño.
- **`AbandonedMutexException`**: se lanza cuando el thread dueño anterior terminó sin liberarlo (proceso matado, o un
  panel que cedió el papel y salió). La espera igualmente tuvo éxito: el papel es nuestro.
- **Tres eventos.** `stop` (local, desde `Release`), `...Dashboard.Show` (otro Earshot quiere que esta ventana pase al
  frente) y `...Dashboard.Close` (la app quiere que el panel le ceda el paso). La app reclama con
  `onCloseRequested: null`, así que nunca escucha `Close`: la app no le cede el paso a un panel.
- **Perder la reclamación** activa el evento `Show` de la otra ventana (`AskToShow`). `Signal` primero llama a
  `AllowSetForegroundWindow(ASFW_ANY)`: Windows solo deja que un proceso pase a primer plano si el proceso en primer
  plano se lo permite, y el proceso que acaba de arrancar (por el clic del usuario) tiene ese derecho para dar.
- `wait`: 0 normalmente; 10 s para un relevo después de una actualización; la app espera 5 s tras pedirle a un panel
  que se cierre.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| El shell (Explorer) no está en marcha cuando arranca el grabador | Crear el `NotifyIcon` puede fallar; se registra en el log ("Tray icon unavailable.") y la grabación continúa sin icono. |
| `Output.Notifications` es false | `Refresh`, `ShowWarning` y `ShowForPage` se saltan los globos; el icono y el tooltip se siguen actualizando. |
| Se hace clic en un globo de tarea pero la app no está instalada | `OpenApp` escribe `open-page.txt` y `ShowStatus` abre el panel en la consola; la petición se ignora pasado un minuto. |
| `status.json` no se puede leer durante un segundo | `_status()` devuelve null; el icono mantiene su último aspecto. |
| El tooltip tendría 130 caracteres | Se corta a 117 + `...` (Windows lanzaría una excepción a partir de 128). |
| Se abren dos paneles a la vez | El `TryClaim` del segundo falla, este activa `Show` y sale; el primero pasa al frente. |
| Se mata el proceso del panel | Su thread retenedor muere sin liberar: el siguiente que reclama recibe `AbandonedMutexException` y toma el papel. |
| El usuario abre la app con un panel abierto | La app activa `Close`; el `GiveWay` del panel cancela su bucle y libera el mutex; la reclamación de la app (esperando hasta 5 s) tiene éxito. |
| Earshot se actualiza solo con un panel abierto | El nuevo grabador informa una versión más nueva; `IsOutdated` ve el archivo nuevo en disco; el panel define `EARSHOT_DASHBOARD_HANDOVER=1`, inicia un nuevo `earshot` y sale; el nuevo espera hasta 10 s por el papel. |
| Ctrl+C en el panel | Cancela su ámbito: el panel termina, el grabador sigue grabando (es otro proceso). |
| Se cierra la ventana de consola del panel | Solo muere el panel; ahí no hay ningún manejador de cierre registrado. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Efecto |
|---|---|---|
| `Output.Notifications` | `true` | Globos junto al reloj (en vivo: se lee a través de un delegado cada segundo). |
| `TaskDetection.Notify` | `each` | Globos de tareas: `each` (uno por tarea y el recuento al final), `quiet` (solo el recuento al final), `off`. `RunCommand` lo lee en cada evento. |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Lo que muestran "Open transcripts folder" y el panel (llega a través del estado). |
| `EARSHOT_HOME` | sin definir | Añade un sufijo a `Local\Earshot.Dashboard`, `.Run`, `.Stop`..., para que una copia de prueba o portátil tenga su propio papel de ventana y su propio lock. |
| `EARSHOT_BACKGROUND` | la define Earshot | Marca el proceso del grabador oculto. |
| `EARSHOT_DASHBOARD_HANDOVER` | la define Earshot | Un panel que se reabre tras una actualización espera por el papel. |

## Pruebas

| Prueba | Qué demuestra |
|---|---|
| `TrayIconTests.Shows_a_progress_badge_while_transcribing` | 40 % → paso 3, 0 % → paso 0, 120 % → paso 8; tooltip `transcribing 40%`. |
| `TrayIconTests.Queued_meetings_keep_the_badge_and_are_counted` | Las reuniones en espera muestran la insignia; `+1 waiting`. |
| `TrayIconTests.Recording_wins_over_transcribing_but_the_tooltip_mentions_both` | Prioridad de insignias y tooltip combinado. |
| `TrayIconTests.Idle_shows_the_plain_icon`, `Tooltip_mentions_failed_transcriptions`, `Paused_icon_and_tooltip` | Los demás aspectos. |
| `TrayIconTests.Menu_offers_what_applies_to_the_current_state` | `MenuState` para grabando, en pausa y sin estado. |
| `TrayIconTests.A_long_tooltip_is_cut_to_what_windows_accepts` | 120 se conservan, 130 se cortan a 117 + `...`, siempre < 128. |
| `TrayIconTests.Badges_are_drawn_in_their_colors` | Lee píxeles de los iconos dibujados: borde gris y barra blanca (en pausa), punto rojo, mitad izquierda naranja y mitad derecha blanca en el paso 4. |
| `TrayIconTests.Nothing_is_announced_about_what_was_already_so_when_the_tray_first_looks` | Ningún globo en la primera mirada, y nada dos veces. |
| `TrayIconTests.A_recording_that_starts_and_a_transcript_that_is_ready_are_announced_in_that_order` | Orden, textos, el archivo que abre un clic. |
| `TrayIconTests.A_failed_transcription_is_announced_instead_of_a_new_problem` | El fallo gana al problema; menos fallos no dicen nada; un problema conocido no se repite. |
| `StaMessageLoopTests.Runs_the_body_on_a_thread_of_its_own_until_disposed` | Thread con nombre, de segundo plano, STA; `Invoker.Invoke` se ejecuta en él; `Dispose` lo termina. |
| `StaMessageLoopTests.A_body_that_gives_up_releases_start_at_once` | `Release` desbloquea `Start` mucho antes de 10 s. |
| `StaMessageLoopTests.The_tray_icon_starts_and_goes_away` | Un `TrayIcon` real arranca y se detiene en menos de 5 s. |
| `CtrlCCancellationTests.A_scope_that_is_done_gives_the_key_to_the_next_one` | El bug de `record` de `5ad55f3`. |
| `CtrlCCancellationTests.The_first_press_cancels_and_a_second_one_ends_the_process` | `Press()` true, luego false. |
| `CtrlCCancellationTests.The_outer_token_cancels_it_too` | Token enlazado; un ámbito ya cancelado no se queda con la tecla. |
| `DashboardWindowTests.Only_one_dashboard_window_at_a_time` | Reclamar, segunda reclamación rechazada, liberar, reclamar otra vez. |
| `DashboardWindowTests.An_older_recorder_never_makes_the_window_reopen` | `IsOutdated` false para una versión más antigua o que no se puede interpretar. |
| `RunCommandTests.*` | `ShowLiveAsync`, ver [cli-program-and-commands.md](cli-program-and-commands.md#pruebas). |

## Autoevaluación

1. ¿Por qué el icono junto al reloj necesita un thread propio, y por qué ese thread debe ser STA?
   <details><summary>Respuesta</summary>Las ventanas de Windows Forms (la ventana oculta detrás del <code>NotifyIcon</code>, el menú, el temporizador) pertenecen al thread que las creó y solo reciben eventos mientras ese thread ejecuta un bucle de mensajes. Windows Forms y los objetos del shell que usa requieren un single-threaded apartment. El thread principal está ocupado con código async y no es STA, así que <code>StaMessageLoop</code> crea un thread STA dedicado que ejecuta <code>Application.Run</code>.</details>
2. ¿Cómo muestra un globo de forma segura `ShowWarning`, llamado desde un thread del pool?
   <details><summary>Respuesta</summary>Llama a <code>BeginInvoke</code> sobre el control invoker del bucle, lo que publica un mensaje en la ventana de ese control; el bucle de mensajes del thread del icono ejecuta entonces <code>Notify</code> en ese thread.</details>
3. ¿Para qué sirve `TrayMemory`, y qué significa `default(TrayMemory)`?
   <details><summary>Respuesta</summary>Recuerda el estado, la última transcripción, el último error y el número de fallos del estado anterior, para que <code>Notices</code> solo anuncie cambios. <code>default</code> tiene un estado null: "el icono todavía no ha mirado", así que no se anuncia nada en la primera mirada.</details>
4. ¿Por qué `ConsoleWindow` guarda el delegado del manejador en un campo estático?
   <details><summary>Respuesta</summary>Windows guarda un puntero nativo a él. Sin una referencia administrada, el recolector de basura podría recoger el delegado, y el siguiente evento de consola llamaría a memoria liberada.</details>
5. ¿Qué pasa con el tercer Ctrl+C en `earshot record`?
   <details><summary>Respuesta</summary>El primero cancela el ámbito de la grabación, el segundo (después de liberar ese ámbito) cancela el ámbito de la transcripción; en el tercero no hay ningún ámbito abierto y sin cancelar, así que <code>Press</code> devuelve false, <code>e.Cancel</code> sigue en false y .NET termina el proceso.</details>
6. ¿Por qué `FrontWindow` toma su mutex en un thread dedicado?
   <details><summary>Respuesta</summary>Un mutex pertenece al thread que lo adquirió y solo ese thread puede liberarlo; el código async de interfaz puede continuar en otros threads. Un thread retenedor dedicado lo adquiere, espera los eventos de mostrar/cerrar/detener y lo libera.</details>
7. ¿Cuándo se reabre solo un panel, y por qué comprueba el archivo en disco?
   <details><summary>Respuesta</summary>Cuando el grabador informa una versión más nueva que la del panel. También comprueba que el <code>earshot.exe</code> en disco sea al menos esa versión, para reiniciar solo cuando iniciar el archivo dé de verdad la versión nueva (la actualización se instaló en el mismo lugar).</details>

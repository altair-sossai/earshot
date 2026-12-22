# Plataforma

[← Detalles de las reuniones](core-details.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Retención →](core-retention.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Platform/`](../../../../src/Earshot.Core/Platform/)

```
Platform/
├── EngineControl.cs        ← el único grabador: un mutex con nombre (el bloqueo) y 4 eventos con nombre (stop, retry, pause, skip)
├── FrontWindow.cs          ← la única ventana de Earshot (app o dashboard): un mutex retenido por un thread dedicado + eventos show/close
├── StartupRegistration.cs  ← "iniciar con Windows": un valor bajo HKCU\...\CurrentVersion\Run
├── ApiKeyVault.cs          ← las claves de API de los proveedores de IA en el Administrador de credenciales de Windows (funciones Cred* de advapi32)
├── ChildProcessJob.cs      ← un job object de Windows que mata los procesos auxiliares cuando Earshot termina
├── Hotkey.cs               ← enum HotkeyModifiers + record Hotkey: convierte "Shift+Win+X" en un código de tecla virtual
├── AppPageRequest.cs       ← pide a la app que muestre una página ("tasks"): open-page.txt, leído una vez, ignorado pasado un minuto
├── Executables.cs          ← nombres de earshot.exe / earshot-app.exe; encuentra uno junto al otro; nombres ".old"
├── PowerSource.cs          ← si el portátil funciona con batería (`IPowerSource`; `WindowsPowerSource` consulta `GetSystemPowerStatus`)
└── Shell.cs                ← abre archivos, carpetas y enlaces como lo hace el Explorador
```

Piezas fuera de la carpeta que participan en las mismas funcionalidades:

| Pieza | Dónde | Papel |
|---|---|---|
| `EarshotPaths.KernelObjectName`, `InstanceName` | [`Configuration/EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Nombres por copia para cada objeto del kernel, el almacén de claves y la entrada de inicio |
| `RunCommand`, `StopCommand`, `RecordCommand`, `RetryCommand`, `ControlCommands` | [`src/Earshot.Cli/Commands/`](../../../../src/Earshot.Cli/Commands/) | Toman el bloqueo del grabador, escuchan señales, envían señales |
| `EngineClient` | [`src/Earshot.App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | La forma en que la app inicia, detiene y envía señales al grabador |
| `DashboardWindow` | [`src/Earshot.Cli/Infrastructure/DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) | El uso de `FrontWindow` por parte del dashboard de terminal |
| `App.ClaimWindow` | [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | El uso de `FrontWindow` por parte de la app |
| `StartupCommands` | [`src/Earshot.Cli/Commands/StartupCommands.cs`](../../../../src/Earshot.Cli/Commands/StartupCommands.cs) | `earshot startup enable / disable / status` |
| `ScreenshotHotkey` | [`src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Registra el `Hotkey` analizado con `RegisterHotKey` |
| `GlobalHotkey` | [`src/Earshot.Cli/Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | Registra `TaskDetection.Hotkey` ("aquí hay una tarea") de la misma forma, solo mientras la detección de tareas está activada |
| `TaskStore` | [`src/Earshot.Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | El mutex con nombre `KernelObjectName("Tasks")`: un solo escritor de archivos de tareas a la vez (ver [más abajo](#el-mutex-tasks)) |
| `TrayIcon.ShowForPage`, `App.BringToFront` | [`src/Earshot.Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs), [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Escriben y recogen un `AppPageRequest` |
| `LlamaServer` | [`src/Earshot.Core/Details/LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) | Mete `llama-server.exe` en el `ChildProcessJob` |
| `ApiDetails`, `AiViewModel`, `DetailsKeyCommand` | Core / App / CLI | Leen, guardan y quitan las claves de API mediante `ApiKeyVault` |
| Pruebas | `tests/Earshot.Tests/Platform/`, `tests/Earshot.App.Tests/` | `StartupRegistrationTests`, `ShellTests`, `FrontWindowTests`, `ExecutablesTests`, `ApiSettingsTests`, `HotkeyTests` |

## Para qué sirve

> 📖 **Desde cero:** [P/Invoke](../08-concepts/p-invoke.md),
> [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md),
> [Comunicación entre procesos](../08-concepts/inter-process-communication.md),
> [Registro de Windows](../08-concepts/windows-registry.md),
> [Administrador de credenciales](../08-concepts/credential-manager.md) y [Job objects](../08-concepts/job-objects.md).

Earshot no es un solo proceso. En un día normal hay varios:

- el **grabador**, `earshot.exe run --background`, invisible, con un icono junto al reloj (área de
  notificación);
- la **app**, `earshot-app.exe`, una ventana sobre el grabador;
- **comandos** de vida corta: `earshot stop`, `earshot pause`, `earshot config set`...;
- quizá un **dashboard de terminal** (`earshot run` en una consola);
- quizá un **auxiliar**: `llama-server.exe`, el modelo de lenguaje local que escribe los detalles de las
  reuniones.

Tienen que ponerse de acuerdo en algunas cosas sin un servidor entre ellos: solo hay un grabador (dos grabarían
la misma reunión dos veces); un comando puede pedir al grabador que se detenga, se pause, reintente u omita;
solo hay una ventana de Earshot; un proceso auxiliar tiene que morir junto con Earshot. También necesitan
algunas cosas que solo ofrece Windows: arrancar al iniciar sesión, un lugar seguro para los secretos, un atajo
global, "abrir este archivo con su programa habitual".

Este módulo es la capa delgada que habla con Windows para todo eso. Cada clase es pequeña y tiene una sola
tarea. La mayoría trabaja mediante **objetos del kernel con nombre**: objetos de Windows (mutex, eventos) que
cualquier proceso de la misma sesión de usuario puede abrir por su nombre. Así es como dos procesos sin
relación se encuentran.

```mermaid
flowchart LR
    subgraph Session["Sesión de Windows (espacio de nombres Local\\)"]
        M["mutex Local\\Earshot.Run"]
        S["evento ...Stop"]
        R["evento ...Retry"]
        P["evento ...Pause"]
        K["evento ...Skip"]
        D["mutex Local\\Earshot.Dashboard"]
        DS["evento ...Dashboard.Show"]
        DC["evento ...Dashboard.Close"]
    end
    REC["earshot run --background<br/>(grabador)"] -->|crea, retiene| M
    REC -->|espera en| S
    REC -->|espera en| R
    REC -->|espera en| P
    REC -->|espera en| K
    CMD["earshot stop / pause / skip / retry<br/>botones de la app"] -->|"¿existe?"| M
    CMD -->|"Set()"| S
    CMD -->|"Set()"| R
    CMD -->|"Set()"| P
    CMD -->|"Set()"| K
    WIN["ventana de la app o dashboard"] -->|pertenece a un thread| D
    WIN -->|espera en| DS
    WIN -->|espera en| DC
    NEW["segunda app / dashboard"] -->|"Set()"| DS
    APPNEW["app que se abre"] -->|"Set()"| DC
```

## EngineControl

Archivo: [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs)

> "El único grabador ("earshot run --background") y las señales que le envían otros procesos: la línea de
> comandos ("earshot stop", "earshot pause"...), el menú del icono junto al reloj y la app de Earshot controlan
> todos el mismo grabador, así que dos de ellos nunca pueden grabar la misma reunión." (comentario de la clase)

Se movió de la CLI a Core en el commit `7415205` ("Move recorder control, the one-window lock and voice
teaching into Core") para que también la app pudiera usarlo.

### Los nombres

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
private static readonly string StopEventName = EarshotPaths.KernelObjectName("Stop");
private static readonly string RetryEventName = EarshotPaths.KernelObjectName("Retry");
private static readonly string PauseEventName = EarshotPaths.KernelObjectName("Pause");
private static readonly string SkipEventName = EarshotPaths.KernelObjectName("Skip");
private static Mutex? _mutex;
```

| Objeto | Nombre (copia instalada) | Tipo | Lo crea | Lo abre |
|---|---|---|---|---|
| El bloqueo | `Local\Earshot.Run` | mutex | el grabador (`TryAcquire`); también `earshot record` y `earshot retry` cuando no hay grabador en marcha | todos (`IsRunningElsewhere`) |
| Stop | `Local\Earshot.Stop` | evento auto-reset | el grabador (`ListenForStop`) | `earshot stop`, los botones detener/reiniciar de la app |
| Retry | `Local\Earshot.Retry` | evento auto-reset | el grabador | `earshot retry`, la app |
| Pause | `Local\Earshot.Pause` | evento auto-reset | el grabador | `earshot pause/resume`, la app |
| Skip | `Local\Earshot.Skip` | evento auto-reset | el grabador | `earshot skip`, la app |

Con `EARSHOT_HOME` definido, cada nombre recibe un sufijo (`Local\Earshot.Run.` + 16 dígitos hex), ver
[`EarshotPaths`](core-configuration.md#earshot_home-y-los-nombres-por-copia). `Local\` significa "esta sesión de
inicio de sesión": dos usuarios con sesión iniciada en el mismo PC tienen cada uno su propio grabador. Los
nombres se calculan una sola vez (`static readonly`), cuando la clase se usa por primera vez, así que
`EARSHOT_HOME` tiene que estar definido antes.

### El bloqueo: "en marcha" significa "el mutex existe"

```csharp
public static bool IsRunningElsewhere()
{
    if (_mutex is not null)
    {
        return false;
    }

    if (!Mutex.TryOpenExisting(LockName, out var existing))
    {
        return false;
    }

    existing.Dispose();
    return true;
}
```

- Si *este* proceso tiene el bloqueo, nadie más ejecuta el grabador: `false`.
- Si no, intenta **abrir** el mutex por su nombre. Si no existe, no hay ningún grabador en marcha. Si existe,
  algún proceso lo creó y todavía tiene un handle a él: hay un grabador en marcha. Cierra el handle enseguida.

Fíjate en que la prueba es "¿existe el objeto con nombre?", no "¿tiene dueño?". Un objeto del kernel vive
mientras al menos un proceso tenga un handle a él, y Windows cierra todos los handles de un proceso que
termina, incluso uno matado desde el Administrador de tareas. Así, un grabador que falla nunca deja atrás un
bloqueo obsoleto (a diferencia de un *archivo* de bloqueo).

```csharp
public static bool TryAcquire()
{
    _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
    if (!createdNew)
    {
        _mutex.Dispose();
        _mutex = null;
    }

    return createdNew;
}
```

`new Mutex(initiallyOwned: true, name, out createdNew)` llama a `CreateMutexW`. Si no existe ningún objeto con
ese nombre, Windows lo crea y `createdNew` es `true`: este proceso es el grabador. Si ya existe uno, Windows
devuelve un handle al existente, `createdNew` es `false` y (según la documentación de .NET) el llamador *no*
obtiene la propiedad; el handle se cierra y el llamador sabe que otro es el grabador. Crear-o-abrir es una única
operación atómica del kernel, así que dos grabadores iniciados en el mismo instante no pueden ganar los dos.

```csharp
public static void Release()
{
    if (_mutex is null)
    {
        return;
    }

    try
    {
        _mutex.ReleaseMutex();
    }
    catch (ApplicationException)
    {
    }

    _mutex.Dispose();
    _mutex = null;
}
```

`Release` se llama desde `Program.cs` en un `finally` después de `await app.RunAsync(...)`. Un mutex pertenece
al **thread** que lo adquirió, y el código después de un `await` en una aplicación de consola puede reanudarse
en otro thread del thread pool. `ReleaseMutex` desde un thread que no es dueño del mutex lanza
`ApplicationException`; el `catch` vacío lo acepta. Lo que de verdad importa es `Dispose`: cierra el handle, el
objeto desaparece e `IsRunningElsewhere` pasa a `false` en todos los demás procesos. Por eso también
`Program.cs` libera el bloqueo *antes* de iniciar el ejecutable actualizado: el nuevo proceso tiene que poder
crear el mutex. (Esta explicación del `catch` es una interpretación del código; el código no tiene ningún
comentario al respecto.)

### Las señales

```csharp
public static bool RequestStop() => Signal(StopEventName);
public static IDisposable ListenForStop(Action onStop) => Listen(StopEventName, onStop, once: true);
public static bool RequestRetry() => Signal(RetryEventName);
public static IDisposable ListenForRetry(Action onRetry) => Listen(RetryEventName, onRetry, once: false);
public static bool RequestPauseReload() => Signal(PauseEventName);
public static IDisposable ListenForPauseReload(Action onPause) => Listen(PauseEventName, onPause, once: false);
public static bool RequestSkip() => Signal(SkipEventName);
public static IDisposable ListenForSkip(Action onSkip) => Listen(SkipEventName, onSkip, once: false);
```

Cuatro pares, una misma forma. El lado que escucha:

```csharp
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

1. Crea (o abre) un **evento auto-reset** con nombre, inicialmente no señalizado. Auto-reset significa: cuando se
   libera a un proceso en espera, el evento vuelve solo a "no señalizado", así que un `Set()` ejecuta el
   callback una vez.
2. `ThreadPool.RegisterWaitForSingleObject` pide al thread pool que espere en el handle (ningún thread nuestro se
   bloquea) y llame a `callback` en un thread del pool cuando se señalice. `Timeout.Infinite` = sin timeout.
   `executeOnlyOnce: true` para Stop (detenerse dos veces no tiene sentido); `false` para los demás, que pueden
   ocurrir muchas veces.
3. Devuelve un `Listener` que, al liberarse, anula el registro de la espera y cierra el handle. `RunCommand` los
   guarda en `using var` para que desaparezcan junto con el grabador.

La señal de pausa no lleva datos. El comando escribe primero el estado de la pausa en un archivo
(`PauseState.Write`), y el evento solo dice "vuelve a leerlo" (de ahí el nombre `RequestPauseReload`).

El lado que envía:

```csharp
private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        handle.Set();
    }

    return true;
}
```

El emisor **abre** el evento; nunca lo crea. Si no existe, ningún grabador está escuchando, y el llamador recibe
`false` y puede decir "Earshot is not running" (`StopCommand`), o hacer el trabajo él mismo (`RetryCommand` toma
el bloqueo y transcribe las reuniones fallidas en su propio proceso).

### Métodos auxiliares de espera

```csharp
public static bool WaitUntilRunning(TimeSpan timeout) => WaitFor(IsRunningElsewhere, timeout);
public static bool WaitUntilStopped(TimeSpan timeout) => WaitFor(() => !IsRunningElsewhere(), timeout);
```

`WaitFor` consulta la condición cada 200 ms hasta un plazo, y luego la comprueba una vez más. Se usa después de
iniciar el grabador en segundo plano (`RunCommand`, `EngineClient.Start`: 20 s) y después de pedirle que se
detenga (`EngineClient.Stop`: 30 s; `StopCommand` tiene su propio bucle de 15 segundos).

> 💡 **Analogía.** El mutex es la llave de una sala de reuniones colgada de un gancho: quien la tiene está "en
> la sala". Cualquiera puede mirar el gancho para ver si la llave está tomada. Los eventos son timbres de la
> sala: pulsar uno no hace nada si no hay nadie dentro para oírlo, y quien lo pulsa lo sabe (`Signal` devuelve
> `false`). Dónde deja de funcionar: una llave de verdad olvidada en un bolsillo se queda perdida; un mutex
> desaparece cuando muere el proceso que lo tiene.

## FrontWindow

Archivo: [`FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs)

> "Mantiene una sola ventana de Earshot abierta: la app de Earshot o el dashboard en vivo de la línea de
> comandos ("earshot run"). Abrir Earshot otra vez trae al frente la ventana abierta en lugar de apilar otra. La
> app también puede pedir a un dashboard abierto que se cierre y ocupar su lugar."

Las mismas piezas que `EngineControl`, con dos giros: el mutex **pertenece** a un thread dedicado, y a la
solicitud de "traer al frente" hay que permitirle quitar el primer plano.

### Estado

```csharp
public static string Name { get; set; } = EarshotPaths.KernelObjectName("Dashboard");
private static string ShowEventName => Name + ".Show";
private static string CloseEventName => Name + ".Close";
private static Thread? _holder;
private static ManualResetEventSlim? _stop;
```

`Name` tiene un setter para que las pruebas puedan usar un nombre único (`FrontWindowTests` fija
`Local\Earshot.Test.<guid>`) y nunca toquen una ventana real de Earshot en el equipo del desarrollador.

| Objeto | Nombre (copia instalada) | Tipo |
|---|---|---|
| El rol | `Local\Earshot.Dashboard` | mutex |
| "Ven al frente" | `Local\Earshot.Dashboard.Show` | evento auto-reset |
| "Cede el lugar" | `Local\Earshot.Dashboard.Close` | evento auto-reset (solo cuando quien tiene el rol lo acepta) |

### `TryClaim`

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
```

El comentario plantea el problema. A diferencia de `EngineControl`, aquí se usa la *propiedad* (`WaitOne` solo
tiene éxito para un thread), así que el thread que libera tiene que ser el que adquirió. WPF y el código async
de consola saltan entre threads; un thread dedicado, no.

1. Un `TaskCompletionSource<bool>` es la "casilla de respuesta": el thread que retiene pondrá en ella `true`
   (reclamado) o `false` (otro lo tiene). `RunContinuationsAsynchronously` impide que el thread que retiene
   ejecute en línea la continuación del llamador.
2. Inicia un thread en **segundo plano** (`IsBackground = true`, para que nunca mantenga vivo el proceso)
   llamado `"Earshot window"`, que ejecuta `Hold`.
3. Se bloquea hasta que llega la respuesta (`GetAwaiter().GetResult()`). Esto ocurre en el arranque, antes de
   que exista ninguna interfaz, así que bloquear está bien.
4. Reclamado: recuerda el thread y su señal de parada. No reclamado: pide a la ventana que tiene el rol que se
   muestre, y devuelve `false` para que el llamador termine.

### `Hold` — el thread que retiene

```csharp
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

1. Abre o crea el mutex **sin** ser su dueño, y luego `WaitOne(wait)`: intenta adueñarse de él, esperando como
   mucho `wait`. `wait` es normalmente `TimeSpan.Zero` ("¿está libre ahora mismo?"), 5 segundos cuando la app
   acaba de pedir a un dashboard que se cierre, y 10 segundos cuando una ventana cede el lugar a su versión más
   nueva (`App.ClaimWindow`, `RunCommand`).
2. `AbandonedMutexException` significa que el thread dueño anterior terminó sin liberarlo (su proceso falló o
   terminó). Windows igualmente da la propiedad al que espera, marcada como "abandonada". Para un bloqueo de
   "una sola ventana" eso está bien: el rol es nuestro.
3. Crea el evento "show", y el evento "close" **solo si** este thread acepta que lo cierren. La app pasa
   `onCloseRequested: null`, así que una segunda app no puede cerrar la primera; el dashboard pasa un manejador,
   así que la app puede hacer que ceda el lugar (pruebas `TheAppDoesNotCloseWhenAskedToGiveWay`,
   `TheAppCanAskTheDashboardToGiveWay`).
4. Informa del éxito y luego entra en un bucle con `WaitHandle.WaitAny`. El índice 0 es el evento privado `stop`
   (`Release()`), el índice 1 "show", el índice 2 "close". Los callbacks se ejecutan en este thread, así que los
   llamadores se encargan ellos mismos de pasar a su thread de interfaz
   (`Dispatcher.BeginInvoke(BringToFront)` en la app).
5. Al detenerse: libera el mutex desde el mismo thread que es su dueño.

### Las señales y el primer plano

```csharp
public static bool AskToShow() => Signal(ShowEventName);
public static bool RequestClose() => Signal(CloseEventName);
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY

private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        AllowAnyToTakeForeground();
        handle.Set();
    }

    return true;
}

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AllowSetForegroundWindow(int processId);
```

Windows no deja que un proceso en segundo plano ponga su ventana delante de lo que está haciendo el usuario
(robo del foco). Lo permite cuando el proceso en *primer plano* da permiso. El proceso que el usuario acaba de
iniciar (haciendo clic en la entrada del menú Inicio) es el que está en primer plano, así que antes de activar
el evento "show" llama a `AllowSetForegroundWindow(ASFW_ANY)` (`-1`, cualquier proceso). Entonces el
`Activate()` de la ventana abierta funciona, en lugar de solo parpadear en la barra de tareas.

`Release()` activa `_stop`, espera (join) al thread que retiene hasta 2 segundos y limpia los campos.

## StartupRegistration

Archivo: [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)

"Registers Earshot to start with Windows (current user only, no admin rights needed)." (Registra Earshot para
que se inicie con Windows: solo el usuario actual, sin necesidad de permisos de administrador.) Escribe un valor
de cadena bajo la clave **Run** del usuario; el Explorador ejecuta al iniciar sesión todos los comandos listados
ahí.

```csharp
private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
private static string ValueName =>
    NameFor(Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable), Environment.GetEnvironmentVariable("EARSHOT_STARTUP_NAME"));

internal static string NameFor(string? home, string? overrideName) =>
    overrideName is { Length: > 0 } ? overrideName : EarshotPaths.InstanceName("Earshot", home is { Length: > 0 } ? home : null);
```

La ruta completa es `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`. `HKCU` pertenece al
usuario, así que no hacen falta permisos de administrador (el instalador también es por usuario, ver
[Instaladores por usuario](../08-concepts/per-user-installers.md)).

El nombre del valor tiene una historia en tres commits:

1. `3bd2d91` (primera versión): siempre `"Earshot"`.
2. `f858972` (04/12/2026), "Startup: allow another Run value name for tests": "EARSHOT_STARTUP_NAME renames the
   HKCU Run value, so tests of a copy never touch the installed Earshot's entry." (EARSHOT_STARTUP_NAME cambia
   el nombre del valor Run de HKCU, para que las pruebas de una copia nunca toquen la entrada del Earshot
   instalado.) `CliRunner` (el auxiliar de pruebas que ejecuta el `earshot.exe` real) fija
   `EARSHOT_STARTUP_NAME=EarshotTests.<guid>`.
3. `ffd3ac5` (05/12/2026, el último commit antes de esta instantánea), "a copy with its own EARSHOT_HOME has a
   start-with-Windows entry of its own, so it never reads, replaces or removes the installed Earshot's" (una
   copia con su propio EARSHOT_HOME tiene su propia entrada de inicio con Windows, así que nunca lee, reemplaza
   ni quita la del Earshot instalado). El nombre pasa a ser `InstanceName("Earshot", home)`: `"Earshot"` para
   la copia instalada, `"Earshot."` + 16 dígitos hex para una copia con su propio home, exactamente igual que
   sus bloqueos.

| Situación | Nombre del valor |
|---|---|
| Earshot instalado | `Earshot` |
| `EARSHOT_HOME=C:\sandbox\home` | `Earshot.` + los primeros 8 bytes del SHA-256 de `C:\SANDBOX\HOME`, en hex |
| `EARSHOT_STARTUP_NAME=Earshot.Tests.1` | `Earshot.Tests.1` (gana sobre todo lo demás) |

El resto es `Microsoft.Win32.Registry` sin más:

```csharp
public static string? GetCommand()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey);
    return key?.GetValue(ValueName) as string;
}

public static bool IsEnabled => GetCommand() is not null;

public static string BuildCommand(string executablePath, string arguments) => $"\"{executablePath}\" {arguments}".TrimEnd();

public static void Enable(string executablePath, string arguments = "run --background")
{
    using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
    key.SetValue(ValueName, BuildCommand(executablePath, arguments), RegistryValueKind.String);
}

public static void Disable()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
    key?.DeleteValue(ValueName, throwOnMissingValue: false);
}
```

- El valor es `"C:\Users\...\Programs\Earshot\earshot.exe" run --background` (ruta *ilustrativa*). La ruta del
  exe va entre comillas porque puede contener espacios; `TrimEnd` quita el espacio final cuando no hay
  argumentos.
- `Enable` usa `CreateSubKey`, que abre la clave o la crea.
- `Disable` usa `throwOnMissingValue: false`: desactivar dos veces no es un problema.
- Tanto la CLI (`earshot startup enable`, el `OfferStartup` del asistente) como la app (`RecordingViewModel`,
  `SetupViewModel`) registran la **línea de comandos** con `run --background`, nunca la app (README: "Same
  settings, same startup").

Al iniciar sesión, `earshot.exe run --background` arranca *sin* la variable `EARSHOT_BACKGROUND=1`, así que
`RunCommand` inicia una copia invisible de sí mismo (`BackgroundMode.Start`, `CREATE_NO_WINDOW`) y termina. Ver
[Segundo plano e icono junto al reloj](cli-background-and-tray.md).

> ⚠️ **Cuidado.** Una entrada Run del registro no puede llevar variables de entorno. La entrada que escribe una
> copia con su propio `EARSHOT_HOME` (`Earshot.<hash>`) inicia ese ejecutable al iniciar sesión **sin**
> `EARSHOT_HOME` (salvo que el usuario haya definido la variable para toda su cuenta, en cuyo caso también la ve
> el Earshot instalado). Esa copia usa entonces las carpetas de datos por defecto y el bloqueo por defecto. El
> nombre separado protege la entrada instalada de ser reemplazada o quitada, que es lo que promete el commit; no
> hace "portable" el inicio propio de la copia al iniciar sesión. (En los hallazgos.)

> ⚠️ **Cuidado.** `IsEnabled` solo comprueba que el valor existe. No comprueba que la ruta siga apuntando a un
> `earshot.exe` existente, ni si el usuario desactivó la entrada en *Configuración → Aplicaciones → Inicio*
> (Windows lo guarda en una clave `StartupApproved` aparte, que Earshot no lee).

## ApiKeyVault

Archivo: [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)

Cuando `Details.Provider` es `anthropic`, `openai` o `google`, Earshot necesita la clave de API de ese
proveedor. No puede estar en `config.json` (un archivo de texto plano que los usuarios copian, comparten y
respaldan). El comentario de la clase:

> Las claves de API de los proveedores de IA, guardadas en el Administrador de credenciales de Windows (lo que
> Windows recomienda para las aplicaciones de escritorio): cifradas por Windows con el inicio de sesión del
> usuario (DPAPI), solo en este equipo, y nunca en los archivos de Earshot. Cada proveedor tiene una entrada,
> "Earshot/&lt;provider&gt;" (con un sufijo para una copia ejecutada con su propio EARSHOT_HOME, para que una
> copia de prueba nunca vea las claves reales). El usuario puede verlas o borrarlas en Panel de control →
> Administrador de credenciales.

y su límite, dicho con honestidad:

> Como cualquier almacén de secretos de escritorio, no protege una clave de un programa malicioso que ya se esté
> ejecutando con el mismo usuario.

El concepto se explica en [Administrador de credenciales](../08-concepts/credential-manager.md). El commit
`2d3a5f9` ("Details: write meeting details through an AI provider's API") la agregó; `c110417` agregó
`Hint`/`TryHint`.

### Constantes y construcción

```csharp
public const int MaxKeyLength = 512;

private const uint CredTypeGeneric = 1;
private const uint CredPersistLocalMachine = 2; // this computer only: never roams to other computers with the profile
private const int ErrorNotFound = 1168;

private readonly string _prefix;

public ApiKeyVault()
    : this(EarshotPaths.InstanceName("Earshot"))
{
}

public ApiKeyVault(string prefix) => _prefix = prefix;

public string TargetOf(string provider) => $"{_prefix}/{provider}";
```

| Constante | Nombre en Win32 | Significado |
|---|---|---|
| `1` | `CRED_TYPE_GENERIC` | Un secreto genérico de una aplicación (no una contraseña de inicio de sesión de Windows) |
| `2` | `CRED_PERSIST_LOCAL_MACHINE` | Se conserva entre sesiones, solo en este equipo (no `CRED_PERSIST_ENTERPRISE`, que viaja con el perfil) |
| `1168` | `ERROR_NOT_FOUND` | "Element not found": no existe esa credencial |

El nombre de destino es `Earshot/anthropic` para la copia instalada. Las pruebas usan
`new ApiKeyVault("EarshotTests." + guid)` mediante `TestVault`, que quita sus entradas al final.

### Las declaraciones P/Invoke

```csharp
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
private struct Credential
{
    public uint Flags;
    public uint Type;
    public string TargetName;
    public string? Comment;
    public long LastWritten;
    public uint CredentialBlobSize;
    public nint CredentialBlob;
    public uint Persist;
    public uint AttributeCount;
    public nint Attributes;
    public string? TargetAlias;
    public string? UserName;
}

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredWriteW(ref Credential credential, uint flags);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredDeleteW(string target, uint type, uint flags);

[DllImport("advapi32.dll")]
private static extern void CredFree(nint buffer);
```

`Credential` replica la estructura Win32 `CREDENTIALW` campo a campo, en orden (`LayoutKind.Sequential`).
`LastWritten` es un `FILETIME` (dos mitades de 32 bits), declarado como un `long` de 64 bits del mismo tamaño.
`CharSet.Unicode` hace que los campos `string` se serialicen (marshal) como `LPWSTR` UTF-16, que es lo que
esperan las funciones `W`. `SetLastError = true` permite que `Marshal.GetLastWin32Error()` lea el código de
error después de un fallo. Ver [P/Invoke](../08-concepts/p-invoke.md).

### `Save`

```csharp
public void Save(string provider, string key)
{
    key = key.Trim();
    if (Problem(key) is { } problem)
    {
        throw new ArgumentException(problem, nameof(key));
    }

    var blob = Encoding.UTF8.GetBytes(key);
    var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
    try
    {
        var credential = new Credential
        {
            Type = CredTypeGeneric,
            TargetName = TargetOf(provider),
            Comment = "Earshot: API key used to write meeting details",
            CredentialBlobSize = (uint)blob.Length,
            CredentialBlob = handle.AddrOfPinnedObject(),
            Persist = CredPersistLocalMachine,
            UserName = provider,
        };
        if (!CredWriteW(ref credential, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
        }
    }
    finally
    {
        CryptographicOperations.ZeroMemory(blob);
        handle.Free();
    }
}
```

1. Recorta (una clave pegada a menudo trae un salto de línea) y comprueba su forma con `Problem`.
2. Codifica la clave como bytes UTF-8: el "credential blob" son bytes en bruto.
3. **Fija** el array (`GCHandle.Alloc(..., Pinned)`): Windows recibe la dirección del array, y el recolector de
   basura no debe moverlo mientras `CredWriteW` lo lee.
4. Rellena la estructura y llama a `CredWriteW`; crea o reemplaza la entrada (guardar dos veces reemplaza,
   prueba `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider`).
5. En el `finally`: sobrescribe el array de bytes con ceros (`CryptographicOperations.ZeroMemory`, que el JIT no
   eliminará al optimizar) y lo libera. Los bytes de la clave no se quedan en la memoria administrada después de
   la llamada. (El propio `string` es inmutable y no se puede borrar; es un límite de los strings de .NET en
   general.)

### `Read`, `Has`, `Hint`, `TryHint`, `Remove`

```csharp
public string? Read(string provider)
{
    if (!CredReadW(TargetOf(provider), CredTypeGeneric, 0, out var pointer))
    {
        var error = Marshal.GetLastWin32Error();
        return error == ErrorNotFound ? null : throw new Win32Exception(error, "Windows could not read the key from the Credential Manager.");
    }

    try
    {
        var credential = Marshal.PtrToStructure<Credential>(pointer);
        if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == 0)
        {
            return null;
        }

        var blob = new byte[credential.CredentialBlobSize];
        Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
        try
        {
            return Encoding.UTF8.GetString(blob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }
    finally
    {
        CredFree(pointer);
    }
}
```

`CredReadW` reserva un `CREDENTIALW` en memoria no administrada y devuelve su dirección. El código copia la
estructura en un `Credential` administrado (`PtrToStructure`), copia los bytes del blob en un array
administrado, los decodifica, borra el array y, en todos los casos, devuelve la memoria con `CredFree`. "No
encontrado" es una respuesta normal (`null`); cualquier otro error es una excepción.

| Método | Comportamiento |
|---|---|
| `Has(provider)` | `Read(provider) is not null` |
| `Hint(provider)` | `"…"` + los últimos 4 caracteres, o `null` (las claves de 4 caracteres o menos dan `null`) |
| `TryHint(provider)` | como `Hint`, pero también `null` cuando no se puede leer el Administrador de credenciales (`Win32Exception`): para pantallas que solo muestran un estado |
| `Remove(provider)` | `CredDeleteW`; `true` cuando se borró, `false` cuando no había ninguna, excepción en otros errores |

`Hint` existe para que la app y `earshot details key` puedan mostrar *qué* clave está guardada ("…WXYZ") sin
mostrarla nunca.

### `Problem` — ¿parece una clave?

```csharp
public static string? Problem(string key) => key switch
{
    { Length: 0 } => "The key is empty.",
    { Length: > MaxKeyLength } => "The key is too long.",
    _ when key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~') => "The key has spaces or characters that keys do not have.",
    { Length: < 16 } => "The key is too short.",
    _ => null,
};
```

Las claves de los proveedores son ASCII imprimible sin espacios (`c > '~'` rechaza cualquier cosa por encima del
ASCII 126, como `é`), y tienen entre unos 40 y 200 caracteres. Las comprobaciones se ejecutan en orden, así que
una clave vacía dice "empty", no "too short". El objetivo es atrapar un pegado equivocado (una frase, una clave
con un espacio) antes de guardarlo.

## ChildProcessJob

Archivo: [`ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs)

> "Un job de Windows que mata los procesos agregados a él cuando Earshot termina, incluso cuando falla o lo
> matan, para que un proceso auxiliar (el modelo de lenguaje local) nunca le sobreviva ocupando memoria y la
> tarjeta gráfica."

Se agregó junto con el modelo de lenguaje local (commit `db5b6a5`, "started only for the job as a child process
tied to Earshot"). El único llamador es `LlamaServer.StartAsync`, justo después de `process.Start()`. El
concepto se explica en [Job objects](../08-concepts/job-objects.md).

Por qué hace falta: `llama-server.exe` puede ocupar gigabytes de RAM y de memoria de la GPU. Earshot lo detiene
en `DisposeAsync` después de cada lote, pero un fallo, un cierre forzado desde el Administrador de tareas o un
cierre de sesión se saltan el `Dispose`. Windows **no** mata los procesos hijos cuando muere su padre. Un job
object con "kill on close" sí.

```csharp
private const int JobObjectExtendedLimitInformation = 9;
private const uint KillOnJobClose = 0x2000;

private static readonly Lazy<nint> Job = new(Create);

public static bool Add(Process process)
{
    try
    {
        return Job.Value != 0 && AssignProcessToJobObject(Job.Value, process.Handle);
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        return false;
    }
}
```

- `Lazy<nint>`: el job se crea la primera vez que se agrega un auxiliar, una vez por proceso de Earshot, de
  forma segura entre threads. Un grabador que nunca escribe detalles nunca crea ninguno.
- `0` significa "la creación falló": `Add` devuelve `false` y el auxiliar se ejecuta igualmente, solo que sin la
  garantía.
- `process.Handle` lanza `InvalidOperationException` si el proceso ya terminó; eso también es un `false`
  silencioso.

```csharp
private static nint Create()
{
    var job = CreateJobObjectW(0, null);
    if (job == 0)
    {
        return 0;
    }

    var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
    var size = Marshal.SizeOf<ExtendedLimitInformation>();
    var buffer = Marshal.AllocHGlobal(size);
    try
    {
        Marshal.StructureToPtr(info, buffer, false);
        if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
        {
            CloseHandle(job);
            return 0;
        }
    }
    finally
    {
        Marshal.FreeHGlobal(buffer);
    }

    return job; // never closed: Windows closes it when Earshot exits, which kills the children
}
```

1. `CreateJobObjectW(NULL, NULL)`: seguridad por defecto, **sin nombre** (nadie más necesita encontrarlo).
2. Construye un `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` cuyo único ajuste es
   `LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (`0x2000`).
3. Lo copia a memoria no administrada y lo pasa con la clase de información `9`
   (`JobObjectExtendedLimitInformation`). El flag kill-on-close solo se acepta mediante la estructura
   *extendida*, y por eso se declara la estructura entera (con los contadores de E/S y los límites de memoria
   en cero).
4. Nunca cierra el handle. Cuando el proceso de Earshot termina (de forma normal o no), Windows cierra todos sus
   handles; desaparece el último handle del job, y el límite kill-on-close termina todos los procesos que
   siguen en el job.

Las firmas P/Invoke:

```csharp
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool CloseHandle(nint handle);
```

Las tres estructuras (`BasicLimitInformation`, `IoCounters`, `ExtendedLimitInformation`) copian la disposición
de Win32. Los campos que en C son `SIZE_T`/`ULONG_PTR` aquí son `nuint`, así que su tamaño sigue al del proceso
(8 bytes en x64).

> ⚠️ **Cuidado.** El auxiliar se agrega *después* de `process.Start()`. Si Earshot muriera en los microsegundos
> entre las dos llamadas, el auxiliar no estaría en el job. Iniciar un proceso directamente dentro de un job
> requiere `CreateProcess` con `CREATE_SUSPENDED` (o un `PROC_THREAD_ATTRIBUTE_JOB_LIST`), que `Process.Start`
> no expone. Para un auxiliar que se inicia unas pocas veces al día, esa ventana es despreciable.

## Hotkey y HotkeyModifiers

Archivo: [`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs)

`Screenshots.Hotkey` es texto (`"Shift+Win+X"`). El `RegisterHotKey` de Windows quiere dos números: una máscara
de modificadores y un código de tecla virtual. `Hotkey.TryParse` convierte uno en lo otro, y da un error legible
cuando la entrada es incorrecta. El registro en sí (`RegisterHotKey`, el bucle de mensajes) está en la CLI: ver
[Capturas de pantalla](cli-screenshots.md) y [Atajos de teclado globales](../08-concepts/global-hotkeys.md). Se agregó en
el commit `6799fa8` ("Capture the foreground window during a meeting with a global shortcut"). `TaskDetection.Hotkey`
(`"Shift+Win+K"`) pasa por el mismo analizador; lo registra el `GlobalHotkey` de la CLI.

```csharp
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

Los valores del enum son exactamente los `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN` de Win32, así que
`ScreenshotHotkey` pasa `(uint)_hotkey.Modifiers | ModNoRepeat` directamente a `RegisterHotKey`.

### `TryParse`

```csharp
public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey, [NotNullWhen(false)] out string? error)
{
    hotkey = null;
    var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
    if (parts.Length == 0 || parts.Any(p => p.Length == 0))
    {
        error = "expected a shortcut such as \"Shift+Win+X\"";
        return false;
    }
```

Divide por `+` y recorta los espacios (`"win + shift + x"` vale). Cualquier parte vacía (`""`, `"Shift+"`) es un
error. Una consecuencia: no se puede usar la propia tecla `+`.

```csharp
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
```

Todas las partes menos la última tienen que ser modificadores: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`
(en mayúsculas o minúsculas). Uno repetido (`Shift+Shift+X`, o `Ctrl+Control+X`) se rechaza.

```csharp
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

    hotkey = candidate;
    error = null;
    return true;
}
```

La última parte tiene que ser una tecla. Si es un modificador (`Shift+Win`), el mensaje lo dice
específicamente. Una tecla sin modificador se rechaza salvo que "pueda ir sola":

```csharp
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

Un atajo global **se traga** la tecla para todos los demás programas. Registrar una `X` sola haría imposible
escribir una x en cualquier sitio. PrintScreen, Pause y F13–F24 (que la mayoría de los teclados ni siquiera
tienen) son seguras solas. `F5` sola se rechaza (es "actualizar" en todas partes).

`TryParseKey` asigna el nombre de la tecla a un código de tecla virtual:

| Entrada | Código | Nombre normalizado |
|---|---|---|
| una letra o dígito ASCII | el código de su carácter en mayúscula (`'X'` = `0x58`, `'5'` = `0x35`) | el carácter en mayúscula |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `F<n>` |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, `Left`, `Up`, `Right`, `Down`, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | de la tabla `NamedKeys` | el nombre de la tabla (`PrtSc` → `PrintScreen`) |

El truco para las letras y los dígitos: Win32 eligió los códigos de tecla virtual `0x30`–`0x39` y `0x41`–`0x5A`
para que coincidieran con los códigos ASCII de `0`–`9` y `A`–`Z`, así que `code = c` funciona.

`ToString()` reconstruye un texto canónico en un orden fijo (`Ctrl`, `Alt`, `Shift`, `Win`, tecla):
`"win + shift + x"` → `"Shift+Win+X"`, `"Alt+PrtSc"` → `"Alt+PrintScreen"`. La app muestra esta forma.

## El mutex `Tasks`

Hay otro objeto con nombre del kernel fuera de esta carpeta: `TaskStore` (en
[`TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs)) abre el mutex
`EarshotPaths.KernelObjectName("Tasks")` alrededor de cada escritura de un archivo de tareas (`Update`,
`UpdateMeeting`, `Move`). El grabador y la app escriben `tasks.json`, así que cada uno lee, cambia y escribe el
archivo mientras es dueño del mutex. Espera hasta 30 segundos; si no lo consigue, lanza una `IOException` ("The task
files are busy") y no escribe nada. Una `AbandonedMutexException` (el otro proceso murió mientras escribía) cuenta
como propiedad: el archivo está entero de todos modos, porque se escribe aparte primero. A diferencia del cerrojo de
`EngineControl`, este mutex solo tiene dueño durante una escritura, en el hilo que llama. Ver
[Detección de tareas](core-task-detection.md#archivos-y-procesos).

## AppPageRequest

Archivo: [`AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs)

> "Asks the Earshot app to show one of its pages (e.g. "tasks", from a tray balloon): the page is written to a
> small file the app reads when it opens or is brought to the front. A request older than a minute is ignored."
> (comentario de la clase)

El globo de la bandeja de una tarea encontrada durante una reunión abre la app en su página *Tareas*. El grabador y
la app son dos procesos, y la app puede estar ya abierta, así que el grabador no puede pasarle un argumento. En su
lugar escribe la clave de la página en un archivo:

| Miembro | Qué hace |
|---|---|
| `FilePath` | `EarshotPaths.LocalDir\open-page.txt` (así una copia con `EARSHOT_HOME` tiene el suyo) |
| `Write(page)` | Crea la carpeta y escribe la clave. Una `IOException` o `UnauthorizedAccessException` se ignora: la app se abre igual, en su última página. |
| `Take()` | La página pedida, una sola vez: lee el archivo solo si se escribió hace menos de un minuto (`MaxAge`), lo borra en cualquier caso y devuelve el texto recortado o `null`. Los errores de E/S dan `null`. |

`TrayIcon.OpenApp(page)` llama a `Write` y luego abre la app (`Shell.Open`), que o bien la inicia o, mediante
[`FrontWindow`](#frontwindow), trae al frente la ventana abierta. La app llama a `Take()` en dos sitios: `ShowMain`
(cuando no hay `EARSHOT_APP_PAGE`) y `BringToFront`, y luego `Navigate(page)`. El límite de un minuto evita que una
petición antigua lleve al usuario a otra página mucho después.

## Executables

Archivo: [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs)

> "Earshot trae dos programas uno al lado del otro: la línea de comandos (earshot.exe), que también ejecuta el
> grabador en segundo plano, y la app (earshot-app.exe), una ventana sobre ese mismo grabador para quien prefiere
> no usar una terminal."

| Miembro | Qué es / qué hace |
|---|---|
| `CliFileName` | `"earshot.exe"` |
| `AppFileName` | `"earshot-app.exe"` |
| `CliVariable` | `"EARSHOT_CLI"`: cambia dónde busca la app `earshot.exe` (builds de desarrollo, pruebas) |
| `FindApp(cliPath = null)` | `earshot-app.exe` en la misma carpeta que la CLI (o que este proceso), si existe |
| `FindCli(appPath = null)` | `EARSHOT_CLI` si nombra un archivo existente (convertido en ruta absoluta); si no, `earshot.exe` junto a la app |
| `InstalledPath(processPath)` | el nombre instalado de un programa que puede estar ejecutándose desde un archivo `.old` |

`InstalledPath` existe por cómo funcionan las actualizaciones (ver [Actualizaciones](core-updates.md#swap)): el
archivo en ejecución se renombra a `earshot-app.exe.old` (o `.old2`, `.old3`...), y Windows informa entonces de
ese nombre como ruta del proceso.

```csharp
public static string InstalledPath(string processPath)
{
    var name = Path.GetFileName(processPath);
    var old = name.LastIndexOf(".exe.old", StringComparison.OrdinalIgnoreCase);
    return old > 0 && name[(old + ".exe.old".Length)..].All(char.IsAsciiDigit)
        ? Path.Combine(Path.GetDirectoryName(processPath) ?? "", name[..(old + ".exe".Length)])
        : processPath;
}
```

Busca `.exe.old`; si todo lo que va después son dígitos (o nada), corta el nombre después de `.exe`. Así,
`earshot-app.exe.old2` → `earshot-app.exe`, pero `earshot-app.exe.older` se queda como está (prueba
`AnUpdatedWindowFindsItsInstalledFile`). La app lo usa para leer la marca del archivo *instalado*
(`AppUpdater.Stamp`) y para reiniciarse desde la ruta instalada, no desde el `.old` desde el que todavía se
ejecuta.

## Shell

Archivo: [`Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs)

"Opens files, folders and links with what Windows uses for them (for the app and the tray icon)." (Abre
archivos, carpetas y enlaces con lo que Windows usa para ellos —para la app y el icono junto al reloj—.) El
commit `295ebd1` ("the app and the tray icon open files and folders through one Shell") fusionó dos copias de
este código.

```csharp
public static void Open(string target)
{
    try
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
    {
        Log.Warning($"Could not open '{target}': {ex.Message}");
    }
}
```

`UseShellExecute = true` significa "haz lo que hace un doble clic en el Explorador" (`ShellExecuteEx`): un
archivo `.md` se abre en el editor de Markdown del usuario, una carpeta en el Explorador, una URL `https://` en
el navegador. En .NET Core y posteriores el valor por defecto es `false`, así que hay que fijarlo. Un archivo
que no existe o una extensión sin asociación se registran en el log, no lanzan una excepción: un clic en "Open
transcript" nunca debe tumbar el icono junto al reloj (prueba `Opening_what_is_not_there_is_logged_not_thrown`).

| Método | Qué hace |
|---|---|
| `Reveal(file)` | Inicia `explorer.exe /select, "<file>"`: abre la carpeta con el archivo seleccionado. `ArgumentList` se ocupa de las comillas. |
| `OpenFolder(folder)` | Crea la carpeta si hace falta (para que "Abrir carpeta de transcripciones" funcione antes de la primera reunión) y luego la abre con `Open` |

> ⚠️ **Cuidado.** `Open` pasa `target` al shell tal cual. Todos los llamadores pasan una ruta que construyó
> Earshot o una URL fija (las páginas de claves de los proveedores, los enlaces de la página Acerca de). Pasar
> texto de una transcripción le permitiría iniciar cualquier programa; ningún llamador lo hace. La detección de
> tareas abre sus enlaces con `AgentHandoff.Open`, no con `Shell`: el prompt va siempre codificado dentro de un
> enlace `codex://`, `claude://` o del usuario que `AgentHandoff.LinkProblem` aceptó (ver
> [Detección de tareas](core-task-detection.md#entregar-una-tarea)).

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| El grabador falla o lo matan | Windows cierra sus handles; el mutex `Local\Earshot.Run` desaparece; `IsRunningElsewhere()` es `false` de inmediato y puede arrancar un nuevo grabador. |
| Dos `earshot run --background` arrancan en el mismo instante | `CreateMutexW` es atómico: exactamente uno obtiene `createdNew = true`; el otro termina con código 1. |
| `earshot stop` cuando no hay ningún grabador en marcha | `IsRunningElsewhere()` es false → "Earshot is not running.", código de salida 0. |
| El grabador está en marcha pero su evento de stop todavía no existe (muy al principio del arranque) | `RequestStop()` devuelve `false`; `StopCommand` dice "not running". El bloqueo se toma antes de registrar los listeners, así que la ventana es corta. |
| Una copia de desarrollo con `EARSHOT_HOME` se ejecuta junto a la instalada | Todos los nombres llevan el sufijo de la copia: bloqueo, señales, rol de ventana, entradas del almacén de claves y valor de inicio separados. |
| Se abre una segunda ventana de la app | `TryClaim` falla (el mutex tiene dueño), activa `...Dashboard.Show` y termina; la primera ventana pasa al frente. |
| La app se abre mientras hay un dashboard de terminal abierto | `RequestClose()` hace que el dashboard ceda el lugar; la app espera hasta 5 s por el rol. |
| La ventana anterior falló | `WaitOne` lanza `AbandonedMutexException`; se captura y la nueva ventana toma el rol. |
| El Administrador de credenciales no está disponible (directiva, problema del perfil itinerante) | `Read`/`Save`/`Remove` lanzan `Win32Exception` con un mensaje; `TryHint` muestra "no key". |
| `llama-server.exe` está en marcha y matan a Earshot | Se cierra el último handle del job; Windows termina `llama-server.exe`. |
| El grabador y la app escriben `tasks.json` en el mismo instante | Uno espera el mutex `Tasks` (hasta 30 s); el cambio del otro nunca se pierde. |
| El usuario hace clic en el globo de una tarea en la bandeja | `AppPageRequest.Write("tasks")`; luego la app se abre (o pasa al frente) y `Take()` la lleva a la página *Tareas*. |
| `Screenshots.Hotkey` es `"F5"` | `TryParse` falla ("add at least one modifier"); `ConfigValidator` lo informa cuando `Screenshots.Enabled`. |
| El usuario mueve la carpeta de instalación | El valor Run sigue apuntando a la ruta antigua; `IsEnabled` sigue diciendo `true`; no arranca nada al iniciar sesión hasta que se vuelva a activar. |

## Ajustes que afectan a este módulo

| Ajuste / variable | Lo usa | Efecto |
|---|---|---|
| `Screenshots.Hotkey` | `Hotkey.TryParse` (mediante el validador y `ScreenshotHotkey`) | El atajo; solo se aplica al reiniciar |
| `TaskDetection.Hotkey` | `Hotkey.TryParse` (mediante el validador y `GlobalHotkey`) | El atajo "aquí hay una tarea"; se aplica en vivo, registrado solo mientras `TaskDetection.Enabled` |
| `Details.Provider` | los llamadores de `ApiKeyVault` | De qué proveedor se lee la clave |
| `EARSHOT_HOME` | `EarshotPaths` → `EngineControl`, `FrontWindow`, `ApiKeyVault`, `StartupRegistration`, `TaskStore`, `AppPageRequest` | Nombres por copia (y la carpeta de `open-page.txt`) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Reemplaza el nombre del valor Run (pruebas) |
| `EARSHOT_CLI` | `Executables.FindCli` | Dónde encuentra la app `earshot.exe` |

Ninguna clave de `EarshotOptions` cambia `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables` ni
`Shell`.

## Pruebas

| Clase de prueba (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `StartupRegistrationTests` ([StartupRegistrationTests.cs](../../../../tests/Earshot.Tests/Platform/StartupRegistrationTests.cs)) | `The_installed_earshot_keeps_its_entry_and_a_copy_with_its_own_home_gets_another` | `"Earshot"` sin home; `Earshot.<hash>` con uno, el mismo para la misma carpeta escrita en mayúsculas o minúsculas; `EARSHOT_STARTUP_NAME` gana. Solo prueba `NameFor`: nunca escribe en el registro. |
| `ShellTests` ([ShellTests.cs](../../../../tests/Earshot.Tests/Platform/ShellTests.cs)) | `Opening_what_is_not_there_is_logged_not_thrown` | un archivo que no existe no lanza una excepción |
| `FrontWindowTests` ([FrontWindowTests.cs](../../../../tests/Earshot.App.Tests/FrontWindowTests.cs)) | `OpeningAgainBringsTheOpenWindowForward` | un segundo intento de reclamar falla y se ejecuta el `bringToFront` del primero |
| | `TheAppCanAskTheDashboardToGiveWay` | `RequestClose` + un intento de reclamar con una espera de 5 s tiene éxito en cuanto el dashboard libera |
| | `WithoutAnOpenWindowNothingIsSignaled` | `AskToShow`/`RequestClose` devuelven `false` cuando nadie escucha |
| | `TheAppDoesNotCloseWhenAskedToGiveWay` | quien tiene el rol sin un manejador de cierre no tiene evento close |
| `ExecutablesTests` ([ExecutablesTests.cs](../../../../tests/Earshot.App.Tests/ExecutablesTests.cs)) | `AnUpdatedWindowFindsItsInstalledFile` | `.old`, `.old2` → nombre instalado; `.older` intacto |
| | `FindsTheOtherProgramNextToIt` | `FindApp`/`FindCli` encuentran el programa hermano solo cuando existe |
| `ApiSettingsTests` ([ApiSettingsTests.cs](../../../../tests/Earshot.Tests/Details/ApiSettingsTests.cs)) | `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider` | guardar (recortada), leer, pista `…WXYZ`, reemplazar, quitar — contra el Administrador de credenciales real con un prefijo de prueba |
| | `The_vault_refuses_what_is_not_a_key` | vacía, corta, espacios, no ASCII, demasiado larga |
| | `A_copy_with_its_own_home_has_its_own_vault` | `InstanceName` con y sin home; formato de `TargetOf` |
| | `Removing_a_missing_key_from_a_vault_is_not_an_error` | `Remove` devuelve `false` |
| `HotkeyTests` ([ScreenshotTests.cs](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs)) | `Parses_shortcuts` | 8 formas válidas y su `ToString` canónico |
| | `Rejects_invalid_shortcuts` | `null`, `""`, `Shift+`, `Shift+Win`, `Hyper+X`, `Shift+Shift+X`, `Ctrl+Comma`, `X`, `F5`, `Ctrl+F25` |
| | `Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | la regla se omite cuando están desactivadas |

`EngineControl` y `ChildProcessJob` no tienen pruebas unitarias propias. `EngineControl` se ejercita en
`CommandTests` ([`tests/Earshot.Tests/Cli/CommandTests.cs`](../../../../tests/Earshot.Tests/Cli/CommandTests.cs)),
que ejecuta el `earshot.exe` real en un `EARSHOT_HOME` privado mediante `CliRunner`:

| Prueba | Qué demuestra aquí |
|---|---|
| `Control_commands_without_earshot_running_say_so_and_succeed` | `earshot skip --yes` y `earshot stop` sin grabador imprimen "Earshot is not running." y terminan con 0 |
| `Moving_folders_waits_for_earshot_to_be_closed` | la propia prueba crea `new Mutex(true, EarshotPaths.KernelObjectName("Run", cli.Home))`, es decir, "otro Earshot de esta carpeta"; entonces `models move`, `recordings move` y `gpu remove` se niegan con código de salida 1. Esto también muestra que el nombre por home es el que la CLI usa de verdad. |
| `Startup_status_reads_its_own_registry_value` | `earshot startup status` en una copia con su propio home y `EARSHOT_STARTUP_NAME` lee su propio valor (ausente): "disabled" |

Ver [Pruebas](../04-tests/01-tests.md) para cómo funciona `CliRunner`.

## Autoevaluación

1. ¿Por qué `EngineControl` considera que el grabador está "en marcha" cuando el mutex *existe*, y no cuando
   *tiene dueño*?
   <details><summary>Respuesta</summary>La existencia es fácil de comprobar desde cualquier proceso
   (<code>TryOpenExisting</code>) y desaparece automáticamente cuando muere el proceso que lo tiene, porque
   Windows cierra sus handles. La propiedad es por thread, y el código async del grabador puede liberar desde
   otro thread; la existencia evita depender de eso.</details>
2. ¿Por qué `FrontWindow` crea un thread dedicado solo para retener un mutex?
   <details><summary>Respuesta</summary>Un mutex pertenece al thread que lo adquirió y tiene que liberarlo ese
   mismo thread. El código de interfaz y el código async se mueven entre threads, así que un thread de larga
   vida adquiere el mutex, atiende los eventos show/close y lo libera.</details>
3. ¿Qué saldría mal si `Signal` en `EngineControl` creara el evento (`new EventWaitHandle(..., name)`) en lugar
   de abrirlo?
   <details><summary>Respuesta</summary>Siempre "tendría éxito", incluso sin grabador, así que
   <code>earshot stop</code> no podría decirle al usuario que no hay nada en marcha, y <code>earshot retry</code>
   nunca recurriría a hacer el trabajo él mismo.</details>
4. ¿En qué se apoya `ChildProcessJob` para matar `llama-server.exe` cuando matan a Earshot desde el
   Administrador de tareas?
   <details><summary>Respuesta</summary>El job se crea con <code>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</code> y
   Earshot nunca cierra su handle. Cuando el proceso muere, Windows cierra todos sus handles; desaparece el
   último handle del job y Windows termina todos los procesos del job.</details>
5. ¿Por qué se rechaza `F5` como atajo de captura pero se acepta `PrintScreen`?
   <details><summary>Respuesta</summary>Un atajo global registrado se traga la tecla en todas partes. Una tecla
   sin modificador solo se permite si no se usa al escribir normalmente: PrintScreen, Pause y F13–F24. F5 la
   usan los navegadores y los editores.</details>
6. ¿Qué nombre de valor Run escribe una copia iniciada con `EARSHOT_HOME=D:\dev`, y por qué?
   <details><summary>Respuesta</summary><code>Earshot.</code> seguido de 16 dígitos hex del SHA-256 de
   <code>D:\DEV</code> (<code>EarshotPaths.InstanceName</code>). Así, activar o desactivar el inicio en una copia
   de prueba o de desarrollo nunca reemplaza ni quita el valor <code>Earshot</code> del Earshot instalado
   (commit <code>ffd3ac5</code>).</details>
7. Después de `ApiKeyVault.Save`, ¿qué copias de la clave quedan en la memoria de Earshot?
   <details><summary>Respuesta</summary>El array de bytes UTF-8 se pone a cero y se libera en el
   <code>finally</code>. El <code>string</code> original (y su copia recortada) quedan hasta que el recolector de
   basura reutilice esa memoria: los strings de .NET son inmutables y no se pueden borrar.</details>

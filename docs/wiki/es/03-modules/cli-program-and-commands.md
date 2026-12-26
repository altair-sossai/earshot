# CLI: Program y comandos

[← Core: utilidades compartidas](core-shared.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [CLI: segundo plano e icono junto al reloj →](cli-background-and-tray.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Cli`](../../../../src/Earshot.Cli) (el punto de entrada) y [`src/Earshot.Cli/Commands`](../../../../src/Earshot.Cli/Commands)

```
src/Earshot.Cli/
├── Program.cs                 ← punto de entrada: preparación de la consola, limpieza tras actualizar, el árbol de comandos, código de salida, reinicio tras actualizar
├── Earshot.Cli.csproj         ← earshot.exe: single-file, trimming, ReadyToRun, el SKILL.md incrustado
└── Commands/
    ├── RunCommand.cs          ← "earshot" / "run": panel, --background (grabador con icono junto al reloj), --foreground
    ├── StopCommand.cs         ← "stop": avisa al grabador y espera hasta 15 s
    ├── ControlCommands.cs     ← "pause", "resume", "skip": las acciones del menú del icono para scripts
    ├── RecordCommand.cs       ← "record": grabar ahora (Enter / --seconds) y luego transcribir
    ├── TranscribeCommand.cs   ← "transcribe": un archivo de audio existente, tramo y diarización opcionales
    ├── RetryCommand.cs        ← "retry": las reuniones fallidas otra vez, a través del grabador o aquí
    ├── StatusCommand.cs       ← "status": ajustes, sesiones pendientes, transcripciones recientes
    ├── ConfigCommands.cs      ← "config" (asistente), "config show", "config set", "config path"
    ├── FolderMove.cs          ← flujo compartido de "models move" y "recordings move"
    ├── ModelsCommands.cs      ← "models list", "models download", "models move"
    ├── RecordingsCommands.cs  ← "recordings move", "recordings export"
    ├── DevicesCommand.cs      ← "devices": micrófonos y altavoces
    ├── StartupCommands.cs     ← "startup enable | disable | status" (clave Run de HKCU)
    ├── UpdateCommand.cs       ← "update [--check]": GitHub Releases, autosustitución
    ├── ConnectCommand.cs      ← "connect claude | codex | all [--remove]": los agentes buscan en las reuniones por MCP
    ├── CleanupCommand.cs      ← "cleanup [--dry-run] [--days N]": la política de retención a mano
    ├── SearchCommands.cs      ← "search" (con resaltado) y "mcp" (servidor MCP por stdio)
    ├── VoicesCommands.cs      ← "voices list | add | remove": personas identificadas por la voz
    ├── VocabularyCommands.cs  ← "vocabulary list | add | remove": términos que Whisper debe escribir exactamente
    ├── GpuCommands.cs         ← "gpu status | install | remove": el runtime opcional de CUDA
    ├── DetailsCommands.cs     ← "details models | download | run | key": detalles de las reuniones (LLM local o API)
    ├── TasksCommands.cs       ← "tasks replay": la detección de tareas probada en una reunión grabada, como si fuera en vivo
    └── SkillCommand.cs        ← "skill install": escribe la skill analyze-meeting incrustada para agentes de código; "skill remove": la quita
```

Piezas fuera de la carpeta que participan en la misma función:

| Pieza | Papel aquí |
|---|---|
| [`Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | El único lugar que imprime `✓ ✗ • !`, carga una configuración válida, descarga los modelos que faltan, construye barras de progreso y ámbitos de Ctrl+C. Ver [cli-background-and-tray.md](cli-background-and-tray.md#ui). |
| [`Infrastructure/CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs) | Convierte Ctrl+C en un `CancellationToken` para los comandos largos. |
| [`Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs), [`RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | `Program.cs` los lee alrededor de una autoactualización. |
| [`Background/BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), [`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Los usa `RunCommand`. |
| [`Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Lo inician `run` y `record`. Ver [cli-screenshots.md](cli-screenshots.md). |
| [`Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | El atajo de tareas (`TaskDetection.Hotkey`), que `run` inicia solo mientras la detección de tareas está activada. Ver [atajos globales](../08-concepts/global-hotkeys.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | El acompañante del motor que crea `run`, y la reproducción detrás de `tasks replay`. Ver [core-task-detection.md](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | Una reunión grabada reproducida como la reunión que se graba, solo en una copia de prueba (`EARSHOT_REPLAY`). |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | El lock de grabador único y las señales stop/retry/pause/skip. Ver [core-platform.md](core-platform.md). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`, cómo ven al grabador los demás procesos. |
| [`Core/Configuration/ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs), `ConfigValidator`, `ConfigPath`, `LiveConfig` | Ajustes que leen y escriben casi todos los comandos. Ver [core-configuration.md](core-configuration.md). |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Spectre.Console y Spectre.Console.Cli `0.57.2`. |
| [`tests/Earshot.Tests/Cli/*`](../../../../tests/Earshot.Tests/Cli), [`Support/CliRunner.cs`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) | Pruebas, algunas de las cuales ejecutan el `earshot.exe` real en una carpeta propia. |

## Para qué sirve

`earshot.exe` es el programa que hace el trabajo de verdad: graba, transcribe y además responde a unos 40 comandos
pequeños (`earshot status`, `earshot config set ...`, `earshot skip`...). La app Earshot (`earshot-app.exe`) es solo
una ventana sobre el mismo grabador.

Así que este módulo tiene dos tareas:

1. **Interpretar la línea de comandos** en "qué comando, con qué opciones", comprobar la entrada, ejecutar el comando
   y convertir el resultado en un *código de salida* (0 = funcionó, 1 = no funcionó) que los scripts pueden comprobar.
2. **Alojar al grabador.** El comando por defecto, `run`, inicia el grabador de larga duración (detección, grabación,
   transcripción, actualizaciones, retención) en una de tres formas: invisible con un icono junto al reloj, dentro de
   la consola, o como un panel que solo *muestra* un grabador que funciona en otro proceso.

Todos los demás comandos son cortos: leen `config.json`, llaman a una clase de `Earshot.Core`, imprimen unas pocas
líneas y salen. Los comandos que afectan al grabador en marcha nunca lo llaman directamente: le envían una *señal* a
través de un evento con nombre del kernel (`EngineControl`), porque el grabador es otro proceso.

> 📖 **Desde cero:** [Apps de consola con Spectre](../02-fundamentals/09-console-apps-with-spectre.md),
> [Consola y terminal](../08-concepts/console-and-terminal.md), [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md),
> [Comunicación entre procesos](../08-concepts/inter-process-communication.md) y
> [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md).

## El recorrido de un comando

```mermaid
flowchart TD
    A["earshot.exe args"] --> B["Program.cs: UTF-8, QuickEdit desactivado, título, Log.Prune"]
    B --> C{"¿--after-update pid?"}
    C -- sí --> D["CleanUpAfterUpdate(pid)"]
    C -- no --> E["CleanUpOldVersion()"]
    D --> F["CommandApp.RunAsync(args)"]
    E --> F
    F --> G{"interpretar (estricto)"}
    G -- "opción desconocida" --> X["CommandParseException → mensaje ✗, salida 1"]
    G --> H["Settings.Validate()"]
    H -- "Error(...)" --> Y["CommandRuntimeException → mensaje ✗, salida 1"]
    H --> I["Command.Execute / ExecuteAsync"]
    I -- "devuelve 0 / 1" --> J["finally: EngineControl.Release()"]
    I -- "otra excepción" --> Z["Log.Error + mensaje ✗, salida 1"]
    J --> K{"¿RestartRequest.Pending?"}
    K -- sí --> L["Instalar actualización, reiniciar con los mismos args"]
    K -- no --> M["devolver código de salida"]
    L --> M
```

Y las tres formas de `run`:

```mermaid
flowchart TD
    R["earshot run ..."] --> Q{"¿--background / --minimized?"}
    Q -- sí --> Q1{"¿EARSHOT_BACKGROUND=1?"}
    Q1 -- sí --> T["RunEngineAsync(Tray): grabador + icono junto al reloj"]
    Q1 -- no --> Q2{"¿grabador en marcha en otro lugar?"}
    Q2 -- sí --> OK["salida 0"]
    Q2 -- no --> BG["BackgroundMode.Start(): copia oculta, salir"]
    Q -- no --> F{"¿--foreground o no interactivo?"}
    F -- sí --> LC["RunEngineAsync(LiveConsole o Console)"]
    F -- no --> D1["asistente si no hay config, modelos, iniciar grabador en segundo plano"]
    D1 --> D2{"¿DashboardWindow.TryClaim?"}
    D2 -- no --> D3["la otra ventana pasa al frente, salida 0"]
    D2 -- sí --> D4["DashboardAsync: dibujar status.json dos veces por segundo"]
```

## Program

[`Program.cs`](../../../../src/Earshot.Cli/Program.cs) usa las *top-level statements* de C#: no hay un método `Main`
escrito, lo genera el compilador. Se ejecuta para **todos** los comandos, así que todo lo que hay aquí debe ser barato.

### Preparación de la consola (líneas 12–15)

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
Log.Prune();
```

| Línea | Qué y por qué |
|---|---|
| `OutputEncoding = UTF8 (no BOM)` | La salida contiene `✓ ✗ • ● ━ █` y texto en portugués. Sin UTF-8, la antigua página de códigos de la consola (a menudo 850 o 437) imprimiría `?`. `false` significa "sin marca de orden de bytes" (BOM), así que la salida redirigida (`earshot status > file.txt`) no empieza con tres bytes invisibles. |
| `DisableQuickEdit()` | En la consola clásica, hacer clic en la ventana entra en el modo de selección "QuickEdit", que **congela todas las escrituras** en la consola hasta que se pulsa una tecla. El panel dejaría de actualizarse. Ver [ConsoleWindow](cli-background-and-tray.md#consolewindow). |
| `Console.Title` | El título de la ventana muestra la versión; el panel lo cambia después a `● REC 12:34 - Earshot` mientras graba. |
| `Log.Prune()` | Borra los archivos de log de más de 14 días (`keepDays = 14` en `Log.Prune`). Se hace en cada arranque, así que incluso un equipo que solo ejecuta `earshot status` mantiene pequeña su carpeta de logs. |

### Limpieza tras una autoactualización (líneas 17–27)

```csharp
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}
```

Cuando el grabador instala una actualización, inicia el ejecutable **nuevo** con los mismos argumentos más
`--after-update <pid>` (ver `UpdateService.Restart` en [core-updates.md](core-updates.md)). `AfterUpdate.Strip` quita
esos dos tokens para que Spectre nunca los vea (la interpretación estricta rechazaría una opción desconocida) y
devuelve el id del proceso viejo. El nuevo proceso espera entonces a que el viejo termine y borra el archivo
`earshot.exe.old` que dejó el intercambio. En un arranque normal igualmente intenta borrar los restos
(`CleanUpOldVersion`), porque una limpieza anterior pudo fallar mientras el archivo viejo estaba en uso.

### El árbol de comandos (líneas 29–192)

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    config.SetApplicationVersion(AppInfo.Version);
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    config.SetExceptionHandler((ex, _) =>
    {
        // ... (shown below)
    });

    config.AddCommand<RunCommand>("run")
        .WithDescription("Record + transcribe meetings automatically in the background (tray icon) and show the dashboard (default).")
        .WithExample("run")
        // ...
    config.AddBranch("config", branch =>
    {
        branch.SetDescription("Show or change the configuration.");
        branch.SetDefaultCommand<ConfigWizardCommand>();
        branch.AddCommand<ConfigWizardCommand>("wizard").WithDescription("Interactive setup (default).");
        // ...
    });
    // ...
});
```

- `SetDefaultCommand<RunCommand>()`: `earshot` sin argumentos ejecuta `run`. Es lo que hacen el acceso directo del
  menú Inicio y un doble clic.
- `AddCommand<T>("name")` registra un comando hoja; `AddBranch("name", ...)` un grupo (`config`, `voices`, `models`,
  `recordings`, `startup`, `skill`, `vocabulary`, `gpu`, `details`, `tasks`). La mayoría de las ramas tiene su propio
  comando por defecto, así que `earshot config` es el asistente, `earshot voices` lista las voces, `earshot gpu`
  muestra el estado de la GPU y `earshot skill` instala la skill (`recordings` y `tasks` no tienen).
- `WithDescription` y `WithExample` solo alimentan la ayuda generada (`earshot --help`, `earshot models --help`).
- `SetApplicationVersion` hace que `earshot --version` imprima `AppInfo.Version`.

La lista completa de comandos, ramas y sus valores por defecto:

| Comando | Clase | Por defecto de |
|---|---|---|
| `run` | `RunCommand` | la app (`earshot`) |
| `stop` | `StopCommand` | |
| `record` | `RecordCommand` | |
| `transcribe` | `TranscribeCommand` | |
| `config wizard / show / set / path` | `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | `config` → wizard |
| `search` | `SearchCommand` | |
| `mcp` | `McpCommand` | |
| `voices list / add / remove` | `VoicesListCommand`, `VoicesAddCommand`, `VoicesRemoveCommand` | `voices` → list |
| `devices` | `DevicesCommand` | |
| `models list / download / move` | `ModelsListCommand`, `ModelsDownloadCommand`, `ModelsMoveCommand` | `models` → list |
| `recordings move / export` | `RecordingsMoveCommand`, `RecordingsExportCommand` | (sin valor por defecto) |
| `startup enable / disable / status` | `StartupEnableCommand`, `StartupDisableCommand`, `StartupStatusCommand` | `startup` → status |
| `update` | `UpdateCommand` | |
| `connect` | `ConnectCommand` | |
| `skill install` | `SkillInstallCommand` | `skill` → install |
| `skill remove` | `SkillRemoveCommand` | `skill` → remove |
| `vocabulary list / add / remove` | `VocabularyListCommand`, `VocabularyAddCommand`, `VocabularyRemoveCommand` | `vocabulary` → list |
| `gpu status / install / remove` | `GpuStatusCommand`, `GpuInstallCommand`, `GpuRemoveCommand` | `gpu` → status |
| `details models / download / run / key` | `DetailsModelsCommand`, `DetailsDownloadCommand`, `DetailsRunCommand`, `DetailsKeyCommand` | `details` → models |
| `tasks replay` | `TasksReplayCommand` | (sin valor por defecto) |
| `cleanup` | `CleanupCommand` | |
| `status` | `StatusCommand` | |
| `pause`, `resume`, `skip` | `PauseCommand`, `ResumeCommand`, `SkipCommand` | |
| `retry` | `RetryCommand` | |

### La regla de la opción desconocida (`UseStrictParsing`)

Por defecto, Spectre.Console.Cli no falla ante una opción que no conoce: la aparta en `CommandContext.Remaining` y
ejecuta el comando igualmente. Para la mayoría de los comandos eso es inofensivo. Para `cleanup` no lo era:
`earshot cleanup --dryrun` (una errata de `--dry-run`) ejecutó una limpieza **real** y borró archivos. El commit
`95406e0` ("CLI: an unknown option stops the command instead of being ignored, so 'cleanup --dryrun' no longer
deletes for real") activó `config.UseStrictParsing()`. Ahora el parser lanza una `CommandParseException`
(`Unknown option 'dryrun'`), el manejador de excepciones la imprime y el código de salida es 1. La prueba
`A_mistyped_option_stops_the_command_instead_of_being_ignored` crea una transcripción antigua, ejecuta
`cleanup --dryrun` y comprueba que el archivo sigue existiendo.

> ⚠️ **Cuidado.** La interpretación estricta solo afecta a las *opciones*. Los comandos con un argumento variádico
> (`search <query>`, `vocabulary add <TERMS>`, `details run [transcripts]`) siguen aceptando varias palabras: la misma
> prueba comprueba que `earshot search deploy budget` es una sola consulta de dos palabras.

### El manejador de excepciones y la regla del "✗"

```csharp
config.SetExceptionHandler((ex, _) =>
{
    // Wrong input (an unknown option, a value a command refuses) is the user's to fix, not an error of Earshot's.
    if (ex is not CommandParseException and not CommandRuntimeException)
    {
        Log.Error("Unhandled error.", ex);
        Log.Exception("Unhandled error details:", ex);
    }

    Ui.Error(ex.Message);
    return 1;
});
```

Spectre lo llama para cualquier excepción lanzada al interpretar, validar o ejecutar. Le llegan tres tipos:

| Excepción | Viene de | ¿Se registra en el log? |
|---|---|---|
| `CommandParseException` | El parser: opción desconocida, falta un argumento obligatorio, un valor que no es un `int`... | No |
| `CommandRuntimeException` | Un `Validate()` que devolvió `ValidationResult.Error(...)`, p. ej. `--days must be at least 1.` | No |
| cualquier otra | Un fallo real dentro de un comando (error de E/S, un bug) | Sí, con el stack trace |

Antes del commit `b66799f` ("CLI: wrong input is reported with the same "✗" as every other error, and is no longer
logged as an unhandled error") toda excepción se imprimía como `Error: ...` y se registraba como "Unhandled error",
así que una errata llenaba el log de stack traces. Ahora todo error que ve el usuario empieza con el mismo `✗` que
`Ui.Error` imprime en todas partes, y solo los fallos reales van al log. La prueba
`Wrong_input_is_reported_like_every_other_error` comprueba los dos casos (`cleanup --days 0` y `transcribe` de un
archivo que no existe) y que el antiguo prefijo `Error:` ya no aparece.

### Ejecutar, liberar y reiniciar (líneas 194–217)

```csharp
int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}

if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}

return exitCode;
```

1. `app.RunAsync(arguments)` interpreta y ejecuta un comando y devuelve su `int`. **No se pasa ningún
   `CancellationToken`**, así que el token que recibe cada comando es `CancellationToken.None`. Spectre.Console.Cli
   nunca escucha Ctrl+C por sí mismo (su ensamblado no hace referencia a `Console.CancelKeyPress`); Earshot lo hace con
   [`CtrlCCancellation`](cli-background-and-tray.md#ctrlccancellation).
2. `EngineControl.Release()` en `finally`: los comandos que tomaron el lock del grabador (`run`, `record`, `retry`) lo
   liberan aquí, incluso después de una excepción. Si el proceso muere, Windows libera el mutex de todas formas (ver
   [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md)).
3. `RestartRequest.Pending` solo lo define `RunCommand.UpdateLoopAsync` cuando se descargó una actualización y el
   grabador está inactivo. El intercambio de los ejecutables ocurre **después** de que el comando retornó, así que ya
   no hay ningún archivo de audio abierto. El nuevo proceso recibe los mismos argumentos; un grabador en segundo plano
   (`EARSHOT_BACKGROUND=1`) se reinicia oculto, con esa variable definida otra vez.
4. `return exitCode;` se convierte en el código de salida del proceso (`$LASTEXITCODE` en PowerShell, `%ERRORLEVEL%`
   en cmd).

## Los códigos de salida de un vistazo

Earshot solo usa **0** y **1**. La regla, explicitada por el commit `99cdf06` ("Skip: with Earshot not running it
exits 0 like stop does, since nothing is being recorded"): **0 cuando lo que se pidió ahora se cumple**, aunque no
hubiera nada que hacer; **1 cuando no se cumple**, o la entrada era incorrecta.

| Situación | Salida |
|---|---|
| `stop` / `skip` con Earshot sin ejecutarse ("no se graba nada" se cumple) | 0 |
| `resume` sin estar en pausa, `retry` sin ninguna reunión fallida, `cleanup` con `Retention.Days` y `TaskDetection.KeepDays` ambos en 0 | 0 |
| `run --background` cuando ya hay un grabador en marcha | 0 |
| Un segundo `earshot` cuando ya hay una ventana abierta (esta pasa al frente) | 0 |
| Opción desconocida, `Validate()` fallido, excepción no controlada | 1 |
| Configuración inválida (`Ui.LoadValidConfig` devolvió null) | 1 |
| `stop` cuando el grabador sigue terminando después de 15 s | 1 |
| `skip` sin `--yes` y sin una consola interactiva | 1 |
| `record` / `run --foreground` cuando otro grabador tiene el lock | 1 |
| Ctrl+C durante la transcripción de `record`, `retry` o `details run` | 1 |
| `connect claude` cuando Claude no está en este ordenador, o algún lugar que no se pudo cambiar (`connect all` solo se salta al que no está) | 1 |
| `voices remove` de un nombre desconocido | 1 |

## RunSettings

```csharp
public sealed class RunSettings : CommandSettings
{
    [CommandOption("-b|--background")]
    [Description("Run without a window, as an icon in the notification area (used when starting with Windows).")]
    public bool Background { get; init; }

    [CommandOption("-m|--minimized")]
    [Description("Same as --background (kept for compatibility).")]
    public bool Minimized { get; init; }

    [CommandOption("--foreground")]
    [Description("Record inside this console window instead (closing it stops recording).")]
    public bool Foreground { get; init; }
}
```

Tres flags (una opción `bool` sin `<VALUE>` es un *flag*). `--minimized` es un nombre antiguo de `--background`, que se
conserva para que sigan funcionando las entradas de inicio escritas por versiones tempranas.

## EngineHostMode

```csharp
internal enum EngineHostMode { Tray, Console, LiveConsole }
```

| Valor | Cuándo | Qué se muestra |
|---|---|---|
| `Tray` | `run --background` dentro del proceso oculto | Nada en una consola; un icono junto al reloj. |
| `Console` | `run` con la salida redirigida (no interactivo) | Una línea (`Earshot x running (MicActivity). Press Ctrl+C to stop.`) y luego solo el log. |
| `LiveConsole` | `run --foreground` en una consola real | El panel en vivo, redibujado dos veces por segundo, con "Ctrl+C to stop". |

## RunCommand

[`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) es el comando más grande. Deriva de
`AsyncCommand<RunSettings>`. Estado: dos constantes, un `TimeSpan` y una cola con las últimas líneas del log:

| Miembro | Valor | Propósito |
|---|---|---|
| `EventLines` | 8 | Cuántas líneas recientes del log lleva el estado (y el panel Events del panel). |
| `DashboardHandoverVariable` | `"EARSHOT_DASHBOARD_HANDOVER"` | Se define cuando un panel se reabre a sí mismo como una versión más nueva, para que el nuevo espere a que el viejo suelte. |
| `FirstUpdateCheckDelay` | 1 minuto | La primera comprobación de actualizaciones espera, para no ralentizar el arranque (al iniciar sesión). |
| `_events` | `ConcurrentQueue<LogEntry>` | Se llena desde `Log.Written`, que puede dispararse en cualquier thread; de ahí una cola concurrente. |

### ExecuteAsync: elegir la forma

```csharp
if (settings.Background || settings.Minimized)
{
    if (BackgroundMode.IsBackgroundProcess)
    {
        return await RunEngineAsync(EngineHostMode.Tray, cancellationToken);
    }

    if (EngineControl.IsRunningElsewhere())
    {
        return 0;
    }

    EnsureConfigExists(interactive: false);
    return BackgroundMode.Start() ? 0 : 1;
}
```

`earshot.exe` es un programa de **consola** (`<OutputType>Exe</OutputType>`), así que Windows le da una ventana de
consola siempre que no se inicie desde una. Al iniciar sesión, la entrada `HKCU\...\Run` `"earshot.exe" run --background`
abriría una ventana negra. Por eso `--background` tiene dos pasos:

1. El primer proceso (con ventana de consola) comprueba que no haya ningún grabador en marcha, escribe un
   `config.json` por defecto si no existe (nunca hace preguntas: al iniciar sesión nadie está mirando) e inicia una
   **copia de sí mismo** con `CREATE_NO_WINDOW` y `EARSHOT_BACKGROUND=1`
   ([`BackgroundMode.Start`](cli-background-and-tray.md#backgroundmode)). Después sale, y su ventana desaparece.
2. La copia ve `EARSHOT_BACKGROUND=1` y se convierte en el grabador con icono junto al reloj (`EngineHostMode.Tray`).

```csharp
if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}
```

`--foreground`, o cualquier ejecución en la que la salida no sea una consola interactiva real (un pipe, un envoltorio
de servicio, las pruebas), graba **en este proceso**, "like a classic CLI" (como una CLI clásica).

Todo lo que viene después es el **comportamiento interactivo por defecto**: el panel.

```csharp
EnsureConfigExists(interactive: true);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
{
    Ui.Error("A Whisper model is required. Run 'earshot models download'.");
    return 1;
}
```

En la primerísima ejecución no hay `config.json`: se da la bienvenida al usuario y este pasa por el
[asistente](#configwizardcommand). Después se valida la configuración y el modelo Whisper (alrededor de 1 GB) se
descarga *aquí*, en la ventana, con una barra de progreso y la pregunta "Download it now?". Hacerlo antes de iniciar
el grabador oculto es importante: un proceso oculto no puede preguntar nada, y un grabador sin modelo fallaría en su
primera reunión.

```csharp
if (!EngineControl.IsRunningElsewhere())
{
    Ui.Info("Starting Earshot in the background...");
    if (!BackgroundMode.Start() || !EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20)))
    {
        Ui.Error("Earshot could not start in the background. Try 'earshot run --foreground' and check the logs.");
        return 1;
    }
}
```

El grabador siempre funciona en su propio proceso oculto, nunca en el del panel. `WaitUntilRunning` consulta cada
200 ms (hasta 20 s) hasta que el nuevo proceso tiene el mutex `Local\Earshot.Run`.

```csharp
var handover = Environment.GetEnvironmentVariable(DashboardHandoverVariable) == "1";
if (!DashboardWindow.TryClaim(handover ? TimeSpan.FromSeconds(10) : TimeSpan.Zero))
{
    Ui.Info("Earshot is already open in another window (the Earshot app or a dashboard): it was brought to the front.");
    return 0;
}
```

**Una sola ventana a la vez.** `DashboardWindow.TryClaim` toma un mutex con nombre compartido con la app WPF. Si otra
ventana de Earshot (un panel, o la app) lo tiene, se le pide a esa ventana que pase al frente y este proceso sale con
0. Un panel que se reabre a sí mismo tras una actualización espera hasta 10 s, porque el viejo todavía se está
cerrando. Ver [DashboardWindow](cli-background-and-tray.md#dashboardwindow).

```csharp
var gaveWay = false;
void GiveWay()
{
    gaveWay = true;
    cts.Cancel();
}

DashboardWindow.CloseRequested += GiveWay;
await DashboardAsync(cts.Token);
DashboardWindow.CloseRequested -= GiveWay;
DashboardWindow.Release();
if (gaveWay)
{
    Ui.Info("Earshot is open in its app window. Recording goes on in the background.");
}

return 0;
```

Cuando el usuario abre la app Earshot, la app le envía `Close` al panel; `GiveWay` (llamado en el propio thread del
lock de la ventana) cancela el token, el bucle en vivo termina, el papel se libera y la consola imprime por qué se
detuvo. El grabador no se ve afectado: vive en otro proceso.

### EnsureConfigExists

```csharp
private static void EnsureConfigExists(bool interactive)
{
    var store = new ConfigStore();
    if (store.Exists)
    {
        return;
    }

    if (interactive)
    {
        AnsiConsole.MarkupLine("[bold]Welcome to Earshot![/] Let's configure it first.");
        ConfigWizardCommand.RunWizard(store);
    }

    if (!store.Exists)
    {
        store.Save(EarshotOptions.ForNewInstall());
        Log.Info($"Created default configuration at {store.Path}.");
    }
}
```

El segundo `if` cubre tanto "no interactivo" como "el asistente no guardó" (sus respuestas eran inválidas): en ambos
casos se escribe el punto de partida de una instalación nueva (textos para siempre, audio antiguo borrado), así el grabador siempre tiene un archivo que leer y cuyos cambios vigilar.

### DashboardAsync

```csharp
var footer = "[grey]Earshot keeps running as an icon near the clock: close or minimize this window anytime.\n" +
             "To stop recording: right-click the icon → Exit Earshot, or run 'earshot stop'.[/]";
await ShowLiveAsync(
    AnsiConsole.Console,
    footer,
    () => StatusFile.Read(),
    done: () => cancellationToken.IsCancellationRequested,
    wait: async () =>
    {
        try
        {
            await Task.Delay(500, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
    },
    leave: snapshot =>
    {
        if (snapshot is null || snapshot.IsStale(DateTimeOffset.Now) || !DashboardWindow.IsOutdated(snapshot.Version))
        {
            return false;
        }

        // Earshot was updated and restarted while this window stayed open: reopen as the new version.
        Environment.SetEnvironmentVariable(DashboardHandoverVariable, "1");
        DashboardWindow.ReopenWithNewVersion();
        return true;
    });
```

El panel **lee un archivo**: `%LOCALAPPDATA%\Earshot\status.json`, que el grabador escribe una vez por segundo
(`PublishStatusAsync`, más abajo). Esa es toda la interfaz entre los dos procesos en lo que respecta a la
visualización. Dos veces por segundo (`Task.Delay(500)`) se lee el archivo y se dibuja. La función `leave` comprueba
cada instantánea: cuando el grabador informa una versión más nueva que esta ventana y el `earshot.exe` en disco es esa
versión, la ventana define la variable de relevo (que hereda el proceso hijo), inicia un nuevo `earshot` y sale.

### ShowLiveAsync

```csharp
internal static Task ShowLiveAsync(
    IAnsiConsole console, string footer, Func<StatusSnapshot?> read, Func<bool> done, Func<Task> wait,
    Func<StatusSnapshot?, bool>? leave = null, bool showLast = false, Action<StatusSnapshot?>? shown = null) =>
    console.Live(RenderSnapshot(read(), footer))
        .AutoClear(false)
        .Overflow(VerticalOverflow.Ellipsis)
        .StartAsync(async live =>
        {
            while (!done())
            {
                var snapshot = read();
                if (leave?.Invoke(snapshot) == true)
                {
                    return;
                }

                live.UpdateTarget(RenderSnapshot(snapshot, footer));
                (shown ?? UpdateTitle)(snapshot);
                await wait();
            }

            if (showLast)
            {
                live.UpdateTarget(RenderSnapshot(read(), footer));
            }
        });
```

Un único bucle sirve tanto al panel (lee `status.json`) como a `run --foreground` (lee el motor en memoria). Todo lo
que cambia se pasa como función, y eso es lo que lo hace comprobable (`RunCommandTests` pasa un `read` falso y cuenta
las llamadas).

| Pieza | Significado |
|---|---|
| `console.Live(initial)` | La visualización en vivo de Spectre: dibuja un renderable y puede redibujarlo *en su sitio* moviendo el cursor hacia arriba. El primer fotograma se dibuja a partir de un primer `read()`. |
| `.AutoClear(false)` | Cuando el bucle termina, el último fotograma queda en pantalla (con `true` se borraría). |
| `.Overflow(VerticalOverflow.Ellipsis)` | Si el panel es más alto que la ventana, la parte de abajo se corta con `...` en lugar de desplazarse (una visualización en vivo que se desplaza no puede redibujarse en su sitio). |
| `leave` | Permite a quien llama detenerse en una instantánea **sin dibujarla** (el caso de reabrir). |
| `shown ?? UpdateTitle` | Por defecto, cada estado mostrado actualiza el título de la consola: `● REC 12:34 - Earshot` mientras graba. Las pruebas pasan su propio `shown`. |
| `showLast` | `run --foreground` dibuja el estado final una vez más después de que el motor terminó, para que la última línea en pantalla sea "Stopped" y no un "Recording" desactualizado. |

### RunEngineAsync: el grabador en sí

Este método es el corazón del runtime de Earshot: conecta el motor de Core con sus bucles, sus señales y su interfaz.

```csharp
var liveUi = mode == EngineHostMode.LiveConsole;
if (!EngineControl.TryAcquire())
{
    if (liveUi)
    {
        Ui.Warning("Earshot is already running.");
    }

    return 1;
}
```

**Grabador único.** `TryAcquire` crea el mutex con nombre `Local\Earshot.Run` ya tomado. Si ya existía, hay otro
grabador en marcha y este sale (en silencio cuando no hay consola a la que hablar). Esto es lo que garantiza que una
reunión nunca se grabe dos veces, sea lo que sea lo que inicie Earshot (inicio de sesión, la app, el panel, un
script).

```csharp
EnsureConfigExists(interactive: liveUi);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
var stopped = new ManualResetEventSlim();
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
```

Hay **cuatro formas de detener** el grabador, y todas terminan en el mismo `cts.Cancel()`:

| Disparador | Mecanismo |
|---|---|
| Ctrl+C en la consola | `CtrlCCancellation` (primera pulsación). |
| Cerrar la ventana de consola, cerrar sesión, apagar | `ConsoleWindow.OnClose`: Windows llama al manejador en otro thread; cancela y luego **se bloquea hasta 4 s** en `stopped` para que los archivos WAV queden cerrados antes de que Windows mate el proceso. |
| `earshot stop` (otro proceso), la salida desde la app | `EngineControl.ListenForStop`: un evento con nombre de reinicio automático `Local\Earshot.Stop` que espera el pool de threads. |
| Menú del icono "Exit Earshot" | `TrayActions.Exit` → `cts.Cancel()`. |

```csharp
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: liveUi, cts.Token))
{
    Log.Error("A Whisper model is required but missing.");
    return 1;
}

Log.Written += OnLog;

// Task detection: does nothing unless turned on (TaskDetection.Enabled), and can be turned on and off live.
await using var tasks = new TaskDetector(options);
// A test copy may play a recorded meeting again as the meeting being recorded (EARSHOT_REPLAY): never the real install.
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

Esta es la raíz de composición (composition root): el único lugar donde se eligen las clases concretas de detección,
grabación, transcripción y voces y se le entregan a `RecordingEngine` (ver [core-pipeline.md](core-pipeline.md),
[core-detection.md](core-detection.md), [core-audio.md](core-audio.md), [core-transcription.md](core-transcription.md)).
El grabador y el transcriptor se pasan como **fábricas** (`() => new ...`), así el motor crea uno nuevo por reunión y
el arnés de pruebas puede pasar falsos.

- **El detector de tareas se crea siempre**, incluso con la detección de tareas desactivada: lee
  `options.TaskDetection` en cada llamada, así que activarla en la app se aplica sin reiniciar. Se convierte en el
  `Companion` del motor; el motor nunca lo espera y registra en el log lo que lance. `await using` detiene su modelo
  cuando el grabador termina. Ver [core-task-detection.md](core-task-detection.md).
- **`ReplayRecording.FromEnvironment()`** devuelve null salvo que `EARSHOT_HOME` y `EARSHOT_REPLAY` estén ambas
  definidas. Entonces el mismo objeto sustituye a la detección del micrófono, al grabador y al título de la ventana,
  para que una reunión grabada se reproduzca como una en vivo (`EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES`). La
  instalación real nunca pasa por ese camino.

```csharp
StatusSnapshot Snapshot() => StatusSnapshot.From(engine.Status, options, _events.ToArray(), DateTimeOffset.Now, TasksStatus(tasks), availableUpdate);

var reloader = new ConfigReloader(new ConfigStore(), options);
var reloadTask = reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token);
var engineTask = engine.RunAsync(cts.Token);
var updateTask = UpdateLoopAsync(options, engine, version => availableUpdate = version, cts);
var retentionTask = RetentionLoopAsync(options, cts.Token);
var statusTask = PublishStatusAsync(Snapshot, engineTask);
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

Cinco bucles concurrentes, todos terminados por el mismo token:

| Tarea | Periodo | Trabajo |
|---|---|---|
| `reloadTask` | 2 s | `ConfigReloader` comprueba la marca de tiempo de `config.json` y aplica en vivo un cambio válido (`vocabulary add`, `config set`, la app). |
| `engineTask` | — | Detección → grabación → cola → transcripción. Termina cuando se cancela y la grabación actual queda cerrada. |
| `updateTask` | 1 min, luego `Updates.CheckIntervalHours` | Busca una release nueva. Con `AutoInstall` activado, la descarga, espera a estar inactivo y pide un reinicio; desactivado, publica la versión en `status.json` para el banner de la app. |
| `retentionTask` | al arrancar, luego cada 1 h | Borra los datos más antiguos que `Retention.Days`, y las listas de tareas más antiguas que `TaskDetection.KeepDays`. |
| `statusTask` | 1 s | Escribe `status.json` hasta que la tarea del motor termina. |

Y tres señales más desde otros procesos: `Retry` (`earshot retry`, la app), `Pause` (`earshot pause/resume` cambió el
archivo de pausa: volver a leerlo) y `Skip` (`earshot skip`: descartar la reunión que se está grabando).

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
trayIcon?.Start();
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, engine.SaveScreenshot, trayIcon is null ? null : trayIcon.ShowWarning);
```

- El icono junto al reloj solo existe en modo `Tray`. Lee el mismo `status.json` que lee el panel (una única fuente de
  verdad para "qué está haciendo el grabador"), y lee `Output.Notifications` **a través de una lambda**, así que
  desactivar las notificaciones en `config.json` se aplica al instante.
- El atajo de capturas funciona en todos los modos; sus avisos de fallo van al globo junto al reloj cuando hay icono,
  y a ningún sitio en caso contrario (el destello del contorno y el tono igualmente lo indican). Ver
  [cli-screenshots.md](cli-screenshots.md).
- `using var` libera ambos cuando el método termina, lo que termina sus bucles de mensajes.

Después vienen el atajo de tareas y los globos de tareas:

```csharp
GlobalHotkey? taskHotkey = null;
string? taskKeys = null;
void UpdateTaskHotkey()
{
    var keys = options.TaskDetection.Enabled ? options.TaskDetection.Hotkey : null;
    if (keys == taskKeys)
    {
        return;
    }

    taskHotkey?.Dispose();
    taskKeys = keys;
    taskHotkey = GlobalHotkey.Start(keys, "task", () => MarkTask(tasks, trayIcon), trayIcon is null ? null : trayIcon.ShowWarning);
}

UpdateTaskHotkey();
reloader.Applied += _ => UpdateTaskHotkey();
tasks.Found += (_, task) =>
{
    if (options.TaskDetection.Notify == "each")
    {
        trayIcon?.ShowForPage("Task detected" + (task.At.Length > 0 ? $" ({task.At})" : ""), task.Title, "tasks");
    }
};
tasks.Finished += (file, _) =>
{
    var open = file.Tasks.Count(t => t.State == TaskState.New);
    if (options.TaskDetection.Notify != "off" && open > 0)
    {
        trayIcon?.ShowForPage("Tasks from the meeting", $"{open} task(s) detected in {file.Title ?? file.App}, waiting for you.", "tasks");
    }
};
```

- **El atajo de tareas sigue los ajustes en vivo.** A diferencia de `Screenshots.*` (solo tras reiniciar),
  `UpdateTaskHotkey` se ejecuta al arrancar y después de cada recarga aplicada (`ConfigReloader.Applied`). Registra
  `TaskDetection.Hotkey` (`Shift+Win+K` por defecto) solo mientras `TaskDetection.Enabled` es true; cuando las teclas
  cambian, libera el `GlobalHotkey` anterior e inicia uno nuevo; un valor vacío o inválido no registra nada. El bloque
  `finally` libera el último.
- **`MarkTask`** llama a `TaskDetector.MarkHere()`. Con una reunión seguida muestra "Task marked" ("Earshot will
  read what was said just before 12:34."); sin ninguna, el globo de advertencia "Task not marked" ("No meeting is being
  followed by task detection right now.").
- **Globos según `TaskDetection.Notify`**: `each` (por defecto) muestra "Task detected (12:34)" con el título de la
  tarea cada vez que se encuentra una, y el recuento al final de la reunión; `quiet` muestra solo "Tasks from the
  meeting" cuando la lista de tareas se guarda junto a la transcripción, y solo si alguna sigue *New*; `off` no
  muestra ninguno. Todo globo de tarea es `ShowForPage(..., "tasks")`: un clic abre la app en su página Tareas (ver
  [cli-background-and-tray.md](cli-background-and-tray.md#notify-showwarning-showforpage-y-openballoontarget)). Sin
  icono junto al reloj (`trayIcon` null) no se muestra nada.
- **`TasksStatus(tasks)`** pone `TaskDetector.Status()` en cada snapshot (`status.json` → `Tasks`: solo recuentos y
  rutas). Si lanza, el snapshot se escribe sin eso y una línea de Debug dice por qué.

```csharp
try
{
    if (liveUi)
    {
        const string footer = "[grey]Ctrl+C to stop. Closing the window also stops safely.[/]";
        await ShowLiveAsync(AnsiConsole.Console, footer, Snapshot,
            done: () => engineTask.IsCompleted,
            wait: () => Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None)),
            showLast: true);
    }
    else if (mode == EngineHostMode.Console)
    {
        AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
    }

    await engineTask;
    await updateTask;
    await retentionTask;
    await statusTask;
    await reloadTask;
}
finally
{
    taskHotkey?.Dispose();
    Log.Written -= OnLog;
    StatusFile.Delete();
    stopped.Set();
}

return 0;
```

- En modo `LiveConsole` el bucle lee el motor **en memoria** (`Snapshot`), no el archivo, y su `wait` se despierta
  antes cuando la tarea del motor termina (`Task.WhenAny`).
- Las tareas se esperan una por una; cada una termina rápido en cuanto se cancela el token.
- `finally`: borrar `status.json` es la forma en que los demás procesos se enteran de que el grabador ya no está (el
  panel muestra entonces "Earshot is not running."). `stopped.Set()` libera el manejador de cierre que está
  bloqueando el apagado de Windows.

### PublishStatusAsync

```csharp
while (!engineTask.IsCompleted)
{
    try
    {
        StatusFile.Write(snapshot());
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // Transient (e.g. a reader has the file open); try again next second.
    }

    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

`StatusFile.Write` escribe de forma atómica (archivo temporal + renombrado, ver
[escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md)). Un lector que tenga el archivo abierto en ese
instante puede hacer fallar el renombrado; ya lo hará el siguiente segundo. Los lectores tratan una instantánea de más
de 5 s (`StatusSnapshot.StaleAfter`) como "no está en marcha", lo que cubre un grabador al que mataron antes de que
pudiera borrar el archivo.

### OnLog, UpdateTitle, RenderSnapshot

| Método | Qué hace |
|---|---|
| `OnLog(LogEntry)` | Añade la entrada a `_events` y descarta las más antiguas hasta que quedan 8. La instantánea las copia, así que el panel y la app muestran las últimas 8 líneas del log. |
| `UpdateTitle(StatusSnapshot?)` | Título de la consola: `● REC 12:34 - Earshot` mientras graba, `Earshot <version>` en otro caso. |
| `RenderSnapshot(status, footer)` | `Dashboard.Render(status, footer, DateTimeOffset.Now)` (ver [Dashboard](cli-background-and-tray.md#dashboard)). |

### RetentionLoopAsync

Ejecuta `RetentionService.Run(options, now)` en un thread del pool (`Task.Run`: toca el disco) cuando
`Retention.Days > 0` o `TaskDetection.KeepDays > 0`, y luego espera una hora. Lee ambos ajustes en cada vuelta, así
que un cambio en vivo se aplica en la vuelta siguiente. Los errores de E/S se registran como advertencias y no detienen el
bucle. Ver [core-retention.md](core-retention.md).

### UpdateLoopAsync

```csharp
var updater = new UpdateService();
if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
{
    return;
}

await Task.Delay(FirstUpdateCheckDelay, cts.Token);
while (!cts.IsCancellationRequested)
{
    try
    {
        var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
        publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
        if (update is not null)
        {
            Log.Info($"Version {update.Version} is available.");
            if (options.Updates.AutoInstall)
            {
                var file = await updater.DownloadAsync(update, null, cts.Token);
                while (engine.IsBusy)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                }

                Log.Info($"Restarting to install {update.Version}.");
                RestartRequest.Pending = new RestartRequest(file);
                await cts.CancelAsync();
                return;
            }
        }
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
    {
        Log.Warning($"Update check failed: {ex.Message}");
    }

    await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
}
```

- No hay ninguna comprobación cuando las actualizaciones están desactivadas, cuando se ejecuta desde el código fuente
  (`CanSelfUpdate` es false con `dotnet run`) o cuando no se puede interpretar la versión.
- Con `AutoInstall` desactivado, la versión solo va a `status.json` (`publish`), y la app la ofrece en un banner.
- La descarga ocurre mientras se graba; la **instalación** espera hasta que `engine.IsBusy` sea false (nada grabándose,
  nada transcribiéndose), comprobado cada 10 s.
- Aquí no se intercambia el ejecutable. Se anota el deseo (`RestartRequest.Pending`) y se cancela todo el grabador
  **como si el usuario lo hubiera detenido**, así el cierre normal termina todo. Después `Program.cs` instala y
  reinicia (ver [más arriba](#ejecutar-liberar-y-reiniciar-líneas-194217)).
- Los errores de red y de interpretación se registran en el log y se reintentan en el siguiente intervalo.
  `Updates.*` es una sección que solo se aplica al reiniciar (ver [core-configuration.md](core-configuration.md)).

## StopCommand

```csharp
public sealed class StopCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!EngineControl.IsRunningElsewhere() || !EngineControl.RequestStop())
        {
            Ui.Info("Earshot is not running.");
            return 0;
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (EngineControl.IsRunningElsewhere() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(250);
        }

        if (EngineControl.IsRunningElsewhere())
        {
            Ui.Warning("Earshot is still finishing; it will stop in a moment.");
            return 1;
        }

        Ui.Success("Earshot stopped.");
        return 0;
    }
}
```

`EmptyCommandSettings` es la clase de ajustes de Spectre para un comando sin argumentos. `RequestStop` abre el evento
con nombre `Local\Earshot.Stop` y lo activa; devuelve false cuando el evento no existe (ningún grabador escuchando).
Después el comando consulta el mutex del grabador cada 250 ms durante hasta 15 s. Detenerse tarda un momento porque
la grabación actual se cierra (la reunión se transcribe en el siguiente arranque, ver el comentario de la clase).
Salir con 1 solo significa "no se detuvo *todavía*".

## PauseSettings y PauseCommand

```csharp
[CommandOption("-m|--minutes <MINUTES>")]
public int Minutes { get; init; } = 60;

public override ValidationResult Validate() =>
    Minutes is < 1 or > 7 * 24 * 60 ? ValidationResult.Error("--minutes must be between 1 and 10080 (a week).") : ValidationResult.Success();
```

```csharp
var until = DateTimeOffset.Now.AddMinutes(settings.Minutes);
PauseState.Write(EarshotPaths.LocalDir, until);
if (EngineControl.IsRunningElsewhere() && EngineControl.RequestPauseReload())
{
    Ui.Success($"Recording paused until {until:HH:mm}. The current meeting (if any) stops here and is transcribed. 'earshot resume' ends the pause.");
}
else
{
    Ui.Success($"Recording will stay paused until {until:HH:mm} when Earshot starts. 'earshot resume' ends the pause.");
}
return 0;
```

La pausa es **primero un archivo** (`PauseState`, en `%LOCALAPPDATA%\Earshot`) y después una señal. Escribir primero
el archivo significa que la pausa sobrevive a los reinicios y funciona incluso cuando Earshot no está en marcha; el
evento `Pause` solo le dice a un grabador en marcha que vuelva a leer el archivo (`engine.ApplySavedPause`). Siempre
sale con 0.

## ResumeCommand

Lee el archivo de pausa para saber si había una pausa activa (`until > now`), lo borra, avisa a un grabador en marcha
y dice "Recording resumed." o "Recording was not paused." (ambos salen con 0).

## SkipSettings y SkipCommand

```csharp
var status = StatusFile.Read();
if (!EngineControl.IsRunningElsewhere() || status is null || status.IsStale(DateTimeOffset.Now))
{
    Ui.Info("Earshot is not running.");
    return 0; // nothing is being recorded, as with "stop" when nothing runs
}

if (status.State != EngineState.Recording)
{
    Ui.Info("No meeting is being recorded.");
    return 0;
}

var meeting = $"{status.CurrentApp}, {Durations.Short(status.RecordingElapsed)}";
if (!settings.Yes)
{
    if (!Ui.Interactive)
    {
        Ui.Error("Add --yes to confirm deleting the meeting being recorded.");
        return 1;
    }

    if (!AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) and delete what was recorded?", defaultValue: false))
    {
        return 0;
    }
}

EngineControl.RequestSkip();
Ui.Success($"The meeting ({meeting}) was not kept. Earshot records again when the next meeting starts.");
return 0;
```

- Lee `status.json` para saber *qué* se está grabando (`ms-teams, 12:34`), así la pregunta es concreta.
- **Es destructivo, así que pide confirmación.** `AnsiConsole.Confirm(..., defaultValue: false)` muestra `[y/N]`:
  pulsar Enter responde *no*. Un script debe pasar `--yes`; sin él y sin consola, el comando se niega con salida 1 en
  lugar de quedarse colgado en una pregunta que nadie puede responder.
- `Markup.Escape(meeting)`: el nombre de la app viene de fuera (un nombre de proceso); un `[` en él se leería si no
  como markup de Spectre (ver [escapado de markup](../02-fundamentals/09-console-apps-with-spectre.md#markup-y-escape)).
- El commit `99cdf06` cambió el caso "no está en marcha" de salida 1 a salida 0, para coincidir con `stop`.

## RecordSettings y RecordCommand

| Opción | Tipo | Por defecto | Validación |
|---|---|---|---|
| `-l, --label <LABEL>` | string | `"manual"` | — (se usa en el nombre del archivo) |
| `-s, --seconds <SECONDS>` | int? | ninguno | `Seconds is <= 0` → "--seconds must be positive." |
| `--no-transcribe` | flag | false | — |

`record` es el grabador manual (una reunión presencial, una prueba). Funciona en primer plano en esta consola.

```csharp
// Same single-instance lock as "run": two recorders would capture the same meeting twice.
if (!EngineControl.TryAcquire())
{
    Ui.Warning("Earshot is already running and records meetings automatically. Close it to record manually.");
    return 1;
}
```

Después: cargar la configuración (1 si es inválida), abrir un ámbito de Ctrl+C, asegurar los modelos (salvo con
`--no-transcribe` o con la transcripción desactivada), crear una carpeta de sesión (`SessionStore.Create(label, now)`)
e iniciar un `DualTrackRecorder` en ella. Si el grabador no puede arrancar (no hay micrófono...), la sesión vacía se
borra y el comando sale con 1.

```csharp
var gate = new Lock();
var recording = true;
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, (png, window) =>
{
    lock (gate)
    {
        return recording ? store.AddScreenshot(session, options.Output, recorder.Elapsed, png, window) : null;
    }
}, notify: null);
```

El atajo de capturas también funciona aquí. El sink se ejecuta en un thread del pool; `gate` y `recording` se aseguran
de que una captura que llega *mientras* la grabación se detiene se rechace (devuelve null → contorno rojo) en lugar de
escribirse en una sesión que se está cerrando.

```csharp
var stopOnEnter = Ui.Interactive
    ? Task.Run(() => Console.ReadLine(), CancellationToken.None)
    : Task.Delay(Timeout.Infinite, cts.Token);
var limit = settings.Seconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

bool KeepRecording() => !cts.IsCancellationRequested && !stopOnEnter.IsCompleted && (limit is null || recorder.Elapsed < limit);
```

Tres formas de detenerse, combinadas en una función local: Ctrl+C, Enter (un `ReadLine` bloqueante en un thread del
pool, para que el bucle de interfaz siga funcionando) o el límite de `--seconds`. Sin consola, el "Enter" se sustituye
por una tarea que nunca termina.

La rama interactiva dibuja una visualización en vivo de una línea cada 200 ms: `● REC 00:42  Me ████░░░░  Others ██░░░░░░`
con "Press Enter to stop." (`Ui.Meter` dibuja las barras de nivel). La rama no interactiva imprime una línea y
consulta periódicamente.

```csharp
    lock (gate)
    {
        recording = false;
    }

    recorder.Stop();
}

// The recording's Ctrl+C is spent (or was never pressed): the next press stops the transcription below.
cts.Dispose();
```

**¿Por qué liberar `cts` aquí, explícitamente, antes de que lo haga el `using`?** Puede haber varios ámbitos de Ctrl+C
abiertos a la vez ([CtrlCCancellation](cli-background-and-tray.md#ctrlccancellation)), y un ámbito liberado "devuelve
la tecla". El ámbito de la grabación ya no sirve una vez que la grabación se detiene; liberarlo enseguida deja la
tecla al ámbito que sigue en uso, el de la transcripción. El commit `5ad55f3` ("Record: Ctrl+C during the
transcription stops it and keeps the audio, instead of being swallowed by the recording's spent handler") introdujo
esto: "A Ctrl+C scope now gives the key back when it is disposed, so the first press goes to the scope still in use."

```csharp
session.EndedAt = DateTimeOffset.Now;
session.Status = SessionStatus.Pending;
store.Save(session);
Ui.Success($"Recorded {Durations.Short(session.Duration)}.");

if (settings.NoTranscribe)
{
    Ui.Info($"Audio kept in {session.Directory}. 'earshot run' will transcribe it.");
    return 0;
}
```

La sesión se guarda como `Pending` **antes** de transcribir: si algo sale mal a partir de aquí, el siguiente
`earshot run` la encuentra y la transcribe (seguridad ante caídas por diseño).

```csharp
var transcriber = SessionTranscriber.For(options, store);
string? path = null;
using var transcribing = Ui.CancelOnCtrlC(cancellationToken);
try
{
    await Ui.TaskProgress()
        .StartAsync(async progressContext =>
        {
            var task = progressContext.AddTask("Transcribing", maxValue: 1);
            var report = new InlineProgress<TranscriptionProgress>(p =>
            {
                task.Description = TranscriptionProgress.Describe(p.Phase);
                task.Value = p.Overall;
            });
            path = await transcriber.TranscribeAsync(session, writeWhenEmpty: true, report, transcribing.Token);
            task.Value = 1;
        });
}
catch (OperationCanceledException) when (transcribing.IsCancellationRequested)
{
    Ui.Warning($"Transcription stopped. Audio kept in {session.Directory}; 'earshot run' will transcribe it.");
    return 1;
}
```

- Un nuevo ámbito de Ctrl+C para la transcripción.
- `InlineProgress<T>` (Core) llama a la lambda **de forma síncrona** en el thread que informa, a diferencia del
  `Progress<T>` de .NET, que publica en un contexto capturado; la tarea de progreso de Spectre es thread-safe, así que
  esto está bien y mantiene la barra al día.
- `writeWhenEmpty: true`: una grabación manual siempre recibe un archivo de transcripción, incluso "No speech
  detected" (el usuario lo pidió explícitamente).
- `catch ... when (transcribing.IsCancellationRequested)`: un filtro de excepciones. Solo una cancelación causada por
  *nuestro* Ctrl+C se convierte en un mensaje amable; cualquier otra `OperationCanceledException` va al manejador
  global.

## TranscribeSettings y TranscribeCommand

| Opción | Significado | Validación |
|---|---|---|
| `<FILE>` (argumento 0) | Archivo de audio (wav, mp3, m4a...) | Debe existir: `File not found: ...` |
| `--language <CODE>` | Sustituye `Transcription.Language` en esta ejecución | — |
| `--speaker <LABEL>` | Etiqueta de cada línea (por defecto: `Output.OthersLabel`) | — |
| `--model <NAME>` | Sustituye el modelo del catálogo (y vacía `Model.Path`) | — |
| `--print` | También imprime la transcripción | — |
| `--diarize` | Distinguir a las personas que hablan | — |
| `--speakers <COUNT>` | Número esperado; implica `--diarize` | 1–20 |
| `--from <TIME>`, `--to <TIME>` | Solo un tramo: `754`, `12:34` o `1:02:34` | `TranscriptWriter.TryParseTime`; `--to` después de `--from` |
| `--no-save` | Solo imprimir, no escribir ningún archivo | — |

`Validate()` se ejecuta **antes** de `ExecuteAsync`, así que un archivo que falta o un tiempo incorrecto se rechazan
con salida 1 antes de cargar ningún modelo. Las sustituciones solo cambian las `options` en memoria; `config.json`
nunca se escribe.

La ejecución, paso a paso:

1. **Convertir si hace falta.** `WavFile.IsWhisperFormat(input)` comprueba si es PCM mono de 16 kHz. Cualquier otra
   cosa se convierte a `%TEMP%\earshot-<guid>.wav` con un spinner (`AnsiConsole.Status()`). Ver
   [core-audio.md](core-audio.md) y [Formato de archivo WAV](../08-concepts/wav-file-format.md).
2. **Recortar un tramo** cuando se indican `--from`/`--to`: `WavFile.WriteClip(wav, clip, from, to)` escribe otro
   archivo temporal y devuelve el **desplazamiento** del recorte, que se vuelve a sumar a cada marca de tiempo después
   (`s with { Start = s.Start + offset, ... }`). Así es como `--from 12:20` imprime `[00:12:31]`, el tiempo en la
   grabación *completa*, del que depende la skill para agentes.
3. **Transcribir** con un `WhisperTranscriber` y una barra de progreso. La descripción de la tarea es
   `Markup.Escape(Path.GetFileName(input))` porque un nombre de archivo como `call [final].m4a` rompería el markup.
4. **Diarizar** (opcional): `SherpaSpeakerDiarizer` da los turnos de habla; si se enseñaron voces, un
   `SherpaVoiceEmbedder` y `SpeakerRecognizer` sustituyen "Speaker 2" por un nombre; `SpeakerAssigner` etiqueta los
   segmentos. Ver [core-diarization.md](core-diarization.md).
5. **Unir y describir**: `TranscriptMerger.Merge(segments, 2 s)` une en párrafos las líneas cercanas de la misma
   persona; `TranscriptMetadata` usa el nombre del archivo (saneado), su hora de última escritura como inicio, la
   duración del audio, el idioma resuelto y el runtime usado (CPU, Vulkan, CUDA...).
6. **Salida**: `RenderText` a la consola con `--print` o `--no-save`; `TranscriptWriter.Write` a la carpeta de
   transcripciones salvo con `--no-save`.
7. `finally`: los archivos temporales se borran pase lo que pase.

`TranscribeCommand` **no** toma el lock del grabador: no graba, así que puede ejecutarse junto a un Earshot en marcha
(los dos usarían entonces la GPU).

## RetrySettings y RetryCommand

`--discard` borra el audio de las reuniones fallidas en lugar de volver a transcribirlas.

Las reuniones fallidas conservan su audio (la retención no las toca; ver [core-retention.md](core-retention.md)). El
comando:

1. Las lista (`store.FindFailed()`), cada una con fecha, app, duración y el error en rojo.
2. `--discard`: `SessionStore.Delete` para cada una, salida 0.
3. Si hay un grabador en marcha: `EngineControl.RequestRetry()` → el grabador las vuelve a poner en la cola; el
   progreso se ve en el icono junto al reloj y en el panel. Sale con 1 solo si no se pudo enviar la señal.
4. Si no, **se convierte** en un grabador de vida corta: `TryAcquire` (salida 1 con "Earshot is starting" si perdió
   una carrera), asegurar los modelos y luego, para cada sesión, poner `Attempts = 0`, `Status = Pending`, guardar y
   transcribir con una barra de progreso. `writeWhenEmpty: !session.Continuous` (un fragmento silencioso del modo
   continuo no merece un archivo). Ctrl+C se detiene con "The rest stays pending"; un error en una reunión se imprime
   y se cuenta, y el bucle sigue. Sale con 1 cuando alguna falló.

## StatusCommand

Tres bloques, cada uno un método privado:

| Método | Muestra |
|---|---|
| `ShowOverview` | Un `Panel` con un `Grid`: versión, ruta de configuración (o "(defaults, not saved yet)"), modo, idioma, modelo `(downloaded)`/`(missing)`, carpeta de transcripciones, inicio con Windows, personas que hablan ("told apart" / "Me / Others"), retención en palabras (`DescribeRetention`: "keep forever", "delete audio after 30 day(s), keep transcripts" o "delete after 30 day(s)"). |
| `ShowPendingSessions` | Una `Table` con cada sesión que no está `Done` (id, estado, duración, error), y una sugerencia sobre `earshot retry` cuando alguna falló. Nada cuando no hay ninguna. |
| `ShowRecentTranscripts` | Las 5 transcripciones más recientes (`RecentTranscripts.List(dir, 5)`). |

Solo lee archivos: funciona con o sin un grabador en marcha. Fíjate en que llama directamente a `configStore.Load()`
(no a `Ui.LoadValidConfig`): muestra incluso una configuración inválida, pero un archivo con JSON roto hace que `Load`
lance una excepción, que informa el manejador global.

## ConfigWizardCommand

La configuración interactiva, `earshot config` (y el primer `earshot`). `ExecuteAsync` rechaza una consola no
interactiva (salida 1) y en otro caso ejecuta `RunWizard` y luego `EnsureModelsAsync` para descargar lo que
necesitan las respuestas.

`RunWizard(ConfigStore store)` es `public static` porque `RunCommand` también lo llama. Hace trece preguntas, cada una
en su propio método pequeño, siempre **partiendo del valor actual**, así pulsar Enter lo conserva:

| # | Método | Prompt de Spectre | Ajuste |
|---|---|---|---|
| 1 | `AskLanguage` | `SelectionPrompt<(Code, Name)>`, el idioma actual primero | `Transcription.Language` |
| 2 | `AskModel` | `SelectionPrompt<ModelInfo>`, tamaño de página 12, los descargados marcados `[downloaded]` | `Model.Name` (y `Model.Path = null`) |
| 3 | `AskModelsFolder` | `TextPrompt<string>` con un valor por defecto y validación "Required" | `Model.Directory` |
| 4 | `AskTrigger` | `SelectionPrompt<TriggerMode>` | `Trigger.Mode` |
| 5 | `AskMicrophone` | `SelectionPrompt<MicChoice>`: "Same as the meeting app (the Windows default when it is unknown)" + todos los dispositivos de entrada | `Audio.MicDevice` |
| 6 | `AskSystemAudio` | `Confirm` | `Audio.CaptureSystemAudio` |
| 7 | `AskDiarization` | `Confirm`, luego un `TextPrompt` que debe contener `{n}` | `Transcription.Diarization`, `Output.SpeakerLabelTemplate` |
| 8 | `AskFolders` | dos `TextPrompt` | `Output.TranscriptsDir`, `Output.AudioDir` |
| 9 | `AskVocabularyHint` | `TextPrompt`, `.AllowEmpty().HideDefaultValue()` | `Transcription.InitialPrompt` |
| 10 | `AskTranscriptAudio` | `TextPrompt` validado por `TranscriptAudioKinds.TryParse` | `Output.TranscriptAudio` |
| 11 | `AskKeepAudio` | `Confirm` | `Audio.KeepAudio` |
| 12 | `AskRetention` | `TextPrompt<int>`, `days >= 0` ("Delete the audio of meetings after how many days?"), y luego, si es mayor que 0, `Confirm` "Delete the transcripts (the text) then too?" | `Retention.Days`, `Retention.DeleteTranscripts`; responder que no también activa `Retention.DeleteTranscriptAudio` |
| 13 | `AskUpdates` | `Confirm` | `Updates.AutoInstall` (y `AutoCheck` activado si la instalación está activada) |

Algunos detalles que vale la pena estudiar:

- **Poner primero el valor actual.** `AddChoices(Languages.OrderByDescending(l => l.Code == options.Transcription.Language))`
  ordena `true` antes que `false`, así la elección actual es el primer elemento resaltado y Enter la conserva. La
  prueba pulsa ↓ una vez para elegir "el que viene después del actual".
- **Conversores y escapado.** `UseConverter` convierte un elemento en su texto visible. La lista de modelos escapa la
  línea entera (`Markup.Escape($"{m.Name,-20} {m.Size,8}  {m.Description}" + " [downloaded]")`), por eso se muestra
  el texto literal `[downloaded]` en lugar de leerse como un estilo (inexistente). Una prueba comprueba que aparece.
- **Bucles de validación.** `TextPrompt.Validate(...)` vuelve a preguntar ante un error: la prueba escribe `Me, Both`,
  ve `Use Meeting, Me and/or Others` y escribe otra vez.
- **La carpeta de modelos solo se mueve cuando las respuestas son válidas.** `AskModelsFolder` devuelve la carpeta
  *antigua* cuando hay que mover los modelos (hay archivos de modelo, la carpeta cambió y Earshot no está en marcha;
  si está en marcha, una advertencia dice que se use `earshot models move` más tarde). El movimiento ocurre después de
  que `ConfigValidator.Validate` tuvo éxito:

  ```csharp
  // Only now that the answers can be saved: moved earlier, the models would sit where no settings point.
  if (moveModelsFrom is not null)
  {
      var moved = AnsiConsole.Status().Start("Moving existing models...", _ =>
          ModelMover.Move(moveModelsFrom, Environment.ExpandEnvironmentVariables(options.Model.Directory!)));
      Ui.Success($"Moved {moved.Count} model file(s).");
  }
  ```

  La prueba `Models_move_to_the_new_folder_only_once_the_answers_are_valid` hace fallar la validación (un
  `Updates.Repository` inválido, un ajuste que el asistente no pregunta) y comprueba que los modelos se quedaron donde
  apuntan los ajustes guardados.
- **Respuestas inválidas.** Cada error se imprime con `✗` y `RunWizard` devuelve null; no se guarda nada.
- **OfferStartup.** Después de guardar, cuando el build puede actualizarse a sí mismo (es el single-file instalado) y
  el inicio con Windows todavía no está activado, pregunta "Start Earshot automatically when you log on to Windows?".
- `MicChoice(AudioDeviceInfo? Device)` es un record privado diminuto para que la lista de selección pueda contener
  "ningún dispositivo" (el micrófono de la app de reunión, si no el predeterminado de Windows) junto a los dispositivos
  reales.

## ConfigShowCommand, ConfigSetSettings, ConfigSetCommand, ConfigPathCommand

| Clase | Comportamiento |
|---|---|
| `ConfigShowCommand` | `store.Load()` (salida 1 con JSON roto), luego una tabla de dos columnas con cada par de `ConfigPath.List(options)`, claves y valores escapados; después la ruta del archivo, o "(defaults; no configuration file yet)". |
| `ConfigSetSettings` | `<KEY>` (p. ej. `Transcription.Language`) y `[VALUE]` opcional ("Omit to clear"; las listas van separadas por comas). Los corchetes en `[VALUE]` hacen el argumento opcional; los ángulos lo hacen obligatorio. |
| `ConfigSetCommand` | Carga dos veces (`before` y `options`), `ConfigPath.Set(options, key, value)`, valida, guarda, imprime `Key = value`. Después `LiveConfig.Changed(before, options)` dice si la clave **solo se aplica al reiniciar** (`Trigger.Mode`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`...) y dice "Restart Earshot..." o "A running Earshot applies it within a few seconds". `ArgumentException` (clave desconocida, valor incorrecto) e `InvalidOperationException` (archivo roto) se convierten en `✗` + salida 1. |
| `ConfigPathCommand` | Imprime `new ConfigStore().Path` con `AnsiConsole.WriteLine` (texto plano, sin markup), para que los scripts puedan capturarlo. |

## FolderMove

[`FolderMove.cs`](../../../../src/Earshot.Cli/Commands/FolderMove.cs) es una pequeña plantilla compartida por
`models move` y `recordings move`. Los dos hacen los mismos cinco pasos; solo cambia el "qué", así que se pasa como
funciones:

```csharp
public static int Run<T>(
    string folder, string what, string closeReason,
    Func<EarshotOptions, string, Action<string>, IReadOnlyList<T>> move,
    Func<Exception, string, string> failure,
    Action<EarshotOptions, string> point,
    Action<IReadOnlyList<T>, string> done)
{
    if (!Ui.RequireEarshotClosed(closeReason))
    {
        return 1;
    }

    var store = new ConfigStore();
    var options = Ui.LoadValidConfig(store);
    if (options is null)
    {
        return 1;
    }

    var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
    IReadOnlyList<T> moved = [];
    try
    {
        AnsiConsole.Status().Start($"Moving {what}...", status =>
        {
            moved = move(options, to, item => status.Status($"Moving {Markup.Escape(item)}..."));
        });
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Ui.Error(failure(ex, to));
        return 1;
    }

    point(options, folder);
    store.Save(options);
    done(moved, to);
    return 0;
}
```

1. **Earshot debe estar cerrado** (`Ui.RequireEarshotClosed`): un grabador en marcha puede tener un modelo cargado o
   un WAV abierto. El mensaje es `Close Earshot first (<reason>), then run this command again.`
2. Cargar una configuración válida.
3. Expandir las `%VARIABLES%` y hacer la ruta absoluta **para el movimiento**.
4. Mover con un spinner cuyo texto sigue a cada elemento (`status.Status(...)` cambia la etiqueta del spinner).
5. Apuntar el ajuste a la carpeta **tal como se escribió** (`point(options, folder)`, no `to`), para que un valor como
   `%USERPROFILE%\models` siga siendo portable. Guardar solo después de un movimiento con éxito.

| Quién llama | `move` | `failure` | `point` |
|---|---|---|---|
| `ModelsMoveCommand` | `ModelMover.Move(current models dir, to, moving)` | "Could not move the models: ..." | `Model.Directory = folder` |
| `RecordingsMoveCommand` | `new SessionStore(audioDir).MoveAll(to, moving)` | "...Those already moved are in {to}; run the command again to move the rest." | `Output.AudioDir = folder` |

## ModelsListCommand, ModelsDownloadSettings, ModelsDownloadCommand, ModelsMoveSettings, ModelsMoveCommand

| Clase | Comportamiento |
|---|---|
| `ModelsListCommand` | Tabla de `ModelCatalog.Models`: nombre (en verde y negrita cuando está activo), tamaño, `downloaded` / `-` y `(active)`, descripción; después la carpeta de modelos. "Activo" significa que `Model.Path` está vacío y el nombre coincide. |
| `ModelsDownloadSettings` | `[NAME]` (por defecto: el modelo configurado), `--use` (además lo convierte en el modelo configurado), `--diarization` (también los modelos de diarización). |
| `ModelsDownloadCommand` | Nombre desconocido → salida 1. Descarga con `Ui.DownloadModelAsync` salvo que el archivo exista; `--use` guarda la elección. **Siempre** trae el pequeño modelo VAD cuando falta, incluso con `Model.UseVad` desactivado (comentario en el código: a diferencia de los otros comandos). Trae los modelos de diarización con `--diarization` o cuando la diarización está configurada. Con un ámbito de Ctrl+C alrededor. |
| `ModelsMoveSettings` | `<FOLDER>`; se permiten variables de entorno. |
| `ModelsMoveCommand` | `FolderMove.Run(...)`, y luego imprime cada archivo movido con su tamaño en MB y un total en GB. |

## RecordingsMoveSettings, RecordingsMoveCommand, RecordingsExportSettings, RecordingsExportCommand

`recordings move` es `FolderMove` sobre `SessionStore.MoveAll` (también mueve las grabaciones pendientes).

`recordings export` guarda junto a sus transcripciones el audio de las reuniones transcritas **antes** de que existiera
`Output.TranscriptAudio` (o de que estuviera activado), y lo enlaza desde ellas:

```csharp
var kinds = settings.Audio is null ? options.Output.TranscriptAudio : TranscriptAudioKinds.Split(settings.Audio);
if (!kinds.All(TranscriptAudioKinds.IsKnown) || kinds.Count == 0)
{
    Ui.Error($"Choose the audio to save: {string.Join(", ", TranscriptAudioKinds.All)}.");
    return 1;
}
```

Después selecciona las sesiones que están `Done`, cuya transcripción todavía existe y que aún no tienen archivo de
audio (`MeetingAudioExporter.FilesOf(...)` está vacío), repara la cabecera WAV de cada pista (`WavFile.RepairHeader`:
cuando el proceso murió mientras grababa, los tamaños de la cabecera nunca se cerraron), exporta (`Meeting` = los dos
lados mezclados, `Me`, `Others`; MP3 o WAV) y llama a `TranscriptWriter.LinkAudioFiles` para añadir los enlaces a la
transcripción. Ejecutarlo dos veces no hace nada la segunda vez ("Every transcript with a recording already has its
audio next to it."). Ver [core-audio.md](core-audio.md) y [core-output.md](core-output.md).

`--format <FORMAT>` tiene el tipo `AudioFileFormat?` (un enum): Spectre convierte `Wav` o `Mp3` por sí mismo y
rechaza cualquier otra cosa con un error de interpretación.

## DevicesCommand

Una tabla de `AudioDevices.List()`: tipo (Microphone / Speakers), nombre, predeterminado y el id del endpoint en
gris, más una sugerencia de que basta con parte de un nombre para `Audio.MicDevice`. Ver
[endpoints de audio](../08-concepts/audio-endpoints-and-sessions.md).

## StartupEnableCommand, StartupDisableCommand, StartupStatusCommand

| Clase | Comportamiento |
|---|---|
| `StartupEnableCommand` | Se niega salvo que el archivo en ejecución sea `earshot.exe` (con `dotnet run` el proceso es `dotnet.exe` o un host de dll; registrar eso iniciaría lo que no es). Llama a `StartupRegistration.Enable(exe)`, que escribe `"<exe>" run --background` en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. |
| `StartupDisableCommand` | Borra el valor (sin error si falta). |
| `StartupStatusCommand` | Muestra el comando registrado o "disabled". |

El nombre del valor es `Earshot`, o un nombre derivado de `EARSHOT_HOME` para una copia portátil (commit `ffd3ac5`),
o `EARSHOT_STARTUP_NAME` (pruebas), así una copia de prueba o portátil nunca sustituye la entrada de la instalada. Ver
[Registro de Windows](../08-concepts/windows-registry.md) y [core-platform.md](core-platform.md).

## UpdateSettings y UpdateCommand

`--check` solo comprueba. El comando imprime la versión actual, consulta GitHub Releases con un spinner
(`HttpRequestException` → salida 1) y luego:

- sin actualización → "You have the latest version.", salida 0;
- `--check` → muestra la nueva versión y su página de release, salida 0;
- `!updater.CanSelfUpdate` (ejecución desde el código fuente) → advertencia, salida 0;
- en otro caso descarga con una barra de progreso (descripción, barra, porcentaje, bytes), `updater.Install(file)`
  (la descarga se comprueba contra el archivo `.sha256` de la release, y se rechaza sin él; luego el archivo en ejecución se
  renombra a `.old` y el nuevo se mueve a su lugar; ver [core-updates.md](core-updates.md)), y dice que un
  `earshot run` en marcha cambia en su siguiente reinicio. Sale con 1 cuando la instalación falló.

A diferencia del bucle de actualización del grabador, el comando instala **de inmediato**: el proceso en ejecución es
un comando corto, y Windows permite renombrar un ejecutable en ejecución.

## CleanupSettings y CleanupCommand

| Opción | Significado | Validación |
|---|---|---|
| `--dry-run` | Solo listar lo que se borraría | — |
| `--days <DAYS>` | Sustituye `Retention.Days` en esta ejecución | `Days is < 1` → "--days must be at least 1." |

`RetentionService.Run(options, now, dryRun)` devuelve las transcripciones, los audios de transcripciones conservadas, las sesiones y las listas de tareas borradas (o
que se borrarían) y su tamaño; cada ruta se imprime como `would delete` / `deleted`, y luego un resumen. El resumen
nombra solo lo que está activado: "N transcript(s) and N recording(s) older than D day(s)" cuando
`Retention.Days > 0` (con ", N audio file(s)" en medio cuando hubo alguno), "the tasks of N meeting(s) older than K day(s)" cuando `TaskDetection.KeepDays > 0`, y luego
los MB. `--days` cambia solo `Retention.Days`. Con `Retention.Days = 0` (y sin `--days`) y
`TaskDetection.KeepDays = 0`, no se borra nada ("Retention is disabled ..."). Este es el comando que motivó la
interpretación estricta.

## TasksReplaySettings y TasksReplayCommand

`earshot tasks replay <meeting>` prueba la detección de tareas en una reunión grabada, como si estuviera ocurriendo
ahora. La reunión, su transcripción y `config.json` no cambian: `TaskDetection.Enabled` pasa a true **solo en esta
ejecución**, y las tareas van a otra carpeta. El trabajo lo hace `TaskReplay.RunAsync`
([core-task-detection.md](core-task-detection.md#probarlo)).

| Opción | Por defecto | Significado |
|---|---|---|
| `<meeting>` | — | Una reunión grabada: su carpeta, o su ID en la carpeta de grabaciones (`20261209-090057-ms-teams`). |
| `--speed <N>` | 1 | Cuántas veces más rápido que el tiempo real; debe ser mayor que 0 y como mucho 20. |
| `--minutes <N>` | todo | Solo los primeros N minutos (entonces no se lee la transcripción final). |
| `--out <FOLDER>` | `%TEMP%\earshot-replay\<id>-HHmmss` | Dónde se escribe la reproducción. |
| `--provider <ID>` | `TaskDetection.Provider` | `summaries`, `local`, `anthropic`, `openai` o `google`, en esta ejecución. |
| `--model <ID>` | el configurado | Va a `TaskDetection.AnthropicModel`, `OpenAIModel` o `GoogleModel` de ese proveedor, o si no a `Details.Model` (el modelo local). |
| `--sensitivity <LEVEL>` | `TaskDetection.Sensitivity` | `strict`, `normal` o `broad`. |

Tras las sobrescrituras, las opciones pasan por `ConfigValidator.Validate`; cualquier error, una reunión desconocida
("No recorded meeting at ...") o una `InvalidOperationException`/`IOException` de la reproducción imprime `✗` y sale
con 1. Al final imprime una tabla (dicha en, encontrada tras, tarea, pedida por, proyecto, preguntas), una línea de
resumen (tareas, consultas al modelo y su tiempo medio, pasadas en vivo y el tiempo medio de Whisper, cuánto tiempo
después de dichas se encontraron las tareas) y escribe `replay.json` (ajustes usados, pasadas, tareas) en la carpeta
de salida.

## SearchSettings y SearchCommand

| Opción | Por defecto | Significado |
|---|---|---|
| `<query>` (string[]) | — | Palabras o frases entre comillas; todas deben aparecer (se ignoran mayúsculas y acentos). |
| `--since <WHEN>`, `--until <WHEN>` | — | `2026-12-01`, `today`, `yesterday`, `7d`, `2w`, `3m`. |
| `--app <APP>` | — | La app o el título de la reunión contiene esto. |
| `-n, --limit <N>` | 10 | Máximo de reuniones. |
| `--lines <N>` | 3 | Líneas coincidentes por reunión. |

**Reconstruir la consulta.** El shell ya quitó las comillas, así que `"nota fiscal"` llega como un único elemento con
un espacio. El comando vuelve a poner comillas alrededor de esos elementos antes de entregarle una única cadena a
`TranscriptLibrary.Search`, para que la frase siga siendo una frase:

```csharp
var query = string.Join(' ', settings.Query.Select(q => q.Contains(' ', StringComparison.Ordinal) ? $"\"{q}\"" : q));
```

Cada resultado imprime fecha, app, título, duración, el número de líneas coincidentes, la ruta, los detalles de la
reunión (asunto, etiquetas...) cuando existen, y las líneas con su hora y quién habla (o `summary`). Ver
[normalización de texto y búsqueda](../08-concepts/text-normalization-and-search.md) y [core-output.md](core-output.md).

### Excerpt y Highlight

`Excerpt(text, terms, width = 160)` conserva unos 160 caracteres alrededor de la primera coincidencia: encuentra la
primera aparición de cualquier término en el texto **normalizado** (minúsculas, sin acentos), empieza un tercio del
ancho antes y añade `…` en los extremos cortados.

`Highlight(text, terms)` es la interesante: debe **escapar** el texto para el markup *y* colorear las coincidencias, y
la comparación no distingue acentos mientras que lo que se muestra los conserva.

```csharp
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

1. Normalizar **letra por letra**, para que la cadena plegada tenga exactamente la misma longitud que la original y un
   índice en una sea un índice en la otra (`é` → `e`; un carácter que al normalizarse no da nada se convierte en `\0`).
2. Marcar cada posición cubierta por un término (`bool[] marked`).
3. Recorrer el texto en tramos de caracteres con la misma marca, escapar cada tramo con `Markup.Escape` y envolver los
   tramos marcados en `[yellow]...[/]`.

Escapar por tramo, y no la línea entera, es importante: escapar primero e insertar `[yellow]` después desplazaría los
índices (`[` se convierte en `[[`).

## McpCommand

`earshot mcp` es un servidor del [Model Context Protocol](../08-concepts/json-rpc-and-mcp.md) para agentes de IA.
Tiene dos comportamientos, elegidos según `Console.IsInputRedirected`:

- **Iniciado por una persona** (stdin es el teclado): imprime cómo conectar un agente: `earshot connect claude` y
  `earshot connect codex`, y para Cursor, VS Code y otros el fragmento JSON con la ruta real del ejecutable, escapada
  para JSON por `JsonSerializer.Serialize(exe)`, que duplica las barras invertidas.
- **Iniciado por un agente** (stdin es un pipe): ejecuta `McpServer.RunAsync(input, output, token)` sobre
  stdin/stdout con UTF-8 sin BOM y `NewLine = "\n"`. El comentario lo dice: *stdout carries the protocol only:
  nothing else may be written to it* (stdout solo lleva el protocolo: no se puede escribir nada más en él). La carpeta
  de transcripciones se lee a través de una lambda (`() => store.Load()...`), así que un ajuste cambiado se aplica sin
  reiniciar el servidor. Lo mismo vale para `tasksEnabled: () => store.Load().TaskDetection.Enabled`: las
  herramientas de tareas (`live_transcript`, `list_tasks`, `get_task`) solo se ofrecen mientras la detección de
  tareas está activada. Ver [core-output.md](core-output.md) y [core-task-detection.md](core-task-detection.md).

## VoicesListCommand, VoicesAddSettings, VoicesAddCommand, VoicesRemoveSettings, VoicesRemoveCommand

| Clase | Comportamiento |
|---|---|
| `VoicesListCommand` | Cada voz conocida con su número de muestras y la fecha en que se añadió; dónde se guarda la biblioteca ("on this computer only"). |
| `VoicesAddSettings` | `<name>`, y luego **o bien** `--transcript <FILE> --speaker <LABEL>` **o bien** `--audio <FILE>`. `Validate()` usa un patrón de tupla: `({ }, { }, null) or (null, null, { })` es válido; cualquier otra combinación recibe "Use --transcript with --speaker, or --audio." |
| `VoicesAddCommand` | Necesita los modelos de diarización; llama a `VoiceTeacher.FromAudio` o `FromTranscript`; imprime cuánta habla se usó, avisa cuando hay poca habla y cuando hay voces cercanas a otra ya conocida (`SimilarVoices`, con la puntuación del coseno). Ver [core-diarization.md](core-diarization.md) y [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md). |
| `VoicesRemoveSettings` / `VoicesRemoveCommand` | Quita por nombre y guarda; un nombre desconocido es una línea `Info` pero sale con 1. |

## VocabularyTermsSettings, VocabularyListCommand, VocabularyAddCommand, VocabularyRemoveCommand, VocabularyReport

`<TERMS>` es un `string[]`: pon entre comillas los términos con espacios; las comas también separan. Añadir y quitar
pasan por `VocabularyList.Parse/Add/Remove` (Core) y guardan `config.json`; el grabador en marcha recoge el cambio en
vivo a través de `ConfigReloader` ("Applies from the next meeting").

`VocabularyReport.Print` mide el prompt que Whisper recibirá de verdad (`WhisperTranscriber.BuildPrompt`) frente a
`VocabularyList.PromptBudgetCharacters` y avisa cuando es demasiado largo: Whisper solo lee el **final** de su prompt,
así que los primeros términos se ignorarían. Ver [core-transcription.md](core-transcription.md).

## GpuStatusCommand, GpuInstallSettings, GpuInstallCommand, GpuRemoveCommand

| Clase | Comportamiento |
|---|---|
| `GpuStatusCommand` | Tabla: si se encontró el driver de NVIDIA, si el runtime de CUDA está instalado (y dónde) o su tamaño de descarga, el orden de `Model.Runtimes`, la elección de GPU (`Model.UseGpu`, `Model.GpuDevice`) y **lo que se usó la última vez**, leído de la línea de log más reciente que reconoce `ModelLoadLog.IsLoadLine`. Sugiere `gpu install` cuando hay una GPU NVIDIA sin CUDA. |
| `GpuInstallSettings` | `--force`: volver a descargar. |
| `GpuInstallCommand` | Sin driver de NVIDIA → salida 1. Descarga los paquetes de CUDA con una barra de progreso por paquete (un `ProgressTask` por paquete, máximo = su tamaño), luego pone `Cuda` al principio de `Model.Runtimes` y guarda. Indica que hay que reiniciar un Earshot en marcha. |
| `GpuRemoveCommand` | Necesita Earshot cerrado (las DLL pueden estar cargadas), borra la carpeta del runtime. |

Ver [runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) y [core-transcription.md](core-transcription.md).

## DetailsModelsCommand, DetailsDownloadSettings, DetailsDownloadCommand, DetailsRunSettings, DetailsRunCommand, DetailsKeySettings, DetailsKeyCommand

Los "detalles" son el asunto, las etiquetas, las personas y el resumen de una reunión, escritos por un modelo de
lenguaje local (llama.cpp) o por la API de un proveedor de IA. Estos comandos son el lado de terminal de
[core-details.md](core-details.md).

| Clase | Comportamiento |
|---|---|
| `DetailsModelsCommand` | Dos tablas: los modelos locales (tamaño, en uso, descargado) y los modelos de los proveedores (pista de la clave como `key …x9F2` o `no key`, `in use` / `chosen`, `most capable` / `cheapest`, coste por hora de reunión). `ModelState` es `internal static` y construye esa tercera columna. Un ID de modelo elegido que no está en el catálogo recibe su propia fila ("see the provider's prices"). |
| `DetailsDownloadSettings` | `[model]`: el nombre de un modelo local (por defecto: `Details.Model`). |
| `DetailsDownloadCommand` | Valida el nombre (`UnknownModel` construye "Unknown language model 'x'. Valid: ..."), descarga lo que falta (llama.cpp y/o el modelo, con comprobación SHA-256) con una barra por archivo, y guarda el modelo elegido **volviendo a cargar** antes el archivo (`store.Load()` otra vez) para cambiar solo `Details.Model`. |
| `DetailsRunSettings` | `[transcripts]`, `--since`, `--force`, `--provider`, `--model`, `--cpu`. |
| `DetailsRunCommand` | `ApplyOverrides` (solo para esta ejecución), comprueba que el modelo local esté descargado o que el proveedor se pueda usar (`DetailsGenerator.Problem`), selecciona las transcripciones (`SelectTranscripts`: las indicadas, cada una debe ser una transcripción de Earshot; si no, las que no tienen detalles desde `--since`), dice si cada transcripción se **enviará a un proveedor** y luego `DetailsGenerator.DescribeAllAsync` con un callback que imprime `3/12 <file> (41s)` y los detalles. Sale con 1 si alguna falló o con Ctrl+C. |
| `DetailsKeySettings` | `[provider]`, `--remove`, `--test`; `Validate` rechaza los dos flags juntos. |
| `DetailsKeyCommand` | Lista, prueba o quita claves de API en el Administrador de credenciales de Windows. **Las claves nunca se escriben aquí**: se añaden en la app, para que queden fuera del historial del shell (comentario de la clase). `--test` envía una petición de una palabra por cada clave guardada; sin clave no se envía nada. `Win32Exception` del Administrador de credenciales → salida 1. Ver [administrador de credenciales](../08-concepts/credential-manager.md). |

## ConnectSettings y ConnectCommand

`earshot connect <AGENT> [--remove]` permite que Claude y Codex busquen y lean las reuniones cuando el usuario lo pide,
sin pegar nada en un terminal. `AGENT` es `claude`, `codex` o `all`; `Validate()` rechaza cualquier otra cosa. El comando
le pasa la ruta del `earshot.exe` instalado a `AgentConnector`, imprime una línea por lugar cambiado e instala también la
skill para ese agente. Lo ejecutan la configuración inicial de la app y sus botones *Conectar*, y el desinstalador
ejecuta `connect all --remove` y `skill remove`. Ver [agent-skill.md](agent-skill.md#conectar-claude-y-codex-earshot-connect).

## SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand

Se trata a fondo en [agent-skill.md](agent-skill.md#cómo-se-instala). En resumen: `--agent` (validado por
`SkillTargets.TryParse`), `--project [FOLDER]` (un `FlagValue<string>`: el flag puede venir con o sin valor) y
`--print`; el comando lee el SKILL.md incrustado en `earshot.exe` y lo escribe en cada carpeta de destino.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Una errata en una opción (`--dryrun`) | `CommandParseException` → `✗ Unknown option 'dryrun'...`, salida 1, no se ejecuta nada. |
| `config.json` tiene JSON roto | `ConfigStore.Load` lanza `InvalidOperationException("Invalid configuration file ...")`. Los comandos que usan `Ui.LoadValidConfig` la imprimen y salen con 1; unos pocos que llaman directamente a `Load()` (`status`, `models list/download`, `update`) dejan que la imprima el manejador global (y que la registre como no controlada). |
| `config.json` es JSON válido pero un valor es incorrecto | `ConfigValidator` lista todos los problemas; el comando los imprime bajo "Invalid configuration (path):" y sale con 1. El grabador no arranca. |
| `earshot` con el grabador en marcha y un panel abierto | El nuevo proceso le pide a la ventana abierta que pase al frente y sale con 0. |
| `earshot` con la app Earshot abierta | Igual: la app pasa al frente. |
| La app Earshot se abre con un panel abierto | El panel cede el paso ("Earshot is open in its app window...") y sale con 0. |
| `earshot run --foreground` con el grabador del icono junto al reloj en marcha | `TryAcquire` falla: "Earshot is already running.", salida 1. |
| Se cierra la ventana de consola de `run --foreground` | `ConsoleWindow.OnClose` cancela y se bloquea hasta 4 s mientras se cierra la grabación. |
| Ctrl+C dos veces en `record` | La primera: detiene la grabación y pasa a transcribir. La segunda (durante la transcripción): la detiene, el audio se conserva. Una tercera pulsación, sin ningún ámbito restante: el proceso termina. |
| Ctrl+C durante `recordings export` o `update` | Ahí no hay ámbito de Ctrl+C; se aplica el comportamiento por defecto de .NET y el proceso termina al instante. |
| Se mata el grabador | `status.json` queda, pero se vuelve desactualizado a los 5 s; el panel muestra "not running"; Windows libera el mutex; las grabaciones se recuperan en el siguiente arranque (`RecoverUnfinished`, [core-pipeline.md](core-pipeline.md)). |
| Se encuentra una actualización mientras se graba | Se descarga enseguida, se instala solo cuando el motor está inactivo, mediante una parada normal y un reinicio. |
| Se activa la detección de tareas en la app mientras el grabador corre | `ConfigReloader` lo aplica; `UpdateTaskHotkey` registra el atajo de tareas; el detector sigue la próxima pasada en vivo. Sin reiniciar. |
| Otra app ya es dueña del atajo de tareas | `GlobalHotkey` registra una advertencia en el log y muestra "Shortcut unavailable" (con icono junto al reloj); la detección sigue, solo falta el atajo. |
| Se pulsa el atajo de tareas sin ninguna reunión seguida | Globo de advertencia "Task not marked"; no se escribe nada. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | La usa |
|---|---|---|
| `Transcription.Enabled` | true | `run`, `record` (se saltan las comprobaciones de modelos cuando está desactivada). |
| `Updates.AutoCheck`, `Updates.AutoInstall`, `Updates.CheckIntervalHours`, `Updates.Repository`, `Updates.IncludePrereleases` | ver [core-configuration.md](core-configuration.md) | `UpdateLoopAsync`, `update`. Solo al reiniciar. |
| `Retention.*` | 30 días; una instalación nueva conserva las transcripciones y borra solo el audio | `RetentionLoopAsync` (se lee cada hora), `cleanup`, `status`. |
| `TaskDetection.KeepDays` | 30 | `RetentionLoopAsync`, `cleanup`: listas de tareas más antiguas que eso, una vez terminada la reunión. |
| `TaskDetection.Enabled`, `TaskDetection.Hotkey` | false, `Shift+Win+K` | El atajo de tareas de `run`, registrado o cambiado en vivo. `tasks replay` activa la detección solo en su propia ejecución. |
| `TaskDetection.Notify` | `each` | Globos de tareas: `each`, `quiet` (solo el recuento cuando termina la reunión) u `off`. Se lee en vivo. |
| `TaskDetection.Provider`, `Sensitivity`, los IDs de modelo | ver [core-configuration.md](core-configuration.md) | Se sobrescriben en una ejecución con `tasks replay --provider/--sensitivity/--model`. |
| `Output.Notifications` | ver core-configuration | Globos junto al reloj, leídos en vivo a través de una lambda. |
| `Screenshots.*` | activado, `Shift+Win+X` | `run`, `record`. Solo al reiniciar. |
| `Output.TranscriptsDir`, `Output.AudioDir` | ver core-configuration | Casi todos los comandos; `Output.AudioDir` solo se aplica al reiniciar para un grabador en marcha. |
| `EARSHOT_HOME` (entorno) | sin definir | Mueve todos los datos y añade un sufijo a los nombres de los objetos del kernel, para que una copia de prueba o portátil funcione junto a la instalada. Ver [variables de entorno](../08-concepts/environment-variables.md). |
| `EARSHOT_CONFIG` (entorno) | sin definir | Apunta a un `config.json` concreto. |
| `EARSHOT_REPLAY`, `EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES` (entorno) | sin definir | Solo con `EARSHOT_HOME`: `run` graba una reunión grabada reproducida de nuevo en lugar de una llamada real. |
| `EARSHOT_BACKGROUND`, `EARSHOT_DASHBOARD_HANDOVER` (entorno) | las define el propio Earshot | Papeles de los procesos, ver arriba. |

## Pruebas

| Prueba (clase.método) | Qué demuestra |
|---|---|
| `CommandTests.Status_shows_the_settings_the_meetings_not_transcribed_and_the_latest_transcripts` | `status` muestra la retención, un modelo que falta, una sesión fallida con su error y la sugerencia de reintentar, y las transcripciones recientes. |
| `CommandTests.Status_without_pending_meetings_or_transcripts_shows_only_the_settings` | Los bloques vacíos no se imprimen; "(defaults, not saved yet)". |
| `CommandTests.Exporting_recordings_needs_known_audio` (theory) | `recordings export --audio "Me, nope"` y `" , "` → salida 1 con la lista de tipos. |
| `CommandTests.Startup_status_reads_its_own_registry_value` | `startup status` lee el valor nombrado por `EARSHOT_STARTUP_NAME`, no el real. |
| `CommandTests.Models_list_marks_the_downloaded_and_the_configured_model` | La tabla marca `downloaded (active)` y `-`. |
| `CommandTests.Wrong_input_is_reported_like_every_other_error` | Los errores de validación y de archivo inexistente empiezan con `✗`, salida 1, sin `Error:`. |
| `CommandTests.A_mistyped_option_stops_the_command_instead_of_being_ignored` | `cleanup --dryrun` no borra nada; `search` con varias palabras sigue funcionando. |
| `CommandTests.Control_commands_without_earshot_running_say_so_and_succeed` | `skip --yes` y `stop` sin grabador: "Earshot is not running.", salida 0. |
| `CommandTests.Details_key_lists_tests_and_removes_keys_one_mode_at_a_time` | Listado de `details key`, `--test` sin clave no envía nada, `--remove` necesita un proveedor, `--test --remove` rechazado, proveedor desconocido. |
| `CommandTests.Details_models_marks_the_model_in_use_and_the_ones_only_chosen` | `in use` frente a `chosen`. |
| `CommandTests.Details_run_says_what_is_wrong_before_writing_anything` | Proveedor/modelo desconocido, ID de modelo inválido, modelo local no descargado. |
| `CommandTests.Models_move_moves_the_files_and_saves_the_new_folder` | Archivos movidos, ajuste guardado tal como se escribió. |
| `CommandTests.Moving_folders_waits_for_earshot_to_be_closed` | Con el mutex `Run` tomado, `models move`, `recordings move` y `gpu remove` se niegan todos con su motivo; ajustes sin cambios. |
| `CommandTests.Recordings_move_moves_the_meetings_and_saves_the_new_folder` | Se mueve una carpeta de sesión y se guarda el ajuste. |
| `CommandTests.Recordings_export_saves_the_audio_next_to_the_transcript_and_links_it` | Tipo desconocido rechazado; `Meeting, me` como WAV escribe `.wav` y `.me.wav` y los enlaza; una segunda ejecución no hace nada. |
| `ConfigWizardTests.Asks_each_question_in_order_and_saves_the_answers` | Las 13 preguntas en orden (teclas enviadas a una `TestConsole`), una respuesta rechazada se vuelve a preguntar, se guardan todas las respuestas. |
| `ConfigWizardTests.The_models_already_downloaded_are_marked_in_the_list` | `[downloaded]` se muestra literalmente. |
| `ConfigWizardTests.Models_move_to_the_new_folder_only_once_the_answers_are_valid` | Las respuestas inválidas no mueven nada; las válidas mueven los modelos. |
| `RunCommandTests.The_status_is_redrawn_after_each_wait_until_done_and_once_more_at_the_end` | `ShowLiveAsync`: primer fotograma antes del bucle, una lectura por vuelta, último fotograma con `showLast`. |
| `RunCommandTests.Leaving_on_a_status_does_not_show_it_nor_read_another` | `leave` se detiene sin dibujar esa instantánea. |
| `RunCommandTests.Nothing_but_the_first_frame_when_already_done` | Solo una lectura. |
| `RetentionTextTests` | Lo que dice `status` sobre la retención en cuatro configuraciones. |
| `ConnectTests.*` | Ver [agent-skill.md](agent-skill.md#pruebas). |
| `SkillInstallTests.*` | Ver [agent-skill.md](agent-skill.md#pruebas). |

[`CliRunner`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) ejecuta el `earshot.exe` **real** compilado junto
a las pruebas, con `EARSHOT_HOME` = una carpeta temporal (ajustes, datos **y nombres de objetos del kernel** propios,
para no tocar nunca el Earshot en marcha del usuario), `EARSHOT_STARTUP_NAME` = un nombre aleatorio, `EARSHOT_LANG=en`,
`NO_COLOR=1` y `COLUMNS=240`; stdin se redirige y se cierra (así `Ui.Interactive` es false), y los códigos de escape
ANSI se quitan de la salida capturada. Las pruebas del asistente, en cambio, sustituyen `AnsiConsole.Console` por una
`TestConsole`, y por eso pertenecen a la colección no paralela "Static console".

## Autoevaluación

1. ¿Por qué `earshot run --background` inicia un segundo proceso en lugar de convertirse directamente en el grabador?
   <details><summary>Respuesta</summary>`earshot.exe` es un programa de consola, así que cuando la clave Run lo inicia al iniciar sesión, Windows abre una ventana de consola. El primer proceso inicia una copia con <code>CREATE_NO_WINDOW</code> y <code>EARSHOT_BACKGROUND=1</code> y luego sale para que su ventana desaparezca; la copia se convierte en el grabador con icono junto al reloj.</details>
2. ¿Qué corrigió `config.UseStrictParsing()`, y por qué era peligroso antes?
   <details><summary>Respuesta</summary>Sin él, Spectre pone las opciones desconocidas en <code>Remaining</code> y ejecuta el comando igualmente. <code>earshot cleanup --dryrun</code> (errata) ejecutaba una limpieza real y borraba archivos. Ahora falla con "Unknown option" y salida 1.</details>
3. ¿Qué excepciones *no* escribe en el log el manejador de excepciones, y por qué?
   <details><summary>Respuesta</summary><code>CommandParseException</code> y <code>CommandRuntimeException</code> (errores de interpretación y de <code>Validate()</code>): son entradas incorrectas que el usuario debe corregir, no fallos de Earshot. Igualmente se muestran con "✗".</details>
4. ¿Por qué `RecordCommand` llama explícitamente a `cts.Dispose()` después de la grabación?
   <details><summary>Respuesta</summary>Ctrl+C va a todos los ámbitos abiertos y todavía no cancelados. Liberar el ámbito de la grabación lo quita, así el siguiente Ctrl+C llega al ámbito de la transcripción y la detiene (conservando el audio) en lugar de tragárselo.</details>
5. ¿Cómo sabe el panel qué está haciendo el grabador, y cómo sabe que el grabador murió?
   <details><summary>Respuesta</summary>Lee <code>status.json</code>, que el grabador escribe de forma atómica cada segundo. En una parada normal el grabador lo borra; si el grabador murió, el <code>UpdatedAt</code> de la instantánea se vuelve más antiguo que 5 s (<code>IsStale</code>) y el panel muestra "Earshot is not running."</details>
6. ¿Dónde se instala realmente una actualización cuando el grabador encuentra una, y por qué ahí?
   <details><summary>Respuesta</summary>En <code>Program.cs</code>, después de que <code>app.RunAsync</code> retornó. El bucle de actualización solo define <code>RestartRequest.Pending</code> y cancela el grabador cuando está inactivo, así el cierre normal termina la grabación; el intercambio ocurre sin ningún archivo abierto, y después se reinicia el mismo comando (oculto para el grabador en segundo plano).</details>
7. ¿Cuál es la regla de códigos de salida para comandos de control como `stop` y `skip`?
   <details><summary>Respuesta</summary>0 cuando lo que se pidió ahora se cumple, aunque no hubiera nada que hacer (no se graba nada cuando Earshot no está en marcha); 1 cuando no se cumple (todavía está terminando) o la entrada era incorrecta (p. ej. <code>skip</code> sin <code>--yes</code> y sin consola).</details>
8. ¿Por qué `SearchCommand.Highlight` normaliza el texto carácter por carácter?
   <details><summary>Respuesta</summary>Para que el texto plegado tenga la misma longitud que el original, de modo que las posiciones de coincidencia encontradas en el texto sin acentos sean posiciones válidas en el texto mostrado; después cada tramo se escapa por separado para que las etiquetas de markup nunca desplacen los índices.</details>

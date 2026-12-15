# Arquitectura

[← Qué hace Earshot](01-what-earshot-does.md) · [Visión general](01-what-earshot-does.md) · [Inicio](../README.md) · Siguiente: [La vida de una reunión →](03-life-of-a-meeting.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página es el mapa. Muestra cómo está organizada la solución, por qué hay tres proyectos, cómo se ordenan las
carpetas y los namespaces, cómo varios procesos controlan **un único** grabador, quién inicia a quién, dónde viven
los datos, cómo se manejan el log y los errores, y qué partes de `Earshot.Core` dependen de cuáles. Cada módulo
tiene su propia página en [Módulos](../03-modules/README.md); esta página explica cómo encajan entre sí.

> 📖 **Desde cero:** [Proceso y thread](../08-concepts/process-and-thread.md),
> [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md) y
> [Comunicación entre procesos](../08-concepts/inter-process-communication.md) explican las ideas de Windows que
> usa esta página.

---

## Organización de la solución

```
Earshot/
├── Earshot.slnx                ← la solución (nuevo formato XML): 3 proyectos en /src/, 2 en /tests/
├── Directory.Build.props       ← ajustes que heredan todos los proyectos (framework, nullable, advertencias como errores...)
├── Directory.Packages.props    ← todas las versiones de paquetes NuGet, en un solo lugar (Central Package Management)
├── .editorconfig               ← estilo: namespaces con ámbito de archivo, 4 espacios, finales de línea LF
├── config.example.json         ← todas las claves de configuración con su valor por defecto (lo comprueba una prueba)
├── src/
│   ├── Earshot.Core/           ← biblioteca: toda la lógica, sin UI
│   ├── Earshot.Cli/            ← earshot.exe: comandos, dashboard, grabador en segundo plano, icono junto al reloj
│   └── Earshot.App/            ← earshot-app.exe: ventana WPF sobre el grabador
├── tests/
│   ├── Earshot.Tests/          ← pruebas xUnit de Core y Cli (solo audio sintético)
│   └── Earshot.App.Tests/      ← pruebas xUnit de la app (textos, temas, ajustes, páginas)
├── installer/                  ← instalador NSIS por usuario y su script de build
├── skills/analyze-meeting/     ← la skill del agente, incrustada en earshot.exe
├── .github/workflows/          ← CI, release automática, release
└── .signpath/                  ← configuración de la firma de código
```

### `Earshot.slnx`

`.slnx` es el formato de solución XML que sustituye al antiguo `.sln` de texto. Solo enumera los proyectos,
agrupados en las carpetas de solución `/src/` y `/tests/`, más los "Solution Items" (los dos archivos props,
`.editorconfig`, `.gitignore`). Nada del build depende de la solución: `dotnet build` de un proyecto funciona por
sí solo.

### `Directory.Build.props`

MSBuild importa automáticamente un archivo con este nombre en todos los proyectos que estén por debajo de su
carpeta. El de Earshot define:

```xml
<!-- v1 is Windows-only: WASAPI capture + registry-based microphone detection. -->
<TargetFramework>net11.0-windows</TargetFramework>
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
<LangVersion>latest</LangVersion>
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<InvariantGlobalization>false</InvariantGlobalization>
<Deterministic>true</Deterministic>
<DebugType>embedded</DebugType>
<!-- ... -->
<Version>0.1.0</Version>
<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
<!-- Normalizes source paths embedded in binaries (no local folder names in releases). -->
<ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
<PathMap Condition="'$(GITHUB_ACTIONS)' != 'true'">$(MSBuildThisFileDirectory)=/_/</PathMap>
```

Qué aporta cada línea:

| Ajuste | Por qué |
|---|---|
| `net11.0-windows` + `win-x64` | APIs de Windows (WASAPI, registro, Administrador de credenciales, icono WinForms junto al reloj, WPF) y un solo conjunto de runtimes nativos. |
| `Nullable=enable` + `TreatWarningsAsErrors` | Una posible desreferencia de `null` es un **error de build**, no una advertencia que se pueda ignorar. |
| `InvariantGlobalization=false` | Hacen falta culturas reales: la app habla tres idiomas y se formatean fechas. |
| `Deterministic`, `PathMap`, `ContinuousIntegrationBuild` | Mismo código fuente → mismo binario; ninguna ruta `C:\Users\<name>\...` dentro de los archivos publicados (privacidad). |
| `DebugType=embedded` | El PDB viaja dentro de la DLL: los stack traces del log tienen números de línea sin archivos extra. |
| `Version` 0.1.0 + `IncludeSourceRevision...=false` | La versión real la pasa el workflow de release; `AppInfo.Version` lee la versión informativa y corta todo lo que va después de `+`. |

### `Directory.Packages.props`

Con `ManagePackageVersionsCentrally=true`, los archivos de proyecto dicen `<PackageReference Include="NAudio.Wasapi" />`
**sin** versión; la versión vive una sola vez en este archivo. Así Core, Cli, App y las pruebas usan la misma
versión de todo. Los paquetes, agrupados por quién los usa:

| Usado por | Paquetes |
|---|---|
| Core: audio | `NAudio.Core`, `NAudio.Wasapi` 3.3.0 |
| Core: voz | `Whisper.net` 1.9.1 (los runtimes `Whisper.net.Runtime`, `.Vulkan` y el opcional `.Cuda` los referencia el Cli, que es el ejecutable que los carga) |
| Core: diarización | `org.k2fsa.sherpa.onnx` 2.0.3 |
| Core: proveedores de IA | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` |
| Cli | `Spectre.Console`, `Spectre.Console.Cli` 0.57.2 |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` |
| Pruebas | `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`, `Spectre.Console.Testing` |

La publicación (single-file, trimming, ReadyToRun) se configura en el `.csproj` de cada ejecutable y se explica en
[Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md) y [Compilar y publicar](../05-operations/01-build-and-publish.md).

---

## Tres proyectos, y por qué Core no tiene UI

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>earshot.exe<br/>Spectre.Console + icono WinForms"] --> CORE["Earshot.Core<br/>(biblioteca, sin UI)"]
    APP["Earshot.App<br/>earshot-app.exe<br/>WPF + MahApps"] --> CORE
    T1["Earshot.Tests"] --> CORE
    T1 --> CLI
    T2["Earshot.App.Tests"] --> APP
```

- **`Earshot.Core`** es una biblioteca de clases normal. Referencia paquetes de audio, de voz y de IA, pero
  **ningún** framework de UI: ni Spectre, ni WinForms, ni WPF. Se comunica con el exterior mediante valores de
  retorno, eventos (`RecordingEngine.TranscriptWritten`, `Log.Written`), callbacks `IProgress<T>` y archivos.
- **`Earshot.Cli`** (`AssemblyName` = `earshot`) es el ejecutable de consola. También usa Windows Forms, pero solo
  para el icono junto al reloj y el atajo de capturas de pantalla (`UseWindowsForms`, sin los usings globales de
  `System.Windows.Forms` y `System.Drawing`, "to avoid clashes with Spectre types").
- **`Earshot.App`** (`AssemblyName` = `earshot-app`) es un `WinExe` WPF.

Por qué importa la separación:

1. **Dos interfaces, un solo motor.** La app llegó después de la CLI (commit `38d84ea`, "Add the Earshot app, a
   window over the recorder"). Justo antes, el commit `7415205` movió "recorder control, the one-window lock and
   voice teaching" de la CLI a Core: "The command line and the coming app need the same pieces". Como Core no
   tenía UI, el movimiento fue una simple reubicación.
2. **Facilidad de prueba.** Core se puede probar con fakes (`IMicUsageSource`, `IAudioRecorder`, `ITranscriber`,
   `ISpeakerDiarizer`) y un `TimeProvider`, sin consola ni ventana. Mira [Pruebas](../04-tests/01-tests.md).
3. **Las restricciones de publicación son distintas.** La CLI usa trimming y se compila con ReadyToRun; WPF "does
   not support trimming", así que la app no (comentarios en ambos `.csproj`). Mantener la UI fuera de Core hace
   que Core siga siendo compatible con trimming.
4. **`InternalsVisibleTo`.** Core expone sus miembros `internal` a `Earshot.Tests`; Cli a `Earshot.Tests`; App a
   `Earshot.App.Tests`. Las pruebas pueden llegar a helpers `internal static` (p. ej. `LiveTranscription.MinCovered`,
   `EarshotPaths.KernelObjectName(name, home)`) sin hacerlos públicos.

---

## Carpetas, funcionalidades y namespaces

La regla es **una carpeta por funcionalidad**, y **el namespace sigue a la carpeta** (`Earshot.Core.Audio`,
`Earshot.Cli.Background`...). Los archivos usan namespaces con ámbito de archivo (`namespace X;`), exigidos por
`.editorconfig`. Una clase grande se puede dividir con `partial` en archivos con el nombre de cada parte:
`RecordingEngine.cs`, `RecordingEngine.Pause.cs`, `RecordingEngine.Queue.cs` (commit `75483ef`, "the engine's
pause and queue in files of their own").

### `src/Earshot.Core`

| Carpeta / archivo | Namespace | Qué hay ahí | Página del módulo |
|---|---|---|---|
| `Configuration/` | `Earshot.Core.Configuration` | `EarshotOptions` y sus secciones, `ConfigStore`, `ConfigValidator`, `ConfigPath` (claves con puntos), `LiveConfig`/`ConfigReloader`, `EarshotPaths`, `FileNameTemplate` | [core-configuration](../03-modules/core-configuration.md) |
| `Detection/` | `Earshot.Core.Detection` | Quién usa el micrófono (`AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `CompositeMicUsageSource`), `MicActivityTracker` (eventos de inicio/fin/cambio), títulos de reunión a partir de los títulos de ventana | [core-detection](../03-modules/core-detection.md) |
| `Audio/` | `Earshot.Core.Audio` | `DualTrackRecorder` (micrófono WASAPI + loopback), `TrackWriter`, `WavFile`/`PcmTrackReader`, `SampleConverter`, `AudioDevices`, `RestartBudget`, `MeetingAudioExporter` (MP3), `ReplayRecording` (una copia de prueba reproduce una reunión grabada como si fuera en vivo) | [core-audio](../03-modules/core-audio.md) |
| `Transcription/` | `Earshot.Core.Transcription` | `WhisperTranscriber`, VAD y regiones de voz, `ChunkCache`, filtros de eco y de alucinaciones, catálogo/recomendación/descarga/traslado de modelos, GPU y runtime CUDA, vocabulario, `TranscriptSegment`/`TranscriptMerger` | [core-transcription](../03-modules/core-transcription.md) |
| `Diarization/` | `Earshot.Core.Diarization` | `SherpaSpeakerDiarizer`, ventanas y su caché, `SpeakerLinker`, `SpeakerAssigner`, huellas de voz, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` | [core-diarization](../03-modules/core-diarization.md) |
| `Pipeline/` | `Earshot.Core.Pipeline` | `RecordingEngine` (el bucle siempre activo), `SessionInfo`/`SessionStore`, `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`/`LivePace`/`LiveTranscript` (`MeetingCompanion.cs`), `StatusFile`, `PauseState`, `SessionHook`, tipos de progreso | [core-pipeline](../03-modules/core-pipeline.md) |
| `Output/` | `Earshot.Core.Output` | `TranscriptWriter`, `TranscriptFormat`, `TranscriptLibrary` (lista y búsqueda), archivos de detalles de la reunión, `McpServer` | [core-output](../03-modules/core-output.md) |
| `Details/` | `Earshot.Core.Details` | Detalles de la reunión: `DetailsGenerator`, `LlamaServer`, `ApiDetails`, prompts y catálogos | [core-details](../03-modules/core-details.md) |
| `TaskDetection/` | `Earshot.Core.TaskDetection` | Detección de tareas (apagada por defecto): `TaskDetector` (el acompañante), `TaskPrompt`, `TaskModels`/`ITaskModel`, `TaskFile`/`TaskStore`, `AgentHandoff`, `TaskReplay` | [core-task-detection](../03-modules/core-task-detection.md) |
| `Platform/` | `Earshot.Core.Platform` | Pegamento con Windows: `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables`, `StartupRegistration`, `ApiKeyVault`, `Hotkey`, `Shell`, `AppPageRequest` | [core-platform](../03-modules/core-platform.md) |
| `Retention/` | `Earshot.Core.Retention` | `RetentionService` | [core-retention](../03-modules/core-retention.md) |
| `Updates/` | `Earshot.Core.Updates` | `UpdateService` (GitHub Releases, sustitución del exe en ejecución) | [core-updates](../03-modules/core-updates.md) |
| `Diagnostics/` | `Earshot.Core.Diagnostics` | `Log` | [core-shared](../03-modules/core-shared.md) |
| `Agents/` | `Earshot.Core.Agents` | `AgentConnector` (pone el servidor MCP de Earshot en la configuración de Claude y de Codex, y lo quita), `ClaudeDesktopConfig`, `CodexConfig` | [agent-skill](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect) |
| archivos de la raíz | `Earshot.Core` | `AppInfo` (nombre, versión), `Durations`, `HashedDownload`/`DownloadInterruptedException`, `JsonCacheFile`/`CacheKey`, `SafeFile` | [core-shared](../03-modules/core-shared.md) |

### `src/Earshot.Cli`

| Carpeta | Namespace | Qué hay ahí | Página del módulo |
|---|---|---|---|
| `Program.cs` | (top-level statements) | Configuración de la consola, limpieza tras una actualización, el `CommandApp` de Spectre con todos los comandos, liberación del lock del grabador, reinicio tras una actualización | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Commands/` | `Earshot.Cli.Commands` | Un archivo por comando o grupo de comandos (`RunCommand`, `StopCommand`, `ControlCommands` = pause/resume/skip, `RecordCommand`, `TranscribeCommand`, `ConfigCommands`, `ConnectCommand`, `TasksCommands` = `tasks replay`...) | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Background/` | `Earshot.Cli.Background` | `BackgroundMode` (inicia el grabador invisible), `TrayIcon` | [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Infrastructure/` | `Earshot.Cli.Infrastructure` | `Ui` (mensajes, carga de la configuración, comprobación de modelos), `Dashboard` (renderizado), `DashboardWindow`, `ConsoleWindow` (consola Win32), `CtrlCCancellation`, `StaMessageLoop`, `GlobalHotkey` (el atajo de tareas), `AfterUpdate`, `RestartRequest` | [cli-program-and-commands](../03-modules/cli-program-and-commands.md), [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Screenshots/` | `Earshot.Cli.Screenshots` | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` | [cli-screenshots](../03-modules/cli-screenshots.md) |

### `src/Earshot.App`

| Carpeta | Namespace | Qué hay ahí | Página del módulo |
|---|---|---|---|
| `App.xaml(.cs)` | `Earshot.App` | Arranque: una ventana a la vez, ventana de configuración inicial o ventana principal, reapertura tras una actualización | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `Services/` | `Earshot.App.Services` | `EngineClient` (habla con el grabador), `SettingsService`, `AppPreferences`, `ThemeService`, `AppUpdater`, `DetailsService`, `ModelSetup`, `DownloadEstimate`, `DownloadProblem`, `Dialogs` | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `ViewModels/` | `Earshot.App.ViewModels` | Un view-model por página, más `Common.cs` (`StatusMonitor`, `Notifier`) | [app-pages](../03-modules/app-pages.md) |
| `Views/` | `Earshot.App.Views` | Páginas y ventanas XAML | [app-pages](../03-modules/app-pages.md) |
| `Controls/`, `Themes/`, `Localization/` | `Earshot.App.Controls`, `.Localization` | `SettingRow`, `HelpButton`, convertidores; diccionarios de recursos claro/oscuro; `Loc` y los textos en tres idiomas | [app-shell-and-services](../03-modules/app-shell-and-services.md) |

---

## Helpers estáticos frente a instancias

Core tiene unas 60 `static class` y unas 40 clases de instancia. La elección sigue una regla sencilla que puedes
comprobar en cualquier archivo:

| Tipo | Cuándo | Ejemplos |
|---|---|---|
| **`static class`** | Funciones puras (entrada → salida, sin estado oculto) | `TranscriptMerger.Merge`, `EchoFilter.Remove`, `SpeakerAssigner.Assign`, `MicActivityTracker.Matches` (un helper `internal static`), `FileNameTemplate`, `ConfigPath` |
| **`static class`** | Recursos únicos por proceso, que realmente son globales | `Log` (un archivo de log), `EngineControl` (un lock del grabador por proceso), `FrontWindow` (un papel de ventana), `ChildProcessJob` (un job object, creado de forma perezosa), `EarshotPaths` |
| **`static class`** | Formatos de archivo pequeños que se leen/escriben en una sola llamada | `StatusFile`, `PauseState`, `MeetingVoices`, `WavFile`, `TaskStore`, `AppPageRequest` |
| **instancia** | Cosas con un ciclo de vida y recursos que liberar (`IDisposable`) | `DualTrackRecorder`, `TrackWriter`, `WhisperTranscriber` (un modelo cargado), `SherpaSpeakerDiarizer`, `LlamaServer` (un proceso hijo), `PcmTrackReader` |
| **instancia** | Cosas con un estado que cambia con el tiempo | `RecordingEngine`, `MicActivityTracker`, `LiveTranscription`, `ConfigReloader`, `SessionStore`, `TaskDetector` |
| **instancia detrás de una interfaz** | Puntos de inyección para las pruebas | `IMicUsageSource`, `IAudioRecorder`, `ITranscriber`, `ISpeakerDiarizer`, `IVoiceEmbedder`, `IMeetingTitleSource`, `ITaskModel`, `IMeetingCompanion` (también la forma en que la detección de tareas se conecta al motor) |

Las instancias se crean a mano (`new`), no con un contenedor de inyección de dependencias. La raíz de composición
del grabador es un solo método, `RunCommand.RunEngineAsync`:

```csharp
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

Fíjate en las **factorías** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): el motor crea un grabador nuevo para
cada reunión y un transcriptor nuevo para cada trabajo, y lo libera después, de modo que un modelo o un
dispositivo de audio se retiene solo mientras hace falta. Las pruebas pasan factorías que devuelven fakes.

`Companion` es la única pieza opcional: un `IMeetingCompanion` al que el motor pregunta el ritmo de sus pasadas en
vivo y al que cuenta lo que pasa con cada reunión, sin esperarlo nunca
([Detección de tareas](../03-modules/core-task-detection.md)). `ReplayRecording` solo se usa cuando están definidas
tanto `EARSHOT_HOME` como `EARSHOT_REPLAY`.

Los view-models de la app usan métodos `virtual` en `EngineClient` con el mismo fin: las pruebas crean una
subclase (mira `tests/Earshot.App.Tests/Support/Fakes.cs`).

---

## Un grabador, muchos controladores

Esta es la idea de arquitectura más importante de Earshot. **Exactamente un proceso graba**: el que se inició
como `earshot run --background` (o `earshot run --foreground`). Todo lo demás (el dashboard de la terminal, el
menú del icono junto al reloj, `earshot stop/pause/resume/skip/retry`, la app WPF, el servidor MCP) es un
**controlador** o un **visor** de ese único proceso.

```mermaid
flowchart LR
    subgraph REC["Proceso grabador (earshot.exe run --background)"]
        E[RecordingEngine]
        M(("mutex<br/>Local\Earshot.Run"))
        EV(("eventos<br/>Stop, Retry,<br/>Pause, Skip"))
        S[PublishStatusAsync]
    end
    SJ[("status.json")]
    PJ[("pause.json")]
    S -->|"cada 1 s"| SJ
    CLI["earshot stop / pause /<br/>resume / skip / retry"] -->|"Set()"| EV
    APP["earshot-app.exe<br/>EngineClient"] -->|"Set()"| EV
    CLI -->|escribe| PJ
    APP -->|escribe| PJ
    PJ -->|"se lee con el evento Pause"| E
    SJ --> APP
    SJ --> DASH["earshot (dashboard)"]
    SJ --> MCP["earshot mcp"]
    APP -.->|"TryOpenExisting = ¿en marcha?"| M
    CLI -.->|"TryOpenExisting = ¿en marcha?"| M
    TJ[("tasks.json<br/>(mutex Local\Earshot.Tasks)")]
    E -->|"detección de tareas"| TJ
    APP -->|"enviada, descartada, en pausa"| TJ
```

Los mecanismos, cada uno de [Comunicación entre procesos](../08-concepts/inter-process-communication.md):

| Necesidad | Mecanismo | Código |
|---|---|---|
| "¿Está en marcha el grabador?" y "solo puede haber uno" | Un **mutex con nombre** usado como señal de presencia | `EngineControl.TryAcquire`, `IsRunningElsewhere` |
| "Detente", "reintenta los fallidos", "vuelve a leer la pausa", "omite esta reunión" | **Eventos con nombre de reinicio automático** | `EngineControl.Request*` / `Listen*` |
| "¿Qué está haciendo?" | Un **archivo JSON** reescrito cada segundo | `StatusFile.Write` / `Read` |
| Datos que acompañan a una orden (hasta cuándo pausar) | Un **archivo JSON** + un evento para decir "vuelve a leerlo" | `PauseState` + `RequestPauseReload` |
| Dos escritores de un mismo archivo (el grabador añade tareas, la app las marca como enviadas o descartadas) | Un **mutex con nombre** `Local\Earshot.Tasks`, tomado mientras se lee, se cambia y se escribe; se espera hasta 30 s y nunca se escribe sin él (en su lugar, `IOException`) | `TaskStore.Update`, `UpdateMeeting`, `Move` |
| "Abre la app en esta página" (un globo del icono junto al reloj sobre una tarea) | Un **archivo pequeño** que se lee una vez | `AppPageRequest` (`open-page.txt`, se ignora pasado un minuto) |

### El lock: `EngineControl`

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
// ...
/// <summary>True when another process runs the recorder (holds its lock).</summary>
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

/// <summary>Takes the recorder's lock for this process; false when another process holds it.</summary>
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

Línea a línea:

- `KernelObjectName("Run")` da `Local\Earshot.Run` (o `Local\Earshot.Run.<16 hex chars>` con `EARSHOT_HOME`).
  `Local\` significa "en mi sesión de inicio de sesión", así que dos usuarios conectados en el mismo PC tienen
  cada uno su propio grabador. Mira [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md).
- `IsRunningElsewhere` **no** espera por el mutex. Solo pregunta "¿existe un objeto con este nombre?". Un objeto
  de kernel existe mientras haya al menos un handle abierto hacia él, y el grabador mantiene su handle abierto
  durante toda su vida. Cuando el grabador termina (incluso por un fallo), Windows cierra sus handles y el nombre
  desaparece.
- `TryAcquire` crea el mutex. `createdNew` es la respuesta real: `true` significa que nadie lo tenía. Cuando es
  `false`, el handle se cierra enseguida, para que este proceso no mantenga vivo el objeto.
- La primera línea de `IsRunningElsewhere` responde `false` dentro del propio grabador, de modo que el código que
  comprueba "¿hay otro grabador en marcha?" nunca se ve a sí mismo.

`Program.cs` libera el lock en un `finally` que envuelve todo el comando, antes de que un reinicio por
actualización inicie la siguiente versión:

```csharp
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}
```

`Release` llama a `ReleaseMutex()` dentro de `try/catch (ApplicationException)`: un mutex pertenece al **thread**
que lo tomó, y después de un `await` el código puede estar ejecutándose en otro thread, donde `ReleaseMutex`
lanza una excepción. Ignorarla es seguro aquí porque el mutex se usa como señal de presencia: lo que importa es
`Dispose()`, que cierra el handle y deja que el nombre desaparezca. (`FrontWindow`, más abajo, necesita una
propiedad real y resuelve el problema del thread de otra manera.)

### Las señales: eventos con nombre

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

private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

- El **grabador crea** cada evento (`new EventWaitHandle(..., name)` crea o abre) cuando empieza a escuchar. Un
  **controlador solo lo abre** (`TryOpenExisting`); si no existe, ningún grabador está escuchando, y `Request*`
  devuelve `false` ("Earshot is not running").
- `AutoReset`: un `Set()` libera exactamente una espera y el evento vuelve solo al estado no señalado.
- `ThreadPool.RegisterWaitForSingleObject` espera **sin un thread dedicado**: el thread pool vigila muchos
  handles a la vez y ejecuta el callback en un thread del pool cuando el evento se señala. `once: true` para Stop
  (con una detención basta), `false` para los demás (pueden llegar muchas veces).

La conexión en `RunCommand.RunEngineAsync`:

```csharp
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
// ...
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

Un evento **no lleva datos**. Cuando hacen falta datos, primero van a un archivo. "Pausar durante 30 minutos" es:

```mermaid
sequenceDiagram
    participant C as earshot pause --minutes 30
    participant F as pause.json
    participant R as Grabador
    C->>F: PauseState.Write(LocalDir, now+30min)
    C->>R: EngineControl.RequestPauseReload() (Set del evento)
    R->>F: ApplySavedPause() → PauseState.Read
    R->>R: PauseUntil(until): EndSession, estado = Paused
    Note over R: el siguiente status.json muestra PausedUntil
```

El archivo también hace que la pausa **sobreviva a un reinicio** (una actualización automática reinicia el
grabador; este lee `pause.json` al arrancar en `RunAsync` → `ApplySavedPause`), y por eso se eligió en lugar de
pasar la duración de alguna otra forma (commit `f13cf13`: "the pause is saved, so a restart (e.g. an automatic
update) stays paused").

### El estado: `status.json`

El grabador publica un `StatusSnapshot` cada segundo:

```csharp
private static async Task PublishStatusAsync(Func<StatusSnapshot> snapshot, Task engineTask)
{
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
}
```

`StatusFile.Write` pasa por `SafeFile.WriteAllTextAtomic` (escribe `status.json.tmp` y luego
`File.Move(..., overwrite: true)`), así que un lector ve la instantánea antigua o la nueva, nunca la mitad de una.
Mira [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md). Los lectores lo abren con
`FileShare.ReadWrite | FileShare.Delete` para no bloquear nunca el movimiento del escritor, y tratan cualquier
error de E/S o de JSON como "sin estado" (`null`).

Con la detección de tareas activada, la instantánea también tiene `Tasks`, un `TaskDetectionStatus` escrito por
`TaskDetector.Status()`:

| Campo | Contenido |
|---|---|
| `State` | `setup` (el modelo no se puede usar: sin clave, sin descargar, transcripción apagada), `ready`, `listening`, `paused`, `error`, `finishing` |
| `Count`, `New` | Cuántas tareas tiene la reunión actual (o la última), y cuántas siguen siendo nuevas |
| `Revision` | La revisión del archivo de tareas: la app vuelve a leer el archivo solo cuando cambia |
| `File`, `LiveTranscript` | Rutas del `tasks.json` y del `live.md` de la reunión (las herramientas MCP `list_tasks` y `live_transcript` los leen) |
| `Model`, `Problem`, `Paused` | El nombre del modelo, por qué no puede ejecutarse o por qué falló la última comprobación, y si el usuario pausó la detección para esta reunión |

**Nunca lo que se dijo**: solo conteos y rutas. Con la detección apagada, `Tasks` es `null`.

Una instantánea más antigua que `StatusSnapshot.StaleAfter` (5 s) se considera **caducada**: el archivo puede
haber quedado de un grabador que se mató antes de que su `finally` lo borrara. Por eso todo lector comprueba
**ambas cosas**, el mutex y la antigüedad:

```csharp
// EngineClient (the app)
public virtual StatusSnapshot? Status()
{
    if (!IsRunning)
    {
        return null;
    }

    var status = StatusFile.Read();
    return status is null || status.IsStale(DateTimeOffset.Now) ? null : status;
}
```

### El lado de la app: `EngineClient`

[`EngineClient`](../../../../src/Earshot.App/Services/EngineClient.cs) es todo el contacto de la app con el
grabador. Cada método corresponde a uno de los mecanismos anteriores:

| Método | Hace |
|---|---|
| `IsRunning` | `EngineControl.IsRunningElsewhere()` |
| `Status()` | `StatusFile.Read()` salvo que esté caducado o no haya grabador en marcha |
| `Start()` | inicia `earshot.exe run --background` con `EARSHOT_BACKGROUND=1` y `CreateNoWindow`, y luego `EngineControl.WaitUntilRunning(20 s)` |
| `Stop()` | `RequestStop()` y luego `WaitUntilStopped(30 s)` |
| `Restart()` | `Stop() && Start()` (ajustes que necesitan un reinicio) |
| `Pause(d)` / `Resume()` | escribe o borra `pause.json`, y luego `RequestPauseReload()` |
| `Skip()` / `RetryFailed()` | `RequestSkip()` / `RequestRetry()` |
| `RunCli(args)` | ejecuta `earshot.exe <args>` oculto y espera hasta 10 min (se usa para `earshot update`) |

El comentario de la clase enuncia el diseño: "The app never records by itself."

### Una ventana a la vez: `FrontWindow`

Un segundo lock, independiente, decide quién es dueño de **la ventana de Earshot** (la app o el dashboard de la
terminal). Usa un mutex `Local\Earshot.Dashboard` y dos eventos, `.Show` y `.Close`. A diferencia del lock del
grabador, este necesita una propiedad real (`WaitOne` con un tiempo límite, para esperar a una ventana que se está
cerrando), y un mutex pertenece al thread que lo tomó, así que:

```csharp
// A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
// threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
```

El thread que lo retiene espera en tres handles con `WaitHandle.WaitAny([stop, show, close])` y llama de vuelta a
la UI. La app pide a un dashboard abierto que se cierre (`FrontWindow.RequestClose()`) y luego reclama el papel,
esperando hasta 5 s. La mecánica completa está en [CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md) y
[App: estructura y servicios](../03-modules/app-shell-and-services.md).

---

## Modelo de procesos

Quién inicia a quién, en un día normal:

```mermaid
flowchart TB
    LOGON((Inicio de sesión)) -->|"HKCU Run: earshot.exe run --background"| L1["earshot.exe (consola, visible un momento)"]
    L1 -->|"BackgroundMode.Start()<br/>CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1"| REC["earshot.exe run --background<br/>EL GRABADOR"]
    L1 -->|termina| X1(( ))
    USER((Tú)) -->|"earshot"| D["earshot.exe (dashboard)"]
    D -->|"lo inicia si no está en marcha"| REC
    USER -->|"menú Inicio"| APP["earshot-app.exe"]
    APP -->|"EngineClient.Start() si no está en marcha"| REC
    APP -->|"RunCli('update')"| UPD["earshot.exe update"]
    REC -->|"Details.Generate o TaskDetection (local)"| LS["llama-server.exe<br/>(en un job object)"]
    REC -->|"Output.OnSessionComplete"| CMD["cmd.exe /d /s /c ..."]
    REC -->|"tras una actualización"| REC2["nuevo earshot.exe run --background<br/>--after-update &lt;pid&gt;"]
    TRAY["icono junto al reloj: Open Earshot,<br/>o un globo de tarea (open-page.txt)"] -->|"Shell.Open"| APP
    APP -->|"un clic en Enviar: codex:// claude://"| AGAPP["app de Codex / Claude"]
    AGENT((Agente de IA)) -->|stdio| MCP["earshot.exe mcp"]
```

Los papeles de `earshot.exe`, decididos en `RunCommand.ExecuteAsync`:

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

if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}

// Interactive default: background recorder + dashboard in this window.
```

| Invocación | `EARSHOT_BACKGROUND` | Papel |
|---|---|---|
| `earshot run --background` desde una consola (p. ej. al iniciar sesión) | no definida | **Lanzador**: inicia una copia invisible de sí mismo y termina. |
| `earshot run --background` iniciado por `BackgroundMode.Start` / `EngineClient.Start` / un reinicio por actualización | `1` | **Grabador** con icono junto al reloj (`EngineHostMode.Tray`). |
| `earshot run --foreground` | — | **Grabador** dentro de esta consola con un estado en vivo (`LiveConsole`). |
| `earshot` / `earshot run` con la salida redirigida | — | **Grabador** que imprime una línea y después solo el log (`Console`). |
| `earshot` / `earshot run` interactivo | — | **Dashboard**: se asegura de que el grabador esté en marcha y luego muestra `status.json` dos veces por segundo. |
| cualquier otro comando | — | Herramienta de vida corta; habla con el grabador mediante los mecanismos anteriores cuando hace falta. |

Por qué existe el paso del lanzador: un programa iniciado por la clave `Run` es un programa de **consola**, así que
Windows le da una ventana de consola. El grabador no debe tener ninguna. `BackgroundMode.Start()` vuelve a lanzar
el mismo ejecutable con `CreateNoWindow = true` (el flag Win32 `CREATE_NO_WINDOW`) y una variable de entorno que
le dice al hijo su papel (commit `bab1ddf`, "Run in the background with a notification-area (tray) icon").

### Threads dentro del grabador

| Thread | Creado por | Ejecuta |
|---|---|---|
| Thread principal | .NET | `Program.cs` hasta el primer `await`, y luego espera a que `Main` termine |
| Threads del thread pool | continuaciones `async`, `Task.Run` | bucle del motor, bucle del worker, publicador del estado, recargador de la configuración, bucle de actualizaciones, bucle de retención, callbacks de eventos, pasadas en vivo, comprobaciones de tareas |
| "Earshot tray" (STA) | `StaMessageLoop` | bucle de mensajes de WinForms: `NotifyIcon`, menú, temporizador de refresco de 1 s |
| "Earshot screenshots" (STA) | `StaMessageLoop` | la ventana oculta que recibe el atajo de teclado global |
| "Earshot task" (STA) | `GlobalHotkey` | la ventana oculta que recibe `TaskDetection.Hotkey` (`Shift+Win+K`); solo mientras la detección de tareas está activada |
| Threads de captura WASAPI | NAudio | callbacks `DataAvailable` del micrófono y del loopback |
| Threads nativos | whisper.cpp, sherpa-onnx | inferencia de los modelos |

Todo el tema se enseña en [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md).

### Procesos hijos

| Hijo | Iniciado por | ¿Atado a la vida de Earshot? |
|---|---|---|
| `llama-server.exe` | `LlamaServer.StartAsync` (grabador, app o `earshot details run`; también `TaskModels.CreateAsync` para la detección de tareas con el modelo local, detenido cuando termina la reunión) | **Sí**: `ChildProcessJob.Add` lo mete en un job con `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`, así que muere aunque Earshot falle. `DisposeAsync` también lo mata explícitamente. |
| `cmd.exe` que ejecuta `Output.OnSessionComplete` | `SessionHook.RunAsync` | **No**: "the command keeps running" tras el tiempo límite de vigilancia de 30 minutos; es el comando del usuario. |
| El grabador | el lanzador, el dashboard, la app | **No**: debe sobrevivirles (cerrar la ventana nunca detiene la grabación). |
| La siguiente versión tras una actualización | `UpdateService.Restart` | **No**: sustituye al proceso actual. |
| `earshot.exe <command>` | la app (`EngineClient.RunCli`) | No; la app lo espera (10 min como máximo). |
| La app de Codex o de Claude, o una herramienta del usuario (`TaskDetection.Tools`) | la app, con un clic (`AgentHandoff.Open`: el enlace a través del shell) | **No**: es la app del usuario; Earshot solo le entrega el prompt. |
| `claude mcp add` / `claude mcp remove` (el comando del propio Claude Code) | `AgentConnector`, en `earshot connect claude` | Se espera, y se termina al cabo de un minuto. |

---

## Carpetas de datos y modo portátil

Todas las rutas vienen de [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs); la tabla
de todos los archivos está en [Qué hace Earshot › Archivos en disco](01-what-earshot-does.md#archivos-en-disco).

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;

/// <summary>Roaming data (configuration).</summary>
public static string ConfigDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Earshot");

/// <summary>Machine-local data (models, logs, recordings, updates).</summary>
public static string LocalDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Earshot");
```

La **separación entre roaming y local** sigue las convenciones de Windows: `%APPDATA%` (Roaming) puede seguir al
usuario a otro equipo de un dominio; `%LOCALAPPDATA%` se queda en esta máquina. Los ajustes son pequeños y
personales (viajan); los modelos ocupan gigabytes y las grabaciones son privadas y grandes (se quedan).

`EARSHOT_HOME` sustituye ambas por una sola carpeta. Desde el commit `a8bd62d` también renombra todos los
**objetos de kernel**, para que una copia portátil o de pruebas pueda ejecutarse *junto a* la instalada:

```csharp
internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

La carpeta se normaliza (ruta completa, sin barra final, en mayúsculas) para que `C:\EarshotA` y `c:\earshota\`
den el mismo nombre (prueba `KernelObjectNameTests`), y luego se le calcula un hash: una ruta puede contener
caracteres que un nombre de objeto de kernel no admite (`\` tiene un significado ahí), y el hash mantiene corto el
nombre. 8 bytes = 16 caracteres hexadecimales. El mismo `InstanceName` da nombre al valor del registro de inicio
(commit `ffd3ac5`) y al prefijo del almacén de claves de API.

---

## Configuración en vivo

El grabador lee `config.json` una vez al arrancar, y luego `ConfigReloader.RunAsync` comprueba la hora de última
escritura del archivo cada 2 s. Un cambio válido se aplica **sustituyendo secciones enteras** del objeto
`EarshotOptions` compartido:

```csharp
current.Model = fresh.Model;
current.Transcription = fresh.Transcription;
current.Trigger = fresh.Trigger;
current.Audio = fresh.Audio;
current.Output = fresh.Output;
current.Retention = fresh.Retention;
current.Details = fresh.Details;
current.TaskDetection = fresh.TaskDetection;
```

Esto funciona porque cada componente **lee su sección la próxima vez que la necesita** (`_options.Transcription...`
en la siguiente transcripción) en lugar de copiar los valores al construirse. Asignar una referencia es atómico en
.NET, así que un lector en otro thread ve la sección antigua o la nueva. El bucle de detección del motor incluso
detecta la sustitución por referencia:

```csharp
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(...);
}
```

Los ajustes **sobre los que se construyen** los bucles en ejecución no pueden cambiar en vivo: `Trigger.Mode`,
`Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, y las secciones enteras `Screenshots` y
`Updates` (`LiveConfig.RestartOnly`). Sus valores en uso se copian de vuelta en el objeto nuevo antes de la
sustitución, y el log dice "Restart Earshot to apply: ..." una vez por ajuste (commit `8dfc783`). Detalles en
[Configuración](../03-modules/core-configuration.md).

---

## Log

[`Log`](../../../../src/Earshot.Core/Diagnostics/Log.cs) es un logger estático de 100 líneas, a propósito: sin
framework de logging, sin archivo de configuración.

```csharp
private static void Write(LogLevel level, string message, bool force)
{
    if (level < MinimumLevel && !force)
    {
        return;
    }

    var entry = new LogEntry(DateTimeOffset.Now, level, message);
    try
    {
        lock (Gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
            File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
        }
    }
    catch (IOException)
    {
        // Logging must never break recording.
    }
    catch (UnauthorizedAccessException)
    {
    }

    if (!force)
    {
        Written?.Invoke(entry);
    }
}
```

| Característica | Cómo |
|---|---|
| Un archivo por día | `earshot-yyyyMMdd.log` en `LogsDir`; `Log.Prune()` borra los archivos de más de 14 días en cada arranque de la CLI; la retención también los poda. |
| Niveles | `Debug`, `Info`, `Warning`, `Error`; mínimo `Info`, o `EARSHOT_LOG_LEVEL=Debug`. |
| Excepciones | `Log.Error(msg, ex)` escribe `msg | Type: Message` (una línea). `Log.Exception(msg, ex)` escribe el stack trace completo, de forma forzada, solo en el archivo. |
| Flujo en vivo | El evento `Written`. El grabador guarda las últimas 8 entradas (`RunCommand.EventLines`) y las publica en `status.json`, que es como el dashboard muestra los "eventos recientes". `Log.Exception` no lo dispara, así que los stack traces nunca llegan al archivo de estado. |
| Seguridad entre threads | `lock (Gate)` dentro de un proceso. Varios procesos de Earshot añaden al mismo archivo diario; una colisión hace que `AppendAllText` lance `IOException`, que se descarta (la línea se pierde, el programa sigue). |
| Privacidad | "By design it only receives operational metadata: never write transcript text or audio content here." |

Otro código vuelve a analizar dos mensajes (el dashboard los colorea, `earshot gpu status` encuentra la última
carga de modelo). Se escriben **y** se reconocen en un solo lugar cada uno, `EngineEvents` y `ModelLoadLog`, de
modo que un cambio de redacción no puede romper en silencio al lector (commit `fcd216b`).

---

## Estilo de manejo de errores

Lee unos cuantos archivos y verás los mismos patrones por todas partes:

1. **Filtros de excepción que nombran los fallos esperados.** No `catch (Exception)`, sino
   `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)`. Las excepciones inesperadas
   siguen saliendo a la superficie.
2. **Degradar, nunca perder la reunión.** Un fallo en un paso secundario se registra en el log y se conserva el
   resultado principal: falla la diarización → etiqueta genérica *Others* ("A diarization failure never loses the
   transcript"); fallan las huellas de voz → hablantes numerados; falla la exportación del audio → la
   transcripción se escribe igualmente ("the transcript must never be lost because of its audio"); falla el icono
   junto al reloj → "recording keeps working without it"; falla el log → "Logging must never break recording".
3. **Helpers que "nunca lanzan" en las fronteras.** `SessionHook.RunAsync` ("Never throws"), `StatusFile.Read`
   (devuelve `null`), `PauseState.Read`, `SafeFile.Try*`. Quien los llama no necesita un `try`.
4. **Persistir el estado antes del trabajo arriesgado.** `SessionTranscriber.TranscribeAsync` guarda
   `Status = Transcribing` y `Attempts++` **antes** de cargar Whisper, de modo que un fallo durante la
   transcripción se cuenta (la protección contra bucles de fallos). Ante `OperationCanceledException` devuelve la
   sesión a `Pending` y deshace el intento.
5. **Cancelar no es un error.** `catch (OperationCanceledException) when (token.IsCancellationRequested)` es el
   modismo para "nos pidieron parar". Mira [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md).
6. **Errores para el usuario en el borde.** En la CLI, un único manejador de excepciones en `Program.cs` imprime
   `✗ message` y devuelve el código de salida 1, y solo registra en el log los errores reales (no una entrada
   incorrecta: commit `b66799f`). En la app, `DispatcherUnhandledException` registra en el log, muestra un cuadro
   de mensaje y marca la excepción como manejada para que la ventana siga abierta.
7. **Resultados tipados para los problemas esperados.** `InstallResult`, `VoiceProblem`, `LiveConfig.Result`,
   `ConfigValidator.Validate` devolviendo una lista de mensajes: quien llama decide cómo decírselo al usuario, en
   su idioma.

---

## Mapa de dependencias de `Earshot.Core`

Las flechas significan "usa un tipo de" (obtenido de las directivas `using` y de referencias relativas al
namespace como `Output.TranscriptWriter`). `Diagnostics` (el log) y `Configuration` los usa casi todo, y se
dibujan aparte para que la imagen se pueda leer.

```mermaid
flowchart TB
    Pipeline --> Detection
    Pipeline --> Audio
    Pipeline --> Transcription
    Pipeline --> Diarization
    Pipeline --> Output
    Pipeline --> Details
    Diarization --> Transcription
    Diarization --> Audio
    Diarization -.->|InlineProgress| Pipeline
    Transcription --> Audio
    Transcription -.->|catálogo de modelos| Details
    Details --> Output
    Details --> Transcription
    Details --> Platform
    Output --> Transcription
    Output -.->|StatusSnapshot| Pipeline
    Audio -.->|SessionInfo| Pipeline
    Retention --> Output
    Retention --> Pipeline
    Retention --> Audio
    Retention --> TaskDetection
    Updates --> Platform
    TaskDetection --> Pipeline
    TaskDetection --> Output
    TaskDetection --> Transcription
    TaskDetection --> Details
    TaskDetection --> Platform
    TaskDetection --> Audio
    Pipeline -.->|TaskDetectionStatus| TaskDetection
    Output -.->|"TaskStore (MCP)"| TaskDetection
    Audio -->|"ReplayRecording"| Detection
```

```mermaid
flowchart LR
    ALL["todas las carpetas"] --> Diagnostics
    ALL --> Configuration
    Diagnostics -->|EarshotPaths| Configuration
    Configuration -.->|"Hotkey (validación)"| Platform
    Configuration -.->|"catálogos (validación)"| Details
    Configuration -.->|"MeetingTitle.Slug"| Detection
    Configuration -.->|"AgentHandoff.LinkProblem (validación)"| TaskDetection
    Platform --> Configuration
```

Lo que te dice el mapa:

- **`Pipeline` es el centro.** Es la única carpeta que usa Detection, Audio, Transcription, Diarization, Output y
  Details a la vez: orquesta; las demás hacen una sola tarea cada una.
- **`Detection` es una hoja** (solo escribe en el log). Se puede entender y probar por separado.
- **`TaskDetection` está al lado de `Pipeline`, no dentro.** El motor solo la conoce como un `IMeetingCompanion`
  (declarado en `Pipeline`); la CLI la conecta. Apagada, no cambia nada del orden de arriba.
- **Las flechas punteadas son referencias hacia atrás**: tipos pequeños usados "hacia arriba" (`Audio` →
  `Pipeline.SessionInfo` en `MeetingAudioExporter`; `Output` → `Pipeline.StatusSnapshot` en `McpServer`;
  `Diarization` → `Pipeline.InlineProgress`; `Configuration` → `Details`/`Platform`/`Detection` para la validación
  y los nombres de archivo; `Pipeline` → `TaskDetection.TaskDetectionStatus` en `StatusSnapshot`; `Output` →
  `TaskStore` en `McpServer`; `Configuration` → `AgentHandoff.LinkProblem` para comprobar `TaskDetection.Tools`). Forman ciclos entre namespaces. Dentro de un mismo ensamblado eso compila sin
  problema; solo importaría si alguna vez una carpeta se moviera a su propio proyecto.
- **Los helpers de la raíz** (`SafeFile`, `CacheKey`, `HashedDownload`, `AppInfo`) se usan desde varias carpetas y
  no dependen de nada más que de .NET (y de `Log`).

Los ejecutables dependen solo de Core (`ProjectReference`), nunca uno del otro. La app encuentra `earshot.exe` en
tiempo de ejecución, junto a sí misma (`Executables.FindCli`, que se puede sobrescribir con `EARSHOT_CLI`).

---

## Autoevaluación

1. ¿Por qué los paquetes de runtime de Whisper (`Whisper.net.Runtime`, `.Vulkan`) los referencia `Earshot.Cli` y
   no `Earshot.Core`?
   <details><summary>Respuesta</summary>Son bibliotecas nativas que deben copiarse junto al ejecutable que las carga (y empaquetarse en su archivo único). Core solo necesita la API administrada (`Whisper.net`). El ejecutable decide qué runtimes nativos se distribuyen.</details>
2. Un controlador llama a `EngineControl.RequestStop()` y obtiene `false`. ¿Qué significa?
   <details><summary>Respuesta</summary>`EventWaitHandle.TryOpenExisting` no encontró ningún evento con ese nombre: ningún grabador ha registrado un listener de detención, así que no hay ninguno en marcha (en esta sesión de inicio de sesión y esta carpeta de datos).</details>
3. ¿Por qué `FrontWindow` dedica un thread a su mutex y `EngineControl` no?
   <details><summary>Respuesta</summary>`FrontWindow` necesita una propiedad real (espera con `WaitOne` y debe hacer `ReleaseMutex` después), y un mutex pertenece al thread que lo tomó; el código de UI y las continuaciones de `await` saltan de thread. `EngineControl` usa el mutex solo como señal de presencia (¿existe el nombre?), así que el thread dueño no importa; basta con cerrar el handle.</details>
4. ¿Qué ajustes no pueden cambiar mientras el grabador está en marcha, y por qué?
   <details><summary>Respuesta</summary>`Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*` y `Updates.*`: los bucles, temporizadores, el atajo de teclado y las carpetas en uso se construyen a partir de ellos al arrancar (`LiveConfig.RestartOnly`).</details>
5. ¿Qué se rompería si `StatusFile.Write` escribiera el archivo directamente en lugar de a través de un archivo `.tmp` y un movimiento?
   <details><summary>Respuesta</summary>Un lector (app, dashboard, icono junto al reloj) podría abrir el archivo mientras está escrito a medias y no lograr analizarlo, mostrando "no está en marcha" por un momento. El movimiento atómico hace que los lectores vean la instantánea antigua o la nueva.</details>
6. Hay dos usuarios conectados en el mismo PC (cambio rápido de usuario). ¿Pueden tener ambos un grabador?
   <details><summary>Respuesta</summary>Sí. Los nombres empiezan por `Local\`, que es por sesión de inicio de sesión, así que cada sesión tiene su propio mutex `Earshot.Run` y sus propios eventos.</details>
7. ¿Por qué `RecordingEngine` recibe un `Func<IAudioRecorder>` en lugar de un `IAudioRecorder`?
   <details><summary>Respuesta</summary>Un grabador retiene dispositivos de audio y archivos; el motor crea uno por reunión y lo libera cuando la reunión termina. Las pruebas pasan una factoría que devuelve fakes.</details>

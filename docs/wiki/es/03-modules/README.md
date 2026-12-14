# Módulos

[← Apps de consola con Spectre](../02-fundamentals/09-console-apps-with-spectre.md) · [Inicio](../README.md) · Siguiente: [Configuración →](core-configuration.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

El código de Earshot vive en tres proyectos. Cada **carpeta** de un proyecto es un módulo: un grupo de clases que
responden a una pregunta. Esta página es el mapa: qué responde cada módulo, cuáles son sus clases principales y
cómo dependen los módulos unos de otros.

## Los módulos

### `Earshot.Core` — todo lo que no es una ventana

| Módulo | La pregunta que responde | Clases principales |
|---|---|---|
| [Configuración](core-configuration.md) | ¿Qué eligió el usuario y dónde vive cada archivo? | `EarshotOptions`, `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotPaths`, `FileNameTemplate` |
| [Detección](core-detection.md) | ¿Hay una reunión en curso ahora mismo, en qué app y cómo se llama? | `MicActivityTracker`, `AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `MeetingTitle`, `WindowTitleSource` |
| [Audio](core-audio.md) | ¿Cómo grabamos el micrófono y el sonido del equipo como dos pistas alineadas, y cómo las guardamos de forma segura? | `DualTrackRecorder`, `TrackWriter`, `WavFile`, `SampleConverter`, `MeetingAudioExporter`, `AudioDevices` |
| [Transcripción](core-transcription.md) | ¿Cómo se convierte una pista en líneas de texto con sus tiempos? | `WhisperTranscriber`, `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `GpuDevices`, `CudaRuntime`, `EchoFilter`, `HallucinationFilter`, `VocabularyList`, `ChunkCache` |
| [Diarización](core-diarization.md) | ¿Quién de los demás participantes dijo cada línea? ¿Es alguien que conocemos? | `SpeakerDiarizer`, `SpeakerLinker`, `SpeakerAssigner`, `VoiceEmbedder`, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` |
| [Pipeline](core-pipeline.md) | ¿Cómo trabajan juntas la detección, la grabación, la transcripción y la salida, una reunión tras otra? | `RecordingEngine` (tres archivos parciales), `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`, `StatusFile`, `SessionHook`, `SessionInfo` |
| [Salida](core-output.md) | ¿Cómo es una transcripción, cómo encontramos reuniones pasadas y cómo las leen los agentes de IA? | `TranscriptWriter`, `TranscriptLibrary`, `TranscriptFormat`, `MeetingDetails`, `McpServer` |
| [Detalles de la reunión](core-details.md) | ¿Quién escribe el asunto, las etiquetas, las personas y el resumen de cada reunión? | `DetailsGenerator`, `DetailsPrompt`, `LlamaServer`, `ApiDetails`, `ApiCatalog`, `DetailsCatalog`, `DetailsSetup` |
| [Detección de tareas](core-task-detection.md) | Mientras se graba una reunión, ¿qué tareas pidió alguien, y cómo llegan a la app de Codex o de Claude? | `TaskDetector`, `TaskPrompt`, `TaskModels`, `TaskStore`, `AgentHandoff`, `TaskReplay` |
| [Plataforma](core-platform.md) | ¿Qué piezas específicas de Windows necesita Earshot? | `EngineControl`, `Hotkey`, `FrontWindow`, `StartupRegistration`, `ApiKeyVault`, `ChildProcessJob`, `Executables`, `Shell`, `AppPageRequest` |
| [Retención](core-retention.md) | ¿Qué archivos antiguos se pueden borrar y cuáles no se deben borrar nunca? | `RetentionService` |
| [Actualizaciones](core-updates.md) | ¿Hay una versión más nueva y cómo la instalamos de forma segura? | `UpdateService`, `HashedDownload` |
| [Helpers compartidos](core-shared.md) | Piezas pequeñas que se usan en todas partes | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `Durations` |

### `Earshot.Cli` — `earshot.exe`

| Módulo | La pregunta que responde | Clases principales |
|---|---|---|
| [Programa y comandos](cli-program-and-commands.md) | ¿Qué hace cada `earshot <command>`? | `Program`, una clase por comando en `Commands/` |
| [Segundo plano e icono junto al reloj](cli-background-and-tray.md) | ¿Cómo vive el grabador junto al reloj y cómo se muestra su panel? | `BackgroundMode`, `TrayIcon`, `Dashboard`, `DashboardWindow`, `StaMessageLoop`, `CtrlCCancellation` |
| [Capturas de pantalla](cli-screenshots.md) | ¿Cómo lleva `Shift+Win+X` la diapositiva que está en pantalla a la transcripción? | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` |
| [Skill para agentes](agent-skill.md) | ¿Qué aprende un agente de IA para programar con `analyze-meeting`, cómo se instala y cómo se conectan Claude y Codex a las reuniones? | `SKILL.md`, `SkillCommand`, `AgentConnector`, `ConnectCommand` |

### `Earshot.App` — `earshot-app.exe`

| Módulo | La pregunta que responde | Clases principales |
|---|---|---|
| [Shell y servicios](app-shell-and-services.md) | ¿Cómo arranca la ventana, cómo sigue el tema y el idioma de Windows y cómo controla el grabador? | `App`, `EngineClient`, `SettingsService`, `ThemeService`, `Loc`, `Strings`, `SettingRow`, `HelpButton` |
| [Páginas](app-pages.md) | ¿Qué muestra y qué hace cada página? | `MainViewModel`, `HomeViewModel`, `MeetingsViewModel`, `TasksViewModel`, `AiViewModel`, `TaskSettingsViewModel`, `VoicesViewModel`, ... y sus vistas |

## Cómo leer las tablas

Cada módulo es una **carpeta**. Dentro de ella, los archivos llevan el nombre de la clase que contienen, una clase
por archivo (salvo algunos records y enums pequeños que se guardan junto a la clase que los usa). No hay carpetas
`Contracts/` ni `Interfaces/`: Earshot declara una interfaz solo donde una prueba necesita sustituir una pieza que
toca el hardware, Windows o un modelo (`IAudioRecorder`, `IMicUsageSource`, `IMeetingTitleSource`, `ITranscriber`,
`ISpeakerDiarizer`, `IVoiceEmbedder`, `ITaskModel`, e `IDialogs` en la app), junto a la clase que la implementa, y en lo demás
trabaja con clases concretas y helpers `static`. Hay una interfaz más que es un punto de inyección del propio
diseño: `IMeetingCompanion`, a través de la cual la detección de tareas sigue al motor sin que el motor la conozca.
La página de
[Arquitectura](../01-overview/02-architecture.md) explica las convenciones.

Una forma útil de agrupar los módulos es por su **papel**:

| Papel | Módulos | Característica |
|---|---|---|
| Orquestación | Pipeline, segundo plano de la CLI | Deciden el orden de las cosas y qué hacer con cada resultado |
| Observar la máquina | Detección, Plataforma | Preguntan a Windows qué está pasando (sesiones de audio, registro, ventanas); no cambian nada |
| Capturar | Audio, capturas de pantalla de la CLI | Convierten lo que el equipo oye y muestra en archivos |
| Entender | Transcripción, Diarización, Detalles, Detección de tareas | Ejecutan modelos: voz → texto, voz → hablante, texto → resumen, texto → tareas |
| Producir | Salida, Skill para agentes | Escriben y sirven lo que leen el usuario y sus agentes de IA |
| Mantener el orden | Retención, Actualizaciones | Borran lo que caducó; sustituyen el programa por uno más nuevo |
| Hablar con las personas | Comandos de la CLI, icono junto al reloj de la CLI, App | Consola, icono junto al reloj, ventana, notificaciones |
| Base | Configuración, Utilidades compartidas | Las leen todos los demás módulos |

## Dependencias entre módulos

El grafo de abajo se calcula a partir de las líneas `using Earshot.Core.<Module>` de cada carpeta (importaciones
de namespaces), así que una flecha significa "el código de este módulo hace referencia a ese otro". `Diagnostics`
(`Log`) lo usan casi todos y se deja fuera para que la imagen se pueda leer.

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>(earshot.exe)"] --> PIPE
    APP["Earshot.App<br/>(earshot-app.exe)"] --> PLAT
    APP --> CONF
    APP --> DET2[Detalles]
    CLI --> PLAT
    CLI --> UPD[Actualizaciones]
    APP --> UPD
    CLI --> TASK[Detección de tareas]
    APP --> TASK

    PIPE[Pipeline] --> DETE[Detección]
    PIPE --> AUD[Audio]
    PIPE --> TRA[Transcripción]
    PIPE --> DIA[Diarización]
    PIPE --> OUT[Salida]
    PIPE --> DET2
    PIPE --> CONF[Configuración]

    DIA --> TRA
    DIA --> AUD
    OUT --> TRA
    TRA --> AUD
    DET2 --> OUT
    DET2 --> TRA
    DET2 --> PLAT[Plataforma]
    RET[Retención] --> OUT
    RET --> AUD

    TASK --> PIPE
    TASK --> OUT
    TASK --> TRA
    TASK --> DET2
    TASK --> PLAT
    TASK --> AUD
    OUT --> TASK

    AUD --> CONF
    TRA --> CONF
    DIA --> CONF
    OUT --> CONF
    PLAT --> CONF
    DET2 --> CONF
    RET --> CONF
    TASK --> CONF
```

Lo que muestra el grafo:

- **Pipeline es el centro.** Es el único módulo de Core que conoce a todos los demás; ahí vive el orden
  "detectar → grabar → transcribir → diarizar → escribir → detalles → hook".
- **Detección y Actualizaciones son hojas.** No dependen de nada más que del logging, lo que hace que sea fácil
  probarlos con dobles (fakes).
- **Los dos ejecutables son delgados.** `Earshot.Cli` y `Earshot.App` sobre todo llaman a Core. La CLI usa
  Pipeline (ejecuta el grabador); la app nunca lo hace: habla con el grabador a través de
  [Plataforma](core-platform.md) (`EngineControl`) y del archivo de estado, así que una reunión nunca se puede
  grabar dos veces.
- **La detección de tareas está al lado de Pipeline.** Usa tipos de Pipeline (`IMeetingCompanion`, `SessionInfo`,
  `LiveTranscript`), pero Pipeline no tiene ningún `using` de ella: la CLI le entrega un `TaskDetector` al motor
  (`RecordingEngine.Companion`), y el motor solo ve la interfaz.
- Algunas flechas van "hacia atrás" en las importaciones de namespaces (por ejemplo, `Audio` hace referencia a un
  tipo de `Pipeline`, y `Configuration` a uno de `Details`). Son referencias a tipos dentro de un mismo
  ensamblado, no una regla de capas que se esté imponiendo;
  [Puntos de atención](../06-security-and-privacy/02-points-of-attention.md) las enumera.

Cuánto usa cada ejecutable cada módulo de Core (número de líneas `using`, una medida aproximada del acoplamiento):

| Módulo de Core | `Earshot.Cli` | `Earshot.App` |
|---|---|---|
| Configuración | 21 | 15 |
| Plataforma | 18 | 13 |
| Pipeline | 12 | 4 |
| Transcripción | 11 | 4 |
| Diagnostics | 8 | 7 |
| Audio | 6 | 1 |
| Salida | 5 | 5 |
| Actualizaciones | 5 | 2 |
| Detalles | 2 | 7 |
| Detección de tareas | 2 | 2 |
| Diarización | 2 | 1 |
| Retención | 2 | 0 |
| Detección | 1 | 0 |

## Orden sugerido

Si lees los módulos por primera vez, sigue el camino que recorre una reunión:

1. [Configuración](core-configuration.md): todo lo demás la lee.
2. [Detección](core-detection.md) → [Audio](core-audio.md): la reunión empieza y se graba.
3. [Transcripción](core-transcription.md) → [Diarización](core-diarization.md): el audio se convierte en texto
   atribuido.
4. [Pipeline](core-pipeline.md): cómo se encadenan, se ponen en cola y se reintentan las piezas anteriores.
5. [Salida](core-output.md) → [Detalles de la reunión](core-details.md): la transcripción y su resumen;
   [Detección de tareas](core-task-detection.md): las tareas encontradas mientras la reunión sigue (opcional).
6. [Plataforma](core-platform.md), [Retención](core-retention.md), [Actualizaciones](core-updates.md),
   [Helpers compartidos](core-shared.md).
7. Los ejecutables: [CLI](cli-program-and-commands.md), [segundo plano e icono junto al reloj](cli-background-and-tray.md),
   [capturas de pantalla](cli-screenshots.md), [shell de la app](app-shell-and-services.md),
   [Páginas de la aplicación](app-pages.md), [skill para agentes](agent-skill.md).

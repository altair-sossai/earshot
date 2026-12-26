# Configuración

[← Módulos](README.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Detección →](core-detection.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Configuration/`](../../../../src/Earshot.Core/Configuration/)

```
Configuration/
├── EarshotOptions.cs     ← todos los ajustes: 9 clases de opciones, 3 enums, TranscriptAudioKinds
├── ConfigStore.cs        ← lee y escribe config.json (System.Text.Json, admite comentarios, guardado atómico)
├── TaskDetectionOptions.cs ← la sección TaskDetection: TaskDetectionOptions, TaskProject, TaskTool
├── ConfigValidator.cs    ← revisa un EarshotOptions completo, un mensaje por problema, en el orden de los ajustes
├── ConfigPath.cs         ← acceso "Section.Key" por reflexión: listar, leer, asignar desde texto (earshot config set)
├── LiveConfig.cs         ← LiveConfig (qué cambió, qué se aplica en vivo) + ConfigReloader (vigila el archivo)
├── EarshotPaths.cs       ← dónde vive cada archivo; EARSHOT_HOME / EARSHOT_CONFIG; nombres de objetos del kernel por copia
└── FileNameTemplate.cs   ← convierte "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}" en una ruta relativa segura
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Dónde | Papel |
|---|---|---|
| `config.example.json` | [raíz del repositorio](../../../../config.example.json) | Todas las claves con su valor por defecto, para quien edita a mano |
| `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | [`src/Earshot.Cli/Commands/ConfigCommands.cs`](../../../../src/Earshot.Cli/Commands/ConfigCommands.cs) | `earshot config` (asistente), `config show`, `config set <key> [value]`, `config path` |
| `RunCommand.RunEngineAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Carga y valida el archivo, y después arranca un `ConfigReloader` cada 2 segundos |
| `SettingsService` | [`src/Earshot.App/Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs) | La app edita el mismo archivo; usa `ConfigValidator` y `LiveConfig.Changed` |
| `RecordingEngine.MicActivityLoopAsync` | [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Detecta una sección `Trigger` sustituida y reconfigura el rastreador del micrófono |
| `MeetingTitle.Slug` | [`src/Earshot.Core/Detection/MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs) | Genera el token `{title}` de la plantilla de nombre de archivo |
| `Hotkey.TryParse` | [`src/Earshot.Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Lo usa el validador para `Screenshots.Hotkey` y `TaskDetection.Hotkey` |
| Pruebas | [`tests/Earshot.Tests/Configuration/`](../../../../tests/Earshot.Tests/Configuration/) | `ConfigurationTests.cs`, `LiveConfigTests.cs`, `ConfigExampleTests.cs`, `OutputFoldersTests.cs` |

## Para qué sirve

> 📖 **Desde cero:** [Variables de entorno](../08-concepts/environment-variables.md),
> [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md) y
> [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md).

Earshot tiene 92 ajustes en 10 secciones: qué modelo de Whisper usar, qué aplicaciones inician una grabación, adónde van las transcripciones,
cada cuánto buscar actualizaciones, etc. Este módulo responde a cuatro preguntas:

1. **¿Cuáles son los ajustes y sus valores por defecto?** Una clase de C# por sección (`ModelOptions`,
   `TriggerOptions`...), agrupadas bajo `EarshotOptions`. Los inicializadores de las propiedades *son* los valores por defecto: no hay
   ninguna otra lista de valores por defecto.
2. **¿Dónde se guardan?** En un único archivo JSON, `config.json`. Se lee con
   [System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/overview) y se
   escribe a través de un archivo temporal para que un lector nunca vea la mitad.
3. **¿Son válidos?** `ConfigValidator` lista cada problema con palabras sobre las que un usuario puede actuar ("Trigger.PollSeconds
   must be between 1 and 60.").
4. **¿Pueden cambiar mientras Earshot está en marcha?** Sí, la mayoría. El grabador comprueba la marca de tiempo del archivo
   cada 2 segundos. Cuando cambió y el archivo nuevo es válido, los ajustes en uso se sustituyen sección por
   sección. Unos pocos ajustes forman parte de bucles en ejecución y esperan un reinicio; Earshot lo avisa una vez.

También responde a "¿dónde vive cada archivo?" (`EarshotPaths`) y a "¿cómo se llama el archivo de esta reunión?"
(`FileNameTemplate`).

Tres programas escriben este archivo: la línea de comandos (`earshot config set`, `earshot vocabulary add`,
`earshot models move`...), la app (cada interruptor de sus páginas) y el usuario con un editor de texto. Solo un
programa lo lee para *actuar* según él: el grabador en segundo plano (`earshot run --background`). Por eso la recarga en vivo
vive aquí, en Core, y por eso la app y la CLI nunca necesitan hablar con el grabador para cambiar un ajuste: simplemente
guardan el archivo.

```mermaid
sequenceDiagram
    participant U as Usuario / app / CLI
    participant F as config.json
    participant R as ConfigReloader (grabador)
    participant V as ConfigValidator
    participant L as LiveConfig
    participant E as Componentes en ejecución
    U->>F: Guardar (archivo temporal + mover)
    loop cada 2 s
        R->>F: ¿cambió la hora de última escritura?
    end
    R->>F: ConfigStore.Load()
    R->>V: Validate(fresh)
    alt JSON inválido o valores inválidos
        R-->>R: registra una advertencia, mantiene los ajustes actuales
    else válido
        R->>L: Apply(current, fresh)
        L->>L: Changed() = claves que difieren
        L->>L: separa: claves en vivo / claves solo con reinicio
        L->>E: sustituye las secciones (objetos nuevos)
        E-->>E: la próxima reunión / transcripción lee la sección nueva
        R-->>R: registra "reloaded" + "restart to apply" (una vez por clave)
    end
```

## EarshotOptions y las clases de opciones

Archivo: [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)

`EarshotOptions` es el objeto raíz. Tiene una propiedad por sección, y cada sección es una clase simple con
propiedades `get; set;` y valores por defecto:

```csharp
public sealed class EarshotOptions
{
    public ModelOptions Model { get; set; } = new();
    public TranscriptionOptions Transcription { get; set; } = new();
    public TriggerOptions Trigger { get; set; } = new();
    public AudioOptions Audio { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public UpdateOptions Updates { get; set; } = new();
    public RetentionOptions Retention { get; set; } = new();
    public ScreenshotOptions Screenshots { get; set; } = new();
    public DetailsOptions Details { get; set; } = new();
    public TaskDetectionOptions TaskDetection { get; set; } = new();
}
```

`TaskDetectionOptions` es la única clase de sección con un archivo propio,
[`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs).

Tres decisiones de diseño importan para el resto del módulo:

- **Las secciones tienen setters.** `LiveConfig.Apply` sustituye una sección entera (`current.Trigger = fresh.Trigger`).
  El código que capturó el objeto de sección *viejo* sigue leyendo los valores viejos, y el código que compara referencias
  (`ReferenceEquals(trigger, _options.Trigger)`) puede saber que hubo una recarga. Este es el mecanismo de la recarga
  en vivo (consulta [LiveConfig](#liveconfig)).
- **Cada ajuste está a dos niveles de profundidad:** `Section.Key`. `ConfigPath` y `LiveConfig.Changed` dependen de ello.
  No existe `Section.Sub.Key`.
- **Los valores por defecto son inicializadores de propiedades.** `new EarshotOptions()` es "los valores por defecto", y también lo es
  una clave que falta en el archivo (System.Text.Json deja el valor del inicializador cuando falta una clave).
- **Una instalación nueva empieza de forma algo distinta.** `EarshotOptions.ForNewInstall()` son los valores por defecto con
  `Retention.DeleteTranscripts = false` y `Retention.DeleteTranscriptAudio = true`: los textos se conservan para siempre y
  solo se borra el audio antiguo. Eso es lo que significa un archivo que no existe. Los inicializadores se dejaron como
  estaban, porque son lo que ya significa un archivo guardado por una versión anterior, o escrito a mano sin esas claves.

Quién lee cada sección (cuando la necesita la próxima vez):

| Sección | Lectores principales | Página del módulo |
|---|---|---|
| `Model` | `WhisperTranscriber` (creado en cada transcripción por una lambda de fábrica `() => new WhisperTranscriber(options.Model, options.Transcription)`), `ModelCatalog` | [Transcripción](core-transcription.md) |
| `Transcription` | `WhisperTranscriber`, `SessionTranscriber`, las clases de diarización | [Transcripción](core-transcription.md), [Diarización](core-diarization.md) |
| `Trigger` | `RecordingEngine`, `MicActivityTracker` | [Pipeline](core-pipeline.md), [Detección](core-detection.md) |
| `Audio` | `DualTrackRecorder` (creado en cada grabación: `() => new DualTrackRecorder(options.Audio)`) | [Audio](core-audio.md) |
| `Output` | `TranscriptWriter`, `SessionStore`, `SessionHook`, el icono junto al reloj (`Notifications`) | [Salida](core-output.md), [Pipeline](core-pipeline.md) |
| `Retention` | `RetentionService` (cada hora) | [Retención](core-retention.md) |
| `Screenshots` | `ScreenshotHotkey` (registrado una vez al arrancar) | [Capturas de pantalla de la CLI](cli-screenshots.md) |
| `Details` | `DetailsGenerator`, `ApiDetails` | [Detalles de la reunión](core-details.md) |
| `TaskDetection` | `TaskDetector`, `TaskModels`, `AgentHandoff`, `RetentionService` (`KeepDays`), `RunCommand` (atajo, globos de la bandeja), `earshot mcp` (`Enabled`, leído del archivo en cada petición), las páginas *Tareas* y *Tareas con IA* de la app | [Detección de tareas](core-task-detection.md) |
| `Updates` | `RunCommand.UpdateLoopAsync`, `earshot update`, el *Buscar actualizaciones* de la app | [Actualizaciones](core-updates.md) |

### Cada clave, su valor por defecto y su regla

Los valores por defecto de abajo están copiados de los inicializadores de las propiedades. "Regla" es lo que comprueba `ConfigValidator`;
"¿En vivo?" dice si un grabador en marcha aplica un cambio sin reiniciar (consulta [LiveConfig](#liveconfig)).

#### `Model` — `ModelOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Name` | `string` | `"large-v3-q5_0"` | Nombre en el catálogo del modelo de Whisper (`earshot models list`) | `Name` o `Path` debe estar definido | sí |
| `Path` | `string?` | `null` | Ruta explícita de un archivo de modelo ggml; tiene prioridad sobre `Name` (se expanden las variables de entorno) | — | sí |
| `Directory` | `string?` | `null` | Carpeta de modelos; vacío = `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`) | — | sí |
| `Runtimes` | `List<string>` | `["Cuda", "Vulkan", "Cpu"]` | Runtimes nativos que se prueban en orden | no vacío; cada uno es `Cuda`, `Cuda12`, `Vulkan`, `Cpu` o `CpuNoAvx` (sin distinguir mayúsculas) | sí |
| `UseGpu` | `bool` | `true` | Usar la GPU para Whisper | — | sí |
| `GpuDevice` | `int` | `-1` | Índice de la GPU tal como aparece en el log; `-1` = automático (prefiere una GPU dedicada) | `>= -1` | sí |
| `FlashAttention` | `bool` | `true` | Flash attention en la GPU: más rápido, mismo texto | — | sí |
| `Threads` | `int` | `0` | Threads de CPU para Whisper; `0` = automático | `>= 0` | sí |
| `UseVad` | `bool` | `true` | Omitir el silencio con el modelo VAD Silero | — | sí |

#### `Transcription` — `TranscriptionOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | `false` = solo grabar; el audio de `Output.TranscriptAudio` se guarda en la carpeta de la sesión | — | sí |
| `Language` | `string` | `"auto"` | Código ISO 639-1 o `auto` | `auto`, o 2–3 letras ASCII | sí |
| `InitialPrompt` | `string?` | `null` | Texto libre que prepara a Whisper | — | sí |
| `Vocabulary` | `List<string>` | `[]` | Palabras que Whisper debe escribir exactamente así (`earshot vocabulary`) | — | sí |
| `BeamSize` | `int` | `1` | Anchura del beam search; 1 = greedy | 1–10 | sí |
| `FilterHallucinations` | `bool` | `true` | Descartar las alucinaciones conocidas de Whisper | — | sí |
| `WhileRecording` | `bool` | `true` | Transcribir durante la reunión, con uno o dos minutos de retraso | — | sí |
| `WhileRecordingOnBattery` | `bool` | `true` | Con `WhileRecording`, transcribir también con batería durante la reunión; desactivado, espera a que se enchufe el portátil y se pone al día | — | sí |
| `RemoveEcho` | `bool` | `true` | Descartar las líneas de "me" que son solo el sonido de los altavoces | — | sí |
| `Diarization` | `bool` | `false` | Distinguir a los demás participantes | — | sí |
| `DiarizeMicrophone` | `bool` | `false` | Diarizar también la pista del micrófono | — | sí |
| `Speakers` | `int` | `0` | Número esperado de otros hablantes; 0 = automático | 0–20 | sí |
| `DiarizationWindowMinutes` | `int` | `10` | Diarizar en ventanas de esta duración; 0 = la pista entera después de la reunión | 0, o 2–240 | sí |
| `DiarizationThreshold` | `float` | `0.5` | Umbral de clustering; más alto = menos hablantes | estrictamente entre 0 y 2 | sí |
| `VoiceThreshold` | `float` | `0.95` | Similitud de coseno necesaria para poner el nombre de una persona conocida | — (no se valida) | sí |

Los comentarios XML de `BeamSize` y `VoiceThreshold` registran decisiones medidas: "on real meetings 5 was ~40%
slower without being more accurate", y "from 0.95 no one got a wrong name". Esos números vienen de los comentarios
del código, no de una prueba.

#### `Trigger` — `TriggerOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Mode` | `TriggerMode` | `MicActivity` | `MicActivity` (grabar mientras una aplicación usa el micrófono) o `Continuous` (fragmentos fijos) | nombre del enum | **reinicio** |
| `PollSeconds` | `int` | `2` | Cada cuánto se consultan los usuarios del micrófono | 1–60 | **reinicio** |
| `StartSeconds` | `int` | `0` | Una aplicación debe usar el micrófono durante este tiempo antes de que empiece una sesión | 0–600 | sí |
| `GraceSeconds` | `int` | `20` | Una sesión termina después de que el micrófono quede libre durante este tiempo | 0–600 | sí |
| `CutAfterRelease` | `bool` | `false` | Recortar de la grabación lo grabado después de que la app soltara el micrófono | — | sí |
| `MinSessionSeconds` | `int` | `60` | Las sesiones más cortas se descartan | `>= 0` | sí |
| `IgnoredApps` | `List<string>` | `["earshot", "handy", "typeless", "SpeechUXWiz", "WindowsSoundRecorder", "VoiceRecorder"]` | Aplicaciones cuyo uso del micrófono nunca inicia una sesión | — | sí |
| `OnlyApps` | `List<string>` | `[]` | Cuando no está vacía, solo estas aplicaciones inician una sesión | — | sí |
| `ChunkMinutes` | `int` | `15` | Duración de los fragmentos en el modo `Continuous` | 1–240 | **reinicio** |

> ⚠️ **Cuidado.** Los comentarios XML de `IgnoredApps` y `OnlyApps` dicen "substring match", pero el comparador
> de [`MicActivityTracker`](core-detection.md) exige que el patrón *empiece una palabra* del nombre o la ruta de la aplicación
> (la tabla del README dice lo mismo: `steam` coincide con `steamwebhelper.exe` pero no con `MSTeams`). Confía en el
> rastreador.

#### `Audio` — `AudioOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `MicDevice` | `string?` | `null` | Id del micrófono o parte de su nombre; vacío = el micrófono de la app de reuniones (seguido), si no el micrófono de comunicaciones predeterminado | — | sí |
| `CaptureSystemAudio` | `bool` | `true` | Grabar lo que reproduce el equipo (loopback, la captura del sonido del equipo) | — | sí |
| `SystemDevice` | `string?` | `null` | Dispositivo de salida que se captura por loopback; vacío = la salida predeterminada (seguida cuando cambia), o la salida en la que suena la app de reuniones con `FollowAppOutput` | — | sí |
| `FollowAppOutput` | `bool` | `false` | Grabar a los demás participantes desde la salida en la que suena la app de reuniones (unos auriculares elegidos solo en Teams), seguida cuando cambia en mitad de la llamada, en lugar de la salida predeterminada de Windows. Se ignora cuando `SystemDevice` fija una salida (y cuando `CaptureSystemAudio` está desactivado) | — | sí |
| `KeepAudio` | `bool` | `true` | Conservar los archivos WAV después de una transcripción correcta | — | sí |

#### `Output` — `OutputOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `TranscriptsDir` | `string` | `EarshotPaths.DefaultTranscriptsDir` | Carpeta de transcripciones (admite variables de entorno) | no vacío | sí |
| `AudioDir` | `string` | `EarshotPaths.DefaultAudioDir` | Dónde se escriben y se conservan las grabaciones | no vacío | **reinicio** |
| `FileNameTemplate` | `string` | `"{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}"` | Nombre relativo de la transcripción (consulta [FileNameTemplate](#filenametemplate)) | no vacío, se renderiza sin error | sí |
| `Format` | `OutputFormat` | `Markdown` | `Markdown` o `Text` | nombre del enum | sí |
| `MeLabel` | `string` | `"Me"` | Etiqueta de la pista del micrófono | — | sí |
| `OthersLabel` | `string` | `"Others"` | Etiqueta de la pista del audio del sistema | — | sí |
| `SpeakerLabelTemplate` | `string` | `"Speaker {n}"` | Etiqueta de los hablantes diarizados | debe contener `{n}` (sin distinguir mayúsculas) | sí |
| `AppNames` | `Dictionary<string, string>` | `{}` | Nombres propios para las aplicaciones, por el nombre corto que da la detección ("ms-teams"); se muestran en lugar de los de `AppNames` | — | sí |
| `Notifications` | `bool` | `true` | Avisos de Windows del icono junto al reloj | — | sí |
| `TranscriptAudio` | `List<string>` | `["Meeting"]` | Audio guardado junto a la transcripción: `Meeting`, `Me`, `Others` | cada uno conocido (sin distinguir mayúsculas); vacío = ninguno | sí |
| `TranscriptAudioFormat` | `AudioFileFormat` | `Mp3` | `Mp3` o `Wav` | nombre del enum | sí |
| `OnSessionComplete` | `string?` | `null` | Comando que se ejecuta (cmd.exe, oculto) después de cada reunión, con variables `EARSHOT_*` | — | sí |

`OutputOptions` tiene además dos propiedades calculadas marcadas con `[JsonIgnore]`, así que ni se guardan ni se listan:

```csharp
[JsonIgnore]
public string ExpandedTranscriptsDir => Environment.ExpandEnvironmentVariables(TranscriptsDir);

[JsonIgnore]
public string ExpandedAudioDir => Environment.ExpandEnvironmentVariables(AudioDir);
```

El ajuste conserva `%USERPROFILE%\...` tal como se escribió (así el archivo se lleva bien entre máquinas), y el código que necesita
la carpeta real usa la forma `Expanded...`. `OutputFoldersTests` comprueba las dos mitades.

#### `Updates` — `UpdateOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `AutoCheck` | `bool` | `true` | Consultar GitHub Releases mientras está en marcha | — | **reinicio** |
| `AutoInstall` | `bool` | `false` | Instalar automáticamente cuando no se está grabando ni transcribiendo nada | — | **reinicio** |
| `CheckIntervalHours` | `int` | `6` | Horas entre comprobaciones | 1–720 | **reinicio** |
| `IncludePrereleases` | `bool` | `false` | Considerar también las versiones prerelease | — | **reinicio** |
| `Repository` | `string` | `"altair-sossai/earshot"` | `owner/name` de GitHub que publica las releases | exactamente dos partes no vacías separadas por `/` | **reinicio** |

#### `Retention` — `RetentionOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Days` | `int` | `30` | Borrar los datos más antiguos que esto; 0 = conservar para siempre | 0–3650 | sí |
| `DeleteTranscripts` | `bool` | `true` | Borrar transcripciones antiguas (solo archivos que escribió Earshot) | — | sí |
| `DeleteTranscriptAudio` | `bool` | `false` | Borrar los MP3 junto a las transcripciones antiguas aunque las transcripciones se conserven | — | sí |
| `DeleteAudio` | `bool` | `true` | Borrar grabaciones antiguas (nunca las pendientes) | — | sí |

Una instalación nueva se guarda con `DeleteTranscripts = false` y `DeleteTranscriptAudio = true` (`ForNewInstall()`).

#### `Screenshots` — `ScreenshotOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | Capturar la ventana en primer plano con el atajo durante una reunión | — | **reinicio** |
| `Hotkey` | `string` | `"Shift+Win+X"` | Atajo global | lo analiza `Hotkey.TryParse`, solo cuando `Enabled` | **reinicio** |
| `Sound` | `bool` | `true` | Sonido de confirmación suave | — | **reinicio** |
| `Flash` | `bool` | `true` | Breve contorno de la ventana capturada | — | **reinicio** |

#### `Details` — `DetailsOptions`

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `ShowInList` | `bool` | `true` | Mostrar los detalles en la lista de reuniones de la app | — | sí |
| `FromSummary` | `bool` | `true` | Usar los detalles al principio de un `.summary.md` escrito por un agente | — | sí |
| `Generate` | `bool` | `false` | Escribir los detalles después de cada reunión | — | sí |
| `Model` | `string` | `"qwen3.5-4b"` | Modelo de lenguaje local (nombre en el catálogo) | conocido por `DetailsCatalog` | sí |
| `UseGpu` | `bool` | `true` | Ejecutar el modelo local en la GPU | — | sí |
| `Provider` | `string` | `"local"` (`ApiCatalog.Local`) | `local`, `anthropic`, `openai` o `google` | conocido por `ApiCatalog` | sí |
| `AnthropicModel` | `string` | `"claude-opus-5-5"` | ID del modelo para Anthropic | `ApiCatalog.IsModelId`: de 1 a 100 caracteres entre letras, dígitos, `. _ - : /` | sí |
| `OpenAIModel` | `string` | `"gpt-6.2-astra"` | ID del modelo para OpenAI | ídem | sí |
| `GoogleModel` | `string` | `"gemini-3.8-flash"` | ID del modelo para Google | ídem | sí |

`DetailsOptions` tiene además dos helpers, `ApiModel(provider)` y `SetApiModel(provider, model)`, que asocian un
ID de proveedor a "su" propiedad de modelo (cualquier otro valor se asocia a `Model`, el local), y una propiedad calculada
`UsesApi` con `[JsonIgnore]` (`Provider` no es `local`, sin distinguir mayúsculas). Las claves de API **nunca** están en este archivo: viven en
el Administrador de credenciales de Windows (consulta [`ApiKeyVault`](core-platform.md#apikeyvault) y
[Administrador de credenciales](../08-concepts/credential-manager.md)).

#### `TaskDetection` — `TaskDetectionOptions`

Apagada por defecto; mientras `Enabled` es `false` (o lo es `Transcription.Enabled`), nada de la
[detección de tareas](core-task-detection.md) se ejecuta.

| Clave | Tipo | Por defecto | Significado | Regla | ¿En vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `false` | Detectar tareas durante las reuniones (necesita la transcripción) | — | sí |
| `Provider` | `string` | `"summaries"` (`SummariesProvider`) | Quién lee la reunión: `summaries` (el proveedor de `Details` y su clave), `local`, `anthropic`, `openai` o `google` | `summaries` o conocido por `ApiCatalog` | sí |
| `AnthropicModel` | `string` | `"claude-haiku-5-5"` | ID del modelo para Anthropic (uno rápido y barato: se le pregunta cada pocos segundos) | `ApiCatalog.IsModelId` | sí |
| `OpenAIModel` | `string` | `"gpt-6-luna"` | ID del modelo para OpenAI | ídem | sí |
| `GoogleModel` | `string` | `"gemini-3.5-flash-lite"` | ID del modelo para Google | ídem | sí |
| `Sensitivity` | `string` | `"normal"` | `strict` (solo pedidos explícitos), `normal` o `broad` (también compromisos más vagos) | uno de `Sensitivities` (sin distinguir mayúsculas) | sí |
| `Notify` | `string` | `"each"` | Globos de la bandeja: `each` (uno por tarea), `quiet` (cuántas, al terminar la reunión) u `off` | uno de `NotifyModes` (sin distinguir mayúsculas) | sí |
| `Target` | `string` | `"codex"` | El botón principal de cada tarea: `codex`, `claude` o el `Name` de una de las `Tools` | uno de `Targets`, o el `Name` de una herramienta | sí |
| `ShowCodex` | `bool` | `true` | Mostrar el botón "Codex" en cada tarea | — | sí |
| `ShowClaude` | `bool` | `true` | Mostrar el botón "Claude" en cada tarea | — | sí |
| `Tools` | `List<TaskTool>` | `[]` | Las herramientas propias del usuario: un `Name` y un `Link` con `{prompt}` (también `{folder}`, `{title}`) | como mucho 5 (`MaxTools`); `Name` de 1 a 40 caracteres, ni `codex` ni `claude`, sin dos iguales; `AgentHandoff.LinkProblem(Link)` es `null` | sí |
| `ClaudeApp` | `string` | `"code"` | Dónde abre el botón "Claude": `code` (la pestaña Code, en la carpeta de la tarea) o `chat` | uno de `ClaudeApps` (sin distinguir mayúsculas) | sí |
| `DefaultFolder` | `string?` | `null` | Carpeta de una tarea que no coincide con ningún proyecto; `null` = el agente pregunta | — | sí |
| `Projects` | `List<TaskProject>` | `[]` | Los proyectos del usuario: `Name`, `Path`, `Keywords` | todo proyecto tiene `Name` y `Path` | sí |
| `PromptTemplate` | `string?` | `null` | El prompt para el agente; `null` = el predeterminado, en el idioma de las reuniones (si no, en el de la app) | como mucho 4000 caracteres | sí |
| `Hotkey` | `string` | `"Shift+Win+K"` | Atajo "aquí hay una tarea"; vacío = ninguno | lo lee `Hotkey.TryParse` cuando no está en blanco; no puede tener las mismas teclas que `Screenshots.Hotkey` mientras las capturas están activadas | sí |
| `ContextMinutes` | `int` | `2` | Minutos dichos antes de las líneas nuevas que van con ellas | 0–10 | sí |
| `KeepDays` | `int` | `30` | Borrar las listas de tareas más antiguas que esto, aunque la transcripción se quede; 0 = mientras exista la transcripción | 0–3650 | sí |
| `IntervalSeconds` | `int` | `15` | Segundos entre las pasadas en vivo mientras la detección está activada (si no, 2 minutos) | 5–120 | sí |
| `FastMargin` | `bool` | `true` | Transcribir la voz en cuanto termina con una pausa corta, en lugar de dejar los últimos 30 segundos para después | — | sí |

Todas las claves se aplican en vivo: `TaskDetector` lee la sección cada vez que la necesita, y `RunCommand`
registra el atajo de nuevo (o lo quita) en `ConfigReloader.Applied`. `Tools` y `Projects` son listas de objetos,
así que `earshot config set` no puede asignarlas ("cannot be set from the command line"); la página *Tareas con IA*
de la app y un editor de texto sí pueden. La clase tiene cuatro helpers: `SendTargets()` (los botones visibles, el
principal primero), `FindTool(name)`, `ResolveProvider(details)` (`summaries` → `Details.Provider`) y
`ApiModel(provider)`.

### Los enums y `TranscriptAudioKinds`

```csharp
[JsonConverter(typeof(JsonStringEnumConverter<TriggerMode>))]
public enum TriggerMode { MicActivity, Continuous }

[JsonConverter(typeof(JsonStringEnumConverter<OutputFormat>))]
public enum OutputFormat { Markdown, Text }

[JsonConverter(typeof(JsonStringEnumConverter<AudioFileFormat>))]
public enum AudioFileFormat { Mp3, Wav }
```

El atributo `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` hace que el archivo diga `"Mode": "Continuous"`
en lugar de `"Mode": 1`. La forma genérica del conversor es la que funciona con la
[compilación ahead-of-time](../08-concepts/il-jit-and-ahead-of-time.md) (sin reflexión sobre el tipo del enum en
tiempo de ejecución).

`TranscriptAudio` es una lista de cadenas en lugar de un enum `[Flags]`, para que el JSON siga siendo legible
(`["Meeting", "Me"]`). `TranscriptAudioKinds` mantiene los tres nombres en un único lugar:

| Miembro | Qué hace |
|---|---|
| `Meeting`, `Me`, `Others` | Los tres nombres constantes |
| `All` | `[Meeting, Me, Others]`, se usa en los mensajes de error |
| `IsKnown(kind)` | Si `kind` es uno de `All`, sin distinguir mayúsculas |
| `Split(text)` | `"Meeting, Me"` → `["Meeting", "Me"]`; se descartan las entradas vacías y se quitan los espacios |
| `TryParse(text, out kinds)` | `Split`, y después `true` solo cuando cada entrada cumple `IsKnown` (una lista vacía es válida) |

El asistente (`AskTranscriptAudio`) valida su pregunta con `TryParse`, y `ConfigValidator` usa `IsKnown`
(commit `b352c60`, "the transcript audio kinds are read from a list in one place").

## ConfigStore

Archivo: [`ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs)

`ConfigStore` es una clase diminuta con un constructor primario que recibe la ruta del archivo. El constructor
sin parámetros usa `EarshotPaths.ConfigFile`, así que el código de producción escribe `new ConfigStore()` y las pruebas pasan una
ruta temporal.

### Las opciones de JSON

```csharp
public static readonly JsonSerializerOptions JsonOptions = new()
{
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
};
```

Línea por línea:

- `WriteIndented = true`: el archivo guardado está pensado para que lo lean y lo editen personas.
- `PropertyNameCaseInsensitive = true`: `"language"` o `"LANGUAGE"` en un archivo editado a mano se siguen asociando a
  `Language`.
- `ReadCommentHandling = JsonCommentHandling.Skip`: el JSON estándar no tiene comentarios. Esto permite que
  `config.example.json` empiece con `// Copy to %APPDATA%\Earshot\config.json ...`, y que los usuarios anoten
  su archivo. (Los comentarios se pierden en el siguiente guardado: el serializador no los conserva.)
- `AllowTrailingCommas = true`: tolerante con las ediciones a mano (`[ "a", "b", ]`).
- `DefaultIgnoreCondition = JsonIgnoreCondition.Never`: los valores `null` se escriben (`"Path": null`), así que el
  archivo guardado siempre muestra todas las claves, igual que el ejemplo.

El objeto de opciones es `public static` porque otras dos clases deben serializar *exactamente* de la misma forma:
`LiveConfig.Changed` (para comparar dos configuraciones) y el `SettingsService` de la app (para clonar una).

### `Load()`

```csharp
public EarshotOptions Load()
{
    if (!Exists)
    {
        return EarshotOptions.ForNewInstall();
    }

    try
    {
        var json = File.ReadAllText(Path);
        var options = JsonSerializer.Deserialize<EarshotOptions>(json, JsonOptions) ?? new EarshotOptions();
        if (options.Output.FileNameTemplate == FileNameTemplate.LegacyDefault)
        {
            // Saved by the setup with the old default, not chosen: follow the new default (meeting titles).
            options.Output.FileNameTemplate = FileNameTemplate.Default;
        }

        return options;
    }
    catch (JsonException ex)
    {
        throw new InvalidOperationException($"Invalid configuration file '{Path}': {ex.Message}", ex);
    }
}
```

1. **Sin archivo → el punto de partida de una instalación nueva** (`ForNewInstall()`). Earshot funciona antes de cualquier configuración inicial; el asistente y `RunCommand.EnsureConfigExists`
   crean el archivo después.
2. **Deserializar.** Las claves que faltan en el archivo conservan los valores por defecto de sus inicializadores. Las claves que el archivo tiene pero la
   clase no se **ignoran en silencio** (sin `UnmappedMemberHandling`), así que una errata como `"Langauge"`
   no hace nada y no produce ningún error.
3. **`?? new EarshotOptions()`** cubre un archivo cuyo contenido entero es `null`.
4. **La migración de la plantilla antigua.** Antes de que existiera el token `{title}` (commit `1a876cd`, "Name each
   transcript after its meeting when the app shows the meeting's name"), el valor por defecto era
   `{date:yyyy-MM-dd}/{time:HHmm}-{app}`. Las instalaciones guardaban ese valor por defecto en cada `config.json`, así que un usuario que
   nunca eligió una plantilla nunca recibiría la nueva. `Load` trata el valor por defecto viejo como "no elegido" y
   lo actualiza en memoria. Una plantilla personalizada se deja tal cual (prueba `The_old_default_template_follows_the_new_one`).
5. **Errores.** Una `JsonException` (sintaxis incorrecta, tipo equivocado como `"PollSeconds": "two"`) se convierte en una
   `InvalidOperationException` cuyo mensaje nombra el archivo. Quienes llaman capturan `InvalidOperationException` para mostrar
   un error legible (`earshot config show`, el `LoadOrDefaults` del asistente, el recargador). Los errores de E/S
   (`IOException`, `UnauthorizedAccessException`) no se envuelven.

### `Save(options)` y `Serialize(options)`

```csharp
public void Save(EarshotOptions options)
{
    var directory = System.IO.Path.GetDirectoryName(Path);
    if (!string.IsNullOrEmpty(directory))
    {
        Directory.CreateDirectory(directory);
    }

    SafeFile.WriteAllTextAtomic(Path, Serialize(options));
}
```

Crea la carpeta (primera ejecución) y después escribe mediante `SafeFile.WriteAllTextAtomic`: el JSON va a
`config.json.tmp` y después se mueve sobre `config.json` en un solo paso. Esto importa aquí porque el grabador
lee el archivo cada vez que cambia su marca de tiempo: con un `File.WriteAllText` simple, el recargador podría leer un
archivo escrito a medias, no poder analizarlo y registrar una advertencia. Consulta
[`SafeFile`](core-shared.md#safefile) y [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md). (Commit
`faf58ca`, "one SafeFile helper deletes files quietly and writes them through a temporary file".)

`Save` no valida: quienes llaman validan antes (`ConfigSetCommand`, el asistente, `SettingsService.Save`).

## ConfigValidator

Archivo: [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs)

Una clase estática con un único método público, `Validate(EarshotOptions) → IReadOnlyList<string>`. No se detiene en
el primer problema: devuelve todos los mensajes, "in the order of the settings", para que el asistente, `config set`, la
app y el recargador puedan mostrarlos todos a la vez. Una lista vacía significa válido.

```csharp
public static IReadOnlyList<string> Validate(EarshotOptions options)
{
    var errors = new List<string>();
    ValidateModel(errors, options.Model);
    ValidateTranscription(errors, options.Transcription);
    ValidateTranscriptContent(errors, options.Output);
    CheckRange(errors, "Retention.Days", options.Retention.Days, 0, 3650, "keep forever");
    ValidateTrigger(errors, options.Trigger);
    ValidateFolders(errors, options.Output);
    if (options.Screenshots.Enabled && !Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError))
    {
        errors.Add($"Screenshots.Hotkey is invalid: {hotkeyError}.");
    }

    ValidateDetails(errors, options.Details);
    ValidateTaskDetection(errors, options.TaskDetection, options.Screenshots);
    ValidateUpdates(errors, options.Updates);
    return errors;
}
```

El orden lo fija la prueba `Every_problem_is_listed_in_the_order_of_the_settings`, que rompe todas las reglas
a la vez y compara la lista completa de 26 mensajes. Deja `TaskDetection` válida: las reglas de las tareas las
prueban `TaskToolsTests.The_settings_check_the_tools` y `The_task_shortcut_cannot_be_the_screenshot_one`.

`CheckRange` produce el mensaje uniforme que usan la mayoría de las reglas numéricas:

```csharp
private static void CheckRange(List<string> errors, string key, int value, int min, int max, string? minNote = null)
{
    if (value < min || value > max)
    {
        errors.Add($"{key} must be between {min}{(minNote is null ? "" : $" ({minNote})")} and {max}.");
    }
}
```

`CheckRange(errors, "Transcription.BeamSize", 0, 1, 10, "greedy, default")` da
`Transcription.BeamSize must be between 1 (greedy, default) and 10.` La nota explica qué significa el valor *más
bajo*. (Commit `cbf1a36`: "the configuration is checked section by section, ranges from their limits".)

Los helpers privados:

| Método | Qué comprueba |
|---|---|
| `ValidateModel` | `Name` o `Path` definido; `Runtimes` no vacío y cada uno en `KnownRuntimes` (`Cuda`, `Cuda12`, `Vulkan`, `Cpu`, `CpuNoAvx`, sin distinguir mayúsculas); `Threads >= 0`; `GpuDevice >= -1` |
| `ValidateTranscription` | `BeamSize` 1–10; `Language` es `auto` o 2–3 letras ASCII; `Speakers` 0–20; `DiarizationWindowMinutes` 0 o 2–240; `DiarizationThreshold` en (0, 2) |
| `ValidateTranscriptContent` | `SpeakerLabelTemplate` contiene `{n}`; cada entrada de `TranscriptAudio` es conocida |
| `ValidateTrigger` | `PollSeconds` 1–60; `StartSeconds` 0–600; `GraceSeconds` 0–600; `MinSessionSeconds >= 0`; `ChunkMinutes` 1–240 |
| `ValidateFolders` | `TranscriptsDir`, `AudioDir`, `FileNameTemplate` no vacíos; la plantilla se renderiza (ver abajo) |
| `ValidateDetails` | `Model` en `DetailsCatalog`; `Provider` conocido por `ApiCatalog`; cada uno de los 3 IDs de modelo de API pasa `ApiCatalog.IsModelId` |
| `ValidateTaskDetection` | `Provider` es `summaries` o conocido por `ApiCatalog`; los 3 IDs de modelo de API pasan `ApiCatalog.IsModelId`; `Sensitivity`, `Notify` y `ClaudeApp` con `CheckChoice` ("unknown value '…'. Valid: …"); `Target` es `codex`, `claude` o el `Name` de una herramienta; `ContextMinutes` 0–10; `KeepDays` 0–3650; `IntervalSeconds` 5–120; `Hotkey` se puede leer (cuando no está en blanco) y, mientras `Screenshots.Enabled`, no tiene las mismas teclas que `Screenshots.Hotkey` ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (…)": solo uno de los dos podría registrarse); `PromptTemplate` de 4000 caracteres como mucho; todo proyecto tiene `Name` y `Path` |
| `ValidateTaskTools` | como mucho `MaxTools` (5); cada `Name` de 1 a 40 caracteres y distinto de `codex`/`claude`; cada `Link` aceptado por `AgentHandoff.LinkProblem` (un enlace con `{prompt}`, nunca una ruta, un programa o `file:`); sin dos nombres iguales (sin distinguir mayúsculas) |
| `ValidateUpdates` | `CheckIntervalHours` 1–720 (`24 * 30`); `Repository` se divide en exactamente dos partes no vacías |

Dos reglas merecen una mirada más atenta.

**La regla del idioma** acepta `auto` o 2–3 letras ASCII. No comprueba una lista de idiomas reales:

```csharp
if (string.IsNullOrWhiteSpace(language) ||
    (!language.Equals("auto", StringComparison.OrdinalIgnoreCase) && (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))))
```

Así, `pt` y `en` pasan, `portuguese` y `p1` fallan (prueba `Rejects_bad_language`), y `xx` pasa (Whisper
lo rechazaría después).

**La regla de la plantilla** renderiza la plantilla una vez, con la hora actual y el nombre de aplicación `"app"`:

```csharp
try
{
    _ = FileNameTemplate.Render(output.FileNameTemplate, DateTimeOffset.Now, "app");
}
catch (FormatException ex)
{
    errors.Add($"Output.FileNameTemplate is invalid: {ex.Message}");
}
```

Renderizar es la validación: los tokens desconocidos (`{whatever}`), los formatos de fecha incorrectos y las plantillas que se renderizan
como nada lanzan `FormatException`. La regla es "si se renderiza, es válida", lo que no puede desviarse de
lo que `Render` acepta de verdad.

La regla de `Repository` usa un list pattern:

```csharp
if (updates.Repository.Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
```

`"altair-sossai/earshot"` → `["altair-sossai", "earshot"]` coincide; `"earshot"` (una parte) y
`"a/b/c"` (tres partes) no.

## ConfigPath

Archivo: [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs)

`earshot config set Transcription.Language pt` debe convertir una clave de texto con puntos y un valor de texto en una
asignación tipada a una propiedad, para 92 ajustes, sin un `switch` gigante. `ConfigPath` lo hace con
[reflexión](https://learn.microsoft.com/dotnet/fundamentals/reflection/reflection): recorre las propiedades de
`EarshotOptions` (secciones) y de cada clase de sección (claves).

| Método | Qué hace |
|---|---|
| `List(options)` | Cada `Section.Key` con su valor como texto (lo usan `config show` y `ConfigExampleTests`) |
| `Get(options, key)` | Un valor como texto |
| `Set(options, key, value)` | Analiza el texto al tipo de la propiedad y lo asigna |

### `List`

```csharp
foreach (var section in typeof(EarshotOptions).GetProperties())
{
    var sectionValue = section.GetValue(options)!;
    foreach (var property in section.PropertyType.GetProperties().Where(p => p.CanWrite))
    {
        result.Add(($"{section.Name}.{property.Name}", Format(property.GetValue(sectionValue))));
    }
}
```

`Where(p => p.CanWrite)` es lo que deja fuera las propiedades calculadas de solo lectura: `ExpandedTranscriptsDir`,
`ExpandedAudioDir` y `DetailsOptions.UsesApi` no son ajustes (prueba `The_expanded_folders_are_not_settings`).

### `Resolve`: de "Section.Key" a una propiedad

```csharp
var parts = key.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
if (parts.Length != 2)
{
    throw new ArgumentException($"Unknown key '{key}'. Use the form Section.Property, e.g. Transcription.Language.");
}

const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
var section = typeof(EarshotOptions).GetProperty(parts[0], flags)
    ?? throw new ArgumentException($"Unknown section '{parts[0]}'.");
var target = section.GetValue(options)!;
var property = section.PropertyType.GetProperty(parts[1], flags);
if (property is null || !property.CanWrite)
{
    throw new ArgumentException($"Unknown key '{key}'.");
}
```

`BindingFlags.IgnoreCase` hace que `audio.keepaudio` funcione (prueba `Set_parses_each_supported_type`). Todos los errores
son `ArgumentException`, que `ConfigSetCommand` captura e imprime.

### `Parse`: de texto a un valor tipado

| Tipo de la propiedad | Texto aceptado | Resultado |
|---|---|---|
| `Nullable<T>` | vacío → `null`; si no, se analiza como `T` | (hoy no existen tipos por valor anulables) |
| `string` / `string?` | cualquier cosa; **vacío → `null`** | el texto |
| `bool` | `true/yes/1/on`, `false/no/0/off` (sin distinguir mayúsculas, sin espacios en los extremos) | `true` / `false` |
| `int` | entero invariante | `int.Parse(..., CultureInfo.InvariantCulture)` |
| `float` | número invariante (`0.5`, nunca `0,5`) | `float.Parse(..., CultureInfo.InvariantCulture)` |
| enum | nombre, sin distinguir mayúsculas | `Enum.Parse(type, value, ignoreCase: true)` |
| `List<string>` | separado por comas | sin espacios en los extremos, se descartan las entradas vacías |
| `Dictionary<string, string>` | `nombre=valor, nombre=valor` | claves y valores sin espacios en los extremos; una entrada sin `=` es un error |
| cualquier otro (`TaskDetection.Tools`, `TaskDetection.Projects`) | — | `ArgumentException("... cannot be set from the command line.")` |

`FormatException`, `OverflowException` y `ArgumentException` de los parsers se envuelven en una única
`ArgumentException` que nombra la clave y el valor. `CultureInfo.InvariantCulture` importa en un Windows en portugués o
en español, donde la cultura actual escribe `0,5`: el archivo de configuración y la línea de comandos usan siempre `.`.

`config set` tiene `[VALUE]` opcional: "Omit to clear". Para un `string?` como `Audio.MicDevice`, borrar significa
`null` (prueba `Empty_value_clears_optional_strings`). Para una lista, significa `[]`.

> ⚠️ **Cuidado.** Borrar también funciona con cadenas no anulables: `earshot config set Output.SpeakerLabelTemplate`
> la pone a `null`, y `ConfigValidator` llama después a `.Contains` sobre `null`. Lo mismo pasa con
> `Updates.Repository` (`.Split` sobre `null`). La `NullReferenceException` resultante no es una de las
> excepciones que captura `ConfigSetCommand`, así que llega al manejador global de la CLI como un "Unhandled error".
> (Anotado en los hallazgos; no reproducido, leído del código.)

### `Format`: de un valor a texto

```csharp
private static string Format(object? value) => value switch
{
    null => "",
    string s => s,
    bool b => b ? "true" : "false",
    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
    IEnumerable e => string.Join(", ", e.Cast<object>()),
    _ => value.ToString() ?? "",
};
```

El orden de las ramas importa: `string` también es `IEnumerable` (de `char`), así que debe ir antes de la
rama `IEnumerable`. `bool` se comprueba antes que `IFormattable` para obtener `true` en minúsculas. Los números y los enums son
`IFormattable`, así que `0.5f` se imprime como `0.5` en cualquier cultura. Las listas se imprimen como `Cuda, Vulkan, Cpu`, que es exactamente
el formato que `Parse` vuelve a aceptar.

## LiveConfig

Archivo: [`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) (contiene dos clases:
`LiveConfig` y `ConfigReloader`)

El commit `8dfc783` (04/12/2026) lo introdujo: "A running Earshot rereads config.json when it changes and
applies it from the next meeting or transcription [...]. Settings the running loops are built on (trigger
mode, poll and chunk intervals, audio folder, screenshots, updates) wait for a restart, and Earshot says so
once. A file that does not parse or validate is ignored."

### La idea: sustituir secciones y dejar que los lectores las recojan

El comentario de la clase explica todo el diseño:

> Every component reads its section from the shared `EarshotOptions` when it next needs it (next meeting,
> next transcription), so swapping sections is enough.

El grabador crea **un único** `EarshotOptions` al arrancar y pasa el mismo objeto a todas partes. La mayoría de los componentes
no copian valores de él; leen `options.Model`, `options.Audio`... en el momento en que los necesitan, a menudo
mediante una lambda de fábrica:

```csharp
() => new DualTrackRecorder(options.Audio),
() => new WhisperTranscriber(options.Model, options.Transcription),
```

Así, si `options.Audio` apunta ahora a un nuevo `AudioOptions`, la próxima grabación recibe el nuevo micrófono. No hay que
notificar a nadie.

Unos pocos bucles son distintos: se *construyeron* a partir de un valor al arrancar. `MicActivityLoopAsync` crea un
`PeriodicTimer` con `PollSeconds`; el constructor de `RecordingEngine` crea su `SessionStore` sobre
`Output.ExpandedAudioDir`; `ScreenshotHotkey` registra el atajo una vez; el bucle de actualizaciones lee `Updates`.
Estos ajustes son "solo con reinicio".

> 💡 **Analogía.** La carta de un restaurante que se imprime cada mañana. Cambiar un precio en la copia maestra (el archivo)
> cambia lo que se cobra al *próximo* cliente, porque los camareros consultan la maestra cada vez. Pero el tamaño de las
> mesas (los ajustes solo con reinicio) se decidió al montar el salón: cambiarlo en el papel no hace nada hasta
> que se vuelve a montar el salón. La analogía falla en un punto: Earshot además *vuelve a poner* el tamaño de mesa viejo en
> el papel nuevo, para que la copia en uso nunca declare un valor que no usa (consulta `Keep` más abajo).

### La tabla de ajustes solo con reinicio

```csharp
private static readonly (string Key, Action<EarshotOptions, EarshotOptions>? Keep)[] RestartOnlySettings =
[
    ("Trigger.Mode", (current, fresh) => fresh.Trigger.Mode = current.Trigger.Mode),
    ("Trigger.PollSeconds", (current, fresh) => fresh.Trigger.PollSeconds = current.Trigger.PollSeconds),
    ("Trigger.ChunkMinutes", (current, fresh) => fresh.Trigger.ChunkMinutes = current.Trigger.ChunkMinutes),
    ("Output.AudioDir", (current, fresh) => fresh.Output.AudioDir = current.Output.AudioDir),
    ("Screenshots.*", null),
    ("Updates.*", null),
];

public static readonly IReadOnlyList<string> RestartOnly = [.. RestartOnlySettings.Select(s => s.Key)];
```

Cada entrada empareja una clave con **cómo conservar su valor en uso**. El commit `84d6109` ("the settings that need a
restart and how each keeps its running value in one table") puso las dos cosas en una sola tabla para que no puedan
separarse: añadir una clave solo con reinicio sin su acción `Keep` se ve en un único lugar.

- Una clave suelta dentro de una sección en vivo (`Trigger.Mode` dentro de `Trigger`) necesita una acción `Keep`, porque la
  sección `Trigger` *sí* se sustituirá (sus `IgnoredApps` son en vivo), y la sección nueva debe llevar el modo viejo.
- Una sección entera (`Screenshots.*`, `Updates.*`) tiene `null`: esas secciones simplemente nunca se sustituyen.

`IsRestartOnly(key)` reconoce claves exactas y prefijos `Section.*`:

```csharp
public static bool IsRestartOnly(string key) =>
    RestartOnly.Any(r => r.EndsWith(".*", StringComparison.Ordinal)
        ? key.StartsWith(r[..^1], StringComparison.Ordinal)
        : key == r);
```

`r[..^1]` quita el `*`, dejando `"Screenshots."`, así que `"Screenshots.Hotkey"` coincide pero un hipotético
`"ScreenshotsX.Key"` no.

### `Changed(a, b)`: qué claves difieren

```csharp
public static IReadOnlyList<string> Changed(EarshotOptions a, EarshotOptions b)
{
    var left = JsonSerializer.SerializeToNode(a, ConfigStore.JsonOptions)!.AsObject();
    var right = JsonSerializer.SerializeToNode(b, ConfigStore.JsonOptions)!.AsObject();
    var changed = new List<string>();
    foreach (var (section, value) in left)
    {
        if (value is not JsonObject leftSection || right[section] is not JsonObject rightSection)
        {
            continue;
        }

        foreach (var (key, leftValue) in leftSection)
        {
            if (!JsonNode.DeepEquals(leftValue, rightSection[key]))
            {
                changed.Add($"{section}.{key}");
            }
        }
    }

    return changed;
}
```

En lugar de comparar 92 propiedades a mano (y olvidar la 93), serializa los dos objetos a un árbol
JSON (`JsonNode`) con las mismas opciones que el archivo, y compara clave por clave con `JsonNode.DeepEquals`. Las listas
se comparan elemento por elemento, los enums por su nombre. Un ajuste nuevo queda cubierto automáticamente. El
`SettingsService` de la app usa el mismo método para saber si el archivo en disco difiere de lo que guardó la última vez.

### `Apply(current, fresh)`: la sustitución

```csharp
public static Result Apply(EarshotOptions current, EarshotOptions fresh)
{
    var changed = Changed(current, fresh);
    var needRestart = changed.Where(IsRestartOnly).ToList();
    var applied = changed.Except(needRestart).ToList();
    if (applied.Count == 0)
    {
        return new Result(applied, needRestart);
    }

    // Keep the running values of what needs a restart, take everything else.
    foreach (var (_, keep) in RestartOnlySettings)
    {
        keep?.Invoke(current, fresh);
    }

    current.Model = fresh.Model;
    current.Transcription = fresh.Transcription;
    current.Trigger = fresh.Trigger;
    current.Audio = fresh.Audio;
    current.Output = fresh.Output;
    current.Retention = fresh.Retention;
    current.Details = fresh.Details;
    current.TaskDetection = fresh.TaskDetection;
    return new Result(applied, needRestart);
}
```

1. Calcula las claves cambiadas y las separa en "aplicadas" (en vivo) y "necesitan reinicio".
2. **No cambió nada en vivo → no cambia nada.** Incluso el objeto `Trigger` sigue siendo la misma instancia, así que el bucle del
   micrófono no se reconfigura para nada (prueba `Apply_with_only_restart_settings_changes_nothing`).
3. Ejecuta cada acción `Keep`: `fresh` recupera los valores en uso de las claves solo con reinicio. Fíjate en que `fresh`
   se **modifica**; el comentario de documentación lo dice: "its sections become the running ones".
4. Sustituye ocho secciones. `Screenshots` y `Updates` no están en la lista: siguen siendo los objetos creados al arrancar.
5. Devuelve `Result(Applied, NeedRestart)`, un record pequeño.

¿Por qué sustituir *todas* las secciones en vivo, incluso las que no cambiaron? Por simplicidad: después de la sustitución, `current` es igual al archivo
salvo en las claves solo con reinicio. El coste es que `Trigger` se sustituye cada vez que cambia cualquier clave en vivo en cualquier sitio,
lo que hace que el bucle del micrófono llame a `tracker.Configure(...)` con los mismos valores. Es inofensivo.

El bucle del micrófono es el único lugar que *vigila* si hubo una sustitución:

```csharp
var trigger = _options.Trigger;
// ...
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

La prueba `Apply_swaps_live_sections_and_keeps_restart_only_values` comprueba `Assert.NotSame(trigger,
current.Trigger)` con el comentario "the mic loop notices a new Trigger and reconfigures": la prueba fija el
contrato del que depende el bucle.

> ⚠️ **Cuidado.** La sustitución es una simple asignación de referencia, hecha en el thread del thread pool del recargador mientras
> otros threads leen `options.X`. Leer o escribir una referencia es atómico en .NET, así que un lector ve o bien
> la sección vieja o bien la nueva, nunca una mezcla. Pero un lector que lee `options.Output` dos veces en una misma operación
> puede ver dos secciones distintas. El código lo tolera porque las secciones se leen "cuando se necesitan la próxima vez".

### ConfigReloader: vigilar el archivo

```csharp
public sealed class ConfigReloader(ConfigStore store, EarshotOptions current)
{
    private DateTime _lastWrite = Timestamp(store.Path);
    private readonly HashSet<string> _restartWarned = new(StringComparer.Ordinal);

    public event Action<LiveConfig.Result>? Applied;
    // ...
    private static DateTime Timestamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
}
```

No usa `FileSystemWatcher`. **Consulta** (polling) la hora de última escritura cada 2 segundos
(`reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token)` en `RunCommand`). Consultar una marca de tiempo es barato, y
evita las trampas conocidas de `FileSystemWatcher` (varios eventos por guardado, eventos perdidos, eventos del
archivo `.tmp` de una escritura atómica).

`CheckNow()` línea por línea:

```csharp
public LiveConfig.Result? CheckNow()
{
    var write = Timestamp(store.Path);
    if (write == _lastWrite)
    {
        return null;
    }

    EarshotOptions fresh;
    try
    {
        fresh = store.Load();
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        // Invalid JSON (or locked): keep the current configuration until the file changes again.
        Log.Warning($"Configuration changed but could not be read: {ex.Message}");
        _lastWrite = write;
        return null;
    }

    _lastWrite = write;
    var errors = ConfigValidator.Validate(fresh);
    if (errors.Count > 0)
    {
        Log.Warning($"Configuration changed but is invalid, keeping the current one: {string.Join(" ", errors)}");
        return null;
    }

    var result = LiveConfig.Apply(current, fresh);
    if (result.Applied.Count > 0)
    {
        Log.Info($"Configuration reloaded: {string.Join(", ", result.Applied)}.");
    }

    // Restart-only settings stay different until a restart: say so once per setting, not on every later edit.
    var newlyPending = result.NeedRestart.Where(_restartWarned.Add).ToList();
    if (newlyPending.Count > 0)
    {
        Log.Warning($"Restart Earshot to apply: {string.Join(", ", newlyPending)}.");
    }

    if (result.Applied.Count + newlyPending.Count == 0)
    {
        return null;
    }

    Applied?.Invoke(result);
    return result;
}
```

1. Misma marca de tiempo → nada que hacer. Este es el camino rápido, el que se toma casi siempre.
2. Cargar. Si el archivo no se puede leer ni analizar, lo registra una vez y **recuerda la nueva marca de tiempo**, para que el mismo archivo
   roto no se vuelva a analizar (ni a registrar) cada 2 segundos. El siguiente guardado volverá a cambiar la marca de tiempo.
3. Validar. Un archivo inválido se ignora entero: el grabador nunca funciona con la mitad de un cambio incorrecto.
4. `Apply`.
5. **Avisar una vez por cada clave solo con reinicio.** Después de `Apply`, las opciones en uso siguen difiriendo del archivo en cada
   clave solo con reinicio, así que cada recarga posterior volvería a informar de ellas. `_restartWarned.Add` devuelve `true` solo
   la primera vez que se añade una clave, y eso se usa como filtro: `Where(_restartWarned.Add)`.
6. Devuelve `null` cuando no pasó nada nuevo; si no, emite `Applied` y devuelve el resultado.

`RunAsync` es un bucle con `PeriodicTimer` que llama a `CheckNow()` y termina sin ruido al cancelarse. Consulta
[Async/await y cancelación](../08-concepts/async-await-and-cancellation.md).

La clase de pruebas `ConfigReloaderTests` adelanta a mano la marca de tiempo del archivo
(`File.SetLastWriteTimeUtc(store.Path, DateTime.UtcNow.AddSeconds(seconds))`) después de cada guardado, para que dos guardados en
el mismo instante sigan pareciendo dos cambios.

### Quién le dice al usuario qué se aplica

- `ConfigSetCommand` compara el antes y el después con `LiveConfig.Changed(before, options).Where(LiveConfig.IsRestartOnly)`
  e imprime "Restart Earshot (tray icon → Exit Earshot, then open it again)..." o "A running Earshot
  applies it within a few seconds (from the next meeting or transcription)."
- `SettingsService.Save` (app) devuelve `NeedsRestart = changed.Any(LiveConfig.IsRestartOnly)`.
- El log del grabador dice "Restart Earshot to apply: ..." una vez por clave.

## EarshotPaths

Archivo: [`EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)

El comentario de la clase enuncia su regla: "Everything is derived from the current user's profile so no personal path
is ever hard-coded."

| Miembro | Valor sin `EARSHOT_HOME` | Con `EARSHOT_HOME=D:\eh` |
|---|---|---|
| `ConfigDir` | `%APPDATA%\Earshot` (roaming) | `D:\eh` |
| `LocalDir` | `%LOCALAPPDATA%\Earshot` (local de la máquina) | `D:\eh` |
| `ConfigFile` | `EARSHOT_CONFIG` si está definida, si no `ConfigDir\config.json` | la misma regla |
| `ModelsDir` | `LocalDir\models` | `D:\eh\models` |
| `LogsDir` | `LocalDir\logs` | `D:\eh\logs` |
| `UpdatesDir` | `LocalDir\updates` | `D:\eh\updates` |
| `DefaultAudioDir` | `LocalDir\recordings` | `D:\eh\recordings` |
| `DefaultTranscriptsDir` | `Documents\Earshot\Transcripts` (`SpecialFolder.MyDocuments`) | `D:\eh\transcripts` |

¿Por qué dos carpetas base? `%APPDATA%` (Roaming) sigue al usuario a otras máquinas en un dominio con perfiles
móviles: un archivo de ajustes pequeño debe estar ahí. `%LOCALAPPDATA%` se queda en esta máquina: gigabytes de modelos y
grabaciones no deben viajar.

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

`Home` es una propiedad, no un campo: cada acceso vuelve a leer la variable de entorno. Una variable vacía
cuenta como no definida. Todas las rutas derivadas también son propiedades, así que una prueba que define `EARSHOT_HOME` lo ve de inmediato.

> ⚠️ **Cuidado.** `OutputOptions.TranscriptsDir` y `AudioDir` se inicializan a partir de `DefaultTranscriptsDir`
> y `DefaultAudioDir` **cuando se crea el objeto de opciones**, y lo que se guarda es el resultado absoluto.
> En una máquina cuya carpeta Documentos está redirigida (por ejemplo a OneDrive), la ruta guardada es la
> redirigida. Por eso `config.example.json` muestra `%USERPROFILE%\Documents\...` y la prueba
> `Example_defaults_match_code_defaults` omite las claves que terminan en `Dir`.

`SameFolder(a, b)` compara dos carpetas a la manera de Windows: ruta completa, ignorando el separador final y las mayúsculas.
Se usa al mover modelos y grabaciones (commit `c465210`).

### `EARSHOT_HOME` y los nombres por copia

Commit `a8bd62d` (04/12/2026), "Let a copy with its own EARSHOT_HOME run beside the installed Earshot":

> The single-instance lock, the stop signal and the dashboard's kernel objects now carry a suffix derived from
> EARSHOT_HOME when it is set, so a portable or development copy no longer reports "already running" (or stops
> the installed one) while the installed Earshot is recording. Without EARSHOT_HOME the names are unchanged.

```csharp
public static string KernelObjectName(string name) => KernelObjectName(name, Home);

internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

public static string InstanceName(string name) => InstanceName(name, Home);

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

Línea por línea:

1. Sin `EARSHOT_HOME` → el nombre no cambia (`Local\Earshot.Run`), así que un Earshot instalado conserva los
   "nombres históricos" y una versión vieja y una nueva siguen viendo el lock de la otra (prueba
   `Installed_copy_keeps_the_historical_names`).
2. Normaliza la carpeta: ruta completa, sin barra final, en mayúsculas. `C:\EarshotA` y `c:\earshota\` son la
   misma carpeta en Windows y deben dar el mismo nombre (prueba `Each_data_folder_gets_its_own_names`).
3. Calcula su hash SHA-256 y conserva los primeros 8 bytes como 16 dígitos hexadecimales en mayúsculas. Una ruta puede ser larga y contener
   caracteres que el nombre de un objeto del kernel no admite (`\` es el separador de espacios de nombres); un hash es corto, de longitud fija y
   seguro. Consulta [Hash criptográfico](../08-concepts/cryptographic-hash.md).
4. Lo añade al final: `Local\Earshot.Run.3F2A...` (16 dígitos hexadecimales).

`InstanceName` sin el prefijo `Local\Earshot.` se reutiliza para cosas que no son objetos del kernel: el
prefijo del Administrador de credenciales de [`ApiKeyVault`](core-platform.md#apikeyvault) y el nombre del valor de la clave Run de
[`StartupRegistration`](core-platform.md#startupregistration). El prefijo `Local\` y lo que significa se
explican en [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md).

## FileNameTemplate

Archivo: [`FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs)

Una reunión que empezó el 02/12/2026 a las 14:00 en Teams, titulada "Sprint Review", se convierte en
`2026-12-02\1400-ms-teams-sprint-review` (después el escritor añade `.md`). Esta clase hace el renderizado
y se asegura de que el resultado sea una **ruta relativa segura**: sin `..`, sin caracteres que Windows prohíbe.

```csharp
public const string Default = "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}";
public const string LegacyDefault = "{date:yyyy-MM-dd}/{time:HHmm}-{app}";
```

### Los tokens

| Token | Valor | Formato por defecto |
|---|---|---|
| `{date}` / `{date:FORMAT}` | el inicio de la reunión, `DateTimeOffset.ToString(FORMAT, InvariantCulture)` | `yyyy-MM-dd` |
| `{time}` / `{time:FORMAT}` | lo mismo, con otro valor por defecto | `HHmm` |
| `{app}` | la aplicación que usó el micrófono (p. ej. `ms-teams`) | — |
| `{title}` | `MeetingTitle.Slug(title)`: letras ASCII en minúsculas y dígitos, otras secuencias → `-`, sin acentos | — |

Los nombres de los tokens no distinguen mayúsculas (`{DATE}` funciona). Cualquier otro nombre lanza
`FormatException("Unknown token '{x}'. Valid tokens: {date}, {time}, {app}, {title}.")`. `{date}` y `{time}`
son el mismo valor con distintos valores por defecto: `{date:HH}` es válido.

### `Render` línea por línea

```csharp
[GeneratedRegex(@"\{(?<name>[a-zA-Z]+)(:(?<format>[^}]*))?\}")]
private static partial Regex TokenRegex();

[GeneratedRegex(@"[-_ .]?\{title\}", RegexOptions.IgnoreCase)]
private static partial Regex TitleTokenRegex();
```

`[GeneratedRegex]` hace que el compilador genere el código de comparación en tiempo de build (un source generator) en lugar de
interpretar el patrón en tiempo de ejecución: más rápido, y compatible con trimming/AOT. `TokenRegex` captura un nombre y un
`:format` opcional hasta el siguiente `}`.

```csharp
public static string Render(string template, DateTimeOffset start, string app, string? title = null)
{
    var slug = Detection.MeetingTitle.Slug(title);
    if (slug.Length == 0)
    {
        template = TitleTokenRegex().Replace(template, "");
    }
```

Cuando no hay título (la mayoría de las aplicaciones no muestran ninguno), `{title}` se elimina **junto con el separador que tiene
delante** (`-`, `_`, espacio o `.`), así que el valor por defecto da `1400-ms-teams`, no `1400-ms-teams-`. Esto conserva los
nombres de archivo de antes para las reuniones sin título (prueba `Title_token_adds_the_meeting_name_or_disappears`).

```csharp
    var rendered = TokenRegex().Replace(template, match =>
    {
        var name = match.Groups["name"].Value.ToLowerInvariant();
        var format = match.Groups["format"].Success ? match.Groups["format"].Value : null;
        return name switch
        {
            "date" => start.ToString(string.IsNullOrEmpty(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture),
            "time" => start.ToString(string.IsNullOrEmpty(format) ? "HHmm" : format, CultureInfo.InvariantCulture),
            "app" => app,
            "title" => slug,
            _ => throw new FormatException($"Unknown token '{{{name}}}'. Valid tokens: {{date}}, {{time}}, {{app}}, {{title}}."),
        };
    });
```

Cada token se sustituye mediante un `MatchEvaluator`. `InvariantCulture` mantiene los nombres estables sea cual sea el idioma
de Windows (sin nombres de mes localizados, salvo que el formato pida `MMMM`, y entonces en inglés).

```csharp
    var segments = rendered
        .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
        .Select(SanitizeSegment)
        .Where(segment => segment.Length > 0)
        .ToArray();

    if (segments.Length == 0)
    {
        throw new FormatException("The template renders to an empty file name.");
    }

    return Path.Combine(segments);
}
```

Tanto `/` como `\` separan carpetas (los usuarios escriben cualquiera de las dos). Cada segmento se sanea por separado, los segmentos vacíos
desaparecen (así `a//b` y una `/` inicial son inofensivos), y las partes se unen con el separador del sistema operativo. Como
cada segmento se limpia por separado, el resultado nunca puede ser absoluto (`C:` se convierte en `C_`) y nunca puede subir
fuera de la carpeta con `..`.

### `SanitizeSegment`

```csharp
public static string SanitizeSegment(string segment)
{
    var invalid = Path.GetInvalidFileNameChars();
    var builder = new StringBuilder(segment.Length);
    foreach (var c in segment)
    {
        builder.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
    }

    // ".." or "." would escape or alias the directory.
    var result = builder.ToString().Trim().TrimEnd('.');
    return result is "." or ".." ? "_" : result;
}
```

- Cada carácter que Windows prohíbe en un nombre de archivo (`< > : " / \ | ? *` y los caracteres de control) se convierte en `_`.
  Así, una aplicación llamada `a:b*c?` se convierte en `a_b_c_` (prueba `Sanitizes_invalid_characters_and_traversal`).
- Se quitan los espacios de los dos extremos y los puntos del final: Windows elimina en silencio los puntos y espacios finales, así que
  `meeting.` y `meeting` serían el mismo archivo.
- `TrimEnd('.')` ya convierte `..` en una cadena vacía (que `Render` descarta); la última línea es una segunda
  protección para quien usa `SanitizeSegment` directamente.

### `MakeUnique`

```csharp
public static string MakeUnique(string basePath, string extension)
{
    var candidate = basePath + extension;
    for (var i = 2; File.Exists(candidate); i++)
    {
        candidate = $"{basePath}-{i}{extension}";
    }

    return candidate;
}
```

Dos reuniones en el mismo minuto en la misma aplicación tendrían el mismo nombre; la segunda pasa a ser `...-2.md`,
después `-3`. Hay una pequeña ventana entre `File.Exists` y la escritura real en la que otro escritor podría
quedarse con el nombre, pero solo un grabador escribe transcripciones a la vez.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| No hay `config.json` | `Load()` devuelve `ForNewInstall()`. `RunCommand.EnsureConfigExists` ejecuta el asistente (interactivo) o guarda esas opciones (en segundo plano) antes de grabar. |
| El archivo tiene un error de sintaxis | `Load()` lanza `InvalidOperationException` nombrando el archivo. Al arrancar, la CLI se niega a ejecutarse y dice por qué. En marcha, el recargador registra "could not be read" una vez y mantiene los ajustes actuales. |
| Un valor está fuera de rango | Al arrancar: se rechaza con los mensajes del validador. En marcha: "is invalid, keeping the current one", registrado con todos los mensajes. |
| Una clave está mal escrita (`"Langauge"`) | Se ignora en silencio (las propiedades JSON desconocidas se omiten); el ajuste conserva su valor por defecto. |
| Una sección entera es `null` (`"Trigger": null`) | El deserializador asigna `null` a la sección; `ConfigValidator` la desreferencia después y lanza `NullReferenceException`, que ni `Load` ni `CheckNow` capturan. (En los hallazgos.) |
| Solo cambió `Trigger.PollSeconds` | `Apply` no cambia nada; el recargador registra "Restart Earshot to apply: Trigger.PollSeconds." una vez. |
| Cambiaron a la vez una clave en vivo y una clave solo con reinicio | Las secciones en vivo se sustituyen; la nueva sección `Trigger` lleva el `PollSeconds` viejo (la acción `Keep`). |
| El usuario guarda dos veces en menos de 2 segundos | El recargador ve una sola marca de tiempo nueva y carga el contenido final una vez. |
| `EARSHOT_CONFIG` apunta a un archivo en otra carpeta | Solo se mueve el archivo de ajustes; los logs, los modelos y las grabaciones se quedan en `%LOCALAPPDATA%\Earshot` (o en `EARSHOT_HOME`). |
| `EARSHOT_HOME` es una ruta relativa | `ConfigDir`/`LocalDir` son relativas al directorio actual, y también el hash de los nombres de objetos del kernel (`Path.GetFullPath`). Una copia arrancada desde otra carpeta sería "otro" Earshot. Usa una ruta absoluta. |
| La plantilla usa `{title:x}` (con formato) y no hay título | `TitleTokenRegex` solo reconoce el `{title}` sin formato, así que el separador se queda (`1400-ms-teams-`); `SanitizeSegment` no quita el `-` final. |
| La plantilla contiene `/` dentro de un formato de fecha (`{date:yyyy/MM}`) | La `/` se convierte en separador de carpetas después del renderizado: `2026\12\...`. Útil, no es un bug. |

## Ajustes que afectan a este módulo

Este módulo *son* los ajustes. Los que cambian su propio comportamiento:

| Ajuste / variable | Efecto aquí |
|---|---|
| `EARSHOT_CONFIG` | Ruta del archivo de ajustes (`EarshotPaths.ConfigFile`) |
| `EARSHOT_HOME` | Base de todas las carpetas de datos, carpeta de transcripciones por defecto, y sufijo de los nombres de objetos del kernel, del prefijo del almacén de claves y de la entrada de inicio |
| `Output.FileNameTemplate` | Lo renderiza `FileNameTemplate.Render`; `ConfigStore.Load` actualiza el valor por defecto antiguo |
| `Output.TranscriptsDir` / `AudioDir` | Las propiedades `Expanded...` las expanden con `Environment.ExpandEnvironmentVariables` |

## Pruebas

| Clase de prueba (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `ConfigPathTests` ([ConfigurationTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigurationTests.cs)) | `Set_parses_each_supported_type` | string, bool (`yes`), int, enum (`continuous`), lista (con entradas vacías) y claves sin distinguir mayúsculas |
| | `Empty_value_clears_optional_strings` | `""` pone un `string?` a `null` |
| | `Set_rejects_unknown_keys_and_bad_values` | sección/clave desconocida, una clave sin punto, `abc` para un int, `maybe` para un bool, un nombre de enum desconocido → `ArgumentException` |
| | `List_exposes_every_section` | se listan claves de varias secciones |
| `ConfigValidatorTests` | `Defaults_are_valid` | `new EarshotOptions()` pasa |
| | `The_details_are_written_on_this_computer_and_each_provider_starts_with_its_best_model` | los valores por defecto de `Details` y la asociación de `ApiModel` |
| | `Rejects_bad_language` | `portuguese`, `""`, `p1` |
| | `Rejects_unknown_runtime_and_template_token_and_repository` | tres reglas independientes |
| | `Every_problem_is_listed_in_the_order_of_the_settings` | los 26 mensajes exactos, en orden |
| | `Ranges_are_checked_at_both_ends` | para 9 rangos, el máximo es válido y máximo + 1 da exactamente un mensaje |
| `ConfigStoreTests` | `Missing_file_returns_defaults`, `Round_trips_and_accepts_comments`, `Invalid_json_raises_a_readable_error` | carga/guardado, enums como cadenas, comentarios `//`, el error nombra el archivo |
| `FileNameTemplateTests` | `Renders_default_template`, `Tokens_without_format_use_defaults`, `Sanitizes_invalid_characters_and_traversal`, `Unknown_token_throws`, `MakeUnique_appends_a_counter` | renderizado, saneamiento, unicidad |
| `TitleTemplateTests` | `Title_token_adds_the_meeting_name_or_disappears`, `The_old_default_template_follows_the_new_one` | `{title}` con y sin título; la migración de la plantilla antigua |
| `KernelObjectNameTests` | `Installed_copy_keeps_the_historical_names`, `Each_data_folder_gets_its_own_names` | sin sufijo sin `EARSHOT_HOME`; sufijo estable con distintas mayúsculas y con `\` final |
| `LiveConfigTests` ([LiveConfigTests.cs](../../../../tests/Earshot.Tests/Configuration/LiveConfigTests.cs)) | `Changed_lists_each_setting_that_differs` | se detectan diferencias en listas, enums y cadenas |
| | `Knows_which_settings_need_a_restart` | claves exactas y prefijos `Section.*` |
| | `Apply_swaps_live_sections_and_keeps_restart_only_values` | nueva instancia de `Trigger`, `Mode` viejo, `AudioDir` viejo |
| | `Every_setting_that_needs_a_restart_keeps_its_running_value` | cada entrada de la tabla; `Screenshots`/`Updates` conservan sus instancias; el contenido exacto de la tabla |
| | `Apply_with_only_restart_settings_changes_nothing` | misma instancia de `Trigger` |
| `ConfigReloaderTests` | `Applies_a_valid_change_once` | evento emitido una vez, `CheckNow` devuelve `null` después |
| | `Keeps_the_current_configuration_when_the_file_is_invalid` | tanto el JSON incorrecto como un valor inválido se ignoran; un archivo válido posterior se aplica |
| | `Reports_a_setting_that_needs_a_restart_once` | la advertencia no se repite; se conserva el valor en uso |
| `ConfigExampleTests` ([ConfigExampleTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigExampleTests.cs)) | `Example_configuration_is_valid_and_lists_every_key` | el ejemplo pasa la validación y todos los nombres de clave aparecen en él |
| | `Example_defaults_match_code_defaults` | cada valor del ejemplo es igual al valor por defecto del código (salvo las claves `...Dir`) |
| `OutputFoldersTests` | `The_folders_expand_environment_variables`, `The_expanded_folders_are_not_settings` | la expansión funciona y nunca se guarda ni se lista |

### Por dentro de la prueba del ejemplo

`config.example.json` es un archivo de documentación, y la documentación se desactualiza. Dos pruebas lo mantienen honesto. La primera
encuentra la raíz del repositorio subiendo desde el binario de la prueba hasta ver `Earshot.slnx`, carga el ejemplo,
lo valida y después comprueba que cada nombre de clave aparece en el texto:

```csharp
foreach (var (key, _) in ConfigPath.List(new EarshotOptions()))
{
    Assert.Contains($"\"{key.Split('.')[1]}\"", text, StringComparison.Ordinal);
}
```

La segunda compara valores: `ConfigPath.Get(example, key)` debe ser igual al valor por defecto para cada clave que no termina en
`Dir`. Juntas significan: añade un ajuste al código y olvida el ejemplo → una prueba falla.

> ⚠️ **Cuidado.** La primera prueba busca el *nombre* de la clave (`"Enabled"`), no `Section.Key`. Un nombre usado en
> dos secciones (`Enabled` está en `Transcription`, `Screenshots` y `TaskDetection`; `Model` y `UseGpu` están en
> `Model`/`Details`; `Hotkey` en `Screenshots`/`TaskDetection`; las tres claves de modelo de API en `Details`/`TaskDetection`)
> se encuentra aunque falte uno de los dos en el ejemplo. La segunda prueba tampoco lo notaría,
> porque una clave que falta se carga con su valor por defecto. (Riesgo bajo; en los hallazgos.)

## Autoevaluación

1. ¿Por qué `LiveConfig.Apply` sustituye objetos de sección enteros en lugar de copiar valores en los existentes?
   <details><summary>Respuesta</summary>Porque los componentes leen <code>options.Section</code> cuando la necesitan
   la próxima vez, un objeto nuevo se recoge de forma natural, y el código que guarda una referencia a la sección vieja (como la variable
   <code>trigger</code> del bucle del micrófono) puede detectar la recarga con <code>ReferenceEquals</code>. Copiar los valores
   en el mismo objeto además permitiría que un lector viera una sección actualizada a medias.</details>
2. Un usuario cambia `Trigger.PollSeconds` de 2 a 5 y, más tarde, `Transcription.Language` de `auto` a `pt`.
   Después del segundo guardado, ¿cuál es el `PollSeconds` en uso, y cuántas veces se registró "Restart Earshot to apply"?
   <details><summary>Respuesta</summary>Sigue siendo 2: la acción <code>Keep</code> copia el valor en uso en el
   <code>Trigger</code> nuevo antes de sustituirlo. La advertencia se registró una vez, después del primer guardado;
   <code>_restartWarned</code> la filtra la segunda vez.</details>
3. ¿Por qué `ConfigStore` usa `SafeFile.WriteAllTextAtomic` en lugar de `File.WriteAllText`?
   <details><summary>Respuesta</summary>El grabador consulta el archivo y lo analiza en cuanto cambia su marca de tiempo.
   Una escritura directa podría leerse a medio hacer y rechazarse como JSON inválido. Escribir en <code>.tmp</code> y moverlo
   sobre el archivo hace que un lector vea o bien el archivo viejo o bien el nuevo.</details>
4. ¿Qué dos cadenas devuelve `EarshotPaths.KernelObjectName("Run")` con y sin
   `EARSHOT_HOME=C:\EarshotA`, y por qué se calcula el hash de la carpeta?
   <details><summary>Respuesta</summary><code>Local\Earshot.Run</code> sin ella, y
   <code>Local\Earshot.Run.</code> seguido de 16 dígitos hexadecimales (los primeros 8 bytes del SHA-256 de
   <code>C:\EARSHOTA</code>) con ella. El hash da un nombre corto, de longitud fija y sin barras invertidas, y el
   mismo nombre para la misma carpeta escrita con cualquier combinación de mayúsculas.</details>
5. ¿Cómo comprueba `ConfigValidator` que `Output.FileNameTemplate` es válido?
   <details><summary>Respuesta</summary>Lo renderiza una vez con <code>FileNameTemplate.Render</code> (hora actual,
   aplicación <code>"app"</code>) y convierte una <code>FormatException</code> en un mensaje. Todo lo que se renderiza es
   válido.</details>
6. ¿Por qué `ConfigPath.Format` comprueba `string` antes que `IEnumerable`?
   <details><summary>Respuesta</summary>Un <code>string</code> es un <code>IEnumerable</code> de
   <code>char</code>; comprobar <code>IEnumerable</code> primero imprimiría <code>"auto"</code> como
   <code>a, u, t, o</code>.</details>
7. ¿Qué hace `ConfigStore.Load` con un archivo que todavía contiene `{date:yyyy-MM-dd}/{time:HHmm}-{app}`, y por qué?
   <details><summary>Respuesta</summary>Lo sustituye, en memoria, por el nuevo valor por defecto que termina en
   <code>-{title}</code>. Ese valor viejo lo escribió la instalación como valor por defecto, no lo eligió el usuario, así que
   debe seguir al nuevo valor por defecto.</details>

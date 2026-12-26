# Qué hace Earshot

[← Inicio](../README.md) · [Visión general](01-what-earshot-does.md) · [Inicio](../README.md) · Siguiente: [Arquitectura →](02-architecture.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página describe el producto **desde el punto de vista de un ingeniero**: el problema que resuelve, lo que el
código promete y lo que no, los programas que lo componen, cada archivo que lee o escribe y exactamente cuándo se
conecta a la red. La versión de la misma historia para el usuario está en el [README](../../../../README.md) y en la
[guía del usuario](../../../manual.es.md).

---

## El problema

La gente pasa horas al día en reuniones en línea (Teams, Google Meet, Zoom, Slack, Discord...). Lo que se decidió
vive en la memoria de alguien o en notas tomadas a toda prisa. Las soluciones habituales tienen sus costos:

| Solución habitual | Costo |
|---|---|
| Un "bot" de reuniones que entra en la llamada (toma de notas en la nube) | Todos lo ven; el audio va a los servidores de una empresa; hace falta una cuenta y, a menudo, una suscripción. |
| La grabación propia de la app de reuniones | Solo algunas apps la tienen, a menudo solo para quien organiza, y el archivo acaba en la nube de esa app. |
| Pulsar "grabar" en una herramienta aparte | Te olvidas. Y después todavía hay que transcribirlo. |

La respuesta de Earshot: un pequeño programa que **vive junto al reloj**, **se da cuenta solo** de que empieza una
reunión (una app abre el micrófono), **graba los dos lados** de la llamada en el equipo y **la transcribe en el
equipo** con un modelo de voz abierto ([Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
Sin bot, sin cuenta, sin subir nada.

> 💡 **Analogía.** Earshot es un taquígrafo judicial que pasa el día sentado en tu oficina. Cuando empieza una
> llamada, se pone a escribir; cuando termina, guarda las páginas escritas en una carpeta con la fecha de hoy.
> Nunca sale de la sala con las páginas. Dónde deja de funcionar la analogía: el taquígrafo entiende lo que oye;
> Earshot solo convierte sonido en palabras, y puede entender mal nombres y jerga (ver [Lo que no garantiza](#lo-que-no-garantiza)).

---

## Lo que hace, en un párrafo por paso

1. **Detecta reuniones.** Cada `Trigger.PollSeconds` (2 s por defecto) el grabador pregunta a Windows qué procesos
   tienen una *sesión de captura activa* en un micrófono (los mismos datos que muestra el mezclador de volumen),
   además del registro de privacidad que controla el icono de micrófono de la barra de tareas. Cuando aparece una
   app relevante, empieza una **sesión**. Ver [Detección](../03-modules/core-detection.md).
2. **Graba los dos lados.** El micrófono que usa la app de la reunión ("Me", `me.wav`) y una copia *loopback* (captura
   del sonido del equipo) de lo que suena en los altavoces o auriculares ("Others", `others.wav`) se escriben como dos
   archivos WAV mono de 16 kHz que comparten un mismo reloj. El micrófono sigue a la app si cambia a otro en mitad de
   la llamada; el loopback es la salida predeterminada de Windows o, con `Audio.FollowAppOutput` activado (desactivado
   por defecto), la salida en la que suena la app, seguida de la misma forma. Ver [Audio](../03-modules/core-audio.md) y [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md).
3. **Transcribe mientras graba.** Cada 2 minutos de reunión se transcribe lo grabado hasta ese momento (con un poco
   de retraso), de modo que, cuando termina, solo quedan los últimos minutos. Con la detección de tareas activada,
   cada 15 s (paso 9). Ver [Pipeline](../03-modules/core-pipeline.md).
4. **Termina la sesión** tras `Trigger.GraceSeconds` (20 s por defecto) sin ninguna app relevante en el micrófono,
   para que silenciar el micrófono o cambiar de dispositivo no parta una reunión en dos.
5. **Convierte el audio en texto.** Cada pista pasa por la detección de actividad de voz y por Whisper; se descartan
   el eco y las "alucinaciones" típicas de Whisper. Ver [Transcripción](../03-modules/core-transcription.md).
6. **Distingue a las personas que hablan** (opcional): *Speaker 1*, *Speaker 2*..., o un nombre real para las voces
   que le enseñaste. Ver [Diarización](../03-modules/core-diarization.md).
7. **Escribe la transcripción** (Markdown con un encabezado YAML), el audio de la reunión en MP3 a su lado y las
   capturas de pantalla tomadas durante la reunión. Ver [Salida](../03-modules/core-output.md).
8. **Opcionalmente describe la reunión** (asunto, etiquetas, personas, resumen) con un modelo de lenguaje local o un
   proveedor de IA. Ver [Detalles de la reunión](../03-modules/core-details.md).
9. **Opcionalmente señala tareas** mientras la reunión sigue (`TaskDetection.Enabled`, apagada por defecto): un
   modelo de lenguaje lee las líneas recién transcritas, cada tarea que alguien pidió se vuelve una tarjeta en la
   app, y solo un clic la abre en la app de Codex o de Claude con el prompt escrito, **sin enviar**. Ver
   [Detección de tareas](../03-modules/core-task-detection.md).
10. **Limpia** las grabaciones y los MP3 con más de `Retention.Days` (30 por defecto) días, y las listas de tareas con
    más de `TaskDetection.KeepDays` (30 por defecto). Una instalación nueva guarda las transcripciones; se puede configurar
    que también se borren. Ver [Retención](../03-modules/core-retention.md).

La historia completa, paso a paso y con diagramas, está en [La vida de una reunión](03-life-of-a-meeting.md).

---

## Lo que garantiza

Estas son promesas en torno a las cuales está construido el código. Cada una indica dónde se hace cumplir.

| Garantía | Cómo la mantiene el código |
|---|---|
| **Un solo grabador a la vez** (una reunión nunca se graba dos veces) | Un mutex con nombre `Local\Earshot.Run` que toma `EngineControl.TryAcquire()`; `earshot run`, `earshot record` y `earshot retry` lo necesitan. La app nunca graba: inicia y controla `earshot.exe`. Ver [Arquitectura › Un grabador](02-architecture.md#un-grabador-muchos-controladores). |
| **El audio está en disco mientras se graba** | `TrackWriter` escribe directamente en la carpeta de la sesión y vacía el buffer cada 5 s (`FlushInterval`). Nada se guarda solo en memoria. |
| **Un fallo, un reinicio o una actualización no pierden ninguna reunión** | Cada sesión tiene un `session.json` con un `Status`. Al arrancar, `RecordingEngine.RecoverUnfinished()` pone en cola todas las sesiones que siguen en `Recording`, `Pending` o `Transcribing`. `WavFile.RepairHeader` arregla los encabezados WAV que quedaron sin terminar. |
| **No puede producirse un bucle de fallos** | Una sesión que estaba en `Transcribing` cuando Earshot murió `SessionStore.MaxAttempts` (3) veces se marca como `Failed` en lugar de reintentarse en cada arranque (commit `1faac82`). |
| **Una transcripción fallida conserva su audio** | La retención omite las sesiones `Failed`, que aparecen en el icono junto al reloj, en el dashboard y en `earshot status`; `earshot retry` las vuelve a transcribir (commit `1faac82`). |
| **Las actualizaciones nunca interrumpen una reunión** | El bucle de actualización espera mientras `RecordingEngine.IsBusy` (una reunión grabándose, o reuniones esperando transcripción o transcribiéndose). |
| **Los logs nunca contienen lo que se dijo** | `Log` está documentado como "operational metadata only"; `StatusFile`, como "metadata only, never transcript text". Es una convención que siguen todos los que lo llaman, no algo que el logger pueda comprobar. La parte de detección de tareas de `status.json` (`TaskDetectionStatus`) lleva solo conteos y rutas, y el detector registra una tarea por su id, no por su título (prueba `The_log_never_holds_what_was_said`). |
| **Los cambios de ajustes se aplican sin reiniciar** (la mayoría) | `ConfigReloader` vigila `config.json` cada 2 s; `LiveConfig` sustituye las secciones de las opciones en uso. Algunas claves esperan a un reinicio (ver [Arquitectura › Configuración en vivo](02-architecture.md#configuración-en-vivo)). |
| **Una copia portátil o de prueba nunca molesta a la instalada** | Con `EARSHOT_HOME` definido, cada nombre de objeto de kernel, la entrada de inicio y el almacén de claves de API reciben un sufijo derivado de esa carpeta (`EarshotPaths.InstanceName`, commits `a8bd62d`, `ffd3ac5`). |
| **La detección de tareas nunca actúa sola, y apagada no cambia nada** | Apagada (por defecto), `TaskDetector.Pace` responde `null` y el motor mantiene su propio ritmo; nada más de ella se ejecuta. Encendida, una tarea es solo una tarjeta: la app la abre en la app de un agente con el clic del usuario (`AgentHandoff.Open`), con el prompt escrito y sin enviar. El motor nunca espera al detector y solo registra en el log lo que este lanza (`RecordingEngine.Companion`). |
| **Un proceso auxiliar nunca sobrevive a Earshot** | `llama-server.exe` se coloca en un *job object* de Windows con "kill on job close" (`ChildProcessJob`). Ver [Job objects](../08-concepts/job-objects.md). |

## Lo que no garantiza

Conocer los límites importa tanto como conocer las funciones. Ninguno de estos puntos es un bug; se derivan del
diseño.

| No garantizado | Por qué |
|---|---|
| **Detectar una reunión en la que ninguna app abre el micrófono** (un webinar que solo miras) | El disparador por defecto (`Trigger.Mode = MicActivity`) es "una app captura de un micrófono". El modo `Continuous`, en cambio, graba todo el tiempo en fragmentos. |
| **Grabar los primeros segundos** cuando `Trigger.StartSeconds > 0` | La sesión solo empieza después de que una app haya tenido el micrófono ese tiempo ("The first seconds of a meeting are not recorded", `TriggerOptions`). El valor por defecto es 0. |
| **Conservar sesiones muy cortas** | Una sesión más corta que `Trigger.MinSessionSeconds` (60 s) se borra, salvo que tenga capturas de pantalla (`RecordingEngine.Finish`). |
| **La ortografía correcta de nombres y jerga** | Whisper adivina; la lista de vocabulario (`Transcription.Vocabulary`) ayuda, pero no puede prometer nada. |
| **Etiquetas de hablante correctas** | La diarización es estadística: las voces que se superponen y las voces parecidas se mezclan (README, *Who is speaking?*). Solo *Me* frente a *Others* es fiable, porque son pistas separadas. |
| **Subtítulos en tiempo real** | La transcripción en vivo se ejecuta cada 2 minutos y deja en paz los últimos 30 s (`PcmTrackReader.LiveMargin`); con la detección de tareas activada, cada 15 s con un margen de 3 s (`TaskDetection.IntervalSeconds`, `TaskDetector.FastMargin`). La transcripción solo está completa cuando termina la reunión. |
| **Encontrar todas las tareas, y solo las reales** | Decide un modelo de lenguaje (`TaskDetection.Sensitivity`: `strict`, `normal`, `broad`); el atajo `Shift+Win+K` le pide que vuelva a mirar los 90 s anteriores a la pulsación. |
| **Los últimos segundos antes de un apagado brusco** | El sistema operativo mata el proceso; el audio escrito desde el último vaciado (como mucho unos 5 s) puede perderse. El resto se recupera en el siguiente arranque. |
| **Protección contra malware que se ejecuta como tú** | Las transcripciones son archivos normales en tu perfil; la clave de API la protege Windows para tu inicio de sesión, y cualquier programa que se ejecute como tú también puede usarla (observaciones de `ApiKeyVault`). |
| **Cualquier cosa que no sea Windows 10/11 x64** | `Directory.Build.props` apunta a `net11.0-windows` y `win-x64`; la captura de audio es WASAPI y la detección lee datos exclusivos de Windows. |

> ⚠️ **Cuidado.** Grabar una conversación puede ser ilegal sin consentimiento. La sección *Privacy and consent* del
> README pide a los usuarios que avisen a los demás participantes. El código no puede hacer que esto se cumpla.

---

## Los tres programas

El repositorio compila **tres proyectos** en **dos ejecutables**. Los detalles del porqué están en
[Arquitectura](02-architecture.md); aquí va la división tal como la ve el usuario.

| Proyecto | Resultado | Qué es | Quién lo inicia |
|---|---|---|---|
| [`src/Earshot.Core`](../../../../src/Earshot.Core) | `Earshot.Core.dll` (dentro de los dos ejecutables) | Todo lo que no es interfaz de usuario: detección, audio, transcripción, diarización, pipeline, salida, detalles, retención, actualizaciones, integración con la plataforma. | Nadie: es una biblioteca. |
| [`src/Earshot.Cli`](../../../../src/Earshot.Cli) | `earshot.exe` | La línea de comandos ([Spectre.Console](../02-fundamentals/09-console-apps-with-spectre.md)), **y** el grabador en segundo plano con su icono junto al reloj (`earshot run --background`), **y** el dashboard de terminal (`earshot`), **y** el servidor MCP (`earshot mcp`). | Tú, Windows al iniciar sesión, la app, un agente de IA. |
| [`src/Earshot.App`](../../../../src/Earshot.App) | `earshot-app.exe` | Una ventana WPF "por encima" del grabador: ajustes, lista y búsqueda de reuniones, voces, modelos, resúmenes con IA, las tareas encontradas en las reuniones. **Nunca graba**. | Tú (menú Inicio), el menú del icono junto al reloj (*Open Earshot*). |

```mermaid
flowchart LR
    U((Tú)) -->|"Menú Inicio"| APP["earshot-app.exe<br/>(ventana)"]
    U -->|terminal| CLI["earshot.exe &lt;comando&gt;"]
    W((Inicio de sesión de Windows)) -->|"Clave Run de HKCU"| BG
    APP -->|"lo inicia si no está en marcha"| BG["earshot.exe run --background<br/>(EL grabador + icono junto al reloj)"]
    CLI -->|"inicia / envía señales"| BG
    AG((Agente de IA)) -->|stdio| MCP["earshot.exe mcp"]
    BG -->|"status.json"| APP
    BG -->|"status.json"| CLI
    BG -->|"status.json"| MCP
```

Por qué un solo ejecutable cumple tantos papeles: un único `earshot.exe` autocontenido (unos 80 MB, con .NET
incluido) es fácil de instalar, actualizar y poner en el `PATH`. El papel que cumple lo deciden sus argumentos y una
variable de entorno, `EARSHOT_BACKGROUND=1` (ver [Arquitectura › Modelo de procesos](02-architecture.md#modelo-de-procesos)).

---

## Archivos en disco

Todo lo que escribe Earshot está bajo el perfil del usuario, así que ninguna ruta personal está escrita en el código
(`EarshotPaths`). `EARSHOT_HOME` mueve **todo** a una sola carpeta (modo portátil, pruebas). `EARSHOT_CONFIG`
apunta a un archivo de configuración concreto.

### Dónde están las carpetas

| Nombre en el código | Por defecto | Con `EARSHOT_HOME=D:\E` |
|---|---|---|
| `EarshotPaths.ConfigDir` (roaming) | `%APPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.LocalDir` (este equipo) | `%LOCALAPPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.ModelsDir` (salvo `Model.Directory`) | `%LOCALAPPDATA%\Earshot\models` | `D:\E\models` |
| `EarshotPaths.LogsDir` | `%LOCALAPPDATA%\Earshot\logs` | `D:\E\logs` |
| `EarshotPaths.DefaultAudioDir` (salvo `Output.AudioDir`) | `%LOCALAPPDATA%\Earshot\recordings` | `D:\E\recordings` |
| `EarshotPaths.DefaultTranscriptsDir` (salvo `Output.TranscriptsDir`) | `Documents\Earshot\Transcripts` | `D:\E\transcripts` |
| Carpeta de instalación (instalador, [Instalador](../05-operations/03-installer.md)) | `%LOCALAPPDATA%\Programs\Earshot` | (no le afecta) |

### Cada archivo, quién lo escribe, quién lo lee

| Archivo | Carpeta | Lo escribe | Lo lee | Contenido |
|---|---|---|---|---|
| `config.json` | ConfigDir | `ConfigStore.Save` (CLI `config`, páginas de la app, configuración inicial) | todos; `ConfigReloader` en el grabador cada 2 s | Todos los ajustes (`EarshotOptions`). Ver [Configuración](../03-modules/core-configuration.md). |
| `app.json` | LocalDir | la app (`AppPreferences`) | la app | Tema, color de énfasis, idioma de la interfaz. (El README dice "next to `config.json`"; el código lo pone en LocalDir. Es la misma carpeta solo con `EARSHOT_HOME`.) |
| `status.json` | LocalDir | el grabador, cada segundo (`StatusFile.Write`) | dashboard, icono junto al reloj, app, `earshot skip`, `earshot mcp` | Un `StatusSnapshot`: estado, app, niveles, cola, reuniones fallidas, pausa, últimos 8 eventos del log y, con la detección de tareas activada, su estado, conteos y rutas de archivos (`Tasks`). Se borra cuando el grabador se detiene. |
| `open-page.txt` | LocalDir | el icono junto al reloj, al hacer clic en un globo de una tarea (`AppPageRequest.Write`) | la app, al abrirse o pasar al frente (`AppPageRequest.Take`, y luego se borra) | La página que mostrar (`tasks`). Se ignora pasado un minuto. |
| `pause.json` | LocalDir | `earshot pause`, la app, el icono junto al reloj (`PauseState`) | el grabador | Hasta cuándo está en pausa la grabación. Ausente = sin pausa. Sobrevive a los reinicios. |
| `voices.json` | LocalDir | `earshot voices add`, la app (`VoiceLibrary`) | el transcriptor | Huellas de voz (números), nunca audio. |
| `details.lock` | LocalDir | `LocalModelTurn.TakeAsync` (detalles de la reunión; lectura final de la detección de tareas con el modelo local) | otros procesos de Earshot | Un archivo exclusivo que se borra al cerrarse: un solo modelo de lenguaje local a la vez en este equipo. |
| `logs\earshot-yyyyMMdd.log` | LocalDir | `Log` en cada proceso | tú, `earshot gpu status` | Una línea por evento. Se conserva 14 días (`Log.Prune()` en cada arranque de la CLI). |
| `models\ggml-*.bin` | models | `ModelDownloader` | `WhisperTranscriber` | Modelos de Whisper y el modelo VAD de Silero. |
| `models\*.onnx` | models | `ModelDownloader` | diarización | Modelos de segmentación y de embeddings de hablante. |
| `models\cuda\...` | models | `earshot gpu install` (`CudaRuntime`) | Whisper.net | Runtime opcional de NVIDIA. |
| `models\llama.cpp-b13004\`, `models\*.gguf` | models | `DetailsSetup` | `LlamaServer` | llama.cpp y el modelo de lenguaje local para los detalles de la reunión. |
| `recordings\<yyyyMMdd-HHmmss-app>\session.json` | AudioDir | `SessionStore.Save` (atómico) | el grabador, `earshot status`, retención | Un `SessionInfo`: app, título, horas, estado, intentos, pistas, capturas de pantalla, error. |
| `...\me.wav`, `...\others.wav` | carpeta de la sesión | `TrackWriter` | transcripción, diarización, exportación | PCM de 16 bits, mono, 16 kHz. |
| `...\me.wav.chunks.json` | carpeta de la sesión | `ChunkCache` | la transcripción final | Texto ya transcrito durante la grabación. |
| `...\others.wav.diarization.json` | carpeta de la sesión | `DiarizationCache` | la diarización final | Ventanas de hablantes ya procesadas. |
| `...\others.wav.voices.json` | carpeta de la sesión | `MeetingVoices` | `earshot voices add --transcript` | La huella de voz de cada hablante. |
| `...\tasks.json` | carpeta de la sesión | el grabador y la app, a través de `TaskStore.Update` (mutex con nombre, escritura atómica) | la página *Tareas* de la app, `earshot mcp` | Solo detección de tareas: las tareas de la reunión mientras sigue (`TaskFile`). Se mueve junto a la transcripción al final. |
| `...\live.md` | carpeta de la sesión | `TaskDetector`, tras cada pasada en vivo | `earshot mcp` (`live_transcript`) | Solo detección de tareas: lo transcrito hasta ahora, como líneas de transcripción. |
| `...\meeting.mp3` (etc.) | carpeta de la sesión | `SessionTranscriber.SaveRecordingOnly` | tus propias herramientas | Solo cuando `Transcription.Enabled = false`. |
| `<date>\<HHmm-app-title>.md` (o `.txt`) | TranscriptsDir | `TranscriptWriter.Write` | tú, la app, la búsqueda, MCP, retención | La transcripción. Lleva la marca `generator: Earshot` para que la retención sepa que es de Earshot. |
| `<name>.mp3`, `<name>.me.mp3`, `<name>.others.mp3` | TranscriptsDir | `MeetingAudioExporter` | tú | El audio de la reunión junto a su transcripción. |
| `<name>\00-12-34.png` | TranscriptsDir | `SessionStore.AddScreenshot` | la transcripción las enlaza | Capturas de pantalla tomadas con `Shift+Win+X`. |
| `<name>.details.json` | TranscriptsDir | `MeetingDetailsFile.Write` | la app, la búsqueda, MCP | Asunto, etiquetas, personas, resumen. |
| `<name>.tasks.json` | TranscriptsDir | `TaskStore.Move` (el grabador), luego `TaskStore.Update` (la app) | la app, MCP, la retención | Las tareas encontradas en la reunión y su estado (nueva, enviada, descartada). Se borra con la transcripción, o pasado `TaskDetection.KeepDays`. |
| `<name>.summary.md` | TranscriptsDir | un agente de IA (la [skill](../03-modules/agent-skill.md)) — **nunca Earshot** | la app, la búsqueda, MCP, retención | Resumen para personas con front matter YAML. |
| `earshot.exe.new`, `earshot.exe.old` | carpeta de instalación | `UpdateService` | el siguiente arranque (limpieza) | La actualización que se está instalando / la versión anterior. |
| Valor `Earshot` de `HKCU\...\CurrentVersion\Run` | registro | `StartupRegistration` | Windows al iniciar sesión | `"...\earshot.exe" run --background`. Ver [Registro de Windows](../08-concepts/windows-registry.md). |
| Credencial `Earshot/<provider>` | Administrador de credenciales | la app (`ApiKeyVault`) | `ApiDetails` | La clave de API de un proveedor de IA. Ver [Administrador de credenciales](../08-concepts/credential-manager.md). |
| Una entrada `earshot` en `claude_desktop_config.json`, `~\.claude.json` y `~\.codex\config.toml` | configuración de Claude y de Codex | [`AgentConnector`](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect), solo cuando conectas uno de ellos | Claude, Codex | Dónde está el servidor MCP de Earshot. Una copia del archivo queda al lado (`.earshot-backup`), salvo de `.claude.json`, que cambia el propio Claude Code; desconectar o desinstalar quita la entrada. |

> 🧪 **Pruébalo.** Mira los archivos que crearía una copia portátil, sin tocar tus datos reales de Earshot:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-play"
> earshot config path        # prints ...\earshot-play\config.json
> earshot status             # reads that folder only
> Get-ChildItem $env:EARSHOT_HOME -Recurse | Select-Object FullName
> Remove-Item Env:EARSHOT_HOME
> ```

---

## Modelo de privacidad

La privacidad de Earshot descansa sobre cuatro decisiones, cada una visible en el código:

1. **Calcular donde están los datos.** Whisper (a través de Whisper.net/whisper.cpp), el modelo de actividad de voz,
   los modelos de diarización (sherpa-onnx) y, opcionalmente, el modelo de lenguaje (llama.cpp) se ejecutan todos en
   el equipo del usuario. Ver [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md).
2. **Sin telemetría, sin cuenta.** No hay código que envíe datos de uso. Las únicas conexiones salientes se enumeran
   en la sección siguiente.
3. **Canales secundarios solo con metadatos.** El log (`Log`), el archivo de estado (`StatusFile`) y los globos del
   icono junto al reloj llevan nombres de apps, horas, rutas y mensajes de error, nunca texto de la transcripción.
   `EngineEvents` centraliza los dos mensajes de log que otro código analiza, para que no puedan desincronizarse.
   Una excepción: el globo *Task detected* muestra el título de la tarea, que el modelo de lenguaje escribió a
   partir de lo que se dijo.
4. **Secretos en el almacén del sistema operativo.** Las claves de API van al Administrador de credenciales de
   Windows con `CRED_PERSIST_LOCAL_MACHINE` ("never roams"), se escriben solo en la app (no en la línea de comandos,
   para que no queden en el historial del shell) y se envían solo al propio host del proveedor por HTTPS (protección
   de `ApiDetails`).

Lo que Earshot **no** protege: las transcripciones y el audio son archivos normales que puede leer cualquier cosa que
se ejecute como tú; enviar una transcripción a una IA en la nube (chat, agente, `Details.Provider` o la detección
de tareas con un proveedor) es decisión tuya, y también lo es enviar una tarea a la app de Codex o de Claude; el
comando de `Output.OnSessionComplete` es tuyo. El lado de la seguridad se trata a fondo en el
[modelo de amenazas](../06-security-and-privacy/01-threat-model.md).

## Qué sale a internet, y cuándo

| Qué | Host (según el código) | Cuándo | Cómo se verifica |
|---|---|---|---|
| Modelos de Whisper | `huggingface.co/ggerganov/whisper.cpp` (`ModelInfo.DownloadUri`) | Primera ejecución, o `earshot models download` | Tamaño comparado con `Content-Length` (sin hash fijado). Una descarga interrumpida continúa. |
| Modelo VAD de Silero | a través de `WhisperGgmlDownloader` de Whisper.net | Primera ejecución cuando `Model.UseVad` | — |
| Modelos de diarización | `huggingface.co` y las releases de `github.com/k2-fsa/sherpa-onnx` (`ModelCatalog`) | Cuando se activa la diarización | — |
| Runtime de CUDA | `api.nuget.org`, `developer.download.nvidia.com` (`CudaRuntime`) | Solo `earshot gpu install` | SHA-256 fijado. |
| llama.cpp y el modelo de lenguaje | `github.com/ggml-org/llama.cpp`, `huggingface.co` (`DetailsCatalog`) | Solo cuando se descargan para los detalles de la reunión | SHA-256 fijado. |
| Comprobación de actualizaciones | `api.github.com/repos/<Updates.Repository>/releases` (`UpdateService.CheckAsync`) | 1 min después del arranque y luego cada `Updates.CheckIntervalHours` (6 h), si `Updates.AutoCheck` | — |
| Descarga de la actualización | los assets de la release (solo HTTPS) | Cuando existe una versión más nueva y `Updates.AutoInstall` | SHA-256 del asset `.sha256` de la release; una release sin él se rechaza. |
| Texto de la transcripción de la reunión + vocabulario | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` (`ApiDetails`) | Solo con `Details.Provider` definido y una clave guardada | HTTPS; cualquier otro host se rechaza. |
| Las líneas recién transcritas (y los `TaskDetection.ContextMinutes` anteriores), el título de la reunión, los títulos de las tareas ya encontradas, los nombres y palabras clave de tus proyectos | Los mismos tres hosts (`TaskModels` → `ApiDetails`) | Mientras se graba una reunión, cada `TaskDetection.IntervalSeconds` (15 s), solo con `TaskDetection.Enabled` y un proveedor: `TaskDetection.Provider`, o el valor por defecto `summaries`, que sigue a `Details.Provider` | HTTPS; la misma comprobación de host. Con el modelo local, nada sale del equipo. |
| Nada más | — | — | `llama-server` se ejecuta con `--offline` y escucha solo en `127.0.0.1`. El servidor MCP se comunica por stdio; lo que Claude o Codex leen por él va a la empresa que los hace, cuando les pides algo. Una tarea enviada a un agente es un enlace `codex://` o `claude://` que Windows abre con tu clic; lo que esa app haga después es cosa suya. |

> ⚠️ **Cuidado.** "Se verifica", en la tabla de arriba, significa *integridad de la descarga*, no *autenticidad del autor*: un checksum
> publicado junto a un archivo en la misma release protege contra una descarga dañada, no contra una release
> comprometida. La firma de código (aún no activa, ver [Firma de código](../08-concepts/code-signing.md)) es lo que
> añadiría autenticidad. Ver también [Hash criptográfico](../08-concepts/cryptographic-hash.md).

---

## Adónde ir después

- Cómo está organizado el código: [Arquitectura](02-architecture.md).
- El recorrido de una reunión por el código: [La vida de una reunión](03-life-of-a-meeting.md).
- Una palabra que no conoces: [Glosario](04-glossary.md).

## Autoevaluación

1. ¿Qué dos fuentes combina el grabador para saber qué app está usando el micrófono?
   <details><summary>Respuesta</summary>Las sesiones de audio de WASAPI (`AudioSessionMicUsageSource`, los datos del mezclador de volumen) y el registro de privacidad "capability access" (`RegistryMicUsageSource`), combinadas por `CompositeMicUsageSource`.</details>
2. ¿Por qué una reunión nunca puede grabarse dos veces, aunque estén abiertos la app, el dashboard y una terminal?
   <details><summary>Respuesta</summary>Solo graba el proceso que tiene el mutex con nombre `Local\Earshot.Run` (`EngineControl.TryAcquire`). La app nunca graba; inicia `earshot run --background` y le envía señales.</details>
3. Earshot falló en medio de una reunión. ¿Qué pasa en el siguiente arranque?
   <details><summary>Respuesta</summary>`RecoverUnfinished` encuentra la sesión con `Status = Recording` en su `session.json`, pone en `EndedAt` la hora de la última escritura de sus archivos WAV y la pone en cola. Antes de transcribir, `WavFile.RepairHeader` corrige los tamaños de los WAV.</details>
4. ¿Dónde está `app.json`, y dónde dice el README que está?
   <details><summary>Respuesta</summary>En `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`). El README dice "next to `config.json`", que está en `%APPDATA%\Earshot`; solo coinciden con `EARSHOT_HOME`.</details>
5. ¿Qué conexiones salientes pueden enviar lo que se dijo en una reunión, y qué las activa?
   <details><summary>Respuesta</summary>Dos solicitudes a un proveedor de IA (Anthropic, OpenAI, Google), cada una con una clave guardada en la app: los detalles de la reunión, cuando `Details.Provider` no es `local` (el texto de la transcripción y el vocabulario); y la detección de tareas, cuando `TaskDetection.Enabled` está activado y su proveedor (o, con `summaries`, el de los detalles) no es `local` (las líneas recién dichas, cada pocos segundos, mientras se graba la reunión).</details>
6. ¿Por qué existe `status.json`, en lugar de que la app le pregunte directamente al grabador?
   <details><summary>Respuesta</summary>El grabador es otro proceso. Escribir una pequeña instantánea JSON cada segundo es el canal entre procesos más simple que muchos lectores (icono junto al reloj, dashboard, app, MCP, `earshot skip`) pueden usar sin ninguna conexión ni protocolo. Ver [Comunicación entre procesos](../08-concepts/inter-process-communication.md).</details>

# Glosario

[← La vida de una reunión](03-life-of-a-meeting.md) · [Visión general](01-what-earshot-does.md) · [Inicio](../README.md) · Siguiente: [Audio digital →](../02-fundamentals/01-digital-audio.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Cada término que se usa en esta wiki, con una definición de una línea y dónde leer más. Los números de las
definiciones son los valores por defecto que hay en el código. Los términos están agrupados por tema y ordenados
alfabéticamente dentro de cada grupo por su nombre en inglés (el que usa el código), seguido, cuando la hay, de la
palabra que usa esta wiki en español; usa la búsqueda del navegador (`Ctrl+F`) para encontrar uno.

- [Las palabras propias de Earshot](#las-palabras-propias-de-earshot)
- [Audio](#audio)
- [Reconocimiento de voz e IA](#reconocimiento-de-voz-e-ia)
- [Windows y .NET](#windows-y-net)
- [Interfaz de usuario](#interfaz-de-usuario)
- [Build, release y seguridad](#build-release-y-seguridad)

---

## Las palabras propias de Earshot

| Término | Definición | Para saber más |
|---|---|---|
| **After-update** | El argumento `--after-update <pid>` que recibe una versión recién instalada, para que espere a que el proceso antiguo termine y borre `earshot.exe.old`. | [Actualizaciones](../03-modules/core-updates.md) |
| **App** (la app de Earshot) | `earshot-app.exe`, la ventana WPF por encima del grabador; nunca graba por sí misma. | [App: shell y servicios](../03-modules/app-shell-and-services.md) |
| **Attempts** / *intentos* | Cuántas veces se inició la transcripción de una sesión (`SessionInfo.Attempts`), guardado antes de cada intento; al llegar a 3 (`SessionStore.MaxAttempts`) se marca como *Failed*. | [La vida de una reunión › Recuperación tras un fallo](03-life-of-a-meeting.md#recuperación-tras-un-fallo) |
| **Background mode** / *modo en segundo plano* | `earshot run --background` con `EARSHOT_BACKGROUND=1`: el grabador sin ventana, con un icono junto al reloj. | [Arquitectura › Modelo de procesos](02-architecture.md#modelo-de-procesos) |
| **Busy** / *ocupado* | `RecordingEngine.IsBusy`: se está grabando una reunión, o hay reuniones esperando transcripción o transcribiéndose. Las actualizaciones esperan mientras está ocupado. | [Pipeline](../03-modules/core-pipeline.md) |
| **Chunk** (continuo) / *fragmento* | Una parte de una grabación en modo `Continuous`, de `Trigger.ChunkMinutes` (15) minutos. | [La vida de una reunión › Modo continuo](03-life-of-a-meeting.md#modo-continuo) |
| **Chunk** (de voz) / *fragmento* | Un tramo de habla de 28 s como máximo, encontrado por la VAD, que se envía a Whisper de una sola vez; su texto se guarda en caché en `*.chunks.json`. | [Transcripción](../03-modules/core-transcription.md) |
| **Chunk cache** / *caché de fragmentos* | `ChunkCache`, `me.wav.chunks.json`: el texto de cada fragmento de voz ya transcrito, reutilizado solo cuando el inicio, el fin y los ajustes coinciden exactamente. | [Transcripción](../03-modules/core-transcription.md) |
| **Companion** / *acompañante* (de la reunión) | Un `IMeetingCompanion` puesto como `RecordingEngine.Companion`: sigue cada reunión al lado del motor (fija el ritmo en vivo, recibe cada pasada en vivo, el final, la transcripción); el motor nunca lo espera y solo registra en el log lo que lanza. La detección de tareas es el único que existe. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Continuous mode** / *modo continuo* | `Trigger.Mode = Continuous`: grabar todo el tiempo en fragmentos, sin detección. | [Pipeline](../03-modules/core-pipeline.md) |
| **Controller** / *controlador* | Cualquier proceso que envía una señal al grabador (`earshot stop/pause/skip/retry`, la app, el icono junto al reloj). | [Arquitectura › Un grabador](02-architecture.md#un-grabador-muchos-controladores) |
| **Crash-loop guard** / *protección contra bucles de fallos* | La regla que marca una sesión como *Failed* después de que Earshot muriera 3 veces mientras la transcribía, en lugar de reintentarla en cada arranque. | [La vida de una reunión › Recuperación tras un fallo](03-life-of-a-meeting.md#recuperación-tras-un-fallo) |
| **Dashboard** | El estado en vivo en una terminal (`earshot`), redibujado dos veces por segundo a partir de `status.json`. | [CLI: Program y comandos](../03-modules/cli-program-and-commands.md) |
| **Details** (detalles de la reunión) | El asunto, las etiquetas, las personas y el resumen de una reunión, en `<name>.details.json` o en el front matter de `<name>.summary.md`. | [Detalles de la reunión](../03-modules/core-details.md) |
| **Discard / skip** / *descartar / omitir* | *Don't record this meeting*: dejar de grabar la reunión actual y borrarla (`RecordingEngine.DiscardCurrent`). | [La vida de una reunión › Omitir](03-life-of-a-meeting.md#omitir-dont-record-this-meeting) |
| **Done** | Estado de la sesión después de que se escribiera su transcripción (o el audio en modo solo grabar). | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine** / *motor* | `RecordingEngine`, el bucle siempre activo dentro del grabador: detección, sesiones, cola. | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine state** / *estado del motor* | `Starting`, `Listening`, `Recording`, `Paused`, `Stopped` (`EngineState`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Failed** | Estado de la sesión después de que fallaran todos los intentos; su audio se conserva hasta `earshot retry` o `--discard`. | [Pipeline](../03-modules/core-pipeline.md) |
| **Fast margin** / *margen rápido* | `TaskDetection.FastMargin` (activado): con la detección de tareas, las pasadas en vivo dejan fuera solo los últimos 3 s de las pistas (`TaskDetector.FastMargin`) en lugar de 30 s. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Front window** / *ventana al frente* | El papel de "la única ventana de Earshot" que comparten la app y el dashboard (`FrontWindow`, mutex `Local\Earshot.Dashboard`). | [Arquitectura › Una ventana a la vez](02-architecture.md#una-ventana-a-la-vez-frontwindow) |
| **Grace** (grace period) / *margen* | `Trigger.GraceSeconds` (20): cuánto tiempo debe estar libre el micrófono antes de que termine una sesión, para que silenciar el micrófono o cambiar de dispositivo no parta una reunión. | [Detección](../03-modules/core-detection.md) |
| **Hook** | `Output.OnSessionComplete`: un comando que se ejecuta a través de `cmd.exe` después de cada reunión, con variables de entorno `EARSHOT_*`. | [La vida de una reunión › El hook](03-life-of-a-meeting.md#el-hook-onsessioncomplete) |
| **Ignored apps / only apps** / *apps ignoradas / solo estas apps* | `Trigger.IgnoredApps` / `Trigger.OnlyApps`: apps que nunca inician una sesión / las únicas que la inician, comparadas por el comienzo de una palabra. | [Detección](../03-modules/core-detection.md) |
| **Instance name** / *nombre de instancia* | Un nombre con un sufijo derivado de `EARSHOT_HOME` (`EarshotPaths.InstanceName`), para que una copia portátil tenga sus propios locks, su entrada de inicio y su almacén de claves. | [Arquitectura › Carpetas de datos](02-architecture.md#carpetas-de-datos-y-modo-portátil) |
| **Known voice** / *voz conocida* | Una persona enseñada con `earshot voices add`, guardada como huellas de voz en `voices.json`. | [Diarización](../03-modules/core-diarization.md) |
| **Label** / *etiqueta* | El nombre del hablante en una línea de la transcripción: `Me`, `Others`, `Speaker N` o un nombre conocido (`Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate`). | [Salida](../03-modules/core-output.md) |
| **Launcher** / *lanzador* | El `earshot.exe run --background` de vida corta que se inicia al iniciar sesión, que solo arranca el grabador invisible y termina. | [La vida de una reunión › Inicio de sesión](03-life-of-a-meeting.md#1-inicio-de-sesión-arranca-el-grabador) |
| **Listening** / *escuchando* | Estado del motor mientras espera a que una app use el micrófono. | [Pipeline](../03-modules/core-pipeline.md) |
| **Live margin** / *margen en vivo* | Los últimos 30 s de una pista que aún se está grabando, que la transcripción y la diarización en vivo dejan en paz (`PcmTrackReader.LiveMargin`); 3 s con el margen rápido de la detección de tareas. | [Transcripción](../03-modules/core-transcription.md) |
| **Live pace** / *ritmo en vivo* | `LivePace(Interval, FirstPass, Margin)`: cada cuánto quiere un acompañante que se transcriba la reunión mientras se graba; la detección de tareas pide 15 s, 15 s, 3 s. `null` mantiene el ritmo propio del motor. | [La vida de una reunión › Detección de tareas](03-life-of-a-meeting.md#detección-de-tareas-opcional) |
| **Live pass / live transcription** / *pasada en vivo / transcripción en vivo* | Cada 2 min de reunión (`LivePassInterval`), transcribir y diarizar lo grabado hasta ese momento (`LiveTranscription`); cada 15 s con la detección de tareas activada (la diarización se queda en 2 min). | [La vida de una reunión › Transcripción en vivo](03-life-of-a-meeting.md#transcripción-en-vivo) |
| **Live transcript** / *transcripción en vivo* (archivo) | Lo que una pasada en vivo lleva transcrito, con las dos pistas combinadas (`LiveTranscript`); la detección de tareas lo escribe como `live.md` en la carpeta de la grabación, para la herramienta MCP `live_transcript`. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Marked task** / *tarea marcada* | Una tarjeta añadida con el atajo `Shift+Win+K` (`TaskDetection.Hotkey`, `TaskDetector.MarkHere`): "aquí hay una tarea"; la siguiente comprobación vuelve a leer los 90 s anteriores (`DetectedTask.Marked`). | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Me / Others** | Las dos pistas y sus etiquetas por defecto: tu micrófono y el sonido del equipo. | [Audio](../03-modules/core-audio.md) |
| **Meeting title** / *título de la reunión* | El nombre de la reunión, leído de los títulos de las ventanas de la app de reuniones (`MeetingTitle`, `MeetingTitleSampler`). | [Detección](../03-modules/core-detection.md) |
| **MicActivity mode** / *modo MicActivity* | `Trigger.Mode = MicActivity` (por defecto): una sesión empieza cuando una app relevante captura de un micrófono. | [Detección](../03-modules/core-detection.md) |
| **Min session** / *sesión mínima* | `Trigger.MinSessionSeconds` (60): las sesiones más cortas sin capturas de pantalla se borran. | [Pipeline](../03-modules/core-pipeline.md) |
| **Pause** / *pausa* | No se graba ninguna reunión hasta una hora dada (`pause.json`, `PauseState`); sobrevive a los reinicios. | [La vida de una reunión › Pausa](03-life-of-a-meeting.md#pausa) |
| **Pending** | Estado de la sesión: grabada, esperando en la cola (también después de un apagado o de un intento fallido). | [Pipeline](../03-modules/core-pipeline.md) |
| **Portable mode** / *modo portátil* | Ejecutar con `EARSHOT_HOME` definido: todos los datos en una carpeta, locks separados. | [Variables de entorno](../08-concepts/environment-variables.md) |
| **Queue** (cola de transcripción) / *cola* | El `Channel<SessionInfo>` de reuniones terminadas, que el worker transcribe de una en una. | [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md) |
| **Record only** / *solo grabar* | `Transcription.Enabled = false`: las sesiones se graban y se guarda su audio, pero nunca se transcriben. | [La vida de una reunión › La transcripción está desactivada](03-life-of-a-meeting.md#la-transcripción-está-desactivada) |
| **Recorder** / *grabador* | El único proceso que graba: `earshot run --background` (o `--foreground`), dueño de `Local\Earshot.Run`. | [Arquitectura › Un grabador](02-architecture.md#un-grabador-muchos-controladores) |
| **Recording** / *grabando* | Estado del motor, y estado de la sesión, mientras se captura audio. | [Pipeline](../03-modules/core-pipeline.md) |
| **Restart budget** / *presupuesto de reinicios* | `RestartBudget`: una captura perdida puede reiniciarse 20 veces seguidas; un minuto de captura estable pone la cuenta a cero. | [Audio](../03-modules/core-audio.md) |
| **Restart-only setting** / *ajuste que requiere reinicio* | Un ajuste sobre el que están construidos los bucles en marcha (`Trigger.Mode`, `PollSeconds`, `ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`); se aplica en el siguiente arranque. | [Configuración](../03-modules/core-configuration.md) |
| **Retention** / *retención* | Borrar las grabaciones y los MP3 con más de `Retention.Days` (30) días, cada hora, y también las transcripciones cuando `DeleteTranscripts` está activado (desactivado en una instalación nueva); nunca las sesiones sin transcribir. Las listas de tareas también se borran pasado `TaskDetection.KeepDays` (30). | [Retención](../03-modules/core-retention.md) |
| **Send target** / *destino de envío* | Un botón de cada tarjeta de tarea: `codex`, `claude` o el nombre de una herramienta del usuario (`TaskDetection.Tools`); `TaskDetectionOptions.SendTargets()` los lista, el principal (`Target`) primero. Un clic lo abre con el prompt escrito, nunca enviado. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Session** / *sesión* | Una grabación: una carpeta en `Output.AudioDir` con `session.json` y sus pistas (`SessionInfo`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Session id** / *id de sesión* | `yyyyMMdd-HHmmss-<app>` (más `-2`, `-3`... si hay coincidencia): el nombre de la carpeta de la sesión. | [Pipeline](../03-modules/core-pipeline.md) |
| **Shared clock** / *reloj compartido* | El único `Stopwatch` que siguen las dos pistas, para que el mismo tiempo signifique el mismo instante en `me.wav`, `others.wav` y la transcripción. | [Audio](../03-modules/core-audio.md) |
| **Skill** (skill para agentes) | `analyze-meeting`, un `SKILL.md` que enseña a los agentes de programación a convertir una transcripción en tareas; se instala con `earshot skill install` o `earshot connect`. | [Skill para agentes](../03-modules/agent-skill.md) |
| **Sleep gap** / *hueco por suspensión* | Dos ticks del motor separados por más de 60 s (`SleepGapThreshold`): el equipo se suspendió, así que la reunión termina donde empezó el hueco. | [La vida de una reunión › Suspensión](03-life-of-a-meeting.md#suspensión-e-hibernación) |
| **Stale status** / *estado caducado* | Un `status.json` con más de 5 s de antigüedad (`StatusSnapshot.StaleAfter`): se trata como "no está en marcha". | [Arquitectura › El estado](02-architecture.md#el-estado-statusjson) |
| **Start delay** / *retraso de inicio* | `Trigger.StartSeconds` (0): una app debe tener el micrófono durante este tiempo antes de que empiece una sesión. | [Detección](../03-modules/core-detection.md) |
| **Status snapshot** / *instantánea de estado* | `StatusSnapshot`: lo que está haciendo el grabador, escrito en `status.json` cada segundo; solo metadatos. | [Pipeline](../03-modules/core-pipeline.md) |
| **Summary** (`.summary.md`) / *resumen* | El resumen legible por personas que un agente de IA escribe junto a una transcripción; Earshot nunca lo escribe, pero lee su front matter. | [Salida](../03-modules/core-output.md) |
| **Switched** | Evento del tracker: la app que inició la sesión soltó el micrófono mientras otra app lo tiene: terminar esta reunión y empezar una nueva. | [Detección](../03-modules/core-detection.md) |
| **Task** / *tarea* (detectada) | Algo que alguien pidió o asumió en una reunión, encontrado por el modelo de lenguaje (`DetectedTask`): título, descripción, cita, quién lo pidió, momento, carpeta del proyecto, preguntas; estado `New`, `Sent` o `Dismissed`. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Task detection** / *detección de tareas* | Función opcional, apagada por defecto (`TaskDetection.Enabled`): mientras se graba una reunión, un modelo de lenguaje lee las líneas recién dichas y convierte las tareas en tarjetas; el usuario entrega una a la app de Codex o de Claude con un clic. | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Task file** / *archivo de tareas* (lista de tareas) | El `TaskFile` de una reunión: `tasks.json` en su carpeta de grabación mientras sigue, luego `<name>.tasks.json` junto a la transcripción; solo se cambia a través de `TaskStore` (mutex con nombre `Local\Earshot.Tasks`, escrituras atómicas). | [Detección de tareas](../03-modules/core-task-detection.md) |
| **Tick** | Una iteración del bucle del motor (cada `Trigger.PollSeconds`, 2 s; cada 1 s en modo continuo). | [Pipeline](../03-modules/core-pipeline.md) |
| **Track** / *pista* | Un archivo de audio de una sesión: `me.wav` (Me) u `others.wav` (Others) (`SessionTrack`, `TrackKind`). | [Audio](../03-modules/core-audio.md) |
| **Transcribing** | Estado de la sesión mientras se ejecuta su transcripción; la `TranscribingSession` del motor mientras tanto. | [Pipeline](../03-modules/core-pipeline.md) |
| **Transcript** / *transcripción* | El archivo `.md` (o `.txt`) con encabezado YAML y líneas con marca de tiempo, marcado con `generator: Earshot`. | [Salida](../03-modules/core-output.md) |
| **Transcript audio** / *audio de la transcripción* | El `.mp3` (o `.wav`) guardado junto a una transcripción (`Output.TranscriptAudio`: `Meeting`, `Me`, `Others`). | [Salida](../03-modules/core-output.md) |
| **Tray** / *icono junto al reloj* | El icono del área de notificación del grabador (`TrayIcon`): insignias, globos, menú. | [CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md) |
| **Vocabulary** / *vocabulario* | `Transcription.Vocabulary`: nombres y términos que Whisper debe escribir exactamente así, enviados en su prompt. | [Transcripción](../03-modules/core-transcription.md) |
| **Voice print** / *huella de voz* | Un embedding de hablante: un vector de números que describe una voz, guardado en `voices.json` o `*.voices.json`. | [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Window** (diarización) / *ventana* | Un tramo de `Transcription.DiarizationWindowMinutes` (10) minutos que se diariza por separado, se guarda en caché en `*.diarization.json` y luego se une a los demás mediante las huellas de voz. | [Diarización](../03-modules/core-diarization.md) |
| **Window** (VAD) / *ventana* | Los trozos de 5 minutos en los que se recorre una pista buscando habla (`WhisperTranscriber.VadWindow`). | [Transcripción](../03-modules/core-transcription.md) |
| **Worker** | La única tarea consumidora de la cola de transcripción (`WorkerLoopAsync`). | [Pipeline](../03-modules/core-pipeline.md) |

## Audio

| Término | Definición | Para saber más |
|---|---|---|
| **Audio endpoint** / *endpoint de audio* | Un dispositivo tal como lo ve Windows (un micrófono, unos altavoces), con un id (`MMDevice.ID`). | [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md) |
| **Audio session** / *sesión de audio* | El flujo de una app en un endpoint; una sesión de captura *activa* significa "este proceso graba de este micrófono ahora". | [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md) |
| **Bit depth** / *profundidad de bits* | Bits por muestra; Earshot escribe enteros de 16 bits. | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **Bitrate** / *tasa de bits* | Bits por segundo de audio comprimido; el MP3 de Earshot es de 48 kbps mono. | [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md) |
| **Channel** (audio) / *canal* | Una señal dentro de un flujo (izquierda, derecha...); Earshot mezcla a mono (1 canal). | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **Decibel (dB)** / *decibelio* | Una escala logarítmica para proporciones de volumen. | [RMS y decibelios](../08-concepts/rms-and-decibels.md) |
| **Default device roles** / *roles de dispositivo predeterminado* | Windows guarda un dispositivo predeterminado por rol: Earshot sigue la salida *Multimedia* (salvo que `Audio.FollowAppOutput` le dé la de la app de la reunión) y, mientras no se conoce el micrófono de la app de la reunión, el micrófono de *Comunicaciones*. | [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Level** (medidor) / *nivel* | Lo fuerte que suena una pista en este momento (`MicLevel`, `SystemLevel`), mostrado en los dos medidores. | [RMS y decibelios](../08-concepts/rms-and-decibels.md) |
| **Loopback capture** / *captura loopback* | Grabar lo que reproduce un dispositivo de salida (`WasapiLoopbackCapture`): así oye Earshot a los demás participantes. | [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Media Foundation** | El framework multimedia de Windows; Earshot usa su codificador MP3 (`MediaFoundationEncoder`). | [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md) |
| **Mono** | Un solo canal; las dos pistas son mono. | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **MP3** | Un formato de audio comprimido con pérdida; el audio de la reunión junto a su transcripción (unos 21 MB/hora). | [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md) |
| **NAudio** | La biblioteca de audio .NET que usa Earshot para la captura WASAPI, los archivos WAV, el remuestreo y el MP3. | [Audio](../03-modules/core-audio.md) |
| **Pad to clock** / *rellenar hasta el reloj* | Escribir silencio para que la duración de una pista coincida con el reloj compartido (el loopback está en silencio mientras no suena nada). | [Audio](../03-modules/core-audio.md) |
| **PCM** | Modulación por impulsos codificados (pulse-code modulation): el audio como una simple lista de números (muestras). | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **Resampling** / *remuestreo* | Convertir audio de una frecuencia de muestreo a otra (48 kHz → 16 kHz para Whisper; 16 → 32 kHz para el MP3). | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **RIFF header** / *encabezado RIFF* | El comienzo de un archivo WAV, que contiene su formato y sus tamaños; lo repara `WavFile.RepairHeader` tras un fallo. | [Formato de archivo WAV](../08-concepts/wav-file-format.md) |
| **RMS** | Media cuadrática (root mean square): una medida de la energía de una señal. | [RMS y decibelios](../08-concepts/rms-and-decibels.md) |
| **Sample rate** / *frecuencia de muestreo* | Muestras por segundo; las pistas de Earshot son de 16 000 Hz (16 kHz). | [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) |
| **WASAPI** | Windows Audio Session API, la interfaz de audio de bajo nivel con la que captura Earshot. | [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **WAV** | El formato de archivo de audio sin comprimir de `me.wav` y `others.wav`. | [Formato de archivo WAV](../08-concepts/wav-file-format.md) |

## Reconocimiento de voz e IA

| Término | Definición | Para saber más |
|---|---|---|
| **AI provider** / *proveedor de IA* | Anthropic, OpenAI o Google, cuya API puede escribir los detalles de la reunión (`Details.Provider`) y detectar tareas (`TaskDetection.Provider`) con tu propia clave. | [Modelos de lenguaje](../02-fundamentals/05-language-models-local-and-api.md) |
| **API key** / *clave de API* | El secreto que autoriza las solicitudes a un proveedor; se guarda en el Administrador de credenciales de Windows. | [Administrador de credenciales](../08-concepts/credential-manager.md) |
| **Beam search** / *búsqueda en haz* | Decodificación que mantiene varios textos candidatos; `Transcription.BeamSize` 1 = voraz (el valor por defecto, más rápido y no peor en las pruebas). | [Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Clustering** | Agrupar huellas de voz de modo que cada grupo sea un hablante. | [Clustering](../08-concepts/clustering.md) |
| **Context size** / *tamaño del contexto* | Cuántos tokens ve a la vez un modelo de lenguaje; 24 576 para los detalles de la reunión (`DetailsGenerator.ContextSize`). | [Modelos de lenguaje grandes](../08-concepts/large-language-models.md) |
| **Cosine similarity** / *similitud del coseno* | Cuánto se parecen las direcciones de dos vectores (1 = la misma dirección); compara huellas de voz. | [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **CUDA** | La plataforma de cómputo en GPU de NVIDIA; un runtime opcional de Whisper (`earshot gpu install`). | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Diarization** / *diarización* | Averiguar *quién habló cuándo* en una grabación, sin saber quiénes son. | [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md) |
| **Diarization threshold** / *umbral de diarización* | `Transcription.DiarizationThreshold` (0.5): más alto = menos hablantes. | [Diarización](../03-modules/core-diarization.md) |
| **Echo** / *eco* | Las voces de los demás, que salen de tus altavoces y vuelve a captar tu micrófono; las elimina `EchoFilter`. | [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md) |
| **Embedding** | Un vector de números que representa algo (aquí, una voz) de modo que las cosas parecidas queden cerca. | [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Energy detector** / *detector de energía* | `EnergySpeechDetector`, la VAD de respaldo basada en el volumen, que se usa cuando falta el modelo Silero. | [Detección de actividad de voz](../08-concepts/voice-activity-detection.md) |
| **Flash attention** | Una forma más rápida de calcular la atención en la GPU, con el mismo texto (`Model.FlashAttention`). | [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md) |
| **ggml** | La biblioteca de tensores que hay debajo de whisper.cpp y llama.cpp, y su formato de archivo de modelo (`ggml-*.bin`). | [Cuantización de modelos](../08-concepts/model-quantization.md) |
| **GGUF** | El formato de archivo de modelo de llama.cpp (`*.gguf`). | [Cuantización de modelos](../08-concepts/model-quantization.md) |
| **Greedy decoding** / *decodificación voraz* | Elegir cada vez el siguiente token más probable (tamaño de haz 1). | [Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Hallucination** / *alucinación* | Texto que Whisper "oye" en el silencio o el ruido (créditos de subtítulos, despedidas); lo descarta `HallucinationFilter`. | [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md) |
| **IChatClient** | La interfaz de Microsoft.Extensions.AI que usa Earshot para los SDK de los tres proveedores. | [Detalles de la reunión](../03-modules/core-details.md) |
| **Inference** / *inferencia* | Ejecutar un modelo entrenado sobre una entrada nueva. | [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md) |
| **Initial prompt** / *prompt inicial* | Texto que se da a Whisper antes del audio (`Transcription.InitialPrompt`, más el vocabulario) para orientar la ortografía y el estilo. | [Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Language model (LLM)** / *modelo de lenguaje* | Un modelo que continúa un texto; escribe los detalles de la reunión. | [Modelos de lenguaje grandes](../08-concepts/large-language-models.md) |
| **llama.cpp / llama-server** | El motor local de LLM y su servidor HTTP, ejecutado como proceso hijo para los detalles de la reunión. | [Detalles de la reunión](../03-modules/core-details.md) |
| **Log-mel spectrogram** / *espectrograma log-mel* | La imagen del sonido (frecuencia a lo largo del tiempo, en la escala mel) que Whisper lee en realidad. | [Espectrograma y mel](../08-concepts/spectrogram-and-mel.md) |
| **MCP** | Model Context Protocol: JSON-RPC sobre stdio que permite a los agentes de IA llamar a `search_meetings`, `list_meetings`, `read_meeting`, `recording_status` (`earshot mcp`), y con la detección de tareas activada `live_transcript`, `list_tasks`, `get_task`. | [JSON-RPC y MCP](../08-concepts/json-rpc-and-mcp.md) |
| **Model catalog** / *catálogo de modelos* | Los modelos de Whisper que conoce Earshot (`ModelCatalog`); por defecto, `large-v3-q5_0`. | [Transcripción](../03-modules/core-transcription.md) |
| **ONNX** | Un formato de archivo portátil para redes neuronales; los modelos de diarización son `.onnx` y los ejecuta sherpa-onnx. | [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md) |
| **pyannote segmentation** / *segmentación de pyannote* | El modelo neuronal que encuentra dónde cambia el hablante (`pyannote-segmentation-3-0.onnx`). | [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md) |
| **Quantization** / *cuantización* | Guardar los pesos del modelo con menos bits (`q5_0` = 5 bits) para que los modelos sean más pequeños y rápidos. | [Cuantización de modelos](../08-concepts/model-quantization.md) |
| **Runtime** (Whisper) | La biblioteca nativa sobre la que corre Whisper: `Cuda`, `Vulkan` o `Cpu`, probadas en el orden de `Model.Runtimes`. | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Segment** / *segmento* | Un trozo de transcripción con inicio, fin, hablante y texto (`TranscriptSegment`). | [Transcripción](../03-modules/core-transcription.md) |
| **sherpa-onnx** | La biblioteca que ejecuta en la CPU los modelos de diarización y de huellas de voz. | [Diarización](../03-modules/core-diarization.md) |
| **Silero VAD** | Un pequeño detector neuronal de actividad de voz (`ggml-silero-v6.2.0.bin`). | [Detección de actividad de voz](../08-concepts/voice-activity-detection.md) |
| **Speaker turn** / *turno de hablante* | Un tramo de audio atribuido a un hablante anónimo (`SpeakerTurn`). | [Diarización](../03-modules/core-diarization.md) |
| **Token** | La unidad que lee y escribe un modelo de lenguaje (un trozo de palabra). | [Modelos de lenguaje grandes](../08-concepts/large-language-models.md) |
| **VAD** | Detección de actividad de voz (voice activity detection): encontrar dónde hay habla, para no enviar silencio a Whisper. | [Detección de actividad de voz](../08-concepts/voice-activity-detection.md) |
| **Voice threshold** / *umbral de voz* | `Transcription.VoiceThreshold` (0.95): cuánto debe parecerse una voz a una conocida para recibir su nombre. | [Diarización](../03-modules/core-diarization.md) |
| **Vulkan** | Una API de GPU de varios fabricantes; el runtime de GPU por defecto de Whisper. | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **WeSpeaker** | El modelo de embeddings de hablante (`wespeaker_en_voxceleb_resnet34.onnx`) que genera las huellas de voz. | [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md) |
| **Whisper** | El modelo abierto de reconocimiento de voz de OpenAI, ejecutado a través de whisper.cpp. | [Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **whisper.cpp / Whisper.net** | La implementación de Whisper en C/C++, y el wrapper .NET al que llama Earshot. | [Transcripción](../03-modules/core-transcription.md) |

## Windows y .NET

| Término | Definición | Para saber más |
|---|---|---|
| **async / await** | Sintaxis de C# para escribir código que espera (E/S, un retardo) sin bloquear un thread. | [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) |
| **Atomic write** / *escritura atómica* | Escribir en un archivo temporal y luego moverlo sobre el real, para que los lectores nunca vean medio archivo (`SafeFile.WriteAllTextAtomic`). | [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md) |
| **Auto-reset event** / *evento de restablecimiento automático* | Un evento con nombre que libera a un solo esperador por cada `Set()` y se restablece solo; las señales Stop/Retry/Pause/Skip de Earshot. | [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md) |
| **CancellationToken** | Un objeto .NET que se pasa a un trabajo para poder pedirle que se detenga; `CancellationTokenSource` es el lado que lo pide. | [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) |
| **Channel** (`System.Threading.Channels`) | Una cola asíncrona segura entre threads; la cola de transcripción. | [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md) |
| **Child process** / *proceso hijo* | Un proceso iniciado por otro (`llama-server.exe`, `cmd.exe` para el hook, el grabador). | [Proceso y thread](../08-concepts/process-and-thread.md) |
| **COM** | El modelo de componentes de Windows; WASAPI y el enumerador de dispositivos son interfaces COM. | [COM interop](../08-concepts/com-interop.md) |
| **Console control handler** / *manejador de control de consola* | Un callback al que Windows llama ante Ctrl+C, el cierre de la ventana, el cierre de sesión y el apagado (`SetConsoleCtrlHandler`, `ConsoleWindow.OnClose`). | [Consola y terminal](../08-concepts/console-and-terminal.md) |
| **CREATE_NO_WINDOW** | Flag de creación de procesos (`ProcessStartInfo.CreateNoWindow`) que inicia un programa de consola sin ventana de consola. | [Proceso y thread](../08-concepts/process-and-thread.md) |
| **Credential Manager** / *Administrador de credenciales* | El almacén de secretos de Windows, cifrado con tu inicio de sesión (DPAPI); guarda las claves de API. | [Administrador de credenciales](../08-concepts/credential-manager.md) |
| **Environment variable** / *variable de entorno* | Un par nombre=valor que hereda un proceso; `EARSHOT_HOME`, `EARSHOT_CONFIG`, `EARSHOT_BACKGROUND`, `EARSHOT_LOG_LEVEL`, `EARSHOT_LANG`, `EARSHOT_CLI`, `EARSHOT_REPLAY` (solo una copia de prueba). | [Variables de entorno](../08-concepts/environment-variables.md) |
| **Handle** | La referencia de un proceso a un objeto del kernel; el objeto vive mientras haya algún handle abierto hacia él. | [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md) |
| **IPC** | Comunicación entre procesos (inter-process communication): cómo procesos separados intercambian señales y datos. | [Comunicación entre procesos](../08-concepts/inter-process-communication.md) |
| **Job object** | Un grupo de procesos de Windows con límites; "kill on job close" hace que los hijos mueran con Earshot (`ChildProcessJob`). | [Job objects](../08-concepts/job-objects.md) |
| **Kernel object namespace** / *espacio de nombres de objetos del kernel* | El prefijo de un objeto con nombre: `Local\` (esta sesión de inicio de sesión) o `Global\` (todas las sesiones). Earshot usa `Local\`. | [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md) |
| **Lock** (`lock`, `System.Threading.Lock`) | Exclusión mutua dentro de un proceso: un solo thread a la vez ejecuta el código protegido. | [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md) |
| **Mutex** (con nombre) | Un lock del kernel que otros procesos pueden encontrar por su nombre; `Local\Earshot.Run` identifica al grabador. | [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md) |
| **OperationCanceledException** | Lo que lanza el código .NET cancelable cuando se cancela su token. | [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) |
| **P/Invoke** | Llamar a una función nativa de Windows desde C# (`[DllImport]`). | [P/Invoke](../08-concepts/p-invoke.md) |
| **PeriodicTimer** | Un temporizador de .NET al que se le hace `await` (`WaitForNextTickAsync`); mueve el bucle del motor. | [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) |
| **Process** / *proceso* | Un programa en ejecución con su propia memoria; Earshot se ejecuta como varios. | [Proceso y thread](../08-concepts/process-and-thread.md) |
| **Registry Run key** / *clave Run del registro* | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`: los programas que Windows inicia al iniciar sesión. | [Registro de Windows](../08-concepts/windows-registry.md) |
| **SemaphoreSlim** | Un lock ligero con contador al que se le puede hacer `await`; uno por pista protege la diarización. | [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md) |
| **STA** | Single-threaded apartment (apartamento de un solo thread): el modelo de threads que exige el código de UI (WinForms, WPF, COM de UI). | [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md) |
| **Task** | El objeto de .NET para una operación que terminará más tarde. | [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) |
| **Thread** | Un camino de ejecución dentro de un proceso. | [Proceso y thread](../08-concepts/process-and-thread.md) |
| **Thread pool** | El conjunto compartido de threads de trabajo de .NET que ejecuta tareas y callbacks. | [Proceso y thread](../08-concepts/process-and-thread.md) |
| **TimeProvider** | La abstracción de .NET del "ahora" y de los temporizadores; las pruebas le pasan uno falso al motor. | [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md) |
| **%APPDATA% / %LOCALAPPDATA%** | Las carpetas de datos de aplicación del usuario, roaming y local (configuración frente a modelos, logs, grabaciones). | [Variables de entorno](../08-concepts/environment-variables.md) |

## Interfaz de usuario

| Término | Definición | Para saber más |
|---|---|---|
| **Accent color** / *color de énfasis* | El color de realce de la app; se ajusta para que el texto siga siendo legible (WCAG AA). | [Contraste de color (WCAG)](../08-concepts/color-contrast-wcag.md) |
| **Data binding** | Conectar un control WPF a una propiedad de un view-model para que cada uno actualice al otro. | [Data binding](../08-concepts/data-binding.md) |
| **Dispatcher** | El objeto de WPF que ejecuta código en el thread de UI (`DispatcherTimer`, `BeginInvoke`). | [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **Global hotkey** / *atajo de teclado global* | Un atajo que funciona en cualquier app (`RegisterHotKey`): `Shift+Win+X` para las capturas de pantalla, `Shift+Win+K` para marcar una tarea (solo mientras la detección de tareas está activada). | [Atajos de teclado globales](../08-concepts/global-hotkeys.md) |
| **Localization** / *localización* | Mostrar los textos en el idioma del usuario (inglés, portugués, español: `Loc`). | [Localización y culturas](../08-concepts/localization-and-cultures.md) |
| **MahApps.Metro** | La biblioteca WPF que da a la app su estilo de ventana y sus controles. | [App: shell y servicios](../03-modules/app-shell-and-services.md) |
| **Message loop** / *bucle de mensajes* | El bucle que recibe los mensajes de ventana de un thread de UI (`Application.Run`). | [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md) |
| **MVVM** | Model-View-ViewModel, el patrón de la app: vistas XAML enlazadas a view-models. | [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **NotifyIcon** | El componente de WinForms que hay detrás del icono junto al reloj. | [CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md) |
| **Spectre.Console** | La biblioteca .NET para los colores, tablas, barras de progreso, el dashboard en vivo y el análisis de comandos de la CLI. | [Apps de consola con Spectre](../02-fundamentals/09-console-apps-with-spectre.md) |
| **UI Automation** | La API de accesibilidad de Windows; a través de ella los lectores de pantalla oyen el nombre de cada ajuste. | [Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md) |
| **WPF** | Windows Presentation Foundation, el framework de UI de `earshot-app.exe`. | [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |

## Build, release y seguridad

| Término | Definición | Para saber más |
|---|---|---|
| **Central Package Management** | Todas las versiones de NuGet en `Directory.Packages.props`. | [Arquitectura](02-architecture.md#directorypackagesprops) |
| **Code signing** / *firma de código* | Una firma con certificado en un ejecutable que demuestra quién lo publicó (SignPath, aún no activa). | [Firma de código](../08-concepts/code-signing.md) |
| **GitHub Actions** | El servicio de CI de GitHub; ejecuta `ci.yml`, `auto-release.yml`, `release.yml`. | [GitHub Actions](../08-concepts/github-actions.md) |
| **NSIS** | El generador de instaladores que hay detrás de `earshot-setup.exe`. | [Instaladores por usuario](../08-concepts/per-user-installers.md) |
| **ReadyToRun** | Precompilar el código .NET a código nativo al publicar, para que los comandos arranquen más rápido. | [IL, JIT y compilación anticipada](../08-concepts/il-jit-and-ahead-of-time.md) |
| **Self-contained** / *autocontenido* | Una app publicada que lleva dentro el runtime de .NET, de modo que no hay que instalar nada más. | [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **Semantic versioning** / *versionado semántico* | Versiones `MAJOR.MINOR.PATCH`; las releases suben el patch automáticamente. | [Versionado semántico](../08-concepts/semantic-versioning.md) |
| **SHA-256** | Un hash criptográfico; Earshot comprueba las descargas contra valores SHA-256 publicados o fijados en el código. | [Hash criptográfico](../08-concepts/cryptographic-hash.md) |
| **Single-file publish** / *publicación single-file* | Un solo `.exe` con todos los ensamblados dentro (`PublishSingleFile`). | [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **Threat model** / *modelo de amenazas* | La lista de lo que podría salir mal en cuanto a seguridad, y de lo que protege contra ello. | [Modelo de amenazas](../06-security-and-privacy/01-threat-model.md) |
| **Trimming** | Quitar el código no usado de la app publicada (`PublishTrimmed`, `TrimMode=partial`). | [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **xUnit** | El framework de pruebas de los dos proyectos de pruebas (`[Fact]`, `[Theory]`). | [Pruebas automatizadas](../08-concepts/automated-tests.md) |
| **`.old` / `.new` swap** / *intercambio `.old` / `.new`* | Cómo una actualización sustituye al exe en ejecución: el archivo nuevo llega como `.new`, el que está en ejecución se renombra a `.old` y luego el nuevo toma su nombre. | [Actualizaciones](../03-modules/core-updates.md) |

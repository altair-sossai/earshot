# Puntos de atención

[← Modelo de amenazas](01-threat-model.md) · [Inicio](../README.md) · Siguiente: [Plan de estudio →](../07-study-plan.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Mientras se escribía esta wiki, se leyó cada clase línea a línea. Esta página reúne lo que esa lectura sacó a la
luz: riesgos, posibles bugs, comentarios y documentación que no coinciden con el código, y cosas que confunden a
quien llega nuevo. **Aquí no se cambió nada del código.** Cada punto es un punto de partida para un issue, no un
veredicto.

Cómo leer cada punto:

- **Gravedad**: *media* = puede perder datos, debilitar una promesa de seguridad o romper una función en un caso
  realista; *baja* = un caso límite, un problema estético o una trampa de mantenimiento.
- **Confianza**: *segura* = el camino del código se leyó y no es ambiguo; *probable* = razonado a partir del código
  y de la documentación de una biblioteca o de Windows, no reproducido; *incierta* = plausible, necesita una
  prueba.
- Los números de línea se refieren al commit `f83b4a4`, salvo en los puntos sobre la detección de tareas (1.12 a
  1.17), que se refieren al commit `94c0968`.

Los puntos marcados con ✅ se comprobaron por segunda vez contra el código mientras se compilaba esta página.

---

## 1. Seguridad e integridad

### 1.1 Los modelos de Whisper, diarización y VAD no se comprueban contra un hash conocido ✅
- **Dónde:** [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs) líneas 20–26
  y 33–58.
- **Qué:** la descarga de Whisper calcula un SHA-256 y lo descarta (`var (received, _) = ...`); solo se compara el
  tamaño con `Content-Length`. Los dos modelos ONNX de diarización y el modelo Silero VAD se copian sin hash y sin
  comprobación de tamaño. En cambio, el runtime de CUDA, llama.cpp y los modelos de lenguaje están fijados a
  valores SHA-256 en el código fuente ([Actualizaciones](../03-modules/core-updates.md),
  [Detalles de la reunión](../03-modules/core-details.md)).
- **Por qué importa:** estos archivos los interpreta código nativo (ggml, ONNX Runtime). HTTPS protege la
  transferencia, no el contenido en el origen (un archivo sustituido en el lado del alojamiento, o una URL
  `resolve/main` cuyo destino cambia con el tiempo).
- **Gravedad:** media. **Confianza:** segura.

### 1.2 Una actualización sin `.sha256` publicado se instala sin verificación ✅
- **Dónde:** [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs) líneas 99, 122,
  148–190.
- **Qué:** el archivo de checksum es opcional. Cuando la release no lo tiene, el nuevo ejecutable se instala y la
  única huella es la línea de log `no checksum published`. (Desde el commit `babb5a0`, un checksum que *existe*
  pero no se puede leer sí detiene la actualización). Incluso cuando está presente, un checksum guardado en la
  misma release da integridad, no autenticidad; la firma de código sigue pendiente (README, *Code signing
  policy*).
- **Gravedad:** media. **Confianza:** segura.

### 1.3 El texto de privacidad de los resúmenes con IA dice que se envía menos de lo que realmente se envía ✅
- **Dónde:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) línea 295
  (`details.api.privacy`), README *Meeting details*;
  [`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) líneas 85–95 y 136–138.
- **Qué:** el texto dice "Solo se envía ... el texto de cada transcripción ... Nunca audio, capturas de pantalla ni
  ajustes". Con un proveedor, la petición lleva además el nombre de la aplicación, la fecha y la hora, el título de
  la ventana de la reunión y el **título de la ventana** de cada captura de pantalla (`(screenshot: <title>)`),
  además de las etiquetas *Me*/*Others*.
- **Por qué importa:** los títulos de ventana pueden nombrar clientes, documentos o proyectos. La promesa es una
  declaración de privacidad que se muestra al usuario.
- **Gravedad:** media (comunicación). **Confianza:** segura.

### 1.4 Un mensaje MCP mal formado, o un `config.json` roto, termina `earshot mcp` ✅
- **Dónde:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) líneas 82, 90, 184.
- **Qué:** `GetValue<string>()` sobre un `protocolVersion` o un `name` de herramienta que no es un string lanza
  `InvalidOperationException`, pero `Handle` solo captura `ArgumentException`, así que el proceso del servidor
  termina. Lo mismo ocurre cuando `config.json` no se puede cargar mientras se resuelve la carpeta de
  transcripciones, y con la `FormatException` del punto 2.6.
- **Por qué importa:** el agente pierde en silencio su conexión con las reuniones.
- **Gravedad:** media. **Confianza:** probable.

### 1.5 `OnSessionComplete` ejecuta cualquier comando escrito en `config.json`
- **Dónde:** [`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs).
- **Qué:** es así por diseño, pero significa que un programa capaz de escribir el `config.json` del usuario
  consigue que se ejecute un comando después de cada reunión, con la ruta de la transcripción. Ver el
  [Modelo de amenazas](01-threat-model.md).
- **Gravedad:** baja (atacante del mismo usuario, función documentada). **Confianza:** segura.

### 1.6 Las claves de API se descifran más a menudo de lo que dicen los comentarios
- **Dónde:** [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) líneas 16 y 111;
  llamadores en `DetailsService`, `MeetingsViewModel`, `AiViewModel`.
- **Qué:** el comentario dice que una clave solo se lee cuando está a punto de enviarse una petición, pero `Has` es
  `Read(...) is not null`, y las comprobaciones de disponibilidad lo llaman en cada cambio de propiedad. Cada
  llamada descifra la clave entera en un string inmutable (los buffers de bytes se ponen a cero, el string no se
  puede).
- **Gravedad:** baja. **Confianza:** segura.

### 1.7 El archivo de estado y los logs llevan títulos de reuniones y rutas
- **Dónde:** [`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) líneas 11–12.
- **Qué:** los eventos de `status.json` incluyen líneas de log con títulos de reuniones y rutas de archivos. Los
  logs nunca contienen lo que se dijo, pero los títulos también son datos personales. Conviene tenerlo en cuenta
  al pedir logs a los usuarios.
- **Gravedad:** baja. **Confianza:** segura.

### 1.8 El log sí contiene parte de aquello de lo que trató la reunión ✅
- **Dónde:** [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) línea 130,
  `MeetingDetailsFile.Describe` en [`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs)
  línea 331.
- **Qué:** después de escribir los detalles de una reunión, la línea de log Info incluye el **asunto y las
  etiquetas** generados. A través de `Log.Written` la misma línea llega también a los eventos de `status.json`.
  Los títulos de las reuniones también llegan al log a través de los nombres de archivo (la plantilla
  predeterminada tiene `{title}`).
- **Por qué importa:** el README, CONTRIBUTING y SECURITY prometen que los logs contienen "solo metadatos
  operativos, nunca lo que se dijo". Un asunto es un resumen de lo que se dijo, y a los usuarios se les pide que
  peguen líneas de log en los issues.
- **Gravedad:** media. **Confianza:** segura.

### 1.9 Las transcripciones pueden salir del equipo a través de OneDrive
- **Qué:** la carpeta de transcripciones predeterminada es `Documents\Earshot\Transcripts`, y Windows a menudo
  hace copia de seguridad de *Documentos* en OneDrive. Nada en el código ni en la documentación lo menciona,
  mientras que el README dice que las transcripciones se quedan en el equipo.
- **Gravedad:** media (comunicación). **Confianza:** probable.

### 1.10 Las redirecciones se siguen por debajo del guardián de hosts de los proveedores
- **Dónde:** [`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) línea 280.
- **Qué:** el handler `Guard` comprueba el host de cada petición, pero el `SocketsHttpHandler` interno sigue las
  redirecciones por su cuenta, así que el guardián no vuelve a comprobar el destino de una redirección.
- **Gravedad:** baja. **Confianza:** incierta (depende de lo que los SDKs de los proveedores y .NET hagan con las
  cabeceras de autorización en las redirecciones).

### 1.11 Las actualizaciones se instalan automáticamente, y la barrera de la release es la batería de pruebas
- **Dónde:** `Updates.AutoInstall` es `true` por defecto; cada push en verde a `main` se publica
  ([CI y release](../05-operations/02-ci-and-release.md)).
- **Qué:** junto con 1.2 (checksum de la misma release, aún sin firma), una release mala o comprometida llega a
  todos los usuarios sin ningún paso humano.
- **Gravedad:** media (diseño). **Confianza:** segura.

### 1.12 Elegir un proveedor para los resúmenes con IA también hace que la detección de tareas envíe texto de la reunión en vivo
- **Dónde:** [`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs)
  línea 45 (`Provider = SummariesProvider`), `ResolveProvider`.
- **Qué:** por defecto, la detección de tareas usa "el mismo proveedor que los resúmenes con IA". Con la detección
  activada, elegir un proveedor de IA en la página *Resúmenes con IA* (para los detalles escritos después de cada
  reunión) también envía las líneas recién dichas, cada 15 s, mientras se graba cada reunión. La página *Tareas con
  IA* lo muestra en su nota de privacidad; la página *Resúmenes con IA*, no.
- **Gravedad:** baja–media (comunicación). **Confianza:** segura.

### 1.13 La nota de privacidad de las tareas dice que se envía menos de lo que realmente se envía
- **Dónde:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) línea 496 (`tasks.privacy.api`);
  [`TaskPrompt.cs`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs) (`System`, `User`).
- **Qué:** la nota dice "las líneas recién transcritas (y los 2 minutos anteriores)". La solicitud también lleva el
  título de la reunión, los títulos de las tareas ya encontradas y los nombres y palabras clave de los proyectos del
  usuario; y "2 minutos" es un texto fijo, mientras que `TaskDetection.ContextMinutes` se puede poner de 0 a 10 en
  la misma página.
- **Gravedad:** baja–media (comunicación, como 1.3). **Confianza:** segura.

### 1.14 El globo *Task detected* muestra palabras de la reunión
- **Dónde:** [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) línea 338.
- **Qué:** el texto del globo es el título de la tarea, que el modelo de lenguaje escribió a partir de lo que se
  dijo. Por lo demás, los globos son solo metadatos, y Windows puede conservarlos en el centro de notificaciones.
  `TaskDetection.Notify` (`quiet`, `off`) es la salida que tiene el usuario.
- **Gravedad:** baja. **Confianza:** segura.

### 1.15 La herramienta MCP `live_transcript` lee cualquier archivo que indique `status.json`
- **Dónde:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) líneas 314–335.
- **Qué:** la ruta viene de `Tasks.LiveTranscript` en `status.json`, sin comprobar que esté en una carpeta de
  grabación (a diferencia de `read_meeting`, que debe quedarse dentro de la carpeta de transcripciones). Un programa
  que pueda escribir `status.json` puede hacer que un agente lea otro archivo de texto. Alcance del mismo usuario:
  ese programa podría leer el archivo por sí mismo.
- **Gravedad:** baja. **Confianza:** segura.

### 1.16 El enlace de una herramienta puede usar cualquier esquema registrado
- **Dónde:** [`AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs) líneas 147–170 y 224.
- **Qué:** `LinkProblem` rechaza rutas, programas y `file:`, pero acepta cualquier otro esquema, y el enlace se abre
  con el shell. Quien pueda escribir `config.json` elige qué programa registrado inicia un clic en *Enviar*, con el
  prompt en sus argumentos. Hace falta un clic, a diferencia de `OnSessionComplete` (1.5).
- **Gravedad:** baja (atacante del mismo usuario). **Confianza:** segura.

### 1.17 Cada tarea enviada o copiada pasa por el portapapeles
- **Dónde:** [`TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs) línea 337
  (`TryCopy(prompt)` antes de abrir el enlace).
- **Qué:** el prompt, con la cita de lo que se dijo, se copia en cada *Enviar*, incluso cuando la app se abre. Con
  el historial del portapapeles de Windows (o su sincronización entre dispositivos) activado, se queda ahí.
- **Gravedad:** baja. **Confianza:** segura en cuanto a la copia; probable en cuanto al historial.

## 2. Posibles bugs

### 2.0 CI y release

| Dónde | Qué | Gravedad | Confianza |
|---|---|---|---|
| `ci.yml` 6 + `auto-release.yml` 34–35 ✅ | Un commit solo de documentación enviado mientras corre el CI de un commit de código no ejecuta CI propio; cuando termina el CI del commit de código, `main` apunta al commit de documentación, así que el job de tag sale ("A newer commit is on main") y **el commit de código no se publica** hasta el siguiente push de código | baja–media | segura sobre la lógica |
| `release.yml` 98, 154 ✅ | Los pasos de firma esperan hasta 24 h (`86400` s) la aprobación, pero un job alojado en GitHub se detiene a las 6 h: una aprobación lenta hace fallar la release después de haber enviado el tag | media cuando la firma esté activa | probable |
| `release.yml` 22 | El comentario dice una aprobación por release; hay dos solicitudes de firma (ejecutables, luego el instalador) | baja | segura |
| `release.yml` 30–32 | El checkout no tiene `ref:`; en el camino de `workflow_call` usa el commit del evento, que en la práctica coincide con el tag | baja | incierta |
| `ci.yml` 46–48 | `$LASTEXITCODE` solo se comprueba después de `models list`, no después de `--version` | baja | segura |
| `ci.yml` | Los resultados de pruebas `.trx` se escriben pero nunca se suben | info | segura |
| `release.yml` | Una ejecución manual desde otra rama crea y publica un tag en esa rama | info | segura |

### 2.0b Instalador

| Dónde | Qué | Gravedad | Confianza |
|---|---|---|---|
| `earshot.nsi` 39–45 | `RUN_KEY`/`ENV_KEY` son "overridable so a test build never touches" las entradas reales, pero `build.ps1` nunca los sobrescribe: el modo `-Test` toca el PATH y el menú Inicio reales (y los restaura) | baja | segura |
| `earshot.nsi` 121–132 | Busca la palabra inglesa "stopped" en la salida de `earshot stop`; si detenerse tarda más de 15 s, una actualización silenciosa no reinicia Earshot | baja | segura |
| `earshot.nsi` 228 | `-like '$INSTDIR\...'`: una ruta de instalación con `'` rompe el comando, y `[`/`]` actúan como comodines | baja | segura |
| `earshot.nsi` 221–225 | Solo se elimina el valor Run llamado `Earshot`; un `EARSHOT_HOME` para todo el usuario deja atrás `Earshot.<hash>` | baja | segura |
| `earshot.nsi` 262 | `RMDir` no recursivo: los archivos sobrantes mantienen `%LOCALAPPDATA%\Earshot` | baja | probable |
| `earshot.nsi` 96–116 | El instalador habla solo inglés y portugués; la aplicación también habla español | baja | segura |
| `HashedDownload.cs` 56 | Las descargas tienen un timeout infinito: una descarga atascada se queda colgada hasta que se cancela | baja | segura |

### 2.1 La entrada de iniciar con Windows de una copia no lleva su `EARSHOT_HOME` ✅
- **Dónde:** [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs).
- **Qué:** una copia con su propio `EARSHOT_HOME` recibe una entrada Run con un nombre propio (commit `ffd3ac5`),
  pero el comando es solo `"<exe>" run --background`: al iniciar sesión el proceso arranca sin `EARSHOT_HOME`, así
  que funciona contra la carpeta de datos predeterminada (y se encuentra el lock del Earshot instalado).
- **Gravedad:** media (para copias portátiles). **Confianza:** segura.

### 2.2 `PollSeconds = 60` hace que cada tick parezca una suspensión ✅
- **Dónde:** [`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) líneas 52, 506;
  [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) línea 109.
- **Qué:** un intervalo de 60 s o más entre ticks se toma como suspensión/hibernación y termina la reunión. El
  validador permite `Trigger.PollSeconds` hasta 60, cuando el intervalo normal ya es de 60 s.
- **Gravedad:** media (solo con ese ajuste). **Confianza:** segura sobre la aritmética, no ejecutado.

### 2.3 Un reinicio de captura fallido silencia una pista durante el resto de la reunión
- **Dónde:** [`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) líneas 397–417
  (`ScheduleRestart`).
- **Qué:** si el reinicio diferido lanza una excepción (todavía no hay dispositivo un segundo después de
  desconectarlo), se registra en el log y no se programa ningún otro reinicio; el presupuesto de 20 reinicios
  nunca se usa. Un micrófono fijado o el micrófono de la aplicación de reuniones no vuelve. La prueba
  `A_restart_that_fails_counts_as_one_in_a_row` describe un reintento que este camino nunca produce. El `catch`
  además llama a `DisposeCapture()` fuera del lock `_sync`.
- **Gravedad:** media. **Confianza:** segura sobre el camino del código, no probado en hardware.

### 2.4 El timeout de 20 minutos del modelo local termina el lote entero, en silencio en el grabador
- **Dónde:** [`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) línea 30,
  [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) línea 132,
  `RecordingEngine.Queue.cs` líneas 201–203, `DetailsService.cs` línea 61, `DetailsCommands.cs` línea 232.
- **Qué:** el timeout de `HttpClient` lanza `TaskCanceledException` (una `OperationCanceledException`) aunque
  nadie haya cancelado. No se captura por reunión, así que el lote termina; la CLI imprime "Stopped.", el grabador
  se la traga sin ninguna línea de log y la aplicación se comporta como si el usuario hubiera cancelado.
- **Gravedad:** media. **Confianza:** segura sobre los caminos; no se midió que se llegue a los 20 minutos.

### 2.5 Un `llama-server` que no puede arrancar se escapa de la CLI y de la aplicación como error no controlado
- **Dónde:** `DetailsCommands.cs` línea 237, `DetailsService.cs` línea 65.
- **Qué:** `LlamaServer.StartAsync` lanza `Win32Exception` (una prueba lo comprueba); el grabador la captura, la
  CLI y la aplicación no la incluyen en su lista.
- **Gravedad:** baja–media. **Confianza:** segura sobre las listas de `catch`.

### 2.6 Un solo archivo `.txt` raro puede romper la lista de reuniones y la búsqueda
- **Dónde:** [`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs) líneas
  313–319, 233.
- **Qué:** `ParseExact` en `TryParseTextHeader` lanza `FormatException` ante una cabecera de texto parecida con
  valores imposibles, y `Entry` no la captura: List y Search fallan para todos los llamadores (aplicación, CLI,
  MCP).
- **Gravedad:** baja. **Confianza:** segura.

### 2.7 `earshot search` puede fallar con un emoji
- **Dónde:** [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) líneas 245–249.
- **Qué:** `Highlight` normaliza un `char` UTF-16 cada vez; ante la mitad de un par sustituto, `Normalize` lanza
  `ArgumentException`.
- **Gravedad:** media (cualquier emoji en el resumen de un agente). **Confianza:** probable.

### 2.8 Un sondeo puede hacer creer a un grabador nuevo que ya hay uno en marcha
- **Dónde:** [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) líneas 20–47.
- **Qué:** "¿está en marcha?" abre brevemente un handle a `Local\Earshot.Run` (la aplicación cada 600 ms, `stop`
  cada 250 ms). Un grabador que arranca en ese instante ve `createdNew = false` y sale: nadie graba. Es más
  probable justo después de un reinicio por actualización o de `EngineClient.Restart()`.
- **Gravedad:** baja. **Confianza:** probable (no reproducido).

### 2.9 Cerrar sesión o apagar durante una reunión probablemente se salta el cierre limpio
- **Dónde:** [`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs) líneas 36–50,
  [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) líneas 259–264.
- **Qué:** Microsoft documenta que un proceso que carga `user32` no recibe `CTRL_LOGOFF_EVENT` /
  `CTRL_SHUTDOWN_EVENT` a través de `SetConsoleCtrlHandler`; el grabador carga Windows Forms. Tampoco hay
  tratamiento de `WM_ENDSESSION`. La grabación se rescata entonces con la recuperación tras fallos y la reparación
  de la cabecera WAV, no con el cierre de 4 segundos que promete el comentario.
- **Gravedad:** baja–media. **Confianza:** probable (solo documentación).

### 2.10 Esperas síncronas en el thread de sondeo
- **Dónde:** `RecordingEngine.cs` líneas 475–484, 555–560, 569–580.
- **Qué:** `EndSessionAt` espera hasta 3 min y `EndSession` hasta 30 s a la pasada en vivo, en el thread del
  bucle de sondeo. Mientras tanto no se sondea nada: una llamada que sigue en curso después de despertar empieza a
  grabarse tarde, y el siguiente tick puede incluso ver un "intervalo de suspensión".
- **Gravedad:** baja–media. **Confianza:** segura sobre las esperas.

### 2.11 Casos límite de configuración que lanzan `NullReferenceException`
- **Dónde:** [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs),
  `ConfigValidator.cs`, `ConfigReloader` (en `LiveConfig.cs`).
- **Qué:** `config set` con un valor vacío guarda `null` incluso para strings no anulables
  (`SpeakerLabelTemplate`, `Repository`), y después el validador lanza una excepción. Una sección entera puesta a
  `null` en el JSON hace lo mismo, y como `ConfigReloader.CheckNow` valida fuera de su `try`, la recarga en vivo
  se detiene en silencio.
- **Gravedad:** baja–media. **Confianza:** segura / probable.

### 2.12 La aplicación puede seguir viva, invisible, si los ajustes no se pueden leer al arrancar
- **Dónde:** [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) líneas 84, 198–202.
- **Qué:** `TryLoadSettings` solo captura `InvalidOperationException`. Una `IOException` va al handler global,
  que la marca como tratada; con `OnExplicitShutdown` y todavía sin ventana, el proceso puede seguir en marcha y
  quedarse con el papel de ventana única.
- **Gravedad:** media si ocurre. **Confianza:** incierta.

### 2.13 Otros más pequeños

| Dónde | Qué | Confianza |
|---|---|---|
| `RecordingEngine.Queue.cs` 113–116 frente a 81–83 | El hook `OnSessionComplete` empieza antes de que se escriban los detalles de la reunión, así que puede que `.details.json` aún no exista | segura |
| `RecordingEngine.cs` 128–136 | `IsBusy` ignora la espera de 30 s antes de reintentar y el paso de detalles: un reinicio por actualización puede interrumpir los detalles, y nada los recupera después | segura |
| `RecordingEngine.cs` 597 | Un corte por suspensión siempre descarta una sesión corta, también en modo continuo (a diferencia del final normal de un fragmento) | segura (puede ser intencionado) |
| `RecordCommand.cs`, `RetryCommand.cs` 83–113 | `record` y el `retry` en el sitio nunca ejecutan el hook ni escriben los detalles | segura |
| `TrackWriter.cs` 99–106 | Solo se corrige una pista que se queda *por detrás* del reloj; el reloj de un dispositivo más rápido se adelanta sin límite | segura |
| `MeetingAudioExporter.cs` 172–211 | Las dos pistas se suman sin margen: la mezcla MP3 puede saturar | segura |
| `CompositeMicUsageSource` | La misma aplicación de la Store es `MSTeams` en el registro y `ms-teams` en las sesiones de audio: ambas sobreviven a la unión; una entrada que solo está en el registro no recibe título | probable |
| `MeetingTitle.cs` 240–242 | En un navegador, cualquier pestaña cuyo título contenga "Zoom" o "Microsoft Teams" cuenta como pestaña de reunión | segura |
| `WavFile.cs` 22–40 | `RepairHeader` asume que `data` es el último chunk | segura |
| `RetentionService.cs` 170–184 | Borra cualquier carpeta vacía bajo la carpeta de transcripciones (también las que creó el usuario); una subcarpeta ilegible aborta toda la ejecución horaria | segura |
| `RetentionService.cs` 138 frente a 93 | La edad de una transcripción es su última fecha de escritura, la de una grabación es su final: editar una transcripción puede hacer que su audio caduque antes | segura |
| `TranscriptWriter.cs` 67, 252, 294 | La transcripción se escribe, y más tarde se vuelve a enlazar, con `File.WriteAllText`, no de forma atómica | segura |
| `McpServer.cs` 272–276 | El filtro de MCP ignora `Details.FromSummary`, que la CLI sí respeta | segura |
| `TranscriptFormat.cs` 88–89 | Valores YAML como `no`, `yes`, `on`, `null` no van entre comillas (el "problema de Noruega" para `language: no`) | segura |
| `TranscriptLibrary.cs` 131–155 | `ParseWhen` usa el desfase UTC de hoy para fechas pasadas: una hora de diferencia a través de un cambio de horario de verano | segura |
| `WhisperTranscriber.cs` 119, 301–306 | La clave de la caché de fragmentos dice "silero" incluso cuando Silero falló y se usó el detector de energía | segura |
| `VoicesCommands.cs` 77–81 | `voices add --transcript` exige los modelos de personas que hablan incluso cuando la reunión guardó la huella | segura |
| `VoiceTeacher.cs` 265 | En las transcripciones de **texto**, una línea de captura de pantalla se lee como una persona que habla llamada "Screenshot" | probable |
| `VoiceTeacher.cs` 109–132 | Aprender de un clip de audio mantiene sus silencios en la huella de voz | segura |
| `EchoFilter.cs` 29–32 | Una respuesta corta real idéntica a lo que dice el otro lado al mismo tiempo ("Sim.") se descarta como eco | segura |
| `DetailsGenerator.cs` 200–215 | Una carpeta de datos en la que no se puede escribir se trata como "modelo en uso" y se reintenta cada 2 s para siempre, sin log | segura |
| `DetailsGenerator.cs` 101–106 | El camino de la API no toma ningún lock: el grabador y la aplicación pueden describir la misma reunión dos veces (doble coste) | probable |
| `DetailsPrompt.cs` 258–261 | Los nombres de menos de 3 letras ("Bo", "Li") nunca se conservan en `people` | segura |
| `LlamaServer.cs` 257–262 | `FreePort` cierra el puerto antes de que llama-server lo enlace, sin reintento | segura |
| `FrontWindow.cs` 66–84 | Si el thread que lo mantiene no consigue crear su mutex o su evento, `TryClaim` espera para siempre | segura (no se sabe si es alcanzable) |
| `ScreenshotHotkey.cs` 126 | `BeginInvoke` sobre un invoker ya liberado durante el cierre se convierte en una excepción de tarea no observada | probable |
| `RecordingsCommands.cs` 79 | Ctrl+C durante `recordings export` mata el proceso; un archivo parcial puede hacer que exportaciones posteriores se salten esa reunión | incierta |
| `ControlCommands.cs` 79–107 | `skip` lee el estado y después envía la señal: si la reunión cambió entretanto, se descarta la nueva | incierta |
| `UpdateCommand.cs` 45, 62 | La página de la release y el tag entran en el markup de Spectre sin escapar | segura |
| `StatusCommand.cs` 19 y otros | `store.Load()` llamado directamente: un `config.json` roto se registra como "Unhandled error" en lugar de "✗" | segura |
| `VoicesCommands.cs` 121–125 | `voices remove <unknown>` imprime una línea informativa pero sale con 1 | segura |
| `ConfigCommands.cs` 29–36 | El asistente sale con 0 incluso cuando no se guardó nada | segura |
| `ConsoleWindow.cs` 21–30 | QuickEdit se desactiva en todos los comandos y nunca se restaura en el shell del usuario | probable |
| `TrayIcon.cs` 398–412 | Los iconos creados con `GetHicon` nunca se destruyen (fuga acotada, ~11 iconos) | segura |
| `SpeakerDiarizer.cs` 43 | El diccionario estático de `SemaphoreSlim` por pista nunca se reduce en un proceso que corre durante semanas | segura |
| `Log.cs` 60–74 | Dos procesos que añaden al mismo log diario pueden perder una línea (el lock es por proceso) | probable |
| `Program.cs` 15 ✅ | `Log.Prune()` conserva 14 días de logs diga lo que diga `Retention.Days` | segura |
| `UpdateService` | Al comparar versiones se ignora el sufijo de prerelease (a `0.2.0-beta.1` nunca se le ofrece `0.2.0`) | segura |
| `InstallResult.HashMismatch` | Nunca se produce (valor muerto) | segura |
| `ModelMover.cs` 38–41 | El modelo de origen se borra cuando existe en el destino un archivo del mismo tamaño, sin comparar el contenido (documentado) | segura |
| `HomeViewModel.cs` 162, `MainViewModel.cs` 216 | Recorridos del disco en el thread de la UI en cada sondeo de 600 ms; puede dar tirones con carpetas de red | probable |
| `ModelsViewModel.cs` 116 | `DownloadSpeakerModels` no captura `InvalidDataException` como las demás descargas | segura |
| `AiSections.cs` 150–177 | `CheckKey` no tiene `catch`: un error inesperado deja el estado en "Checking" | probable |
| `Themes/Light.xaml` 11 | El texto de cabecera `#6B7280` sobre `#F4F5F7` da unos 4.43:1, por debajo del 4.5:1 de WCAG AA | segura (calculado) |
| `Common.cs` 148 | Los errores de validación (en inglés) aparecen después de un prefijo traducido en la aplicación en pt/es | segura |

## 3. Comentarios y documentación que no coinciden con el código

| Dónde | Dice | El código hace |
|---|---|---|
| `EarshotOptions.cs` 241, 244 | `IgnoredApps`/`OnlyApps`: "coincidencia de subcadena" | Coincidencia al inicio de palabra desde el commit `e4925b2` |
| `EarshotOptions.cs` 20–36 | Los detalles vienen de "un modelo de lenguaje que se ejecuta en este equipo"; "Nada sale del equipo" | Es anterior a `Details.Provider`: puede usarse la API de un proveedor |
| `EarshotOptions.cs` 109 | `DeleteAudio` borra el audio de las sesiones "transcritas o fallidas" | Las sesiones fallidas se conservan (commit `1faac82`); el README coincide con el código |
| `EarshotOptions.cs` 314 | El MP3 ocupa "unos 20 MB por hora" | Unos 21 MB (README); 21.6 MB medidos |
| README, *The app and the command line* | `app.json` está "junto a `config.json`" | `%LOCALAPPDATA%\Earshot` (`EarshotPaths.LocalDir`); `config.json` está en `%APPDATA%\Earshot` |
| README, tabla de configuración | — | `Audio.SystemDevice` existe pero no aparece |
| README, `Trigger.GraceSeconds` | "Silencio del micrófono antes de que termine una sesión" | El tiempo que el micrófono permanece **liberado** por todas las aplicaciones relevantes, no silencio de audio |
| README, *What it does for you* | "Las reuniones seguidas se convierten en transcripciones separadas" | Cierto para aplicaciones distintas; con la misma aplicación y el micrófono nunca libre durante 20 s, es una sola sesión |
| README, transcripción de ejemplo | — | Le faltan las líneas `generator:` y `runtime:` que el código siempre escribe |
| README, *Handing a meeting to another tool* | "las rutas nunca necesitan comillas" | Cierto cuando el script lee las variables; `%EARSHOT_TRANSCRIPT%` en la línea de cmd sigue necesitando comillas |
| `CudaRuntime.cs` 9–10, `Program.cs` 144, README | ~690 MB / ~600 MB / ~550 MB; "varias veces" / "el doble" de rápido | 549,132,792 bytes; el README tiene razón |
| `RecordingEngine.cs` 209–211 | El worker "recibe su propio token" | Recibe el mismo token (desde `3bd2d91`) |
| `EarshotPaths.cs` 18, 32 | `UpdatesDir`; `LocalDir` menciona "updates" | Sin uso: las actualizaciones se descargan junto al exe como `.new` |
| `LiveConfig.cs` 18–26 | `Model.Runtimes` no está en la lista de los que requieren reinicio | El runtime se elige una vez por proceso: un cambio solo se aplica después de reiniciar |
| `ApiKeyVault.cs` 16 | Las claves solo se leen cuando se envía una petición | Ver el punto 1.6 |
| `LlamaServer.cs` 92 | El entorno oculta la clave a los demás programas | Los procesos del mismo usuario pueden leer el entorno de otro proceso |
| `TranscriptSegment.cs` 32 frente a 40 | "menos que joinGap" | `<=` |
| `TaskDetector.cs` 200 (commit `94c0968`) | `MarkHere`: "se vuelve a leer el minuto anterior" | `MarkedWindow` es de 90 s |
| `DetailsPrompt.cs` 28 frente a `MeetingDetails.cs` 59 | Hasta 6 etiquetas | `MaxTags` es 8 |
| `ApiCatalog.cs` 25 frente al README | `gemini-3.5-flash-lite` US$ 0.01/hora | Formateado como `US$ 0.010` |
| `Common.cs` 28 | El estado se consulta "dos veces por segundo" | Cada 600 ms |
| `ThemeService.cs` 145–150 | Reacciona a General/Color | También a `VisualStyle` |
| `Themes/Dark.xaml`, `Light.xaml` | Valores de `E.Accent`, `E.AccentFill`, `E.OnAccent` | Siempre los sobrescribe `ThemeService.Apply`: editarlos no tiene efecto |
| `LogMessageTests` | Etiqueta de nivel `[INF]` | La etiqueta real es `[INFO]` |
| Commit `6bd4874` | La bandeja y las capturas de pantalla "comparten un thread de bucle de mensajes" | Comparten la clase `StaMessageLoop` pero corren en dos threads |

## 4. Huecos de validación

- `Transcription.VoiceThreshold` no tiene comprobación de rango: por encima de 1 nunca se nombra ninguna voz, en 0
  o por debajo se nombra a casi todo el mundo.
- `Output.MeLabel` y `OthersLabel` pueden estar vacíos.
- Las claves desconocidas en `config.json` (un ajuste mal escrito) se ignoran sin ningún aviso.
- `ConfigExampleTests` comprueba que cada ajuste esté en `config.example.json`, pero no su tipo ni su valor
  predeterminado.
- La plantilla de nombre de archivo no se protege de los nombres reservados de Windows (`CON`, `NUL`...) cuando
  `{title}` va solo, y `{title:x}` con un título vacío puede dejar un separador colgando.
- `LocalizationTests` solo encuentra claves literales; las claves construidas en tiempo de ejecución
  (`prefs.accent.*`, `details.tier.*`, `model.*`) no se comprueban (hoy existen todas).

## 5. Notas de diseño para quien cambie el código

- **Ciclos de namespaces dentro de Core.** `Audio`, `Diarization` y `Output` hacen referencia a `Pipeline`;
  `Configuration` hace referencia a `Details`, `Platform` y `Detection`; `Transcription` y `Details` se hacen
  referencia mutuamente; `TaskDetection` hace referencia a `Pipeline` y a `Output`, que a su vez hacen referencia
  a ella (`StatusSnapshot.Tasks`, `McpServer`), y `Configuration` y `Retention` también la referencian. Inofensivo en un solo assembly, pero impedirían separar una carpeta en su propio proyecto
  ([Índice de módulos](../03-modules/README.md#dependencias-entre-módulos)).
- **Dos copias de "cómo arrancar el grabador".** `EngineClient.Start` (aplicación) y `BackgroundMode` (CLI)
  construyen ambos `run --background` con `CreateNoWindow` y `EARSHOT_BACKGROUND=1`; hay que mantenerlos
  sincronizados a mano.
- **El handle del job object nunca se cierra, a propósito** (`ChildProcessJob.cs` línea 55): cualquier proceso
  hijo que se le añada en el futuro también muere cuando Earshot termina.
- **Precios fijos en el código** para los proveedores de IA en `ApiCatalog.cs` y otra vez en el README; acabarán
  divergiendo.
- **La búsqueda lee todas las transcripciones en cada consulta.** Está bien para 30 días de reuniones; es lenta con
  `Retention.Days = 0` y años de transcripciones (no hay índice).
- **`DualTrackRecorder` no tiene ninguna prueba unitaria.** Su comportamiento se comprobó a mano, como dicen los
  mensajes de commit. Es la clase con más lógica dependiente del hardware.
- **Las pruebas usan el Administrador de credenciales real del desarrollador** (con prefijos únicos, limpiados
  después): una ejecución de pruebas interrumpida a la fuerza puede dejar entradas atrás. Las pruebas de los
  archivos de tareas también comparten el mutex del Earshot instalado, `Local\Earshot.Tasks` (se ejecutan sin
  `EARSHOT_HOME`); solo escriben en carpetas temporales, así que en el peor caso un lado espera.
- **Nombres en los ejemplos.** Las pruebas, el comentario de documentación de `Vocabulary` y la ayuda de la CLI
  usan nombres como *Braskem*, *Eduardo* o *Bruna*. Si alguno vino de reuniones reales, sería más seguro usar
  nombres ficticios.
- **Las listas de accesos a la red de la documentación están incompletas.** `SECURITY.md` y `CONTRIBUTING.md`
  dejan fuera los proveedores de IA, la descarga del runtime de CUDA y llama.cpp; a la tabla de carpetas de
  `CONTRIBUTING.md` le faltan `src/Earshot.App` y `tests/Earshot.App.Tests`.
- **`NETSDK1244`** está suprimido en el proyecto de la CLI pero no en el de la aplicación, aunque ambos usan
  `IncludeAllContentForSelfExtract`.
- **Alcance de los eventos con nombre dentro de la misma sesión.** Cualquier proceso de la sesión del usuario
  puede señalizar Stop, Skip (que borra la reunión actual), Retry o Pause, o tomar antes el nombre del lock. Eso es
  inherente a los objetos del kernel con nombre en `Local\`
  ([Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md)).
- **Código muerto:** `DetailsGenerator.ModelName`/`Device`, `LlamaServer.Device` y su análisis del log,
  `InstallResult.HashMismatch`, la rama de "atajo inválido" de
  `ScreenshotHotkey` (el validador ya lo rechaza).

# Detección de tareas (`Earshot.Core.TaskDetection`)

[← Detalles de las reuniones](core-details.md) · [Módulos](README.md) · [Inicio](../README.md)

> Escrito junto con la funcionalidad, el 2026-12-10.

Carpeta: [`src/Earshot.Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/)

```
src/Earshot.Core/TaskDetection/
├── TaskDetector.cs   ← el acompañante junto al motor: pide pasadas rápidas, envía las líneas nuevas al modelo, guarda las tareas
├── TaskPrompt.cs     ← lo que recibe el modelo (prompts y esquema JSON) y cómo se lee su respuesta; "¿misma tarea?"
├── TaskModel.cs      ← ITaskModel: un proveedor de IA (vía ApiDetails) o el modelo local de llama.cpp; por qué no puede funcionar
├── TaskFile.cs       ← DetectedTask, TaskFile ("tasks.json") y TaskStore (un escritor a la vez entre procesos, escritura atómica)
├── AgentHandoff.cs   ← el prompt para la app de Codex / Claude y el enlace que la abre rellenada (codex://, claude://)
└── TaskReplay.cs     ← "earshot tasks replay": una reunión grabada reproducida como si fuera en vivo
```

## La pregunta que responde

*Mientras se graba una reunión, ¿qué tareas pidió alguien, y cómo el usuario entrega una a un agente de IA sin
terminal?* Está **desactivada por defecto** (`TaskDetection.Enabled`) y, desactivada, no se ejecuta nada de ella: el
motor le pregunta el ritmo al acompañante, recibe `null` y mantiene el suyo (una pasada en vivo cada 2 minutos,
margen de 30 s).

## Cómo encaja en el motor

`RecordingEngine.Companion` es un `IMeetingCompanion` ([`Pipeline/MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs)).
El motor nunca lo espera y captura cualquier excepción:

| Momento del motor | Llamada | Qué hace el detector |
|---|---|---|
| Cada verificación durante la grabación | `Pace(session)` | Con la detección activada y el modelo utilizable: `LivePace(15 s, primera pasada a los 15 s, margen 3 s)`; si no, `null`. |
| Terminó una pasada en vivo | `OnLivePass(session, transcript)` | Escribe `live.md` (para la herramienta MCP `live_transcript`) e inicia una verificación, o deja una pendiente. |
| Paró la grabación | `OnRecordingEnded(session, discarded)` | Marca el archivo como *Finishing*, u olvida una reunión descartada; apaga el modelo (un servidor local ocuparía la memoria de la tarjeta gráfica durante la transcripción), que la lectura final enciende de nuevo. |
| Transcripción escrita | `OnTranscribedAsync(session, path)` | Lee las líneas que las pasadas en vivo no alcanzaron y mueve el archivo junto a la transcripción (`<nombre>.tasks.json`) con `TaskStore.Move`: bajo el bloqueo y desde el archivo en disco, así que una tarea que la app marcó como enviada mientras tanto sigue enviada. Con el modelo local, antes toma el turno del equipo (`LocalModelTurn.TakeAsync`, el `details.lock` de los detalles: los detalles de la reunión se escriben ahora también) y solo lo devuelve cuando el modelo se ha detenido; las comprobaciones en vivo nunca lo toman. |

El ritmo rápido cambia solo **cuándo** se transcriben los fragmentos. `ChunkCache` identifica cada fragmento por su
intervalo exacto, así que uno cortado de otra forma en vivo se transcribe de nuevo al final: **la transcripción final
es la misma**. La diarización mantiene su ritmo de 2 minutos y su margen de 30 segundos.

## Una verificación

`TaskDetector.CheckAsync` envía al modelo las líneas posteriores a `ReadUpTo` ("NEW lines"), los `ContextMinutes`
anteriores, los títulos de las tareas ya encontradas y los proyectos del usuario. La respuesta sigue
`TaskPrompt.Schema()`. Cada tarea se vuelve un `DetectedTask` con la carpeta del proyecto, su hora (`TranscriptWriter.TryParseTime`: "12:34" son minutos y segundos), cuánto después de dicha se
encontró (`DelaySeconds`) y las preguntas que el agente debe hacer antes. Una tarea con el mismo título que otra ya
encontrada se ignora. Tres fallos seguidos pausan las verificaciones un minuto.

El atajo (`TaskDetection.Hotkey`, `Shift+Win+K`, registrado por `GlobalHotkey` en la CLI solo con la detección
activada) llama a `MarkHere()`: una tarjeta provisional enseguida, y la siguiente verificación relee los últimos 90 s.

## Archivos y procesos

- `tasks.json` en la carpeta de la grabación durante la reunión; `<nombre de la transcripción>.tasks.json` después.
  La retención lo borra con la transcripción, o solo pasados `TaskDetection.KeepDays` (30 por defecto) cuando la
  reunión ya terminó (`RetentionService.DeleteOldTaskLists`). No hay base de datos: el archivo es todo.
- Lo escribe el grabador y también la app (enviada, descartada, en pausa en esta reunión). Ambos pasan por
  `TaskStore.Update`: un mutex con nombre, lectura, cambio, `SafeFile.WriteAllTextAtomic`. Espera el mutex hasta 30 s y
  nunca escribe sin él (lanza `IOException`). La app cambia una tarjeta con `TaskStore.UpdateMeeting`: si la reunión
  acaba de terminar y su archivo se movió, lo encuentra por `SessionId`.
- `TaskStore.All` salta las carpetas que no puede leer (`IgnoreInaccessible`), así que `System Volume Information` en la
  raíz de un disco no detiene ni la página ni la retención; un fallo con las listas de tareas nunca detiene el resto de la limpieza.
- `status.json` lleva `Tasks` (`TaskDetectionStatus`): estado, cuentas, revisión, rutas del archivo y de `live.md`.
  **Nunca lo que se dijo**; la app relee el archivo cuando cambia la revisión y solo rehace las tarjetas cuando cambió lo
  que muestran (cada verificación sube la revisión; rehacerlas cada 15 s cerraría las ayudas y quitaría el foco).

## Entregar una tarea

`AgentHandoff.Prompt` rellena la plantilla (`TaskDetection.PromptTemplate`, o la predeterminada en el idioma de las
reuniones, `AgentHandoff.PromptLanguage`, o si no tiene una, en el de la app) de una sola vez, así que un `{quote}` que el modelo escribió en un título queda como está. `AgentHandoff.Link` arma `codex://new?prompt=…&path=…` o `claude://code/new?q=…&prompt=…&folder=…`
(`claude://claude.ai/new?q=…` para un chat), acortado por encima de 8.000 caracteres (nunca en medio de un emoji). La app lo abre con el shell, copia el prompt y marca la tarea como
enviada. Nada se envía solo: el usuario lee el prompt en la app del agente y lo envía allí. Una herramienta del propio usuario (`TaskDetection.Tools`) es un nombre y un enlace con `{prompt}`: `AgentHandoff.LinkFor` lo rellena (codificado) y `AgentHandoff.LinkProblem` rechaza lo que no sea un enlace (una ruta, un programa, `file:`), ya que el shell lo ejecutaría. `TaskDetectionOptions.SendTargets()` da los botones de cada tarjeta, el principal primero.

## Probarlo

- `earshot tasks replay <reunión>` (`TaskReplay`): reescribe las pistas de una reunión poco a poco en otra carpeta,
  ejecuta pasadas en vivo y verificaciones reales al ritmo de la detección y lee la transcripción final (una copia).
- Una copia de prueba (`EARSHOT_HOME`) con `EARSHOT_REPLAY=<carpeta de la grabación>` ejecuta el grabador real sobre
  una reunión grabada ([`Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs)). Se ignora
  sin `EARSHOT_HOME`.

Pruebas: `tests/Earshot.Tests/TaskDetection/`, `tests/Earshot.Tests/Pipeline/RecordingEngineCompanionTests.cs`,
`tests/Earshot.App.Tests/TasksTests.cs`.

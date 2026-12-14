# JSON-RPC y el Model Context Protocol (MCP)

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** JSON-RPC es una convención mínima para llamar a una función de otro programa enviándole un
> mensaje JSON, y el Model Context Protocol (MCP) se apoya en ella para que los agentes de IA puedan descubrir y
> llamar a las herramientas que ofrece cualquier programa, como la búsqueda de reuniones de Earshot.

## El problema que resuelve

Un agente de IA (Claude Code, Cursor, Claude Desktop...) es bueno respondiendo "¿qué decidimos sobre la factura la
semana pasada?", pero no puede ver tus reuniones. Earshot sí. Los dos necesitan una forma de hablar:

- el agente debe **descubrir** lo que ofrece Earshot ("hay una herramienta llamada `search_meetings`, recibe una
  `query`");
- debe **llamar** a una herramienta con argumentos y recibir un resultado;
- debe funcionar con **cualquier** agente, sin que Earshot escriba un plugin para cada uno.

MCP es ese idioma común. Earshot implementa el lado del servidor (`earshot mcp`) en unas 300 líneas, sin
biblioteca, lo que lo convierte en un buen lugar para aprender el protocolo.

## Analogía

> 💡 **Analogía.** Una llamada a un centro de atención con un guion estricto. Quien llama dice "Petición número 7:
> por favor, busca *deploy* en las reuniones". El centro responde "Respuesta a la petición 7: aquí tienes dos
> reuniones...". Cada frase lleva su número, así que las respuestas se pueden emparejar con las preguntas. Una frase
> sin número ("por cierto, ya estoy listo") es un aviso: el centro no responde. MCP añade el menú: lo primero que
> pregunta quien llama es "¿qué sabes hacer?", y el centro lee su lista de servicios.
>
> Dónde deja de funcionar: en un teléfono real los dos lados hablan libremente; en el servidor de Earshot solo
> pregunta el agente, y el servidor solo responde.

## Cómo funciona

### JSON-RPC 2.0 en cinco reglas

JSON-RPC 2.0 ([especificación](https://www.jsonrpc.org/specification)) define tres tipos de mensajes:

| Tipo | Forma | ¿Respuesta? |
|---|---|---|
| **Petición** (request) | `{"jsonrpc":"2.0", "id": 7, "method": "tools/call", "params": {...}}` | Sí, con el mismo `id`. |
| **Notificación** | `{"jsonrpc":"2.0", "method": "notifications/initialized"}` (sin `id`) | Nunca. |
| **Respuesta** | `{"jsonrpc":"2.0", "id": 7, "result": {...}}` o `{"jsonrpc":"2.0", "id": 7, "error": {"code": -32601, "message": "..."}}` | — |

1. El `id` (número o cadena) lo elige quien llama y se devuelve copiado, para que las respuestas se puedan
   emparejar con las peticiones.
2. Un mensaje sin `id` es una notificación: quien lo recibe no debe responder.
3. Una respuesta tiene `result` **o** `error`, nunca los dos.
4. Los errores tienen códigos estándar:

| Código | Significado | Earshot lo devuelve cuando |
|---|---|---|
| `-32700` | Parse error (error de análisis) | La línea no es JSON. |
| `-32600` | Invalid request (petición inválida) | No es un objeto, o no hay `method` de tipo cadena. |
| `-32601` | Method not found (método no encontrado) | Un método desconocido, p. ej. `resources/list`. |
| `-32602` | Invalid params (parámetros inválidos) | Nombre de herramienta ausente o desconocido. |
| `-32603` | Internal error (error interno) | (Earshot no lo usa) |

5. JSON-RPC no dice cómo viajan los bytes. Ese es el trabajo del **transporte**.

### El transporte: entrada y salida estándar

MCP define dos transportes: **stdio** (el cliente arranca el servidor como proceso hijo e intercambian mensajes por
su entrada y su salida estándar, un mensaje JSON por línea) y HTTP. Earshot usa stdio:

```mermaid
sequenceDiagram
    participant A as Agente (cliente MCP)
    participant E as earshot.exe mcp (proceso hijo)
    A->>E: arranca el proceso, stdin/stdout son pipes
    A->>E: {"id":1,"method":"initialize",...}\n
    E-->>A: {"id":1,"result":{"protocolVersion":"2025-06-18",...}}\n
    A->>E: {"method":"notifications/initialized"}\n
    Note over E: notificación: sin respuesta
    A->>E: {"id":2,"method":"tools/list"}\n
    E-->>A: {"id":2,"result":{"tools":[...4 herramientas, 7 con la detección de tareas activada...]}}\n
    A->>E: {"id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy"}}}\n
    E-->>A: {"id":3,"result":{"content":[...],"structuredContent":{...},"isError":false}}\n
    A->>E: cierra stdin
    Note over E: ReadLine devuelve null: salir
```

Consecuencias que ves en el código de Earshot:

- **stdout lleva solo el protocolo.** Cualquier `Console.WriteLine` suelto lo leería el agente como un mensaje
  roto. `McpCommand` lo dice en un comentario y no escribe nada más.
- **Un mensaje por línea**, así que el escritor usa `NewLine = "\n"` y JSON sin indentación (un JSON formateado
  ocupa varias líneas y rompería el enmarcado).
- **Flush después de cada respuesta**: el cliente espera en el pipe; los bytes que quedaran en el buffer nunca
  llegarían.
- **La vida del servidor es la vida del pipe**: cuando el agente cierra stdin, `ReadLineAsync` devuelve null y el
  servidor termina. No hay puerto, ni red, ni autenticación: solo el proceso que arrancó Earshot puede hablar con
  él.

### MCP por encima: el ciclo de vida y las herramientas

[MCP](https://modelcontextprotocol.io) es un conjunto de métodos JSON-RPC. Earshot implementa el mínimo para un
servidor de herramientas:

1. **`initialize`** (petición). El cliente envía su `protocolVersion` y sus capacidades; el servidor responde con
   la versión que va a hablar, sus capacidades, su nombre y versión, y unas **`instructions`** opcionales (texto que
   el cliente puede darle al modelo). Earshot habla `2024-11-05`, `2025-03-26` y `2025-06-18`; repite la versión del
   cliente cuando la conoce y, si no, responde con la más reciente.
2. **`notifications/initialized`** (notificación). El cliente está listo.
3. **`tools/list`** (petición). El servidor devuelve sus herramientas: `name`, `title`, `description` (la lee el
   modelo para decidir cuándo usarla), `inputSchema` (un JSON Schema de los argumentos) y `annotations`. La lista
   de Earshot depende de un ajuste: con `TaskDetection.Enabled` añade tres herramientas de tareas (más abajo). Sigue
   declarando `listChanged: false`, así que nunca envía una notificación cuando eso cambia; el siguiente
   `tools/list` ya lo muestra.
4. **`tools/call`** (petición). `params.name` y `params.arguments`. El resultado tiene `content` (una lista de
   bloques, aquí de texto), opcionalmente `structuredContent` (los mismos datos como objeto JSON, añadido en la
   revisión 2025-06-18) e `isError`.
5. **`ping`** (petición). Se responde con un resultado vacío.

### Dos niveles de errores

MCP los separa, y Earshot lo sigue:

| Nivel | Ejemplo | Cómo se informa | Quién lo lee |
|---|---|---|---|
| Protocolo | Herramienta desconocida `delete_everything` | `error` JSON-RPC `-32602` | El programa cliente. |
| Herramienta | `since: "someday"`, una ruta fuera de la carpeta | `result` normal con `isError: true` y un texto que explica qué hacer | El **modelo**, que puede corregirse y volver a llamar. |

De [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs):

```csharp
catch (ToolException ex)
{
    return new JsonObject
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ex.Message }),
        ["isError"] = true,
    };
}
```

### Un intercambio completo con las herramientas reales de Earshot

Petición (una línea en stdin):

```json
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy","since":"7d","lines":2}}}
```

Respuesta (una línea en stdout; aquí se muestra indentada, valores *ilustrativos*):

```json
{
  "jsonrpc": "2.0",
  "id": 3,
  "result": {
    "content": [{ "type": "text", "text": "{\"query\":\"deploy\",\"results\":[...]}" }],
    "structuredContent": {
      "query": "deploy",
      "results": [{
        "path": "C:\\Users\\you\\Documents\\Earshot\\Transcripts\\2026-12-03\\1400-zoom.md",
        "start": "2026-12-03T14:00:00-03:00",
        "app": "zoom",
        "title": null,
        "duration_minutes": 45,
        "language": "en",
        "summary_path": null,
        "subject": null, "tags": null, "people": null, "about": null,
        "total_matching_lines": 1,
        "lines": [{ "time": "00:00:05", "speaker": "Others", "text": "We ship the deploy on Friday.", "source": "transcript" }]
      }]
    },
    "isError": false
  }
}
```

El bloque `text` repite los datos como cadena para los clientes que ignoran `structuredContent`.

### Las herramientas de tareas

Con la [detección de tareas](../03-modules/core-task-detection.md) activada, `earshot mcp` ofrece tres herramientas
más. Un agente al que el usuario entregó una tarea (el prompt lleva su id) puede leer el resto por su cuenta:

| Herramienta | Argumentos | Da |
|---|---|---|
| `live_transcript` | `minutes` (opcional) | Lo dicho hasta ahora en la reunión que se está grabando, unos segundos por detrás (`live.md`). |
| `list_tasks` | `meeting` (`current` o la ruta de una transcripción), `limit` (por defecto 5) | Las tareas encontradas, de la reunión más nueva a la más antigua: id, título, hora, quién la pidió, proyecto, estado (`new`, `sent`, `dismissed`). |
| `get_task` | `id` (obligatorio) | Una tarea: qué hacer, qué se dijo, quién la pidió, qué sigue sin estar claro, y las líneas de la reunión a su alrededor. |

Con la detección de tareas apagada no se listan, y llamar a una es un error de protocolo (`-32602`, herramienta
desconocida), no un error de herramienta: para el cliente, no existen. Detalles en
[Output → las herramientas de tareas](../03-modules/core-output.md#las-herramientas-de-tareas).

### Propiedades de seguridad del servidor de Earshot

- **Solo lectura**: cuatro herramientas (siete con la detección de tareas activada), todas marcadas con `readOnlyHint: true` y `openWorldHint: false` (no
  cambian nada y no alcanzan nada fuera de la máquina).
- **Confinado**: `read_meeting` resuelve la ruta (`GetFullPath`), comprueba que está dentro de la carpeta de
  transcripciones y que el archivo es una transcripción de Earshot. Prueba: pedir `C:\Windows\win.ini` es un error
  de herramienta. Las herramientas de tareas también leen `live.md` y el `tasks.json` actual en la carpeta de la
  grabación, pero esas rutas vienen de `status.json` (que escribe el grabador), nunca del agente; `get_task` cita la
  transcripción en vivo solo para una tarea de la reunión que sigue en curso.
- **Acotado**: `limit` se ajusta al rango 1–200 (1–50 en `list_tasks`).
- **Local**: solo stdio. El agente ve lo que pide; lo que el agente haga con ello (por ejemplo, enviarlo a su
  proveedor de modelos) es asunto del agente, como dice el README.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`McpServer`](../03-modules/core-output.md#mcpserver) | Analiza las líneas JSON-RPC con `JsonNode`, despacha `initialize`, `ping`, `tools/list`, `tools/call`, construye resultados y errores. |
| [`McpCommand`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot mcp`: conecta stdin/stdout (UTF-8 sin BOM, `\n`); muestra ayuda de configuración cuando se arranca a mano. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-clase-estática-parcial) | Hace la búsqueda, el listado y la lectura propiamente dichos. |
| [`StatusFile`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | Fuente de `recording_status`; su `Tasks` da a las herramientas de tareas las rutas de `live.md` y `tasks.json`. |
| [`TaskStore`, `AgentHandoff`](../03-modules/core-task-detection.md) | Encuentran y describen las tareas para `list_tasks` y `get_task`. |
| [`McpServerTests`](../../../../tests/Earshot.Tests/Output/TranscriptLibraryTests.cs) | Manejan el servidor con cadenas JSON literales, una por línea. |
| [`TaskMcpTests`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs) | Las herramientas de tareas solo con la detección activada; `get_task`, `list_tasks`, `live_transcript`. |
| La página Resúmenes con IA de la app | *Conectar* registra el servidor en Claude o en Codex ejecutando [`earshot connect`](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect); *Copiar* da la entrada JSON para otras herramientas (consulta [App: páginas](../03-modules/app-pages.md)). |

## 🧪 Pruébalo

Habla JSON-RPC con Earshot a mano, sobre una carpeta de datos temporal vacía (no se lee nada tuyo; ajusta la ruta
si Earshot está instalado en otro lugar):

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-mcp-try"
$exe = "$env:LOCALAPPDATA\Programs\Earshot\earshot.exe"
@(
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05"}}'
  '{"jsonrpc":"2.0","method":"notifications/initialized"}'
  '{"jsonrpc":"2.0","id":"x","method":"ping"}'
  '{"jsonrpc":"2.0","id":2,"method":"resources/list"}'
  'not json'
  '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"recording_status","arguments":{}}}'
) | & $exe mcp
Remove-Item Env:EARSHOT_HOME
```

Espera cinco líneas de respuesta: la versión negociada `2024-11-05`, `{"result":{}}` para el id de cadena `"x"`, un
`-32601`, un `-32700` con `"id":null` y `"running":false` (la copia con este `EARSHOT_HOME` no está en marcha). La
notificación no recibe nada.

## Para profundizar

- 📚 [Especificación de JSON-RPC 2.0](https://www.jsonrpc.org/specification)
- 📚 [Model Context Protocol: especificación](https://modelcontextprotocol.io/specification)
- 📚 [MCP: transportes (stdio)](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports)
- 📚 [MCP: herramientas](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
- 📚 [System.Text.Json.Nodes (DOM de JsonNode)](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/use-dom)
- En esta wiki: [Modelos de lenguaje grandes](large-language-models.md), [Comunicación entre procesos](inter-process-communication.md), [Skill para agentes](../03-modules/agent-skill.md).

## Autoevaluación

1. El agente envía `{"jsonrpc":"2.0","method":"notifications/cancelled","params":{...}}`. ¿Qué responde Earshot?
   <details><summary>Respuesta</summary>Nada. No hay <code>id</code>, así que es una notificación;
   <code>Handle</code> devuelve null y <code>RunAsync</code> no escribe ninguna línea.</details>

2. ¿Por qué un solo `Console.WriteLine("Loading...")` en `earshot mcp` rompería el agente?
   <details><summary>Respuesta</summary>stdout es el canal del protocolo; el agente leería
   <code>Loading...</code> como un mensaje, no podría analizarlo y podría cortar la conexión.</details>

3. ¿Cuándo responde Earshot con `isError: true` en lugar de un error JSON-RPC?
   <details><summary>Respuesta</summary>Cuando la propia herramienta se ejecutó pero no pudo hacer el trabajo
   (fecha incorrecta, ninguna transcripción en esa ruta, falta la consulta): el mensaje es para el modelo. Los
   problemas de protocolo (método o herramienta desconocidos, JSON inválido) reciben errores JSON-RPC.</details>

4. ¿Por qué el JSON en stdout nunca va indentado?
   <details><summary>Respuesta</summary>El transporte stdio delimita los mensajes por línea; un JSON indentado
   ocuparía varias líneas.</details>

5. ¿Quién puede llamar al servidor MCP de Earshot?
   <details><summary>Respuesta</summary>Solo el proceso que arrancó <code>earshot mcp</code> y tiene sus pipes de
   stdin/stdout. No hay ningún listener de red.</details>

6. Un agente llama a `get_task` con la detección de tareas apagada. ¿Recibe el modelo un error de herramienta que
   pueda leer?
   <details><summary>Respuesta</summary>No. La herramienta no se lista y la llamada es un error JSON-RPC
   <code>-32602</code> (herramienta desconocida), como para cualquier herramienta que el servidor no tiene.</details>

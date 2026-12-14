# JSON-RPC and the Model Context Protocol (MCP)

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** JSON-RPC is a tiny convention for calling a function in another program by sending it a
> JSON message, and the Model Context Protocol (MCP) builds on it so that AI agents can discover and call tools
> offered by any program, such as Earshot's meeting search.

## The problem it solves

An AI agent (Claude Code, Cursor, Claude Desktop...) is good at answering "what did we decide about the invoice
last week?", but it cannot see your meetings. Earshot can. The two need a way to talk:

- the agent must **discover** what Earshot offers ("there is a tool called `search_meetings`, it takes a
  `query`");
- it must **call** a tool with arguments and get a result back;
- it must work with **any** agent, without Earshot writing a plugin for each one.

MCP is that common language. Earshot implements the server side (`earshot mcp`) in about 300 lines, without a
library, which makes it a good place to learn the protocol.

## Analogy

> 💡 **Analogy.** A phone call to a help desk with a strict script. The caller says "Request number 7: please
> search the meetings for *deploy*". The desk answers "Answer to request 7: here are two meetings...". Every
> sentence carries its number, so answers can be matched to questions. A sentence without a number ("by the
> way, I'm ready") is a notice: the desk does not reply. MCP adds the menu: the first thing the caller asks is
> "what can you do?", and the desk reads its list of services.
>
> Where it stops: on a real phone both sides talk freely; in Earshot's server only the agent asks, and the
> server only answers.

## How it works

### JSON-RPC 2.0 in five rules

JSON-RPC 2.0 ([specification](https://www.jsonrpc.org/specification)) defines three kinds of messages:

| Kind | Shape | Answer? |
|---|---|---|
| **Request** | `{"jsonrpc":"2.0", "id": 7, "method": "tools/call", "params": {...}}` | Yes, with the same `id`. |
| **Notification** | `{"jsonrpc":"2.0", "method": "notifications/initialized"}` (no `id`) | Never. |
| **Response** | `{"jsonrpc":"2.0", "id": 7, "result": {...}}` or `{"jsonrpc":"2.0", "id": 7, "error": {"code": -32601, "message": "..."}}` | — |

1. The `id` (number or string) is chosen by the caller and copied back, so answers can be matched to
   requests.
2. A message without `id` is a notification: the receiver must not answer.
3. A response has `result` **or** `error`, never both.
4. Errors have standard codes:

| Code | Meaning | Earshot returns it when |
|---|---|---|
| `-32700` | Parse error | The line is not JSON. |
| `-32600` | Invalid request | Not an object, or no string `method`. |
| `-32601` | Method not found | An unknown method, e.g. `resources/list`. |
| `-32602` | Invalid params | Missing or unknown tool name. |
| `-32603` | Internal error | (not used by Earshot) |

5. JSON-RPC does not say how bytes travel. That is the **transport**'s job.

### The transport: standard input and output

MCP defines two transports: **stdio** (the client starts the server as a child process and they exchange
messages through its standard input and output, one JSON message per line) and HTTP. Earshot uses stdio:

```mermaid
sequenceDiagram
    participant A as Agent (MCP client)
    participant E as earshot.exe mcp (child process)
    A->>E: start process, stdin/stdout are pipes
    A->>E: {"id":1,"method":"initialize",...}\n
    E-->>A: {"id":1,"result":{"protocolVersion":"2025-06-18",...}}\n
    A->>E: {"method":"notifications/initialized"}\n
    Note over E: notification: no answer
    A->>E: {"id":2,"method":"tools/list"}\n
    E-->>A: {"id":2,"result":{"tools":[...4 tools, 7 with task detection on...]}}\n
    A->>E: {"id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy"}}}\n
    E-->>A: {"id":3,"result":{"content":[...],"structuredContent":{...},"isError":false}}\n
    A->>E: close stdin
    Note over E: ReadLine returns null: exit
```

Consequences you see in Earshot's code:

- **stdout carries the protocol only.** Any stray `Console.WriteLine` would be read by the agent as a broken
  message. `McpCommand` says so in a comment and writes nothing else.
- **One message per line**, so the writer uses `NewLine = "\n"` and JSON without indentation (a pretty-printed
  JSON spans several lines and would break the framing).
- **Flush after each answer**: the client waits on the pipe; buffered bytes would never arrive.
- **The server's life is the pipe's life**: when the agent closes stdin, `ReadLineAsync` returns null and the
  server exits. There is no port, no network, no authentication: only the process that started Earshot can talk
  to it.

### MCP on top: the lifecycle and the tools

[MCP](https://modelcontextprotocol.io) is a set of JSON-RPC methods. Earshot implements the minimum for a
tools server:

1. **`initialize`** (request). The client sends its `protocolVersion` and capabilities; the server answers with
   the version it will speak, its capabilities, its name and version, and optional **`instructions`** (text the
   client may give the model). Earshot speaks `2024-11-05`, `2025-03-26` and `2025-06-18`; it echoes the client's
   version when it knows it, otherwise answers its latest.
2. **`notifications/initialized`** (notification). The client is ready.
3. **`tools/list`** (request). The server returns its tools: `name`, `title`, `description` (read by the
   model to decide when to use it), `inputSchema` (a JSON Schema of the arguments) and `annotations`. Earshot's
   list depends on a setting: with `TaskDetection.Enabled` it adds three task tools (below). It still declares
   `listChanged: false`, so it never sends a notification when that changes; the next `tools/list` shows it.
4. **`tools/call`** (request). `params.name` and `params.arguments`. The result has `content` (a list of
   blocks, here text), optionally `structuredContent` (the same data as a JSON object, added in the
   2025-06-18 revision) and `isError`.
5. **`ping`** (request). Answered with an empty result.

### Two levels of errors

MCP separates them, and Earshot follows it:

| Level | Example | How it is reported | Who reads it |
|---|---|---|---|
| Protocol | Unknown tool `delete_everything` | JSON-RPC `error` `-32602` | The client program. |
| Tool | `since: "someday"`, a path outside the folder | Normal `result` with `isError: true` and a text explaining what to do | The **model**, which can correct itself and call again. |

From [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs):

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

### A worked exchange with Earshot's real tools

Request (one line on stdin):

```json
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy","since":"7d","lines":2}}}
```

Answer (one line on stdout; shown indented here, values *illustrative*):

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

The `text` block repeats the data as a string for clients that ignore `structuredContent`.

### The task tools

With [task detection](../03-modules/core-task-detection.md) on, `earshot mcp` offers three more tools. An agent the
user handed a task to (the prompt carries the task's id) can read the rest itself:

| Tool | Arguments | Gives |
|---|---|---|
| `live_transcript` | `minutes` (optional) | What has been said so far in the meeting being recorded, a few seconds behind (`live.md`). |
| `list_tasks` | `meeting` (`current` or a transcript path), `limit` (default 5) | The tasks found, newest meeting first: id, title, time, who asked, project, state (`new`, `sent`, `dismissed`). |
| `get_task` | `id` (required) | One task: what to do, what was said, who asked, what is still unclear, and the meeting lines around it. |

While task detection is off they are not listed, and calling one is a protocol error (`-32602`, unknown tool), not
a tool error: for the client, they do not exist. Details in [Output → the task tools](../03-modules/core-output.md#the-task-tools).

### Safety properties of Earshot's server

- **Read-only**: four tools (seven with task detection on), all marked `readOnlyHint: true` and `openWorldHint: false` (they change nothing and
  reach nothing outside the machine).
- **Confined**: `read_meeting` resolves the path (`GetFullPath`), checks it is inside the transcripts folder,
  and that the file is an Earshot transcript. Test: asking for `C:\Windows\win.ini` is a tool error. The task
  tools also read `live.md` and the current `tasks.json` in the recording folder, but those paths come from
  `status.json` (written by the recorder), never from the agent; `get_task` quotes the live transcript only for a
  task of the meeting still going on.
- **Bounded**: `limit` is clamped to 1–200 (1–50 for `list_tasks`).
- **Local**: stdio only. The agent sees what it asks for; what the agent does with it (for example sending it to
  its model provider) is the agent's business, as the README says.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`McpServer`](../03-modules/core-output.md#mcpserver) | Parses JSON-RPC lines with `JsonNode`, dispatches `initialize`, `ping`, `tools/list`, `tools/call`, builds results and errors. |
| [`McpCommand`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot mcp`: wires stdin/stdout (UTF-8 without BOM, `\n`); prints setup help when started by hand. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-static-partial-class) | Does the actual searching, listing and reading. |
| [`StatusFile`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | Source of `recording_status`; its `Tasks` gives the task tools the paths of `live.md` and `tasks.json`. |
| [`TaskStore`, `AgentHandoff`](../03-modules/core-task-detection.md) | Find and describe the tasks for `list_tasks` and `get_task`. |
| [`McpServerTests`](../../../../tests/Earshot.Tests/Output/TranscriptLibraryTests.cs) | Drive the server with literal JSON strings, one per line. |
| [`TaskMcpTests`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs) | The task tools only while detection is on; `get_task`, `list_tasks`, `live_transcript`. |
| The app's AI summaries page | *Connect* registers the server with Claude or Codex by running [`earshot connect`](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect); *Copy* gives the JSON entry for other tools (see [App: pages](../03-modules/app-pages.md)). |

## 🧪 Try it

Speak JSON-RPC to Earshot by hand, on an empty temporary data folder (nothing of yours is read; adjust the
path if Earshot is installed elsewhere):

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

Expect five answer lines: the negotiated `2024-11-05`, `{"result":{}}` for the string id `"x"`, a `-32601`, a
`-32700` with `"id":null`, and `"running":false` (the copy with this `EARSHOT_HOME` is not running). The
notification gets nothing.

## Going deeper

- 📚 [JSON-RPC 2.0 specification](https://www.jsonrpc.org/specification)
- 📚 [Model Context Protocol: specification](https://modelcontextprotocol.io/specification)
- 📚 [MCP: transports (stdio)](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports)
- 📚 [MCP: tools](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
- 📚 [System.Text.Json.Nodes (JsonNode DOM)](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/use-dom)
- In this wiki: [Large language models](large-language-models.md), [Inter-process communication](inter-process-communication.md), [Agent skill](../03-modules/agent-skill.md).

## Self-check

1. The agent sends `{"jsonrpc":"2.0","method":"notifications/cancelled","params":{...}}`. What does Earshot
   answer?
   <details><summary>Answer</summary>Nothing. There is no <code>id</code>, so it is a notification;
   <code>Handle</code> returns null and <code>RunAsync</code> writes no line.</details>

2. Why would a single `Console.WriteLine("Loading...")` in `earshot mcp` break the agent?
   <details><summary>Answer</summary>stdout is the protocol channel; the agent would read
   <code>Loading...</code> as a message, fail to parse it, and may drop the connection.</details>

3. When does Earshot answer with `isError: true` instead of a JSON-RPC error?
   <details><summary>Answer</summary>When the tool itself ran but could not do the job (bad date, no transcript
   at that path, missing query): the message is for the model. Protocol problems (unknown method or tool,
   invalid JSON) get JSON-RPC errors.</details>

4. Why is the JSON on stdout never indented?
   <details><summary>Answer</summary>The stdio transport frames messages by line; an indented JSON would span
   several lines.</details>

5. Who can call Earshot's MCP server?
   <details><summary>Answer</summary>Only the process that started <code>earshot mcp</code> and holds its
   stdin/stdout pipes. There is no network listener.</details>

6. An agent calls `get_task` while task detection is off. Does the model get a tool error it can read?
   <details><summary>Answer</summary>No. The tool is not listed and the call is a JSON-RPC error
   <code>-32602</code> (unknown tool), as for any tool the server does not have.</details>

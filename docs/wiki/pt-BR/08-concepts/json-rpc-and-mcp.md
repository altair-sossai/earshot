# JSON-RPC e o Model Context Protocol (MCP)

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** JSON-RPC é uma convenção minúscula para chamar uma função em outro programa enviando a ele uma
> mensagem JSON, e o Model Context Protocol (MCP) se apoia nela para que agentes de IA possam descobrir e chamar
> ferramentas oferecidas por qualquer programa, como a busca de reuniões do Earshot.

## O problema que resolve

Um agente de IA (Claude Code, Cursor, Claude Desktop...) é bom em responder "o que decidimos sobre a nota fiscal na
semana passada?", mas não enxerga as suas reuniões. O Earshot enxerga. Os dois precisam de um jeito de conversar:

- o agente precisa **descobrir** o que o Earshot oferece ("existe uma ferramenta chamada `search_meetings`, ela
  recebe um `query`");
- ele precisa **chamar** uma ferramenta com argumentos e receber um resultado de volta;
- isso precisa funcionar com **qualquer** agente, sem o Earshot escrever um plugin para cada um.

O MCP é essa língua comum. O Earshot implementa o lado do servidor (`earshot mcp`) em cerca de 300 linhas, sem
biblioteca, o que o torna um bom lugar para aprender o protocolo.

## Analogia

> 💡 **Analogia.** Uma ligação para um atendimento com um roteiro rígido. Quem liga diz "Pedido número 7: por favor,
> procure *deploy* nas reuniões". O atendimento responde "Resposta ao pedido 7: aqui estão duas reuniões...". Cada
> frase leva o seu número, então as respostas podem ser casadas com as perguntas. Uma frase sem número ("aliás, estou
> pronto") é um aviso: o atendimento não responde. O MCP acrescenta o cardápio: a primeira coisa que quem liga
> pergunta é "o que vocês fazem?", e o atendimento lê a sua lista de serviços.
>
> Onde a analogia falha: num telefone de verdade os dois lados falam livremente; no servidor do Earshot só o agente
> pergunta, e o servidor só responde.

## Como funciona

### JSON-RPC 2.0 em cinco regras

O JSON-RPC 2.0 ([especificação](https://www.jsonrpc.org/specification)) define três tipos de mensagem:

| Tipo | Formato | Resposta? |
|---|---|---|
| **Request** (pedido) | `{"jsonrpc":"2.0", "id": 7, "method": "tools/call", "params": {...}}` | Sim, com o mesmo `id`. |
| **Notification** (notificação) | `{"jsonrpc":"2.0", "method": "notifications/initialized"}` (sem `id`) | Nunca. |
| **Response** (resposta) | `{"jsonrpc":"2.0", "id": 7, "result": {...}}` ou `{"jsonrpc":"2.0", "id": 7, "error": {"code": -32601, "message": "..."}}` | — |

1. O `id` (número ou string) é escolhido por quem chama e copiado de volta, para que as respostas possam ser casadas
   com os pedidos.
2. Uma mensagem sem `id` é uma notificação: quem recebe não deve responder.
3. Uma resposta tem `result` **ou** `error`, nunca os dois.
4. Os erros têm códigos padrão:

| Código | Significado | O Earshot o devolve quando |
|---|---|---|
| `-32700` | Parse error (erro de análise) | A linha não é JSON. |
| `-32600` | Invalid request (pedido inválido) | Não é um objeto, ou não há `method` do tipo string. |
| `-32601` | Method not found (método não encontrado) | Um método desconhecido, por exemplo `resources/list`. |
| `-32602` | Invalid params (parâmetros inválidos) | Nome de ferramenta ausente ou desconhecido. |
| `-32603` | Internal error (erro interno) | (não usado pelo Earshot) |

5. O JSON-RPC não diz como os bytes viajam. Esse é o trabalho do **transporte**.

### O transporte: entrada e saída padrão

O MCP define dois transportes: **stdio** (o cliente inicia o servidor como processo filho e eles trocam mensagens
pela entrada e pela saída padrão dele, uma mensagem JSON por linha) e HTTP. O Earshot usa stdio:

```mermaid
sequenceDiagram
    participant A as Agente (cliente MCP)
    participant E as earshot.exe mcp (processo filho)
    A->>E: inicia o processo, stdin/stdout são pipes
    A->>E: {"id":1,"method":"initialize",...}\n
    E-->>A: {"id":1,"result":{"protocolVersion":"2025-06-18",...}}\n
    A->>E: {"method":"notifications/initialized"}\n
    Note over E: notificação: sem resposta
    A->>E: {"id":2,"method":"tools/list"}\n
    E-->>A: {"id":2,"result":{"tools":[...4 ferramentas, 7 com a detecção de tarefas ligada...]}}\n
    A->>E: {"id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy"}}}\n
    E-->>A: {"id":3,"result":{"content":[...],"structuredContent":{...},"isError":false}}\n
    A->>E: fecha o stdin
    Note over E: ReadLine devolve null: sai
```

Consequências que você vê no código do Earshot:

- **O stdout carrega apenas o protocolo.** Qualquer `Console.WriteLine` perdido seria lido pelo agente como uma
  mensagem quebrada. O `McpCommand` diz isso num comentário e não escreve mais nada.
- **Uma mensagem por linha**, então quem escreve usa `NewLine = "\n"` e JSON sem indentação (um JSON formatado
  ocupa várias linhas e quebraria o enquadramento das mensagens).
- **Flush depois de cada resposta**: o cliente espera no pipe; bytes parados no buffer nunca chegariam.
- **A vida do servidor é a vida do pipe**: quando o agente fecha o stdin, `ReadLineAsync` devolve null e o servidor
  sai. Não há porta, nem rede, nem autenticação: só o processo que iniciou o Earshot consegue falar com ele.

### O MCP por cima: o ciclo de vida e as ferramentas

O [MCP](https://modelcontextprotocol.io) é um conjunto de métodos JSON-RPC. O Earshot implementa o mínimo para um
servidor de ferramentas:

1. **`initialize`** (pedido). O cliente envia o seu `protocolVersion` e as suas capacidades; o servidor responde com
   a versão que vai falar, as suas capacidades, o seu nome e versão, e **`instructions`** opcionais (texto que o
   cliente pode passar ao modelo). O Earshot fala `2024-11-05`, `2025-03-26` e `2025-06-18`; ele ecoa a versão do
   cliente quando a conhece, senão responde com a mais recente que tem.
2. **`notifications/initialized`** (notificação). O cliente está pronto.
3. **`tools/list`** (pedido). O servidor devolve as suas ferramentas: `name`, `title`, `description` (lida pelo
   modelo para decidir quando usá-la), `inputSchema` (um JSON Schema dos argumentos) e `annotations`. A lista do
   Earshot depende de uma configuração: com `TaskDetection.Enabled`, ela ganha três ferramentas de tarefas (abaixo).
   Ele continua declarando `listChanged: false`, então nunca manda notificação quando isso muda; o próximo
   `tools/list` já mostra.
4. **`tools/call`** (pedido). `params.name` e `params.arguments`. O resultado tem `content` (uma lista de blocos,
   aqui texto), opcionalmente `structuredContent` (os mesmos dados como objeto JSON, acrescentado na revisão
   2025-06-18) e `isError`.
5. **`ping`** (pedido). Respondido com um resultado vazio.

### Dois níveis de erro

O MCP os separa, e o Earshot segue isso:

| Nível | Exemplo | Como é informado | Quem o lê |
|---|---|---|---|
| Protocolo | Ferramenta desconhecida `delete_everything` | `error` JSON-RPC `-32602` | O programa cliente. |
| Ferramenta | `since: "someday"`, um caminho fora da pasta | `result` normal com `isError: true` e um texto explicando o que fazer | O **modelo**, que pode se corrigir e chamar de novo. |

Do [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs):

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

### Uma troca completa com as ferramentas reais do Earshot

Pedido (uma linha no stdin):

```json
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_meetings","arguments":{"query":"deploy","since":"7d","lines":2}}}
```

Resposta (uma linha no stdout; mostrada indentada aqui, valores *ilustrativos*):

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

O bloco `text` repete os dados como string para os clientes que ignoram o `structuredContent`.

### As ferramentas de tarefas

Com a [detecção de tarefas](../03-modules/core-task-detection.md) ligada, o `earshot mcp` oferece mais três
ferramentas. Um agente a quem o usuário entregou uma tarefa (o prompt traz o id dela) pode ler o resto sozinho:

| Ferramenta | Argumentos | Dá |
|---|---|---|
| `live_transcript` | `minutes` (opcional) | O que foi dito até agora na reunião sendo gravada, alguns segundos atrás (`live.md`). |
| `list_tasks` | `meeting` (`current` ou o caminho de uma transcrição), `limit` (padrão 5) | As tarefas encontradas, da reunião mais nova para a mais antiga: id, título, horário, quem pediu, projeto, estado (`new`, `sent`, `dismissed`). |
| `get_task` | `id` (obrigatório) | Uma tarefa: o que fazer, o que foi dito, quem pediu, o que ainda não está claro, e as linhas da reunião em volta dela. |

Com a detecção de tarefas desligada, elas não são listadas, e chamar uma delas é um erro de protocolo (`-32602`,
ferramenta desconhecida), não um erro de ferramenta: para o cliente, elas não existem. Detalhes em
[Output → as ferramentas de tarefas](../03-modules/core-output.md#as-ferramentas-de-tarefas).

### Propriedades de segurança do servidor do Earshot

- **Somente leitura**: quatro ferramentas (sete com a detecção de tarefas ligada), todas marcadas com `readOnlyHint: true` e `openWorldHint: false` (elas
  não mudam nada e não alcançam nada fora da máquina).
- **Confinado**: o `read_meeting` resolve o caminho (`GetFullPath`), confere que ele está dentro da pasta de
  transcrições e que o arquivo é uma transcrição do Earshot. Teste: pedir `C:\Windows\win.ini` dá erro de
  ferramenta. As ferramentas de tarefas também leem o `live.md` e o `tasks.json` atual na pasta da gravação, mas
  esses caminhos vêm do `status.json` (escrito pelo gravador), nunca do agente; o `get_task` cita a transcrição ao
  vivo só para uma tarefa da reunião ainda em andamento.
- **Limitado**: `limit` é restringido a 1–200 (1–50 no `list_tasks`).
- **Local**: só stdio. O agente vê o que pede; o que o agente faz com isso (por exemplo, enviar ao seu provedor de
  modelo) é problema do agente, como diz o README.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`McpServer`](../03-modules/core-output.md#mcpserver) | Analisa as linhas JSON-RPC com `JsonNode`, despacha `initialize`, `ping`, `tools/list`, `tools/call`, monta resultados e erros. |
| [`McpCommand`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot mcp`: liga o stdin/stdout (UTF-8 sem BOM, `\n`); imprime uma ajuda de configuração quando iniciado à mão. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-classe-static-partial) | Faz de fato a busca, a listagem e a leitura. |
| [`StatusFile`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | Fonte do `recording_status`; o `Tasks` dele dá às ferramentas de tarefas os caminhos do `live.md` e do `tasks.json`. |
| [`TaskStore`, `AgentHandoff`](../03-modules/core-task-detection.md) | Encontram e descrevem as tarefas para `list_tasks` e `get_task`. |
| [`McpServerTests`](../../../../tests/Earshot.Tests/Output/TranscriptLibraryTests.cs) | Conduzem o servidor com strings JSON literais, uma por linha. |
| [`TaskMcpTests`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs) | As ferramentas de tarefas só com a detecção ligada; `get_task`, `list_tasks`, `live_transcript`. |
| A página "Resumos com IA" do app | *Conectar* registra o servidor no Claude ou no Codex rodando [`earshot connect`](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect); *Copiar* dá a entrada JSON para outras ferramentas (veja [App: páginas](../03-modules/app-pages.md)). |

## 🧪 Experimente

Fale JSON-RPC com o Earshot à mão, numa pasta de dados temporária e vazia (nada seu é lido; ajuste o caminho se o
Earshot estiver instalado em outro lugar):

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

Espere cinco linhas de resposta: a versão negociada `2024-11-05`, `{"result":{}}` para o id string `"x"`, um
`-32601`, um `-32700` com `"id":null` e `"running":false` (a cópia com este `EARSHOT_HOME` não está rodando). A
notificação não recebe nada.

## Para ir mais fundo

- 📚 [JSON-RPC 2.0 specification](https://www.jsonrpc.org/specification)
- 📚 [Model Context Protocol: specification](https://modelcontextprotocol.io/specification)
- 📚 [MCP: transports (stdio)](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports)
- 📚 [MCP: tools](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
- 📚 [System.Text.Json.Nodes (JsonNode DOM)](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/use-dom)
- Nesta wiki: [Modelos de linguagem grandes](large-language-models.md), [Comunicação entre processos](inter-process-communication.md), [Skill do agente](../03-modules/agent-skill.md).

## Autoavaliação

1. O agente envia `{"jsonrpc":"2.0","method":"notifications/cancelled","params":{...}}`. O que o Earshot responde?
   <details><summary>Resposta</summary>Nada. Não há <code>id</code>, então é uma notificação;
   <code>Handle</code> devolve null e <code>RunAsync</code> não escreve nenhuma linha.</details>

2. Por que um único `Console.WriteLine("Loading...")` no `earshot mcp` quebraria o agente?
   <details><summary>Resposta</summary>O stdout é o canal do protocolo; o agente leria <code>Loading...</code> como
   uma mensagem, falharia ao analisá-la e poderia derrubar a conexão.</details>

3. Quando o Earshot responde com `isError: true` em vez de um erro JSON-RPC?
   <details><summary>Resposta</summary>Quando a própria ferramenta rodou, mas não conseguiu fazer o trabalho (data
   inválida, nenhuma transcrição naquele caminho, query ausente): a mensagem é para o modelo. Problemas de protocolo
   (método ou ferramenta desconhecidos, JSON inválido) recebem erros JSON-RPC.</details>

4. Por que o JSON no stdout nunca é indentado?
   <details><summary>Resposta</summary>O transporte stdio delimita as mensagens por linha; um JSON indentado ocuparia
   várias linhas.</details>

5. Quem pode chamar o servidor MCP do Earshot?
   <details><summary>Resposta</summary>Só o processo que iniciou o <code>earshot mcp</code> e segura os pipes de
   stdin/stdout dele. Não há nenhum listener de rede.</details>

6. Um agente chama `get_task` com a detecção de tarefas desligada. O modelo recebe um erro de ferramenta que ele
   possa ler?
   <details><summary>Resposta</summary>Não. A ferramenta não é listada e a chamada é um erro JSON-RPC
   <code>-32602</code> (ferramenta desconhecida), como para qualquer ferramenta que o servidor não tem.</details>

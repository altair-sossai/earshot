# Comunicação entre processos

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** comunicação entre processos (IPC, *inter-process communication*) é qualquer forma de programas
> separados trocarem dados ou sinais — arquivos, objetos nomeados do kernel, pipes, sockets, argumentos de linha de
> comando, variáveis de ambiente, códigos de saída.

## O problema que resolve

O único gravador do Earshot é controlado a partir de vários outros programas: a linha de comando, o app, o ícone perto
do relógio (que vive dentro do gravador), o dashboard, agentes de IA via `earshot mcp`. Processos não compartilham
memória (veja [Processo e thread](process-and-thread.md)), então cada conversa precisa de um *canal* que os dois lados
consigam alcançar.

As necessidades são diferentes:

- **Sinais** sem dados: "pare", "tente de novo", "pule".
- **Estado** que muitos leitores querem, com frequência: "o que o gravador está fazendo agora?".
- **Configurações** escritas por um programa e aplicadas por outro.
- **Pedidos com resposta**: "procure 'deploy' nas minhas reuniões", "resuma esta transcrição".
- **Informações de partida** para um processo filho: "você é o gravador em segundo plano", "espere o PID 4120 terminar".

Nenhum mecanismo sozinho é o melhor para todas elas. O Earshot escolhe o mais simples para cada uma.

## Analogia

> 💡 **Analogia.** Pessoas em salas separadas podem cooperar: tocando uma campainha (um evento: diz "agora!" e mais
> nada), pregando um bilhete num quadro compartilhado (um arquivo: qualquer um lê a qualquer hora), ligando pelo
> telefone (um pipe ou um socket: perguntas e respostas), ou entregando um envelope lacrado a um funcionário novo no
> primeiro dia (argumentos e variáveis de ambiente), que deixa um relatório de uma palavra quando sai (o código de saída).
>
> Onde a analogia falha: um bilhete no quadro pode ser lido *enquanto* alguém o reescreve. Escritórios de verdade não
> têm esse problema; arquivos têm, e o Earshot precisa escrevê-los de forma atômica.

## Como funciona

### Os mecanismos, do mais simples ao mais rico

| Mecanismo | Carrega | Direção | Duração | O Earshot usa para |
|---|---|---|---|---|
| Código de saída | Um inteiro | Filho → pai, no final | Fim do processo | `earshot stop` (0/1), o `RunCli` do app, o código do hook no log. |
| Argumentos de linha de comando | Strings | Pai → filho, na partida | Só na partida | `run --background`, `--after-update <pid>`. |
| Variáveis de ambiente | Strings nome=valor | Pai → filho, na partida | Só na partida | `EARSHOT_BACKGROUND=1`, `EARSHOT_HOME` herdada, as variáveis `EARSHOT_*` do hook. |
| Mutex nomeado | "existe / tem dono" | Qualquer um ↔ qualquer um | Enquanto houver um handle aberto | "Há um gravador rodando", "há uma janela aberta", "estou escrevendo um arquivo de tarefas". |
| Evento nomeado | "algo aconteceu" | Qualquer um → quem espera | Enquanto houver um handle aberto | Stop, Retry, Pause, Skip, Show, Close. |
| Arquivo | Quaisquer dados | Qualquer um ↔ qualquer um | Até ser apagado | `status.json`, `pause.json`, `config.json`, `session.json`, `details.lock`, `tasks.json`, `live.md`, `open-page.txt`. |
| Entrada/saída padrão (pipe) | Um fluxo de bytes | Nos dois sentidos entre pai e filho | Vida do processo | `earshot mcp`: linhas JSON-RPC. |
| HTTP em loopback (TCP em `127.0.0.1`) | Pedidos e respostas | Nos dois sentidos | Vida do servidor | Conversar com o `llama-server.exe`. |

As linhas de objetos do kernel são tratadas em [Objetos nomeados do kernel](named-kernel-objects.md). Esta página
se concentra em como eles são **combinados**.

### Padrão 1: sinal + arquivo ("releia")

Um evento não carrega dados. Um arquivo carrega dados, mas ninguém é avisado de que ele mudou. Juntos, formam uma
mensagem:

```mermaid
sequenceDiagram
    participant A as "earshot-app (EngineClient)"
    participant F as "pause.json"
    participant E as "Local\Earshot.Pause"
    participant R as "Gravador"
    A->>F: PauseState.Write(until) (atômico)
    A->>E: Set()
    E-->>R: thread do pool acorda
    R->>F: ApplySavedPause() lê pause.json
    R->>R: pausa até o horário lido
```

```csharp
// EngineClient.cs (app)
public virtual void Pause(TimeSpan duration)
{
    PauseState.Write(EarshotPaths.LocalDir, DateTimeOffset.Now + duration);
    EngineControl.RequestPauseReload();
}
```

O arquivo também dá **persistência**: uma pausa sobrevive a um reinício do gravador, porque na partida o motor chama
`ApplySavedPause()` e lê o mesmo arquivo. Só o evento se perderia se o gravador não estivesse rodando.

### Padrão 2: um retrato publicado (`status.json`)

O gravador escreve seu estado a cada segundo; qualquer número de leitores faz polling dele (consulta periódica). Quem
escreve nunca espera os leitores e nem sabe que eles existem.

```csharp
// StatusFile.cs
public static void Write(StatusSnapshot snapshot, string? path = null)
{
    path ??= DefaultPath;
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(snapshot, Json));
}

public static StatusSnapshot? Read(string? path = null)
{
    path ??= DefaultPath;
    try
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        return null;
    }
}
```

Três detalhes tornam isso seguro:

1. **Escrita atômica** (`SafeFile.WriteAllTextAtomic`): o JSON vai para um arquivo temporário, que depois é movido por
   cima do `status.json`. Um leitor vê o arquivo antigo ou o novo, nunca metade de um. Veja
   [Escritas atômicas de arquivo](atomic-file-writes.md).
2. **Compartilhamento generoso** na leitura: `FileShare.ReadWrite | FileShare.Delete` permite que quem escreve substitua
   ou apague o arquivo enquanto um leitor o mantém aberto.
3. **Defasagem**: o retrato tem `UpdatedAt`. Mais velho que 5 s (`StatusSnapshot.StaleAfter`) significa "o gravador
   sumiu" — ele travou antes de conseguir apagar o arquivo.

Quem o lê: o dashboard do terminal (a cada 500 ms), o `StatusMonitor` do app (a cada 600 ms), o ícone perto do
relógio, as ferramentas MCP `recording_status`, `live_transcript`, `list_tasks` e `get_task`, e o `earshot skip`
(para conferir que uma reunião está sendo gravada e dizer o nome dela antes de apagá-la).

Com a detecção de tarefas ligada, o retrato também traz `Tasks` (`TaskDetectionStatus`): um estado, contagens, a
`Revision` do arquivo de tarefas e os caminhos do `tasks.json` e do `live.md`. **Nunca o que foi dito**: o retrato
só aponta para os arquivos. A página *Tarefas* do app lê o arquivo de tarefas de novo quando o caminho ou a revisão
muda.

### Padrão 3: um arquivo de configurações vigiado (`config.json`)

`earshot config set`, `earshot vocabulary add`, o app ou um editor de texto escrevem o `config.json`. O
`ConfigReloader` do gravador compara a data da última escrita do arquivo a cada 2 s e, quando ela muda, carrega o
arquivo e o aplica com `LiveConfig.Apply`. Nenhum sinal é necessário: o arquivo é a sua própria notificação, ao custo
de até 2 s de atraso.

### Padrão 4: um arquivo como trava entre processos (`details.lock`)

```csharp
// LocalModelTurn.cs, TakeAsync (inside its retry loop)
return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
```

`FileShare.None` significa que qualquer outro processo que tente abri-lo falha com `IOException`; ele espera 2 s e
tenta de novo. O Windows fecha (e, com `DeleteOnClose`, apaga) o arquivo se quem o segura morrer. Por que não um
mutex? Um mutex pertence a uma thread, e este código é `async`, então ele retoma em qualquer thread. Um handle de
arquivo pertence ao processo. Dois recursos o pegam: os detalhes da reunião (`DetailsGenerator.DescribeAllAsync`) e,
com o modelo local, a leitura final da detecção de tarefas (`TaskDetector.OnTranscribedAsync`). No gravador os dois
rodam lado a lado, e a regra de compartilhamento vale para todo handle, então eles esperam um pelo outro dentro de um
mesmo processo também.

### Padrão 5: pedido/resposta pela entrada/saída padrão (MCP)

Um agente de IA inicia o `earshot mcp` como filho e conversa com ele pelo seu stdin e stdout. Cada mensagem é uma
linha de JSON ([JSON-RPC](json-rpc-and-mcp.md)):

```csharp
// McpServer.cs, RunAsync (shortened)
while (!cancellationToken.IsCancellationRequested && await input.ReadLineAsync(cancellationToken) is { } line)
{
    // ... handle the request, build the response
    await output.WriteLineAsync(response.AsMemory(), cancellationToken);
}
```

Um pipe é privado aos dois processos, ordenado, e termina quando qualquer um dos lados o fecha.

### Padrão 6: HTTP em loopback (`llama-server.exe`)

Para usar um modelo de linguagem local, o Earshot inicia o `llama-server.exe` com `--host 127.0.0.1 --port <porta
livre>` e uma chave de API aleatória criada para aquela execução, e então envia pedidos HTTP para
`http://127.0.0.1:<port>/`. `127.0.0.1` é o endereço de **loopback**: o tráfego nunca sai do computador. Veja
[HTTP e servidores de loopback](http-and-loopback-servers.md).

### Padrão 7: argumentos de partida, ambiente e códigos de saída

```csharp
// BackgroundMode.cs, CreateStartInfo (shortened)
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    // ...
};
// ... info.ArgumentList.Add(...) for each argument
info.Environment[Variable] = "1"; // EARSHOT_BACKGROUND
```

- `ArgumentList` passa cada argumento separadamente, então o .NET coloca as aspas corretamente (nada de linha de
  comando montada à mão).
- O ambiente de um filho começa como uma cópia do ambiente do pai. Por isso o `EARSHOT_HOME` de uma cópia portátil
  chega automaticamente ao seu gravador.
- Depois de uma atualização, o processo antigo inicia o novo com `--after-update <pid>`; o novo espera (no máximo
  15 s) aquele PID terminar antes de limpar o exe antigo.
- O comando do hook recebe a reunião por variáveis de ambiente: `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`,
  `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`.
- O `EngineClient.RunCli` do app roda o `earshot.exe` com argumentos (por exemplo `update`) e lê apenas o código de
  saída: `process.HasExited && process.ExitCode == 0`.

### Padrão 8: um arquivo, dois escritores, um mutex nomeado (`tasks.json`)

Durante uma reunião, o gravador acrescenta ao `tasks.json` da pasta da gravação as tarefas que o modelo encontra; ao
mesmo tempo, o usuário pode marcar uma como enviada ou descartada no app. Os dois processos escrevem o mesmo arquivo.
Um arquivo de retrato (padrão 2) não basta: se cada um lesse, alterasse e escrevesse livremente, uma alteração
poderia desfazer a outra. Por isso toda escrita passa pelo `TaskStore`, que obtém o mutex nomeado
`Local\Earshot.Tasks` em volta de "ler, alterar, escrever":

```mermaid
sequenceDiagram
    participant R as "Gravador (TaskDetector)"
    participant M as "mutex Local\Earshot.Tasks"
    participant F as "tasks.json"
    participant A as "App (TasksViewModel)"
    R->>M: WaitOne (até 30 s)
    A->>M: WaitOne: espera
    R->>F: Load, acrescenta a tarefa, escreve de forma atômica (Revision + 1)
    R->>M: ReleaseMutex
    M-->>A: posse
    A->>F: Load (com a tarefa nova), marca uma como enviada, escreve (Revision + 1)
    A->>M: ReleaseMutex
```

- O mutex só fica com um dono durante uma escrita, numa thread, sem nenhum `await` dentro: a restrição que descarta
  um mutex no padrão 4 não se aplica.
- Sem o mutex em 30 s → `IOException`, nada é escrito. Escrever sem ele perderia a alteração do outro lado.
- Quando a reunião termina, o gravador move o arquivo para o lado da transcrição (`TaskStore.Move`) sob o mesmo
  mutex, lendo o arquivo do disco, então uma tarefa que o app marcou como enviada um instante antes continua enviada.
  Se o arquivo do app acabou de ser movido, `TaskStore.UpdateMeeting` o encontra pelo `SessionId` da reunião.
- Os leitores ficam sabendo pelo padrão 2: o `status.json` traz a `Revision` do arquivo.

Veja [Objetos nomeados do kernel](named-kernel-objects.md) e [Detecção de tarefas](../03-modules/core-task-detection.md).

### Padrão 9: um arquivo de pedido de uso único (`open-page.txt`)

Um balão da bandeja de uma tarefa encontrada durante uma reunião abre o app na página *Tarefas*. O app pode estar
fechado ou já aberto, então o gravador não pode passar um argumento para ele. `AppPageRequest.Write("tasks")`
escreve a chave da página no `open-page.txt` da pasta local de dados, e então a bandeja abre o app. O app chama
`AppPageRequest.Take()` quando a janela é criada e toda vez que é trazido para a frente: o arquivo é lido **uma vez**
(e depois apagado), e ignorado quando tem mais de um minuto. É o padrão 1 com o evento trocado por "o app vem para a
frente" ([`FrontWindow`](../03-modules/core-platform.md#frontwindow)). Veja
[AppPageRequest](../03-modules/core-platform.md#apppagerequest).

### Escolhendo um mecanismo: as regras práticas do Earshot

```mermaid
flowchart TD
    Q1{"Dados, ou só 'agora'?"} -- "só agora" --> EV["Evento nomeado"]
    Q1 -- dados --> Q2{"Precisa de resposta?"}
    Q2 -- não --> Q3{"Precisa sobreviver a um reinício?"}
    Q3 -- sim --> FILE["Arquivo, depois evento para dizer 'releia'"]
    Q3 -- "não, muitos leitores" --> SNAP["Arquivo-retrato atômico, com polling"]
    Q2 -- sim --> Q4{"Quem inicia quem?"}
    Q4 -- "cliente inicia o servidor" --> STDIO["stdin/stdout"]
    Q4 -- "servidor já é um programa separado" --> HTTP["HTTP em loopback"]
```

## Onde aparece no Earshot

| Classe | Mecanismo | O que faz |
|---|---|---|
| [`EngineControl`](../03-modules/core-platform.md) | Mutex e eventos nomeados | Presença do gravador; Stop, Retry, Pause, Skip. |
| [`FrontWindow`](../03-modules/core-platform.md) | Mutex e eventos nomeados | Uma só janela; pedidos de Show e Close. |
| [`StatusFile`, `StatusSnapshot`](../03-modules/core-pipeline.md) | Arquivo-retrato atômico | O estado do gravador, a cada segundo. |
| [`PauseState`](../03-modules/core-pipeline.md) | Arquivo + evento | Até quando a gravação está pausada. |
| [`ConfigReloader`, `LiveConfig`](../03-modules/core-configuration.md) | Arquivo vigiado | Aplica configurações alteradas por outros programas. |
| [`SessionStore`](../03-modules/core-pipeline.md) | Arquivos (`session.json`) | Estado da sessão lido por `earshot status`, `retry` e pela retenção. |
| [`DetailsGenerator`](../03-modules/core-details.md) | Arquivo de trava | Um modelo de linguagem por vez na máquina. |
| [`TaskStore`](../03-modules/core-task-detection.md) | Arquivo + mutex nomeado | `tasks.json` escrito pelo gravador e pelo app, um de cada vez. |
| [`AppPageRequest`](../03-modules/core-platform.md#apppagerequest) | Arquivo de uso único | A bandeja pede ao app que mostre uma página. |
| [`LlamaServer`](../03-modules/core-details.md) | HTTP em loopback | Pedidos ao modelo de linguagem local. |
| [`McpServer`](../03-modules/core-output.md) | JSON-RPC por stdin/stdout | Permite que agentes de IA pesquisem e leiam reuniões (e, com a detecção de tarefas ligada, a transcrição ao vivo e as tarefas). |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Argumentos + ambiente | Inicia o gravador oculto. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Ambiente + código de saída | Entrega uma reunião terminada ao comando do usuário. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | Todos os anteriores | A única porta do app para o gravador. |
| [`UpdateService`](../03-modules/core-updates.md) | Argumentos (`--after-update <pid>`) | Passa o bastão da versão antiga para a nova. |

## 🧪 Experimente

**1. Leia o status como o app faz** (somente leitura, inofensivo com o Earshot rodando):

```powershell
$path = Join-Path $env:LOCALAPPDATA 'Earshot\status.json'
if (Test-Path $path) {
    $s = Get-Content $path -Raw | ConvertFrom-Json
    $age = (Get-Date) - [datetimeoffset]$s.UpdatedAt
    "State: $($s.State), updated $([int]$age.TotalSeconds) s ago (stale after 5 s)"
} else { 'No status.json: the recorder is not running.' }
```

Rode duas vezes, com um segundo de intervalo: `UpdatedAt` muda. (Com uma cópia portátil, o `status.json` fica
diretamente na pasta `EARSHOT_HOME`.)

**2. Monte você mesmo o padrão "arquivo + sinal"**, com seus próprios nomes e uma pasta temporária. Salve como
`app.cs` e rode `dotnet run app.cs` em duas janelas: primeiro com `listen`, depois com `send`:

```csharp
var dir = Path.Combine(Path.GetTempPath(), "earshot-wiki-ipc");
Directory.CreateDirectory(dir);
var file = Path.Combine(dir, "pause.json");
const string name = @"Local\EarshotWikiDemo.Pause";

if (args is ["listen"])
{
    using var e = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    Console.WriteLine("Listening. Ctrl+C to quit.");
    while (e.WaitOne())
    {
        Console.WriteLine($"Signal! File says: {File.ReadAllText(file)}");
    }
}
else
{
    var tmp = file + ".tmp";
    File.WriteAllText(tmp, DateTimeOffset.Now.AddHours(1).ToString("O"));
    File.Move(tmp, file, overwrite: true); // atomic replace, like SafeFile.WriteAllTextAtomic
    Console.WriteLine(EventWaitHandle.TryOpenExisting(name, out var h) && h.Set() ? "Sent." : "Nobody listens.");
}
```

**3. Veja uma escuta só em loopback**: enquanto você gera os detalhes de uma reunião com o modelo local,
`Get-NetTCPConnection -State Listen | Where-Object LocalAddress -eq '127.0.0.1'` lista a porta do `llama-server`.
Apenas olhe.

## Para ir mais fundo

- 📚 [Interprocess communications (Win32)](https://learn.microsoft.com/windows/win32/ipc/interprocess-communications) — visão geral de todos os mecanismos.
- 📚 [Enumeração `FileShare`](https://learn.microsoft.com/dotnet/api/system.io.fileshare).
- 📚 [`ProcessStartInfo.ArgumentList`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.argumentlist) e
  [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [Model Context Protocol: transports](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports) (stdio).
- Nesta wiki: [Objetos nomeados do kernel](named-kernel-objects.md), [Escritas atômicas de arquivo](atomic-file-writes.md),
  [JSON-RPC e MCP](json-rpc-and-mcp.md), [HTTP e servidores de loopback](http-and-loopback-servers.md),
  [Variáveis de ambiente](environment-variables.md).

## Autoavaliação

1. Por que o `earshot pause` escreve o `pause.json` *e* sinaliza um evento, em vez de fazer só uma das duas coisas?
   <details><summary>Resposta</summary>O evento diz "agora" ao gravador em execução, mas não carrega dados e se perde
   se nenhum gravador estiver rodando. O arquivo carrega o horário e sobrevive a reinícios; o gravador o lê na partida
   e quando o evento dispara.</details>

2. Um leitor abre o `status.json` exatamente no momento em que o gravador o substitui. O que o leitor recebe?
   <details><summary>Resposta</summary>O conteúdo antigo completo ou o novo completo. A escrita vai para um arquivo
   temporário, que é movido por cima do antigo; o `FileShare.Delete` do leitor permite essa substituição. Uma leitura
   que falha devolve null e o próximo polling tenta de novo.</details>

3. Como os leitores distinguem um gravador que travou de um que está rodando, se o `status.json` ainda está no disco?
   <details><summary>Resposta</summary>`UpdatedAt` mais velho que 5 s significa defasado. Muitos leitores também
   conferem antes o mutex `Local\Earshot.Run` (`EngineClient.Status` devolve null quando `IsRunning` é false).</details>

4. Por que o `details.lock` é um arquivo e não um mutex nomeado?
   <details><summary>Resposta</summary>O código que o segura é `async` e pode retomar em qualquer thread, enquanto um
   mutex pertence a uma thread. Um handle de arquivo pertence ao processo, e o Windows apaga o arquivo
   (`DeleteOnClose`) se o processo morrer.</details>

5. Como o comando do hook descobre qual reunião acabou de terminar?
   <details><summary>Resposta</summary>Por variáveis de ambiente definidas no seu `ProcessStartInfo`:
   `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`,
   `EARSHOT_ENDED_AT`.</details>

6. Por que o `earshot mcp` usa stdin/stdout em vez de uma porta?
   <details><summary>Resposta</summary>O agente o inicia como filho, então já existe um pipe entre eles. Ele é privado
   aos dois processos, não precisa de porta nem de chave, e termina quando o agente o fecha.</details>

7. O gravador e o app escrevem o `tasks.json`. Por que um mutex nomeado serve aqui, se o `details.lock` precisou ser
   um arquivo?
   <details><summary>Resposta</summary>O <code>TaskStore</code> só fica com o mutex durante um "ler, alterar,
   escrever" síncrono numa thread, então é a mesma thread que o libera. Quem pega o <code>LocalModelTurn</code> segura a
   trava através de <code>await</code>s, em que o código pode continuar em outra thread.</details>

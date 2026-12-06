# Fila produtor-consumidor

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** uma fila produtor-consumidor permite que uma parte de um programa entregue itens de trabalho a
> outra parte que os processa no seu próprio ritmo, para que o lado rápido nunca espere o lado lento.

## O problema que resolve

O Earshot tem dois trabalhos com ritmos muito diferentes:

- **Gravar** é em tempo real. A cada 2 segundos o laço de polling precisa conferir o microfone, e quando uma reunião
  termina a próxima pode começar na hora. Ele nunca pode bloquear.
- **Transcrever** é lento e pesado. Uma reunião pode levar segundos ou minutos no Whisper, usa a GPU, e só um modelo
  Whisper deve estar carregado por vez.

Se o laço de gravação transcrevesse cada reunião ele mesmo, uma reunião que começasse enquanto a anterior estava
sendo transcrita seria perdida. Se cada reunião terminada iniciasse a sua própria thread de transcrição, dois ou três
modelos Whisper brigariam pela mesma memória da GPU.

A resposta é **separar os dois com uma fila**: o laço de gravação (o *produtor*) deixa cada reunião terminada na fila
e volta a escutar; um único worker (o *consumidor*) tira as reuniões uma a uma.

## Analogia

> 💡 **Analogia.** O balcão de uma padaria com um trilho de comandas. O caixa (produtor) anota os pedidos tão rápido
> quanto os clientes chegam e prende cada comanda no trilho. O padeiro (consumidor) pega a comanda mais antiga, assa,
> e depois pega a próxima. O caixa nunca espera o forno; o padeiro nunca tem dois bolos no forno ao mesmo tempo.
> Quando a loja fecha, o caixa para de prender comandas ("complete"), e o padeiro termina o trilho.
>
> Onde a analogia falha: o trilho do Earshot também está anotado num caderno (o `session.json` de cada reunião, em
> disco). Se a loja pegar fogo durante a noite, o turno da manhã reconstrói o trilho a partir do caderno. Um trilho
> de comandas de papel de verdade se perderia.

## Como funciona

### As peças

```mermaid
flowchart LR
    P1["Produtor: laço de polling (reunião terminou)"] -->|TryWrite| Q[("Channel&lt;SessionInfo&gt;")]
    P2["Produtor: recuperação de falhas na partida"] -->|TryWrite| Q
    P3["Produtor: nova tentativa após 30 s"] -->|TryWrite| Q
    P4["Produtor: usuário tenta de novo as que falharam"] -->|TryWrite| Q
    Q -->|"ReadAllAsync (uma por vez)"| C["Consumidor: WorkerLoopAsync"]
    C --> W["SessionTranscriber (Whisper)"]
```

- **Fila**: um buffer FIFO (primeiro a entrar, primeiro a sair) que é **thread-safe**: várias threads podem
  acrescentar e retirar ao mesmo tempo sem corrompê-lo.
- **Produtores**: qualquer código que acrescenta itens. No Earshot há quatro tipos (acima), em threads diferentes.
- **Consumidor**: o código que retira os itens e os processa. O Earshot tem exatamente **um**, e é isso que garante
  "uma reunião por vez".
- **Esperar sem girar**: quando a fila está vazia, o consumidor precisa *dormir* até um item chegar, e não ficar
  conferindo num laço (o que queimaria CPU).
- **Conclusão**: um jeito de os produtores dizerem "não virão mais itens", para que o consumidor possa terminar o que
  sobrou e parar.

### `System.Threading.Channels`

A ferramenta moderna do .NET para isso é o `Channel<T>` (namespace `System.Threading.Channels`, parte da biblioteca
base). Um channel tem um `Writer` (para os produtores) e um `Reader` (para os consumidores):

| Membro | O que faz |
|---|---|
| `Channel.CreateUnbounded<T>()` | Um channel sem limite de tamanho: as escritas sempre têm sucesso (até ele ser concluído). |
| `Channel.CreateBounded<T>(n)` | No máximo `n` itens: quem escreve precisa esperar (ou descartar) quando está cheio. Isso é **backpressure** (contrapressão). |
| `Writer.TryWrite(item)` | Acrescenta um item; devolve false se o channel foi concluído. |
| `Writer.WriteAsync(item)` | O mesmo, mas espera haver espaço num channel limitado. |
| `Writer.TryComplete()` | "Não há mais itens." Os leitores esvaziam o que sobrou e depois os seus laços terminam. |
| `Reader.ReadAsync()` | Espera de forma assíncrona (sem bloquear nenhuma thread) pelo próximo item. |
| `Reader.ReadAllAsync()` | Um `IAsyncEnumerable<T>`: `await foreach` sobre cada item até o channel estar concluído e vazio. |

O consumidor não bloqueia uma thread enquanto espera: o `await foreach` suspende o método, e a thread volta para o
pool até um item chegar. Veja [async/await e cancelamento](async-await-and-cancellation.md).

### A versão do Earshot, passo a passo

O channel é um campo do motor:

```csharp
private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
```

**Sem limite** é o certo aqui: um produtor nunca pode esperar (o laço de polling é em tempo real), e o número de
itens é minúsculo (algumas reuniões por dia). Memória não é uma preocupação.

Um produtor (`RecordingEngine.Queue.cs`):

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);   // 1. write it down (durable)
    Enqueue(session);       // 2. pin it on the rail (in memory)
}
```

O consumidor:

```csharp
private async Task WorkerLoopAsync(CancellationToken cancellationToken)
{
    await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
    {
        // ...
        if (cancellationToken.IsCancellationRequested)
        {
            continue; // stays Pending on disk; resumed on next start
        }

        var written = await TranscribeQueuedAsync(session, cancellationToken);
        // ...
    }
}
```

O desligamento, em `RunAsync`:

```csharp
finally
{
    EndSession(discardIfShort: false);   // the last meeting is queued...
    _queue.Writer.TryComplete();         // ...then the rail is closed
    SetState(EngineState.Stopped);
}
// ...
await worker;                             // the consumer drains and ends
```

Uma linha do tempo completa (horários *ilustrativos*):

| Hora | Produtor (laço de polling) | Fila | Consumidor (worker) |
|---|---|---|---|
| 10:00 | A reunião A termina → `TryWrite(A)` | [A] | acorda, pega A, inicia o Whisper |
| 10:01 | A reunião B começa a ser gravada | [] | transcrevendo A |
| 10:20 | A reunião B termina → `TryWrite(B)` | [B] | ainda transcrevendo A |
| 10:22 | escutando | [] | A pronta; pega B |
| 10:25 | escutando | [] | B pronta; `await` (dorme, sem CPU) |

### Três pontos de design que valem o estudo

**1. O disco é a fila de verdade; o channel é só uma campainha.** O status de cada item é salvo *antes* de ele ser
escrito no channel. Na partida, o `RecoverUnfinished` reconstrói a fila a partir de cada `session.json` com status
`Recording`, `Pending` ou `Transcribing`. Assim, um travamento, um reboot ou uma atualização nunca perdem trabalho, e o
channel pode ser uma estrutura simples em memória. É a mesma ideia de uma fila de mensagens *durável* (RabbitMQ, Azure
Queue Storage), feita com um arquivo JSON por item.

**2. Um channel não pode ser inspecionado, então o Earshot mantém um espelho.** O dashboard mostra "3 reuniões
esperando". O `Channel<T>` não deixa enumerar os seus itens, então o motor mantém uma `List<SessionInfo> _waiting`,
atualizada sob um lock: acrescentada logo *antes* do `TryWrite`, removida quando o worker pega o item (e desfeita se o
`TryWrite` falhar). A ordem (acrescentar primeiro) garante que o worker nunca remova um item que ainda não foi
acrescentado.

**3. Tentar de novo é só produzir de novo mais tarde.** Quando uma transcrição falha e ainda restam tentativas, nada
de especial acontece na fila: uma task em segundo plano espera 30 s e chama `Enqueue` de novo.

```csharp
await Task.Delay(RetryDelay, _time, cancellationToken);
Enqueue(session);
```

Enquanto isso, o consumidor passa para a próxima reunião: uma reunião problemática não bloqueia as outras.

### Um único consumidor como trava

Ter exatamente um consumidor é um jeito simples de obter **exclusão mútua** sobre um recurso escasso (a GPU, o modelo
Whisper) sem nenhum lock: só o worker roda uma transcrição da fila. O Earshot também coloca a etapa de detalhes da
reunião *dentro* do mesmo consumidor, "so meetings are handled one at a time" (para que as reuniões sejam tratadas uma
por vez). A transcrição ao vivo da reunião sendo gravada é uma segunda usuária do Whisper, então o motor a coordena
explicitamente: o worker a para antes de cada transcrição da fila (`await StopLive()`), e o laço de polling só inicia
uma passada ao vivo quando a fila está vazia.

### Variantes que você vai encontrar

| Variante | Quando |
|---|---|
| Channel limitado com `WriteAsync` | Produtores mais rápidos que o consumidor por muito tempo (buffers de áudio, pacotes de rede): o limite impede a memória de crescer. |
| Vários consumidores | Trabalho independente que pode rodar em paralelo (miniaturas, chamadas HTTP). |
| `BlockingCollection<T>` | A API mais antiga, que bloqueia threads (`Take()` bloqueia uma thread). O `Channel<T>` a substituiu para código assíncrono. |
| `ConcurrentQueue<T>` | Uma fila thread-safe sem espera nenhuma: quem chama faz polling. O status do Earshot guarda os seus últimos 8 eventos de log numa delas. |

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`RecordingEngine`](../03-modules/core-pipeline.md#recordingengine-sealed-partial-class) | `Channel<SessionInfo>` entre o laço de polling e o worker de transcrição; o espelho `_waiting` para o status. |
| [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | `RecoverUnfinished` (reconstrói a partir do disco), `RequeuePending` / `Enqueue` (produzem), `WorkerLoopAsync` (consome), `RetryLaterAsync` (produz mais tarde). |
| [`SessionStore`](../03-modules/core-pipeline.md#sessionstore) | O lado durável: `session.json` com `SessionStatus`. |
| [`RunCommand`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Uma `ConcurrentQueue<LogEntry>` aparada para as últimas 8 entradas, lida pelo publicador de status a cada segundo. |
| [`EngineHarness`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs) (testes) | Um `Channel<string>` de caminhos de transcrição: o evento `TranscriptWritten` produz, `NextTranscriptAsync` consome, para que um teste possa fazer `await` da próxima transcrição. |

## 🧪 Experimente

Salve como `queue.cs` numa pasta vazia e rode `dotnet run queue.cs` (o .NET 10 ou posterior roda programas de um
arquivo só). Um produtor rápido, um único consumidor lento e um desligamento limpo:

```csharp
using System.Threading.Channels;

var queue = Channel.CreateUnbounded<string>();

var consumer = Task.Run(async () =>
{
    await foreach (var meeting in queue.Reader.ReadAllAsync())
    {
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} start  {meeting}");
        await Task.Delay(1500);                      // "Whisper"
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} done   {meeting}");
    }
    Console.WriteLine("consumer: channel completed and empty, stopping");
});

foreach (var name in new[] { "meeting A", "meeting B", "meeting C" })
{
    queue.Writer.TryWrite(name);
    Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} queued {name} (producer did not wait)");
    await Task.Delay(300);
}

queue.Writer.TryComplete();
Console.WriteLine($"TryWrite after complete: {queue.Writer.TryWrite("late meeting")}");
await consumer;
```

Você vai ver as três linhas "queued" quase de uma vez, depois as reuniões processadas uma a uma, e depois
`TryWrite after complete: False` (exatamente o caso que o `Enqueue` trata desfazendo a sua entrada em `_waiting`).

## Para ir mais fundo

- 📚 [System.Threading.Channels (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/extensions/channels)
- 📚 [Channel&lt;T&gt; API reference](https://learn.microsoft.com/dotnet/api/system.threading.channels.channel-1)
- 📚 [Iterating with async enumerables (`await foreach`)](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream)
- 📚 [BlockingCollection overview](https://learn.microsoft.com/dotnet/standard/collections/thread-safe/blockingcollection-overview) (a abordagem mais antiga)
- Nesta wiki: [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md), [Core: pipeline](../03-modules/core-pipeline.md).

## Autoavaliação

1. Por que o channel do Earshot é sem limite em vez de limitado?
   <details><summary>Resposta</summary>O produtor é o laço de gravação em tempo real e nunca pode esperar, e há só
   alguns itens por dia, então a memória não é um risco.</details>

2. O Earshot trava com três reuniões no channel. Elas se perdem?
   <details><summary>Resposta</summary>Não. Cada uma foi salva como <code>Pending</code> no seu <code>session.json</code>
   antes de ser escrita no channel. O <code>RecoverUnfinished</code> as coloca na fila de novo na próxima partida.</details>

3. O que o `Writer.TryComplete()` muda para o consumidor?
   <details><summary>Resposta</summary>O <code>ReadAllAsync</code> continua devolvendo os itens que ainda estão no
   channel e depois termina em vez de esperar para sempre, então o <code>await foreach</code> sai e a task do worker
   se completa.</details>

4. Por que o Earshot mantém uma lista `_waiting` separada?
   <details><summary>Resposta</summary>Um <code>Channel&lt;T&gt;</code> não pode ser enumerado nem contado de fora; o
   status precisa da lista de reuniões esperando para o dashboard.</details>

5. Como ter um único consumidor ajuda com a GPU?
   <details><summary>Resposta</summary>Só uma transcrição da fila roda por vez, então só um modelo Whisper fica
   carregado para o trabalho da fila, sem nenhum lock explícito.</details>

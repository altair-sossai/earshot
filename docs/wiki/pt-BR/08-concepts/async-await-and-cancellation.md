# Async/await e cancelamento

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** `async`/`await` permite que um método espere por um trabalho lento (um timer, um arquivo, uma
> chamada de rede, outra tarefa) sem bloquear uma thread, e um `CancellationToken` permite que quem chamou peça para
> esse trabalho parar antes.

## O problema que resolve

Quase tudo o que o Earshot faz é *esperar*: pelo próximo tique de 2 segundos, pelo próximo segundo para gravar o
status, por uma hora até a próxima passada de retenção, pela saída de um processo filho, por uma resposta HTTP de um
modelo de linguagem. Se cada espera bloqueasse uma thread, o gravador precisaria de dezenas de threads sem fazer
nada, cada uma custando memória.

E cada uma dessas esperas precisa ser **interrompível**: quando você pressiona Ctrl+C, roda `earshot stop` ou
escolhe Exit no menu do ícone perto do relógio, todas precisam terminar rápido e em uma ordem segura, sem destruir
um arquivo WAV escrito pela metade.

## Analogia

> 💡 **Analogia.** Um cozinheiro coloca um bolo no forno e liga um timer. Ele não fica parado na frente do forno
> (bloqueando); vai picar legumes, e o timer o chama de volta (`await` + continuação). Quando o restaurante fecha,
> o gerente grita "parem!" (cancelar). Cada cozinheiro termina o corte que está fazendo, larga a faca com cuidado e
> vai embora (cancelamento cooperativo).
>
> Onde a analogia falha: o cozinheiro que volta ao forno pode ser *outro* cozinheiro (o código depois do `await`
> muitas vezes roda em outra thread). E um cozinheiro no meio de uma tarefa que não pode ser pausada (código nativo
> do Whisper) não vai ouvir o grito até terminar a tarefa.

## Como funciona

### Task

Uma `Task` representa um trabalho que termina depois; uma `Task<T>` também produz um valor. Uma task está
*concluída* (com um valor, com uma exceção ou cancelada) ou ainda não.

### async/await

```csharp
// LiveConfig.cs, ConfigReloader.RunAsync
public async Task RunAsync(TimeSpan interval, CancellationToken cancellationToken)
{
    try
    {
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            CheckNow();
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

O que acontece em tempo de execução:

```mermaid
sequenceDiagram
    participant C as "Quem chama (RunEngineAsync)"
    participant M as "Máquina de estados de RunAsync"
    participant T as "PeriodicTimer"
    participant P as "Pool de threads"
    C->>M: RunAsync(2 s, token)
    M->>T: WaitForNextTickAsync(token)
    T-->>M: ainda não concluída
    M-->>C: devolve uma Task (não concluída)
    Note over C: quem chama segue em frente: inicia o motor etc.
    T->>P: 2 s depois: tique
    P->>M: retoma depois do await
    M->>M: CheckNow(), repete o laço, await de novo
```

1. O método roda de forma **síncrona** até o primeiro `await` de algo que ainda não terminou.
2. Ali ele registra um "me chame de volta" naquela task e **devolve** uma `Task` não concluída para quem o chamou.
3. Quando a coisa aguardada termina, o resto do método roda — num programa de console, numa thread do pool.
4. Quando o método chega ao fim, a `Task` dele é concluída. Uma exceção lançada lá dentro fica guardada na task e é
   relançada para quem fizer `await` nela.

O compilador monta isso como uma classe de **máquina de estados**: as variáveis locais viram campos, cada `await`
vira um ponto de retomada numerado.

### Onde o código é retomado? SynchronizationContext

| Programa | Contexto | O código depois do `await` roda em |
|---|---|---|
| `earshot.exe` (console) | Nenhum | Qualquer thread do pool. |
| `earshot-app.exe` (WPF), com o `await` feito na thread de UI | `DispatcherSynchronizationContext` | De volta na thread de UI. |

É por isso que o app pode fazer `await` e depois mexer nos controles, enquanto o código da CLI nunca supõe que está
numa thread específica. O Earshot não usa `ConfigureAwait(false)` em lugar nenhum. Nos processos de console não há
contexto, então isso não mudaria nada; no app, retomar na thread de UI costuma ser o que os view-models querem.

### Cancelamento

```mermaid
flowchart LR
    CTS["CancellationTokenSource"] -->|".Token"| A["laço do motor"]
    CTS -->|".Token"| B["recarregador de configuração"]
    CTS -->|".Token"| C["laço de atualização"]
    CTS -->|".Token"| D["laço de retenção"]
    L["CTS vinculado + CancelAfter(30 min)"] --> H["hook: WaitForExitAsync"]
    CTS2["token de quem chama"] --> L
```

- **`CancellationTokenSource`** (CTS): é dono do botão de "cancelar": `Cancel()`, `CancelAsync()`,
  `CancelAfter(tempo)`.
- **`CancellationToken`**: a visão somente leitura entregue ao trabalho: `IsCancellationRequested`,
  `ThrowIfCancellationRequested()`, `Register(callback)`.
- **`OperationCanceledException`** (OCE): o que os métodos canceláveis lançam (`Task.Delay`, `WaitForNextTickAsync`,
  `ReadLineAsync`, `HttpClient`...). `TaskCanceledException` é uma subclasse.
- **Source vinculado** (linked source): `CancellationTokenSource.CreateLinkedTokenSource(token)` é cancelado quando o
  token externo é cancelado, ou quando ele próprio é cancelado (por exemplo, por `CancelAfter`).

O cancelamento é **cooperativo**. Nada é abortado. O código só é cancelado nos pontos em que ele verifica o token.

### Exemplo prático: um prazo para um processo filho

`SessionHook` roda o comando do usuário depois de uma reunião e espera por ele, mas não para sempre:

```csharp
// SessionHook.cs, RunAsync
using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
timeout.CancelAfter(Timeout); // TimeSpan.FromMinutes(30)
try
{
    await process.WaitForExitAsync(timeout.Token);
}
catch (OperationCanceledException)
{
    Log.Warning($"Session {session.Id}: OnSessionComplete is still running; no longer waiting for it.");
    return null;
}
```

Se o comando terminar em 3 s (*ilustrativo*), o `await` é concluído e o código de saída vai para o log. Se ele ainda
estiver rodando depois de 30 min, o source vinculado cancela a si mesmo, o `await` lança OCE e o Earshot para de
esperar. O comando em si **não** é encerrado: cancelar uma espera não cancela aquilo que se espera.

### Exemplo prático: parar significa "terminar o pedaço atual"

Quando o gravador para enquanto uma reunião está sendo transcrita:

1. `cts.Cancel()` (Ctrl+C, `earshot stop`, Exit no menu do ícone perto do relógio, atualização).
2. O `WaitForNextTickAsync(token)` do laço do motor lança OCE; `RunAsync` captura a exceção **só** se ela veio do
   nosso token:

   ```csharp
   // RecordingEngine.cs, RunAsync
   catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
   {
   }
   ```

3. O Whisper pode estar dentro de código nativo, transcrevendo um trecho de fala de no máximo 28 s. O Earshot passa
   o token para o `ProcessAsync` do Whisper.net e também o verifica por conta própria antes de cada trecho
   (`cancellationToken.ThrowIfCancellationRequested()` em `WhisperTranscriber.TranscribeRegionsAsync`). Seja lá o
   que a biblioteca nativa faça com o token no meio de um trecho, a próxima verificação lança a exceção, no máximo.
4. `SessionTranscriber` captura a OCE, devolve a sessão para *Pending*, devolve a tentativa (`Attempts--`), salva e
   relança a exceção para que quem chamou saiba que houve cancelamento.
5. O worker termina; a passada ao vivo é cancelada com `await _stop.CancelAsync()` e **aguardada** antes de o modelo
   dela ser liberado.

### Coisas que o Earshot faz de propósito

| Padrão | Exemplo | Por quê |
|---|---|---|
| `CancellationToken.None` | `_queue.Reader.ReadAllAsync(CancellationToken.None)` | O worker precisa esvaziar o canal mesmo enquanto está parando (em vez disso, ele pula os itens). |
| Filtro de exceção `when (token.IsCancellationRequested)` | `RecordingEngine.RunAsync`, `LiveTranscription.PassAsync` | Engolir só o *nosso* cancelamento; qualquer outra coisa é um erro de verdade. |
| Disparar e esquecer (fire-and-forget) `_ =` | `_ = RetryLaterAsync(session, cancellationToken);` `_ = SessionHook.RunAsync(...)` | Quem chama não pode esperar; esses métodos capturam as próprias exceções, então nenhuma se perde. |
| `Task.WhenAny(task, Task.Delay(...))` | `PublishStatusAsync`, o painel ao vivo | "Espere 1 s, ou menos se o motor terminar antes." |
| `await CancelAsync()` | `LiveTranscription.StopAsync`, o laço de atualização | Roda os callbacks do token sem bloquear a thread de quem chamou neles. |
| `InlineProgress<T>` em vez de `Progress<T>` | Fases da transcrição | `Progress<T>` posta cada relato no pool, então um "transcrevendo 100%" atrasado poderia chegar depois de "salvando". `InlineProgress` relata na thread que chama, em ordem. |
| Escopo de cancelamento por Ctrl+C | `CtrlCCancellation` | O Ctrl+C cancela os escopos abertos em vez de matar o processo; um escopo encerrado devolve a tecla (commit `5ad55f3`). |

### Armadilhas

> ⚠️ **Atenção.** `lock` e `await` não combinam: um `lock` pertence a uma thread, e depois do `await` você pode
> estar em outra. O compilador recusa `await` dentro de `lock`. O Earshot mantém seus blocos `lock (_gate)` curtos e
> síncronos, e usa um *arquivo* de lock (`details.lock`, `LocalModelTurn`) quando um método assíncrono precisa segurar um lock entre
> processos.

> ⚠️ **Atenção.** Métodos `async void` não podem ser aguardados e as exceções deles derrubam o processo. O Earshot
> usa `async void` só em handlers de evento do WPF, em que a assinatura é imposta (por exemplo,
> `AiView.SaveKey_Click`).

> ⚠️ **Atenção.** Bloquear numa task (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) numa thread de UI pode
> causar deadlock se a task precisar dessa thread para terminar. O Earshot só bloqueia onde é seguro:
> `FrontWindow.TryClaim` espera por um `TaskCompletionSource` concluído por uma thread *separada*, criado com
> `RunContinuationsAsynchronously`.

## Onde aparece no Earshot

| Classe | O que faz com async/cancelamento |
|---|---|
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | Cria o único `cts`, inicia cinco laços com o token dele e os aguarda em ordem. |
| [`CtrlCCancellation`](../03-modules/cli-program-and-commands.md) | Uma subclasse de CTS que o Ctrl+C cancela; os escopos se aninham. |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | Laço com `PeriodicTimer`, worker com `Channel`, nova tentativa com `Task.Delay(RetryDelay, _time, token)`. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | Em caso de OCE: volta para *Pending*, `Attempts--`, relança. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | CTS próprio `_stop`; `StopAsync` cancela e depois aguarda a passada. |
| [`SessionHook`](../03-modules/core-pipeline.md) | CTS vinculado com `CancelAfter(30 min)`. |
| [`LlamaServer`](../03-modules/core-details.md) | Chamadas `HttpClient` com o token de quem chama; um CTS de 10 s ao esperar o servidor sair. |
| [`DetailsGenerator`](../03-modules/core-details.md) | `await using` no arquivo de lock e no servidor; `Task.Delay(2 s, token)` entre tentativas. |
| [`ConfigReloader`](../03-modules/core-configuration.md) | `PeriodicTimer` a cada 2 s até ser cancelado. |
| [`McpServer`](../03-modules/core-output.md) | Laço de `ReadLineAsync(token)` sobre o stdin. |
| [`UpdateService`](../03-modules/core-updates.md) | Download assíncrono com o token; o laço de atualização cancela o gravador inteiro para reiniciar. |

## 🧪 Experimente

Salve como `app.cs` numa pasta vazia e rode `dotnet run app.cs`. Pressione Ctrl+C uma vez enquanto ele roda.

```csharp
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); Console.WriteLine("Ctrl+C: asking to stop..."); };

var loop = TickAsync(cts.Token);           // like the engine loop
var hook = WaitWithDeadlineAsync(cts.Token); // like SessionHook, with a 5-s deadline
await Task.WhenAll(loop, hook);
Console.WriteLine("Everything stopped cleanly.");

static async Task TickAsync(CancellationToken token)
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
    try
    {
        do
        {
            Console.WriteLine($"tick on thread {Environment.CurrentManagedThreadId}");
            Thread.Sleep(500); // a piece of work that ignores the token, like native Whisper
        }
        while (await timer.WaitForNextTickAsync(token));
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
        Console.WriteLine("loop: cancelled after finishing its current piece");
    }
}

static async Task WaitWithDeadlineAsync(CancellationToken token)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    try
    {
        await Task.Delay(Timeout.Infinite, timeout.Token); // a "child" that never ends
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine(token.IsCancellationRequested ? "wait: cancelled by Ctrl+C" : "wait: deadline passed, no longer waiting");
    }
}
```

Observe: o id da thread muda entre os tiques; depois de 5 s o prazo estoura sem Ctrl+C; depois do Ctrl+C o laço
termina seu "trabalho" de 500 ms antes de parar.

## Para ir mais fundo

- 📚 [Programação assíncrona com async e await](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/) — guia de C#.
- 📚 [Padrão assíncrono baseado em tarefas (TAP)](https://learn.microsoft.com/dotnet/standard/asynchronous-programming-patterns/task-based-asynchronous-pattern-tap).
- 📚 [Cancelamento em threads gerenciadas](https://learn.microsoft.com/dotnet/standard/threading/cancellation-in-managed-threads).
- 📚 [`PeriodicTimer`](https://learn.microsoft.com/dotnet/api/system.threading.periodictimer).
- 📚 [`System.Threading.Channels`](https://learn.microsoft.com/dotnet/core/extensions/channels).
- Nesta wiki: [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md),
  [Fila produtor-consumidor](producer-consumer-queue.md), [Processo e thread](process-and-thread.md).

## Autoavaliação

1. No gravador de console, em que thread roda o código depois de um `await`? E no app WPF, quando o `await` é feito
   a partir de um handler de botão?
   <details><summary>Resposta</summary>Console: qualquer thread do pool (não há contexto de sincronização). WPF: de
   volta na thread de UI, por meio do contexto de sincronização do dispatcher.</details>

2. Depois que `timeout.CancelAfter(30 min)` dispara em `SessionHook`, o comando do usuário continua rodando?
   <details><summary>Resposta</summary>Sim. Só a *espera* foi cancelada. O Earshot registra no log que não está mais
   esperando; o comando continua rodando.</details>

3. Por que `RunAsync` captura a OCE com `when (cancellationToken.IsCancellationRequested)`?
   <details><summary>Resposta</summary>Para engolir só o cancelamento que o Earshot pediu. Uma OCE vinda de outro
   lugar (digamos, um timeout interno) continuaria aparecendo como erro em vez de ficar escondida.</details>

4. Por que uma parada pode levar até alguns segundos enquanto o Whisper está trabalhando?
   <details><summary>Resposta</summary>O cancelamento é cooperativo. Nada aborta código nativo de fora; o token só
   é respeitado onde o código o verifica. O Earshot o verifica antes de cada trecho de fala (no máximo 28 s de
   áudio), então, no pior caso, o trecho em andamento termina primeiro.</details>

5. Por que o Earshot usa o seu próprio `InlineProgress<T>` em vez de `Progress<T>`?
   <details><summary>Resposta</summary>`Progress<T>` posta cada relato no pool de threads (num app de console), então
   os relatos podem chegar fora de ordem — um "transcrevendo 100%" atrasado depois de "salvando". `InlineProgress<T>`
   chama o handler na thread que relata, em ordem.</details>

6. O que há de errado com `lock (_gate) { await SaveAsync(); }`, e o que o Earshot faz no lugar?
   <details><summary>Resposta</summary>Não compila: depois do `await` o código pode ser retomado em outra thread, e
   um `lock` precisa ser liberado pela thread que o pegou. O Earshot mantém os locks curtos e síncronos e, para um
   lock assíncrono entre processos, segura um arquivo aberto com `FileShare.None`.</details>

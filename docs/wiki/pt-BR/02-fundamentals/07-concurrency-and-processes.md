# Concorrência e processos

[← Publicação .NET](06-dotnet-publishing.md) · [Fundamentos](01-digital-audio.md) · [Início](../README.md) · Próximo: [WPF e MVVM →](08-wpf-and-mvvm.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

O Earshot faz muitas coisas ao mesmo tempo. Ele confere o microfone a cada 2 segundos. Grava dois arquivos de áudio
enquanto o som chega. Transcreve uma reunião enquanto grava a próxima. Responde a um `earshot stop` vindo de outra
janela. Mostra um ícone perto do relógio, escuta um atalho de captura de tela e talvez rode um modelo de linguagem num
processo filho. Tudo isso acontece em um **processo**, com muitas **threads** e **tasks**, enquanto outros processos
do Earshot o observam.

Esta página ensina, do zero, as ferramentas que o .NET oferece para isso, e depois mostra exatamente onde e por que o
Earshot usa cada uma.

> 📖 **Do zero:** [Processo e thread](../08-concepts/process-and-thread.md),
> [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md),
> [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md),
> [Comunicação entre processos](../08-concepts/inter-process-communication.md) e
> [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md).

- [Parte 1: as ferramentas](#parte-1-as-ferramentas)
- [Parte 2: as threads do gravador](#parte-2-as-threads-do-gravador)
- [Parte 3: entre processos](#parte-3-entre-processos)
- [Parte 4: encerrando](#parte-4-encerrando)
- [E se...?](#e-se)
- [Testes](#testes)
- [Autoavaliação](#autoavaliação)

---

## Parte 1: as ferramentas

### Processos e threads

Um **processo** é um programa em execução. Ele tem a sua própria memória: um processo não consegue ler as variáveis
de outro. Uma **thread** é um caminho de execução dentro de um processo. Todas as threads de um processo compartilham
a memória dele, então podem ler e escrever os mesmos objetos. Esse compartilhamento é útil e é também a origem da
maioria dos bugs desta página.

O Windows decide qual thread roda em qual núcleo da CPU, e quando. Uma thread pode ser parada no meio de qualquer
linha e retomada depois. Você nunca sabe em que ordem duas threads rodam, a não ser que as faça entrar em acordo.

> 💡 **Analogia.** Um processo é uma cozinha; as threads são os cozinheiros nela. Os cozinheiros compartilham a
> geladeira (a memória). Dois cozinheiros pegando o último ovo no mesmo instante é uma *race condition* (condição de
> corrida). A analogia para de funcionar na velocidade: uma thread de verdade pode ser interrompida entre "olhar na
> geladeira" e "pegar o ovo", milhões de vezes por segundo.

Mais em [Processo e thread](../08-concepts/process-and-thread.md).

### O thread pool

Criar uma thread é caro (cerca de 1 MB de pilha e uma chamada ao kernel; número *ilustrativo*). Então o .NET mantém um
**thread pool** (pool de threads): um conjunto de threads de trabalho que ele reaproveita para tarefas curtas. Quando
você escreve `Task.Run(work)`, `work` roda numa thread do pool. Quando um timer dispara, ou um `await` é retomado, o
código normalmente continua numa thread do pool também.

O Earshot cria só algumas threads à mão, e cada uma tem um motivo (veja a [Parte 2](#parte-2-as-threads-do-gravador)).
Todo o resto roda no pool.

### Task e async/await

Uma `Task` é um objeto que diz "este trabalho vai terminar depois". Uma `Task<T>` também vai entregar um valor. Você
pode esperar uma task, combinar tasks ou anexar código para rodar quando ela terminar.

`async` e `await` permitem escrever código que espera sem bloquear uma thread:

```csharp
// RunCommand.cs, PublishStatusAsync (shortened)
while (!engineTask.IsCompleted)
{
    StatusFile.Write(snapshot());
    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

No `await`, o método volta para quem o chamou. Nenhuma thread fica parada esperando o segundo passar. Quando o delay
termina (ou o motor termina, o que vier primeiro: é isso que `Task.WhenAny` quer dizer), o resto do método roda,
normalmente numa thread do pool.

> ⚠️ **Atenção.** `async` não quer dizer "em outra thread". Um método `async` roda na thread de quem o chamou até o
> seu primeiro `await` de algo que ainda não terminou. Trabalho pesado de CPU (Whisper, diarização) precisa de
> `Task.Run` para sair da thread de quem chamou.

#### Por dentro: o que o compilador faz

O compilador C# transforma um método `async` numa pequena **máquina de estados**: uma classe com um campo para cada
variável local e um número para "onde estamos". Cada `await` vira "salvar o estado, registrar um callback na task,
retornar". O callback chama a máquina de estados de novo, que pula para o lugar salvo. É por isso que as variáveis
locais sobrevivem entre `await`s, e por que um `lock` não pode conter um `await` (o código depois do `await` pode
rodar em outra thread, e um `lock` pertence a uma thread).

### Timers

| Timer | Como dispara | Onde no Earshot |
|---|---|---|
| `PeriodicTimer` | Você faz `await timer.WaitForNextTickAsync(token)` num laço; um tick por vez, nunca sobrepostos. | O laço do motor (`RecordingEngine.MicActivityLoopAsync`, a cada `Trigger.PollSeconds`, 2 s), o modo contínuo (1 s), `ConfigReloader.RunAsync` (2 s). |
| `Task.Delay` | Uma task que se completa depois de um tempo. | Status a cada 1 s, retenção a cada hora, nova tentativa depois de `RetryDelay` (30 s), verificações de atualização. |
| `System.Threading.Timer` | Chama um método numa thread do pool a cada período; as chamadas *podem* se sobrepor. | O timer de preenchimento do `DualTrackRecorder` (a cada 2 s, completa a faixa do sistema até o relógio). |
| `DispatcherTimer` | Dispara na thread de UI do WPF. | O `StatusMonitor` do app (a cada 600 ms). |

`PeriodicTimer` é a escolha principal para laços porque um tick lento nunca se sobrepõe ao seguinte: se um tick leva
5 s, o timer só informa um tick logo em seguida e segue em frente. O `RecordingEngine` o cria com um `TimeProvider`,
para que os testes possam avançar o tempo sem esperar (veja [Testes](#testes)):

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... one tick: check the microphone, start/end sessions, sample the title, live transcription
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

O `do ... while` roda o primeiro tick imediatamente, depois espera o próximo.

### Cancelamento

O .NET para um trabalho **pedindo**, não à força. Um `CancellationTokenSource` (CTS) é o lado que pede; o `Token` dele
é passado para o trabalho. O trabalho confere o token, ou o passa para métodos que o conferem. Quando cancelados, esses
métodos lançam `OperationCanceledException`.

```mermaid
flowchart LR
    CTS["CancellationTokenSource (cts)"] -- ".Token" --> T1["engine.RunAsync(token)"]
    CTS -- ".Token" --> T2["ReloadLoop(token)"]
    CTS -- ".Token" --> T3["RetentionLoop(token)"]
    X["Ctrl+C / evento de parada / Exit no ícone / atualização"] -- "cts.Cancel()" --> CTS
```

Quatro padrões aparecem no Earshot:

1. **Uma fonte, muitos ouvintes.** O `RunEngineAsync` cria um `cts` e passa `cts.Token` para o motor, para o
   recarregador da configuração, para o laço de atualização e para o laço de retenção. Um `Cancel()` para todos.
2. **Fonte ligada com prazo.** O `SessionHook` espera um comando do usuário por no máximo 30 minutos:

   ```csharp
   // SessionHook.cs, RunAsync
   using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
   timeout.CancelAfter(Timeout); // 30 minutes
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

   A fonte ligada é cancelada quando o token de fora é cancelado **ou** quando o seu próprio prazo passa.
3. **Filtros de exceção.** `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)`
   engole a exceção só quando *nós* pedimos para parar. Um cancelamento vindo de outro lugar continua aparecendo como
   erro.
4. **`CancellationToken.None` de propósito.** Alguns trabalhos *não* podem parar quando pedido. O worker lê a fila com
   `ReadAllAsync(CancellationToken.None)`, para esvaziar a fila mesmo durante a parada (veja
   [o worker](#a-fila-e-o-seu-worker)).

> ⚠️ **Atenção.** O cancelamento é cooperativo. Nada aborta código nativo (whisper.cpp, sherpa-onnx) de fora. O
> Earshot confere o token antes de cada pedaço do Whisper e de cada janela de diarização (e o passa ao Whisper.net),
> então no pior caso uma parada espera o pedaço em andamento terminar. Uma janela de diarização, depois de iniciada,
> sempre vai até o fim.

Mais em [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md).

### Compartilhando dados entre threads

Quando duas threads mexem no mesmo objeto e pelo menos uma escreve, você precisa de uma regra. Estas são as
ferramentas, da mais simples em diante:

| Ferramenta | O que ela garante | Onde no Earshot |
|---|---|---|
| `lock (obj) { ... }` com `System.Threading.Lock` | Uma thread por vez dentro do bloco. As outras esperam. | `RecordingEngine._gate`, `DualTrackRecorder._gate` e o `_sync` de cada captura, `Log.Gate`, `CtrlCCancellation.Gate`. |
| Campo `volatile` | Toda leitura vê a última escrita (sem cópia em cache). Sem ler-modificar-escrever atômico. | `_stopping` em cada captura do `DualTrackRecorder`. |
| `ConcurrentQueue<T>`, `ConcurrentDictionary<K,V>` | Coleções seguras para usar a partir de muitas threads sem lock. | As últimas 8 entradas do log para o status (`RunCommand._events`); os gates da diarização. |
| `SemaphoreSlim(1, 1)` | Como um lock, mas não preso a uma thread, e tem `WaitAsync`. | Uma diarização de uma faixa por vez (`SpeakerDiarizer.Gates`). |
| `ManualResetEventSlim` | Uma flag que as threads podem esperar até alguém ligá-la. | `StaMessageLoop._ready`, o sinal de parada do `FrontWindow`, `stopped` em `RunEngineAsync`. |
| `TaskCompletionSource<T>` | Uma task que você completa à mão, de qualquer thread. | `FrontWindow.TryClaim` espera a sua thread dona dizer "conseguiu" ou "não conseguiu". |
| `Channel<T>` | Uma fila assíncrona: quem escreve acrescenta, um leitor aguarda o próximo item. | A fila de transcrição (`RecordingEngine._queue`). |
| Troca de referência | Substituir um objeto inteiro de uma vez; os leitores veem o antigo ou o novo, nunca a metade. | `LiveConfig.Apply` troca seções inteiras das opções. |

`System.Threading.Lock` é o tipo de lock dedicado acrescentado no .NET 9. `lock (_gate)` sobre ele funciona como o
`lock (object)` clássico, mas o compilador usa a API mais rápida `Lock.EnterScope()`. O Earshot o usa em todo lugar em
vez de fazer lock num `object` simples.

#### Por dentro: por que um lock é necessário para "só ler"

`RecordingEngine.Status` monta uma fotografia a partir de `_current`, `_recorder`, `_transcribingSession`, `_phase` e
outros. A thread do worker muda `_transcribingSession` e `_phase` enquanto a thread do status os lê. Sem o lock, o
status poderia mostrar a fase de uma reunião com o id de outra. A regra no motor é simples: **todo campo em que mais
de uma thread mexe é lido e escrito sob `_gate`**, e o lock é mantido só por poucas linhas, nunca em volta de trabalho
lento (transcrição, I/O de disco do áudio).

### Entre processos

Locks e tasks vivem dentro de um processo. Para coordenar *processos*, você precisa de objetos que o kernel do Windows
mantém e que qualquer processo pode encontrar pelo **nome**:

| Objeto do kernel | O que faz | Uso no Earshot |
|---|---|---|
| **Mutex** nomeado | Um lock com nome. O Windows o libera se o dono morrer (o próximo dono recebe um aviso de "abandonado"). | `Local\Earshot.Run`: "há um gravador rodando". `Local\Earshot.Dashboard`: "há uma janela do Earshot aberta". `Local\Earshot.Tasks`: um escritor de arquivo de tarefas por vez (gravador e app). |
| **Evento** nomeado | Um sinal com nome. `Set()` num processo acorda quem espera em outro. | `Local\Earshot.Stop`, `.Retry`, `.Pause`, `.Skip`; `Local\Earshot.Dashboard.Show`, `.Close`. |
| **Arquivo** aberto com `FileShare.None` | Ninguém mais consegue abri-lo enquanto você o segura; o Windows o fecha quando o processo morre. | `details.lock`: um modelo de linguagem local por vez na máquina (detalhes da reunião, leitura final da detecção de tarefas). |
| **Job object** | Um grupo de processos; com "kill on job close" eles morrem quando o último handle do job é fechado. | `ChildProcessJob`: o `llama-server.exe` morre junto com o Earshot. |

Mais em [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md), [Job objects](../08-concepts/job-objects.md)
e [Comunicação entre processos](../08-concepts/inter-process-communication.md).

---

## Parte 2: as threads do gravador

O gravador é o processo iniciado por `earshot run --background` (veja
[Arquitetura › Modelo de processos](../01-overview/02-architecture.md#modelo-de-processos)). Aqui está tudo o que roda nele
ao mesmo tempo durante uma reunião:

```mermaid
flowchart TB
    subgraph REC["earshot.exe (gravador)"]
        MAIN["Thread principal: aguarda engineTask, depois sai"]
        subgraph POOL["Thread pool"]
            LOOP["Laço do motor: PeriodicTimer 2 s"]
            WORKER["Worker: transcreve a fila"]
            LIVE["Passada ao vivo: Task.Run"]
            TASKS["Verificação de tarefas: Task.Run (detecção de tarefas)"]
            STATUS["Escritor do status: a cada 1 s"]
            RELOAD["Recarregador da configuração: a cada 2 s"]
            UPD["Laço de atualização / laço de retenção"]
            WAITS["Esperas por eventos nomeados"]
        end
        TRAY["Thread STA 'Earshot tray'"]
        SHOT["Thread STA 'Earshot screenshots'"]
        KEY["Thread STA 'Earshot task' (Shift+Win+K)"]
        CAP["Threads de captura WASAPI (microfone, loopback)"]
        NATIVE["Threads nativas: whisper.cpp, sherpa-onnx"]
    end
```

| Thread | Criada por | O que faz |
|---|---|---|
| Thread principal | Windows | Roda o `Program.cs`, depois o `RunEngineAsync`, que inicia as tasks e as aguarda. |
| Pool: laço do motor | `engine.RunAsync(cts.Token)` | Um tick a cada `Trigger.PollSeconds`; nunca se sobrepõe a si mesmo. |
| Pool: worker | `Task.Run(() => WorkerLoopAsync(...))` | Pega as reuniões da fila uma por vez. |
| Pool: passada ao vivo | `LiveTranscription.TryStartPass` → `Task.Run(() => PassAsync(...))` | Transcreve a reunião sendo gravada a cada 2 min (a cada 15 s com a detecção de tarefas ligada). |
| Pool: verificação de tarefas | `TaskDetector.OnLivePass` → `Task.Run(() => DetectLiveAsync(meeting))` | Só com a detecção de tarefas ligada: pergunta ao modelo de linguagem sobre as falas recém-transcritas, uma verificação por vez por reunião. |
| Pool: status, recarga, atualização, retenção | `RunEngineAsync` | Laços que fazem `await` em timers. |
| Pool: esperas por eventos | `ThreadPool.RegisterWaitForSingleObject` | Chama `cts.Cancel()`, `engine.RetryFailed()`, `engine.ApplySavedPause()` ou `engine.DiscardCurrent()` quando outro processo liga um evento. |
| "Earshot tray" (STA) | `TrayIcon` através do `StaMessageLoop` | Message loop do Windows Forms para o ícone, o menu dele e os balões. |
| "Earshot screenshots" (STA) | `ScreenshotHotkey` através do `StaMessageLoop` | Message loop que recebe a mensagem do atalho global. |
| "Earshot task" (STA) | `GlobalHotkey` através do `StaMessageLoop`, só enquanto a detecção de tarefas está ligada | Recebe o atalho "tem uma tarefa aqui" (`TaskDetection.Hotkey`) e chama `TaskDetector.MarkHere`. |
| Threads de captura WASAPI | `WasapiCapture` / `WasapiLoopbackCapture` do NAudio | Entregam buffers de áudio (`DataAvailable`) a cada 100 ms. |
| Threads nativas de inferência | whisper.cpp, sherpa-onnx | Calculam na CPU ou na GPU; a quantidade delas vem das configurações e de `SherpaThreads.For`. |

### O estado compartilhado do motor e o `_gate`

O `RecordingEngine` guarda o estado do gravador inteiro: a sessão atual, o gravador, a transcrição ao vivo, a lista de
espera, a lista de falhas, o último erro, a fase da transcrição. Quatro tipos de thread mexem nele: o laço, o worker, o
escritor do status (através de `Status`) e os callbacks de eventos (`DiscardCurrent`, `RetryFailed`, `Pause`). Todos
eles pegam o `_gate`:

```csharp
// RecordingEngine.cs
private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
private readonly Lock _gate = new();
```

```csharp
// RecordingEngine.Queue.cs, BeginTranscribing
lock (_gate)
{
    _transcribingSession = session;
    _phase = null;
    _phaseStartedAt = _time.GetUtcNow();
}
```

O lock é curto. O trabalho lento acontece fora dele: `TranscribeWhileRecording` decide sob o lock se uma passada ao
vivo deve começar, mas a passada em si roda em `Task.Run`.

### A fila e o seu worker

A fila é um clássico **produtor-consumidor** (veja
[Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md)). O laço do motor produz (uma reunião termina →
`Enqueue`); um worker consome.

```csharp
// RecordingEngine.Queue.cs
private void Enqueue(SessionInfo session)
{
    lock (_gate)
    {
        _waiting.Add(session);
    }

    if (!_queue.Writer.TryWrite(session))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }
    }
}
```

Por que uma lista `_waiting` ao lado do channel? Um `Channel` não pode ser listado. O status precisa mostrar quais
reuniões estão esperando, e o `IsBusy` precisa saber se há alguma. Então o motor mantém a sua própria lista, sob
`_gate`, em sincronia com o channel. O `TryWrite` só falha depois que o writer foi completado (o Earshot está parando);
aí a reunião fica *Pending* no disco e a próxima inicialização a retoma.

O consumidor:

```csharp
// RecordingEngine.Queue.cs
private async Task WorkerLoopAsync(CancellationToken cancellationToken)
{
    await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            continue; // stays Pending on disk; resumed on next start
        }

        var written = await TranscribeQueuedAsync(session, cancellationToken);
        if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
        {
            await WriteDetailsAsync(written, cancellationToken);
        }
    }
}
```

Linha por linha:

- `ReadAllAsync(CancellationToken.None)`: o laço só termina quando o channel está **completado** e vazio, não quando o
  token é cancelado. É assim que a parada esvazia a fila de forma limpa.
- `_waiting.Remove`: a reunião não está mais "esperando" — está sendo tratada (ou pulada).
- `if (cancellationToken.IsCancellationRequested) continue;`: durante a parada, as reuniões restantes não são
  transcritas. O `session.json` delas já diz *Pending*, então nada se perde.
- Uma reunião por vez, depois os detalhes dela: dois modelos Whisper (ou um modelo Whisper e um modelo de linguagem)
  não caberiam juntos na maioria das GPUs.

> ⚠️ **Atenção.** O comentário acima de `Task.Run(() => WorkerLoopAsync(cancellationToken), ...)` em `RunAsync` diz que
> o worker "gets its own token that is cancelled only after recording is finalized" (recebe o seu próprio token, que
> só é cancelado depois que a gravação é finalizada). No código, o worker recebe o **mesmo** token do laço. O que
> realmente o mantém vivo durante a parada é o `ReadAllAsync(CancellationToken.None)` e a ordem em que o channel é
> completado. Confie no código, não nesse comentário.

### Tentar de novo depois: fire-and-forget com um token

Quando uma transcrição falha e ainda restam tentativas, o motor espera 30 s e coloca a reunião na fila de novo:

```csharp
// RecordingEngine.Queue.cs
private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
{
    try
    {
        await Task.Delay(RetryDelay, _time, cancellationToken);
        Enqueue(session);
    }
    catch (OperationCanceledException)
    {
        // ...
    }
}
```

Ele é iniciado como `_ = RetryLaterAsync(session, cancellationToken);`. O `_ =` descarta a task de propósito ("fire
and forget", dispare e esqueça). Isso é seguro aqui porque o método captura as suas próprias exceções. Uma task
fire-and-forget que lança exceção perderia a exceção em silêncio.

### Transcrição ao vivo: uma passada por vez

```csharp
// LiveTranscription.cs
public bool TryStartPass(TimeSpan recorded, TimeSpan? margin = null, bool diarize = true)
{
    if (!_pass.IsCompleted || _stop.IsCancellationRequested || _failures >= MaxFailures)
    {
        return false;
    }

    LastPass = recorded;
    if (diarize)
    {
        LastDiarization = recorded;
    }

    var live = margin ?? PcmTrackReader.LiveMargin;
    _pass = Task.Run(() => PassAsync(live, diarize));
    return true;
}
```

O campo `_pass` lembra a task em execução. `!_pass.IsCompleted` quer dizer "uma passada ainda está rodando: não
comece uma segunda". Ele começa como `Task.CompletedTask`, então a primeira chamada passa. Essa conferência roda sob o
`_gate` do motor (a partir de `TranscribeWhileRecording`), então dois ticks não conseguem ver ambos "completed" e
iniciar duas passadas.

Para pará-la:

```csharp
// LiveTranscription.cs, StopAsync (shortened)
await _stop.CancelAsync();
try
{
    await _pass;
}
catch (Exception ex)
{
    Log.Debug($"Live transcription of {session.Id} ended with: {ex.Message}");
}

_transcriber?.Dispose();
```

Cancelar, **depois esperar** a task perceber, **depois** liberar o modelo. Liberar um modelo Whisper enquanto uma
passada ainda o usa quebraria no código nativo. A diarização de uma janela não pode ser cancelada (é uma chamada
nativa só); o modelo dela é liberado depois, num `ContinueWith` sobre `_diarizing`.

Por que `StopLive` antes de cada transcrição da fila? O `TranscribeQueuedAsync` chama `await StopLive()` primeiro:
"one model at a time" (um modelo por vez). A passada ao vivo é retomada num tick posterior, quando a fila está vazia.

### Detecção de tarefas: ao lado do motor, nunca aguardada

Com a detecção de tarefas ligada, o motor tem um *companheiro* (`RecordingEngine.Companion`, um `TaskDetector`; veja
[Core: pipeline](../03-modules/core-pipeline.md#o-companheiro-companion-meetingcompanioncs) e
[Core: detecção de tarefas](../03-modules/core-task-detection.md)). Três regras impedem que ele deixe a gravação lenta
ou a quebre:

- **O motor nunca espera por ele.** No fim de uma passada, a `LiveTranscription` o chama na thread da passada, e o
  `OnLivePass` só inicia uma task e retorna. Depois de uma transcrição, o worker inicia
  `_ = TellTranscribedAsync(...)` e segue com a fila (o mesmo padrão fire-and-forget do `RetryLaterAsync`: o método
  captura as suas próprias exceções).
- **O que ele lançar só vai para o log**: o `CompanionPace` volta ao ritmo do próprio motor, e `TellRecordingEnded`,
  `LiveTranscription.Notify` e `TellTranscribedAsync` capturam e registram no log.
- **Uma verificação por vez por reunião.** O detector guarda, por reunião, a verificação em andamento (`Running`) e
  uma flag `Pending`, sob o seu próprio `_gate` (um `Lock`):

```csharp
// TaskDetector.cs, OnLivePass (shortened)
lock (_gate)
{
    meeting.Latest = transcript;
    if (!meeting.Running.IsCompleted)
    {
        meeting.Pending = true;   // the check under way reads the latest lines again when it ends
        return;
    }

    meeting.Running = Task.Run(() => DetectLiveAsync(meeting));
}
```

O `DetectLiveAsync` repete enquanto `Pending` tiver sido marcado durante a sua verificação, sempre sobre
`meeting.Latest`: as passadas que terminam durante uma resposta lenta não entram numa fila uma a uma; só a
transcrição mais nova é lida. O fim da reunião também é encadeado depois de `Running`: o `OnRecordingEnded` para o
modelo com `Running.ContinueWith(...)`, e o `OnTranscribedAsync` aguarda `Running` antes da leitura final, então duas
verificações da mesma reunião nunca se sobrepõem. Com o modelo local, a leitura final ainda espera a vez da máquina
([abaixo](#um-modelo-de-linguagem-por-vez-um-arquivo-de-lock)).

#### Por dentro: orçamento de CPU durante a gravação

A diarização ao vivo roda ao lado de uma chamada. `SherpaThreads.For(background: true)` dá a ela um quarto dos
processadores (no máximo 4) em vez da metade (no máximo 8), "so the call keeps its CPU" (para a chamada manter a sua
CPU):

```csharp
// SherpaThreads.cs
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

### Os gates por arquivo do diarizador

A passada ao vivo e a transcrição final podem ambas diarizar o mesmo `others.wav`, e elas compartilham um arquivo de
cache (`others.wav.diarization.json`). Dois escritores de um mesmo cache o corromperiam. Então cada caminho de faixa
recebe um `SemaphoreSlim`:

```csharp
// SpeakerDiarizer.cs
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

// ... in Prediarize (the live, window-by-window diarization)
var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
{
    cancellationToken.ThrowIfCancellationRequested();
    gate.Wait(cancellationToken);
    try
    {
        var cache = DiarizationCache.Load(wavPath, CacheKey());
        // ... diarize the window if the cache does not have it, then save
    }
    finally
    {
        gate.Release();
    }
    // ...
}
```

- `ConcurrentDictionary.GetOrAdd` dá o mesmo semáforo a todos que pedem pelo mesmo caminho completo.
- `SemaphoreSlim(1, 1)` = um dono por vez.
- `Wait` (não `WaitAsync`): este código é trabalho síncrono de CPU numa thread do pool, então bloquear é aceitável.
- `try/finally` libera o gate mesmo que a diarização lance exceção.
- O gate é pego **por janela** (10 min de áudio), não pela faixa inteira, então a diarização final pode se encaixar
  entre duas janelas ao vivo.

Por que não `lock`? Um `lock` também funcionaria para código síncrono. `SemaphoreSlim.Wait(token)` acrescenta o que
falta ao lock: a espera pode ser cancelada.

### Por dentro da captura de áudio

O NAudio dispara `DataAvailable` e `RecordingStopped` na **sua própria thread de captura**. O `DualTrackRecorder` não
pode fazer trabalho lento ali, nem fazer dispose da captura ali (o dispose espera justamente essa thread: um deadlock).
O código diz isso:

```csharp
// DualTrackRecorder.cs, CaptureTrack
// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

O `HandleStopped` pega o lock `_sync` da faixa, confere `_stopping` e se `sender` ainda é a captura atual (uma troca de
dispositivo pode já tê-la substituído), depois faz o dispose e agenda um reinício 1 s depois, de novo com `Task.Run`.
Um `RestartBudget` permite 20 reinícios seguidos; um minuto de captura estável o zera.

`_stopping` é `volatile` para que uma thread de captura veja o `Stop()` na hora, mesmo fora do lock. Uma troca de
dispositivo (`SwitchMicrophone`, `SwitchOutput`) também usa `Task.Run(() => mic.SwitchTo(id))` (ou `system.SwitchTo`),
porque é chamada sob o `_gate` do gravador pelo laço do motor, e trocar leva tempo.

### Configuração ao vivo: uma troca de referência

A configuração pode mudar enquanto o gravador roda (`earshot config set`, o app, uma edição à mão). O
`ConfigReloader.RunAsync` confere o arquivo a cada 2 s numa thread do pool, enquanto outras threads leem as opções. Não
há lock nas opções. Em vez disso, o `LiveConfig.Apply` substitui **seções inteiras**:

```csharp
// LiveConfig.cs, Apply
current.Model = fresh.Model;
current.Transcription = fresh.Transcription;
current.Trigger = fresh.Trigger;
current.Audio = fresh.Audio;
current.Output = fresh.Output;
current.Retention = fresh.Retention;
current.Details = fresh.Details;
```

Escrever uma referência no .NET é atômico: um leitor recebe o objeto `TriggerOptions` antigo ou o novo, nunca uma
mistura. Código que precisa que vários valores de uma seção estejam de acordo lê a seção **uma vez** para uma variável
local e depois usa a local. O laço do motor faz isso e percebe uma recarga pela identidade:

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

As configurações sobre as quais os laços *são construídos* (o intervalo de verificação, o modo, `Screenshots.*`,
`Updates.*`...) só valem depois de reiniciar: mudá-las ao vivo significaria reconstruir o timer ou a thread. Veja
[Configuração](../03-modules/core-configuration.md).

### Threads STA para o ícone perto do relógio e o atalho

O Windows Forms (o ícone perto do relógio) e as mensagens de janela (o atalho global) precisam de uma thread num
**single-threaded apartment** (STA) que rode um **message loop**. Programas de console começam em MTA, e a thread
principal está ocupada aguardando o motor. Então o `StaMessageLoop` cria uma thread dedicada:

```csharp
// StaMessageLoop.cs
public StaMessageLoop(string name, ThreadStart body)
{
    _thread = new Thread(body) { IsBackground = true, Name = name };
    _thread.SetApartmentState(ApartmentState.STA);
}

public void Start()
{
    _thread.Start();
    _ready.Wait(TimeSpan.FromSeconds(10));
}

public void Run()
{
    _context = new ApplicationContext();
    _ready.Set();
    Application.Run(_context);
}
```

- `IsBackground = true`: a thread não mantém o processo vivo quando a thread principal termina.
- `SetApartmentState(ApartmentState.STA)` precisa ser chamado **antes** do `Start`.
- `_ready` (`ManualResetEventSlim`) faz o `Start` esperar até o laço realmente estar rodando (no máximo 10 s), para que
  quem chamou possa usar o `Invoker` logo em seguida.
- O `Dispose` pede ao laço para sair **na sua própria thread** (`invoker.Invoke(context.ExitThread)`) e faz join da
  thread por no máximo 3 s.

O ícone perto do relógio e o atalho de captura de tela têm cada um o seu `StaMessageLoop`: duas threads, uma classe. (A
mensagem do commit `6bd4874` diz que eles "share one message loop thread" (compartilham uma thread de message loop); o
código tem duas instâncias.) Mais em [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md) e
[CLI: segundo plano e ícone perto do relógio](../03-modules/cli-background-and-tray.md).

---

## Parte 3: entre processos

### Um gravador: um mutex como marca de presença

```csharp
// EngineControl.cs
public static bool TryAcquire()
{
    _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
    if (!createdNew)
    {
        _mutex.Dispose();
        _mutex = null;
    }

    return createdNew;
}

public static bool IsRunningElsewhere()
{
    if (_mutex is not null)
    {
        return false;
    }

    if (!Mutex.TryOpenExisting(LockName, out var existing))
    {
        return false;
    }

    existing.Dispose();
    return true;
}
```

O Earshot não usa este mutex para *esperar*. Ele usa a **existência** dele:

- O gravador cria `Local\Earshot.Run` (`LockName`). Se `createdNew` for false, outro já o tem: sai com código 1.
- Qualquer outro processo pergunta "ele existe?" com `TryOpenExisting`. O nome existe enquanto pelo menos um handle
  estiver aberto, e o Windows fecha o handle do gravador quando ele sai, mesmo que ele quebre.

O `Release` chama `ReleaseMutex()` dentro de `try/catch (ApplicationException)`. Um mutex pertence à **thread** que o
pegou. O `TryAcquire` roda antes de um `await`, e o `Release` roda no `finally` do `Program.cs`, depois de muitos
`await`s, na thread que tiver retomado. `ReleaseMutex` a partir de outra thread lança `ApplicationException`; o código
a ignora porque o `Dispose` seguinte fecha o handle, e só isso já faz o nome desaparecer.

> ⚠️ **Atenção.** Como o nome existe enquanto *qualquer* handle estiver aberto, um processo que só está *sondando*
> (`IsRunningElsewhere` abre um handle por um instante) também o mantém vivo por aquele instante. Um gravador que
> inicie exatamente nesse momento recebe `createdNew = false`. Isso é muito raro; fica registrado como ponto de
> atenção.

### Sinais: eventos nomeados auto-reset

```csharp
// EngineControl.cs
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}

private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        handle.Set();
    }

    return true;
}
```

- O **gravador** cria cada evento e registra uma espera no thread pool. `RegisterWaitForSingleObject` não bloqueia uma
  thread por evento: o pool agrupa as esperas e chama o `callback` numa thread do pool quando o evento é ligado.
- **Auto-reset**: um `Set()` acorda uma espera, depois o evento se desliga sozinho. Pronto para o próximo sinal.
- `executeOnlyOnce: true` para o Stop (parar duas vezes não faz sentido), `false` para Retry, Pause e Skip.
- Um **controlador** (`earshot stop`, o `EngineClient` do app, `earshot retry`...) abre o evento pelo nome e o liga.
  `TryOpenExisting` devolvendo false quer dizer que nenhum gravador está escutando.

Um evento não carrega dados. Quando o gravador precisa de dados (pausar até *quando*?), o controlador primeiro os
escreve num arquivo (`pause.json`) e depois liga o evento para dizer "releia". O status vai no sentido contrário,
através do `status.json`, escrito de forma atômica a cada segundo. Veja
[Comunicação entre processos](../08-concepts/inter-process-communication.md).

```mermaid
sequenceDiagram
    participant C as "earshot stop"
    participant K as "kernel do Windows"
    participant R as "Gravador (thread do pool)"
    C->>K: TryOpenExisting("Local\Earshot.Stop")
    C->>K: Set()
    K-->>R: espera satisfeita
    R->>R: Log "Stop requested." e depois cts.Cancel()
    loop a cada 250 ms, até 15 s
        C->>K: TryOpenExisting("Local\Earshot.Run")?
    end
    Note over R: sequência de encerramento (Parte 4)
    R->>K: handle fechado, nome some
    C->>C: "Earshot stopped."
```

O `StopCommand` consulta `IsRunningElsewhere()` a cada 250 ms por no máximo 15 s, depois informa o resultado.

### Uma janela: um mutex que precisa de posse de verdade

O `FrontWindow` (o app ou o painel no terminal: só um pode estar aberto) usa um mutex de outro jeito. Aqui ele precisa
**esperar** que uma janela que está fechando passe a vez, então precisa de posse de verdade. E a posse pertence a uma
thread, enquanto o código de UI pula de thread em thread. A solução: uma thread dedicada segura o mutex durante toda a
vida da janela.

```csharp
// FrontWindow.cs, Hold (shortened)
using var mutex = new Mutex(initiallyOwned: false, Name);
try
{
    if (!mutex.WaitOne(wait))
    {
        claimed.SetResult(false);
        return;
    }
}
catch (AbandonedMutexException)
{
    // The previous window was closed abruptly (or handed over and exited): the role is ours.
}

using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
// ... close event when the caller can be asked to close
claimed.SetResult(true);
WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
int signaled;
while ((signaled = WaitHandle.WaitAny(handles)) != 0)
{
    if (signaled == 1)
    {
        bringToFront();
    }
    else
    {
        onCloseRequested!();
    }
}

mutex.ReleaseMutex();
```

- `AbandonedMutexException` não é uma falha aqui: o dono anterior morreu sem liberar, e o Windows nos entrega o mutex
  **com** essa exceção.
- `TaskCompletionSource<bool> claimed` permite ao `TryClaim` (na thread de UI) esperar a resposta da thread dona. Ele é
  criado com `RunContinuationsAsynchronously`, para que o código que o espera não rode embutido na thread dona.
- `WaitHandle.WaitAny` dorme até um de vários handles ser ligado, e devolve o índice dele. O índice 0 é o evento local
  `stop` (a janela está fechando): o laço termina e a mesma thread libera o mutex.

Mais em [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md).

### Um modelo de linguagem por vez: um arquivo de lock

O `DetailsGenerator` pode rodar no gravador (depois de uma reunião) e no `earshot details run` ou no app ao mesmo
tempo, e a detecção de tarefas lê o fim de uma reunião enquanto os detalhes dela são escritos. Dois modelos de
linguagem ao mesmo tempo não caberiam na memória. Um mutex nomeado funcionaria, mas a posse por thread entra em
conflito com código `async`. Um arquivo não liga para threads:

```csharp
// LocalModelTurn.cs
public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
{
    var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
    Directory.CreateDirectory(EarshotPaths.LocalDir);
    while (true)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
```

`FileShare.None` faz qualquer outra abertura falhar enquanto o seguramos. `DeleteOnClose` remove o arquivo quando o
fechamos, ou quando o Windows o fecha porque o processo morreu. Quem chama só recebe um `IAsyncDisposable` (o
`FileStream`) e o segura com `await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);`
(`DetailsGenerator.DescribeAllAsync`).

O modelo local da detecção de tarefas pega este lock **só para a leitura final**: o `TaskDetector.OnTranscribedAsync`,
quando `TaskModels.IsLocal(options)`, pega a vez antes do `DetectFinalAsync` e a devolve no `finally`, depois que o
modelo parou. No gravador essa leitura roda ao lado da fila (`_ = TellTranscribedAsync(...)`) enquanto o worker
escreve os detalhes da mesma reunião; a regra de compartilhamento vale para todo handle, então os dois esperam um pelo
outro dentro de um mesmo processo também. As verificações ao vivo durante a reunião nunca o pegam: segurar a vez
durante a reunião inteira faria os detalhes da reunião anterior esperarem, e a fila de transcrição atrás deles
([Modelos de linguagem](05-language-models-local-and-api.md#o-ciclo-de-vida-que-o-earshot-dá-ao-llama-server)).

### Arquivos de tarefas: um mutex nomeado compartilhado pelo gravador e pelo app

O arquivo de tarefas de uma reunião (`tasks.json` na pasta da gravação, depois `<transcrição>.tasks.json`) tem dois
escritores em dois processos: o gravador acrescenta tarefas e move o arquivo para o lado da transcrição; o app marca
uma tarefa como enviada, descartada, ou pausa a detecção para a reunião. Cada um lê o arquivo, o muda e o escreve
inteiro; dois ao mesmo tempo perderiam uma das mudanças. Por isso toda escrita passa pelo `TaskStore.Locked`:

```csharp
// TaskFile.cs
private static T Locked<T>(Func<T> action)
{
    using var mutex = new Mutex(false, EarshotPaths.KernelObjectName("Tasks"));
    bool owned;
    try
    {
        owned = mutex.WaitOne(TimeSpan.FromSeconds(30));
    }
    catch (AbandonedMutexException)
    {
        owned = true; // the other process died while writing: the file is whole anyway (written aside first)
    }

    if (!owned)
    {
        // Never write without the lock: the other writer's change would be lost. Callers handle IOException.
        throw new IOException("The task files are busy: another Earshot process did not let go of them.");
    }

    try
    {
        return action();
    }
    finally
    {
        mutex.ReleaseMutex();
    }
}
```

- Aqui um mutex nomeado é a ferramenta certa, ao contrário do `details.lock`: o código lá dentro é **síncrono**
  (ler, mudar, `SafeFile.WriteAllTextAtomic`), então a mesma thread o pega e o libera.
- Ele espera no máximo 30 s e **nunca escreve sem ele**: em vez disso, uma `IOException`, que quem chama trata (o
  detector a registra no log e mantém a mudança na memória).
- `AbandonedMutexException` quer dizer que o dono morreu segurando-o; o arquivo está inteiro mesmo assim, porque é
  escrito à parte e depois movido para o lugar ([Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md)).
- `TaskStore.Update`, `UpdateMeeting` (o app, quando o arquivo pode ter acabado de ser movido: ele o encontra pelo
  `SessionId`) e `Move` (o gravador, quando a reunião é transcrita: ele lê o arquivo **do disco** sob o lock, então
  uma tarefa que o app marcou como enviada um instante antes continua enviada) usam todos ele.
- O nome vem de `EarshotPaths.KernelObjectName`, então uma cópia de teste (`EARSHOT_HOME`) tem o seu próprio.

### Processos filhos

| Filho | Iniciado por | Preso ao Earshot? | Como termina |
|---|---|---|---|
| O gravador | `BackgroundMode.Start` (lançador, app, ícone perto do relógio, atualização) | Não: a ideia é que ele sobreviva a quem o iniciou. | `earshot stop`, Exit no ícone perto do relógio, logoff. |
| `llama-server.exe` | `LlamaServer` para um lote de detalhes de reuniões | Sim: `ChildProcessJob.Add(process)`. | O `DisposeAsync` o encerra (`Kill(entireProcessTree: true)`), ou o Windows o encerra quando o Earshot morre. |
| `cmd.exe /d /s /c <hook>` | `SessionHook.RunAsync` | Não. | Termina sozinho; o Earshot para de esperar depois de 30 min. |
| A nova versão | `UpdateService.Restart` | Não. | Espera o processo antigo (`--after-update <pid>`). |

O gravador é iniciado sem janela:

```csharp
// BackgroundMode.cs, CreateStartInfo
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
};
// ... arguments
info.Environment[Variable] = "1"; // EARSHOT_BACKGROUND=1
```

#### Por dentro: o job object

```csharp
// ChildProcessJob.cs
private static readonly Lazy<nint> Job = new(Create);

public static bool Add(Process process)
{
    try
    {
        return Job.Value != 0 && AssignProcessToJobObject(Job.Value, process.Handle);
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        return false;
    }
}
```

O `Create` chama `CreateJobObjectW`, depois `SetInformationJobObject` com `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`
(`0x2000`). O handle do job **nunca é fechado**, de propósito (`// never closed: Windows closes it when Earshot exits,
which kills the children`). Quando o Earshot sai por qualquer motivo — até uma falha ou o "Finalizar tarefa" do
Gerenciador de Tarefas —, o Windows fecha os handles dele, o último handle do job some, e o `llama-server.exe` é
encerrado. Sem isso, uma falha deixaria um processo segurando gigabytes de memória e a GPU. O `Lazy<T>` faz a criação
ser thread-safe e acontecer uma vez só. Veja [Job objects](../08-concepts/job-objects.md) e
[P/Invoke](../08-concepts/p-invoke.md).

---

## Parte 4: encerrando

Todo jeito de parar o gravador termina na mesma chamada: `cts.Cancel()`.

| Gatilho | Código | Thread |
|---|---|---|
| Ctrl+C (primeiro plano) | `CtrlCCancellation` via `Ui.CancelOnCtrlC` | Thread de controle do console |
| `earshot stop`, a parada pelo app | `EngineControl.ListenForStop(() => cts.Cancel())` | Thread do pool (espera registrada) |
| Exit no menu do ícone perto do relógio | `new TrayActions(() => cts.Cancel(), ...)` | Thread STA "Earshot tray" |
| Janela do console fechada | `ConsoleWindow.OnClose(...)` | Thread de controle do console |
| Uma atualização está pronta | `UpdateLoopAsync`: `RestartRequest.Pending = ...; await cts.CancelAsync();` | Thread do pool |

Depois o encerramento roda numa ordem fixa:

```mermaid
sequenceDiagram
    participant S as "Gatilho de parada"
    participant L as "Laço do motor"
    participant W as "Worker"
    participant H as "RunEngineAsync"
    participant P as "Program.cs"
    S->>L: cts.Cancel()
    L->>L: WaitForNextTickAsync lança OCE
    L->>L: finally: EndSession(discardIfShort: false)
    Note over L: a reunião sendo gravada é fechada e vai para a fila como Pending
    L->>L: _queue.Writer.TryComplete(), estado Stopped
    W->>W: a transcrição em andamento lança OCE, sessão volta a Pending (Attempts--)
    W->>W: pula o resto da fila, channel completado, laço termina
    L->>L: await no worker, depois await StopLive()
    L-->>H: engineTask concluída
    H->>H: await nas tasks de atualização, retenção, status e recarga
    H->>H: finally: StatusFile.Delete(), stopped.Set()
    H-->>P: código de saída
    P->>P: finally: EngineControl.Release()
    P->>P: RestartRequest.Pending? instala e reinicia
```

Passo a passo, em `RecordingEngine.RunAsync`:

```csharp
// RecordingEngine.cs, RunAsync (shortened)
try
{
    // ... the loop
}
catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
{
}
finally
{
    EndSession(discardIfShort: false);
    _queue.Writer.TryComplete();
    SetState(EngineState.Stopped);
}

try
{
    await worker;
}
catch (OperationCanceledException)
{
}

await StopLive();
```

1. `EndSession(discardIfShort: false)` para o gravador, finaliza os dois arquivos WAV e salva a sessão como *Pending*.
   `discardIfShort: false`: uma reunião cortada por um encerramento é mantida mesmo se for curta; ela será transcrita na
   próxima inicialização.
2. `TryComplete()` diz ao channel "não há mais itens". O `await foreach` do worker termina quando o channel fica vazio.
3. A transcrição atual do worker vê o token cancelado na próxima conferência e lança exceção. O `SessionTranscriber` a
   captura, volta a sessão para *Pending* e devolve a tentativa:

   ```csharp
   // SessionTranscriber.cs, TranscribeAsync
   catch (OperationCanceledException)
   {
       // Interrupted (shutdown): leave it pending so it resumes next time.
       session.Status = SessionStatus.Pending;
       session.Attempts--;
       store.Save(session);
       throw;
   }
   ```

   O `Attempts--` importa: um encerramento não é uma falha, então não pode contar para a proteção contra laços de
   falha (3 tentativas).
4. `StopLive()` cancela a passada ao vivo e espera até o modelo dela ser liberado.
5. De volta ao `RunEngineAsync`, os outros laços terminam (todos receberam `cts.Token`), o `finally` apaga o
   `status.json` (para que os leitores vejam "não está rodando" na hora, não depois de 5 s) e liga o `stopped`.
6. O `finally` do `Program.cs` chama `EngineControl.Release()`. O nome `Local\Earshot.Run` desaparece. Só então, se uma
   atualização pediu, o novo exe é instalado e iniciado.

### O handler de fechamento do console

```csharp
// RunCommand.cs, RunEngineAsync
var stopped = new ManualResetEventSlim();
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
```

O Windows chama o handler numa thread própria quando a janela do console é fechada. Quando o handler retorna, o
processo é encerrado. Então o handler cancela e depois **bloqueia** por até 4 s em `stopped`, enquanto o fluxo
principal finaliza os arquivos. O `RunEngineAsync` liga o `stopped` no seu `finally`.

O delegate passado ao `SetConsoleCtrlHandler` é guardado num campo estático (`_closeHandler`). O código nativo guarda só
um ponteiro de função cru; sem uma referência gerenciada, o garbage collector poderia liberar o delegate, e o Windows
depois chamaria memória já liberada. Veja [P/Invoke](../08-concepts/p-invoke.md) e
[Console e terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Atenção.** A documentação da Microsoft diz que um processo que carrega o `user32.dll` (qualquer processo com
> janela, como o Windows Forms do ícone perto do relógio) não recebe `CTRL_LOGOFF_EVENT` e `CTRL_SHUTDOWN_EVENT` por
> este handler. No modo com ícone perto do relógio, portanto, um logoff provavelmente termina o gravador sem passar
> por este caminho; os arquivos WAV são então reparados na próxima inicialização
> ([recuperação após falha](../01-overview/03-life-of-a-meeting.md#recuperação-de-crashes)). Não foi verificado rodando.

### Por dentro: Ctrl+C com escopos aninhados

O Ctrl+C padrão mata um programa de console. O `CtrlCCancellation` o transforma num cancelamento. Ele é uma subclasse de
`CancellationTokenSource` com uma lista estática de escopos abertos:

```csharp
// CtrlCCancellation.cs (shortened)
public CtrlCCancellation(CancellationToken token)
{
    lock (Gate)
    {
        if (!_hooked)
        {
            Console.CancelKeyPress += (_, e) => e.Cancel |= Press();
            _hooked = true;
        }

        Open.Add(this);
    }

    _link = token.Register(static state => ((CtrlCCancellation)state!).CancelQuietly(), this);
}

internal static bool Press()
{
    CtrlCCancellation[] open;
    lock (Gate)
    {
        open = [.. Open.Where(c => !c.IsCancellationRequested)];
    }

    foreach (var scope in open)
    {
        scope.CancelQuietly();
    }

    return open.Length > 0;
}
```

- O handler de `CancelKeyPress` é acrescentado **uma vez** (`_hooked`), não uma vez por escopo.
- `e.Cancel = true` mantém o processo vivo. Ele só é definido quando algum escopo foi de fato cancelado. Sem nenhum
  escopo restante, o Ctrl+C termina o processo como de costume.
- O `Dispose` remove o escopo de `Open`, então um escopo terminado "devolve a tecla". O commit `5ad55f3` explica por
  quê: no `earshot record`, o escopo da gravação engolia o Ctrl+C destinado à transcrição que vem em seguida.
- A lista é copiada sob o lock e cancelada fora dele. Cancelar roda callbacks; rodar código desconhecido segurando um
  lock é pedir deadlocks.

---

## E se...?

| Situação | O que acontece |
|---|---|
| Dois `earshot run --background` iniciam ao mesmo tempo | Só um recebe `createdNew = true`; o outro sai com código 1. |
| O gravador quebra | O Windows fecha os handles dele: `Local\Earshot.Run` desaparece, o `details.lock` é apagado, o `llama-server.exe` é encerrado pelo job. O `status.json` fica, mas vira obsoleto depois de 5 s. As sessões são retomadas na próxima inicialização. |
| Chega uma parada durante um pedaço do Whisper | No máximo, a conferência do token antes do próximo pedaço lança exceção; a sessão volta a *Pending*. |
| Chega uma parada enquanto uma janela está sendo diarizada ao vivo | O `StopAsync` cancela e espera a passada; a diarização daquela janela termina sozinha e o modelo dela é liberado numa continuação. |
| O `earshot stop` espera 15 s e o gravador ainda está terminando | Ele imprime "Earshot is still finishing; it will stop in a moment." e sai com 1. |
| O `status.json` está sendo substituído enquanto o app o lê | As escritas são atômicas (arquivo temporário + move); os leitores abrem com `FileShare.ReadWrite \| FileShare.Delete`; uma escrita que falhou é repetida no segundo seguinte. |
| Dois processos do Earshot escrevem no log no mesmo instante | O `Log.Gate` só protege as threads de um processo. Uma `IOException` vinda do outro processo é engolida: aquela linha se perde. |
| O comando do hook nunca termina | O `SessionHook` para de esperar depois de 30 min; o comando continua rodando (ele não está no job). |
| Uma recarga da configuração acontece no meio de um tick | O tick fica com os objetos de seção que já leu; o próximo tick vê os novos. |
| Uma passada ao vivo termina enquanto uma verificação de tarefas ainda espera o modelo | `Pending` é marcado; quando a verificação termina, a próxima lê a transcrição mais nova. As passadas nunca entram numa fila. |
| O app marca uma tarefa como enviada enquanto o gravador move o arquivo para o lado da transcrição | Os dois pegam `Local\Earshot.Tasks`; o `Move` lê o arquivo do disco sob o lock, então a tarefa continua enviada. |
| O outro processo segura o lock das tarefas por mais de 30 s | `IOException` ("The task files are busy"); nada é escrito sem o lock. |
| O detector de tarefas lança uma exceção | Vai para o log; a gravação e a transcrição continuam. |

## Testes

| Classe de teste | O que ela prova |
|---|---|
| `CtrlCCancellationTests` | `A_scope_that_is_done_gives_the_key_to_the_next_one`, `The_first_press_cancels_and_a_second_one_ends_the_process`, `The_outer_token_cancels_it_too`. |
| `StaMessageLoopTests` | `Runs_the_body_on_a_thread_of_its_own_until_disposed`, `A_body_that_gives_up_releases_start_at_once`, além do ícone perto do relógio e do atalho de captura de tela nos seus laços. |
| `RecordingEngineLifecycleTests` | O motor de ponta a ponta, com fakes e um relógio falso; entre outros, `Stopping_mid_recording_keeps_the_session_pending_for_next_start` e `Continuous_mode_records_without_the_mic_trigger_and_does_not_block_updates`. |
| `EngineHarness` (`tests/Earshot.Tests/Support`) | Não é um teste: o auxiliar que monta um `RecordingEngine` com fakes para os testes do motor. |
| `FrontWindowTests` (testes do app) | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`. |
| `StatusFileTests` | A fotografia faz a ida e volta pelo arquivo; um arquivo ausente ou corrompido é lido como null; o `Delete` tolera a ausência; o processo em segundo plano inicia oculto e marcado. |
| `KernelObjectNameTests` (em `ConfigurationTests.cs`) | `Installed_copy_keeps_the_historical_names` (`Local\Earshot.Run`), `Each_data_folder_gets_its_own_names`. |
| `RecordingEngineCompanionTests` | `A_failing_companion_never_stops_the_recording_or_the_transcript`: um companheiro que lança exceções em todo lugar, e a transcrição é gravada mesmo assim. |
| `TaskDetectorTests` | `A_task_sent_while_the_meeting_is_transcribed_stays_sent_and_is_found_once_its_file_moved`: uma mudança feita enquanto a reunião é transcrita sobrevive ao `Move`, e o `UpdateMeeting` encontra o arquivo movido. |

Veja [Testes](../04-tests/01-tests.md) para saber como os fakes funcionam.

## Autoavaliação

1. Por que o worker lê a fila com `ReadAllAsync(CancellationToken.None)` em vez do token do motor?
   <details><summary>Resposta</summary>Para que ele só termine quando o channel estiver completado e vazio. Durante a
   parada, ele ainda pega cada item da fila, tira-o de `_waiting` e o pula (ele fica *Pending* no disco). Com o token
   do motor, o laço lançaria exceção na hora e deixaria `_waiting` fora de sincronia.</details>

2. O `EngineControl.Release` captura `ApplicationException` vinda do `ReleaseMutex`. Quando isso acontece, e por que é
   inofensivo?
   <details><summary>Resposta</summary>Quando o `Release` roda numa thread diferente da do `TryAcquire` (depois de
   `await`s, o código retoma em qualquer thread do pool). Um mutex pertence a uma thread. É inofensivo porque o Earshot
   usa o mutex como marca de presença: fechar o handle (`Dispose`) é o que faz o nome desaparecer.</details>

3. Por que o `FrontWindow` cria uma thread dedicada, e o `EngineControl` não?
   <details><summary>Resposta</summary>O `FrontWindow` precisa *esperar* pelo mutex (uma janela que está fechando passa
   a vez) e ter posse de verdade, e a posse é por thread. O código de UI pula de thread em thread, então uma thread pega
   o mutex, espera os sinais de Show/Close/stop com `WaitHandle.WaitAny` e o libera. O `EngineControl` só confere se o
   nome existe.</details>

4. Contra o que o `Attempts--` no handler de `OperationCanceledException` do `SessionTranscriber` protege?
   <details><summary>Resposta</summary>Um encerramento durante a transcrição não é uma falha. Sem devolver a
   tentativa, três reinícios durante uma transcrição marcariam a reunião como *Failed* pela proteção contra laços de
   falha.</details>

5. Por que o `OnStopped` do `DualTrackRecorder` é só um `Task.Run(...)`?
   <details><summary>Resposta</summary>O NAudio o dispara na própria thread da captura. Tratá-lo significa fazer
   dispose daquela captura, e o dispose espera essa mesma thread: um deadlock. Então o trabalho vai para uma thread do
   pool.</details>

6. Como o `LiveConfig` deixa as threads lerem as opções sem lock?
   <details><summary>Resposta</summary>Ele nunca muda uma seção no lugar; substitui o objeto da seção inteiro. Escritas
   de referência são atômicas, então um leitor vê a seção antiga ou a nova. Os leitores que precisam de valores
   consistentes leem a seção uma vez para uma variável local.</details>

7. Por que o handle do job no `ChildProcessJob` nunca é fechado?
   <details><summary>Resposta</summary>Fechar o último handle de um job com kill-on-close encerra os processos dele. O
   Earshot quer isso exatamente quando ele sai, inclusive em falhas, então deixa o Windows fechar o handle na saída do
   processo.</details>

8. Por que o handler de fechamento do console bloqueia por até 4 s?
   <details><summary>Resposta</summary>O Windows encerra o processo quando o handler retorna. Bloquear em `stopped` dá
   ao motor tempo para finalizar os arquivos WAV e salvar a sessão antes disso.</details>

9. Por que o `TaskStore` pode usar um mutex nomeado, se o `LocalModelTurn` escolheu um arquivo de lock para o mesmo
   tipo de trabalho?
   <details><summary>Resposta</summary>Um mutex pertence a uma thread. Quem segura a vez do `LocalModelTurn.TakeAsync` faz
   `await` enquanto a segura, então pode voltar em outra thread. O `TaskStore.Locked` só roda código síncrono (ler,
   mudar, escrever), então a thread que esperou pelo mutex é a mesma que o libera.</details>

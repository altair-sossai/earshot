# Core: o pipeline de gravação (`Pipeline`)

[← Core: diarização](core-diarization.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Core: saída →](core-output.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Pipeline/`](../../../../src/Earshot.Core/Pipeline/)

```
Pipeline/
├── RecordingEngine.cs           ← o laço sempre ligado: detecta reuniões, grava, encerra, segue o microfone, lida com a suspensão
├── RecordingEngine.Pause.cs     ← (mesma classe) a pausa do usuário: até quando nada é gravado, salva entre reinícios
├── RecordingEngine.Queue.cs     ← (mesma classe) a fila de transcrição: uma reunião por vez, novas tentativas, reuniões com falha, detalhes
├── SessionInfo.cs               ← SessionStatus, SessionInfo ("session.json"), SessionTrack, SessionScreenshot, SessionStore
├── SessionTranscriber.cs        ← transforma uma sessão terminada em transcrição (Whisper, filtro de eco, diarização, junção, gravação)
├── LiveTranscription.cs         ← transcreve e diariza uma reunião enquanto ela ainda está sendo gravada, um pouco atrás
├── MeetingCompanion.cs          ← IMeetingCompanion, LivePace, LiveTranscript: o que acompanha uma reunião ao lado do motor (detecção de tarefas)
├── TranscriptionProgress.cs     ← TranscriptionPhase, TranscriptionProgress, QueueEntry, FailedEntry, InlineProgress<T>
├── StatusFile.cs                ← StatusSnapshot / StatusEvent e "status.json", publicado a cada segundo para outros processos
├── PauseState.cs                ← "pause.json": até quando a gravação está pausada (ausente = não pausada)
├── SessionHook.cs               ← executa Output.OnSessionComplete pelo cmd.exe com variáveis de ambiente EARSHOT_*
├── MeetingTitleSampler.cs       ← lê o nome da reunião nas janelas do app de reunião a cada 10 s, fica com o mais visto
└── EngineEvents.cs              ← as duas mensagens de log que o dashboard reconhece, escritas e reconhecidas em um só lugar
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Papel aqui |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Cria o único `RecordingEngine` do processo (`RunEngineAsync`), publica `status.json` a cada segundo (`PublishStatusAsync`), roda os laços de retenção e de atualização, conecta os listeners de IPC (nova tentativa, recarga da pausa, pular) e o ícone perto do relógio. Veja [CLI: Program e comandos](cli-program-and-commands.md). |
| [`Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Chama `engine.Pause`, `Resume`, `DiscardCurrent`, `RetryFailed` a partir do menu do ícone perto do relógio; lê `status.json`. Veja [CLI: segundo plano e ícone perto do relógio](cli-background-and-tray.md). |
| [`Cli/Commands/ControlCommands.cs`](../../../../src/Earshot.Cli/Commands/ControlCommands.cs), [`App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | Outros processos: gravam `pause.json` com `PauseState` e sinalizam o motor (`EngineControl.RequestPauseReload`, `RequestSkip`, `RequestRetry`). |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry`: pelo motor em execução, ou no próprio processo com seu próprio `SessionTranscriber`; `--discard` apaga sessões com falha. |
| [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: uma gravação manual que usa `SessionStore` e `SessionTranscriber` diretamente, sem o motor. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | Lock de instância única e eventos nomeados entre processos. Veja [Core: plataforma](core-platform.md). |
| [`Core/Detection/MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs) | Transforma instantâneos de "quem está com o microfone" em eventos `Started` / `Ended` / `Switched`. Veja [Core: detecção](core-detection.md). |
| [`Core/Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs), [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | `IAudioRecorder` grava `me.wav` / `others.wav`; `WavFile.RepairHeader` e `WavFile.Truncate`. Veja [Core: áudio](core-audio.md). |
| [`Core/Transcription/WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), `EchoFilter`, `TranscriptMerger` | `ITranscriber.TranscribeTrackAsync` / `PretranscribeAsync`, remoção de eco, junção. Veja [Core: transcrição](core-transcription.md). |
| [`Core/Diarization/SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs) e companhia | `ISpeakerDiarizer.Diarize` / `Prediarize`, impressões de voz, vozes conhecidas. Veja [Core: diarização](core-diarization.md). |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Grava o arquivo de transcrição. Veja [Core: saída](core-output.md). |
| [`Core/Details/DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) | Escreve o assunto, as tags, as pessoas e o resumo de uma reunião depois da sua transcrição. Veja [Core: detalhes](core-details.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs) | O `IMeetingCompanion` que o `RunCommand` entrega ao motor (`Companion = tasks`): pede passadas ao vivo rápidas e encontra as tarefas pedidas na reunião. Veja [Core: detecção de tarefas](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | Numa cópia de teste (`EARSHOT_HOME` e `EARSHOT_REPLAY` definidas), a fonte de microfone, o gravador e a fonte de título de uma reunião gravada tocada de novo. Veja [Core: áudio](core-audio.md). |
| [`Core/Configuration/LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) | Troca seções de opções com o motor rodando (o motor percebe uma nova seção `Trigger`). Veja [Core: configuração](core-configuration.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `WriteAllTextAtomic` para `session.json`, `status.json`, `pause.json`. Veja [Core: compartilhado](core-shared.md). |
| Testes | [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/), auxiliares [`Support/EngineHarness.cs`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs), [`Support/TestSessions.cs`](../../../../tests/Earshot.Tests/Support/TestSessions.cs), [`Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs). |

## Para que serve

> 📖 **Do zero:** [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md), [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md), [async/await e cancelamento](../08-concepts/async-await-and-cancellation.md), [Processo e thread](../08-concepts/process-and-thread.md), [Variáveis de ambiente](../08-concepts/environment-variables.md), e a página de fundamentos [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md).

Todos os outros módulos do Earshot fazem *uma* coisa: detectar quem usa o microfone, gravar duas faixas WAV, rodar
o Whisper, distinguir quem fala, escrever um arquivo Markdown. Alguma coisa precisa **executá-los na ordem certa, o
dia todo, sem um humano**, e sobreviver a tudo o que um computador de verdade faz: duas reuniões seguidas, uma
reunião que passa de um navegador para o Teams, a tampa do notebook fechando no meio de uma chamada, o usuário
dizendo "não grave esta", um crash, uma atualização automática, uma transcrição que continua falhando.

Essa coisa é o `RecordingEngine`. Ele tem duas metades independentes que conversam por uma fila:

1. **A metade de gravação** (o *produtor*). Um laço acorda a cada `Trigger.PollSeconds` (2 s por padrão), pergunta
   ao Windows quais apps estão com o microfone e inicia ou encerra uma *sessão* (uma reunião gravada, uma pasta em
   `Output.AudioDir`). Quando uma sessão termina, ela é colocada na fila.
2. **A metade de transcrição** (o *consumidor*). Um worker pega sessões da fila **uma de cada vez** e entrega cada
   uma ao `SessionTranscriber`, que grava a transcrição. Depois ele roda o hook do usuário e, quando pedido,
   escreve os detalhes da reunião.

Por que duas metades? Porque a gravação é em tempo real e não pode esperar, enquanto a transcrição é lenta (de
segundos a minutos por reunião) e usa a GPU. Se o laço transcrevesse ele mesmo uma reunião, a próxima reunião não
seria detectada até ele terminar. Com uma fila, uma segunda reunião é gravada enquanto a primeira ainda está sendo
transcrita.

Tudo é **persistido**: cada sessão tem um `session.json` com o seu status (`Recording`, `Pending`,
`Transcribing`, `Done`, `Failed`). Se o Earshot morrer em qualquer ponto, a próxima partida encontra as sessões
inacabadas no disco e as devolve à fila. Nada fica só na memória.

Dois extras tornam rápido o fim de uma reunião: enquanto uma reunião longa ainda está sendo gravada, a
`LiveTranscription` transcreve (e diariza) o que já está no disco, alguns minutos atrás, em caches ao lado de cada
faixa. Quando a reunião termina, a transcrição final reaproveita esses caches, então só os últimos minutos passam
pelo Whisper.

Um *companheiro* pode acompanhar a reunião ao lado do motor (`IMeetingCompanion`; hoje, só a
[detecção de tarefas](core-task-detection.md)). Ele pode pedir passadas ao vivo mais rápidas, e fica sabendo quando
uma passada termina, quando a gravação para e quando a transcrição é gravada. O motor nunca espera por ele, e o que
ele lançar só vai para o log. Sem um companheiro (ou quando ele responde `null`), o motor funciona exatamente como
sozinho.

Por fim, o motor publica o que está fazendo (estado, níveis, fila, falhas, pausa) como um `EngineStatus` imutável;
o processo hospedeiro o grava a cada segundo em `status.json`, que a janela do dashboard, o ícone perto do relógio
e o `earshot status` leem a partir de outros processos.

## O quadro geral

```mermaid
flowchart LR
    subgraph Producer["Metade de gravação (laço de polling)"]
        Poll["Consulta a cada PollSeconds"] --> Tracker["MicActivityTracker.Update"]
        Tracker -->|Started| Start["StartSession"]
        Tracker -->|Ended| End["EndSession"]
        Tracker -->|Switched| End2["EndSession + StartSession"]
        Poll --> Sleep["EndSessionAfterSleep"]
        Poll --> Live["TranscribeWhileRecording"]
        Poll --> Title["SampleTitle"]
    end
    Start --> Rec["IAudioRecorder grava me.wav / others.wav"]
    End --> Finish["Finish: descarta se curta, senão RequeuePending"]
    End2 --> Finish
    Sleep --> Finish
    Finish --> Q[("Channel&lt;SessionInfo&gt;")]
    Recover["RecoverUnfinished na partida"] --> Q
    Retry["RetryFailed / RetryLaterAsync"] --> Q
    subgraph Consumer["Metade de transcrição (worker)"]
        Q --> Worker["WorkerLoopAsync"]
        Worker --> ST["SessionTranscriber.TranscribeAsync"]
        ST --> TW["TranscriptWriter.Write"]
        Worker --> Hook["SessionHook.RunAsync"]
        Worker --> Det["DescribeAsync (detalhes)"]
    end
    Live -.->|"um modelo por vez"| ST
    Live -.->|"depois de cada passada (sem await)"| Comp["Companion (detecção de tarefas)"]
```

### Estados do motor

`EngineState` é o que o ícone perto do relógio e o dashboard mostram. Só o motor o altera.

```mermaid
stateDiagram-v2
    [*] --> Starting
    Starting --> Listening: RunAsync começa
    Listening --> Recording: StartSession deu certo
    Recording --> Listening: DetachCurrent (reunião terminou, descartada, suspensão)
    Listening --> Paused: Pause / pausa salva aplicada
    Recording --> Paused: Pause (reunião encerrada antes)
    Paused --> Listening: Resume / pausa vencida
    Listening --> Stopped: cancelamento
    Recording --> Stopped: cancelamento (reunião enfileirada antes)
    Paused --> Stopped: cancelamento
    Stopped --> [*]
```

### Estados da sessão

`SessionStatus` é o que o `session.json` diz. Ele sobrevive a reinícios, então este diagrama também é a lógica de
recuperação.

```mermaid
stateDiagram-v2
    [*] --> Recording: SessionStore.Create
    Recording --> Pending: Finish / RecoverUnfinished
    Recording --> Deleted: curta demais, descartada pelo usuário, início falhou
    Pending --> Transcribing: SessionTranscriber.TranscribeAsync
    Transcribing --> Done: transcrição gravada (ou áudio salvo)
    Transcribing --> Pending: erro com tentativas restantes / desligamento
    Transcribing --> Failed: erro na tentativa 3 / caiu 3 vezes
    Failed --> Pending: RetryFailed (tentativas zeradas)
    Failed --> Deleted: earshot retry --discard
    Done --> Deleted: KeepAudio desligado, ou retenção
    Deleted --> [*]
```

## `EngineState` (enum)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs), no topo do arquivo.

| Valor | Significado |
|---|---|
| `Starting` | O objeto do motor existe, mas `RunAsync` ainda não chegou ao seu laço. |
| `Listening` | Observando o microfone; nada está sendo gravado. |
| `Recording` | Uma sessão está aberta e o gravador escreve suas faixas. |
| `Paused` | O usuário pausou a gravação até `EngineStatus.PausedUntil`. |
| `Stopped` | `RunAsync` saiu do seu laço (desligamento, atualização, `earshot stop`). |

## `EngineStatus` (record)

Um **instantâneo imutável** do motor, montado sob o lock do motor pela propriedade `Status`:

```csharp
public sealed record EngineStatus(
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    TimeSpan RecordingElapsed,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null);
```

Por que um record e não "ler os campos"? Os campos do motor mudam em três threads (laço de polling, worker, quem
chama a partir do ícone perto do relógio/IPC). Quem lesse `_state`, depois `_current`, depois `_waiting.Count`, um a
um, poderia ver uma mistura de dois momentos. O instantâneo é montado em um único bloco `lock (_gate)`, então é
consistente, e depois disso pode ser lido em qualquer lugar (inclusive na thread de UI) sem locks. Os três últimos
parâmetros têm valores padrão porque foram acrescentados depois (commits `8bd7958`, `1faac82`, `f13cf13`) e o código
mais antigo que monta status (testes) continua compilando.

## `RecordingEngine` (sealed partial class)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
[`RecordingEngine.Pause.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Pause.cs),
[`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs).

Uma classe em três arquivos (`partial`): o commit `75483ef` moveu a pausa e a fila para arquivos próprios, para que
cada assunto possa ser lido sozinho, sem mudar o comportamento.

**Quem o cria:** `RunCommand.RunEngineAsync`, uma vez por processo, depois de pegar o lock de instância única:

```csharp
await using var tasks = new TaskDetector(options);
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

`replay` é null, exceto numa cópia de teste que toca de novo uma reunião gravada (`EARSHOT_REPLAY`, veja
[Core: áudio](core-audio.md)). `Companion` é o detector de tarefas, criado mesmo com a detecção desligada: aí ele
responde `null` e não faz nada (veja [O companheiro](#o-companheiro-companion-meetingcompanioncs)).

Repare nas **factories** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): o motor cria um gravador novo por reunião
e um transcritor novo por transcrição, de modo que cada um seja liberado (e seus recursos nativos soltos) ao
terminar. Os testes passam fakes pelos mesmos parâmetros (`FakeRecorder`, `ScriptedTranscriber`), além de um
`TimeProvider` para falsificar o relógio.

### Constantes

| Nome | Valor | Por quê |
|---|---|---|
| `RetryDelay` | 30 s | Espera antes de tentar de novo depois de uma falha ao iniciar o gravador, e antes de devolver à fila uma transcrição que falhou. |
| `SleepGapThreshold` | 60 s | Um intervalo maior entre duas consultas significa que o computador suspendeu ou hibernou (ou que o Earshot ficou congelado). |
| `LivePassInterval` | 2 min | De quanto em quanto tempo a reunião sendo gravada é transcrita mais um pouco, e a duração gravada mínima antes da primeira passada ao vivo. |

### Campos (estado)

| Campo | O que guarda | Quem escreve |
|---|---|---|
| `_options` | O `EarshotOptions` compartilhado. Suas *seções* podem ser trocadas por `LiveConfig.Apply` durante a execução. | Construtor; o `ConfigReloader` troca seções. |
| `_micSource` | `IMicUsageSource`: quem está com o microfone agora. | Construtor. |
| `_recorderFactory`, `_transcriberFactory` | Factories descritas acima. | Construtor. |
| `_store` | `SessionStore` em `Output.ExpandedAudioDir`, fixado na construção (por isso `Output.AudioDir` é uma configuração que só vale após reiniciar). | Construtor. |
| `_transcriber` | O `SessionTranscriber` usado pelo worker. | Construtor. |
| `_describe` | Escreve os detalhes de uma transcrição. O padrão é `DescribeAsync`; os testes o substituem. | Construtor. |
| `_live` | A `LiveTranscription` da reunião sendo gravada, ou null. | Laço de polling (`TranscribeWhileRecording`), `StopLive`. |
| `_liveStopping` | Task que termina quando a última transcrição ao vivo descarregou o seu modelo Whisper. | `StopLive`. |
| `_liveReleased` | Task que termina quando a última transcrição ao vivo soltou todos os arquivos, inclusive a sua janela de diarização. | `StopLive`. |
| `_time` | `TimeProvider` (relógio do sistema em produção). | Construtor. |
| `_queue` | `Channel<SessionInfo>`, ilimitado: a passagem entre as duas metades. | `Enqueue` escreve, `WorkerLoopAsync` lê. |
| `_gate` | Um `System.Threading.Lock` que protege todos os campos abaixo. | — |
| `_recorder`, `_current`, `_micDeviceId`, `_outputDeviceId` | O gravador, a sessão sendo gravada e o microfone e a saída de onde ela grava. | `StartSession`, `DetachCurrent`, `FollowDevices`. |
| `_titles` | O `MeetingTitleSampler`. | Laço de polling. |
| `_skipCurrentMeeting` | Verdadeiro depois de "não gravar esta reunião", até o app soltar o microfone. | `DiscardCurrent`, laço de polling. |
| `_lastTick`, `_lastTickElapsed` | Quando a consulta anterior rodou, e quanto já tinha sido gravado então (para detectar suspensão). | `RememberTick`. |
| `_lastStartFailure` | Quando um gravador falhou ao iniciar pela última vez (para a nova tentativa em 30 s). | `StartSession`. |
| `_state`, `_lastError` | O que o status mostra. | Vários lugares, sempre sob `_gate`. |
| `_stateDirectory` | Onde fica o `pause.json` (null na maioria dos testes = pausa não persistida). | Construtor. |
| `_pausedUntil` | Até quando a gravação está pausada, ou null. | Parte partial da pausa. |
| `_transcribingSession`, `_phase`, `_phaseStartedAt` | A reunião em que o worker está, o seu progresso atual e quando a fase atual começou. | Parte partial da fila. |
| `_waiting` | Sessões no channel ainda não pegas pelo worker (um espelho mantido para o status: um `Channel` não pode ser enumerado). | `Enqueue`, worker. |
| `_failed` | Sessões que falharam em todas as tentativas, para o status. | `RunAsync`, `RecordFailure`, `RetryFailed`. |
| `_lastTranscript` | Caminho da última transcrição gravada. | Worker. |

> 💡 **Analogia.** O motor é um restaurante. O laço de polling é o garçom na porta: ele percebe os clientes
> (reuniões) chegando e saindo, e prende cada pedido terminado (sessão) no trilho (o channel). O worker é o único
> cozinheiro: um pedido por vez, em ordem. `_waiting` é a cópia que o garçom tem do trilho, para que o gerente
> (status) possa contar os pedidos sem mexer no trilho. A analogia para onde o cozinheiro começa a espiar um pedido
> que ainda está sendo comido (transcrição ao vivo).

### `Status` e `IsBusy`

```csharp
public bool IsBusy
{
    get
    {
        lock (_gate)
        {
            return _current is { Continuous: false } || _transcribingSession is not null || _waiting.Count > 0;
        }
    }
}
```

`IsBusy` responde a uma pergunta para o `RunCommand.UpdateLoopAsync`: *posso reiniciar agora para instalar uma
atualização?* Ele é verdadeiro enquanto uma reunião é gravada ou há reuniões esperando por / passando por
transcrição. Um **bloco contínuo não conta**: esse modo nunca para de gravar, então bloquearia as atualizações para
sempre; o bloco interrompido fica no disco e é retomado depois do reinício. Repare no que ele *não* conta: uma
sessão esperando os seus 30 s de nova tentativa (ela não está nem em `_waiting` nem em `_transcribingSession`), e a
etapa de detalhes (o worker já chamou `EndTranscribing`). Os dois são seguros para o áudio (uma sessão pendente é
recuperada na próxima partida); um reinício durante a etapa de detalhes só custa os detalhes daquela reunião.

`Status` monta o `EngineStatus` sob `_gate`; a parte da fila vem de `QueueEntries()`:

```csharp
private List<QueueEntry> QueueEntries()
{
    var entries = new List<QueueEntry>();
    if (_transcribingSession is { } current)
    {
        var phase = _phase ?? new TranscriptionProgress(TranscriptionPhase.Transcribing, 0);
        entries.Add(Entry(current, phase.Phase, phase.Value, phase.Step, phase.Steps, _phaseStartedAt));
    }

    entries.AddRange(_waiting.Select(s => Entry(s, TranscriptionPhase.Waiting, 0, 0, 0, null)));
    return entries;
    // ...
}
```

A reunião sendo transcrita vem primeiro, com a sua fase; as outras seguem como `Waiting`. Antes de chegar o primeiro
relatório de progresso, `_phase` é null e a entrada diz "Transcribing, 0".

### `SaveScreenshot`

Chamado pelo atalho de captura de tela (veja [CLI: capturas de tela](cli-screenshots.md)) com um PNG e o título da
janela. Sob `_gate`, se uma reunião está sendo gravada, ele pede a `SessionStore.AddScreenshot` que grave a imagem
**direto na pasta de transcrições** no `_recorder.Elapsed` atual (o mesmo relógio dos timestamps da transcrição), e
devolve o `SessionScreenshot`; caso contrário, null (o atalho então avisa o usuário que nada está sendo gravado).

### `RunAsync`: a vida inteira do motor

```csharp
public async Task RunAsync(CancellationToken cancellationToken)
{
    Directory.CreateDirectory(_store.AudioDir);
    RecoverUnfinished();
    lock (_gate)
    {
        _failed.AddRange(_store.FindFailed());
    }

    // The worker must finish its current step even when stopping, so it gets its own token
    // that is cancelled only after recording is finalized.
    var worker = Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None);

    SetState(EngineState.Listening);
    ApplySavedPause();
    Log.Info($"Engine started in {_options.Trigger.Mode} mode.");

    try
    {
        if (_options.Trigger.Mode == TriggerMode.Continuous)
        {
            await ContinuousLoopAsync(cancellationToken);
        }
        else
        {
            await MicActivityLoopAsync(cancellationToken);
        }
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
    Log.Info("Engine stopped.");
}
```

Linha por linha:

1. `Directory.CreateDirectory(_store.AudioDir)` — a pasta de gravações precisa existir antes de qualquer coisa ser
   salva.
2. `RecoverUnfinished()` — sessões deixadas em `Recording`, `Pending` ou `Transcribing` por uma execução anterior
   voltam para a fila **antes** de o laço começar (veja [a fila](#a-fila-de-transcrição-recordingenginequeuecs)).
3. `_failed.AddRange(_store.FindFailed())` — sessões com falha de execuções anteriores aparecem no status na hora,
   para que o ícone perto do relógio possa oferecer "Retry failed transcriptions (N)".
4. `Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None)` — o consumidor começa no thread
   pool. `CancellationToken.None` para o `Task.Run` significa "inicie mesmo que o cancelamento já tenha sido
   pedido": o worker precisa rodar sempre, porque é ele quem decide o que fazer com o token.
5. `SetState(Listening)` e depois `ApplySavedPause()` — uma pausa salva por uma execução anterior (ou por
   `earshot pause` com o Earshot fechado) é aplicada antes da primeira consulta, para que o Earshot nunca comece a
   gravar de surpresa depois de uma atualização.
6. O laço: `ContinuousLoopAsync` ou `MicActivityLoopAsync`. `Trigger.Mode` é lido uma vez: mudá-lo exige reiniciar
   (`LiveConfig.RestartOnly`).
7. `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` — a saída normal:
   `PeriodicTimer.WaitForNextTickAsync` lança exceção quando o token é cancelado. O filtro `when` faz com que
   qualquer *outro* cancelamento (um bug) ainda derrube o processo de forma ruidosa.
8. `finally`: `EndSession(discardIfShort: false)` finaliza a reunião sendo gravada (nunca descartada no
   desligamento: pode ser uma reunião real interrompida por um reboot) e a coloca na fila. Depois
   `_queue.Writer.TryComplete()` avisa o worker que não virão mais itens. **A ordem importa**: a sessão é
   enfileirada antes de o channel ser completado, então a escrita dá certo; o worker a verá, perceberá o
   cancelamento e a deixará `Pending` no disco para a próxima partida.
9. `await worker` — espera o worker terminar a sua etapa atual (uma transcrição cancelada marca a sessão como
   `Pending` de novo, veja `SessionTranscriber`).
10. `await StopLive()` — descarrega o modelo Whisper ao vivo, se houver.

O handler `ConsoleWindow.OnClose` no `RunCommand` dá 4 segundos a essa sequência quando o Windows fecha o console
ou faz logoff, o que basta para parar o gravador e salvar o `session.json`.

### `MicActivityLoopAsync`: o laço de polling

```csharp
private async Task MicActivityLoopAsync(CancellationToken cancellationToken)
{
    var tracker = new MicActivityTracker(
        _options.Trigger.IgnoredApps,
        _options.Trigger.OnlyApps,
        TimeSpan.FromSeconds(_options.Trigger.GraceSeconds),
        Environment.ProcessPath,
        TimeSpan.FromSeconds(_options.Trigger.StartSeconds));

    var trigger = _options.Trigger;
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
    do
    {
        if (!ReferenceEquals(trigger, _options.Trigger))
        {
            // The configuration was reloaded: apply the new app filters and grace period.
            trigger = _options.Trigger;
            tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
        }

        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        var change = tracker.Update(now, _micSource.GetActive());
        if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
        {
            _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
        }

        switch (change)
        {
            case MicActivityEvent.Started:
                Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.Ended:
                Log.Info("Microphone released. Ending session.");
                EndSession(discardIfShort: true);
                break;
            case MicActivityEvent.Switched:
                Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
                EndSession(discardIfShort: true);
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
                // A previous start failed (e.g. device busy): try again.
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None:
                FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
                break;
        }

        SampleTitle(now, tracker.CurrentUsage);
        TranscribeWhileRecording();

        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

Linha por linha:

- **O tracker** é montado a partir das configurações de gatilho e de `Environment.ProcessPath` (para que o Earshot
  nunca grave a si mesmo). Ele pertence só a este laço, então não precisa de lock.
- **`PeriodicTimer(..., _time)`**: um timer que dispara a cada `PollSeconds`. A sobrecarga com `TimeProvider` permite
  que os testes controlem o tempo. `do { } while (await timer.WaitForNextTickAsync(...))` executa o corpo uma vez de
  imediato e depois uma vez por tick. O `PeriodicTimer` nunca sobrepõe ticks: se um corpo demora mais que o
  período, o tick seguinte dispara uma vez quando ele termina (os ticks não se acumulam).
- **Recarga ao vivo**: o `LiveConfig.Apply` substitui o objeto `Trigger` *inteiro* quando uma configuração de
  gatilho ao vivo muda. `ReferenceEquals(trigger, _options.Trigger)` é um jeito barato de perceber "a seção foi
  trocada"; o tracker é então reconfigurado. O próprio `PollSeconds` não é relido (o timer já foi construído), e é
  por isso que ele só vale após reiniciar.
- **`now`** é lido uma vez por tick e passado para todo lado, então todas as decisões de um tick usam o mesmo
  instante.
- **`EndSessionAfterSleep(now)` vem primeiro**: se o computador acabou de acordar, a reunião precisa ser cortada na
  suspensão *antes* que qualquer outra coisa olhe para ela (veja [suspensão](#suspensão-e-hibernação)).
- **`EndPauseWhenDue(now)`**: uma pausa com hora marcada que acabou é retomada aqui.
- **`tracker.Update(now, _micSource.GetActive())`** devolve um `MicActivityEvent`. O tracker aplica
  `IgnoredApps` / `OnlyApps`, `StartSeconds` e `GraceSeconds`; o motor só reage.
- **`_skipCurrentMeeting = false`** em `Ended` ou `Switched`: "não gravar esta reunião" dura exatamente o tempo da
  reunião.
- **`Started`** → log (com o texto exato que o dashboard colore, veja `EngineEvents`) e inicia uma sessão.
- **`Ended`** → encerra a sessão; `discardIfShort: true` porque um uso de microfone de 10 segundos não é uma
  reunião.
- **`Switched`** → a passagem de uma reunião para outra (próxima seção).
- **`None` com o tracker ativo, nada sendo gravado e a última falha há 30 s ou mais** → inicia (de novo). Esse único
  `case` cobre três situações: um gravador que falhou ao iniciar (dispositivo ocupado) é tentado de novo a cada
  30 s; depois de um corte por suspensão, a chamada que continua ganha uma nova sessão; depois que uma pausa
  termina ou de um "resume", a reunião que ainda está com o microfone volta a ser gravada. (`_lastStartFailure`
  começa em `DateTimeOffset.MinValue`, então a condição é verdadeira a menos que um início tenha realmente falhado
  há pouco.)
- **Qualquer outro `None`** → `FollowDevices`: o app de reunião pode ter mudado para outro microfone ou (com
  `Audio.FollowAppOutput` ligado) para outra saída.
- Depois do switch: `SampleTitle` (nome da reunião), `TranscribeWhileRecording` (passada ao vivo), `RememberTick`
  (para a próxima verificação de suspensão).

### A passagem entre reuniões (`Switched`)

Antes do commit `e4925b2`, quando você saía de uma reunião no navegador e entrava em uma no Teams enquanto o
navegador ainda segurava o microfone por alguns segundos, a segunda reunião era *acrescentada* à primeira
transcrição. Agora o tracker informa `Switched` quando "o app que iniciou a sessão soltou o microfone enquanto outro
o segura" por `GraceSeconds`, e o motor fecha uma sessão e abre outra no mesmo tick:

```mermaid
sequenceDiagram
    participant Mic as IMicUsageSource
    participant Loop as Laço de polling
    participant T as MicActivityTracker
    participant Rec as IAudioRecorder
    participant Q as Channel
    Mic->>Loop: [chrome, ms-teams]
    Loop->>T: Update
    T-->>Loop: None (sessão do chrome continua)
    Note over Mic: chrome solta, Teams mantém o microfone
    Mic->>Loop: [ms-teams] (por GraceSeconds)
    Loop->>T: Update
    T-->>Loop: Switched (CurrentApp = ms-teams)
    Loop->>Loop: _skipCurrentMeeting = false
    Loop->>Rec: Stop + Dispose (DetachCurrent)
    Loop->>Q: sessão do chrome (a menos que dure menos que MinSessionSeconds)
    Loop->>Rec: novo gravador, Start(dir, microfone do Teams)
    Note over Loop: State continua Recording, novo id de sessão
```

Teste: `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts`.

### `ContinuousLoopAsync`

```csharp
private async Task ContinuousLoopAsync(CancellationToken cancellationToken)
{
    var chunk = TimeSpan.FromMinutes(_options.Trigger.ChunkMinutes);
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _time);
    do
    {
        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        if (_current is null && now - _lastStartFailure >= RetryDelay)
        {
            StartSession("continuous", continuous: true);
        }
        else if (_current is not null && _recorder is { } recorder && recorder.Elapsed >= chunk)
        {
            EndSession(discardIfShort: false);
            StartSession("continuous", continuous: true);
        }

        TranscribeWhileRecording();
        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

`Trigger.Mode = Continuous` ignora o microfone e grava o tempo todo, em blocos de `ChunkMinutes` (15 por padrão),
verificando a cada segundo. Um bloco nunca é descartado por ser curto (`discardIfShort: false`), e o app se chama
`"continuous"`. Um bloco sem fala não grava arquivo, porque o worker passa `writeWhenEmpty: !session.Continuous`
(veja `SessionTranscriber`). `_current` é lido aqui sem o lock: só este laço o define neste modo, e o ícone perto do
relógio só pode limpá-lo, então o pior caso é um tick a mais.

### `StartSession`

```csharp
private void StartSession(string app, bool continuous, string? micDeviceId = null, string? outputDeviceId = null)
{
    lock (_gate)
    {
        if (_current is not null || _pausedUntil is not null || _skipCurrentMeeting)
        {
            return;
        }

        SessionInfo? session = null;
        IAudioRecorder? recorder = null;
        try
        {
            session = _store.Create(app, _time.GetLocalNow(), continuous);
            recorder = _recorderFactory();
            var tracks = recorder.Start(session.Directory, micDeviceId, outputDeviceId);
            session.Tracks.AddRange(tracks.Select(t => new SessionTrack(t.Kind, t.FileName)));
            _store.Save(session);
            _current = session;
            _recorder = recorder;
            _micDeviceId = micDeviceId;
            _outputDeviceId = outputDeviceId;
            _titles.Reset();
            _state = EngineState.Recording;
            _lastError = null;
        }
        catch (Exception ex)
        {
            recorder?.Dispose();
            if (session is not null)
            {
                SessionStore.Delete(session);
            }

            _lastStartFailure = _time.GetLocalNow();
            _lastError = $"Could not start recording: {ex.Message}";
            Log.Error("Could not start recording.", ex);
        }
    }
}
```

- A **guarda** é o único lugar que garante "nunca gravar com pausa, com uma reunião já sendo gravada, ou quando o
  usuário disse para não gravar esta reunião". Todo caminho de início passa por ela (`StartMeetingSession` é um
  invólucro de uma linha que passa o app e os ids do microfone e da saída do tracker; a saída via `AppOutput`, abaixo).
- `_store.Create` cria a pasta (`20261205-140000-ms-teams`) e salva o `session.json` com status `Recording`
  **antes** de o gravador iniciar, então um crash durante o início deixa uma sessão recuperável.
- `recorder.Start` devolve os arquivos de faixa que vai gravar (`me.wav`, e `others.wav` a menos que o áudio do
  sistema esteja desligado ou o loopback (captura do som do computador) esteja ausente); eles são salvos na sessão.
- Em qualquer falha, a sessão feita pela metade é apagada, o gravador liberado, e `_lastStartFailure` arma a nova
  tentativa em 30 s. `_lastError` aparece no dashboard e no ícone perto do relógio. Teste:
  `RecordingEngineLifecycleTests.Recorder_failures_are_reported_without_crashing`.

### `FollowDevices`

```csharp
private void FollowDevices(string? micDeviceId, string? outputDeviceId)
{
    lock (_gate)
    {
        if (_recorder is null)
        {
            return;
        }

        if (micDeviceId is not null && !string.Equals(_micDeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _micDeviceId = micDeviceId;
            try
            {
                _recorder.SwitchMicrophone(micDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new microphone.", ex);
            }
        }

        if (outputDeviceId is not null && !string.Equals(_outputDeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _outputDeviceId = outputDeviceId;
            try
            {
                _recorder.SwitchOutput(outputDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new output.", ex);
            }
        }
    }
}
```

Quando o app de reunião muda para outro microfone (um headset conectado) ou passa a tocar em outra saída (o usuário
escolhe o headset no Teams), o tracker informa o novo id de dispositivo (`CurrentDeviceId`, `CurrentOutputDeviceId`).
A saída só chega ao `FollowDevices` (e ao `StartSession`) via `AppOutput`:

```csharp
private string? AppOutput(MicActivityTracker tracker) =>
    _options.Audio.FollowAppOutput ? tracker.CurrentOutputDeviceId : null;
```

Ele é lido a cada consulta, então ligar ou desligar `Audio.FollowAppOutput` vale dali em diante; null grava a saída
padrão do Windows, como sempre (desligado por padrão).
Cada um é tratado por conta própria: se for conhecido e diferente de `_micDeviceId` / `_outputDeviceId` (sem
diferenciar maiúsculas), o motor chama `_recorder.SwitchMicrophone` / `_recorder.SwitchOutput` dentro da mesma sessão
(acompanhar o microfone: commit `0d850aa`). Uma falha só é registrada no log: a reunião continua com o dispositivo
antigo. Testes: `RecordingEngineMicrophoneTests` (`Follows_the_meeting_app_to_another_microphone_without_a_new_session`,
`Follows_the_meeting_app_to_another_output_without_a_new_session` com a opção ligada,
`By_default_the_other_participants_come_from_the_Windows_default_output_as_always` com ela desligada).

### `SampleTitle`

```csharp
private void SampleTitle(DateTimeOffset now, MicUsage? app)
{
    if (_titles.Read(now, app) is not { } titles)
    {
        return;
    }

    lock (_gate)
    {
        if (_current is not { } session || titles.Count == 0)
        {
            return;
        }

        var best = _titles.Add(titles);
        if (best != session.Title)
        {
            session.Title = best;
            _store.Save(session);
            Log.Info($"Meeting name from the {app!.AppName} window: {best}.");
        }
    }
}
```

`_titles.Read` roda **fora** do lock: ler títulos de janelas chama o Win32 e pode ser lento; o lock só é mantido
para atualizar a sessão. O melhor nome é salvo no `session.json` na hora, então um crash o preserva. Como os títulos
são reconhecidos (Teams, Meet, abas do navegador) está em [Core: detecção](core-detection.md).

### `TranscribeWhileRecording`: a passada ao vivo

```csharp
private void TranscribeWhileRecording()
{
    lock (_gate)
    {
        if (!_options.Transcription.Enabled || _current is null || _transcribingSession is not null || _waiting.Count > 0)
        {
            return;
        }

        var session = _current;
        var pace = CompanionPace(session);
        var recorded = _recorder?.Elapsed ?? TimeSpan.Zero;
        if ((pace is null && !_options.Transcription.WhileRecording) || recorded < (pace?.FirstPass ?? LivePassInterval))
        {
            return;
        }

        var live = _live ??= new LiveTranscription(
            session,
            _transcriberFactory,
            _transcriber.CreateLiveDiarizer,
            () => _transcriber.DiarizationPaths(session),
            Companion is null ? null : kind => kind == Audio.TrackKind.Me ? _options.Output.MeLabel : _options.Output.OthersLabel,
            Companion is null ? null : OnLivePass);
        var interval = pace?.Interval ?? LivePassInterval;
        if (live.LastPass is not { } last || recorded - last >= interval)
        {
            // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
            var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
            live.TryStartPass(recorded, pace?.Margin, diarize);
        }
    }
}
```

Condições para rodar uma passada (commit `8679dc9`, refinado pelo `e3d025d`):

- a transcrição está ligada (o modo só gravar nunca pode carregar o Whisper);
- uma reunião está sendo gravada;
- **nada mais está sendo transcrito ou esperando**: só um modelo Whisper é carregado por vez (a VRAM é limitada), e
  as reuniões terminadas têm prioridade;
- `WhileRecording` está ligado, **ou** o companheiro pediu um ritmo (a detecção de tarefas precisa das passadas ao
  vivo mesmo quando o usuário as desligou);
- pelo menos `LivePassInterval` (2 min) foi gravado, ou o `FirstPass` do companheiro: uma reunião curta sai mais
  barata transcrita no fim.

`_live ??=` cria a `LiveTranscription` sob demanda, uma vez por reunião (ela volta a null em `StopLive`). A primeira
passada roda na hora (`LastPass` é null); as seguintes a cada 2 minutos de tempo *gravado*, ou a cada
`pace.Interval`. Com um ritmo, cada passada deixa de fora só `pace.Margin` no fim das faixas, em vez de 30 s. A
diarização mantém o seu próprio ritmo de 2 minutos: uma passada só diariza quando `LastDiarization` tem 2 minutos.
Com um companheiro, a transcrição ao vivo também recebe os rótulos das duas faixas e o `OnLivePass` (veja abaixo).
`TryStartPass` retorna imediatamente: a passada roda no thread pool, então o laço de polling nunca espera pelo Whisper.

### O companheiro (`Companion`, `MeetingCompanion.cs`)

`public IMeetingCompanion? Companion { get; init; }`, definido uma vez pelo `RunCommand` (o `TaskDetector`).
[`MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs) tem três tipos:

| Tipo | O que é |
|---|---|
| `IMeetingCompanion` | `Pace(session)`, `OnLivePass(session, transcript)`, `OnRecordingEnded(session, discarded)`, `OnTranscribedAsync(session, transcriptPath, token)`. |
| `LivePace(Interval, FirstPass, Margin)` | Como o companheiro quer a reunião transcrita enquanto ela acontece: uma passada a cada `Interval`, a primeira assim que `FirstPass` foi gravado, deixando de fora só `Margin`. A detecção de tarefas responde `LivePace(15 s, 15 s, 3 s)` por padrão (`TaskDetection.IntervalSeconds`, `TaskDetection.FastMargin`). |
| `LiveTranscript(Covered, Segments)` | O que uma passada ao vivo transcreveu até agora: até onde, e as falas das duas faixas juntas. `LiveTranscript.Empty` antes da primeira passada. |

Cada chamada é protegida para que o companheiro nunca pare a gravação nem a transcrição:

| Momento do motor | Chamada | Em caso de falha |
|---|---|---|
| Cada consulta, em `TranscribeWhileRecording` | `CompanionPace(session)` → `Companion?.Pace(session)` | Vai para o log ("Live transcription pace unavailable"); `null`, então o ritmo do próprio motor. |
| Uma passada ao vivo terminou (thread de trabalho) | A `LiveTranscription` chama `OnLivePass` → `Companion?.OnLivePass` | Vai para o log pela `LiveTranscription.Notify`. |
| A gravação parou: `Finish` (mantida ou curta demais) e `DiscardCurrentSession` | `TellRecordingEnded(session, discarded)` | Vai para o log ("Could not tell that … ended"). |
| Transcrição gravada, em `WorkerLoopAsync` | `_ = TellTranscribedAsync(companion, session, written, token)`, **sem await** | Vai para o log ("Could not finish following …"); o cancelamento é ignorado. |

O ritmo rápido muda só *quando* os trechos são transcritos; a transcrição final é a mesma. O que o detector faz com
essas chamadas está em [Core: detecção de tarefas](core-task-detection.md).

### `StopLive`, `ReleaseLive`, `WaitForLive`

```csharp
private Task StopLive()
{
    lock (_gate)
    {
        if (_live is { } live)
        {
            _live = null;
            _liveStopping = Task.Run(live.StopAsync);
            _liveReleased = _liveStopping.ContinueWith(_ => live.Diarizing, TaskScheduler.Default).Unwrap();
        }

        return _liveStopping;
    }
}
```

Duas tasks, porque uma transcrição ao vivo segura dois tipos de recurso (commit `5ca507b`):

- `_liveStopping` termina quando a **passada do Whisper é cancelada e o modelo descarregado**. O worker a aguarda
  antes da transcrição final (um modelo por vez).
- `_liveReleased` termina quando, além disso, a **janela de diarização** que possa estar rodando acabou. Uma janela
  não pode ser cancelada (o sherpa-onnx não tem ponto de cancelamento), então ela é deixada terminar; a diarização
  final espera por ela e reaproveita o resultado em cache. `ContinueWith(...).Unwrap()` transforma "uma task que
  devolve a task `Diarizing`" em uma task só, que termina quando `Diarizing` termina.

`ReleaseLive()` devolve as duas. `WaitForLive(task, timeout)` bloqueia (30 s por padrão) e engole a
`AggregateException` que uma task com falha lançaria: esperar é uma cortesia, nunca um motivo para falhar.

| Quem chama | Espera por | Por quê |
|---|---|---|
| `EndSession(discardIfShort: true)` | `Stopped` (30 s) | A reunião pode ser apagada por ser curta demais: o Whisper precisa soltar os arquivos antes. |
| `EndSessionAt` (suspensão, `Trigger.CutAfterRelease`) | `Stopped` (30 s) | Como acima. As faixas são cortadas depois, na fila. |
| `DiscardCurrentSession` | `Stopped`, e depois apaga de novo após `Released` | Os arquivos são apagados agora; uma janela ainda em diarização mantém a faixa aberta e depois salva o seu cache, então a pasta é apagada mais uma vez quando ela termina. |
| `TranscribeQueuedAsync` | `StopLive()` (await) | Um modelo Whisper por vez. |
| `TranscribeQueuedAsync`, uma sessão com `CutTo` | `Released` (3 min, await) | Cortar as faixas exige tê-las só para si, então também espera uma janela de diarização (`WaitForTracksAsync`). |

> ⚠️ **Atenção.** As três primeiras esperas são síncronas (`Task.Wait`) e acontecem na thread do laço de polling, por
> isso são curtas. A longa (uma janela de diarização, até 3 minutos) fica na fila: a próxima reunião é percebida enquanto
> isso (teste `The_next_meeting_is_recorded_while_the_one_before_waits_to_be_cut`).

### Suspensão e hibernação

Quando o Windows suspende, o processo fica congelado. O relógio do gravador, porém, é baseado no tempo real, então
ao acordar ele **preenche as faixas com silêncio durante toda a pausa**, e a reunião terminaria na hora de acordar
(ou na manhã seguinte). O commit `d6fa32d` corrigiu isso com três métodos:

```csharp
private void RememberTick(DateTimeOffset now)
{
    lock (_gate)
    {
        _lastTick = now;
        _lastTickElapsed = _recorder?.Elapsed ?? TimeSpan.Zero;
    }
}

private void EndSessionAfterSleep(DateTimeOffset now)
{
    DateTimeOffset lastTick;
    TimeSpan recorded;
    lock (_gate)
    {
        if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
        {
            return;
        }

        lastTick = last;
        recorded = _lastTickElapsed;
    }

    Log.Info($"No check for {(now - lastTick).TotalMinutes:0.#} min (the computer slept or Earshot was paused): the meeting ends at {lastTick:HH:mm:ss}; if the microphone is still in use, a new one starts now.");
    EndSessionAt(lastTick, recorded);
}
```

- No fim de cada tick, `RememberTick` salva o horário e quanto foi gravado.
- No início do tick seguinte, se passaram mais de 60 s (um intervalo normal é de 2 s), o computador suspendeu. A
  reunião **termina no último tick**, e as suas faixas são **cortadas no comprimento gravado naquele momento**.

```csharp
private void EndSessionAt(DateTimeOffset endedAt, TimeSpan recorded)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = endedAt;
    session.CutTo = recorded;
    var (stopped, _) = ReleaseLive();

    // The meeting may be deleted: let the live transcription let go of its files first.
    WaitForLive(stopped);
    Finish(session, discardIfShort: true);
}
```

O mesmo tick então chama `tracker.Update`: o app de reunião ainda está com o microfone, o tracker diz `None`,
`_current` agora é null, e o caso "iniciar de novo" abre uma nova sessão. O README descreve o resultado ("a new one
starts on wake-up if the call is still going").

```mermaid
sequenceDiagram
    participant Loop as Laço de polling
    participant Rec as Gravador
    participant Disk as Pasta da sessão
    Loop->>Loop: tick às 14:20:00, RememberTick(gravado 20:00)
    Note over Loop,Rec: Tampa fechada 45 min: processo congelado
    Loop->>Loop: tick às 15:05:02: intervalo > 60 s
    Loop->>Rec: DetachCurrent (Stop, Dispose)
    Loop->>Disk: EndedAt = 14:20:00, CutTo = 20:00 (a fila corta as faixas)
    Loop->>Loop: Finish -> fila de transcrição
    Loop->>Loop: tracker.Update: app ainda segura o microfone, None
    Loop->>Rec: StartSession: nova reunião a partir de 15:05:02
```

*(Os horários são ilustrativos.)* Teste: `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it`
usa um relógio `JumpingTime` cujo `Offset` salta 45 minutos.

### Encerrando uma reunião: `EndSession`, `DetachCurrent`, `Finish`

```csharp
private void EndSession(bool discardIfShort)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = _time.GetLocalNow();
    var (stopped, _) = ReleaseLive();
    if (discardIfShort && !stopped.IsCompleted)
    {
        // The meeting may be deleted: let the live transcription let go of its files first.
        WaitForLive(stopped);
    }

    Finish(session, discardIfShort);
}
```

`DetachCurrent` é o **único** lugar que tira a sessão do motor, sob `_gate`. Ele para o gravador (um erro é
registrado no log, nunca lançado), sempre o libera (`finally`), limpa `_recorder`, `_current`, `_micDeviceId`,
`_outputDeviceId` e muda o estado de `Recording` de volta para `Listening` (mas deixa `Paused` como está). Como é
atômico, dois chamadores
competindo (o laço de polling encerrando uma reunião enquanto o ícone perto do relógio a descarta) não podem os dois
pegar a sessão: o segundo recebe null e não faz nada.

`Finish` decide o destino da sessão:

```csharp
private void Finish(SessionInfo session, bool discardIfShort)
{
    if (discardIfShort && session.Screenshots.Count == 0 && session.Duration < TimeSpan.FromSeconds(_options.Trigger.MinSessionSeconds))
    {
        Log.Info($"Session {session.Id} lasted {session.Duration.TotalSeconds:0}s (< {_options.Trigger.MinSessionSeconds}s): discarded.");
        TellRecordingEnded(session, discarded: true);
        SessionStore.Delete(session);
        return;
    }

    TellRecordingEnded(session, discarded: false);
    RequeuePending(session);
}
```

Uma sessão mais curta que `MinSessionSeconds` (60 s) é apagada, **a menos que tenha capturas de tela**: o usuário
pediu por elas, então é uma reunião (commit `98a8412`). Todo o resto é marcado como `Pending`, salvo e enfileirado.
Nos dois casos, o companheiro é avisado antes (`TellRecordingEnded`, veja [O companheiro](#o-companheiro-companion-meetingcompanioncs)).

```mermaid
sequenceDiagram
    participant Loop as Laço de polling
    participant Eng as RecordingEngine
    participant Live as LiveTranscription
    participant Store as SessionStore
    participant W as Worker
    participant ST as SessionTranscriber
    Loop->>Eng: tracker diz Ended
    Eng->>Eng: DetachCurrent (gravador parado)
    Eng->>Live: StopLive (cancela passada, descarrega modelo)
    Eng->>Eng: Finish: longa o bastante?
    Eng->>Store: Status = Pending, Save
    Eng->>W: Channel.TryWrite(session)
    W->>Eng: BeginTranscribing
    W->>Live: await StopLive (já parada)
    W->>ST: TranscribeAsync(progress)
    ST->>Store: Transcribing, Attempts++
    ST-->>W: caminho da transcrição (Done)
    W->>W: evento TranscriptWritten, SessionHook (sem await)
    W->>W: detalhes (se Details.Generate)
```

### Descartando: `DiscardCurrent` e `DiscardCurrentSession`

"Don't record this meeting" (no ícone perto do relógio, `earshot skip`, o app) chama `DiscardCurrent`:

```csharp
public bool DiscardCurrent()
{
    lock (_gate)
    {
        if (_current is null)
        {
            return false;
        }

        if (!_current.Continuous)
        {
            _skipCurrentMeeting = true;
        }
    }

    DiscardCurrentSession();
    return true;
}
```

- `_skipCurrentMeeting = true` bloqueia o `StartSession` até o tracker dizer que a reunião terminou ou trocou; do
  contrário, o caso "iniciar de novo" reiniciaria a gravação 2 segundos depois, já que o app ainda está com o
  microfone. No modo contínuo não existe "reunião" para pular, então o próximo bloco começa na hora.
- `DiscardCurrentSession` desconecta a sessão, espera o Whisper soltar os arquivos, avisa o companheiro
  (`TellRecordingEnded(session, discarded: true)`: a detecção de tarefas esquece a reunião), apaga as capturas de tela (elas
  já ficam na pasta de transcrições) e a pasta reservada vazia (`DeleteScreenshots`), depois a pasta da sessão, e
  agenda uma segunda exclusão para depois de uma janela de diarização em andamento (que, do contrário, recriaria o
  seu arquivo de cache na pasta).

O valor de retorno (`false` quando nada foi gravado) permite que o `earshot skip` diga "nothing to skip". Teste:
`RecordingEnginePauseTests.Discarding_deletes_the_meeting_and_records_nothing_until_the_next_one`.

### A pausa (`RecordingEngine.Pause.cs`)

O commit `f13cf13` acrescentou "Pause recording for 1 hour" ao ícone perto do relógio e `earshot pause` / `resume`.

```csharp
public void Pause(TimeSpan duration) => PauseUntil(_time.GetLocalNow() + duration, save: true);

private void PauseUntil(DateTimeOffset until, bool save)
{
    lock (_gate)
    {
        _pausedUntil = until;
    }

    EndSession(discardIfShort: true);
    SetState(EngineState.Paused);
    if (save)
    {
        SavePause();
    }

    Log.Info($"Recording paused until {until:HH:mm}.");
}
```

1. `_pausedUntil` é definido **primeiro**, sob o lock: a partir desse momento o `StartSession` se recusa a iniciar,
   então o laço de polling não consegue enfiar uma nova sessão entre as duas linhas seguintes.
2. A reunião sendo gravada termina normalmente e **é transcrita** (a menos que seja mais curta que
   `MinSessionSeconds` e sem capturas de tela, como qualquer reunião que termina).
3. Estado `Paused`; `pause.json` salvo (`SavePause` grava `_pausedUntil`, ou apaga o arquivo quando é null).

`Resume()` limpa `_pausedUntil`, muda `Paused` para `Listening` e salva (apaga o `pause.json`). A consulta seguinte
começa a gravar a reunião que ainda está com o microfone, pelo caso "iniciar de novo". `EndPauseWhenDue(now)` chama
`Resume()` quando o tempo acaba.

**Entre processos e reinícios**, a fonte da verdade é o `pause.json`:

```csharp
public void ApplySavedPause()
{
    if (_stateDirectory is null)
    {
        return;
    }

    var until = PauseState.Read(_stateDirectory);
    if (until is { } value && value > _time.GetLocalNow())
    {
        DateTimeOffset? current;
        lock (_gate)
        {
            current = _pausedUntil;
        }

        if (current != value)
        {
            PauseUntil(value, save: false);
        }
    }
    else
    {
        Resume();
        PauseState.Clear(_stateDirectory);
    }
}
```

Ele roda na partida (`RunAsync`) e a cada vez que outro processo sinaliza o evento nomeado de "recarga da pausa"
(`EngineControl.ListenForPauseReload(engine.ApplySavedPause)` no `RunCommand`). O `earshot pause` e o
`EngineClient.Pause` do app gravam o `pause.json` e depois sinalizam; o `earshot resume` o apaga e sinaliza. Uma
data futura no arquivo significa "fique pausado até lá" (`save: false`: o arquivo já diz isso); uma data ausente ou
passada significa "retome" (e um arquivo velho é removido). Teste:
`RecordingEnginePauseTests.Pausing_keeps_what_was_recorded_and_records_nothing_until_resumed` reinicia um segundo
motor na mesma pasta de estado e verifica que ele continua pausado.

### A fila de transcrição (`RecordingEngine.Queue.cs`)

> 📖 [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md) explica o `Channel<T>` do zero.

#### `RecoverUnfinished` e `LastWrite`

```csharp
private void RecoverUnfinished()
{
    foreach (var session in _store.FindUnfinished())
    {
        if (session.Status == SessionStatus.Transcribing && session.Attempts >= SessionStore.MaxAttempts)
        {
            // Earshot died while transcribing it, every time: stop retrying at each start (a crash loop),
            // keep the audio, and let the user retry it.
            session.Status = SessionStatus.Failed;
            session.Error ??= "Earshot stopped while transcribing this meeting.";
            _store.Save(session);
            Log.Warning($"Session {session.Id} was interrupted during transcription {session.Attempts} times: marked as failed.");
            continue;
        }

        if (session.Status == SessionStatus.Recording)
        {
            // The process died mid-recording: the audio up to that point is on disk.
            session.EndedAt ??= LastWrite(session);
        }

        Log.Info($"Resuming unfinished session {session.Id}.");
        RequeuePending(session);
    }
}
```

- `FindUnfinished` devolve as sessões em `Recording`, `Pending` ou `Transcribing`, das mais antigas para as mais
  novas.
- **A proteção contra loop de crash** (commit `1faac82`): uma sessão encontrada em `Transcribing` significa que o
  Earshot morreu *enquanto a transcrevia*. `Attempts` foi incrementado no início daquela tentativa e nunca
  decrementado, então um crash conta como uma tentativa. Depois de 3 mortes assim, a sessão é marcada como `Failed`
  em vez de ser tentada de novo a cada partida (uma faixa corrompida que derruba a biblioteca nativa do Whisper
  derrubaria o Earshot para sempre).
- Uma sessão ainda em `Recording` significa que o Earshot morreu no meio de uma reunião: os WAVs estão no disco (eles
  são gravados de forma segura contra crashes, veja [Core: áudio](core-audio.md)), e o horário de fim é tirado da
  hora da última escrita do WAV mais recente (`LastWrite`), ou do horário de início se não houver nenhum.

#### `RequeuePending` e `Enqueue`

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);
    Enqueue(session);
}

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

**Salvar primeiro, enfileirar depois**: se o Earshot morrer logo em seguida, a sessão está `Pending` no disco e é
recuperada. `_waiting` recebe a sessão *antes* do `TryWrite` para que o worker (que remove de `_waiting` quando pega
um item) nunca remova algo que ainda não foi acrescentado. O `TryWrite` em um channel ilimitado só falha quando o
channel foi completado (desligamento); nesse caso o espelho é desfeito e a sessão simplesmente fica `Pending` no
disco.

#### `WorkerLoopAsync`

```csharp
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
        if (written is not null && Companion is { } companion)
        {
            _ = TellTranscribedAsync(companion, session, written, cancellationToken);
        }

        if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
        {
            await WriteDetailsAsync(written, cancellationToken);
        }
    }
}
```

- `TellTranscribedAsync` roda **ao lado** da fila (`_ =`, nunca aguardado): a leitura final da transcrição pela
  detecção de tarefas pode chamar um modelo de linguagem, e a próxima reunião não deve esperar por ela. Uma falha vai
  para o log e um cancelamento é ignorado.
- `ReadAllAsync(CancellationToken.None)` lê até o channel estar **completado e vazio**; não está amarrado ao token de
  desligamento, então o laço só termina depois que `RunAsync` chamou `TryComplete()`.
- Depois do desligamento, os itens restantes são drenados sem trabalho (`continue`): eles estão `Pending` no disco.
- Uma reunião por vez: o próximo item só é lido depois que `TranscribeQueuedAsync` e os detalhes terminaram. Os
  detalhes rodam na mesma fila "so meetings are handled one at a time" (o comentário em `DescribeAsync`; commit
  `db5b6a5`). Por construção, portanto, o modelo de linguagem dos detalhes nunca roda ao mesmo tempo que uma
  transcrição Whisper da fila (uma passada ao vivo da reunião sendo gravada ainda pode). O modelo da detecção de
  tarefas fica fora da fila e pode rodar ao lado dos dois.

#### `TranscribeQueuedAsync`

```csharp
private async Task<string?> TranscribeQueuedAsync(SessionInfo session, CancellationToken cancellationToken)
{
    string? written = null;
    BeginTranscribing(session);
    try
    {
        // One model at a time: stop transcribing the meeting being recorded (it resumes afterwards).
        await StopLive();
        if (session.CutTo is not null)
        {
            await WaitForTracksAsync(cancellationToken);
        }

        var path = await _transcriber.TranscribeAsync(
            session, writeWhenEmpty: !session.Continuous, new InlineProgress<TranscriptionProgress>(OnProgress), cancellationToken);
        if (path is not null)
        {
            written = path;
            lock (_gate)
            {
                _lastTranscript = path;
            }

            TranscriptWritten?.Invoke(path);
        }

        if (path is not null || !_options.Transcription.Enabled)
        {
            _ = SessionHook.RunAsync(_options.Output.OnSessionComplete, session, path, CancellationToken.None);
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
        RecordFailure(session, ex, cancellationToken);
    }
    finally
    {
        EndTranscribing();
    }

    return written;
}
```

- `BeginTranscribing` define `_transcribingSession` (para que `IsBusy` seja verdadeiro e `TranscribeWhileRecording`
  fique desligado) e zera a fase.
- `await StopLive()`: se a reunião sendo gravada *agora* tem uma passada ao vivo, ela é parada e o seu modelo
  descarregado antes de o modelo da reunião da fila ser carregado. A passada ao vivo é reiniciada pelo laço de
  polling quando a fila esvazia de novo; graças aos caches, nada do que foi feito se perde.
- `writeWhenEmpty: !session.Continuous`: uma reunião de verdade sempre ganha um arquivo ("_No speech detected._"),
  um bloco contínuo silencioso não ganha nenhum.
- `InlineProgress` (e não `Progress<T>`) para que os relatórios de fase cheguem em ordem (veja
  [`InlineProgress`](#inlineprogresst)).
- `TranscriptWritten` é um evento C# disparado depois que um arquivo é gravado. Só o harness de testes o assina.
- **O hook** roda quando uma transcrição foi gravada, ou quando a transcrição está desligada (só gravar: o áudio foi
  salvo). Ele *não é aguardado* (`_ =`): um comando lento não pode segurar a fila. Ele recebe
  `CancellationToken.None` para também não ser cortado pelo desligamento do Earshot.
- `OperationCanceledException` é engolida: desligamento. O transcritor já devolveu a sessão a `Pending`.
- Qualquer outra exceção vai para `RecordFailure`.

#### Falhas: `RecordFailure`, `RetryLaterAsync`

O `SessionTranscriber` já decidiu o status antes de lançar a exceção: `Pending` se restam tentativas, `Failed` na
terceira tentativa (`SessionStore.MaxAttempts = 3`). O motor só reage:

```csharp
private void RecordFailure(SessionInfo session, Exception ex, CancellationToken cancellationToken)
{
    lock (_gate)
    {
        if (session.Status == SessionStatus.Failed)
        {
            _failed.RemoveAll(s => s.Id == session.Id);
            _failed.Add(session);
            _lastError = $"Could not transcribe the meeting of {session.StartedAt:dd/MM HH:mm} ({session.App}) after {session.Attempts} attempts: {ex.Message.TrimEnd('.')}. " +
                         "Its audio is kept: retry from the tray menu or with 'earshot retry'.";
        }
        else
        {
            _lastError = $"Transcription failed for {session.Id} (attempt {session.Attempts}, trying again shortly): {ex.Message}";
        }
    }

    if (session.Status == SessionStatus.Pending)
    {
        _ = RetryLaterAsync(session, cancellationToken);
    }
}

private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
{
    try
    {
        await Task.Delay(RetryDelay, _time, cancellationToken);
        Enqueue(session);
    }
    catch (OperationCanceledException)
    {
    }
}
```

Uma tentativa que falhou volta para a fila depois de 30 s (em segundo plano, então a fila segue com a próxima
reunião). Uma terceira falha coloca a reunião em `_failed`: o ícone perto do relógio mostra uma notificação e
"Retry failed transcriptions (N)"; a retenção nunca apaga o seu áudio (veja [Core: retenção](core-retention.md)).

#### `RetryFailed`

```csharp
public int RetryFailed()
{
    var failed = _store.FindFailed();
    lock (_gate)
    {
        _failed.Clear();
        if (failed.Count > 0)
        {
            _lastError = null;
        }
    }

    foreach (var session in failed)
    {
        session.Attempts = 0;
        session.Error = null;
        Log.Info($"Retrying the transcription of {session.Id}.");
        RequeuePending(session);
    }

    return failed.Count;
}
```

Lê as sessões com falha **do disco** (então as marcadas como falha por uma execução anterior entram também), dá a
cada uma três tentativas novas e a coloca na fila. Chamado pelo ícone perto do relógio, pelo listener de IPC
(`earshot retry` com o Earshot rodando) e pelo app. Teste:
`RecordingEngineRetryTests.Retrying_transcribes_failed_meetings_again` (também verifica que uma segunda chamada
devolve 0).

#### Progresso: `BeginTranscribing`, `OnProgress`, `EndTranscribing`

`OnProgress` guarda o `TranscriptionProgress` mais recente e, quando a **fase muda**, a hora em que ela mudou
(`_phaseStartedAt`, em UTC). O dashboard estima o "tempo restante" a partir de quanto tempo a fase atual já durou e
de quanto ela avançou (`QueueEntry.Remaining`). `EndTranscribing` limpa os três campos no `finally`.

#### Detalhes: `WriteDetailsAsync` e `DescribeAsync`

Depois de uma transcrição, quando `Details.Generate` está ligado, `_describe(transcriptPath, token)` roda. O padrão,
`DescribeAsync`, primeiro pergunta a `DetailsGenerator.Problem(_options)` (modelo ausente, sem chave de API...) e só
registra um aviso se faltar algo; caso contrário, chama `DetailsGenerator.DescribeAllAsync` para aquela
transcrição. `WriteDetailsAsync` registra qualquer falha e deixa a fila seguir (teste:
`RecordingEngineHandOffTests.Writes_the_meetings_details_after_its_transcript_when_asked`, cujo fake lança exceção
na segunda reunião). Como os detalhes são feitos está em [Core: detalhes](core-details.md).

### Threads e o lock (Por dentro do motor)

| Código | Roda em |
|---|---|
| `MicActivityLoopAsync` / `ContinuousLoopAsync` | Uma thread do thread pool, retomada depois de cada `WaitForNextTickAsync`. Nunca dois ticks ao mesmo tempo. |
| `WorkerLoopAsync` | Outro fluxo do thread pool (`Task.Run`). |
| Passadas e diarização da `LiveTranscription` | Seus próprios `Task.Run`s. |
| `Companion.OnLivePass`, `TellTranscribedAsync` | A thread da passada ao vivo (o companheiro inicia a sua própria task e retorna); um fluxo ao lado do worker, nunca aguardado. |
| `Companion.Pace`, `TellRecordingEnded` | O laço de polling (`Pace` sob `_gate`, então precisa ser rápido), ou quem descarta a reunião. |
| `Pause`, `DiscardCurrent`, `RetryFailed`, `SaveScreenshot` | A thread que os chamar: o `Task.Run` do ícone perto do relógio, uma thread de listener de IPC, a thread do atalho. |
| `Status`, `IsBusy` | O publicador de status (a cada segundo) e o laço de atualização. |

Todos os campos compartilhados são lidos e escritos sob `_gate` (um `System.Threading.Lock` do .NET 9+; `lock (_gate)`
sobre ele compila para o seu eficiente `EnterScope`). Trabalho lento (leitura de janelas Win32, Whisper, exclusão de
arquivos de uma reunião descartada) é feito **fora** do lock, então o status nunca congela por muito tempo. O lock
nunca é mantido durante um await (o C# proíbe `await` dentro de `lock`).

## `SessionStatus` (enum), `SessionInfo`, `SessionTrack`, `SessionScreenshot`

[`SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs).

`SessionStatus`: `Recording`, `Pending`, `Transcribing`, `Done`, `Failed` (diagrama acima). Ele é serializado como
string (`[JsonConverter(typeof(JsonStringEnumConverter<SessionStatus>))]`) para que o arquivo continue legível e
reordenar o enum nunca corrompa arquivos antigos.

`SessionInfo` é uma gravação, salva como `session.json` na sua pasta. Um arquivo tem esta cara (formato tirado do
código, valores *ilustrativos*; os nomes das propriedades estão em PascalCase porque `ConfigStore.JsonOptions` não
tem política de nomes):

```json
{
  "Id": "20261205-140000-ms-teams",
  "App": "ms-teams",
  "Title": "Sprint Review",
  "StartedAt": "2026-12-05T14:00:00-03:00",
  "EndedAt": "2026-12-05T14:42:10-03:00",
  "CutTo": null,
  "Status": "Done",
  "Attempts": 1,
  "Continuous": false,
  "Tracks": [
    { "Kind": "Me", "FileName": "me.wav" },
    { "Kind": "Others", "FileName": "others.wav" }
  ],
  "Screenshots": [],
  "OutputBase": null,
  "TranscriptPath": "C:\\Users\\you\\Documents\\Earshot\\Transcripts\\2026-12-05\\1400-ms-teams-sprint-review.md",
  "Error": null
}
```

| Membro | Observações |
|---|---|
| `Id`, `App`, `StartedAt`, `Continuous` | `init`: fixados na criação. |
| `Title` | Nome da reunião tirado da janela, ou null. |
| `EndedAt` | Null durante a gravação. |
| `CutTo` | Quanto das faixas é a reunião, ou null (tudo). Fica salvo, então a reunião é cortada mesmo que o Earshot reinicie antes de transcrevê-la. |
| `Status`, `Attempts`, `Error` | Estado na fila. |
| `Tracks` | `SessionTrack(Kind, FileName)`: `TrackKind.Me` / `Others` e o nome do WAV. |
| `Screenshots` | `SessionScreenshot(Offset, FileName, Window)`. |
| `OutputBase` | O caminho da transcrição *sem extensão*, reservado pela primeira captura de tela (veja `SessionStore.AddScreenshot`). |
| `TranscriptPath` | Onde a transcrição foi gravada. |
| `Directory` | `[JsonIgnore]`: definido ao carregar, então mover a pasta (`recordings move`) não exige regravar. |
| `Duration` | `[JsonIgnore]`: `(EndedAt ?? Now) - StartedAt` — cresce durante a gravação. Usado na verificação de "curta demais". |
| `RecordedLength` | `[JsonIgnore]`: `(EndedAt ?? StartedAt) - StartedAt` — zero durante a gravação (commit `37bc899`), usado para as entradas da fila e de falhas. |
| `TrackPath(track)` | `Path.Combine(Directory, track.FileName)` (commit `ced072a`: "a session says where each of its tracks is"). |

`SessionScreenshot.FullPath(session)` lida com o histórico: desde o commit `98a8412` o `FileName` é um caminho
completo na pasta de transcrições; sessões gravadas pela 0.1.10 tinham um nome relativo à pasta da sessão, e
`Path.IsPathRooted` diferencia os dois (teste `SessionStoreTests.Screenshots_saved_by_0_1_10_are_relative_to_the_session`).

## `SessionStore`

A pasta de todas as sessões (`Output.AudioDir`). Constantes: `FileName = "session.json"`, `MaxAttempts = 3`.

| Método | O que faz |
|---|---|
| `Create(app, startedAt, continuous)` | Id = `yyyyMMdd-HHmmss-<app>` (app passado por `FileNameTemplate.SanitizeSegment`), pasta única (`-2`, `-3`... em caso de conflito), status `Recording`, salvo na hora. |
| `Save(session)` | `SafeFile.WriteAllTextAtomic(session.json, ...)`: um leitor (ou um crash) nunca vê meio arquivo. Veja [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md). |
| `AddScreenshot(...)` | A primeira chamada reserva `OutputBase` com `TranscriptWriter.ReserveBasePath` (para que as imagens vão direto para `2026-12-02/1510-chrome/`), grava `00-12-34.png` (tornado único), registra e salva. |
| `ScreenshotFileName(offset)` | `FormatTime(offset)` com `:` trocado por `-`: `00-12-34`. |
| `Load(directory)` | Lê o `session.json`; null quando ausente ou com JSON inválido (uma pasta quebrada é ignorada, não é fatal). Define `Directory`. |
| `FindUnfinished()` | `Recording`, `Pending`, `Transcribing`. |
| `FindFailed()` | `Failed`. |
| `All()` | Toda sessão que puder ser carregada, ordenada por `StartedAt`. |
| `MoveAll(destination, progress)` | `earshot recordings move`: move cada pasta (renomeia no mesmo disco; copia e apaga entre discos), religa a linha `audio:` de cada transcrição (`TranscriptWriter.RelinkAudio`). |
| `Delete(session)` | Exclusão recursiva; erros de I/O e de acesso ignorados. |

## `SessionTranscriber`

[`SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs). Transforma uma sessão
terminada em uma transcrição. Usado pelo worker do motor, pelo `earshot retry` no próprio processo e pelo
`earshot record`. `SessionTranscriber.For(options, store)` monta o de produção (Whisper + vozes conhecidas).

Parâmetros do construtor (um primary constructor do C# 12): options, store, a factory de transcritor, e factories
opcionais de diarizador, vozes e embedder (null = as do sherpa-onnx). Existem duas factories de diarizador: a normal
e uma *ao vivo* (`background: true`, menos threads de CPU, para que a chamada mantenha a sua CPU).

Constantes: `JoinGap = 2 s` (linhas da mesma pessoa mais próximas que isso são unidas), `TranscribeStep = 1`,
`DiarizeStep = 2`.

### `TranscribeAsync` linha por linha

```csharp
public async Task<string?> TranscribeAsync(SessionInfo session, bool writeWhenEmpty, IProgress<TranscriptionProgress>? progress, CancellationToken cancellationToken)
{
    session.Status = SessionStatus.Transcribing;
    session.Attempts++;
    session.Error = null;
    store.Save(session);
```

A tentativa é **contada e salva antes de qualquer trabalho**. É isso que torna possível a proteção contra loop de
crash.

```csharp
    try
    {
        var tracks = session.Tracks.Where(t => File.Exists(session.TrackPath(t))).ToList();
        if (session.CutTo is { } length)
        {
            CutTracks(session, tracks, length);
        }

        if (!options.Transcription.Enabled)
        {
            SaveRecordingOnly(session, tracks, progress);
            return null;
        }
```

Com `CutTo` definido, `CutTracks` antes corta cada faixa nesse tamanho (`WavFile.Truncate`); a que não puder ser
cortada vai para o log e é transcrita inteira.

Só faixas cujo arquivo existe (um loopback ausente é tolerado). O modo só gravar (commit `8873025`) pula o Whisper
por completo: `SaveRecordingOnly` conserta os cabeçalhos WAV, exporta `Output.TranscriptAudio` para a pasta da
sessão como `meeting.mp3` / `meeting.me.mp3`..., apaga os WAVs quando `KeepAudio` está desligado **e** a exportação
produziu algo, e marca a sessão como `Done` sem transcrição.

```csharp
        var steps = DiarizationTargets(tracks).Count > 0 ? DiarizeStep : TranscribeStep;
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Transcribing, 0, TranscribeStep, steps));
        var (segments, runtime) = await TranscribeTracksAsync(session, tracks, steps, progress, cancellationToken);
```

O trabalho tem 1 etapa, ou 2 quando alguma faixa vai ser diarizada. `TranscribeTracksAsync` cria um transcritor
(`using`, então o seu modelo é liberado no fim) e, para cada faixa: conserta o cabeçalho WAV (um crash deixa os
campos de tamanho errados) e chama `TranscribeTrackAsync(path, label, trackProgress, useCache: true, ...)`. O rótulo
é o genérico: `Output.MeLabel` para o microfone, `Output.OthersLabel` para o loopback. `useCache: true` é o que
reaproveita os trechos das passadas ao vivo. Cada faixa informa a sua parte: `(index + p) / tracks.Count`, então
duas faixas vão de 0 → 0.5 → 1. Ele devolve todos os segmentos e `transcriber.LoadedRuntime` (CUDA, Vulkan,
CPU...) para o front matter.

```csharp
        IReadOnlyList<TranscriptSegment> cleaned = options.Transcription.RemoveEcho
            ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
            : segments;
        cleaned = Diarize(session, tracks, cleaned, progress, cancellationToken);
```

A remoção de eco descarta linhas "Me" que são só o som dos alto-falantes captado pelo microfone (veja
[Alucinações e eco](../08-concepts/hallucinations-and-echo.md)). Ela roda **antes** da diarização, enquanto os
rótulos ainda são os genéricos "Me" / "Others" que o filtro procura. `Diarize` substitui o rótulo genérico das
faixas diarizadas por "Speaker 1", "Speaker 2" ou o nome de uma pessoa conhecida; qualquer falha ali é registrada
no log e os rótulos genéricos são mantidos: **a diarização nunca pode fazer uma transcrição se perder**.

```csharp
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Saving, 0, steps, steps));
        var merged = TranscriptMerger.Merge(cleaned, JoinGap);
        var images = session.Screenshots
            .Select(s => new TranscriptImage(s.Offset, s.FullPath(session), s.Window))
            .Where(i => File.Exists(i.Source))
            .ToList();
        var transcriptPath = merged.Count > 0 || images.Count > 0 || writeWhenEmpty
            ? WriteTranscript(session, merged, images, runtime)
            : null;
```

`TranscriptMerger.Merge` ordena todos os segmentos por tempo e junta segmentos consecutivos da mesma pessoa a menos
de 2 s de distância em um parágrafo. Capturas de tela ainda no disco viram `TranscriptImage`s. Uma transcrição é
gravada quando há fala, uma imagem, ou quando quem chama quer uma de qualquer jeito.

`WriteTranscript` monta o `TranscriptMetadata` (app, início, fim, idioma resolvido a partir dos segmentos quando é
`auto` — commit `1473a1c` —, nome do modelo ou nome do arquivo, runtime, a pasta da sessão como `audio:` quando
`KeepAudio`, título) e chama `TranscriptWriter.Write` com o `OutputBase` reservado e um callback que exporta o áudio
da reunião ao lado da transcrição, com o seu nome final (veja [Core: saída](core-output.md)).

```csharp
        session.Status = SessionStatus.Done;
        session.TranscriptPath = transcriptPath;
        store.Save(session);
        Log.Info(transcriptPath is null
            ? $"Session {session.Id}: no speech, nothing written."
            : EngineEvents.TranscriptWritten(session.Id, merged.Count, images.Count));

        if (!options.Audio.KeepAudio)
        {
            SessionStore.Delete(session);
        }

        return transcriptPath;
    }
```

`Done` só é salvo **depois** que a transcrição existe. Com `KeepAudio` desligado, a pasta da sessão (WAVs, caches,
`session.json`) é apagada na hora; o hook então recebe um `EARSHOT_SESSION_DIR` que não existe mais (o README avisa
isso, e o `SessionHook` usa o perfil do usuário como diretório de trabalho alternativo).

```csharp
    catch (OperationCanceledException)
    {
        // Interrupted (shutdown): leave it pending so it resumes next time.
        session.Status = SessionStatus.Pending;
        session.Attempts--;
        store.Save(session);
        throw;
    }
    catch (Exception ex)
    {
        session.Error = ex.Message;
        session.Status = session.Attempts >= SessionStore.MaxAttempts ? SessionStatus.Failed : SessionStatus.Pending;
        store.Save(session);
        Log.Error($"Session {session.Id}: transcription failed (attempt {session.Attempts}).", ex);
        throw;
    }
}
```

Um desligamento **devolve a tentativa** (`Attempts--`): parar o Earshot três vezes durante uma transcrição não pode
marcar uma reunião como falha. Um erro de verdade mantém a tentativa e decide entre `Pending` e `Failed`. Os dois
relançam a exceção, para que quem chamou decida o que dizer ao usuário.

### Auxiliares de diarização

| Método | O que faz |
|---|---|
| `DiarizationTargets(tracks)` | Faixas `Others` quando `Transcription.Diarization`; faixas `Me` quando `DiarizeMicrophone`. |
| `DiarizationPaths(session)` | Os caminhos desses arquivos, pedidos pela `LiveTranscription` a cada passada (as configurações podem mudar no meio da reunião). |
| `CreateLiveDiarizer()` | O diarizador em segundo plano para as janelas ao vivo. |
| `Diarize(...)` | Informa o progresso de `Diarizing` por faixa-alvo, chama `DiarizeTrack`; captura tudo, exceto cancelamento. |
| `DiarizeTrack(...)` | Encontra os segmentos com o rótulo genérico da faixa, obtém os turnos de fala, as impressões de voz e os nomes conhecidos, e então `SpeakerAssigner.Assign` os renomeia. No microfone de uma reunião com várias faixas, o template vira `"Me / Speaker {n}"`. Salva as impressões de voz ao lado do áudio (`MeetingVoices.Save`) para que `earshot voices add --transcript` possa aprender uma voz depois. |
| `VoicePrints(...)` | Um embedding por falante (só quando há uma biblioteca de vozes configurada); uma falha só custa os nomes. |
| `RecognizeVoices(...)` | Carrega a `VoiceLibrary`, associa impressões acima de `Transcription.VoiceThreshold`, registra no log quem foi reconhecido. |

Os algoritmos são explicados em [Core: diarização](core-diarization.md) e em
[Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md).

## `LiveTranscription`

[`LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs), `internal sealed`.
Transcreve a reunião sendo gravada, **um pouco atrás**, no cache de cada faixa, e diariza as faixas que precisam,
para que no fim só sobrem os últimos minutos. O commit `8679dc9` mediu isso em uma reunião de 22 minutos: a passada
final levou 6 s em vez de 138 s, com 389 segmentos idênticos. O commit `5ca507b` acrescentou a diarização ao vivo:
depois de uma chamada de 75 minutos, a transcrição ficou pronta 99 s após o fim, em vez de cerca de 12 minutos.

Dois parâmetros opcionais do construtor existem para um companheiro: `labelOf` (o rótulo da fala de uma faixa, "Me"
ou "Others") e `passed` (chamado depois de cada passada com o que já foi transcrito). O motor só os passa quando tem
um `Companion`.

Estado: `_stop` (um `CancellationTokenSource` para toda a transcrição ao vivo), `_transcriber`, `_diarizer`
(carregados no primeiro uso, mantidos até `StopAsync`), `_pass`, `_diarizing` (as tasks em execução), contadores de
falha, e os públicos `LastPass`, `LastDiarization`, `Covered`, `Passes`, `Diarized`, `Transcript` (um
`LiveTranscript`, vazio antes da primeira passada).

```csharp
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

Uma passada por vez; nunca depois de `StopAsync`; nunca depois de 3 falhas (`MaxFailures`): o que não for transcrito
ao vivo simplesmente é transcrito no fim.

`PassAsync` carrega o transcritor uma vez, chama `PretranscribeAsync(path, speaker, margin, token)` para cada faixa
existente (que transcreve trechos completos até `margin` antes do fim do que já foi gravado — por padrão 30 s,
`PcmTrackReader.LiveMargin` em [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) — porque a fala bem no
fim pode continuar). Cada chamada devolve um `LiveTrackPass(Covered, Segments)` (veja
[Core: transcrição](core-transcription.md)); a passada registra `Covered = MinCovered(covered)`:

```csharp
internal static TimeSpan MinCovered(IReadOnlyCollection<TimeSpan> tracks)
{
    var least = tracks.Count == 0 ? TimeSpan.MaxValue : tracks.Min();
    return least == TimeSpan.MaxValue ? TimeSpan.Zero : least;
}
```

"A reunião só está pronta até onde a sua faixa mais lenta está" (teste `QueueProgressTests.A_live_pass_is_as_far_as_its_slowest_track`).
Com `passed` definido, ela então monta o `Transcript` com `Merge`: o eco da reunião no microfone é removido
(`EchoFilter.Remove`, quando `labelOf` é conhecido), e as falas consecutivas de cada pessoa a menos de 2 s uma da
outra são juntadas, em ordem de tempo (`TranscriptMerger.Merge`, `JoinGap`). `Notify` o entrega a `passed`; o que
isso lançar vai para o log ("quem acompanha a reunião nunca pode parar a sua transcrição").
Depois, só quando a passada foi pedida com `diarize`, `StartDiarizing()` dispara o `Prediarize` nas faixas
diarizadas, em uma task própria, a menos que uma já esteja rodando ou tenha falhado 3 vezes. A diarização roda na CPU
ao lado do Whisper na GPU.

`StopAsync` cancela `_stop`, aguarda a passada, libera o transcritor (soltando a VRAM) e agenda a liberação do
diarizador (e de `_stop`) **depois** que a janela em andamento terminar: uma janela não pode ser interrompida. Ele
registra no log até onde a transcrição ao vivo chegou.

```mermaid
sequenceDiagram
    participant Loop as Laço de polling
    participant Live as LiveTranscription
    participant W as Worker
    Loop->>Live: 2:00 gravados: TryStartPass (passada 1)
    Live->>Live: PretranscribeAsync(me.wav), (others.wav)
    Live->>Live: StartDiarizing (CPU, ao lado)
    Loop->>Live: 4:00 gravados: TryStartPass (passada 2)
    Note over W: outra reunião está na fila
    W->>Live: StopLive: cancela passada, descarrega modelo
    Note over Loop: nenhuma passada ao vivo enquanto a fila está ocupada
    W->>W: transcreve a reunião da fila
    Loop->>Live: fila vazia: nova LiveTranscription, passada imediata (caches reaproveitados)
```

Teste: `RecordingEngineLiveTranscriptionTests.Transcribes_a_long_meeting_while_recording_and_unloads_before_the_final_pass`
verifica a ordem exata: duas passadas ao vivo nas duas faixas, o modelo ao vivo liberado, e depois a passada final
com um transcritor novo.

## `TranscriptionPhase`, `TranscriptionProgress`, `QueueEntry`, `FailedEntry`, `InlineProgress<T>`

[`TranscriptionProgress.cs`](../../../../src/Earshot.Core/Pipeline/TranscriptionProgress.cs).

`TranscriptionPhase`: `Waiting`, `Transcribing`, `Diarizing`, `Saving`.

`TranscriptionProgress(Phase, Value, Step = 1, Steps = 1)` é um relatório. `Overall` o converte para o trabalho
inteiro, de 0 a 1:

```csharp
public double Overall
{
    get
    {
        var value = Math.Clamp(Value, 0, 1);
        return Phase switch
        {
            TranscriptionPhase.Waiting => 0,
            TranscriptionPhase.Transcribing => HasDiarization ? value * TranscribingShare : value * SavingStarts,
            TranscriptionPhase.Diarizing => TranscribingShare + (value * (SavingStarts - TranscribingShare)),
            _ => SavingStarts + (value * SavingShare),
        };
    }
}
```

Com diarização, o reconhecimento conta pelo primeiro **terço** (em uma GPU é a parte rápida; a diarização roda na
CPU e demora mais); a diarização leva a barra até 98%; salvar é o último 2%. Sem diarização, o reconhecimento vai
até 98%. Exemplo resolvido do teste `Overall_progress_gives_speech_recognition_a_third_when_speakers_are_identified`:
transcrevendo na metade, sem diarização → `0.5 × 0.98 = 0.49`; diarização concluída → `0.98`.

`Describe(phase)` dá as palavras que a CLI mostra ("Identifying speakers").

`QueueEntry` é uma linha da fila do dashboard: id, app, início, duração do áudio, fase, progresso, etapa, etapas,
início da fase. `Remaining(now)` estima o tempo restante na fase atual por uma proporção simples,
`elapsed × (1 − p) / p`, só depois que 5% estão feitos (antes disso a estimativa é ruído) e nunca para `Waiting`.
Exemplo de `Time_left_is_estimated_from_the_current_phase_once_it_has_progressed`: 25% depois de 2 minutos →
`2 × 0.75 / 0.25 = 6` minutos restantes.

`FailedEntry` é uma reunião com falha para o status (id, app, início, segundos gravados, erro).

### `InlineProgress<T>`

```csharp
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
```

O `Progress<T>` do .NET envia cada relatório para o `SynchronizationContext` capturado — ou, quando não há nenhum
(um worker em segundo plano), para o **thread pool**, onde dois relatórios podem rodar em qualquer ordem. Um
"transcribing 100%" atrasado poderia então sobrescrever "saving 0%" e a barra voltaria para trás. O `InlineProgress`
chama o callback de forma síncrona na thread que informa, então os relatórios chegam em ordem. Os callbacks que ele
envolve (`OnProgress`) são curtos e pegam o lock eles mesmos.

## `StatusEvent`, `StatusSnapshot`, `StatusFile`

[`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs).

`StatusSnapshot` é o `EngineStatus` mais o que outro processo precisa: `Version`, `ProcessId`, `UpdatedAt`, nome do
modelo, idioma, pasta de transcrições e os últimos eventos de log (`StatusEvent(Time, Level, Message)`; o hospedeiro
guarda os 8 últimos, `RunCommand.EventLines`). O seu comentário de documentação declara a regra de privacidade:
**só metadados, nunca texto de transcrição**. `From(...)` copia um `EngineStatus`; `RecordingElapsed` é guardado em
segundos (`RecordingSeconds`) para manter o JSON simples.

Os nomes de apps do usuário (`Output.AppNames`) vão junto em `AppNames`, então o painel e a bandeja, que só leem o
status, também os mostram.

`AvailableUpdate` é a versão que o gravador achou no GitHub e não instala sozinho (`Updates.AutoInstall` desligado);
null quando não há nenhuma. O app a mostra num banner.

O seu campo `Tasks` (um `TaskDetectionStatus`, null quando a detecção de tarefas está desligada), é passado
ao `From` pelo `RunCommand` a partir de `TaskDetector.Status()`: estado (`setup`, `ready`, `listening`, `paused`,
`error`, `finishing`), contagens (`Count`, `New`), `Revision`, os caminhos do arquivo de tarefas e do `live.md`, o
nome do modelo, o problema, se houver, e `Paused`. Vale a mesma regra: contagens e caminhos, nunca o que foi dito. O
app relê o arquivo de tarefas quando `Revision` muda. Veja [Core: detecção de tarefas](core-task-detection.md).

`IsStale(now)` é verdadeiro quando `UpdatedAt` tem mais de 5 s (`StaleAfter`): o publicador grava a cada segundo,
então um arquivo mais velho que isso significa que o gravador sumiu (caiu, ou foi morto sem apagar o arquivo). Os
leitores (ícone perto do relógio, dashboard, `earshot status`, a ferramenta MCP `recording_status`) tratam um
arquivo velho como "não está rodando".

`StatusFile`:

| Método | O que faz |
|---|---|
| `DefaultPath` | `%LOCALAPPDATA%\Earshot\status.json` (ou sob `EARSHOT_HOME`). |
| `Write(snapshot, path)` | JSON compacto com enums como strings, gravado de forma atômica (`SafeFile.WriteAllTextAtomic`). |
| `Read(path)` | Abre com `FileShare.ReadWrite \| FileShare.Delete` e desserializa; null em qualquer erro de I/O, de acesso ou de JSON. |
| `Delete(path)` | Chamado pelo `RunCommand` quando o motor para; ignora erros. |

Por que `FileShare.Delete` no leitor? O escritor substitui o arquivo com um *move* por cima dele. No Windows, um
arquivo aberto sem o direito de compartilhamento "delete" não pode ser substituído, então um leitor que por acaso o
tivesse aberto faria o move do escritor falhar. Com `FileShare.Delete`, o move dá certo e o leitor continua lendo a
versão antiga. `PublishStatusAsync` também ignora um erro de I/O ("transient, try again next second"). Veja
[Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md) e
[Comunicação entre processos](../08-concepts/inter-process-communication.md).

## `PauseState`

[`PauseState.cs`](../../../../src/Earshot.Core/Pipeline/PauseState.cs). O `pause.json` na pasta de estado guarda
uma data JSON (`"2026-12-05T15:00:00-03:00"`, *ilustrativo*). `Read` devolve null quando o arquivo está ausente ou
ilegível (e registra um aviso no caso de ilegível); `Write` salva de forma atômica; `Clear` apaga. Os três registram
e engolem erros de I/O: uma pausa que não pode ser salva não pode parar o gravador.

## `SessionHook`

[`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs). Executa `Output.OnSessionComplete` depois
que uma reunião termina (commit `8873025`), para que outra ferramenta possa pegá-la.

```csharp
public static ProcessStartInfo CreateStartInfo(string command, SessionInfo session, string? transcriptPath)
{
    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
    {
        // With /s, cmd removes only the outer quotes and runs the rest exactly as written.
        Arguments = $"/d /s /c \"{command}\"",
        UseShellExecute = false,
        CreateNoWindow = true,
        WorkingDirectory = Directory.Exists(session.Directory) ? session.Directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    };

    info.Environment[SessionIdVariable] = session.Id;
    info.Environment[SessionDirVariable] = session.Directory;
    info.Environment[AppVariable] = session.App;
    info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
    info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
    if (string.IsNullOrEmpty(transcriptPath))
    {
        info.Environment.Remove(TranscriptVariable);
    }
    else
    {
        info.Environment[TranscriptVariable] = transcriptPath;
    }

    return info;
}
```

- **`cmd.exe` pelo caminho completo** (`Environment.SystemDirectory`), e não "cmd", para que um `cmd.exe` plantado na
  pasta atual ou no `PATH` nunca seja escolhido.
- **`/d`** pula os comandos AutoRun do registro do cmd; **`/s /c "..."`**: com `/s`, o cmd remove exatamente o par
  de aspas externo e executa o resto como está escrito, então as aspas do próprio usuário sobrevivem.
- **Oculto** (`CreateNoWindow`, `UseShellExecute = false`): nenhum console pisca depois de cada reunião.
- **Diretório de trabalho**: a pasta da sessão, ou o perfil do usuário quando ela já foi apagada (`KeepAudio`
  desligado).
- **Variáveis de ambiente** em vez de argumentos de linha de comando: o comando nunca precisa pôr entre aspas
  caminhos que o Earshot inseriria. `info.Environment` começa como uma cópia do ambiente do próprio Earshot; o
  `Remove` garante que um `EARSHOT_TRANSCRIPT` herdado nunca vaze quando não há transcrição.

| Variável | Valor |
|---|---|
| `EARSHOT_SESSION_ID` | `session.Id` |
| `EARSHOT_SESSION_DIR` | `session.Directory` (pode não existir mais) |
| `EARSHOT_TRANSCRIPT` | O caminho da transcrição; **não definida** quando não há uma (só gravar) |
| `EARSHOT_APP` | `session.App` |
| `EARSHOT_STARTED_AT` / `EARSHOT_ENDED_AT` | Formato ISO 8601 de ida e volta (`"O"`), por exemplo `2026-12-04T15:12:00.0000000-05:00` |
| `EARSHOT_DURATION_SECONDS` | `EndedAt - StartedAt` em segundos inteiros |
| `EARSHOT_TITLE` | `session.Title` passado por `MeetingTitle.ForCommandLine`: quem cria a reunião escolhe o título, então os caracteres que o `cmd.exe` interpreta viram espaços; **não é definida** quando desconhecido |
| `EARSHOT_AUDIO` / `EARSHOT_AUDIO_ME` / `EARSHOT_AUDIO_OTHERS` | `MeetingAudioExporter.FileOf`: os arquivos de `Output.TranscriptAudio` ao lado da transcrição, ou `meeting.*` na pasta da sessão quando não há transcrição; cada uma **não é definida** se esse arquivo não foi salvo |

`RunAsync(command, session, transcriptPath, token)` devolve o código de saída, ou null quando não há comando, quando
ele não pôde iniciar ou quando ainda está rodando depois de `Timeout` (30 minutos: o Earshot para de *observar*, o
comando continua rodando). Ele **nunca lança exceção**: tudo é capturado e registrado. Código de saída 0 registra
"finished"; os outros, um aviso com o código. A saída do comando nunca é lida.

> ⚠️ **Atenção.** "Caminhos nunca precisam de aspas" vale para um script que lê as variáveis ele mesmo
> (`$env:EARSHOT_TRANSCRIPT` no PowerShell). Se você escrever `%EARSHOT_TRANSCRIPT%` direto na linha de comando do
> cmd, o cmd a expande *antes* de interpretar, e um caminho com espaços (`C:\Users\John Smith\...`) precisa estar
> entre aspas ali: `copy "%EARSHOT_TRANSCRIPT%" \\nas\meetings`.

> 🧪 **Experimente.** Veja o que um hook recebe, sem rodar o Earshot:
> ```powershell
> $env:EARSHOT_TRANSCRIPT = "C:\Temp\demo.md"; $env:EARSHOT_APP = "ms-teams"
> cmd.exe /d /s /c "set EARSHOT_"
> ```
> Os testes fazem o mesmo com `set EARSHOT_> "hook.txt"` como comando.

## `MeetingTitleSampler`

[`MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs), `internal`.
Extraído do motor no commit `75483ef`; as regras de título em si estão em
[Core: detecção](core-detection.md) (`MeetingTitle`, `WindowTitleSource`).

| Membro | O que faz |
|---|---|
| `Interval` | 10 s entre duas leituras. |
| `Reset()` | Esquece os nomes da reunião anterior; o próximo `Read` roda na hora (`_last = MinValue`). |
| `Read(now, app)` | Null quando não há fonte, não há app, é cedo demais, ou a leitura das janelas lançou `Win32Exception`, `InvalidOperationException` ou `ExternalException`. Caso contrário, os nomes de reunião distintos encontrados nos títulos das janelas do app. |
| `Add(titles)` | Acrescenta-os às amostras e devolve `MeetingTitle.MostSeen(samples)`: o nome visto mais vezes (os títulos das janelas mudam quando um chat abre ou um slide é compartilhado). |

## `EngineEvents`

[`EngineEvents.cs`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs). Duas mensagens de log são *lidas de
volta* pelo dashboard da CLI para colori-las (vermelho para "Starting session", verde para "transcript written"). O
commit `fcd216b` colocou quem escreve e quem reconhece lado a lado, para que uma mudança no texto não possa quebrar a
coloração em silêncio:

```csharp
public static string SessionStarting(string? app) => $"Microphone in use by '{app}'. Starting session.";
public static bool IsSessionStarting(string message) => message.Contains("Starting session", StringComparison.Ordinal);
```

## E se...?

| Situação | O que acontece |
|---|---|
| O Earshot cai no meio de uma reunião | O `session.json` diz `Recording`. Na próxima partida: `RecoverUnfinished` define `EndedAt` pela última escrita dos WAVs e a enfileira; `RepairHeader` conserta os tamanhos dos WAVs antes de o Whisper lê-los. Teste: `Resumes_sessions_interrupted_by_a_crash`. |
| O Earshot é parado (Ctrl+C, `earshot stop`, atualização) no meio de uma reunião | O `finally` do `RunAsync` encerra a sessão (nunca descartada) e a enfileira; o worker a deixa `Pending`; a próxima partida a transcreve. Teste: `Stopping_mid_recording_keeps_the_session_pending_for_next_start`. |
| Parado no meio da transcrição | O caminho de cancelamento do transcritor devolve a tentativa e salva `Pending`. |
| A biblioteca nativa do Whisper derruba o processo em uma reunião | Cada crash deixa `Transcribing` com uma tentativa a mais. Na 3ª partida, a sessão é marcada como `Failed`. Teste: `A_meeting_that_keeps_crashing_the_transcription_is_marked_failed_instead_of_retried_forever`. |
| Uma transcrição lança exceção (arquivo corrompido, falta de memória) | Tentativas 1 e 2: de volta à fila depois de 30 s. Tentativa 3: `Failed`, áudio mantido, notificação no ícone perto do relógio, `earshot retry`. |
| O dispositivo de microfone está ocupado quando uma reunião começa | `StartSession` falha, `_lastError` é mostrado, nova tentativa a cada 30 s enquanto o app estiver com o microfone. |
| Duas reuniões seguidas, em apps diferentes | `Switched`: duas sessões, duas transcrições. |
| Uma reunião de 40 s | Apagada no fim (`MinSessionSeconds` = 60), a menos que uma captura de tela tenha sido feita. |
| O notebook suspende durante uma chamada | A reunião termina onde a suspensão começou, as suas faixas são cortadas, e uma nova sessão começa ao acordar se a chamada continuar. |
| O usuário pausa por uma hora durante uma chamada | A parte antes da pausa é transcrita; nada é gravado até retomar ou a hora acabar; depois a chamada (se continuar) é gravada como uma nova sessão. A pausa sobrevive a um reinício. |
| "Don't record this meeting" | A sessão e as suas capturas de tela são apagadas, nunca transcritas; nada é gravado até o app soltar o microfone. |
| Uma segunda reunião termina enquanto a primeira está sendo transcrita | Ela espera em `_waiting` (mostrada como `Waiting`); a passada ao vivo de uma terceira reunião sendo gravada pausa até a fila esvaziar. |
| O comando do hook trava | Depois de 30 minutos o Earshot para de esperar (registra um aviso); a fila nunca foi bloqueada. |
| Uma mudança de configuração durante a gravação | As seções são trocadas pelo `LiveConfig`; mudanças em `Trigger` são percebidas por referência no próximo tick; a maioria das outras configurações vale na próxima reunião ou transcrição. |
| Uma atualização fica disponível durante uma reunião | `UpdateLoopAsync` espera até `IsBusy` ser falso (verificado a cada 10 s). |
| O `status.json` está bloqueado por um leitor | O move falha, o publicador ignora e grava de novo um segundo depois. |
| A transcrição está desligada | Sem Whisper, sem passadas ao vivo; o áudio é exportado na pasta da sessão; o hook ainda roda. |
| A detecção de tarefas está ligada durante uma reunião (modelo utilizável, sem pausa) | O ritmo do companheiro: uma passada ao vivo a cada 15 s a partir dos 15 s, margem de 3 s, mesmo com `WhileRecording` desligado; a diarização continua a cada 2 minutos. A transcrição final é a mesma. |
| O companheiro lança uma exceção | Vai para o log; o motor volta ao seu próprio ritmo, e a gravação e a transcrição continuam. Teste: `A_failing_companion_never_stops_the_recording_or_the_transcript`. |

## Configurações que afetam este módulo

Todas em [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs); validação em
[`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs); regras de recarga ao vivo em
[`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs).

| Chave | Padrão | Validação | Recarga | Efeito aqui |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | reiniciar | Qual laço o `RunAsync` executa. |
| `Trigger.PollSeconds` | `2` | 1–60 | reiniciar | Período do laço de polling (e, portanto, a resolução da verificação de suspensão). |
| `Trigger.StartSeconds` | `0` | 0–600 | ao vivo (tracker reconfigurado) | Espera antes que o uso do microfone por um app inicie uma sessão. |
| `Trigger.GraceSeconds` | `20` | 0–600 | ao vivo | Quanto tempo o microfone precisa ficar livre antes de `Ended` / `Switched`. |
| `Trigger.CutAfterRelease` | `false` | — | ao vivo | `Ended` termina a reunião onde o app soltou o microfone (`EndSessionAtRelease`) e as faixas são cortadas ali; desligado, a tolerância fica na gravação. |
| `Trigger.MinSessionSeconds` | `60` | ≥ 0 | ao vivo | `Finish` descarta sessões mais curtas sem capturas de tela. |
| `Trigger.IgnoredApps` / `OnlyApps` | ferramentas de ditado / vazio | — | ao vivo | Filtros do tracker. |
| `Trigger.ChunkMinutes` | `15` | 1–240 | reiniciar | Duração do bloco contínuo. |
| `Transcription.Enabled` | `true` | — | ao vivo | Modo só gravar: sem Whisper, sem passadas ao vivo, áudio exportado, o hook ainda roda. |
| `Transcription.WhileRecording` | `true` | — | ao vivo | Passadas ao vivo ligadas/desligadas (o ritmo de um companheiro as roda mesmo assim). |
| `Transcription.WhileRecordingOnBattery` | `true` | — | ao vivo | Desligado: na bateria nenhuma passada ao vivo começa (`HoldLiveOnBattery`, `RecordingEngine.Power`); a primeira depois de ligar na tomada recupera o atraso. O ritmo de um companheiro prevalece. |
| `Transcription.RemoveEcho` | `true` | — | ao vivo | Filtro de eco no `SessionTranscriber`. |
| `Transcription.Diarization` / `DiarizeMicrophone` | `false` / `false` | — | ao vivo | Quais faixas são diarizadas (e o número de etapas de progresso). |
| `Transcription.VoiceThreshold` | `0.95` | — | ao vivo | Associação com vozes conhecidas. |
| `Audio.KeepAudio` | `true` | — | ao vivo | Apagar a pasta da sessão depois de uma transcrição bem-sucedida; linha `audio:` no front matter. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | não vazio | reiniciar | Pasta do `SessionStore` (montada uma vez). |
| `Output.OnSessionComplete` | vazio | — | ao vivo | O comando do hook. |
| `Output.MeLabel` / `OthersLabel` / `SpeakerLabelTemplate` | `Me` / `Others` / `Speaker {n}` | o template precisa conter `{n}` | ao vivo | Rótulos antes e depois da diarização. |
| `Details.Generate` | `false` | — | ao vivo | Detalhes depois de cada transcrição, na fila. |
| `TaskDetection.Enabled` | `false` | — | ao vivo | O ritmo e as chamadas do companheiro fazem algo (veja [Core: detecção de tarefas](core-task-detection.md)). |
| `TaskDetection.IntervalSeconds` / `FastMargin` | `15` / `true` | 5–120 / — | ao vivo | O `LivePace` pedido: intervalo e primeira passada, e margem de 3 s em vez de 30 s. |

## Testes

Todos em [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/). Os testes do motor usam o
`EngineHarness`: ele inicia um `RecordingEngine` real com fakes (`FakeMicSource`, `FakeRecorder` gravando um segundo
de silêncio, `ScriptedTranscriber`), uma consulta por segundo, nenhum período de carência e um limite de tempo de 30
segundos. `WaitForPolls(n)` espera até o microfone falso ter sido lido mais `n + 1` vezes, o que prova que `n`
consultas inteiras rodaram. `JumpingTime` é um `TimeProvider` cujo `Offset` pode saltar para a frente (suspensão,
fim de pausa). Veja [Testes](../04-tests/01-tests.md) e [Testes automatizados](../08-concepts/automated-tests.md).

| Classe de teste | O que prova |
|---|---|
| `RecordingEngineLifecycleTests` | Grava enquanto o microfone é usado e escreve uma transcrição unida; o áudio mantido é vinculado; trocar de app dá duas transcrições; capturas de tela vão para a pasta de transcrições e mantêm reuniões curtas; sessões curtas são descartadas; parar no meio da gravação deixa a sessão pendente; o modo contínuo grava sem o gatilho e não bloqueia atualizações (`IsBusy` falso); a transcrição leva o nome da janela da reunião; falhas do gravador são informadas sem derrubar o processo. |
| `RecordingEngineRetryTests` | Recuperação após crash; a proteção contra loop de crash (nenhuma chamada ao Whisper, `Failed` no disco, em `Status.Failed`, não ocupado); `RetryFailed` transcreve de novo com tentativas novas. |
| `RecordingEnginePauseTests` | Corte por suspensão e reinício; o fim da reunião só é cortado onde o microfone foi solto com `CutAfterRelease`, antes da transcrição, e a próxima reunião é gravada enquanto isso; descartar apaga e bloqueia até a próxima reunião; a pausa mantém a parte anterior, persiste entre reinícios, retomar apaga o `pause.json`; uma pausa com hora marcada termina sozinha. |
| `RecordingEngineLiveTranscriptionTests` | As passadas ao vivo começam aos 2 minutos, se repetem a cada 2 minutos, o modelo ao vivo é liberado antes da passada final; nenhuma passada ao vivo quando desligada, curta demais ou no modo só gravar. |
| `RecordingEngineCompanionTests` | Com o ritmo de um companheiro, as passadas ao vivo começam no seu `FirstPass` (não depois de 2 minutos) e se repetem no seu intervalo, mesmo com `WhileRecording` desligado, e o companheiro fica sabendo de cada passada, do fim da gravação e da transcrição; um ritmo `null` mantém o do motor; um companheiro que lança exceções nunca para a gravação nem a transcrição. |
| `RecordingEngineMicrophoneTests` | Grava do microfone e (com `Audio.FollowAppOutput` ligado) da saída do app de reunião; segue cada um para outro sem uma nova sessão; com a opção desligada, a saída continua a padrão do Windows. |
| `RecordingEngineHandOffTests` | O modo só gravar exporta MP3s para a sessão, apaga os WAVs com `KeepAudio` desligado e roda o hook sem `EARSHOT_TRANSCRIPT`; o hook recebe o caminho da transcrição; os detalhes são escritos depois da transcrição e uma falha neles nunca para a fila. |
| `QueueProgressTests` | Partes do `Overall`; `MinCovered`; `RecordedLength` é zero durante a gravação; estimativa de tempo restante; fases informadas em ordem e nunca para trás; a parte de cada faixa; o motor lista a reunião em transcrição e depois as que esperam; a fila sobrevive ao arquivo de status; renderização do dashboard. |
| `SessionHookTests` | Configurações de hand-off desligadas por padrão; faixa de `StartSeconds`; sem comando, nada roda; códigos de saída devolvidos, nunca lança exceção; os argumentos e variáveis exatos do `cmd.exe`; o diretório de trabalho existe mesmo quando a pasta da sessão sumiu; sem transcrição → sem variável. |
| `SessionInfoTests`, `SessionStoreTests` | As faixas ficam na pasta da sessão; o `session.json` guarda só os seus campos; criar/salvar/encontrar inacabadas e com falha; capturas de tela vão direto para a pasta de transcrições (e as relativas da 0.1.10 ainda funcionam); conflitos de pasta ganham um número; pastas inválidas são ignoradas; mover mantém as sessões inacabadas e religa as transcrições. |
| `StatusFileTests` | Ida e volta pelo arquivo; arquivo ausente ou corrompido é lido como null; apagar tolera a ausência. |
| `MeetingTitleSamplerTests` | No máximo uma leitura a cada 10 s; nada sem app/fonte/janelas legíveis; o nome mais visto até a próxima reunião; uma nova reunião lê na hora. |

## Autoavaliação

1. Por que o `RunAsync` inicia o worker com `Task.Run(..., CancellationToken.None)` e não com o token de
   desligamento?
   <details><summary>Resposta</summary>O worker precisa rodar sempre e decidir sozinho o que fazer com o
   token (terminar a sua etapa, deixar o resto pendente). Passar o token para o <code>Task.Run</code> faria
   com que ele nem fosse iniciado se o cancelamento já tivesse sido pedido.</details>

2. Uma reunião está sendo transcrita quando o usuário para o Earshot. Qual é o seu status no disco, e quantas
   tentativas ela tem?
   <details><summary>Resposta</summary><code>Pending</code>, com o mesmo número de tentativas de antes daquela
   execução: o <code>SessionTranscriber</code> captura <code>OperationCanceledException</code>, decrementa
   <code>Attempts</code> e salva <code>Pending</code>. A próxima partida a recupera.</details>

3. Como o motor percebe que o computador suspendeu, e onde a reunião termina?
   <details><summary>Resposta</summary>No início de um tick, se passaram mais de 60 s (<code>SleepGapThreshold</code>)
   desde o último tick. A reunião termina no horário do último tick, e as suas faixas são cortadas no comprimento
   gravado naquele momento (<code>WavFile.Truncate</code>).</details>

4. Por que existem duas tasks, `_liveStopping` e `_liveReleased`?
   <details><summary>Resposta</summary>A passada do Whisper pode ser cancelada e o seu modelo descarregado
   rapidamente (<code>_liveStopping</code>), mas uma janela de diarização não pode ser interrompida; ela termina em
   segundo plano (<code>_liveReleased</code>). Quem chama espera pela que precisa: a próxima transcrição só precisa
   da GPU livre; cortar ou apagar a faixa exige que todos os handles de arquivo estejam fechados.</details>

5. Depois de "Don't record this meeting", por que a próxima consulta não inicia simplesmente uma nova sessão, já que
   o app ainda está com o microfone?
   <details><summary>Resposta</summary><code>DiscardCurrent</code> define <code>_skipCurrentMeeting</code>, que o
   <code>StartSession</code> verifica. Ele só é limpo quando o tracker informa <code>Ended</code> ou
   <code>Switched</code>.</details>

6. O que impede uma reunião que derruba o Whisper de derrubar o Earshot a cada partida?
   <details><summary>Resposta</summary>A tentativa é contada e salva antes de o trabalho começar. Uma sessão
   encontrada em <code>Transcribing</code> na partida com 3 tentativas é marcada como <code>Failed</code> pelo
   <code>RecoverUnfinished</code> em vez de ir para a fila.</details>

7. Por que o motor usa `InlineProgress<T>` em vez de `Progress<T>`?
   <details><summary>Resposta</summary><code>Progress&lt;T&gt;</code> sem um contexto de sincronização envia
   cada relatório para o thread pool, onde eles podem rodar fora de ordem; um "transcribing 100%" atrasado poderia
   chegar depois de "saving". O <code>InlineProgress</code> informa de forma síncrona, em ordem.</details>

8. O comando `OnSessionComplete` é aguardado antes de a próxima reunião ser transcrita?
   <details><summary>Resposta</summary>Não. Ele é iniciado com <code>_ = SessionHook.RunAsync(...)</code>; a
   fila segue. O Earshot o observa por até 30 minutos só para registrar o seu código de saída.</details>

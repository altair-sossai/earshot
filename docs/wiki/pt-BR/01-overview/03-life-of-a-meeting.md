# A vida de uma reunião

[← Arquitetura](02-architecture.md) · [Visão geral](01-what-earshot-does.md) · [Início](../README.md) · Próximo: [Glossário →](04-glossary.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página acompanha **uma reunião** pelo código, do momento em que você faz logon até o momento em que o
áudio dela é apagado, 30 dias depois. Cada passo diz qual classe faz o trabalho, mostra as linhas
importantes e tem link para a página do módulo que o explica a fundo. A segunda metade cobre o que acontece
quando as coisas não saem como o planejado: crashes, pausa, descarte, parada, suspensão, troca de dispositivo e
reuniões em sequência.

> 📖 **Do zero:** [Processo e thread](../08-concepts/process-and-thread.md),
> [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md),
> [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md) e
> [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md).

---

## O elenco

| Classe | Projeto / pasta | Papel nesta história |
|---|---|---|
| `Program` (top-level statements) | Cli | Inicializa o `earshot.exe`, escolhe o comando, libera a trava, reinicia depois de uma atualização. |
| `RunCommand` | Cli/Commands | Hospeda o gravador: monta o motor e as suas tarefas paralelas (status, recarga da configuração, atualizações, retenção). |
| `BackgroundMode` | Cli/Background | Inicia o processo invisível do gravador. |
| `TrayIcon` | Cli/Background | O ícone perto do relógio e os seus balões. |
| `EngineControl` | Core/Platform | A trava de gravador único e os sinais de controle. |
| `RecordingEngine` | Core/Pipeline | O loop sempre ligado: detecção, sessões, fila. |
| `MicActivityTracker` | Core/Detection | Transforma "quem usa o microfone agora" em Started / Ended / Switched. |
| `DualTrackRecorder`, `TrackWriter` | Core/Audio | Gravam `me.wav` e `others.wav` num único relógio. |
| `SessionInfo`, `SessionStore` | Core/Pipeline | Uma reunião no disco (`session.json`) e a sua pasta. |
| `LiveTranscription` | Core/Pipeline | Transcreve e diariza uma reunião enquanto ela ainda está sendo gravada. |
| `SessionTranscriber` | Core/Pipeline | Transforma uma sessão terminada numa transcrição. |
| `WhisperTranscriber` | Core/Transcription | Reconhecimento de fala, faixa por faixa. |
| `SherpaSpeakerDiarizer` | Core/Diarization | Quem falou quando. |
| `TranscriptWriter`, `MeetingAudioExporter` | Core/Output, Core/Audio | O arquivo `.md` e o seu `.mp3`. |
| `SessionHook` | Core/Pipeline | Roda o `Output.OnSessionComplete`. |
| `DetailsGenerator` | Core/Details | Assunto, tags, pessoas, resumo. |
| `TaskDetector` | Core/TaskDetection | Opcional (desligado por padrão): acompanha a reunião ao lado do motor, pede passadas ao vivo mais rápidas, encontra as tarefas que alguém pediu. |
| `RetentionService` | Core/Retention | Apaga dados antigos. |

A jornada inteira, de relance:

```mermaid
flowchart LR
    A[Logon] --> B["earshot run --background"]
    B --> C["Aguardando<br/>consulta a cada 2 s"]
    C -->|"um app abre o microfone"| D["Gravando<br/>me.wav + others.wav"]
    D -->|"a cada 2 min<br/>(15 s com detecção de tarefas)"| L["Passada ao vivo<br/>(pedaços + diarização)"]
    L --> D
    L -.->|"detecção de tarefas ligada"| TK["Verificação de tarefas<br/>tasks.json"]
    D -->|"microfone livre por 20 s"| E["A sessão termina"]
    E -->|"&lt; 60 s, sem capturas"| X[Apagada]
    E --> Q["Fila<br/>(Pending)"]
    Q --> T["Transcrever<br/>VAD + Whisper"]
    T --> R["Filtro de eco<br/>Diarizar<br/>Juntar"]
    R --> W["Escrever .md + .mp3"]
    W --> H["OnSessionComplete"]
    W --> I["Detalhes (opcional)"]
    W --> N["Ícone: Transcript ready"]
    W --> Z["Retenção: áudio apagado<br/>depois de 30 dias"]
    W -.-> TM["tasks.json movido<br/>para o lado do .md"]
```

---

## 1. Logon: o gravador começa

Se *Iniciar com o Windows* estiver ligado, `StartupRegistration.Enable` escreveu este valor em
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`:

```text
"C:\Users\<you>\AppData\Local\Programs\Earshot\earshot.exe" run --background
```

No logon, o Windows o executa. O `earshot.exe` é um programa de console, então o Windows lhe dá uma janela de
console. Esse primeiro processo é só um **lançador**:

```mermaid
sequenceDiagram
    participant W as Windows (chave Run)
    participant L as earshot.exe (lançador)
    participant R as earshot.exe (gravador)
    W->>L: run --background
    L->>L: Program.cs: console UTF-8, Log.Prune, limpa arquivos de atualizações antigas
    L->>L: RunCommand: --background, EARSHOT_BACKGROUND não definida
    L->>L: EngineControl.IsRunningElsewhere()? → não
    L->>L: EnsureConfigExists(interactive: false)
    L->>R: BackgroundMode.Start(): mesmo exe, "run --background",<br/>CreateNoWindow, EARSHOT_BACKGROUND=1
    L-->>W: sai com 0 (a janela de console dele fecha)
    R->>R: RunCommand: --background e EARSHOT_BACKGROUND=1<br/>→ RunEngineAsync(EngineHostMode.Tray)
```

O mesmo gravador é iniciado pelo painel (`earshot`), pelo aplicativo (`EngineClient.Start`) quando não está
rodando, e por um reinício por atualização. Detalhes: [CLI: segundo plano e ícone](../03-modules/cli-background-and-tray.md).

### O que o `RunEngineAsync` prepara

Em ordem (tudo em [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs)):

1. `EngineControl.TryAcquire()`: pega `Local\Earshot.Run`. Se outro processo o tiver, sai com código 1 (o modo
   de ícone perto do relógio não diz nada; ele é invisível).
2. Carrega e valida o `config.json` (`Ui.LoadValidConfig`). Inválido → sai com 1.
3. `Ui.CancelOnCtrlC(...)` cria o `CancellationTokenSource` que vai parar tudo (`cts`).
4. `ConsoleWindow.OnClose(...)`: se a janela de console fechar, cancela e espera até 4 s o gravador terminar.
5. `EngineControl.ListenForStop(...)`: `earshot stop`, a parada pelo aplicativo e uma atualização terminam todos
   aqui.
6. `Ui.EnsureModelsAsync`: baixa o modelo Whisper, o modelo VAD e (se a diarização estiver ligada) os modelos de
   diarização quando faltarem.
7. Assina `Log.Written` para guardar as últimas 8 linhas de log para o status.
8. Cria o `TaskDetector` (ele não faz nada enquanto `TaskDetection.Enabled` está desligado) e monta o
   `RecordingEngine` com ele como `Companion` (veja [Arquitetura › Helpers estáticos vs. instâncias](02-architecture.md#helpers-estáticos-vs-instâncias)).
   Numa cópia de teste, `EARSHOT_REPLAY` troca a fonte do microfone e o gravador por `ReplayRecording`.
9. Inicia cinco tarefas concorrentes: `ConfigReloader.RunAsync` (a cada 2 s), `engine.RunAsync`,
   `UpdateLoopAsync`, `RetentionLoopAsync`, `PublishStatusAsync` (a cada 1 s).
10. Escuta os eventos Retry, Pause e Skip.
11. Cria o `TrayIcon` (com a sua própria thread STA) e o `ScreenshotHotkey` (outra thread STA). Com a detecção
    de tarefas ligada, também o atalho de tarefas (`GlobalHotkey`, uma terceira thread STA, registrado de novo
    quando as configurações mudam) e os balões do ícone para as tarefas encontradas (`TaskDetector.Found` e
    `Finished`).
12. Faz `await` nas cinco tarefas. Quando elas terminam, o `finally` apaga o `status.json`.

### O que o `RecordingEngine.RunAsync` faz primeiro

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
    // ...
```

- `RecoverUnfinished()` reenfileira reuniões que sobraram de um crash (veja [Recuperação de crashes](#recuperação-de-crashes)).
- O **worker** é o consumidor da fila de transcrição; ele roda durante toda a vida do motor, no pool de threads.
- `ApplySavedPause()` lê o `pause.json`: se você pausou antes de reiniciar o computador, o Earshot continua
  pausado.

> ⚠️ **Atenção.** O comentário acima diz que o worker "gets its own token" (recebe o seu próprio token), mas o
> código passa o **mesmo** `cancellationToken`. Na prática, uma transcrição em andamento no desligamento é
> cancelada, volta para `Pending` e é retomada na próxima inicialização. O comportamento é seguro; o comentário
> está desatualizado.

---

## 2. Aguardando: a consulta da detecção

Com `Trigger.Mode = MicActivity` (o padrão), o motor roda `MicActivityLoopAsync`, um `PeriodicTimer` que dispara a
cada `Trigger.PollSeconds` (2 s):

```csharp
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... reload filters if the Trigger section was swapped ...
    var now = _time.GetLocalNow();
    EndSessionAfterSleep(now);
    EndPauseWhenDue(now);
    var change = tracker.Update(now, _micSource.GetActive());
    // ...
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
            // ...
            EndSession(discardIfShort: true);
            StartMeetingSession(tracker);
            break;
        // ... retry a failed start, follow the meeting app's microphone (and output, if FollowAppOutput) ...
    }

    SampleTitle(now, tracker.CurrentUsage);
    TranscribeWhileRecording();
    RememberTick(now);
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

Cada tick pergunta **quem está usando o microfone**. `_micSource` é um `CompositeMicUsageSource` que une:

- `AudioSessionMicUsageSource`: enumera cada dispositivo de captura ativo (`MMDeviceEnumerator`) e as suas
  **sessões de áudio**; uma sessão no estado `Active` pertence a um processo que está capturando agora. Isso
  também dá o **id do dispositivo** que o app usa. Com `Audio.FollowAppOutput` ligado (desligado por padrão), quando
  algum app captura, as sessões nas saídas também dizem onde ele toca os outros participantes (`OutputDeviceIds`) e
  onde ele faz som agora (`SoundingOutputDeviceIds`). Veja
  [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md).
- `RegistryMicUsageSource`: o repositório de privacidade em
  `HKCU\...\CapabilityAccessManager\ConsentStore\microphone`, onde um app com `LastUsedTimeStop = 0` está usando o
  microfone agora (os dados por trás do ícone de microfone da barra de tarefas).

`MicActivityTracker.Update` então aplica as regras. Ele é "pure logic: no I/O, easy to test" (lógica pura: sem
E/S, fácil de testar):

| Regra | Configuração | Efeito |
|---|---|---|
| Ignorar o próprio Earshot e alguns apps | o caminho do próprio exe, `Trigger.IgnoredApps` (ferramentas de ditado, por padrão) | Eles nunca iniciam uma sessão. O casamento é pelo **início de palavra** (`steam` casa com `steamwebhelper`, mas não com `MSTeams`, commit `e4925b2`). |
| Só alguns apps | `Trigger.OnlyApps` | Quando não está vazia, só estes iniciam uma sessão. |
| Atraso para começar | `Trigger.StartSeconds` (0) | O app precisa segurar o microfone por esse tempo antes. |
| Tolerância | `Trigger.GraceSeconds` (20) | A sessão só termina depois de o microfone ficar livre por esse tempo. |
| Troca | `GraceSeconds` | O app que começou soltou o microfone, mas **outro** app relevante o segura por `GraceSeconds`: uma nova reunião. |

Detalhes: [Detecção](../03-modules/core-detection.md).

---

## 3. A sessão começa

`StartSession` roda sob a trava do motor (`_gate`):

```csharp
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
```

1. Nada começa enquanto uma reunião já está sendo gravada, enquanto está pausado, ou depois de *Don't record this
   meeting*.
2. `SessionStore.Create` cria a pasta `recordings\20261205-140002-ms-teams` (hora de início + nome do app
   higienizado; `-2`, `-3`... se ela já existir) e escreve o `session.json` com `Status = Recording` **antes** de
   qualquer áudio.
3. Um `DualTrackRecorder` novo começa no microfone que o app de reunião usa (`micDeviceId`) e captura em loopback a
   saída padrão do Windows, ou, com `Audio.FollowAppOutput` ligado, a saída em que o app toca (`outputDeviceId`, que
   o `StartMeetingSession` pega de `AppOutput(tracker)`: null enquanto a opção está desligada).
4. A lista de faixas é salva, para que um crash daqui em diante ainda saiba quais arquivos pertencem à reunião.
5. Se algo falhar (dispositivo ocupado, nenhum microfone), a sessão feita pela metade é apagada, o erro vai para o
   status e o loop **tenta de novo 30 s depois** (`RetryDelay`) enquanto o app ainda segurar o microfone.

O ícone perto do relógio percebe o `State` virando `Recording` na sua próxima atualização e mostra o balão
*Recording started* (veja o [passo 10](#o-usuário-fica-sabendo)).

---

## 4. Gravando duas faixas

[`DualTrackRecorder`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) grava:

| Faixa | Fonte | Arquivo |
|---|---|---|
| **Me** | o microfone, com `WasapiCapture` (orientado a eventos, buffers de 100 ms) | `me.wav` |
| **Others** | um loopback da saída padrão, ou da saída em que o app de reunião toca com `Audio.FollowAppOutput` ligado (a padrão enquanto ela é desconhecida), com `WasapiLoopbackCapture` (`Audio.CaptureSystemAudio`) | `others.wav` |

As duas compartilham **um relógio**, um `Stopwatch` iniciado em `Start`. Cada `TrackWriter` converte o que recebe
(qualquer taxa, quaisquer canais, float ou int) para **PCM de 16 bits, mono, 16 kHz**, o formato que o Whisper
espera, e mantém o arquivo alinhado com o relógio: o loopback **não entrega nada** enquanto o computador está em
silêncio, então um timer de 2 s preenche o `others.wav` com silêncio (`PadToClock`). É por isso que `[00:12:31]`
é o mesmo instante nos dois arquivos e na transcrição. Cada escritor descarrega no disco a cada 5 s.

```mermaid
sequenceDiagram
    participant MIC as thread do microfone WASAPI
    participant LB as thread do loopback WASAPI
    participant T as timer de preenchimento (2 s)
    participant W1 as TrackWriter me.wav
    participant W2 as TrackWriter others.wav
    participant CLK as Stopwatch
    MIC->>W1: DataAvailable(buffer)
    W1->>CLK: Elapsed? preenche lacuna > 300 ms
    W1->>W1: mono → 16 kHz → PCM16, escreve
    LB->>W2: DataAvailable(buffer) (só quando algo toca)
    T->>W2: PadToClock(): silêncio até o relógio
```

O gravador também expõe `MicLevel` e `SystemLevel` (os dois medidores do painel e do aplicativo) e `Elapsed`.
Detalhes: [Áudio](../03-modules/core-audio.md), [Amostragem e PCM](../08-concepts/sampling-and-pcm.md),
[Formato de arquivo WAV](../08-concepts/wav-file-format.md).

---

## 5. Enquanto a reunião continua

Cada tick da detecção faz mais do que vigiar o microfone.

### O nome da reunião

`SampleTitle` pergunta ao `MeetingTitleSampler`, no máximo a cada 10 s, os títulos das janelas do app de reunião
(`WindowTitleSource`), guarda os nomes de reunião entre eles (`MeetingTitle.FromWindowTitle`: "Sprint Review |
Microsoft Teams" → "Sprint Review"; chats e páginas do app não são nomes) e guarda o **visto mais vezes** em
`session.Title`. Ele acaba no nome do arquivo (`1400-ms-teams-sprint-review.md`) e no cabeçalho da transcrição.

### Seguindo o microfone e a saída

Se o rastreador informa que o app de reunião agora captura de **outro dispositivo** (`tracker.CurrentDeviceId`
mudou) ou, com `Audio.FollowAppOutput` ligado, toca em **outra saída** (`tracker.CurrentOutputDeviceId` mudou,
passado por `AppOutput`), `FollowDevices` chama `recorder.SwitchMicrophone(micDeviceId)` ou
`recorder.SwitchOutput(outputDeviceId)`, que move essa captura numa thread do pool. Quando o loopback não é o do app
(a opção desligada, ou a saída do app ainda desconhecida), se o Windows muda a **saída padrão** (um headset Bluetooth
se conecta), o `OnDefaultDeviceChanged` do gravador move o loopback. Se um dispositivo desaparece, `RecordingStopped` dispara um reinício no padrão atual, no máximo 20
vezes seguidas (`RestartBudget`). Veja [Troca de dispositivo](#troca-de-dispositivo).

### Capturas de tela

`Shift+Win+X` (a thread do `ScreenshotHotkey`) captura a janela em primeiro plano e chama
`engine.SaveScreenshot(png, window)`. Sob a trava, o motor reserva o caminho futuro da transcrição
(`TranscriptWriter.ReserveBasePath`) e salva `00-12-34.png` direto na pasta de transcrições. Uma reunião com uma
captura de tela nunca é descartada por ser curta demais. Veja [CLI: capturas de tela](../03-modules/cli-screenshots.md).

### Transcrição ao vivo

Cada tick também chama `TranscribeWhileRecording()`:

```csharp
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

var live = _live ??= new LiveTranscription(/* the session, the transcriber and diarizer factories,
                                              and, with a companion, the track labels and OnLivePass */);
var interval = pace?.Interval ?? LivePassInterval;
if (live.LastPass is not { } last || recorded - last >= interval)
{
    // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
    var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
    live.TryStartPass(recorded, pace?.Margin, diarize);
}
```

A cada `LivePassInterval` (2 min) de gravação, e só enquanto **nenhuma outra reunião está sendo transcrita** (um
modelo Whisper por vez), uma passada começa numa thread do pool. O companheiro (a detecção de tarefas,
[abaixo](#detecção-de-tarefas-opcional)) pode pedir outro ritmo; sem ele, ou quando ele responde `null`, nada muda:

1. `PretranscribeAsync` em cada faixa: detecção de atividade de voz e depois o Whisper em cada pedaço de fala que
   **termina pelo menos 30 s antes do fim** do arquivo (`PcmTrackReader.LiveMargin`, a parte em que uma frase
   ainda pode estar em andamento; a margem do companheiro, quando ele definiu uma). O texto de cada pedaço é salvo em `me.wav.chunks.json` /
   `others.wav.chunks.json` (`ChunkCache`), com a chave formada pelo início e pelo fim exatos e pelas
   configurações.
2. Depois, ao lado disso e em poucas threads de CPU (`SherpaThreads.For(background: true)`), `Prediarize` diariza
   as janelas completas de 10 minutos das faixas que distinguem quem fala, em `others.wav.diarization.json`.

Quando a reunião termina, a transcrição final reaproveita cada pedaço que bate exatamente, então só os últimos
minutos precisam do Whisper. O commit que introduziu isso (`8679dc9`) mediu "the final pass took 6 s instead of
138 s" (a passada final levou 6 s em vez de 138 s) numa reunião de 22 minutos, com texto idêntico; a diarização
por janelas (`5ca507b`) levou uma chamada de 75 minutos de cerca de 12 minutos para "99 s after it ended" (99 s
depois de terminar). Uma passada que falha 3 vezes para de tentar: "Nothing is lost: what is not transcribed now
is transcribed when the meeting ends." (Nada se perde: o que não for transcrito agora é transcrito quando a
reunião terminar.)

### Detecção de tarefas (opcional)

Com `TaskDetection.Enabled` ligado (e um modelo que possa rodar: uma chave salva, ou o modelo local baixado),
`TaskDetector.Pace` responde `LivePace(15 s, primeira passada aos 15 s, margem de 3 s)` (`IntervalSeconds`,
`TaskDetector.FastMargin`). O motor então faz uma passada a cada 15 s desde os primeiros 15 s da reunião, mesmo
com `Transcription.WhileRecording` desligado; a diarização mantém o seu ritmo de 2 minutos. Cada passada:

1. transcreve os pedaços novos como acima e devolve as suas falas (`PretranscribeAsync(wavPath, speaker, margin, ct)`
   → `LiveTrackPass`);
2. monta um `LiveTranscript`: as duas faixas, sem o eco (`EchoFilter.Remove`), as falas de uma mesma pessoa
   juntadas (`TranscriptMerger.Merge`, 2 s), em ordem de tempo;
3. entrega isso a `TaskDetector.OnLivePass`, que escreve o `live.md` na pasta da gravação e começa uma
   verificação, ou marca uma como pendente se ainda houver uma em andamento.

Uma verificação manda ao modelo de linguagem as falas ainda não lidas e os `ContextMinutes` (2) antes delas; cada
tarefa encontrada é acrescentada ao `tasks.json` na pasta da gravação (a página *Tarefas* do aplicativo a mostra
como um cartão) e dispara `Found`, que mostra o balão *Task detected*. `Shift+Win+K` (`MarkHere`) acrescenta um
cartão provisório na hora, e a verificação seguinte relê os últimos 90 s. O ritmo rápido só muda **quando** os
pedaços são transcritos: a transcrição final é a mesma. Veja [Detecção de tarefas](../03-modules/core-task-detection.md).

---

## 6. A sessão termina

Você desliga. O app de reunião solta o microfone. Por 20 s (`GraceSeconds`) o rastreador devolve `None`: pode ser
um microfone silenciado ou uma troca de headset. Então vem `Ended`, e o motor chama
`EndSession(discardIfShort: true)`:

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

- `DetachCurrent()` (sob a trava) para e descarta o gravador, o que finaliza os dois arquivos WAV, e define
  `_current = null` e o estado de volta para `Listening`. Só um chamador pode ganhar: uma pausa, um descarte e o
  loop podem disputar, e os outros recebem `null`.
- `EndedAt` é "agora". Repare que inclui os 20 s de tolerância (as faixas também: o gravador ainda estava
  rodando). Com `Trigger.CutAfterRelease` ligado (desligado por padrão), roda o `EndSessionAtRelease`: `EndedAt` é
  quando o microfone foi solto, e `CutTo` diz à fila para cortar as faixas ali.
- `ReleaseLive()` para a passada ao vivo (o modelo Whisper dela é descarregado); uma janela de diarização já em
  andamento é deixada terminar em segundo plano.
- `Finish` ou **apaga** a sessão (mais curta que `MinSessionSeconds` = 60 s e sem capturas de tela: um teste de
  microfone, uma mensagem de voz), ou chama `RequeuePending`, que salva `Status = Pending` e coloca a sessão na
  fila.
- Nos dois casos o companheiro é avisado antes (`OnRecordingEnded(session, discarded)`): com a detecção de
  tarefas, o arquivo de tarefas passa a *Finishing* e o modelo é parado (um servidor local seguraria memória da
  placa de vídeo enquanto a reunião é transcrita); uma reunião descartada é esquecida.

---

## 7. A fila

A fila é um `System.Threading.Channels.Channel<SessionInfo>` (sem limite), mais uma lista `_waiting` mantida só
para o status poder mostrá-la. Um lado produtor (`Enqueue`, chamado pelo loop, pelas novas tentativas e pela
recuperação) e **um** consumidor, o worker:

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

Um consumidor só quer dizer que **as reuniões são transcritas uma por vez**, a mais antiga primeiro, e os detalhes
da reunião são escritos na mesma fila, antes da próxima reunião. O companheiro é avisado **ao lado** da fila
(`TellTranscribedAsync`, sem `await`; uma falha só vai para o log), então a detecção de tarefas nunca atrasa a
próxima reunião. `ReadAllAsync(CancellationToken.None)` continua
lendo até o escritor ser **completado** (no desligamento), não até um token disparar, então o loop esvazia a fila
em vez de parar no meio de um item. Veja [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md).

---

## 8. Transcrição

`TranscribeQueuedAsync` marca a sessão como "sendo transcrita" para o status, **para qualquer passada ao vivo**
(`await StopLive()`: um modelo por vez; a passada ao vivo de uma reunião sendo gravada é retomada depois) e chama
`SessionTranscriber.TranscribeAsync`:

```mermaid
sequenceDiagram
    participant WK as Worker
    participant ST as SessionTranscriber
    participant DISK as session.json
    participant WT as WhisperTranscriber
    participant DZ as SherpaSpeakerDiarizer
    participant TW as TranscriptWriter
    WK->>ST: TranscribeAsync(session)
    ST->>DISK: Status=Transcribing, Attempts++ (salvo)
    loop cada faixa (me, others)
        ST->>ST: WavFile.RepairHeader
        ST->>WT: TranscribeTrackAsync(label "Me"/"Others", useCache)
        WT-->>ST: segmentos (pedaços reaproveitados do ChunkCache)
    end
    ST->>ST: EchoFilter.Remove (falas Me que repetem Others)
    ST->>DZ: Diarize(others.wav) (espera uma janela ao vivo, reaproveita o cache)
    DZ-->>ST: turnos de fala
    ST->>ST: impressões de voz → nomes conhecidos, SpeakerAssigner
    ST->>ST: TranscriptMerger.Merge(join gap 2 s)
    ST->>TW: Write(.md) + MeetingAudioExporter (.mp3)
    ST->>DISK: Status=Done, TranscriptPath (salvo)
    ST-->>WK: caminho da transcrição
```

Passo a passo:

1. **Persistir primeiro.** `Status = Transcribing`, `Attempts++`, salvo. Se o Earshot morrer agora, a tentativa é
   contada (a proteção contra loop de crashes de [Recuperação de crashes](#recuperação-de-crashes)).
2. **Consertar.** `WavFile.RepairHeader` conserta os tamanhos RIFF e de dados a partir do tamanho real do arquivo
   (necessário depois de um crash).
3. **Reconhecer.** Um `WhisperTranscriber` (um carregamento de modelo) para todas as faixas. Para cada faixa,
   `TranscribeTrackAsync`: encontra a fala com o Silero VAD (em janelas de 5 minutos; um detector por energia se
   o modelo VAD estiver faltando), junta regiões próximas, corta pedaços de no máximo 28 s e manda cada pedaço ao
   Whisper, a não ser que o `ChunkCache` já o tenha. Cada segmento recebe o rótulo da faixa, `Output.MeLabel`
   ("Me") ou `Output.OthersLabel` ("Others"). Veja [Transcrição](../03-modules/core-transcription.md) e
   [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md).
4. **Eco.** Com alto-falantes em vez de fone de ouvido, o microfone também ouve os outros. `EchoFilter.Remove`
   descarta um segmento *Me* que se sobrepõe no tempo a um segmento *Others* e diz quase as mesmas palavras
   (`Transcription.RemoveEcho`). Veja [Alucinações e eco](../08-concepts/hallucinations-and-echo.md).

O progresso informado ao longo do caminho (`TranscriptionProgress`: Transcribing, Diarizing, Saving, com um passo
de 1 ou de 2) é o que a barra do painel, a marca laranja do ícone perto do relógio e o aplicativo mostram. Ele
passa por `InlineProgress<T>`, que informa na thread que chamou, em ordem: "unlike `Progress<T>`, which posts each
report to the thread pool, so a late 'transcribing 100%' could land after 'saving'" (ao contrário do
`Progress<T>`, que posta cada informe no pool de threads, então um 'transcribing 100%' atrasado poderia chegar
depois do 'saving').

---

## 9. Diarização, junção, escrita, exportação

### Diarização (opcional)

Se `Transcription.Diarization` estiver ligada (e `DiarizeMicrophone` para reuniões presenciais), `Diarize` roda
nas faixas-alvo:

1. `SherpaSpeakerDiarizer.Diarize` pega um `SemaphoreSlim` por arquivo, então, se uma janela ao vivo ainda está
   sendo diarizada, ele **espera por ela** e depois reaproveita o resultado em `others.wav.diarization.json`. Só
   as janelas ainda não feitas são calculadas.
2. As janelas são unidas nas pessoas que falam na reunião por meio das suas impressões de voz (`SpeakerLinker`).
3. A impressão de voz de cada pessoa é comparada com o `voices.json` (`SpeakerRecognizer.Match`,
   `Transcription.VoiceThreshold`): uma voz conhecida recebe o seu **nome**.
4. `SpeakerAssigner.Assign` troca o rótulo de cada segmento *Others* pela pessoa que mais se sobrepõe a ele
   ("Speaker 1", ou o nome). No microfone de uma reunião com duas faixas, o rótulo é "Me / Speaker 1".
5. As impressões são salvas como `others.wav.voices.json`, para que `earshot voices add --transcript` possa
   aprender uma voz desta reunião mais tarde.

Qualquer exceção aqui (exceto cancelamento) é registrada no log e os **rótulos genéricos são mantidos**. Veja
[Diarização](../03-modules/core-diarization.md) e [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md).

### Junção

`TranscriptMerger.Merge(segments, JoinGap = 2 s)` intercala todas as faixas pela hora de início e junta segmentos
consecutivos da mesma pessoa, com menos de 2 s entre eles, num parágrafo só.

### Escrita

`TranscriptWriter.Write` escolhe o caminho a partir de `Output.FileNameTemplate`
(`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`), ou o reservado pela primeira captura de tela; copia ou liga as
capturas de tela; chama `MeetingAudioExporter.Export` para salvar o áudio da reunião ao lado; depois escreve o
Markdown com o seu cabeçalho YAML (app, início, fim, duração, idioma detectado, modelo, runtime, pasta `audio:`,
título) e o marcador `generator: Earshot`. Detalhes: [Saída](../03-modules/core-output.md),
[Markdown e front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md).

Uma reunião **sem fala** ainda ganha uma transcrição (`writeWhenEmpty: !session.Continuous`), para você poder ver
que ela foi gravada; um pedaço *contínuo* silencioso não escreve nada.

### Exportação de áudio

`MeetingAudioExporter` mistura as faixas (elas compartilham o relógio, "so mixing them is just adding them",
então misturá-las é só somá-las), reamostra para 32 kHz (o que o codificador MP3 do Windows aceita) e codifica MP3
mono de 48 kbps pelo Media Foundation: "about 21 MB per hour" (cerca de 21 MB por hora). `Output.TranscriptAudio`
escolhe `Meeting`, `Me`, `Others`; `Output.TranscriptAudioFormat`, `Mp3` ou `Wav`. Uma falha aqui é registrada no
log e nunca perde a transcrição. Veja [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md).

### Pronto

`Status = Done`, `TranscriptPath` salvo. Com `Audio.KeepAudio = false`, a pasta da sessão (WAVs, caches) é apagada
agora; caso contrário, ela fica até a retenção, ligada pela linha `audio:` da transcrição.

---

## 10. Depois da transcrição

De volta a `TranscribeQueuedAsync`:

```csharp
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
```

### O hook `OnSessionComplete`

Se você configurou um comando, `SessionHook` inicia `cmd.exe /d /s /c "<command>"`, oculto, com a reunião em
variáveis de ambiente (`EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`,
`EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`), "so paths never need quoting" (para que os caminhos nunca precisem de
aspas). É **disparar e esquecer** (`_ =`): a fila não espera por ele. O Earshot o vigia por até 30 minutos,
registra o código de saída no log e nunca deixa que ele afete a reunião. Veja
[Variáveis de ambiente](../08-concepts/environment-variables.md).

> ⚠️ **Atenção.** O hook começa **antes** de os detalhes da reunião serem escritos (passo abaixo), então um hook
> que copia a reunião para outro lugar ainda não vai encontrar o `<name>.details.json`.

### Detalhes da reunião (opcional)

Se `Details.Generate` estiver ligado, o worker então chama `WriteDetailsAsync` → `DescribeAsync` →
`DetailsGenerator.DescribeAllAsync`. Com o modelo local, ele pega a vez na máquina toda (`details.lock`), inicia o
`llama-server.exe` (processo filho num job object, `127.0.0.1`, chave aleatória, `--offline`), pede os detalhes em
JSON, escreve `<name>.details.json` e mata o servidor. Com um provedor de IA, ele envia o texto da transcrição para
a API dele. Uma falha vira um aviso no log; a fila segue. Veja
[Detalhes da reunião](../03-modules/core-details.md) e [Modelos de linguagem](../02-fundamentals/05-language-models-local-and-api.md).

### Tarefas (opcional)

Com a detecção de tarefas ligada, `TaskDetector.OnTranscribedAsync` espera a última verificação ao vivo, lê as
falas da transcrição que as passadas ao vivo não tinham alcançado (mais uma verificação, com o modelo iniciado de
novo; com o modelo local, antes ele espera a mesma vez na máquina toda que os detalhes, o `details.lock`, e só a
devolve depois de parar o seu servidor, para que dois modelos nunca dividam a placa de vídeo) e move o arquivo para o lado da transcrição como `<name>.tasks.json` com `TaskStore.Move`: sob a trava dos
arquivos de tarefas e a partir do arquivo em disco, para que uma tarefa que o aplicativo marcou como enviada
nesse meio-tempo continue enviada. Depois `Finished` mostra o balão *Tasks from the meeting* quando ainda há
tarefas novas (a não ser com `TaskDetection.Notify = off`).

### O usuário fica sabendo

Nada no motor "notifica". Ele só muda o seu estado; o **publicador de status** escreve o `status.json` a cada
segundo; o **ícone perto do relógio** (e o painel, e o aplicativo) o lê e compara com o que viu da última vez
(`TrayIcon.Notices`):

| Mudança percebida | Balão |
|---|---|
| `State` virou `Recording` | *Recording started* — "{app} is using the microphone." |
| `LastTranscript` mudou | *Transcript ready* — clicar abre o arquivo |
| A contagem de `Failed` cresceu | *Transcription failed* — "Its audio is kept: right-click this icon and choose Retry." |
| `LastError` mudou | *Earshot problem* |

O ícone ganha um ponto vermelho enquanto grava, uma marca cinza de pausa enquanto está pausado, e uma marca
laranja que se enche com o progresso da fila enquanto transcreve (`TrayIcon.Describe`). Os balões respeitam
`Output.Notifications`.

A detecção de tarefas é a exceção: ela roda no próprio processo do gravador, então os seus balões (*Task
detected*, *Tasks from the meeting*, *Task marked*) vêm direto do `TaskDetector` (os seus eventos `Found` e
`Finished`, e o `MarkHere` do atalho) por `TrayIcon.ShowForPage`, e um clique abre o aplicativo na página
*Tarefas* (`AppPageRequest`).

---

## 11. Trinta dias depois: a retenção

`RunCommand.RetentionLoopAsync` roda `RetentionService.Run` na inicialização e depois a cada hora (numa thread do
pool, `Task.Run`). Com `Retention.Days = 30` e o resto como numa instalação nova, ele apaga:

- os MP3 das transcrições com mais de 30 dias (`DeleteTranscriptAudio`). A transcrição em si fica, sem o link para o
  MP3 e com as capturas de tela, o `.summary.md` e o `.details.json`; com `DeleteTranscripts` ligado, ela é apagada junto com tudo isso (só as
  escritas pelo Earshot: ele confere o marcador `generator: Earshot` dentro do arquivo);
- as pastas de sessão com mais de 30 dias que estão **prontas**. Sessões ainda não transcritas, incluindo as
  `Failed`, nunca são apagadas ("their audio is all there is", o áudio delas é tudo o que existe, commit
  `1faac82`);
- com `TaskDetection.KeepDays = 30`, as listas de tarefas (`<name>.tasks.json`) de reuniões encerradas que
  começaram há mais de 30 dias, mesmo quando a transcrição fica (`DeleteOldTaskLists`); uma transcrição apagada
  leva a sua lista de tarefas junto.

Veja [Retenção](../03-modules/core-retention.md).

---

## Linha do tempo de uma reunião

Uma chamada *ilustrativa* de 45 minutos no Teams, com as configurações padrão, num computador com GPU:

| Hora | O que acontece | Quem |
|---|---|---|
| 13:59:58 | O Teams abre o microfone | — |
| 14:00:00 | Tick: rastreador → `Started`; pasta `20261205-140000-ms-teams`, `session.json` (Recording) | `RecordingEngine`, `SessionStore` |
| 14:00:01 | Balão *Recording started* no ícone perto do relógio | `TrayIcon` |
| 14:00:10 | Título da janela lido: "Sprint Review" | `MeetingTitleSampler` |
| 14:00:15, 14:00:30... | (só com a detecção de tarefas ligada) Uma passada ao vivo a cada 15 s, até 3 s atrás; as falas novas vão para o modelo; uma tarefa encontrada vira um cartão e um balão | `LiveTranscription`, `TaskDetector` |
| 14:02:00 | Primeira passada ao vivo: pedaços até 14:01:30 | `LiveTranscription` |
| 14:04:00, 14:06:00... | Mais passadas; a partir de 14:10:00 a primeira janela de 10 minutos é diarizada | `LiveTranscription` |
| 14:45:00 | Você desliga; o Teams solta o microfone | — |
| 14:45:20 | Fim da tolerância: `Ended`; gravador parado; passada ao vivo parada; `Pending`, enfileirada | `RecordingEngine` |
| 14:45:20 | Worker: `Transcribing`; só os últimos minutos vão para o Whisper | `SessionTranscriber` |
| 14:46:30 | Diarização da última janela; nomes; junção; escrita do `.md` + `.mp3`; `Done` | `SessionTranscriber`, `TranscriptWriter` |
| 14:46:31 | Hook iniciado; balão *Transcript ready* no ícone perto do relógio | `SessionHook`, `TrayIcon` |
| 14:46:31 | (detecção de tarefas ligada) Última verificação, na transcrição final; `tasks.json` movido para o lado dela | `TaskDetector` |
| 14:46:40 | `.details.json` escrito (se ligado) | `DetailsGenerator` |
| +30 dias | A retenção apaga o áudio (e a transcrição, se configurado assim) | `RetentionService` |

---

## Quando as coisas não saem como o planejado

### Recuperação de crashes

```mermaid
sequenceDiagram
    participant OLD as Gravador (morre)
    participant DISK as recordings\...\session.json
    participant NEW as Gravador (próxima inicialização)
    OLD->>DISK: Status = Recording (faixas sendo escritas)
    Note over OLD: crash / queda de energia / processo morto
    NEW->>DISK: FindUnfinished(): Recording, Pending, Transcribing
    alt Transcribing e Attempts ≥ 3
        NEW->>DISK: Status = Failed ("Earshot stopped while transcribing")
    else Recording
        NEW->>DISK: EndedAt = hora da última escrita dos WAV
        NEW->>NEW: RequeuePending → fila
    else Pending / Transcribing (< 3 tentativas)
        NEW->>NEW: RequeuePending → fila
    end
```

`RecoverUnfinished` trata todo estado interrompido. A proteção contra um **loop de crashes** (uma reunião cuja
transcrição derruba o Earshot seria tentada de novo a cada inicialização, para sempre) é o contador `Attempts`,
salvo *antes* de cada tentativa. Depois de `SessionStore.MaxAttempts` (3), a reunião fica `Failed`, guardada e
mostrada no ícone perto do relógio, esperando `earshot retry`. O commit `1faac82` descreve o teste feito "with a
corrupt track (three Whisper failures, then a successful retry through the running recorder)" (com uma faixa
corrompida: três falhas do Whisper e depois uma nova tentativa bem-sucedida pelo gravador em execução).

Uma falha que **não** é crash (uma exceção) segue `RecordFailure`: se ainda houver tentativas, a sessão volta para
`Pending` e é reenfileirada depois de 30 s (`RetryLaterAsync`); sem tentativas, ela entra na lista de falhas e
`LastError` explica como tentar de novo.

Uma reunião acompanhada pela detecção de tarefas deixa um `tasks.json` na sua pasta. Se o Earshot reiniciou no
meio, o novo `TaskDetector` não conhece a reunião; quando a transcrição dela é escrita, `OnTranscribedAsync`
continua a partir desse arquivo (até onde ele foi lido, `ReadSeconds`), a não ser que o usuário tenha pausado a
detecção nela.

### Pausa

*Pause recording for 1 hour* (no ícone perto do relógio), `earshot pause --minutes 30`, ou o aplicativo:

1. O ícone chama `engine.Pause` diretamente (mesmo processo); a CLI e o aplicativo escrevem o `pause.json` e
   sinalizam o evento Pause, e o motor chama `ApplySavedPause`.
2. `PauseUntil` define `_pausedUntil`, **encerra a reunião atual** com `EndSession(discardIfShort: true)` (o que
   foi gravado é mantido e transcrito) e define o estado como `Paused`.
3. `StartSession` se recusa a começar enquanto está pausado. `EndPauseWhenDue`, a cada tick, retoma quando chega a
   hora.
4. A pausa fica no `pause.json`, então um reinício no meio (uma atualização) continua pausado.

### Descarte ("Don't record this meeting")

`earshot skip` / o item do ícone perto do relógio / o aplicativo → `engine.DiscardCurrent()`:

- `_skipCurrentMeeting = true`, então o loop **não** vai iniciar uma nova sessão para a mesma reunião enquanto o
  app ainda segurar o microfone;
- `DiscardCurrentSession` para o gravador, espera a passada ao vivo soltar os arquivos, avisa o companheiro (a
  detecção de tarefas esquece a reunião; o `tasks.json` dela vai junto com a pasta), apaga as capturas de tela
  e a pasta da sessão. Uma janela de diarização ainda em andamento apaga a pasta de novo quando termina, então
  nada fica para trás.

O flag é limpo quando o rastreador informa `Ended` ou `Switched` ("a discarded meeting is over (or another one
began)", uma reunião descartada acabou, ou outra começou).

### Parada e desligamento

`earshot stop`, *Exit Earshot* no ícone perto do relógio, o reinício pelo aplicativo, `Ctrl+C` em `--foreground`,
fechar o console dele, ou uma atualização, tudo termina em `cts.Cancel()`:

```mermaid
sequenceDiagram
    participant C as earshot stop
    participant EV as Evento Stop
    participant RC as RunEngineAsync
    participant EN as RecordingEngine
    participant WK as Worker
    C->>EV: Set()
    EV->>RC: callback: cts.Cancel()
    RC->>EN: PeriodicTimer lança OperationCanceledException
    EN->>EN: finally: EndSession(discardIfShort: false)<br/>→ sessão Pending (salva), enfileirada
    EN->>EN: _queue.Writer.TryComplete(), estado Stopped
    WK->>WK: esvazia: token cancelado → pula (fica Pending)
    WK-->>EN: o worker termina (uma transcrição em andamento é<br/>cancelada → volta para Pending)
    EN->>EN: StopLive()
    RC->>RC: await em todas as tasks, finally: StatusFile.Delete()
    RC-->>C: o processo sai, handle do mutex fechado
    C->>C: consulta IsRunningElsewhere() a cada 250 ms (15 s no máximo)
```

A reunião que está sendo gravada **nunca se perde e nunca é cortada até virar nada**: ela é finalizada e vira
`Pending`, e a próxima inicialização a transcreve ("an ongoing recording is finalized and transcribed on the next
start", uma gravação em andamento é finalizada e transcrita na próxima inicialização, README). Até uma muito curta
é mantida aqui (`discardIfShort: false`).

### Suspensão e hibernação

Enquanto o computador dorme, nada roda, mas o `Stopwatch` da gravação continua contando; ao acordar, os
`TrackWriter` preencheriam as duas faixas com a pausa inteira em silêncio, e a reunião "terminaria" na manhã
seguinte. O commit `d6fa32d` corrigiu isso sem nenhuma API de eventos de energia, percebendo o **intervalo entre
ticks**:

```csharp
internal static readonly TimeSpan SleepGapThreshold = TimeSpan.FromSeconds(60);

private void EndSessionAfterSleep(DateTimeOffset now)
{
    // ...
    if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
    {
        return;
    }
    // ...
    EndSessionAt(lastTick, recorded);
}
```

`EndSessionAt` encerra a reunião **no último tick antes do intervalo** e anota em `CutTo` o tamanho gravado naquele
tick; a fila corta cada faixa nesse tamanho antes da transcrição (`WavFile.Truncate`). Se o
app de reunião ainda segurar o microfone depois de acordar, o próximo tick inicia uma nova sessão. O commit relata
o teste real: "freezing a recording Earshot for 90 s: the first meeting ended at the freeze with 22 s of audio,
and a second one recorded the rest" (congelando um Earshot que gravava por 90 s: a primeira reunião terminou no
congelamento com 22 s de áudio, e uma segunda gravou o resto).

### Troca de dispositivo

| Evento | Quem percebe | O que acontece |
|---|---|---|
| O app de reunião passa para outro microfone | `MicActivityTracker` (`CurrentDeviceId`) | `FollowDevices` → `SwitchMicrophone` → a captura do microfone reinicia nesse dispositivo; a faixa mantém o seu relógio. |
| O app de reunião troca para outra saída (alto-falantes → headset), com `Audio.FollowAppOutput` ligado | `MicActivityTracker` (`CurrentOutputDeviceId`) | `FollowDevices` → `SwitchOutput` → o loopback reinicia nessa saída; a faixa mantém o seu relógio. |
| O Windows muda a saída padrão (um headset se conecta), enquanto o loopback não é o do app (`Audio.FollowAppOutput` desligado, o padrão, ou a saída do app desconhecida) e `Audio.SystemDevice` não está definido | `DualTrackRecorder.OnDefaultDeviceChanged` (um `IMMNotificationClient`) | O loopback passa para a nova saída (commit `0d850aa`: antes, "the rest of the meeting had no 'Others' audio", o resto da reunião ficava sem o áudio de 'Others'). |
| Um dispositivo desaparece (desconectado) | `RecordingStopped` do NAudio | `HandleStopped` → reinicia no padrão depois de 1 s; no máximo 20 reinícios seguidos (`RestartBudget`), a contagem zera depois de um minuto de captura estável. |
| Um dispositivo fixado (`Audio.MicDevice`, `Audio.SystemDevice`) | — | As fixações são respeitadas: não há acompanhamento. |

Os callbacks do Windows chegam em threads de trabalho de áudio, que não podem bloquear, então cada troca é
empurrada para o pool de threads com `Task.Run`. Veja
[Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md).

### Reuniões em sequência

- **Apps diferentes** (você sai de uma aba do Meet e entra no Teams): quando o app que iniciou a sessão sumiu há
  `GraceSeconds` enquanto outro app relevante segura o microfone, o rastreador devolve `Switched`; o motor encerra
  a primeira sessão e inicia uma nova (commit `e4925b2`). Duas transcrições.
- **O mesmo app, com uma pausa de mais de 20 s no meio**: `Ended`, depois `Started`. Duas transcrições.
- **O mesmo app, direto para a próxima chamada** (o microfone nunca livre por 20 s): o rastreador não consegue
  distinguir as reuniões; elas viram **uma** sessão e uma transcrição.

### A transcrição está desligada

Com `Transcription.Enabled = false` ("só gravação"), `SessionTranscriber` salva os arquivos de áudio configurados
na pasta da sessão (`meeting.mp3`, `meeting.me.mp3`...), apaga os WAVs se `Audio.KeepAudio` estiver desligado,
marca a sessão como `Done`, e o hook roda sem `EARSHOT_TRANSCRIPT` (commit `8873025`). A transcrição ao vivo
também não roda, nem a detecção de tarefas (ela precisa da transcrição: o seu status diz "transcription is off").

### Modo contínuo

Com `Trigger.Mode = Continuous`, `ContinuousLoopAsync` dispara a cada segundo e grava sessões "contínuas" de
`Trigger.ChunkMinutes` (15) uma atrás da outra, sem detecção. Os pedaços não contam como "ocupado" para as
atualizações (`IsBusy`), e pedaços silenciosos não produzem arquivo.

### Uma atualização chega durante uma reunião

`UpdateLoopAsync` baixa a nova versão, mas espera (`while (engine.IsBusy) await Task.Delay(10 s)`) até nenhuma
reunião estar sendo gravada ou transcrita. Então define `RestartRequest.Pending`, cancela o `cts`, e o
desligamento normal roda. Depois de `EngineControl.Release()`, o `Program.cs` instala o novo executável e o inicia
com os mesmos argumentos, `EARSHOT_BACKGROUND=1` e `--after-update <old pid>`. O novo processo espera o antigo
sair, remove o arquivo `.old` e começa a gravar. Veja [Atualizações](../03-modules/core-updates.md).

---

## Autoavaliação

1. Uma reunião durou 45 s e você fez uma captura de tela. Ela é transcrita?
   <details><summary>Resposta</summary>Sim. `Finish` descarta uma sessão mais curta que `MinSessionSeconds` só quando ela não tem capturas de tela: "A meeting with screenshots is kept however short it was: the user asked for them." (Uma reunião com capturas de tela é mantida, por mais curta que seja: o usuário as pediu.)</details>
2. Por que a transcrição de uma reunião aparece só um ou dois minutos depois que ela termina, mesmo quando durou uma hora?
   <details><summary>Resposta</summary>A transcrição ao vivo a transcreveu a cada 2 minutos no `ChunkCache` e diarizou as janelas completas no `DiarizationCache`; a passada final reaproveita tudo isso, então só os últimos minutos (mais a margem de 30 s) são processados.</details>
3. O Earshot é parado no meio de uma reunião com `earshot stop`. Qual é o status da sessão no disco, e quando ela é transcrita?
   <details><summary>Resposta</summary>`EndSession(discardIfShort: false)` a finaliza e `RequeuePending` salva `Pending`; o worker vê o token cancelado e a pula. O `RecoverUnfinished` da próxima inicialização a enfileira.</details>
4. Como o Earshot percebe que o computador dormiu, e o que ele faz?
   <details><summary>Resposta</summary>Dois ticks com mais de 60 s entre eles (`SleepGapThreshold`). Ele encerra a reunião no último tick antes do intervalo, corta as faixas para o que tinha sido gravado até ali e inicia uma nova sessão no próximo tick se o app ainda segurar o microfone.</details>
5. O que impede que uma reunião cuja transcrição derruba o Earshot seja tentada de novo para sempre?
   <details><summary>Resposta</summary>`Attempts` é incrementado e salvo antes de cada tentativa. `RecoverUnfinished` marca uma sessão `Transcribing` com `Attempts ≥ 3` como `Failed` em vez de enfileirá-la.</details>
6. Quem mostra o balão "Transcript ready", e como sabe?
   <details><summary>Resposta</summary>O `TrayIcon`, na sua atualização de 1 s: ele lê o `status.json`, e `Notices` vê que `LastTranscript` é diferente do snapshot anterior.</details>
7. Por que o motor para a passada ao vivo antes de transcrever uma reunião da fila?
   <details><summary>Resposta</summary>Só um modelo Whisper é carregado por vez (memória e GPU). A passada ao vivo é retomada num tick posterior, quando nada estiver sendo transcrito nem esperando.</details>
8. Você sai de uma chamada do Google Meet e, 5 segundos depois, entra numa chamada do Teams. Quantas transcrições?
   <details><summary>Resposta</summary>Duas. O Chrome deixou de ser visto enquanto o Teams segura o microfone; depois de `GraceSeconds` (20 s) o rastreador devolve `Switched`. (Se fosse o mesmo app, direto para outra chamada, seria uma.)</details>
9. Com a detecção de tarefas ligada, as passadas ao vivo rodam a cada 15 s com margem de 3 s. A transcrição final fica diferente?
   <details><summary>Resposta</summary>Não. O `ChunkCache` guarda cada pedaço pelo seu início e fim exatos: um pedaço cortado de outro jeito enquanto a reunião acontecia é simplesmente transcrito de novo no fim. Só muda **quando** os pedaços são transcritos; a diarização mantém o seu ritmo de 2 minutos.</details>

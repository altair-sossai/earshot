# Suporte e solução de problemas

[← Instalador](03-installer.md) · [Início](../README.md) · Próximo: [Modelo de ameaças →](../06-security-and-privacy/01-threat-model.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Do zero:** [Variáveis de ambiente](../08-concepts/environment-variables.md),
> [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md) (a fila de transcrição) e
> [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md) (como o `status.json` é gravado).

Esta página é para quem precisa responder a um "não funciona" sobre o Earshot: onde estão as evidências, o que cada
comando de diagnóstico realmente lê, como as transcrições que falharam são tentadas de novo, o que cada linha da
tabela de solução de problemas do README significa no código, e como coletar informações **sem vazar uma reunião**.

| Peça | Papel |
|---|---|
| [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | O gravador do arquivo de log |
| [`Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`: o que o gravador em segundo plano está fazendo, a cada segundo |
| [`Commands/StatusCommand.cs`](../../../../src/Earshot.Cli/Commands/StatusCommand.cs) | `earshot status` |
| [`Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry [--discard]` |
| [`Commands/GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`DevicesCommand.cs`](../../../../src/Earshot.Cli/Commands/DevicesCommand.cs) | `earshot gpu`, `earshot devices` |
| [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs), [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | Tentativas, falhas, novas tentativas automáticas |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | O balão "Transcription failed" e o menu *Retry failed transcriptions* |
| [`TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`Commands/TasksCommands.cs`](../../../../src/Earshot.Cli/Commands/TasksCommands.cs) | As linhas de log e o status da detecção de tarefas; `earshot tasks replay` |
| `CONTRIBUTING.md`, `SECURITY.md`, `.github/ISSUE_TEMPLATE/bug_report.md` | O que se pede aos usuários para enviar, e o que nunca enviar |

---

## Para que serve

O Earshot roda sem supervisão, em segundo plano, por semanas. Quando algo dá errado (uma reunião não gravada, uma
transcrição falhando, uma GPU lenta), ninguém está olhando. Por isso o código deixa três tipos de evidência:

1. **Um arquivo de log diário** com eventos operacionais (nunca o que foi dito).
2. **Um arquivo de status** reescrito a cada segundo enquanto o gravador roda, lido pelo ícone perto do relógio,
   pelo painel e pelo app.
3. **As pastas de sessão** das reuniões ainda não transcritas, cada uma com um `session.json` que guarda o seu
   status, as tentativas e o último erro.

E ele dá ao usuário comandos que leem essas evidências (`earshot status`, `earshot gpu`, `earshot devices`), mais
um que age sobre elas (`earshot retry`).

```mermaid
flowchart LR
    ENG["Gravador em segundo plano<br/>(earshot run)"] -->|"Log.Info/Warning/Error"| LOG[("logs\earshot-yyyyMMdd.log")]
    ENG -->|"a cada segundo"| ST[("status.json")]
    ENG -->|"por reunião"| SJ[("recordings\...\session.json")]
    ST --> TRAY["ícone perto do relógio / painel / app"]
    SJ --> STATUS["earshot status"]
    SJ --> RETRY["earshot retry"]
    LOG --> GPU["earshot gpu (Last used)"]
    LOG --> HUMAN["uma pessoa lendo o log"]
```

---

## Onde as coisas ficam

A partir do [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) (veja
[Configuração](../03-modules/core-configuration.md)):

| O quê | Padrão | Com `EARSHOT_HOME=X` |
|---|---|---|
| Configurações `config.json` | `%APPDATA%\Earshot` | `X` |
| Logs | `%LOCALAPPDATA%\Earshot\logs` | `X\logs` |
| `status.json`, `voices.json`, `app.json`, locks | `%LOCALAPPDATA%\Earshot` | `X` |
| Gravações (pastas de sessão) | `%LOCALAPPDATA%\Earshot\recordings` (ou `Output.AudioDir`) | `X\recordings` |
| Modelos | `%LOCALAPPDATA%\Earshot\models` (ou `Model.Directory`) | `X\models` |
| Transcrições | `Documents\Earshot\Transcripts` (ou `Output.TranscriptsDir`) | `X\transcripts` |
| Detecção de tarefas, durante uma reunião | `tasks.json` e `live.md` na pasta de gravação da reunião | o mesmo, em `X\recordings` |
| Detecção de tarefas, depois | `<nome da transcrição>.tasks.json` ao lado da transcrição | o mesmo, em `X\transcripts` |
| Página pedida por um balão de tarefa | `open-page.txt` em `%LOCALAPPDATA%\Earshot` (lido uma vez, ignorado depois de um minuto) | `X` |

O `earshot config path` imprime o arquivo de configurações; o `earshot status` imprime a pasta das transcrições.

---

## O log

```csharp
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Minimal file logger. By design it only receives operational metadata:
/// never write transcript text or audio content here.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _directory;

    public static event Action<LogEntry>? Written;

    /// <summary>Info by default; set EARSHOT_LOG_LEVEL=Debug to troubleshoot (e.g. why a GPU runtime was skipped).</summary>
    public static LogLevel MinimumLevel { get; set; } =
        Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;
```

- Quatro níveis, em ordem. Tudo abaixo de `MinimumLevel` é descartado.
- **`EARSHOT_LOG_LEVEL`** (`debug`, `Debug`... sem diferenciar maiúsculas de minúsculas) é lida **uma vez**, quando a
  classe é usada pela primeira vez. Mudá-la exige reiniciar o processo. Um valor inválido significa `Info`.
- `Written` é um evento disparado para cada entrada que passou pelo filtro de nível; o gravador em segundo plano o
  assina para mostrar os eventos recentes (abaixo).

```csharp
    public static void Error(string message, Exception? exception = null) =>
        Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");

    /// <summary>Writes the full exception (with stack trace) to the log file only, for troubleshooting.</summary>
    public static void Exception(string message, Exception exception) =>
        Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);
```

- `Error` com uma exceção acrescenta só o **tipo e a mensagem** (uma linha).
- `Exception` grava o **stack trace completo**, no nível Debug mas **forçado**: ele é gravado mesmo quando o nível
  é Info, e **não** é disparado pelo `Written`, então stack traces nunca chegam ao `status.json` nem à interface. Ele
  é usado para um erro não tratado da CLI ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs): "Unhandled error
  details:") e para falhas de exportação de áudio (`MeetingAudioExporter`).

```csharp
    private static void Write(LogLevel level, string message, bool force)
    {
        if (level < MinimumLevel && !force)
        {
            return;
        }

        var entry = new LogEntry(DateTimeOffset.Now, level, message);
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
                File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
            }
        }
        catch (IOException)
        {
            // Logging must never break recording.
        }
        catch (UnauthorizedAccessException)
        {
        }
        // ...
    }
```

- **Um arquivo por dia**, nomeado pela data local: `earshot-20261205.log`.
- **Uma linha por entrada** (exceto os stack traces forçados): a hora local com milissegundos, o nível em
  maiúsculas, a mensagem. Exemplo *(valores ilustrativos, formato real)*:

```text
2026-12-05 09:30:12.415 [INFO] Microphone in use by 'ms-teams'. Starting session.
2026-12-05 10:02:47.008 [INFO] Session 20261205-093012: transcript written (84 paragraphs, 2 screenshot(s)).
```

  (Os dois textos de mensagem vêm do [`EngineEvents`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs).)
- `InvariantCulture`: o mesmo formato em qualquer idioma do Windows.
- `lock (Gate)`: as threads de um mesmo processo não intercalam linhas. Vários processos do Earshot (o gravador, um
  comando da CLI, o app) acrescentam ao mesmo arquivo; o `File.AppendAllText` abre, acrescenta e fecha a cada vez,
  então eles se revezam. Se o arquivo estiver travado por outro por um instante, a `IOException` é engolida e aquela
  linha se perde: **"O log nunca pode atrapalhar a gravação."**
- A pasta é criada quando necessário.

**Limpeza.** `Log.Prune(keepDays = 14)` apaga os arquivos `earshot-*.log` que não são escritos há 14 dias. Ela roda
a cada inicialização do `earshot.exe` ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs), linha 15), e o
serviço de retenção também a chama com `Retention.Days` quando a retenção está ligada.

### O que o log contém, e o que não contém

A regra está no comentário da classe e no README ("Os logs ... contêm só metadados operacionais, nunca o que foi
dito"). Na prática, uma linha de log pode conter:

- o **app** que usou o microfone (`ms-teams`, `chrome`...), ids de sessão (data e hora), durações, contagens, nomes
  de modelos, runtimes e nomes de GPU;
- **nomes de arquivo das transcrições**, que por padrão incluem o título da reunião quando o app mostra um (o modelo
  padrão de nome de arquivo é `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`);
- **caminhos de pastas**, que incluem o nome do usuário do Windows;
- **mensagens de exceção** (uma linha cada);
- quando os [detalhes das reuniões](../03-modules/core-details.md) estão ligados, a linha `Details of <file> written
  in <s>s: <subject> · <tags>`, em que o assunto e as tags são gerados **a partir da transcrição**;
- quando a [detecção de tarefas](../03-modules/core-task-detection.md) está ligada, só ids, horários, contagens e o
  modelo: uma tarefa encontrada é registrada como `Task <id> found in <session> at 12:34 (40s after it was said, high
  confidence).`, nunca com o título (o código diz por quê: "the title comes from what was said, and the log never
  holds that"). Já os arquivos de tarefas (`tasks.json`, `<nome>.tasks.json`) e o `live.md` **contêm** o que foi dito.

Vale conhecer os dois últimos pontos antes de pedir a alguém que compartilhe um log; veja
[Coletando informações com segurança](#coletando-informações-com-segurança).

### Nível Debug: o que ele acrescenta

O conteúdo de Debug mais útil vem do próprio whisper.cpp.
O [`WhisperTranscriber`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs) repassa o log da própria
biblioteca nativa:

```csharp
// whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
{
    if (!string.IsNullOrWhiteSpace(message))
    {
        GpuDevices.Observe(message);
        var name = level.ToString();
        var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
        Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
    }
});
```

Os erros e avisos nativos sempre chegam ao log (como Warning); o resto (qual DLL foi tentada, qual GPU foi
encontrada, detalhes do carregamento do modelo) só no nível Debug. É por isso que o README diz: "Defina
`EARSHOT_LOG_LEVEL=Debug` para registrar no log por que um runtime foi pulado."

> ⚠️ **Atenção.** O gravador em segundo plano iniciado no logon (chave Run) ou pelo instalador **não** enxerga um
> `$env:EARSHOT_LOG_LEVEL` definido num terminal. Ou rode-o a partir desse terminal (`earshot run --foreground`), ou
> defina a variável para o usuário (*Sistema → Variáveis de ambiente*, ou
> `[Environment]::SetEnvironmentVariable('EARSHOT_LOG_LEVEL', 'Debug', 'User')`) e reinicie o Earshot. Remova-a
> depois: os logs de Debug crescem rápido.

---

## O arquivo de status

O [`StatusFile`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) é como processos separados (menu do ícone perto
do relógio, painel, app) veem o que o gravador está fazendo:

```csharp
/// <summary>
/// What the background process is doing, published every second so that separate processes
/// (the dashboard window, the tray menu) can show it. Contains metadata only, never transcript text.
/// </summary>
public sealed record StatusSnapshot(
    string Version,
    int ProcessId,
    DateTimeOffset UpdatedAt,
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    double RecordingSeconds,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    string Model,
    string Language,
    string TranscriptsDir,
    IReadOnlyList<StatusEvent> Events,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null,
    TaskDetection.TaskDetectionStatus? Tasks = null,
    IReadOnlyDictionary<string, string>? AppNames = null,
    string? AvailableUpdate = null)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);
    // ...
}
```

- Caminho: `status.json` na pasta de dados locais. Gravado com `SafeFile.WriteAllTextAtomic` (arquivo temporário +
  renomear), então quem lê nunca vê meio arquivo.
- **`StaleAfter` = 5 s.** Um snapshot mais velho que isso significa que o gravador sumiu (travou ou parou sem apagar o
  arquivo): quem lê o trata como "não está rodando".
- `Events`: as **últimas 8 entradas de log** do processo do gravador (`RunCommand.EventLines = 8`, alimentado pelo
  `Log.Written`). Os stack traces forçados ficam de fora (veja acima).
- `LastError` e `Failed`: o que o ícone perto do relógio usa para as suas notificações.
- `AvailableUpdate`: a versão mais nova encontrada, quando o usuário precisa pedir (`Updates.AutoInstall` desligado); senão, null.
- `Tasks`: null enquanto a detecção de tarefas está desligada. Senão `State` (`setup`, `ready`, `listening`,
  `paused`, `error`, `finishing`), `Count`, `New`, `Revision`, os caminhos do arquivo de tarefas e do `live.md`,
  `Model`, `Problem` (por que não pode rodar, ou o erro da última verificação) e `Paused`. Só contagens e caminhos,
  nunca o que foi dito.
- `Read` devolve `null` em qualquer erro de IO ou de JSON: "o Earshot não está rodando" é a interpretação segura.

> 🧪 **Experimente.** Com o Earshot rodando, `Get-Content "$env:LOCALAPPDATA\Earshot\status.json" | ConvertFrom-Json |
> Select-Object Version, State, CurrentApp, QueueLength, LastError` mostra o estado ao vivo (só leitura). Ele muda a
> cada segundo.

---

## `earshot status`

```csharp
public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
{
    var configStore = new ConfigStore();
    var options = configStore.Load();
    ShowOverview(configStore, options);
    ShowPendingSessions(options);
    ShowRecentTranscripts(options);
    return 0;
}
```

Três partes, todas a partir de arquivos (ele **não** pergunta nada ao gravador em execução):

1. **Painel de visão geral:** `Version`, `Config` (o caminho, ou "(defaults, not saved yet)"), `Mode`, `Language`,
   `Model` (com "(downloaded)" ou "(missing)", conferido no disco), `Transcripts`, `Start with Windows` (a chave
   Run), `Speakers` ("Me / Others", ou "told apart" mais um aviso quando os modelos de diarização não foram
   baixados), `Retention` ("keep forever", "delete audio after 30 day(s), keep transcripts" ou "delete after 30
   day(s)").
2. **"Sessions not transcribed yet"**: toda pasta de sessão cujo status no `session.json` não é `Done` (Recording,
   Pending, Transcribing ou Failed), com a sua duração e a última **mensagem de erro**. Quando há uma Failed:
   "Failed meetings keep their audio: 'earshot retry' transcribes them again ('--discard' deletes them)."
3. **"Recent transcripts"**: os 5 arquivos mais novos da pasta das transcrições.

A linha da versão é o motivo de o CONTRIBUTING e o modelo de relato de bug pedirem o "`earshot status`".

---

## Transcrições que falharam e novas tentativas

Uma transcrição pode falhar: a GPU fica sem memória, o disco enche, um arquivo de modelo está corrompido, a
biblioteca nativa derruba o processo. O Earshot nunca apaga o áudio de uma reunião que não tem transcrição.

```mermaid
stateDiagram-v2
    [*] --> Recording
    Recording --> Pending: a reunião terminou
    Pending --> Transcribing: a fila a pega (Attempts++)
    Transcribing --> Done: transcrição gravada
    Transcribing --> Pending: exceção, Attempts < 3 (nova tentativa em 30 s)
    Transcribing --> Failed: exceção, Attempts ≥ 3
    Transcribing --> Pending: desligamento (Attempts--)
    Transcribing --> Failed: encontrada como "Transcribing" ao iniciar com Attempts ≥ 3 (loop de travamento)
    Failed --> Pending: earshot retry / ícone / app (Attempts = 0)
    Failed --> [*]: earshot retry --discard (pasta apagada)
    Done --> [*]
```

**Contando as tentativas** ([`SessionTranscriber.TranscribeAsync`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs)):

```csharp
session.Status = SessionStatus.Transcribing;
session.Attempts++;
session.Error = null;
store.Save(session);
// ...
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
```

- `Attempts` é incrementado e **salvo antes** de o trabalho começar. Se o processo morrer no meio (um travamento
  nativo não pode ser capturado), o arquivo ainda diz `Transcribing` com a tentativa contada.
- Um desligamento não é uma falha: a tentativa é devolvida.
- Uma exceção: guarda a mensagem e, depois de `MaxAttempts` = **3**, marca a sessão como `Failed`.

**Tentar de novo mais tarde** ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)):
o `RecordFailure` define o texto de status. Com tentativas sobrando: "Transcription failed for ... (attempt N, trying
again shortly)" e a sessão volta para a fila depois de `RetryDelay` = **30 s**. Sem tentativas: "Could not
transcribe the meeting of ... after 3 attempts: ... Its audio is kept: retry from the tray menu or with
'earshot retry'."

**Proteção contra loop de travamento** (`RecoverUnfinished`, a cada inicialização do gravador):

```csharp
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
```

Sem isso, uma reunião que derruba o whisper.cpp derrubaria o Earshot a cada logon, para sempre.

**O que o usuário vê:** o balão "Transcription failed" do ícone perto do relógio ("... Its audio is kept:
right-click this icon and choose Retry."), o item de menu *Retry failed transcriptions (N)*, o botão "Tentar de
novo" da página Início do app e o `earshot status`. **A retenção nunca apaga uma sessão que falhou** (o áudio dela "é
tudo o que existe"; veja [Retenção](../03-modules/core-retention.md)).

**`earshot retry`** ([`RetryCommand`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs)):

```mermaid
flowchart TD
    A["earshot retry"] --> B{"sessões que falharam?"}
    B -->|nenhuma| OK["No failed transcriptions."]
    B -->|sim| L["lista as sessões (hora, app, duração, erro)"]
    L --> D{"--discard?"}
    D -->|sim| DEL["apaga as pastas delas"]
    D -->|não| R{"gravador rodando?"}
    R -->|sim| SIG["EngineControl.RequestRetry()<br/>o gravador as coloca de novo na fila (Attempts = 0)"]
    R -->|não| LOCK{"TryAcquire do lock"}
    LOCK -->|não| W["Earshot is starting; try again"]
    LOCK -->|sim| T["garante os modelos, transcreve cada uma aqui<br/>com uma barra de progresso"]
```

Quando o gravador está rodando, a transcrição precisa acontecer **lá** (um modelo na memória por vez), então o
comando só o sinaliza (um evento com nome; veja [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md)).
Caso contrário, ele pega o mesmo lock que o gravador pegaria e faz o trabalho ele mesmo.

---

## A tabela de solução de problemas do README, pelo lado do código

| Linha do README | O que está acontecendo no código | Onde |
|---|---|---|
| **Notificação "Transcription failed"** → corrija a causa vista no `earshot status`, depois *Retry* ou `earshot retry` | As 3 tentativas foram usadas; a sessão está `Failed` e o seu `Error` é a mensagem da última exceção, mostrada pelo `status` e pelo `retry` | Acima |
| **Um jogo ou chat de voz inicia gravações** → `Trigger.IgnoredApps` (por exemplo `steam`), ou `Trigger.OnlyApps` | A gravação começa quando **qualquer** app segura o microfone. Os padrões são comparados com o nome do app e a sua chave (caminho) por **início de palavra** (`MicActivityTracker.Matches`): `steam` casa com `Steam\steamapps\game.exe` e `steamwebhelper.exe`, mas não com `MSTeams`. Ignorados por padrão: `earshot`, `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder` (commit `e4925b2`: "Impede que 'steam' esconda o Teams") | [Detecção](../03-modules/core-detection.md) |
| **Toda fala aparece duas vezes (Me e Others)** → mantenha `Transcription.RemoveEcho = true` ou use fone de ouvido | Sem fone, o microfone ouve os alto-falantes. O `EchoFilter.Remove` descarta um segmento *Me* que se sobrepõe a um segmento *Others* (±1.5 s) e compartilha ≥ 60 % das suas palavras | [Transcrição](../03-modules/core-transcription.md) |
| **Palavras erradas para nomes e jargões** → `earshot vocabulary add`; defina o idioma | O `Transcription.Vocabulary` é acrescentado ao prompt do Whisper ("o Whisper lê cerca de 220 tokens dele"); `Language = auto` faz o Whisper adivinhar o idioma sozinho | [Transcrição](../03-modules/core-transcription.md) |
| **A transcrição está lenta** → `earshot gpu`, `earshot gpu install`, um modelo menor, `EARSHOT_LOG_LEVEL=Debug` | O `Model.Runtimes` (padrão `Cuda`, `Vulkan`, `Cpu`) é tentado em ordem; um runtime CUDA ausente cai para Vulkan ou CPU. O `earshot gpu` mostra o driver NVIDIA, o runtime CUDA, a ordem, a configuração de GPU e o **Last used**, lido de volta da linha de log mais nova `Loaded model '...' on runtime ...` (`ModelLoadLog`) | [Transcrição](../03-modules/core-transcription.md), [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Nada é gravado** → `earshot devices`; confira `IgnoredApps`; confira os logs | O `earshot devices` lista microfones e alto-falantes (tipo, nome, padrão, id) e sugere `config set Audio.MicDevice <name>`. A linha de log "Microphone in use by '...'. Starting session." mostra se a detecção chegou a disparar | [Áudio](../03-modules/core-audio.md), [Detecção](../03-modules/core-detection.md) |
| **Pessoas demais / de menos** → `Transcription.Speakers`, `DiarizationThreshold`, `DiarizationWindowMinutes = 0` | `Speakers` = 0 significa automático. O `DiarizationThreshold` (0.5) é o limiar do clustering: maior = menos pessoas. A diarização roda em janelas de 10 minutos unidas pela voz; 0 = a faixa inteira de uma vez | [Diarização](../03-modules/core-diarization.md), [Clustering](../08-concepts/clustering.md) |

> ⚠️ **Atenção.** Os comentários XML de `IgnoredApps` e `OnlyApps` no `EarshotOptions` ainda dizem "substring
> match, case-insensitive". A regra real é a comparação por início de palavra (sem diferenciar maiúsculas de
> minúsculas). Registrado nas constatações.

### Os comandos de diagnóstico num relance

| Comando | Lê | Não muda nada? |
|---|---|---|
| `earshot --version` | A versão informacional compilada | Sim |
| `earshot status` | Configuração, pastas de sessão, pasta das transcrições, chave Run | Sim |
| `earshot gpu` (`gpu status`) | Presença do driver NVIDIA, pasta do runtime CUDA, configuração, os logs | Sim |
| `earshot devices` | Os endpoints de áudio do Windows | Sim |
| `earshot models list` | O catálogo de modelos e a pasta dos modelos | Sim |
| `earshot startup status` | A chave Run | Sim |
| `earshot config show` / `config path` | As configurações | Sim |
| `earshot retry` | As sessões que falharam | **Não**: transcreve ou apaga |
| `earshot cleanup --dry-run` | O que a retenção apagaria | Sim (sem `--dry-run` ele apaga; desde o `95406e0`, uma opção digitada errado interrompe o comando) |
| `earshot tasks replay <meeting>` | Uma reunião gravada, as configurações | Sim para a reunião e as configurações: só grava numa pasta nova (`%TEMP%\earshot-replay\...` ou `--out`). Com um provedor, o texto da reunião **é enviado** a ele, como numa reunião real |

### Detecção de tarefas

A detecção de tarefas vem desligada (`TaskDetection.Enabled`); tudo abaixo supõe que ela foi ligada no app (a
página *Tarefas com IA*). O primeiro lugar a olhar é a linha no topo da página Tarefas do app, montada a partir das
mesmas verificações que `status.json` → `Tasks`. Veja [Detecção de tarefas](../03-modules/core-task-detection.md)
para entender como funciona.

| Sintoma | O que está acontecendo no código | O que conferir |
|---|---|---|
| "Ligada, mas não pode rodar: falta a chave de API da ..." | `TaskModels.Problem` → `ApiDetails.Problem`: não há chave do provedor no Gerenciador de Credenciais. `Pace` devolve null, então as passadas ao vivo mantêm o ritmo de 2 minutos e nada é verificado; `Tasks.State` é `setup` | Salvar a chave na página *Resumos com IA*; `earshot details key --test` |
| "... o modelo de linguagem deste computador não foi baixado" | Provedor `local` (ou `summaries` resolvendo para ele) e `DetailsCatalog.Missing` não está vazio | `earshot details download`, ou a página *Resumos com IA* |
| "... a transcrição está desligada" | A detecção precisa da transcrição ao vivo: `Transcription.Enabled` é false | A página *Transcrição* |
| O atalho não faz nada | O `GlobalHotkey` só é registrado pelo gravador (`earshot run`) e só enquanto a detecção está ligada. Teclas inválidas: `The task shortcut is invalid (...)`. Ocupado: `The task shortcut <keys> is already used by another app...` e um balão "Shortcut unavailable". Nenhuma reunião acompanhada: balão "Task not marked" | O log no início (`Task shortcut: Shift+Win+K.` quando deu certo); `TaskDetection.Hotkey` (as mesmas teclas do `Screenshots.Hotkey` são recusadas enquanto as capturas estão ligadas: "TaskDetection.Hotkey must differ from Screenshots.Hotkey (...)") |
| Nenhuma tarefa encontrada | A reunião foi acompanhada? Então as verificações rodaram; uma verificação que falha é tentada de novo, e depois de 3 falhas seguidas as verificações pausam por um minuto. Desligar *Detectar tarefas nesta reunião* na página Tarefas pausa a detecção naquela reunião. `Sensitivity = strict` só fica com pedidos explícitos | As linhas de log abaixo; `EARSHOT_LOG_LEVEL=Debug` para uma linha por verificação; `earshot tasks replay <meeting> --sensitivity broad` na mesma gravação, que imprime cada tarefa com o momento em que foi achada |
| Nenhum balão de tarefa | `TaskDetection.Notify` é `quiet` (só a contagem no fim) ou `off`, ou `Output.Notifications` é false, ou não há ícone perto do relógio (o gravador roda num console) | As configurações; a página Tarefas ainda mostra os cartões |
| "Could not save the tasks of ..." | `TaskStore.Update` esperou 30 s pelo mutex `Tasks`, ou a pasta não aceita escrita; a mudança fica na memória | Outro processo segurando o arquivo; disco e permissões |

As linhas de log, na ordem em que uma reunião as produz:

| Linha | Nível | Significado |
|---|---|---|
| `Task detection follows <session> (<model> via <provider>).` | Info | A primeira passada ao vivo de uma reunião acompanhada. Ausente: a detecção estava desligada, não podia rodar, ou a reunião estava pausada. |
| `Task check of <session> up to 12:34: N new line(s), N task(s), answered in 2.1s.` | Debug | Uma verificação do modelo. |
| `Task <id> found in <session> at 12:34 (40s after it was said, high confidence).` | Info | Uma tarefa mantida (`in the final reading` no lugar do atraso quando achada depois da reunião). |
| `Task marked by the user at 12:34.` | Info | O atalho foi pressionado. |
| `Task check of <session> failed (N in a row): <message>` | Warning | O erro do modelo (rede, chave recusada, resposta inválida...). Também gravado no `Error` do arquivo, que o app mostra. |
| `Task detection of <session>: N task(s) in N check(s), saved next to the transcript.` | Info | A leitura final terminou e o arquivo foi movido. |
| `Could not finish following <session>: ...`, `Could not tell that <session> ended: ...` | Warning | O engine capturou uma exceção do detector; a gravação e a transcrição seguem. |
| `Live transcription pace unavailable: ...` | Warning | `Pace` lançou uma exceção; o engine mantém o próprio ritmo. |

---

## Coletando informações com segurança

As regras do próprio projeto, vindas de três lugares:

- **CONTRIBUTING.md**: informe a versão (`earshot status`), a versão do Windows, o app de reunião, se usa fone ou
  não, o que aconteceu e "as linhas relevantes" do log. "**Nunca anexe gravações ou transcrições de reuniões
  reais**, e confira se os trechos de log e as capturas de tela não mostram nomes ou outras informações privadas. Os
  logs contêm só metadados operacionais, nunca o que foi dito, mas os caminhos de arquivo podem incluir o seu nome de
  usuário."
- **Modelo de relato de bug**: os mesmos campos, mais "GPU / runtime (a linha `runtime:` de uma transcrição)", que é
  gravada no front matter de cada transcrição pelo
  [`TranscriptWriter`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs), e um comentário HTML no topo:
  "Nunca anexe gravações ou transcrições de reuniões reais."
- **SECURITY.md**: problemas de segurança vão por um advisory **privado** do GitHub, não por uma issue.

Uma checklist prática para quem está ajudando:

1. Peça **linhas**, não arquivos: o trecho em volta do horário do problema.
2. Peça ao usuário para substituir o nome de usuário dele nos caminhos, e os **títulos das reuniões** nos nomes de
   arquivo das transcrições.
3. Se os detalhes das reuniões estiverem ligados, peça para remover as linhas `Details of ... written` (o assunto e
   as tags vêm da transcrição).
4. Para um problema numa transcrição, peça a linha `runtime:` e os campos do front matter, nunca o texto.
5. Para reproduzir, use o `earshot transcribe` num arquivo de áudio que **você** gravou, ou o áudio sintético dos
   testes.
6. Nunca peça o `config.json` inteiro: ele pode conter comandos de `OnSessionComplete` ou caminhos. As chaves de API
   não ficam nele (ficam no Gerenciador de Credenciais do Windows; veja
   [Gerenciador de Credenciais](../08-concepts/credential-manager.md)).
7. Nunca peça `tasks.json`, `<nome>.tasks.json` nem `live.md`: eles contêm citações e a transcrição ao vivo. Para um
   problema de detecção de tarefas, as linhas de log acima e `status.json` → `Tasks` bastam.

---

## 🧪 Experimente (numa pasta de dados descartável)

Estes comandos usam um `EARSHOT_HOME` temporário, então eles não leem nem gravam nada do Earshot de verdade (o lock e
os nomes dele ganham outro sufixo; veja [Build e publicação](01-build-and-publish.md)):

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-support-demo"
earshot status          # defaults, "(defaults, not saved yet)", no sessions
earshot gpu             # driver, runtimes order, "Last used: (no transcription yet)"
earshot devices         # your microphones and speakers (read-only)
Get-ChildItem "$env:EARSHOT_HOME\logs"   # the log of these commands, if any line was written
Remove-Item Env:EARSHOT_HOME
```

---

## E se...?

| Situação | O que acontece |
|---|---|
| O disco está cheio | As linhas de log se perdem em silêncio (IOException engolida); os erros de gravação aparecem no `LastError` e no erro da sessão |
| Não é possível escrever na pasta de logs | O mesmo: o log nunca lança exceção |
| O Earshot trava 3 vezes ao transcrever a mesma reunião | Na próxima inicialização a reunião é marcada como Failed ("Earshot stopped while transcribing this meeting.") em vez de travar de novo |
| O usuário roda `earshot retry` enquanto o gravador está iniciando | "Earshot is starting; run 'earshot retry' again in a moment." (saída 1) |
| O gravador está rodando, mas não responde ao evento de retry | "Earshot is running but did not answer. Restart it and try again." |
| O `status.json` é de um gravador que travou | Mais velho que 5 s → quem lê diz que não está rodando |
| `EARSHOT_LOG_LEVEL=verbose` | Não é nome de nível → Info |
| O download de um modelo para no meio | O que chegou fica em `<modelo>.partial`; a próxima tentativa (o app, `earshot models download` ou o gravador ao iniciar) escreve "Continuing the download of ... at N MB." e segue dali |
| Duas partes do Earshot precisam do mesmo modelo ao mesmo tempo (a configuração inicial e o gravador) | Uma baixa, a outra espera: "... is already being downloaded: waiting for it." |
| O Claude ou o Codex não encontra as reuniões | `earshot connect claude` (ou `codex`, ou *Conectar* na página Resumos com IA do app), depois feche e abra o agente. O log diz o que mudou ("Claude: changed claude_desktop_config.json.") ou por que não ("Could not connect ...") |
| Quer-se um log de 3 semanas atrás | Já era: logs com mais de 14 dias são apagados a cada inicialização |
| Quer-se uma lista de tarefas de 2 meses atrás | Apagada depois de `TaskDetection.KeepDays` (30) após o fim da reunião, ou junto com a transcrição |

---

## Autoavaliação

1. Por que `session.Attempts` é salvo antes de a transcrição começar, e o que aconteceria sem isso?
   <details><summary>Resposta</summary>Um travamento nativo mata o processo sem nenhuma chance de rodar um <code>catch</code>. Salvar antes significa que o travamento ainda conta; depois de 3 travamentos assim, o <code>RecoverUnfinished</code> marca a reunião como Failed. Sem isso, o Earshot poderia travar a cada inicialização, para sempre.</details>
2. Por que o `Log.Exception` grava no nível Debug com `force: true` em vez de no nível Error?
   <details><summary>Resposta</summary>O stack trace serve para a solução de problemas e deve sempre chegar ao arquivo, mas não pode aparecer na interface. O <code>force</code> passa por cima do filtro de nível e pula o evento <code>Written</code>, então ele nunca chega ao <code>status.json</code>.</details>
3. Um usuário definiu `EARSHOT_LOG_LEVEL=Debug` num terminal, mas o log não mostra nenhuma linha `whisper:`. Por quê?
   <details><summary>Resposta</summary>O gravador em segundo plano foi iniciado em outro lugar (no logon ou pelo ícone perto do relógio) e não herda a variável daquele terminal; além disso, o nível só é lido uma vez por processo. Defina-a para o usuário e reinicie o Earshot, ou rode-o em primeiro plano a partir daquele terminal.</details>
4. O que o `earshot gpu` lê para dizer "Last used"?
   <details><summary>Resposta</summary>Os arquivos de log mais novos, procurando a última linha que contém "Loaded model" e interpretando "Loaded model '...' on runtime X (GPU)."</details>
5. Por que o `earshot retry` não transcreve sozinho quando o gravador está rodando?
   <details><summary>Resposta</summary>Só um processo deve carregar o modelo e transcrever; o comando sinaliza o gravador (<code>RequestRetry</code>), que coloca de novo na fila as sessões que falharam, com as tentativas zeradas.</details>
6. Cite duas coisas num log que podem ser privadas, embora os logs "nunca contenham o que foi dito".
   <details><summary>Resposta</summary>Caminhos com o nome do usuário do Windows; nomes de arquivo de transcrições com os títulos das reuniões; o assunto e as tags dos detalhes das reuniões; mensagens de exceção.</details>
7. Por que `steam` em `IgnoredApps` não impede as gravações do Teams?
   <details><summary>Resposta</summary>A comparação é por início de palavra: o "steam" dentro de "MSTeams" não começa uma palavra, então não casa.</details>

📚 Para ir mais fundo:
[Relato privado de vulnerabilidades no GitHub](https://docs.github.com/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/privately-reporting-a-security-vulnerability) ·
[`File.AppendAllText`](https://learn.microsoft.com/dotnet/api/system.io.file.appendalltext) ·
[Variáveis de ambiente de um usuário](https://learn.microsoft.com/dotnet/api/system.environment.setenvironmentvariable)

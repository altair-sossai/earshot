# Arquitetura

[← O que o Earshot faz](01-what-earshot-does.md) · [Visão geral](01-what-earshot-does.md) · [Início](../README.md) · Próximo: [A vida de uma reunião →](03-life-of-a-meeting.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página é o mapa. Ela mostra como a solução está organizada, por que há três projetos, como as pastas e os
namespaces estão arrumados, como vários processos comandam **um** gravador, quem inicia quem, onde os dados
ficam, como o log e os erros são tratados, e quais partes do `Earshot.Core` dependem de quais. Cada módulo tem a
sua própria página em [Módulos](../03-modules/README.md); esta página explica como eles se encaixam.

> 📖 **Do zero:** [Processo e thread](../08-concepts/process-and-thread.md),
> [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md) e
> [Comunicação entre processos](../08-concepts/inter-process-communication.md) explicam as ideias do Windows que
> esta página usa.

---

## Organização da solução

```
Earshot/
├── Earshot.slnx                ← a solução (novo formato XML): 3 projetos em /src/, 2 em /tests/
├── Directory.Build.props       ← configurações que todo projeto herda (framework, nullable, avisos como erros...)
├── Directory.Packages.props    ← a versão de cada pacote NuGet, num lugar só (Central Package Management)
├── .editorconfig               ← estilo: namespaces de escopo de arquivo, 4 espaços, finais de linha LF
├── config.example.json         ← cada chave de configuração com o seu padrão (conferido por um teste)
├── src/
│   ├── Earshot.Core/           ← biblioteca: toda a lógica, sem interface
│   ├── Earshot.Cli/            ← earshot.exe: comandos, painel, gravador em segundo plano, ícone perto do relógio
│   └── Earshot.App/            ← earshot-app.exe: janela WPF por cima do gravador
├── tests/
│   ├── Earshot.Tests/          ← testes xUnit do Core e da Cli (só áudio sintético)
│   └── Earshot.App.Tests/      ← testes xUnit do aplicativo (textos, temas, configurações, páginas)
├── installer/                  ← instalador NSIS por usuário e o seu script de build
├── skills/analyze-meeting/     ← a skill para agentes, embutida no earshot.exe
├── .github/workflows/          ← CI, release automática, release
└── .signpath/                  ← configuração da assinatura de código
```

### `Earshot.slnx`

`.slnx` é o formato de solução em XML que substitui o antigo `.sln` em texto. Ele só lista os projetos, agrupados
nas pastas de solução `/src/` e `/tests/`, além de "Solution Items" (os dois arquivos props, `.editorconfig`,
`.gitignore`). Nada no build depende da solução: `dotnet build` de um projeto funciona sozinho.

### `Directory.Build.props`

O MSBuild importa automaticamente um arquivo com esse nome em todo projeto abaixo da pasta dele. O do Earshot
define:

```xml
<!-- v1 is Windows-only: WASAPI capture + registry-based microphone detection. -->
<TargetFramework>net11.0-windows</TargetFramework>
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
<LangVersion>latest</LangVersion>
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<InvariantGlobalization>false</InvariantGlobalization>
<Deterministic>true</Deterministic>
<DebugType>embedded</DebugType>
<!-- ... -->
<Version>0.1.0</Version>
<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
<!-- Normalizes source paths embedded in binaries (no local folder names in releases). -->
<ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
<PathMap Condition="'$(GITHUB_ACTIONS)' != 'true'">$(MSBuildThisFileDirectory)=/_/</PathMap>
```

O que cada linha compra:

| Configuração | Por quê |
|---|---|
| `net11.0-windows` + `win-x64` | APIs do Windows (WASAPI, registro, Gerenciador de Credenciais, ícone de bandeja em WinForms, WPF) e um único conjunto de runtimes nativos. |
| `Nullable=enable` + `TreatWarningsAsErrors` | Uma possível desreferência de `null` é um **erro de build**, não um aviso para ignorar. |
| `InvariantGlobalization=false` | Culturas reais são necessárias: o aplicativo fala três idiomas e as datas são formatadas. |
| `Deterministic`, `PathMap`, `ContinuousIntegrationBuild` | Mesmo código-fonte → mesmo binário; nenhum caminho `C:\Users\<name>\...` dentro dos arquivos publicados (privacidade). |
| `DebugType=embedded` | O PDB viaja dentro da DLL: os stack traces no log têm números de linha sem arquivos extras. |
| `Version` 0.1.0 + `IncludeSourceRevision...=false` | A versão real é passada pelo workflow de release; `AppInfo.Version` lê a versão informativa e corta tudo depois do `+`. |

### `Directory.Packages.props`

Com `ManagePackageVersionsCentrally=true`, os arquivos de projeto dizem `<PackageReference Include="NAudio.Wasapi" />`
**sem** versão; a versão fica uma vez só neste arquivo. Isso mantém Core, Cli, App e os testes na mesma versão de
tudo. Os pacotes, agrupados por quem os usa:

| Usado por | Pacotes |
|---|---|
| Core: áudio | `NAudio.Core`, `NAudio.Wasapi` 3.3.0 |
| Core: fala | `Whisper.net` 1.9.1 (os runtimes `Whisper.net.Runtime`, `.Vulkan` e o opcional `.Cuda` são referenciados pela Cli, que é o executável que os carrega) |
| Core: diarização | `org.k2fsa.sherpa.onnx` 2.0.3 |
| Core: provedores de IA | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` |
| Cli | `Spectre.Console`, `Spectre.Console.Cli` 0.57.2 |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` |
| Testes | `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`, `Spectre.Console.Testing` |

A publicação (arquivo único, trimming, ReadyToRun) é configurada no `.csproj` de cada executável e explicada em
[Publicação .NET](../02-fundamentals/06-dotnet-publishing.md) e [Build e publicação](../05-operations/01-build-and-publish.md).

---

## Três projetos, e por que o Core não tem interface

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>earshot.exe<br/>Spectre.Console + ícone WinForms"] --> CORE["Earshot.Core<br/>(biblioteca, sem interface)"]
    APP["Earshot.App<br/>earshot-app.exe<br/>WPF + MahApps"] --> CORE
    T1["Earshot.Tests"] --> CORE
    T1 --> CLI
    T2["Earshot.App.Tests"] --> APP
```

- **`Earshot.Core`** é uma biblioteca de classes simples. Ela referencia pacotes de áudio, de fala e de IA, mas
  **nenhum** framework de interface: nada de Spectre, de WinForms, de WPF. Ela fala com o mundo de fora por
  valores de retorno, eventos (`RecordingEngine.TranscriptWritten`, `Log.Written`), callbacks `IProgress<T>` e
  arquivos.
- **`Earshot.Cli`** (`AssemblyName` = `earshot`) é o executável de console. Ele também usa Windows Forms, mas só
  para o ícone perto do relógio e o atalho de captura de tela (`UseWindowsForms`, com os usings globais de
  `System.Windows.Forms` e `System.Drawing` removidos "to avoid clashes with Spectre types", para evitar conflitos
  com tipos do Spectre).
- **`Earshot.App`** (`AssemblyName` = `earshot-app`) é um `WinExe` WPF.

Por que a divisão importa:

1. **Duas frentes, um motor.** O aplicativo chegou depois da CLI (commit `38d84ea`, "Add the Earshot app, a
   window over the recorder"). Logo antes dele, o commit `7415205` moveu "recorder control, the one-window lock
   and voice teaching" (o controle do gravador, a trava de janela única e o ensino de vozes) da CLI para o Core:
   "The command line and the coming app need the same pieces" (a linha de comando e o aplicativo que está vindo
   precisam das mesmas peças). Como o Core não tinha interface, a mudança foi uma simples realocação.
2. **Testabilidade.** O Core pode ser testado com fakes (`IMicUsageSource`, `IAudioRecorder`, `ITranscriber`,
   `ISpeakerDiarizer`) e um `TimeProvider`, sem console nem janela. Veja [Testes](../04-tests/01-tests.md).
3. **As restrições de publicação são diferentes.** A CLI passa por trimming e é compilada com ReadyToRun; o WPF
   "does not support trimming" (não suporta trimming), então o aplicativo não passa (comentários nos dois
   `.csproj`). Manter a interface fora do Core mantém o Core compatível com trimming.
4. **`InternalsVisibleTo`.** O Core expõe os seus membros `internal` ao `Earshot.Tests`; a Cli, ao
   `Earshot.Tests`; o App, ao `Earshot.App.Tests`. Os testes conseguem alcançar helpers `internal static` (por
   exemplo `LiveTranscription.MinCovered`, `EarshotPaths.KernelObjectName(name, home)`) sem torná-los públicos.

---

## Pastas, recursos e namespaces

A regra é **uma pasta por recurso**, e **o namespace segue a pasta** (`Earshot.Core.Audio`,
`Earshot.Cli.Background`...). Os arquivos usam namespaces de escopo de arquivo (`namespace X;`), impostos pelo
`.editorconfig`. Uma classe grande pode ser dividida com `partial` em arquivos com o nome da parte:
`RecordingEngine.cs`, `RecordingEngine.Pause.cs`, `RecordingEngine.Queue.cs` (commit `75483ef`, "the engine's
pause and queue in files of their own", a pausa e a fila do motor em arquivos próprios).

### `src/Earshot.Core`

| Pasta / arquivo | Namespace | O que fica ali | Página do módulo |
|---|---|---|---|
| `Configuration/` | `Earshot.Core.Configuration` | `EarshotOptions` e as suas seções, `ConfigStore`, `ConfigValidator`, `ConfigPath` (chaves com pontos), `LiveConfig`/`ConfigReloader`, `EarshotPaths`, `FileNameTemplate` | [core-configuration](../03-modules/core-configuration.md) |
| `Detection/` | `Earshot.Core.Detection` | Quem usa o microfone (`AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `CompositeMicUsageSource`), `MicActivityTracker` (eventos de início/fim/troca), títulos de reunião a partir dos títulos das janelas | [core-detection](../03-modules/core-detection.md) |
| `Audio/` | `Earshot.Core.Audio` | `DualTrackRecorder` (microfone + loopback WASAPI), `TrackWriter`, `WavFile`/`PcmTrackReader`, `SampleConverter`, `AudioDevices`, `RestartBudget`, `MeetingAudioExporter` (MP3), `ReplayRecording` (uma cópia de teste toca uma reunião gravada como se fosse ao vivo) | [core-audio](../03-modules/core-audio.md) |
| `Transcription/` | `Earshot.Core.Transcription` | `WhisperTranscriber`, VAD e regiões de fala, `ChunkCache`, filtros de eco e de alucinação, catálogo/recomendação/download/movimentação de modelos, GPU e runtime CUDA, vocabulário, `TranscriptSegment`/`TranscriptMerger` | [core-transcription](../03-modules/core-transcription.md) |
| `Diarization/` | `Earshot.Core.Diarization` | `SherpaSpeakerDiarizer`, janelas e o seu cache, `SpeakerLinker`, `SpeakerAssigner`, impressões de voz, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` | [core-diarization](../03-modules/core-diarization.md) |
| `Pipeline/` | `Earshot.Core.Pipeline` | `RecordingEngine` (o loop sempre ligado), `SessionInfo`/`SessionStore`, `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`/`LivePace`/`LiveTranscript` (`MeetingCompanion.cs`), `StatusFile`, `PauseState`, `SessionHook`, tipos de progresso | [core-pipeline](../03-modules/core-pipeline.md) |
| `Output/` | `Earshot.Core.Output` | `TranscriptWriter`, `TranscriptFormat`, `TranscriptLibrary` (lista e pesquisa), arquivos de detalhes das reuniões, `McpServer` | [core-output](../03-modules/core-output.md) |
| `Details/` | `Earshot.Core.Details` | Detalhes das reuniões: `DetailsGenerator`, `LlamaServer`, `ApiDetails`, prompts e catálogos | [core-details](../03-modules/core-details.md) |
| `TaskDetection/` | `Earshot.Core.TaskDetection` | Detecção de tarefas (desligada por padrão): `TaskDetector` (o companheiro), `TaskPrompt`, `TaskModels`/`ITaskModel`, `TaskFile`/`TaskStore`, `AgentHandoff`, `TaskReplay` | [core-task-detection](../03-modules/core-task-detection.md) |
| `Platform/` | `Earshot.Core.Platform` | Cola com o Windows: `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables`, `StartupRegistration`, `ApiKeyVault`, `Hotkey`, `Shell`, `AppPageRequest` | [core-platform](../03-modules/core-platform.md) |
| `Retention/` | `Earshot.Core.Retention` | `RetentionService` | [core-retention](../03-modules/core-retention.md) |
| `Updates/` | `Earshot.Core.Updates` | `UpdateService` (GitHub Releases, troca do exe em execução) | [core-updates](../03-modules/core-updates.md) |
| `Diagnostics/` | `Earshot.Core.Diagnostics` | `Log` | [core-shared](../03-modules/core-shared.md) |
| `Agents/` | `Earshot.Core.Agents` | `AgentConnector` (coloca o servidor MCP do Earshot nas configurações do Claude e do Codex, e o tira), `ClaudeDesktopConfig`, `CodexConfig` | [agent-skill](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect) |
| arquivos da raiz | `Earshot.Core` | `AppInfo` (nome, versão), `Durations`, `HashedDownload`/`DownloadInterruptedException`, `JsonCacheFile`/`CacheKey`, `SafeFile` | [core-shared](../03-modules/core-shared.md) |

### `src/Earshot.Cli`

| Pasta | Namespace | O que fica ali | Página do módulo |
|---|---|---|---|
| `Program.cs` | (top-level statements) | Preparação do console, limpeza pós-atualização, o `CommandApp` do Spectre com cada comando, liberação da trava do gravador, reinício depois de uma atualização | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Commands/` | `Earshot.Cli.Commands` | Um arquivo por comando ou grupo de comandos (`RunCommand`, `StopCommand`, `ControlCommands` = pause/resume/skip, `RecordCommand`, `TranscribeCommand`, `ConfigCommands`, `ConnectCommand`, `TasksCommands` = `tasks replay`...) | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Background/` | `Earshot.Cli.Background` | `BackgroundMode` (inicia o gravador invisível), `TrayIcon` | [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Infrastructure/` | `Earshot.Cli.Infrastructure` | `Ui` (mensagens, carga da configuração, verificação de modelos), `Dashboard` (renderização), `DashboardWindow`, `ConsoleWindow` (console Win32), `CtrlCCancellation`, `StaMessageLoop`, `GlobalHotkey` (o atalho de tarefas), `AfterUpdate`, `RestartRequest` | [cli-program-and-commands](../03-modules/cli-program-and-commands.md), [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Screenshots/` | `Earshot.Cli.Screenshots` | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` | [cli-screenshots](../03-modules/cli-screenshots.md) |

### `src/Earshot.App`

| Pasta | Namespace | O que fica ali | Página do módulo |
|---|---|---|---|
| `App.xaml(.cs)` | `Earshot.App` | Inicialização: uma janela por vez, configuração inicial ou janela principal, reabrir depois de uma atualização | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `Services/` | `Earshot.App.Services` | `EngineClient` (conversa com o gravador), `SettingsService`, `AppPreferences`, `ThemeService`, `AppUpdater`, `DetailsService`, `ModelSetup`, `DownloadEstimate`, `DownloadProblem`, `Dialogs` | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `ViewModels/` | `Earshot.App.ViewModels` | Um view-model por página, mais `Common.cs` (`StatusMonitor`, `Notifier`) | [app-pages](../03-modules/app-pages.md) |
| `Views/` | `Earshot.App.Views` | Páginas e janelas XAML | [app-pages](../03-modules/app-pages.md) |
| `Controls/`, `Themes/`, `Localization/` | `Earshot.App.Controls`, `.Localization` | `SettingRow`, `HelpButton`, conversores; dicionários de recursos claro/escuro; `Loc` e os textos dos três idiomas | [app-shell-and-services](../03-modules/app-shell-and-services.md) |

---

## Helpers estáticos vs. instâncias

O Core tem cerca de 60 `static class` e cerca de 40 classes de instância. A escolha segue uma regra simples que
você pode conferir em qualquer arquivo:

| Tipo | Quando | Exemplos |
|---|---|---|
| **`static class`** | Funções puras (entrada → saída, sem estado escondido) | `TranscriptMerger.Merge`, `EchoFilter.Remove`, `SpeakerAssigner.Assign`, `MicActivityTracker.Matches` (um helper `internal static`), `FileNameTemplate`, `ConfigPath` |
| **`static class`** | Recursos únicos por processo, que são realmente globais | `Log` (um arquivo de log), `EngineControl` (uma trava de gravador por processo), `FrontWindow` (um papel de janela), `ChildProcessJob` (um job object, criado sob demanda), `EarshotPaths` |
| **`static class`** | Pequenos formatos de arquivo lidos/escritos numa chamada | `StatusFile`, `PauseState`, `MeetingVoices`, `WavFile`, `TaskStore`, `AppPageRequest` |
| **instância** | Coisas com tempo de vida e recursos a liberar (`IDisposable`) | `DualTrackRecorder`, `TrackWriter`, `WhisperTranscriber` (um modelo carregado), `SherpaSpeakerDiarizer`, `LlamaServer` (um processo filho), `PcmTrackReader` |
| **instância** | Coisas com estado que muda com o tempo | `RecordingEngine`, `MicActivityTracker`, `LiveTranscription`, `ConfigReloader`, `SessionStore`, `TaskDetector` |
| **instância atrás de uma interface** | Pontos de substituição para testes | `IMicUsageSource`, `IAudioRecorder`, `ITranscriber`, `ISpeakerDiarizer`, `IVoiceEmbedder`, `IMeetingTitleSource`, `ITaskModel`, `IMeetingCompanion` (também é como a detecção de tarefas se liga ao motor) |

As instâncias são criadas à mão (`new`), não por um contêiner de injeção de dependência. A raiz de composição do
gravador é um método só, `RunCommand.RunEngineAsync`:

```csharp
// Task detection: does nothing unless turned on (TaskDetection.Enabled), and can be turned on and off live.
await using var tasks = new TaskDetector(options);
// A test copy may play a recorded meeting again as the meeting being recorded (EARSHOT_REPLAY): never the real install.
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

Repare nas **fábricas** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): o motor cria um gravador novo para cada
reunião e um transcritor novo para cada trabalho, e o descarta depois, para que um modelo ou um dispositivo de
áudio só fique ocupado enquanto for necessário. Os testes passam fábricas que devolvem fakes.

`Companion` é a única peça opcional: um `IMeetingCompanion` a quem o motor pergunta o ritmo das passadas ao vivo e
conta o que acontece com cada reunião, sem nunca esperar por ele ([Detecção de tarefas](../03-modules/core-task-detection.md)).
`ReplayRecording` só é usado quando `EARSHOT_HOME` e `EARSHOT_REPLAY` estão os dois definidos.

Os view-models do aplicativo usam métodos `virtual` no `EngineClient` com o mesmo objetivo: os testes criam
subclasses dele (veja `tests/Earshot.App.Tests/Support/Fakes.cs`).

---

## Um gravador, muitos controladores

Esta é a ideia de arquitetura mais importante do Earshot. **Exatamente um processo grava**: o que foi iniciado
como `earshot run --background` (ou `earshot run --foreground`). Todo o resto (o painel no terminal, o menu do
ícone perto do relógio, `earshot stop/pause/resume/skip/retry`, o aplicativo WPF, o servidor MCP) é um
**controlador** ou um **observador** desse único processo.

```mermaid
flowchart LR
    subgraph REC["Processo do gravador (earshot.exe run --background)"]
        E[RecordingEngine]
        M(("mutex<br/>Local\Earshot.Run"))
        EV(("eventos<br/>Stop, Retry,<br/>Pause, Skip"))
        S[PublishStatusAsync]
    end
    SJ[("status.json")]
    PJ[("pause.json")]
    S -->|"a cada 1 s"| SJ
    CLI["earshot stop / pause /<br/>resume / skip / retry"] -->|"Set()"| EV
    APP["earshot-app.exe<br/>EngineClient"] -->|"Set()"| EV
    CLI -->|escreve| PJ
    APP -->|escreve| PJ
    PJ -->|"lido no evento Pause"| E
    SJ --> APP
    SJ --> DASH["earshot (painel)"]
    SJ --> MCP["earshot mcp"]
    APP -.->|"TryOpenExisting = rodando?"| M
    CLI -.->|"TryOpenExisting = rodando?"| M
    TJ[("tasks.json<br/>(mutex Local\Earshot.Tasks)")]
    E -->|"detecção de tarefas"| TJ
    APP -->|"enviada, descartada, pausada"| TJ
```

Os mecanismos, cada um de [Comunicação entre processos](../08-concepts/inter-process-communication.md):

| Necessidade | Mecanismo | Código |
|---|---|---|
| "O gravador está rodando?" e "só um pode rodar" | Um **mutex nomeado** usado como sinal de presença | `EngineControl.TryAcquire`, `IsRunningElsewhere` |
| "Pare", "tente de novo as que falharam", "releia a pausa", "pule esta reunião" | **Eventos nomeados de reset automático** | `EngineControl.Request*` / `Listen*` |
| "O que ele está fazendo?" | Um **arquivo JSON** reescrito a cada segundo | `StatusFile.Write` / `Read` |
| Dados que acompanham um comando (até quando pausar) | Um **arquivo JSON** + um evento para dizer "releia" | `PauseState` + `RequestPauseReload` |
| Dois escritores de um mesmo arquivo (o gravador acrescenta tarefas, o aplicativo as marca como enviadas ou descartadas) | Um **mutex nomeado** `Local\Earshot.Tasks` seguro enquanto se lê, altera e escreve, esperado até 30 s, nunca se escreve sem ele (um `IOException` em vez disso) | `TaskStore.Update`, `UpdateMeeting`, `Move` |
| "Abra o aplicativo nesta página" (um balão do ícone sobre uma tarefa) | Um **arquivo pequeno** lido uma vez | `AppPageRequest` (`open-page.txt`, ignorado depois de um minuto) |

### A trava: `EngineControl`

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
// ...
/// <summary>True when another process runs the recorder (holds its lock).</summary>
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

/// <summary>Takes the recorder's lock for this process; false when another process holds it.</summary>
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
```

Linha por linha:

- `KernelObjectName("Run")` dá `Local\Earshot.Run` (ou `Local\Earshot.Run.<16 hex chars>` com `EARSHOT_HOME`).
  `Local\` quer dizer "na minha sessão de logon", então dois usuários conectados no mesmo PC têm, cada um, o seu
  próprio gravador. Veja [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md).
- `IsRunningElsewhere` **não** espera no mutex. Ele só pergunta "existe um objeto com este nome?". Um objeto do
  kernel existe enquanto pelo menos um handle para ele estiver aberto, e o gravador mantém o seu handle aberto
  por toda a vida. Quando o gravador sai (mesmo por um crash), o Windows fecha os handles dele e o nome some.
- `TryAcquire` cria o mutex. `createdNew` é a resposta real: `true` quer dizer que ninguém o tinha. Quando é
  `false`, o handle é fechado na hora, para que este processo não mantenha o objeto vivo.
- A primeira linha de `IsRunningElsewhere` responde `false` dentro do próprio gravador, então o código que
  confere "há outro gravador rodando?" nunca vê a si mesmo.

O `Program.cs` libera a trava num `finally` em volta do comando inteiro, antes que um reinício por atualização
inicie a próxima versão:

```csharp
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}
```

`Release` chama `ReleaseMutex()` dentro de `try/catch (ApplicationException)`: um mutex pertence à **thread** que
o pegou, e depois de um `await` o código pode estar rodando em outra thread, onde `ReleaseMutex` lança uma
exceção. Ignorar isso é seguro aqui porque o mutex é usado como sinal de presença: o que importa é o `Dispose()`,
que fecha o handle e deixa o nome sumir. (O `FrontWindow`, abaixo, precisa de posse real e resolve o problema da
thread de outro jeito.)

### Os sinais: eventos nomeados

```csharp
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

private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

- O **gravador cria** cada evento (`new EventWaitHandle(..., name)` cria ou abre) quando começa a escutar. Um
  **controlador só o abre** (`TryOpenExisting`); se ele não existe, nenhum gravador está escutando, e `Request*`
  devolve `false` ("Earshot is not running").
- `AutoReset`: um `Set()` libera exatamente uma espera, e o evento volta sozinho ao estado não sinalizado.
- `ThreadPool.RegisterWaitForSingleObject` espera **sem uma thread dedicada**: o pool de threads vigia muitos
  handles ao mesmo tempo e roda o callback numa thread do pool quando o evento é sinalizado. `once: true` para o
  Stop (uma parada basta), `false` para os outros (eles podem vir muitas vezes).

A ligação em `RunCommand.RunEngineAsync`:

```csharp
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
// ...
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

Um evento **não leva dados**. Quando é preciso mandar dados, eles vão primeiro para um arquivo. "Pausar por 30
minutos" é:

```mermaid
sequenceDiagram
    participant C as earshot pause --minutes 30
    participant F as pause.json
    participant R as Gravador
    C->>F: PauseState.Write(LocalDir, now+30min)
    C->>R: EngineControl.RequestPauseReload() (sinaliza o evento)
    R->>F: ApplySavedPause() → PauseState.Read
    R->>R: PauseUntil(until): EndSession, state = Paused
    Note over R: o próximo status.json mostra PausedUntil
```

O arquivo também faz a pausa **sobreviver a um reinício** (uma atualização automática reinicia o gravador; ele lê
o `pause.json` na inicialização em `RunAsync` → `ApplySavedPause`), e é por isso que ele foi escolhido em vez de
passar a duração de algum outro jeito (commit `f13cf13`: "the pause is saved, so a restart (e.g. an automatic
update) stays paused", a pausa é salva, então um reinício, por exemplo uma atualização automática, continua
pausado).

### O status: `status.json`

O gravador publica um `StatusSnapshot` a cada segundo:

```csharp
private static async Task PublishStatusAsync(Func<StatusSnapshot> snapshot, Task engineTask)
{
    while (!engineTask.IsCompleted)
    {
        try
        {
            StatusFile.Write(snapshot());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Transient (e.g. a reader has the file open); try again next second.
        }

        await Task.WhenAny(engineTask, Task.Delay(1000));
    }
}
```

`StatusFile.Write` passa por `SafeFile.WriteAllTextAtomic` (escreve `status.json.tmp`, depois
`File.Move(..., overwrite: true)`), então um leitor vê o snapshot antigo ou o novo, nunca metade de um. Veja
[Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md). Os leitores o abrem com
`FileShare.ReadWrite | FileShare.Delete` para nunca bloquear o move de quem escreve, e tratam qualquer erro de
E/S ou de JSON como "sem status" (`null`).

Com a detecção de tarefas ligada, o snapshot também tem `Tasks`, um `TaskDetectionStatus` escrito por
`TaskDetector.Status()`:

| Campo | Conteúdo |
|---|---|
| `State` | `setup` (o modelo não pode ser usado: sem chave, não baixado, transcrição desligada), `ready`, `listening`, `paused`, `error`, `finishing` |
| `Count`, `New` | Quantas tarefas a reunião atual (ou a última) tem, e quantas ainda são novas |
| `Revision` | A revisão do arquivo de tarefas: o aplicativo só relê o arquivo quando ela muda |
| `File`, `LiveTranscript` | Caminhos do `tasks.json` e do `live.md` da reunião (as ferramentas MCP `list_tasks` e `live_transcript` os leem) |
| `Model`, `Problem`, `Paused` | O nome do modelo, por que ele não pode rodar ou por que a última verificação falhou, e se o usuário pausou a detecção nesta reunião |

**Nunca o que foi dito**: só contagens e caminhos. Com a detecção desligada, `Tasks` é `null`.

Um snapshot mais velho que `StatusSnapshot.StaleAfter` (5 s) é considerado **vencido**: o arquivo pode ter
sobrado de um gravador que foi morto antes de o seu `finally` apagá-lo. É por isso que todo leitor confere
**tanto** o mutex **quanto** a idade:

```csharp
// EngineClient (the app)
public virtual StatusSnapshot? Status()
{
    if (!IsRunning)
    {
        return null;
    }

    var status = StatusFile.Read();
    return status is null || status.IsStale(DateTimeOffset.Now) ? null : status;
}
```

### O lado do aplicativo: `EngineClient`

[`EngineClient`](../../../../src/Earshot.App/Services/EngineClient.cs) é todo o contato do aplicativo com o
gravador. Cada método corresponde a um dos mecanismos acima:

| Método | Faz |
|---|---|
| `IsRunning` | `EngineControl.IsRunningElsewhere()` |
| `Status()` | `StatusFile.Read()`, a não ser que esteja vencido ou o gravador não esteja rodando |
| `Start()` | inicia `earshot.exe run --background` com `EARSHOT_BACKGROUND=1` e `CreateNoWindow`, depois `EngineControl.WaitUntilRunning(20 s)` |
| `Stop()` | `RequestStop()` e depois `WaitUntilStopped(30 s)` |
| `Restart()` | `Stop() && Start()` (configurações que precisam de reinício) |
| `Pause(d)` / `Resume()` | escreve ou limpa o `pause.json`, depois `RequestPauseReload()` |
| `Skip()` / `RetryFailed()` | `RequestSkip()` / `RequestRetry()` |
| `RunCli(args)` | roda `earshot.exe <args>` oculto e espera até 10 min (usado para `earshot update`) |

O comentário da classe resume o projeto: "The app never records by itself." (O aplicativo nunca grava sozinho.)

### Uma janela por vez: `FrontWindow`

Uma segunda trava, independente, decide quem é dono **da janela do Earshot** (o aplicativo ou o painel no
terminal). Ela usa um mutex `Local\Earshot.Dashboard` e dois eventos, `.Show` e `.Close`. Ao contrário da trava
do gravador, esta precisa de posse real (`WaitOne` com timeout, para esperar uma janela que está fechando), e um
mutex pertence à thread que o pegou, então:

```csharp
// A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
// threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
```

A thread que segura a janela espera em três handles com `WaitHandle.WaitAny([stop, show, close])` e chama de
volta a interface. O aplicativo pede a um painel aberto que feche (`FrontWindow.RequestClose()`) e então
reivindica o papel, esperando até 5 s. A mecânica completa está em
[CLI: segundo plano e ícone](../03-modules/cli-background-and-tray.md) e
[App: shell e serviços](../03-modules/app-shell-and-services.md).

---

## Modelo de processos

Quem inicia quem, num dia normal:

```mermaid
flowchart TB
    LOGON((Logon)) -->|"HKCU Run: earshot.exe run --background"| L1["earshot.exe (console, visível por um instante)"]
    L1 -->|"BackgroundMode.Start()<br/>CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1"| REC["earshot.exe run --background<br/>O GRAVADOR"]
    L1 -->|sai| X1(( ))
    USER((Você)) -->|"earshot"| D["earshot.exe (painel)"]
    D -->|"inicia se não estiver rodando"| REC
    USER -->|"menu Iniciar"| APP["earshot-app.exe"]
    APP -->|"EngineClient.Start() se não estiver rodando"| REC
    APP -->|"RunCli('update')"| UPD["earshot.exe update"]
    REC -->|"Details.Generate ou TaskDetection (local)"| LS["llama-server.exe<br/>(num job object)"]
    REC -->|"Output.OnSessionComplete"| CMD["cmd.exe /d /s /c ..."]
    REC -->|"depois de uma atualização"| REC2["novo earshot.exe run --background<br/>--after-update &lt;pid&gt;"]
    TRAY["ícone: Open Earshot,<br/>ou um balão de tarefa (open-page.txt)"] -->|"Shell.Open"| APP
    APP -->|"um clique em Enviar: codex:// claude://"| AGAPP["app do Codex / Claude"]
    AGENT((Agente de IA)) -->|stdio| MCP["earshot.exe mcp"]
```

Os papéis do `earshot.exe`, decididos em `RunCommand.ExecuteAsync`:

```csharp
if (settings.Background || settings.Minimized)
{
    if (BackgroundMode.IsBackgroundProcess)
    {
        return await RunEngineAsync(EngineHostMode.Tray, cancellationToken);
    }

    if (EngineControl.IsRunningElsewhere())
    {
        return 0;
    }

    EnsureConfigExists(interactive: false);
    return BackgroundMode.Start() ? 0 : 1;
}

if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}

// Interactive default: background recorder + dashboard in this window.
```

| Chamada | `EARSHOT_BACKGROUND` | Papel |
|---|---|---|
| `earshot run --background` a partir de um console (por exemplo, no logon) | não definida | **Lançador**: inicia uma cópia invisível de si mesmo e sai. |
| `earshot run --background` iniciado por `BackgroundMode.Start` / `EngineClient.Start` / um reinício por atualização | `1` | **Gravador** com ícone perto do relógio (`EngineHostMode.Tray`). |
| `earshot run --foreground` | — | **Gravador** dentro deste console, com status ao vivo (`LiveConsole`). |
| `earshot` / `earshot run` com a saída redirecionada | — | **Gravador** imprimindo uma linha, depois só o log (`Console`). |
| `earshot` / `earshot run` interativo | — | **Painel**: garante que o gravador está rodando e depois mostra o `status.json` duas vezes por segundo. |
| qualquer outro comando | — | Ferramenta de vida curta; conversa com o gravador pelos mecanismos acima quando precisa. |

Por que o passo do lançador existe: um programa iniciado pela chave `Run` é um programa de **console**, então o
Windows lhe dá uma janela de console. O gravador não pode ter nenhuma. `BackgroundMode.Start()` relança o mesmo
executável com `CreateNoWindow = true` (o flag Win32 `CREATE_NO_WINDOW`) e uma variável de ambiente dizendo ao
filho qual é o seu papel (commit `bab1ddf`, "Run in the background with a notification-area (tray) icon", rodar em
segundo plano com um ícone na área de notificação).

### Threads dentro do gravador

| Thread | Criada por | Roda |
|---|---|---|
| Thread principal | .NET | `Program.cs` até o primeiro `await`, depois espera o `Main` terminar |
| Threads do pool | continuações `async`, `Task.Run` | loop do motor, loop do worker, publicador de status, recarregador de configuração, loop de atualização, loop de retenção, callbacks de eventos, passadas ao vivo, verificações de tarefas |
| "Earshot tray" (STA) | `StaMessageLoop` | loop de mensagens WinForms: `NotifyIcon`, menu, timer de atualização de 1 s |
| "Earshot screenshots" (STA) | `StaMessageLoop` | a janela oculta que recebe o atalho de teclado global |
| "Earshot task" (STA) | `GlobalHotkey` | a janela oculta que recebe `TaskDetection.Hotkey` (`Shift+Win+K`); só enquanto a detecção de tarefas está ligada |
| Threads de captura WASAPI | NAudio | callbacks `DataAvailable` do microfone e do loopback |
| Threads nativas | whisper.cpp, sherpa-onnx | inferência dos modelos |

O assunto inteiro é ensinado em [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md).

### Processos filhos

| Filho | Iniciado por | Amarrado ao tempo de vida do Earshot? |
|---|---|---|
| `llama-server.exe` | `LlamaServer.StartAsync` (gravador, aplicativo ou `earshot details run`; também `TaskModels.CreateAsync` para a detecção de tarefas com o modelo local, parado quando a reunião termina) | **Sim**: `ChildProcessJob.Add` o coloca num job com `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`, então ele morre mesmo que o Earshot caia. Também é morto explicitamente por `DisposeAsync`. |
| `cmd.exe` rodando `Output.OnSessionComplete` | `SessionHook.RunAsync` | **Não**: "the command keeps running" (o comando continua rodando) depois do timeout de vigilância de 30 minutos; o comando é do usuário. |
| O gravador | o lançador, o painel, o aplicativo | **Não**: ele precisa sobreviver a eles (fechar a janela nunca para a gravação). |
| A próxima versão depois de uma atualização | `UpdateService.Restart` | **Não**: ela substitui o processo atual. |
| `earshot.exe <command>` | o aplicativo (`EngineClient.RunCli`) | Não; o aplicativo espera por ele (10 min no máximo). |
| O app do Codex ou do Claude, ou uma ferramenta do próprio usuário (`TaskDetection.Tools`) | o aplicativo, num clique (`AgentHandoff.Open`: o link pelo shell) | **Não**: é um app do usuário; o Earshot só entrega o prompt a ele. |
| `claude mcp add` / `claude mcp remove` (o comando do próprio Claude Code) | `AgentConnector`, no `earshot connect claude` | Esperado, e encerrado depois de um minuto. |

---

## Pastas de dados e modo portátil

Todos os caminhos vêm de [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs); a tabela de
cada arquivo está em [O que o Earshot faz › Arquivos no disco](01-what-earshot-does.md#arquivos-no-disco).

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;

/// <summary>Roaming data (configuration).</summary>
public static string ConfigDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Earshot");

/// <summary>Machine-local data (models, logs, recordings, updates).</summary>
public static string LocalDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Earshot");
```

A **divisão roaming / local** segue as convenções do Windows: `%APPDATA%` (Roaming) pode acompanhar o usuário até
outro computador num domínio; `%LOCALAPPDATA%` fica nesta máquina. As configurações são pequenas e pessoais
(acompanham o usuário); os modelos têm gigabytes e as gravações são privadas e grandes (ficam).

`EARSHOT_HOME` substitui as duas por uma pasta só. Desde o commit `a8bd62d`, ela também renomeia todo **objeto do
kernel**, para que uma cópia portátil ou de teste possa rodar *ao lado* da instalada:

```csharp
internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

A pasta é normalizada (caminho completo, sem barra no fim, em maiúsculas) para que `C:\EarshotA` e
`c:\earshota\` deem o mesmo nome (teste `KernelObjectNameTests`), e depois passa por um hash: um caminho pode
conter caracteres que um nome de objeto do kernel não pode (`\` tem um significado ali), e o hash mantém o nome
curto. 8 bytes = 16 caracteres hexadecimais. O mesmo `InstanceName` dá nome ao valor de inicialização no registro
(commit `ffd3ac5`) e ao prefixo do cofre de chaves de API.

---

## Configuração ao vivo

O gravador lê o `config.json` uma vez na inicialização, e então `ConfigReloader.RunAsync` confere a hora da
última escrita do arquivo a cada 2 s. Uma mudança válida é aplicada **trocando seções inteiras** do objeto
`EarshotOptions` compartilhado:

```csharp
current.Model = fresh.Model;
current.Transcription = fresh.Transcription;
current.Trigger = fresh.Trigger;
current.Audio = fresh.Audio;
current.Output = fresh.Output;
current.Retention = fresh.Retention;
current.Details = fresh.Details;
current.TaskDetection = fresh.TaskDetection;
```

Isso funciona porque cada componente **lê a sua seção na próxima vez que precisa dela**
(`_options.Transcription...` na próxima transcrição), em vez de copiar os valores na construção. Atribuir uma
referência é atômico no .NET, então um leitor em outra thread vê a seção antiga ou a nova. O loop de detecção do
motor até percebe a troca pela referência:

```csharp
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(...);
}
```

As configurações **sobre as quais** os loops em execução são construídos não podem mudar ao vivo: `Trigger.Mode`,
`Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, e as seções inteiras `Screenshots` e `Updates`
(`LiveConfig.RestartOnly`). Os valores em execução delas são copiados de volta para o objeto novo antes da troca,
e o log diz "Restart Earshot to apply: ..." uma vez por configuração (commit `8dfc783`). Detalhes em
[Configuração](../03-modules/core-configuration.md).

---

## Log

[`Log`](../../../../src/Earshot.Core/Diagnostics/Log.cs) é um logger estático de 100 linhas, de propósito: sem
framework de log, sem arquivo de configuração.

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

    if (!force)
    {
        Written?.Invoke(entry);
    }
}
```

| Recurso | Como |
|---|---|
| Um arquivo por dia | `earshot-yyyyMMdd.log` em `LogsDir`; `Log.Prune()` apaga os arquivos com mais de 14 dias a cada inicialização da CLI; a retenção também faz essa limpeza. |
| Níveis | `Debug`, `Info`, `Warning`, `Error`; mínimo `Info`, ou `EARSHOT_LOG_LEVEL=Debug`. |
| Exceções | `Log.Error(msg, ex)` escreve `msg | Type: Message` (uma linha). `Log.Exception(msg, ex)` escreve o stack trace completo, forçado, só no arquivo. |
| Feed ao vivo | O evento `Written`. O gravador guarda as últimas 8 entradas (`RunCommand.EventLines`) e as publica no `status.json`, que é como o painel mostra os "eventos recentes". `Log.Exception` não o dispara, então os stack traces nunca chegam ao arquivo de status. |
| Segurança entre threads | `lock (Gate)` dentro de um processo. Vários processos do Earshot acrescentam linhas ao mesmo arquivo diário; uma colisão faz `AppendAllText` lançar `IOException`, que é engolida (a linha se perde, o programa segue). |
| Privacidade | "By design it only receives operational metadata: never write transcript text or audio content here." (Por projeto, ele só recebe metadados operacionais: nunca escreva aqui texto de transcrição nem conteúdo de áudio.) |

Duas mensagens são interpretadas de volta por outro código (o painel as colore, `earshot gpu status` encontra o
último carregamento de modelo). Cada uma é escrita **e** reconhecida num lugar só, `EngineEvents` e
`ModelLoadLog`, para que uma mudança no texto não possa quebrar o leitor em silêncio (commit `fcd216b`).

---

## Estilo de tratamento de erros

Leia alguns arquivos e os mesmos padrões aparecem em todo lugar:

1. **Filtros de exceção que nomeiam as falhas esperadas.** Não `catch (Exception)`, mas
   `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)`. Exceções inesperadas
   continuam aparecendo.
2. **Degradar, nunca perder a reunião.** Uma falha num passo secundário é registrada no log e o resultado
   principal é mantido: a diarização falha → rótulo genérico *Others* ("A diarization failure never loses the
   transcript", uma falha de diarização nunca perde a transcrição); as impressões de voz falham → pessoas
   numeradas; a exportação de áudio falha → a transcrição ainda é escrita ("the transcript must never be lost
   because of its audio", a transcrição nunca pode se perder por causa do áudio dela); o ícone perto do relógio
   falha → "recording keeps working without it" (a gravação continua funcionando sem ele); o log falha →
   "Logging must never break recording" (o log nunca pode quebrar a gravação).
3. **Helpers que "nunca lançam exceção" nas fronteiras.** `SessionHook.RunAsync` ("Never throws"),
   `StatusFile.Read` (devolve `null`), `PauseState.Read`, `SafeFile.Try*`. Quem chama não precisa de `try`.
4. **Persistir o estado antes do trabalho arriscado.** `SessionTranscriber.TranscribeAsync` salva
   `Status = Transcribing` e `Attempts++` **antes** de carregar o Whisper, para que um crash durante a
   transcrição seja contado (a proteção contra loop de crashes). Diante de uma `OperationCanceledException`, ele
   devolve a sessão para `Pending` e desfaz a tentativa.
5. **Cancelamento não é erro.** `catch (OperationCanceledException) when (token.IsCancellationRequested)` é a
   expressão idiomática para "pediram para pararmos". Veja
   [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md).
6. **Erros para o usuário na borda.** Na CLI, um único handler de exceções no `Program.cs` imprime `✗ message` e
   devolve o código de saída 1, e só registra no log os erros reais (não entrada errada: commit `b66799f`). No
   aplicativo, `DispatcherUnhandledException` registra no log, mostra uma caixa de mensagem e marca a exceção
   como tratada para a janela continuar aberta.
7. **Resultados tipados para problemas esperados.** `InstallResult`, `VoiceProblem`, `LiveConfig.Result`,
   `ConfigValidator.Validate` devolvendo uma lista de mensagens: quem chama decide como contar ao usuário, no
   idioma dele.

---

## Mapa de dependências do `Earshot.Core`

As setas querem dizer "usa um tipo de" (encontradas a partir das diretivas `using` e de referências relativas ao
namespace, como `Output.TranscriptWriter`). `Diagnostics` (o log) e `Configuration` são usados por quase tudo e
foram desenhados à parte para manter a figura legível.

```mermaid
flowchart TB
    Pipeline --> Detection
    Pipeline --> Audio
    Pipeline --> Transcription
    Pipeline --> Diarization
    Pipeline --> Output
    Pipeline --> Details
    Diarization --> Transcription
    Diarization --> Audio
    Diarization -.->|InlineProgress| Pipeline
    Transcription --> Audio
    Transcription -.->|catálogo de modelos| Details
    Details --> Output
    Details --> Transcription
    Details --> Platform
    Output --> Transcription
    Output -.->|StatusSnapshot| Pipeline
    Audio -.->|SessionInfo| Pipeline
    Retention --> Output
    Retention --> Pipeline
    Retention --> Audio
    Retention --> TaskDetection
    Updates --> Platform
    TaskDetection --> Pipeline
    TaskDetection --> Output
    TaskDetection --> Transcription
    TaskDetection --> Details
    TaskDetection --> Platform
    TaskDetection --> Audio
    Pipeline -.->|TaskDetectionStatus| TaskDetection
    Output -.->|"TaskStore (MCP)"| TaskDetection
    Audio -->|"ReplayRecording"| Detection
```

```mermaid
flowchart LR
    ALL["todas as pastas"] --> Diagnostics
    ALL --> Configuration
    Diagnostics -->|EarshotPaths| Configuration
    Configuration -.->|"Hotkey (validação)"| Platform
    Configuration -.->|"catálogos (validação)"| Details
    Configuration -.->|"MeetingTitle.Slug"| Detection
    Configuration -.->|"AgentHandoff.LinkProblem (validação)"| TaskDetection
    Platform --> Configuration
```

O que o mapa diz:

- **`Pipeline` é o centro.** É a única pasta que usa Detection, Audio, Transcription, Diarization, Output e
  Details juntos: ela orquestra; as outras fazem um trabalho cada uma.
- **`Detection` é uma folha** (ela só registra no log). Pode ser entendida e testada sozinha.
- **`TaskDetection` fica ao lado de `Pipeline`, não dentro dele.** O motor só a conhece como um
  `IMeetingCompanion` (declarado em `Pipeline`); quem a liga é a CLI. Desligada, ela não muda nada na ordem acima.
- **As setas pontilhadas são referências de volta**: tipos pequenos usados "para cima" (`Audio` →
  `Pipeline.SessionInfo` em `MeetingAudioExporter`; `Output` → `Pipeline.StatusSnapshot` em `McpServer`;
  `Diarization` → `Pipeline.InlineProgress`; `Configuration` → `Details`/`Platform`/`Detection` para validação e
  nomes de arquivo; `Pipeline` → `TaskDetection.TaskDetectionStatus` em `StatusSnapshot`; `Output` → `TaskStore` em
  `McpServer`; `Configuration` → `AgentHandoff.LinkProblem` para conferir `TaskDetection.Tools`). Elas formam ciclos entre namespaces. Dentro de um assembly só, isso compila sem problemas; só
  importa se uma pasta um dia fosse movida para um projeto próprio.
- **Os helpers da raiz** (`SafeFile`, `CacheKey`, `HashedDownload`, `AppInfo`) são usados em várias pastas e não
  dependem de nada além do .NET (e do `Log`).

Os executáveis dependem só do Core (`ProjectReference`), nunca um do outro. O aplicativo encontra o `earshot.exe`
em tempo de execução, ao lado de si mesmo (`Executables.FindCli`, substituível com `EARSHOT_CLI`).

---

## Autoavaliação

1. Por que os pacotes de runtime do Whisper (`Whisper.net.Runtime`, `.Vulkan`) são referenciados pelo
   `Earshot.Cli` e não pelo `Earshot.Core`?
   <details><summary>Resposta</summary>São bibliotecas nativas que precisam ser copiadas ao lado do executável que as carrega (e empacotadas no arquivo único dele). O Core só precisa da API gerenciada (`Whisper.net`). O executável decide quais runtimes nativos vão junto.</details>
2. Um controlador chama `EngineControl.RequestStop()` e recebe `false`. O que isso quer dizer?
   <details><summary>Resposta</summary>`EventWaitHandle.TryOpenExisting` não encontrou nenhum evento com esse nome: nenhum gravador registrou um ouvinte de parada, então nenhum está rodando (nesta sessão de logon e nesta pasta de dados).</details>
3. Por que o `FrontWindow` dedica uma thread ao seu mutex e o `EngineControl` não?
   <details><summary>Resposta</summary>O `FrontWindow` precisa de posse real (ele espera com `WaitOne` e precisa chamar `ReleaseMutex` depois), e um mutex pertence à thread que o pegou; o código de interface e as continuações de `await` pulam de thread. O `EngineControl` usa o mutex só como sinal de presença (o nome existe?), então a thread dona não importa; fechar o handle basta.</details>
4. Quais configurações não podem mudar enquanto o gravador roda, e por quê?
   <details><summary>Resposta</summary>`Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*` e `Updates.*`: os loops, os timers, o atalho de teclado e as pastas em execução são construídos a partir delas na inicialização (`LiveConfig.RestartOnly`).</details>
5. O que quebraria se `StatusFile.Write` escrevesse o arquivo diretamente, em vez de passar por um arquivo `.tmp` e um move?
   <details><summary>Resposta</summary>Um leitor (aplicativo, painel, ícone perto do relógio) poderia abrir o arquivo enquanto ele está escrito pela metade e não conseguir interpretá-lo, mostrando "não está rodando" por um instante. O move atômico faz os leitores verem o snapshot antigo ou o novo.</details>
6. Dois usuários estão conectados no mesmo PC (troca rápida de usuário). Os dois podem ter um gravador?
   <details><summary>Resposta</summary>Sim. Os nomes começam com `Local\`, que é por sessão de logon, então cada sessão tem o seu próprio mutex `Earshot.Run` e os seus próprios eventos.</details>
7. Por que o `RecordingEngine` recebe um `Func<IAudioRecorder>` em vez de um `IAudioRecorder`?
   <details><summary>Resposta</summary>Um gravador segura dispositivos de áudio e arquivos; o motor cria um por reunião e o descarta quando a reunião termina. Os testes passam uma fábrica que devolve fakes.</details>

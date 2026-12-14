# Módulos

[← Aplicativos de console com Spectre](../02-fundamentals/09-console-apps-with-spectre.md) · [Início](../README.md) · Próximo: [Configuração →](core-configuration.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

O código do Earshot vive em três projetos. Cada **pasta** de um projeto é um módulo: um grupo de classes que
responde a uma pergunta. Esta página é o mapa: o que cada módulo responde, as suas classes principais e como os
módulos dependem uns dos outros.

## Os módulos

### `Earshot.Core` — tudo o que não é janela

| Módulo | A pergunta que ele responde | Classes principais |
|---|---|---|
| [Configuração](core-configuration.md) | O que o usuário escolheu, e onde fica cada arquivo? | `EarshotOptions`, `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotPaths`, `FileNameTemplate` |
| [Detecção](core-detection.md) | Há uma reunião acontecendo agora, em qual app, e como ela se chama? | `MicActivityTracker`, `AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `MeetingTitle`, `WindowTitleSource` |
| [Áudio](core-audio.md) | Como gravamos o microfone e o som do computador como duas faixas alinhadas, e as salvamos com segurança? | `DualTrackRecorder`, `TrackWriter`, `WavFile`, `SampleConverter`, `MeetingAudioExporter`, `AudioDevices` |
| [Transcrição](core-transcription.md) | Como uma faixa vira linhas de texto com tempo marcado? | `WhisperTranscriber`, `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `GpuDevices`, `CudaRuntime`, `EchoFilter`, `HallucinationFilter`, `VocabularyList`, `ChunkCache` |
| [Diarização](core-diarization.md) | Quem, entre os outros participantes, disse cada fala? É alguém que conhecemos? | `SpeakerDiarizer`, `SpeakerLinker`, `SpeakerAssigner`, `VoiceEmbedder`, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` |
| [Pipeline](core-pipeline.md) | Como detecção, gravação, transcrição e saída trabalham juntas, uma reunião depois da outra? | `RecordingEngine` (três arquivos partial), `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`, `StatusFile`, `SessionHook`, `SessionInfo` |
| [Saída](core-output.md) | Como é uma transcrição, como encontramos reuniões passadas, e como agentes de IA as leem? | `TranscriptWriter`, `TranscriptLibrary`, `TranscriptFormat`, `MeetingDetails`, `McpServer` |
| [Detalhes da reunião](core-details.md) | Quem escreve o assunto, as tags, as pessoas e o resumo de cada reunião? | `DetailsGenerator`, `DetailsPrompt`, `LlamaServer`, `ApiDetails`, `ApiCatalog`, `DetailsCatalog`, `DetailsSetup` |
| [Detecção de tarefas](core-task-detection.md) | Enquanto uma reunião é gravada, que tarefas alguém pediu, e como elas vão para o app do Codex ou do Claude? | `TaskDetector`, `TaskPrompt`, `TaskModels`, `TaskStore`, `AgentHandoff`, `TaskReplay` |
| [Platform](core-platform.md) | De quais peças específicas do Windows o Earshot precisa? | `EngineControl`, `Hotkey`, `FrontWindow`, `StartupRegistration`, `ApiKeyVault`, `ChildProcessJob`, `Executables`, `Shell`, `AppPageRequest` |
| [Retenção](core-retention.md) | Quais arquivos antigos podem ser apagados, e quais nunca podem? | `RetentionService` |
| [Atualizações](core-updates.md) | Existe uma versão mais nova, e como a instalamos com segurança? | `UpdateService`, `HashedDownload` |
| [Auxiliares compartilhados](core-shared.md) | Pequenas peças usadas em todo lugar | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `Durations` |

### `Earshot.Cli` — `earshot.exe`

| Módulo | A pergunta que ele responde | Classes principais |
|---|---|---|
| [Programa e comandos](cli-program-and-commands.md) | O que cada `earshot <command>` faz? | `Program`, uma classe por comando em `Commands/` |
| [Segundo plano e ícone](cli-background-and-tray.md) | Como o gravador vive perto do relógio, e como o painel dele é mostrado? | `BackgroundMode`, `TrayIcon`, `Dashboard`, `DashboardWindow`, `StaMessageLoop`, `CtrlCCancellation` |
| [Capturas de tela](cli-screenshots.md) | Como `Shift+Win+X` coloca o slide que está na tela dentro da transcrição? | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` |
| [Skill para agentes](agent-skill.md) | O que um agente de IA de programação aprende com `analyze-meeting`, como ela é instalada, e como o Claude e o Codex são conectados às reuniões? | `SKILL.md`, `SkillCommand`, `AgentConnector`, `ConnectCommand` |

### `Earshot.App` — `earshot-app.exe`

| Módulo | A pergunta que ele responde | Classes principais |
|---|---|---|
| [Shell e serviços](app-shell-and-services.md) | Como a janela começa, segue o tema e o idioma do Windows e comanda o gravador? | `App`, `EngineClient`, `SettingsService`, `ThemeService`, `Loc`, `Strings`, `SettingRow`, `HelpButton` |
| [Páginas](app-pages.md) | O que cada página mostra e faz? | `MainViewModel`, `HomeViewModel`, `MeetingsViewModel`, `TasksViewModel`, `AiViewModel`, `TaskSettingsViewModel`, `VoicesViewModel`, ... e as suas views |

## Como ler as tabelas

Cada módulo é uma **pasta**. Dentro dela, os arquivos têm o nome da classe que contêm, uma classe por arquivo
(exceto alguns records e enums pequenos, mantidos junto da classe que os usa). Não há pastas `Contracts/` nem
`Interfaces/`: o Earshot declara uma interface só onde um teste precisa substituir uma peça que toca em hardware,
no Windows ou em um modelo (`IAudioRecorder`, `IMicUsageSource`, `IMeetingTitleSource`, `ITranscriber`,
`ISpeakerDiarizer`, `IVoiceEmbedder`, `ITaskModel`, e `IDialogs` no aplicativo), ao lado da classe que a implementa, e no resto
trabalha com classes concretas e helpers `static`. Mais uma interface é uma costura do próprio projeto:
`IMeetingCompanion`, pela qual a detecção de tarefas acompanha o motor sem que o motor a conheça. A página
[Arquitetura](../01-overview/02-architecture.md) explica as convenções.

Um jeito útil de agrupar os módulos é pelo seu **papel**:

| Papel | Módulos | Característica |
|---|---|---|
| Orquestração | Pipeline, segundo plano da CLI | Decidem a ordem das coisas e o que fazer com cada resultado |
| Observar a máquina | Detecção, Plataforma | Perguntam ao Windows o que está acontecendo (sessões de áudio, registro, janelas); não mudam nada |
| Capturar | Áudio, capturas de tela da CLI | Transformam o que o computador ouve e mostra em arquivos |
| Entender | Transcrição, Diarização, Detalhes, Detecção de tarefas | Rodam modelos: fala → texto, voz → pessoa que fala, texto → resumo, texto → tarefas |
| Produzir | Saída, Skill para agentes | Escrevem e servem o que o usuário e os agentes de IA dele leem |
| Manter tudo arrumado | Retenção, Atualizações | Apagam o que expirou; substituem o programa por um mais novo |
| Falar com pessoas | Comandos da CLI, ícone da CLI, App | Console, ícone perto do relógio, janela, notificações |
| Fundação | Configuração, Utilitários compartilhados | Lidos por todos os outros módulos |

## Dependências entre módulos

O grafo abaixo é calculado a partir das linhas `using Earshot.Core.<Module>` de cada pasta (importações de
namespace), então uma seta quer dizer "o código deste módulo se refere àquele". `Diagnostics` (`Log`) é usado
por quase todos e fica de fora para manter a figura legível.

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>(earshot.exe)"] --> PIPE
    APP["Earshot.App<br/>(earshot-app.exe)"] --> PLAT
    APP --> CONF
    APP --> DET2[Detalhes]
    CLI --> PLAT
    CLI --> UPD[Atualizações]
    APP --> UPD
    CLI --> TASK[Detecção de tarefas]
    APP --> TASK

    PIPE[Pipeline] --> DETE[Detecção]
    PIPE --> AUD[Áudio]
    PIPE --> TRA[Transcrição]
    PIPE --> DIA[Diarização]
    PIPE --> OUT[Saída]
    PIPE --> DET2
    PIPE --> CONF[Configuração]

    DIA --> TRA
    DIA --> AUD
    OUT --> TRA
    TRA --> AUD
    DET2 --> OUT
    DET2 --> TRA
    DET2 --> PLAT[Plataforma]
    RET[Retenção] --> OUT
    RET --> AUD

    TASK --> PIPE
    TASK --> OUT
    TASK --> TRA
    TASK --> DET2
    TASK --> PLAT
    TASK --> AUD
    OUT --> TASK

    AUD --> CONF
    TRA --> CONF
    DIA --> CONF
    OUT --> CONF
    PLAT --> CONF
    DET2 --> CONF
    RET --> CONF
    TASK --> CONF
```

O que o grafo mostra:

- **O Pipeline é o centro.** É o único módulo do Core que conhece todos os outros; é ali que mora a ordem
  "detectar → gravar → transcrever → diarizar → escrever → detalhes → hook".
- **Detecção e Atualizações são folhas.** Não dependem de nada além do log, o que as torna fáceis de testar
  com fakes.
- **Os dois executáveis são finos.** `Earshot.Cli` e `Earshot.App` basicamente chamam o Core. A CLI usa o
  Pipeline (ela roda o gravador); o aplicativo nunca usa: ele conversa com o gravador por meio da
  [Platform](core-platform.md) (`EngineControl`) e do arquivo de status, então uma reunião nunca pode ser
  gravada duas vezes.
- **A detecção de tarefas fica ao lado do Pipeline.** Ela usa tipos do Pipeline (`IMeetingCompanion`,
  `SessionInfo`, `LiveTranscript`), mas o Pipeline não tem nenhum `using` dela: a CLI entrega um `TaskDetector`
  ao motor (`RecordingEngine.Companion`), e o motor só vê a interface.
- Algumas setas vão "para trás" nas importações de namespace (por exemplo, `Audio` se refere a um tipo em
  `Pipeline`, `Configuration` a um em `Details`). São referências de tipo dentro de um mesmo assembly, não uma
  regra de camadas sendo imposta; [Pontos de atenção](../06-security-and-privacy/02-points-of-attention.md) lista
  essas setas.

Quanto cada executável usa cada módulo do Core (número de linhas `using`, uma medida grosseira de acoplamento):

| Módulo do Core | `Earshot.Cli` | `Earshot.App` |
|---|---|---|
| Configuration | 21 | 15 |
| Platform | 18 | 13 |
| Pipeline | 12 | 4 |
| Transcription | 11 | 4 |
| Diagnostics | 8 | 7 |
| Audio | 6 | 1 |
| Output | 5 | 5 |
| Updates | 5 | 2 |
| Details | 2 | 7 |
| TaskDetection | 2 | 2 |
| Diarization | 2 | 1 |
| Retention | 2 | 0 |
| Detection | 1 | 0 |

## Ordem sugerida

Se você está lendo os módulos pela primeira vez, siga o caminho que uma reunião percorre:

1. [Configuração](core-configuration.md): todo o resto a lê.
2. [Detecção](core-detection.md) → [Áudio](core-audio.md): a reunião começa e é gravada.
3. [Transcrição](core-transcription.md) → [Diarização](core-diarization.md): o áudio vira texto com autoria.
4. [Pipeline](core-pipeline.md): como as peças acima são encadeadas, enfileiradas e repetidas em caso de falha.
5. [Saída](core-output.md) → [Detalhes da reunião](core-details.md): a transcrição e o seu resumo;
   [Detecção de tarefas](core-task-detection.md): as tarefas encontradas enquanto a reunião acontece (opcional).
6. [Platform](core-platform.md), [Retenção](core-retention.md), [Atualizações](core-updates.md),
   [Auxiliares compartilhados](core-shared.md).
7. Os executáveis: [CLI](cli-program-and-commands.md), [segundo plano e ícone](cli-background-and-tray.md),
   [capturas de tela](cli-screenshots.md), [shell do aplicativo](app-shell-and-services.md),
   [Páginas do app](app-pages.md), [skill para agentes](agent-skill.md).

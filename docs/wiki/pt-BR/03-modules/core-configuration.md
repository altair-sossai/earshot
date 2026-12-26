# Configuração

[← Módulos](README.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Detecção →](core-detection.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Configuration/`](../../../../src/Earshot.Core/Configuration/)

```
Configuration/
├── EarshotOptions.cs     ← todas as configurações: 9 classes de opções, 3 enums, TranscriptAudioKinds
├── ConfigStore.cs        ← lê e grava o config.json (System.Text.Json, comentários permitidos, salvamento atômico)
├── TaskDetectionOptions.cs ← a seção TaskDetection: TaskDetectionOptions, TaskProject, TaskTool
├── ConfigValidator.cs    ← verifica um EarshotOptions inteiro, uma mensagem por problema, na ordem das configurações
├── ConfigPath.cs         ← acesso "Seção.Chave" por reflection: listar, ler, definir a partir de texto (earshot config set)
├── LiveConfig.cs         ← LiveConfig (o que mudou, o que vale ao vivo) + ConfigReloader (vigia o arquivo)
├── EarshotPaths.cs       ← onde cada arquivo fica; EARSHOT_HOME / EARSHOT_CONFIG; nomes de objetos do kernel por cópia
└── FileNameTemplate.cs   ← transforma "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}" num caminho relativo seguro
```

Peças fora da pasta que participam do mesmo recurso:

| Peça | Onde | Papel |
|---|---|---|
| `config.example.json` | [raiz do repositório](../../../../config.example.json) | Todas as chaves com seus padrões, para quem edita à mão |
| `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | [`src/Earshot.Cli/Commands/ConfigCommands.cs`](../../../../src/Earshot.Cli/Commands/ConfigCommands.cs) | `earshot config` (assistente), `config show`, `config set <key> [value]`, `config path` |
| `RunCommand.RunEngineAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Carrega e valida o arquivo e depois inicia um `ConfigReloader` a cada 2 segundos |
| `SettingsService` | [`src/Earshot.App/Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs) | O app edita o mesmo arquivo; usa `ConfigValidator` e `LiveConfig.Changed` |
| `RecordingEngine.MicActivityLoopAsync` | [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Percebe uma seção `Trigger` trocada e reconfigura o rastreador do microfone |
| `MeetingTitle.Slug` | [`src/Earshot.Core/Detection/MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs) | Gera o token `{title}` do template de nome de arquivo |
| `Hotkey.TryParse` | [`src/Earshot.Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Usado pelo validador para `Screenshots.Hotkey` e `TaskDetection.Hotkey` |
| Testes | [`tests/Earshot.Tests/Configuration/`](../../../../tests/Earshot.Tests/Configuration/) | `ConfigurationTests.cs`, `LiveConfigTests.cs`, `ConfigExampleTests.cs`, `OutputFoldersTests.cs` |

## Para que serve

> 📖 **Do zero:** [Variáveis de ambiente](../08-concepts/environment-variables.md),
> [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md) e
> [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md).

O Earshot tem 92 configurações em 10 seções: qual modelo do Whisper usar, quais apps iniciam uma gravação, para onde vão as transcrições,
com que frequência procurar atualizações, e assim por diante. Este módulo responde a quatro perguntas:

1. **Quais são as configurações e seus padrões?** Uma classe C# por seção (`ModelOptions`,
   `TriggerOptions`...), agrupadas em `EarshotOptions`. Os inicializadores de propriedade *são* os padrões: não existe
   outra lista de padrões.
2. **Onde elas ficam guardadas?** Num único arquivo JSON, `config.json`. Ele é lido com
   [System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/overview) e
   gravado por meio de um arquivo temporário, para que quem lê nunca veja metade dele.
3. **Elas são válidas?** O `ConfigValidator` lista cada problema em palavras com as quais o usuário consegue agir ("Trigger.PollSeconds
   must be between 1 and 60.").
4. **Elas podem mudar enquanto o Earshot roda?** Sim, a maioria. O gravador confere a data de modificação do arquivo
   a cada 2 segundos. Quando ela mudou e o arquivo novo é válido, as configurações em uso são trocadas seção por
   seção. Algumas configurações estão embutidas em laços em execução e esperam um reinício; o Earshot avisa isso uma vez.

Ele também responde a "onde fica cada arquivo?" (`EarshotPaths`) e "como se chama o arquivo desta reunião?"
(`FileNameTemplate`).

Três programas escrevem neste arquivo: a linha de comando (`earshot config set`, `earshot vocabulary add`,
`earshot models move`...), o app (cada chave nas páginas dele) e o usuário com um editor de texto. Só um
programa o lê para *agir* com base nele: o gravador em segundo plano (`earshot run --background`). É por isso que a recarga ao vivo
mora aqui, no Core, e é por isso que o app e a CLI nunca precisam conversar com o gravador para mudar uma configuração: eles
só salvam o arquivo.

```mermaid
sequenceDiagram
    participant U as Usuário / app / CLI
    participant F as config.json
    participant R as ConfigReloader (gravador)
    participant V as ConfigValidator
    participant L as LiveConfig
    participant E as Componentes em execução
    U->>F: Salva (arquivo temporário + move)
    loop a cada 2 s
        R->>F: a data da última gravação mudou?
    end
    R->>F: ConfigStore.Load()
    R->>V: Validate(fresh)
    alt JSON inválido ou valores inválidos
        R-->>R: registra um aviso, mantém as configurações atuais
    else válido
        R->>L: Apply(current, fresh)
        L->>L: Changed() = chaves que diferem
        L->>L: separa: chaves ao vivo / chaves só com reinício
        L->>E: troca as seções (objetos novos)
        E-->>E: a próxima reunião / transcrição lê a seção nova
        R-->>R: registra "reloaded" + "restart to apply" (uma vez por chave)
    end
```

## EarshotOptions e as classes de opções

Arquivo: [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)

`EarshotOptions` é o objeto raiz. Ele tem uma propriedade por seção, e cada seção é uma classe simples com
propriedades `get; set;` e valores padrão:

```csharp
public sealed class EarshotOptions
{
    public ModelOptions Model { get; set; } = new();
    public TranscriptionOptions Transcription { get; set; } = new();
    public TriggerOptions Trigger { get; set; } = new();
    public AudioOptions Audio { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public UpdateOptions Updates { get; set; } = new();
    public RetentionOptions Retention { get; set; } = new();
    public ScreenshotOptions Screenshots { get; set; } = new();
    public DetailsOptions Details { get; set; } = new();
    public TaskDetectionOptions TaskDetection { get; set; } = new();
}
```

`TaskDetectionOptions` é a única classe de seção com um arquivo só seu,
[`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs).

Três escolhas de desenho importam para o resto do módulo:

- **As seções têm setters.** `LiveConfig.Apply` substitui uma seção inteira (`current.Trigger = fresh.Trigger`).
  O código que capturou o objeto de seção *antigo* continua lendo os valores antigos, e o código que compara referências
  (`ReferenceEquals(trigger, _options.Trigger)`) consegue perceber que houve uma recarga. Esse é o mecanismo da recarga
  ao vivo (veja [LiveConfig](#liveconfig)).
- **Toda configuração tem dois níveis:** `Seção.Chave`. `ConfigPath` e `LiveConfig.Changed` dependem disso.
  Não existe `Seção.Sub.Chave`.
- **Os padrões são inicializadores de propriedade.** `new EarshotOptions()` é "os padrões", e o mesmo vale para uma
  chave ausente no arquivo (o System.Text.Json mantém o valor do inicializador quando uma chave não aparece).
- **Uma instalação nova começa um pouco diferente.** `EarshotOptions.ForNewInstall()` são os padrões com
  `Retention.DeleteTranscripts = false` e `Retention.DeleteTranscriptAudio = true`: os textos ficam para sempre e só o
  áudio antigo é apagado. É isso que um arquivo inexistente significa. Os inicializadores ficaram como estavam, porque
  são o que um arquivo salvo por uma versão mais antiga, ou escrito à mão sem essas chaves, já significa.

Quem lê qual seção (quando precisa dela na próxima vez):

| Seção | Principais leitores | Página do módulo |
|---|---|---|
| `Model` | `WhisperTranscriber` (construído a cada transcrição por uma lambda de fábrica `() => new WhisperTranscriber(options.Model, options.Transcription)`), `ModelCatalog` | [Transcrição](core-transcription.md) |
| `Transcription` | `WhisperTranscriber`, `SessionTranscriber`, as classes de diarização | [Transcrição](core-transcription.md), [Diarização](core-diarization.md) |
| `Trigger` | `RecordingEngine`, `MicActivityTracker` | [Pipeline](core-pipeline.md), [Detecção](core-detection.md) |
| `Audio` | `DualTrackRecorder` (construído a cada gravação: `() => new DualTrackRecorder(options.Audio)`) | [Áudio](core-audio.md) |
| `Output` | `TranscriptWriter`, `SessionStore`, `SessionHook`, o ícone perto do relógio (`Notifications`) | [Saída](core-output.md), [Pipeline](core-pipeline.md) |
| `Retention` | `RetentionService` (a cada hora) | [Retenção](core-retention.md) |
| `Screenshots` | `ScreenshotHotkey` (registrado uma vez, na inicialização) | [Capturas de tela na CLI](cli-screenshots.md) |
| `Details` | `DetailsGenerator`, `ApiDetails` | [Detalhes da reunião](core-details.md) |
| `TaskDetection` | `TaskDetector`, `TaskModels`, `AgentHandoff`, `RetentionService` (`KeepDays`), `RunCommand` (atalho, balões da bandeja), `earshot mcp` (`Enabled`, lido do arquivo a cada pedido), as páginas *Tarefas* e *Tarefas com IA* do app | [Detecção de tarefas](core-task-detection.md) |
| `Updates` | `RunCommand.UpdateLoopAsync`, `earshot update`, o *Procurar atualizações* do app | [Atualizações](core-updates.md) |

### Cada chave, seu padrão e sua regra

Os padrões abaixo foram copiados dos inicializadores de propriedade. "Regra" é o que o `ConfigValidator` verifica;
"Ao vivo?" diz se um gravador em execução aplica uma mudança sem reiniciar (veja [LiveConfig](#liveconfig)).

#### `Model` — `ModelOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Name` | `string` | `"large-v3-q5_0"` | Nome no catálogo do modelo do Whisper (`earshot models list`) | `Name` ou `Path` precisa estar definido | sim |
| `Path` | `string?` | `null` | Caminho explícito de um arquivo de modelo ggml; tem prioridade sobre `Name` (variáveis de ambiente expandidas) | — | sim |
| `Directory` | `string?` | `null` | Pasta de modelos; vazio = `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`) | — | sim |
| `Runtimes` | `List<string>` | `["Cuda", "Vulkan", "Cpu"]` | Runtimes nativos tentados em ordem | não vazio; cada um entre `Cuda`, `Cuda12`, `Vulkan`, `Cpu`, `CpuNoAvx` (maiúsculas ou minúsculas) | sim |
| `UseGpu` | `bool` | `true` | Usar a GPU para o Whisper | — | sim |
| `GpuDevice` | `int` | `-1` | Índice da GPU como listado no log; `-1` = automático (prefere uma GPU dedicada) | `>= -1` | sim |
| `FlashAttention` | `bool` | `true` | Flash attention na GPU: mais rápido, mesmo texto | — | sim |
| `Threads` | `int` | `0` | Threads de CPU para o Whisper; `0` = automático | `>= 0` | sim |
| `UseVad` | `bool` | `true` | Pular o silêncio com o modelo de VAD Silero | — | sim |

#### `Transcription` — `TranscriptionOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | `false` = só gravar; o áudio de `Output.TranscriptAudio` é salvo na pasta da sessão | — | sim |
| `Language` | `string` | `"auto"` | Código ISO 639-1 ou `auto` | `auto`, ou 2–3 letras ASCII | sim |
| `InitialPrompt` | `string?` | `null` | Texto livre que prepara o Whisper | — | sim |
| `Vocabulary` | `List<string>` | `[]` | Palavras que o Whisper precisa escrever exatamente (`earshot vocabulary`) | — | sim |
| `BeamSize` | `int` | `1` | Largura do beam search; 1 = guloso (greedy) | 1–10 | sim |
| `FilterHallucinations` | `bool` | `true` | Descartar alucinações conhecidas do Whisper | — | sim |
| `WhileRecording` | `bool` | `true` | Transcrever durante a reunião, um ou dois minutos atrás | — | sim |
| `WhileRecordingOnBattery` | `bool` | `true` | Com `WhileRecording`, transcrever também na bateria durante a reunião; desligado, espera o notebook ser ligado na tomada e recupera o atraso | — | sim |
| `RemoveEcho` | `bool` | `true` | Descartar linhas do "me" que são só o som dos alto-falantes | — | sim |
| `Diarization` | `bool` | `false` | Distinguir os outros participantes | — | sim |
| `DiarizeMicrophone` | `bool` | `false` | Diarizar também a faixa do microfone | — | sim |
| `Speakers` | `int` | `0` | Número esperado de outras pessoas que falam; 0 = automático | 0–20 | sim |
| `DiarizationWindowMinutes` | `int` | `10` | Diarizar em janelas deste tamanho; 0 = a faixa inteira depois da reunião | 0, ou 2–240 | sim |
| `DiarizationThreshold` | `float` | `0.5` | Limiar de agrupamento (clustering); maior = menos pessoas | estritamente entre 0 e 2 | sim |
| `VoiceThreshold` | `float` | `0.95` | Similaridade de cosseno necessária para dar o nome de uma pessoa conhecida | — (não validado) | sim |

Os comentários XML de `BeamSize` e `VoiceThreshold` registram decisões medidas: "on real meetings 5 was ~40%
slower without being more accurate" e "from 0.95 no one got a wrong name". Esses números vêm dos comentários
do código, não de um teste.

#### `Trigger` — `TriggerOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Mode` | `TriggerMode` | `MicActivity` | `MicActivity` (grava enquanto um app usa o microfone) ou `Continuous` (trechos fixos) | nome do enum | **reinício** |
| `PollSeconds` | `int` | `2` | Com que frequência os usuários do microfone são consultados | 1–60 | **reinício** |
| `StartSeconds` | `int` | `0` | Um app precisa segurar o microfone por este tempo antes de uma sessão começar | 0–600 | sim |
| `GraceSeconds` | `int` | `20` | Uma sessão termina depois que o microfone fica liberado por este tempo | 0–600 | sim |
| `CutAfterRelease` | `bool` | `false` | Cortar da gravação o que foi gravado depois de o app soltar o microfone | — | sim |
| `MinSessionSeconds` | `int` | `60` | Sessões mais curtas são descartadas | `>= 0` | sim |
| `IgnoredApps` | `List<string>` | `["earshot", "handy", "typeless", "SpeechUXWiz", "WindowsSoundRecorder", "VoiceRecorder"]` | Apps cujo uso do microfone nunca inicia uma sessão | — | sim |
| `OnlyApps` | `List<string>` | `[]` | Quando não está vazia, só estes apps iniciam uma sessão | — | sim |
| `ChunkMinutes` | `int` | `15` | Tamanho do trecho no modo `Continuous` | 1–240 | **reinício** |

> ⚠️ **Atenção.** Os comentários XML de `IgnoredApps` e `OnlyApps` dizem "substring match", mas o comparador
> em [`MicActivityTracker`](core-detection.md) exige que o padrão *comece uma palavra* do nome ou do caminho do app
> (a tabela do README diz o mesmo: `steam` casa com `steamwebhelper.exe`, mas não com `MSTeams`). Confie no
> rastreador.

#### `Audio` — `AudioOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `MicDevice` | `string?` | `null` | Id do microfone ou parte do nome dele; vazio = o microfone do app de reunião (acompanhado), senão o microfone padrão de comunicações | — | sim |
| `CaptureSystemAudio` | `bool` | `true` | Gravar o que o computador toca (loopback, captura do som do computador) | — | sim |
| `SystemDevice` | `string?` | `null` | Dispositivo de saída a capturar em loopback; vazio = a saída padrão (acompanhada quando muda), ou a saída em que o app de reunião toca com `FollowAppOutput` | — | sim |
| `FollowAppOutput` | `bool` | `false` | Gravar os outros participantes da saída em que o app de reunião toca (um headset escolhido só no Teams), acompanhada quando muda no meio da chamada, em vez da saída padrão do Windows. Ignorado quando `SystemDevice` fixa uma saída (e quando `CaptureSystemAudio` está desligado) | — | sim |
| `KeepAudio` | `bool` | `true` | Manter os arquivos WAV depois de uma transcrição bem-sucedida | — | sim |

#### `Output` — `OutputOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `TranscriptsDir` | `string` | `EarshotPaths.DefaultTranscriptsDir` | Pasta de transcrições (variáveis de ambiente permitidas) | não pode ficar em branco | sim |
| `AudioDir` | `string` | `EarshotPaths.DefaultAudioDir` | Onde as gravações são escritas e mantidas | não pode ficar em branco | **reinício** |
| `FileNameTemplate` | `string` | `"{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}"` | Nome relativo da transcrição (veja [FileNameTemplate](#filenametemplate)) | não pode ficar em branco, renderiza sem erro | sim |
| `Format` | `OutputFormat` | `Markdown` | `Markdown` ou `Text` | nome do enum | sim |
| `MeLabel` | `string` | `"Me"` | Rótulo da faixa do microfone | — | sim |
| `OthersLabel` | `string` | `"Others"` | Rótulo da faixa do áudio do sistema | — | sim |
| `SpeakerLabelTemplate` | `string` | `"Speaker {n}"` | Rótulo das pessoas identificadas pela diarização | precisa conter `{n}` (maiúsculas ou minúsculas) | sim |
| `AppNames` | `Dictionary<string, string>` | `{}` | Nomes próprios para os apps, pelo nome curto que a detecção dá ("ms-teams"); aparecem no lugar dos de `AppNames` | — | sim |
| `Notifications` | `bool` | `true` | Notificações do Windows vindas do ícone perto do relógio | — | sim |
| `TranscriptAudio` | `List<string>` | `["Meeting"]` | Áudio salvo ao lado da transcrição: `Meeting`, `Me`, `Others` | cada um conhecido (maiúsculas ou minúsculas); vazio = nenhum | sim |
| `TranscriptAudioFormat` | `AudioFileFormat` | `Mp3` | `Mp3` ou `Wav` | nome do enum | sim |
| `OnSessionComplete` | `string?` | `null` | Comando executado (cmd.exe, oculto) depois de cada reunião, com variáveis `EARSHOT_*` | — | sim |

`OutputOptions` também tem duas propriedades calculadas marcadas com `[JsonIgnore]`, então elas não são salvas nem listadas:

```csharp
[JsonIgnore]
public string ExpandedTranscriptsDir => Environment.ExpandEnvironmentVariables(TranscriptsDir);

[JsonIgnore]
public string ExpandedAudioDir => Environment.ExpandEnvironmentVariables(AudioDir);
```

A configuração guarda `%USERPROFILE%\...` do jeito que foi escrito (assim o arquivo funciona bem ao passar de uma máquina para outra), e o código que precisa
da pasta real usa a forma `Expanded...`. `OutputFoldersTests` verifica as duas metades.

#### `Updates` — `UpdateOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `AutoCheck` | `bool` | `true` | Procurar no GitHub Releases enquanto roda | — | **reinício** |
| `AutoInstall` | `bool` | `false` | Instalar automaticamente quando nada está sendo gravado nem transcrito | — | **reinício** |
| `CheckIntervalHours` | `int` | `6` | Horas entre verificações | 1–720 | **reinício** |
| `IncludePrereleases` | `bool` | `false` | Considerar também versões de pré-release | — | **reinício** |
| `Repository` | `string` | `"altair-sossai/earshot"` | `owner/name` do GitHub que publica as releases | exatamente duas partes não vazias separadas por `/` | **reinício** |

#### `Retention` — `RetentionOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Days` | `int` | `30` | Apagar dados mais antigos que isso; 0 = manter para sempre | 0–3650 | sim |
| `DeleteTranscripts` | `bool` | `true` | Apagar transcrições antigas (só arquivos que o Earshot escreveu) | — | sim |
| `DeleteTranscriptAudio` | `bool` | `false` | Apagar os MP3s ao lado das transcrições antigas mesmo quando as transcrições são mantidas | — | sim |
| `DeleteAudio` | `bool` | `true` | Apagar gravações antigas (nunca as pendentes) | — | sim |

Uma instalação nova é salva com `DeleteTranscripts = false` e `DeleteTranscriptAudio = true` (`ForNewInstall()`).

#### `Screenshots` — `ScreenshotOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | Capturar a janela em primeiro plano com o atalho durante uma reunião | — | **reinício** |
| `Hotkey` | `string` | `"Shift+Win+X"` | Atalho global | interpretado por `Hotkey.TryParse`, só quando `Enabled` | **reinício** |
| `Sound` | `bool` | `true` | Som discreto de confirmação | — | **reinício** |
| `Flash` | `bool` | `true` | Contorno breve na janela capturada | — | **reinício** |

#### `Details` — `DetailsOptions`

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `ShowInList` | `bool` | `true` | Mostrar os detalhes na lista de reuniões do app | — | sim |
| `FromSummary` | `bool` | `true` | Usar os detalhes no topo de um `.summary.md` escrito por um agente | — | sim |
| `Generate` | `bool` | `false` | Escrever os detalhes depois de cada reunião | — | sim |
| `Model` | `string` | `"qwen3.5-4b"` | Modelo de linguagem local (nome no catálogo) | conhecido pelo `DetailsCatalog` | sim |
| `UseGpu` | `bool` | `true` | Rodar o modelo local na GPU | — | sim |
| `Provider` | `string` | `"local"` (`ApiCatalog.Local`) | `local`, `anthropic`, `openai` ou `google` | conhecido pelo `ApiCatalog` | sim |
| `AnthropicModel` | `string` | `"claude-opus-5-5"` | ID do modelo para a Anthropic | `ApiCatalog.IsModelId`: de 1 a 100 caracteres entre letras, dígitos, `. _ - : /` | sim |
| `OpenAIModel` | `string` | `"gpt-6.2-astra"` | ID do modelo para a OpenAI | idem | sim |
| `GoogleModel` | `string` | `"gemini-3.8-flash"` | ID do modelo para o Google | idem | sim |

`DetailsOptions` também tem dois auxiliares, `ApiModel(provider)` e `SetApiModel(provider, model)`, que mapeiam o ID de um
provedor para a propriedade de modelo "dele" (qualquer outro valor é mapeado para `Model`, o local), e um `UsesApi`
calculado com `[JsonIgnore]` (`Provider` não é `local`, ignorando maiúsculas e minúsculas). As chaves de API **nunca** ficam neste arquivo: elas ficam
no Gerenciador de Credenciais do Windows (veja [`ApiKeyVault`](core-platform.md#apikeyvault) e
[Gerenciador de Credenciais](../08-concepts/credential-manager.md)).

#### `TaskDetection` — `TaskDetectionOptions`

Desligada por padrão; enquanto `Enabled` é `false` (ou `Transcription.Enabled` é), nada da
[detecção de tarefas](core-task-detection.md) roda.

| Chave | Tipo | Padrão | Significado | Regra | Ao vivo? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `false` | Detectar tarefas durante as reuniões (precisa da transcrição) | — | sim |
| `Provider` | `string` | `"summaries"` (`SummariesProvider`) | Quem lê a reunião: `summaries` (o provedor de `Details` e a sua chave), `local`, `anthropic`, `openai` ou `google` | `summaries` ou conhecido pelo `ApiCatalog` | sim |
| `AnthropicModel` | `string` | `"claude-haiku-5-5"` | ID do modelo para a Anthropic (um rápido e barato: é consultado a cada poucos segundos) | `ApiCatalog.IsModelId` | sim |
| `OpenAIModel` | `string` | `"gpt-6-luna"` | ID do modelo para a OpenAI | idem | sim |
| `GoogleModel` | `string` | `"gemini-3.5-flash-lite"` | ID do modelo para o Google | idem | sim |
| `Sensitivity` | `string` | `"normal"` | `strict` (só pedidos explícitos), `normal` ou `broad` (também compromissos mais vagos) | um de `Sensitivities` (qualquer caixa) | sim |
| `Notify` | `string` | `"each"` | Balões da bandeja: `each` (um por tarefa), `quiet` (quantas, quando a reunião termina) ou `off` | um de `NotifyModes` (qualquer caixa) | sim |
| `Target` | `string` | `"codex"` | O botão principal de cada tarefa: `codex`, `claude` ou o `Name` de uma das `Tools` | um de `Targets`, ou o `Name` de uma ferramenta | sim |
| `ShowCodex` | `bool` | `true` | Mostrar o botão "Codex" em cada tarefa | — | sim |
| `ShowClaude` | `bool` | `true` | Mostrar o botão "Claude" em cada tarefa | — | sim |
| `Tools` | `List<TaskTool>` | `[]` | As ferramentas do próprio usuário: um `Name` e um `Link` com `{prompt}` (também `{folder}`, `{title}`) | no máximo 5 (`MaxTools`); `Name` de 1 a 40 caracteres, nem `codex` nem `claude`, sem dois iguais; `AgentHandoff.LinkProblem(Link)` é `null` | sim |
| `ClaudeApp` | `string` | `"code"` | Onde o botão "Claude" abre: `code` (a aba Code, na pasta da tarefa) ou `chat` | um de `ClaudeApps` (qualquer caixa) | sim |
| `DefaultFolder` | `string?` | `null` | Pasta de uma tarefa que não casa com nenhum projeto; `null` = o agente pergunta | — | sim |
| `Projects` | `List<TaskProject>` | `[]` | Os projetos do usuário: `Name`, `Path`, `Keywords` | todo projeto tem `Name` e `Path` | sim |
| `PromptTemplate` | `string?` | `null` | O prompt para o agente; `null` = o padrão, no idioma das reuniões (senão, no do app) | no máximo 4000 caracteres | sim |
| `Hotkey` | `string` | `"Shift+Win+K"` | Atalho "tem uma tarefa aqui"; vazio = nenhum | lido por `Hotkey.TryParse` quando não está em branco; não pode ter as mesmas teclas do `Screenshots.Hotkey` enquanto as capturas estão ligadas | sim |
| `ContextMinutes` | `int` | `2` | Minutos ditos antes das linhas novas que vão junto com elas | 0–10 | sim |
| `KeepDays` | `int` | `30` | Apagar as listas de tarefas mais antigas que isso, mesmo quando a transcrição fica; 0 = enquanto a transcrição existir | 0–3650 | sim |
| `IntervalSeconds` | `int` | `15` | Segundos entre as passadas ao vivo enquanto a detecção está ligada (senão, 2 minutos) | 5–120 | sim |
| `FastMargin` | `bool` | `true` | Transcrever a fala assim que ela termina com uma pausa curta, em vez de deixar os últimos 30 segundos para depois | — | sim |

Todas as chaves valem ao vivo: o `TaskDetector` lê a seção cada vez que precisa dela, e o `RunCommand` registra
o atalho de novo (ou o remove) em `ConfigReloader.Applied`. `Tools` e `Projects` são listas de objetos, então o
`earshot config set` não consegue defini-las ("cannot be set from the command line"); a página *Tarefas com IA* do
app e um editor de texto conseguem. A classe tem quatro auxiliares: `SendTargets()` (os botões mostrados, o
principal primeiro), `FindTool(name)`, `ResolveProvider(details)` (`summaries` → `Details.Provider`) e
`ApiModel(provider)`.

### Os enums e `TranscriptAudioKinds`

```csharp
[JsonConverter(typeof(JsonStringEnumConverter<TriggerMode>))]
public enum TriggerMode { MicActivity, Continuous }

[JsonConverter(typeof(JsonStringEnumConverter<OutputFormat>))]
public enum OutputFormat { Markdown, Text }

[JsonConverter(typeof(JsonStringEnumConverter<AudioFileFormat>))]
public enum AudioFileFormat { Mp3, Wav }
```

O atributo `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` faz o arquivo dizer `"Mode": "Continuous"`
em vez de `"Mode": 1`. A forma genérica do conversor é a que funciona com
[compilação ahead-of-time](../08-concepts/il-jit-and-ahead-of-time.md) (sem reflection sobre o tipo do enum em
tempo de execução).

`TranscriptAudio` é uma lista de strings, e não um enum `[Flags]`, para que o JSON continue legível
(`["Meeting", "Me"]`). `TranscriptAudioKinds` mantém os três nomes num só lugar:

| Membro | O que faz |
|---|---|
| `Meeting`, `Me`, `Others` | Os três nomes constantes |
| `All` | `[Meeting, Me, Others]`, usado em mensagens de erro |
| `IsKnown(kind)` | Se `kind` é um dos de `All`, ignorando maiúsculas e minúsculas |
| `Split(text)` | `"Meeting, Me"` → `["Meeting", "Me"]`; entradas vazias descartadas, espaços removidos |
| `TryParse(text, out kinds)` | `Split`, e depois `true` só quando toda entrada passa em `IsKnown` (uma lista vazia é aceita) |

O assistente (`AskTranscriptAudio`) valida a sua pergunta com `TryParse`, e o `ConfigValidator` usa `IsKnown`
(commit `b352c60`, "the transcript audio kinds are read from a list in one place").

## ConfigStore

Arquivo: [`ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs)

`ConfigStore` é uma classe minúscula com um construtor primário que recebe o caminho do arquivo. O construtor
sem parâmetros usa `EarshotPaths.ConfigFile`, então o código de produção escreve `new ConfigStore()` e os testes passam um
caminho temporário.

### As opções do JSON

```csharp
public static readonly JsonSerializerOptions JsonOptions = new()
{
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
};
```

Linha por linha:

- `WriteIndented = true` — o arquivo salvo foi feito para ser lido e editado por pessoas.
- `PropertyNameCaseInsensitive = true` — `"language"` ou `"LANGUAGE"` num arquivo editado à mão continua se ligando a
  `Language`.
- `ReadCommentHandling = JsonCommentHandling.Skip` — o JSON padrão não tem comentários. Isso permite que o
  `config.example.json` comece com `// Copy to %APPDATA%\Earshot\config.json ...`, e permite que os usuários anotem
  o próprio arquivo. (Os comentários se perdem no próximo salvamento: o serializador não os guarda.)
- `AllowTrailingCommas = true` — tolerante com edições à mão (`[ "a", "b", ]`).
- `DefaultIgnoreCondition = JsonIgnoreCondition.Never` — valores `null` são gravados (`"Path": null`), então o
  arquivo salvo sempre mostra todas as chaves, igual ao exemplo.

O objeto de opções é `public static` porque duas outras classes precisam serializar *exatamente* do mesmo jeito:
`LiveConfig.Changed` (para comparar duas configurações) e o `SettingsService` do app (para clonar uma).

### `Load()`

```csharp
public EarshotOptions Load()
{
    if (!Exists)
    {
        return EarshotOptions.ForNewInstall();
    }

    try
    {
        var json = File.ReadAllText(Path);
        var options = JsonSerializer.Deserialize<EarshotOptions>(json, JsonOptions) ?? new EarshotOptions();
        if (options.Output.FileNameTemplate == FileNameTemplate.LegacyDefault)
        {
            // Saved by the setup with the old default, not chosen: follow the new default (meeting titles).
            options.Output.FileNameTemplate = FileNameTemplate.Default;
        }

        return options;
    }
    catch (JsonException ex)
    {
        throw new InvalidOperationException($"Invalid configuration file '{Path}': {ex.Message}", ex);
    }
}
```

1. **Sem arquivo → o ponto de partida de uma instalação nova** (`ForNewInstall()`). O Earshot funciona antes de qualquer configuração inicial; o assistente e o `RunCommand.EnsureConfigExists`
   criam o arquivo depois.
2. **Desserializar.** Chaves ausentes do arquivo mantêm os padrões dos inicializadores. Chaves que o arquivo tem, mas a
   classe não, são **ignoradas em silêncio** (sem `UnmappedMemberHandling`), então um erro de digitação como `"Langauge"`
   não faz nada e não gera erro nenhum.
3. **`?? new EarshotOptions()`** cobre um arquivo cujo conteúdo inteiro é `null`.
4. **A migração do template antigo.** Antes de o token `{title}` existir (commit `1a876cd`, "Name each
   transcript after its meeting when the app shows the meeting's name"), o padrão era
   `{date:yyyy-MM-dd}/{time:HHmm}-{app}`. As instalações salvavam esse padrão em todo `config.json`, então um usuário que
   nunca escolheu um template nunca receberia o novo. O `Load` trata o padrão antigo como "não escolhido" e
   o atualiza em memória. Um template personalizado não é tocado (teste `The_old_default_template_follows_the_new_one`).
5. **Erros.** Uma `JsonException` (sintaxe errada, tipo errado como `"PollSeconds": "two"`) vira uma
   `InvalidOperationException` cuja mensagem cita o arquivo. Quem chama captura `InvalidOperationException` para mostrar
   um erro legível (`earshot config show`, o `LoadOrDefaults` do assistente, o recarregador). Erros de E/S
   (`IOException`, `UnauthorizedAccessException`) não são encapsulados.

### `Save(options)` e `Serialize(options)`

```csharp
public void Save(EarshotOptions options)
{
    var directory = System.IO.Path.GetDirectoryName(Path);
    if (!string.IsNullOrEmpty(directory))
    {
        Directory.CreateDirectory(directory);
    }

    SafeFile.WriteAllTextAtomic(Path, Serialize(options));
}
```

Ele cria a pasta (primeira execução) e depois grava por meio de `SafeFile.WriteAllTextAtomic`: o JSON vai para
`config.json.tmp` e então é movido por cima de `config.json` num único passo. Isso importa aqui porque o gravador
lê o arquivo toda vez que a data de modificação dele muda: com um `File.WriteAllText` simples, o recarregador poderia ler um
arquivo escrito pela metade, falhar ao fazer o parsing e registrar um aviso. Veja
[`SafeFile`](core-shared.md#safefile) e [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md). (Commit
`faf58ca`, "one SafeFile helper deletes files quietly and writes them through a temporary file".)

O `Save` não valida: quem chama valida antes (`ConfigSetCommand`, o assistente, `SettingsService.Save`).

## ConfigValidator

Arquivo: [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs)

Uma classe estática com um único método público, `Validate(EarshotOptions) → IReadOnlyList<string>`. Ela não para no
primeiro problema: retorna todas as mensagens, "na ordem das configurações", para que o assistente, o `config set`, o
app e o recarregador possam mostrar todas de uma vez. Uma lista vazia significa válido.

```csharp
public static IReadOnlyList<string> Validate(EarshotOptions options)
{
    var errors = new List<string>();
    ValidateModel(errors, options.Model);
    ValidateTranscription(errors, options.Transcription);
    ValidateTranscriptContent(errors, options.Output);
    CheckRange(errors, "Retention.Days", options.Retention.Days, 0, 3650, "keep forever");
    ValidateTrigger(errors, options.Trigger);
    ValidateFolders(errors, options.Output);
    if (options.Screenshots.Enabled && !Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError))
    {
        errors.Add($"Screenshots.Hotkey is invalid: {hotkeyError}.");
    }

    ValidateDetails(errors, options.Details);
    ValidateTaskDetection(errors, options.TaskDetection, options.Screenshots);
    ValidateUpdates(errors, options.Updates);
    return errors;
}
```

A ordem é fixada pelo teste `Every_problem_is_listed_in_the_order_of_the_settings`, que quebra todas as regras
de uma vez e compara a lista completa de 26 mensagens. Ele deixa `TaskDetection` válida: as regras das tarefas
são testadas por `TaskToolsTests.The_settings_check_the_tools` e `The_task_shortcut_cannot_be_the_screenshot_one`.

`CheckRange` produz a mensagem uniforme usada pela maioria das regras numéricas:

```csharp
private static void CheckRange(List<string> errors, string key, int value, int min, int max, string? minNote = null)
{
    if (value < min || value > max)
    {
        errors.Add($"{key} must be between {min}{(minNote is null ? "" : $" ({minNote})")} and {max}.");
    }
}
```

`CheckRange(errors, "Transcription.BeamSize", 0, 1, 10, "greedy, default")` dá
`Transcription.BeamSize must be between 1 (greedy, default) and 10.` A nota explica o que o valor *mais baixo*
significa. (Commit `cbf1a36`: "the configuration is checked section by section, ranges from their limits".)

Os auxiliares privados:

| Método | O que verifica |
|---|---|
| `ValidateModel` | `Name` ou `Path` definido; `Runtimes` não vazio e cada um em `KnownRuntimes` (`Cuda`, `Cuda12`, `Vulkan`, `Cpu`, `CpuNoAvx`, ignorando maiúsculas e minúsculas); `Threads >= 0`; `GpuDevice >= -1` |
| `ValidateTranscription` | `BeamSize` 1–10; `Language` é `auto` ou 2–3 letras ASCII; `Speakers` 0–20; `DiarizationWindowMinutes` 0 ou 2–240; `DiarizationThreshold` em (0, 2) |
| `ValidateTranscriptContent` | `SpeakerLabelTemplate` contém `{n}`; toda entrada de `TranscriptAudio` é conhecida |
| `ValidateTrigger` | `PollSeconds` 1–60; `StartSeconds` 0–600; `GraceSeconds` 0–600; `MinSessionSeconds >= 0`; `ChunkMinutes` 1–240 |
| `ValidateFolders` | `TranscriptsDir`, `AudioDir`, `FileNameTemplate` não em branco; o template renderiza (veja abaixo) |
| `ValidateDetails` | `Model` no `DetailsCatalog`; `Provider` conhecido pelo `ApiCatalog`; cada um dos 3 IDs de modelo de API passa em `ApiCatalog.IsModelId` |
| `ValidateTaskDetection` | `Provider` é `summaries` ou conhecido pelo `ApiCatalog`; os 3 IDs de modelo de API passam em `ApiCatalog.IsModelId`; `Sensitivity`, `Notify` e `ClaudeApp` por `CheckChoice` ("unknown value '…'. Valid: …"); `Target` é `codex`, `claude` ou o `Name` de uma ferramenta; `ContextMinutes` 0–10; `KeepDays` 0–3650; `IntervalSeconds` 5–120; `Hotkey` é lido (quando não está em branco) e, enquanto `Screenshots.Enabled`, não tem as mesmas teclas do `Screenshots.Hotkey` ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (…)": só um dos dois poderia ser registrado); `PromptTemplate` com no máximo 4000 caracteres; todo projeto tem `Name` e `Path` |
| `ValidateTaskTools` | no máximo `MaxTools` (5); cada `Name` com 1 a 40 caracteres e diferente de `codex`/`claude`; cada `Link` aceito por `AgentHandoff.LinkProblem` (um link com `{prompt}`, nunca um caminho, um programa ou `file:`); sem dois nomes iguais (ignorando a caixa) |
| `ValidateUpdates` | `CheckIntervalHours` 1–720 (`24 * 30`); `Repository` se divide em exatamente duas partes não vazias |

Duas regras merecem um olhar mais de perto.

**A regra do idioma** aceita `auto` ou 2–3 letras ASCII. Ela não confere uma lista de idiomas reais:

```csharp
if (string.IsNullOrWhiteSpace(language) ||
    (!language.Equals("auto", StringComparison.OrdinalIgnoreCase) && (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))))
```

Então `pt` e `en` passam, `portuguese` e `p1` falham (teste `Rejects_bad_language`), e `xx` passa (o Whisper
o rejeitaria depois).

**A regra do template** renderiza o template uma vez, com a hora atual e o nome de app `"app"`:

```csharp
try
{
    _ = FileNameTemplate.Render(output.FileNameTemplate, DateTimeOffset.Now, "app");
}
catch (FormatException ex)
{
    errors.Add($"Output.FileNameTemplate is invalid: {ex.Message}");
}
```

Renderizar é a validação: tokens desconhecidos (`{whatever}`), formatos de data inválidos e templates que renderizam para
nada lançam `FormatException`. A regra é "se renderiza, é válido", o que não tem como se desencontrar do
que o `Render` realmente aceita.

A regra do `Repository` usa um list pattern:

```csharp
if (updates.Repository.Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
```

`"altair-sossai/earshot"` → `["altair-sossai", "earshot"]` casa; `"earshot"` (uma parte) e
`"a/b/c"` (três partes) não.

## ConfigPath

Arquivo: [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs)

`earshot config set Transcription.Language pt` precisa transformar uma chave em texto com ponto e um valor em texto numa
atribuição de propriedade tipada, para 92 configurações, sem um `switch` gigante. O `ConfigPath` faz isso com
[reflection](https://learn.microsoft.com/dotnet/fundamentals/reflection/reflection): ele percorre as propriedades de
`EarshotOptions` (seções) e de cada classe de seção (chaves).

| Método | O que faz |
|---|---|
| `List(options)` | Todo `Section.Key` com o seu valor como texto (usado pelo `config show` e pelo `ConfigExampleTests`) |
| `Get(options, key)` | Um valor como texto |
| `Set(options, key, value)` | Converte o texto para o tipo da propriedade e o atribui |

### `List`

```csharp
foreach (var section in typeof(EarshotOptions).GetProperties())
{
    var sectionValue = section.GetValue(options)!;
    foreach (var property in section.PropertyType.GetProperties().Where(p => p.CanWrite))
    {
        result.Add(($"{section.Name}.{property.Name}", Format(property.GetValue(sectionValue))));
    }
}
```

`Where(p => p.CanWrite)` é o que deixa de fora as propriedades calculadas, só de leitura: `ExpandedTranscriptsDir`,
`ExpandedAudioDir` e `DetailsOptions.UsesApi` não são configurações (teste `The_expanded_folders_are_not_settings`).

### `Resolve` — de "Section.Key" para uma propriedade

```csharp
var parts = key.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
if (parts.Length != 2)
{
    throw new ArgumentException($"Unknown key '{key}'. Use the form Section.Property, e.g. Transcription.Language.");
}

const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
var section = typeof(EarshotOptions).GetProperty(parts[0], flags)
    ?? throw new ArgumentException($"Unknown section '{parts[0]}'.");
var target = section.GetValue(options)!;
var property = section.PropertyType.GetProperty(parts[1], flags);
if (property is null || !property.CanWrite)
{
    throw new ArgumentException($"Unknown key '{key}'.");
}
```

`BindingFlags.IgnoreCase` faz `audio.keepaudio` funcionar (teste `Set_parses_each_supported_type`). Todos os erros
são `ArgumentException`, que o `ConfigSetCommand` captura e imprime.

### `Parse` — de texto para um valor tipado

| Tipo da propriedade | Texto aceito | Resultado |
|---|---|---|
| `Nullable<T>` | em branco → `null`; caso contrário, convertido como `T` | (hoje não existe nenhum value type anulável) |
| `string` / `string?` | qualquer coisa; **vazio → `null`** | o texto |
| `bool` | `true/yes/1/on`, `false/no/0/off` (maiúsculas ou minúsculas, sem espaços nas pontas) | `true` / `false` |
| `int` | inteiro invariante | `int.Parse(..., CultureInfo.InvariantCulture)` |
| `float` | número invariante (`0.5`, nunca `0,5`) | `float.Parse(..., CultureInfo.InvariantCulture)` |
| enum | nome, maiúsculas ou minúsculas | `Enum.Parse(type, value, ignoreCase: true)` |
| `List<string>` | separado por vírgulas | sem espaços nas pontas, entradas vazias descartadas |
| `Dictionary<string, string>` | `nome=valor, nome=valor` | chaves e valores sem espaços nas pontas; um item sem `=` é erro |
| qualquer outro (`TaskDetection.Tools`, `TaskDetection.Projects`) | — | `ArgumentException("... cannot be set from the command line.")` |

`FormatException`, `OverflowException` e `ArgumentException` vindas dos parsers são encapsuladas numa única
`ArgumentException` que cita a chave e o valor. `CultureInfo.InvariantCulture` importa num Windows em português ou
espanhol, em que a cultura atual escreve `0,5`: o arquivo de configuração e a linha de comando sempre usam `.`.

O `config set` tem `[VALUE]` opcional: "Omit to clear". Para um `string?` como `Audio.MicDevice`, limpar significa
`null` (teste `Empty_value_clears_optional_strings`). Para uma lista, significa `[]`.

> ⚠️ **Atenção.** Limpar também funciona em strings não anuláveis: `earshot config set Output.SpeakerLabelTemplate`
> define o valor como `null`, e o `ConfigValidator` então chama `.Contains` em `null`. O mesmo vale para
> `Updates.Repository` (`.Split` em `null`). A `NullReferenceException` resultante não é uma das
> exceções que o `ConfigSetCommand` captura, então ela chega ao tratador global da CLI como um "Unhandled error".
> (Registrado nos achados; não reproduzido, lido no código.)

### `Format` — de um valor para texto

```csharp
private static string Format(object? value) => value switch
{
    null => "",
    string s => s,
    bool b => b ? "true" : "false",
    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
    IEnumerable e => string.Join(", ", e.Cast<object>()),
    _ => value.ToString() ?? "",
};
```

A ordem dos ramos importa: `string` também é `IEnumerable` (de `char`), então precisa vir antes do
ramo `IEnumerable`. `bool` é testado antes de `IFormattable` para sair `true` em minúsculas. Números e enums são
`IFormattable`, então `0.5f` é impresso como `0.5` em qualquer cultura. Listas são impressas como `Cuda, Vulkan, Cpu`, que é exatamente
o formato que o `Parse` aceita de volta.

## LiveConfig

Arquivo: [`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) (contém duas classes:
`LiveConfig` e `ConfigReloader`)

O commit `8dfc783` (04/12/2026) o introduziu: "A running Earshot rereads config.json when it changes and
applies it from the next meeting or transcription [...]. Settings the running loops are built on (trigger
mode, poll and chunk intervals, audio folder, screenshots, updates) wait for a restart, and Earshot says so
once. A file that does not parse or validate is ignored."

### A ideia: trocar as seções e deixar os leitores pegá-las

O comentário da classe explica o desenho inteiro:

> Every component reads its section from the shared `EarshotOptions` when it next needs it (next meeting,
> next transcription), so swapping sections is enough.

O gravador cria **um único** `EarshotOptions` na inicialização e passa o mesmo objeto para todo lado. A maioria dos componentes
não copia valores dele; eles leem `options.Model`, `options.Audio`... no momento em que precisam, muitas vezes
por meio de uma lambda de fábrica:

```csharp
() => new DualTrackRecorder(options.Audio),
() => new WhisperTranscriber(options.Model, options.Transcription),
```

Então, se `options.Audio` agora aponta para um novo `AudioOptions`, a próxima gravação pega o microfone novo. Ninguém
precisa ser notificado.

Alguns laços são diferentes: eles foram *construídos* a partir de um valor na inicialização. `MicActivityLoopAsync` cria um
`PeriodicTimer` com `PollSeconds`; o construtor do `RecordingEngine` cria o seu `SessionStore` em
`Output.ExpandedAudioDir`; o `ScreenshotHotkey` registra o atalho uma vez; o laço de atualização lê `Updates`.
Essas configurações são "só com reinício".

> 💡 **Analogia.** Um cardápio de restaurante impresso toda manhã. Mudar um preço na via original (o arquivo)
> muda o que o *próximo* cliente paga, porque os garçons leem a via original a cada vez. Mas o tamanho das
> mesas (as configurações só com reinício) foi decidido quando o salão foi montado: mudá-lo no papel não faz nada até
> o salão ser remontado. A analogia deixa de funcionar num ponto: o Earshot também *coloca de volta* o tamanho antigo da mesa no
> papel novo, para que a cópia em execução nunca declare um valor que não usa (veja `Keep` abaixo).

### A tabela do que só vale com reinício

```csharp
private static readonly (string Key, Action<EarshotOptions, EarshotOptions>? Keep)[] RestartOnlySettings =
[
    ("Trigger.Mode", (current, fresh) => fresh.Trigger.Mode = current.Trigger.Mode),
    ("Trigger.PollSeconds", (current, fresh) => fresh.Trigger.PollSeconds = current.Trigger.PollSeconds),
    ("Trigger.ChunkMinutes", (current, fresh) => fresh.Trigger.ChunkMinutes = current.Trigger.ChunkMinutes),
    ("Output.AudioDir", (current, fresh) => fresh.Output.AudioDir = current.Output.AudioDir),
    ("Screenshots.*", null),
    ("Updates.*", null),
];

public static readonly IReadOnlyList<string> RestartOnly = [.. RestartOnlySettings.Select(s => s.Key)];
```

Cada entrada junta uma chave com **o jeito de manter o seu valor em execução**. O commit `84d6109` ("the settings that need a
restart and how each keeps its running value in one table") colocou as duas coisas numa tabela só para que elas não possam se
desencontrar: adicionar uma chave só com reinício sem a sua ação `Keep` fica visível num único lugar.

- Uma chave isolada dentro de uma seção ao vivo (`Trigger.Mode` dentro de `Trigger`) precisa de uma ação `Keep`, porque a
  seção `Trigger` *vai* ser trocada (os `IgnoredApps` dela valem ao vivo), e a seção nova precisa carregar o modo antigo.
- Uma seção inteira (`Screenshots.*`, `Updates.*`) tem `null`: essas seções simplesmente nunca são trocadas.

`IsRestartOnly(key)` casa chaves exatas e prefixos `Section.*`:

```csharp
public static bool IsRestartOnly(string key) =>
    RestartOnly.Any(r => r.EndsWith(".*", StringComparison.Ordinal)
        ? key.StartsWith(r[..^1], StringComparison.Ordinal)
        : key == r);
```

`r[..^1]` tira o `*`, deixando `"Screenshots."`, então `"Screenshots.Hotkey"` casa, mas um hipotético
`"ScreenshotsX.Key"` não casaria.

### `Changed(a, b)` — quais chaves diferem

```csharp
public static IReadOnlyList<string> Changed(EarshotOptions a, EarshotOptions b)
{
    var left = JsonSerializer.SerializeToNode(a, ConfigStore.JsonOptions)!.AsObject();
    var right = JsonSerializer.SerializeToNode(b, ConfigStore.JsonOptions)!.AsObject();
    var changed = new List<string>();
    foreach (var (section, value) in left)
    {
        if (value is not JsonObject leftSection || right[section] is not JsonObject rightSection)
        {
            continue;
        }

        foreach (var (key, leftValue) in leftSection)
        {
            if (!JsonNode.DeepEquals(leftValue, rightSection[key]))
            {
                changed.Add($"{section}.{key}");
            }
        }
    }

    return changed;
}
```

Em vez de comparar 92 propriedades à mão (e esquecer a 93ª), ele serializa os dois objetos para uma árvore
JSON (`JsonNode`) com as mesmas opções do arquivo e compara chave por chave com `JsonNode.DeepEquals`. Listas
são comparadas elemento por elemento, enums pelos nomes. Uma configuração nova fica coberta automaticamente. O
`SettingsService` do app usa o mesmo método para saber se o arquivo no disco difere do que ele salvou por último.

### `Apply(current, fresh)` — a troca

```csharp
public static Result Apply(EarshotOptions current, EarshotOptions fresh)
{
    var changed = Changed(current, fresh);
    var needRestart = changed.Where(IsRestartOnly).ToList();
    var applied = changed.Except(needRestart).ToList();
    if (applied.Count == 0)
    {
        return new Result(applied, needRestart);
    }

    // Keep the running values of what needs a restart, take everything else.
    foreach (var (_, keep) in RestartOnlySettings)
    {
        keep?.Invoke(current, fresh);
    }

    current.Model = fresh.Model;
    current.Transcription = fresh.Transcription;
    current.Trigger = fresh.Trigger;
    current.Audio = fresh.Audio;
    current.Output = fresh.Output;
    current.Retention = fresh.Retention;
    current.Details = fresh.Details;
    current.TaskDetection = fresh.TaskDetection;
    return new Result(applied, needRestart);
}
```

1. Calcula as chaves alteradas e as separa em "aplicadas" (ao vivo) e "precisam de reinício".
2. **Nada ao vivo mudou → não muda nada.** Até o objeto `Trigger` continua sendo a mesma instância, então o laço do
   microfone não se reconfigura à toa (teste `Apply_with_only_restart_settings_changes_nothing`).
3. Executa todas as ações `Keep`: `fresh` recebe de volta os valores em execução das chaves só com reinício. Repare que `fresh`
   é **modificado**; o comentário de documentação diz isso: "its sections become the running ones".
4. Troca oito seções. `Screenshots` e `Updates` não estão na lista: continuam sendo os objetos criados na inicialização.
5. Retorna `Result(Applied, NeedRestart)`, um record pequeno.

Por que trocar *todas* as seções ao vivo, mesmo as que não mudaram? Simplicidade: depois da troca, `current` é igual ao arquivo,
exceto nas chaves só com reinício. O custo é que `Trigger` é substituído sempre que qualquer chave ao vivo muda em qualquer lugar,
o que faz o laço do microfone chamar `tracker.Configure(...)` com os mesmos valores. Isso é inofensivo.

O laço do microfone é o único lugar que *vigia* uma troca:

```csharp
var trigger = _options.Trigger;
// ...
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

O teste `Apply_swaps_live_sections_and_keeps_restart_only_values` afirma `Assert.NotSame(trigger,
current.Trigger)` com o comentário "the mic loop notices a new Trigger and reconfigures": o teste fixa o
contrato de que o laço depende.

> ⚠️ **Atenção.** A troca é uma simples atribuição de referência, feita na thread do thread pool do recarregador enquanto
> outras threads leem `options.X`. Ler ou escrever uma referência é atômico no .NET, então um leitor vê ou
> a seção antiga ou a nova, nunca uma mistura. Mas um leitor que lê `options.Output` duas vezes numa mesma operação
> pode ver duas seções diferentes. O código tolera isso porque as seções são lidas "quando forem necessárias da próxima vez".

### ConfigReloader — vigiando o arquivo

```csharp
public sealed class ConfigReloader(ConfigStore store, EarshotOptions current)
{
    private DateTime _lastWrite = Timestamp(store.Path);
    private readonly HashSet<string> _restartWarned = new(StringComparer.Ordinal);

    public event Action<LiveConfig.Result>? Applied;
    // ...
    private static DateTime Timestamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
}
```

Ele não usa `FileSystemWatcher`. Ele **consulta** (polling) a data da última gravação a cada 2 segundos
(`reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token)` no `RunCommand`). Consultar uma data é barato, e
evita as armadilhas conhecidas do `FileSystemWatcher` (vários eventos por salvamento, eventos perdidos, eventos para o
arquivo `.tmp` de uma gravação atômica).

`CheckNow()` linha por linha:

```csharp
public LiveConfig.Result? CheckNow()
{
    var write = Timestamp(store.Path);
    if (write == _lastWrite)
    {
        return null;
    }

    EarshotOptions fresh;
    try
    {
        fresh = store.Load();
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        // Invalid JSON (or locked): keep the current configuration until the file changes again.
        Log.Warning($"Configuration changed but could not be read: {ex.Message}");
        _lastWrite = write;
        return null;
    }

    _lastWrite = write;
    var errors = ConfigValidator.Validate(fresh);
    if (errors.Count > 0)
    {
        Log.Warning($"Configuration changed but is invalid, keeping the current one: {string.Join(" ", errors)}");
        return null;
    }

    var result = LiveConfig.Apply(current, fresh);
    if (result.Applied.Count > 0)
    {
        Log.Info($"Configuration reloaded: {string.Join(", ", result.Applied)}.");
    }

    // Restart-only settings stay different until a restart: say so once per setting, not on every later edit.
    var newlyPending = result.NeedRestart.Where(_restartWarned.Add).ToList();
    if (newlyPending.Count > 0)
    {
        Log.Warning($"Restart Earshot to apply: {string.Join(", ", newlyPending)}.");
    }

    if (result.Applied.Count + newlyPending.Count == 0)
    {
        return null;
    }

    Applied?.Invoke(result);
    return result;
}
```

1. Mesma data → nada a fazer. Esse é o caminho rápido, seguido quase todas as vezes.
2. Carrega. Se o arquivo não puder ser lido ou interpretado, registra uma vez e **guarda a nova data**, para que o mesmo
   arquivo quebrado não seja interpretado de novo (e registrado de novo) a cada 2 segundos. O próximo salvamento mudará a data outra vez.
3. Valida. Um arquivo inválido é ignorado por inteiro: o gravador nunca roda com metade de uma mudança ruim.
4. `Apply`.
5. **Avisa uma vez por chave só com reinício.** Depois do `Apply`, as opções em execução continuam diferentes do arquivo em toda
   chave só com reinício, então toda recarga posterior as informaria de novo. `_restartWarned.Add` retorna `true` só
   na primeira vez em que uma chave é adicionada, e isso é usado como filtro: `Where(_restartWarned.Add)`.
6. Retorna `null` quando nada de novo aconteceu; caso contrário, dispara `Applied` e retorna o resultado.

`RunAsync` é um laço com `PeriodicTimer` que chama `CheckNow()` e termina em silêncio no cancelamento. Veja
[Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md).

A classe de teste `ConfigReloaderTests` adianta a data do arquivo à mão
(`File.SetLastWriteTimeUtc(store.Path, DateTime.UtcNow.AddSeconds(seconds))`) depois de cada salvamento, para que dois salvamentos no
mesmo instante ainda pareçam duas mudanças.

### Quem diz ao usuário o que vale

- O `ConfigSetCommand` compara o antes e o depois com `LiveConfig.Changed(before, options).Where(LiveConfig.IsRestartOnly)`
  e imprime ou "Restart Earshot (tray icon → Exit Earshot, then open it again)..." ou "A running Earshot
  applies it within a few seconds (from the next meeting or transcription)."
- O `SettingsService.Save` (app) retorna `NeedsRestart = changed.Any(LiveConfig.IsRestartOnly)`.
- O log do gravador diz "Restart Earshot to apply: ..." uma vez por chave.

## EarshotPaths

Arquivo: [`EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)

O comentário da classe declara a sua regra: "Everything is derived from the current user's profile so no personal path
is ever hard-coded."

| Membro | Valor sem `EARSHOT_HOME` | Com `EARSHOT_HOME=D:\eh` |
|---|---|---|
| `ConfigDir` | `%APPDATA%\Earshot` (roaming) | `D:\eh` |
| `LocalDir` | `%LOCALAPPDATA%\Earshot` (local da máquina) | `D:\eh` |
| `ConfigFile` | `EARSHOT_CONFIG` se definido, senão `ConfigDir\config.json` | mesma regra |
| `ModelsDir` | `LocalDir\models` | `D:\eh\models` |
| `LogsDir` | `LocalDir\logs` | `D:\eh\logs` |
| `UpdatesDir` | `LocalDir\updates` | `D:\eh\updates` |
| `DefaultAudioDir` | `LocalDir\recordings` | `D:\eh\recordings` |
| `DefaultTranscriptsDir` | `Documents\Earshot\Transcripts` (`SpecialFolder.MyDocuments`) | `D:\eh\transcripts` |

Por que duas pastas base? `%APPDATA%` (Roaming) acompanha o usuário em outras máquinas num domínio com perfis
móveis (roaming profiles): um arquivo pequeno de configurações pertence a esse lugar. `%LOCALAPPDATA%` fica nesta máquina: gigabytes de modelos e
gravações não podem viajar junto.

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

`Home` é uma propriedade, não um campo: todo acesso lê a variável de ambiente de novo. Uma variável vazia
conta como não definida. Todos os caminhos derivados também são propriedades, então um teste que define `EARSHOT_HOME` vê o efeito na hora.

> ⚠️ **Atenção.** `OutputOptions.TranscriptsDir` e `AudioDir` são inicializados a partir de `DefaultTranscriptsDir`
> e `DefaultAudioDir` **quando o objeto de opções é criado**, e o resultado absoluto é o que é salvo.
> Numa máquina cuja pasta Documentos é redirecionada (por exemplo, para o OneDrive), o caminho salvo é o
> redirecionado. É por isso que o `config.example.json` mostra `%USERPROFILE%\Documents\...` e o teste
> `Example_defaults_match_code_defaults` pula as chaves que terminam em `Dir`.

`SameFolder(a, b)` compara duas pastas do jeito do Windows: caminho completo, separador final ignorado, maiúsculas e minúsculas ignoradas.
Ele é usado ao mover modelos e gravações (commit `c465210`).

### `EARSHOT_HOME` e os nomes por cópia

Commit `a8bd62d` (04/12/2026), "Let a copy with its own EARSHOT_HOME run beside the installed Earshot":

> The single-instance lock, the stop signal and the dashboard's kernel objects now carry a suffix derived from
> EARSHOT_HOME when it is set, so a portable or development copy no longer reports "already running" (or stops
> the installed one) while the installed Earshot is recording. Without EARSHOT_HOME the names are unchanged.

```csharp
public static string KernelObjectName(string name) => KernelObjectName(name, Home);

internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

public static string InstanceName(string name) => InstanceName(name, Home);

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

Linha por linha:

1. Sem `EARSHOT_HOME` → o nome não muda (`Local\Earshot.Run`), então um Earshot instalado mantém os
   "nomes históricos" e uma versão antiga e uma nova ainda enxergam o lock uma da outra (teste
   `Installed_copy_keeps_the_historical_names`).
2. Normaliza a pasta: caminho completo, sem barra no fim, em maiúsculas. `C:\EarshotA` e `c:\earshota\` são a
   mesma pasta no Windows e precisam dar o mesmo nome (teste `Each_data_folder_gets_its_own_names`).
3. Calcula o hash SHA-256 e mantém os 8 primeiros bytes como 16 dígitos hexadecimais em maiúsculas. Um caminho pode ser longo e conter
   caracteres que um nome de objeto do kernel não aceita (`\` é o separador de namespace); um hash é curto, de tamanho fixo e
   seguro. Veja [Hash criptográfico](../08-concepts/cryptographic-hash.md).
4. Acrescenta-o: `Local\Earshot.Run.3F2A...` (16 dígitos hexadecimais).

`InstanceName` sem o prefixo `Local\Earshot.` é reaproveitado para coisas que não são objetos do kernel: o
prefixo no Gerenciador de Credenciais do [`ApiKeyVault`](core-platform.md#apikeyvault) e o nome do valor na chave Run do
[`StartupRegistration`](core-platform.md#startupregistration). O prefixo `Local\` e o que ele significa são
explicados em [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md).

## FileNameTemplate

Arquivo: [`FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs)

Uma reunião que começou em 02/12/2026 às 14:00 no Teams, com o título "Sprint Review", vira
`2026-12-02\1400-ms-teams-sprint-review` (e depois o escritor acrescenta `.md`). Esta classe faz a renderização
e garante que o resultado seja um **caminho relativo seguro**: sem `..`, sem caracteres que o Windows proíbe.

```csharp
public const string Default = "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}";
public const string LegacyDefault = "{date:yyyy-MM-dd}/{time:HHmm}-{app}";
```

### Os tokens

| Token | Valor | Formato padrão |
|---|---|---|
| `{date}` / `{date:FORMAT}` | o início da reunião, `DateTimeOffset.ToString(FORMAT, InvariantCulture)` | `yyyy-MM-dd` |
| `{time}` / `{time:FORMAT}` | o mesmo, com outro padrão | `HHmm` |
| `{app}` | o app que usou o microfone (por exemplo, `ms-teams`) | — |
| `{title}` | `MeetingTitle.Slug(title)`: letras ASCII minúsculas e dígitos, outras sequências → `-`, acentos removidos | — |

Os nomes dos tokens não diferenciam maiúsculas de minúsculas (`{DATE}` funciona). Qualquer outro nome lança
`FormatException("Unknown token '{x}'. Valid tokens: {date}, {time}, {app}, {title}.")`. `{date}` e `{time}`
são o mesmo valor com padrões diferentes: `{date:HH}` é válido.

### `Render` linha por linha

```csharp
[GeneratedRegex(@"\{(?<name>[a-zA-Z]+)(:(?<format>[^}]*))?\}")]
private static partial Regex TokenRegex();

[GeneratedRegex(@"[-_ .]?\{title\}", RegexOptions.IgnoreCase)]
private static partial Regex TitleTokenRegex();
```

`[GeneratedRegex]` faz o compilador gerar o código de comparação em tempo de build (um source generator) em vez de
interpretar o padrão em tempo de execução: mais rápido, e compatível com trimming/AOT. `TokenRegex` captura um nome e um
`:format` opcional até o próximo `}`.

```csharp
public static string Render(string template, DateTimeOffset start, string app, string? title = null)
{
    var slug = Detection.MeetingTitle.Slug(title);
    if (slug.Length == 0)
    {
        template = TitleTokenRegex().Replace(template, "");
    }
```

Quando não há título (a maioria dos apps não mostra um), `{title}` é removido **junto com o separador antes
dele** (`-`, `_`, espaço ou `.`), então o padrão dá `1400-ms-teams`, e não `1400-ms-teams-`. Isso mantém os nomes de arquivo
antigos para reuniões sem título (teste `Title_token_adds_the_meeting_name_or_disappears`).

```csharp
    var rendered = TokenRegex().Replace(template, match =>
    {
        var name = match.Groups["name"].Value.ToLowerInvariant();
        var format = match.Groups["format"].Success ? match.Groups["format"].Value : null;
        return name switch
        {
            "date" => start.ToString(string.IsNullOrEmpty(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture),
            "time" => start.ToString(string.IsNullOrEmpty(format) ? "HHmm" : format, CultureInfo.InvariantCulture),
            "app" => app,
            "title" => slug,
            _ => throw new FormatException($"Unknown token '{{{name}}}'. Valid tokens: {{date}}, {{time}}, {{app}}, {{title}}."),
        };
    });
```

Cada token é substituído por meio de um `MatchEvaluator`. `InvariantCulture` mantém os nomes estáveis seja qual for o idioma
do Windows (sem nomes de mês localizados, a menos que o formato peça `MMMM`, e aí em inglês).

```csharp
    var segments = rendered
        .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
        .Select(SanitizeSegment)
        .Where(segment => segment.Length > 0)
        .ToArray();

    if (segments.Length == 0)
    {
        throw new FormatException("The template renders to an empty file name.");
    }

    return Path.Combine(segments);
}
```

Tanto `/` quanto `\` separam pastas (os usuários escrevem qualquer um dos dois). Cada segmento é sanitizado separadamente, segmentos vazios
desaparecem (então `a//b` e uma `/` no início são inofensivos), e as partes são unidas com o separador do sistema operacional. Como
cada segmento é limpo separadamente, o resultado nunca pode ser absoluto (`C:` vira `C_`) e nunca pode subir
para fora com `..`.

### `SanitizeSegment`

```csharp
public static string SanitizeSegment(string segment)
{
    var invalid = Path.GetInvalidFileNameChars();
    var builder = new StringBuilder(segment.Length);
    foreach (var c in segment)
    {
        builder.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
    }

    // ".." or "." would escape or alias the directory.
    var result = builder.ToString().Trim().TrimEnd('.');
    return result is "." or ".." ? "_" : result;
}
```

- Todo caractere que o Windows proíbe num nome de arquivo (`< > : " / \ | ? *` e caracteres de controle) vira `_`.
  Então um app chamado `a:b*c?` vira `a_b_c_` (teste `Sanitizes_invalid_characters_and_traversal`).
- Espaços nas duas pontas e pontos no fim são removidos: o Windows remove em silêncio pontos e espaços no fim, então
  `meeting.` e `meeting` seriam o mesmo arquivo.
- `TrimEnd('.')` já transforma `..` numa string vazia (descartada pelo `Render`); a última linha é uma segunda
  proteção para quem usa `SanitizeSegment` diretamente.

### `MakeUnique`

```csharp
public static string MakeUnique(string basePath, string extension)
{
    var candidate = basePath + extension;
    for (var i = 2; File.Exists(candidate); i++)
    {
        candidate = $"{basePath}-{i}{extension}";
    }

    return candidate;
}
```

Duas reuniões no mesmo minuto no mesmo app receberiam o mesmo nome; a segunda vira `...-2.md`,
depois `-3`. Existe uma pequena janela entre o `File.Exists` e a gravação de fato em que outro escritor poderia
pegar o nome, mas só um gravador escreve transcrições de cada vez.

## E se...?

| Situação | O que acontece |
|---|---|
| Não existe `config.json` | `Load()` retorna `ForNewInstall()`. `RunCommand.EnsureConfigExists` executa o assistente (interativo) ou salva essas opções (segundo plano) antes de gravar. |
| O arquivo tem um erro de sintaxe | `Load()` lança `InvalidOperationException` citando o arquivo. Na inicialização, a CLI se recusa a rodar e diz por quê. Com o gravador rodando, o recarregador registra "could not be read" uma vez e mantém as configurações atuais. |
| Um valor está fora do intervalo | Na inicialização: recusado com as mensagens do validador. Com o gravador rodando: "is invalid, keeping the current one", registrado com todas as mensagens. |
| Uma chave está escrita errado (`"Langauge"`) | Ignorada em silêncio (propriedades JSON desconhecidas são puladas); a configuração mantém o seu padrão. |
| Uma seção inteira é `null` (`"Trigger": null`) | O desserializador atribui `null` à seção; o `ConfigValidator` então a desreferencia e lança `NullReferenceException`, que nem o `Load` nem o `CheckNow` capturam. (Está nos achados.) |
| Só `Trigger.PollSeconds` mudou | `Apply` não muda nada; o recarregador registra "Restart Earshot to apply: Trigger.PollSeconds." uma vez. |
| Uma chave ao vivo e uma chave só com reinício mudaram juntas | As seções ao vivo são trocadas; a nova seção `Trigger` carrega o `PollSeconds` antigo (a ação `Keep`). |
| O usuário salva duas vezes em menos de 2 segundos | O recarregador vê uma única data nova e carrega o conteúdo final uma vez. |
| `EARSHOT_CONFIG` aponta para um arquivo em outra pasta | Só o arquivo de configurações muda de lugar; logs, modelos e gravações ficam em `%LOCALAPPDATA%\Earshot` (ou `EARSHOT_HOME`). |
| `EARSHOT_HOME` é um caminho relativo | `ConfigDir`/`LocalDir` ficam relativos à pasta atual, e o hash nos nomes de objetos do kernel também (`Path.GetFullPath`). Uma cópia iniciada a partir de outra pasta seria "outro" Earshot. Use um caminho absoluto. |
| O template usa `{title:x}` (com um formato) e não há título | `TitleTokenRegex` só casa o `{title}` puro, então o separador fica (`1400-ms-teams-`); o `-` do fim não é removido pelo `SanitizeSegment`. |
| O template contém `/` dentro de um formato de data (`{date:yyyy/MM}`) | A `/` vira separador de pasta depois da renderização: `2026\12\...`. Útil, não é um bug. |

## Configurações que afetam este módulo

Este módulo *são* as configurações. As que mudam o comportamento dele mesmo:

| Configuração / variável | Efeito aqui |
|---|---|
| `EARSHOT_CONFIG` | Caminho do arquivo de configurações (`EarshotPaths.ConfigFile`) |
| `EARSHOT_HOME` | Base de todas as pastas de dados, da pasta padrão de transcrições, e sufixo dos nomes de objetos do kernel, do prefixo no cofre de credenciais e da entrada de inicialização |
| `Output.FileNameTemplate` | Renderizado por `FileNameTemplate.Render`; o padrão antigo é atualizado por `ConfigStore.Load` |
| `Output.TranscriptsDir` / `AudioDir` | Expandidos com `Environment.ExpandEnvironmentVariables` pelas propriedades `Expanded...` |

## Testes

| Classe de teste (arquivo) | Teste | O que prova |
|---|---|---|
| `ConfigPathTests` ([ConfigurationTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigurationTests.cs)) | `Set_parses_each_supported_type` | string, bool (`yes`), int, enum (`continuous`), lista (com brancos) e chaves sem diferenciar maiúsculas de minúsculas |
| | `Empty_value_clears_optional_strings` | `""` define um `string?` como `null` |
| | `Set_rejects_unknown_keys_and_bad_values` | seção/chave desconhecida, uma chave sem ponto, `abc` para um int, `maybe` para um bool, um nome de enum desconhecido → `ArgumentException` |
| | `List_exposes_every_section` | chaves de várias seções são listadas |
| `ConfigValidatorTests` | `Defaults_are_valid` | `new EarshotOptions()` passa |
| | `The_details_are_written_on_this_computer_and_each_provider_starts_with_its_best_model` | padrões de `Details` e o mapeamento de `ApiModel` |
| | `Rejects_bad_language` | `portuguese`, `""`, `p1` |
| | `Rejects_unknown_runtime_and_template_token_and_repository` | três regras independentes |
| | `Every_problem_is_listed_in_the_order_of_the_settings` | as 26 mensagens exatas, em ordem |
| | `Ranges_are_checked_at_both_ends` | para 9 intervalos, o máximo é válido e máximo + 1 dá exatamente uma mensagem |
| `ConfigStoreTests` | `Missing_file_returns_defaults`, `Round_trips_and_accepts_comments`, `Invalid_json_raises_a_readable_error` | carregar/salvar, enums como strings, comentários `//`, o erro cita o arquivo |
| `FileNameTemplateTests` | `Renders_default_template`, `Tokens_without_format_use_defaults`, `Sanitizes_invalid_characters_and_traversal`, `Unknown_token_throws`, `MakeUnique_appends_a_counter` | renderização, sanitização, unicidade |
| `TitleTemplateTests` | `Title_token_adds_the_meeting_name_or_disappears`, `The_old_default_template_follows_the_new_one` | `{title}` com e sem título; a migração do template antigo |
| `KernelObjectNameTests` | `Installed_copy_keeps_the_historical_names`, `Each_data_folder_gets_its_own_names` | sem sufixo sem `EARSHOT_HOME`; sufixo estável independentemente de maiúsculas/minúsculas e de `\` no fim |
| `LiveConfigTests` ([LiveConfigTests.cs](../../../../tests/Earshot.Tests/Configuration/LiveConfigTests.cs)) | `Changed_lists_each_setting_that_differs` | diferenças de lista, enum e string encontradas |
| | `Knows_which_settings_need_a_restart` | chaves exatas e prefixos `Section.*` |
| | `Apply_swaps_live_sections_and_keeps_restart_only_values` | nova instância de `Trigger`, `Mode` antigo, `AudioDir` antigo |
| | `Every_setting_that_needs_a_restart_keeps_its_running_value` | toda entrada da tabela; `Screenshots`/`Updates` mantêm as suas instâncias; o conteúdo exato da tabela |
| | `Apply_with_only_restart_settings_changes_nothing` | mesma instância de `Trigger` |
| `ConfigReloaderTests` | `Applies_a_valid_change_once` | evento disparado uma vez, `CheckNow` retorna `null` depois |
| | `Keeps_the_current_configuration_when_the_file_is_invalid` | JSON ruim e um valor inválido são ambos ignorados; um arquivo válido depois é aplicado |
| | `Reports_a_setting_that_needs_a_restart_once` | o aviso não se repete; o valor em execução é mantido |
| `ConfigExampleTests` ([ConfigExampleTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigExampleTests.cs)) | `Example_configuration_is_valid_and_lists_every_key` | o exemplo passa na validação e todo nome de chave aparece nele |
| | `Example_defaults_match_code_defaults` | todo valor no exemplo é igual ao padrão do código (exceto as chaves `...Dir`) |
| `OutputFoldersTests` | `The_folders_expand_environment_variables`, `The_expanded_folders_are_not_settings` | a expansão funciona e nunca é salva nem listada |

### Por dentro do teste do exemplo

O `config.example.json` é um arquivo de documentação, e documentação se desatualiza. Dois testes o mantêm honesto. O primeiro
encontra a raiz do repositório subindo a partir do binário do teste até ver `Earshot.slnx`, carrega o exemplo,
valida-o e depois confere se todo nome de chave aparece no texto:

```csharp
foreach (var (key, _) in ConfigPath.List(new EarshotOptions()))
{
    Assert.Contains($"\"{key.Split('.')[1]}\"", text, StringComparison.Ordinal);
}
```

O segundo compara valores: `ConfigPath.Get(example, key)` precisa ser igual ao padrão para toda chave que não termina em
`Dir`. Juntos, eles significam: adicione uma configuração ao código e esqueça o exemplo → um teste falha.

> ⚠️ **Atenção.** O primeiro teste procura o *nome* da chave (`"Enabled"`), e não `Section.Key`. Um nome usado em
> duas seções (`Enabled` está em `Transcription`, `Screenshots` e `TaskDetection`; `Model` e `UseGpu` estão em
> `Model`/`Details`; `Hotkey` em `Screenshots`/`TaskDetection`; as três chaves de modelo de API em `Details`/`TaskDetection`)
> é encontrado mesmo que uma das duas esteja faltando no exemplo. O segundo teste também não perceberia,
> porque uma chave ausente é carregada com o seu padrão. (Risco baixo; está nos achados.)

## Autoavaliação

1. Por que o `LiveConfig.Apply` substitui objetos de seção inteiros em vez de copiar valores para os existentes?
   <details><summary>Resposta</summary>Como os componentes leem <code>options.Section</code> quando precisam dela
   da próxima vez, um objeto novo é pego naturalmente, e o código que guarda uma referência para a seção antiga (como a variável
   <code>trigger</code> do laço do microfone) consegue detectar a recarga com <code>ReferenceEquals</code>. Copiar valores
   no lugar também deixaria um leitor ver uma seção atualizada pela metade.</details>
2. Um usuário muda `Trigger.PollSeconds` de 2 para 5 e, depois, `Transcription.Language` de `auto` para `pt`.
   Depois do segundo salvamento, qual é o `PollSeconds` em execução, e quantas vezes "Restart Earshot to apply" foi
   registrado?
   <details><summary>Resposta</summary>Continua 2: a ação <code>Keep</code> copia o valor em execução para o
   <code>Trigger</code> novo antes de ele entrar no lugar. O aviso foi registrado uma vez, depois do primeiro salvamento;
   <code>_restartWarned</code> o filtra na segunda vez.</details>
3. Por que o `ConfigStore` usa `SafeFile.WriteAllTextAtomic` em vez de `File.WriteAllText`?
   <details><summary>Resposta</summary>O gravador consulta o arquivo e o interpreta assim que a data dele muda.
   Uma gravação direta poderia ser lida pela metade e rejeitada como JSON inválido. Gravar em <code>.tmp</code> e movê-lo
   por cima do arquivo significa que quem lê vê ou o arquivo antigo ou o novo.</details>
4. Quais duas strings `EarshotPaths.KernelObjectName("Run")` retorna com e sem
   `EARSHOT_HOME=C:\EarshotA`, e por que a pasta passa por um hash?
   <details><summary>Resposta</summary><code>Local\Earshot.Run</code> sem ela, e
   <code>Local\Earshot.Run.</code> seguido de 16 dígitos hexadecimais (os 8 primeiros bytes do SHA-256 de
   <code>C:\EARSHOTA</code>) com ela. O hash dá um nome curto, de tamanho fixo e sem barras invertidas, e o
   mesmo nome para a mesma pasta escrita com qualquer combinação de maiúsculas e minúsculas.</details>
5. Como o `ConfigValidator` verifica se `Output.FileNameTemplate` é válido?
   <details><summary>Resposta</summary>Ele o renderiza uma vez com <code>FileNameTemplate.Render</code> (hora atual,
   app <code>"app"</code>) e transforma uma <code>FormatException</code> numa mensagem. O que renderiza é
   válido.</details>
6. Por que o `ConfigPath.Format` testa `string` antes de `IEnumerable`?
   <details><summary>Resposta</summary>Uma <code>string</code> é um <code>IEnumerable</code> de
   <code>char</code>; testar <code>IEnumerable</code> primeiro imprimiria <code>"auto"</code> como
   <code>a, u, t, o</code>.</details>
7. O que o `ConfigStore.Load` faz com um arquivo que ainda contém `{date:yyyy-MM-dd}/{time:HHmm}-{app}`, e por quê?
   <details><summary>Resposta</summary>Ele o substitui, em memória, pelo novo padrão que termina em
   <code>-{title}</code>. Aquele valor antigo foi gravado pela instalação como padrão, e não escolhido pelo usuário, então ele
   deve seguir o novo padrão.</details>

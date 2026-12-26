# O que o Earshot faz

[← Início](../README.md) · [Visão geral](01-what-earshot-does.md) · [Início](../README.md) · Próximo: [Arquitetura →](02-architecture.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página descreve o produto **do ponto de vista de um engenheiro**: o problema que ele resolve, o que o código
promete e o que não promete, os programas de que ele é feito, cada arquivo que ele lê ou escreve, e exatamente
quando ele fala com a rede. A versão da mesma história voltada ao usuário é o [README](../../../../README.pt-BR.md)
e o [manual de uso](../../../manual.pt-BR.md).

---

## O problema

As pessoas passam horas por dia em reuniões online (Teams, Google Meet, Zoom, Slack, Discord...). O que foi
decidido fica na memória de alguém ou em anotações apressadas. As soluções de sempre têm custos:

| Solução de sempre | Custo |
|---|---|
| Um "bot" de reunião que entra na chamada (anotadores na nuvem) | Todo mundo o vê; o áudio vai para os servidores de uma empresa; uma conta e, muitas vezes, uma assinatura. |
| A gravação do próprio app de reunião | Só alguns apps têm, muitas vezes só para o organizador, e o arquivo vai parar na nuvem desse app. |
| Apertar "gravar" numa ferramenta separada | Você esquece. E ainda precisa transcrever. |

A resposta do Earshot: um pequeno programa que **vive perto do relógio**, **percebe sozinho** quando uma reunião
começa (um app abre o microfone), **grava os dois lados** da chamada no computador e **transcreve no computador**
com um modelo de fala aberto ([Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
Sem bot, sem conta, sem upload.

> 💡 **Analogia.** O Earshot é um estenógrafo de tribunal que fica sentado no seu escritório o dia todo. Quando
> uma chamada começa, ele começa a digitar; quando ela termina, ele guarda as páginas digitadas numa pasta com a
> data de hoje. Ele nunca sai da sala com as páginas. Onde a analogia deixa de funcionar: o estenógrafo entende o
> que ouve; o Earshot só transforma som em palavras, e pode ouvir errado nomes e jargões (veja
> [O que ele não garante](#o-que-ele-não-garante)).

---

## O que ele faz, um parágrafo por passo

1. **Detecta reuniões.** A cada `Trigger.PollSeconds` (padrão 2 s), o gravador pergunta ao Windows quais
   processos seguram uma *sessão de captura ativa* num microfone (os mesmos dados que o mixer de volume mostra),
   além do registro de privacidade que controla o ícone de microfone da barra de tarefas. Quando um app relevante
   aparece, uma **sessão** começa. Veja [Detecção](../03-modules/core-detection.md).
2. **Grava os dois lados.** O microfone que o app de reunião usa ("Me", `me.wav`) e uma cópia de *loopback*
   (captura do som do computador) do que toca nos alto-falantes ou no headset ("Others", `others.wav`) são escritos
   como dois arquivos WAV mono de 16 kHz que compartilham um único relógio. O microfone acompanha o app se ele passar
   para outro no meio da chamada; o loopback é a saída padrão do Windows, ou, com `Audio.FollowAppOutput` ligado
   (desligado por padrão), a saída em que o app toca, acompanhada do mesmo jeito.
   Veja [Áudio](../03-modules/core-audio.md) e [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md).
3. **Transcreve enquanto grava.** A cada 2 minutos de reunião, o que foi gravado até ali é transcrito (com um
   pequeno atraso), para que, quando ela terminar, só faltem os últimos minutos. Com a detecção de tarefas
   ligada, a cada 15 s (passo 9). Veja [Pipeline](../03-modules/core-pipeline.md).
4. **Encerra a sessão** depois de `Trigger.GraceSeconds` (padrão 20 s) sem nenhum app relevante no microfone,
   para que silenciar o microfone ou trocar de dispositivo não divida uma reunião em duas.
5. **Transforma áudio em texto.** Cada faixa passa pela detecção de atividade de voz e pelo Whisper; o eco e as
   "alucinações" típicas do Whisper são descartados. Veja [Transcrição](../03-modules/core-transcription.md).
6. **Distingue quem falou** (opcional): *Speaker 1*, *Speaker 2*..., ou um nome real para as vozes que você
   ensinou. Veja [Diarização](../03-modules/core-diarization.md).
7. **Escreve a transcrição** (Markdown com um cabeçalho YAML), o áudio da reunião em MP3 ao lado dela, e as
   capturas de tela feitas durante a reunião. Veja [Saída](../03-modules/core-output.md).
8. **Opcionalmente descreve a reunião** (assunto, tags, pessoas, resumo) com um modelo de linguagem local ou um
   provedor de IA. Veja [Detalhes da reunião](../03-modules/core-details.md).
9. **Opcionalmente aponta tarefas** enquanto a reunião acontece (`TaskDetection.Enabled`, desligada por
   padrão): um modelo de linguagem lê as falas recém-transcritas, cada tarefa que alguém pediu vira um cartão no
   aplicativo, e só um clique a abre no app do Codex ou do Claude com o prompt escrito, **não enviado**. Veja
   [Detecção de tarefas](../03-modules/core-task-detection.md).
10. **Limpa** gravações e MP3 mais antigos que `Retention.Days` (padrão 30), e listas de tarefas mais antigas que
    `TaskDetection.KeepDays` (padrão 30). Uma instalação nova guarda as transcrições; dá para configurar que elas também
    sejam apagadas. Veja [Retenção](../03-modules/core-retention.md).

A história completa, passo a passo e com diagramas, está em [A vida de uma reunião](03-life-of-a-meeting.md).

---

## O que ele garante

Estas são promessas em torno das quais o código é construído. Cada uma diz onde é imposta.

| Garantia | Como o código a mantém |
|---|---|
| **Um gravador por vez** (uma reunião nunca é gravada duas vezes) | Um mutex nomeado `Local\Earshot.Run` pego por `EngineControl.TryAcquire()`; `earshot run`, `earshot record` e `earshot retry` precisam todos dele. O aplicativo nunca grava: ele inicia e comanda o `earshot.exe`. Veja [Arquitetura › Um gravador](02-architecture.md#um-gravador-muitos-controladores). |
| **O áudio está no disco durante a gravação** | O `TrackWriter` escreve diretamente na pasta da sessão e descarrega (flush) a cada 5 s (`FlushInterval`). Nada fica só na memória. |
| **Um crash, um reinício ou uma atualização não perdem nenhuma reunião** | Cada sessão tem um `session.json` com um `Status`. Na inicialização, `RecordingEngine.RecoverUnfinished()` enfileira toda sessão ainda `Recording`, `Pending` ou `Transcribing`. `WavFile.RepairHeader` conserta cabeçalhos WAV deixados inacabados. |
| **Um loop de crashes não pode acontecer** | Uma sessão que estava `Transcribing` quando o Earshot morreu `SessionStore.MaxAttempts` (3) vezes é marcada como `Failed` em vez de ser tentada de novo a cada inicialização (commit `1faac82`). |
| **Uma transcrição que falhou mantém o seu áudio** | Sessões `Failed` são puladas pela retenção e listadas no ícone perto do relógio, no painel e em `earshot status`; `earshot retry` as transcreve de novo (commit `1faac82`). |
| **As atualizações nunca interrompem uma reunião** | O loop de atualização espera enquanto `RecordingEngine.IsBusy` (uma reunião sendo gravada, ou reuniões esperando ou passando por transcrição). |
| **Os logs nunca contêm o que foi dito** | O `Log` é documentado como "operational metadata only" (só metadados operacionais); o `StatusFile` como "metadata only, never transcript text" (só metadados, nunca texto de transcrição). É uma convenção que todo chamador segue, não algo que o logger consiga conferir. A parte da detecção de tarefas no `status.json` (`TaskDetectionStatus`) tem só contagens e caminhos, e o detector registra uma tarefa pelo seu id, não pelo título (teste `The_log_never_holds_what_was_said`). |
| **Mudanças de configuração valem sem reiniciar** (a maioria delas) | O `ConfigReloader` vigia o `config.json` a cada 2 s; o `LiveConfig` troca as seções das opções em execução. Algumas chaves esperam um reinício (veja [Arquitetura › Configuração ao vivo](02-architecture.md#configuração-ao-vivo)). |
| **Uma cópia portátil ou de teste nunca atrapalha a instalada** | Com `EARSHOT_HOME` definido, todo nome de objeto do kernel, a entrada de inicialização e o cofre de chaves de API ganham um sufixo derivado dessa pasta (`EarshotPaths.InstanceName`, commits `a8bd62d`, `ffd3ac5`). |
| **A detecção de tarefas nunca age sozinha, e desligada não muda nada** | Desligada (o padrão), `TaskDetector.Pace` responde `null` e o motor mantém o seu próprio ritmo; nada mais dela roda. Ligada, uma tarefa é só um cartão: o aplicativo a abre no app de um agente quando o usuário clica (`AgentHandoff.Open`), com o prompt escrito e não enviado. O motor nunca espera pelo detector e só registra no log o que ele lança (`RecordingEngine.Companion`). |
| **Um processo auxiliar nunca sobrevive ao Earshot** | O `llama-server.exe` é colocado num *job object* do Windows com "kill on job close" (matar ao fechar o job) (`ChildProcessJob`). Veja [Job objects](../08-concepts/job-objects.md). |

## O que ele não garante

Conhecer os limites importa tanto quanto conhecer os recursos. Nenhum destes é um bug; eles decorrem do projeto.

| Não garantido | Por quê |
|---|---|
| **Detectar uma reunião em que nenhum app abre o microfone** (um webinar que você só assiste) | O gatilho padrão (`Trigger.Mode = MicActivity`) é "um app captura de um microfone". O modo `Continuous` grava o tempo todo, em pedaços, em vez disso. |
| **Gravar os primeiros segundos** quando `Trigger.StartSeconds > 0` | A sessão só começa depois de um app segurar o microfone por esse tempo ("The first seconds of a meeting are not recorded", os primeiros segundos de uma reunião não são gravados, `TriggerOptions`). O padrão é 0. |
| **Manter sessões muito curtas** | Uma sessão mais curta que `Trigger.MinSessionSeconds` (60 s) é apagada, a não ser que tenha capturas de tela (`RecordingEngine.Finish`). |
| **A grafia correta de nomes e jargões** | O Whisper adivinha; a lista de vocabulário (`Transcription.Vocabulary`) ajuda, mas não pode prometer. |
| **Rótulos corretos de quem falou** | A diarização é estatística: falas sobrepostas e vozes parecidas se misturam (README, *Who is speaking?*). Só *Me* vs *Others* é confiável, porque são faixas separadas. |
| **Legendas em tempo real** | A transcrição ao vivo roda a cada 2 minutos e deixa os últimos 30 s de lado (`PcmTrackReader.LiveMargin`); com a detecção de tarefas ligada, a cada 15 s com uma margem de 3 s (`TaskDetection.IntervalSeconds`, `TaskDetector.FastMargin`). A transcrição só fica completa depois que a reunião termina. |
| **Encontrar toda tarefa, e só as reais** | Quem decide é um modelo de linguagem (`TaskDetection.Sensitivity`: `strict`, `normal`, `broad`); o atalho `Shift+Win+K` pede que ele releia os 90 s antes de ser pressionado. |
| **Os últimos segundos antes de um desligamento abrupto** | O sistema operacional mata o processo; o áudio escrito desde o último flush (no máximo cerca de 5 s) pode se perder. O resto é recuperado na próxima inicialização. |
| **Proteção contra malware rodando como você** | As transcrições são arquivos comuns no seu perfil; a chave de API é protegida pelo Windows para o seu logon, que qualquer programa rodando como você também pode usar (observações em `ApiKeyVault`). |
| **Qualquer coisa além de Windows 10/11 x64** | O `Directory.Build.props` tem como alvo `net11.0-windows` e `win-x64`; a captura de áudio é WASAPI, a detecção lê dados que só existem no Windows. |

> ⚠️ **Atenção.** Gravar uma conversa pode ser ilegal sem consentimento. A seção *Privacy and consent* do README
> pede aos usuários que avisem os outros participantes. O código não tem como impor isso.

---

## Os três programas

O repositório compila **três projetos** em **dois executáveis**. Os detalhes do porquê estão em
[Arquitetura](02-architecture.md); aqui está a divisão que o usuário vê.

| Projeto | Saída | O que é | Quem o inicia |
|---|---|---|---|
| [`src/Earshot.Core`](../../../../src/Earshot.Core) | `Earshot.Core.dll` (dentro dos dois executáveis) | Tudo o que não é interface do usuário: detecção, áudio, transcrição, diarização, pipeline, saída, detalhes, retenção, atualizações, cola com a plataforma. | Ninguém: é uma biblioteca. |
| [`src/Earshot.Cli`](../../../../src/Earshot.Cli) | `earshot.exe` | A linha de comando ([Spectre.Console](../02-fundamentals/09-console-apps-with-spectre.md)), **e** o gravador em segundo plano com o seu ícone perto do relógio (`earshot run --background`), **e** o painel no terminal (`earshot`), **e** o servidor MCP (`earshot mcp`). | Você, o Windows no logon, o aplicativo, um agente de IA. |
| [`src/Earshot.App`](../../../../src/Earshot.App) | `earshot-app.exe` | Uma janela WPF "por cima" do gravador: configurações, lista de reuniões e pesquisa, vozes, modelos, resumos com IA, as tarefas encontradas nas reuniões. Ela **nunca grava**. | Você (menu Iniciar), o menu do ícone perto do relógio (*Open Earshot*). |

```mermaid
flowchart LR
    U((Você)) -->|"menu Iniciar"| APP["earshot-app.exe<br/>(janela)"]
    U -->|terminal| CLI["earshot.exe &lt;command&gt;"]
    W((Logon no Windows)) -->|"chave Run do HKCU"| BG
    APP -->|"inicia se não estiver rodando"| BG["earshot.exe run --background<br/>(O gravador + ícone perto do relógio)"]
    CLI -->|"inicia / sinaliza"| BG
    AG((Agente de IA)) -->|stdio| MCP["earshot.exe mcp"]
    BG -->|"status.json"| APP
    BG -->|"status.json"| CLI
    BG -->|"status.json"| MCP
```

Por que um só executável faz tantos papéis: um único `earshot.exe` autocontido (cerca de 80 MB, .NET incluído) é
fácil de instalar, atualizar e colocar no `PATH`. Qual papel ele faz é decidido pelos seus argumentos e por uma
variável de ambiente, `EARSHOT_BACKGROUND=1` (veja [Arquitetura › Modelo de processos](02-architecture.md#modelo-de-processos)).

---

## Arquivos no disco

Tudo o que o Earshot escreve fica dentro do perfil do usuário, então nenhum caminho pessoal é fixado no código
(`EarshotPaths`). `EARSHOT_HOME` move **tudo** isso para uma pasta só (modo portátil, testes). `EARSHOT_CONFIG`
aponta para um arquivo de configuração específico.

### Onde ficam as pastas

| Nome no código | Padrão | Com `EARSHOT_HOME=D:\E` |
|---|---|---|
| `EarshotPaths.ConfigDir` (roaming, acompanha o perfil) | `%APPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.LocalDir` (esta máquina) | `%LOCALAPPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.ModelsDir` (a não ser que haja `Model.Directory`) | `%LOCALAPPDATA%\Earshot\models` | `D:\E\models` |
| `EarshotPaths.LogsDir` | `%LOCALAPPDATA%\Earshot\logs` | `D:\E\logs` |
| `EarshotPaths.DefaultAudioDir` (a não ser que haja `Output.AudioDir`) | `%LOCALAPPDATA%\Earshot\recordings` | `D:\E\recordings` |
| `EarshotPaths.DefaultTranscriptsDir` (a não ser que haja `Output.TranscriptsDir`) | `Documents\Earshot\Transcripts` | `D:\E\transcripts` |
| Pasta de instalação (instalador, [Instalador](../05-operations/03-installer.md)) | `%LOCALAPPDATA%\Programs\Earshot` | (não é afetada) |

### Cada arquivo, quem o escreve, quem o lê

| Arquivo | Pasta | Escrito por | Lido por | Conteúdo |
|---|---|---|---|---|
| `config.json` | ConfigDir | `ConfigStore.Save` (`config` da CLI, páginas do aplicativo, configuração inicial) | todos; `ConfigReloader` no gravador a cada 2 s | Todas as configurações (`EarshotOptions`). Veja [Configuração](../03-modules/core-configuration.md). |
| `app.json` | LocalDir | o aplicativo (`AppPreferences`) | o aplicativo | Tema, cor de destaque, idioma da interface. (O README diz "next to `config.json`", ao lado do `config.json`; o código o coloca em LocalDir. Mesma pasta só com `EARSHOT_HOME`.) |
| `status.json` | LocalDir | o gravador, a cada segundo (`StatusFile.Write`) | painel, ícone perto do relógio, aplicativo, `earshot skip`, `earshot mcp` | Um `StatusSnapshot`: estado, app, níveis, fila, reuniões que falharam, pausa, últimos 8 eventos de log e, com a detecção de tarefas ligada, o estado dela, contagens e caminhos de arquivos (`Tasks`). Apagado quando o gravador para. |
| `open-page.txt` | LocalDir | o ícone perto do relógio, quando um balão de tarefa é clicado (`AppPageRequest.Write`) | o aplicativo, quando abre ou vem para a frente (`AppPageRequest.Take`, e depois apagado) | A página a mostrar (`tasks`). Ignorado depois de um minuto. |
| `pause.json` | LocalDir | `earshot pause`, o aplicativo, o ícone perto do relógio (`PauseState`) | o gravador | Até quando a gravação está pausada. Ausente = não pausada. Sobrevive a reinícios. |
| `voices.json` | LocalDir | `earshot voices add`, o aplicativo (`VoiceLibrary`) | o transcritor | Impressões de voz (números), nunca áudio. |
| `details.lock` | LocalDir | `LocalModelTurn.TakeAsync` (detalhes da reunião; leitura final da detecção de tarefas com o modelo local) | outros processos do Earshot | Um arquivo exclusivo, apagado ao fechar: um modelo de linguagem local por vez neste computador. |
| `logs\earshot-yyyyMMdd.log` | LocalDir | `Log` em todo processo | você, `earshot gpu status` | Uma linha por evento. Mantido por 14 dias (`Log.Prune()` a cada inicialização da CLI). |
| `models\ggml-*.bin` | models | `ModelDownloader` | `WhisperTranscriber` | Modelos Whisper e o modelo Silero VAD. |
| `models\*.onnx` | models | `ModelDownloader` | diarização | Modelos de segmentação e de embeddings de quem fala. |
| `models\cuda\...` | models | `earshot gpu install` (`CudaRuntime`) | Whisper.net | Runtime NVIDIA opcional. |
| `models\llama.cpp-b13004\`, `models\*.gguf` | models | `DetailsSetup` | `LlamaServer` | llama.cpp e o modelo de linguagem local para os detalhes das reuniões. |
| `recordings\<yyyyMMdd-HHmmss-app>\session.json` | AudioDir | `SessionStore.Save` (atômico) | o gravador, `earshot status`, retenção | Um `SessionInfo`: app, título, horários, status, tentativas, faixas, capturas de tela, erro. |
| `...\me.wav`, `...\others.wav` | pasta da sessão | `TrackWriter` | transcrição, diarização, exportação | PCM de 16 bits, mono, 16 kHz. |
| `...\me.wav.chunks.json` | pasta da sessão | `ChunkCache` | a transcrição final | Texto já transcrito durante a gravação. |
| `...\others.wav.diarization.json` | pasta da sessão | `DiarizationCache` | a diarização final | Janelas de quem falou já processadas. |
| `...\others.wav.voices.json` | pasta da sessão | `MeetingVoices` | `earshot voices add --transcript` | A impressão de voz de cada pessoa que fala. |
| `...\tasks.json` | pasta da sessão | o gravador e o aplicativo, via `TaskStore.Update` (mutex nomeado, atômico) | a página *Tarefas* do aplicativo, `earshot mcp` | Só com detecção de tarefas: as tarefas da reunião enquanto ela acontece (`TaskFile`). Movido para o lado da transcrição no fim. |
| `...\live.md` | pasta da sessão | `TaskDetector`, depois de cada passada ao vivo | `earshot mcp` (`live_transcript`) | Só com detecção de tarefas: o que já foi transcrito, como linhas de transcrição. |
| `...\meeting.mp3` (etc.) | pasta da sessão | `SessionTranscriber.SaveRecordingOnly` | as suas próprias ferramentas | Só quando `Transcription.Enabled = false`. |
| `<date>\<HHmm-app-title>.md` (ou `.txt`) | TranscriptsDir | `TranscriptWriter.Write` | você, o aplicativo, a pesquisa, o MCP, a retenção | A transcrição. Leva o marcador `generator: Earshot` para a retenção saber que ela é do Earshot. |
| `<name>.mp3`, `<name>.me.mp3`, `<name>.others.mp3` | TranscriptsDir | `MeetingAudioExporter` | você | O áudio da reunião ao lado da sua transcrição. |
| `<name>\00-12-34.png` | TranscriptsDir | `SessionStore.AddScreenshot` | a transcrição tem link para ela | Capturas de tela feitas com `Shift+Win+X`. |
| `<name>.details.json` | TranscriptsDir | `MeetingDetailsFile.Write` | o aplicativo, a pesquisa, o MCP | Assunto, tags, pessoas, resumo. |
| `<name>.tasks.json` | TranscriptsDir | `TaskStore.Move` (o gravador), depois `TaskStore.Update` (o aplicativo) | o aplicativo, o MCP, a retenção | As tarefas encontradas na reunião e o estado de cada uma (nova, enviada, descartada). Apagado com a transcrição, ou depois de `TaskDetection.KeepDays`. |
| `<name>.summary.md` | TranscriptsDir | um agente de IA (a [skill](../03-modules/agent-skill.md)) — **nunca o Earshot** | o aplicativo, a pesquisa, o MCP, a retenção | Resumo para humanos com front matter YAML. |
| `earshot.exe.new`, `earshot.exe.old` | pasta de instalação | `UpdateService` | a próxima inicialização (limpeza) | A atualização sendo instalada / a versão anterior. |
| Valor `Earshot` em `HKCU\...\CurrentVersion\Run` | registro | `StartupRegistration` | o Windows no logon | `"...\earshot.exe" run --background`. Veja [Registro do Windows](../08-concepts/windows-registry.md). |
| Credencial `Earshot/<provider>` | Gerenciador de Credenciais | o aplicativo (`ApiKeyVault`) | `ApiDetails` | A chave de API de um provedor de IA. Veja [Gerenciador de Credenciais](../08-concepts/credential-manager.md). |
| Uma entrada `earshot` em `claude_desktop_config.json`, `~\.claude.json` e `~\.codex\config.toml` | configurações do Claude e do Codex | [`AgentConnector`](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect), só quando você conecta um deles | Claude, Codex | Onde está o servidor MCP do Earshot. Uma cópia do arquivo fica ao lado (`.earshot-backup`), menos do `.claude.json`, que o próprio Claude Code muda; desconectar ou desinstalar tira a entrada. |

> 🧪 **Experimente.** Veja os arquivos que uma cópia portátil criaria, sem mexer nos dados reais do seu Earshot:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-play"
> earshot config path        # prints ...\earshot-play\config.json
> earshot status             # reads that folder only
> Get-ChildItem $env:EARSHOT_HOME -Recurse | Select-Object FullName
> Remove-Item Env:EARSHOT_HOME
> ```

---

## Modelo de privacidade

A privacidade do Earshot se apoia em quatro decisões, cada uma visível no código:

1. **Calcular onde os dados estão.** O Whisper (via Whisper.net/whisper.cpp), o modelo de atividade de voz, os
   modelos de diarização (sherpa-onnx) e, opcionalmente, o modelo de linguagem (llama.cpp) rodam todos no
   computador do usuário. Veja [Inferência de redes neurais](../08-concepts/neural-network-inference.md).
2. **Sem telemetria, sem conta.** Não existe código que envie dados de uso. As únicas conexões de saída estão
   listadas na próxima seção.
3. **Canais paralelos só com metadados.** O log (`Log`), o arquivo de status (`StatusFile`) e os balões do ícone
   perto do relógio levam nomes de apps, horários, caminhos e mensagens de erro, nunca texto de transcrição. O
   `EngineEvents` centraliza as duas mensagens de log que outro código interpreta, para que elas não se
   desencontrem. Uma exceção: o balão *Task detected* mostra o título da tarefa, que o modelo de linguagem escreveu
   a partir do que foi dito.
4. **Segredos no cofre do sistema operacional.** As chaves de API vão para o Gerenciador de Credenciais do
   Windows com `CRED_PERSIST_LOCAL_MACHINE` ("never roams", nunca acompanha o perfil para outra máquina), são
   digitadas só no aplicativo (não na linha de comando, para ficarem fora do histórico do shell) e são enviadas
   só ao host do próprio provedor, por HTTPS (guarda do `ApiDetails`).

O que **não** é protegido pelo Earshot: as transcrições e o áudio são arquivos comuns, legíveis por qualquer coisa
que rode como você; mandar uma transcrição para uma IA na nuvem (chat, agente, `Details.Provider` ou a detecção de
tarefas com um provedor) é escolha sua, assim como mandar uma tarefa para o app do Codex ou do Claude; o comando `Output.OnSessionComplete` é seu. O lado da segurança é tratado a fundo no
[modelo de ameaças](../06-security-and-privacy/01-threat-model.md).

## O que vai para a internet, e quando

| O quê | Host (do código) | Quando | Verificado como |
|---|---|---|---|
| Modelos Whisper | `huggingface.co/ggerganov/whisper.cpp` (`ModelInfo.DownloadUri`) | Primeira execução, ou `earshot models download` | Tamanho comparado com `Content-Length` (sem hash fixado). Um download interrompido continua. |
| Modelo Silero VAD | pelo `WhisperGgmlDownloader` do Whisper.net | Primeira execução quando `Model.UseVad` | — |
| Modelos de diarização | releases de `huggingface.co` e `github.com/k2-fsa/sherpa-onnx` (`ModelCatalog`) | Quando a diarização é ligada | — |
| Runtime CUDA | `api.nuget.org`, `developer.download.nvidia.com` (`CudaRuntime`) | Só `earshot gpu install` | SHA-256 fixado. |
| llama.cpp e o modelo de linguagem | `github.com/ggml-org/llama.cpp`, `huggingface.co` (`DetailsCatalog`) | Só quando baixados para os detalhes das reuniões | SHA-256 fixado. |
| Verificação de atualização | `api.github.com/repos/<Updates.Repository>/releases` (`UpdateService.CheckAsync`) | 1 min depois da inicialização, depois a cada `Updates.CheckIntervalHours` (6 h), se `Updates.AutoCheck` | — |
| Download da atualização | os arquivos da release (só HTTPS) | Quando existe uma versão mais nova e `Updates.AutoInstall` | SHA-256 do arquivo `.sha256` da release; uma release sem ele é recusada. |
| Texto da transcrição da reunião + vocabulário | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` (`ApiDetails`) | Só com `Details.Provider` definido e uma chave salva | HTTPS; qualquer outro host é recusado. |
| As falas recém-transcritas (e os `TaskDetection.ContextMinutes` antes delas), o título da reunião, os títulos das tarefas já encontradas, os nomes e palavras-chave dos seus projetos | Os mesmos três hosts (`TaskModels` → `ApiDetails`) | Enquanto uma reunião é gravada, a cada `TaskDetection.IntervalSeconds` (15 s), só com `TaskDetection.Enabled` e um provedor: `TaskDetection.Provider`, ou o padrão `summaries`, que segue `Details.Provider` | HTTPS; a mesma verificação de host. Com o modelo local, nada sai do computador. |
| Nada mais | — | — | O `llama-server` roda com `--offline` e escuta só em `127.0.0.1`. O servidor MCP fala por stdio; o que o Claude ou o Codex lê por ele vai para a empresa que os faz, quando você pede algo a eles. Uma tarefa enviada a um agente é um link `codex://` ou `claude://` aberto pelo Windows quando você clica; o que esse app faz depois é com ele. |

> ⚠️ **Atenção.** "Verificado" acima quer dizer *integridade do download*, não *autenticidade do autor*: um
> checksum publicado ao lado de um arquivo na mesma release protege contra um download quebrado, não contra uma
> release comprometida. A assinatura de código (ainda não ativa, veja [Assinatura de código](../08-concepts/code-signing.md))
> é o que acrescentaria autenticidade. Veja também [Hash criptográfico](../08-concepts/cryptographic-hash.md).

---

## Para onde ir agora

- Como o código está organizado: [Arquitetura](02-architecture.md).
- A jornada de uma reunião pelo código: [A vida de uma reunião](03-life-of-a-meeting.md).
- Uma palavra que você não conhece: [Glossário](04-glossary.md).

## Autoavaliação

1. Quais duas fontes o gravador combina para saber qual app está usando o microfone?
   <details><summary>Resposta</summary>As sessões de áudio WASAPI (`AudioSessionMicUsageSource`, os dados do mixer de volume) e o registro de privacidade de "capability access" (`RegistryMicUsageSource`), unidos pelo `CompositeMicUsageSource`.</details>
2. Por que uma reunião nunca pode ser gravada duas vezes, mesmo com o aplicativo, o painel e um terminal abertos?
   <details><summary>Resposta</summary>Só o processo que segura o mutex nomeado `Local\Earshot.Run` grava (`EngineControl.TryAcquire`). O aplicativo nunca grava; ele inicia `earshot run --background` e manda sinais para ele.</details>
3. O Earshot caiu no meio de uma reunião. O que acontece na próxima inicialização?
   <details><summary>Resposta</summary>`RecoverUnfinished` encontra a sessão com `Status = Recording` no seu `session.json`, define `EndedAt` como a hora da última escrita dos seus arquivos WAV e a enfileira. Antes de transcrever, `WavFile.RepairHeader` conserta os tamanhos dos WAV.</details>
4. Onde fica o `app.json`, e onde o README diz que ele fica?
   <details><summary>Resposta</summary>Em `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`). O README diz "next to `config.json`" (ao lado do `config.json`), que fica em `%APPDATA%\Earshot`; os dois só coincidem com `EARSHOT_HOME`.</details>
5. Quais conexões de saída podem enviar o que foi dito numa reunião, e o que as liga?
   <details><summary>Resposta</summary>Duas requisições a um provedor de IA (Anthropic, OpenAI, Google), cada uma precisando de uma chave salva no aplicativo: os detalhes da reunião, quando `Details.Provider` não é `local` (o texto da transcrição e o vocabulário); e a detecção de tarefas, quando `TaskDetection.Enabled` está ligado e o seu provedor (ou, com `summaries`, o dos detalhes) não é `local` (as falas recém-ditas, a cada poucos segundos, enquanto a reunião é gravada).</details>
6. Por que o `status.json` existe, em vez de o aplicativo perguntar diretamente ao gravador?
   <details><summary>Resposta</summary>O gravador é outro processo. Escrever um pequeno snapshot em JSON a cada segundo é o canal entre processos mais simples que muitos leitores (ícone perto do relógio, painel, aplicativo, MCP, `earshot skip`) podem usar sem nenhuma conexão nem protocolo. Veja [Comunicação entre processos](../08-concepts/inter-process-communication.md).</details>

# Pontos de atenção

[← Modelo de ameaças](01-threat-model.md) · [Início](../README.md) · Próximo: [Plano de estudo →](../07-study-plan.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Enquanto esta wiki era escrita, cada classe foi lida linha por linha. Esta página reúne o que a leitura
encontrou: riscos, possíveis bugs, comentários e documentação que discordam do código, e coisas que confundem
quem chega agora. **Nada aqui foi mudado no código.** Cada item é um ponto de partida para uma issue, não um
veredito.

Como ler cada item:

- **Gravidade**: *média* = pode perder dados, enfraquecer uma promessa de segurança ou quebrar um recurso num
  caso realista; *baixa* = um caso de borda, um problema cosmético ou uma armadilha de manutenção.
- **Confiança**: *certa* = o caminho do código foi lido e não é ambíguo; *provável* = raciocinado a partir do
  código e da documentação de uma biblioteca ou do Windows, não reproduzido; *incerta* = plausível, precisa de um
  teste.
- Os números de linha se referem ao commit `f83b4a4`, exceto nos itens sobre a detecção de tarefas (1.12 a 1.17),
  que se referem ao commit `94c0968`.

Os itens marcados com ✅ abaixo foram conferidos uma segunda vez contra o código enquanto esta página era
compilada.

---

## 1. Segurança e integridade

### 1.1 Os modelos Whisper, de diarização e VAD não são conferidos contra um hash conhecido ✅
- **Onde:** [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs) linhas 20–26
  e 33–58.
- **O quê:** o download do Whisper calcula um SHA-256 e o joga fora (`var (received, _) = ...`); só o tamanho é
  comparado com `Content-Length`. Os dois modelos ONNX de diarização e o modelo Silero VAD são copiados sem hash
  e sem verificação de tamanho. Em contraste, o runtime CUDA, o llama.cpp e os modelos de linguagem são fixados
  em valores SHA-256 no código-fonte ([Atualizações](../03-modules/core-updates.md),
  [Detalhes da reunião](../03-modules/core-details.md)).
- **Por que importa:** esses arquivos são interpretados por código nativo (ggml, ONNX Runtime). O HTTPS protege
  a transferência, não o conteúdo na origem (um arquivo substituído do lado da hospedagem, ou uma URL
  `resolve/main` cujo destino muda com o tempo).
- **Gravidade:** média. **Confiança:** certa.

### 1.2 Uma atualização sem `.sha256` publicado é instalada sem verificação ✅
- **Onde:** [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs) linhas 99, 122,
  148–190.
- **O quê:** o arquivo de checksum é opcional. Quando a release não tem um, o novo executável é instalado e o
  único rastro é a linha de log `no checksum published`. (Desde o commit `babb5a0`, um checksum que *existe*,
  mas não pode ser lido, interrompe, sim, a atualização.) Mesmo quando presente, um checksum guardado na mesma
  release dá integridade, não autenticidade; a assinatura de código ainda está pendente (README, *Code signing
  policy*).
- **Gravidade:** média. **Confiança:** certa.

### 1.3 O texto de privacidade dos resumos com IA diz que é enviado menos do que realmente é ✅
- **Onde:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) linha 295
  (`details.api.privacy`), README *Meeting details*;
  [`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) linhas 85–95 e 136–138.
- **O quê:** o texto diz "Só o texto de cada transcrição ... Nunca áudio, capturas de tela ou configurações".
  Com um provedor, a requisição também leva o nome do app, a data e a hora, o título da janela da reunião e o
  **título da janela** de cada captura de tela (`(screenshot: <title>)`), além dos rótulos *Me*/*Others*.
- **Por que importa:** títulos de janela podem nomear clientes, documentos ou projetos. A promessa é uma
  declaração de privacidade mostrada ao usuário.
- **Gravidade:** média (comunicação). **Confiança:** certa.

### 1.4 Uma mensagem MCP malformada, ou um `config.json` quebrado, encerra o `earshot mcp` ✅
- **Onde:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) linhas 82, 90, 184.
- **O quê:** `GetValue<string>()` sobre um `protocolVersion` ou um `name` de ferramenta que não é string lança
  `InvalidOperationException`, mas `Handle` só captura `ArgumentException`, então o processo do servidor sai. O
  mesmo acontece quando o `config.json` não carrega enquanto a pasta de transcrições é resolvida, e com a
  `FormatException` do item 2.6.
- **Por que importa:** o agente perde em silêncio a conexão com as reuniões.
- **Gravidade:** média. **Confiança:** provável.

### 1.5 `OnSessionComplete` roda qualquer comando escrito no `config.json`
- **Onde:** [`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs).
- **O quê:** é por projeto, mas significa que um programa capaz de escrever o `config.json` do usuário consegue
  que um comando rode depois de cada reunião, com o caminho da transcrição. Veja o
  [Modelo de ameaças](01-threat-model.md).
- **Gravidade:** baixa (atacante do mesmo usuário, recurso documentado). **Confiança:** certa.

### 1.6 As chaves de API são descriptografadas mais vezes do que os comentários dizem
- **Onde:** [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) linhas 16 e 111;
  chamadores em `DetailsService`, `MeetingsViewModel`, `AiViewModel`.
- **O quê:** a observação diz que uma chave só é lida quando uma requisição está prestes a ser enviada, mas `Has`
  é `Read(...) is not null`, e as verificações de prontidão a chamam a cada mudança de propriedade. Cada chamada
  descriptografa a chave inteira para uma string imutável (os buffers de bytes são zerados, a string não pode
  ser).
- **Gravidade:** baixa. **Confiança:** certa.

### 1.7 O arquivo de status e os logs levam títulos de reuniões e caminhos
- **Onde:** [`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) linhas 11–12.
- **O quê:** os eventos do `status.json` incluem linhas de log com títulos de reuniões e caminhos de arquivo. Os
  logs nunca contêm o que foi dito, mas títulos também são dados pessoais. Vale ter isso em mente ao pedir logs
  aos usuários.
- **Gravidade:** baixa. **Confiança:** certa.

### 1.8 O log contém, sim, parte do assunto da reunião ✅
- **Onde:** [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) linha 130,
  `MeetingDetailsFile.Describe` em [`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs)
  linha 331.
- **O quê:** depois de escrever os detalhes de uma reunião, a linha de log Info inclui o **assunto e as tags**
  gerados. Por `Log.Written`, a mesma linha também chega aos eventos do `status.json`. Os títulos das reuniões
  também chegam ao log pelos nomes de arquivo (o template padrão tem `{title}`).
- **Por que importa:** o README, o CONTRIBUTING e o SECURITY prometem que os logs contêm "operational metadata
  only, never what was said" (só metadados operacionais, nunca o que foi dito). Um assunto é um resumo do que
  foi dito, e os usuários são convidados a colar linhas de log nas issues.
- **Gravidade:** média. **Confiança:** certa.

### 1.9 As transcrições podem sair do computador pelo OneDrive
- **O quê:** a pasta padrão de transcrições é `Documents\Earshot\Transcripts`, e o Windows muitas vezes faz
  backup de *Documentos* no OneDrive. Nada no código nem na documentação menciona isso, enquanto o README diz
  que as transcrições ficam no computador.
- **Gravidade:** média (comunicação). **Confiança:** provável.

### 1.10 Os redirecionamentos são seguidos abaixo do guarda de hosts dos provedores
- **Onde:** [`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) linha 280.
- **O quê:** o handler `Guard` confere o host de cada requisição, mas o `SocketsHttpHandler` interno segue
  redirecionamentos sozinho, então o destino de um redirecionamento não é conferido de novo pelo guarda.
- **Gravidade:** baixa. **Confiança:** incerta (depende do que os SDKs dos provedores e o .NET fazem com os
  cabeçalhos de autorização nos redirecionamentos).

### 1.11 As atualizações são instaladas automaticamente, e a barreira da release é a suíte de testes
- **Onde:** `Updates.AutoInstall` vem `true` por padrão; todo push verde na `main` vira release
  ([CI e release](../05-operations/02-ci-and-release.md)).
- **O quê:** junto com o 1.2 (checksum da mesma release, ainda sem assinatura), uma release ruim ou comprometida
  chega a todos os usuários sem nenhum passo humano.
- **Gravidade:** média (projeto). **Confiança:** certa.

### 1.12 Escolher um provedor para os resumos com IA também faz a detecção de tarefas enviar texto da reunião ao vivo
- **Onde:** [`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs)
  linha 45 (`Provider = SummariesProvider`), `ResolveProvider`.
- **O quê:** por padrão a detecção de tarefas usa "o mesmo provedor dos resumos com IA". Com a detecção ligada,
  escolher um provedor de IA na página *Resumos com IA* (para os detalhes escritos depois de cada reunião) também
  envia as falas recém-ditas, a cada 15 s, enquanto cada reunião é gravada. A página *Tarefas com IA* mostra isso
  no seu texto de privacidade; a página *Resumos com IA*, não.
- **Gravidade:** baixa–média (comunicação). **Confiança:** certa.

### 1.13 O texto de privacidade das tarefas diz que é enviado menos do que realmente é
- **Onde:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) linha 496 (`tasks.privacy.api`);
  [`TaskPrompt.cs`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs) (`System`, `User`).
- **O quê:** o texto diz "as falas recém-transcritas (e os 2 minutos anteriores)". A requisição também leva o
  título da reunião, os títulos das tarefas já encontradas e os nomes e palavras-chave dos projetos do usuário; e
  "2 minutos" é texto fixo, enquanto `TaskDetection.ContextMinutes` pode ser ajustado de 0 a 10 na mesma página.
- **Gravidade:** baixa–média (comunicação, como o 1.3). **Confiança:** certa.

### 1.14 O balão *Task detected* mostra palavras da reunião
- **Onde:** [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) linha 338.
- **O quê:** o texto do balão é o título da tarefa, que o modelo de linguagem escreveu a partir do que foi dito.
  Fora isso, os balões são só metadados, e o Windows pode guardá-los na central de notificações.
  `TaskDetection.Notify` (`quiet`, `off`) é a saída do usuário.
- **Gravidade:** baixa. **Confiança:** certa.

### 1.15 A ferramenta MCP `live_transcript` lê qualquer arquivo que o `status.json` indicar
- **Onde:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) linhas 314–335.
- **O quê:** o caminho vem de `Tasks.LiveTranscript` no `status.json`, sem verificar se está numa pasta de
  gravação (diferente de `read_meeting`, que precisa ficar dentro da pasta de transcrições). Um programa capaz de
  escrever o `status.json` pode fazer um agente ler outro arquivo de texto. Escopo do mesmo usuário: esse
  programa poderia ler o arquivo ele mesmo.
- **Gravidade:** baixa. **Confiança:** certa.

### 1.16 O link de uma ferramenta pode usar qualquer esquema registrado
- **Onde:** [`AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs) linhas 147–170 e 224.
- **O quê:** `LinkProblem` recusa caminhos, programas e `file:`, mas aceita qualquer outro esquema, e o link é
  aberto pelo shell. Quem consegue escrever o `config.json` escolhe qual programa registrado um clique em
  *Enviar* inicia, com o prompt nos seus argumentos. Precisa de um clique, diferente do `OnSessionComplete` (1.5).
- **Gravidade:** baixa (atacante do mesmo usuário). **Confiança:** certa.

### 1.17 Cada tarefa enviada ou copiada passa pela área de transferência
- **Onde:** [`TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs) linha 337
  (`TryCopy(prompt)` antes de abrir o link).
- **O quê:** o prompt, com a citação do que foi dito, é copiado a cada *Enviar*, mesmo quando o app abre. Com o
  histórico da área de transferência do Windows (ou a sincronização dele entre dispositivos) ligado, ele fica
  guardado lá.
- **Gravidade:** baixa. **Confiança:** certa quanto à cópia; provável quanto ao histórico.

## 2. Possíveis bugs

### 2.0 CI e release

| Onde | O quê | Gravidade | Confiança |
|---|---|---|---|
| `ci.yml` 6 + `auto-release.yml` 34–35 ✅ | Um commit só de documentação enviado enquanto a CI roda para um commit de código não roda CI nenhuma; quando a CI do commit de código termina, a `main` aponta para o commit de documentação, então o job da tag sai ("A newer commit is on main") e **o commit de código não vira release** até o próximo push de código | baixa–média | certa quanto à lógica |
| `release.yml` 98, 154 ✅ | Os passos de assinatura esperam até 24 h (`86400` s) por aprovação, mas um job hospedado pelo GitHub para depois de 6 h: uma aprovação lenta faz a release falhar depois que a tag já foi enviada | média quando a assinatura estiver ligada | provável |
| `release.yml` 22 | O comentário diz uma aprovação por release; há dois pedidos de assinatura (executáveis, depois o instalador) | baixa | certa |
| `release.yml` 30–32 | O checkout não tem `ref:`; no caminho `workflow_call` ele usa o commit do evento, que na prática bate com a tag | baixa | incerta |
| `ci.yml` 46–48 | `$LASTEXITCODE` só é conferido depois de `models list`, não depois de `--version` | baixa | certa |
| `ci.yml` | Os resultados de teste `.trx` são escritos, mas nunca enviados | informativo | certa |
| `release.yml` | Uma execução manual a partir de outro branch cria e publica uma tag nesse branch | informativo | certa |

### 2.0b Instalador

| Onde | O quê | Gravidade | Confiança |
|---|---|---|---|
| `earshot.nsi` 39–45 | `RUN_KEY`/`ENV_KEY` são "overridable so a test build never touches" (substituíveis para que um build de teste nunca toque) as entradas reais, mas o `build.ps1` nunca os substitui: o modo `-Test` mexe no PATH e no menu Iniciar reais (e os restaura) | baixa | certa |
| `earshot.nsi` 121–132 | Procura a palavra inglesa "stopped" na saída de `earshot stop`; se parar levar mais de 15 s, uma atualização silenciosa não reinicia o Earshot | baixa | certa |
| `earshot.nsi` 228 | `-like '$INSTDIR\...'`: um caminho de instalação com `'` quebra o comando, e `[`/`]` funcionam como curingas | baixa | certa |
| `earshot.nsi` 221–225 | Só o valor Run chamado `Earshot` é removido; um `EARSHOT_HOME` definido para o usuário todo deixa `Earshot.<hash>` para trás | baixa | certa |
| `earshot.nsi` 262 | `RMDir` não recursivo: arquivos que sobraram mantêm `%LOCALAPPDATA%\Earshot` | baixa | provável |
| `earshot.nsi` 96–116 | O instalador fala só inglês e português; o aplicativo também fala espanhol | baixa | certa |
| `HashedDownload.cs` 56 | Os downloads têm timeout infinito: um download travado fica pendurado até ser cancelado | baixa | certa |

### 2.1 A entrada de iniciar com o Windows de uma cópia não leva o seu `EARSHOT_HOME` ✅
- **Onde:** [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs).
- **O quê:** uma cópia com o seu próprio `EARSHOT_HOME` ganha uma entrada Run com um nome só dela (commit
  `ffd3ac5`), mas o comando é só `"<exe>" run --background`: no logon o processo começa sem `EARSHOT_HOME`,
  então roda contra a pasta de dados padrão (e encontra a trava do Earshot instalado).
- **Gravidade:** média (para cópias portáteis). **Confiança:** certa.

### 2.2 `PollSeconds = 60` faz cada tick parecer um sono ✅
- **Onde:** [`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) linhas 52, 506;
  [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) linha 109.
- **O quê:** um intervalo de 60 s ou mais entre ticks é tomado como suspensão/hibernação e encerra a reunião. O
  validador permite `Trigger.PollSeconds` até 60, em que o intervalo normal já é de 60 s.
- **Gravidade:** média (só com essa configuração). **Confiança:** certa quanto à aritmética, não executado.

### 2.3 Um reinício de captura que falha silencia uma faixa pelo resto da reunião
- **Onde:** [`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) linhas 397–417
  (`ScheduleRestart`).
- **O quê:** se o reinício atrasado lançar uma exceção (ainda sem dispositivo um segundo depois de desconectar),
  isso é registrado no log e nenhum novo reinício é agendado; o orçamento de 20 reinícios nunca é usado. Um
  microfone fixado ou o microfone do app de reunião não volta. O teste
  `A_restart_that_fails_counts_as_one_in_a_row` descreve uma nova tentativa que este caminho nunca produz. O
  `catch` também chama `DisposeCapture()` fora do lock `_sync`.
- **Gravidade:** média. **Confiança:** certa quanto ao caminho do código, não testado em hardware.

### 2.4 O timeout de 20 minutos do modelo local encerra o lote inteiro, em silêncio no gravador
- **Onde:** [`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) linha 30,
  [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) linha 132,
  `RecordingEngine.Queue.cs` linhas 201–203, `DetailsService.cs` linha 61, `DetailsCommands.cs` linha 232.
- **O quê:** o timeout do `HttpClient` lança `TaskCanceledException` (uma `OperationCanceledException`) embora
  ninguém tenha cancelado. Ela não é capturada por reunião, então o lote termina; a CLI imprime "Stopped.", o
  gravador a engole sem nenhuma linha de log, e o aplicativo se comporta como se o usuário tivesse cancelado.
- **Gravidade:** média. **Confiança:** certa quanto aos caminhos; chegar aos 20 minutos não foi medido.

### 2.5 Um `llama-server` que não consegue iniciar escapa da CLI e do aplicativo como erro não tratado
- **Onde:** `DetailsCommands.cs` linha 237, `DetailsService.cs` linha 65.
- **O quê:** `LlamaServer.StartAsync` lança `Win32Exception` (um teste confirma isso); o gravador a captura, a
  CLI e o aplicativo não a listam.
- **Gravidade:** baixa–média. **Confiança:** certa quanto às listas de `catch`.

### 2.6 Um arquivo `.txt` estranho pode quebrar a lista de reuniões e a pesquisa
- **Onde:** [`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs) linhas
  313–319, 233.
- **O quê:** `ParseExact` em `TryParseTextHeader` lança `FormatException` diante de um cabeçalho de texto
  parecido, com valores impossíveis, e `Entry` não a captura: List e Search falham para todos os chamadores
  (aplicativo, CLI, MCP).
- **Gravidade:** baixa. **Confiança:** certa.

### 2.7 `earshot search` pode quebrar com um emoji
- **Onde:** [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) linhas 245–249.
- **O quê:** `Highlight` normaliza um `char` UTF-16 por vez; diante de metade de um par substituto (surrogate
  pair), `Normalize` lança `ArgumentException`.
- **Gravidade:** média (qualquer emoji no resumo de um agente). **Confiança:** provável.

### 2.8 Uma sondagem pode fazer um novo gravador achar que já há um rodando
- **Onde:** [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) linhas 20–47.
- **O quê:** "está rodando?" abre por um instante um handle para `Local\Earshot.Run` (o aplicativo a cada
  600 ms, o `stop` a cada 250 ms). Um gravador que começa naquele instante vê `createdNew = false` e sai: ninguém
  grava. Mais provável logo depois de um reinício por atualização ou de `EngineClient.Restart()`.
- **Gravidade:** baixa. **Confiança:** provável (não reproduzido).

### 2.9 Sair da sessão ou desligar durante uma reunião provavelmente pula o encerramento limpo
- **Onde:** [`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs) linhas 36–50,
  [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) linhas 259–264.
- **O quê:** a Microsoft documenta que um processo que carrega `user32` não recebe `CTRL_LOGOFF_EVENT` /
  `CTRL_SHUTDOWN_EVENT` por `SetConsoleCtrlHandler`; o gravador carrega Windows Forms. Também não há tratamento
  de `WM_ENDSESSION`. A gravação é então resgatada pela recuperação de falhas e pelo reparo do cabeçalho WAV, não
  pelo encerramento de 4 segundos que o comentário promete.
- **Gravidade:** baixa–média. **Confiança:** provável (só documentação).

### 2.10 Esperas síncronas na thread de consulta
- **Onde:** `RecordingEngine.cs` linhas 475–484, 555–560, 569–580.
- **O quê:** `EndSessionAt` espera até 3 min e `EndSession` até 30 s pela passada ao vivo, na thread do loop de
  consulta. Nada é consultado enquanto isso: uma chamada que continua depois de o computador acordar começa a
  ser gravada atrasada, e o próximo tick pode até ver um "intervalo de sono".
- **Gravidade:** baixa–média. **Confiança:** certa quanto às esperas.

### 2.11 Casos de borda da configuração que lançam `NullReferenceException`
- **Onde:** [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs),
  `ConfigValidator.cs`, `ConfigReloader` (em `LiveConfig.cs`).
- **O quê:** `config set` com um valor vazio guarda `null` até para strings não anuláveis
  (`SpeakerLabelTemplate`, `Repository`), e o validador então lança uma exceção. Uma seção inteira definida como
  `null` no JSON faz o mesmo, e como `ConfigReloader.CheckNow` valida fora do seu `try`, a recarga ao vivo para
  em silêncio.
- **Gravidade:** baixa–média. **Confiança:** certa / provável.

### 2.12 O aplicativo pode continuar vivo, invisível, se as configurações não puderem ser lidas na inicialização
- **Onde:** [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) linhas 84, 198–202.
- **O quê:** `TryLoadSettings` só captura `InvalidOperationException`. Uma `IOException` vai para o handler
  global, que a marca como tratada; com `OnExplicitShutdown` e ainda sem janela, o processo pode continuar rodando
  e segurando o papel de janela única.
- **Gravidade:** média se acontecer. **Confiança:** incerta.

### 2.13 Os menores

| Onde | O quê | Confiança |
|---|---|---|
| `RecordingEngine.Queue.cs` 113–116 vs 81–83 | O hook `OnSessionComplete` começa antes de os detalhes da reunião serem escritos, então o `.details.json` pode ainda não existir | certa |
| `RecordingEngine.cs` 128–136 | `IsBusy` ignora a espera de 30 s antes de tentar de novo e o passo dos detalhes: um reinício por atualização pode interromper os detalhes, que nada retoma depois | certa |
| `RecordingEngine.cs` 597 | Um corte por sono sempre descarta uma sessão curta, também no modo Continuous (diferente do fim normal de um pedaço) | certa (pode ser intencional) |
| `RecordCommand.cs`, `RetryCommand.cs` 83–113 | `record` e o `retry` no lugar nunca rodam o hook nem escrevem detalhes | certa |
| `TrackWriter.cs` 99–106 | Só uma faixa que fica *para trás* do relógio é corrigida; um relógio de dispositivo mais rápido se adianta sem limite | certa |
| `MeetingAudioExporter.cs` 172–211 | As duas faixas são somadas sem margem (headroom): a mixagem MP3 pode saturar (clipping) | certa |
| `CompositeMicUsageSource` | O mesmo app da Store é `MSTeams` no registro e `ms-teams` nas sessões de áudio: os dois sobrevivem à união; uma entrada que só está no registro fica sem título | provável |
| `MeetingTitle.cs` 240–242 | Num navegador, qualquer aba cujo título contenha "Zoom" ou "Microsoft Teams" conta como aba de reunião | certa |
| `WavFile.cs` 22–40 | `RepairHeader` supõe que `data` é o último chunk | certa |
| `RetentionService.cs` 170–184 | Apaga qualquer pasta vazia dentro da pasta de transcrições (também as que o usuário criou); uma subpasta ilegível aborta a execução horária inteira | certa |
| `RetentionService.cs` 138 vs 93 | A idade de uma transcrição é a hora da última escrita; a de uma gravação é o seu fim: editar uma transcrição pode fazer o áudio dela expirar primeiro | certa |
| `TranscriptWriter.cs` 67, 252, 294 | A transcrição é escrita, e depois religada, com `File.WriteAllText`, não de forma atômica | certa |
| `McpServer.cs` 272–276 | O filtro do MCP ignora `Details.FromSummary`, que a CLI respeita | certa |
| `TranscriptFormat.cs` 88–89 | Valores YAML como `no`, `yes`, `on`, `null` não são postos entre aspas (o "problema da Noruega" para `language: no`) | certa |
| `TranscriptLibrary.cs` 131–155 | `ParseWhen` usa o deslocamento UTC de hoje para datas passadas: uma hora de diferença ao atravessar uma mudança de horário de verão | certa |
| `WhisperTranscriber.cs` 119, 301–306 | A chave do cache de pedaços diz "silero" mesmo quando o Silero falhou e o detector por energia rodou | certa |
| `VoicesCommands.cs` 77–81 | `voices add --transcript` exige os modelos de pessoas mesmo quando a reunião salvou a impressão de voz | certa |
| `VoiceTeacher.cs` 265 | Em transcrições em **texto**, uma linha de captura de tela é lida como uma pessoa chamada "Screenshot" | provável |
| `VoiceTeacher.cs` 109–132 | Aprender a partir de um clipe de áudio mantém os silêncios dele na impressão de voz | certa |
| `EchoFilter.cs` 29–32 | Uma resposta curta real idêntica ao que o outro lado diz ao mesmo tempo ("Sim.") é descartada como eco | certa |
| `DetailsGenerator.cs` 200–215 | Uma pasta de dados sem permissão de escrita é tratada como "modelo em uso" e tentada de novo a cada 2 s para sempre, sem log | certa |
| `DetailsGenerator.cs` 101–106 | O caminho por API não pega nenhum lock: o gravador e o aplicativo podem descrever a mesma reunião duas vezes (custo em dobro) | provável |
| `DetailsPrompt.cs` 258–261 | Nomes com menos de 3 letras ("Bo", "Li") nunca são mantidos em `people` | certa |
| `LlamaServer.cs` 257–262 | `FreePort` fecha a porta antes de o llama-server fazer o bind nela, sem nova tentativa | certa |
| `FrontWindow.cs` 66–84 | Se a thread que segura a janela não conseguir criar o seu mutex ou evento, `TryClaim` espera para sempre | certa (alcançabilidade desconhecida) |
| `ScreenshotHotkey.cs` 126 | `BeginInvoke` num invoker já descartado durante o encerramento vira uma exceção de task não observada | provável |
| `RecordingsCommands.cs` 79 | Ctrl+C durante `recordings export` mata o processo; um arquivo parcial pode fazer exportações futuras pularem aquela reunião | incerta |
| `ControlCommands.cs` 79–107 | `skip` lê o status e depois sinaliza: se a reunião mudou nesse meio-tempo, a nova é descartada | incerta |
| `UpdateCommand.cs` 45, 62 | A página da release e a tag vão para o markup do Spectre sem escape | certa |
| `StatusCommand.cs` 19 e outros | `store.Load()` chamado diretamente: um `config.json` quebrado é registrado como "Unhandled error" em vez de "✗" | certa |
| `VoicesCommands.cs` 121–125 | `voices remove <unknown>` imprime uma linha informativa, mas sai com 1 | certa |
| `ConfigCommands.cs` 29–36 | O assistente sai com 0 mesmo quando nada foi salvo | certa |
| `ConsoleWindow.cs` 21–30 | O QuickEdit é desligado para todos os comandos e nunca restaurado no shell do usuário | provável |
| `TrayIcon.cs` 398–412 | Os ícones feitos com `GetHicon` nunca são destruídos (vazamento limitado, ~11 ícones) | certa |
| `SpeakerDiarizer.cs` 43 | O dicionário estático de `SemaphoreSlim` por faixa nunca diminui num processo que roda por semanas | certa |
| `Log.cs` 60–74 | Dois processos acrescentando ao mesmo log diário podem perder uma linha (o lock é por processo) | provável |
| `Program.cs` 15 ✅ | `Log.Prune()` mantém 14 dias de logs, diga o que disser `Retention.Days` | certa |
| `UpdateService` | Um sufixo de pré-lançamento é ignorado ao comparar versões (a `0.2.0-beta.1` nunca recebe a oferta da `0.2.0`) | certa |
| `InstallResult.HashMismatch` | Nunca produzido (valor morto) | certa |
| `ModelMover.cs` 38–41 | O modelo de origem é apagado quando existe um arquivo do mesmo tamanho no destino, sem comparar o conteúdo (documentado) | certa |
| `HomeViewModel.cs` 162, `MainViewModel.cs` 216 | Varreduras de disco na thread da interface a cada consulta de 600 ms; podem engasgar em pastas de rede | provável |
| `ModelsViewModel.cs` 116 | `DownloadSpeakerModels` não captura `InvalidDataException` como os outros downloads | certa |
| `AiSections.cs` 150–177 | `CheckKey` não tem `catch`: um erro inesperado deixa o estado em "Checking" | provável |
| `Themes/Light.xaml` 11 | Texto de cabeçalho `#6B7280` sobre `#F4F5F7` dá cerca de 4,43:1, abaixo do WCAG AA 4,5:1 | certa (calculado) |
| `Common.cs` 148 | Os erros de validação (em inglês) aparecem depois de um prefixo traduzido no aplicativo em pt/es | certa |

## 3. Comentários e documentação que discordam do código

| Onde | Diz | O código faz |
|---|---|---|
| `EarshotOptions.cs` 241, 244 | `IgnoredApps`/`OnlyApps`: "substring match" (casamento por substring) | Casamento no início de palavra desde o commit `e4925b2` |
| `EarshotOptions.cs` 20–36 | Os detalhes vêm de "a language model that runs on this computer" (um modelo de linguagem que roda neste computador); "Nothing leaves the computer" (nada sai do computador) | É anterior a `Details.Provider`: a API de um provedor pode ser usada |
| `EarshotOptions.cs` 109 | `DeleteAudio` apaga o áudio de sessões "transcribed or failed" (transcritas ou que falharam) | Sessões que falharam são mantidas (commit `1faac82`); o README concorda com o código |
| `EarshotOptions.cs` 314 | O MP3 tem "about 20 MB per hour" (cerca de 20 MB por hora) | Cerca de 21 MB (README); 21,6 MB medidos |
| README, *The app and the command line* | O `app.json` fica "next to `config.json`" (ao lado do `config.json`) | `%LOCALAPPDATA%\Earshot` (`EarshotPaths.LocalDir`); o `config.json` fica em `%APPDATA%\Earshot` |
| README, tabela de configuração | — | `Audio.SystemDevice` existe, mas não está listado |
| README, `Trigger.GraceSeconds` | "Microphone silence before a session ends" (silêncio do microfone antes de uma sessão terminar) | O tempo em que o microfone fica **liberado** por todos os apps relevantes, não silêncio no áudio |
| README, *What it does for you* | "Back-to-back meetings become separate transcripts" (reuniões em sequência viram transcrições separadas) | Vale para apps diferentes; com o mesmo app e o microfone nunca livre por 20 s, é uma sessão só |
| README, exemplo de transcrição | — | Faltam as linhas `generator:` e `runtime:` que o código sempre escreve |
| README, *Handing a meeting to another tool* | "paths never need quoting" (os caminhos nunca precisam de aspas) | Vale quando o script lê as variáveis; `%EARSHOT_TRANSCRIPT%` na linha do cmd ainda precisa de aspas |
| `CudaRuntime.cs` 9–10, `Program.cs` 144, README | ~690 MB / ~600 MB / ~550 MB; "several times" / "twice" faster (várias vezes / duas vezes mais rápido) | 549.132.792 bytes; o README está certo |
| `RecordingEngine.cs` 209–211 | O worker "gets its own token" (recebe o seu próprio token) | Ele recebe o mesmo token (desde `3bd2d91`) |
| `EarshotPaths.cs` 18, 32 | `UpdatesDir`; `LocalDir` lista "updates" | Não usado: as atualizações são baixadas ao lado do exe como `.new` |
| `LiveConfig.cs` 18–26 | `Model.Runtimes` não está na lista de reinício obrigatório | O runtime é escolhido uma vez por processo: uma mudança só vale depois de reiniciar |
| `ApiKeyVault.cs` 16 | Chaves lidas só quando uma requisição é enviada | Veja o item 1.6 |
| `LlamaServer.cs` 92 | O ambiente esconde a chave dos outros programas | Processos do mesmo usuário podem ler o ambiente de outro processo |
| `TranscriptSegment.cs` 32 vs 40 | "less than joinGap" (menor que joinGap) | `<=` |
| `TaskDetector.cs` 200 (commit `94c0968`) | `MarkHere`: "the minute before it is read again" (o minuto anterior é lido de novo) | `MarkedWindow` é 90 s |
| `DetailsPrompt.cs` 28 vs `MeetingDetails.cs` 59 | Até 6 tags | `MaxTags` é 8 |
| `ApiCatalog.cs` 25 vs README | `gemini-3.5-flash-lite` US$ 0.01/hora | Formatado como `US$ 0.010` |
| `Common.cs` 28 | Status consultado "twice a second" (duas vezes por segundo) | A cada 600 ms |
| `ThemeService.cs` 145–150 | Reage a General/Color | Também a `VisualStyle` |
| `Themes/Dark.xaml`, `Light.xaml` | Valores de `E.Accent`, `E.AccentFill`, `E.OnAccent` | Sempre sobrescritos por `ThemeService.Apply`: editá-los não tem efeito |
| `LogMessageTests` | Marca de nível `[INF]` | A marca real é `[INFO]` |
| Commit `6bd4874` | O ícone e as capturas de tela "share one message loop thread" (compartilham uma thread de loop de mensagens) | Compartilham a classe `StaMessageLoop`, mas rodam em duas threads |

## 4. Lacunas de validação

- `Transcription.VoiceThreshold` não tem a faixa conferida: acima de 1, nenhuma voz é nomeada; em 0 ou abaixo,
  quase todo mundo é.
- `Output.MeLabel` e `OthersLabel` podem ficar vazios.
- Chaves desconhecidas no `config.json` (uma configuração escrita errado) são ignoradas sem aviso.
- `ConfigExampleTests` confere que cada configuração está no `config.example.json`, mas não o tipo nem o valor
  padrão dela.
- O template de nome de arquivo não protege contra nomes reservados do Windows (`CON`, `NUL`...) quando
  `{title}` aparece sozinho, e `{title:x}` com um título vazio pode deixar um separador pendurado.
- `LocalizationTests` só encontra chaves literais; chaves montadas em tempo de execução (`prefs.accent.*`,
  `details.tier.*`, `model.*`) não são conferidas (todas existem hoje).

## 5. Notas de projeto para quem for mudar o código

- **Ciclos de namespace dentro do Core.** `Audio`, `Diarization` e `Output` se referem a `Pipeline`;
  `Configuration` se refere a `Details`, `Platform` e `Detection`; `Transcription` e `Details` se referem um ao
  outro; `TaskDetection` se refere a `Pipeline` e `Output`, que se referem de volta a ela (`StatusSnapshot.Tasks`,
  `McpServer`), e `Configuration` e `Retention` também se referem a ela. Inofensivo num assembly só, mas isso impediria separar uma pasta num projeto próprio
  ([Índice de módulos](../03-modules/README.md#dependências-entre-módulos)).
- **Duas cópias de "como iniciar o gravador".** `EngineClient.Start` (aplicativo) e `BackgroundMode` (CLI)
  montam `run --background` com `CreateNoWindow` e `EARSHOT_BACKGROUND=1`; precisam ser mantidos em sincronia à
  mão.
- **O handle do job object nunca é fechado, de propósito** (`ChildProcessJob.cs` linha 55): qualquer processo
  filho adicionado a ele no futuro também morre quando o Earshot sai.
- **Preços fixos no código** para os provedores de IA existem em `ApiCatalog.cs` e de novo no README; eles vão
  se desatualizar.
- **A pesquisa lê todas as transcrições a cada consulta.** Tudo bem para 30 dias de reuniões; lento com
  `Retention.Days = 0` e anos de transcrições (sem índice).
- **`DualTrackRecorder` não tem teste unitário.** O comportamento dele foi conferido à mão, como dizem as
  mensagens de commit. É a classe com mais lógica dependente de hardware.
- **Os testes usam o Gerenciador de Credenciais real do desenvolvedor** (com prefixos únicos, limpos depois):
  uma execução de testes interrompida pode deixar entradas para trás. Os testes de arquivos de tarefas também
  compartilham o mutex `Local\Earshot.Tasks` do Earshot instalado (eles rodam sem `EARSHOT_HOME`); escrevem só em
  pastas temporárias, então no pior caso um dos lados espera.
- **Nomes nos exemplos.** Os testes, o comentário de documentação de `Vocabulary` e a ajuda da CLI usam nomes
  como *Braskem*, *Eduardo* ou *Bruna*. Se algum deles veio de reuniões reais, nomes fictícios seriam mais
  seguros.
- **As listas de acesso à rede da documentação estão incompletas.** `SECURITY.md` e `CONTRIBUTING.md` deixam de
  fora os provedores de IA, o download do runtime CUDA e o llama.cpp; a tabela de pastas do `CONTRIBUTING.md`
  não tem `src/Earshot.App` nem `tests/Earshot.App.Tests`.
- **`NETSDK1244`** é suprimido no projeto da CLI, mas não no projeto do aplicativo, embora os dois usem
  `IncludeAllContentForSelfExtract`.
- **O alcance dos eventos nomeados dentro da sessão.** Qualquer processo na sessão do usuário pode sinalizar
  Stop, Skip (que apaga a reunião atual), Retry ou Pause, ou segurar o nome da trava primeiro. Isso é inerente aos
  objetos nomeados do kernel em `Local\` ([Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md)).
- **Código morto:** `DetailsGenerator.ModelName`/`Device`, `LlamaServer.Device` e a interpretação de log dele,
  `InstallResult.HashMismatch`, o ramo "invalid hotkey" de
  `ScreenshotHotkey` (o validador já o recusa).

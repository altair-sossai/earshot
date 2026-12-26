# Glossário

[← A vida de uma reunião](03-life-of-a-meeting.md) · [Visão geral](01-what-earshot-does.md) · [Início](../README.md) · Próximo: [Áudio digital →](../02-fundamentals/01-digital-audio.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Cada termo usado nesta wiki, com uma definição de uma linha e onde ler mais. Os números nas definições são os
padrões encontrados no código. Os termos estão agrupados por assunto e ordenados alfabeticamente dentro de cada
grupo pelo nome em inglês (que é o que aparece no código), com a tradução entre parênteses quando ajuda; use a
pesquisa do navegador (`Ctrl+F`) para encontrar um.

- [As palavras do próprio Earshot](#as-palavras-do-próprio-earshot)
- [Áudio](#áudio)
- [Reconhecimento de fala e IA](#reconhecimento-de-fala-e-ia)
- [Windows e .NET](#windows-e-net)
- [Interface do usuário](#interface-do-usuário)
- [Build, release e segurança](#build-release-e-segurança)

---

## As palavras do próprio Earshot

| Termo | Definição | Leia mais |
|---|---|---|
| **After-update** | O argumento `--after-update <pid>` que uma versão recém-instalada recebe, para esperar o processo antigo sair e apagar o `earshot.exe.old`. | [Atualizações](../03-modules/core-updates.md) |
| **App** (o aplicativo do Earshot) | `earshot-app.exe`, a janela WPF por cima do gravador; ele nunca grava sozinho. | [App: shell e serviços](../03-modules/app-shell-and-services.md) |
| **Attempts** (tentativas) | Quantas vezes a transcrição de uma sessão foi iniciada (`SessionInfo.Attempts`), salvo antes de cada tentativa; ao chegar a 3 (`SessionStore.MaxAttempts`), ela é marcada como *Failed*. | [A vida de uma reunião › Recuperação de crashes](03-life-of-a-meeting.md#recuperação-de-crashes) |
| **Background mode** (modo em segundo plano) | `earshot run --background` com `EARSHOT_BACKGROUND=1`: o gravador sem janela, com um ícone perto do relógio. | [Arquitetura › Modelo de processos](02-architecture.md#modelo-de-processos) |
| **Busy** (ocupado) | `RecordingEngine.IsBusy`: uma reunião está sendo gravada, ou há reuniões esperando ou passando por transcrição. As atualizações esperam enquanto está ocupado. | [Pipeline](../03-modules/core-pipeline.md) |
| **Chunk** (pedaço, contínuo) | Um pedaço de uma gravação no modo `Continuous`, com `Trigger.ChunkMinutes` (15) de duração. | [A vida de uma reunião › Modo contínuo](03-life-of-a-meeting.md#modo-contínuo) |
| **Chunk** (pedaço de fala) | Um trecho de fala de no máximo 28 s, encontrado pelo VAD e enviado ao Whisper de uma vez; o texto dele fica em cache em `*.chunks.json`. | [Transcrição](../03-modules/core-transcription.md) |
| **Chunk cache** (cache de pedaços) | `ChunkCache`, `me.wav.chunks.json`: o texto de cada pedaço de fala já transcrito, reaproveitado só quando início, fim e configurações batem exatamente. | [Transcrição](../03-modules/core-transcription.md) |
| **Companion** (companheiro da reunião) | Um `IMeetingCompanion` definido como `RecordingEngine.Companion`: acompanha cada reunião ao lado do motor (define o ritmo ao vivo, recebe cada passada ao vivo, o fim, a transcrição); o motor nunca espera por ele e só registra no log o que ele lança. A detecção de tarefas é o único que existe. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Continuous mode** (modo contínuo) | `Trigger.Mode = Continuous`: grava o tempo todo, em pedaços, sem detecção. | [Pipeline](../03-modules/core-pipeline.md) |
| **Controller** (controlador) | Qualquer processo que manda um sinal ao gravador (`earshot stop/pause/skip/retry`, o aplicativo, o ícone perto do relógio). | [Arquitetura › Um gravador](02-architecture.md#um-gravador-muitos-controladores) |
| **Crash-loop guard** (proteção contra loop de crashes) | A regra que marca uma sessão como *Failed* depois que o Earshot morreu 3 vezes enquanto a transcrevia, em vez de tentá-la de novo a cada inicialização. | [A vida de uma reunião › Recuperação de crashes](03-life-of-a-meeting.md#recuperação-de-crashes) |
| **Dashboard** (painel) | O status ao vivo num terminal (`earshot`), redesenhado duas vezes por segundo a partir do `status.json`. | [CLI: Program e comandos](../03-modules/cli-program-and-commands.md) |
| **Details** (detalhes da reunião) | O assunto, as tags, as pessoas e o resumo de uma reunião, em `<name>.details.json` ou no front matter de `<name>.summary.md`. | [Detalhes da reunião](../03-modules/core-details.md) |
| **Discard / skip** (descartar / pular) | *Don't record this meeting*: para de gravar a reunião atual e a apaga (`RecordingEngine.DiscardCurrent`). | [A vida de uma reunião › Descarte](03-life-of-a-meeting.md#descarte-dont-record-this-meeting) |
| **Done** (pronta) | Status da sessão depois que a transcrição dela (ou o áudio, no modo só gravação) foi escrita. | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine** (motor) | `RecordingEngine`, o loop sempre ligado dentro do gravador: detecção, sessões, fila. | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine state** (estado do motor) | `Starting`, `Listening`, `Recording`, `Paused`, `Stopped` (`EngineState`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Failed** (falhou) | Status da sessão depois que todas as tentativas falharam; o áudio dela é mantido até `earshot retry` ou `--discard`. | [Pipeline](../03-modules/core-pipeline.md) |
| **Fast margin** (margem rápida) | `TaskDetection.FastMargin` (ligada): com a detecção de tarefas, as passadas ao vivo deixam de lado só os últimos 3 s das faixas (`TaskDetector.FastMargin`) em vez de 30 s. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Front window** (janela da frente) | O papel de "janela única do Earshot", compartilhado pelo aplicativo e pelo painel (`FrontWindow`, mutex `Local\Earshot.Dashboard`). | [Arquitetura › Uma janela por vez](02-architecture.md#uma-janela-por-vez-frontwindow) |
| **Grace** (tolerância) | `Trigger.GraceSeconds` (20): quanto tempo o microfone precisa ficar livre antes de uma sessão terminar, para que silenciar o microfone ou trocar de dispositivo não divida uma reunião. | [Detecção](../03-modules/core-detection.md) |
| **Hook** | `Output.OnSessionComplete`: um comando executado pelo `cmd.exe` depois de cada reunião, com variáveis de ambiente `EARSHOT_*`. | [A vida de uma reunião › O hook](03-life-of-a-meeting.md#o-hook-onsessioncomplete) |
| **Ignored apps / only apps** (apps ignorados / só estes apps) | `Trigger.IgnoredApps` / `Trigger.OnlyApps`: apps que nunca iniciam / os únicos que iniciam uma sessão, casados no início de uma palavra. | [Detecção](../03-modules/core-detection.md) |
| **Instance name** (nome de instância) | Um nome com um sufixo derivado de `EARSHOT_HOME` (`EarshotPaths.InstanceName`), para que uma cópia portátil tenha as suas próprias travas, entrada de inicialização e cofre de chaves. | [Arquitetura › Pastas de dados](02-architecture.md#pastas-de-dados-e-modo-portátil) |
| **Known voice** (voz conhecida) | Uma pessoa ensinada com `earshot voices add`, guardada como impressões de voz em `voices.json`. | [Diarização](../03-modules/core-diarization.md) |
| **Label** (rótulo) | O nome de quem fala numa linha da transcrição: `Me`, `Others`, `Speaker N`, ou um nome conhecido (`Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate`). | [Saída](../03-modules/core-output.md) |
| **Launcher** (lançador) | O `earshot.exe run --background` de vida curta iniciado no logon, que só inicia o gravador invisível e sai. | [A vida de uma reunião › Logon](03-life-of-a-meeting.md#1-logon-o-gravador-começa) |
| **Listening** (aguardando) | Estado do motor enquanto espera um app usar o microfone. | [Pipeline](../03-modules/core-pipeline.md) |
| **Live margin** (margem ao vivo) | Os últimos 30 s de uma faixa ainda sendo gravada, deixados de lado pela transcrição e pela diarização ao vivo (`PcmTrackReader.LiveMargin`); 3 s com a margem rápida da detecção de tarefas. | [Transcrição](../03-modules/core-transcription.md) |
| **Live pace** (ritmo ao vivo) | `LivePace(Interval, FirstPass, Margin)`: com que frequência um companheiro quer a reunião transcrita enquanto é gravada; a detecção de tarefas pede 15 s, 15 s, 3 s. `null` mantém o ritmo do próprio motor. | [A vida de uma reunião › Detecção de tarefas](03-life-of-a-meeting.md#detecção-de-tarefas-opcional) |
| **Live pass / live transcription** (passada ao vivo / transcrição ao vivo) | A cada 2 min de reunião (`LivePassInterval`), transcrever e diarizar o que foi gravado até ali (`LiveTranscription`); a cada 15 s com a detecção de tarefas ligada (a diarização continua a cada 2 min). | [A vida de uma reunião › Transcrição ao vivo](03-life-of-a-meeting.md#transcrição-ao-vivo) |
| **Live transcript** (transcrição ao vivo parcial) | O que uma passada ao vivo já transcreveu, as duas faixas juntas (`LiveTranscript`); a detecção de tarefas a escreve como `live.md` na pasta da gravação, para a ferramenta MCP `live_transcript`. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Marked task** (tarefa marcada) | Um cartão acrescentado pelo atalho `Shift+Win+K` (`TaskDetection.Hotkey`, `TaskDetector.MarkHere`): "há uma tarefa aqui"; a verificação seguinte relê os 90 s antes dele (`DetectedTask.Marked`). | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Me / Others** | As duas faixas e os seus rótulos padrão: o seu microfone e o som do computador. | [Áudio](../03-modules/core-audio.md) |
| **Meeting title** (título da reunião) | O nome da reunião lido dos títulos das janelas do app de reunião (`MeetingTitle`, `MeetingTitleSampler`). | [Detecção](../03-modules/core-detection.md) |
| **MicActivity mode** (modo MicActivity) | `Trigger.Mode = MicActivity` (padrão): uma sessão começa quando um app relevante captura de um microfone. | [Detecção](../03-modules/core-detection.md) |
| **Min session** (sessão mínima) | `Trigger.MinSessionSeconds` (60): sessões mais curtas e sem capturas de tela são apagadas. | [Pipeline](../03-modules/core-pipeline.md) |
| **Pause** (pausa) | Nenhuma reunião é gravada até uma certa hora (`pause.json`, `PauseState`); sobrevive a reinícios. | [A vida de uma reunião › Pausa](03-life-of-a-meeting.md#pausa) |
| **Pending** (pendente) | Status da sessão: gravada, esperando na fila (também depois de um desligamento ou de uma tentativa que falhou). | [Pipeline](../03-modules/core-pipeline.md) |
| **Portable mode** (modo portátil) | Rodar com `EARSHOT_HOME` definido: todos os dados numa pasta só, travas separadas. | [Variáveis de ambiente](../08-concepts/environment-variables.md) |
| **Queue** (fila de transcrição) | O `Channel<SessionInfo>` das reuniões terminadas, transcritas uma por vez pelo worker. | [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md) |
| **Record only** (só gravação) | `Transcription.Enabled = false`: as sessões são gravadas e o áudio delas salvo, nunca transcrito. | [A vida de uma reunião › A transcrição está desligada](03-life-of-a-meeting.md#a-transcrição-está-desligada) |
| **Recorder** (gravador) | O único processo que grava: `earshot run --background` (ou `--foreground`), dono de `Local\Earshot.Run`. | [Arquitetura › Um gravador](02-architecture.md#um-gravador-muitos-controladores) |
| **Recording** (gravando) | Estado do motor, e status da sessão, enquanto o áudio está sendo capturado. | [Pipeline](../03-modules/core-pipeline.md) |
| **Restart budget** (orçamento de reinícios) | `RestartBudget`: uma captura perdida pode reiniciar 20 vezes seguidas; um minuto de captura estável zera a contagem. | [Áudio](../03-modules/core-audio.md) |
| **Restart-only setting** (configuração que exige reinício) | Uma configuração sobre a qual os loops em execução são construídos (`Trigger.Mode`, `PollSeconds`, `ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`); aplicada na próxima inicialização. | [Configuração](../03-modules/core-configuration.md) |
| **Retention** (retenção) | Apagar gravações e MP3 mais antigos que `Retention.Days` (30), de hora em hora, e também as transcrições quando `DeleteTranscripts` está ligado (desligado numa instalação nova); nunca sessões não transcritas. As listas de tarefas também vão embora depois de `TaskDetection.KeepDays` (30). | [Retenção](../03-modules/core-retention.md) |
| **Send target** (destino de envio) | Um botão de cada cartão de tarefa: `codex`, `claude` ou o nome de uma ferramenta do usuário (`TaskDetection.Tools`); `TaskDetectionOptions.SendTargets()` os lista, o principal (`Target`) primeiro. Um clique o abre com o prompt escrito, nunca enviado. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Session** (sessão) | Uma gravação: uma pasta em `Output.AudioDir` com o `session.json` e as suas faixas (`SessionInfo`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Session id** (id da sessão) | `yyyyMMdd-HHmmss-<app>` (mais `-2`, `-3`... em caso de conflito): o nome da pasta da sessão. | [Pipeline](../03-modules/core-pipeline.md) |
| **Shared clock** (relógio compartilhado) | O único `Stopwatch` que as duas faixas seguem, para que o mesmo horário seja o mesmo instante em `me.wav`, `others.wav` e na transcrição. | [Áudio](../03-modules/core-audio.md) |
| **Skill** (skill para agentes) | `analyze-meeting`, um `SKILL.md` que ensina agentes de programação a transformar uma transcrição em tarefas; instalada por `earshot skill install` ou `earshot connect`. | [Skill para agentes](../03-modules/agent-skill.md) |
| **Sleep gap** (intervalo de sono) | Dois ticks do motor com mais de 60 s entre eles (`SleepGapThreshold`): o computador dormiu, então a reunião termina onde o intervalo começou. | [A vida de uma reunião › Suspensão](03-life-of-a-meeting.md#suspensão-e-hibernação) |
| **Stale status** (status vencido) | Um `status.json` com mais de 5 s (`StatusSnapshot.StaleAfter`): tratado como "não está rodando". | [Arquitetura › O status](02-architecture.md#o-status-statusjson) |
| **Start delay** (atraso para começar) | `Trigger.StartSeconds` (0): um app precisa segurar o microfone por esse tempo antes de uma sessão começar. | [Detecção](../03-modules/core-detection.md) |
| **Status snapshot** | `StatusSnapshot`: o que o gravador está fazendo, escrito no `status.json` a cada segundo; só metadados. | [Pipeline](../03-modules/core-pipeline.md) |
| **Summary** (resumo, `.summary.md`) | O resumo legível que um agente de IA escreve ao lado de uma transcrição; o Earshot nunca o escreve, mas lê o front matter dele. | [Saída](../03-modules/core-output.md) |
| **Switched** (trocou) | Evento do rastreador: o app que iniciou a sessão soltou o microfone enquanto outro app o segura: encerra esta reunião, inicia uma nova. | [Detecção](../03-modules/core-detection.md) |
| **Task** (tarefa detectada) | Algo que alguém pediu ou assumiu numa reunião, encontrado pelo modelo de linguagem (`DetectedTask`): título, descrição, citação, quem pediu, hora, pasta do projeto, perguntas; estado `New`, `Sent` ou `Dismissed`. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Task detection** (detecção de tarefas) | Recurso opcional, desligado por padrão (`TaskDetection.Enabled`): enquanto uma reunião é gravada, um modelo de linguagem lê as falas recém-ditas e transforma tarefas em cartões; o usuário entrega uma ao app do Codex ou do Claude com um clique. | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Task file** (lista de tarefas) | O `TaskFile` de uma reunião: `tasks.json` na pasta da gravação enquanto ela acontece, depois `<name>.tasks.json` ao lado da transcrição; alterado só por meio do `TaskStore` (mutex nomeado `Local\Earshot.Tasks`, escritas atômicas). | [Detecção de tarefas](../03-modules/core-task-detection.md) |
| **Tick** | Uma iteração do loop do motor (a cada `Trigger.PollSeconds`, 2 s; a cada 1 s no modo contínuo). | [Pipeline](../03-modules/core-pipeline.md) |
| **Track** (faixa) | Um arquivo de áudio de uma sessão: `me.wav` (Me) ou `others.wav` (Others) (`SessionTrack`, `TrackKind`). | [Áudio](../03-modules/core-audio.md) |
| **Transcribing** (transcrevendo) | Status da sessão enquanto a transcrição dela roda; o `TranscribingSession` do motor enquanto isso acontece. | [Pipeline](../03-modules/core-pipeline.md) |
| **Transcript** (transcrição) | O arquivo `.md` (ou `.txt`) com cabeçalho YAML e linhas com marcação de tempo, marcado com `generator: Earshot`. | [Saída](../03-modules/core-output.md) |
| **Transcript audio** (áudio da transcrição) | O `.mp3` (ou `.wav`) salvo ao lado de uma transcrição (`Output.TranscriptAudio`: `Meeting`, `Me`, `Others`). | [Saída](../03-modules/core-output.md) |
| **Tray** (ícone perto do relógio) | O ícone da área de notificação do gravador (`TrayIcon`): marcas, balões, menu. | [CLI: segundo plano e ícone](../03-modules/cli-background-and-tray.md) |
| **Vocabulary** (vocabulário) | `Transcription.Vocabulary`: nomes e termos que o Whisper deve escrever exatamente, enviados no prompt dele. | [Transcrição](../03-modules/core-transcription.md) |
| **Voice print** (impressão de voz) | Um embedding de quem fala: um vetor de números que descreve uma voz, salvo em `voices.json` ou `*.voices.json`. | [Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Window** (janela de diarização) | Um trecho de `Transcription.DiarizationWindowMinutes` (10) diarizado sozinho, guardado em cache em `*.diarization.json` e depois unido aos outros pelas impressões de voz. | [Diarização](../03-modules/core-diarization.md) |
| **Window** (janela do VAD) | Os pedaços de 5 minutos em que uma faixa é varrida à procura de fala (`WhisperTranscriber.VadWindow`). | [Transcrição](../03-modules/core-transcription.md) |
| **Worker** | A única tarefa consumidora da fila de transcrição (`WorkerLoopAsync`). | [Pipeline](../03-modules/core-pipeline.md) |

## Áudio

| Termo | Definição | Leia mais |
|---|---|---|
| **Audio endpoint** (endpoint de áudio) | Um dispositivo como o Windows o vê (um microfone, um par de alto-falantes), com um id (`MMDevice.ID`). | [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md) |
| **Audio session** (sessão de áudio) | O fluxo de um app num endpoint; uma sessão de captura *ativa* quer dizer "este processo grava deste microfone agora". | [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md) |
| **Bit depth** (profundidade de bits) | Bits por amostra; o Earshot escreve inteiros de 16 bits. | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **Bitrate** (taxa de bits) | Bits por segundo de áudio comprimido; o MP3 do Earshot é de 48 kbps, mono. | [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md) |
| **Channel** (canal de áudio) | Um sinal dentro de um fluxo (esquerdo, direito...); o Earshot mistura tudo em mono (1 canal). | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **Decibel (dB)** (decibel) | Uma escala logarítmica para razões de intensidade sonora. | [RMS e decibéis](../08-concepts/rms-and-decibels.md) |
| **Default device roles** (papéis de dispositivo padrão) | O Windows mantém um padrão por papel: o Earshot segue a saída *Multimedia* (a não ser que `Audio.FollowAppOutput` lhe dê a do app de reunião) e, enquanto o microfone do app de reunião é desconhecido, o microfone *Communications*. | [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Level** (nível, medidor) | Quão alta uma faixa está agora (`MicLevel`, `SystemLevel`), mostrado nos dois medidores. | [RMS e decibéis](../08-concepts/rms-and-decibels.md) |
| **Loopback capture** (captura de loopback) | Gravar o que um dispositivo de saída toca (`WasapiLoopbackCapture`): é como o Earshot ouve os outros participantes. | [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Media Foundation** | O framework de mídia do Windows; o Earshot usa o codificador MP3 dele (`MediaFoundationEncoder`). | [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md) |
| **Mono** | Um canal; as duas faixas são mono. | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **MP3** | Um formato de áudio comprimido com perdas; o áudio da reunião ao lado da sua transcrição (cerca de 21 MB/hora). | [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md) |
| **NAudio** | A biblioteca de áudio .NET que o Earshot usa para captura WASAPI, arquivos WAV, reamostragem e MP3. | [Áudio](../03-modules/core-audio.md) |
| **Pad to clock** (preencher até o relógio) | Escrever silêncio para que o tamanho de uma faixa acompanhe o relógio compartilhado (o loopback fica em silêncio enquanto nada toca). | [Áudio](../03-modules/core-audio.md) |
| **PCM** | Pulse-code modulation (modulação por código de pulso): áudio como uma simples lista de números (amostras). | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **Resampling** (reamostragem) | Converter áudio de uma taxa de amostragem para outra (48 kHz → 16 kHz para o Whisper; 16 → 32 kHz para o MP3). | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **RIFF header** (cabeçalho RIFF) | O início de um arquivo WAV, com o formato e os tamanhos; consertado por `WavFile.RepairHeader` depois de um crash. | [Formato de arquivo WAV](../08-concepts/wav-file-format.md) |
| **RMS** | Root mean square (raiz da média dos quadrados): uma medida da energia de um sinal. | [RMS e decibéis](../08-concepts/rms-and-decibels.md) |
| **Sample rate** (taxa de amostragem) | Amostras por segundo; as faixas do Earshot têm 16.000 Hz (16 kHz). | [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) |
| **WASAPI** | Windows Audio Session API, a interface de áudio de baixo nível com que o Earshot captura. | [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **WAV** | O formato de arquivo de áudio não comprimido de `me.wav` e `others.wav`. | [Formato de arquivo WAV](../08-concepts/wav-file-format.md) |

## Reconhecimento de fala e IA

| Termo | Definição | Leia mais |
|---|---|---|
| **AI provider** (provedor de IA) | Anthropic, OpenAI ou Google, cuja API pode escrever os detalhes das reuniões (`Details.Provider`) e detectar tarefas (`TaskDetection.Provider`) com a sua própria chave. | [Modelos de linguagem](../02-fundamentals/05-language-models-local-and-api.md) |
| **API key** (chave de API) | O segredo que autoriza as requisições a um provedor; guardado no Gerenciador de Credenciais do Windows. | [Gerenciador de Credenciais](../08-concepts/credential-manager.md) |
| **Beam search** | Decodificação que mantém vários textos candidatos; `Transcription.BeamSize` 1 = gulosa (o padrão, mais rápida, não pior nos testes). | [Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Clustering** (agrupamento) | Agrupar impressões de voz de modo que cada grupo seja uma pessoa que fala. | [Clustering](../08-concepts/clustering.md) |
| **Context size** (tamanho do contexto) | Quantos tokens um modelo de linguagem vê de uma vez; 24.576 para os detalhes das reuniões (`DetailsGenerator.ContextSize`). | [Modelos de linguagem grandes](../08-concepts/large-language-models.md) |
| **Cosine similarity** (similaridade de cosseno) | O quanto dois vetores apontam para o mesmo lado (1 = mesma direção); compara impressões de voz. | [Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **CUDA** | A plataforma de computação em GPU da NVIDIA; um runtime opcional do Whisper (`earshot gpu install`). | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Diarization** (diarização) | Descobrir *quem falou quando* numa gravação, sem saber quem são as pessoas. | [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md) |
| **Diarization threshold** (limiar da diarização) | `Transcription.DiarizationThreshold` (0,5): maior = menos pessoas. | [Diarização](../03-modules/core-diarization.md) |
| **Echo** (eco) | A voz dos outros, saindo dos seus alto-falantes, captada de novo pelo seu microfone; removida pelo `EchoFilter`. | [Alucinações e eco](../08-concepts/hallucinations-and-echo.md) |
| **Embedding** | Um vetor de números que representa algo (aqui, uma voz) de modo que coisas parecidas fiquem próximas. | [Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Energy detector** (detector por energia) | `EnergySpeechDetector`, o VAD reserva baseado em volume, usado quando o modelo Silero está faltando. | [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md) |
| **Flash attention** | Um jeito mais rápido de calcular a atenção na GPU, com o mesmo texto (`Model.FlashAttention`). | [Inferência de redes neurais](../08-concepts/neural-network-inference.md) |
| **ggml** | A biblioteca de tensores por baixo do whisper.cpp e do llama.cpp, e o seu formato de arquivo de modelo (`ggml-*.bin`). | [Quantização de modelos](../08-concepts/model-quantization.md) |
| **GGUF** | O formato de arquivo de modelo do llama.cpp (`*.gguf`). | [Quantização de modelos](../08-concepts/model-quantization.md) |
| **Greedy decoding** (decodificação gulosa) | Escolher o próximo token mais provável a cada vez (beam size 1). | [Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Hallucination** (alucinação) | Texto que o Whisper "ouve" no silêncio ou no ruído (créditos de legenda, encerramentos de vídeo); descartado pelo `HallucinationFilter`. | [Alucinações e eco](../08-concepts/hallucinations-and-echo.md) |
| **IChatClient** | A interface do Microsoft.Extensions.AI que o Earshot usa para os SDKs dos três provedores. | [Detalhes da reunião](../03-modules/core-details.md) |
| **Inference** (inferência) | Rodar um modelo treinado sobre uma entrada nova. | [Inferência de redes neurais](../08-concepts/neural-network-inference.md) |
| **Initial prompt** (prompt inicial) | Texto dado ao Whisper antes do áudio (`Transcription.InitialPrompt`, mais o vocabulário) para orientar a grafia e o estilo. | [Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Language model (LLM)** (modelo de linguagem) | Um modelo que continua um texto; escreve os detalhes das reuniões. | [Modelos de linguagem grandes](../08-concepts/large-language-models.md) |
| **llama.cpp / llama-server** | O motor de LLM local e o seu servidor HTTP, rodado como processo filho para os detalhes das reuniões. | [Detalhes da reunião](../03-modules/core-details.md) |
| **Log-mel spectrogram** (espectrograma log-mel) | A imagem do som (frequência ao longo do tempo, na escala mel) que o Whisper realmente lê. | [Espectrograma e escala mel](../08-concepts/spectrogram-and-mel.md) |
| **MCP** | Model Context Protocol: JSON-RPC por stdio que permite a agentes de IA chamar `search_meetings`, `list_meetings`, `read_meeting`, `recording_status` (`earshot mcp`), e com a detecção de tarefas ligada `live_transcript`, `list_tasks`, `get_task`. | [JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md) |
| **Model catalog** (catálogo de modelos) | Os modelos Whisper que o Earshot conhece (`ModelCatalog`); padrão `large-v3-q5_0`. | [Transcrição](../03-modules/core-transcription.md) |
| **ONNX** | Um formato portátil de arquivo de rede neural; os modelos de diarização são `.onnx`, rodados pelo sherpa-onnx. | [Inferência de redes neurais](../08-concepts/neural-network-inference.md) |
| **pyannote segmentation** (segmentação pyannote) | O modelo neural que encontra onde a pessoa que fala muda (`pyannote-segmentation-3-0.onnx`). | [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md) |
| **Quantization** (quantização) | Guardar os pesos de um modelo com menos bits (`q5_0` = 5 bits) para deixar os modelos menores e mais rápidos. | [Quantização de modelos](../08-concepts/model-quantization.md) |
| **Runtime** (runtime do Whisper) | A biblioteca nativa sobre a qual o Whisper roda: `Cuda`, `Vulkan` ou `Cpu`, tentados na ordem de `Model.Runtimes`. | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Segment** (segmento) | Um pedaço de transcrição com início, fim, pessoa que fala e texto (`TranscriptSegment`). | [Transcrição](../03-modules/core-transcription.md) |
| **sherpa-onnx** | A biblioteca que roda os modelos de diarização e de impressão de voz na CPU. | [Diarização](../03-modules/core-diarization.md) |
| **Silero VAD** | Um pequeno detector neural de atividade de voz (`ggml-silero-v6.2.0.bin`). | [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md) |
| **Speaker turn** (turno de fala) | Um trecho de áudio atribuído a uma pessoa anônima (`SpeakerTurn`). | [Diarização](../03-modules/core-diarization.md) |
| **Token** | A unidade que um modelo de linguagem lê e escreve (um pedaço de palavra). | [Modelos de linguagem grandes](../08-concepts/large-language-models.md) |
| **VAD** | Voice activity detection (detecção de atividade de voz): encontrar onde há fala, para que o silêncio não seja enviado ao Whisper. | [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md) |
| **Voice threshold** (limiar de voz) | `Transcription.VoiceThreshold` (0,95): o quanto uma voz precisa se parecer com uma conhecida para receber o nome dela. | [Diarização](../03-modules/core-diarization.md) |
| **Vulkan** | Uma API de GPU de vários fabricantes; o runtime de GPU padrão do Whisper. | [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **WeSpeaker** | O modelo de embeddings de quem fala (`wespeaker_en_voxceleb_resnet34.onnx`) que produz as impressões de voz. | [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md) |
| **Whisper** | O modelo aberto de reconhecimento de fala da OpenAI, rodado pelo whisper.cpp. | [Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **whisper.cpp / Whisper.net** | A implementação em C/C++ do Whisper, e o wrapper .NET que o Earshot chama. | [Transcrição](../03-modules/core-transcription.md) |

## Windows e .NET

| Termo | Definição | Leia mais |
|---|---|---|
| **async / await** | Sintaxe do C# para escrever código que espera (por E/S, por um atraso) sem bloquear uma thread. | [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md) |
| **Atomic write** (escrita atômica) | Escrever num arquivo temporário e depois movê-lo por cima do real, para que os leitores nunca vejam meio arquivo (`SafeFile.WriteAllTextAtomic`). | [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md) |
| **Auto-reset event** (evento de reset automático) | Um evento nomeado que libera um esperador por `Set()` e se reseta sozinho; os sinais Stop/Retry/Pause/Skip do Earshot. | [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md) |
| **CancellationToken** | Um objeto do .NET passado a um trabalho para que se possa pedir que ele pare; o `CancellationTokenSource` é o lado que pede. | [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md) |
| **Channel** (`System.Threading.Channels`) | Uma fila assíncrona segura entre threads; a fila de transcrição. | [Fila produtor-consumidor](../08-concepts/producer-consumer-queue.md) |
| **Child process** (processo filho) | Um processo iniciado por outro (`llama-server.exe`, `cmd.exe` para o hook, o gravador). | [Processo e thread](../08-concepts/process-and-thread.md) |
| **COM** | O modelo de componentes do Windows; o WASAPI e o enumerador de dispositivos são interfaces COM. | [Interop COM](../08-concepts/com-interop.md) |
| **Console control handler** (handler de controle do console) | Um callback que o Windows chama em Ctrl+C, no fechamento da janela, no logoff e no desligamento (`SetConsoleCtrlHandler`, `ConsoleWindow.OnClose`). | [Console e terminal](../08-concepts/console-and-terminal.md) |
| **CREATE_NO_WINDOW** | Flag de criação de processo (`ProcessStartInfo.CreateNoWindow`) que inicia um programa de console sem janela de console. | [Processo e thread](../08-concepts/process-and-thread.md) |
| **Credential Manager** (Gerenciador de Credenciais) | O cofre de segredos do Windows, criptografado com o seu logon (DPAPI); guarda as chaves de API. | [Gerenciador de Credenciais](../08-concepts/credential-manager.md) |
| **Environment variable** (variável de ambiente) | Um par nome=valor que um processo herda; `EARSHOT_HOME`, `EARSHOT_CONFIG`, `EARSHOT_BACKGROUND`, `EARSHOT_LOG_LEVEL`, `EARSHOT_LANG`, `EARSHOT_CLI`, `EARSHOT_REPLAY` (só numa cópia de teste). | [Variáveis de ambiente](../08-concepts/environment-variables.md) |
| **Handle** | A referência de um processo a um objeto do kernel; o objeto vive enquanto houver algum handle aberto para ele. | [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md) |
| **IPC** | Inter-process communication (comunicação entre processos): como processos separados trocam sinais e dados. | [Comunicação entre processos](../08-concepts/inter-process-communication.md) |
| **Job object** | Um grupo de processos do Windows com limites; "kill on job close" faz os filhos morrerem junto com o Earshot (`ChildProcessJob`). | [Job objects](../08-concepts/job-objects.md) |
| **Kernel object namespace** (namespace de objetos do kernel) | O prefixo de um objeto nomeado: `Local\` (esta sessão de logon) ou `Global\` (todas as sessões). O Earshot usa `Local\`. | [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md) |
| **Lock** (`lock`, `System.Threading.Lock`) | Exclusão mútua dentro de um processo: uma thread por vez roda o código protegido. | [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md) |
| **Mutex** (nomeado) | Uma trava do kernel que outros processos podem encontrar pelo nome; `Local\Earshot.Run` marca o gravador. | [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md) |
| **OperationCanceledException** | O que o código .NET cancelável lança quando o seu token é cancelado. | [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md) |
| **P/Invoke** | Chamar uma função nativa do Windows a partir do C# (`[DllImport]`). | [P/Invoke](../08-concepts/p-invoke.md) |
| **PeriodicTimer** | Um timer do .NET em que você faz `await` (`WaitForNextTickAsync`); comanda o loop do motor. | [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md) |
| **Process** (processo) | Um programa em execução, com a sua própria memória; o Earshot roda como vários. | [Processo e thread](../08-concepts/process-and-thread.md) |
| **Registry Run key** (chave Run do registro) | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`: programas que o Windows inicia no logon. | [Registro do Windows](../08-concepts/windows-registry.md) |
| **SemaphoreSlim** | Uma trava de contagem leve em que se pode fazer `await`; uma por faixa protege a diarização. | [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md) |
| **STA** | Single-threaded apartment: o modelo de threads que o código de interface (WinForms, WPF, interface COM) exige. | [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md) |
| **Task** | O objeto do .NET para uma operação que vai terminar mais tarde. | [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md) |
| **Thread** | Um caminho de execução dentro de um processo. | [Processo e thread](../08-concepts/process-and-thread.md) |
| **Thread pool** (pool de threads) | O conjunto compartilhado de threads de trabalho do .NET que roda tasks e callbacks. | [Processo e thread](../08-concepts/process-and-thread.md) |
| **TimeProvider** | A abstração do .NET para "agora" e para timers; os testes passam uma falsa ao motor. | [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md) |
| **%APPDATA% / %LOCALAPPDATA%** | As pastas de dados de aplicativos do usuário, roaming e local (configuração vs. modelos, logs, gravações). | [Variáveis de ambiente](../08-concepts/environment-variables.md) |

## Interface do usuário

| Termo | Definição | Leia mais |
|---|---|---|
| **Accent color** (cor de destaque) | A cor de realce do aplicativo; ajustada para manter o texto legível (WCAG AA). | [Contraste de cores (WCAG)](../08-concepts/color-contrast-wcag.md) |
| **Data binding** | Ligar um controle WPF a uma propriedade do view-model para que um atualize o outro. | [Data binding](../08-concepts/data-binding.md) |
| **Dispatcher** | O objeto do WPF que roda código na thread da interface (`DispatcherTimer`, `BeginInvoke`). | [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **Global hotkey** (atalho de teclado global) | Um atalho que funciona em qualquer app (`RegisterHotKey`): `Shift+Win+X` para capturas de tela, `Shift+Win+K` para marcar uma tarefa (só enquanto a detecção de tarefas está ligada). | [Teclas de atalho globais](../08-concepts/global-hotkeys.md) |
| **Localization** (localização) | Mostrar os textos no idioma do usuário (inglês, português, espanhol: `Loc`). | [Localização e culturas](../08-concepts/localization-and-cultures.md) |
| **MahApps.Metro** | A biblioteca WPF que dá ao aplicativo o estilo de janela e os controles. | [App: shell e serviços](../03-modules/app-shell-and-services.md) |
| **Message loop** (loop de mensagens) | O loop que recebe as mensagens de janela de uma thread de interface (`Application.Run`). | [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md) |
| **MVVM** | Model-View-ViewModel, o padrão do aplicativo: views em XAML ligadas a view-models. | [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **NotifyIcon** | O componente WinForms por trás do ícone perto do relógio. | [CLI: segundo plano e ícone](../03-modules/cli-background-and-tray.md) |
| **Spectre.Console** | A biblioteca .NET das cores, tabelas, barras de progresso, painel ao vivo e interpretação de comandos da CLI. | [Aplicativos de console com Spectre](../02-fundamentals/09-console-apps-with-spectre.md) |
| **UI Automation** | A API de acessibilidade do Windows; os leitores de tela ouvem o nome de cada configuração por meio dela. | [Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md) |
| **WPF** | Windows Presentation Foundation, o framework de interface do `earshot-app.exe`. | [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |

## Build, release e segurança

| Termo | Definição | Leia mais |
|---|---|---|
| **Central Package Management** | Todas as versões NuGet em `Directory.Packages.props`. | [Arquitetura](02-architecture.md#directorypackagesprops) |
| **Code signing** (assinatura de código) | Uma assinatura com certificado num executável que prova quem o publicou (SignPath, ainda não ativa). | [Assinatura de código](../08-concepts/code-signing.md) |
| **GitHub Actions** | O serviço de CI do GitHub; roda `ci.yml`, `auto-release.yml`, `release.yml`. | [GitHub Actions](../08-concepts/github-actions.md) |
| **NSIS** | O construtor de instaladores por trás do `earshot-setup.exe`. | [Instaladores por usuário](../08-concepts/per-user-installers.md) |
| **ReadyToRun** | Pré-compilar código .NET para código nativo no momento da publicação, para os comandos iniciarem mais rápido. | [IL, JIT e compilação antecipada](../08-concepts/il-jit-and-ahead-of-time.md) |
| **Self-contained** (autocontido) | Um aplicativo publicado que leva o runtime do .NET dentro dele, para que nada mais precise ser instalado. | [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **Semantic versioning** (versionamento semântico) | Versões `MAJOR.MINOR.PATCH`; as releases sobem o patch automaticamente. | [Versionamento semântico](../08-concepts/semantic-versioning.md) |
| **SHA-256** | Um hash criptográfico; o Earshot confere os downloads contra valores SHA-256 publicados ou fixados. | [Hash criptográfico](../08-concepts/cryptographic-hash.md) |
| **Single-file publish** (publicação em arquivo único) | Um `.exe` com todos os assemblies dentro (`PublishSingleFile`). | [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **Threat model** (modelo de ameaças) | A lista do que pode dar errado em termos de segurança, e do que protege contra isso. | [Modelo de ameaças](../06-security-and-privacy/01-threat-model.md) |
| **Trimming** | Remover código não usado do aplicativo publicado (`PublishTrimmed`, `TrimMode=partial`). | [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md) |
| **xUnit** | O framework de testes dos dois projetos de teste (`[Fact]`, `[Theory]`). | [Testes automatizados](../08-concepts/automated-tests.md) |
| **Troca `.old` / `.new`** | Como uma atualização substitui o exe em execução: o arquivo novo chega como `.new`, o que está rodando é renomeado para `.old`, e então o novo assume o nome dele. | [Atualizações](../03-modules/core-updates.md) |

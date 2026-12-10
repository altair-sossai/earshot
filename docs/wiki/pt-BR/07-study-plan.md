# Plano de estudo

[← Pontos de atenção](06-security-and-privacy/02-points-of-attention.md) · [Início](README.md) · Próximo: [Conceitos →](08-concepts/README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Um roteiro em **8 etapas** para dominar o Earshot, precedido por uma etapa 0 para quem nunca estudou áudio
digital nem reconhecimento de fala. Cada etapa tem leitura, prática e perguntas (respostas no fim da página).
Tempo estimado: 20 a 30 horas.

> ⚠️ **Antes de qualquer prática:** o seu Earshot instalado pode estar gravando. Todo exercício abaixo roda uma
> cópia do Earshot compilada a partir do código-fonte, com a sua própria pasta de dados, para nunca mexer nas suas
> reuniões, configurações ou trava reais:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-study"
> ```
>
> Defina a variável em cada terminal novo antes do `dotnet run`. Nunca rode `earshot stop` sem ela: isso pararia
> o gravador real.

---

## Etapa 0 — Conceitos do zero (3–4 h, pule o que você já sabe)

- [ ] [Conceitos: por onde começar](08-concepts/README.md#por-onde-começar) ⭐ (o mapa e a ordem de leitura)
- [ ] Som: [Amostragem e PCM](08-concepts/sampling-and-pcm.md), [Formato de arquivo WAV](08-concepts/wav-file-format.md), [RMS e decibéis](08-concepts/rms-and-decibels.md), [MP3 e compressão de áudio](08-concepts/mp3-and-audio-compression.md)
- [ ] Áudio do Windows: [Endpoints e sessões de áudio](08-concepts/audio-endpoints-and-sessions.md), [Interop COM](08-concepts/com-interop.md), [Registro do Windows](08-concepts/windows-registry.md)
- [ ] Aprendizado de máquina: [Espectrograma e escala mel](08-concepts/spectrogram-and-mel.md), [Inferência de redes neurais](08-concepts/neural-network-inference.md), [Quantização de modelos](08-concepts/model-quantization.md), [Embeddings e similaridade de cosseno](08-concepts/embeddings-and-cosine-similarity.md), [Clustering](08-concepts/clustering.md)
- [ ] Processos: [Processo e thread](08-concepts/process-and-thread.md), [Async/await e cancelamento](08-concepts/async-await-and-cancellation.md), [Objetos nomeados do kernel](08-concepts/named-kernel-objects.md)

**Prática**

- [ ] Faça o **🧪 Experimente** de cada página que você ler. Os outros conceitos (MCP, job objects, WCAG...)
  estão na [lista completa](08-concepts/README.md), para consultar quando aparecerem nas etapas seguintes.

## Etapa 1 — A visão geral (1–2 h)

- [ ] [O que o Earshot faz](01-overview/01-what-earshot-does.md)
- [ ] [A vida de uma reunião](01-overview/03-life-of-a-meeting.md) ⭐
- [ ] [Arquitetura](01-overview/02-architecture.md)
- [ ] Passe os olhos no [Glossário](01-overview/04-glossary.md)

**Prática**

- [ ] Compile e rode os testes (veja em [Testes](04-tests/01-tests.md) no que eles mexem na sua máquina):

  ```powershell
  dotnet test
  ```

- [ ] Com `EARSHOT_HOME` definido, rode `dotnet run --project src/Earshot.Cli -- status` e
  `dotnet run --project src/Earshot.Cli -- config show`. Encontre dentro de `EARSHOT_HOME` cada pasta que ele
  imprime.
- [ ] Leia [`RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) de cima a baixo,
  acompanhando o diagrama de sequência da vida de uma reunião.

**Perguntas**

1. Qual processo grava uma reunião quando a janela do aplicativo está aberta: `earshot-app.exe` ou
   `earshot.exe`? Por que uma reunião nunca pode ser gravada duas vezes?
2. O que o Earshot envia pela rede por padrão, e o que ele nunca envia?
3. Onde fica o áudio de uma reunião enquanto ela está sendo gravada, e para onde vai a transcrição?

## Etapa 2 — Ouvindo a reunião: detecção e áudio (3–4 h)

- [ ] [Áudio digital](02-fundamentals/01-digital-audio.md)
- [ ] [Áudio do Windows e WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) ⭐
- [ ] [Detecção](03-modules/core-detection.md)
- [ ] [Áudio](03-modules/core-audio.md) ⭐

**Prática**

- [ ] Abra **Configurações → Sistema → Privacidade e segurança → Microfone** durante uma chamada e depois olhe a
  chave do registro que a página de detecção mostra. É a mesma informação que o Earshot consulta periodicamente.
- [ ] Grave um teste curto com a cópia de estudo: `dotnet run --project src/Earshot.Cli -- record` (Enter para).
  Abra `me.wav` e `others.wav` no Audacity: mesma duração? Onde está o preenchimento com silêncio?
- [ ] Rode o 🧪 do cabeçalho WAV de [Formato de arquivo WAV](08-concepts/wav-file-format.md) em uma das faixas.

**Perguntas**

4. Por que há duas faixas em vez de um arquivo estéreo?
5. O loopback não entrega nada enquanto o computador está em silêncio. Como as duas faixas continuam alinhadas
   mesmo assim?
6. Como o `MicActivityTracker` decide que uma reunião terminou, e que uma nova começou em outro app?
7. Por que `IgnoredApps = ["steam"]` não esconde o `MSTeams`?

## Etapa 3 — Do som ao texto: Whisper (3–4 h)

- [ ] [Reconhecimento de fala com o Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) ⭐
- [ ] [Detecção de atividade de voz](08-concepts/voice-activity-detection.md), [Runtimes de GPU](08-concepts/gpu-runtimes-cuda-vulkan.md), [Alucinações e eco](08-concepts/hallucinations-and-echo.md)
- [ ] [Transcrição](03-modules/core-transcription.md)

**Prática**

- [ ] Transcreva um trecho da gravação de teste duas vezes, uma com cada modelo que você tiver:
  `dotnet run --project src/Earshot.Cli -- transcribe <path>\others.wav --from 0:00 --to 0:30 --no-save`.
- [ ] Rode `dotnet run --project src/Earshot.Cli -- gpu` e encontre a linha do log que diz qual runtime e qual
  GPU foram escolhidos.
- [ ] Adicione uma palavra com `vocabulary add` e leia quanto do orçamento de prompt do Whisper ela ocupa.

**Perguntas**

8. Por que um pedaço de fala tem no máximo 28 s?
9. Em que ordem o Earshot tenta os runtimes, e como ele distingue uma GPU dedicada de uma integrada?
10. Quando um pedaço em cache (`*.chunks.json`) é reaproveitado, e por que os limites precisam bater exatamente?
11. Por que a beam search vem desligada por padrão?

## Etapa 4 — Quem disse: diarização e vozes (2–3 h)

- [ ] [Diarização de falantes](02-fundamentals/04-speaker-diarization.md)
- [ ] [Diarização](03-modules/core-diarization.md)

**Prática**

- [ ] Faça à mão o 🧪 de similaridade de cosseno de [Embeddings e similaridade de cosseno](08-concepts/embeddings-and-cosine-similarity.md)
  e o 🧪 de clustering de [Clustering](08-concepts/clustering.md), depois compare com o `SpeakerLinker`.

**Perguntas**

12. Por que a faixa *Others* é diarizada em janelas de 10 minutos, e como as pessoas que falam em cada janela são
    unidas?
13. O que é guardado quando você ensina uma voz ao Earshot? O que nunca é guardado?
14. O que acontece com a transcrição quando a diarização falha?

## Etapa 5 — O coração: o pipeline e a transcrição (4–5 h)

- [ ] [Concorrência e processos](02-fundamentals/07-concurrency-and-processes.md)
- [ ] [Fila produtor-consumidor](08-concepts/producer-consumer-queue.md), [Escritas atômicas de arquivo](08-concepts/atomic-file-writes.md)
- [ ] [Pipeline](03-modules/core-pipeline.md) ⭐⭐ (a página mais longa e mais importante)
- [ ] [Saída](03-modules/core-output.md), [Markdown e front matter YAML](08-concepts/markdown-and-yaml-front-matter.md), [Normalização de texto e busca](08-concepts/text-normalization-and-search.md)
- [ ] [Retenção](03-modules/core-retention.md)

**Prática**

- [ ] Com a cópia de estudo gravando (`record`, fora de qualquer reunião real: a cópia tem a sua própria trava,
  então gravaria uma chamada real também), mate o processo no Gerenciador de Tarefas, inicie a cópia de novo
  com `run --foreground` e acompanhe o log: a sessão interrompida é encontrada e transcrita.
- [ ] Abra o `session.json` de uma gravação em cada status (Recording, Pending, Done).
- [ ] Rode `cleanup --dry-run` e confira, no `RetentionService`, por que cada arquivo listado seria apagado.

**Perguntas**

15. Onde fica a fila de transcrição real e durável? O que o `Channel<SessionInfo>` acrescenta?
16. O que acontece com uma transcrição em andamento quando você roda `earshot stop`?
17. Como o motor percebe que o computador dormiu durante uma chamada?
18. Qual linha de uma transcrição permite à retenção saber que pode apagar o arquivo?

## Etapa 6 — Resumos, agentes e MCP (2–3 h)

- [ ] [Modelos de linguagem, locais e por API](02-fundamentals/05-language-models-local-and-api.md)
- [ ] [Modelos de linguagem grandes](08-concepts/large-language-models.md), [HTTP e servidores de loopback](08-concepts/http-and-loopback-servers.md), [Gerenciador de Credenciais](08-concepts/credential-manager.md)
- [ ] [Detalhes da reunião](03-modules/core-details.md)
- [ ] [Detecção de tarefas](03-modules/core-task-detection.md) (recurso opcional, desligado por padrão)
- [ ] [JSON-RPC e MCP](08-concepts/json-rpc-and-mcp.md) e a seção de MCP de [Saída](03-modules/core-output.md)
- [ ] [Skill para agentes](03-modules/agent-skill.md)

**Prática**

- [ ] Converse com o `earshot mcp` à mão: inicie-o com a cópia de estudo e cole uma requisição `initialize` e
  uma requisição `tools/list`, um JSON por linha (a página de conceito de MCP mostra as mensagens).
- [ ] Com a cópia de estudo, grave um teste curto com `record` (peça algo em voz alta: "acrescente uma coluna na
  planilha") e rode `dotnet run --project src/Earshot.Cli -- tasks replay <recording id>` (ele precisa do modelo
  de linguagem local baixado ou de uma chave de provedor salva, e liga a detecção só para essa execução): a
  reunião é tocada de novo como se fosse ao vivo, e cada tarefa encontrada aparece com quanto tempo depois de ter
  sido dita. Depois rode `config set TaskDetection.Enabled true` e mande `tools/list` de novo: mais três ferramentas.

**Perguntas**

19. Por que o modelo local roda como um processo `llama-server.exe` separado, e como ele fica amarrado ao tempo
    de vida do Earshot?
20. Liste três coisas que o Earshot faz para que uma chave de API não possa vazar nem ir para o host errado.
21. Por que a resposta do modelo nunca é aceita como está? Cite duas verificações aplicadas a ela.

## Etapa 7 — As janelas: CLI, ícone perto do relógio e aplicativo (3–4 h)

- [ ] [Aplicativos de console com Spectre](02-fundamentals/09-console-apps-with-spectre.md), [CLI: Program e comandos](03-modules/cli-program-and-commands.md)
- [ ] [Laço de mensagens e STA](08-concepts/message-loop-and-sta.md), [CLI: segundo plano e ícone](03-modules/cli-background-and-tray.md), [CLI: capturas de tela](03-modules/cli-screenshots.md)
- [ ] [WPF e MVVM](02-fundamentals/08-wpf-and-mvvm.md), [App: shell e serviços](03-modules/app-shell-and-services.md), [App: páginas](03-modules/app-pages.md)
- [ ] [Configuração](03-modules/core-configuration.md), [Platform](03-modules/core-platform.md)

**Prática**

- [ ] Rode `dotnet run --project src/Earshot.Cli -- cleanup --dryrun` (falta um hífen) e leia por que falha.
- [ ] Ligue o Narrador e percorra a página de configurações **Gravação** do aplicativo: o que ele diz em cada
  linha? Compare com o `SettingRow`.
- [ ] Mude uma configuração no aplicativo e veja o log do gravador aplicá-la sem reiniciar.

**Perguntas**

22. Por que o ícone perto do relógio e o atalho de captura de tela precisam, cada um, da sua própria thread STA
    dentro de um programa de console?
23. O que faz uma opção desconhecida ser um erro na CLI, e qual bug motivou isso?
24. Como o aplicativo mantém a sua cor de destaque legível qualquer que seja a cor que o Windows usa?
25. Quais configurações precisam de reinício, e como o usuário fica sabendo disso?

## Etapa 8 — Entregando: build, CI, instalador, atualizações, segurança (2–3 h)

- [ ] [Publicação .NET](02-fundamentals/06-dotnet-publishing.md)
- [ ] [Build e publicação](05-operations/01-build-and-publish.md), [CI e release](05-operations/02-ci-and-release.md) ⭐, [Instalador](05-operations/03-installer.md)
- [ ] [Atualizações](03-modules/core-updates.md), [Hash criptográfico](08-concepts/cryptographic-hash.md), [Assinatura de código](08-concepts/code-signing.md)
- [ ] [Testes](04-tests/01-tests.md)
- [ ] [Modelo de ameaças](06-security-and-privacy/01-threat-model.md), [Pontos de atenção](06-security-and-privacy/02-points-of-attention.md)
- [ ] [Suporte e solução de problemas](05-operations/04-support-and-troubleshooting.md)

**Prática**

- [ ] Publique os dois executáveis localmente e compare os tamanhos com e sem `-p:EarshotTrim=false`.
- [ ] No GitHub, abra a última execução dos workflows *CI*, *Auto release* e *Release* e associe cada passo à
  página de CI.
- [ ] Baixe um arquivo de uma release e o seu `.sha256` e confira com `Get-FileHash`.

**Perguntas**

26. Quais commits produzem uma nova release, e quais não produzem?
27. Por que o `earshot.exe` não pode ser publicado com Native AOT?
28. Como o Earshot substitui o seu próprio executável em execução, e o que acontece se o novo não conseguir
    iniciar?
29. Escolha um item de [Pontos de atenção](06-security-and-privacy/02-points-of-attention.md) e escreva o teste
    que o provaria.

---

## Respostas

<details><summary>Etapa 1</summary>

1. O `earshot.exe`, rodando como `earshot run --background` (o ícone perto do relógio). O aplicativo nunca
   grava: ele inicia o gravador quando este não está rodando e conversa com ele. O gravador segura o mutex
   nomeado `Local\Earshot.Run`; um segundo gravador não consegue pegá-lo e sai. Veja
   [Arquitetura](01-overview/02-architecture.md).
2. Por padrão: downloads de modelos (Hugging Face, GitHub) quando você os escolhe, e a verificação de
   atualização no GitHub Releases. Nunca: áudio, transcrições, telemetria. O texto das transcrições só sai se
   você escolher um provedor de IA para os detalhes das reuniões, ou ligar a detecção de tarefas com um provedor. Veja
   [O que o Earshot faz](01-overview/01-what-earshot-does.md).
3. Durante a gravação: `Output.AudioDir` (`%LOCALAPPDATA%\Earshot\recordings\<id>\me.wav` e `others.wav`),
   escritos diretamente ali. A transcrição vai para `Output.TranscriptsDir`, uma pasta por dia.

</details>

<details><summary>Etapa 2</summary>

4. O seu microfone e o som do computador vêm de dispositivos diferentes, com formatos e relógios diferentes;
   mantê-los separados é o que torna *Me* vs *Others* sempre confiável e permite transcrever e filtrar (eco)
   cada um por conta própria. Veja [Áudio](03-modules/core-audio.md).
5. As duas faixas são escritas contra um único relógio compartilhado (`Stopwatch`): quando uma faixa fica mais de
   300 ms para trás, silêncio é escrito; um timer preenche o loopback a cada 2 s enquanto o computador está em
   silêncio.
6. Depois de `Trigger.GraceSeconds` (20 s) sem nenhum app relevante segurando o microfone; quando o app que
   iniciou a sessão solta o microfone enquanto outro app o segura, um evento *Switched* inicia uma nova sessão.
   Veja [Detecção](03-modules/core-detection.md).
7. Desde o commit `e4925b2`, um padrão precisa casar com o **início de uma palavra** do nome ou do caminho do
   app, não com qualquer substring: `steam` inicia uma palavra em `Steam\steamapps\...`, mas não em `MSTeams`.

</details>

<details><summary>Etapa 3</summary>

8. O encoder do Whisper lê janelas fixas de 30 segundos; limitar os pedaços a 28 s mantém cada pedaço, com o seu
   preenchimento, dentro de uma janela, então nenhuma fala é cortada. Veja
   [Transcrição](03-modules/core-transcription.md).
9. `Cuda`, `Vulkan`, `Cpu` (CPU sempre por último). A GPU integrada é aquela que o log de Vulkan do whisper.cpp
   marca com `uma: 1`; o Earshot então recarrega o modelo na dedicada.
10. Só quando as configurações que mudam o texto (modelo, idioma, prompt, vocabulário, VAD...) produzem a mesma
    chave de cache **e** o início e o fim do pedaço são exatamente os mesmos; é isso que faz uma transcrição
    feita durante a reunião ser idêntica a uma feita depois dela.
11. Medido: cerca de 40% mais lenta, sem texto melhor, e às vezes ela perdia uma frase.

</details>

<details><summary>Etapa 4</summary>

12. Para que a maior parte do trabalho seja feita enquanto a reunião ainda está acontecendo: só a última janela
    fica para o fim (uma chamada de 75 minutos passou de ~12 min para menos de 2 min). As pessoas que falam em
    cada janela são unidas comparando as suas impressões de voz (`SpeakerLinker`), nunca unindo duas pessoas da
    mesma janela.
13. Só impressões de voz (vetores de números) em `voices.json`; nunca áudio.
14. Nada se perde: a transcrição é escrita com os rótulos genéricos (*Others*/*Speaker N*).

</details>

<details><summary>Etapa 5</summary>

15. No disco: o `session.json` de cada pasta de gravação, com o seu status (Pending, Transcribing, Done,
    Failed). O channel só entrega sessões do loop de consulta para o único worker dentro de uma execução; na
    inicialização, as sessões não terminadas são encontradas de novo no disco. Veja
    [Pipeline](03-modules/core-pipeline.md).
16. A reunião atual é encerrada e mantida como Pending; o worker para; uma transcrição cancelada volta para
    Pending com a sua tentativa devolvida, e é transcrita na próxima inicialização.
17. Dois ticks de consulta com mais de 60 s entre eles (`SleepGapThreshold`): a reunião termina no último tick
    antes do intervalo e o silêncio preenchido durante o sono é cortado.
18. O marcador no front matter (`generator: Earshot ...`) para Markdown, ou `-- Generated by Earshot` para
    texto. Arquivos sem ele nunca são apagados. Veja [Retenção](03-modules/core-retention.md).

</details>

<details><summary>Etapa 6</summary>

19. O llama.cpp é um programa nativo com o seu próprio runtime de GPU; rodá-lo como um processo separado o mantém
    fora da memória do Earshot e permite pará-lo logo depois do trabalho. Ele é colocado em um job object com
    kill-on-close, então morre junto com o Earshot, mesmo num crash. Veja
    [Detalhes da reunião](03-modules/core-details.md).
20. Quaisquer três entre: guardada só no Gerenciador de Credenciais, nunca em arquivos ou logs; digitada só numa
    caixa de senha, nunca na linha de comando; enviada só por HTTPS para uma lista fixa de hosts permitidos
    (variáveis de ambiente que mudam a URL base são ignoradas); texto com cara de chave é removido das mensagens
    de erro; só os últimos caracteres são mostrados.
21. Modelos podem produzir conteúdo errado ou inventado. As verificações incluem: só o texto entre o primeiro
    `{` e o último `}` é interpretado; pessoas só são mantidas se os nomes delas forem ditos na transcrição; tags
    genéricas são descartadas; cada campo tem tamanho limitado.

</details>

<details><summary>Etapa 7</summary>

22. Os dois usam recursos do Windows que enviam mensagens de janela para a thread que os criou (o ícone de
    notificação, `RegisterHotKey`); essa thread precisa rodar um loop de mensagens, e a thread principal de um
    programa de console não roda. Veja [Laço de mensagens e STA](08-concepts/message-loop-and-sta.md).
23. A interpretação estrita no Spectre.Console.Cli (commit `95406e0`): `cleanup --dryrun` antes ignorava a opção
    escrita errado e apagava de verdade.
24. O `ThemeService` mistura qualquer cor de destaque em direção ao preto ou ao branco, em passos de 5%, até o
    contraste dela com o texto chegar a 4,5:1 (WCAG AA). Veja [Contraste de cores](08-concepts/color-contrast-wcag.md).
25. `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots`, `Updates`
    (a lista de reinício obrigatório do `LiveConfig`). O `earshot config set` e o log avisam; o aplicativo mostra
    uma faixa pedindo para reiniciar. Veja [Configuração](03-modules/core-configuration.md).

</details>

<details><summary>Etapa 8</summary>

26. Um push na `main` que muda algo além de `**.md` e `LICENSE` roda a CI; quando a CI passa, o
    `auto-release.yml` cria a tag da próxima versão de patch e chama o `release.yml`. Commits só de documentação
    não rodam nada. Um push de tag `v*` ou uma execução manual publica qualquer versão. Veja
    [CI e release](05-operations/02-ci-and-release.md).
27. O ícone perto do relógio usa Windows Forms e o aplicativo usa WPF; nenhum dos dois suporta Native AOT. O
    Earshot usa trimming mais ReadyToRun no lugar. Veja [Publicação .NET](02-fundamentals/06-dotnet-publishing.md).
28. Ele baixa o `earshot.exe.new`, confere o SHA-256 dele, renomeia o exe em execução para `.old`, move o novo
    para o lugar e o inicia com `--after-update <pid>`; se algum passo falhar, o exe antigo é movido de volta.
    Veja [Atualizações](03-modules/core-updates.md).
29. Resposta aberta. Um bom teste diz qual é a entrada, a saída esperada e a saída atual (errada).

</details>

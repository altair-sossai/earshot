<p align="center"><img src="assets/favicon.png" alt="Earshot" width="96"></p>

# Earshot

[![CI](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml/badge.svg)](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/altair-sossai/earshot)](https://github.com/altair-sossai/earshot/releases/latest)
[![Licença: MIT-0](https://img.shields.io/badge/licen%C3%A7a-MIT--0-blue.svg)](LICENSE)
![Plataforma](https://img.shields.io/badge/plataforma-Windows%2010%2F11%20x64-informational)

**O Earshot anota suas reuniões online para você, com privacidade, no seu próprio computador.**

O Earshot fica quietinho perto do relógio. Quando uma reunião começa no Teams, Google Meet, Zoom, Slack,
Discord ou qualquer outro app, ele grava sozinho. Alguns segundos depois que a reunião acaba, a transcrição
está numa pasta que você escolhe: o que foi dito, quando e por quem. Nenhum bot entra na chamada, não há conta
para criar, e suas reuniões não saem do seu computador.

<p align="center"><img src="docs/images/pt-BR/app-search.jpg" alt="O aplicativo do Earshot: pesquisando o que foi dito nas reuniões" width="640"></p>

[Read in English](README.md) · O [manual de uso](docs/manual.pt-BR.md) mostra cada página, com imagens
([English](docs/manual.md), [español](docs/manual.es.md)).

## O que ele faz por você

- **Você nunca precisa apertar "gravar".** O Earshot percebe quando um app de reunião começa a usar o microfone
  e para quando a chamada acaba. Reuniões emendadas viram transcrições separadas.
- **Os dois lados da chamada:** a sua voz (*Eu*) e a dos outros (*Pessoa 1*, *Pessoa 2*..., ou o nome de verdade
  depois que você ensina a voz de alguém ao Earshot).
- **Ache qualquer coisa depois.** Pesquise uma palavra em todas as suas reuniões. Cada reunião também pode ganhar
  um assunto, tags, as pessoas que participaram e um resumo curto.
- **O áudio fica ao lado do texto**, para você ouvir de novo um trecho que saiu errado.
- **Prints da tela:** aperte `Shift + Win + X` durante a reunião e o slide na tela entra na transcrição.
- **Pronto para o seu assistente de IA:** entregue uma transcrição ao ChatGPT, Claude, Gemini ou Copilot e peça a
  ata, as decisões e a sua lista de tarefas.
- **Privado:** o reconhecimento de voz roda no seu computador. Nada é enviado, a não ser que você escolha um
  provedor de IA para escrever os resumos das reuniões.
- **Em português, inglês e espanhol**, claro ou escuro, e ele se atualiza com um clique.

## Comece em 3 passos

1. Baixe o **`earshot-setup.exe`** da [última versão](https://github.com/altair-sossai/earshot/releases/latest).
2. Abra. Se o Windows disser *"O Windows protegeu o computador"*, clique em **Mais informações → Executar assim
   mesmo** (o instalador ainda não tem uma assinatura digital paga). Não precisa de senha de administrador.
3. Na janela de boas-vindas, confira o idioma das suas reuniões e clique em **Baixar e começar**. O Earshot baixa
   o modelo de voz uma única vez (cerca de 1 GB).

Pronto: o Earshot está esperando a próxima reunião. Você precisa do Windows 10 ou 11 (64 bits) e de cerca de
2 GB livres. Uma placa de vídeo deixa a transcrição mais rápida, mas não é obrigatória.

## No dia a dia

- **Entre nas reuniões como sempre.** O ícone perto do relógio ganha um ponto vermelho enquanto o Earshot grava, e
  depois um selo laranja enquanto ele escreve a transcrição.
- **Pode fechar a janela.** A gravação continua em segundo plano. Para abrir a janela de novo, use o atalho
  **Earshot** no menu Iniciar, ou dê dois cliques no ícone perto do relógio.
- **Suas transcrições** ficam na pasta que você escolheu, uma pasta por dia, por exemplo
  `2026-12-04\1400-ms-teams-revisao-do-contrato.md`: texto simples que abre no Bloco de Notas, com o áudio da
  reunião ao lado.
- **Clique com o botão direito no ícone** para pausar por uma hora, para parar de gravar uma reunião que você não
  quer guardar, ou para sair.

![O aplicativo do Earshot gravando uma reunião](docs/images/pt-BR/app-home-recording.jpg)

## O aplicativo, página por página

| Página | Para que serve |
|---|---|
| **Início** | O que o Earshot está fazendo agora: dois medidores durante a gravação, pausar ou descartar, suas últimas reuniões. |
| **Reuniões** | Todas as reuniões, da mais nova para a mais antiga, com pesquisa no que foi dito. |
| *Configurações:* | |
| **Gravação** | Quando gravar (sozinho, ou sempre), qual microfone, prints da tela. |
| **Transcrição** | O idioma das suas reuniões, e o vocabulário: nomes e termos que saem errados. |
| **Modelos** | O modelo de voz, e o uso da placa de vídeo. |
| **Pessoas** | Separar quem falou, o seu nome no texto, ensinar ao Earshot a voz de alguém. |
| **Resumos com IA** | Quem escreve o assunto, as tags e o resumo de cada reunião: este computador, de graça, ou Claude, GPT ou Gemini com a sua própria chave. |
| **Arquivos** | Onde ficam as transcrições e as gravações, e quando as antigas são apagadas. |
| **Preferências** | Idioma, claro ou escuro, cor de destaque, avisos, atualizações. |
| **Sobre** | A versão, ajuda e créditos. |

Cada opção tem um **?** redondo que explica em palavras simples, e toda mudança vale na hora.

### Resumos com IA (opcional)

Na página **Resumos com IA**, escolha quem escreve os resumos:

- **Este computador**: grátis e privado. Baixe o modelo de linguagem sugerido (3 GB) e pronto.
- **Anthropic (Claude)**, **OpenAI (GPT)** ou **Google (Gemini)**: costumam dar resumos melhores. Clique em
  **Obter chave**, crie uma chave no site da empresa, cole e clique em **Salvar**, depois escolha um modelo (a
  página mostra quanto custa, mais ou menos, uma hora de reunião). O texto de cada transcrição é enviado para
  essa empresa, que cobra na sua conta. A sua chave fica guardada criptografada no Gerenciador de Credenciais do
  Windows, só neste computador, e o Earshot só mostra os últimos caracteres dela.

### Detecção de tarefas (opcional, desligada por padrão)

Enquanto uma reunião é gravada, o Earshot pode apontar as tarefas que as pessoas pedem ("adiciona uma coluna
*último vencimento* na planilha de faturamento"). Cada uma aparece como um cartão na página **Tarefas**
alguns segundos depois de dita, e um clique a abre no **app do Codex** ou no **app do Claude** com o
prompt já escrito e não enviado: você revisa e envia por lá. Nada é executado sozinho e nenhum terminal é aberto.
Usa o provedor e a chave da página Resumos com IA com um modelo rápido (Claude Haiku 5.5, cerca de US$ 0,10 por
hora de reunião), ou o modelo de linguagem deste computador; com um provedor, as falas recém-transcritas são
enviadas a ele durante a reunião. Desligada, o Earshot funciona exatamente como antes. Veja o
[manual](docs/manual.pt-BR.md#detecção-de-tarefas).

## A sua privacidade

- **Avise os outros participantes** de que a reunião está sendo gravada e transcrita, e siga as regras da sua
  empresa e a lei (LGPD).
- O áudio e as transcrições ficam no seu computador. O Earshot só acessa a internet para baixar os modelos e
  procurar atualizações, e para enviar as transcrições a um provedor de IA, se você escolher um.
- Os registros do Earshot nunca guardam o que foi dito.

Para desinstalar: **Configurações do Windows → Aplicativos → Aplicativos instalados → Earshot → Desinstalar**. As
suas transcrições nunca são apagadas.

Dúvidas ou problemas? Veja o [manual de uso](docs/manual.pt-BR.md#problemas-comuns) ou abra uma
[issue](https://github.com/altair-sossai/earshot/issues).

---

# Para usuários técnicos

Tudo acima também pode ser feito no Terminal, com o comando `earshot`, e agentes de IA de programação podem
trabalhar direto com as suas reuniões. Esta parte cobre os [recursos em detalhes](#recursos),
[instalar sem o instalador](#instalando-em-detalhes),
[como o aplicativo e a linha de comando convivem](#o-aplicativo-e-a-linha-de-comando),
o [fluxo de trabalho com um agente de IA](#fluxo-de-trabalho-no-dia-a-dia), cada [comando](#comandos),
[como funciona](#como-funciona), os [resumos com IA](#detalhes-das-reuniões), a [configuração](#configuração) e
[como compilar](#compilando).

## Recursos

| | |
|---|---|
| **Sem as mãos** | Detecta reuniões pelos apps que usam o microfone; começa e termina sozinho, uma transcrição por reunião mesmo quando uma emenda na outra. |
| **Os dois lados** | Seu microfone (*Me*) e o som do computador (*Others*) viram trilhas separadas, unidas em ordem cronológica. |
| **Quem falou o quê** | Diarização opcional diferencia os outros participantes: *Pessoa 1*, *Pessoa 2*… |
| **100% local** | Whisper e os modelos de diarização rodam na sua máquina. Sem conta, sem telemetria, sem nuvem (a menos que você escolha um provedor de IA para os [detalhes das reuniões](#detalhes-das-reuniões)). |
| **Acelerado por GPU** | Vulkan em qualquer GPU, preferindo a dedicada; CUDA opcional para NVIDIA (`earshot gpu install`), ou CPU. |
| **Saída limpa** | Detecção de voz pula o silêncio; eco dos alto-falantes e alucinações comuns do Whisper são removidos. |
| **Áudio ao lado, depois limpo** | Cada transcrição ganha o áudio da reunião (`.mp3`, mesmo nome) para dar play num trecho duvidoso; o áudio fica 30 dias e depois é apagado sozinho; as transcrições ficam para sempre (os dois são configuráveis). |
| **À prova de falhas** | O áudio vai para o disco durante a gravação; sessões interrompidas são transcritas na próxima inicialização. Uma reunião que não consegue ser transcrita guarda o áudio e aparece na bandeja, pronta para `earshot retry`. |
| **Atualiza quando você pede** | O aplicativo avisa quando há uma versão nova; um clique (ou `earshot update`) instala a versão mais nova das Releases do GitHub, conferida por SHA-256. Ele também pode se atualizar sozinho, só quando não há reunião em andamento: vem desligado. |
| **Fica na bandeja** | Roda como ícone perto do relógio (ponto vermelho ao gravar, selo laranja que vai enchendo ao transcrever); o painel abre quando você quiser, com uma barra de progresso para cada reunião na fila de transcrição. |
| **Prints da tela** | Aperte `Shift+Win+X` durante a reunião para capturar a janela em primeiro plano; a imagem entra na transcrição naquele minuto. |
| **Ache qualquer reunião** | Cada reunião ganha assunto, tags, as pessoas e um resumo curto na lista e na busca: escritos pelo seu agente de IA junto com a análise, ou por um modelo de linguagem (opcional): no seu computador, ou Claude, GPT ou Gemini com a sua própria chave. |
| **Pronto para o seu agente de IA** | Uma skill incluída transforma transcrições em decisões, requisitos, tarefas e dúvidas dentro do seu projeto, para Claude Code, Codex, Copilot, Gemini CLI, Cursor e Antigravity. |
| **Fácil de instalar** | Um instalador que não pede administrador, ou um único `earshot.exe` (cerca de 80 MB) com o .NET embutido: sem instalar mais nada. |

Uma transcrição fica assim:

```markdown
# Transcript 2026-12-02 14:00 (ms-teams)

**[00:00:05] Pessoa 1:** Bom dia. Podemos começar pela integração de pagamentos?

**[00:00:11] Eu:** Claro. A API precisa estar pronta até o fim de janeiro.

**[00:00:19] Pessoa 2:** Também precisamos de estorno e de um relatório diário de conciliação.
```

## Instalando em detalhes

1. Baixe o **`earshot-setup.exe`** da [última release](https://github.com/altair-sossai/earshot/releases/latest)
   e abra. Ele instala o Earshot para o seu usuário (sem administrador) em `%LOCALAPPDATA%\Programs\Earshot`,
   com atalhos no menu Iniciar e na área de trabalho para o **aplicativo do Earshot**, entrada em *Aplicativos
   instalados* e o `earshot` no PATH, e abre o aplicativo no fim. Prefere sem instalador? Baixe o
   **`earshot-win-x64.exe`** (e, para a janela, o **`earshot-app-win-x64.exe`**), salve como `earshot.exe` e
   `earshot-app.exe` na mesma pasta e dê dois cliques em qualquer um. As releases são geradas a partir deste
   repositório pelo GitHub Actions: veja a [política de assinatura de código](#política-de-assinatura-de-código).
2. Três passos rápidos perguntam os idiomas (o do aplicativo e o das reuniões), o assistente de IA que você usa (o
   Claude e o Codex são conectados às suas reuniões sem terminal) e o que guardar, enquanto o modelo de fala é
   baixado uma única vez (cerca de 1 GB; o modelo é escolhido para o seu computador, e um download interrompido
   continua de onde parou). O aplicativo mostra os passos numa janela; o `earshot` pergunta no Terminal, com
   algumas perguntas a mais.
3. O Earshot passa a gravar em segundo plano, como **ícone perto do relógio**, e a janela mostra o que ele está
   fazendo. Feche a janela quando quiser: a gravação continua. Entre em uma reunião: o ícone ganha um ponto
   vermelho; depois da chamada, um selo laranja vai enchendo durante a transcrição e então ela aparece na
   sua pasta.

Pronto. Se você ativou *iniciar com o Windows*, o Earshot abre em segundo plano (só o ícone) a cada logon.
Dê dois cliques no ícone para abrir a janela, ou clique com o botão direito para **Open Earshot** (**Show status**
sem o aplicativo), **Open last transcript** (última transcrição),
**Open transcripts folder**, **Don't record this meeting** (para e apaga a reunião em gravação, depois de
confirmar), **Pause recording for 1 hour** / **Resume recording** (pausa de 1 hora; o ícone mostra um selo
cinza de pausa e a pausa continua valendo depois de reiniciar) e **Exit Earshot**.

> Na primeira execução o SmartScreen do Windows pode alertar sobre editor desconhecido (o instalador e o
> executável não são assinados). Clique em **Mais informações → Executar assim mesmo**, ou compile a partir do
> código.

Para desinstalar: *Configurações → Aplicativos → Aplicativos instalados → Earshot → Desinstalar*. As
configurações, os modelos, as vozes e as gravações ficam, a menos que você marque a opção de apagá-los
(`uninstall.exe /S /DELETEDATA` faz isso sem perguntar); as transcrições nunca são apagadas.

**Requisitos:** Windows 10/11 x64; o .NET já vem dentro do executável. GPU recomendada para os modelos
grandes; sem GPU, use `large-v3-turbo-q5_0`.

## O aplicativo e a linha de comando

O aplicativo (`earshot-app.exe`) é uma janela sobre o gravador; o [manual de uso](docs/manual.pt-BR.md)
explica cada página. Como ele convive com a linha de comando:

- **Um gravador só.** Quem grava é sempre o `earshot.exe` em segundo plano (`earshot run --background`, o ícone
  perto do relógio). O aplicativo o inicia quando ele não está rodando e nunca grava sozinho, então uma reunião
  nunca é gravada duas vezes. Fechar a janela não para a gravação.
- **Uma janela por vez.** O aplicativo e o painel do Terminal (`earshot run`) dividem o papel de "janela do
  Earshot": abrir o aplicativo fecha um painel aberto (o gravador continua), e abrir qualquer um de novo traz para
  a frente a janela que já estava aberta, em vez de abrir outra.
- **Mesmas configurações, mesma inicialização.** Os dois editam o mesmo `config.json` (o gravador recarrega na
  hora), e *Iniciar com o Windows* registra o mesmo comando (`earshot run --background`) em qualquer um deles.
- **Atualizados juntos.** O `earshot update` (ou *Procurar atualizações* no aplicativo) troca o `earshot.exe` e,
  quando ele está instalado ao lado, o `earshot-app.exe`, cada um conferido por SHA-256; uma janela aberta percebe
  o gravador mais novo e se reabre na versão nova.
- **Idioma e aparência.** O aplicativo fala português (Brasil), inglês e espanhol, seguindo o idioma do Windows
  (inglês para qualquer outro), a não ser que um seja escolhido em *Preferências*; `EARSHOT_LANG=pt|en|es` força
  um deles. O tema claro ou escuro e a cor de destaque também seguem o Windows (e mudam junto com ele) até serem
  escolhidos; as cores de destaque são ajustadas para o texto continuar legível (WCAG AA). Essas escolhas ficam
  no `app.json`, ao lado do `config.json`.
  `EARSHOT_CLI` aponta uma versão de desenvolvimento do aplicativo para um `earshot.exe` específico.

## Fluxo de trabalho no dia a dia

O Earshot não atrapalha durante o dia e entrega tudo quando você quiser agir.

1. **Uma vez só:** instale o Earshot (acima) e a skill de reuniões para os agentes que você usa:
   `earshot skill install` (veja [Da transcrição às tarefas](#da-transcrição-às-tarefas-agentes-de-ia)).
2. **Durante o dia:** deixe o Earshot aberto (*iniciar com o Windows*). Entre nas reuniões normalmente
   (navegador, Teams, Zoom...): cada uma é gravada e vira a sua própria transcrição alguns segundos depois
   de terminar, mesmo quando você sai de uma chamada e entra direto em outra. Quando aparecer na tela algo
   que valha guardar, aperte `Shift+Win+X`.
3. **Depois da reunião, ou no fim do dia:** abra o projeto no seu agente de programação e peça, do seu
   jeito:
   - *"Analise as reuniões de hoje"*
   - *"O que eu preciso fazer depois da reunião das 14h?"*
   - *"Tive uma reunião com o cliente, analise este arquivo e faça a ata: E:\Earshot\2026-12-02\1400-ms-teams.md"*

   O agente lê as transcrições e os prints (e volta ao áudio quando um trecho não está claro), olha o
   seu código e devolve um resumo, as decisões, os
   requisitos com o minuto da reunião, onde cada um cai no código, as tarefas em ordem, os prazos e as
   dúvidas para confirmar com o cliente. Também deixa um resumo legível de cada reunião ao lado da
   transcrição (`1400-ms-teams.summary.md`).
4. **Mãos à obra:** peça ao agente para salvar o relatório no projeto (ex.: `docs/meetings/`), abrir
   issues, rascunhar o e-mail de retorno com as dúvidas ou começar pela primeira tarefa.

As transcrições ficam agrupadas por dia (`<TranscriptsDir>\2026-12-02\1400-ms-teams.md`), então "as
reuniões de hoje" são uma única pasta. Não usa agente de programação? Anexe a transcrição em qualquer
assistente de chat; veja [Usando outro assistente](#usando-outro-assistente).

## Comandos

```powershell
earshot                       # inicia o gravador em segundo plano (ícone) e mostra o painel
earshot run --background      # só o ícone na bandeja (usado ao iniciar com o Windows)
earshot run --foreground      # grava dentro desta janela de console
earshot stop                  # encerra o gravador em segundo plano
earshot pause --minutes 30    # não grava reuniões por um tempo (e: earshot resume)
earshot skip                  # para de gravar a reunião atual e a apaga
earshot record                # grava agora, ex.: reunião presencial (Enter para parar)
earshot transcribe call.m4a   # transcreve um arquivo de áudio (wav, mp3, m4a...)
earshot transcribe call.m4a --diarize --speakers 3
earshot transcribe others.wav --from 12:20 --to 13:10 --no-save   # só um trecho, com os horários da reunião
earshot status                # configuração, sessões pendentes, transcrições recentes
earshot retry                 # transcreve de novo as reuniões cuja transcrição falhou (--discard apaga)
earshot search deploy "nota fiscal" --since 7d   # o que foi dito em reuniões anteriores (ignora acentos e maiúsculas)
earshot connect all           # o Claude e o Codex passam a buscar e ler suas reuniões (--remove desfaz)
earshot mcp                   # o servidor MCP por trás disso, para qualquer outra ferramenta
earshot voices add Ana --transcript 1400-ms-teams.md --speaker "Speaker 2"   # dá nome a uma voz nas próximas reuniões
earshot config                # configuração interativa
earshot config show           # todas as configurações
earshot config set Transcription.Language pt
earshot devices               # microfones e alto-falantes
earshot models list           # modelos disponíveis
earshot models download large-v3-turbo-q5_0 --use
earshot models move E:\Earshot\models   # guarda os modelos (grandes) em outro disco
earshot recordings move E:\Earshot\recordings   # grava em outro disco (move também as gravações existentes)
earshot recordings export     # salva o áudio de reuniões anteriores ao lado das transcrições
earshot vocabulary add Braskem "Nota do Milhão"   # nomes que o Whisper deve escrever exatamente
earshot gpu                   # GPU e runtime em uso; "earshot gpu install" adiciona CUDA (NVIDIA)
earshot details download      # modelo de linguagem local para os detalhes das reuniões (assunto, tags, pessoas, resumo)
earshot details run --since 7d   # escreve os detalhes das reuniões que não têm
earshot tasks replay <reunião>   # experimenta a detecção de tarefas numa reunião gravada, como se fosse agora
earshot startup enable        # iniciar minimizado no logon (também: disable, status)
earshot cleanup --dry-run     # o que a retenção apagaria
earshot update                # verifica e instala nova versão
earshot skill install         # skill de reuniões para os seus agentes de IA (também: --agent all, --project .)
```

## Como funciona

1. **Detecção.** A cada poucos segundos o Earshot pergunta ao Windows quais processos têm uma sessão de
   captura ativa em algum microfone (a mesma informação do mixer de volume). Quando aparece um app
   relevante, a sessão começa, gravando do mesmo microfone que esse app usa. Quedas curtas (mute, troca de
   dispositivo) não dividem a reunião, que termina depois de `GraceSeconds` sem nenhum app no microfone. Com
   `Trigger.CutAfterRelease` ligado (desligado por padrão), ela termina no momento em que o app o soltou, e
   esse intervalo é cortado da gravação (assim a sala, ou o microfone do notebook depois de tirar o fone, não
   entra na transcrição). Se o app que iniciou a sessão solta o microfone enquanto outro o usa (você saiu de
   uma reunião no navegador e entrou em outra no Teams), a nova reunião ganha a sua própria sessão após `GraceSeconds`.
2. **Gravação.** Microfone e loopback da saída de áudio viram dois WAV 16 kHz mono com o mesmo relógio,
   gravados direto em `Output.AudioDir` (uma pasta por reunião), onde ficam; nada é movido depois.
   O microfone é o que o app da reunião usa, lido das sessões de áudio dele, mesmo que não seja o padrão do
   Windows, e a saída é a padrão do Windows. Com `Audio.FollowAppOutput` ligado (desligado por padrão), a
   saída também é a que o app da reunião usa (um headset escolhido só no Teams enquanto a caixa de som
   continua padrão). Trocar de dispositivo no meio da reunião não perde nada: quando o app da reunião muda de
   microfone (do microfone de mesa para o headset) a gravação vai junto alguns segundos depois, e a saída
   também, com `Audio.FollowAppOutput`. Enquanto o dispositivo do app não é conhecido (e, para a saída, sem
   essa opção), grava-se o padrão do Windows, acompanhado quando muda (um fone Bluetooth conecta).
   `Audio.MicDevice` / `Audio.SystemDevice` fixam um dispositivo. Se o computador
   suspender ou hibernar durante a chamada, a reunião termina onde a pausa começou (sem horas de silêncio),
   e uma nova começa ao acordar se a chamada continuar.
3. **Transcrição.** Cada trilha passa por detecção de voz (Silero) e pelo Whisper. Falas de *Me* que só
   repetem o som dos alto-falantes são descartadas (eco). Uma reunião longa é transcrita enquanto é
   gravada, alguns minutos atrás (`Transcription.WhileRecording`): quando ela termina, só faltam os últimos
   minutos, e a transcrição fica pronta logo depois. O que foi transcrito durante a reunião fica ao lado do
   áudio (`*.chunks.json`) e só é reaproveitado quando bate exatamente, então o texto é o mesmo de uma
   transcrição feita depois da reunião. Num PC sem GPU que fique lento durante as chamadas, desligue com
   `earshot config set Transcription.WhileRecording false`. Para poupar a bateria do notebook,
   `Transcription.WhileRecordingOnBattery = false` só transcreve durante a reunião na tomada: ao ligar, a
   próxima passada recupera o atraso.
4. **Falantes.** Com a diarização ligada, a trilha *Others* é separada por voz e cada fala recebe o falante
   correspondente. A trilha é separada em janelas de 10 minutos (`Transcription.DiarizationWindowMinutes`;
   `0` = a trilha inteira de uma vez, depois da reunião), cada uma assim que é gravada (junto com a
   transcrição ao vivo, usando poucos núcleos do processador), e os falantes das janelas são unidos pela
   impressão de voz. Quando a reunião acaba, só falta a última janela: depois de uma chamada de 75 minutos
   a transcrição ficou pronta em menos de 2 minutos, em vez de cerca de 12. As janelas ficam ao lado do
   áudio (`*.diarization.json`) e só são reaproveitadas com as mesmas configurações.
5. **Saída.** As falas são ordenadas por tempo, falas seguidas da mesma pessoa são unidas, e o arquivo é
   gravado conforme `Output.FileNameTemplate`, com o áudio da reunião ao lado (`.mp3`). Quando o app
   mostra o nome da reunião na janela (janela de reunião do Teams, aba do Google Meet ou do Teams), ele entra
   no nome do arquivo e na transcrição (`1400-ms-teams-revisao-do-contrato.md`,
   `title: "Revisão do contrato"`); conversas, páginas do app e outras abas nunca são usadas.
6. **Manutenção.** O áudio fica guardado (a linha `audio:` da transcrição aponta para ele), a menos que
   `Audio.KeepAudio` esteja desligado; de hora em hora, o áudio mais antigo que `Retention.Days` (30) é
   apagado. As transcrições e os prints delas ficam, a menos que `Retention.DeleteTranscripts` esteja ligado.

### Quem está falando?

- **Você × todos os outros** é sempre confiável: microfone e som do computador são trilhas diferentes.
- **Diferenciar os outros** (`Transcription.Diarization = true`) rotula cada voz remota como *Speaker 1*,
  *Speaker 2*… (troque com `Output.SpeakerLabelTemplate`, ex.: `Pessoa {n}`). Funciona bem com áudio limpo;
  falas sobrepostas e vozes muito parecidas podem ser confundidas. Use `Transcription.Speakers` quando souber
  quantas pessoas vão falar.
- **Nomes reais** vêm das vozes que você ensina ao Earshot. Depois que uma pessoa é conhecida, as reuniões
  com diarização mostram o nome dela no lugar de *Speaker N* (os outros continuam numerados). Ensine uma voz a
  partir de uma reunião anterior cujo áudio ainda está guardado, ou de uma gravação só daquela pessoa:

  ```powershell
  earshot voices add Ana --transcript E:\Earshot\2026-12-04\1400-ms-teams.md --speaker "Speaker 2"
  earshot voices add Ana --audio ana.m4a     # 20 s ou mais só dessa pessoa
  earshot voices                             # quem é conhecido (e: earshot voices remove Ana)
  ```

  Adicione uma segunda amostra de outra reunião para um reconhecimento mais seguro. Só ficam guardadas
  impressões de voz (números que descrevem uma voz), em `%LOCALAPPDATA%\Earshot\voices.json`, nunca áudio, e
  nada sai do computador. `Transcription.VoiceThreshold` define o quão parecida a voz precisa ser (maior =
  menos nomes, mais seguros). Sem vozes conhecidas, um assistente de IA em geral deduz quem é quem quando você
  diz quem participou.
- **Reunião presencial** (todos na sala, um microfone): ligue `Transcription.DiarizeMicrophone`.

Para ligar a diarização:

```powershell
earshot config set Transcription.Diarization true
earshot config set Output.SpeakerLabelTemplate "Pessoa {n}"
```

## Prints durante a reunião

Enquanto uma reunião está sendo gravada, aperte **`Shift+Win+X`** para capturar a janela em primeiro plano
(a tela compartilhada, um documento, um quadro...). Não há nada para clicar: um "tique" curto e baixo e um
contorno azul rápido em volta da janela confirmam que o print foi salvo. Um som mais grave e um contorno
vermelho (mais uma notificação na bandeja) indicam que não foi salvo, por exemplo porque nenhuma reunião
está sendo gravada.

Cada print é salvo na hora na pasta das transcrições (`Output.TranscriptsDir`), numa pasta com o mesmo nome
da transcrição da reunião, e entra na transcrição no momento em que foi tirado. Uma reunião com prints
nunca é descartada, mesmo se for mais curta que `Trigger.MinSessionSeconds`:

```text
2026-12-02/1400-ms-teams.md
2026-12-02/1400-ms-teams/00-12-34.png
```

```markdown
**[00:12:30] Pessoa 1:** Essa é a tela de conciliação, com os estornos do dia...

![Screenshot 00:12:34 - Conciliação - Google Chrome](1400-ms-teams/00-12-34.png)

**[00:12:41] Me:** Então o filtro por data fica aqui em cima?
```

Para trocar o atalho: `earshot config set Screenshots.Hotkey "Ctrl+Alt+S"` (modificadores `Ctrl`, `Alt`,
`Shift`, `Win`; teclas `A`-`Z`, `0`-`9`, `F1`-`F24`, `PrintScreen`...) e reinicie o Earshot. O som e o
contorno podem ser desligados com `Screenshots.Sound` e `Screenshots.Flash`. Se a área de trabalho ou a
barra de tarefas estiver em primeiro plano, o monitor inteiro sob o mouse é capturado. Para outra janela ou
um recorte, continue usando sua ferramenta de print de sempre. A retenção apaga os prints junto com a
transcrição. O "tique" sai nos seus alto-falantes: se você compartilhar a tela *com o som do computador*, os
outros podem ouvi-lo.

## Voltando ao áudio

O reconhecimento de voz às vezes erra nomes, números e jargões, por isso cada transcrição ganha o áudio
da reunião bem ao lado, com o mesmo nome: `0902-ms-teams.md` e `0902-ms-teams.mp3`, os dois lados
misturados, cerca de 21 MB por hora. A transcrição traz o link no topo (`Audio: [0902-ms-teams.mp3]`):
abra a transcrição e dê play. `Output.TranscriptAudio` escolhe o que vai para lá: `Meeting` (o padrão),
`Me` (`0902-ms-teams.me.mp3`, o seu microfone) e `Others` (`0902-ms-teams.others.mp3`), em qualquer
combinação, ou nada; `Output.TranscriptAudioFormat` é `Mp3` ou `Wav`. Para reuniões transcritas antes
disso existir, `earshot recordings export` salva o áudio delas do mesmo jeito.

As gravações originais ficam guardadas por 30 dias (`Retention.Days`), em `Output.AudioDir`. A linha
`audio:` da transcrição aponta para a pasta da reunião: `me.wav` é o seu microfone e `others.wav` são os
outros, ambos no relógio da transcrição (`[00:12:31]` é 12 min 31 s em qualquer um dos dois). Para conferir
um trecho, ouça-o ou transcreva de novo só aquele pedaço, que sai na tela com os horários da reunião:

```powershell
earshot transcribe "E:\Earshot\recordings\20261202-140000-ms-teams\others.wav" --from 12:20 --to 13:10 --no-save
```

A [skill de reuniões](#da-transcrição-às-tarefas-agentes-de-ia) faz isso sozinha quando um ponto importante
não está claro. Para gravar e guardar o áudio em outro disco, por exemplo junto das transcrições, rode
`earshot recordings move E:\Earshot\recordings` com o Earshot fechado: as gravações existentes são movidas,
inclusive as que ainda esperam transcrição, e as próximas já são gravadas lá. As gravações ocupam cerca de
230 MB por hora de reunião (duas trilhas de 16 kHz); desligue com `Audio.KeepAudio = false` (o áudio ao
lado da transcrição continua). A retenção apaga o áudio ao lado da transcrição junto com ela.

## Precisão e velocidade

**Vocabulário.** O Whisper escreve bem as palavras comuns, mas chuta os nomes: clientes, sistemas, siglas,
pessoas. Dê a lista a ele e ele acerta (nos testes, "C-Fim" e "Cefim" viraram "SEFIN", e "lote do milhão"
virou "Nota do Milhão"):

```powershell
earshot vocabulary add Braskem SEFIN "Nota do Milhão" NFS-e
earshot vocabulary                 # lista, e quanto do prompt do Whisper ela ocupa
earshot vocabulary remove Braskem
```

Vale a partir da próxima reunião, sem reiniciar. Coloque só as palavras que o Whisper de fato erra, escritas
exatamente como devem sair: ele lê só uns 600 caracteres de prompt, e uma lista longa de palavras sem relação
pode vazar para trechos curtos e pouco claros. A [skill de reuniões](#da-transcrição-às-tarefas-agentes-de-ia)
sugere termos novos quando encontra nomes que saíram errados.

**GPU.** O Earshot escolhe a GPU dedicada mesmo quando o Windows lista a integrada primeiro (comum em
notebooks); a linha `Loaded model ... on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU)` do log mostra
qual. Em GPUs NVIDIA, `earshot gpu install` adiciona o runtime CUDA, cerca de duas vezes mais rápido que o
Vulkan: baixa uns 550 MB uma única vez para a pasta dos modelos (o build CUDA do whisper.cpp pelo NuGet e o
runtime CUDA e o cuBLAS da NVIDIA, sob a licença da NVIDIA, conferidos por SHA-256). Não precisa do CUDA
Toolkit, só do driver NVIDIA atualizado. `earshot gpu` mostra a GPU e o runtime usados por último.

Medido numa reunião de 8 minutos (duas trilhas) com `large-v3-q5_0`:

| Configuração | Tempo |
|---|---|
| GPU integrada (Intel UHD, Vulkan) | ~9 min |
| RTX 3070 Laptop, Vulkan | 71 s |
| RTX 3070 Laptop, CUDA | 37 s |

**O que não ajudou.** A busca em feixe (`Transcription.BeamSize = 5`) ficou uns 40% mais lenta sem texto
melhor e às vezes perdia uma frase, então o padrão é `1` (greedy). O `large-v3` sem quantização (3,1 GB)
escreveu quase o mesmo texto que o `large-v3-q5_0`, mais devagar. Os dois continuam disponíveis para os seus
testes: `earshot transcribe <arquivo> --model large-v3 --from 10:00 --to 12:00 --no-save`.

## Detalhes das reuniões

Para achar uma reunião semanas depois sem abri-la, cada uma pode ter um **assunto**, algumas **tags** (projetos,
clientes, sistemas), as **pessoas** que participaram e um **resumo curto**. A página Reuniões do aplicativo
mostra isso em cada reunião (um clique numa tag procura as outras com ela), e a busca, o `earshot search` e o
servidor MCP também procuram neles. Eles vêm do seu agente de IA e, se você quiser, de um modelo de linguagem
que os escreve depois de cada reunião, tudo configurável na página **Resumos com IA** do aplicativo (ou em
`Details` na configuração):

- **Seu agente de IA.** Quando um agente analisa a reunião com a [skill incluída](#da-transcrição-às-tarefas-agentes-de-ia),
  ele os escreve no topo do resumo da reunião (`1400-ms-teams.summary.md`) como front matter YAML. São os
  melhores e prevalecem sobre os locais (`Details.FromSummary`).
- **Um modelo de linguagem no seu computador** (opcional, `Details.Generate`). Depois de cada transcrição, um
  modelo pequeno escreve `1400-ms-teams.details.json` ao lado dela: alguns segundos com placa de vídeo (cerca de
  5 s por reunião com o modelo padrão numa RTX 3070 de notebook), alguns minutos só no processador. Nada sai do
  computador. Ele roda no [llama.cpp](https://github.com/ggml-org/llama.cpp) (cerca de 40 MB), iniciado só para
  o trabalho, ouvindo apenas em `127.0.0.1` com uma chave de uso único, offline, e encerrado logo depois. O
  modelo e o llama.cpp são baixados uma vez, com versão fixa e conferidos pelo SHA-256:

  | Modelo | Tamanho | |
  |---|---|---|
  | `qwen3.5-4b` (padrão) | 3,0 GB | [Qwen 3.5 4B](https://huggingface.co/Qwen/Qwen3.5-4B) (Apache 2.0). Bons detalhes em segundos; também funciona sem placa de vídeo. |
  | `gemma-4-e4b` | 4,6 GB | [Gemma 4 E4B](https://huggingface.co/google/gemma-4-E4B-it) (Apache 2.0). Qualidade parecida, um pouco maior. |
  | `qwen3.5-9b` | 5,7 GB | [Qwen 3.5 9B](https://huggingface.co/Qwen/Qwen3.5-9B) (Apache 2.0). Resumos mais finos, cerca de três vezes mais lento; precisa de placa de vídeo com 8 GB. |

  ```powershell
  earshot details download                    # llama.cpp e o modelo configurado (ou: earshot details download qwen3.5-9b)
  earshot config set Details.Generate true    # toda reunião nova daqui em diante
  earshot details run                         # reuniões que ainda não têm detalhes (--since 7d, --force, --cpu)
  ```

  Um modelo pequeno vai bem em assunto e tags, nem tanto em quem disse o quê: os rótulos de quem fala são
  anônimos, então o resumo às vezes atribui uma fala à pessoa errada. Os nomes do vocabulário ajudam na
  grafia, e o Earshot só mantém as pessoas cujo nome é de fato dito na reunião.
- **Ou a API de um provedor de IA** (opcional, `Details.Provider`): Anthropic (Claude), OpenAI (GPT) ou Google
  (Gemini), com a sua própria chave de API, no lugar do modelo do seu computador. Os detalhes costumam ser
  melhores, em poucos segundos e sem placa de vídeo, mas **a transcrição de cada reunião é enviada ao
  provedor** (só o texto, com o vocabulário; nenhum áudio, captura de tela ou configuração) e o provedor cobra
  na sua conta. Na página **Resumos com IA**, escolha o provedor, clique em *Obter chave*, cole a chave e
  *Salvar* (o Earshot a testa na hora), depois escolha um modelo; a página mostra quanto custa uma hora de
  reunião com cada um (preços de dezembro de 2026):

  | Provedor | Modelos da lista (o primeiro é o mais capaz) | Cerca de, por hora de reunião |
  |---|---|---|
  | Anthropic (Claude) | `claude-opus-5-5` (padrão), `claude-sonnet-5-5`, `claude-haiku-5-5` | US$ 0,10 / 0,05 / 0,003 |
  | OpenAI (GPT) | `gpt-6.2-astra` (padrão), `gpt-6.2-sol`, `gpt-6.1-terra`, `gpt-6-luna` | US$ 0,20 / 0,05 / 0,03 / 0,003 |
  | Google (Gemini) | `gemini-4-carbon`, `gemini-4-hydrogen`, `gemini-3.8-flash` (padrão), `gemini-3.5-flash-lite` | US$ 0,10 / 0,04 / 0,04 / 0,01 |

  *Outro modelo* aceita qualquer ID de modelo, e *Carregar meus modelos* lista todos os outros modelos de texto
  que a sua chave pode usar. Como a chave é guardada:

  - Fica no **Gerenciador de Credenciais do Windows** (o que o Windows recomenda para aplicativos de desktop):
    criptografada pelo Windows com o seu login, só neste computador, como `Earshot/anthropic` (ou `openai`,
    `google`). Nunca nos arquivos, registros, status ou servidor MCP do Earshot, e nunca é mostrada inteira de
    novo (só `…x9F2`). Troque ou remova na página Resumos com IA, com
    `earshot details key <provedor> --remove` ou em Painel de Controle → Gerenciador de Credenciais.
  - É digitada só no aplicativo (um campo de senha), nunca na linha de comando, para ficar fora do histórico
    do terminal.
  - Só é enviada ao endereço do próprio provedor (`api.anthropic.com`, `api.openai.com`,
    `generativelanguage.googleapis.com`), por HTTPS. O Earshot recusa qualquer outro endereço, mesmo que uma
    variável de ambiente como `ANTHROPIC_BASE_URL` aponte para outro lugar, e tira das mensagens de erro
    qualquer texto com cara de chave.
  - Como todo segredo guardado por um programa de desktop, ela está protegida de outras pessoas e de outros
    computadores, não de um programa malicioso já rodando com o seu usuário. Defina um **limite de gastos**
    no site do provedor.

  Se o provedor falhar (sem crédito, chave recusada, sem internet), a reunião fica sem detalhes e com um aviso
  no registro; o Earshot não volta para o modelo do seu computador. Com o Claude Opus e o Sonnet, um pedido
  que um filtro de segurança recusa é respondido por outro modelo Claude na mesma chamada (o fallback do
  servidor da Anthropic) em vez de falhar.

  ```powershell
  earshot details models                                   # modelos locais, provedores, preços, quais chaves estão salvas
  earshot details key --test                               # testa as chaves salvas (um pedido de uma palavra, sem reunião)
  earshot details run --provider anthropic --model claude-haiku-5-5   # reuniões anteriores, desta vez com um modelo escolhido
  ```

## Da transcrição às tarefas (agentes de IA)

O Earshot vem com a skill [`analyze-meeting`](skills/analyze-meeting/SKILL.md), no formato aberto
[Agent Skills](https://agentskills.io) (`SKILL.md`), que a maioria dos agentes de programação entende. Dentro
do seu projeto, ela lê uma transcrição, ou um dia inteiro delas, e devolve: resumo, participantes, decisões,
requisitos (com o minuto da reunião), onde cada requisito cai no código (existe / parcial / não existe),
tarefas sugeridas, prazos e as dúvidas para confirmar com o cliente. Ela confere no áudio os trechos
duvidosos, olha os prints, entende os erros
típicos do reconhecimento de voz e responde em português quando você escreve em português. Ela também salva
um resumo em linguagem simples de cada reunião ao lado da transcrição (`1400-ms-teams.md` ganha
`1400-ms-teams.summary.md`), para ler depois ou repassar a quem não estava lá.

```powershell
earshot skill install                        # para os agentes encontrados neste computador
earshot skill install --agent codex,claude   # agentes específicos, ou --agent all
earshot skill install --project .            # versionada junto com um projeto
earshot skill remove                         # tira do seu perfil (um arquivo que você mudou fica)
```

| Agente | Para todos os projetos | Com `--project` |
|---|---|---|
| Claude Code | `~/.claude/skills` | `.claude/skills` |
| OpenAI Codex, GitHub Copilot (CLI e VS Code), Gemini CLI, Cursor | `~/.agents/skills` | `.agents/skills` |
| Google Antigravity | `~/.gemini/config/skills` | `.agents/skills` |

Sem `--agent`, o Earshot instala para os agentes que encontrar no seu perfil (`.claude`, `.codex`,
`.copilot`, `.gemini`, `.cursor`...). Rode o comando de novo depois de atualizar o Earshot para pegar a
versão mais nova da skill. Depois é só pedir com as suas palavras, como no
[fluxo do dia a dia](#fluxo-de-trabalho-no-dia-a-dia), ou chamar pelo nome (ex.: `/analyze-meeting <arquivo>`
no Claude Code).

### Deixando os agentes buscarem nas reuniões (MCP)

`earshot mcp` é um servidor [Model Context Protocol](https://modelcontextprotocol.io): um agente que o tem
responde sozinho "o que decidimos sobre a nota fiscal semana passada?" ou "quando o cliente falou do prazo?",
buscando e lendo as suas reuniões. Ele só lê a pasta de transcrições (e os resumos), roda no seu computador e
não envia nada para lugar nenhum; o agente vê o que pedir.

O aplicativo conecta o Claude e o Codex com um clique (na configuração inicial ou na página Resumos com IA); no
Terminal:

```powershell
earshot connect claude            # ou codex, ou all; --remove desfaz
```

Ele acrescenta o Earshot às configurações do próprio agente (`claude_desktop_config.json` e o escopo de usuário do
Claude Code; `~/.codex/config.toml`), guarda uma cópia de cada arquivo que muda (`.earshot-backup`) e instala a
skill acima. Reinicie o agente se ele estava aberto. Desinstalar o Earshot desfaz a conexão e remove a skill, a não ser que você a tenha mudado. Cursor, VS Code e
outros aceitam a mesma entrada na configuração MCP em JSON (`earshot mcp` no Terminal a mostra com o seu caminho):
`"earshot": { "command": "C:\\Users\\voce\\AppData\\Local\\Programs\\Earshot\\earshot.exe", "args": ["mcp"] }`.
As ferramentas são `search_meetings` (busca com filtros `since`, `until` e `app`), `list_meetings` (com os
[detalhes](#detalhes-das-reuniões) de cada reunião), `read_meeting` (transcrição inteira e resumo) e `recording_status` (se está gravando, pausado ou transcrevendo).
Com a detecção de tarefas ligada, também `live_transcript` (o que já foi dito na reunião em gravação),
`list_tasks` (as tarefas encontradas) e `get_task` (uma tarefa pelo `id`, com as falas em volta).

A mesma busca funciona no terminal: `earshot search deploy "nota fiscal" --since 7d --app teams`.

### Usando outro assistente

Qualquer assistente de chat (ChatGPT, Claude, Gemini, Copilot...) faz o mesmo com a transcrição anexada.
Anexe o arquivo `.md` (e as imagens da pasta de mesmo nome) e peça algo como:

> Esta é a transcrição de uma reunião sobre *&lt;projeto&gt;*, gravada e transcrita automaticamente, então
> pode haver erros de reconhecimento de voz. "Me" sou eu; "Others" e "Pessoa N" são os outros participantes.
> Me dê um resumo curto, as decisões, os requisitos com o minuto em que aparecem, as tarefas que preciso
> fazer, os prazos e as dúvidas que devo confirmar com o cliente.

Para as instruções completas, `earshot skill install --print` mostra a skill: cole como instruções do
assistente (instruções personalizadas, um projeto, um Gem...).

## Configuração

O arquivo fica em `%APPDATA%\Earshot\config.json`. Edite com `earshot config`,
`earshot config set <chave> <valor>` ou à mão. O [`config.example.json`](config.example.json) mostra todas as
chaves, e a tabela completa está no [README em inglês](README.md#configuration). O Earshot em execução lê a
mudança salva em poucos segundos e a aplica a partir da próxima reunião ou transcrição. Mudanças em
`Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots` ou `Updates` só
valem depois de reiniciar (o `earshot config set` e o log avisam). Um arquivo inválido é ignorado, e as
configurações em uso continuam valendo.

Os modelos (~1 GB) ficam em `%LOCALAPPDATA%\Earshot\models` por padrão. Para guardá-los em outro disco,
use `earshot models move E:\Earshot\models`: os arquivos são movidos e `Model.Directory` é atualizado.
Do mesmo jeito, o áudio é gravado em `Output.AudioDir` (padrão `%LOCALAPPDATA%\Earshot\recordings`);
`earshot recordings move E:\Earshot\recordings` muda a pasta e leva as gravações existentes junto.

Para entregar cada reunião a outra ferramenta, `Output.OnSessionComplete` é um comando que o Earshot roda
(oculto, pelo `cmd.exe`) quando a reunião termina: a transcrição foi escrita, ou o áudio foi salvo quando
`Transcription.Enabled` é `false`. Os detalhes chegam em variáveis de ambiente (`EARSHOT_SESSION_ID`,
`EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`,
`EARSHOT_DURATION_SECONDS`, `EARSHOT_TITLE`, `EARSHOT_AUDIO`, `EARSHOT_AUDIO_ME`, `EARSHOT_AUDIO_OTHERS`). Quem cria a
reunião escolhe o título, então em `EARSHOT_TITLE` os caracteres que o `cmd.exe` interpreta viram espaços; leia-o dentro
do seu script e trate-o como texto, nunca como código. Veja a
[tabela no README em inglês](README.md#handing-a-meeting-to-another-tool). Com `Transcription.Enabled = false`
o Earshot só grava: os arquivos de `Output.TranscriptAudio` ficam na pasta da sessão (`meeting.me.mp3`...)
para outra máquina transcrever, e nenhum modelo é necessário. `Trigger.StartSeconds` (padrão `0`) só inicia a
sessão depois que um app segurou o microfone por esse tempo, para que testes de microfone e mensagens de voz
curtas não virem reunião; os primeiros segundos não são gravados.

Só um Earshot observa e grava por vez: abrir outro (ou `earshot record`) com um já rodando apenas avisa que
ele já está em execução. Uma cópia iniciada com seu próprio `EARSHOT_HOME` é independente (trava,
`earshot stop` e painel próprios), então uma cópia portátil ou de teste pode rodar ao lado da instalada.

Uma instalação nova apaga o áudio depois de `Retention.Days` (30; `0` = nunca) e guarda as transcrições;
`Retention.DeleteTranscripts` apaga as transcrições também. A retenção só apaga transcrições escritas pelo Earshot,
junto com os prints, o áudio, o `.summary.md` e o `.details.json` delas
(identificadas por uma marca no arquivo), nunca outros arquivos seus na mesma pasta, e nunca gravações que
ainda não foram transcritas, inclusive as que falharam: essas esperam um `earshot retry` (ou
`earshot retry --discard`).

## Política de assinatura de código

*Situação: os arquivos das releases ainda não são assinados, e o SmartScreen do Windows pode avisar sobre eles. A
SignPath Foundation, que assina projetos de código aberto de graça, pede mais visibilidade pública do que o Earshot
tem hoje; o pedido será feito de novo quando o projeto tiver crescido. A política abaixo vale a partir da primeira
release assinada.*

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).
(Assinatura de código gratuita fornecida pela SignPath.io, certificado da SignPath Foundation.)

- **O que é assinado:** os arquivos de cada [release](https://github.com/altair-sossai/earshot/releases):
  `earshot-win-x64.exe`, `earshot-app-win-x64.exe` e `earshot-setup.exe`. Eles são gerados a partir deste
  repositório pelo GitHub Actions ([workflow de release](.github/workflows/release.yml)), nunca numa máquina
  pessoal. Componentes de terceiros mantêm as próprias assinaturas (ou nenhuma); os modelos e o runtime
  opcional da GPU NVIDIA são baixados depois, a pedido do usuário, e não fazem parte dos arquivos assinados.
- **Procedência do build:** a partir da release seguinte à `v0.1.46`, o GitHub registra qual workflow e qual commit
  geraram cada executável (um
  [atestado de artefato](https://docs.github.com/pt/actions/concepts/security/artifact-attestations)), assinado ou
  não. Para conferir um arquivo baixado, com a [CLI do GitHub](https://cli.github.com):

  ```powershell
  gh attestation verify earshot-setup.exe --repo altair-sossai/earshot --signer-workflow altair-sossai/earshot/.github/workflows/release.yml
  ```
- **Papéis da equipe:**
  - Commits e revisão: [Altair Sossai](https://github.com/altair-sossai)
  - Aprovação: [Altair Sossai](https://github.com/altair-sossai)

  Mudanças de outras pessoas (pull requests) são revisadas antes de entrar, e cada release é aprovada para
  assinatura.
- **Privacidade:** este programa não transfere nenhuma informação para outros sistemas na rede, a não ser
  quando pedido pelo usuário ou por quem o instala ou opera. O que ele baixa, e de onde, está em
  [Privacidade e consentimento](#privacidade-e-consentimento).

## Privacidade e consentimento

O Earshot grava conversas. **Avise os participantes que a reunião está sendo gravada e transcrita** e siga a
legislação aplicável (LGPD, GDPR…).

- Áudio e transcrições ficam no seu computador.
- O Earshot não envia nenhuma informação sobre você ou suas reuniões: sem telemetria, sem conta. Ele só
  acessa a rede para baixar o que precisa (e, só se você escolher um, para um provedor de IA dos detalhes das
  reuniões ou da detecção de tarefas, abaixo):
  - modelos, quando você escolhe ou baixa um (Hugging Face, GitHub);
  - atualizações: a verificação das releases no GitHub, que pode ser desligada com `Updates.AutoCheck = false`
    (ou nas *Preferências* do aplicativo);
  - o runtime opcional da GPU NVIDIA, só quando você roda `earshot gpu install` (a versão CUDA do whisper.cpp,
    do NuGet, e o runtime CUDA da NVIDIA, de developer.download.nvidia.com);
  - o modelo de linguagem opcional dos [detalhes das reuniões](#detalhes-das-reuniões), só quando você o baixa
    (o modelo, do Hugging Face, e o llama.cpp, do GitHub). Ele roda offline e não envia nada.
- Se você escolher um provedor de IA para os [detalhes das reuniões](#detalhes-das-reuniões)
  (`Details.Provider`), o texto da transcrição de cada reunião e o seu vocabulário são enviados à API desse
  provedor (Anthropic, OpenAI ou Google) com a sua chave, e valem os termos do próprio provedor. Nada é
  enviado até você escolher um provedor e salvar a chave dele.
- Com a [detecção de tarefas](docs/manual.pt-BR.md#detecção-de-tarefas) ligada (`TaskDetection.Enabled`, desligada
  por padrão) e um provedor (`TaskDetection.Provider`), as falas recém-transcritas são enviadas a esse provedor a
  cada poucos segundos **enquanto a reunião é gravada**, com a sua chave. Com `local`, a reunião é lida no seu
  computador e nada é enviado. Uma tarefa só é aberta no Codex, no Claude ou numa ferramenta sua quando você
  clica nela, com o prompt escrito e não enviado: você o lê e envia.
- `Output.OnSessionComplete` roda um comando escolhido por você quando a reunião termina. O que esse comando
  faz com a reunião (copiá-la para outro lugar, por exemplo) é decisão sua.
- Os logs (`%LOCALAPPDATA%\Earshot\logs`) só têm metadados, nunca o que foi dito.
- Entregar uma transcrição a um agente ou assistente de IA que roda na nuvem envia o conteúdo para fora do
  seu computador. Essa decisão é sua, transcrição por transcrição: confira o que a sua empresa e o cliente
  permitem.

## Solução de problemas

| Problema | O que fazer |
|---|---|
| Aviso "Transcription failed" | O áudio da reunião foi guardado. Resolva a causa mostrada em `earshot status` (em geral GPU ou espaço em disco) e clique com o botão direito no ícone → *Retry failed transcriptions*, ou rode `earshot retry`. |
| Um jogo ou chat de voz inicia gravações | Desligue-o na página Apps do aplicativo ou adicione em `Trigger.IgnoredApps` (ex.: `steam` cobre todos os jogos da Steam) ou liste seus apps de reunião em `Trigger.OnlyApps`. |
| Cada fala aparece duas vezes (*Me* e *Others*) | Você está usando alto-falantes: mantenha `Transcription.RemoveEcho = true` ou use fone. |
| Nomes e jargões errados | `earshot vocabulary add <termos>` e fixe `Transcription.Language` em vez de `auto`. |
| Transcrição lenta | Rode `earshot gpu` para ver a GPU usada; com NVIDIA, `earshot gpu install`; sem GPU, use `large-v3-turbo-q5_0`. `EARSHOT_LOG_LEVEL=Debug` registra por que um runtime foi pulado. |
| Nada é gravado | Rode `earshot devices`; confira se o app não está em `IgnoredApps`; veja `%LOCALAPPDATA%\Earshot\logs`. |
| Pessoas de mais ou de menos | Defina `Transcription.Speakers` ou ajuste `Transcription.DiarizationThreshold` (maior = menos pessoas). Se duas pessoas recebem o mesmo rótulo, experimente `Transcription.DiarizationWindowMinutes = 0` (a trilha inteira de uma vez, mais lento). |

## Compilando

Veja [Building from source](README.md#building-from-source) no README em inglês. O `earshot.exe` publicado já
traz o .NET (nada para instalar), é um arquivo único compactado, leva só as bibliotecas nativas do Windows x64 e passa por *trimming*
(partes não usadas do .NET são removidas). Ele também vem compilado antecipadamente (ReadyToRun), então um comando
abre em cerca de 0,1 s em vez de 0,4 s; ao todo, cerca de 80 MB. Contribuições são bem-vindas:
veja o [CONTRIBUTING.md](CONTRIBUTING.md) e o [código de conduta](CODE_OF_CONDUCT.md); problemas de segurança, o [SECURITY.md](SECURITY.md).

## Créditos

Bibliotecas e modelos: veja [Credits](README.md#credits). A disposição da janela do aplicativo foi inspirada no
[Handy](https://github.com/cjpais/Handy) (só a organização dos elementos; nenhum código em comum). Ícone:
[Escrever mensagem](https://www.flaticon.com/br/icone-gratis/escrever-mensagem_5911097), criado por
[Secret Studio](https://www.flaticon.com/br/autores/secret-studio) - [Flaticon](https://www.flaticon.com).

## Licença

O Earshot é distribuído sob a licença [MIT No Attribution (MIT-0)](LICENSE): faça o que quiser com ele (usar,
copiar, modificar, vender, relicenciar), sem precisar dar crédito.

Componentes de terceiros mantêm suas próprias licenças: as bibliotecas e modelos listados nos créditos (MIT,
Apache 2.0, CC BY 4.0) e o ícone, usado sob a [licença do Flaticon](https://www.flaticon.com/legal) (gratuito
com atribuição). Quem redistribuir o Earshot e não quiser essa atribuição pode trocar
`src/Earshot.Cli/favicon.ico` e `assets/favicon.png`.

# Manual do Earshot

O Earshot grava as suas reuniões online (Teams, Google Meet, Zoom, Slack, Discord...) e as transcreve
**no seu próprio computador**. Ele trabalha sozinho: quando uma reunião começa, ele grava; quando ela
termina, a transcrição aparece numa pasta, com o áudio ao lado. Nenhum robô entra na chamada e nada é
enviado para a internet.

Este manual é para quem **não é programador**: tudo é feito pela janela do Earshot, com cliques. Quem prefere
o Terminal encontra os comandos no fim, em [Para usuários técnicos](#para-usuários-técnicos).

[Read in English](manual.md) · [Leer en español](manual.es.md)

**Neste manual:** [Instalar](#instalar) · [Primeira vez](#a-primeira-vez) · [O dia a dia](#o-dia-a-dia) ·
[Ajuda](#ajuda-em-cada-opção) · [Início](#início) · [Reuniões](#reuniões) · [Gravação](#gravação) ·
[Transcrição](#transcrição) · [Modelos](#modelos) · [Pessoas](#pessoas) · [Resumos com IA](#resumos-com-ia) · [Detecção de tarefas](#detecção-de-tarefas) ·
[Arquivos](#arquivos) ·
[Preferências](#preferências) · [Sobre](#sobre) · [O ícone](#o-ícone-perto-do-relógio) ·
[As transcrições](#onde-ficam-as-transcrições) · [Com IA](#usando-com-um-assistente-de-ia) ·
[Atualizar](#atualizações) · [Desinstalar](#desinstalar) · [Privacidade](#privacidade-e-consentimento) ·
[Problemas](#problemas-comuns) · [Técnico](#para-usuários-técnicos)

> A janela fala **português (Brasil), inglês e espanhol**. Ela segue o idioma do Windows (inglês quando o
> Windows está em outro idioma) e pode ser trocada em [Preferências](#preferências). O tema claro ou escuro e a
> cor de destaque também seguem o Windows até você escolher os seus.

## Para que serve

- **Você não precisa lembrar de gravar.** O Earshot percebe sozinho quando um aplicativo de reunião começa a
  usar o microfone.
- **Grava os dois lados da conversa:** a sua voz (o microfone) e a dos outros (o som que sai do computador).
- **Transforma em texto**, com o horário de cada fala e quem falou (*Eu*, *Pessoa 1*, *Pessoa 2*... ou o nome
  de quem você ensinou ao Earshot).
- **Tudo fica no seu computador.** A internet só é usada para baixar o reconhecimento de fala e as atualizações.
- **Depois**, você pode pesquisar o que foi dito, reouvir um trecho ou entregar a transcrição a um assistente
  de IA para fazer a ata, a lista de tarefas e as dúvidas a confirmar.

## Instalar

1. Baixe o **`earshot-setup.exe`** da [última versão](https://github.com/altair-sossai/earshot/releases/latest).
2. Abra o arquivo. Se o Windows mostrar *"O Windows protegeu o computador"*, clique em **Mais informações →
   Executar assim mesmo**. O aviso aparece porque o instalador não tem assinatura digital paga, não por
   haver algo errado.
3. Avance as telas. Não precisa de senha de administrador: o Earshot é instalado só para o seu usuário.
4. No fim, deixe marcado **Abrir o Earshot**.

Você precisa de Windows 10 ou 11 (64 bits) e de uns 2 GB livres. Uma placa de vídeo deixa a transcrição bem
mais rápida, mas não é obrigatória.

Depois de instalado, o Earshot aparece no menu Iniciar e na área de trabalho como **Earshot**.

## A primeira vez

São três passos rápidos. Na dúvida, deixe tudo como está e clique em **Continuar**: as respostas sugeridas servem
para a maioria das pessoas, e tudo pode ser mudado depois. O reconhecimento de fala (cerca de 1 GB, só uma vez) é
baixado enquanto você responde; a parte de baixo da janela mostra quanto falta.

![O primeiro passo da configuração: os idiomas](images/pt-BR/app-setup.jpg)

| Passo | O que pergunta |
|---|---|
| **1. Idiomas** | *Idioma do aplicativo*: muda a janela na hora. *Idioma falado nas reuniões*: pode ser outro; escolher dá um texto melhor do que *Detectar automaticamente*. Em **Avançado**, o reconhecimento de fala (já escolhido para o seu computador) e *Separar quem falou*. |
| **2. Assistente de IA** | Se você usa **Claude**, **Codex**, **ChatGPT** ou outro. O Claude e o Codex já ficam conectados: pesquisam e leem suas reuniões quando você pedir. Com **Nenhum por enquanto**, não falta nada: gravar e transcrever nunca precisam de um. *Resumo de cada reunião* escreve o assunto e um resumo no seu próprio computador, de graça (mais 3 GB, baixados enquanto você já usa o Earshot). |
| **3. Suas reuniões** | A *Pasta das transcrições*, por quanto tempo guardar o áudio (30 dias) e as transcrições (para sempre), e *Iniciar com o Windows*. |

![O segundo passo: o assistente de IA](images/pt-BR/app-setup-assistant.jpg)

Clique em **Começar a usar** e pronto: o Earshot já está esperando a próxima reunião.

Fechou a janela ou ficou sem internet no meio? Abra o Earshot de novo: a configuração volta e o download continua
de onde parou.

## O dia a dia

Você não precisa fazer nada. Entre nas reuniões como sempre: o Earshot grava, e alguns segundos depois do fim
da chamada a transcrição está pronta.

- **Pode fechar a janela.** Quem grava é o Earshot em segundo plano (o [ícone perto do relógio](#o-ícone-perto-do-relógio));
  a janela é só para ver e configurar. Para abri-la de novo, use o atalho **Earshot** do menu Iniciar ou dê dois
  cliques no ícone perto do relógio.
- **Só uma janela do Earshot fica aberta por vez.** Se você abrir o Earshot de novo, a janela que já estava
  aberta vem para a frente.
- **Toda mudança vale na hora**, sem salvar nem reiniciar. Para as poucas opções que precisam reiniciar, uma
  barra no topo oferece reiniciar o Earshot.

As páginas à esquerda seguem o que você costuma precisar: **Início** e **Reuniões** para o dia a dia. Abaixo
delas, em **Configurações**: **Gravação**, **Transcrição**, **Modelos** e **Pessoas** para o que é gravado e
como vira texto; **Resumos com IA** para o assunto, as tags e o resumo de cada reunião; **Arquivos** para onde
tudo fica guardado; **Preferências** para a própria janela; e **Sobre**. Cada página de configurações abre com o
nome dela e uma frase sobre para que serve.

## Ajuda em cada opção

Toda opção tem um **?** redondo ao lado do nome. Pare o mouse em cima (ou clique, ou chegue nele com **Tab** e
aperte **Enter**) para ler o que a opção faz, quando mudar e o valor de costume. **Esc** fecha. Leitores de tela
leem o mesmo texto.

![A ajuda ao lado de uma opção](images/pt-BR/app-help.jpg)

## Início

É a página que abre primeiro. Em cima, o quadro **Agora** mostra o que o Earshot está fazendo.

![Início, esperando uma reunião](images/pt-BR/app-home.jpg)

Durante uma reunião, ele mostra o nome do aplicativo, há quanto tempo está gravando e dois medidores: **Você**
(o seu microfone) e **Outros** (o som do computador). Se os medidores se mexem quando alguém fala, está tudo
certo.

![Início, gravando uma reunião](images/pt-BR/app-home-recording.jpg)

| Botão | O que faz |
|---|---|
| **Descartar** | Para de gravar esta reunião e apaga o que foi gravado (pergunta antes). O Earshot continua esperando a próxima. |
| **Pausar 1 h** / **Retomar** | Não grava nada por uma hora / volta a gravar antes disso. |
| **Iniciar** | Aparece quando o Earshot está parado: liga de novo a gravação automática. |
| **Abrir última transcrição** | Abre a transcrição mais recente. |
| **Abrir pasta das transcrições** | Abre a pasta com todas elas. |

Depois de uma reunião, o quadro mostra a transcrição em andamento, com uma barra de progresso. Se uma
transcrição falhar, aparece um aviso vermelho com o botão **Tentar de novo** (o áudio fica guardado, nada se
perde).

Mais abaixo, **Reuniões recentes** lista as cinco últimas, com **Abrir**; **Ver todas** leva à página Reuniões.

## Reuniões

Todas as reuniões transcritas, da mais nova para a mais antiga.

![Página Reuniões](images/pt-BR/app-meetings.jpg)

**Para achar a reunião em que algo foi dito**, digite na caixa de pesquisa. A pesquisa ignora acentos e
maiúsculas e mostra cada fala encontrada, com o horário e quem falou. Use o filtro ao lado para pesquisar só
hoje, nos últimos 7 dias ou nos últimos 30 dias.

![Pesquisando nas reuniões](images/pt-BR/app-search.jpg)

Cada reunião também pode mostrar seus **detalhes**: um assunto (no lugar do título da janela), um resumo curto,
as pessoas que participaram e algumas tags. **Clique numa tag** para ver as outras reuniões com ela. Os detalhes
vêm do resumo do seu assistente de IA ou de um modelo de linguagem, no seu computador ou num provedor de IA que
você escolher (veja [Resumos com IA](#resumos-com-ia)); a pesquisa também procura neles.

Em cada reunião:

| Botão | O que faz |
|---|---|
| **Abrir** | Abre a transcrição. |
| Ícone de etiqueta | Escreve (de novo) os detalhes desta reunião, com quem você escolheu na página Resumos com IA (quando estiver pronto lá). |
| Ícone de documento | Abre o resumo, quando existe (feito por um assistente de IA, veja [Com IA](#usando-com-um-assistente-de-ia)). |
| Ícone de pessoa | Vai para a página Pessoas para ensinar a voz de alguém desta reunião. |
| Ícone de pasta | Mostra o arquivo na pasta. |

## Gravação

Quando o Earshot grava e o que ele grava.

![Página Gravação](images/pt-BR/app-recording.jpg)

| Seção | O que dá para fazer |
|---|---|
| **Quando gravar** | *Iniciar com o Windows*. *Modo de gravação*: automático, quando uma reunião usa o microfone, ou sempre. *Começar depois de*: ignora testes de microfone e áudios curtos. *Esperar antes de encerrar*: não corta a reunião numa pausa. *Deixar essa espera fora da gravação*: termina a reunião quando o app solta o microfone, para a sala depois da chamada não ser transcrita (desligado por padrão). *Reunião mais curta*: descarta gravações muito curtas. |
| **O que gravar** | O *Microfone* (*O mesmo do app da reunião* ou um específico) e *Gravar as outras pessoas* (deixe ligado: é assim que a voz dos outros é gravada). O Earshot grava o microfone que o app da reunião está usando, mesmo que não seja o padrão do Windows, e acompanha a troca durante a chamada (do microfone de mesa para o headset). *Usar a caixa de som ou o fone do app da reunião* (desligado por padrão) faz o mesmo com as outras pessoas: grava a caixa de som ou o fone em que o app toca a chamada, em vez da saída padrão do Windows; ligue se as outras pessoas saírem mudas na gravação (um headset escolhido só no Teams). |
| **Capturas de tela** | Liga ou desliga as capturas durante reuniões, a *Combinação de teclas* (padrão `Shift + Win + X`) e o *Som de câmera*. |

### Capturas de tela durante a reunião

Apareceu algo na tela que vale guardar (um slide, uma planilha)? Aperte **`Shift + Win + X`**. Um "clique"
suave e uma borda azul em volta da janela confirmam. A captura entra na transcrição no minuto em que foi
tirada.

## Apps

Os apps em que você teve reuniões, um por linha.

![Página Apps](images/pt-BR/app-apps.jpg)

- **Nome que aparece**: como o Earshot chama o app nas listas e nos avisos. Escreva o seu ("Reuniões do trabalho")
  ou deixe vazio para voltar ao do Earshot. Os arquivos continuam com o nome curto.
- **Gravar**: desligue para um app que nunca deve iniciar uma gravação (um jogo, um chat de voz).
- **Ignorar outro app**: para um programa que ainda não está na lista. Basta parte do nome: `steam` cobre todos os
  jogos da Steam. Um app coberto assim diz por causa de qual item é ignorado; ligue esse item para voltar a gravar.

## Transcrição

Como a fala vira texto.

![Página Transcrição](images/pt-BR/app-transcription.jpg)

- **Transcrever as reuniões** (desligado, o Earshot só grava o áudio); **Idioma das reuniões**; **Transcrever
  durante a gravação** (a transcrição fica pronta logo depois do fim); **Continuar transcrevendo na bateria** (desligado, o
  notebook na bateria espera ser ligado na tomada e então recupera o atraso). **Modelo em uso** mostra o modelo;
  **Alterar...** leva à página Modelos.
- Em **Precisão**: o **Vocabulário**, nomes que saem errados (clientes, sistemas, siglas): digite um e clique
  em *Adicionar*. **Contexto**: uma frase sobre o assunto das suas reuniões. **Pular silêncios**, **Remover
  frases inventadas** e **Remover eco**: deixe ligados.

## Modelos

O modelo é o que transforma voz em texto. Modelos maiores erram menos, porém são mais lentos. Eles rodam no seu
computador: nada vai para a internet.

![Página Modelos](images/pt-BR/app-models.jpg)

- **Baixar** baixa um modelo; **Usar** passa a usá-lo a partir da próxima reunião. O que está em uso tem a
  etiqueta **Em uso**.
- **Sem placa de vídeo**, **large-v3-turbo-q5_0** é a melhor escolha: quase a mesma precisão, bem mais rápido.
- Em **Velocidade**, *Usar a placa de vídeo* transcreve muitas vezes mais rápido. Qualquer placa funciona; em
  placas NVIDIA, **Instalar...** (um download, uma vez) deixa ainda mais rápido. *Pasta dos modelos* mostra onde
  eles ficam.

Os modelos de linguagem que escrevem os resumos das reuniões ficam na página [Resumos com IA](#resumos-com-ia).

## Pessoas

Quem disse o quê. Com **Separar quem falou** ligado, os outros participantes aparecem como *Pessoa 1*,
*Pessoa 2*... Para ver **nomes de verdade**, ensine ao Earshot a voz das pessoas que costumam estar nas suas
reuniões.

![Página Pessoas](images/pt-BR/app-people.jpg)

| Seção | O que dá para fazer |
|---|---|
| **Quem falou** | *Separar quem falou*; *Número de pessoas* (0 = o Earshot descobre; se você sabe quantas pessoas falam, informe); *Sensibilidade da separação*; *Várias pessoas no meu microfone* (uma sala de reunião com um só microfone). Os *Modelos de pessoas* (cerca de 32 MB) são necessários para tudo isso; **Baixar** busca os modelos. |
| **Nomes no texto** | *Seu nome* (padrão: *Eu*); *Os outros, juntos* (padrão: *Outros*); *Pessoas desconhecidas* (`Pessoa {n}` vira *Pessoa 1*, *Pessoa 2*...); *Certeza do reconhecimento*. |
| **Vozes que o Earshot conhece** | As vozes já ensinadas. O botão de lixeira esquece uma. |
| **Ensinar uma voz** | Veja abaixo. |

Para ensinar uma voz:

1. Em **Nome**, digite o nome da pessoa (por exemplo, *Ana*).
2. Em **De uma reunião**, escolha uma reunião em que ela falou bastante.
3. Em **Quem é no texto**, escolha como ela aparece naquela transcrição (por exemplo, *Pessoa 2*). Na dúvida,
   abra a transcrição e confira.
4. Clique em **Aprender**.

A partir daí, quando a voz da Ana for reconhecida, as novas transcrições mostram **Ana** em vez de *Pessoa N*.
Ensinar a mesma pessoa a partir de outra reunião deixa o reconhecimento mais confiável. Também dá para usar
**um arquivo de áudio** só com a voz da pessoa (20 segundos ou mais): **De um arquivo de áudio → Escolher
arquivo...**.

Para aprender a partir de uma reunião, o Earshot precisa da gravação original: deixe **Guardar as gravações**
ligado (página Arquivos). Só uma "impressão digital" numérica da voz é guardada, nunca o áudio.

## Resumos com IA

O Earshot pode dar a cada reunião um **assunto**, algumas **tags**, as **pessoas** que participaram e um
**resumo curto**. Eles aparecem embaixo de cada reunião na página Reuniões, e a pesquisa também os encontra.

![Página Resumos com IA](images/pt-BR/app-ai.jpg)

A linha no topo diz, numa frase, se os resumos estão ligados e quem os escreve. Se faltar algo (um modelo para
baixar, uma chave para salvar), ela diz o quê.

**Detalhes das reuniões**

- *Escrever depois de cada reunião*: alguns segundos depois que cada transcrição fica pronta, os detalhes dela
  são escritos.
- *Mostrar na lista de Reuniões*: desligue para uma lista mais curta (nada é apagado).
- *Reuniões anteriores* → **Escrever detalhes** faz o mesmo para todas as reuniões que ainda não têm. **Parar**
  interrompe.

**Quem escreve**: clique num dos quatro cartões.

- **Este computador**: grátis e privado, nada sai do computador. Baixe um modelo de linguagem na lista que
  aparece (o **qwen3.5-4b**, de 3 GB, é o recomendado; funciona também sem placa de vídeo, só que mais devagar)
  e clique em **Usar**. *Usar a placa de vídeo* faz levar segundos em vez de minutos.
- **Anthropic (Claude)**, **OpenAI (GPT)** ou **Google (Gemini)**: costumam dar resumos melhores, mas **o texto
  de cada transcrição é enviado para essa empresa**, que cobra na sua conta. O aviso amarelo diz exatamente o
  que é enviado. Depois, dois passos:
  1. **Chave de API**: clique em **Obter chave** (abre o site da empresa), crie uma chave lá, cole na caixa e
     clique em **Salvar** (ou aperte **Enter**). O Earshot a guarda criptografada no Gerenciador de Credenciais
     do Windows, só neste computador, e daí em diante mostra só os últimos caracteres (por exemplo *…x9F2*).
     Ela nunca é gravada nos arquivos nem nos registros do Earshot. **Testar** confere se ela funciona,
     **Trocar** cola uma nova, e a lixeira a remove deste computador.
  2. **Modelo**: escolha um da lista. Cada um mostra quanto custa, mais ou menos, uma hora de reunião; mesmo os
     mais baratos se saem bem aqui. **Outro modelo** aceita qualquer nome de modelo que a empresa ofereça, e
     **Carregar meus modelos** lista os que a sua chave pode usar.

  Defina um limite de gastos no site da empresa. Se a empresa falhar, a reunião só fica sem resumo.

Um modelo pequeno neste computador vai bem no assunto e nas tags, mas o resumo às vezes atribui uma fala à
pessoa errada, porque ele não sabe quem é cada "Pessoa".

**Agentes de IA**

- *Usar os resumos dos agentes*: quando um agente de IA (Claude Code, Codex...) analisa uma reunião com a skill
  do Earshot, ele salva um resumo ao lado da transcrição. Esses detalhes costumam ser os melhores, então são
  eles que aparecem.
- *Pesquisar pelo Claude* e *Pesquisar pelo Codex*: clique em **Conectar** e ele passa a pesquisar e ler suas
  reuniões quando você pedir ("o que decidimos na segunda?"). Se ele estiver aberto, feche e abra de novo.
  **Desconectar** desfaz. Ele não consegue mudar nem apagar nada, e nada é enviado até você pedir.
  *Conectado só em: aplicativo Claude* (ou Claude Code) quer dizer que o outro ainda não pesquisa: clique em
  **Conectar** para fazer o que falta.
- *Pesquisar por outra ferramenta*: **Copiar** copia o que o Cursor, o VS Code e outras precisam nas
  configurações de MCP delas.

## Detecção de tarefas

**Desligada por padrão**: ligue na página **Tarefas com IA** (em Configurações). Com ela desligada, o Earshot
funciona exatamente como no resto deste guia.

Enquanto uma reunião é gravada, o Earshot pode apontar as **tarefas** que as pessoas pedem ou assumem ("pega a
planilha de faturamento e adiciona uma coluna *último vencimento*"). Alguns segundos depois de dita, a tarefa
aparece como um cartão na página **Tarefas** (e numa notificação junto ao relógio, que abre a página
ao ser clicada). **Nada é feito sozinho**: cada cartão tem botões que **enviam a tarefa ao app do Codex ou ao app
do Claude**, já escrita na caixa de mensagem e **não enviada**. Você lê, completa o que faltar e envia por lá; a
conversa continua naquele app. Nenhum terminal é aberto.

![Página Tarefas](images/pt-BR/app-tasks.jpg)

Em cada cartão: o que fazer, quando foi dito e por quem, as palavras que pediram, e o que o agente vai perguntar
antes (qual arquivo? qual ambiente?). Os botões:

| Botão | O que faz |
|---|---|
| **Codex** / **Claude** / suas ferramentas | Abre aquele app (ou a sua ferramenta) com o prompt escrito, na pasta da tarefa. O primeiro, em destaque, é o *Botão principal*. O prompt também é copiado. |
| **Copiar** | Copia o prompt, para colar onde quiser. |
| **Descartar** | Deixa a tarefa de lado (**Restaurar** traz de volta). |

Ao lado da reunião em gravação, um botão liga/desliga a detecção **só naquela reunião**. Durante a reunião, o
atalho **Shift+Win+K** diz "tem uma tarefa aqui": um cartão aparece na hora e o minuto e meio anterior é lido de novo
para preenchê-lo.

**Configurações** (página **Tarefas com IA**)

![Página Tarefas com IA](images/pt-BR/app-tasksettings.jpg)

- *Modelo de linguagem*: **O mesmo dos Resumos com IA** (o provedor e a chave da página
  [Resumos com IA](#resumos-com-ia), com um modelo rápido: o Claude Haiku 5.5 custa cerca de US$ 0,10 por hora de
  reunião) ou **Este computador** (nada sai do computador, mais lento). Com um provedor, **as falas recém-transcritas
  são enviadas a ele a cada poucos segundos** enquanto a reunião acontece; o áudio nunca é enviado.
- *Sensibilidade*: estrita (só pedidos claros), normal, ou ampla (também sugestões que alguém aceitou).
- *Notificações*: uma por tarefa, uma quando a reunião termina, ou nenhuma.
- *Guardar as tarefas por (dias)*: depois desses dias a lista de tarefas de uma reunião é apagada, mesmo que a
  transcrição continue (30 por padrão; 0 guarda enquanto a transcrição existir).
- *Botão do Codex* e *Botão do Claude*: mostram ou escondem cada um. *O Claude abre*: a aba Code na pasta, ou um chat.
- **Outras ferramentas**: um botão seu em cada tarefa, com um nome e um link que abre a sua ferramenta com o prompt.
  Coloque `{prompt}` onde o prompt entra (também `{folder}` e `{title}`), por exemplo
  `https://chatgpt.com/?q={prompt}`. Só links são aceitos, nunca um arquivo ou programa. Com um link da web o prompt
  vai no endereço: esse site o recebe, e ele fica no histórico do navegador.
- *Botão principal*: o primeiro botão, em destaque (só um dos que aparecem). *Pasta padrão* e **Projetos** (nome,
  pasta e palavras como um cliente ou sistema): o modelo sugere o projeto de cada tarefa, e o agente abre na pasta
  dele.
- *Prompt enviado ao agente*: o texto que o agente recebe; **Restaurar o padrão** volta ao original.
- *Ler a cada (segundos)*: com a detecção ligada, a reunião é transcrita a cada 15 segundos em vez de a cada 2
  minutos, logo após cada pausa, então uma tarefa costuma aparecer **15 a 30 segundos** depois de dita. A
  transcrição final é a mesma.

Na primeira vez que o Codex abre numa pasta em que ainda não confia, ele pergunta: responda **sim**, ou ele
descarta o prompt (que continua copiado). As tarefas de cada reunião são um arquivo ao lado da transcrição
(`<nome>.tasks.json`; durante a reunião, `tasks.json` na pasta da gravação); não há banco de dados. O arquivo é
apagado depois de *Guardar as tarefas por*, ou junto com a transcrição pela limpeza da página
[Arquivos](#arquivos), o que vier primeiro.

## Arquivos

Onde tudo fica guardado, e por quanto tempo.

![Página Arquivos](images/pt-BR/app-files.jpg)

| Seção | O que dá para fazer |
|---|---|
| **Transcrições** | A *Pasta das transcrições* (**Alterar...**) e qual *Áudio junto do texto* (a reunião inteira num arquivo, por padrão). |
| **Gravações** | *Guardar as gravações* (necessário para ensinar vozes a partir de uma reunião e para transcrevê-la de novo) e onde elas ficam. |
| **Limpeza** | Depois de quantos dias o que é antigo é apagado (padrão: 30; 0 = nunca), e o quê: as gravações, os MP3, as transcrições. Um Earshot novo apaga o áudio antigo e guarda as transcrições para sempre (sem o link para o MP3 que foi apagado). Só é apagado o que o próprio Earshot criou. |
| **Arquivos do Earshot** | Abre o arquivo de configurações (todas as opções, inclusive as que não aparecem na janela) e os registros, úteis para entender um problema. |

## Preferências

Como a janela aparece e fala com você.

![Página Preferências](images/pt-BR/app-preferences.jpg)

| Seção | O que dá para fazer |
|---|---|
| **Aparência** | *Idioma* (Igual ao Windows, Português (Brasil), English, Español: a janela reabre nesta página no idioma novo). *Tema*: claro, escuro ou igual ao Windows. *Cor de destaque*: a cor dos botões e da página selecionada, a do Windows ou uma da lista. O texto sobre ela sempre fica legível. |
| **Notificações** | *Avisos do Windows* quando uma gravação começa e quando uma transcrição fica pronta. |
| **Atualizações** | *Procurar atualizações* e *Instalar atualizações automaticamente* (vem desligado; só quando não há reunião acontecendo). |
| **Avançado** | *Comando após cada reunião* roda um programa ou script seu sempre que uma transcrição fica pronta (para copiá-la para outro lugar automaticamente). Deixe vazio se não souber. |

Conectar o Claude ou o Codex às suas reuniões fica na página [Resumos com IA](#resumos-com-ia), em **Agentes de IA**.

Com *Igual ao Windows*, uma mudança no Windows (**Configurações → Personalização → Cores**) aparece na janela
na hora.

## Sobre

A versão instalada, links para este manual, a página do projeto, relatar um problema e as novidades de cada
versão, e os créditos.

![Página Sobre](images/pt-BR/app-about.jpg)

No rodapé de todas as páginas ficam o estado atual (à esquerda), o modelo em uso e, à direita,
**Procurar atualizações** com a versão instalada.

## O ícone perto do relógio

Mesmo com a janela fechada, o Earshot fica na área de notificação, ao lado do relógio (se não o vir, clique
na setinha **^**).

| O ícone mostra | Quer dizer |
|---|---|
| Só o ícone | Esperando uma reunião. |
| Ponto vermelho | Gravando uma reunião. |
| Selo laranja que vai enchendo | Transcrevendo uma reunião que acabou. |
| Selo cinza de pausa | A gravação está pausada. |

Dê dois cliques no ícone para abrir a janela do Earshot. Com o **botão direito**, o menu (em inglês) tem
**Open Earshot** (abre a janela), atalhos para abrir a última transcrição e a pasta, descartar a reunião atual,
pausar por 1 hora e **Exit Earshot** (fecha o Earshot: as reuniões deixam de ser gravadas até você abri-lo de
novo).

## Onde ficam as transcrições

Na pasta que você escolheu, uma pasta por dia e um arquivo por reunião:

```text
2026-12-04\
  1400-ms-teams-revisao-do-contrato.md     <- a transcrição
  1400-ms-teams-revisao-do-contrato.mp3    <- o áudio da reunião
```

O arquivo `.md` é texto simples: abre no Bloco de Notas, no VS Code, no Obsidian ou em qualquer editor. Cada
fala traz o horário e quem falou:

```markdown
**[00:00:05] Pessoa 1:** Bom dia. Podemos começar pela integração de pagamentos?
**[00:00:11] Eu:** Claro. A API precisa estar pronta até o fim de janeiro.
```

Achou um trecho estranho? Dê play no `.mp3` no mesmo horário: o reconhecimento de voz às vezes erra nomes e
números (o [Vocabulário](#transcrição) ajuda).

## Usando com um assistente de IA

As transcrições são ótimas para pedir a um assistente (ChatGPT, Claude, Gemini, Copilot...): anexe o arquivo
`.md` e peça, por exemplo:

> Esta é a transcrição automática de uma reunião (pode ter erros de reconhecimento de voz). "Eu" sou eu. Me
> dê um resumo curto, as decisões, as tarefas que preciso fazer, os prazos e as dúvidas para confirmar.

Lembre que enviar uma transcrição para um assistente na nuvem tira o conteúdo do seu computador: confira o
que a sua empresa e os participantes permitem.

## Atualizações

Quando há uma versão nova, um aviso aparece no alto da janela: clique em **Atualizar**. Você também pode procurar a
qualquer momento em **Procurar atualizações**, no rodapé. O Earshot sempre pergunta antes de instalar. A janela se fecha e abre de novo já na versão nova. Se preferir não se preocupar com isso, ligue
**Instalar atualizações automaticamente** (página Preferências, vem desligado): o Earshot passa a se atualizar
sozinho, só quando não há reunião acontecendo. Você também pode baixar e rodar o instalador novo por
cima: as suas configurações e reuniões continuam lá.

## Desinstalar

**Configurações do Windows → Aplicativos → Aplicativos instalados → Earshot → Desinstalar.**

O desinstalador fecha o Earshot, desconecta o Claude e o Codex das suas reuniões, tira deles a skill de reuniões (a não ser que você a tenha mudado) e remove o programa. Por padrão ele **mantém** as configurações, os modelos
baixados, as vozes e as gravações, para o caso de você instalar de novo. Para apagar isso também, marque
**Apagar também configurações, modelos, vozes e gravações**. As suas **transcrições nunca são apagadas** pelo
desinstalador: apague a pasta delas você mesmo, se quiser.

## Privacidade e consentimento

- **Avise os participantes** de que a reunião está sendo gravada e transcrita, e siga as regras da sua empresa
  e a lei (LGPD, GDPR...).
- O áudio e as transcrições ficam no seu computador. O Earshot só acessa a internet para baixar modelos e
  verificar atualizações, a não ser que você escolha um provedor de IA na página
  [Resumos com IA](#resumos-com-ia): aí o texto de cada transcrição é enviado para esse provedor. Com a
  [detecção de tarefas](#detecção-de-tarefas) ligada e um provedor escolhido, as falas recém-transcritas são
  enviadas a ele durante a reunião. O Claude ou o Codex, se [conectados](#resumos-com-ia), só leem suas reuniões
  quando você pede, e o que eles leem vai para a empresa que os faz.
- Os registros do Earshot (logs) nunca guardam o que foi dito.

## Problemas comuns

| Problema | O que fazer |
|---|---|
| A configuração ou um modelo diz que está sem conexão | Verifique a internet e tente de novo: o download continua de onde parou. Numa rede de empresa, pergunte se o `huggingface.co` está bloqueado. |
| A reunião não foi gravada | Na página Início, veja se o quadro **Agora** não está parado ou pausado. Na página Gravação, confira o **Microfone**; na página Apps, veja se o app não está desligado. |
| Apareceu "não puderam ser transcritas" | O áudio foi guardado. Clique em **Tentar de novo** na página Início. Se falhar de novo, abra os **Registros** (página Arquivos); em geral é falta de espaço em disco. |
| Cada fala aparece duas vezes (Eu e Outros) | Você está usando caixas de som: use fone de ouvido, ou deixe **Remover eco** ligado (página Transcrição). |
| Nomes e termos saem errados | Adicione-os ao **Vocabulário** e escolha o **Idioma das reuniões** certo (página Transcrição). |
| A transcrição demora muito | Sem placa de vídeo, use o modelo **large-v3-turbo-q5_0** (página Modelos). Com NVIDIA, instale *Usar a placa de vídeo* (página Modelos). |
| Pessoas de mais ou de menos | Informe o **Número de pessoas** (página Pessoas). |
| Um jogo ou outro app inicia gravações | Desligue **Gravar** para o app na página Apps. |
| Testes de microfone viram gravações | Aumente **Começar depois de** (página Gravação), por exemplo para 15 segundos. |
| As reuniões ficam sem assunto nem resumo | Veja a linha no topo da página **Resumos com IA**: ela diz o que falta (um modelo para baixar, uma chave para salvar). Com um provedor, clique em **Testar** ao lado da chave. |
| O resumo atribui falas à pessoa errada | Ensine as vozes (página Pessoas), ou escolha um provedor de IA (página Resumos com IA). |

Ainda com problema? Abra uma [issue no GitHub](https://github.com/altair-sossai/earshot/issues) contando o que
aconteceu (sem colar o conteúdo das reuniões). Os registros ficam em `%LOCALAPPDATA%\Earshot\logs`.

## Para usuários técnicos

O Earshot são dois programas instalados lado a lado:

- **`earshot.exe`**, a linha de comando. É ele que grava: roda em segundo plano (`earshot run --background`),
  com o ícone perto do relógio.
- **`earshot-app.exe`**, a janela descrita neste manual. Ela não grava nada: mostra e controla o gravador do
  `earshot.exe` e edita o mesmo arquivo de configurações.

Por isso os dois nunca gravam a mesma reunião duas vezes, e só uma janela fica aberta por vez: abrir a janela
fecha o painel do Terminal (`earshot run`), e abrir qualquer um dos dois de novo traz para a frente o que já
estava aberto. *Iniciar com o Windows* registra o mesmo comando nos dois. Tudo o que a janela faz também pode
ser feito no Terminal:

| Na janela | No Terminal |
|---|---|
| Primeira configuração | `earshot config` |
| Mudar uma opção | `earshot config set Transcription.Language pt` (`earshot config show` lista todas) |
| Idioma da janela | `EARSHOT_LANG=pt`, `en` ou `es` (variável de ambiente; vale mais que o Windows e as Preferências) |
| Pesquisar | `earshot search "nota fiscal" --since 7d` |
| Pessoas (vozes) | `earshot voices add Ana --transcript <arquivo.md> --speaker "Pessoa 2"` · `earshot voices` · `earshot voices remove Ana` |
| Modelos | `earshot models download large-v3-turbo-q5_0 --use` · `earshot gpu install` |
| Vocabulário | `earshot vocabulary add Braskem "Nota do Milhão"` |
| Iniciar com o Windows | `earshot startup enable` / `disable` |
| Atualizar | `earshot update` |
| Estado e problemas | `earshot status` · `earshot devices` · `earshot retry` |
| Detecção de tarefas numa reunião gravada | `earshot tasks replay <pasta ou ID da reunião> [--speed 4]` (grava em outro lugar; não altera nada) |

O [README](../README.pt-BR.md) explica cada comando, a arquitetura, as integrações com agentes de IA
(`earshot connect`, `earshot skill install`, `earshot mcp`) e como compilar o projeto.

---

A disposição da janela do Earshot foi inspirada no [Handy](https://github.com/cjpais/Handy) (só a organização
dos elementos na tela; o código não tem relação com o dele).

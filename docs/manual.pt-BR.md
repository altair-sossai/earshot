# Manual do Earshot

O Earshot grava as suas reuniões online (Teams, Google Meet, Zoom, Slack, Discord...) e as transcreve
**no seu próprio computador**. Ele trabalha sozinho: quando uma reunião começa, ele grava; quando ela
termina, a transcrição aparece numa pasta, com o áudio ao lado. Nenhum robô entra na chamada e nada é
enviado para a internet.

Este manual é para quem **não é programador**: tudo é feito pela janela do Earshot, com cliques. Quem prefere
o Terminal encontra os comandos no fim, em [Para usuários técnicos](#para-usuários-técnicos).

[Read in English](manual.md)

**Neste manual:** [Instalar](#instalar) · [Primeira vez](#a-primeira-vez) · [O dia a dia](#o-dia-a-dia) ·
[Geral](#página-geral) · [Reuniões](#página-reuniões) · [Vozes](#página-vozes) · [Modelos](#página-modelos) ·
[Avançado](#página-avançado) · [Sobre](#página-sobre) · [O ícone](#o-ícone-perto-do-relógio) ·
[As transcrições](#onde-ficam-as-transcrições) · [Com IA](#usando-com-um-assistente-de-ia) ·
[Atualizar](#atualizações) · [Desinstalar](#desinstalar) · [Privacidade](#privacidade-e-consentimento) ·
[Problemas](#problemas-comuns) · [Técnico](#para-usuários-técnicos)

## Para que serve

- **Você não precisa lembrar de gravar.** O Earshot percebe sozinho quando um aplicativo de reunião começa a
  usar o microfone.
- **Grava os dois lados da conversa:** a sua voz (o microfone) e a dos outros (o som que sai do computador).
- **Transforma em texto**, com o horário de cada fala e quem falou (*Eu*, *Pessoa 1*, *Pessoa 2*... ou o nome
  de quem você ensinou ao Earshot).
- **Tudo fica no seu computador.** A internet só é usada para baixar o modelo de voz e as atualizações.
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

Na primeira vez, o Earshot faz poucas perguntas. Na dúvida, deixe como está e clique em **Baixar e começar**:
as respostas sugeridas servem para a maioria das pessoas.

![A janela de boas-vindas do Earshot](images/app-setup.jpg)

| Opção | O que significa |
|---|---|
| **Idioma** | O idioma das suas reuniões. |
| **Modelo** | O "cérebro" que transforma voz em texto. Com placa de vídeo, fique com o sugerido. Sem placa de vídeo (ou num notebook simples), escolha **large-v3-turbo-q5_0**, que é mais leve. |
| **Separar quem falou** | Ligado, os outros participantes aparecem como *Pessoa 1*, *Pessoa 2*... em vez de todos juntos como *Outros*. |
| **Pasta das transcrições** | Onde as transcrições vão aparecer. Escolha uma pasta fácil de achar. |
| **Iniciar com o Windows** | Ligado, o Earshot começa sozinho quando você entra no Windows, e você nunca esquece de abrir. |

O Earshot baixa o modelo uma única vez (cerca de 1 GB; alguns minutos, conforme a sua internet) e abre a
janela principal. Pronto: ele já está esperando a próxima reunião.

> Passe o mouse sobre o **ⓘ** ao lado de qualquer opção, em qualquer página, para ver uma explicação.

## O dia a dia

Você não precisa fazer nada. Entre nas reuniões como sempre: o Earshot grava, e alguns segundos depois do fim
da chamada a transcrição está pronta.

- **Pode fechar a janela.** Quem grava é o Earshot em segundo plano (o [ícone perto do relógio](#o-ícone-perto-do-relógio));
  a janela é só para ver e configurar. Para abri-la de novo, use o atalho **Earshot** do menu Iniciar ou dê dois
  cliques no ícone perto do relógio.
- **Só uma janela do Earshot fica aberta por vez.** Se você abrir o Earshot de novo, a janela que já estava
  aberta vem para a frente.

## Página Geral

É a página que abre primeiro. Em cima, o quadro **Agora** mostra o que o Earshot está fazendo.

![Página Geral, esperando uma reunião](images/app-general.jpg)

Durante uma reunião, ele mostra o nome do aplicativo, o tempo gravado e dois medidores: **Você** (o seu
microfone) e **Outros** (o som do computador). Se os medidores se mexem quando alguém fala, está tudo certo.

![Página Geral, gravando uma reunião](images/app-recording.jpg)

| Botão | O que faz |
|---|---|
| **Descartar** | Para de gravar esta reunião e apaga o que foi gravado (pede confirmação). O Earshot continua esperando a próxima. |
| **Pausar 1 h** / **Retomar** | Não grava nada por uma hora / volta a gravar antes disso. |
| **Iniciar** | Aparece quando o Earshot está parado: liga a gravação automática de novo. |
| **Abrir última transcrição** | Abre a transcrição mais recente. |
| **Abrir pasta das transcrições** | Abre a pasta com todas elas. |

Depois da reunião, o quadro mostra a transcrição em andamento, com uma barra de progresso. Se uma transcrição
falhar, aparece um aviso vermelho com o botão **Tentar de novo** (o áudio fica guardado, nada se perde).

Abaixo do quadro ficam as configurações principais:

- **Gravação:** *Iniciar com o Windows*; *Quando gravar* (automático, quando uma reunião usa o microfone, ou
  sempre); *Microfone*; *Gravar as outras pessoas* (deixe ligado: é assim que a voz dos outros é gravada).
- **Transcrição:** *Transcrever as reuniões* (desligado, o Earshot só grava o áudio); *Idioma*; *Transcrever
  durante a gravação* (a transcrição fica pronta logo depois do fim); *Separar quem falou*; *Número de pessoas*
  (0 = o Earshot descobre sozinho; se você sabe quantas pessoas falam, informe).
- **Arquivos:** a *Pasta das transcrições*, se as *gravações* originais são guardadas, qual *áudio* fica junto
  do texto (a reunião inteira num arquivo, por padrão) e as *notificações*.

Tudo o que você muda vale na hora, sem reiniciar. Nas raras opções que precisam de reinício, aparece uma faixa
no topo com o botão para reiniciar o Earshot.

## Página Reuniões

Todas as reuniões transcritas, da mais nova para a mais antiga.

![Página Reuniões](images/app-meetings.jpg)

**Para achar em que reunião algo foi dito**, digite na caixa de pesquisa. A busca ignora acentos e
maiúsculas e mostra cada frase encontrada, com o horário e quem falou. Use o filtro ao lado para buscar só
em hoje, nos últimos 7 dias ou nos últimos 30 dias.

![Pesquisando "orçamento" nas reuniões](images/app-search.jpg)

Em cada reunião:

| Botão | O que faz |
|---|---|
| **Abrir** | Abre a transcrição. |
| Ícone de documento | Abre o resumo, quando há um (feito por um assistente de IA, veja [Com IA](#usando-com-um-assistente-de-ia)). |
| Ícone de pessoa | Vai para a página Vozes para ensinar a voz de alguém desta reunião. |
| Ícone de pasta | Mostra o arquivo na pasta. |

## Página Vozes

Com **Separar quem falou** ligado, os outros participantes aparecem como *Pessoa 1*, *Pessoa 2*... Para ver
**nomes de verdade**, ensine ao Earshot a voz de quem participa sempre das suas reuniões.

![Página Vozes](images/app-voices.jpg)

1. Em **Nome**, digite o nome da pessoa (por exemplo, *Ana*).
2. Em **De uma reunião**, escolha uma reunião em que ela falou bastante.
3. Em **Quem é no texto**, escolha como ela aparece nessa transcrição (por exemplo, *Pessoa 2*). Na dúvida,
   abra a transcrição e confira.
4. Clique em **Aprender**.

Dali em diante, quando a voz da Ana for reconhecida, as novas transcrições mostram **Ana** no lugar de
*Pessoa N*. Ensinar a mesma pessoa a partir de outra reunião deixa o reconhecimento mais seguro.

Também dá para usar **um arquivo de áudio** só com a voz da pessoa (20 segundos ou mais): clique em
**Escolher arquivo...**.

Para aprender de uma reunião, o Earshot precisa da gravação original dela: deixe **Guardar as gravações**
ligado na página Geral (as gravações são apagadas junto com a reunião, depois do prazo de limpeza). Só uma
"impressão" numérica da voz é guardada, nunca o áudio. Para esquecer uma voz, use o botão de lixeira ao lado
do nome.

## Página Modelos

O modelo é o que transforma voz em texto. Modelos maiores erram menos, porém são mais lentos.

![Página Modelos](images/app-models.jpg)

- **Baixar** baixa um modelo; **Usar** passa a usá-lo a partir da próxima reunião. O que está em uso tem o
  selo **Em uso**.
- **Sem placa de vídeo**, o **large-v3-turbo-q5_0** é a melhor escolha: quase a mesma precisão, bem mais rápido.
- Em **Velocidade**: *Usar a placa de vídeo (NVIDIA)* instala o suporte que acelera a transcrição em placas
  NVIDIA (outras placas já são usadas sem instalar nada); *Pular silêncios* deixa a transcrição mais rápida e
  mais limpa.
- Em **Pessoas**, os *Modelos de pessoas* (cerca de 32 MB) são necessários para separar quem falou e
  reconhecer vozes. O Earshot oferece baixá-los quando precisa.

## Página Avançado

Ajustes finos. Para a maioria das pessoas, os valores que já vêm servem.

![Página Avançado](images/app-advanced.jpg)

| Seção | O que dá para fazer |
|---|---|
| **Aparência** | Tema claro, escuro ou igual ao Windows. |
| **Transcrição** | **Vocabulário**: nomes que costumam sair errados (clientes, sistemas, siglas). Digite e clique em *Adicionar*. *Contexto*: uma frase sobre o assunto das reuniões. *Remover frases inventadas* e *Remover eco* (deixe ligados). |
| **Pessoas** | *Seu nome no texto* (padrão: *Eu*); como chamar *as outras pessoas* (`Pessoa {n}` vira *Pessoa 1*, *Pessoa 2*...); *Várias pessoas no meu microfone* (sala de reunião com um só microfone); a sensibilidade da *separação de pessoas* e do *reconhecimento de voz*. |
| **Detecção de reuniões** | *Começar depois de*: ignora testes de microfone e áudios curtos. *Esperar antes de encerrar*: não corta a reunião numa pausa. *Reunião mais curta*: descarta gravações muito curtas. *Apps ignorados*: aplicativos que nunca devem iniciar uma gravação (um jogo, um chat de voz). |
| **Limpeza** | Depois de quantos dias apagar as reuniões antigas (padrão: 30; 0 = nunca), e se apaga as gravações e as transcrições. O Earshot só apaga o que ele mesmo criou. |
| **Capturas de tela** | Liga as capturas durante reuniões, a combinação de teclas (padrão `Shift + Win + X`) e o som de câmera. |
| **Atualizações** | Procurar atualizações e instalá-las sozinho (só quando não há reunião acontecendo). |
| **Integrações** | *Comando após cada reunião* (para quem quer copiar a transcrição para outro lugar automaticamente) e *Usar com o Claude (MCP)*, que copia o comando para conectar a busca de reuniões a um assistente. |
| **Arquivos** | Abre o arquivo de configurações (todas as opções, inclusive as que não aparecem aqui) e os registros (logs), úteis para entender um problema. |

### Prints da tela durante a reunião

Apareceu algo na tela que vale guardar (um slide, uma planilha)? Aperte **`Shift + Win + X`**. Um "tique"
baixo e um contorno azul em volta da janela confirmam. O print entra na transcrição no minuto em que foi
tirado.

## Página Sobre

A versão instalada, links para este manual, para a página do projeto, para relatar um problema e para as
novidades de cada versão, e os créditos.

![Página Sobre](images/app-about.jpg)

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
números (o [Vocabulário](#página-avançado) ajuda).

## Usando com um assistente de IA

As transcrições são ótimas para pedir a um assistente (ChatGPT, Claude, Gemini, Copilot...): anexe o arquivo
`.md` e peça, por exemplo:

> Esta é a transcrição automática de uma reunião (pode ter erros de reconhecimento de voz). "Eu" sou eu. Me
> dê um resumo curto, as decisões, as tarefas que preciso fazer, os prazos e as dúvidas para confirmar.

Lembre que enviar uma transcrição para um assistente na nuvem tira o conteúdo do seu computador: confira o
que a sua empresa e os participantes permitem.

## Atualizações

Com **Instalar atualizações sozinho** ligado (página Avançado), o Earshot se atualiza sem você fazer nada,
só quando não há reunião acontecendo. Para atualizar na hora, clique em **Procurar atualizações** no rodapé.
A janela se fecha e abre de novo já na versão nova. Você também pode baixar e rodar o instalador novo por
cima: as suas configurações e reuniões continuam lá.

## Desinstalar

**Configurações do Windows → Aplicativos → Aplicativos instalados → Earshot → Desinstalar.**

O desinstalador fecha o Earshot e remove o programa. Por padrão ele **mantém** as configurações, os modelos
baixados, as vozes e as gravações, para o caso de você instalar de novo. Para apagar isso também, marque
**Apagar também configurações, modelos, vozes e gravações**. As suas **transcrições nunca são apagadas** pelo
desinstalador: apague a pasta delas você mesmo, se quiser.

## Privacidade e consentimento

- **Avise os participantes** de que a reunião está sendo gravada e transcrita, e siga as regras da sua empresa
  e a lei (LGPD, GDPR...).
- O áudio e as transcrições ficam no seu computador. O Earshot só acessa a internet para baixar modelos e
  verificar atualizações.
- Os registros do Earshot (logs) nunca guardam o que foi dito.

## Problemas comuns

| Problema | O que fazer |
|---|---|
| A reunião não foi gravada | Na página Geral, veja se o quadro **Agora** não está parado ou pausado, e se o **Microfone** certo está escolhido. Confira também *Apps ignorados* na página Avançado. |
| Apareceu "não puderam ser transcritas" | O áudio foi guardado. Clique em **Tentar de novo** na página Geral. Se falhar de novo, abra os **Registros** (página Avançado); em geral é falta de espaço em disco. |
| Cada fala aparece duas vezes (Eu e Outros) | Você está usando caixas de som: use fone de ouvido, ou deixe **Remover eco** ligado (página Avançado). |
| Nomes e termos saem errados | Adicione-os ao **Vocabulário** (página Avançado) e escolha o **Idioma** certo (página Geral). |
| A transcrição demora muito | Sem placa de vídeo, use o modelo **large-v3-turbo-q5_0** (página Modelos). Com NVIDIA, ligue *Usar a placa de vídeo*. |
| Pessoas de mais ou de menos | Informe o **Número de pessoas** (página Geral). |
| Um jogo ou outro app inicia gravações | Adicione o app em **Apps ignorados** (página Avançado). |
| Testes de microfone viram gravações | Aumente **Começar depois de** (página Avançado), por exemplo para 15 segundos. |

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
| Pesquisar | `earshot search "nota fiscal" --since 7d` |
| Vozes | `earshot voices add Ana --transcript <arquivo.md> --speaker "Pessoa 2"` · `earshot voices` · `earshot voices remove Ana` |
| Modelos | `earshot models download large-v3-turbo-q5_0 --use` · `earshot gpu install` |
| Vocabulário | `earshot vocabulary add Braskem "Nota do Milhão"` |
| Iniciar com o Windows | `earshot startup enable` / `disable` |
| Atualizar | `earshot update` |
| Estado e problemas | `earshot status` · `earshot devices` · `earshot retry` |

O [README](../README.pt-BR.md) explica cada comando, a arquitetura, as integrações com agentes de IA
(`earshot skill install`, `earshot mcp`) e como compilar o projeto.

---

A disposição da janela do Earshot foi inspirada no [Handy](https://github.com/cjpais/Handy) (só a organização
dos elementos na tela; o código não tem relação com o dele).

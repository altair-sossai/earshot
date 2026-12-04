# Manual do Earshot

O Earshot grava as suas reuniões online (Teams, Google Meet, Zoom, Slack, Discord...) e as transcreve
**no seu próprio computador**. Ele fica perto do relógio do Windows e trabalha sozinho: quando uma
reunião começa, ele grava; quando ela termina, a transcrição aparece numa pasta, com o áudio ao lado.
Nenhum bot entra na chamada e nada é enviado para a internet.

[Read in English](manual.md)

**Neste manual:** [Instalar](#instalar) · [Primeira vez](#a-primeira-vez) · [O ícone](#o-ícone-perto-do-relógio) ·
[As transcrições](#onde-ficam-as-transcrições) · [Não gravar](#quando-você-não-quer-gravar) ·
[Prints](#prints-da-tela-durante-a-reunião) · [Quem falou](#quem-falou-o-quê) · [Buscar](#buscar-em-reuniões-antigas) ·
[Com IA](#usando-com-um-assistente-de-ia) · [Configurações](#mudar-configurações) · [Atualizar](#atualizações) ·
[Desinstalar](#desinstalar) · [Privacidade](#privacidade-e-consentimento) · [Problemas](#problemas-comuns)

## Instalar

1. Baixe o **`earshot-setup.exe`** da [última versão](https://github.com/altair-sossai/earshot/releases/latest).
2. Abra o arquivo. Se o Windows mostrar *"O Windows protegeu o computador"*, clique em **Mais informações →
   Executar assim mesmo**. O aviso aparece porque o instalador não tem assinatura digital paga, não por
   haver algo errado.
3. Avance as telas. Não precisa de senha de administrador: o Earshot é instalado só para o seu usuário.
4. No fim, deixe marcado **Abrir o Earshot** (*Open Earshot*, se o seu Windows estiver em inglês).

Você precisa de Windows 10 ou 11 (64 bits) e de uns 2 GB livres. Uma placa de vídeo deixa a transcrição bem
mais rápida, mas não é obrigatória.

> Prefere sem instalador? Baixe o `earshot-win-x64.exe`, salve como `earshot.exe` em qualquer pasta e dê dois
> cliques. Funciona igual.

## A primeira vez

Na primeira vez, uma janela preta faz algumas perguntas (em inglês). Na dúvida, aperte **Enter**: a
resposta sugerida serve para a maioria das pessoas.

| A pergunta | O que significa |
|---|---|
| *Which language are your meetings in?* | O idioma das reuniões. Escolha **pt** se elas são em português. |
| *Which Whisper model?* | O "cérebro" que transforma voz em texto. Com placa de vídeo, fique com o sugerido. Sem placa de vídeo (ou num notebook simples), escolha **large-v3-turbo-q5_0**, que é mais leve. |
| *Folder for models* | Onde guardar esse modelo (cerca de 1 GB). |
| *When should Earshot record?* | Deixe **MicActivity**: grava quando um app de reunião usa o microfone. |
| *Which microphone?* | Deixe o padrão do Windows, a menos que use um microfone específico. |
| *Also record what the computer plays?* | **Sim**: é assim que a voz dos outros participantes é gravada. |
| *Tell the other participants apart?* | **Sim** para ver *Speaker 1*, *Speaker 2*... em vez de só "Others". |
| *Speaker label* | Como chamar cada participante. Para português, digite `Pessoa {n}` (vira *Pessoa 1*, *Pessoa 2*...). |
| *Folder for transcripts* | Onde as transcrições vão aparecer. Escolha uma pasta fácil de achar. |
| *Folder for recordings* | Onde o áudio é gravado durante a reunião. |
| *Vocabulary hint* | Opcional: nomes que costumam aparecer (clientes, sistemas, siglas). |
| *Audio to save next to each transcript* | Deixe **Meeting**: o áudio da reunião ao lado da transcrição, para conferir um trecho. |
| *Also keep the original recordings?* | **Sim** se quiser ensinar vozes (veja [Quem falou o quê](#quem-falou-o-quê)) ou retranscrever um trecho. Ocupa mais espaço. |
| *Delete transcripts and recordings after how many days?* | Por quanto tempo guardar as reuniões (padrão: 30 dias; 0 = para sempre). |
| *Install updates automatically?* | **Sim** para receber correções sem fazer nada. |
| *Start Earshot automatically when you log on?* | **Sim**: assim você nunca esquece de abrir. |

Depois disso, o Earshot baixa o modelo uma única vez (alguns minutos, conforme a sua internet) e fica pronto.
Pode fechar a janela preta: ele continua rodando perto do relógio.

## O ícone perto do relógio

O Earshot mora na área de notificação, ao lado do relógio (se não o vir, clique na setinha **^**).

| O ícone mostra | Quer dizer |
|---|---|
| Só o ícone | Esperando uma reunião. |
| Ponto vermelho | Gravando uma reunião. |
| Selo laranja que vai enchendo | Transcrevendo uma reunião que acabou. |
| Selo cinza de pausa | A gravação está pausada. |

Clique com o **botão direito** no ícone para:

- **Show status**: abre o painel com o que está acontecendo agora.
- **Open last transcript**: abre a última transcrição.
- **Open transcripts folder**: abre a pasta das transcrições.
- **Don't record this meeting**: para de gravar a reunião atual e apaga o que foi gravado (pede confirmação).
- **Pause recording for 1 hour** / **Resume recording**: pausa por uma hora / volta a gravar.
- **Retry failed transcriptions**: aparece quando uma transcrição falhou; tenta de novo.
- **Exit Earshot**: fecha o Earshot (as reuniões deixam de ser gravadas até você abri-lo de novo).

## Onde ficam as transcrições

Na pasta que você escolheu, uma pasta por dia e um arquivo por reunião:

```text
2026-12-04\
  1400-ms-teams-revisao-do-contrato.md     <- a transcrição
  1400-ms-teams-revisao-do-contrato.mp3    <- o áudio da reunião
```

A transcrição fica pronta poucos segundos depois que a reunião termina (com a separação de quem falou
ligada, alguns minutos). O arquivo `.md` é texto simples: abre no Bloco de Notas, no VS Code, no Obsidian ou
em qualquer editor. Cada fala traz o horário e quem falou:

```markdown
**[00:00:05] Pessoa 1:** Bom dia. Podemos começar pela integração de pagamentos?
**[00:00:11] Me:** Claro. A API precisa estar pronta até o fim de janeiro.
```

**Me** é você (o seu microfone); os outros são *Others* ou *Pessoa 1*, *Pessoa 2*... Achou um trecho
estranho? Dê play no `.mp3` no mesmo horário: o reconhecimento de voz às vezes erra nomes e números.

Depois de 30 dias (ou o prazo que você escolheu), o Earshot apaga as reuniões antigas sozinho. Ele só apaga o
que ele mesmo criou, nunca outros arquivos seus.

## Quando você não quer gravar

- **Uma reunião específica:** botão direito no ícone → **Don't record this meeting**.
- **Por um tempo:** botão direito → **Pause recording for 1 hour**. Para voltar antes, **Resume recording**.
- **Um app que não é reunião** (um jogo, um chat de voz) começou a gravar: peça para ignorá-lo. Veja a lista
  atual com `earshot config show` (linha `Trigger.IgnoredApps`) e grave-a de novo com o app no fim, por exemplo:
  `earshot config set Trigger.IgnoredApps "earshot,handy,typeless,SpeechUXWiz,WindowsSoundRecorder,VoiceRecorder,steam"`.
  O comando troca a lista inteira, por isso repita os nomes que já estavam lá.
- **Testes de microfone e áudios curtos** viram gravações? Peça para o Earshot só começar depois de alguns
  segundos de microfone em uso: `earshot config set Trigger.StartSeconds 15`. Os primeiros segundos de cada
  reunião deixam de ser gravados.

## Prints da tela durante a reunião

Apareceu algo na tela que vale guardar (um slide, uma planilha)? Aperte **`Shift + Win + X`**. Um "tique"
baixo e um contorno azul em volta da janela confirmam. O print entra na transcrição no minuto em que foi
tirado, numa pasta com o mesmo nome da reunião.

## Quem falou o quê

Com a separação de vozes ligada (pergunta *Tell the other participants apart?*), os outros participantes
aparecem como *Pessoa 1*, *Pessoa 2*... Funciona bem com áudio limpo; vozes muito parecidas ou pessoas
falando ao mesmo tempo podem ser confundidas.

**Para ver nomes de verdade**, ensine ao Earshot a voz de quem participa sempre das suas reuniões. Abra o
**Terminal** do Windows e rode, trocando o nome, o arquivo e o rótulo:

```powershell
earshot voices add Ana --transcript "D:\Reunioes\2026-12-04\1400-ms-teams.md" --speaker "Pessoa 2"
```

Isso usa o áudio original daquela reunião, então ele precisa ainda estar guardado (resposta **sim** a *Also
keep the original recordings?* e dentro do prazo de retenção). Outra opção é uma gravação só da pessoa, de 20
segundos ou mais: `earshot voices add Ana --audio ana.m4a`.

Dali em diante, quando a voz da Ana for reconhecida, a transcrição mostra **Ana** no lugar de *Pessoa N*.
Ensine a mesma pessoa a partir de outra reunião para um reconhecimento mais seguro. `earshot voices` lista
quem é conhecido, e `earshot voices remove Ana` esquece uma voz. Só uma "impressão" numérica da voz é
guardada, nunca o áudio.

## Buscar em reuniões antigas

Para achar em que reunião algo foi dito, abra o **Terminal** e rode:

```powershell
earshot search "nota fiscal"
earshot search prazo --since 7d        # só nos últimos 7 dias
```

A busca ignora acentos e maiúsculas e mostra a reunião, o horário e a frase.

## Usando com um assistente de IA

As transcrições são ótimas para pedir a um assistente (ChatGPT, Claude, Gemini, Copilot...): anexe o arquivo
`.md` e peça, por exemplo:

> Esta é a transcrição automática de uma reunião (pode ter erros de reconhecimento de voz). "Me" sou eu. Me
> dê um resumo curto, as decisões, as tarefas que preciso fazer, os prazos e as dúvidas para confirmar.

Quem usa agentes de programação (Claude Code, Codex, Copilot, Cursor...) pode instalar a skill de reuniões com
`earshot skill install` e conectar a busca com `earshot mcp`. Veja os detalhes no
[README](../README.pt-BR.md#da-transcrição-às-tarefas-agentes-de-ia).

Lembre que enviar uma transcrição para um assistente na nuvem tira o conteúdo do seu computador: confira o
que a sua empresa e os participantes permitem.

## Mudar configurações

- **Refazer as perguntas da primeira vez:** abra o Terminal e rode `earshot config`.
- **Mudar uma coisa só**, por exemplo o idioma: `earshot config set Transcription.Language pt`.
- **Ver tudo:** `earshot config show`.

As mudanças valem em poucos segundos, sem reiniciar (algumas poucas avisam que precisam de reinício).
Outros ajustes úteis:

| Para | Rode |
|---|---|
| Ensinar nomes que saem errados na transcrição | `earshot vocabulary add Braskem "Nota do Milhão"` |
| Guardar as reuniões por mais tempo | `earshot config set Retention.Days 90` |
| Não iniciar com o Windows | `earshot startup disable` (e `earshot startup enable` para voltar) |
| Transcrição mais rápida numa placa NVIDIA | `earshot gpu install` |
| Só gravar, sem transcrever (um computador fraco, ou outra máquina transcreve) | `earshot config set Transcription.Enabled false` |
| Rodar um comando seu ao fim de cada reunião (copiar para outro lugar, avisar outra ferramenta) | `earshot config set Output.OnSessionComplete "<comando>"` (veja o [README](../README.md#handing-a-meeting-to-another-tool)) |

> **Onde digitar esses comandos:** abra o **Terminal** do Windows (menu Iniciar → *Terminal*). Os comandos
> `earshot ...` funcionam em qualquer Terminal aberto **depois** da instalação. Se aparecer que `earshot` não
> é reconhecido, feche e abra o Terminal de novo; se você usa o `earshot.exe` sem instalador, digite o caminho
> completo dele, por exemplo `& "C:\Ferramentas\earshot.exe" config`.

## Atualizações

Se você respondeu **sim** a *Install updates automatically?*, o Earshot se atualiza sozinho, só quando não
há reunião acontecendo. Para atualizar na hora: `earshot update`, ou baixe e rode o instalador novo por cima
(as suas configurações e reuniões continuam lá).

## Desinstalar

**Configurações do Windows → Aplicativos → Aplicativos instalados → Earshot → Desinstalar.**

O desinstalador fecha o Earshot e remove o programa. Por padrão ele **mantém** as configurações, os modelos
baixados, as vozes e as gravações, para o caso de você instalar de novo. Para apagar isso também, marque
**Apagar também configurações, modelos, vozes e gravações**. As suas **transcrições nunca são apagadas** pelo
desinstalador: apague a pasta delas você mesmo, se quiser.

## Privacidade e consentimento

- **Avise os participantes** de que a reunião está sendo gravada e transcrita, e siga as regras da sua empresa
  e a lei (LGPD, GDPR...).
- O áudio e as transcrições ficam no seu computador. O Earshot só acessa a internet para baixar o modelo e
  verificar atualizações.
- Os registros do Earshot (logs) nunca guardam o que foi dito.

## Problemas comuns

| Problema | O que fazer |
|---|---|
| A reunião não foi gravada | Veja se o Earshot está aberto (ícone perto do relógio) e não está pausado. Rode `earshot devices` para conferir o microfone. |
| Apareceu "Transcription failed" | O áudio foi guardado. Botão direito no ícone → **Retry failed transcriptions**. Se falhar de novo, rode `earshot status` para ver o motivo (em geral, espaço em disco). |
| Cada fala aparece duas vezes (Me e Others) | Você está usando caixas de som: use fone de ouvido, ou mantenha `Transcription.RemoveEcho` ligado. |
| Nomes e termos saem errados | `earshot vocabulary add <termos>` e fixe o idioma: `earshot config set Transcription.Language pt`. |
| A transcrição demora muito | Sem placa de vídeo, use o modelo mais leve: `earshot models download large-v3-turbo-q5_0 --use`. Com NVIDIA: `earshot gpu install`. |
| Pessoas de mais ou de menos | Se sabe quantas pessoas falam: `earshot config set Transcription.Speakers 3`. |
| Um jogo ou outro app inicia gravações | Adicione o app à lista de ignorados (veja [Quando você não quer gravar](#quando-você-não-quer-gravar)). |

Ainda com problema? Abra uma [issue no GitHub](https://github.com/altair-sossai/earshot/issues) contando o que
aconteceu (sem colar o conteúdo das reuniões). Os logs ficam em `%LOCALAPPDATA%\Earshot\logs`.

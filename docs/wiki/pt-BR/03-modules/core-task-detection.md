# Detecção de tarefas (`Earshot.Core.TaskDetection`)

[← Detalhes das reuniões](core-details.md) · [Módulos](README.md) · [Início](../README.md)

> Escrito junto com a funcionalidade, em 2026-12-10.

Pasta: [`src/Earshot.Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/)

```
src/Earshot.Core/TaskDetection/
├── TaskDetector.cs   ← o acompanhante ao lado do motor: pede passadas rápidas, manda as falas novas ao modelo, guarda as tarefas
├── TaskPrompt.cs     ← o que o modelo recebe (prompts e esquema JSON) e como a resposta é lida; teste de "mesma tarefa?"
├── TaskModel.cs      ← ITaskModel: um provedor de IA (via ApiDetails) ou o modelo local do llama.cpp; por que não pode rodar
├── TaskFile.cs       ← DetectedTask, TaskFile ("tasks.json") e TaskStore (um escritor por vez entre processos, gravação atômica)
├── AgentHandoff.cs   ← o prompt para o app do Codex / Claude e o link que o abre preenchido (codex://, claude://)
└── TaskReplay.cs     ← "earshot tasks replay": uma reunião gravada tocada de novo como se fosse ao vivo
```

## A pergunta que ele responde

*Enquanto uma reunião é gravada, que tarefas alguém pediu, e como o usuário entrega uma delas a um agente de IA sem
terminal?* Fica **desligado por padrão** (`TaskDetection.Enabled`) e, desligado, nada dele roda: o motor pergunta o
ritmo ao acompanhante, recebe `null` e mantém o seu (uma passada ao vivo a cada 2 minutos, margem de 30 s).

## Como se encaixa no motor

`RecordingEngine.Companion` é um `IMeetingCompanion` ([`Pipeline/MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs)).
O motor nunca espera por ele e captura qualquer exceção:

| Momento do motor | Chamada | O que o detector faz |
|---|---|---|
| Cada verificação durante a gravação | `Pace(session)` | Com a detecção ligada e o modelo utilizável: `LivePace(15 s, primeira passada aos 15 s, margem 3 s)`; senão `null`. |
| Uma passada ao vivo terminou | `OnLivePass(session, transcript)` | Grava `live.md` (para a ferramenta MCP `live_transcript`) e inicia uma verificação, ou deixa uma pendente. |
| A gravação parou | `OnRecordingEnded(session, discarded)` | Marca o arquivo como *Finishing*, ou esquece uma reunião descartada; desliga o modelo (um servidor local ocuparia a memória da placa de vídeo durante a transcrição), que a leitura final liga de novo. |
| Transcrição gravada | `OnTranscribedAsync(session, path)` | Lê as falas que as passadas ao vivo não alcançaram e move o arquivo para junto da transcrição (`<nome>.tasks.json`) com `TaskStore.Move`: sob a trava e a partir do arquivo em disco, então uma tarefa que o app marcou como enviada nesse meio-tempo continua enviada. Com o modelo local, antes ele pega a vez do computador (`LocalModelTurn.TakeAsync`, o `details.lock` dos detalhes: os detalhes da reunião são escritos agora também) e só a devolve depois que o modelo parou; as verificações ao vivo nunca a pegam. |

O ritmo rápido muda só **quando** os trechos são transcritos. O `ChunkCache` identifica cada trecho pelo intervalo
exato, então um trecho cortado de outro jeito ao vivo é simplesmente transcrito de novo no fim: **a transcrição final
é a mesma**. A diarização mantém o ritmo de 2 minutos e a margem de 30 segundos.

## Uma verificação

`TaskDetector.CheckAsync` manda ao modelo as falas depois de `ReadUpTo` ("NEW lines"), os `ContextMinutes` anteriores,
os títulos das tarefas já encontradas e os projetos do usuário. A resposta segue `TaskPrompt.Schema()`. Cada tarefa
vira um `DetectedTask` com a pasta do projeto, o horário (`TranscriptWriter.TryParseTime`: "12:34" é minutos e segundos), quanto tempo depois de dita foi encontrada (`DelaySeconds`) e as
perguntas que o agente deve fazer antes. Uma tarefa com título igual ao de outra já encontrada é ignorada. Três falhas
seguidas pausam as verificações por um minuto.

O atalho (`TaskDetection.Hotkey`, `Shift+Win+K`, registrado pelo `GlobalHotkey` na CLI só com a detecção ligada)
chama `MarkHere()`: um cartão provisório na hora, e a próxima verificação relê os últimos 90 segundos.

## Arquivos e processos

- `tasks.json` na pasta da gravação durante a reunião; `<nome da transcrição>.tasks.json` depois. A retenção o
  apaga junto com a transcrição, ou sozinho depois de `TaskDetection.KeepDays` (30 por padrão) quando a reunião já
  terminou (`RetentionService.DeleteOldTaskLists`). Não há banco de dados: o arquivo é tudo.
- O gravador escreve nele; o app também (enviada, descartada, pausada nesta reunião). Os dois passam por
  `TaskStore.Update`: um mutex nomeado, leitura, alteração, `SafeFile.WriteAllTextAtomic`. Espera o mutex por até 30 s e
  nunca grava sem ele (lança `IOException`). O app altera um cartão com `TaskStore.UpdateMeeting`: se a reunião acabou
  de terminar e o arquivo mudou de lugar, ele o encontra pelo `SessionId`.
- `TaskStore.All` pula pastas que não consegue ler (`IgnoreInaccessible`), então a `System Volume Information` na raiz
  de um disco não para nem a página nem a retenção; uma falha nas listas de tarefas nunca interrompe o resto da limpeza.
- O `status.json` leva `Tasks` (`TaskDetectionStatus`): estado, contagens, revisão, caminhos do arquivo e do `live.md`.
  **Nunca o que foi dito**; o app relê o arquivo quando a revisão muda e só refaz os cartões quando o que eles mostram
  mudou (cada verificação aumenta a revisão; refazer a cada 15 s fecharia as dicas e tiraria o foco).

## Entregando uma tarefa

`AgentHandoff.Prompt` preenche o modelo de prompt (`TaskDetection.PromptTemplate`, ou o padrão no idioma das reuniões,
`AgentHandoff.PromptLanguage`, ou no do app quando não há um) de uma vez só, então um `{quote}` que o modelo escreveu num título fica como está.
`AgentHandoff.Link` monta `codex://new?prompt=…&path=…` ou `claude://code/new?q=…&prompt=…&folder=…`
(`claude://claude.ai/new?q=…` para um chat), encurtado acima de 8.000 caracteres (nunca no meio de um emoji). O app abre o link pelo shell, copia o prompt e marca a tarefa como
enviada. Nada é enviado sozinho: o usuário lê o prompt no app do agente e envia por lá. Uma ferramenta do próprio usuário (`TaskDetection.Tools`) é um nome e um link com `{prompt}`: `AgentHandoff.LinkFor` o preenche (codificado) e `AgentHandoff.LinkProblem` recusa o que não for link (um caminho, um programa, `file:`), já que o shell o executaria. `TaskDetectionOptions.SendTargets()` dá os botões de cada cartão, o principal primeiro.

## Experimentando

- `earshot tasks replay <reunião>` (`TaskReplay`): regrava as trilhas de uma reunião aos poucos em outra pasta, roda
  passadas ao vivo e verificações reais no ritmo da detecção e lê a transcrição final (uma cópia).
- Uma cópia de teste (`EARSHOT_HOME`) com `EARSHOT_REPLAY=<pasta da gravação>` roda o gravador de verdade sobre uma
  reunião gravada ([`Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs)). Ignorado sem
  `EARSHOT_HOME`.

Testes: `tests/Earshot.Tests/TaskDetection/`, `tests/Earshot.Tests/Pipeline/RecordingEngineCompanionTests.cs`,
`tests/Earshot.App.Tests/TasksTests.cs`.

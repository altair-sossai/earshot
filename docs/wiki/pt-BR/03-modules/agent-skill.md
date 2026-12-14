# A skill de agente: analyze-meeting

[← App: páginas](app-pages.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Testes →](../04-tests/01-tests.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Pasta: [`skills/analyze-meeting`](../../../../skills/analyze-meeting) e o instalador em
[`src/Earshot.Cli/Commands/SkillCommand.cs`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs)

```
skills/analyze-meeting/
└── SKILL.md               ← instruções para um agente de código: transcrição → relatório + arquivo de resumo (253 linhas)
src/Earshot.Cli/
├── Earshot.Cli.csproj     ← embute o SKILL.md no earshot.exe como "Earshot.Skills.analyze-meeting.SKILL.md"
└── Commands/
    ├── SkillCommand.cs    ← "earshot skill install" e "skill remove": SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand, SkillRemoveCommand
    └── ConnectCommand.cs  ← "earshot connect": o Claude e o Codex pesquisam as reuniões, e ganham a skill também
src/Earshot.Core/Agents/
├── AgentConnector.cs      ← quem está neste computador, quem está conectado; conecta e desconecta
├── CodexConfig.cs         ← a tabela do Earshot no config.toml do Codex
└── ClaudeDesktopConfig.cs ← a entrada do Earshot no claude_desktop_config.json do app Claude
```

Peças fora da pasta que participam:

| Peça | Papel |
|---|---|
| [`Core/Output/MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs) | `Suffix = ".summary.md"`: o arquivo que a skill grava e o Earshot lê (nunca grava). |
| [`Core/Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | Lê o front matter YAML (`subject`, `tags`, `people`, `summary`) que a skill põe no topo do resumo. Veja [core-output.md](core-output.md). |
| `Details.FromSummary` (`EarshotOptions`) | Padrão `true`: usar os detalhes que um agente escreveu; eles têm prioridade sobre os locais. |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Apaga o `<name>.summary.md` junto com a sua transcrição. |
| `earshot transcribe --from --to --no-save`, `earshot vocabulary`, `earshot config show` | Comandos que a skill manda o agente rodar. Veja [cli-program-and-commands.md](cli-program-and-commands.md). |
| `earshot mcp` | O outro caminho pelo qual os agentes chegam às reuniões (buscar/ler), veja [JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md); o `earshot connect` o configura ([abaixo](#conectar-o-claude-e-o-codex-earshot-connect)). |
| [`tests/Earshot.Tests/Cli/SkillInstallTests.cs`](../../../../tests/Earshot.Tests/Cli/SkillInstallTests.cs) | Testes. |
| [`tests/Earshot.Tests/Cli/ConnectTests.cs`](../../../../tests/Earshot.Tests/Cli/ConnectTests.cs), [`AgentLinkTests.cs`](../../../../tests/Earshot.App.Tests/AgentLinkTests.cs) | Testes do `earshot connect` e dos botões *Conectar* do app. |
| README "From transcript to tasks (AI agents)", "Daily workflow" | Documentação do usuário. |

## Para que serve

Uma transcrição é matéria-prima: uma hora de "Speaker 2: so this field here...". O que o usuário realmente quer
depois de uma reunião com um cliente é **o trabalho**: o que foi decidido, quais requisitos apareceram, onde cada um
cai no código *dele*, as tarefas em ordem, as perguntas a devolver. Um agente de código (Claude Code, Codex, Copilot,
Gemini CLI, Cursor, Antigravity) já tem o projeto aberto e sabe ler código. Só precisa que lhe digam *como* ler uma
transcrição do Earshot e *o que* produzir.

Isso é uma **skill**: um arquivo Markdown (`SKILL.md`) no formato aberto [Agent Skills](https://agentskills.io),
com front matter YAML (`name`, `description`) e instruções. Os agentes carregam a descrição de antemão e o corpo só
quando um pedido corresponde a ela. O Earshot traz uma, `analyze-meeting`, dentro do `earshot.exe`, e
`earshot skill install` a copia para as pastas que os agentes leem.

> 📖 **Do zero:** [Modelos de linguagem grandes](../08-concepts/large-language-models.md),
> [Markdown e front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) e
> [Alucinações e eco](../08-concepts/hallucinations-and-echo.md) (por que uma transcrição precisa ser lida com
> senso crítico).

```mermaid
flowchart LR
    A["skills/analyze-meeting/SKILL.md (repositório)"] -- "EmbeddedResource no build" --> B["earshot.exe"]
    B -- "earshot skill install" --> C["~/.claude/skills/analyze-meeting/SKILL.md"]
    B --> D["~/.agents/skills/... (Codex, Copilot, Gemini CLI, Cursor)"]
    B --> E["~/.gemini/config/skills/... (Antigravity)"]
    B -- "--print" --> F["stdout (colar em qualquer assistente)"]
    C --> G["Agente: 'analise a reunião de hoje'"]
    G --> H["Lê transcrição, capturas de tela, áudio, código"]
    H --> I["Relatório no chat"]
    H --> J["1400-ms-teams.summary.md ao lado da transcrição"]
    J -- "front matter" --> K["Lista do app Earshot, busca, MCP"]
```

## O que a skill diz, seção por seção

A skill é um conjunto de instruções para um modelo de linguagem, então o "código" dela é prosa. Cada seção é
mostrada com o *porquê* de estar ali. As mensagens de commit citadas vêm de
`git log -- skills/analyze-meeting/SKILL.md`.

### Front matter

```yaml
---
name: analyze-meeting
description: Turns Earshot meeting transcripts (Markdown with "Me", "Others" or "Speaker N" lines, screenshots, audio) into an analysis for the project in the workspace - decisions, requirements, where each lands in the code, tasks, open questions - and saves a plain-language summary next to the transcript (<name>.summary.md). Use it when the user shares a transcript or asks e.g. "analise a reunião de hoje", "faça a ata" or "what came out of this meeting?". Replies in the user's language.
---
```

- `name` é o nome da pasta e como o usuário a invoca explicitamente (`/analyze-meeting <file>` no Claude Code).
- `description` é o que o agente vê **antes** de decidir carregar a skill, então ela carrega os gatilhos: o formato
  da entrada (linhas "Me", "Speaker N"), as saídas e exemplos de pedidos, inclusive em português ("analise a reunião
  de hoje", "faça a ata"), porque o dono do projeto trabalha em português.
- Ela precisa caber em **500 caracteres**: o limite do Codex (commit `eefaf67`; teste
  `Description_fits_every_agent`).

### Introdução

O agente é posto no papel de "o colega que estava prestando atenção *e* conhece o código", e recebe a ordem de
**responder no idioma do usuário**, títulos inclusive, seja qual for o idioma da skill. A skill é escrita em inglês
(para que todo agente a leia bem), enquanto os títulos do relatório de exemplo estão em português.

### 1. Encontrar e ler a transcrição

O que ela ensina ao agente sobre os arquivos do Earshot (tudo conferido contra o código):

| Fato na skill | De onde vem |
|---|---|
| A pasta de transcrições é `Output.TranscriptsDir` em `%APPDATA%\Earshot\config.json`, padrão `Documents\Earshot\Transcripts`; `earshot config show` a imprime | `EarshotPaths.ConfigDir`, `DefaultTranscriptsDir` |
| Agrupadas por dia: `<TranscriptsDir>\2026-12-02\1400-ms-teams.md`; o nome de uma reunião pode estar no nome do arquivo e no front matter `title:` | `TranscriptWriter` / commit `1a876cd` |
| Capturas de tela na pasta de mesmo nome, inseridas como `![Screenshot 00:12:34 - <title>](1400-ms-teams/00-12-34.png)` ou como uma linha de texto | [cli-screenshots.md](cli-screenshots.md) |
| Arquivos `.summary.md` não são transcrições: nunca escolha um como "a última reunião" | `MeetingSummary.Suffix` |
| Front matter `app`, `start`, `end`, `duration`, `language`; linhas `**[00:12:31] Speaker 1:** text` | `TranscriptWriter.RenderMarkdown` |
| Áudio ao lado da transcrição (`0902-teams.mp3`, `.me.mp3`, `.others.mp3`, ou `.wav`), listado como `audio_files:` | `Output.TranscriptAudio`, `MeetingAudioExporter` |
| Gravações originais `me.wav` / `others.wav` (16 kHz mono, mesmo relógio) na pasta da linha `audio:`, mantidas por 30 dias por padrão; para transcrições mais antigas: encontrar o `session.json` cujo `TranscriptPath` corresponde | `SessionStore`, `Retention.Days = 30` |

Ela também trata de **várias reuniões** ("as reuniões de hoje"): listá-las primeiro (hora, app, duração, assunto),
pular as vazias, uma seção para cada, depois uma única lista consolidada de tarefas (commit `eefaf67`). E pede ao
agente que confirme os arquivos escolhidos antes de uma análise longa: um arquivo errado desperdiça uma resposta
longa e cara.

### Conferindo um trecho duvidoso contra o áudio

Quando um nome, número ou valor não está claro, o agente não deve chutar: ou ouve o áudio (se conseguir) ou
**retranscreve só aquele trecho**:

```
earshot transcribe "<audio folder>\others.wav" --from 12:20 --to 13:10 --no-save
```

É por isso que o `TranscribeCommand` tem `--from/--to` com timestamps da gravação *inteira* e `--no-save` (imprime,
não grava nada): o agente recebe linhas que pode comparar uma a uma com a transcrição. `--speaker Me`, `--diarize` e
`--language en` são sugeridos para os casos correspondentes, e a janela precisa ser curta (uma reunião inteira
demora). O relatório precisa dizer quais pontos foram confirmados pelo áudio.

### 2. Entender quem está falando

`Me` é o usuário; `Others`, todos os outros; `Speaker N` são as vozes anônimas da diarização, **pistas, não fatos**
(duas pessoas juntadas, uma dividida; veja [clustering](../08-concepts/clustering.md)). Um nome real como rótulo
quer dizer que o Earshot reconheceu uma voz ensinada (`earshot voices add`): confie mais nele, mas não cegamente.
Nomes e papéis são deduzidos da conversa; "never invent names" (nunca invente nomes).

### 3. Ler a transcrição com senso crítico

O reconhecimento de fala erra nomes e jargões; a skill dá exemplos em português com cara de reais ("pagar me" para
Pagar.me, "es torno" para estorno, "cê esse vê" para CSV) e pede ao agente que recupere o sentido a partir do
vocabulário do projeto. Ela separa **decisões**, **requisitos**, **ideias**, **compromissos** e **perguntas em
aberto**, e "the final position wins" (vale a posição final) quando alguém muda de ideia.

### 4. Estudar o projeto antes de mapear o trabalho

Ler o README e a estrutura, buscar no código cada assunto, classificar cada requisito como **existe / parcial /
falta**, e anotar restrições que o cliente talvez não conheça. "Do not change any code during this analysis unless
the user asks." (Não altere código nenhum durante esta análise, a menos que o usuário peça.) Esta seção é o que faz
da skill mais que um resumidor: o valor está na ligação com o código.

### 5. Escrever o relatório

Um template Markdown fixo (títulos traduzidos para o idioma do usuário): Resumo, Participantes, Decisões (com
`[hh:mm:ss]`), Requisitos (tabela com tipo, prioridade e uma curta evidência citada com timestamp), Impacto no
projeto (estado no código com caminhos de arquivo, mudança, tamanho P/M/G), Tarefas sugeridas (ordenadas por
dependência), Compromissos e prazos, Dúvidas para confirmar, Riscos e **Vocabulário para o Earshot**.

Diretrizes: toda afirmação cita um timestamp; preferir afirmações verificáveis, com caminhos de arquivo; marcar as
estimativas como tal; manter fácil de percorrer com os olhos; dizer cada coisa uma vez; uma reunião sem conteúdo
recebe uma resposta curta.

A seção de **vocabulário** fecha um ciclo: termos que o Whisper errou (com a grafia correta vinda do código, a forma
que saiu e um timestamp) viram um comando `earshot vocabulary add ...` pronto para rodar. O agente precisa rodar
`earshot vocabulary` antes, para pular termos já conhecidos, manter a lista curta (uns 600 caracteres; o Whisper lê
só o final do prompt, veja `VocabularyReport` em [cli-program-and-commands.md](cli-program-and-commands.md)) e **não
rodar o comando**: quem decide é o usuário.

### 6. Salvar um resumo da reunião ao lado da transcrição

Acrescentado pelo commit `37f142e` e ampliado pelo `9def4d5`. Toda análise também grava `<name>.summary.md` ao lado
da transcrição (UTF-8, no idioma do usuário), **sem que isso seja pedido**, regravando-o se já existir. Ele é para
uma pessoa semanas depois, em frases simples, com um front matter fixo:

```markdown
---
subject: "<Assunto da reunião>"
tags: [<projeto>, <cliente>, <sistema ou módulo>, <tema principal>]
people: [<Nome>, <Nome>]
summary: "<Uma ou duas frases: por que a reunião aconteceu e o que saiu dela.>"
---
```

Isto é um **contrato com o código do Earshot**: o `MeetingDetails` interpreta essas quatro chaves, a página Reuniões
do app mostra o assunto como título, com as tags e as pessoas, e o `earshot search` e o servidor MCP buscam nelas
(`Details.FromSummary`). Por isso a skill é precisa quanto ao formato: `subject` com no máximo umas 8 palavras e
nunca só "Reunião"; de 3 a 6 tags, sem pessoas, sem palavras genéricas; `people` nunca "Me" ou "Speaker 1"; valores
entre aspas duplas, com `\"` escapado. Nada de caminhos de arquivo, IDs ou tabelas no resumo (isso fica no
relatório).

### 7. Oferecer os próximos passos

Salvar o relatório no projeto (`docs/meetings/...`), abrir issues, rascunhar um e-mail de acompanhamento, começar
uma tarefa: só quando o usuário concordar. E uma regra de privacidade: transcrições podem conter informações
confidenciais do cliente; não as commite nem as envie a serviços externos, a menos que isso seja pedido.

## Como ela é embutida

```xml
<ItemGroup>
  <!-- Agent skill (SKILL.md) that turns transcripts into project tasks; "earshot skill install" writes it out. -->
  <EmbeddedResource Include="..\..\skills\analyze-meeting\SKILL.md" LogicalName="Earshot.Skills.analyze-meeting.SKILL.md" />
</ItemGroup>
```

Um *embedded resource* (recurso embutido) é um arquivo copiado para dentro do assembly no build. `LogicalName` fixa
o nome pelo qual ele é procurado (senão o MSBuild derivaria um a partir do caminho da pasta). O arquivo do
repositório é a fonte única: o teste `Repository_copy_matches_the_embedded_skill` sobe da pasta do teste até o
`Earshot.slnx` e compara o arquivo com a cópia embutida (com as quebras de linha normalizadas). Como o `earshot.exe`
é um single-file, a skill viaja com ele e é sempre a versão que corresponde ao Earshot instalado.

## Como ela é instalada

### SkillInstallSettings

| Opção | Tipo | Significado |
|---|---|---|
| `-a, --agent <AGENTS>` | `string?` | Separados por vírgula: `claude, codex, copilot, gemini, cursor, antigravity` ou `all`. Padrão: os agentes encontrados. |
| `-p, --project [FOLDER]` | `FlagValue<string>?` | Instalar num projeto. `[FOLDER]` entre colchetes = o valor é opcional: `--project` sozinho quer dizer a pasta atual. `FlagValue<T>` distingue "flag informada" (`IsSet`) do seu valor. |
| `--print` | flag | Só imprime o SKILL.md no stdout. |

`Validate()` roda `SkillTargets.TryParse` sobre `--agent`, para que um agente desconhecido seja recusado antes de
qualquer coisa ser gravada.

### SkillTarget e SkillTargets

```csharp
public sealed record SkillTarget(string Id, string Agents, string UserFolder, string ProjectFolder);

public static readonly SkillTarget Claude = new("claude", "Claude Code", Path.Combine(".claude", "skills"), Path.Combine(".claude", "skills"));

public static readonly SkillTarget Shared = new(
    "agents",
    "Codex, GitHub Copilot, Gemini CLI, Cursor and other Agent Skills tools",
    Path.Combine(".agents", "skills"),
    Path.Combine(".agents", "skills"));

public static readonly SkillTarget Antigravity = new("antigravity", "Antigravity", Path.Combine(".gemini", "config", "skills"), Path.Combine(".agents", "skills"));
```

Três pastas cobrem seis agentes: a maioria lê a pasta compartilhada `.agents/skills`; o Claude Code e o Antigravity
têm suas próprias pastas de usuário. Num projeto, o Antigravity também lê `.agents/skills`.

| Nome do agente | Destino |
|---|---|
| `claude` | Claude |
| `codex`, `copilot`, `gemini`, `cursor`, `agents` | Shared |
| `antigravity` | Antigravity |
| `all` | os três |

| Método | Comportamento |
|---|---|
| `TryParse(text, out targets, out error)` | Divide em `,`, `;` ou espaço; nome desconhecido → `Unknown agent 'x'. Use: ...`. Duplicatas são juntadas e o resultado é posto na ordem fixa de `All` (então `antigravity,claude` dá `claude antigravity`). Vazio → "No agent given." |
| `Detect(home)` | Olha o perfil do usuário: `.claude` → Claude; qualquer uma de `.agents .codex .copilot .gemini .cursor` → Shared; `.gemini\antigravity`, `.gemini\config` ou `.gemini\antigravity-cli` → Antigravity. **Nada encontrado → Claude e Shared**, para que o comando sempre instale em algum lugar útil. |
| `Folders(targets, project, home)` | Caminho completo por destino (perfil ou projeto), agrupado por caminho **sem diferenciar maiúsculas**, para que uma pasta compartilhada por dois destinos seja gravada uma vez só, com os nomes dos agentes juntados. Num projeto, Shared e Antigravity apontam ambos para `.agents/skills`: uma gravação. |

### SkillInstallCommand

```csharp
public override int Execute(CommandContext context, SkillInstallSettings settings, CancellationToken cancellationToken)
{
    var content = ReadSkill();
    if (settings.Print)
    {
        Console.Out.Write(content);
        return 0;
    }

    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    var project = settings.Project is { IsSet: true } p
        ? Path.GetFullPath(string.IsNullOrWhiteSpace(p.Value) ? Environment.CurrentDirectory : p.Value)
        : null;
    IReadOnlyList<SkillTarget> targets;
    if (settings.Agent is not null)
    {
        SkillTargets.TryParse(settings.Agent, out targets, out _);
    }
    else
    {
        targets = project is null ? SkillTargets.Detect(home) : [SkillTargets.Claude, SkillTargets.Shared];
    }

    foreach (var (folder, agents) in SkillTargets.Folders(targets, project, home))
    {
        var target = Install(content, folder);
        Ui.Success($"Skill '{SkillName}' installed for {agents}: {target}");
    }
    // ... hints about how to ask, and about --agent
    return 0;
}
```

- `--print` grava com `Console.Out.Write`, **não** com o Spectre: o texto contém `[` e `]` (links Markdown,
  `[00:12:31]`) que o Spectre leria como markup, e a saída é feita para ser encaminhada por pipe ou colada como está
  (README "Using any other assistant").
- O resultado do `TryParse` não é conferido aqui porque o `Validate()` já garantiu que ele dá certo.
- Num projeto, sem `--agent`, ele grava tanto `.claude/skills` quanto `.agents/skills` (a detecção pelo perfil do
  usuário não significaria nada para um repositório compartilhado com outras pessoas).
- `Install(content, root)` cria `<root>/analyze-meeting/SKILL.md` com `File.WriteAllText`, **sobrescrevendo** uma
  versão mais antiga: rodar o comando de novo depois de uma atualização renova a skill (o README diz isso).
- `ReadSkill()` lê o recurso de manifesto `Earshot.Skills.analyze-meeting.SKILL.md`; um build sem ele lança
  "The embedded skill is missing from this build."

## Conectar o Claude e o Codex (`earshot connect`)

A skill ensina um agente a ler uma transcrição que o usuário lhe entrega. Para **achar** uma ("o que decidimos sobre as
notas na semana passada?"), o agente precisa do [servidor MCP](../08-concepts/json-rpc-and-mcp.md) do Earshot, ou seja,
de uma entrada nas configurações do próprio agente. Ninguém deveria ter de colar um comando num terminal para isso,
então `earshot connect claude|codex|all` escreve a entrada e instala a skill. O app roda esse mesmo comando: no fim da
configuração inicial e por trás dos botões *Conectar* da página *Resumos com IA* ([App: páginas](app-pages.md#setupviewmodel-e-setupwindow)).
Conectar não envia nada a ninguém: o próprio agente inicia o `earshot.exe mcp` quando precisa dele.

O [`AgentConnector`](../../../../src/Earshot.Core/Agents/AgentConnector.cs) (criado com `ForThisUser()`) conhece os lugares:

| Agente | Lugar | Como |
|---|---|---|
| Codex | `~/.codex/config.toml` (ou a pasta em `CODEX_HOME`) | O `CodexConfig` acrescenta a tabela `[mcp_servers.earshot]` com `command` e `args = ["mcp"]`; todas as outras linhas ficam byte a byte. |
| App Claude | `claude_desktop_config.json` em `%APPDATA%\Claude`, e no AppData próprio do app quando ele foi instalado como pacote do Windows (`%LOCALAPPDATA%\Packages\Claude_*\LocalCache\Roaming\Claude`) | O `ClaudeDesktopConfig` acrescenta `mcpServers.earshot`; os outros servidores e configurações ficam. |
| Claude Code | o comando dele, achado no `PATH` ou em `~/.local/bin` | `claude mcp add earshot --scope user -- <earshot.exe> mcp` (no máximo um minuto). O `~/.claude.json` só é lido, para saber o que está lá. |

| Membro | Comportamento |
|---|---|
| `IsFound(agent)` | O app, a pasta de configurações ou o comando dele está neste computador. |
| `Places(agent, exe)` | Um `AgentPlace(Name, Connected)` para cada lugar em que o agente é usado aqui: conectado quando a entrada dele roda **este** `earshot.exe`. O Claude tem dois, o app e o Claude Code. |
| `IsConnected(agent, exe)` | Todos esses lugares estão conectados. |
| `Connect(agent, exe)` | Um `AgentStep(Name, Ok, Detail)` por lugar; vazio quando o agente não está neste computador. Uma entrada que aponta para outro caminho (o Earshot mudou de lugar ou foi reinstalado) é substituída. |
| `Disconnect(agent, exe)` | Remove a entrada só onde ela roda este `earshot.exe`: a entrada de outra instalação nunca é tocada. |
| `UserHome` | O perfil do usuário, ou `<EARSHOT_HOME>\profile` para uma cópia com pasta de dados própria, que nunca chega aos agentes de verdade. |

Um arquivo de configurações de outro programa é alterado com cuidado: uma cópia de como ele estava antes do Earshot fica ao lado
(`<arquivo>.earshot-backup`), o texto novo passa pelo
[`SafeFile.WriteAllTextAtomic`](core-shared.md#safefile), e um arquivo que não dá para entender (JSON quebrado, servidores
MCP escritos em uma linha só no TOML) fica como está, com um erro que diz qual é.

O [`ConnectCommand`](../../../../src/Earshot.Cli/Commands/ConnectCommand.cs) imprime uma linha por passo e depois instala
a skill para o agente que conectou. Um agente pedido pelo nome e não encontrado é um erro (saída 1); com `all`, quem não
está ali é pulado. `--remove` desfaz as entradas, não a skill; o desinstalador roda `earshot connect all --remove`
e depois `earshot skill remove` ([Instalador](../05-operations/03-installer.md)).

## Remover a skill (`earshot skill remove`)

O [`SkillRemoveCommand`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs) apaga a skill do perfil do usuário, nas
pastas de todos os agentes, e cada pasta `analyze-meeting` que ficar vazia. Um arquivo que o usuário mudou é dele e fica.
Para saber, ele compara o SHA-256 do arquivo (sem contar as quebras de linha) com `Published`, a lista de todo `SKILL.md`
que o Earshot já publicou: **uma mudança na skill acrescenta o hash dela ali**, e um teste falha até isso ser feito. As
cópias instaladas com `--project` são dos projetos e não são procuradas.

## E se...?

| Situação | O que acontece |
|---|---|
| Nenhuma pasta de agente no perfil | Instala para o Claude Code e para a pasta compartilhada `.agents/skills`. |
| `--agent notepad` | `Validate` falha: `✗ Unknown agent 'notepad'. Use: ...`, saída 1, nada gravado. |
| O usuário editou o SKILL.md instalado | Ele é sobrescrito pelo próximo `skill install`; o `skill remove` e o desinstalador o deixam. |
| `--project` sem pasta | A pasta atual. |
| Um agente fora dos seis | `--print` e colar o texto como instruções do assistente. |
| O front matter do resumo está malformado | O parser do Earshot não obtém os detalhes; a transcrição continua funcionando. Veja [core-output.md](core-output.md). |
| O Claude ou o Codex estava aberto durante o `earshot connect` | O comando avisa para fechar e abrir de novo: os agentes leem as configurações ao iniciar. |
| O `config.toml` já lista os servidores como `mcp_servers = { ... }` | Fica intocado; o passo falha e diz por quê, saída 1. |
| Um segundo Earshot é conectado a partir de outra pasta | O agente tem uma entrada `earshot` só: vale o último `connect`, e remover a outra instalação não a leva embora. |
| As gravações foram apagadas pela retenção | A skill manda o agente usar o `.mp3` ao lado da transcrição, ou trabalhar a partir do texto. |

## Configurações que afetam este módulo

| Chave | Padrão | Efeito |
|---|---|---|
| `Details.FromSummary` | `true` | Usar o front matter do `.summary.md` como detalhes da reunião (tem prioridade sobre os locais). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Onde o agente procura e grava os resumos. |
| `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days` | veja [core-configuration.md](core-configuration.md) | Se o áudio que a skill menciona existe. |

## Testes

| Teste | O que prova |
|---|---|
| `SkillInstallTests.Embedded_skill_has_valid_front_matter` | Começa com `---`, tem `name: analyze-meeting`, uma descrição e "reunião" (gatilho em português). |
| `SkillInstallTests.Skill_saves_the_summary_where_earshot_expects_it` | A skill cita `1400-ms-teams` + `MeetingSummary.Suffix` e tem a seção 6: o código e as instruções concordam quanto ao nome do arquivo. |
| `SkillInstallTests.Install_writes_skill_md_and_overwrites_older_versions` | `<root>/analyze-meeting/SKILL.md`, sobrescrito. |
| `SkillInstallTests.Repository_copy_matches_the_embedded_skill` | O recurso embutido é o arquivo do repositório. |
| `SkillInstallTests.Description_fits_every_agent` | Descrição com 1–500 caracteres. |
| `SkillInstallTests.Agents_map_to_skill_folders` (5 casos) | Nomes de agentes → destinos, em ordem fixa. |
| `SkillInstallTests.Unknown_agents_are_rejected` | O erro cita o agente inválido. |
| `SkillInstallTests.Detects_the_agents_installed_in_the_profile` | Padrão de reserva, `.codex` sozinho, os três. |
| `SkillInstallTests.Folders_are_written_once_per_path` | Três pastas de usuário; duas pastas de projeto, a segunda compartilhada com o Antigravity. |
| `ConnectTests` (9 testes) | A tabela do Codex e a entrada do Claude são criadas, mudam de caminho e são removidas enquanto o resto fica; um caminho com aspas é TOML válido; o que não dá para mudar com segurança fica como está; um agente que não está aqui não cria nada; o Claude Code é conectado com o comando dele (um falso). |
| `AgentLinkTests` (App, 4 testes) | Um botão conecta e desconecta; uma falha é mostrada; o Claude conectado em um lugar só diz onde e oferece os dois botões; um agente que não está aqui não pode ser conectado. |

## Autoavaliação

1. Por que a descrição da skill está limitada a 500 caracteres, e por que contém frases em português?
   <details><summary>Resposta</summary>O Codex limita as descrições de skills a 500 caracteres. A descrição é o que o agente lê para decidir se carrega a skill, então ela inclui os pedidos que o dono do projeto realmente digita, em português.</details>
2. Como a saída da skill volta para o Earshot?
   <details><summary>Resposta</summary>Por meio do <code>&lt;name&gt;.summary.md</code>: o front matter YAML dele (assunto, tags, pessoas, resumo) é lido pelo <code>MeetingDetails</code> e mostrado e pesquisado pelo app, pelo <code>earshot search</code> e pelo servidor MCP quando <code>Details.FromSummary</code> está ligado.</details>
3. Por que `skill install --print` usa `Console.Out.Write` em vez de `AnsiConsole`?
   <details><summary>Resposta</summary>A skill contém colchetes que o Spectre interpretaria como markup, e a saída é feita para ser copiada ou encaminhada por pipe sem alterações.</details>
4. Por que o `earshot transcribe` mantém os timestamps da gravação inteira com `--from`?
   <details><summary>Resposta</summary>Para que um agente que reconfere um trecho receba linhas com os mesmos horários da transcrição e possa compará-las diretamente.</details>
5. Como o SKILL.md do repositório é mantido idêntico ao que está dentro do `earshot.exe`?
   <details><summary>Resposta</summary>É o mesmo arquivo, embutido no build com um <code>LogicalName</code> fixo; um teste compara o arquivo do repositório com o recurso embutido.</details>
6. Por que `SkillTargets.Folders` agrupa por caminho?
   <details><summary>Resposta</summary>Vários destinos podem apontar para a mesma pasta (num projeto, Shared e Antigravity usam ambos <code>.agents/skills</code>); agrupar faz com que ela seja gravada uma vez só e cite todos os agentes atendidos.</details>

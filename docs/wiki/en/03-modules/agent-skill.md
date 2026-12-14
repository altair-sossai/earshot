# The agent skill: analyze-meeting

[← App: pages](app-pages.md) · [Modules](README.md) · [Home](../README.md) · Next: [Tests →](../04-tests/01-tests.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

Folder: [`skills/analyze-meeting`](../../../../skills/analyze-meeting) and the installer in
[`src/Earshot.Cli/Commands/SkillCommand.cs`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs)

```
skills/analyze-meeting/
└── SKILL.md               ← instructions for a coding agent: transcript → report + summary file (253 lines)
src/Earshot.Cli/
├── Earshot.Cli.csproj     ← embeds SKILL.md in earshot.exe as "Earshot.Skills.analyze-meeting.SKILL.md"
└── Commands/
    ├── SkillCommand.cs    ← "earshot skill install" and "skill remove": SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand, SkillRemoveCommand
    └── ConnectCommand.cs  ← "earshot connect": Claude and Codex search the meetings, and get the skill too
src/Earshot.Core/Agents/
├── AgentConnector.cs      ← who is on this computer, who is connected; connects and disconnects
├── CodexConfig.cs         ← Earshot's table in Codex's config.toml
└── ClaudeDesktopConfig.cs ← Earshot's entry in the Claude app's claude_desktop_config.json
```

Pieces outside the folder that take part:

| Piece | Role |
|---|---|
| [`Core/Output/MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs) | `Suffix = ".summary.md"`: the file the skill writes and Earshot reads (never writes). |
| [`Core/Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | Reads the YAML front matter (`subject`, `tags`, `people`, `summary`) the skill puts at the top of the summary. See [core-output.md](core-output.md). |
| `Details.FromSummary` (`EarshotOptions`) | Default `true`: use the details an agent wrote; they win over the local ones. |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Deletes `<name>.summary.md` together with its transcript. |
| `earshot transcribe --from --to --no-save`, `earshot vocabulary`, `earshot config show` | Commands the skill tells the agent to run. See [cli-program-and-commands.md](cli-program-and-commands.md). |
| `earshot mcp` | The other way agents reach meetings (search/read), see [json-rpc and MCP](../08-concepts/json-rpc-and-mcp.md); `earshot connect` sets it up ([below](#connecting-claude-and-codex-earshot-connect)). |
| [`tests/Earshot.Tests/Cli/SkillInstallTests.cs`](../../../../tests/Earshot.Tests/Cli/SkillInstallTests.cs) | Tests. |
| [`tests/Earshot.Tests/Cli/ConnectTests.cs`](../../../../tests/Earshot.Tests/Cli/ConnectTests.cs), [`AgentLinkTests.cs`](../../../../tests/Earshot.App.Tests/AgentLinkTests.cs) | Tests of `earshot connect` and of the app's *Connect* buttons. |
| README "From transcript to tasks (AI agents)", "Daily workflow" | User documentation. |

## What it is for

A transcript is raw material: an hour of "Speaker 2: so this field here...". What the user really wants after a
client meeting is **the work**: what was decided, which requirements came up, where each one lands in *their*
code, the tasks in order, the questions to ask back. A coding agent (Claude Code, Codex, Copilot, Gemini CLI,
Cursor, Antigravity) already has the project open and can read code. It only needs to be told *how* to read an
Earshot transcript and *what* to produce.

That is a **skill**: a Markdown file (`SKILL.md`) in the open [Agent Skills](https://agentskills.io) format,
with YAML front matter (`name`, `description`) and instructions. Agents load the description up front and the
body only when a request matches. Earshot ships one, `analyze-meeting`, inside `earshot.exe`, and
`earshot skill install` copies it to the folders agents read.

> 📖 **From scratch:** [Large language models](../08-concepts/large-language-models.md),
> [Markdown and YAML front matter](../08-concepts/markdown-and-yaml-front-matter.md) and
> [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md) (why a transcript must be read critically).

```mermaid
flowchart LR
    A["skills/analyze-meeting/SKILL.md (repo)"] -- "EmbeddedResource at build" --> B["earshot.exe"]
    B -- "earshot skill install" --> C["~/.claude/skills/analyze-meeting/SKILL.md"]
    B --> D["~/.agents/skills/... (Codex, Copilot, Gemini CLI, Cursor)"]
    B --> E["~/.gemini/config/skills/... (Antigravity)"]
    B -- "--print" --> F["stdout (paste into any assistant)"]
    C --> G["Agent: 'analise a reunião de hoje'"]
    G --> H["Reads transcript, screenshots, audio, code"]
    H --> I["Report in chat"]
    H --> J["1400-ms-teams.summary.md next to the transcript"]
    J -- "front matter" --> K["Earshot app list, search, MCP"]
```

## What the skill says, section by section

The skill is instructions for a language model, so its "code" is prose. Each section is shown with *why* it is
there. Commit messages cited are from `git log -- skills/analyze-meeting/SKILL.md`.

### Front matter

```yaml
---
name: analyze-meeting
description: Turns Earshot meeting transcripts (Markdown with "Me", "Others" or "Speaker N" lines, screenshots, audio) into an analysis for the project in the workspace - decisions, requirements, where each lands in the code, tasks, open questions - and saves a plain-language summary next to the transcript (<name>.summary.md). Use it when the user shares a transcript or asks e.g. "analise a reunião de hoje", "faça a ata" or "what came out of this meeting?". Replies in the user's language.
---
```

- `name` is the folder name and how the user invokes it explicitly (`/analyze-meeting <file>` in Claude Code).
- `description` is what the agent sees **before** deciding to load the skill, so it carries the triggers: the
  shape of the input ("Me", "Speaker N" lines), the outputs, and example requests, including Portuguese ones
  ("analise a reunião de hoje", "faça a ata"), because the owner works in Portuguese.
- It must fit in **500 characters**: Codex's limit (commit `eefaf67`; test `Description_fits_every_agent`).

### Introduction

The agent is cast as "the colleague who was paying attention *and* knows the codebase", and told to **reply in
the user's language**, headings included, whatever the language of the skill. The skill is written in English
(so every agent reads it well), while the example report headings are in Portuguese.

### 1. Find and read the transcript

What it teaches the agent about Earshot's files (all checked against the code):

| Fact in the skill | Where it comes from |
|---|---|
| Transcripts folder is `Output.TranscriptsDir` in `%APPDATA%\Earshot\config.json`, default `Documents\Earshot\Transcripts`; `earshot config show` prints it | `EarshotPaths.ConfigDir`, `DefaultTranscriptsDir` |
| Grouped by day: `<TranscriptsDir>\2026-12-02\1400-ms-teams.md`; a meeting's name can be in the file name and `title:` front matter | `TranscriptWriter` / commit `1a876cd` |
| Screenshots in the folder of the same name, embedded as `![Screenshot 00:12:34 - <title>](1400-ms-teams/00-12-34.png)` or a text line | [cli-screenshots.md](cli-screenshots.md) |
| `.summary.md` files are not transcripts: never pick one as "the last meeting" | `MeetingSummary.Suffix` |
| Front matter `app`, `start`, `end`, `duration`, `language`; lines `**[00:12:31] Speaker 1:** text` | `TranscriptWriter.RenderMarkdown` |
| Audio next to the transcript (`0902-teams.mp3`, `.me.mp3`, `.others.mp3`, or `.wav`), listed as `audio_files:` | `Output.TranscriptAudio`, `MeetingAudioExporter` |
| Original recordings `me.wav` / `others.wav` (16 kHz mono, same clock) in the folder of the `audio:` line, kept 30 days by default; older transcripts: find the `session.json` whose `TranscriptPath` matches | `SessionStore`, `Retention.Days = 30` |

It also handles **several meetings** ("today's meetings"): list them first (time, app, duration, topic), skip empty
ones, one section each, then one consolidated list of tasks (commit `eefaf67`). And it asks the agent to confirm
the picked files before a long analysis: a wrong file wastes a long, costly answer.

### Checking a doubtful passage against the audio

When a name, number or amount is unclear, the agent should not guess: either listen to the audio (if it can) or
**re-transcribe just that stretch**:

```
earshot transcribe "<audio folder>\others.wav" --from 12:20 --to 13:10 --no-save
```

This is why `TranscribeCommand` has `--from/--to` with timestamps of the *full* recording and `--no-save` (print,
write nothing): the agent gets lines it can compare one-to-one with the transcript. `--speaker Me`, `--diarize`
and `--language en` are suggested for the matching cases, and the window must stay short (a whole meeting takes
long). The report must say which points were confirmed by the audio.

### 2. Understand who is speaking

`Me` is the user; `Others` everyone else; `Speaker N` are diarization's anonymous voices, **hints, not facts**
(two people merged, one split; see [clustering](../08-concepts/clustering.md)). A real name as the label means
Earshot recognized a taught voice (`earshot voices add`): trust it more, but not blindly. Names and roles are
inferred from the conversation; "never invent names".

### 3. Read the transcript critically

Speech recognition errs on names and jargon; the skill gives real-looking Portuguese examples ("pagar me" for
Pagar.me, "es torno" for estorno, "cê esse vê" for CSV) and asks the agent to recover meaning from the project's
vocabulary. It separates **decisions**, **requirements**, **ideas**, **commitments** and **open questions**, and
"the final position wins" when someone changes their mind.

### 4. Study the project before mapping work

Read the README and structure, search the code for each topic, classify each requirement as **exists / partial /
missing**, and note constraints the client may not know. "Do not change any code during this analysis unless the
user asks." This section is what makes the skill more than a summarizer: the value is the link to the code.

### 5. Write the report

A fixed Markdown template (headings translated to the user's language): Resumo, Participantes, Decisões (with
`[hh:mm:ss]`), Requisitos (table with type, priority and a short quoted evidence with timestamp), Impacto no
projeto (state in code with file paths, change, size P/M/G), Tarefas sugeridas (ordered by dependency),
Compromissos e prazos, Dúvidas para confirmar, Riscos, and **Vocabulário para o Earshot**.

Guidelines: every claim cites a timestamp; prefer verifiable statements with file paths; label estimates; keep it
scannable; say each thing once; a meeting with no substance gets a short answer.

The **vocabulary** section closes a loop: terms Whisper got wrong (with the correct spelling from the code, the
form that came out and a timestamp) become a ready-to-run `earshot vocabulary add ...` command. The agent must run
`earshot vocabulary` first to skip known terms, keep the list short (about 600 characters; Whisper reads only
the end of its prompt, see `VocabularyReport` in [cli-program-and-commands.md](cli-program-and-commands.md)) and
**not run the command**: the user decides.

### 6. Save a summary of the meeting next to the transcript

Added by commit `37f142e` and extended by `9def4d5`. Every analysis also writes `<name>.summary.md` next to the
transcript (UTF-8, the user's language), **without being asked**, rewriting it if it exists. It is for a person
weeks later, in plain sentences, with a fixed front matter:

```markdown
---
subject: "<Assunto da reunião>"
tags: [<projeto>, <cliente>, <sistema ou módulo>, <tema principal>]
people: [<Nome>, <Nome>]
summary: "<Uma ou duas frases: por que a reunião aconteceu e o que saiu dela.>"
---
```

This is a **contract with Earshot's code**: `MeetingDetails` parses these four keys, the app's Meetings page shows
the subject as the title with tags and people, and `earshot search` and the MCP server search them
(`Details.FromSummary`). So the skill is precise about the format: `subject` at most about 8 words and never just
"Reunião"; 3 to 6 tags, no people, no generic words; `people` never "Me" or "Speaker 1"; values in double quotes
with `\"` escaped. No file paths, IDs or tables in the summary (those belong to the report).

### 7. Offer next steps

Save the report in the project (`docs/meetings/...`), open issues, draft a follow-up e-mail, start on a task:
only when the user agrees. And a privacy rule: transcripts may hold confidential client information; do not commit
them or send them to external services unless asked.

## How it is embedded

```xml
<ItemGroup>
  <!-- Agent skill (SKILL.md) that turns transcripts into project tasks; "earshot skill install" writes it out. -->
  <EmbeddedResource Include="..\..\skills\analyze-meeting\SKILL.md" LogicalName="Earshot.Skills.analyze-meeting.SKILL.md" />
</ItemGroup>
```

An *embedded resource* is a file copied into the assembly at build time. `LogicalName` fixes the name it is looked
up by (otherwise MSBuild would derive one from the folder path). The repository file is the single source: the
test `Repository_copy_matches_the_embedded_skill` walks up from the test folder to `Earshot.slnx` and compares the
file with the embedded copy (line endings normalized). Because `earshot.exe` is a single file, the skill travels
with it and is always the version that matches the installed Earshot.

## How it is installed

### SkillInstallSettings

| Option | Type | Meaning |
|---|---|---|
| `-a, --agent <AGENTS>` | `string?` | Comma-separated: `claude, codex, copilot, gemini, cursor, antigravity` or `all`. Default: the agents found. |
| `-p, --project [FOLDER]` | `FlagValue<string>?` | Install into a project. `[FOLDER]` in square brackets = the value is optional: `--project` alone means the current folder. `FlagValue<T>` tells "flag given" (`IsSet`) apart from its value. |
| `--print` | flag | Only print SKILL.md to stdout. |

`Validate()` runs `SkillTargets.TryParse` on `--agent` so an unknown agent is refused before anything is written.

### SkillTarget and SkillTargets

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

Three folders cover six agents: most read the shared `.agents/skills`; Claude Code and Antigravity have their own
user folders. In a project, Antigravity also reads `.agents/skills`.

| Agent name | Target |
|---|---|
| `claude` | Claude |
| `codex`, `copilot`, `gemini`, `cursor`, `agents` | Shared |
| `antigravity` | Antigravity |
| `all` | all three |

| Method | Behaviour |
|---|---|
| `TryParse(text, out targets, out error)` | Splits on `,`, `;` or space; unknown name → `Unknown agent 'x'. Use: ...`. Duplicates are merged and the result is put in the fixed order of `All` (so `antigravity,claude` gives `claude antigravity`). Empty → "No agent given." |
| `Detect(home)` | Looks at the user profile: `.claude` → Claude; any of `.agents .codex .copilot .gemini .cursor` → Shared; `.gemini\antigravity`, `.gemini\config` or `.gemini\antigravity-cli` → Antigravity. **Nothing found → Claude and Shared**, so the command always installs somewhere useful. |
| `Folders(targets, project, home)` | Full path per target (profile or project), grouped by path **case-insensitively** so a folder shared by two targets is written once, with the agents' names joined. In a project, Shared and Antigravity both map to `.agents/skills`: one write. |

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

- `--print` writes with `Console.Out.Write`, **not** Spectre: the text contains `[` and `]` (Markdown links,
  `[00:12:31]`) that Spectre would read as markup, and the output is meant to be piped or pasted as is (README
  "Using any other assistant").
- The `TryParse` result is not checked here because `Validate()` already guaranteed it succeeds.
- In a project, without `--agent`, it writes both `.claude/skills` and `.agents/skills` (detection of the user
  profile would not mean anything for a repository shared with others).
- `Install(content, root)` creates `<root>/analyze-meeting/SKILL.md` with `File.WriteAllText`, **overwriting** an
  older version: running the command again after an update refreshes the skill (README says so).
- `ReadSkill()` reads the manifest resource `Earshot.Skills.analyze-meeting.SKILL.md`; a build without it throws
  "The embedded skill is missing from this build."

## Connecting Claude and Codex (`earshot connect`)

The skill tells an agent how to read a transcript the user hands it. To **find** one ("what did we decide about the
invoices last week?") the agent needs Earshot's [MCP server](../08-concepts/json-rpc-and-mcp.md), which means an entry
in the agent's own settings. Users should not have to paste a command in a terminal for that, so
`earshot connect claude|codex|all` writes the entry and installs the skill. The app runs this same command: at the end
of its setup and behind the *Connect* buttons of the *AI summaries* page ([App: pages](app-pages.md#setupviewmodel-and-setupwindow)).
Connecting sends nothing to anyone: the agent starts `earshot.exe mcp` itself, when it needs it.

[`AgentConnector`](../../../../src/Earshot.Core/Agents/AgentConnector.cs) (built with `ForThisUser()`) knows the places:

| Agent | Place | How |
|---|---|---|
| Codex | `~/.codex/config.toml` (or the folder in `CODEX_HOME`) | `CodexConfig` adds the table `[mcp_servers.earshot]` with `command` and `args = ["mcp"]`; every other line stays byte for byte. |
| Claude app | `claude_desktop_config.json` in `%APPDATA%\Claude`, and in the app's own AppData when it was installed as a Windows package (`%LOCALAPPDATA%\Packages\Claude_*\LocalCache\Roaming\Claude`) | `ClaudeDesktopConfig` adds `mcpServers.earshot`; the other servers and settings stay. |
| Claude Code | its own command, found on the `PATH` or in `~/.local/bin` | `claude mcp add earshot --scope user -- <earshot.exe> mcp` (at most one minute). `~/.claude.json` is only read, to know what is there. |

| Member | Behaviour |
|---|---|
| `IsFound(agent)` | Its app, its settings folder or its command is on this computer. |
| `Places(agent, exe)` | An `AgentPlace(Name, Connected)` for each place the agent is used in here: connected when its entry runs **this** `earshot.exe`. Claude has two, the app and Claude Code. |
| `IsConnected(agent, exe)` | All of those places are connected. |
| `Connect(agent, exe)` | One `AgentStep(Name, Ok, Detail)` per place; empty when the agent is not on this computer. An entry that points to another path (Earshot was moved or installed again) is replaced. |
| `Disconnect(agent, exe)` | Removes the entry only where it runs this `earshot.exe`: another install's entry is never touched. |
| `UserHome` | The user's profile, or `<EARSHOT_HOME>\profile` for a copy with its own data folder, which never reaches the real agents. |

A settings file that belongs to another program is changed with care: a copy of how it was before Earshot is kept next to it
(`<file>.earshot-backup`), the new text goes through
[`SafeFile.WriteAllTextAtomic`](core-shared.md#safefile), and a file that cannot be understood (broken JSON, MCP servers
written inline in the TOML) is left as it is, with an error that names it.

[`ConnectCommand`](../../../../src/Earshot.Cli/Commands/ConnectCommand.cs) prints one line per step, then installs the
skill for the agent it connected. One agent asked by name and not found is an error (exit 1); with `all`, whoever is not
there is skipped. `--remove` undoes the entries, not the skill; the uninstaller runs `earshot connect all --remove`
and then `earshot skill remove` ([Installer](../05-operations/03-installer.md)).

## Removing the skill (`earshot skill remove`)

[`SkillRemoveCommand`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs) deletes the skill from the user's profile, in
the folders of every agent, and each `analyze-meeting` folder left empty. A file the user changed is theirs and stays. To
tell, it compares the file's SHA-256 (line ends aside) with `Published`, the list of every `SKILL.md` Earshot has shipped:
**a change to the skill adds its hash there**, and a test fails until it does. Copies installed with `--project` belong to
the projects and are not looked for.

## What if...?

| Situation | What happens |
|---|---|
| No agent folder in the profile | Installs for Claude Code and the shared `.agents/skills`. |
| `--agent notepad` | `Validate` fails: `✗ Unknown agent 'notepad'. Use: ...`, exit 1, nothing written. |
| The user edited their installed SKILL.md | It is overwritten by the next `skill install`; `skill remove` and the uninstaller leave it. |
| `--project` without a folder | The current folder. |
| An agent other than the six | `--print` and paste the text as the assistant's instructions. |
| The summary's front matter is malformed | Earshot's parser does not get the details; the transcript still works. See [core-output.md](core-output.md). |
| Claude or Codex was open during `earshot connect` | The command says to close and open it again: agents read their settings when they start. |
| `config.toml` already lists its servers as `mcp_servers = { ... }` | Left alone; the step fails and says why, exit 1. |
| A second Earshot is connected from another folder | The agent has one `earshot` entry: the last `connect` wins, and removing the other install does not take it away. |
| The recordings were deleted by retention | The skill tells the agent to use the `.mp3` next to the transcript, or work from the text. |

## Settings that affect this module

| Key | Default | Effect |
|---|---|---|
| `Details.FromSummary` | `true` | Use the front matter of `.summary.md` as the meeting's details (wins over local ones). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Where the agent looks and writes summaries. |
| `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days` | see [core-configuration.md](core-configuration.md) | Whether the audio the skill mentions exists. |

## Tests

| Test | What it proves |
|---|---|
| `SkillInstallTests.Embedded_skill_has_valid_front_matter` | Starts with `---`, has `name: analyze-meeting`, a description, and "reunião" (Portuguese trigger). |
| `SkillInstallTests.Skill_saves_the_summary_where_earshot_expects_it` | The skill names `1400-ms-teams` + `MeetingSummary.Suffix` and has section 6: code and instructions agree on the file name. |
| `SkillInstallTests.Install_writes_skill_md_and_overwrites_older_versions` | `<root>/analyze-meeting/SKILL.md`, overwritten. |
| `SkillInstallTests.Repository_copy_matches_the_embedded_skill` | The embedded resource is the repository file. |
| `SkillInstallTests.Description_fits_every_agent` | Description 1–500 characters. |
| `SkillInstallTests.Agents_map_to_skill_folders` (5 cases) | Agent names → targets, in fixed order. |
| `SkillInstallTests.Unknown_agents_are_rejected` | Error names the bad agent. |
| `SkillInstallTests.Detects_the_agents_installed_in_the_profile` | Fallback, `.codex` alone, all three. |
| `SkillInstallTests.Folders_are_written_once_per_path` | Three user folders; two project folders, the second shared with Antigravity. |
| `ConnectTests` (9 tests) | Codex's table and Claude's entry are added, moved to a new path and removed while everything else stays; a path with a quote is valid TOML; what cannot be changed safely is left alone; an agent that is not here creates nothing; Claude Code is connected with its own command (a fake one). |
| `AgentLinkTests` (App, 4 tests) | One button connects and disconnects; a failure is shown; Claude connected in one place only says where and offers both buttons; an agent that is not here cannot be connected. |

## Self-check

1. Why is the skill's description limited to 500 characters, and why does it contain Portuguese phrases?
   <details><summary>Answer</summary>Codex caps skill descriptions at 500 characters. The description is what the agent reads to decide whether to load the skill, so it includes the requests the owner actually types, in Portuguese.</details>
2. How does the skill's output flow back into Earshot?
   <details><summary>Answer</summary>Through <code>&lt;name&gt;.summary.md</code>: its YAML front matter (subject, tags, people, summary) is read by <code>MeetingDetails</code> and shown and searched by the app, <code>earshot search</code> and the MCP server when <code>Details.FromSummary</code> is on.</details>
3. Why does `skill install --print` use `Console.Out.Write` instead of `AnsiConsole`?
   <details><summary>Answer</summary>The skill contains square brackets that Spectre would parse as markup, and the output is meant to be copied or piped verbatim.</details>
4. Why does `earshot transcribe` keep the full recording's timestamps with `--from`?
   <details><summary>Answer</summary>So an agent re-checking a stretch gets lines with the same times as the transcript and can compare them directly.</details>
5. How is the repository's SKILL.md kept identical to the one inside `earshot.exe`?
   <details><summary>Answer</summary>It is the same file, embedded at build time with a fixed <code>LogicalName</code>; a test compares the repository file with the embedded resource.</details>
6. Why does `SkillTargets.Folders` group by path?
   <details><summary>Answer</summary>Several targets can map to the same folder (in a project, Shared and Antigravity both use <code>.agents/skills</code>); grouping writes it once and names all the agents served.</details>

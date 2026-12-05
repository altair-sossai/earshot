---
name: analyze-meeting
description: Turns Earshot meeting transcripts (Markdown with "Me", "Others" or "Speaker N" lines, screenshots, audio) into an analysis for the project in the workspace - decisions, requirements, where each lands in the code, tasks, open questions - and saves a plain-language summary next to the transcript (<name>.summary.md). Use it when the user shares a transcript or asks e.g. "analise a reunião de hoje", "faça a ata" or "what came out of this meeting?". Replies in the user's language.
---

# Analyze a meeting transcript against the project

The user just had a meeting (requirements gathering, technical alignment, a demo, a status call) and
hands you its transcript. Your job is to be the colleague who was paying attention *and* knows the
codebase: explain what was agreed, and translate it into concrete work in **this** project.

Reply in the language the user writes to you (if they write in Portuguese, the whole report is in
Portuguese, including headings), regardless of the language of this skill.

## 1. Find and read the transcript

- Use the file the user gave you. If they did not give one, look in the Earshot transcripts folder
  (`Output.TranscriptsDir` in `%APPDATA%\Earshot\config.json`, default `Documents\Earshot\Transcripts`;
  `earshot config show` prints it). Transcripts are grouped by day, e.g.
  `<TranscriptsDir>\2026-12-02\1400-ms-teams.md`, with each meeting's screenshots in the folder of the
  same name next to it (`1400-ms-teams\`). When the app showed the meeting's name, it is in the file name
  and the front matter (`1400-ms-teams-sprint-review.md`, `title: "Sprint Review"`): use it to find
  "the sprint review" and as the meeting's subject.
  - "the last meeting" / "a reunião": the most recent transcript.
  - "today's meetings" / "as reuniões de hoje" / a date: every transcript of that day's folder.
  Tell the user which file(s) you picked and check they are the right ones before a long analysis.
  Files ending in `.summary.md` (e.g. `1400-ms-teams.summary.md`) are not transcripts: they are the
  summaries written by earlier analyses (section 6). Never pick one as "the last meeting"; the
  transcript next to it is the source of truth.
- When the request covers several meetings (e.g. the end of a working day), list them first (time,
  app, duration, one-line topic), skip the ones with no substance, analyze each relevant meeting in
  its own section, and finish with one consolidated list of tasks and open questions, merging what
  the meetings repeat. Ask which project each meeting belongs to if they clearly concern different
  codebases and only one is open.
- Read the whole file. Earshot transcripts start with YAML front matter (`app`, `start`, `end`,
  `duration`, `language`) followed by lines like `**[00:12:31] Speaker 1:** text`.
- If several files are given (e.g. two meetings, or a transcript plus the user's own notes), read all
  of them and treat later information as superseding earlier information.
- Transcripts may contain screenshots the user took during the meeting, as Markdown images such as
  `![Screenshot 00:12:34 - <window title>](1400-ms-teams/00-12-34.png)` (relative to the transcript's
  folder; in text transcripts, lines like `[00:12:34] Screenshot: 1400-ms-teams/00-12-34.png`). Open
  every one of them: they show what was on screen when it was taken (the system being discussed, a
  mockup, a spreadsheet, an error message) and are often what "this field", "that screen" or "here"
  refer to in the lines around them. Read each image together with the speech just before and after it,
  and use what it shows (screen names, labels, fields, values) to find the matching code. If an image
  file is missing, say so and continue with the text.
- The meeting's **audio** is usually right next to the transcript, with the same name:
  `0902-teams.mp3` (both sides mixed), and possibly `0902-teams.me.mp3` / `0902-teams.others.mp3`
  (`.wav` instead of `.mp3` in some setups). The front matter lists them as `audio_files: [...]`
  (text transcripts: `Audio files:`). Same clock as the transcript: `[00:12:31]` is 12 min 31 s in.
  When pointing the user to a passage, give the file and the time so they can play it.
- The original recordings are usually kept too (30 days by default). The transcript's front matter
  line `audio: <folder>` (text transcripts: `Audio: <folder>`) points to a folder with `me.wav` (the
  user's microphone) and `others.wav` (everyone else, i.e. the computer's sound): 16 kHz mono WAV on
  the same clock as the transcript, so `[00:12:31]` is 12 min 31 s into both files. Older transcripts
  have no such line: look in the recordings folder (`Output.AudioDir`, shown by `earshot config show`)
  for the subfolder whose `session.json` has this transcript as `TranscriptPath`. If the folder is gone,
  retention already deleted it; work from the text.

### Checking a doubtful passage against the audio

When something that matters is unclear in the text (a garbled sentence, a name, a number, an amount,
a date, who said it), go back to the audio for that stretch instead of guessing:

- If you can listen to audio files, listen to that stretch of the `.mp3` next to the transcript, or of
  `others.wav` / `me.wav`.
- Otherwise transcribe just that stretch again, which prints it with the meeting's timestamps and
  writes no file:
  `earshot transcribe "<audio folder>\others.wav" --from 12:20 --to 13:10 --no-save`
  If the recordings folder is gone, use the `.mp3` next to the transcript instead of `others.wav`.
  Add `--speaker Me` for `me.wav`, `--diarize` to tell voices apart, or try `--language en` (or
  another language) when the passage was in another language or mixed. Keep the window to a few
  minutes: transcribing a whole meeting again takes long, so do it only when the user asks.
- In the report, say which points you confirmed (or corrected) with the audio.

## 2. Understand who is speaking

- `Me` (or the user's configured label) is the person asking you - usually the developer/consultant.
- `Others` is everyone on the other side of the call; `Speaker 1`, `Speaker 2`... are individual
  voices when diarization was on. Labels are anonymous and occasionally wrong (two people merged, one
  person split), so use them as hints, not facts. A real name as the label (e.g. `Ana`) means Earshot
  recognized a voice the user taught it (`earshot voices add`): trust it more than a name you infer, but
  it can still be wrong when two voices sound alike.
- Infer names and roles from the conversation ("obrigado, João", "como gerente de TI eu..."). If the
  user told you who attended, use that. Never invent names; when unsure, say "Speaker 2 (provavelmente
  o cliente)" instead of guessing.

## 3. Read the transcript critically

Transcripts are produced by speech recognition, so expect errors, especially in names, product
terms and jargon (e.g. "pagar me" for Pagar.me, "es torno" for estorno, "cê esse vê" for CSV, an
English word replacing a Portuguese one). Use the project's vocabulary to recover the intended
meaning. When a key point depends on an uncertain interpretation, check that stretch of the audio
(see above); if it is still uncertain, say so and list it among the questions to confirm. Separate
clearly:

- **Decisions** (something was agreed), **requirements/requests** (something the client needs),
  **ideas or possibilities** (mentioned but not agreed), **commitments** (who will do what by when),
  and **open questions** (doubts, contradictions, things left for later).
- Speakers change their minds during meetings: the final position wins, and mention the change if it
  matters.

## 4. Study the project before mapping work

The value of this analysis is connecting the conversation to the code, so look before you write:

- Read the README/docs and get the structure of the solution (projects, modules, layers).
- For each topic from the meeting, search for the related code (entities, endpoints, services,
  screens, integrations, configuration, tests) and determine whether it already **exists**, exists
  **partially**, or is **missing**.
- Note constraints you discover in the code that the client may not know about (e.g. a status model
  that does not support partial refunds, an integration that only supports one provider).

Do not change any code during this analysis unless the user asks; the goal is a plan they can act on.

## 5. Write the report

Use this structure (translate headings to the user's language; drop sections that would be empty):

```markdown
# <Meeting topic> - <date> (<duration>)

## Resumo
2-5 sentences: who met, why, and the main outcome.

## Participantes
- Me (<user>), Speaker 1 (<inferred role/name or "não identificado">), ...

## Decisões
- <decision> — [hh:mm:ss]

## Requisitos e pedidos
| # | Requisito | Tipo | Prioridade/Prazo | Evidência |
|---|---|---|---|---|
| R1 | ... | Funcional / Não funcional / Integração / Dados | ... | [00:04:12] "short quote" |

## Impacto no projeto
For each requirement: current state in the code (existe / parcial / não existe) with file paths,
what has to change, and a size estimate (P/M/G) with a one-line justification.

## Tarefas sugeridas
- [ ] T1 — <task> (R1; arquivos/áreas: ...; depende de: ...)
Ordered so that dependencies come first; split anything bigger than a few days.

## Compromissos e prazos
- <who> — <what> — <when>

## Dúvidas para confirmar com o cliente
- <question> (por quê: ambiguidade, contradição, termo incerto na transcrição, impacto no esforço)

## Riscos e observações

## Vocabulário para o Earshot
- "<term as it should be written>" — saiu como "<misrecognized form>" [hh:mm:ss]
`earshot vocabulary add "<term 1>" "<term 2>"`
```

Guidelines:

- Every decision and requirement cites its timestamp so the user can go back to the transcript; keep
  quotes short. When a screenshot supports it, cite it too (e.g. "print 00:12:34") and say what it shows.
- Prefer precise, verifiable statements ("`OrderStatus` has no `PartiallyRefunded` value
  (src/Orders/OrderStatus.cs)") over generic advice.
- Size estimates are relative and should be labelled as estimates.
- Keep it scannable: the user should grasp the outcome in a couple of minutes. Say each thing once, in
  the section where it belongs, instead of repeating it across sections; merge requirements that only
  make sense together.
- If the transcript has little substance (small talk, an aborted call, "No speech detected"), say so
  briefly instead of inflating a report.
- **Vocabulary for Earshot**: list names and terms that speech recognition got wrong and will keep
  getting wrong - clients, people, systems, modules, acronyms - with the correct spelling taken from the
  project's code or docs, the form that came out and a timestamp. Include a term new to this project
  (a new module, client or system) even if it came out right once. Run `earshot vocabulary` first and
  leave out what is already there; skip common words. End with the ready-to-run
  `earshot vocabulary add ...` command, but do not run it: the user decides what goes in (the list must
  stay short, about 600 characters, so suggest only terms that matter). Drop the section when there is
  nothing to add.

## 6. Save a summary of the meeting next to the transcript

Every time you analyze a transcript, also write a summary of that meeting **for a person to read**,
next to the transcript, with the same name and the extension `.summary.md`:
`<TranscriptsDir>\2026-12-02\1400-ms-teams.md` gets `1400-ms-teams.summary.md` in the same folder.
One summary per meeting (analyzing a whole day writes one per relevant meeting). If the file already
exists, rewrite it with what you know now. Do this without being asked; the user wants a summary
file for every meeting an agent analyzes. Write it as UTF-8 Markdown, in the user's language, and tell
the user its path at the end of your answer. If the folder cannot be written, say so instead.

The report above is for doing the work; the summary is for remembering the meeting, weeks later, or
for someone who was not there. Write it like a colleague's notes, in plain sentences:

```markdown
---
subject: "<Assunto da reunião>"
tags: [<projeto>, <cliente>, <sistema ou módulo>, <tema principal>]
people: [<Nome>, <Nome>]
summary: "<Uma ou duas frases: por que a reunião aconteceu e o que saiu dela.>"
---

# <Assunto da reunião> - <dd/mm/aaaa>, <hh:mm>-<hh:mm> (<duração>)

**Participantes:** <names or roles, as inferred in section 2>
**Transcrição:** [1400-ms-teams.md](1400-ms-teams.md) · **Áudio:** [1400-ms-teams.mp3](1400-ms-teams.mp3)

## Em poucas palavras
Two to four sentences: why the meeting happened and what came out of it.

## O que foi conversado
One short paragraph per topic, in the order they came up: what was discussed, the arguments and
concerns raised, and where the conversation landed.

## O que ficou decidido
- <decision>

## Próximos passos
- <who> - <what> - <when, if said>

## Pontos em aberto
- <what is still undecided or must be confirmed>
```

- Always start the file with the front matter block above, exactly in that form: Earshot's app shows
  it in its list of meetings and searches it, so the user finds the meeting by subject, tag or person.
  - `subject`: the specific topic in at most about 8 words (the same as the title below), e.g.
    "Refatoração offline do Progress Tracker", never just "Reunião" or "Daily".
  - `tags`: 3 to 6 short tags - the projects, clients, systems, modules and main topics, spelled as in
    the project (e.g. `[STOMP, Braskem, Progress Tracker, IndexedDB]`). No people, no generic words
    such as "reunião".
  - `people`: the names of the people who took part, as identified in section 2 (first names are
    fine); `[]` when no one could be identified. Never "Me", "Others" or "Speaker 1".
  - `summary`: one or two sentences, at most about 60 words.
  - Write the values in the user's language. Put text values in double quotes and write a `"` inside
    them as `\"`; list items with a comma, a colon or a quote go in double quotes too.
- Plain language: no file paths, class names, requirement IDs, tables or size estimates (those belong
  in the report). Explain jargon the first time it shows up when it helps.
- Use the right spelling of names and terms, silently fixing what speech recognition got wrong; when
  something stays uncertain, say so ("aparentemente", "a confirmar") instead of guessing.
- Only what was actually said: no invented names, dates or commitments. Add a timestamp in
  parentheses only where going back to that moment is useful, e.g. "(00:12:31)".
- Length follows the meeting: about half a page for a short call, up to two pages for a long workshop.
  For a meeting with no substance, a few lines saying so are enough.
- Drop the audio link when there is no audio file, and drop sections that would be empty.
- The summary stays next to the transcript: do not copy it into the repository unless the user asks.

## 7. Offer next steps

After the report, offer what would help next - for example saving it as
`docs/meetings/<yyyy-mm-dd>-<topic>.md` in the project, turning the tasks into issues, drafting a
follow-up e-mail to the client with the open questions, or starting on the first task. Do it only
when the user agrees.

Transcripts can contain confidential client information: do not commit them to the repository or send
them to external services unless the user explicitly asks.

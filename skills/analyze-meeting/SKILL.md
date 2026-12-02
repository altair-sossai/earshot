---
name: analyze-meeting
description: Turns a meeting transcript (e.g. an Earshot Markdown transcript with "Me", "Others" or "Speaker N" lines) into an actionable analysis for the software project open in the current workspace - what was discussed and decided, the requirements, where each one lands in the code, the tasks to do, and the open questions for the client. Use this skill whenever the user shares or points to a meeting/call transcript, minutes or notes and wants to know what to do with it in the project, even if they only say things like "tive uma reunião com o cliente, analise este arquivo", "o que precisa ser feito a partir dessa reunião?", "levante os requisitos dessa transcrição", "faça a ata", "what came out of this meeting?" or just drop a transcript file path. Works in any language; answers in the user's language (Portuguese in, Portuguese out).
---

# Analyze a meeting transcript against the project

The user just had a meeting (requirements gathering, technical alignment, a demo, a status call) and
hands you its transcript. Your job is to be the colleague who was paying attention *and* knows the
codebase: explain what was agreed, and translate it into concrete work in **this** project.

Reply in the language the user writes to you (if they write in Portuguese, the whole report is in
Portuguese, including headings), regardless of the language of this skill.

## 1. Find and read the transcript

- Use the file the user gave you. If they did not give one, look for the most recent transcript in
  the Earshot transcripts folder (`Output.TranscriptsDir` in `%APPDATA%\Earshot\config.json`, default
  `Documents\Earshot\Transcripts`), tell the user which file you picked and check it is the right one
  before a long analysis.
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

## 2. Understand who is speaking

- `Me` (or the user's configured label) is the person asking you - usually the developer/consultant.
- `Others` is everyone on the other side of the call; `Speaker 1`, `Speaker 2`... are individual
  voices when diarization was on. Labels are anonymous and occasionally wrong (two people merged, one
  person split), so use them as hints, not facts.
- Infer names and roles from the conversation ("obrigado, João", "como gerente de TI eu..."). If the
  user told you who attended, use that. Never invent names; when unsure, say "Speaker 2 (provavelmente
  o cliente)" instead of guessing.

## 3. Read the transcript critically

Transcripts are produced by speech recognition, so expect errors, especially in names, product
terms and jargon (e.g. "pagar me" for Pagar.me, "es torno" for estorno, "cê esse vê" for CSV, an
English word replacing a Portuguese one). Use the project's vocabulary to recover the intended
meaning, and when a key point depends on an uncertain interpretation, say so and list it among the
questions to confirm. Separate clearly:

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

## 6. Offer next steps

After the report, offer what would help next - for example saving it as
`docs/meetings/<yyyy-mm-dd>-<topic>.md` in the project, turning the tasks into issues, drafting a
follow-up e-mail to the client with the open questions, or starting on the first task. Do it only
when the user agrees.

Transcripts can contain confidential client information: do not commit them to the repository or send
them to external services unless the user explicitly asks.

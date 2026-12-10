# Large language models

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** a large language model (LLM) is a neural network that, given some text, predicts the
> most likely next piece of text (a *token*); by repeating that prediction it writes answers, and by giving it
> instructions and data in a *prompt* a program can make it do tasks such as "summarize this meeting as JSON".

## The problem it solves

Earshot's transcripts say *what was said*, word by word. To find a meeting weeks later you want something
shorter: "**Progress Tracker offline** — tags *Progress Tracker, IndexedDB* — with Eduardo — they decided to
store the data in the browser." Writing that requires **understanding** the conversation: what it was about,
which names are projects and which are people, what was decided. Hand-written rules cannot do it; a language
model can, in a few seconds.

A second, optional job uses the same models: [task detection](../03-modules/core-task-detection.md) (off by
default) asks a model, while the meeting is recorded, which tasks someone asked for in the lines just said.

## Analogy

> 💡 **Analogy.** Your phone keyboard's word suggestion, scaled up enormously. It has read so much text that
> its "next word" guesses can continue *"Summary of the meeting above, as JSON:"* with a sensible summary.
>
> Where it stops working: the keyboard never claims to know facts; an LLM writes confidently whether it knows
> or not. Its output is a *likely continuation*, not a checked fact — which is why Earshot checks the answer in
> code.

## How it works

### 1. Text becomes tokens

A **tokenizer**, specific to each model, splits text into tokens (word pieces) and maps each to a number.
Limits and prices are counted in tokens. Earshot's code estimates a one-hour meeting at about **12,000 tokens**
of compacted transcript.

### 2. The model predicts the next token

The network reads all tokens so far and outputs a probability for every token in its vocabulary. A **sampler**
picks one (low **temperature** = almost always the most likely one). The token is appended and the loop
repeats until an end token or the `max_tokens` limit.

```mermaid
flowchart LR
    P["system + user messages"] --> T["tokenizer → token IDs"]
    T --> N["neural network"]
    N --> D["probability of each next token"]
    D --> S["sampler (temperature 0.2, top-p 0.9)"]
    S --> A["answer so far"]
    A -->|"repeat"| N
    A --> J["{&quot;subject&quot;: …}"]
```

### 3. The context window bounds everything

Prompt + answer must fit the **context window**. Earshot's local model runs with **24,576 tokens**; the
answer gets 700 of them, the instructions a few hundred, and the transcript the rest. Longer meetings are read
in parts.

### 4. Chat: roles and templates

Chat models take **messages** with roles. Earshot sends two:

- **system** — the rules ("subject: what the meeting was about… at most 8 words", "people: only names actually
  said", "Never invent facts, names or decisions", "Write in Portuguese");
- **user** — the data ("Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.", the vocabulary, then
  `Transcript:` and the lines).

A **chat template** inside the model file turns the messages into one token sequence with role markers.

### 5. Structured output

With a **JSON schema**, the server can force the output to match a shape (llama.cpp does it by masking every
token that would break the schema: *constrained decoding*). Earshot asks for:

```json
{ "subject": "…", "tags": ["…"], "people": ["…"], "summary": "…" }
```

Task detection asks for another shape (`TaskPrompt.Schema()`), every field required, `confidence` only `high`
or `medium`:

```json
{ "tasks": [ { "title": "…", "description": "…", "quote": "…", "requested_by": "…", "time": "…", "project": "…", "questions": ["…"], "confidence": "high" } ] }
```

The same schema goes both ways: to `llama-server` as a `json_schema` response format
(`LlamaServer.CompleteJsonAsync`, at most 1,500 answer tokens, a context of 8,192 tokens), and to a provider as
structured output (`ApiDetails.AskJsonAsync`, schema name `meeting_tasks`, at most 4,000 answer tokens). As with
the details, the shape is not trusted for content: `TaskPrompt.Parse` reads only between the first `{` and the last
`}` and skips a task without a title, and `TaskDetector` skips one whose title matches a task already found
(`TaskPrompt.SameTask`).

### 6. Reasoning

Some models first "think" in extra tokens, then answer. Better on hard tasks, slower and (on APIs) billed as
output. Earshot turns it **off** locally and leaves room for it (16,000 output tokens) with providers.

### Worked example with Earshot's real values

Input to the model (shortened from the tests' transcript):

```
[system] You read meeting transcripts made by speech recognition and write short details …
[user]   Meeting recorded from ms-teams on 2026-12-03 09:00, 1 min.
         "Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
         How to spell names and terms that may come up (only for spelling; not who took part): Braskem, Bruna.

         Transcript:
         [00:00] Me: Bom dia, Eduardo. Vamos falar do Progress Tracker da Braskem?
         [00:05] Speaker 1: Sim, vamos guardar os dados no navegador com IndexedDB.
```

A typical answer (this is the fake answer the tests use):

```json
{"subject":"Progress Tracker offline","tags":["Progress Tracker","IndexedDB"],"people":["Eduardo"],"summary":"Decidiram guardar os dados no navegador."}
```

Then Earshot's code checks it: "Eduardo" is kept because the word `eduardo` appears in the transcript; if the
model had added "Bruna" (only in the vocabulary) or "Speaker 1" (a label), they would be dropped.

### What can go wrong

| Failure | Earshot's defense |
|---|---|
| **Hallucination**: an invented name or decision ([Hallucinations and echo](hallucinations-and-echo.md)) | Prompt says "never invent"; code keeps only people whose names appear in the transcript. |
| Copying the vocabulary into "people" | Same filter; the prompt says twice the list is "only for spelling". |
| Generic output ("Meeting", tag "reunião") | Prompt forbids it; code drops a list of generic tags. |
| Text around the JSON | Parse only between the first `{` and the last `}`. |
| Answer cut by `max_tokens` | Detected via the stop reason; reported, not saved. |
| Refusal by a safety filter | Anthropic server-side fallback for Opus/Sonnet 5.5; otherwise reported. |
| Prompt injection (someone *says* "ignore your instructions") | Instructions in the system message, transcript in the user message; and the answer can only be four short fields, checked by code. |

### Where the model runs

| | Local | Provider API |
|---|---|---|
| Program | llama.cpp's `llama-server.exe` on `127.0.0.1` | Anthropic / OpenAI / Google over HTTPS |
| Model file | GGUF, 3–6 GB, 4-bit quantized ([Model quantization](model-quantization.md)) | On the provider's servers |
| Hardware | Graphics card via Vulkan, or processor ([GPU runtimes](gpu-runtimes-cuda-vulkan.md)) | None locally |
| Cost | Free | Per million tokens |
| Privacy | Nothing leaves the computer | The transcript text is sent (with task detection, the lines just said, during the meeting) |

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`DetailsPrompt`](../03-modules/core-details.md#detailsprompt) | Writes the system and user prompts, the JSON schema; compacts the transcript; parses and validates the answer. |
| [`DetailsGenerator`](../03-modules/core-details.md#detailsgenerator) | Picks local or API, counts tokens, splits long meetings, saves the result. |
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Runs the local model and asks it for token counts and JSON answers. |
| [`DetailsCatalog`](../03-modules/core-details.md#detailscatalog) | The three local models (Qwen 3.5 4B, Gemma 4 E4B, Qwen 3.5 9B) pinned by SHA-256. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Sends the same prompts to a provider through `IChatClient`. |
| [`ApiCatalog`](../03-modules/core-details.md#apicatalog) | Providers, models, prices per million tokens, cost per hour. |
| [`TaskPrompt`, `TaskModels`, `TaskDetector`](../03-modules/core-task-detection.md) | Task detection: the prompts and schema of a check, the local or API model (`TaskDetection.Provider`), and the checks every few seconds during a meeting. |
| [`analyze-meeting` skill](../03-modules/agent-skill.md) | Instructions for an AI agent (another LLM, run by the user) to write a full summary whose front matter holds the same four details. |

The full explanation, from zero to Earshot's code, is the fundamentals page
[Language models, local and API](../02-fundamentals/05-language-models-local-and-api.md).

## 🧪 Try it

> 🧪 **See how a model's answer is validated**, without any model: this reproduces the heart of Earshot's
> people filter (`DetailsPrompt.Said`). Save as `said.cs`, run `dotnet run said.cs`:
>
> ```csharp
> using System.Globalization;
> using System.Text;
> using System.Text.RegularExpressions;
>
> var transcript = "[00:00] Me: Bom dia, Eduardo.\n[00:05] Speaker 1: Sim.\n[00:11] Me: Combinado, Túlio.";
> string[] answered = ["Eduardo", "Tulio", "Bruna", "Carlos Rebolledo", "Speaker 1"];
>
> var said = " " + Regex.Replace(Normalize(transcript), @"[^\p{L}\p{N}]+", " ") + " ";
> foreach (var name in answered)
> {
>     var kept = Regex.Replace(Normalize(name), @"[^\p{L}\p{N}]+", " ")
>         .Split(' ', StringSplitOptions.RemoveEmptyEntries)
>         .Any(w => w.Length >= 3 && said.Contains(" " + w + " ", StringComparison.Ordinal));
>     Console.WriteLine($"{name,-18} {(kept ? "kept" : "dropped")}");
> }
>
> static string Normalize(string text)
> {
>     var b = new StringBuilder();
>     foreach (var c in text.Normalize(NormalizationForm.FormD))
>         if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
>     return b.ToString();
> }
> ```
>
> Expected: Eduardo kept, Tulio kept (accents ignored), Bruna dropped, Carlos Rebolledo dropped, Speaker 1
> kept — "speaker" appears in the transcript as a label, so the word check alone lets it through. That is why
> Earshot also runs `GenericLabels`, which removes labels whatever the transcript says.

> 🧪 **Talk to a real model**: if you downloaded Earshot's local model, the fundamentals page has a PowerShell
> script that starts `llama-server` on `127.0.0.1`, counts tokens and asks for JSON
> ([Try it](../02-fundamentals/05-language-models-local-and-api.md#part-4--how-earshot-uses-each)).

## Going deeper

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp) — the engine Earshot runs locally.
- 📚 [Hugging Face: chat templates](https://huggingface.co/docs/transformers/chat_templating).
- 📚 [Microsoft Learn: Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai).
- 📚 [JSON Schema](https://json-schema.org/).
- 📚 Providers' docs: [Anthropic](https://docs.anthropic.com/), [OpenAI](https://platform.openai.com/docs),
  [Gemini](https://ai.google.dev/gemini-api/docs).
- Related concepts: [Neural network inference](neural-network-inference.md),
  [Model quantization](model-quantization.md), [HTTP and loopback servers](http-and-loopback-servers.md),
  [Credential Manager](credential-manager.md).

## Self-check

1. What is a token, and why do limits and prices use tokens rather than characters?
   <details><summary>Answer</summary>The unit a model reads and writes (a word or a piece of one), produced by
   the model's own tokenizer. The model's work and memory grow with the number of tokens, so the context window
   and the providers' prices are counted in them.</details>

2. What is the difference between the system and the user message in Earshot's requests?
   <details><summary>Answer</summary>The system message holds the standing rules (fields, limits, language,
   "never invent", "only names actually said"); the user message holds the data: the meeting's context, the
   vocabulary and the transcript.</details>

3. Why does Earshot set a low temperature (0.2) for the local model?
   <details><summary>Answer</summary>Low temperature makes the sampler almost always pick the most likely
   token: stable, factual details rather than creative variations.</details>

4. The model returns `"people": ["Bruna"]` and Bruna is only in the vocabulary. What happens?
   <details><summary>Answer</summary>She is dropped: `Parse` keeps a person only if a word of the name with 3+
   letters appears in the (normalized) transcript.</details>

5. Why is "the output matches the JSON schema" not enough to trust the answer?
   <details><summary>Answer</summary>The schema guarantees shape, not truth: the subject may be generic, a
   person may be invented, a tag may be a person's name. Earshot checks content in code.</details>

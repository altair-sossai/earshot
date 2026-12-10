# Language models, local and API

[← Speaker diarization](04-speaker-diarization.md) · [Fundamentals](../README.md#2-fundamentals) · [Home](../README.md) · Next: [.NET publishing →](06-dotnet-publishing.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> 📖 **From scratch:** [Large language models](../08-concepts/large-language-models.md),
> [Neural network inference](../08-concepts/neural-network-inference.md),
> [Model quantization](../08-concepts/model-quantization.md),
> [GPU runtimes: CUDA and Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md),
> [HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md),
> [Credential Manager](../08-concepts/credential-manager.md).

Earshot uses a language model for two jobs. The first: after a meeting is transcribed, write its **details** —
a subject, a few tags, the people who took part and a one-or-two-sentence summary — so the meeting can be found
weeks later. The second, off by default: **task detection**, which reads the meeting *while it goes on* and
points out the tasks someone asked for ([Task detection](../03-modules/core-task-detection.md), and
[part 4](#a-second-use-task-detection) below). The user picks **who** writes the details:

- a **local** model (a 3–6 GB file) run by **llama.cpp** on this computer — free, private, needs disk and
  ideally a graphics card; or
- an **AI provider's API** (Anthropic, OpenAI or Google) — usually better, no graphics card, but the transcript
  text leaves the computer and the provider charges per token.

This page teaches what you need to understand both paths: what a language model is and how you talk to it
(part 1), how one runs on your own machine (part 2), how the cloud APIs work and how .NET abstracts them
(part 3), and then exactly what Earshot does with each (part 4). The class-by-class explanation is in
[Meeting details](../03-modules/core-details.md).

---

## Part 1 — What a language model is

### Next-token prediction

A **large language model** (LLM) is a neural network trained on a huge amount of text to do one thing: given
some text, give a probability for **every possible next piece of text**. To write an answer, a program asks the
model for those probabilities, picks one piece, appends it, and asks again. That loop — predict, pick, append —
is called **autoregressive generation**, and the pieces are **tokens**.

```mermaid
flowchart LR
    A["prompt tokens"] --> M["model<br/>(billions of weights)"]
    M --> P["probabilities for<br/>every token in the vocabulary"]
    P --> S["sampler picks one"]
    S --> O["append to output"]
    O -->|"until end token<br/>or max tokens"| M
```

Everything the model "knows" about your request is in the text you give it. It has no memory between requests:
every call sends the whole conversation again.

### Tokens

A **token** is the unit the model reads and writes: often a whole common word, sometimes a piece of a word, a
space plus a word, punctuation, or a single byte for rare characters. The **tokenizer** that splits text into
tokens is part of the model; each model family has its own.

*Illustrative* split (real splits depend on the tokenizer):

```
"Vamos falar da SEFIN."  →  ["V", "amos", " falar", " da", " SE", "FIN", "."]
```

Why you care:

- **Limits are in tokens.** How much a model can read at once and how much it may write are counted in tokens.
- **Prices are in tokens.** Providers charge per million input tokens and per million output tokens.
- **Text in languages other than English, names, numbers and code often use more tokens per word.**

Earshot's own rule of thumb, in a code comment: a one-hour meeting is about **12,000 tokens** of compacted
transcript ([`DetailsGenerator.ContextSize`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs)). For cost
estimates it assumes **15,000 input tokens** per hour including the instructions
([`ApiModel.HourInputTokens`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)).

### The context window

The **context window** is the maximum number of tokens the model can handle in one request — **prompt and
answer together**. Past it, the model cannot see the beginning, or the server refuses the request.

- Earshot starts the local model with a context of **24,576 tokens**: about two hours of meeting at the code's
  12,000 tokens per hour, minus room for the instructions and the answer.
- Cloud models have far larger windows; Earshot's comment says "every provider's models read far more than the
  longest meeting", so it sends meetings to them **whole**.

When a meeting does not fit the local window, Earshot reads it **in parts** and then combines the parts' details
— see [Meeting details › DescribeAsync](../03-modules/core-details.md#describeasync--one-meeting-with-the-local-model).

### Prompts: system and user messages

Modern models are **chat models**: the input is a list of **messages**, each with a **role**.

| Role | What it carries | In Earshot |
|---|---|---|
| `system` | Standing instructions: who the model is, the rules, the output format. Models are trained to weigh it highly. | The rules for the four fields, the language to write in, "never invent", "only names actually said" ([`DetailsPrompt.System`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `user` | The request and its data. | The meeting's context (app, date, duration, window title, label names, vocabulary) and the compact transcript ([`DetailsPrompt.User`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `assistant` | The model's previous answers (for multi-turn chats). | Not used: every request is a single turn. |

Keeping the **instructions** in the system message and the **data** in the user message also helps against
**prompt injection**: a transcript where someone says "ignore your instructions" is just data inside the user
message. It is not a guarantee — models can still be swayed — which is why Earshot also **validates the answer
in code** (below).

#### Inside: chat templates

The model itself does not understand "roles"; it only sees one long sequence of tokens. A **chat template**
(stored inside the model file) turns the list of messages into that sequence with special marker tokens.
*Illustrative*, in the style of the ChatML template used by Qwen models:

```
<|im_start|>system
You read meeting transcripts made by speech recognition…<|im_end|>
<|im_start|>user
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
…<|im_end|>
<|im_start|>assistant
```

The model then continues after `assistant`. Two consequences in Earshot's code:

- When Earshot counts the prompt's tokens, it counts the **text** of the messages; the template adds a few
  marker tokens it does not see. That is why `DetailsGenerator` keeps `PromptSafetyTokens = 256` free.
- Templates can take options. Qwen 3.5's template has an `enable_thinking` switch; Earshot sends
  `"chat_template_kwargs": { "enable_thinking": false }` to turn reasoning off.

### Sampling: temperature and top-p

At each step the model gives probabilities; the **sampler** chooses. Two common knobs:

- **Temperature** reshapes the probabilities before picking. Near 0: almost always the most likely token
  (stable, repetitive). Around 1: the model's own distribution (varied, creative). Higher: more random.
- **Top-p** (nucleus sampling): consider only the smallest set of tokens whose probabilities add up to *p*,
  and pick among them. `top_p = 0.9` cuts off the long tail of unlikely tokens.

Earshot asks the local model for `temperature: 0.2` and `top_p: 0.9`: factual, stable details, with a little
freedom so the model does not get stuck repeating itself. For the cloud providers it sets **no temperature at
all** (a test asserts its absence); the code does not explain why — a plausible reason is that several current
reasoning models reject or ignore sampling parameters.

### Max tokens and stop reasons

`max_tokens` (or `MaxOutputTokens`) caps the length of the answer. When generation ends, the API says **why**:

| Stop reason (names vary by API) | Meaning | Earshot's reaction |
|---|---|---|
| end of turn / `stop` | The model finished. | Parse the answer. |
| `length` / `max_tokens` | Hit the output cap. | If there is no `}`, "answer was cut off"; else try to parse. |
| `content_filter` / `refusal` | A safety system declined. | "declined to answer about this meeting" (unless a fallback answered — see part 3). |

### Structured output: JSON mode and JSON schema

A program needs **data**, not prose. Three levels of making a model answer in JSON:

1. **Ask nicely** in the prompt ("Answer with JSON only"). Usually works; sometimes the model adds a sentence
   or a Markdown fence around it.
2. **JSON mode**: the server guarantees the output parses as JSON, but not its shape.
3. **JSON schema** ("structured outputs"): you give a [JSON Schema](https://json-schema.org/) and the server
   guarantees the output matches it.

How level 3 works in llama.cpp: the schema is converted to a **grammar**, and at every step the sampler
**masks out** every token that would make the output invalid. If the schema says the next thing must be `"`
or `}`, no other token can be picked. This is called **constrained decoding**. The model still chooses *what*
to write in each field; it just cannot break the shape.

Earshot uses all three at once (belt and braces): the prompt says "Answer with JSON only", the request carries
a JSON schema with `strict: true`, and then the code **still** parses defensively — it takes the text between
the first `{` and the last `}`, reads fields with a DOM so missing ones become `null`, and re-checks every value
([`DetailsPrompt.Parse`](../03-modules/core-details.md#parse--never-trust-the-models-answer)).

Earshot's schema (rendered from [`DetailsPrompt.Schema`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)):

```json
{
  "type": "object",
  "properties": {
    "subject": { "type": "string" },
    "tags":    { "type": "array", "items": { "type": "string" }, "maxItems": 6 },
    "people":  { "type": "array", "items": { "type": "string" }, "maxItems": 12 },
    "summary": { "type": "string" }
  },
  "required": ["subject", "tags", "people", "summary"],
  "additionalProperties": false
}
```

The providers get the same schema **without** the `maxItems` limits: Earshot's comment says their APIs "accept
only part of JSON Schema". The lists are capped by code when read anyway.

Task detection asks for another schema ([`TaskPrompt.Schema`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs)):
an object with one array, `tasks`, whose items have `title`, `description`, `quote`, `requested_by`, `time`,
`project`, `questions` (a list) and `confidence` (`"high"` or `"medium"`), all required. Most checks find
nothing, so the usual answer is `{"tasks": []}`. `TaskPrompt.Parse` is just as defensive: it takes the text
between the first `{` and the last `}`, skips items without a title, and reads a missing field as empty.

### Thinking (reasoning)

Some models can **reason** before answering: they first write intermediate text ("thinking" tokens), then the
answer. It improves hard tasks, but costs time and tokens — and on a paid API, reasoning tokens are billed as
output.

- **Local:** off. The details are short and a small model's reasoning would eat the 700-token answer budget.
  Earshot disables it twice: `--reasoning off` when starting llama-server, and `enable_thinking: false` in the
  request.
- **API:** left to the model. Earshot gives it `MaxOutputTokens = 16,000` ("room for the answer and the
  model's reasoning") and estimates 2,000 output tokens per hour of meeting in the price.
- **Task detection:** the same rules with smaller budgets: 1,500 answer tokens locally (reasoning off), and
  `TaskPrompt.AnswerTokens` = 4,000 with a provider ("a few tasks of a few lines each, and the model's reasoning,
  when it reasons").

### What models get wrong

- **Hallucination**: plausible but false content — an invented decision, a name that was never said
  ([Hallucinations and echo](../08-concepts/hallucinations-and-echo.md)). Earshot's prompt says "Never invent
  facts, names or decisions", and the code removes any person whose name does not appear in the transcript.
- **Over-using the context**: given a vocabulary list "Braskem, Bruna", a small model tends to list Bruna as
  a participant. The code comment in `Parse` says exactly this; hence the people filter.
- **Wrong attribution**: speaker labels from diarization are anonymous and sometimes wrong
  ([Speaker diarization](04-speaker-diarization.md)); the prompt tells the model to describe what *the group*
  decided unless the transcript makes it clear who said what.

---

## Part 2 — Running a model on your own computer

### Weights, parameters and size

A model is mostly a big list of numbers (**weights** or **parameters**). "4B" means about 4 billion of them.
Stored as 16-bit numbers, 4 billion weights take about 8 GB. To make models fit ordinary computers, they are
**quantized**: weights stored in fewer bits, in blocks that share a scale factor
([Model quantization](../08-concepts/model-quantization.md)).

Earshot's local models ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs)):

| Name | File | Size | Quantization |
|---|---|---|---|
| `qwen3.5-4b` (default) | `Qwen3.5-4B-Q4_K_M.gguf` | 3.0 GB | `Q4_K_M` (≈4-bit "k-quant", medium) |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4.6 GB | `Q4_0` (plain 4-bit) |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5.7 GB | `Q4_K_M` |

Roughly: 4B parameters × about 4.5–5 bits ≈ 2.5–3 GB, which matches the default's 3.0 GB (*illustrative*
arithmetic; the exact size depends on which layers keep more bits).

### GGUF

**GGUF** is the single-file format used by llama.cpp. One `.gguf` file contains:

- a **header with metadata**: architecture, number of layers, context length it was trained for, the
  **tokenizer** (vocabulary and merge rules) and the **chat template**;
- the **tensors** (weight arrays), each with its quantization type.

So one file is enough: no separate tokenizer or config files. Earshot downloads each GGUF from Hugging Face,
pinned to an exact URL, size and SHA-256 ([Cryptographic hash](../08-concepts/cryptographic-hash.md)), through
a `.partial` file that is only renamed when the hash matches
([`DetailsSetup`](../03-modules/core-details.md#detailssetup)).

### llama.cpp and llama-server

[llama.cpp](https://github.com/ggml-org/llama.cpp) is an open-source (MIT) C/C++ engine that runs GGUF models
on the processor and on graphics cards (CUDA, Vulkan, Metal…). Its release ZIPs ship several programs;
Earshot keeps only **`llama-server.exe`**, its DLLs and the licenses
([`DetailsSetup.Needed`](../03-modules/core-details.md#installruntimeasync--extract-only-what-the-server-needs)).

`llama-server` loads a model and serves it over **HTTP**, with endpoints compatible with OpenAI's API. The ones
Earshot uses:

| Endpoint | Request | Response | Earshot uses it for |
|---|---|---|---|
| `GET /health` | — | 200 when ready (503 while loading) | Waiting until the model is loaded. |
| `POST /tokenize` | `{"content": "text"}` | `{"tokens": [ … ]}` | Counting tokens with the model's own tokenizer. |
| `POST /v1/chat/completions` | OpenAI Chat Completions body | `{"choices":[{"message":{"content":"…"}}]}` | Getting the JSON details. |

Why run a **server** instead of loading the model in-process with a .NET binding? The code does not discuss
alternatives, but the design gives Earshot some clear properties: the model lives in **another process** that
can be killed to free every byte of memory and graphics memory at once; a crash in native code cannot take
the recorder down; and the official prebuilt binaries can be used as they are, pinned by hash.

The price is that a local HTTP server is a door other programs could knock on. Earshot closes it: listen
only on `127.0.0.1`, require a random key, start offline, live only for the batch — see
[HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md) and
[LlamaServer](../03-modules/core-details.md#llamaserver).

The exact command line Earshot builds (from
[`LlamaServer.StartAsync`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```
llama-server.exe --model <models>\Qwen3.5-4B-Q4_K_M.gguf --host 127.0.0.1 --port <free port>
                 --ctx-size 24576 --parallel 1 --no-webui --offline --reasoning off --no-slots
                 --n-gpu-layers all                       (graphics card)
                 --device none --n-gpu-layers 0           (processor only)
environment:     LLAMA_API_KEY=<48 random hex characters>
```

And the body of one request (from `LlamaServer.CompleteJsonAsync`, content shortened):

```json
{
  "messages": [
    { "role": "system", "content": "You read meeting transcripts made by speech recognition…" },
    { "role": "user", "content": "Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.\n…\nTranscript:\n[00:02] Pessoa 1: Bom dia. …" }
  ],
  "temperature": 0.2,
  "top_p": 0.9,
  "max_tokens": 700,
  "response_format": {
    "type": "json_schema",
    "json_schema": { "name": "meeting_details", "strict": true, "schema": { "…": "…" } }
  },
  "chat_template_kwargs": { "enable_thinking": false }
}
```

### GPU offload

A model is a stack of **layers** (dozens of them). Each generated token needs a pass through all layers,
which is mostly multiplying big matrices — exactly what graphics cards are fast at
([Neural network inference](../08-concepts/neural-network-inference.md)).

`--n-gpu-layers N` tells llama.cpp how many layers to put in the graphics card's memory (VRAM); the rest run on
the processor from normal RAM. `all` puts the whole model on the card: fastest, if it fits. `0` with
`--device none` is processor only: works everywhere, much slower.

Earshot's build is llama.cpp's **Vulkan** build, which works with NVIDIA, AMD and Intel graphics cards
([GPU runtimes: CUDA and Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md)). Earshot only offers the two
extremes — all layers (`Details.UseGpu = true`, default) or none — not a partial split. The README gives one
measured number: about **5 s per meeting** with the default model on an RTX 3070 laptop, and "a few minutes"
on the processor only.

What has to fit in VRAM is the weights **plus** the **KV cache**, the memory where the model keeps what it has
computed for every token of the context; it grows with `--ctx-size`. The code does not say why it chose 24,576
rather than the model's maximum, but the KV cache is a likely reason to keep the context only as big as about
two hours of meeting; it is also part of why the 9B model "needs a graphics card with 8 GB".

#### Inside: prefill and decode

A request has two phases:

1. **Prefill** — the whole prompt (instructions + transcript, maybe 13,000 tokens) is processed in big
   parallel batches. On a GPU this is fast, thousands of tokens per second.
2. **Decode** — the answer is generated one token at a time, each needing a full pass. The ~300-token answer
   takes most of the per-token time.

That is why a long transcript costs relatively little extra time locally, and why turning off reasoning (which
adds decode tokens) matters so much for speed.

### The lifecycle Earshot gives llama-server

```mermaid
sequenceDiagram
    participant E as Earshot (recorder or app)
    participant J as Job object
    participant L as llama-server.exe
    E->>E: take details.lock (one model per computer)
    E->>L: start (127.0.0.1, free port, key in env, --offline)
    E->>J: add process (killed if Earshot dies)
    loop until 200 OK (max 3 min)
        E->>L: GET /health
    end
    loop each meeting of the batch
        E->>L: POST /tokenize (count)
        E->>L: POST /v1/chat/completions
    end
    E->>L: Kill(entireProcessTree)
    E->>E: release details.lock
```

Started **once per batch**, stopped **right after**: the memory and the graphics card are given back as soon
as the details are written, so the next meeting's recording and transcription (which also use the GPU) are
not slowed down.

Task detection with the local model gives llama-server another life
([`TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs)): the same details model, started
with a smaller context (8,192 tokens, "a few minutes of meeting and the instructions") at the first check of a
meeting, **kept running while the meeting is recorded** (a question every few seconds), stopped when the
recording ends (it would hold graphics memory while the meeting is transcribed), and started again for the
final reading. The live checks do not take `details.lock` (holding it for a whole meeting would make the previous
meeting's details wait, and the transcription queue with them). The final reading does: the meeting's details are
written at the same moment, so `TaskDetector.OnTranscribedAsync` takes the same turn (`LocalModelTurn.TakeAsync`)
before it starts its server, and gives it back only once the server is stopped.

---

## Part 3 — Provider APIs

### Same idea, over HTTPS

A provider's API is the same conversation — messages in, text out — sent over the internet:

```
POST https://api.openai.com/v1/chat/completions
Authorization: Bearer sk-...
Content-Type: application/json

{ "model": "gpt-6.2-astra", "messages": [ … ], "response_format": { … } }
```

The **API key** identifies the account that pays. Anyone who has it can spend that account's money, so it is a
**secret** ([Credential Manager](../08-concepts/credential-manager.md)).

The three providers differ in the details. From the request bodies and headers that Earshot's tests capture
on a fake server ([`ApiDetailsTests.Writes_the_details_through_each_provider`](../../../../tests/Earshot.Tests/Details/ApiDetailsTests.cs)):

| | Anthropic | OpenAI | Google |
|---|---|---|---|
| Host | `api.anthropic.com` | `api.openai.com` | `generativelanguage.googleapis.com` |
| Path | `/v1/messages` | `/v1/chat/completions` | `/v1/models/{model}:generateContent` |
| Key header (as the SDK sends it in the test) | `Authorization: Bearer …` | `Authorization: Bearer …` | `x-goog-api-key: …` |
| Model | `"model"` in the body | `"model"` in the body | in the URL path |
| Output cap | `max_tokens` | (from `MaxOutputTokens`) | (from `MaxOutputTokens`) |
| JSON schema | `output_config.format.type = "json_schema"` | `response_format.type = "json_schema"` | `generationConfig.responseMimeType = "application/json"` |
| Answer text | `content[].text` | `choices[0].message.content` | `candidates[0].content.parts[].text` |
| Stop reason | `stop_reason` (`end_turn`, `max_tokens`, `refusal`) | `finish_reason` (`stop`, `length`) | `finishReason` (`STOP`…) |

### Official SDKs

Each provider publishes a .NET SDK that builds these requests, handles errors and paging, and maps answers to
types. Earshot uses them (versions from `Directory.Packages.props`): **`Anthropic` 13.17.0**, **`OpenAI`**
(through `Microsoft.Extensions.AI.OpenAI` 10.11.1), **`Google.GenAI` 2.3.0**.

### Microsoft.Extensions.AI and IChatClient

Writing three code paths for three SDKs would triple the work. **Microsoft.Extensions.AI** (package
`Microsoft.Extensions.AI.Abstractions`) defines one interface for chat models:

```csharp
public interface IChatClient : IDisposable
{
    Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default);
    // streaming and service lookup members omitted
}
```

Each SDK (or an adapter package) offers an `AsIChatClient()` extension that wraps its own client. Earshot
creates them like this ([`ApiDetails.CreateChatClient`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),
_ => CreateGoogle(key, http).AsIChatClient(model), // ApiCatalog.GoogleId
```

After that, **one** call works for all three:

```csharp
var options = new ChatOptions
{
    ModelId = _model,
    MaxOutputTokens = AnswerTokens,                // 16,000
    ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, "meeting_details", "Subject, tags, people and summary of a meeting."),
};
var response = await _client.GetResponseAsync(
    [new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
// response.Text, response.FinishReason (Stop, Length, ContentFilter...)
```

| Microsoft.Extensions.AI type | What it is |
|---|---|
| `ChatMessage(ChatRole, text)` | One message; `ChatRole.System`, `ChatRole.User`, `ChatRole.Assistant`. |
| `ChatOptions` | Provider-neutral options: `ModelId`, `MaxOutputTokens`, `Temperature`, `ResponseFormat`… |
| `ChatResponseFormat.ForJsonSchema(...)` | "Answer with JSON matching this schema"; each adapter maps it to its API. |
| `ChatResponse` | `Text` (all text parts joined), `FinishReason`, usage, the raw provider response. |
| `ChatFinishReason` | `Stop`, `Length`, `ContentFilter`, `ToolCalls`. |
| `ChatOptions.RawRepresentationFactory` | Escape hatch: return a provider-specific request object; the adapter starts from it and fills in the rest. |

> 💡 **Analogy.** `IChatClient` is to language models what ADO.NET's `DbConnection` is to databases: one
> interface, a "driver" per vendor. Like SQL dialects, the abstraction does not cover every vendor feature —
> that is what `RawRepresentationFactory` is for.

### Keys: where they live and where they go

Three rules Earshot follows ([`ApiDetails`](../03-modules/core-details.md#apidetails),
[`ApiKeyVault`](../03-modules/core-details.md#apikeyvault-as-used-by-details)):

1. **Stored only in the Windows Credential Manager** (encrypted by Windows for the user, this computer only),
   never in `config.json`, logs, or the MCP server. Typed only in the app's password box, never on the command
   line.
2. **Sent only to the provider's own host over HTTPS.** SDKs read environment variables such as
   `ANTHROPIC_BASE_URL` or `OPENAI_BASE_URL`; Earshot sets the base URL explicitly **and** puts its own
   `DelegatingHandler` (the `Guard`) under every SDK, which refuses any request that is not `https://` to one of
   three hosts on port 443 ([Environment variables](../08-concepts/environment-variables.md)).
3. **Never echoed back.** Providers often repeat part of a rejected key in their error message
   ("Incorrect API key provided: sk-proj-****abcd"). Earshot replaces the key and anything shaped like a key
   (`sk-…`, `AIza…`, `x-api-key…`) with `[key]` before any message is shown or logged.

### Pricing per token

Providers charge per **million tokens**, with different prices for input and output (output is usually
several times more expensive). Earshot's catalog has the December 2026 prices and estimates one hour of
meeting as 15,000 input + 2,000 output tokens
([`ApiModel.HourCost`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)):

```
hour cost = (15,000 × input price + 2,000 × output price) / 1,000,000
```

| Model | Input US$/M | Output US$/M | Per hour |
|---|---|---|---|
| `claude-opus-5-5` | 4.00 | 20.00 | (60,000 + 40,000) / 1M = **US$ 0.10** |
| `claude-haiku-5-5` | 0.10 | 0.50 | (1,500 + 1,000) / 1M = 0.0025 → **US$ 0.003** |
| `gpt-6.2-astra` | 8.00 | 40.00 | **US$ 0.20** |
| `gemini-3.8-flash` | 1.50 | 7.50 | 0.0375 → **US$ 0.04** |

The full table is in [ApiCatalog](../03-modules/core-details.md#apicatalog). Prices change; the code says
where they came from and when. Any other model ID can be used; the app then says the price is on the
provider's page.

### Errors and limits

HTTP status codes carry most of the meaning; Earshot's `Explain` turns them into sentences:

| Status | Usual meaning |
|---|---|
| 401 / 403 | Bad or revoked key (Google uses 400 with `API_KEY_INVALID`). |
| 404 | The model does not exist or this key cannot use it. |
| 402 | No credit. |
| 429 | Rate limit, or (for some providers) no credit. |
| 5xx | The provider is down or overloaded; try later. |

### Safety systems and fallbacks

Providers run **safety classifiers** that can decline a request. A meeting transcript contains whatever people
said, so an occasional **false positive** is possible. Earshot handles it in two ways:

- **Anthropic's server-side fallback** (beta `server-side-fallback-2026-07-01`): for Claude Opus and Sonnet
  5.5 (`claude-opus-5*`, `claude-sonnet-5-5*`, `claude-fable-5*`), a declined request is answered by another
  model **in the same call**. Earshot sets it through `RawRepresentationFactory`, because `ChatOptions` has no
  field for it:

```csharp
options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
{
    Model = _model,
    MaxTokens = maxTokens,
    Messages = [],
    Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
    Fallbacks = new AnthropicBeta.Messages.Default(),
};
```

- Otherwise, `FinishReason == ContentFilter` becomes "<provider> declined to answer about this meeting", and that
  meeting gets no details (for task detection: that check fails, and the next one tries again).

**There is never a fallback to the local model.** If the provider fails, the meeting simply has no details and
the log has a warning.

---

## Part 4 — How Earshot uses each

| | Local (`Details.Provider = "local"`) | API (`anthropic`, `openai`, `google`) |
|---|---|---|
| Engine | llama-server.exe (llama.cpp b13004, Vulkan) as a child process | Provider SDK behind `IChatClient` |
| Model | `Details.Model` (`qwen3.5-4b` default) | `Details.AnthropicModel` / `OpenAIModel` / `GoogleModel` |
| Needs | 3–6 GB download, ideally a graphics card | An API key in the Credential Manager, internet, credit |
| What leaves the computer | Nothing (`--offline`, loopback only) | The compact transcript text, window titles, vocabulary, app/date/duration |
| Transport | HTTP on `127.0.0.1:<random port>` with a one-time Bearer key | HTTPS to one of 3 allow-listed hosts |
| Long meetings | Split into parts that fit 24,576 tokens, then combined | Sent whole |
| JSON | Grammar-constrained (`json_schema`, `strict`, `maxItems`) | Provider structured output (schema without `maxItems`) |
| Sampling | `temperature 0.2`, `top_p 0.9` | Provider defaults |
| Reasoning | Off (`--reasoning off`, `enable_thinking: false`) | Allowed (16,000-token cap) |
| Concurrency | One model per computer (`details.lock`, shared with task detection's final reading) | No lock |
| Safety fallback | — | Anthropic server-side fallback for Opus/Sonnet 5.5 |
| `source` in `.details.json` | omitted (= local) | the provider ID |

The flow both share:

```mermaid
flowchart LR
    T["transcript .md"] --> P["DetailsPrompt.PrepareAsync<br/>compact + system prompt"]
    P --> X{"provider"}
    X -->|local| L["LlamaServer<br/>/v1/chat/completions"]
    X -->|API| A["ApiDetails<br/>IChatClient → Guard → HTTPS"]
    L --> Q["DetailsPrompt.Parse<br/>validate + filter"]
    A --> Q
    Q --> W["&lt;name&gt;.details.json"]
```

When the details are written:

- **After each meeting**, by the recorder, if `Details.Generate` is on
  ([Pipeline](../03-modules/core-pipeline.md)).
- **On demand**: `earshot details run` ([CLI commands](../03-modules/cli-program-and-commands.md)), or the app's
  *AI summaries* page ("describe all") and Meetings page ("write details" for one meeting)
  ([App pages](../03-modules/app-pages.md)).

And they compete with a third author: an **AI agent** that ran the `analyze-meeting` skill writes details as
YAML front matter at the top of the summary; those win and the generated ones only fill their gaps
([Agent skill](../03-modules/agent-skill.md), [Output](../03-modules/core-output.md)).

### A second use: task detection

With `TaskDetection.Enabled`, the same two engines answer a different kind of question: **frequent, short and
structured**. Instead of one long request after the meeting, a check runs after each live pass, while the
meeting goes on ([Task detection](../03-modules/core-task-detection.md)).

| | Details | Task detection |
|---|---|---|
| When | Once, after the transcript | After each live pass, every 15 s (`TaskDetection.IntervalSeconds`), then once more on the final transcript |
| What is read | The whole meeting | The NEW lines since the last check, the 2 minutes before them (`ContextMinutes`), the titles of the tasks already found |
| Who | `Details.Provider` | `TaskDetection.Provider`: `"summaries"` (the details' provider and key, the default), `"local"`, or a provider |
| Model | `Details.AnthropicModel` / … | `TaskDetection.AnthropicModel` (`claude-haiku-5-5`), `OpenAIModel` (`gpt-6-luna`), `GoogleModel` (`gemini-3.5-flash-lite`): fast and cheap, "as it is asked every few seconds"; locally the details' model |
| Request | `ApiDetails.AskAsync` / `CompleteJsonAsync` | `ApiDetails.AskJsonAsync` with the schema `"meeting_tasks"` / `CompleteJsonAsync` |
| Answer budget | 16,000 / 700 tokens | 4,000 / 1,500 tokens |
| Model lifetime | One batch | One meeting (created at the first check, kept between checks) |
| Failures | That meeting has no details | That check fails; three in a row pause the checks for a minute (and stop the model) |

With a provider, **the lines just said leave the computer while the meeting goes on** (the setting's own comment
says so); `"local"` keeps everything on the computer. The key is the same one, saved on the AI summaries page.

### What Earshot deliberately does not do

- **No streaming**: the answer is ~300 tokens of JSON (for task detection, usually `{"tasks": []}`), read once.
- **No tools / function calling**: the model only writes four fields.
- **No conversation memory**: each request stands alone. Task detection sends the titles of the tasks already
  found in each request instead, so the model does not repeat them.
- **No automatic fallback between engines**: the user chose where the text goes.
- **No key on the command line**: `earshot details key` can list, test and remove keys, never add one.

---

> 🧪 **Try it — the hour-cost formula.** Save as `cost.cs` and run `dotnet run cost.cs`:
>
> ```csharp
> // Earshot's estimate: 15,000 input + 2,000 output tokens per hour of meeting (ApiModel.HourCost).
> (string Model, decimal In, decimal Out)[] models =
> [
>     ("claude-opus-5-5", 4.00m, 20.00m), ("claude-haiku-5-5", 0.10m, 0.50m),
>     ("gpt-6.2-astra", 8.00m, 40.00m), ("gemini-3.5-flash-lite", 0.30m, 2.50m),
> ];
> foreach (var (model, input, output) in models)
> {
>     var hour = (15_000 * input + 2_000 * output) / 1_000_000m;
>     var text = "US$ " + hour.ToString(hour >= 0.01m ? "0.00" : "0.000", System.Globalization.CultureInfo.InvariantCulture);
>     Console.WriteLine($"{model,-24} {hour,10:0.00000}  {text}   30 h/month: US$ {hour * 30:0.00}");
> }
> ```

> 🧪 **Try it — talk to llama-server yourself.** Only if you already downloaded the local model
> (`earshot details download`), and **not while Earshot is writing details** (both would load the model).
> In PowerShell:
>
> ```powershell
> $models = "$env:LOCALAPPDATA\Earshot\models"      # or your Model.Directory
> $env:LLAMA_API_KEY = "my-test-key-123"
> $server = Start-Process "$models\llama.cpp-b13004\llama-server.exe" -PassThru -WindowStyle Hidden -ArgumentList `
>     "--model", "$models\Qwen3.5-4B-Q4_K_M.gguf", "--host", "127.0.0.1", "--port", "8799", "--ctx-size", "4096", "--offline", "--reasoning", "off"
> Remove-Item Env:LLAMA_API_KEY
> $h = @{ Authorization = "Bearer my-test-key-123" }
> while ($(try { (Invoke-WebRequest http://127.0.0.1:8799/health -UseBasicParsing).StatusCode } catch { 0 }) -ne 200) { Start-Sleep 1 }
> (Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -Headers $h -ContentType application/json -Body '{"content":"Vamos falar da SEFIN."}').tokens.Count
> $body = @{ messages = @(@{ role = "user"; content = "Say hi in Portuguese, as JSON {""text"": ...}" }); max_tokens = 50; response_format = @{ type = "json_object" } } | ConvertTo-Json -Depth 5
> (Invoke-RestMethod http://127.0.0.1:8799/v1/chat/completions -Method Post -Headers $h -ContentType application/json -Body $body).choices[0].message.content
> Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -ContentType application/json -Body '{"content":"x"}'   # no key
> Stop-Process $server
> ```
>
> The last request has no `Authorization` header and should be refused (HTTP 401): that is what the
> one-time key buys. (llama.cpp's server README treats `/health` as public; Earshot sends the key on every
> request anyway, because its `HttpClient` has it as a default header.)

---

## Going deeper

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp) and its
  [server README](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) (endpoints, options,
  API key, JSON schema).
- 📚 [GGUF format](https://github.com/ggml-org/ggml/blob/master/docs/gguf.md).
- 📚 [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) on Microsoft Learn.
- 📚 [Anthropic API](https://docs.anthropic.com/), [OpenAI API](https://platform.openai.com/docs),
  [Gemini API](https://ai.google.dev/gemini-api/docs).
- 📚 [JSON Schema](https://json-schema.org/learn/getting-started-step-by-step).
- 📚 [Hugging Face: chat templates](https://huggingface.co/docs/transformers/chat_templating).

## Self-check

1. What is a context window, and what does Earshot do when a meeting does not fit the local one?
   <details><summary>Answer</summary>The maximum number of tokens (prompt + answer) a model handles in one
   request. Earshot counts tokens with the model's own tokenizer; if the transcript does not fit the 24,576-token
   window minus instructions and answer, it splits it at line breaks into parts that fit, describes each part,
   and asks once more to combine the parts' details.</details>

2. Earshot asks for a JSON schema with `strict: true`. Why does it still parse the answer defensively?
   <details><summary>Answer</summary>The schema guarantees the shape, not the content, and provider APIs
   support only part of JSON Schema (no `maxItems`). The answer can also be wrapped in text or cut off. So
   `Parse` finds the JSON between the first `{` and last `}`, reads it as a DOM (missing fields become null),
   caps lengths, drops generic tags and keeps only people whose names were said.</details>

3. What does `--n-gpu-layers all` do, and what does Earshot pass when `Details.UseGpu` is off?
   <details><summary>Answer</summary>It puts every layer of the model in the graphics card's memory, so all
   matrix work runs on the GPU. With `UseGpu` off, Earshot passes `--device none --n-gpu-layers 0`: no GPU at
   all, processor only.</details>

4. Why does Earshot turn reasoning off locally but give provider models 16,000 output tokens?
   <details><summary>Answer</summary>Locally, the answer budget is 700 tokens inside a fixed 24,576-token context,
   and reasoning on a small model would waste time and room. Provider models may reason before answering, and
   reasoning tokens count against the output limit, so Earshot leaves room for it (and includes 2,000 output
   tokens per hour in the price estimate).</details>

5. What is `IChatClient` and what problem does it solve here? What does it not solve?
   <details><summary>Answer</summary>An interface from Microsoft.Extensions.AI with `GetResponseAsync(messages,
   options)`. Each SDK wraps itself with `AsIChatClient()`, so Earshot writes one request path for three
   providers. It does not cover provider-only features such as Anthropic's server-side fallback, which Earshot
   sets through `ChatOptions.RawRepresentationFactory`.</details>

6. Name two ways an API key could leak and how Earshot prevents each.
   <details><summary>Answer</summary>(1) An environment variable such as `OPENAI_BASE_URL` redirecting requests
   to another server: Earshot sets base URLs explicitly and its `Guard` handler refuses any host but the three
   providers', over HTTPS port 443. (2) A provider echoing part of the key in an error that ends up in a log:
   `Redact` replaces the key and key-shaped text with `[key]`, and the SDK exception is not kept as an inner
   exception.</details>

7. Why does task detection keep its model running between checks, when the details start and stop it for each
   batch?
   <details><summary>Answer</summary>A check runs every few seconds while the meeting is recorded, so the model
   is created at the first check and reused by the next ones (`meeting.Model ??= …`). It is stopped when the
   recording ends, so a local server does not hold graphics memory while the meeting is transcribed, and started
   again for the final reading.</details>

8. Estimate the monthly cost of 40 hours of meetings with `gpt-6.2-sol` (US$ 2 in, US$ 10 out per million).
   <details><summary>Answer</summary>Per hour: (15,000 × 2 + 2,000 × 10) / 1,000,000 = US$ 0.05. For 40 hours:
   about US$ 2.00 (an estimate: real token counts vary with how much was said and how much the model
   reasons).</details>

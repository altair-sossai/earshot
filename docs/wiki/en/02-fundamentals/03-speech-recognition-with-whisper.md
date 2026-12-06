# Speech recognition with Whisper

[← Windows audio and WASAPI](02-windows-audio-and-wasapi.md) · [Home](../README.md) · Next: [Speaker diarization →](04-speaker-diarization.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

This page teaches speech recognition from zero, with Whisper as the example, and then shows exactly how Earshot
uses it. The code is explained class by class in [Transcription](../03-modules/core-transcription.md).

> 📖 **From scratch:** [Sampling and PCM](../08-concepts/sampling-and-pcm.md) (what a 16 kHz track is), then
> [Spectrogram and mel scale](../08-concepts/spectrogram-and-mel.md) and
> [Neural network inference](../08-concepts/neural-network-inference.md).

## 1. The problem

A meeting track is a long list of numbers: 16 000 per second, each one the air pressure at the microphone at
that instant ([Sampling and PCM](../08-concepts/sampling-and-pcm.md)). One hour is 57.6 million numbers. Somewhere
in there, people said words. **Automatic speech recognition** (ASR) turns those numbers into text.

It is hard because:

- the same word never produces the same numbers twice (voice, speed, accent, microphone, room);
- words run into each other with no silence between them;
- there is noise, music, keyboard clicks, two people at once;
- meaning decides spelling ("their" / "there"), so the recognizer must also model *language*.

Older systems used separate pieces: an acoustic model (sounds → phonemes), a pronunciation dictionary and a
language model. Modern systems like Whisper are **end-to-end**: one neural network goes from sound to text.

## 2. What Whisper is

**Whisper** is a speech-recognition model published by OpenAI in 2022, with open weights (MIT license). It was
trained on about 680 000 hours of audio collected from the internet with their transcripts (the later
`large-v3` used more). Because the data is so varied, it handles accents, noise and ~100 languages reasonably
well without any tuning, and it can also detect the language and produce timestamps.

> 💡 **Analogy.** Whisper is like a court stenographer who has listened to an enormous amount of TV with
> subtitles. They write down what they hear very well, and know many languages. But when the room goes quiet,
> they sometimes write what usually came next on TV ("Thanks for watching!"). The analogy stops working in one
> respect: the stenographer understands the meeting; Whisper only predicts likely text.

### Inside: the architecture (encoder–decoder transformer)

```mermaid
flowchart LR
    A["audio<br/>16 kHz, 30 s"] --> B["log-mel spectrogram<br/>3000 frames"]
    B --> C["encoder<br/>(transformer)"]
    C --> D["audio features<br/>1500 vectors"]
    D --> E["decoder<br/>(transformer)"]
    P["prompt + special tokens<br/>&lt;|pt|&gt; &lt;|transcribe|&gt;"] --> E
    E --> F["next token<br/>(one at a time)"]
    F -- appended --> E
    F --> G[text + timestamps]
```

1. **Input: 30 seconds of 16 kHz audio.** Whisper always works on a 30-second window. Shorter audio is padded
   with silence; longer audio is processed window by window.
2. **Log-mel spectrogram.** The audio becomes an image of "how much energy at each pitch, at each moment": a
   frame every 10 ms (each computed over 25 ms of audio), so 3000 frames for 30 s, each with 80 values (128 for
   `large-v3`, Earshot's default family). The frequency axis uses the **mel scale**, which spaces pitches the way
   human hearing does, and energies are on a log scale, the way loudness is perceived. See
   [Spectrogram and mel scale](../08-concepts/spectrogram-and-mel.md).
3. **Encoder.** Two convolution layers (the second halves the time resolution: 3000 → 1500 positions), then a
   stack of transformer blocks. A **transformer** block lets every position "look at" every other position
   (self-attention) and mix what it finds. The output is 1500 vectors that describe the sound.
4. **Decoder.** Another transformer stack that writes text **one token at a time**. At each step it looks at
   the tokens written so far *and* at the encoder's 1500 vectors (cross-attention), and outputs a probability for
   every possible next token. One token is chosen, appended, and the decoder runs again. This loop is called
   **autoregressive** decoding.

### Inside: tokens and special tokens

Whisper does not write letters or whole words; it writes **tokens**: pieces of words from a vocabulary of about
51 000 entries (byte-pair encoding: frequent words are one token, rare words are several). "transcription" might
be one token; "Braskem" will be several (`Br`, `ask`, `em`, *illustrative*). On average, Portuguese or English
text is around 3–4 characters per token, which is why Earshot estimates the prompt budget in characters
(see [Inside: the prompt](#inside-the-prompt)).

Besides text, the vocabulary has **special tokens** that steer the decoder. A transcription starts like this
(*illustrative* sequence):

```
<|startofprev|> Braskem, SEFIN, Nota do Milhão.     ← the prompt (optional)
<|startoftranscript|> <|pt|> <|transcribe|>          ← start, language, task
<|0.00|> Bom dia a todos. <|2.40|>                   ← a segment with start and end timestamps
<|2.40|> Vamos começar pela integração. <|5.10|>
<|endoftext|>
```

- **Language token** (`<|pt|>`, `<|en|>`...): when the language is not given, the decoder predicts it first.
  That is **language detection**: the most probable language token wins.
- **Task token**: `<|transcribe|>` (same language) or `<|translate|>` (to English). Earshot only transcribes.
- **Timestamp tokens** (`<|2.40|>`): the decoder predicts times, in steps of 20 ms, between segments. A
  **segment** is the text between two timestamps: what Whisper.net returns as one `SegmentData` with `Start`,
  `End` and `Text`.

### Inside: choosing the next token (greedy, beam search, temperature)

At each step the decoder gives a probability to every token. How to pick?

| Strategy | How | Trade-off |
|---|---|---|
| **Greedy** | Take the most probable token, every time. | Fastest. Can paint itself into a corner. |
| **Beam search** (width *k*) | Keep the *k* best partial sentences at each step; extend each; keep the *k* best again; return the best complete one. | Explores alternatives. About *k* times more decoder work. |
| **Sampling with temperature** | Pick randomly according to the probabilities, flattened by a temperature > 0. | Used as a *fallback* when the first attempt looks bad. |

**Temperature fallback.** Whisper's reference decoding first decodes at temperature 0 (deterministic). If the
result looks broken (the same phrase repeated over and over, or very low confidence), it decodes the window again
with a higher temperature (0.2, 0.4...), which adds randomness and can escape the loop. whisper.cpp implements the
same idea with its own default thresholds; Earshot keeps whisper.cpp's defaults and does not set them.

**What Earshot chose:** greedy (`Transcription.BeamSize = 1`). The README reports: *"Beam search
(`Transcription.BeamSize = 5`) was about 40% slower with no better text, and now and then it dropped a phrase, so
the default is `1` (greedy)."* (commit `aab6fad`, measured on real meetings).

### Inside: the prompt

The decoder treats the tokens before `<|startoftranscript|>` as "text that came before". It is meant to carry the
previous window's text forward, but it also works as a **hint**: names in the prompt are more likely to be spelled
that way. This is the **initial prompt**.

Limits: the decoder's text context is 448 tokens, and the prompt may use at most half, **224 tokens**. A longer
prompt is cut **from the beginning** (the end is kept, being closest to the audio). So:

- put the most important words last (Earshot puts the vocabulary after the initial prompt);
- keep it short: about 600 characters (`VocabularyList.PromptBudgetCharacters`, estimated at ~3 characters per
  token).

The README also warns: *"a long list of unrelated words can leak into short, unclear passages"*. The prompt
biases the decoder; with little audio evidence, it may write a prompt word that was never said.

### Model sizes

Whisper comes in several sizes. Bigger = more accurate and slower. The parameter counts are from OpenAI's model
card:

| Size | Parameters | Earshot catalog names | File size in Earshot's catalog |
|---|---|---|---|
| tiny | 39 M | `tiny` | 78 MB |
| base | 74 M | `base`, `base-q5_1` | 148 MB / 60 MB |
| small | 244 M | `small`, `small-q5_1` | 488 MB / 190 MB |
| medium | 769 M | `medium`, `medium-q5_0` | 1.5 GB / 539 MB |
| large-v3 | 1 550 M | `large-v3`, `large-v3-q5_0` (**default**) | 3.1 GB / 1.1 GB |
| large-v3-turbo | 809 M | `large-v3-turbo`, `large-v3-turbo-q5_0` | 1.6 GB / 574 MB |

**Turbo** keeps the large encoder but has only 4 decoder layers instead of 32. Since decoding runs once per token
and encoding once per window, a smaller decoder makes it much faster with a small loss in accuracy. Earshot's
catalog describes it as *"Near large-v3 accuracy, much faster. Good for CPU-only machines."*

The `-q5_0` / `-q5_1` variants are **quantized**: each weight is stored in about 5 bits instead of 16. That is why
`large-v3` (3.1 GB) becomes `large-v3-q5_0` (1.1 GB). See [Model quantization](../08-concepts/model-quantization.md).
The README: *"The unquantized `large-v3` (3.1 GB) wrote almost the same text as `large-v3-q5_0`, more slowly."*

## 3. whisper.cpp and ggml

OpenAI's reference code is Python with PyTorch: big to install, awkward to ship in a Windows `.exe`.
**whisper.cpp** (by Georgi Gerganov) reimplements Whisper's inference in plain C/C++, with no Python. It is built
on **ggml**, a small tensor library from the same author that knows how to run neural-network operations (matrix
multiplication, attention, convolution) on different hardware through **backends**:

| Backend | Hardware | Notes |
|---|---|---|
| CPU | any x64 processor | Uses SIMD instructions (AVX, AVX2) when present; a "no AVX" build exists for old CPUs |
| Vulkan | any modern GPU (NVIDIA, AMD, Intel) | A cross-vendor graphics/compute API; the drivers are already installed with any GPU |
| CUDA | NVIDIA GPUs only | NVIDIA's own compute platform; fastest on NVIDIA, needs the CUDA runtime and cuBLAS libraries |

See [GPU runtimes: CUDA and Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md).

whisper.cpp uses its own model file format: the **ggml `.bin` files** (`ggml-large-v3-q5_0.bin`), which contain
the weights (possibly quantized), the mel filters and the tokenizer vocabulary. The whisper.cpp project publishes
converted models on Hugging Face (`huggingface.co/ggerganov/whisper.cpp`), and that is where
`ModelInfo.DownloadUri` points.

whisper.cpp also includes a **VAD** (voice-activity detection) step with the **Silero VAD** model converted to
ggml (`ggml-silero-v6.2.0.bin`).

## 4. Whisper.net

**Whisper.net** is a .NET wrapper around whisper.cpp: C# classes that call the native library through
[P/Invoke](../08-concepts/p-invoke.md). Earshot uses version 1.9.1 (`Directory.Packages.props`). Its pieces:

| Whisper.net type | What it is | Where Earshot uses it |
|---|---|---|
| `WhisperFactory.FromPath(model, options)` | Loads a model file once; holds the weights (on the GPU if used) | `WhisperTranscriber.EnsureLoaded` |
| `WhisperFactoryOptions` | `UseGpu`, `GpuDevice`, `UseFlashAttention` | `WhisperTranscriber.FactoryOptions` |
| `factory.CreateBuilder()` → `WhisperProcessorBuilder` | Decoding settings: language, prompt, beam search, threads | `BuildProcessor` |
| `WhisperProcessor.ProcessAsync(float[])` | Transcribes samples; yields `SegmentData` (start, end, text, language) as an async stream | `TranscribeRegionsAsync` |
| `WhisperVadFactory` / `WhisperVadProcessor.DetectSpeech` | Silero VAD through whisper.cpp | `CreateVadProcessor`, `DetectSpeech` |
| `RuntimeOptions.RuntimeLibraryOrder` | Which native builds to try, in order | `ConfigureRuntime` |
| `RuntimeOptions.LibraryPath` | Where to look for `runtimes/<backend>/win-x64` | set to the CUDA folder when installed |
| `RuntimeOptions.LoadedLibrary` | Which build actually loaded | `LoadedRuntime` |
| `Whisper.net.Logger.LogProvider` | whisper.cpp's log messages | read by `GpuDevices`, written to Earshot's log |
| `WhisperGgmlDownloader` | Downloads the Silero model | `ModelDownloader.DownloadVadAsync` |

### Inside: runtimes and how one is chosen

The native code comes in separate NuGet packages, one per backend, each with a `whisper.dll` built for it:
`Whisper.net.Runtime` (CPU), `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`. They are laid out on disk as
`runtimes/<backend>/win-x64/whisper.dll`. When the first model loads, Whisper.net walks `RuntimeLibraryOrder`; for each
backend it looks in a few folders (the `LibraryPath` folder, the app's folder...), checks it is supported (for
CUDA, that CUDA is available), tries to load the DLL and its dependencies, and **keeps the first that loads**.

A native DLL, once loaded, stays for the life of the process. So the backend is chosen **once per process**.

```mermaid
flowchart TD
    S["Model.Runtimes<br/>Cuda, Vulkan, Cpu"] --> A{"CUDA installed in models\cuda<br/>and NVIDIA DLLs load?"}
    A -- yes --> B["LibraryPath = models\cuda\whisper.dll"]
    A -- no --> C[default folders only]
    B --> D[try Cuda]
    C --> D
    D -- fails --> E[try Vulkan]
    E -- fails --> F["try Cpu (always appended)"]
    D -- ok --> G[LoadedLibrary]
    E -- ok --> G
    F --> G
```

In Earshot:

- `earshot.exe` ships the **CPU and Vulkan** runtimes. Vulkan works on any GPU with an up-to-date driver.
- **CUDA is optional** (`earshot gpu install`): about 550 MB downloaded into the models folder, each file checked
  against a pinned SHA-256. It is about twice as fast as Vulkan on NVIDIA. README, one 8-minute meeting with
  `large-v3-q5_0`:

  | Setup | Time |
  |---|---|
  | Integrated GPU (Intel UHD, Vulkan) | ~9 min |
  | RTX 3070 Laptop, Vulkan | 71 s |
  | RTX 3070 Laptop, CUDA | 37 s |

- **CPU is always the last resort** (`ConfigureRuntime` appends it), so Earshot never fails just because no GPU
  runtime loads.

### Inside: which GPU

A laptop often has two GPUs: an **integrated** one inside the processor (Intel UHD, AMD Radeon Vega), sharing the
system memory, and a **dedicated** one (NVIDIA GeForce) with its own fast memory. Windows and Vulkan often list the
integrated one first, as device 0, and whisper.cpp uses device 0 by default. The table above shows the cost: ~9 min
instead of 71 s.

Whisper.net has no function to list GPUs, but whisper.cpp **prints** them while loading:

```
ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | bf16: 0 | warp size: 32
ggml_vulkan: 1 = NVIDIA GeForce RTX 3070 Laptop GPU (NVIDIA) | uma: 0 | fp16: 1 | bf16: 1 | matrix cores: NV_coopmat2
```

`uma: 1` (unified memory architecture) marks the integrated GPU. Earshot reads those lines (`GpuDevices`) and, if
device 0 is integrated and a dedicated GPU exists, **loads the model again on the dedicated one**, once per process.
`Model.GpuDevice` overrides the choice. Details: [Transcription › ResolveGpuDevice](../03-modules/core-transcription.md#resolvegpudevice-dedicated-vs-integrated-gpu).

## 5. Silero VAD: skipping silence

A meeting track is mostly silence: on the "Me" track you speak maybe a third of the time (*illustrative*).
Sending silence to Whisper wastes time and invites **hallucinations**: Whisper, trained on subtitled video, tends to
write "Thanks for watching" or "[Music]" into silence ([Hallucinations and echo](../08-concepts/hallucinations-and-echo.md)).

A **voice-activity detector** (VAD) answers a simpler question than ASR: *is someone speaking in this short frame?*
**Silero VAD** is a small neural network (about a megabyte, *illustrative* order of magnitude) that outputs a
speech probability for each short frame of 16 kHz audio. Rules turn probabilities into ranges. Earshot's
settings (`WhisperTranscriber`):

| Setting | Value | Meaning |
|---|---|---|
| threshold | 0.5 | probability ≥ 0.5 = speech |
| min speech | 250 ms | shorter bursts are ignored |
| min silence | 500 ms | a pause must last this long to end a range |
| speech padding | 200 ms | added around each range |

Without the Silero file (or with `Model.UseVad = false`), Earshot uses `EnergySpeechDetector`: "loud enough"
frames of 30 ms count as speech. See [Voice activity detection](../08-concepts/voice-activity-detection.md).

## 6. How Earshot uses Whisper, step by step

```mermaid
sequenceDiagram
    participant P as SessionTranscriber
    participant T as WhisperTranscriber
    participant C as ChunkCache
    participant V as Silero VAD
    participant W as whisper.cpp
    P->>T: TranscribeTrackAsync(others.wav, "Others", useCache: true)
    T->>T: EnsureLoaded (runtime once, GPU choice)
    T->>C: Load(others.wav.chunks.json, key)
    loop each 5-min window
        T->>C: Window(i)?
        alt not cached
            T->>V: DetectSpeech(samples)
        end
    end
    T->>T: Pad 250 ms, Group (gap ≤ 1 s, ≤ 28 s)
    loop each chunk
        T->>C: Chunk(start, end)?
        alt not cached
            T->>W: ProcessAsync(samples)
            W-->>T: segments
            T->>T: HallucinationFilter
            T->>C: SetChunk
        end
    end
    T-->>P: TranscriptSegment list
    P->>P: EchoFilter, diarization, TranscriptMerger
```

1. **Load the model** once per transcriber: runtime order (once per process), dedicated GPU, flash attention.
   The log says `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
2. **Find speech** in 5-minute VAD windows (complete windows are cached).
3. **Make chunks**: pad each speech range by 250 ms, merge ranges less than 1 s apart, cap at 28 s. Each chunk
   fits in one Whisper window (30 s). Chunks under 1.2 s are padded with silence (*"whisper.cpp ignores inputs
   shorter than ~1 s"*).
4. **Transcribe each chunk** with the language (`Transcription.Language`, or detection with `auto`), the prompt
   (initial prompt + vocabulary), greedy decoding. Timestamps are shifted by the chunk's start and clamped to its
   end.
5. **Drop hallucinations** (`HallucinationFilter`): whole segments that are known stock phrases.
6. **Cache** each chunk's result next to the track, keyed by every setting that changes the text.
7. At the meeting level: **drop echo** (`EchoFilter`: "Me" lines repeating "Others"), **diarize**
   ([Speaker diarization](04-speaker-diarization.md)), **merge** both tracks by time.

### Transcribing while recording

Every 2 minutes of a meeting (`RecordingEngine.LivePassInterval`), `LiveTranscription` runs the same steps on
what is recorded so far, leaving out the last 30 seconds (`PcmTrackReader.LiveMargin`: speech may continue there).
The results go to the chunk cache. When the meeting ends, the final transcription finds most chunks already done
(**exact** start and end match) and only runs Whisper on the rest. Commit `8679dc9`: *"on a copy of a 22-minute
meeting, 389 segments were identical, and the final pass took 6 s instead of 138 s."*

Only one Whisper model is in memory at a time: the live pass stops before the meeting's own transcription, and
pauses while another meeting is being transcribed. More in [Pipeline](../03-modules/core-pipeline.md).

### Why these choices

| Choice | Reason (source) |
|---|---|
| Default model `large-v3-q5_0` | Best accuracy; quantized text ≈ unquantized, faster and 3× smaller (README) |
| Greedy decoding | Beam 5 was ~40% slower, no better, sometimes dropped a phrase (README, commit `aab6fad`) |
| VAD before Whisper | Faster (silence skipped) and fewer hallucinations |
| Chunks ≤ 28 s | One Whisper window per chunk |
| Prefer the dedicated GPU | ~9 min → 71 s on one laptop (commit `aab6fad`) |
| CUDA optional | ~550 MB too big to ship; ~2× faster than Vulkan on NVIDIA (README) |
| Vocabulary in the prompt, last | Whisper keeps the end of a long prompt (`WhisperTranscriber.BuildPrompt` comment) |
| Cache keyed by settings and exact chunk bounds | The transcript made during the meeting equals one made after it (README) |

## 7. Limits to keep in mind

- **Hallucinations** in silence or noise: reduced by VAD and the filter, not eliminated.
- **Names and jargon**: Whisper guesses; the vocabulary fixes the ones you list (README: "C-Fim" → "SEFIN").
- **Overlapping speech**: Whisper writes one stream of text; two people at once may be merged or one dropped.
- **Code-switching**: with `auto`, each chunk gets one language; a chunk mixing two languages may be written in one.
- **Timestamps** are approximate (20 ms steps, and the model can be off by more). That is why `SpeakerAssigner`
  accepts a 1-second tolerance when matching lines to speakers.

## 🧪 Try it

> 🧪 **Try it.** Look at Earshot's model catalog and GPU status without touching your real data. Point
> `EARSHOT_HOME` at a temporary folder (Earshot then uses an empty configuration there):
>
> ```powershell
> $env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-study"
> earshot models list        # the catalog, sizes, which one is active
> earshot gpu                # NVIDIA driver found? CUDA installed? runtime order
> Remove-Item Env:EARSHOT_HOME
> ```
>
> To see a real transcription, use a short audio file of your own (not a meeting recording) with the same
> temporary `EARSHOT_HOME`: `earshot transcribe sample.m4a --model base-q5_1 --no-save --print`. It downloads the
> 60 MB `base-q5_1` model into the temporary folder first. Compare with `--model small-q5_1` to see the accuracy
> difference between sizes.

## Going deeper

- 📚 [Whisper paper: "Robust Speech Recognition via Large-Scale Weak Supervision"](https://arxiv.org/abs/2212.04356)
- 📚 [OpenAI Whisper repository and model card](https://github.com/openai/whisper)
- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and [ggml](https://github.com/ggml-org/ggml)
- 📚 [whisper.cpp models on Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [The Illustrated Transformer (Jay Alammar)](https://jalammar.github.io/illustrated-transformer/)

## Self-check

1. Why does Whisper always work on 30-second windows, and how does Earshot adapt to that?
   <details><summary>Answer</summary>The model was trained on 30-second inputs: the encoder expects 3000 spectrogram frames. Earshot cuts speech into chunks of at most 28 s so each chunk fits in one window, and pads chunks shorter than 1.2 s with silence.</details>
2. What is a token, and why does Earshot count the prompt in characters?
   <details><summary>Answer</summary>A token is a piece of a word from Whisper's ~51 000-entry vocabulary. The prompt is limited to 224 tokens; Earshot does not run the tokenizer, so it estimates ~3 characters per token: about 600 characters.</details>
3. What is the difference between greedy decoding and beam search, and which does Earshot use?
   <details><summary>Answer</summary>Greedy takes the most probable token at each step; beam search keeps several candidate sentences and returns the best complete one. Earshot uses greedy (BeamSize 1): beam 5 was about 40% slower without better text.</details>
4. How does Whisper detect the language?
   <details><summary>Answer</summary>After the start token, the decoder predicts a language token (`<|pt|>`, `<|en|>`...); the most probable one is the detected language. With `Language = "auto"`, Earshot lets each chunk detect its own.</details>
5. Why does Earshot run a VAD before Whisper?
   <details><summary>Answer</summary>To skip silence (faster) and to avoid hallucinations: Whisper tends to write stock phrases like "Thanks for watching" when given silence or noise.</details>
6. What is the difference between whisper.cpp, ggml and Whisper.net?
   <details><summary>Answer</summary>ggml is the C tensor library with CPU/Vulkan/CUDA backends; whisper.cpp implements Whisper on top of it and defines the `.bin` model format; Whisper.net is the .NET wrapper that loads the native library and exposes `WhisperFactory`, `WhisperProcessor`, etc.</details>
7. Why can Earshot not switch from Vulkan to CUDA without restarting?
   <details><summary>Answer</summary>The native whisper library is loaded once per process and stays loaded; Whisper.net picks the backend at that first load.</details>
8. What does `large-v3-turbo` change compared with `large-v3`?
   <details><summary>Answer</summary>The decoder has 4 layers instead of 32 (809 M parameters instead of 1 550 M). The decoder runs once per token, so turbo is much faster, with accuracy close to large-v3.</details>

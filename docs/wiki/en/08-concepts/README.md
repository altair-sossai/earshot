# Concepts

[← Study plan](../07-study-plan.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

One page per concept, explained **from zero**. Each page has the same shape:

- **In one sentence**: the idea, short.
- **The problem it solves**: why the concept exists at all.
- **💡 Analogy**: a comparison from everyday life, and where it stops working.
- **How it works**: the mechanics, with a diagram or a worked example using real values from Earshot.
- **Where it appears in Earshot**: the classes that use it, with links.
- **🧪 Try it**: a command or a tiny program to see it on your own machine.
- **Going deeper**: 📚 official documentation.
- **Self-check**: questions with hidden answers.

The other pages of the wiki link each technical term here the first time it appears, so you can read the
modules directly and come back when a term is new.

## Where to start

If you have never studied audio or speech recognition, read these first, in this order. They are the
vocabulary of the whole wiki:

1. [Sampling and PCM](sampling-and-pcm.md): what a "16 kHz mono track" really is.
2. [WAV file format](wav-file-format.md): how those samples are stored on disk.
3. [RMS and decibels](rms-and-decibels.md): how a program decides that a stretch of audio is "silence".
4. [Audio endpoints and sessions](audio-endpoints-and-sessions.md): how Windows knows which app uses the
   microphone, which is how Earshot notices a meeting.
5. [Spectrogram and mel scale](spectrogram-and-mel.md): what Whisper actually "sees".
6. [Neural network inference](neural-network-inference.md): what "running a model" means.
7. [Embeddings and cosine similarity](embeddings-and-cosine-similarity.md) and [Clustering](clustering.md):
   how voices are told apart.

Then, depending on the module you are reading, pick from the groups below.

## All concepts

| Group | Pages |
|---|---|
| Sound and audio files | [Sampling and PCM](sampling-and-pcm.md), [WAV file format](wav-file-format.md), [RMS and decibels](rms-and-decibels.md), [MP3 and audio compression](mp3-and-audio-compression.md) |
| Windows audio | [Audio endpoints and sessions](audio-endpoints-and-sessions.md), [COM interop](com-interop.md), [Windows registry](windows-registry.md) |
| Speech and machine learning | [Spectrogram and mel scale](spectrogram-and-mel.md), [Voice activity detection](voice-activity-detection.md), [Neural network inference](neural-network-inference.md), [Model quantization](model-quantization.md), [GPU runtimes: CUDA and Vulkan](gpu-runtimes-cuda-vulkan.md), [Hallucinations and echo](hallucinations-and-echo.md) |
| Voices | [Embeddings and cosine similarity](embeddings-and-cosine-similarity.md), [Clustering](clustering.md) |
| Language models and the network | [Large language models](large-language-models.md), [HTTP and loopback servers](http-and-loopback-servers.md), [JSON-RPC and MCP](json-rpc-and-mcp.md) |
| Processes and concurrency | [Process and thread](process-and-thread.md), [Async/await and cancellation](async-await-and-cancellation.md), [Producer-consumer queue](producer-consumer-queue.md), [Named kernel objects](named-kernel-objects.md), [Inter-process communication](inter-process-communication.md), [Job objects](job-objects.md), [Environment variables](environment-variables.md) |
| Calling Windows | [P/Invoke](p-invoke.md), [Message loop and STA](message-loop-and-sta.md), [Global hotkeys](global-hotkeys.md), [Screen capture](screen-capture.md), [Console and terminal](console-and-terminal.md) |
| Files and text | [Atomic file writes](atomic-file-writes.md), [Markdown and YAML front matter](markdown-and-yaml-front-matter.md), [Text normalization and search](text-normalization-and-search.md) |
| Security | [Cryptographic hash](cryptographic-hash.md), [Credential Manager](credential-manager.md), [Code signing](code-signing.md) |
| User interface | [Data binding](data-binding.md), [Accessibility and UI Automation](accessibility-and-ui-automation.md), [Color contrast (WCAG)](color-contrast-wcag.md), [Localization and cultures](localization-and-cultures.md) |
| Building and shipping | [IL, JIT and ahead-of-time compilation](il-jit-and-ahead-of-time.md), [Automated tests](automated-tests.md), [GitHub Actions](github-actions.md), [Semantic versioning](semantic-versioning.md), [Per-user installers](per-user-installers.md) |

## How the concepts connect

```mermaid
flowchart LR
    PCM[Sampling and PCM] --> WAV[WAV file format]
    PCM --> RMS[RMS and decibels]
    PCM --> MP3[MP3 compression]
    RMS --> VAD[Voice activity detection]
    PCM --> SPEC[Spectrogram and mel]
    SPEC --> NN[Neural network inference]
    NN --> Q[Model quantization]
    NN --> GPU[GPU runtimes]
    NN --> EMB[Embeddings and cosine similarity]
    EMB --> CL[Clustering]
    NN --> HAL[Hallucinations and echo]
    NN --> LLM[Large language models]
    LLM --> HTTP[HTTP and loopback servers]
    HTTP --> MCP[JSON-RPC and MCP]
    EP[Audio endpoints and sessions] --> COM[COM interop]
    EP --> REG[Windows registry]
    PT[Process and thread] --> AA[Async/await and cancellation]
    AA --> PCQ[Producer-consumer queue]
    PT --> NKO[Named kernel objects]
    NKO --> IPC[Inter-process communication]
    PT --> JOB[Job objects]
    PT --> PINV[P/Invoke]
    PINV --> MSG[Message loop and STA]
    MSG --> HK[Global hotkeys]
```

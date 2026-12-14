# Transcription (`Earshot.Core/Transcription`)

[← Audio](core-audio.md) · [Modules](README.md) · [Home](../README.md) · Next: [Diarization →](core-diarization.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Transcription`](../../../../src/Earshot.Core/Transcription)

```
Transcription/
├── WhisperTranscriber.cs     ← ITranscriber + LiveTrackPass + WhisperTranscriber: VAD → chunks → Whisper → segments; runtime and GPU choice
├── SpeechRegions.cs          ← TimeRange + pure helpers that pad, merge and split speech ranges into chunks
├── EnergySpeechDetector.cs   ← fallback voice-activity detector (RMS per 30 ms frame) when Silero is missing
├── ChunkCache.cs             ← me.wav.chunks.json: speech windows and chunk texts already worked out
├── TranscriptSegment.cs      ← TranscriptSegment record + TranscriptLanguage (auto → "pt") + TranscriptMerger
├── HallucinationFilter.cs    ← drops stock phrases Whisper "hears" in silence ("Thanks for watching")
├── EchoFilter.cs             ← drops "Me" lines that repeat what came out of the speakers
├── VocabularyList.cs         ← edits Transcription.Vocabulary; the ~600-character prompt budget
├── ModelCatalog.cs           ← ModelInfo + the list of Whisper models, file names, folders, download URLs
├── ModelDownloader.cs        ← downloads Whisper, Silero VAD and the two diarization models; continues an interrupted download
├── ModelRecommendation.cs    ← which Whisper model suits this computer (the first run does not ask)
├── ModelRequirements.cs      ← RequiredModel + which models a configuration still needs
├── ModelMover.cs             ← MovedModel + moves the models folder (and CUDA, llama.cpp) to another drive
├── GpuDevices.cs             ← GpuDevice + reads the GPUs from whisper.cpp's log; prefers a dedicated GPU
├── CudaRuntime.cs            ← optional CUDA runtime: download, verify, install, prepare for loading
└── ModelLoadLog.cs           ← the "Loaded model ... on runtime ..." log line, written and parsed
```

**Pieces outside the folder that take part in transcription:**

| Piece | Where | Role |
|---|---|---|
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Creates a `WhisperTranscriber` per finished meeting, transcribes each track with `useCache: true`, then runs `EchoFilter`, diarization and `TranscriptMerger` ([Pipeline](core-pipeline.md)) |
| `LiveTranscription` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Calls `PretranscribeAsync` on each growing track every 2 minutes of a meeting (every 15 s with task detection on) |
| `RecordingEngine.TranscribeWhileRecording` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Decides when a live pass starts (`LivePassInterval` = 2 min, or the pace a companion asks for: [Task detection](core-task-detection.md)) |
| `PcmTrackReader` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Reads a 16 kHz mono 16-bit WAV as `float` samples by time; `LiveMargin` = 30 s ([Audio](core-audio.md)) |
| `JsonCacheFile`, `CacheKey` | [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) | The JSON cache file under `ChunkCache` and the settings hash ([Shared helpers](core-shared.md)) |
| `HashedDownload` | [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) | Streams a download to disk while computing its SHA-256 |
| `ModelOptions`, `TranscriptionOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | The `Model.*` and `Transcription.*` settings ([Configuration](core-configuration.md)) |
| `ConfigValidator` | [`Configuration/ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) | Validates runtimes, threads, GPU index, beam size, language |
| CLI commands | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`ModelsCommands.cs`](../../../../src/Earshot.Cli/Commands/ModelsCommands.cs), [`VocabularyCommands.cs`](../../../../src/Earshot.Cli/Commands/VocabularyCommands.cs) | `earshot transcribe`, `earshot gpu`, `earshot models`, `earshot vocabulary` ([CLI](cli-program-and-commands.md)) |
| `Ui.EnsureModelsAsync` | [`Earshot.Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | Offers to download what `ModelRequirements` says is missing |
| Tests | [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription) | See [Tests](#tests) |

## What it is for

A meeting leaves two WAV files: `me.wav` (your microphone) and `others.wav` (what the computer played). Both
are 16 kHz, mono, 16-bit. This module turns **one such track into a list of timed sentences**:
`[00:03:12 → 00:03:15] Others: "Can we ship on Friday?"`.

It does it with **Whisper**, a speech-recognition neural network, run locally by **whisper.cpp** through the
.NET wrapper **Whisper.net**. Whisper alone would be slow and would invent text in silence, so the module
wraps it with several layers:

1. **Skip silence.** A voice-activity detector (Silero VAD, or a simple energy detector as fallback) finds
   where people speak. Only those stretches go to Whisper.
2. **Cut speech into chunks** of at most 28 seconds, because Whisper works on 30-second windows.
3. **Transcribe each chunk** on the best available hardware (CUDA, Vulkan or CPU), on the dedicated GPU
   when a laptop also has an integrated one.
4. **Clean the text:** drop known hallucinations ("Thanks for watching") and, at the meeting level, drop
   "Me" lines that are just echo of the speakers.
5. **Remember what was done** (`*.chunks.json`), so a meeting transcribed while it was recorded only needs
   its last minutes transcribed when it ends.

Around it, the module also owns the **model files**: which ones exist, where they live, downloading them,
moving them, and the optional CUDA runtime.

> 📖 **From scratch:** [Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md),
> then [Spectrogram and mel scale](../08-concepts/spectrogram-and-mel.md),
> [Voice activity detection](../08-concepts/voice-activity-detection.md),
> [Neural network inference](../08-concepts/neural-network-inference.md),
> [Model quantization](../08-concepts/model-quantization.md),
> [GPU runtimes: CUDA and Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md) and
> [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md). For the audio itself:
> [Sampling and PCM](../08-concepts/sampling-and-pcm.md) and [RMS and decibels](../08-concepts/rms-and-decibels.md).

## The flow of one track

```mermaid
flowchart TD
    A["me.wav / others.wav<br/>16 kHz mono"] --> B[PcmTrackReader]
    B --> C{"5-min VAD window<br/>complete and cached?"}
    C -- yes --> D[cached ranges]
    C -- no --> E{"Silero VAD<br/>available?"}
    E -- yes --> F[WhisperVadProcessor]
    E -- no --> G[EnergySpeechDetector]
    F --> H[raw speech ranges]
    G --> H
    D --> H
    H --> I["SpeechRegions.Pad 250 ms"]
    I --> J["SpeechRegions.Group<br/>gap ≤ 1 s, chunk ≤ 28 s"]
    J --> K{"chunk in<br/>ChunkCache?"}
    K -- yes --> L[cached segments]
    K -- no --> M["WhisperProcessor<br/>(CUDA / Vulkan / CPU)"]
    M --> N[HallucinationFilter]
    N --> O[segments of the chunk]
    O --> P[ChunkCache.SetChunk]
    L --> Q[TranscriptSegment list]
    O --> Q
```

Then, at the meeting level ([Pipeline](core-pipeline.md)): both tracks' segments → `EchoFilter` → diarization
([Diarization](core-diarization.md)) → `TranscriptMerger` → `TranscriptWriter` ([Output](core-output.md)).

---

## `ITranscriber`

File: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), lines 9–37.

The abstraction the pipeline depends on. Tests replace it with fakes (`ScriptedTranscriber` in
`tests/Earshot.Tests/Support/Fakes.cs`), so the pipeline can be tested without a model.

```csharp
public interface ITranscriber : IDisposable
{
    string? LoadedRuntime { get; }

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken);

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken) =>
        TranscribeTrackAsync(wavPath, speaker, progress, cancellationToken);

    Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(TimeSpan.Zero);

    async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken) =>
        new(await PretranscribeAsync(wavPath, cancellationToken), []);
}

public sealed record LiveTrackPass(TimeSpan Covered, IReadOnlyList<TranscriptSegment> Segments);
```

| Member | Meaning |
|---|---|
| `LoadedRuntime` | Name of the native runtime whisper.cpp was loaded with (`"Cuda"`, `"Vulkan"`, `"Cpu"`...), written into the transcript header. |
| `TranscribeTrackAsync(..., cancellationToken)` | Transcribes a whole track, labelling every segment with `speaker` ("Me", "Others"). |
| `TranscribeTrackAsync(..., useCache, ...)` | Same, reusing and filling the track's `ChunkCache`. The **default interface method** just ignores `useCache`, so simple fakes need only implement the first overload. |
| `PretranscribeAsync(wavPath, ct)` | Transcribes what is already recorded of a growing track into the cache; returns how far it got. Default: does nothing (returns zero). |
| `PretranscribeAsync(wavPath, speaker, margin, ct)` | Same, leaving out only the last `margin` of the track, and also returning the speech so far labelled `speaker`: a `LiveTrackPass(Covered, Segments)`. `LiveTranscription` calls this one; task detection reads the segments. Default: the first overload, with no segments, so the fakes keep working. |

> 💡 **Analogy.** Default interface methods are like a form with some fields pre-filled: a new implementation
> only fills the fields it cares about. The analogy stops working when the default is *wrong* for an
> implementation; here the defaults are safe (no cache, no pre-work).

---

## `WhisperTranscriber`

File: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs).

**What it is:** the only real `ITranscriber`. It owns a loaded Whisper model (`WhisperFactory`) and a loaded
Silero VAD model (`WhisperVadFactory`) for as long as it lives.

**Who creates it:**

- `SessionTranscriber.For(...)`: `() => new WhisperTranscriber(options.Model, options.Transcription)`, a
  *factory*, so each finished meeting gets a new instance (and reads the settings of that moment).
- `LiveTranscription`: the same factory, one instance kept for the whole meeting being recorded.
- `TranscribeCommand` (`earshot transcribe <file>`): one instance for one file.

Because the model is big (about 1 GB for the default), the pipeline makes sure only **one** Whisper model is
loaded at a time: the live pass stops before the final transcription of the same meeting (commit `8679dc9`:
*"Only one Whisper model is loaded at a time: the live pass pauses whenever another meeting is being
transcribed, and stops before the meeting's own transcription."*).

### Constants

```csharp
private static readonly TimeSpan VadWindow = TimeSpan.FromMinutes(5);
private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1);
private static readonly TimeSpan MaxChunk = TimeSpan.FromSeconds(28);
private static readonly TimeSpan Padding = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan MinChunk = TimeSpan.FromSeconds(1.2);

// How Silero VAD tells speech from silence.
private const float VadThreshold = 0.5f;
private static readonly TimeSpan VadMinSpeech = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan VadMinSilence = TimeSpan.FromMilliseconds(500);
private static readonly TimeSpan VadSpeechPadding = TimeSpan.FromMilliseconds(200);
```

| Constant | Value | Why |
|---|---|---|
| `VadWindow` | 5 min | The track is analysed by the VAD in 5-minute slices. A complete slice always gives the same result, so it is cached and a growing track is never analysed twice. It also bounds memory: 5 min × 16 000 samples/s × 4 bytes = ~19 MB of `float` per slice. |
| `MaxGap` | 1 s | Two speech ranges closer than this are merged into one chunk (a short pause inside a sentence). |
| `MaxChunk` | 28 s | No chunk is longer. Whisper looks at **30-second windows**; 28 s keeps each chunk inside one window with a margin (see [Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)). |
| `Padding` | 250 ms | Added before and after each speech range, so a word cut by the VAD or a window boundary is kept. |
| `MinChunk` | 1.2 s | A shorter chunk is padded with silence: *"whisper.cpp ignores inputs shorter than ~1 s"* (code comment). |
| `VadThreshold` | 0.5 | Silero gives a speech probability per frame; ≥ 0.5 counts as speech. |
| `VadMinSpeech` | 250 ms | Shorter bursts are not speech (a click, a cough). |
| `VadMinSilence` | 500 ms | A silence must last this long to end a speech range. |
| `VadSpeechPadding` | 200 ms | Silero's own padding around each range. |

### Static state (one per process)

```csharp
// Once per process: the native library loads once, the GPU is picked once, the CUDA hint is given once.
private static readonly Lock RuntimeGate = new();
private static bool _runtimeConfigured;
private static int? _autoGpuDevice;
private static bool _cudaHintShown;
```

The native `whisper.dll` can be loaded only **once per process**: after that, the choice of runtime (CUDA,
Vulkan, CPU) is fixed until Earshot restarts. So the runtime configuration, the automatically chosen GPU and
the "you could install CUDA" hint live in `static` fields guarded by one `Lock` (the .NET 9+ `System.Threading.Lock`
type, used with the `lock` statement).

### Instance fields

| Field | Meaning |
|---|---|
| `_model` (`ModelOptions`) | `Model.*` settings: name/path, runtimes, GPU, threads, VAD on/off. |
| `_transcription` (`TranscriptionOptions`) | `Transcription.*` settings: language, prompt, vocabulary, beam size, hallucination filter. |
| `_factory` (`WhisperFactory?`) | The loaded Whisper model. `null` until `EnsureLoaded`. |
| `_vadFactory` (`WhisperVadFactory?`) | The loaded Silero model, created on first need. |
| `_vadUnavailable` | Set once Silero is missing or failed to load, so the warning is logged only once and the energy detector is used from then on. |
| `LoadedRuntime` | Set by `EnsureLoaded` from `RuntimeOptions.LoadedLibrary`. |
| `ModelPath` | `ModelCatalog.ResolvePath(_model)`. |

### `TranscribeTrackAsync` (the entry point)

```csharp
public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = useCache ? ChunkCache.Load(wavPath, CacheKey()) : null;
    try
    {
        var regions = DetectSpeech(reader, cache);
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress, cancellationToken);
        Log.Info($"Track '{Path.GetFileName(wavPath)}': {reader.Duration:hh\\:mm\\:ss} audio, {regions.Count} speech chunk(s)" +
                 (reused > 0 ? $", {reused} already transcribed while recording." : "."));
        return segments;
    }
    finally
    {
        cache?.Save();
    }
}
```

Line by line:

1. `EnsureLoaded()` loads the model (once per instance). It throws `FileNotFoundException` when the model
   file is missing, with the command to fix it.
2. `PcmTrackReader.OpenWhisperTrack` opens the WAV and **throws unless it is 16 kHz** 16-bit mono. Whisper
   only accepts 16 kHz; `earshot transcribe` converts other files first (`WavFile.ConvertToWhisperFormat`).
3. The cache is loaded only when asked (`SessionTranscriber` always asks; `earshot transcribe` never does).
   `CacheKey()` is a hash of every setting that changes the text: a cache made with other settings comes back
   empty.
4. `DetectSpeech` → the list of chunks (`TimeRange`s).
5. `TranscribeRegionsAsync` → the segments, and how many chunks came from the cache.
6. The log line says how many chunks were reused: the visible proof that live transcription worked.
7. `finally { cache?.Save(); }`: even on cancellation or error, the chunks done so far are written. A
   meeting interrupted at shutdown resumes without redoing them.

The two-argument overload without `useCache` calls this one with `useCache: false`.

### `PretranscribeAsync` (while recording)

```csharp
public async Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) =>
    (await PretranscribeAsync(wavPath, "", PcmTrackReader.LiveMargin, cancellationToken)).Covered;

public async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = ChunkCache.Load(wavPath, CacheKey());
    try
    {
        var stable = reader.Duration - margin;
        var regions = DetectSpeech(reader, cache).Where(r => r.End <= stable).ToList();
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress: null, cancellationToken);
        // ... Log.Debug of new chunks
        return new LiveTrackPass(stable > TimeSpan.Zero ? stable : TimeSpan.Zero, segments);
    }
    finally
    {
        cache.Save();
    }
}
```

- The track is **still being written** by the recorder. `PcmTrackReader` opens it with
  `FileShare.ReadWrite | FileShare.Delete` and reads only up to what the last WAV header update covers.
- `stable = Duration − margin`, by default `LiveMargin` (30 s). Chunks that end in the last 30 seconds are
  left alone: the person may still be talking, and more audio could make the chunk end elsewhere. The comment
  on `LiveMargin` says it is *"longer than the gap, padding and chunk length that decide where a transcription
  chunk ends"* (1 s + 0.25 s + 28 s < 30 s).
- With task detection on (`TaskDetection.FastMargin`), the margin is 3 s, so speech is transcribed as soon as
  it ended with a short pause. A chunk cut differently there does not match at the end (see
  [`ChunkCache`](#chunkcache)) and is transcribed again: the final transcript is the same.
- The cache stores text without speaker labels. The two-argument overload passes `""`; `LiveTranscription`
  passes "Me" / "Others" when a companion reads the lines. The final pass labels them in any case.
- The result: `Covered` (how far the track is done) feeds `LiveTranscription.Covered`; `Segments` (every
  segment transcribed so far, reused from the cache or new) feed task detection's live transcript.

Measured in commit `8679dc9`: *"on a copy of a 22-minute meeting, 389 segments were identical, and the final
pass took 6 s instead of 138 s."*

### `CacheKey` (what makes a cached chunk valid)

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    Path.GetFileName(ModelPath),
    new FileInfo(ModelPath).Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.Language.ToLowerInvariant(),
    BuildPrompt(_transcription),
    _transcription.BeamSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.FilterHallucinations ? "filter" : "raw",
    _model.UseVad && File.Exists(ModelCatalog.VadPath(_model)) ? "silero" : "energy");
```

`CacheKey.For` joins the strings with the unit separator `\u001f`, hashes them with SHA-256 and keeps 16 hex
characters. Anything that can change the text is in it: the model (name **and size**, so a re-downloaded or
replaced file counts as different), the language, the full prompt (initial prompt + vocabulary), the beam size,
the hallucination filter and the kind of VAD. **Not** in it: the runtime and GPU. The text is expected to be the
same on CUDA, Vulkan or CPU; small numeric differences between them are accepted.

> ⚠️ **Watch out.** Adding a new setting that changes Whisper's output (say, a temperature) without adding it
> to `CacheKey()` would make Earshot reuse chunks made with the old value.

### `TranscribeRegionsAsync` (chunk by chunk)

```csharp
var segments = new List<TranscriptSegment>();
var reused = 0;
WhisperProcessor? processor = null;
try
{
    for (var i = 0; i < regions.Count; i++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var region = regions[i];
        if (cache?.Chunk(region, speaker) is { } cached)
        {
            segments.AddRange(cached);
            reused++;
            progress?.Report((i + 1d) / regions.Count);
            continue;
        }

        processor ??= BuildProcessor();
        var samples = reader.Read(region.Start, region.Duration);

        var minSamples = (int)(MinChunk.TotalSeconds * reader.SampleRate);
        if (samples.Length < minSamples)
        {
            Array.Resize(ref samples, minSamples); // whisper.cpp ignores inputs shorter than ~1 s
        }

        var chunk = new List<TranscriptSegment>();
        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
        {
            var text = segment.Text.Trim();
            if (_transcription.FilterHallucinations && HallucinationFilter.IsHallucination(text))
            {
                continue;
            }

            var segmentEnd = region.Start + segment.End;
            chunk.Add(new TranscriptSegment(region.Start + segment.Start, segmentEnd > region.End ? region.End : segmentEnd, speaker, text, segment.Language));
        }

        segments.AddRange(chunk);
        cache?.SetChunk(region, chunk);
        progress?.Report((i + 1d) / regions.Count);
    }
}
finally
{
    if (processor is not null)
    {
        await processor.DisposeAsync();
    }
}
```

Line by line:

- `ThrowIfCancellationRequested()` at each chunk: cancelling (shutdown, meeting discarded) stops between
  chunks. Inside a chunk, the token is also passed to `ProcessAsync`.
- **Cache hit:** `cache.Chunk(region, speaker)` returns segments only if a chunk with **exactly** the same
  start and end (in ticks) was saved. The segments come back labelled with the current `speaker`.
- `processor ??= BuildProcessor()`: the `WhisperProcessor` (the decoding settings + whisper.cpp state) is built
  lazily. When every chunk comes from the cache, Whisper never runs at all.
- `reader.Read(region.Start, region.Duration)`: random access by time.
- **Short chunks:** `Array.Resize` extends the array with zeros (silence) to 1.2 s.
- `ProcessAsync` is an `IAsyncEnumerable<SegmentData>`: Whisper.net yields each segment as whisper.cpp
  finishes it. `segment.Start`/`End` are **relative to the chunk**, so `region.Start` is added.
- The end is **clamped** to the chunk's end: Whisper's timestamps can run past the real audio (for example
  into the zero padding).
- `segment.Language` is the language whisper.cpp used for this chunk (useful with `Language = "auto"`).
- Hallucinations are dropped **before** being cached, so the cache stores the filtered text (that is why
  `FilterHallucinations` is in the cache key).
- `cache?.SetChunk(region, chunk)` is called **even when `chunk` is empty**: "transcribed, nothing said" is
  remembered too, so a silent chunk is not retried.
- `finally`: the processor holds native memory and must be disposed (`DisposeAsync`).
- After the loop, `if (regions.Count == 0) progress?.Report(1);`: a silent track still reports 100%.

### `BuildProcessor` (decoding settings)

```csharp
var builder = _factory!.CreateBuilder();
builder = string.Equals(_transcription.Language, "auto", StringComparison.OrdinalIgnoreCase)
    ? builder.WithLanguageDetection()
    : builder.WithLanguage(_transcription.Language.ToLowerInvariant());
var prompt = BuildPrompt(_transcription);
if (prompt is not null)
{
    builder = builder.WithPrompt(prompt);
}

if (_transcription.BeamSize > 1)
{
    builder = builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(_transcription.BeamSize));
}

if (_model.Threads > 0)
{
    builder = builder.WithThreads(_model.Threads);
}

return builder.Build();
```

- **Language:** `"auto"` → Whisper detects the language (of each chunk, since each chunk is a separate call);
  otherwise the ISO code forces it. Forcing is more reliable when you know the language; auto handles
  meetings that switch languages.
- **Prompt:** the initial prompt + vocabulary (see `BuildPrompt`).
- **Beam size:** only set when > 1. With 1, Whisper.net keeps its default **greedy** strategy. Why greedy is the
  default: *"Beam search (`Transcription.BeamSize = 5`) was about 40% slower with no better text, and now and
  then it dropped a phrase"* (README, "Accuracy and speed"; commit `aab6fad`).
- **Threads:** only when set; 0 leaves Whisper.net's default.
- Everything else (temperature fallback, no-speech threshold...) stays at whisper.cpp's defaults.

### `DetectSpeech` (finding the chunks)

```csharp
var raw = new List<TimeRange>();
var windowSamples = (int)(VadWindow.TotalSeconds * reader.SampleRate);
WhisperVadProcessor? processor = null;
var vadTried = false;

try
{
    var index = 0;
    for (long start = 0; start < reader.SampleCount; start += windowSamples, index++)
    {
        // A complete window always gives the same speech: keep it, so a growing track is analysed once.
        var complete = start + windowSamples <= reader.SampleCount;
        if (complete && cache?.Window(index) is { } known)
        {
            raw.AddRange(known);
            continue;
        }

        if (!vadTried)
        {
            processor = CreateVadProcessor();
            vadTried = true;
        }

        var samples = reader.Read(start, windowSamples);
        var offset = TimeSpan.FromSeconds((double)start / reader.SampleRate);
        var found = new List<TimeRange>();
        if (processor is not null)
        {
            foreach (var vad in processor.DetectSpeech(samples))
            {
                found.Add(new TimeRange(offset + vad.Start, offset + vad.End));
            }
        }
        else
        {
            found.AddRange(EnergySpeechDetector.Detect(samples, reader.SampleRate, offset));
        }

        if (complete)
        {
            cache?.SetWindow(index, found);
        }

        raw.AddRange(found);
    }
}
finally
{
    processor?.Dispose();
}

// Pad before grouping so words cut at a window/VAD boundary are kept.
return SpeechRegions.Group(SpeechRegions.Pad(raw, Padding, reader.Duration), MaxGap, MaxChunk);
```

Line by line:

- The loop walks the track in **5-minute windows** (`windowSamples` = 4 800 000 samples at 16 kHz).
- `complete`: the window is fully recorded. Only complete windows are cached. The last, partial window of a
  growing track is analysed again on each pass (it has more audio each time).
- `vadTried`: the VAD processor is created at most once per call, and only if some window is not cached.
- `processor.DetectSpeech(samples)`: Silero returns ranges relative to the window; `offset` makes them
  absolute.
- No Silero → `EnergySpeechDetector.Detect`.
- At the end: **pad then group**. The padding (250 ms) makes ranges that touch a window boundary overlap, and
  `Group` merges them back into one chunk. Without padding first, a word split exactly at 5:00.000 could
  become two chunks of half a word.

**Worked example** (*illustrative* times). Silero finds `[10.0–14.0]`, `[14.6–20.0]`, `[45.0–46.0]`:

| Step | Ranges |
|---|---|
| raw | 10.0–14.0, 14.6–20.0, 45.0–46.0 |
| `Pad` 0.25 s | 9.75–14.25, 14.35–20.25, 44.75–46.25 |
| `Group` gap ≤ 1 s, length ≤ 28 s | **9.75–20.25** (gap 0.1 s, length 10.5 s), **44.75–46.25** (gap 24.5 s) |
| `TranscribeRegionsAsync` | chunk 2 is 1.5 s ≥ 1.2 s, not padded with zeros |

### `CreateVadProcessor`

```csharp
if (!_model.UseVad || _vadUnavailable)
{
    return null;
}

try
{
    if (_vadFactory is null)
    {
        var vadPath = ModelCatalog.VadPath(_model);
        if (!File.Exists(vadPath))
        {
            Log.Warning("Silero VAD model not found; using the energy-based detector. Run 'earshot models download' to fetch it.");
            _vadUnavailable = true;
            return null;
        }

        _vadFactory = WhisperVadFactory.FromPath(vadPath);
    }

    return _vadFactory.CreateBuilder()
        .WithThreshold(VadThreshold)
        .WithMinSpeechDuration(VadMinSpeech)
        .WithMinSilenceDuration(VadMinSilence)
        .WithSpeechPadding(VadSpeechPadding)
        .Build();
}
catch (Exception ex)
{
    Log.Error("Could not load the VAD model; using the energy-based detector.", ex);
    _vadUnavailable = true;
    return null;
}
```

- `Model.UseVad = false` → energy detector always.
- Missing file or load error → warning/error **once** (`_vadUnavailable`), energy detector from then on.
  Transcription never fails because of the VAD.
- Silero runs through whisper.cpp's own VAD support (`WhisperVadFactory`, model file `ggml-silero-v6.2.0.bin`),
  not through ONNX.

### `BuildPrompt` (initial prompt + vocabulary)

```csharp
public static string? BuildPrompt(TranscriptionOptions transcription)
{
    var words = transcription.Vocabulary.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var parts = new List<string>();
    if (!string.IsNullOrWhiteSpace(transcription.InitialPrompt))
    {
        parts.Add(transcription.InitialPrompt.Trim());
    }

    if (words.Count > 0)
    {
        parts.Add(string.Join(", ", words) + ".");
    }

    return parts.Count == 0 ? null : string.Join(" ", parts);
}
```

The prompt is text Whisper "has already heard" before the audio. It biases spelling toward the words in it.
The XML comment explains the order: *"Whisper keeps only the end of a long prompt, so the vocabulary goes
last."* Example from the test `Prompt_is_the_initial_prompt_then_the_vocabulary`:

- `InitialPrompt = "  Reunião sobre NFS-e.  "`, `Vocabulary = ["Braskem", " SEFIN ", "", "braskem", "Nota do Milhão"]`
- → `"Reunião sobre NFS-e. Braskem, SEFIN, Nota do Milhão."` (trimmed, empty dropped, `braskem` deduplicated
  case-insensitively, the first spelling kept).

It is `public static` because `VocabularyList.IsTooLong` and `earshot vocabulary` measure its length.

### `EnsureLoaded` (loading the model)

```csharp
if (_factory is not null)
{
    return;
}

var path = ModelPath;
if (!File.Exists(path))
{
    throw new FileNotFoundException($"Whisper model not found at '{path}'. Run 'earshot models download {_model.Name}'.", path);
}

ConfigureRuntime(_model);
int? chosen;
lock (RuntimeGate)
{
    chosen = _autoGpuDevice;
}

var device = _model.GpuDevice >= 0 ? _model.GpuDevice : chosen ?? 0;
_factory = WhisperFactory.FromPath(path, FactoryOptions(device));
LoadedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
device = ResolveGpuDevice(path, device);

var gpu = _model.UseGpu ? GpuDevices.Name(device) : null;
Log.Info(ModelLoadLog.Message(Path.GetFileName(path), LoadedRuntime, gpu));
SuggestCudaOnce();
```

1. Already loaded → nothing to do.
2. Model file missing → a clear error with the fix.
3. `ConfigureRuntime` (once per process): runtime order, CUDA preparation, log hook.
4. Which GPU to start on: the user's `Model.GpuDevice` if set (≥ 0); else the device chosen earlier in this
   process (`_autoGpuDevice`); else 0.
5. `WhisperFactory.FromPath` loads the model. **This is when whisper.cpp first loads `whisper.dll`** and
   prints its list of GPUs to the log, which `GpuDevices.Observe` reads (see `ConfigureRuntime`).
6. `RuntimeOptions.LoadedLibrary` says which runtime actually loaded.
7. `ResolveGpuDevice` may reload the model on a better GPU (below).
8. The log line `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
   is written by `ModelLoadLog.Message`; `earshot gpu` reads it back later.
9. `SuggestCudaOnce` may log the CUDA hint.

### `ResolveGpuDevice` (dedicated vs integrated GPU)

```csharp
private int ResolveGpuDevice(string path, int device)
{
    if (!_model.UseGpu || _model.GpuDevice >= 0)
    {
        return device;
    }

    int preferred;
    lock (RuntimeGate)
    {
        _autoGpuDevice ??= GpuDevices.PreferredIndex(GpuDevices.Snapshot()) ?? 0;
        preferred = _autoGpuDevice.Value;
    }

    if (preferred != device)
    {
        _factory!.Dispose();
        device = preferred;
        _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
    }

    return device;
}
```

**The problem.** Laptops often list the integrated GPU (Intel UHD, part of the CPU, sharing system memory)
as device 0 and the dedicated GPU (NVIDIA) as device 1. whisper.cpp uses device 0 by default. Measured in
commit `aab6fad`: *"an 8-minute meeting went from ~9 min on an Intel UHD to 71 s on the RTX 3070 with
Vulkan."*

**The solution.** Whisper.net has no API to list GPUs. But whisper.cpp **logs** them while loading the model.
So:

1. The first load happens on device 0 (we do not know the list yet).
2. During that load, `GpuDevices` collects the devices from the log.
3. `PreferredIndex`: if device 0 is integrated and a dedicated one exists, pick it.
4. If that differs from the device just loaded, **dispose and load again** on the right one. This costs one
   extra load, once per process: later instances start directly on `_autoGpuDevice`.

The user can bypass all this with `Model.GpuDevice` ≥ 0, or turn the GPU off with `Model.UseGpu = false`.

Why the reading and writing of `_autoGpuDevice` happen under `RuntimeGate`: commit `dd1a897` — *"Before, a
second model loading alongside the first could stay on device 0 (often the integrated GPU)."* With `??=` under
the lock, the first instance to get there decides, and any other instance that loaded on another device moves.

### `SuggestCudaOnce`

```csharp
if (!_model.UseGpu || LoadedRuntime == "Cuda" || !_model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase))
{
    return;
}

lock (RuntimeGate)
{
    if (_cudaHintShown || CudaRuntime.IsInstalled(_model) || !CudaRuntime.HasNvidiaDriver())
    {
        return;
    }

    _cudaHintShown = true;
}

Log.Info("NVIDIA GPU found: 'earshot gpu install' adds the CUDA runtime, about twice as fast as Vulkan.");
```

Shows the hint only when: the GPU is on, CUDA is not the loaded runtime, the user did not remove `Cuda` from
`Model.Runtimes`, CUDA is not installed, and an NVIDIA driver exists (`nvcuda.dll` loads). Once per process.

### `FactoryOptions`

```csharp
private WhisperFactoryOptions FactoryOptions(int device) => new()
{
    UseGpu = _model.UseGpu,
    GpuDevice = device,
    UseFlashAttention = _model.UseGpu && _model.FlashAttention,
};
```

Flash attention is a faster way to compute the attention layers on the GPU, with the same result ("faster, same
text", per the setting's doc comment). It only applies on the GPU.

### `ConfigureRuntime` (runtime order, once per process)

```csharp
lock (RuntimeGate)
{
    // The native library can only be loaded once per process.
    if (_runtimeConfigured)
    {
        return;
    }

    if (model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase) && CudaRuntime.Prepare(model))
    {
        RuntimeOptions.LibraryPath = CudaRuntime.LoaderPath(model);
    }

    var order = model.Runtimes
        .Select(r => Enum.TryParse<RuntimeLibrary>(r, ignoreCase: true, out var lib) ? lib : (RuntimeLibrary?)null)
        .OfType<RuntimeLibrary>()
        .Distinct()
        .ToList();
    if (!order.Contains(RuntimeLibrary.Cpu))
    {
        order.Add(RuntimeLibrary.Cpu);
    }

    RuntimeOptions.RuntimeLibraryOrder = order;

    // whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
    Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            GpuDevices.Observe(message);
            var name = level.ToString();
            var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
            Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
        }
    });
    _runtimeConfigured = true;
}
```

1. **CUDA preparation.** If `Cuda` is in the list and `earshot gpu install` put the runtime in the models
   folder, `CudaRuntime.Prepare` loads NVIDIA's DLLs and `RuntimeOptions.LibraryPath` points Whisper.net to that
   folder. Whisper.net then finds `runtimes/cuda/win-x64/whisper.dll` there.
2. **The order.** `Model.Runtimes` (default `["Cuda", "Vulkan", "Cpu"]`) becomes Whisper.net's
   `RuntimeLibraryOrder`. Unknown names are skipped (the validator already rejects them). **CPU is always added
   last**, so a machine without any GPU runtime still transcribes.
3. **The log hook.** Every native log message goes to `GpuDevices.Observe` (to learn the GPUs) and to Earshot's
   log: errors and warnings as warnings, the rest at Debug level. `EARSHOT_LOG_LEVEL=Debug` shows why a runtime
   was skipped (commit `aab6fad`).

Whisper.net then tries each runtime in order and keeps the first that loads. The release `earshot.exe` ships the
CPU and Vulkan runtimes (packages `Whisper.net.Runtime` and `Whisper.net.Runtime.Vulkan` in
[`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); the CUDA package is only included in
builds made with `-p:EarshotCuda=true`, because CUDA is too big to ship (see `CudaRuntime`).

```mermaid
sequenceDiagram
    participant T as WhisperTranscriber
    participant C as CudaRuntime
    participant W as Whisper.net loader
    participant G as GpuDevices
    T->>C: Prepare(model)
    C-->>T: true if installed and NVIDIA DLLs load
    T->>W: RuntimeLibraryOrder = Cuda, Vulkan, Cpu
    T->>W: WhisperFactory.FromPath(model, device 0)
    W->>W: try Cuda → fails? try Vulkan → ok
    W-->>G: log lines "ggml_vulkan: 0 = Intel... uma: 1"
    W-->>T: LoadedLibrary = Vulkan
    T->>G: PreferredIndex(Snapshot())
    G-->>T: 1 (dedicated)
    T->>W: dispose, FromPath(model, device 1)
    T->>T: Log "Loaded model ... on runtime Vulkan (NVIDIA ...)"
```

### `Dispose`

Disposes `_factory` and `_vadFactory` (both hold native memory: the model weights, on the GPU when one is used).
`SessionTranscriber` uses `using var transcriber = transcriberFactory();`, so the model is freed when the
meeting's transcription ends.

---

## `TimeRange` and `SpeechRegions`

File: [`SpeechRegions.cs`](../../../../src/Earshot.Core/Transcription/SpeechRegions.cs).

```csharp
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;
}
```

A `readonly record struct`: a small value type with value equality, so `[Range(1, 4), Range(10, 12.5)]` can be
compared with `Assert.Equal` in tests. Used by the VAD, the chunk cache and `VoiceTeacher`.

`SpeechRegions` is static and pure (no I/O), which makes it easy to test.

### `Group(ranges, maxGap, maxLength)`

```csharp
foreach (var range in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
{
    if (current is { } c && range.Start - c.End <= maxGap && range.End - c.Start <= maxLength)
    {
        current = new TimeRange(c.Start, range.End > c.End ? range.End : c.End);
        continue;
    }

    if (current is { } done)
    {
        result.Add(done);
    }

    current = range;
}
// ... add the last one
// A single VAD range can itself be longer than maxLength: split it.
return result.SelectMany(range => Split(range, maxLength)).ToList();
```

- Empty or inverted ranges are dropped; the rest are sorted by start.
- A range joins the current chunk when the gap is ≤ `maxGap` **and** the merged chunk would stay ≤ `maxLength`.
  Overlapping ranges give a negative gap, so they always merge (if short enough).
- `range.End > c.End ? range.End : c.End` handles a range contained in the current one.
- A single range longer than `maxLength` (someone talking for a minute without a 500 ms pause) is cut into
  pieces by `Split`: test `Splits_ranges_longer_than_max_length` turns 0–70 s into 0–30, 30–60, 60–70 with
  `maxLength` 30 s.

### `Pad(ranges, padding, duration)`

Adds `padding` on both sides, clamped to `[0, duration]`, and drops ranges that became empty.

| Method | Pure? | Purpose |
|---|---|---|
| `Group` | yes | merge close ranges, cap length |
| `Pad` | yes | widen ranges, clamp to the track |
| `Split` (private) | yes | cut a long range into `maxLength` pieces, the last shorter |

> ⚠️ **Watch out.** `Split` cuts at fixed times, possibly in the middle of a word. Whisper may then garble the
> word at the cut. It is rare (it needs 28 s without a 500 ms pause) and accepted.

---

## `EnergySpeechDetector`

File: [`EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs).

The fallback VAD: no model, just loudness. Used when Silero is missing or off, and by `VoiceTeacher` to find
the speech inside a transcript line ([Diarization](core-diarization.md#voiceproblem-voicelesson-and-voiceteacher)).

```csharp
public static IReadOnlyList<TimeRange> Detect(ReadOnlySpan<float> samples, int sampleRate, TimeSpan offset, float threshold = 0.01f)
{
    var frameSize = sampleRate * FrameMilliseconds / 1000;   // 30 ms → 480 samples at 16 kHz
    // ...
    for (var frame = 0; frame < frames; frame++)
    {
        var slice = samples.Slice(frame * frameSize, frameSize);
        var sum = 0d;
        foreach (var sample in slice)
        {
            sum += sample * sample;
        }

        var rms = Math.Sqrt(sum / frameSize);
        if (rms >= threshold)
        {
            speechStartFrame ??= frame;
        }
        else if (speechStartFrame is { } startFrame)
        {
            ranges.Add(ToRange(startFrame, frame, frameSize, sampleRate, offset));
            speechStartFrame = null;
        }
    }
    // a range still open at the end is closed at the last frame
}
```

- Splits the samples into 30 ms frames (480 samples at 16 kHz).
- Computes the **RMS** (root mean square) of each frame: the "average loudness". Samples are floats in
  [−1, 1]; `0.01` is about −40 dBFS (20·log10(0.01)). See [RMS and decibels](../08-concepts/rms-and-decibels.md).
- A run of loud frames is one range. Trailing samples that do not fill a whole frame are ignored.
- *"Conservative: it prefers keeping a bit of silence over dropping speech"* (doc comment). Any noise above
  −40 dBFS counts as speech, so Whisper gets more audio than with Silero, and more chances to hallucinate.
  That is one reason `HallucinationFilter` exists.

Test `Detects_a_loud_region_with_offset` checks a loud second at 301–302 s (with a 300 s offset) is found
within one frame of precision.

---

## `ChunkCache`

File: [`ChunkCache.cs`](../../../../src/Earshot.Core/Transcription/ChunkCache.cs).

**What it is:** the memory of what was already worked out for a track, saved next to it as
`me.wav.chunks.json` / `others.wav.chunks.json`. Two kinds of entries:

| Entry | Key | Value | Written when |
|---|---|---|---|
| Window | index of a **complete** 5-minute VAD window | the raw speech ranges found in it | `DetectSpeech` analysed a complete window |
| Chunk | exact `Start` and `End` (ticks) | the segments (start, end, text, language), no speaker | a chunk was transcribed (even with no text) |

```csharp
public static ChunkCache Load(string wavPath, string key) => new(JsonCacheFile<CacheData>.Load(PathFor(wavPath), key, "transcription"));

public IReadOnlyList<TranscriptSegment>? Chunk(TimeRange range, string speaker) =>
    Data.Chunks.FirstOrDefault(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks) is { } chunk
        ? chunk.Segments.Select(s => new TranscriptSegment(TimeSpan.FromTicks(s.Start), TimeSpan.FromTicks(s.End), speaker, s.Text, s.Language)).ToList()
        : null;
```

### The reuse rules

1. **Same settings or nothing.** `JsonCacheFile.Load` compares the stored `Key` with the current
   `CacheKey()`. Different → the whole cache is treated as empty (and overwritten on the next save). An
   unreadable file (corrupt JSON) also counts as empty, with a warning.
2. **Exact chunk match.** A chunk is reused only if a chunk with the *same* start and end in ticks
   (1 tick = 100 ns) exists. Test: `Range(0.75, 4.3)` does not match a saved `Range(0.75, 4.25)`.
3. **Complete windows only.** A partial VAD window is never saved.
4. **Empty results count.** `Chunk` returns an empty list (not `null`) for a chunk transcribed with no text.
5. **Written only when changed.** `Save()` writes (atomically, through a temporary file) only when `SetWindow`
   or `SetChunk` was called since the last save. A failure to write only costs time later: it is logged, never
   thrown.

Why exact matching is safe: if the live pass and the final pass find the same speech, they produce the same
chunks and the text is identical. If anything differs (more audio changed where a chunk ends), the chunk simply
does not match and Whisper runs again. The README states the goal: *"reused only when it matches exactly, so the
transcript is the same as one made after the meeting."*

The file format is fixed by a test (`The_file_keeps_its_format_and_is_written_only_when_something_changed`):

```json
{"Key":"k","Windows":[{"Index":0,"Ranges":[[10000000,40000000]]}],"Chunks":[{"Start":10000000,"End":40000000,"Segments":[{"Start":10000000,"End":20000000,"Text":"Oi.","Language":"pt"}]}]}
```

| Member | Purpose |
|---|---|
| `PathFor(wav)` | `wav + ".chunks.json"` |
| `ChunkCount` | number of chunks stored (tests) |
| `Window(index)` / `SetWindow(index, ranges)` | read / replace a window's ranges |
| `Chunk(range, speaker)` / `SetChunk(range, segments)` | read / replace a chunk's segments |
| `Save()` | write if changed |
| `CacheData`, `CachedWindow`, `CachedChunk`, `CachedSegment` | private JSON shapes (ticks as `long`) |

---

## `TranscriptSegment`, `TranscriptLanguage`, `TranscriptMerger`

File: [`TranscriptSegment.cs`](../../../../src/Earshot.Core/Transcription/TranscriptSegment.cs).

### `TranscriptSegment`

```csharp
public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Speaker, string Text, string? Language = null);
```

One line of a transcript before formatting. Immutable: the pipeline changes speakers with `segment with { Speaker = ... }`.
`Language` is the ISO code Whisper used for that segment.

### `TranscriptLanguage.Resolve`

With `Language = "auto"` the transcript header would say `language: auto`, which says nothing. Since commit
`1473a1c` it says the language **most of the text** was written in:

```csharp
return segments
    .Where(s => !string.IsNullOrWhiteSpace(s.Language))
    .GroupBy(s => s.Language!.Trim().ToLowerInvariant())
    .OrderByDescending(g => g.Sum(s => s.Text.Length))
    .Select(g => g.Key)
    .FirstOrDefault() ?? configured;
```

Weighted by characters, not by segment count, so many "Ok." in English do not outvote long Portuguese sentences
(test `Auto_reports_the_language_most_of_the_text_is_in`). A configured language always wins.

### `TranscriptMerger.Merge(segments, joinGap)`

```csharp
foreach (var segment in segments.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Start).ThenBy(s => s.Speaker, StringComparer.Ordinal))
{
    var text = segment.Text.Trim();
    if (result.Count > 0 && result[^1] is var last && last.Speaker == segment.Speaker && segment.Start - last.End <= joinGap)
    {
        result[^1] = last with { End = segment.End > last.End ? segment.End : last.End, Text = $"{last.Text} {text}" };
        continue;
    }

    result.Add(segment with { Text = text });
}
```

Interleaves both tracks by start time (ties broken by speaker name, so the order is deterministic) and joins
consecutive segments of the same speaker less than `joinGap` apart (2 s in `SessionTranscriber` and
`TranscribeCommand`) into one paragraph. Blank segments are dropped.

---

## `HallucinationFilter`

File: [`HallucinationFilter.cs`](../../../../src/Earshot.Core/Transcription/HallucinationFilter.cs).

Whisper was trained on internet video with subtitles. In silence or noise it sometimes "hears" the stock phrases
of that data: YouTube outros, subtitle credits. See [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md).

```csharp
// Only unambiguous signatures: short real utterances ("obrigado", "thank you", "tchau") are
// common at the end of meetings and must be kept.
private static readonly HashSet<string> KnownPhrases = new(StringComparer.Ordinal)
{
    // English
    "thank you for watching", "thanks for watching", "please subscribe", "subscribe to the channel",
    "like and subscribe", "music", "silence", "applause",
    // Portuguese
    "obrigado por assistir", "obrigada por assistir", "legendas pela comunidade amara org",
    "inscreva se no canal", "se inscreva no canal", "musica", "silencio", "aplausos",
    // Spanish
    "gracias por ver", "subtitulos realizados por la comunidad de amara org", "suscribete al canal",
};

private static readonly string[] KnownFragments = ["amara org", "legendas pela comunidade", "subtitulos realizados por"];

public static bool IsHallucination(string text)
{
    var normalized = Normalize(text);
    return normalized.Length == 0 ||
           KnownPhrases.Contains(normalized) ||
           KnownFragments.Any(fragment => normalized.Contains(fragment, StringComparison.Ordinal));
}
```

Three rules: a segment is dropped when (1) it has no letters or digits at all (`"..."`, `"  "`), (2) its whole
normalized text is a known phrase, or (3) it contains a subtitle-credit fragment anywhere. A known phrase
*inside* a longer real sentence is kept: only whole segments are matched.

### `Normalize`

```csharp
// Lowercase, strip accents and punctuation, collapse whitespace.
var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
// ... skip NonSpacingMark characters (the accents), keep letters and digits, turn every run of anything else into one space
```

`NormalizationForm.FormD` splits `"ç"` into `"c"` + a combining cedilla; dropping `NonSpacingMark` characters
removes the accents. Test: `"  Música, E... AÇÃO! "` → `"musica e acao"`. `"[Música]"` → `"musica"`, a known
phrase. `"Amara.org"` → `"amara org"`, a fragment. `EchoFilter` reuses `Normalize` (it is `internal`).

---

## `EchoFilter`

File: [`EchoFilter.cs`](../../../../src/Earshot.Core/Transcription/EchoFilter.cs).

Without headphones, the microphone picks up the other participants from the speakers. Then the same sentence
is in both tracks, and the transcript would show it twice: once as "Others", once as "Me".

```csharp
private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1.5);
private const double SimilarityThreshold = 0.6;

public static IReadOnlyList<TranscriptSegment> Remove(IReadOnlyList<TranscriptSegment> segments, string meLabel, string othersLabel)
{
    var others = segments.Where(s => s.Speaker == othersLabel).Select(s => (Segment: s, Words: Words(s.Text))).ToList();
    if (others.Count == 0)
    {
        return segments;
    }

    return segments.Where(segment =>
    {
        if (segment.Speaker != meLabel)
        {
            return true;
        }

        var words = Words(segment.Text);
        return !others.Any(other =>
            segment.Start <= other.Segment.End + Tolerance &&
            other.Segment.Start <= segment.End + Tolerance &&
            Similarity(words, other.Words) >= SimilarityThreshold);
    }).ToList();
}

internal static double Similarity(IReadOnlyCollection<string> me, IReadOnlyCollection<string> others)
{
    if (me.Count == 0)
    {
        return 0;
    }

    var set = others.ToHashSet(StringComparer.Ordinal);
    return (double)me.Count(set.Contains) / me.Count;
}
```

A "Me" segment is dropped when some "Others" segment:

1. **overlaps it in time**, with 1.5 s of tolerance on each side (`a.Start ≤ b.End + 1.5 s` and
   `b.Start ≤ a.End + 1.5 s`), and
2. **says (almost) the same words**: at least 60% of the "Me" words (normalized) appear in the "Others" segment.

Only "Me" segments are ever dropped: the loopback track ("Others") is the clean original.

**Worked example** (from the test `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

- Others (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro."
- Me (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro."
- Me has 15 words; 13 of them (all but `no`, `final`) are in the Others set → 13/15 ≈ 0.87 ≥ 0.6 → dropped.
- Me (10–12 s): "Perfeito, eu cuido disso." → no overlapping Others segment → kept.

The measure is asymmetric on purpose: it asks "is *my* line contained in theirs?", so an echo that only caught
part of a long sentence is still removed.

`SessionTranscriber` runs it only when `Transcription.RemoveEcho` is on (default), on the generic labels
(before diarization renames "Others").

> ⚠️ **Watch out.** A real, short "Me" reply that repeats the other person at the same moment ("Sim." while they
> say "Sim.") matches 100% and is dropped too. It is a trade-off for removing echo.

---

## `VocabularyList`

File: [`VocabularyList.cs`](../../../../src/Earshot.Core/Transcription/VocabularyList.cs).

Edits `Transcription.Vocabulary`: words Whisper should spell exactly as written (client names, systems,
acronyms). The CLI (`earshot vocabulary add/remove`) and the app use it.

```csharp
/// Whisper reads at most 224 prompt tokens and keeps the end of a longer prompt. Portuguese and English text
/// averages roughly 3 characters per token, so past this many characters the first words start to be ignored.
public const int PromptBudgetCharacters = 600;
```

**The budget.** Whisper's text decoder has a context of 448 tokens and accepts at most half of it (224) as prompt.
A token is a piece of a word. Earshot does not run a tokenizer to count tokens; it estimates ~3 characters per
token, hence 600 characters. `IsTooLong` compares the full prompt (`BuildPrompt`, so the initial prompt counts
too) with this budget.

| Method | What it does |
|---|---|
| `Parse(arguments)` | Each argument is one term; commas split several in one argument; inner whitespace collapsed; empty dropped. `["Braskem, SEFIN", "  Nota   do Milhão ", ",", "NFS-e"]` → `["Braskem", "SEFIN", "Nota do Milhão", "NFS-e"]`. |
| `Add(transcription, terms)` | Adds new terms (case-insensitive check). An existing term spelled differently is **respelled** to the new spelling. Returns what changed. |
| `Remove(transcription, terms)` | Removes case-insensitively; returns the stored spellings removed. |
| `IsTooLong(transcription)` | `BuildPrompt(...).Length > 600`. |

The vocabulary takes effect "from the next meeting, with no restart" (README): each `WhisperTranscriber` reads
`options.Transcription` when created, and `LiveConfig` swaps the `Transcription` section when the config file
changes ([Configuration](core-configuration.md)).

---

## `ModelInfo` and `ModelCatalog`

File: [`ModelCatalog.cs`](../../../../src/Earshot.Core/Transcription/ModelCatalog.cs).

```csharp
public sealed record ModelInfo(string Name, string FileName, string Size, string Description)
{
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName}");
}
```

The catalog lists the official whisper.cpp ggml models from Hugging Face:

| Name | File | Size | Description (from the code) |
|---|---|---|---|
| `large-v3-q5_0` (**default**) | `ggml-large-v3-q5_0.bin` | 1.1 GB | Best accuracy, quantized. Recommended with a GPU. |
| `large-v3-turbo-q5_0` | `ggml-large-v3-turbo-q5_0.bin` | 574 MB | Near large-v3 accuracy, much faster. Good for CPU-only machines. |
| `large-v3-turbo` | `ggml-large-v3-turbo.bin` | 1.6 GB | Turbo, not quantized. |
| `large-v3` | `ggml-large-v3.bin` | 3.1 GB | Best accuracy, not quantized (needs lots of memory). |
| `medium-q5_0` | `ggml-medium-q5_0.bin` | 539 MB | Medium model, quantized. |
| `medium` | `ggml-medium.bin` | 1.5 GB | Medium model. |
| `small-q5_1` | `ggml-small-q5_1.bin` | 190 MB | Small and fast, lower accuracy. |
| `small` | `ggml-small.bin` | 488 MB | Small model. |
| `base-q5_1` | `ggml-base-q5_1.bin` | 60 MB | Very fast, for testing. |
| `base` | `ggml-base.bin` | 148 MB | Very fast, for testing. |
| `tiny` | `ggml-tiny.bin` | 78 MB | Fastest, lowest accuracy. |

"q5_0" / "q5_1" mean **quantized** to about 5 bits per weight: see [Model quantization](../08-concepts/model-quantization.md).
The README reports the unquantized `large-v3` *"wrote almost the same text as `large-v3-q5_0`, more slowly."*

It also names the other model files:

| Constant | File | Source |
|---|---|---|
| `VadFileName` | `ggml-silero-v6.2.0.bin` | fetched by Whisper.net's `WhisperGgmlDownloader` |
| `SegmentationFileName` | `pyannote-segmentation-3-0.onnx` | `huggingface.co/csukuangfj/sherpa-onnx-pyannote-segmentation-3-0` (MIT) |
| `SpeakerEmbeddingFileName` | `wespeaker_en_voxceleb_resnet34.onnx` | sherpa-onnx GitHub release (CC BY 4.0) |

| Method | What it returns |
|---|---|
| `Find(name)` | The model by catalog name **or** file name, case-insensitive. |
| `Directory(options)` | `Model.Directory` (environment variables expanded, made absolute) or `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`, which follows `EARSHOT_HOME`). |
| `ResolvePath(options)` | `Model.Path` if set (a custom model anywhere) else the catalog file in the folder. An unknown name becomes `ggml-<name>.bin`, so a fine-tuned model dropped in the folder works. |
| `FilePath`, `VadPath`, `SegmentationPath`, `SpeakerEmbeddingPath` | Files in the models folder. |
| `DiarizationModelsPresent(options)` | Both ONNX files exist. |
| `IsModelFile(fileName)` | Every file Earshot downloads into the folder (including the details models via `DetailsCatalog`, and any `ggml-*.bin`). Used by `ModelMover`. `*.partial` files are **not** model files. |

---

## `ModelDownloader`

File: [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs).

| Method | Source | Safety |
|---|---|---|
| `DownloadAsync(model, destination, progress, ct)` | `ModelInfo.DownloadUri` | Streams to `destination.partial` via `HashedDownload.ToStreamAsync`, continuing what is already there; checks the byte count against `Content-Length`; then `File.Move` into place. |
| `DownloadDiarizationModelsAsync(model, ct, progress)` | `SegmentationUri`, `SpeakerEmbeddingUri` | Skips files already present; each one as above. |
| `DownloadVadAsync(destination, ct)` | `WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0)` | `.partial` then move, always from the beginning. |

**An interrupted download continues.** The `.partial` file stays on disk. The next attempt opens it, steps back
1 MB (`ResumeOverlap`: a power cut can leave the end unwritten) and asks for the rest with `Range: bytes=<start>-`.
A server that answers with the whole file (no `206 Partial Content`, or another starting point) makes it start over,
and so does `416`, which means the file on disk is larger than the real one. A connection that drops, or goes
silent for 60 seconds, or a file that ends short is a `DownloadInterruptedException`: "trying again is enough".

**Two Earshots share one download.** The app and the recorder can need the same model at once. Whoever opens the
`.partial` (for itself alone: `FileShare.Read | FileShare.Delete`) downloads; the other gets a sharing violation,
logs "... is already being downloaded: waiting for it" and looks again every 500 ms, showing the first one's progress
by the size of the file. When the model appears it returns; when the first one gave up, it takes over and continues.
The finished file is renamed while still open, so nobody can take it in between.

The `.partial` pattern means a cancelled or failed download never leaves a truncated file under the real name
(which would then "exist" and fail to load). `ModelCatalog.IsModelFile` ignores `.partial` files, and the test
`Move_transfers_models_and_leaves_everything_else` checks `ggml-tiny.bin.partial` is left alone by a move.

> ⚠️ **Watch out.** Unlike `CudaRuntime`, these downloads are **not** checked against pinned SHA-256 hashes:
> `DownloadAsync` computes the hash (`HashedDownload` always does) but ignores it, and the VAD download does not
> even check the size. They rely on HTTPS and the source. See the findings in
> [Points of attention](../06-security-and-privacy/02-points-of-attention.md).

---

## `ModelRecommendation`

File: [`ModelRecommendation.cs`](../../../../src/Earshot.Core/Transcription/ModelRecommendation.cs).

The app's first run does not ask which model to use: `ForThisComputer()` answers. With a graphics card that has at
least 3.5 GB of its own memory ("a 4 GB card reports a little less than 4 GB") it is `large-v3-q5_0`, the most
accurate; otherwise `large-v3-turbo-q5_0`, almost as accurate and several times faster. The memory is read from the
registry, where each display driver writes it (`HardwareInformation.qwMemorySize`, the largest card counts); when it
cannot be read, the faster model is the safe choice. `HasStrongGraphics()` is the same question for the summaries'
model.

---

## `RequiredModel` and `ModelRequirements`

File: [`ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs). Commit `a224991`:
*"one rule for which models a configuration still needs"*, shared by the app's banner and the command line.

```csharp
public enum RequiredModel { Whisper, Vad, Diarization, Details }   // in download order
```

```csharp
public static IReadOnlyList<RequiredModel> Missing(EarshotOptions options)
{
    var missing = new List<RequiredModel>();
    if (options.Transcription.Enabled && IsMissing(options, RequiredModel.Whisper)) missing.Add(RequiredModel.Whisper);
    if (options.Transcription.Enabled && options.Model.UseVad && IsMissing(options, RequiredModel.Vad)) missing.Add(RequiredModel.Vad);
    if (UsesDiarization(options) && IsMissing(options, RequiredModel.Diarization)) missing.Add(RequiredModel.Diarization);
    if (options.Details.Generate && !options.Details.UsesApi && IsMissing(options, RequiredModel.Details)) missing.Add(RequiredModel.Details);
    return missing;
}
```

(Shortened to one line per `if`; the real code uses braces.)

| Rule | Why |
|---|---|
| Whisper and VAD only when `Transcription.Enabled` | "Record only" mode needs no model. |
| VAD only when `Model.UseVad` | Off means the energy detector. `IsMissing(..., Vad)` still says the truth, and `earshot models download` fetches it anyway (comment in `ModelsDownloadCommand`). |
| Diarization when `Diarization` **or** `DiarizeMicrophone` | `UsesDiarization`: speakers told apart on any track, even with transcription off. |
| Details model only when generated locally | An AI provider's API needs no download. |

---

## `MovedModel` and `ModelMover`

File: [`ModelMover.cs`](../../../../src/Earshot.Core/Transcription/ModelMover.cs). Used by `earshot models move <folder>`
and the app, to move ~1–3 GB of models to a bigger drive.

```csharp
public static IReadOnlyList<MovedModel> Move(string from, string to, Action<string>? onFile = null)
```

1. Same folder (compared by `EarshotPaths.SameFolder`, which ignores case and trailing separators) → nothing.
2. Creates the target; no source → nothing.
3. For each **model file** (`ModelCatalog.IsModelFile`): if the target already has a file of the same size,
   just delete the source; otherwise `CopySafely` then delete. Unrelated files and `.partial` downloads stay.
4. The CUDA runtime folder (`cuda/runtimes/cuda/win-x64/*`) moves along when installed.
5. The llama.cpp runtime folder (meeting details) moves along when present.
6. The source folder is deleted if it ended up empty.

```csharp
/// <summary>Copies to a temporary name first, so an interrupted move never leaves a truncated file.</summary>
private static void CopySafely(string file, string destination)
{
    var temp = destination + ".moving";
    File.Copy(file, temp, overwrite: true);
    File.Move(temp, destination, overwrite: true);
}
```

Copy-then-delete (not `File.Move`) because the folders are usually on different drives, where a move *is* a copy
anyway, and a copy interrupted half-way must not leave a broken model under the real name.

`MovedModel(string FileName, long Bytes)` is the report row the CLI prints.

---

## `GpuDevice` and `GpuDevices`

File: [`GpuDevices.cs`](../../../../src/Earshot.Core/Transcription/GpuDevices.cs).

```csharp
public sealed record GpuDevice(int Index, string Name, bool Integrated);
```

`GpuDevices` is a static, thread-safe registry of the GPUs whisper.cpp found, **read from its log** (*"Whisper.net
has no API for them"*). It understands two log formats:

```csharp
/// <summary>Vulkan backend: the device name ends at its vendor in parentheses, before "| uma:".</summary>
[GeneratedRegex(@"ggml_vulkan:\s*(\d+)\s*=\s*(.+?)\s*(?:\([^()]*\))?\s*\|\s*uma:\s*(\d)")]
private static partial Regex VulkanLine();

[GeneratedRegex(@"^\s*Device\s+(\d+):\s*([^,]+),\s*compute capability")]
private static partial Regex CudaLine();
```

- Vulkan: `ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | ...` → index 0, name
  `Intel(R) UHD Graphics`, integrated. **`uma`** = *unified memory architecture*: the GPU shares the system RAM,
  which is what integrated GPUs do. `uma: 0` = dedicated GPU with its own memory.
- CUDA: `  Device 0: NVIDIA GeForce RTX 3070 Laptop GPU, compute capability 8.6, VMM: yes` → dedicated (CUDA
  only lists NVIDIA GPUs).
- `[GeneratedRegex]` makes the compiler generate the regex code at build time (faster, and trimming-friendly).

| Method | What it does |
|---|---|
| `Observe(message)` | Parses every line of a log message; stores each device by index (under `Gate`). |
| `Parse(line)` | One line → `GpuDevice` or `null`. Public for tests. |
| `Snapshot()` | A copy of the devices, ordered by index (`SortedDictionary`). |
| `Name(index)` | The device's name, for the "Loaded model" log line. |
| `PreferredIndex(devices)` | `null` when there is no device or device 0 is already dedicated; otherwise the index of the first dedicated one, or `null` if all are integrated. |

---

## `CudaRuntime` and `Package`

File: [`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs).

**The problem.** whisper.cpp built for CUDA is about twice as fast as Vulkan on NVIDIA GPUs (README: an 8-minute
meeting took 71 s on Vulkan, 37 s on CUDA, RTX 3070 Laptop). But CUDA needs NVIDIA's CUDA runtime and cuBLAS
libraries, hundreds of MB, too big to ship inside `earshot.exe` for everyone.

**The solution.** `earshot gpu install` downloads three packages on demand into the models folder, each
pinned by SHA-256:

```csharp
public sealed record Package(string Name, Uri Uri, string Sha256, long Size, IReadOnlyList<string> Entries);
```

| Package | Size (bytes) | Files taken |
|---|---|---|
| whisper.cpp CUDA runtime (Whisper.net 1.9.1), NuGet `whisper.net.runtime.cuda.windows` | 142 586 522 | `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll`, `ggml-cuda-whisper.dll` |
| NVIDIA CUDA runtime 13.0 (`cuda_cudart ... 13.0.96`) | 2 873 447 | `cudart64_13.dll` |
| NVIDIA cuBLAS 13.1 (`libcublas ... 13.1.0.3`) | 403 672 823 | `cublas64_13.dll`, `cublasLt64_13.dll` |

Total 549 132 792 bytes ≈ 550 MB (`DownloadSize`), which matches the README's "about 550 MB".

The Whisper.net CUDA build **must match** the Whisper.net version Earshot is compiled with; a test
(`Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`) reads `Directory.Packages.props` and
fails if they drift apart.

### Layout

```
<models>\cuda\
└── runtimes\cuda\win-x64\
    ├── whisper.dll, ggml-*.dll        ← whisper.cpp built with CUDA
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← NVIDIA
```

| Member | Value |
|---|---|
| `Directory(model)` | `<models>\cuda` |
| `LibraryDirectory(dir)` | `<dir>\runtimes\cuda\win-x64`: where Whisper.net looks for the CUDA build |
| `LoaderPath(model)` | `<models>\cuda\whisper.dll` (a file that does not exist: *"only its folder matters, as the root of 'runtimes'"*) |
| `Files` | the 8 file names |
| `IsInstalled` | all 8 files exist |

### `HasNvidiaDriver`

Tries `NativeLibrary.TryLoad("nvcuda.dll")`: the CUDA driver library, installed with every NVIDIA display driver.
No CUDA Toolkit is needed.

### `Prepare`

```csharp
foreach (var library in NvidiaLibraries)      // ["cudart64_13.dll", "cublasLt64_13.dll", "cublas64_13.dll"]
{
    if (!NativeLibrary.TryLoad(Path.Combine(LibraryDirectory(directory), library), out _))
    {
        Log.Warning($"CUDA: could not load {library} (is the NVIDIA driver up to date?). Using the next runtime.");
        return false;
    }
}

return true;
```

Loads NVIDIA's libraries **by full path, in dependency order**. Once a DLL is loaded in a process, Windows finds it
again by name; so when whisper.cpp's CUDA build later asks for `cudart64_13.dll` by name, it gets this one, even
though the folder is not on `PATH`. If a library fails (old driver), it returns `false` and Whisper.net tries the
next runtime (Vulkan). See [P/Invoke](../08-concepts/p-invoke.md).

### `InstallAsync`

1. Fresh staging folder `<models>\cuda.partial`.
2. For each package: download to `download.zip` (`DownloadAsync` checks the SHA-256 and throws
   `InvalidDataException` on mismatch), extract only the listed entries, delete the zip.
3. Move the 8 files into `runtimes\cuda\win-x64`.
4. `finally`: delete the staging folder.

### `Remove`

Deletes `<models>\cuda`. *"Fails while a running Earshot has the runtime loaded"* (Windows locks loaded DLLs), so
`earshot gpu remove` first requires Earshot to be closed.

---

## `ModelLoadLog`

File: [`ModelLoadLog.cs`](../../../../src/Earshot.Core/Transcription/ModelLoadLog.cs). Commit `fcd216b`: *"the log
messages the dashboard and 'gpu status' read are written and recognized in one place"*.

| Member | What it does |
|---|---|
| `Message(modelFile, runtime, gpu)` | `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).` |
| `IsLoadLine(line)` | contains `"Loaded model"` |
| `Parse(line)` | regex `Loaded model '([^']+)' on runtime (.+)\.$` → (model, runtime with GPU) |

`earshot gpu` (`GpuStatusCommand.LastLoaded`) scans the newest log files for the last load line: the only way to
know, from another process, where the background recorder ran Whisper.

---

## What if...?

| Situation | What happens |
|---|---|
| The Whisper model file is missing | `EnsureLoaded` throws `FileNotFoundException` with `earshot models download <name>`. `SessionTranscriber` marks the session failed or pending for retry. `ModelRequirements.Missing` lets the app and CLI offer the download first. |
| The download of a model is cut (network, the window closed, the computer off) | The `.partial` stays; the next attempt continues 1 MB before its end. |
| The app and the recorder download the same model at once | One downloads, the other waits and shows the same progress; if the first gives up, the second takes over. |
| The Silero model is missing or broken | Warning once, energy detector used. More audio reaches Whisper; hallucination filter cleans up. |
| CUDA installed but the NVIDIA driver is too old | `Prepare` logs `CUDA: could not load ...` and returns false; Vulkan is used. |
| No GPU at all | CUDA and Vulkan fail to load; `Cpu` (always appended) loads. Slow but works. |
| A laptop lists the Intel GPU first | First load on device 0, then reload on the dedicated GPU, once per process. |
| `Model.Runtimes` changed while Earshot runs | The runtime is fixed for the process (`_runtimeConfigured`). The new order applies after a restart (`earshot gpu install` says so). |
| A track is not 16 kHz | `OpenWhisperTrack` throws `InvalidDataException("Expected 16000 Hz audio.")`. |
| A chunk is shorter than 1.2 s | Padded with silence. |
| Whisper writes a timestamp past the chunk end | Clamped to the chunk end. |
| The cache file is corrupt | Treated as empty with a warning; rewritten on next save. |
| Settings changed during a meeting (vocabulary added) | The live pass's cache key no longer matches; the final pass redoes those chunks with the new prompt. |
| Task detection is on (a live pass every 15 s, 3 s margin) | More live passes, each one cheap (the cache is reused). A chunk cut near the end of what was recorded may differ from the final one; it does not match and is transcribed again, so the transcript is the same. |
| Shutdown during transcription | Cancellation between chunks; `finally` saves the cache; the session goes back to pending and resumes. |
| Two models loading at the same time | `RuntimeGate` serializes runtime config and GPU choice; both end on the preferred GPU (commit `dd1a897`). |
| A meeting in two languages with `Language = "auto"` | Each chunk detects its own language; the header shows the language with the most characters. |
| The vocabulary is longer than ~600 characters | `earshot vocabulary` warns; Whisper only keeps the end of the prompt, so the first terms are ignored. |

## Settings that affect this module

All in `config.json`, classes `ModelOptions` and `TranscriptionOptions`
([`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)). `LiveConfig` swaps the
`Model` and `Transcription` sections live; each new `WhisperTranscriber` reads them, so they apply from the
next transcription. Exceptions noted below.

| Key | Default | Validation | Effect |
|---|---|---|---|
| `Model.Name` | `large-v3-q5_0` | `Name` or `Path` must be set | Catalog model to load. |
| `Model.Path` | empty | — | Explicit model file; wins over `Name`. |
| `Model.Directory` | empty (= `%LOCALAPPDATA%\Earshot\models`) | — | Models folder (`earshot models move`). |
| `Model.Runtimes` | `["Cuda", "Vulkan", "Cpu"]` | at least one; each in `Cuda, Cuda12, Vulkan, Cpu, CpuNoAvx` | Runtime order. **Fixed per process**: needs a restart in practice. |
| `Model.UseGpu` | `true` | — | GPU on/off (per model load). |
| `Model.GpuDevice` | `-1` (automatic) | ≥ −1 | Force a GPU index. Automatic prefers a dedicated GPU, chosen once per process. |
| `Model.FlashAttention` | `true` | — | Flash attention on the GPU. |
| `Model.Threads` | `0` (automatic) | ≥ 0 | CPU threads for Whisper. |
| `Model.UseVad` | `true` | — | Silero VAD vs energy detector. |
| `Transcription.Enabled` | `true` | — | Off = record only, no model needed. |
| `Transcription.Language` | `auto` | `auto` or 2–3 ASCII letters | Forced language or detection. |
| `Transcription.InitialPrompt` | empty | — | Text placed before the vocabulary in the prompt. |
| `Transcription.Vocabulary` | `[]` | — | Terms appended to the prompt. |
| `Transcription.BeamSize` | `1` | 1–10 | 1 = greedy; > 1 = beam search. |
| `Transcription.FilterHallucinations` | `true` | — | `HallucinationFilter` on/off. |
| `Transcription.WhileRecording` | `true` | — | Live transcription into `ChunkCache` every 2 minutes ([Pipeline](core-pipeline.md)). |
| `Transcription.RemoveEcho` | `true` | — | `EchoFilter` on/off. |

Environment: `EARSHOT_LOG_LEVEL=Debug` shows whisper.cpp's own messages (why a runtime was skipped);
`EARSHOT_HOME` relocates the models folder with all other data.

## Tests

In [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription):

| Test class (file) | Test | What it proves |
|---|---|---|
| `AccuracyAndGpuTests` | `Prompt_is_the_initial_prompt_then_the_vocabulary` | Prompt order, trimming, deduplication; `null` when empty. |
| | `Greedy_decoding_and_automatic_gpu_are_the_defaults` | `BeamSize` 1, empty vocabulary, `GpuDevice` −1, flash attention on. |
| | `Validates_beam_size_and_gpu_device` | Beam 1–10 and device ≥ −1 are accepted, others rejected. |
| | `Reads_gpus_from_the_whisper_log` | Vulkan and CUDA log lines parse; other lines give `null`. |
| | `Prefers_a_dedicated_gpu_when_an_integrated_one_is_listed_first` | `PreferredIndex` in four cases (iGPU first, dGPU first, two iGPUs, none). |
| | `Vocabulary_terms_are_added_once_and_removed_case_insensitively` | `Parse`, `Add` (respelling), `Remove`. |
| | `Warns_when_the_prompt_is_longer_than_whisper_reads` | 80 terms exceed the budget; 2 do not. |
| | `Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` | The NuGet CUDA package version equals `Directory.Packages.props`; hashes are 64 hex chars; HTTPS only; the 8 file names. |
| | `Cuda_runtime_lives_in_the_models_folder_where_whisper_net_looks` | Folder layout; `IsInstalled` needs all files; `Prepare` is false when not installed. |
| | `Moving_the_models_takes_the_cuda_runtime_along` | `ModelMover` moves the CUDA folder. |
| `ChunkCacheTests` | `Keeps_windows_and_chunks_for_the_same_settings` | Round trip; exact-bounds matching; empty chunk ≠ missing chunk. |
| | `Drops_everything_made_with_other_settings_or_unreadable` | Other key or corrupt file → empty. |
| | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | `CacheKey.For` is stable (`A58671AD14EE9862`), `null` = `""`, the separator prevents `"ab","c"` = `"a","bc"`. |
| | `The_file_keeps_its_format_and_is_written_only_when_something_changed` | Exact JSON; no write without change. |
| | `A_track_can_be_read_while_it_is_being_recorded` | `PcmTrackReader` sees a growing WAV. |
| `ModelDownloaderTests` | eight tests, over a real file server on localhost (`FakeFileServer`) | Saved with progress; a dropped download continues where it stopped; starts over when the server does not continue downloads or the file on disk is larger; a second download of the same file waits, and takes over when the first gives up; a server error is not saved as the model. |
| `ModelRecommendationTests` | `The_model_suits_the_graphics_card` (four amounts of memory) | From 3.5 GB on the accurate model, below it or unknown the fast one. |
| `ModelRequirementsTests` | six tests | Missing models for new setup, full setup, record-only, VAD off, all present, custom path. |
| `ModelStorageTests` | `Default_directory_is_under_local_app_data`, `Custom_directory_applies_to_every_model_and_expands_variables`, `Recognizes_model_files`, `Move_*`, `Moving_to_the_same_folder_does_nothing` | Folders, file recognition, safe moves (no `.moving` left, `.partial` untouched, same folder ignored). |
| `TranscriptionTests.cs` → `SpeechRegionsTests` | merge, max length, split, empty ranges, pad clamp | `Group` and `Pad`. |
| → `EnergySpeechDetectorTests` | silence, loud region with offset | Fallback VAD. |
| → `HallucinationFilterTests` | known phrases dropped, real short speech kept, normalization | `IsHallucination`, `Normalize`. |
| → `TranscriptMergerTests` | interleaving and joining; blank dropped | `Merge`. |
| → `EchoFilterTests` | echo dropped; same text at another time kept; overlapping different speech kept | `Remove`. |
| → `ModelCatalogTests` | lookup by name/file; explicit path wins; URLs on the official repo | `ModelCatalog`. |
| → `TranscriptLanguageTests` | configured wins; auto by characters; auto without detection stays auto | `Resolve`. |

Also: `tests/Earshot.Tests/Pipeline/RecordingEngineLiveTranscriptionTests.cs` covers when the live passes run,
and `RecordingEngineCompanionTests.cs` the faster pace task detection asks for
([Pipeline](core-pipeline.md)). No test loads a real Whisper model: the pipeline tests use fakes, so the suite
runs without GPU or downloads.

## Self-check

1. Why does `WhisperTranscriber` cut speech into chunks of at most 28 seconds?
   <details><summary>Answer</summary>Whisper processes audio in 30-second windows. A chunk of ≤ 28 s fits in one window with a margin, so each chunk is one Whisper call with no seeking inside it.</details>
2. A chunk saved during the meeting is 00:12:03.250–00:12:20.750. At the end, `DetectSpeech` produces 00:12:03.250–00:12:21.000. What happens?
   <details><summary>Answer</summary>No exact match, so the chunk is transcribed again by Whisper. Only chunks with exactly the same start and end (in ticks) are reused, which guarantees the same text as a transcription made after the meeting.</details>
3. Why can the runtime (CUDA/Vulkan/CPU) not change while Earshot is running?
   <details><summary>Answer</summary>The native whisper library can be loaded only once per process. `ConfigureRuntime` runs once (`_runtimeConfigured`) and sets `RuntimeLibraryOrder` before the first load.</details>
4. How does Earshot know which GPU is integrated, since Whisper.net has no API for that?
   <details><summary>Answer</summary>It reads whisper.cpp's log while the model loads (`GpuDevices.Observe`). Vulkan lines contain `uma: 1` for integrated GPUs (unified memory). If device 0 is integrated and a dedicated GPU exists, the model is reloaded on it.</details>
5. Why is `FilterHallucinations` part of the chunk cache key?
   <details><summary>Answer</summary>The filter runs before the chunk is saved, so the cache stores filtered text. A cache made with the filter off would contain the phrases; reusing it with the filter on (or vice versa) would give a different transcript.</details>
6. In the echo filter, why is the similarity "share of *my* words found in theirs" and not symmetric?
   <details><summary>Answer</summary>The microphone often catches only part of what came out of the speakers. Asking whether the "Me" line is contained in the "Others" line removes such partial echoes; a symmetric measure would be lowered by the words the microphone missed.</details>
7. Why does `VocabularyList` put the vocabulary at the end of the prompt, and why 600 characters?
   <details><summary>Answer</summary>Whisper keeps at most 224 prompt tokens and drops the beginning of a longer prompt, so the most important part (the vocabulary) goes last. At roughly 3 characters per token, 224 tokens are about 600 characters.</details>
8. What is the CUDA runtime download size, and where does Whisper.net find the CUDA build?
   <details><summary>Answer</summary>About 550 MB (549 132 792 bytes in three packages). It goes to `<models>\cuda\runtimes\cuda\win-x64`; `RuntimeOptions.LibraryPath` is set to `<models>\cuda\whisper.dll`, whose folder is the root Whisper.net probes for `runtimes\cuda\win-x64`.</details>

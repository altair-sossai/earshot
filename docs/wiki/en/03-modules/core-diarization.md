# Diarization (`Earshot.Core/Diarization`)

[← Transcription](core-transcription.md) · [Modules](README.md) · [Home](../README.md) · Next: [Pipeline →](core-pipeline.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

Folder: [`src/Earshot.Core/Diarization`](../../../../src/Earshot.Core/Diarization)

```
Diarization/
├── SpeakerDiarizer.cs     ← SpeakerTurn, ISpeakerDiarizer, SherpaSpeakerDiarizer: windows, sherpa-onnx, joining windows
├── SpeakerLinker.cs       ← LocalSpeaker + joins the windows' speakers by voice print (never two of one window)
├── DiarizationCache.cs    ← DiarizedWindow + others.wav.diarization.json: windows already diarized
├── SpeakerAssigner.cs     ← gives each transcript line the speaker that talked most during it; "Speaker N" labels
├── VoiceEmbedder.cs       ← IVoiceEmbedder + SherpaVoiceEmbedder: speech stretches → voice print
├── SpeakerRecognizer.cs   ← which stretches a print is taken from; matches speakers with known voices
├── VoiceLibrary.cs        ← KnownVoice + voices.json: the people Earshot recognizes (prints, never audio)
├── MeetingVoices.cs       ← others.wav.voices.json: each speaker's print in one meeting, by label
├── VoiceTeacher.cs        ← VoiceProblem, VoiceLesson + learns a voice from a transcript's speaker or a clip
└── SherpaThreads.cs       ← how many CPU threads the sherpa-onnx models use (fewer during a call)
```

**Pieces outside the folder that take part in diarization:**

| Piece | Where | Role |
|---|---|---|
| `SessionTranscriber.Diarize` / `DiarizeTrack` / `VoicePrints` / `RecognizeVoices` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | After Whisper: diarizes the chosen tracks, takes prints, names known voices, relabels lines, saves prints ([Pipeline](core-pipeline.md)) |
| `LiveTranscription.StartDiarizing` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Calls `Prediarize` after each live transcription pass |
| `ModelCatalog` / `ModelDownloader` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Paths and download of `pyannote-segmentation-3-0.onnx` and `wespeaker_en_voxceleb_resnet34.onnx` ([Transcription](core-transcription.md#modelinfo-and-modelcatalog)) |
| `EnergySpeechDetector`, `TimeRange` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Used by `VoiceTeacher` to find speech inside a line |
| `PcmTrackReader`, `WavFile.ConvertToWhisperFormat` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Reads tracks; converts a clip for `voices add --audio` |
| `JsonCacheFile`, `CacheKey`, `SafeFile` | [`Earshot.Core/`](../../../../src/Earshot.Core) | Cache file, settings hash, atomic writes ([Shared helpers](core-shared.md)) |
| `TranscriptionOptions` / `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Diarization`, `DiarizeMicrophone`, `Speakers`, `DiarizationWindowMinutes`, `DiarizationThreshold`, `VoiceThreshold`, `SpeakerLabelTemplate`, `MeLabel` |
| CLI | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`VoicesCommands.cs`](../../../../src/Earshot.Cli/Commands/VoicesCommands.cs) | `earshot transcribe --diarize/--speakers`, `earshot voices [add/remove]` |
| App | `src/Earshot.App/ViewModels/VoicesViewModel.cs` | The People page ([App pages](app-pages.md)) |
| Tests | [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization) | See [Tests](#tests) |
| NuGet | `org.k2fsa.sherpa.onnx` 2.0.3 | The native diarization and embedding engine |

## What it is for

Earshot always knows **you** from **everyone else**: your microphone and the computer's sound are separate
tracks. But the "Others" track mixes every remote participant. *Speaker diarization* answers "who spoke when"
inside that track, without knowing who the people are: it produces anonymous turns (speaker 0 from 3.0 s to
5.5 s, speaker 1 from 5.5 s to 8.0 s...). This module then:

1. **diarizes** a track with sherpa-onnx (pyannote segmentation + WeSpeaker embeddings + clustering), locally,
   on the CPU, in 10-minute **windows** that can be done while the meeting is still being recorded;
2. **joins the windows' speakers** into the meeting's speakers by comparing their voice prints;
3. **assigns** each transcript line to the speaker who talked most during it, and labels them "Speaker 1",
   "Speaker 2"... in order of first appearance;
4. **recognizes known people** by comparing each speaker's voice print with the voices the user taught, so a
   line says "Ana" instead of "Speaker 2";
5. **teaches** new voices, from a speaker of a past meeting or a recording of one person.

It is off by default (`Transcription.Diarization = false`).

> 📖 **From scratch:** [Speaker diarization](../02-fundamentals/04-speaker-diarization.md), then
> [Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md) and [Neural network inference](../08-concepts/neural-network-inference.md).

## The flow

```mermaid
flowchart TD
    A[others.wav] --> B["Windows of 10 min<br/>(last one shorter)"]
    B --> C{"window in<br/>DiarizationCache?"}
    C -- no --> D["sherpa-onnx<br/>segmentation + embeddings + clustering"]
    D --> E["turns (local speakers)<br/>+ voice print per speaker"]
    C -- yes --> E
    E --> F["SpeakerLinker<br/>join windows by voice"]
    F --> G[SpeakerTurn list for the track]
    G --> H["SpeakerRecognizer.Prints<br/>(≤ 60 s per speaker)"]
    H --> I["SpeakerRecognizer.Match<br/>vs VoiceLibrary ≥ 0.95"]
    G --> J["SpeakerAssigner<br/>largest overlap per line"]
    I --> J
    J --> K["lines labelled<br/>Ana / Speaker 1 / Speaker 2"]
    H --> L[MeetingVoices.Save<br/>others.wav.voices.json]
```

And over time, for a meeting being recorded:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant L as LiveTranscription
    participant W as Whisper (GPU)
    participant D as SherpaSpeakerDiarizer (CPU, background)
    R->>L: every 2 min: TryStartPass
    L->>W: PretranscribeAsync(me.wav, others.wav)
    L->>D: Prediarize(others.wav) (if not running)
    D->>D: diarize each complete 10-min window not cached yet
    D-->>L: Diarized = 10 min, 20 min...
    R->>L: meeting ends: StopAsync (does not wait for D)
    Note over D: a window in progress finishes on its own
    R->>R: SessionTranscriber: Diarize(others.wav)
    Note over R: reuses cached windows, diarizes only the last one
```

---

## `SpeakerTurn` and `ISpeakerDiarizer`

File: [`SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs).

```csharp
/// <summary>A stretch of audio attributed to one (anonymous) speaker.</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

public interface ISpeakerDiarizer : IDisposable
{
    IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken);

    TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken) => TimeSpan.Zero;
}
```

- `Speaker` is just a number. It means "the same voice as other turns with this number", nothing more.
- `Diarize` is **synchronous**: sherpa-onnx is a blocking native call. Callers run it on a worker thread
  (`Task.Run` in `TranscribeCommand`; `SessionTranscriber` already runs on the transcription worker).
- `Prediarize` (default: does nothing) diarizes ahead of time what is recorded of a growing track.
- Tests use `StubDiarizer` (`Support/Fakes.cs`) and `BlockingDiarizer` (`WindowedDiarizationTests.cs`).

---

## `SherpaSpeakerDiarizer`

**What it is:** the real diarizer, built on sherpa-onnx's `OfflineSpeakerDiarization`. All on the CPU
(`Provider = "cpu"`), fully local.

**Who creates it:**

| Creator | `useCache` | `background` | Why |
|---|---|---|---|
| `SessionTranscriber` (final pass) | `true` | `false` | Earshot's own recordings: reuse windows; full CPU after the meeting |
| `SessionTranscriber.CreateLiveDiarizer` (used by `LiveTranscription`) | `true` | `true` | Runs beside the call: fewer threads |
| `TranscribeCommand` (`earshot transcribe --diarize`) | `false` | `false` | Not Earshot's file: no cache next to it |

### Constants and fields

```csharp
/// <summary>A print for joining windows may come from this little speech (a print for recognizing a voice needs more).</summary>
private static readonly TimeSpan MinLinkSpeech = TimeSpan.FromSeconds(0.5);

/// <summary>The shortest turn a print for joining windows is taken from, when longer ones are too few.</summary>
private static readonly TimeSpan MinLinkTurn = TimeSpan.FromSeconds(0.2);

/// <summary>One diarization of a track at a time (the one while recording and the final one share its cache).</summary>
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
```

| Field | Meaning |
|---|---|
| `_model`, `_options` | `ModelOptions` (model paths) and `TranscriptionOptions` (diarization settings). |
| `_useCache` | Save windows next to the track (`DiarizationCache.Load`) or keep them in memory (`InMemory`). |
| `_threads` | `SherpaThreads.For(background)`. |
| `_window` | `WindowOf(options)`: 10 min by default; `TimeSpan.MaxValue` = whole track. |
| `_diarization` | The sherpa-onnx engine, created on first use, reused for every window. |
| `_embedder` | A `SherpaVoiceEmbedder` for the windows' prints, created on first use. |
| `_numClusters` | The cluster count `_diarization` is configured with (to know when to reconfigure). |

`Gates` is a **per-file lock**: the live diarizer (background) and the final one may touch the same track and
the same cache file. A `SemaphoreSlim(1, 1)` per full path makes them take turns.

### Static helpers

```csharp
public static TimeSpan WindowOf(TranscriptionOptions options) =>
    options.DiarizationWindowMinutes > 0 ? TimeSpan.FromMinutes(options.DiarizationWindowMinutes) : TimeSpan.MaxValue;

public static float LinkSimilarity(TranscriptionOptions options) => Math.Clamp(1.2f - options.DiarizationThreshold, 0.1f, 0.95f);

public static IReadOnlyList<(TimeSpan Start, TimeSpan End)> Windows(TimeSpan duration, TimeSpan window)
{
    var windows = new List<(TimeSpan, TimeSpan)>();
    for (var start = TimeSpan.Zero; start < duration; start = window == TimeSpan.MaxValue ? duration : start + window)
    {
        windows.Add((start, window != TimeSpan.MaxValue && start + window < duration ? start + window : duration));
    }

    return windows;
}
```

- `Windows(25 min, 10 min)` → `0–10, 10–20, 20–25` (test `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`).
  An empty track → no window. `TimeSpan.MaxValue` → one window, the whole track (careful code avoids adding to
  `MaxValue`, which would overflow).
- `LinkSimilarity`: the **clustering threshold** (sherpa-onnx, a distance: higher = fewer speakers) is turned into
  a **similarity** threshold for joining windows (higher = more speakers). Default `DiarizationThreshold` 0.5 →
  `1.2 − 0.5 = 0.7`. Raising the threshold to 0.8 lowers the link similarity to 0.4: fewer speakers *both* inside
  each window and between windows (test `The_link_threshold_follows_the_clustering_threshold`). The constant 1.2
  is a calibration choice, not derived from a formula (see the findings).

### `Diarize` (the main method)

```csharp
public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    gate.Wait(cancellationToken);
    try
    {
        TimeSpan duration;
        using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
        {
            duration = reader.Duration;
        }

        var windows = Windows(duration, _window);
        var link = windows.Count > 1;
        var cache = _useCache ? DiarizationCache.Load(wavPath, CacheKey()) : DiarizationCache.InMemory(CacheKey());
        var done = new List<DiarizedWindow>();
        var reused = 0;
        for (var i = 0; i < windows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (start, end) = windows[i];
            var window = cache.Window(start, end);
            if (window is null)
            {
                var index = i;
                var windowProgress = progress is null ? null : new InlineProgress<double>(p => progress.Report((index + p) / windows.Count));
                window = DiarizeWindow(wavPath, start, end, link, windowProgress);
                cache.SetWindow(window);
            }
            else
            {
                reused++;
                if (link && window.Prints is null)
                {
                    window = window with { Prints = Prints(wavPath, window.Turns) };
                    cache.SetWindow(window);
                }
            }

            done.Add(window);
            progress?.Report((double)(i + 1) / windows.Count);
        }

        cache.Save();
        var turns = link ? Join(done) : done.SelectMany(w => w.Turns).ToList();
        progress?.Report(1);
        Log.Info(/* "Diarization of 'others.wav': 3 speaker(s), 142 turn(s); 7 of 8 windows were already diarized ..." */);
        return turns;
    }
    finally
    {
        gate.Release();
    }
}
```

Line by line:

1. Cancel early; take the track's gate (waits if the live diarizer is in the middle of a window of this track).
2. Read the duration only (the reader is closed right away; each window reopens the file).
3. Cut into windows. `link` = more than one window: the windows' speakers must be joined, so each window needs
   **voice prints**.
4. Cache: on disk for Earshot's recordings, in memory otherwise.
5. For each window: cached → reuse it (and add prints if they are missing and needed); not cached → diarize it
   and store it. `InlineProgress` maps the window's 0–1 progress into the track's 0–1 progress.
6. Save the cache once (written only if something changed).
7. One window → its turns as they are. Several → `Join`.
8. The log line tells how many windows were reused: the proof that live diarization worked.
9. `finally`: release the gate.

### `Prediarize` (while recording)

```csharp
public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
{
    if (!_useCache || _window == TimeSpan.MaxValue)
    {
        return TimeSpan.Zero;
    }

    TimeSpan stable;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        stable = reader.Duration - PcmTrackReader.LiveMargin;
    }

    var covered = TimeSpan.Zero;
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
    {
        cancellationToken.ThrowIfCancellationRequested();
        gate.Wait(cancellationToken);
        try
        {
            var cache = DiarizationCache.Load(wavPath, CacheKey());
            if (cache.Window(start, start + _window) is null)
            {
                cache.SetWindow(DiarizeWindow(wavPath, start, start + _window, withPrints: true, null));
                cache.Save();
            }
        }
        finally
        {
            gate.Release();
        }

        covered = start + _window;
    }

    return covered;
}
```

- Nothing to do without a cache (nowhere to keep the result) or with whole-track diarization (`0` minutes).
- Only **complete** windows that end before `stable` (duration − 30 s) are diarized: a 10-minute window
  is final once those 10 minutes are recorded.
- The gate is taken **per window**, and the cache is **reloaded** each time: between two windows, the final
  diarization may have run and written the file.
- Windows are always diarized `withPrints: true`, since a track long enough to have a complete window plus
  30 s will have more than one window.
- Cancellation is checked between windows only. **A window in progress cannot be interrupted**: sherpa-onnx's
  native call has no cancel. `LiveTranscription.StopAsync` therefore does not wait for it; the final diarization
  waits on the gate and then reuses the window (commit `5ca507b`).

Why windows at all? Commit `5ca507b`: *"Diarization was the slowest step left after a meeting: the whole Others
track was diarized at the end, about 8 minutes for a 75-minute call."* With windows done during the meeting,
*"after the 75-minute call the transcript was ready 99 s after it ended (12 minutes in the log of the real
meeting)"*. Quality: *"The speakers agree with diarizing the whole track for 100%, 84% and 87% of the speech
[10, 23, 75-minute calls], about as much as a small change of settings does."* And: *"Faster embedding models and
more threads were tried and dropped: they gained less than 1.5x and split people apart."*

### `DiarizeWindow`

```csharp
private DiarizedWindow DiarizeWindow(string wavPath, TimeSpan start, TimeSpan end, bool withPrints, IProgress<double>? progress)
{
    float[] samples;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        samples = reader.Read(start, end - start);
    }

    var turns = new List<SpeakerTurn>();
    if (samples.Length > 0)
    {
        // A known number of speakers holds for the whole meeting, not for each of its windows.
        var diarization = Diarization(withPrints ? -1 : _options.Speakers > 0 ? _options.Speakers : -1);
        // Called from the native side after each chunk; returning 0 lets it continue.
        OfflineSpeakerDiarizationProgressCallback callback = (processed, total, _) =>
        {
            if (total > 0)
            {
                progress?.Report(Math.Clamp((double)processed / total, 0, 1));
            }

            return 0;
        };
        var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        turns.AddRange(segments.Select(s => new SpeakerTurn(start + TimeSpan.FromSeconds(s.Start), start + TimeSpan.FromSeconds(s.End), s.Speaker)));
    }

    return new DiarizedWindow(start, end, turns, withPrints ? Prints(wavPath, turns) : null);
}
```

- Reads the window's samples (10 min × 16 000 = 9.6 million floats, ~38 MB).
- **Number of clusters:** `-1` = "decide by threshold". When windows are joined (`withPrints`), each window is
  clustered automatically and `Transcription.Speakers` is applied only when joining: three people in the meeting
  may be only two in one window. With a single window, a known `Speakers` is passed straight to sherpa-onnx.
- **The callback.** sherpa-onnx calls back into .NET after each chunk it processes. The delegate is a managed
  object passed to native code; `GC.KeepAlive(callback)` keeps it alive until `ProcessWithCallback` returns, so the
  garbage collector cannot free it while native code still holds a pointer to it (see [P/Invoke](../08-concepts/p-invoke.md)).
  Returning `0` means "continue".
- sherpa-onnx returns segments in seconds relative to the window; `start` makes them absolute.
- Speaker numbers are **local to the window**: speaker 0 of window 1 and speaker 0 of window 2 may be different
  people.

### `Prints` (voice prints for joining)

```csharp
private Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns)
{
    var embedder = _embedder ??= new SherpaVoiceEmbedder(_model, _threads);
    return SpeakerRecognizer.Prints(turns, speaker =>
        embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn))
        ?? embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, MinLinkTurn), MinLinkSpeech));
}
```

For each speaker of the window, two attempts:

1. The **recognition-quality** print: up to 60 s from turns of ≥ 1 s, needing ≥ 3 s of speech in total.
2. If that gives `null` (someone who said little in this window), a **link-quality** print: turns of ≥ 0.2 s,
   needing only ≥ 0.5 s. A rough print is better than none: without a print a speaker can never be joined with
   anyone (commit `2e9b8ff`, *"prints with a fallback"*).

### `Join` (the windows' speakers become the meeting's)

```csharp
private List<SpeakerTurn> Join(IReadOnlyList<DiarizedWindow> windows)
{
    var locals = new List<LocalSpeaker>();
    var index = new Dictionary<(int Window, int Speaker), int>();
    for (var w = 0; w < windows.Count; w++)
    {
        foreach (var speaker in windows[w].Turns.Select(t => t.Speaker).Distinct().Order())
        {
            index[(w, speaker)] = locals.Count;
            locals.Add(new LocalSpeaker(w, windows[w].Prints?.GetValueOrDefault(speaker)));
        }
    }

    var global = SpeakerLinker.Link(locals, LinkSimilarity(_options), _options.Speakers);
    return windows
        .SelectMany((window, w) => window.Turns.Select(t => t with { Speaker = global[index[(w, t.Speaker)]] }))
        .OrderBy(t => t.Start)
        .ToList();
}
```

1. Flatten every (window, local speaker) into a list of `LocalSpeaker`, remembering each one's position.
2. `SpeakerLinker.Link` returns, for each local speaker, a meeting-wide number.
3. Rewrite every turn's speaker number and sort by time.

### `CacheKey`, `Diarization`, `Config`, `Dispose`

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    "diarization-1",
    _window.Ticks.ToString(CultureInfo.InvariantCulture),
    FileSize(ModelCatalog.SegmentationPath(_model)),
    FileSize(ModelCatalog.SpeakerEmbeddingPath(_model)),
    _options.DiarizationThreshold.ToString(CultureInfo.InvariantCulture),
    _options.Speakers.ToString(CultureInfo.InvariantCulture));
```

`"diarization-1"` is a format version: bumping it invalidates every old cache. The models are identified by
their file size (a different model = a different size, in practice).

```csharp
var config = new OfflineSpeakerDiarizationConfig();
config.Segmentation.Pyannote.Model = segmentation;
config.Segmentation.NumThreads = _threads;
config.Segmentation.Provider = "cpu";
config.Embedding.Model = embedding;
config.Embedding.NumThreads = _threads;
config.Embedding.Provider = "cpu";
config.Clustering.NumClusters = numClusters;
config.Clustering.Threshold = _options.DiarizationThreshold;
config.MinDurationOn = 0.3f;
config.MinDurationOff = 0.5f;
return config;
```

| Setting | Value | Meaning in sherpa-onnx |
|---|---|---|
| `Segmentation.Pyannote.Model` | `pyannote-segmentation-3-0.onnx` | Finds speech and speaker changes in 10-second windows |
| `Embedding.Model` | `wespeaker_en_voxceleb_resnet34.onnx` | Turns speech into a voice print |
| `Clustering.NumClusters` | `-1` or `Speakers` | `> 0` cuts the cluster tree into exactly that many speakers |
| `Clustering.Threshold` | `DiarizationThreshold` (0.5) | Otherwise, the tree is cut at this cosine distance |
| `MinDurationOn` | 0.3 s | Shorter speech segments are dropped |
| `MinDurationOff` | 0.5 s | Gaps shorter than this between two segments of one speaker are merged |
| `Provider` | `"cpu"` | No GPU for diarization |

`Config` throws `FileNotFoundException` when a model file is missing. `Diarization(numClusters)` creates the
engine once, and calls `SetConfig` only when the cluster count changes, so the ONNX models are not reloaded for
each window. `Dispose` frees the engine and the embedder (native memory).

---

## `LocalSpeaker` and `SpeakerLinker`

File: [`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs).

```csharp
/// <summary>A speaker found in one window of a track, with their voice print (null when they spoke too little for one).</summary>
public readonly record struct LocalSpeaker(int Window, float[]? Print);
```

`SpeakerLinker.Link` is a small **agglomerative clustering** with one constraint
(see [Clustering](../08-concepts/clustering.md)):

```csharp
public static int[] Link(IReadOnlyList<LocalSpeaker> speakers, float minSimilarity, int count = 0)
{
    var prints = speakers.Select(s => s.Print is null ? null : Normalize(s.Print)).ToList();
    var groups = Enumerable.Range(0, speakers.Count).Select(i => new List<int> { i }).ToList();
    while (count <= 0 || groups.Count > count)
    {
        var best = double.NegativeInfinity;
        (int A, int B)? pair = null;
        for (var a = 0; a < groups.Count; a++)
        {
            for (var b = a + 1; b < groups.Count; b++)
            {
                if (!CanJoin(groups[a], groups[b], speakers, prints))
                {
                    continue;
                }

                var similarity = groups[a].SelectMany(i => groups[b].Select(j => (double)Dot(prints[i]!, prints[j]!))).Average();
                if (similarity > best)
                {
                    best = similarity;
                    pair = (a, b);
                }
            }
        }

        if (pair is not { } join || (count <= 0 && best < minSimilarity))
        {
            break;
        }

        groups[join.A].AddRange(groups[join.B]);
        groups.RemoveAt(join.B);
    }

    // number the groups 0, 1, 2... in the order of their first member
}

private static bool CanJoin(List<int> a, List<int> b, IReadOnlyList<LocalSpeaker> speakers, List<float[]?> prints) =>
    a.All(i => prints[i] is not null) &&
    b.All(i => prints[i] is not null) &&
    !a.Any(i => b.Any(j => speakers[i].Window == speakers[j].Window));
```

Step by step:

1. **Normalize** each print to length 1. Then the dot product of two prints *is* their cosine similarity.
2. Start with every local speaker in its own group.
3. Repeat: among all pairs of groups that **may** be joined, find the most alike one. "Alike" = the **average**
   cosine over every pair of members (average linkage).
4. Stop when no pair may be joined, or (without a known count) when the best pair is below `minSimilarity`.
   With a known `count`, keep joining (whatever the similarity) until there are `count` groups.
5. Number the groups by their smallest member index (so by window order).

**May be joined** (`CanJoin`): every member has a print, and the two groups share **no window**. Two speakers
of the same window were already told apart by diarization, which saw them talk; the linker trusts that.

**Worked example** (from the test `Joins_the_same_voice_across_windows_and_keeps_different_voices_apart`):

| Local speaker | Window | Print |
|---|---|---|
| 0 | 0 | [1, 0, 0] |
| 1 | 0 | [0, 1, 0] |
| 2 | 1 | [0.05, 1, 0] |
| 3 | 1 | [1, 0.1, 0] |
| 4 | 2 | [0, 0, 1] |

- cos(1, 2) ≈ 0.999 → join {1, 2}. cos(0, 3) ≈ 0.995 → join {0, 3}.
- {0, 3} and {1, 2} share windows → cannot join. {4} vs the others: cosine ≈ 0 < 0.7 → stop.
- Result `[0, 1, 1, 0, 2]`: three people.

The cost is roughly cubic in the number of local speakers, which is small (*illustrative*: 8 windows × 4
speakers = 32).

---

## `DiarizedWindow` and `DiarizationCache`

File: [`DiarizationCache.cs`](../../../../src/Earshot.Core/Diarization/DiarizationCache.cs).

```csharp
public sealed record DiarizedWindow(TimeSpan Start, TimeSpan End, IReadOnlyList<SpeakerTurn> Turns, IReadOnlyDictionary<int, float[]>? Prints);
```

The cache of windows already diarized, saved as `others.wav.diarization.json` (or `me.wav.diarization.json`).
Same machinery as the transcription `ChunkCache` (commit `0077452`: *"the transcription and diarization caches
share one cache file class and one key"*):

| Rule | How |
|---|---|
| Same settings or nothing | `JsonCacheFile.Load` compares the stored key with `CacheKey()` |
| Exact window bounds | `Window(start, end)` matches start and end ticks exactly |
| Corrupt file = empty | warning, then overwritten |
| Written only on change, atomically | `Changed()` + `SafeFile.WriteAllTextAtomic` |
| Memory-only variant | `InMemory(key)` for `earshot transcribe` on files that are not Earshot's |

JSON shape: `{"Key":"...","Windows":[{"Start":ticks,"End":ticks,"Turns":[[start,end,speaker],...],"Prints":[{"Speaker":0,"Print":[...]}]}]}`.
Turns are stored as `long[3]` arrays to keep the file compact.

| Member | Purpose |
|---|---|
| `PathFor(wav)` | `wav + ".diarization.json"` |
| `Load(wav, key)` / `InMemory(key)` | Open |
| `Count` | Number of windows (tests) |
| `Window(start, end)` / `SetWindow(window)` | Read / replace |
| `Save()` | Write if changed; failures logged, not thrown |

---

## `SpeakerAssigner`

File: [`SpeakerAssigner.cs`](../../../../src/Earshot.Core/Diarization/SpeakerAssigner.cs).

Whisper's segments and diarization's turns are made separately, with different boundaries. `SpeakerAssigner`
gives each segment one speaker.

```csharp
private static int? BestSpeaker(TranscriptSegment segment, IReadOnlyList<SpeakerTurn> turns)
{
    var overlapBySpeaker = new Dictionary<int, double>();
    foreach (var turn in turns)
    {
        var overlap = Overlap(segment.Start, segment.End, turn.Start, turn.End);
        if (overlap > 0)
        {
            overlapBySpeaker[turn.Speaker] = overlapBySpeaker.GetValueOrDefault(turn.Speaker) + overlap;
        }
    }

    if (overlapBySpeaker.Count > 0)
    {
        return overlapBySpeaker.MaxBy(pair => pair.Value).Key;
    }

    // No overlap (segment boundaries are approximate): use the closest turn if it is near.
    var closest = turns.MinBy(turn => Distance(segment, turn));
    return Distance(segment, closest) <= NearbyTolerance ? closest.Speaker : null;
}
```

1. Sum, per speaker, the seconds their turns overlap the segment. The speaker with the most wins (a segment
   spanning two turns goes to the dominant one).
2. No overlap at all: take the closest turn if it is within `NearbyTolerance` (1 s).
3. Otherwise `null`: the segment keeps its generic label ("Others").

### `Labels` (numbering)

```csharp
var speakerOf = segments.Select(segment => BestSpeaker(segment, turns)).ToList();

// Number speakers in order of first appearance in the transcript.
var numbers = new Dictionary<int, int>();
foreach (var speaker in speakerOf.OfType<int>())
{
    if (names?.ContainsKey(speaker) != true && !numbers.ContainsKey(speaker))
    {
        numbers[speaker] = numbers.Count + 1;
    }
}

return speakerOf.OfType<int>().Distinct().ToDictionary(
    speaker => speaker,
    speaker => names is not null && names.TryGetValue(speaker, out var name) ? name : Label(labelTemplate, numbers[speaker]));
```

- Numbers follow **first appearance in the transcript**, not sherpa-onnx's internal numbers: the first
  remote person to talk is always "Speaker 1".
- Speakers recognized by voice get their name and **do not consume a number**: test
  `Named_speakers_leave_the_numbers_to_the_others` gives `["Ana", "Speaker 1", "Speaker 2"]`.
- Speakers that never win a segment get no label at all.

`Label(template, n)` replaces `{n}` (case-insensitive) in `Output.SpeakerLabelTemplate` (default
`"Speaker {n}"`; validation requires `{n}`); an empty template falls back to `"Speaker {n}"`.

`Assign` = `Labels` + replace each segment's speaker. With no turns it returns the **same list instance**
(test `Without_turns_nothing_changes` uses `Assert.Same`).

In `SessionTranscriber.DiarizeTrack`, the template for the **microphone** track of a meeting with other tracks
is `MeLabel + " / " + SpeakerLabelTemplate` → `"Me / Speaker 1"`: a person in the room with you, on your mic.

---

## `IVoiceEmbedder` and `SherpaVoiceEmbedder`

File: [`VoiceEmbedder.cs`](../../../../src/Earshot.Core/Diarization/VoiceEmbedder.cs).

```csharp
public interface IVoiceEmbedder : IDisposable
{
    float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns);
}
```

A **voice print** (speaker embedding) is a vector of numbers that describes how a voice sounds, made by a
neural network so that the same voice gives close vectors and different voices give distant ones
([Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md)).

```csharp
public sealed class SherpaVoiceEmbedder(ModelOptions model, int? threads = null) : IVoiceEmbedder
{
    public static readonly TimeSpan MinSpeech = TimeSpan.FromSeconds(3);

    public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns, TimeSpan minSpeech)
    {
        if (turns.Count == 0 || turns.Sum(t => (t.End - t.Start).TotalSeconds) < minSpeech.TotalSeconds)
        {
            return null;
        }

        using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);

        var extractor = _extractor ??= Create();
        using var stream = extractor.CreateStream();
        foreach (var turn in turns)
        {
            var samples = reader.Read(turn.Start, turn.End - turn.Start);
            if (samples.Length > 0)
            {
                stream.AcceptWaveform(reader.SampleRate, samples);
            }
        }

        stream.InputFinished();
        return extractor.IsReady(stream) ? extractor.Compute(stream) : null;
    }
}
```

- Less than `minSpeech` (3 s by default) in total → `null`: *"Less speech than this gives an unreliable print."*
- The turns' audio is fed, one after the other, into one stream: the print describes all of it together.
- `IsReady` is sherpa-onnx's "enough audio to compute" check.
- The same WeSpeaker model the diarization clusters with: prints taken here and prints inside sherpa-onnx
  live in the same "voice space".
- Threads: given (the diarizer passes its own) or `SherpaThreads.For(background: false)`.

---

## `SpeakerRecognizer`

File: [`SpeakerRecognizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerRecognizer.cs).

### `Sample` (which speech a print is taken from)

```csharp
public static readonly TimeSpan SampleLength = TimeSpan.FromSeconds(60);
public static readonly TimeSpan MinTurn = TimeSpan.FromSeconds(1);

public static IReadOnlyList<SpeakerTurn> Sample(IEnumerable<SpeakerTurn> turns, TimeSpan total, TimeSpan minTurn)
{
    var picked = new List<SpeakerTurn>();
    var sum = TimeSpan.Zero;
    foreach (var turn in turns.Where(t => t.End - t.Start >= minTurn).OrderByDescending(t => t.End - t.Start))
    {
        if (sum >= total)
        {
            break;
        }

        var length = turn.End - turn.Start;
        var take = length < total - sum ? length : total - sum;
        picked.Add(turn with { End = turn.Start + take });
        sum += take;
    }

    return picked.OrderBy(t => t.Start).ToList();
}
```

The **longest** turns first (long turns are clean speech; short ones are often a word, a laugh or overlap),
skipping turns under `minTurn` (*"shorter ones are mostly a word or a noise"*), until `total` (60 s) is reached;
the last turn is cut to fit. The result is sorted back by time. Test `Voice_prints_come_from_the_longest_turns`:
turns of 0.5, 30, 40 and 5 s → the 40 s turn + the first 20 s of the 30 s turn.

### `Prints`

```csharp
public static Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns, IVoiceEmbedder embedder) =>
    Prints(turns, speaker => embedder.Embed(wavPath, Sample(speaker, SampleLength, MinTurn)));

public static Dictionary<int, float[]> Prints(IReadOnlyList<SpeakerTurn> turns, Func<IEnumerable<SpeakerTurn>, float[]?> print)
{
    var prints = new Dictionary<int, float[]>();
    foreach (var speaker in turns.GroupBy(t => t.Speaker))
    {
        if (print(speaker) is { } value)
        {
            prints[speaker.Key] = value;
        }
    }

    return prints;
}
```

One print per speaker, in order of first appearance (`GroupBy` keeps it); a speaker for whom the function
returns `null` is left out. The second overload takes a function so the diarizer can plug in its fallback.

### `Match` (naming speakers)

```csharp
public static IReadOnlyDictionary<int, (string Name, float Score)> Match(
    IReadOnlyDictionary<int, float[]> speakers,
    IReadOnlyList<KnownVoice> voices,
    float threshold)
{
    var pairs = speakers
        .SelectMany(s => voices.Select(v => (Speaker: s.Key, Voice: v.Name, Score: VoiceLibrary.Similarity(v, s.Value))))
        .Where(p => p.Score >= threshold)
        .OrderByDescending(p => p.Score);
    var result = new Dictionary<int, (string, float)>();
    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var (speaker, voice, score) in pairs)
    {
        if (!result.ContainsKey(speaker) && used.Add(voice))
        {
            result[speaker] = (voice, score);
        }
    }

    return result;
}
```

A **greedy one-to-one matching**: score every (speaker, known voice) pair, keep those ≥ `threshold`, and go
from the most alike down, giving each speaker at most one name and each name to at most one speaker. Two
speakers who both sound like Ana: only the closer one becomes "Ana" (test
`Each_person_names_one_speaker_the_most_alike_first`). A person cannot appear twice in one track.

`Recognize(wav, turns, voices, embedder, threshold)` = `Prints` + `Match` (empty when there are no voices or
turns). `TranscribeCommand` uses it; `SessionTranscriber` calls `Prints` and `Match` separately because it also
saves the prints.

**The threshold 0.95.** From `TranscriptionOptions.VoiceThreshold`: *"Calibrated on real calls: from 0.95 no one
got a wrong name; below it, different people started to."* (commit `99ef93c`: voices learned from the first half
of three real calls, recognized in the second). A wrong name is worse than "Speaker 2", so the default is strict.

---

## `KnownVoice` and `VoiceLibrary`

File: [`VoiceLibrary.cs`](../../../../src/Earshot.Core/Diarization/VoiceLibrary.cs).

```csharp
public sealed record KnownVoice(string Name, List<float[]> Samples, DateTimeOffset Added);
```

The people the user taught, in `%LOCALAPPDATA%\Earshot\voices.json` (`EarshotPaths.LocalDir`, which follows
`EARSHOT_HOME`). **Only prints, never audio**, and only on this computer.

| Member | What it does |
|---|---|
| `Load(path?)` | Missing file → empty library. Invalid JSON → `InvalidOperationException("Invalid voices file ...")` (not silently emptied: that would lose the user's voices on the next save). |
| `Add(name, embedding)` | Trims the name (empty → `ArgumentException`); finds the person case-insensitively or creates them; appends the **normalized** print (length 1). Returns the voice. |
| `Remove(name)` / `Find(name)` | Case-insensitive, trimmed. |
| `Save()` | Indented JSON, written atomically (`SafeFile.WriteAllTextAtomic`). |
| `Similarity(voice, embedding)` | Cosine between `embedding` and the **sum of the voice's samples** (same direction as their average). Samples of another length are ignored. |
| `Cosine(a, b)` | Plain cosine; 0 when lengths differ or a vector is zero. |

```csharp
public static float Similarity(KnownVoice voice, float[] embedding)
{
    if (voice.Samples.Count == 0)
    {
        return 0;
    }

    var mean = new float[voice.Samples[0].Length];
    foreach (var sample in voice.Samples.Where(s => s.Length == mean.Length))
    {
        for (var i = 0; i < mean.Length; i++)
        {
            mean[i] += sample[i];
        }
    }

    return Cosine(mean, embedding);
}
```

The variable is called `mean` but holds the sum: dividing by the count would not change the cosine, which only
depends on direction. Because samples are normalized before being stored, each sample weighs the same in that
direction. Test `Similarity_is_the_cosine_to_the_average_print`: samples `[1,0]` and `[0,1]` → `[1,1]` scores 1,
`[1,0]` scores 0.707.

---

## `MeetingVoices`

File: [`MeetingVoices.cs`](../../../../src/Earshot.Core/Diarization/MeetingVoices.cs).

After a track is diarized, `SessionTranscriber.DiarizeTrack` saves **each speaker's print by label** next to the
audio: `others.wav.voices.json`, e.g. `{"Speaker 1":[...],"Ana":[...]}`. Why: *"'earshot voices add --transcript'
takes a person's print from here: exactly what recognition compares, without processing the audio again."*

| Method | What it does |
|---|---|
| `PathFor(wav)` | `wav + ".voices.json"` |
| `Save(wav, prints)` | Writes the JSON; an I/O error is a warning, not a failure. |
| `Find(wav, label)` | The print of a label (case-insensitive, trimmed); `null` if missing or unreadable. |

The file lives in the meeting's audio folder, so it is deleted with the audio by retention.

---

## `VoiceProblem`, `VoiceLesson` and `VoiceTeacher`

File: [`VoiceTeacher.cs`](../../../../src/Earshot.Core/Diarization/VoiceTeacher.cs). Moved into Core so the CLI
and the app's People page share it (commit `7415205`).

```csharp
public enum VoiceProblem { None, NoName, NoSpeakerModels, TooLittleSpeech, FileNotFound, AudioNotLinked, AudioGone, NoLines, NoSpeech }

public sealed record VoiceLesson(
    KnownVoice? Voice,
    string? Error,
    bool FromMeetingPrints = false,
    double Seconds = 0,
    IReadOnlyList<(string Name, float Score)>? SimilarVoices = null,
    VoiceProblem Problem = VoiceProblem.None)
{
    public static VoiceLesson Failed(VoiceProblem problem, string error, double seconds = 0) => new(null, error, Seconds: seconds, Problem: problem);
    public bool Succeeded => Voice is not null;
    public bool LittleSpeech => Voice is not null && !FromMeetingPrints && Seconds < 20;
}
```

`VoiceProblem` lets the app show the reason **in the user's language**; `Error` is the English text for the CLI.
`LittleSpeech` (< 20 s of speech, not from a saved print) makes the UI suggest adding another sample later.

### Reading a transcript

```csharp
[GeneratedRegex(@"^(?:\*\*)?\[(\d{2,}:\d{2}:\d{2})\] (.+?):(?:\*\*)? ")]
private static partial Regex LineRegex();
```

Matches both formats `TranscriptWriter` writes: Markdown `**[00:00:05] Speaker 2:** text` and plain text
`[00:00:05] Speaker 2: text`. Group 1 is the time, group 2 the label.

| Method | What it does |
|---|---|
| `Speakers(transcript)` | Distinct labels, in order of appearance. The People page lists them. |
| `IsMe(options, label)` | The label is the user: `Output.MeLabel` or one of the earlier defaults `Me`, `Eu`, `Yo` (commit `d785746`: after "Me" became "Eu", older transcripts still say "Me"). |
| `OnMicrophone(options, label)` | The user, or `"<me> / ..."` (a person split from the microphone track). Decides `me.wav` vs `others.wav`. |
| `AudioDirectory(transcript)` | The meeting's audio folder from the first 30 lines: Markdown front matter `audio: "E:\\...\\<id>"` (unescaped) or the text header `Audio: ...` in the first 3 lines. `null` when the audio was not kept. |

### `FromTranscript` → `FindSpeech` → `Learn`

```csharp
private static VoiceLesson? FindSpeech(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns, out float[]? saved)
{
    // ... file exists? audio linked? (FileNotFound, AudioNotLinked)
    var label = speaker.Trim();
    wav = Path.Combine(audioDir, OnMicrophone(options, label) ? "me.wav" : "others.wav");
    // ... wav exists? (AudioGone: "retention may have deleted it")

    var timed = File.ReadLines(transcript)
        .Select(l => LineRegex().Match(l))
        .Where(m => m.Success)
        .Select(m => (Start: TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Speaker: m.Groups[2].Value.Trim()))
        .ToList();
    var lines = new List<(TimeSpan Start, TimeSpan End)>();
    for (var i = 0; i < timed.Count; i++)
    {
        if (timed[i].Speaker.Equals(label, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + 1 < timed.Count ? timed[i + 1].Start : timed[i].Start + MaxLine;
            lines.Add((timed[i].Start, end - timed[i].Start > MaxLine ? timed[i].Start + MaxLine : end));
        }
    }

    // ... no lines → NoLines (lists the speakers that exist)

    var track = wav;
    var found = lines.SelectMany(l => Speech(track, l.Start, l.End)).ToList();
    saved = MeetingVoices.Find(wav, label);
    // ... nothing found and no saved print → NoSpeech

    // With the meeting's print, the lines only tell how much the person spoke.
    turns = found.Count > 0 ? found : lines.Select(l => new SpeakerTurn(l.Start, l.End, 0)).ToList();
    return null;
}
```

1. Check the transcript, the linked audio folder, and the right track (`me.wav` or `others.wav`).
2. Read every timed line. A transcript only stores **start** times, so a line of the chosen speaker is assumed to
   last until the next line starts, **capped at 20 s** (`MaxLine`: *"the next line may be someone else's"*).
3. Inside each line's time, find the actual speech with `Speech` (below): a line's time includes pauses, and
   *"silence makes everyone's prints alike"*.
4. Look for the print the meeting saved for that label.
5. Fail only if there is neither speech nor a saved print.

```csharp
private static List<SpeakerTurn> Speech(string wav, TimeSpan start, TimeSpan end)
{
    using var reader = new PcmTrackReader(wav);
    var samples = reader.Read(start, end - start);
    return Bridge(EnergySpeechDetector.Detect(samples, reader.SampleRate, start), WordGap)
        .Where(r => r.Duration >= TimeSpan.FromSeconds(0.5))
        .Select(r => new SpeakerTurn(r.Start, r.End, 0))
        .ToList();
}

internal static List<TimeRange> Bridge(IReadOnlyList<TimeRange> ranges, TimeSpan gap)
{
    // joins ranges whose gap is shorter than `gap`
}
```

`Bridge` with `WordGap` = 0.3 s: commit `b5d3d1f` found that the energy detector *"cut ordinary speech into pieces
too short to count"* (the pauses between words); joining gaps under 0.3 s keeps a sentence whole, then stretches
under 0.5 s are dropped. Test `Pauses_between_words_keep_a_stretch_whole`: `[0–0.35, 0.5–0.85, 1.0–1.35, 3–3.4]` →
`[0–1.35, 3–3.4]`.

```csharp
private static VoiceLesson Learn(EarshotOptions options, VoiceLibrary library, string name, string wav, IReadOnlyList<SpeakerTurn> turns, float[]? saved)
{
    if (string.IsNullOrWhiteSpace(name)) return VoiceLesson.Failed(VoiceProblem.NoName, "Give the person's name.");

    var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn);
    var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
    var print = saved;
    if (print is null)
    {
        // Only working the print out of the audio needs the speaker models.
        if (!ModelCatalog.DiarizationModelsPresent(options.Model)) return VoiceLesson.Failed(VoiceProblem.NoSpeakerModels, "...");
        using var embedder = new SherpaVoiceEmbedder(options.Model);
        print = embedder.Embed(wav, sample);
    }

    if (print is null) return VoiceLesson.Failed(VoiceProblem.TooLittleSpeech, $"Too little speech to learn the voice ({seconds:0} s; at least 3 s).", seconds);

    var similar = library.Voices
        .Where(v => !v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
        .Select(v => (v.Name, Score: VoiceLibrary.Similarity(v, print)))
        .Where(v => v.Score >= options.Transcription.VoiceThreshold)
        .OrderByDescending(v => v.Score)
        .ToList();
    var voice = library.Add(name, print);
    library.Save();
    return new VoiceLesson(voice, null, saved is not null, seconds, similar);
}
```

(Shortened: the real code has braces and the full messages.)

- The **saved print wins**: it is exactly what recognition compared during that meeting, and it needs no
  models (test `The_print_saved_with_the_meeting_is_learned_as_it_is`).
- Otherwise the print is computed from up to 60 s of the found speech.
- **Similar voices:** if the new print is already ≥ `VoiceThreshold` close to *another* known person, the
  lesson still succeeds but reports them, so the CLI warns *"check it is the right person"*.

### `FromAudio`

Converts any audio file (wav, mp3, m4a...) to a temporary 16 kHz mono WAV, treats the whole file as one turn,
and calls `Learn` (which samples its first 60 s). The temporary file is always deleted. No speech detection is
done here: the clip is expected to contain only that person speaking (README: "20 s or more of that person").

---

## `SherpaThreads`

File: [`SherpaThreads.cs`](../../../../src/Earshot.Core/Diarization/SherpaThreads.cs).

```csharp
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

| Machine | Foreground (after the meeting) | Background (during the call) |
|---|---|---|
| 4 logical processors | 2 | 1 |
| 8 | 4 | 2 |
| 16 | 8 | 4 |
| 32 | 8 | 4 |

During a call the CPU is shared with the meeting app (video, audio encoding); diarization in the background
must not make the call stutter. Whisper runs on the GPU meanwhile, so the two do not compete much.

---

## What if...?

| Situation | What happens |
|---|---|
| Diarization models missing | `Config` throws; `SessionTranscriber.Diarize` catches it, logs *"speaker diarization failed; keeping generic labels"* and keeps "Others". The transcript is never lost (test `A_diarization_failure_keeps_the_transcript`). |
| The embedder fails (voice prints) | `VoicePrints` logs the error and returns none: speakers stay numbered, no names, no `voices.json` saved (test `A_voice_recognition_failure_keeps_numbered_speakers`). |
| `voices.json` is corrupt | `RecognizeVoices` logs a warning and names nobody. `earshot voices` fails with the "Invalid voices file" message. |
| A speaker says almost nothing in a window | No recognition-quality print; the link-quality fallback (≥ 0.5 s) is tried; if still none, that local speaker cannot be joined and becomes a separate meeting speaker. |
| `Speakers = 3` but a window split one person in two | The linker never joins two speakers of one window, so the meeting may end with more than 3 speakers. |
| The meeting ends while a window is being diarized | Not interruptible. `StopAsync` does not wait; the final `Diarize` waits on the track's gate and reuses the finished window. |
| Diarization settings change between live and final passes | The cache key differs, so all windows are diarized again at the end. |
| A track shorter than one window | One window, no linking, no prints during diarization; `Speakers` passed directly to sherpa-onnx. |
| `DiarizationWindowMinutes = 0` | Whole track at once after the meeting, as before windowing existed. `Prediarize` does nothing. |
| Two people with very similar voices | Diarization may merge them; recognition with 0.95 may name neither. README: "overlapping speech and very similar voices can be mixed up". |
| Teaching from a meeting whose audio was deleted | `AudioGone`: *"retention may have deleted it"*. |
| Teaching "Speaker 1" whose lines are silent but a print was saved | Works from the saved print. |

## Settings that affect this module

All live (swapped by `LiveConfig`, read at the next meeting or transcription).

| Key | Default | Validation | Effect |
|---|---|---|---|
| `Transcription.Diarization` | `false` | — | Diarize the "Others" track. |
| `Transcription.DiarizeMicrophone` | `false` | — | Diarize the microphone track too (in-person meetings). |
| `Transcription.Speakers` | `0` (automatic) | 0–20 | Known number of speakers. |
| `Transcription.DiarizationWindowMinutes` | `10` | 0, or 2–240 | Window length; 0 = whole track after the meeting. |
| `Transcription.DiarizationThreshold` | `0.5` | > 0 and < 2 | sherpa-onnx clustering distance; also sets the link similarity (`1.2 − threshold`, clamped 0.1–0.95). Higher = fewer speakers. |
| `Transcription.VoiceThreshold` | `0.95` | — (no check in `ConfigValidator`) | Cosine needed to name a speaker; also the "similar voice" warning when teaching. |
| `Output.SpeakerLabelTemplate` | `Speaker {n}` | must contain `{n}` | Label of numbered speakers. |
| `Output.MeLabel` | `Me` (per-language at setup) | — | Decides which track a label lives on when teaching. |
| `Model.Directory` | models folder | — | Where the two ONNX models are. |

Command line: `earshot transcribe <file> --diarize` (or `--speakers N`, which implies it); `earshot models download
--diarization`; `earshot voices`, `voices add <name> --transcript <file> --speaker "<label>"`, `voices add <name>
--audio <clip>`, `voices remove <name>`.

## Tests

In [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization):

| Class (file) | Test | What it proves |
|---|---|---|
| `SpeakerAssignerTests` (`DiarizationTests.cs`) | `Labels_segments_by_largest_overlap_and_numbers_by_first_appearance` | Raw speakers 7 and 3 become "Pessoa 1" and "Pessoa 2" by first appearance. |
| | `Segment_spanning_two_turns_goes_to_the_dominant_speaker` | Largest total overlap wins. |
| | `Uses_a_nearby_turn_when_boundaries_do_not_overlap_and_keeps_label_when_far` | 1 s tolerance; far segments keep "Others". |
| | `Without_turns_nothing_changes` | Same instance returned. |
| `SessionDiarizationTests` | `Other_participants_get_individual_labels` | Only `others.wav` is diarized; "Me" untouched. |
| | `Disabled_by_default` | No diarizer call; lines merged under "Others". |
| | `Known_voices_get_their_name_and_the_others_are_numbered` | "Ana" recognized; prints saved by label in `others.wav.voices.json`. |
| | `Keeps_the_speakers_prints_even_without_known_voices` | Prints saved even with an empty library. |
| | `A_voice_recognition_failure_keeps_numbered_speakers` | Embedder failure is not fatal. |
| | `A_diarization_failure_keeps_the_transcript` | Diarizer failure keeps generic labels; session `Done`. |
| `VoiceTests` | `Keeps_voices_by_name_across_loads` | Case-insensitive names, normalized samples, remove, empty name rejected. |
| | `Similarity_is_the_cosine_to_the_average_print` | Average-print cosine; different lengths → 0. |
| | `Each_person_names_one_speaker_the_most_alike_first` | Greedy one-to-one matching with threshold. |
| | `Voice_prints_come_from_the_longest_turns` | `Sample` picks the longest turns up to 60 s. |
| | `Each_speaker_gets_a_print_from_their_turns_of_a_second_or_more` | Turns < 1 s ignored; no print for such a speaker. |
| | `Prints_follow_the_order_speakers_first_talk_and_leave_out_those_without_one` | Order and `null` handling. |
| | `The_speaker_models_use_fewer_threads_beside_a_meeting` | `SherpaThreads` formula. |
| | `Named_speakers_leave_the_numbers_to_the_others` | Names do not consume numbers. |
| `VoiceTeacherTests` | `Speech_with_pauses_between_words_is_found` | Speech found (gets as far as needing models). |
| | `Silent_lines_and_missing_speakers_say_which_it_is` | `NoSpeech` vs `NoLines` (with the list of speakers). |
| | `The_print_saved_with_the_meeting_is_learned_as_it_is` | Saved print used without models. |
| | `The_user_is_known_by_the_label_of_older_transcripts_too` | `IsMe` with old labels; "Meire" is not "Me". |
| | `A_person_split_from_an_older_microphone_track_is_learned_from_it` | "Me / Speaker 1" → `me.wav`. |
| | `Pauses_between_words_keep_a_stretch_whole` | `Bridge`. |
| `SpeakerLinkerTests` (`WindowedDiarizationTests.cs`) | five tests | Joining across windows, never within a window, threshold, known count, speakers without a print. |
| `DiarizationWindowsTests` | `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`, `Window_minutes_zero_diarizes_the_whole_track_at_once`, `The_link_threshold_follows_the_clustering_threshold`, `The_cache_keeps_windows_by_their_exact_bounds_and_settings`, `An_in_memory_cache_writes_nothing` | Windows, settings validation, link threshold, cache rules. |
| `LiveDiarizationTests` | `Tracks_that_tell_speakers_apart_are_diarized_after_each_pass` | A live pass triggers `Prediarize`; `Diarized` updated. |
| | `Stopping_does_not_wait_for_a_window_being_diarized` | `StopAsync` returns while a window runs; the diarizer is disposed after it ends. |
| | `Without_tracks_to_diarize_nothing_is_diarized` | No paths → no call. |

No test runs sherpa-onnx itself: the real models are not part of the test suite.

## Self-check

1. Why is the "Others" track diarized in 10-minute windows instead of all at once?
   <details><summary>Answer</summary>So each window can be diarized while the meeting is still being recorded. When the meeting ends only the last window is left: after a 75-minute call the transcript was ready in 99 s instead of about 12 minutes, with speakers agreeing with whole-track diarization about as much as a small change of settings does.</details>
2. Speaker 0 of window 1 and speaker 0 of window 2: are they the same person?
   <details><summary>Answer</summary>Not necessarily. Speaker numbers are local to each window. `SpeakerLinker` decides, from voice prints, which local speakers are the same person.</details>
3. Why does `SpeakerLinker` never join two speakers of the same window, even with nearly identical prints?
   <details><summary>Answer</summary>Diarization saw both of them in that window and told them apart (for example by turn-taking). The linker trusts that decision; joining them would contradict evidence the prints alone do not have.</details>
4. What does `GC.KeepAlive(callback)` protect against in `DiarizeWindow`?
   <details><summary>Answer</summary>The progress delegate is passed to native code. Without a managed reference after the call, the garbage collector could collect it while sherpa-onnx is still calling it, causing a crash. `KeepAlive` keeps it reachable until `ProcessWithCallback` returns.</details>
5. Two speakers both score 0.97 and 0.98 against "Ana". What does the transcript show?
   <details><summary>Answer</summary>The 0.98 speaker becomes "Ana"; the other stays numbered ("Speaker 1"...). `Match` is one-to-one, most alike first.</details>
6. Why is `VoiceThreshold` 0.95 by default, and what does raising it do?
   <details><summary>Answer</summary>It was calibrated on real calls: from 0.95 nobody got a wrong name. Raising it gives fewer, safer names (more speakers stay "Speaker N").</details>
7. When teaching from a transcript, why does Earshot prefer the print saved with the meeting?
   <details><summary>Answer</summary>It is exactly the print recognition compared during that meeting, it needs no speaker models, and it works even when the person spoke softly (the energy detector might find no speech).</details>
8. How many threads does diarization use on an 8-processor laptop during a call, and after it?
   <details><summary>Answer</summary>2 during the call (`8 / 4`, at most 4) and 4 after it (`8 / 2`, at most 8).</details>

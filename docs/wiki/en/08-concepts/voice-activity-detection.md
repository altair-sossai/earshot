# Voice activity detection

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** voice activity detection (VAD) marks which stretches of an audio track contain someone
> speaking, so that the expensive steps (Whisper, voice prints) only run on speech.

## The problem it solves

A meeting track is mostly *not* speech. On the microphone track you are silent while others talk; on the
"Others" track there are pauses, typing, background noise. Whisper on silence is:

- **slow**: every 30-second window costs the same, speech or not;
- **risky**: given silence or noise, Whisper tends to "hear" stock phrases ("Thanks for watching", "[Music]"), see
  [Hallucinations and echo](hallucinations-and-echo.md).

A VAD answers a much easier question than speech recognition: **speech or not, in this short frame?** It runs
fast, even on the CPU, and lets Whisper skip the rest.

## Analogy

> 💡 **Analogy.** A VAD is like a court clerk who only wakes the stenographer when someone at the bench starts
> talking. The clerk does not need to understand the words, only to notice a voice. Where it stops working: a
> simple clerk (the energy detector) wakes the stenographer for a slammed door too; a trained one (Silero) knows a
> door from a voice.

## How it works

### Energy-based VAD (the simple one)

Cut the audio into short frames, compute each frame's loudness as the **RMS** (root mean square) of its samples,
and call a frame "speech" when the RMS is above a threshold ([RMS and decibels](rms-and-decibels.md)). Consecutive
speech frames form a range.

Earshot's `EnergySpeechDetector`: frames of **30 ms** (480 samples at 16 kHz), threshold **0.01** (samples are in
[−1, 1]; 0.01 ≈ −40 dBFS).

**Worked example** (*illustrative* RMS values, one per 30 ms frame):

| Frame | 0 | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| RMS | 0.002 | 0.004 | 0.05 | 0.08 | 0.03 | 0.006 | 0.003 |
| ≥ 0.01? | no | no | **yes** | **yes** | **yes** | no | no |

→ one range, frames 2–4: from 60 ms to 150 ms.

Weaknesses: any loud noise is "speech"; a quiet speaker can fall under the threshold; the pauses between words
split one sentence into many short pieces.

### Model-based VAD (Silero)

**Silero VAD** is a small neural network trained on many hours of speech and non-speech (noise, music, silence).
For each short frame of 16 kHz audio it outputs a **probability of speech** between 0 and 1. Rules then turn the
probabilities into ranges. Earshot's settings (`WhisperTranscriber`):

| Rule | Value | Effect |
|---|---|---|
| Threshold | 0.5 | probability ≥ 0.5 = speech |
| Minimum speech | 250 ms | shorter bursts (a click, a cough) are dropped |
| Minimum silence | 500 ms | a range only ends after 500 ms below the threshold, so pauses between words do not split it |
| Speech padding | 200 ms | added around each range so word edges are not cut |

Earshot runs Silero through **whisper.cpp's own VAD** (`WhisperVadFactory` in Whisper.net), with the model file
`ggml-silero-v6.2.0.bin` in the models folder.

### From ranges to Whisper chunks

```mermaid
flowchart LR
    A["track"] --> B["5-min windows"]
    B --> C["Silero (or energy)"]
    C --> D["ranges"]
    D --> E["pad 250 ms"]
    E --> F["merge gaps ≤ 1 s<br/>cap 28 s"]
    F --> G["chunks for Whisper"]
```

*Illustrative* example: Silero finds 10.0–14.0 s and 14.6–20.0 s. After 250 ms of padding they are 9.75–14.25 and
14.35–20.25; the gap is 0.1 s, so they merge into one chunk 9.75–20.25 s (10.5 s, under 28 s).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-finding-the-chunks) | Runs Silero (or the energy detector) on 5-minute windows of a track; caches complete windows. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Loads Silero with the thresholds above; falls back to energy once if it is missing or broken. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md#energyspeechdetector) | The fallback VAD: RMS per 30 ms frame ≥ 0.01. |
| [`SpeechRegions`](../03-modules/core-transcription.md#timerange-and-speechregions) | Pads, merges and splits VAD ranges into chunks. |
| [`ChunkCache`](../03-modules/core-transcription.md#chunkcache) | Stores the ranges of each complete 5-minute window, so a growing track is analysed once. |
| [`VoiceTeacher.Speech`](../03-modules/core-diarization.md#voiceproblem-voicelesson-and-voiceteacher) | Uses the energy detector inside a transcript line, then joins gaps under 0.3 s, to find the speech a voice print is taken from. |
| [`ModelDownloader.DownloadVadAsync`](../03-modules/core-transcription.md#modeldownloader) | Downloads the Silero model. |
| `Model.UseVad` setting | `true` (default) = Silero; `false` = energy detector. |

The pyannote segmentation model in [diarization](../02-fundamentals/04-speaker-diarization.md) also detects
speech, as part of its job; it is not used as the VAD for Whisper.

## 🧪 Try it

> 🧪 **Try it.** Run Earshot's energy detector logic on a synthetic signal: 1 s of near-silence, 1 s of a tone, 1 s
> of near-silence. Save as `vad.cs` and run `dotnet run vad.cs` (.NET 10 or later):
>
> ```csharp
> const int rate = 16000, frame = rate * 30 / 1000;   // 30 ms = 480 samples, as in EnergySpeechDetector
> var rng = new Random(1);
> var samples = new float[rate * 3];
> for (var i = 0; i < samples.Length; i++)
> {
>     var noise = (float)(rng.NextDouble() - 0.5) * 0.004f;               // RMS ≈ 0.001
>     var tone = i >= rate && i < 2 * rate ? 0.1f * MathF.Sin(2 * MathF.PI * 220 * i / rate) : 0;
>     samples[i] = noise + tone;
> }
>
> int? start = null;
> for (var f = 0; f < samples.Length / frame; f++)
> {
>     double sum = 0;
>     for (var i = f * frame; i < (f + 1) * frame; i++) sum += samples[i] * samples[i];
>     var speech = Math.Sqrt(sum / frame) >= 0.01;
>     if (speech) start ??= f;
>     else if (start is { } s) { Console.WriteLine($"speech {s * 0.03:0.00}s – {f * 0.03:0.00}s"); start = null; }
> }
> if (start is { } open) Console.WriteLine($"speech {open * 0.03:0.00}s – end");   // a range still open at the end
> ```
>
> It prints one range, about 0.99 s – 2.01 s (frame boundaries, 30 ms each). Raise the noise to `0.05f` and watch
> the "speech" spread over the whole track: the reason a trained VAD like Silero is preferred.

## Going deeper

- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [whisper.cpp (README, section on voice activity detection)](https://github.com/ggml-org/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Voice activity detection (Wikipedia)](https://en.wikipedia.org/wiki/Voice_activity_detection)

## Self-check

1. Name two reasons Earshot runs a VAD before Whisper.
   <details><summary>Answer</summary>Speed (silence is skipped) and fewer hallucinations (Whisper tends to invent stock phrases in silence or noise).</details>
2. What does Silero's "minimum silence 500 ms" rule prevent?
   <details><summary>Answer</summary>Short pauses between words splitting one sentence into many ranges: a range only ends after 500 ms below the threshold.</details>
3. When does Earshot use the energy detector instead of Silero?
   <details><summary>Answer</summary>When `Model.UseVad` is false, when the Silero model file is missing, or when it fails to load (then for the rest of that transcriber's life).</details>
4. Why does Earshot pad speech ranges by 250 ms before merging them?
   <details><summary>Answer</summary>So word edges cut by the VAD or by a 5-minute window boundary are kept, and ranges split at a window boundary overlap and merge back into one chunk.</details>
5. What threshold does the energy detector use, in dBFS?
   <details><summary>Answer</summary>An RMS of 0.01, which is 20·log10(0.01) = −40 dBFS.</details>

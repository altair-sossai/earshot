# RMS and decibels

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** *peak* is the largest sample in a stretch of audio, *RMS* is its average energy, and
> *decibels* express either one on a logarithmic scale, so that "twice as loud" and "a hundred times quieter" are
> easy numbers to work with.

## The problem it solves

A program often needs to answer "how loud is this?": to draw a level meter, to decide whether a stretch is silence,
to normalize a recording. But a block of audio is thousands of numbers going up and down around zero; their plain
average is about zero whatever the volume. We need a single number per block that grows with loudness. And because
human hearing spans an enormous range (a whisper to a jet engine is about a trillion times more power), we need a
scale that compresses it.

## Analogy

> 💡 **Analogy.** Waves on a lake. The **peak** is the height of the tallest wave you saw in the last minute —
> one big wave makes it high, even if the lake was calm otherwise. The **RMS** is like the average "roughness" of
> the water: it grows only if waves keep coming. **Decibels** are like the Richter scale for earthquakes: each step
> of 20 dB is ten times the amplitude. Where the analogy stops: loudness as *heard* also depends on frequency (the ear
> is most sensitive around 2–5 kHz); RMS ignores that.

## How it works

### Peak

```
peak = max(|x₁|, |x₂|, ..., |xₙ|)
```

Cheap (one comparison per sample) and great for **clipping** checks and meters that must react instantly. But a
single click gives a high peak.

### RMS (root mean square)

```
RMS = sqrt( (x₁² + x₂² + ... + xₙ²) / n )
```

Square every sample (so negatives count), average, take the square root. RMS measures the **energy** of the block
and follows perceived loudness better than the peak. For a sine wave of amplitude *A*, RMS = *A* / √2 ≈ 0.707 × *A*.

### Decibels and dBFS

The decibel compares a value to a reference, on a log scale. For amplitudes (peak, RMS):

```
dB = 20 × log10(value / reference)
```

In digital audio the reference is **full scale** (1.0 for float samples, 32,768 for int16), so values are in
**dBFS**, always ≤ 0 for a signal that is not clipping.

| Linear (0..1) | dBFS | Meaning |
|---|---|---|
| 1.0 | 0 | Full scale, the maximum |
| 0.5 | −6.0 | Half the amplitude |
| 0.354 | −9.0 | RMS of a sine of amplitude 0.5 |
| 0.1 | −20 | A tenth |
| **0.01** | **−40** | **Earshot's energy threshold for speech** |
| 0.001 | −60 | Very quiet |
| 1/32768 | −90.3 | One step of 16-bit audio |

Rules of thumb: **+6 dB doubles the amplitude**, +20 dB multiplies it by ten. For *power* (energy), the formula is
10 × log10 instead of 20 × log10. Power grows with the square of the amplitude, so both formulas give the same number
of dB for the same change: doubling the amplitude quadruples the power, and that is +6 dB either way.

### A worked example with Earshot's numbers

`EnergySpeechDetector` cuts 16 kHz audio into frames of 30 ms = 480 samples and computes each frame's RMS:

| Frame content (*illustrative*) | RMS | dBFS | ≥ 0.01? |
|---|---|---|---|
| Digital silence (zeros) | 0 | −∞ | no |
| Quiet room noise, samples around ±0.003 | ≈ 0.003 | ≈ −50 | no |
| A "word" from the tests: sine of amplitude 0.1 (`AudioFactory.WriteWordsWav`) | 0.0707 | −23 | **yes** |
| Normal speech peaking at 0.5 | ≈ 0.1–0.2 | ≈ −20 to −14 | yes |

Consecutive frames above the threshold form a speech range.

### Meters: linear or not

A meter that maps the linear peak (0..1) straight to a bar shows normal speech (peak 0.1–0.3) as a small bar. A
common trick is to bend the scale. Earshot's console meter (`Ui.Meter`) fills `sqrt(level) × 12` blocks: a peak of 0.25
fills half the bar (6 of 12 blocks), a peak of 0.01 fills one block. The app's Home page binds the same 0..1 value to a
plain `ProgressBar` (`Minimum 0`, `Maximum 1`), so the same sound shows as a shorter bar there.

```mermaid
flowchart LR
    S["samples of one buffer"] --> P["peak = max |x|"]
    P --> L["TrackWriter.Level (0..1)"]
    L --> C["CLI meter: √level × 12 blocks"]
    L --> A["App meter: ProgressBar 0..1"]
    S2["16 kHz samples"] --> F["30 ms frames"]
    F --> R["RMS per frame"]
    R --> T{"≥ 0.01<br/>(−40 dBFS)?"}
    T -->|yes| SP[speech]
    T -->|no| SI[silence]
```

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | `Level` = peak of the last capture buffer (0..1). Exposed as `MicLevel` / `SystemLevel` by the recorder and the engine's status. |
| `Ui.Meter` ([`Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs)) | Draws the level as `█`/`░` blocks with a square-root scale, in the dashboard and `earshot record`. |
| `HomeView.xaml` / `HomeViewModel` ([App](../03-modules/app-pages.md)) | Shows the same level in a `ProgressBar` from 0 to 1 (linear). |
| `EnergySpeechDetector` ([`Transcription/EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs)) | RMS over 30 ms frames, threshold 0.01: the fallback when the Silero VAD model is missing ("Conservative: it prefers keeping a bit of silence over dropping speech"). See [Voice activity detection](voice-activity-detection.md). |
| `VoiceTeacher` ([Diarization](../03-modules/core-diarization.md)) | Uses `EnergySpeechDetector` to keep only the spoken parts of a person's lines before computing a voice print ("silence makes everyone's prints alike"). |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Adds two tracks without lowering them: when both peak near 0 dBFS at once, the sum clips. |

## 🧪 Try it

Save as `levels.cs` and run `dotnet run levels.cs` (.NET 10 or later):

```csharp
const int rate = 16000;
foreach (var amplitude in new[] { 1.0, 0.5, 0.1, 0.01, 0.003 })
{
    var frame = Enumerable.Range(0, 480)                       // 30 ms at 16 kHz
        .Select(i => amplitude * Math.Sin(2 * Math.PI * 220 * i / rate)).ToArray();
    var peak = frame.Max(Math.Abs);
    var rms = Math.Sqrt(frame.Average(x => x * x));
    Console.WriteLine($"amp {amplitude,5}: peak {peak:F4} ({20 * Math.Log10(peak),6:F1} dBFS)  " +
                      $"RMS {rms:F4} ({20 * Math.Log10(rms),6:F1} dBFS)  speech? {rms >= 0.01}");
}
```

Notice that the RMS is always about 3 dB below the peak for a sine, and that the 0.01 sine (peak −40 dBFS) does
**not** count as speech: its RMS is 0.007.

## Going deeper

- 📚 [Root mean square](https://en.wikipedia.org/wiki/Root_mean_square) and [dBFS](https://en.wikipedia.org/wiki/DBFS) (Wikipedia)
- 📚 [Decibel](https://en.wikipedia.org/wiki/Decibel) (Wikipedia: power vs field quantities)
- 📚 [Digital audio](../02-fundamentals/01-digital-audio.md#10-silence) — silence in this wiki.

## Self-check

1. Why not use the plain average of the samples as a loudness measure?
   <details><summary>Answer</summary>Audio oscillates around zero: positive and negative samples cancel, so the
   average is close to 0 whatever the volume. RMS squares them first.</details>
2. What is −40 dBFS as a linear value, and where does Earshot use it?
   <details><summary>Answer</summary>10^(−40/20) = 0.01. It is `EnergySpeechDetector`'s default RMS threshold for a
   30 ms frame to count as speech.</details>
3. A buffer has one click at 0.9 and otherwise near-silence. Which is high, its peak or its RMS?
   <details><summary>Answer</summary>The peak (0.9). The RMS stays low because one sample among hundreds barely moves
   the average energy.</details>
4. Why does the console meter use a square root?
   <details><summary>Answer</summary>Speech peaks are usually well below 1.0; the square root spreads the low values
   so normal speech fills a visible part of the bar (0.25 → half).</details>
5. How many dB louder is a sine of amplitude 0.5 than one of 0.25?
   <details><summary>Answer</summary>20 × log10(2) ≈ 6 dB.</details>

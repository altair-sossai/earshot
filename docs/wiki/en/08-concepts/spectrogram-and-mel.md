# Spectrogram and mel scale

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a spectrogram is a picture of sound (time across, pitch up, loudness as brightness), and
> the mel scale bends the pitch axis so it matches how people hear; together, as a *log-mel spectrogram*, they
> are what Whisper actually "sees".

## The problem it solves

A WAV track is a list of air-pressure values over time ([Sampling and PCM](sampling-and-pcm.md)). That list
hides what matters for speech. The vowel "a" said twice gives completely different numbers, but the same
**mixture of pitches** (frequencies). Speech is recognized by which frequencies are strong, and how that changes
over time. So before any neural network looks at speech, the audio is turned into a description of
**frequencies over time**.

## Analogy

> 💡 **Analogy.** A spectrogram is like the score of a piano piece instead of a recording of it: across the page is
> time, up the page is pitch, and each note's darkness says how loud it is. The mel scale is like a piano keyboard:
> the keys are evenly spaced for the ear, but the physical frequencies are not (each octave doubles the
> frequency). Where the analogy stops: speech is not made of clean notes; every frame contains energy at many
> frequencies at once, like a chord with hundreds of notes.

## How it works

### 1. Cut the audio into short frames

Take a short window of audio, short enough that the sound barely changes inside it. Whisper uses windows of
**25 ms** (400 samples at 16 kHz), moved forward by **10 ms** (160 samples) each time. The windows overlap.

30 seconds of audio ÷ 10 ms = **3000 frames**.

### 2. Measure the frequencies in each frame (Fourier transform)

The **Fourier transform** (computed fast with the FFT algorithm) answers: "how much of each frequency is in this
frame?". The result for one frame is a **spectrum**: energy per frequency bin, from 0 Hz up to half the sample
rate. At 16 kHz, the highest frequency is 8 kHz (the **Nyquist frequency**). Human speech lives mostly below 8 kHz,
which is why 16 kHz is enough for speech recognition, and why Earshot records at 16 kHz
(`TrackWriter.SampleRate = 16000`).

Stack the spectra of all frames side by side: that is a **spectrogram**.

```
pitch ↑
8 kHz │ ░░░░          ░░░
      │ ▒▒▒░    ░░    ▒▒░░
      │ ▓▓▒▒░  ░▒▒░   ▓▒▒░
0 Hz  │ ████▓░ ▒▓▓▒░  ██▓▒
      └──────────────────────→ time
        "bom"   "dia"  "a todos"      (illustrative)
```

### 3. Bend the pitch axis: the mel scale

Ears do not hear frequency linearly. 100 Hz → 200 Hz sounds like a big jump (an octave); 7 000 Hz → 7 100 Hz is
barely noticeable. The **mel scale** maps hertz to a "perceived pitch" unit. A common formula:

```
mel(f) = 2595 · log10(1 + f / 700)
```

Worked values:

| Frequency | Mel |
|---|---|
| 100 Hz | 150 |
| 1 000 Hz | 1 000 |
| 4 000 Hz | 2 146 |
| 8 000 Hz | 2 840 |

From 0 to 1 000 Hz uses 1 000 mel; from 1 000 to 8 000 Hz (seven times wider) uses only 1 840. A **mel filter
bank** is a set of overlapping triangular filters spaced evenly in mel: narrow at low frequencies, wide at high
ones. Each filter sums the energy under it into one number. Whisper uses **80** filters (**128** for `large-v3` and
`large-v3-turbo`, the family of Earshot's default model `large-v3-q5_0`).

### 4. Take the logarithm

Loudness is also perceived logarithmically ([RMS and decibels](rms-and-decibels.md)). Taking the log of each
filter's energy compresses the huge range between whisper and shout. The result is the **log-mel spectrogram**: for
30 s of audio, a 3000 × 80 (or 3000 × 128) grid of numbers. Whisper normalizes it and feeds it to its encoder.

```mermaid
flowchart LR
    A["16 kHz samples<br/>480 000 for 30 s"] --> B["25 ms frames<br/>every 10 ms"]
    B --> C["FFT per frame<br/>(spectrum 0–8 kHz)"]
    C --> D["mel filter bank<br/>80 or 128 filters"]
    D --> E["log"]
    E --> F["log-mel spectrogram<br/>3000 × 128"]
    F --> G[Whisper encoder]
```

### Why 30 seconds is fixed

Whisper's encoder was trained on exactly 3000 frames. Shorter audio is padded with silence, longer audio is cut
into windows. That is why Earshot cuts speech into chunks of at most **28 seconds** (`WhisperTranscriber.MaxChunk`),
each fitting into one window.

## Where it appears in Earshot

Earshot never computes a spectrogram itself: whisper.cpp does, inside the native library. The concept explains
several of Earshot's choices.

| Class | What it does with it |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md) | Resamples every track to 16 kHz mono: the rate Whisper's spectrogram expects. |
| [`PcmTrackReader.OpenWhisperTrack`](../03-modules/core-audio.md) | Refuses tracks that are not 16 kHz. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Chunks ≤ 28 s (one 30-s spectrogram window); pads chunks < 1.2 s with silence. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-and-modelcatalog) | The ggml model files contain the mel filters with the weights. |
| sherpa-onnx models ([Diarization](../03-modules/core-diarization.md)) | The segmentation and embedding models compute their own spectral features from the same 16 kHz audio. |

## 🧪 Try it

> 🧪 **Try it.** Compute the mel value of some frequencies and the energy of a pure tone in a few frequency
> bands, with a naive Fourier transform. Save as `mel.cs` and run `dotnet run mel.cs` (.NET 10 or later):
>
> ```csharp
> const int rate = 16000;
> foreach (var f in new[] { 100, 440, 1000, 4000, 8000 })
>     Console.WriteLine($"{f,5} Hz = {2595 * Math.Log10(1 + f / 700.0),6:0} mel");
>
> // 25 ms frame (400 samples) of a 440 Hz tone.
> var frame = new double[400];
> for (var n = 0; n < frame.Length; n++) frame[n] = Math.Sin(2 * Math.PI * 440 * n / rate);
>
> // Energy at a few frequencies (a real FFT computes all 201 bins at once).
> foreach (var f in new[] { 200, 400, 440, 480, 1000, 3000 })
> {
>     double re = 0, im = 0;
>     for (var n = 0; n < frame.Length; n++)
>     {
>         re += frame[n] * Math.Cos(2 * Math.PI * f * n / rate);
>         im -= frame[n] * Math.Sin(2 * Math.PI * f * n / rate);
>     }
>     Console.WriteLine($"{f,5} Hz energy: {Math.Log10(1e-9 + re * re + im * im),6:0.0} (log10)");
> }
> ```
>
> The energy peaks near 440 Hz. With only 400 samples, nearby frequencies (400, 480 Hz) also show energy: a 25 ms
> frame cannot separate frequencies closer than about 40 Hz. That is the time/frequency trade-off every
> spectrogram makes.

## Going deeper

- 📚 [Whisper paper (section 2.2, model)](https://arxiv.org/abs/2212.04356)
- 📚 [whisper.cpp: `whisper_pcm_to_mel` and the mel filters](https://github.com/ggml-org/whisper.cpp)
- 📚 [MDN: Visualizations with Web Audio API (frequency data)](https://developer.mozilla.org/en-US/docs/Web/API/Web_Audio_API/Visualizations_with_Web_Audio_API)
- 📚 [Mel scale (Wikipedia)](https://en.wikipedia.org/wiki/Mel_scale)

## Self-check

1. How many spectrogram frames does Whisper see for 30 seconds of audio, and why?
   <details><summary>Answer</summary>3000: one frame every 10 ms (hop of 160 samples at 16 kHz), each computed over 25 ms.</details>
2. Why is 16 kHz enough for speech recognition?
   <details><summary>Answer</summary>A 16 kHz signal holds frequencies up to 8 kHz (Nyquist), and the information in speech is mostly below that.</details>
3. What does the mel scale change, and why?
   <details><summary>Answer</summary>It spaces frequency bands the way hearing perceives pitch: narrow bands at low frequencies, wide at high ones. More detail where speech differences are audible.</details>
4. Why does Earshot cap transcription chunks at 28 seconds?
   <details><summary>Answer</summary>Whisper's encoder takes a fixed 30-second spectrogram (3000 frames). A chunk of ≤ 28 s fits in one window with a margin.</details>
5. How many mel filters does Earshot's default model use?
   <details><summary>Answer</summary>128: the default `large-v3-q5_0` belongs to the large-v3 family, which uses 128 mel bins instead of 80.</details>

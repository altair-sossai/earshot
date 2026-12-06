# Sampling and PCM

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** digital audio is a list of numbers, each one the height of the sound wave measured at a
> regular instant (a *sample*); storing those numbers as they are, one after another, is called PCM.

## The problem it solves

Sound is a continuous change of air pressure. A computer stores only discrete numbers. To record, process and play
sound, we need a way to turn the continuous wave into numbers **without losing what matters**, and back again.
Sampling decides *when* we measure; quantization decides *how precisely*; PCM is the simplest way to store the
result.

## Analogy

> 💡 **Analogy.** A film camera does not record motion: it takes 24 still photos per second, and your brain sees
> movement. Sampling does the same with sound: 16,000 "photos" of the wave's height per second. If something moves
> too fast for the frame rate (a spinning wheel), the film shows it wrong — the wheel seems to turn backwards. That is
> **aliasing**, and audio has it too. Where the analogy stops: a sound wave sampled fast enough can be rebuilt
> **exactly** (not just "looks smooth"), which is the point of the Nyquist rule below.

## How it works

### Sampling

Measure the signal every 1/*f*ₛ seconds, where *f*ₛ is the **sample rate**. At 16 kHz (Earshot's tracks) that is
every 62.5 microseconds.

**Nyquist–Shannon:** a signal containing only frequencies below *f*ₛ/2 can be rebuilt exactly from its samples.
*f*ₛ/2 is the **Nyquist frequency**: 8 kHz for Earshot's tracks. Anything above it must be filtered out **before**
sampling (or before reducing the rate), otherwise it folds back as a false lower frequency: a tone at *f* > *f*ₛ/2
appears at |*f*ₛ − *f*| (for *f* between *f*ₛ/2 and *f*ₛ).

### Quantization

Each sample is rounded to a number with a fixed precision, the **bit depth**:

| Format | Range | Steps | Bytes |
|---|---|---|---|
| unsigned 8-bit | 0 … 255 (128 = zero) | 256 | 1 |
| signed 16-bit | −32,768 … 32,767 | 65,536 | 2 |
| signed 24-bit | −8,388,608 … 8,388,607 | 16.7 million | 3 |
| signed 32-bit | −2³¹ … 2³¹−1 | 4.3 billion | 4 |
| 32-bit IEEE float | −1.0 … 1.0 by convention (can exceed) | ~24 bits of precision | 4 |

Each bit adds about 6 dB of dynamic range: 16 bits ≈ 96 dB.

### PCM, frames and interleaving

**PCM** (pulse-code modulation) is the raw list of quantized samples. With several **channels**, the samples of one
instant form a **frame**, and frames follow each other: `L R L R ...` (interleaved). The **block align** is the size
of a frame in bytes, and the **byte rate** is `sample rate × block align`.

### A worked example with Earshot's real formats

A shared-mode microphone on Windows commonly delivers 48 kHz, 2 channels, 32-bit float (*illustrative*; Earshot logs
the real format at each start). Earshot's track is 16 kHz, 1 channel, 16-bit integer.

| | Device (illustrative) | Earshot's track |
|---|---|---|
| Sample rate | 48,000 Hz | 16,000 Hz |
| Channels | 2 | 1 |
| Sample type | float32 | int16 |
| Block align | 8 bytes | 2 bytes |
| Byte rate | 384,000 B/s | 32,000 B/s |
| 100 ms | 4,800 frames = 38,400 bytes | 1,600 samples = 3,200 bytes |

Converting one frame: left = 0.25, right = 0.35 (floats). Downmix: (0.25 + 0.35) / 2 = 0.30. After resampling,
suppose a 16 kHz sample is 0.30. To int16: 0.30 × 32,767 = 9,830.1 → 9,830 → bytes `66 26` (little-endian:
9,830 = 0x2666). Reading back: 9,830 / 32,768 = 0.29999.

```mermaid
flowchart LR
    A["bytes from WASAPI<br/>float32 L,R,L,R..."] -->|"SampleConverter.ToMono<br/>average channels"| B["float mono<br/>48 kHz"]
    B -->|"WDL resampler<br/>low-pass + interpolate"| C["float mono<br/>16 kHz"]
    C -->|"× 32767, clamp,<br/>(short)"| D["int16 little-endian<br/>me.wav"]
    D -->|"PcmTrackReader<br/>÷ 32768"| E["float[] for Whisper"]
```

### Integer formats, decoded

From [`SampleConverter.ReadSample`](../../../../src/Earshot.Core/Audio/SampleConverter.cs):

```csharp
4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
1 => (bytes[0] - 128) / 128f,
```

- **Little-endian**: the least significant byte comes first. WAV and Windows audio are always little-endian.
- **24-bit**: shift the three bytes into the top of a 32-bit int so the sign bit lands in bit 31, then divide by 2³¹.
- **8-bit is unsigned**: 128 is the middle, so subtract 128 first.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) | Decodes any integer/float PCM buffer and downmixes it to mono floats; recognizes float hidden in `WAVE_FORMAT_EXTENSIBLE`. |
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Resamples to 16 kHz and writes int16 PCM; `SampleRate = 16000` is Earshot's reference rate. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Reads int16 PCM back as floats by sample index or by time (rounded down to a whole sample). |
| [`WavFile`](../03-modules/core-audio.md#wavfile) | Cuts and clips on whole frames (`BlockAlign`); converts other files to 16 kHz mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Adds aligned PCM tracks sample by sample; resamples to 32 kHz for MP3. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md) | Gives Whisper 16 kHz float samples read from the tracks. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md) | Works on the float samples in 30 ms frames (480 samples at 16 kHz). |

## 🧪 Try it

Save as `alias.cs` and run `dotnet run alias.cs` (.NET 10 or later). It samples a 10 kHz and a 6 kHz sine at 16 kHz
and prints the first samples side by side:

```csharp
const int rate = 16000;
for (var n = 0; n < 8; n++)
{
    var tenK = Math.Sin(2 * Math.PI * 10000 * n / rate);
    var sixK = Math.Sin(2 * Math.PI * 6000 * n / rate);
    Console.WriteLine($"n={n}  10 kHz: {tenK,7:F3}   6 kHz: {sixK,7:F3}");
}
```

The two columns have the same magnitudes with opposite signs: at 16 kHz, a 10 kHz tone **is** a (phase-inverted)
6 kHz tone. Nothing after sampling can tell them apart — which is why the filter must come first.

## Going deeper

- 📚 [Nyquist–Shannon sampling theorem](https://en.wikipedia.org/wiki/Nyquist%E2%80%93Shannon_sampling_theorem) (Wikipedia)
- 📚 [WAVEFORMATEX structure](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) and [WAVEFORMATEXTENSIBLE](https://learn.microsoft.com/windows/win32/api/mmreg/ns-mmreg-waveformatextensible) (Microsoft Learn)
- 📚 [Pulse-code modulation](https://en.wikipedia.org/wiki/Pulse-code_modulation) (Wikipedia)
- 📚 [Digital audio](../02-fundamentals/01-digital-audio.md) — the fundamentals page of this wiki.

## Self-check

1. What is the Nyquist frequency of Earshot's tracks, and what does it mean for speech?
   <details><summary>Answer</summary>8 kHz (half of 16 kHz). Frequencies up to 8 kHz are kept, which covers what
   makes speech intelligible; higher ones are filtered out.</details>
2. How many bytes does one second of a 44.1 kHz stereo 16-bit file take?
   <details><summary>Answer</summary>44,100 × 2 × 2 = 176,400 bytes.</details>
3. Why does `SampleConverter` divide int16 by 32,768 but `TrackWriter` multiply by 32,767?
   <details><summary>Answer</summary>Reading: dividing by 32,768 maps −32,768 exactly to −1.0. Writing: multiplying by
   32,767 maps +1.0 to the largest positive int16; values beyond are clamped. The tiny asymmetry (0.003 %) is
   inaudible.</details>
4. A 24-bit sample is stored as bytes `00 00 80`. What value is it?
   <details><summary>Answer</summary>Shifted to `0x80000000` = −2,147,483,648 → −1.0, the most negative value
   (full scale).</details>
5. Why must a cut in a PCM file fall on a multiple of the block align?
   <details><summary>Answer</summary>Otherwise the next frame starts in the middle of a sample or of another channel:
   samples are misread (noise) or channels swap.</details>

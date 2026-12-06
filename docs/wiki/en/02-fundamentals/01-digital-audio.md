# Digital audio

[← Glossary](../01-overview/04-glossary.md) · [Home](../README.md) · Next: [Windows audio and WASAPI →](02-windows-audio-and-wasapi.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

This page teaches, from zero, how sound becomes numbers in a computer, and then shows exactly how Earshot uses
each idea. If you know C# but never worked with audio, read it before the [Audio](../03-modules/core-audio.md)
module. Each section ends with **In Earshot**, pointing to the code. The concept pages
[Sampling and PCM](../08-concepts/sampling-and-pcm.md), [WAV file format](../08-concepts/wav-file-format.md),
[RMS and decibels](../08-concepts/rms-and-decibels.md) and [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md)
go deeper on single topics.

## 1. Sound is a pressure wave

When you speak, your vocal cords push air back and forth. The air pressure at your listener's ear goes slightly
up and down around the normal atmospheric pressure, hundreds or thousands of times per second. That variation
**is** sound. A microphone turns it into a voltage that goes up and down the same way.

Two numbers describe a simple wave:

- **Frequency**: how many full cycles per second, in hertz (Hz). A low male voice has its fundamental around
  100 Hz; the consonants "s" and "f" have energy up to 8 kHz and beyond. Human hearing covers roughly 20 Hz to
  20 kHz (less with age).
- **Amplitude**: how far the pressure moves from the middle. Bigger amplitude = louder.

Real sound (speech, music) is a sum of many frequencies at once, changing all the time. On a graph of pressure
against time it is a wiggly line, the **waveform**.

```
pressure
  ^      _          _          _
  |    /   \      /   \      /   \       one cycle = 1/frequency seconds
  |---/-----\----/-----\----/-----\----> time
  |          \_/        \_/        \_/
```

## 2. Sampling: measuring the wave at regular instants

A computer cannot store a continuous line. It **samples** it: it measures the voltage at regular instants and
keeps the list of measurements. Each measurement is a **sample**. The number of samples per second is the
**sample rate**.

```
voltage                 •
  ^          •       •     •
  |       •             ·      •           • = a sample, taken every 1/16000 s at 16 kHz
  |----•-------------------------•-------> time
  |  •                              •
```

### The Nyquist rule

A sample rate of *f*ₛ can only represent frequencies **below *f*ₛ / 2** (the *Nyquist frequency*). Intuitively, you
need at least two samples per cycle (one up, one down) to see a wave at all.

| Sample rate | Highest frequency it can hold | Typical use |
|---|---|---|
| 8,000 Hz | 4 kHz | Classic telephone |
| **16,000 Hz** | **8 kHz** | **Speech recognition (Whisper), wideband VoIP — Earshot's tracks** |
| 32,000 Hz | 16 kHz | Earshot's MP3 export (an encoder requirement, see section 12) |
| 44,100 Hz | 22.05 kHz | Audio CD |
| 48,000 Hz | 24 kHz | Video, most PC sound cards, Windows' usual shared-mode rate |

### Aliasing

What happens to a frequency **above** Nyquist? It does not disappear: it shows up disguised as a lower
frequency. A 10 kHz tone sampled at 16 kHz produces the samples of a 6 kHz tone (16 − 10 = 6; for a sine wave they
come out inverted, which the ear does not notice). This
is **aliasing**, and once it is in the samples it cannot be removed. That is why every converter filters away the
frequencies above Nyquist **before** sampling (an *anti-aliasing filter*), and why resampling to a lower rate
needs a filter too (section 8).

**In Earshot:** the tracks are 16 kHz (`TrackWriter.SampleRate = 16000`), so they hold everything up to 8 kHz.
That covers the frequencies that make speech intelligible; section 11 explains the choice.

## 3. Quantization and bit depth

Each sample is a number. How precise? That is the **bit depth**.

- **16-bit integer**: values from −32,768 to +32,767. 65,536 steps.
- **24-bit integer**: about 16.7 million steps. Used by studio interfaces.
- **32-bit float**: a floating-point number, by convention between −1.0 and +1.0 for full scale. Values above 1.0
  can be stored temporarily (useful while mixing), but must be brought back before converting to integers.

Rounding the true value to the nearest step adds a small error, the **quantization noise**. Each extra bit halves
it, which is about 6 dB less noise per bit (decibels: [RMS and decibels](../08-concepts/rms-and-decibels.md)).
So 16 bits give a dynamic range of about 96 dB between the loudest possible sound and the noise floor — far more
than a meeting needs.

**Clipping** is what happens when a value goes past full scale: it is cut at the maximum. The waveform gets a flat
top, which sounds like a harsh crackle. Converting a float above 1.0 to `short` without a clamp is worse: the cast
**wraps around** to a large negative number, a loud click.

**In Earshot:** the tracks are 16-bit. `TrackWriter.WritePcm` clamps before the cast:

```csharp
var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
```

## 4. Channels, frames and interleaving

A **channel** is one independent signal: mono has one, stereo two (left, right), surround more. A **frame** is
one sample of every channel at the same instant. Audio APIs deliver channels **interleaved**: the bytes go
L R L R L R...

```
stereo, 16-bit:  | L0 lo | L0 hi | R0 lo | R0 hi | L1 lo | L1 hi | R1 lo | R1 hi | ...
                 |<-------- frame 0 -------->|<-------- frame 1 -------->|
```

The **block align** is the size of one frame in bytes: `channels × bytes per sample` (stereo float32: 2 × 4 = 8
bytes). It is the unit you must always cut audio on: cutting in the middle of a frame swaps left and right, or
reads half a sample.

**In Earshot:** `SampleConverter.ToMono` reads frame by frame (`frameSize = bytesPerSample * channels`), and
`WavFile.Truncate` and `WriteClip` round every cut down to a whole `BlockAlign`.

## 5. PCM: integer and float

**PCM** (pulse-code modulation) simply means "the samples themselves, one after another, uncompressed". A WAV file
almost always holds PCM. The two flavours you meet on Windows:

| | Integer PCM | IEEE float PCM |
|---|---|---|
| Typical size | 16-bit (2 bytes) | 32-bit (4 bytes) |
| Full scale | −32,768 … 32,767 | −1.0 … 1.0 |
| Where | WAV files, Whisper's input | Windows' audio engine, most capture devices in shared mode |
| Convert to the other | int16 ÷ 32,768 → float | float × 32,767 → int16 (clamp first) |

Floats are easier to compute with (adding two tracks is just `a + b`; no overflow), integers are compact and
universal. Programs typically **compute in float and store in integers**. Earshot does exactly that.

> 🔎 **Inside: how the format is announced.** A Windows audio format is a `WAVEFORMATEX` structure: format tag,
> channels, sample rate, average bytes per second, block align, bits per sample. For more than two channels or
> more than 16 bits, Windows uses `WAVEFORMATEXTENSIBLE`, whose tag just says "extensible" and whose real type is a
> GUID in a `SubFormat` field (`00000003-0000-0010-8000-00aa00389b71` for float, `00000001-...` for integer PCM).
> NAudio exposes these as `WaveFormat` and `WaveFormatExtensible`. Forgetting the extensible case is a classic bug:
> you would read float bytes as integers and get loud noise. `SampleConverter.IsFloat` checks both.

**In Earshot:** [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) reads int8, int16, int24, int32,
float32 and float64 and produces floats; `TrackWriter` writes int16; `PcmTrackReader.Read` reads int16 back as
floats (÷ 32,768) for Whisper and the speaker models.

## 6. Data rate: how big is audio?

Uncompressed size is simple arithmetic: **sample rate × channels × bytes per sample**.

| Format | Bytes per second | Per hour |
|---|---|---|
| 16 kHz, mono, 16-bit (Earshot's track) | 16,000 × 1 × 2 = 32,000 | 115.2 MB |
| Two such tracks (`me.wav` + `others.wav`) | 64,000 | 230.4 MB |
| 48 kHz, stereo, float32 (a typical capture format, *illustrative*) | 48,000 × 2 × 4 = 384,000 | 1.38 GB |
| MP3 at 48 kbps (Earshot's export) | 6,000 | 21.6 MB |

The README gives "about 230 MB per hour of meeting (two 16 kHz tracks)" and "about 21 MB per hour" for the MP3:
the same numbers.

## 7. Downmixing: from stereo to mono

To make mono from several channels, average them: `mono = (L + R) / 2`. Not the sum: two loud channels would add up
past full scale. Averaging has one known weakness: if the two channels are opposite (`L = −R`, unusual in real
recordings), they cancel to silence.

Why mono at all? Speech recognition does not need direction, and the loopback of a meeting app is the same voice on
both channels anyway. Mono halves the size and the processing.

**In Earshot:** `SampleConverter.ToMono` averages the channels of each capture buffer as it arrives.
`WavFile.MonoMixProvider` does the same when converting an existing file (`earshot transcribe some.mp3`).

## 8. Resampling

**Resampling** converts audio from one sample rate to another: 48,000 → 16,000 samples per second.

Why not just keep one sample out of three? Because of aliasing (section 2): the 48 kHz signal may contain energy
between 8 and 24 kHz (cymbals, the hiss of an "s", electronic noise). Dropping samples would fold all of it down
into the 0–8 kHz range, as audible noise. A correct resampler first **low-pass filters** away everything above the
new Nyquist (8 kHz), then computes the new samples. When the ratio is not a whole number (44.1 → 16 kHz), it
must also **interpolate** values between the original samples.

> 💡 **Analogy.** Shrinking a photo to a third of its size. Taking every third pixel makes fine stripes turn into
> ugly moiré patterns (that is aliasing in images). A good resize blurs slightly first, then picks pixels. Where the
> analogy stops: in audio the "blur" is a precise filter designed to keep everything below 8 kHz untouched.

A resampling filter needs a few samples of the future to compute the present one, so a resampler holds a small
amount of audio inside (its *latency*) and returns it later.

**In Earshot:** NAudio's `WdlResamplingSampleProvider` (a managed port of the WDL resampler) converts every
capture to 16 kHz in `TrackWriter`, every imported file in `WavFile.ConvertToWhisperFormat`, and the 16 kHz mix to
32 kHz for the MP3 in `MeetingAudioExporter`. It is a *pull* component (`ISampleProvider.Read`); because capture
*pushes* buffers, `TrackWriter` feeds it through a small queue
([`SampleQueue`](../03-modules/core-audio.md#samplequeue-nested)). When the device already runs at 16 kHz, the
resampler is skipped.

## 9. Clocks and drift

Here is a fact that surprises most programmers: **every audio device has its own clock**. A sound card's "48 kHz"
comes from a quartz crystal on that card. Your USB headset has another crystal. They are never exactly equal: a
typical crystal is off by tens of parts per million (*illustrative*: 50 ppm). The computer's own timer
(`Stopwatch`, based on `QueryPerformanceCounter`) is a third clock.

Over a long recording this adds up. At 50 ppm (*illustrative*), one hour is 3,600 s × 0.00005 = 0.18 s of
difference. Two tracks recorded from two devices and simply written one sample after another will **drift**
apart, a little more every minute.

There is a second, much bigger, problem specific to **loopback** capture (recording what the speakers play):
Windows sends **no data at all** while nothing is playing. If you write only what you receive, a 1-hour meeting
in which the others talked for 20 minutes gives a 20-minute file. Every timestamp after the first silence is
wrong.

The solution: **one reference clock**, and every track measured against it.

```mermaid
flowchart LR
    SW["Stopwatch<br/>(shared clock)"] --> M["me.wav writer:<br/>expected = clock × 16000"]
    SW --> O["others.wav writer:<br/>expected = clock × 16000"]
    MIC[microphone buffers] --> M
    LB["loopback buffers<br/>(none while silent)"] --> O
    T["timer, every 2 s"] -->|"pad with zeros<br/>up to the clock"| O
```

**In Earshot:** `DualTrackRecorder` starts one `Stopwatch` before both captures and gives both `TrackWriter`s the
function `() => _clock.Elapsed`. When a buffer arrives, the writer computes how many samples the file *should* have
now (`clock × 16000`) and, if it would still be more than **300 ms** behind after this buffer, writes zeros first:

```csharp
var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
var expected = (long)(_clock().TotalSeconds * SampleRate);
var gap = expected - (SamplesWritten + incoming);
if (gap > GapTolerance.TotalSeconds * SampleRate)
{
    WriteSilence(gap);
}
```

And a timer pads `others.wav` every 2 seconds while the loopback is silent. At `Stop`, both files are padded to
the same final clock time. The result: sample *n* of `me.wav` and sample *n* of `others.wav` are the same instant,
and timestamp `[00:12:31]` in the transcript is 12 min 31 s into either file. That is what makes the mix "just
adding" and the echo filter (which compares the two tracks) possible.

> ⚠️ **Watch out.** This scheme corrects a track that falls **behind** the clock (by inserting silence), not one
> that runs **ahead** of it. A device clock slightly faster than the `Stopwatch` makes its track a little longer
> than the clock, and nothing trims it. With ordinary crystals that is a fraction of a second per hour.

> 🔎 **Inside: sleep and hibernation.** The `Stopwatch` kept counting while the computer slept (commit `d6fa32d`
> found this: on wake-up the tracks were padded with the whole pause in silence). The engine now notices a gap of
> more than 60 s between its checks, ends the meeting at the last check and cuts the padding off with
> `WavFile.Truncate`. See [Pipeline](../03-modules/core-pipeline.md).

## 10. Silence

"Silence" means different things:

- **Digital silence**: samples that are exactly zero. Earshot writes them on purpose to fill gaps
  (`TrackWriter.WriteSilence` writes a cleared byte buffer).
- **Room silence**: a microphone in a quiet room never gives zeros. There is always some noise (fan, electronics),
  maybe at 1 % of full scale (*illustrative*).
- **"No speech"**: what a transcriber cares about. Music, typing or a cough are not silence but are not speech either.

To measure loudness you can use the **peak** (largest absolute sample in a block — cheap, good for meters) or the
**RMS** (root mean square, the square root of the average of the squares — closer to how loud something feels).
Both are usually expressed in decibels relative to full scale (dBFS). See
[RMS and decibels](../08-concepts/rms-and-decibels.md).

**In Earshot:**

| Use | Measure | Where |
|---|---|---|
| Level meters (dashboard, `earshot record`, the app's Home page) | Peak of the last buffer, 0..1 | `TrackWriter.Level` |
| Speech detection, normally | Silero VAD, a neural network | [Transcription](../03-modules/core-transcription.md), [Voice activity detection](../08-concepts/voice-activity-detection.md) |
| Speech detection when the VAD model is missing | RMS over 30 ms frames, threshold 0.01 (−40 dBFS) | `EnergySpeechDetector` |
| Gap filling | Exact zeros | `TrackWriter.WriteSilence`, `PadToClock` |

## 11. Why 16 kHz, mono, 16-bit for speech

Earshot stores every track as **16 kHz mono 16-bit PCM WAV**. Four reasons:

1. **It is what Whisper takes.** Whisper's models are trained on 16 kHz audio and turn it into a log-mel
   spectrogram ([Spectrogram and mel scale](../08-concepts/spectrogram-and-mel.md)). Any other rate would have to
   be converted anyway. The speaker models (sherpa-onnx) and Silero VAD also work at 16 kHz.
2. **Speech fits in 8 kHz.** Most of the information that makes words intelligible lies below 8 kHz; the
   telephone managed with less than 4 kHz. Going higher only stores more noise.
3. **Size.** 115 MB per hour per track, versus over a gigabyte for the device's native format.
4. **One format everywhere.** Live transcription, diarization, voice prints, clips and exports all read the same
   files with one reader (`PcmTrackReader.OpenWhisperTrack`, which refuses any other rate).

The conversion happens **while recording**, buffer by buffer, so nothing needs converting after the meeting and
the live transcription can read the file as it grows.

## 12. Compression and MP3, briefly

A WAV of PCM is **uncompressed**. Compression comes in two kinds:

- **Lossless** (FLAC, ZIP): the original samples come back bit for bit. Typically half the size for speech
  (*illustrative*).
- **Lossy** (MP3, AAC, Opus): throws away what a listener is unlikely to notice, using a model of human hearing
  (*psychoacoustics*: a loud sound hides quieter sounds at nearby frequencies; very high and very quiet details are
  barely heard). Far smaller, but the original samples are gone forever.

An MP3 encoder cuts the audio into frames, analyses frequencies, decides how many bits each frequency band deserves,
and stores the result at a chosen **bitrate** (bits per second). MP3 (MPEG-1 Layer III) supports a fixed set of sample
rates: 32, 44.1 and 48 kHz (MPEG-2 extensions add lower ones).

**In Earshot:** the WAV tracks stay lossless (they feed Whisper and can be transcribed again); the copy next to each
transcript is an MP3 for listening, made by `MeetingAudioExporter` with the **Windows** MP3 encoder through Media
Foundation: the 16 kHz mix is resampled to **32 kHz** (the lowest rate that encoder accepts, per the code comment)
and encoded at **48 kbps** mono, about 21.6 MB per hour. Details in
[MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md).

## How Earshot applies all this — the path of one buffer

```mermaid
flowchart TB
    A["Windows audio engine<br/>shared mode, e.g. 48 kHz stereo float32"] -->|"~every 10 ms (illustrative)"| B["CaptureTrack.OnData<br/>(NAudio capture thread)"]
    B --> C["TrackWriter.Write"]
    C --> D["SampleConverter.ToMono<br/>bytes → mono floats, average channels"]
    D --> E["Level = peak"]
    D --> F{"gap to the shared clock<br/>&gt; 300 ms?"}
    F -->|yes| G["WriteSilence(gap)"]
    F -->|no| H
    G --> H["SampleQueue.Enqueue"]
    H --> I["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    I --> J["WritePcm: ×32767, clamp, int16 little-endian"]
    J --> K["WaveFileWriter → me.wav / others.wav"]
    K --> L["every 5 s: Flush (header sizes updated)"]
```

| Idea | Earshot's choice | Code |
|---|---|---|
| Sample rate | 16 kHz for tracks; 32 kHz for MP3 | `TrackWriter.SampleRate`, `MeetingAudioExporter.Mp3SampleRate` |
| Bit depth | 16-bit integer on disk, float32 in memory | `TrackWriter.OutputFormat`, `SampleConverter` |
| Channels | Mono (average of the device's channels) | `SampleConverter.ToMono` |
| Resampling | WDL resampler, skipped when already 16 kHz | `TrackWriter.CreatePipeline` |
| Clock | One `Stopwatch` for both tracks; silence fills gaps over 300 ms; loopback padded every 2 s | `DualTrackRecorder`, `TrackWriter.Write`, `PadToClock` |
| Crash safety | Header sizes flushed every 5 s; repaired from the file length later | `TrackWriter.FlushPeriodically`, `WavFile.RepairHeader` |
| Loudness | Peak for meters; RMS for the fallback speech detector | `TrackWriter.Level`, `EnergySpeechDetector` |
| Compression | Lossless WAV for processing, MP3 48 kbps for listening | `MeetingAudioExporter` |

> 🧪 **Try it.** Generate a one-second 440 Hz tone as a 16 kHz mono 16-bit WAV with nothing but .NET, then play it.
> Save as `tone.cs` in an empty folder and run `dotnet run tone.cs` (.NET 10 or later):
>
> ```csharp
> using var w = new BinaryWriter(File.Create("tone.wav"));
> const int rate = 16000; var n = rate;                       // one second
> w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
> w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
> w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
> w.Write("data"u8); w.Write(n * 2);
> for (var i = 0; i < n; i++) w.Write((short)(0.5 * 32767 * Math.Sin(2 * Math.PI * 440 * i / rate)));
> w.Flush();
> Console.WriteLine($"tone.wav: {new FileInfo("tone.wav").Length} bytes");   // 32,044 = 44 + 32,000
> ```
>
> Change `440` to `10000` and play it again: you hear a **6 kHz** tone, not 10 kHz — aliasing (16 − 10 = 6).

## Self-check

1. A device delivers 48 kHz stereo float32. How many bytes is 100 ms of it, and how many samples does it become in
   Earshot's track?
   <details><summary>Answer</summary>48,000 × 0.1 = 4,800 frames × 8 bytes = 38,400 bytes. In the track: 1,600
   samples (16 kHz × 0.1 s), 3,200 bytes.</details>
2. Why can't the 16 kHz tracks contain a 9 kHz whistle correctly?
   <details><summary>Answer</summary>Nyquist: 16 kHz holds only frequencies below 8 kHz. The resampler's filter
   removes the 9 kHz whistle before downsampling (otherwise it would alias to 7 kHz).</details>
3. Why does Earshot average the channels instead of adding them?
   <details><summary>Answer</summary>Adding two full-scale channels gives 2.0, beyond full scale, which clips when
   converted to 16-bit. Averaging stays within −1..1.</details>
4. The loopback delivered nothing from second 30 to second 50. What does `others.wav` contain there, and why?
   <details><summary>Answer</summary>Zeros. The 2-second pad timer wrote silence up to the shared clock, so the
   file keeps the same timeline as `me.wav` and the meeting.</details>
5. What is the difference between peak and RMS, and which does each Earshot feature use?
   <details><summary>Answer</summary>Peak is the largest absolute sample; RMS is the square root of the mean of
   the squares (average energy). Meters use the peak (`TrackWriter.Level`); the fallback speech detector uses RMS
   over 30 ms frames.</details>
6. Why does a float sample of 1.2 need a clamp before `(short)` in C#?
   <details><summary>Answer</summary>1.2 × 32,767 = 39,320, outside `short`'s range. The unchecked cast would wrap
   to a negative value (a loud click). The clamp limits it to 32,767 (mild clipping).</details>
7. Why are the tracks converted while recording and not after the meeting?
   <details><summary>Answer</summary>So the live transcription and diarization can read the growing files in
   Whisper's format, the files are 1/12 of the native size (*for 48 kHz stereo float*), and nothing needs
   converting when the meeting ends.</details>

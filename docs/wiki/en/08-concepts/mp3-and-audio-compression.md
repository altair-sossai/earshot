# MP3 and audio compression

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** lossy codecs such as MP3 make audio files ten or more times smaller by throwing away what a
> listener is unlikely to hear, which is perfect for listening back to a meeting and wrong for anything that must
> process the original samples.

## The problem it solves

Uncompressed audio is big: Earshot's two tracks take about 230 MB per hour of meeting. Kept for 30 days, a busy
calendar fills a disk. People still want to **listen** to a meeting next to its transcript ("did she say fifteen or
fifty?"). Compression gives a file small enough to keep beside every transcript.

## Analogy

> 💡 **Analogy.** Summarizing a long email. A **lossless** summary is a ZIP file: smaller, but every word comes back.
> A **lossy** summary keeps the meaning and drops the filler: much shorter, and you cannot rebuild the exact original.
> MP3 is the lossy kind, guided by what the human ear notices. Where the analogy stops: an MP3 is decoded back into a
> full-length waveform; it sounds almost the same but every sample is slightly different.

## How it works

### Lossless versus lossy

| | Lossless (FLAC, ZIP of a WAV) | Lossy (MP3, AAC, Opus) |
|---|---|---|
| Original samples back? | Exactly | No, an approximation |
| Typical ratio for speech | ~2:1 (*illustrative*) | 10:1 and more |
| Good for | Archiving, further processing | Listening, streaming |

### How a lossy encoder decides what to drop (psychoacoustics)

1. **Cut into frames.** MP3 (MPEG-1 Layer III) processes frames of 1,152 samples.
2. **Go to the frequency domain.** A filter bank and a transform (MDCT) turn each frame into the strength of many
   frequency bands.
3. **Model the ear.** A *psychoacoustic model* estimates, per band, how much noise would go unnoticed:
   - **masking**: a loud sound hides quieter sounds at nearby frequencies (and just before and after it in time);
   - **threshold of hearing**: very quiet sounds, and very high or very low frequencies, are barely heard.
4. **Quantize coarsely where nobody will hear.** Bits go to the bands that matter; others get few or none.
5. **Pack** the result at the chosen **bitrate** (bits per second), with Huffman coding.

The decoder reverses steps 5 → 2 and gets a waveform that sounds like the original.

### Bitrate, sample rate, size

- **Bitrate** sets the size: `bytes per second = bitrate / 8`. 48 kbps → 6,000 bytes/s → **21.6 MB per hour**.
- **CBR** keeps the bitrate constant; **VBR** varies it with the content (Earshot asks the encoder for a target bitrate
  and does not configure VBR).
- **Sample rates**: MPEG-1 Layer III defines 32, 44.1 and 48 kHz (MPEG-2 and 2.5 add 8–24 kHz).
- **Encoder delay**: MP3 files usually start with a few milliseconds of extra silence added by the encoder, so an MP3
  can be very slightly offset from its source (general MP3 behaviour, *not measured for Earshot*). For listening to a
  meeting, it is imperceptible.

### Earshot's numbers

| | `me.wav` / `others.wav` | `<transcript>.mp3` |
|---|---|---|
| Content | One side each | Both sides mixed (or one side for `.me` / `.others`) |
| Format | PCM, 16 kHz, mono, 16-bit | MP3, 32 kHz, mono, 48 kbps |
| Size per hour | 115.2 MB each | about 21.6 MB |
| Used for | Whisper, diarization, voice prints, clips, re-transcription | Listening |
| Kept | Until retention (`Audio.KeepAudio`) | With the transcript, deleted together by retention |

```mermaid
flowchart LR
    A["me.wav 16 kHz"] --> M["Mix: add samples<br/>(same clock)"]
    B["others.wav 16 kHz"] --> M
    M --> R["WDL resampler → 32 kHz"]
    R --> P["ToWaveProvider16 (16-bit PCM)"]
    P --> E["MediaFoundationEncoder.EncodeToMp3<br/>48 kbps (Windows MP3 encoder)"]
    E --> F["0902-ms-teams.mp3"]
    E -.->|"fails (Windows N edition)"| W["0902-ms-teams.wav instead"]
```

Why these choices (from [`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) and
commit `18d918e`):

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;
```

- The **Windows** MP3 encoder (reached through Media Foundation) is used, so Earshot ships no MP3 library.
- 32 kHz is the lowest rate that encoder takes; upsampling the 16 kHz mix adds nothing and loses nothing.
- If Media Foundation is missing (Windows "N" editions), the export falls back to WAV.
- The WAV tracks stay **lossless** because everything that analyses audio (Whisper, VAD, speaker embeddings) works
  best on the original samples, and a passage can be transcribed again from them.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Mixes the tracks and encodes MP3 (32 kHz, 48 kbps), falls back to WAV; names `<base>.mp3`, `.me.mp3`, `.others.mp3`; `FilesOf` finds them for retention. |
| [`WavFile.ConvertToWhisperFormat`](../03-modules/core-audio.md#wavfile) | Decodes MP3/M4A/... with `MediaFoundationReader` for `earshot transcribe <file>` and for teaching a voice from a file. |
| `SessionTranscriber` ([Pipeline](../03-modules/core-pipeline.md)) | Calls the exporter when the transcript is written, or in record-only mode (base name `meeting` in the session folder, then deletes the WAVs if `Audio.KeepAudio = false`). |
| `RetentionService` ([Retention](../03-modules/core-retention.md)) | Deletes the exported audio with its transcript. |
| `TranscriptAudioTests.Mp3_audio_is_much_smaller_than_wav` | 3 s of meeting: MP3 between 1 KB and 40 KB (comment: ~18 KB), WAV 96 KB; the MP3 decodes to 2.9–3.2 s. |

Settings: `Output.TranscriptAudio` (`["Meeting"]` by default; `Me`, `Others`, any combination, `[]` = none) and
`Output.TranscriptAudioFormat` (`Mp3` or `Wav`).

## 🧪 Try it

Encode a 10-second tone the way Earshot does and compare sizes. Save as `mp3.cs`, run `dotnet run mp3.cs` (.NET 10
or later, Windows with Media Foundation):

```csharp
#:package NAudio.Wasapi@3.3.0
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

var tone = new SignalGenerator(16000, 1) { Frequency = 440, Gain = 0.3 }.Take(TimeSpan.FromSeconds(10));
WaveFileWriter.CreateWaveFile16("tone.wav", tone);

MediaFoundationApi.Startup();
using (var reader = new WaveFileReader("tone.wav"))
{
    var pcm = new WdlResamplingSampleProvider(reader.ToSampleProvider(), 32000).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, "tone.mp3", 48000);
}

Console.WriteLine($"WAV {new FileInfo("tone.wav").Length:N0} bytes, MP3 {new FileInfo("tone.mp3").Length:N0} bytes");
```

Expect about 320 KB for the WAV (10 s × 32,000 bytes) and about 60 KB for the MP3 (10 s × 6,000 bytes).

## Going deeper

- 📚 [MP3](https://en.wikipedia.org/wiki/MP3) and [Psychoacoustics](https://en.wikipedia.org/wiki/Psychoacoustics) (Wikipedia)
- 📚 [MP3 encoder (Media Foundation)](https://learn.microsoft.com/windows/win32/medfound/mp3-audio-encoder) (Microsoft Learn: supported formats)
- 📚 [Media Foundation programming guide](https://learn.microsoft.com/windows/win32/medfound/media-foundation-programming-guide) (Microsoft Learn)
- 📚 [Digital audio § 12](../02-fundamentals/01-digital-audio.md#12-compression-and-mp3-briefly)

## Self-check

1. Why does Earshot keep the WAV tracks even though it saves an MP3?
   <details><summary>Answer</summary>The MP3 is lossy: its samples differ from the original. Whisper, VAD and the speaker
   models work on the original 16 kHz PCM, and a passage can be transcribed again from it.</details>
2. How big is a 90-minute meeting's MP3 at 48 kbps?
   <details><summary>Answer</summary>48,000 / 8 = 6,000 bytes/s × 5,400 s = 32.4 MB.</details>
3. Why is the mix resampled to 32 kHz before encoding?
   <details><summary>Answer</summary>The Windows MP3 encoder accepts 32, 44.1 or 48 kHz only; 32 kHz is the smallest.</details>
4. What happens on a Windows N edition without the Media Feature Pack?
   <details><summary>Answer</summary>MP3 encoding throws; the half-written MP3 is deleted and the audio is saved as WAV
   next to the transcript instead.</details>
5. What does the psychoacoustic model decide?
   <details><summary>Answer</summary>For each frequency band of each frame, how much quantization noise can be hidden
   (by masking or below the threshold of hearing), so bits go only where the ear would notice.</details>

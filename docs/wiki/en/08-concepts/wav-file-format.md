# WAV file format

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a WAV file is a small header that describes the audio format, followed by the raw PCM
> samples, all organized as RIFF "chunks" (a 4-letter id, a 4-byte size, then the content).

## The problem it solves

Raw PCM bytes mean nothing on their own: is it 16 kHz or 48 kHz? Mono or stereo? 16-bit integers or floats? A file
format must carry that description with the data, simply enough that any program can read it. WAV, created by
Microsoft and IBM in 1991, does exactly that and nothing more, which is why it is still the universal format for
uncompressed audio — and the format Earshot records in.

## Analogy

> 💡 **Analogy.** A shipping container with a label on the door: "contents: 32,000 bytes of 16 kHz mono 16-bit
> audio". The label (header) is small; the cargo (samples) is everything else. Where the analogy stops: the label
> states the cargo's **size**, and that number can only be written when loading is finished — if the truck leaves
> early (a crash), the label is wrong. Earshot's crash handling is all about fixing that label.

## How it works

### RIFF chunks

A WAV file is a **RIFF** file (Resource Interchange File Format). Everything is a chunk:

```
offset size  content
0      4     "RIFF"
4      4     size of the rest of the file (file length − 8), little-endian uint32
8      4     "WAVE"
12     ...   chunks: each = id (4 ASCII chars) + size (uint32) + body (+ 1 pad byte if size is odd)
```

The two chunks every WAV needs:

- **`fmt `** (with a space): the format. For PCM, 16 bytes:

| Offset in body | Size | Field | Earshot's track |
|---|---|---|---|
| 0 | 2 | format tag (1 = PCM, 3 = IEEE float, 0xFFFE = extensible) | 1 |
| 2 | 2 | channels | 1 |
| 4 | 4 | sample rate | 16,000 |
| 8 | 4 | byte rate (rate × block align) | 32,000 |
| 12 | 2 | block align (channels × bytes per sample) | 2 |
| 14 | 2 | bits per sample | 16 |

- **`data`**: the samples, PCM interleaved, little-endian.

Other chunks may appear (`LIST` with metadata, `fact` for non-PCM formats); a reader must skip chunks it does not
know, using their size, and remember the pad byte after an odd-sized body.

### The canonical 44-byte header — a real dump

The bytes below were produced by NAudio 3.3.0's `WaveFileWriter` (the class and version Earshot uses) for a 16 kHz
mono 16-bit file holding 64 bytes of samples, right after a `Flush()`:

```
52 49 46 46  64 00 00 00  57 41 56 45  66 6D 74 20    "RIFF" 100 "WAVE" "fmt "
10 00 00 00  01 00 01 00  80 3E 00 00  00 7D 00 00    16 | PCM, 1 ch | 16000 Hz | 32000 B/s
02 00 10 00  64 61 74 61  40 00 00 00  ...samples...   align 2, 16 bit | "data" | 64 bytes
```

- `64 00 00 00` at offset 4 = 100 = 108 (file length) − 8.
- `80 3E 00 00` = 0x3E80 = 16,000; `00 7D 00 00` = 0x7D00 = 32,000.
- `40 00 00 00` at **offset 40** = 64 bytes of data. The samples start at offset 44.

### The two sizes and the crash problem

The RIFF size (offset 4) and the data size (offset 40 in the canonical layout) depend on how much audio there is. A
writer that records for an hour knows them only at the end. A typical writer puts zeros there at first and writes
the real values when the file is closed. If the process dies first, the header says "0 bytes of audio" while the file
holds an hour: many players then show an empty file.

Two defences, both used by Earshot:

1. **Update the header regularly** while writing. NAudio's `WaveFileWriter.Flush()` rewrites both sizes with the
   current values (seen in the dump above). `TrackWriter` flushes every 5 seconds.
2. **Repair after the fact**: the real data size is "everything from the start of the `data` body to the end of the
   file", rounded down to whole samples. `WavFile.RepairHeader` writes that.

```mermaid
flowchart TB
    A["Recording: TrackWriter writes samples"] --> B{"5 s since last flush?"}
    B -->|yes| C["WaveFileWriter.Flush():<br/>sizes at offsets 4 and 40 updated"]
    B -->|no| A
    C --> A
    A -->|"process killed"| D["File on disk: header at most ~5 s stale"]
    D --> E["Next start: session resumed"]
    E --> F["SessionTranscriber: WavFile.RepairHeader<br/>data size = length − 44, even"]
    F --> G["Whisper reads the whole track"]
```

### Limits

Sizes are unsigned 32-bit: a WAV cannot describe more than 4 GiB. At Earshot's 32,000 bytes per second, a track
reaches that after about 37 hours. (Formats such as RF64 or W64 lift the limit; Earshot does not need them.)
`RepairHeader` clamps to `uint.MaxValue` in any case.

### Reading a file while it is written

The data size in the header tells a reader how much audio to read. Another process (or another part of the same
program) can open a WAV that is still being recorded and read up to the last flushed size, **if** it opens it with
a sharing mode that tolerates a writer (`FileShare.ReadWrite`). Earshot's `PcmTrackReader` does exactly that for the
live transcription: it sees the track up to the last 5-second flush.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Writes `me.wav` / `others.wav` through `WaveFileWriter`; `FlushPeriodically` updates the sizes every 5 s. |
| [`WavFile.RepairHeader`](../03-modules/core-audio.md#wavfile) | Finds the `data` chunk and rewrites both sizes from the file length (whole 16-bit samples). Called before every transcription. |
| [`WavFile.Truncate`](../03-modules/core-audio.md#wavfile) | Reads `byteRate`/`blockAlign` from `fmt `, cuts the file at a whole block, then repairs (used to remove the silence of a sleep). |
| `WavFile.TryReadRiffHeader`, `ReadChunks`, `RiffChunk` | The minimal RIFF parser: `RIFF....WAVE` check, chunk walk with pad bytes. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Opens with `FileShare.ReadWrite \| FileShare.Delete` to read live tracks; checks PCM 16-bit mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Writes `.wav` next to the transcript when `TranscriptAudioFormat = Wav`, or when MP3 encoding fails. |
| `WavFileTests` | [`tests/Earshot.Tests/Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs): crash repair, odd chunks, AVI files, short files. |

## 🧪 Try it

Write a tiny WAV and read its header back, with nothing but PowerShell. (No Earshot data is touched.)

```powershell
$path = "$env:TEMP\header-demo.wav"
$data = [byte[]]::new(64)                                   # 32 samples of silence
$ms = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($ms)
$w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $data.Length)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
$w.Write([Text.Encoding]::ASCII.GetBytes('fmt ')); $w.Write([int]16); $w.Write([int16]1); $w.Write([int16]1)
$w.Write([int]16000); $w.Write([int]32000); $w.Write([int16]2); $w.Write([int16]16)
$w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$data.Length); $w.Write($data); $w.Flush()
[IO.File]::WriteAllBytes($path, $ms.ToArray())
$b = [IO.File]::ReadAllBytes($path)
($b[0..43] | ForEach-Object { $_.ToString('X2') }) -join ' '
"sample rate = " + [BitConverter]::ToInt32($b, 24) + ", data bytes = " + [BitConverter]::ToInt32($b, 40)
```

The header it prints is byte for byte the one NAudio wrote in the dump above. Then simulate a crash by zeroing the
data size, `[Array]::Clear($b, 40, 4); [IO.File]::WriteAllBytes($path, $b)`, and open the file in a player: it
looks empty, although the samples are still there. That is the state `RepairHeader` fixes.

## Going deeper

- 📚 [Resource Interchange File Format (RIFF)](https://learn.microsoft.com/windows/win32/xaudio2/resource-interchange-file-format--riff-) (Microsoft Learn)
- 📚 [WAVEFORMATEX](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) (the `fmt ` body)
- 📚 [WAVE PCM soundfile format](http://soundfile.sapp.org/doc/WaveFormat/) (a classic one-page description)
- 📚 NAudio's `WaveFileWriter` and `WaveFileReader` ([source on GitHub](https://github.com/naudio/NAudio))

## Self-check

1. At which offsets are the two sizes of a canonical 44-byte WAV header, and what do they count?
   <details><summary>Answer</summary>Offset 4: the RIFF size, file length − 8. Offset 40: the data size, the bytes of
   samples after offset 44.</details>
2. A WAV of Earshot's format is 1,600,045 bytes long and its data size says 0. What does `RepairHeader` write?
   <details><summary>Answer</summary>Data = 1,600,045 − 44 = 1,600,001 → rounded to whole samples 1,600,000. RIFF =
   1,600,045 − 8 = 1,600,037.</details>
3. Why must a chunk reader add one byte after an odd-sized chunk?
   <details><summary>Answer</summary>RIFF aligns chunks on 2-byte boundaries: an odd body is followed by a pad byte
   that the size does not count.</details>
4. Why can the live transcription read `me.wav` while it is recorded, and how much of it does it see?
   <details><summary>Answer</summary>`PcmTrackReader` opens with `FileShare.ReadWrite`, so the writer's handle does not
   block it. It sees as much as the header's data size, updated by the 5-second flush.</details>
5. Why is a file starting with `RIFF....AVI ` refused by `WavFile` even though it is a RIFF file?
   <details><summary>Answer</summary>`TryReadRiffHeader` also checks the form type at offset 8 is `WAVE`; an AVI is a
   different kind of RIFF.</details>

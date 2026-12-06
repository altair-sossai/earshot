# Speaker diarization

[← Speech recognition with Whisper](03-speech-recognition-with-whisper.md) · [Home](../README.md) · Next: [Language models, local and API →](05-language-models-local-and-api.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

This page teaches speaker diarization from zero, then shows exactly how Earshot does each step. The code is
explained class by class in [Diarization](../03-modules/core-diarization.md).

> 📖 **From scratch:** [Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md), [Neural network inference](../08-concepts/neural-network-inference.md).

## 1. The problem

Whisper writes *what* was said, not *who* said it. Earshot already separates **you** from **everyone else** for
free, because your microphone and the computer's sound are recorded as two tracks
([Audio](../03-modules/core-audio.md)). But in a call with four colleagues, the "Others" track mixes all four.

**Speaker diarization** answers: *who spoke when?* Its output is a list of **turns**:

```
0:00:03.0 – 0:00:05.5   speaker 0
0:00:05.5 – 0:00:08.0   speaker 1
0:00:08.4 – 0:00:12.1   speaker 0
```

The speakers are **anonymous**: "speaker 0" only means "the same voice as the other turns labelled 0". Putting a
*name* on a voice is a separate task, **speaker recognition**, which needs voices learned beforehand.

> 💡 **Analogy.** Imagine sorting a pile of unsigned letters into piles by handwriting, without knowing who wrote
> them. You can say "these five are by the same person" but not who that person is. If someone gives you a signed
> letter from Ana, you can then label the pile that matches. The analogy stops working with overlap: two people
> talking at once is like a letter written by two hands.

## 2. The three classic steps

```mermaid
flowchart LR
    A[audio] --> B["1. Segmentation<br/>where is speech?<br/>where does the speaker change?"]
    B --> C["2. Embeddings<br/>one voice print per piece"]
    C --> D["3. Clustering<br/>group similar prints"]
    D --> E[turns: start, end, speaker]
```

### Step 1 — Segmentation (pyannote segmentation 3.0)

The first network answers, for each few milliseconds: *is anyone speaking, and is it the same person as just
before, or a new one, or two at once?*

Earshot uses **pyannote segmentation 3.0** (`pyannote-segmentation-3-0.onnx`, MIT license), from the
[pyannote.audio](https://github.com/pyannote/pyannote-audio) project. It looks at **10-second windows** of 16 kHz
audio and, for each short frame, says which of up to **3 local speakers** are active, allowing **at most 2 at the
same time**. It does this with a "powerset" output: instead of three yes/no answers, it picks one of 7 classes
(nobody, A, B, C, A+B, A+C, B+C). The windows slide along the audio and overlap, so each moment is seen several
times; the results are combined.

"Local speaker A" in one 10-second window has nothing to do with "local speaker A" in the next: segmentation only
separates voices *within* a window. Connecting them across the whole audio is the job of steps 2 and 3.

### Step 2 — Speaker embeddings (WeSpeaker ResNet34)

An **embedding** (here: a **voice print**) is a list of numbers, a vector, produced by a neural network trained so
that:

- two recordings of the **same** voice give vectors pointing in nearly the **same direction**;
- **different** voices give vectors pointing in different directions;
- what is said, and the loudness, matter as little as possible.

Earshot uses a **WeSpeaker ResNet34** model trained on **VoxCeleb** (thousands of celebrities' voices from
interviews), file `wespeaker_en_voxceleb_resnet34.onnx` (CC BY 4.0). "ResNet34" is the network's shape: a 34-layer
residual convolutional network, the same family used for images, here applied to a spectrogram of the voice.

How alike two prints are is measured with **cosine similarity**: the cosine of the angle between the vectors.
1 = same direction (same voice, very likely), 0 = unrelated, negative = opposite. See
[Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md).

Inside sherpa-onnx's pipeline, a print is computed for each 10-second segmentation window and each local speaker
active in it, from the frames where that speaker talks alone (overlapped frames are left out). (These 10-second
segmentation windows are internal to sherpa-onnx; they are not Earshot's 10-*minute* diarization windows of
section 4.)

### Step 3 — Clustering, and the threshold

Now there is a bag of prints, many per real person. **Clustering** groups them without knowing how many groups
there are. sherpa-onnx uses **agglomerative hierarchical clustering**:

1. Start with each print in its own cluster.
2. Repeatedly merge the two closest clusters.
3. Stop according to either:
   - a **known number** of clusters (`num_clusters` > 0): stop when that many remain;
   - a **threshold**: stop when the closest clusters are farther apart than the threshold.

"Distance" here is **cosine distance** = 1 − cosine similarity. sherpa-onnx uses **complete linkage**: the
distance between two clusters is the distance between their two *least* alike members, so a cluster only grows
when *everyone* in it is close.

The threshold is the main knob. Earshot exposes it as `Transcription.DiarizationThreshold` (default 0.5):

| Threshold | Effect |
|---|---|
| lower (e.g. 0.3) | merging stops earlier → **more** speakers (one person may be split in two) |
| higher (e.g. 0.8) | merging goes further → **fewer** speakers (two people may be merged) |

See [Clustering](../08-concepts/clustering.md) for a worked example.

### Inside: cleaning the turns

After clustering, every frame has a speaker. Two small rules make the turns readable (Earshot's values):

- `MinDurationOn = 0.3 s`: speech segments shorter than this are dropped (a cough, a "hm").
- `MinDurationOff = 0.5 s`: a gap shorter than this between two segments of the **same** speaker is closed.

## 3. sherpa-onnx

**sherpa-onnx** (from the k2-fsa project, the "next-gen Kaldi" team) is a C++ library that runs speech models
(recognition, VAD, diarization, speaker embeddings) with **ONNX Runtime**, Microsoft's engine for running neural
networks saved in the **ONNX** format (Open Neural Network Exchange: a portable file format for trained models).
It ships a .NET package, `org.k2fsa.sherpa.onnx` (Earshot uses 2.0.3), with the native libraries inside.

For diarization it offers `OfflineSpeakerDiarization`, which does all three steps:

| sherpa-onnx type | Earshot uses it for |
|---|---|
| `OfflineSpeakerDiarizationConfig` | model paths, threads, `"cpu"` provider, clustering (`NumClusters`, `Threshold`), `MinDurationOn/Off` |
| `OfflineSpeakerDiarization.ProcessWithCallback(samples, callback, arg)` | diarize a window; the callback reports progress |
| `SpeakerEmbeddingExtractor` / `CreateStream` / `AcceptWaveform` / `Compute` | a voice print from chosen stretches of a track |

"Offline" means it sees the whole audio it is given at once (not a live stream). Everything runs **locally on the
CPU**; nothing is sent anywhere.

## 4. Windowed diarization and linking windows by voice print

Diarizing a whole 75-minute track at once took *"about 8 minutes"* after the meeting ended (commit `5ca507b`),
and it can only start once the meeting is over. Earshot instead cuts the track into **windows** of
`Transcription.DiarizationWindowMinutes` (default **10 minutes**), diarizes each window **as soon as it is
recorded** (in the background, with few threads, beside the live transcription), and **links** the windows'
speakers afterwards.

```mermaid
flowchart TB
    subgraph W1["window 0–10 min"]
        a0["speaker 0"]
        a1["speaker 1"]
    end
    subgraph W2["window 10–20 min"]
        b0["speaker 0"]
        b1["speaker 1"]
        b2["speaker 2"]
    end
    subgraph W3["window 20–25 min"]
        c0["speaker 0"]
    end
    a0 -- "cos 0.91" --- b1
    a1 -- "cos 0.88" --- b0
    b1 -- "cos 0.86" --- c0
    M["meeting: Speaker 1 = a0+b1+c0<br/>Speaker 2 = a1+b0<br/>Speaker 3 = b2"]
```

(*Illustrative* similarities.)

The problem: speaker numbers are **local to each window**. Speaker 0 of window 1 may be speaker 1 of window 2.
The solution:

1. When a window is diarized, take a **voice print for each of its speakers** (from up to 60 s of their longest
   turns; with a weaker fallback for someone who barely spoke).
2. At the end, run a second, small **agglomerative clustering** over all (window, speaker) prints
   (`SpeakerLinker`):
   - average cosine similarity between groups (average linkage);
   - **never join two speakers of the same window** (diarization already told them apart there);
   - stop when the best pair is below the **link similarity** (`1.2 − DiarizationThreshold`, so 0.7 by default),
     or, when `Transcription.Speakers` is set, when that many speakers remain.

Results reported in commit `5ca507b`, on copies of three real calls (10, 23 and 75 minutes):

- After the 75-minute call the transcript was ready **99 s** after it ended (instead of about 12 minutes); after
  the 23-minute call, 61 s.
- The speakers **agreed with whole-track diarization for 100%, 84% and 87% of the speech**, *"about as much as a
  small change of settings does (a window step of 0.15 instead of 0.1: 99%, 89%, 87%)"*.
- *"Faster embedding models and more threads were tried and dropped: they gained less than 1.5x and split people
  apart."*

Setting `DiarizationWindowMinutes = 0` restores whole-track diarization after the meeting.

## 5. From turns to transcript lines

Whisper's segments and diarization's turns are made separately and do not line up exactly. `SpeakerAssigner`
gives each Whisper segment **the speaker whose turns overlap it the most** (summing overlaps per speaker), or the
nearest turn within 1 s when nothing overlaps; otherwise the line keeps the generic label "Others".

Speakers are then numbered **in order of first appearance in the transcript**: the first remote person to speak
is "Speaker 1" (`Output.SpeakerLabelTemplate`, default `Speaker {n}`). On the microphone track of a call, people
in the room with you become "Me / Speaker 1".

## 6. Recognizing known voices

Diarization gives anonymous speakers. To put names on them, Earshot keeps a small **voice library**
(`%LOCALAPPDATA%\Earshot\voices.json`): for each person, one or more voice prints. **Only prints, never audio**,
and only on this computer (README, "Who is speaking?").

```mermaid
sequenceDiagram
    participant D as diarized track
    participant R as SpeakerRecognizer
    participant L as VoiceLibrary
    D->>R: turns per speaker
    R->>R: Sample: longest turns ≥ 1 s, up to 60 s
    R->>R: Embed → print per speaker (needs ≥ 3 s)
    R->>L: Similarity(voice, print) for every pair
    R->>R: keep pairs ≥ VoiceThreshold (0.95), most alike first, one-to-one
    R-->>D: speaker 2 → "Ana"
```

- Each speaker's print is compared with each known person's **average print** (cosine).
- Pairs below `Transcription.VoiceThreshold` (default **0.95**) are ignored. *"Calibrated on real calls: from 0.95
  no one got a wrong name; below it, different people started to."* (`EarshotOptions.cs`, commit `99ef93c`).
- Matching is **one-to-one, most alike first**: a person names at most one speaker per track.
- Named speakers do not use a number: "Ana", "Speaker 1", "Speaker 2".

After diarization, each speaker's print is also **saved with the meeting** (`others.wav.voices.json`, by label),
so a voice can later be taught from that meeting exactly as recognition saw it.

### Teaching a voice

Two ways (README):

```powershell
earshot voices add Ana --transcript E:\Earshot\2026-12-04\1400-ms-teams.md --speaker "Speaker 2"
earshot voices add Ana --audio ana.m4a     # 20 s or more of that person
```

From a transcript, `VoiceTeacher`:

1. finds the meeting's audio folder from the transcript header (`audio:`), and picks `me.wav` or `others.wav`;
2. uses the print saved with the meeting for that label, if any (no models needed);
3. otherwise reads that speaker's lines (each up to the next line, at most 20 s), finds the actual speech inside
   them with an energy detector (joining pauses under 0.3 s between words), and computes a print from up to 60 s;
4. adds it to the library, warning if the new print is already very close to someone else.

From a clip, it converts the file to 16 kHz mono and computes a print from its first 60 s.

A second sample from another meeting makes recognition more reliable: the person's prints are averaged.

## 7. How Earshot does it: summary

| Step | Who | Setting |
|---|---|---|
| Choose tracks | `SessionTranscriber.DiarizationTargets` | `Diarization` (Others), `DiarizeMicrophone` (Me) |
| Cut into windows | `SherpaSpeakerDiarizer.Windows` | `DiarizationWindowMinutes` (10) |
| Diarize a window | sherpa-onnx `OfflineSpeakerDiarization` | `DiarizationThreshold` (0.5), `Speakers` (0 = auto) |
| Diarize while recording | `LiveTranscription` → `Prediarize` | `WhileRecording` |
| Cache windows | `DiarizationCache` (`*.diarization.json`) | key = settings + model sizes |
| Link windows | `SpeakerLinker` | link similarity `1.2 − threshold` |
| Lines → speakers | `SpeakerAssigner` | `SpeakerLabelTemplate` |
| Names | `SpeakerRecognizer` + `VoiceLibrary` | `VoiceThreshold` (0.95) |
| Save prints | `MeetingVoices` (`*.voices.json`) | — |
| Teach | `VoiceTeacher` | — |

If anything in diarization fails, the transcript is still written with the generic labels: *"A diarization
failure never loses the transcript"* (`SessionTranscriber.Diarize`).

## 8. Limits

- **Overlapping speech:** segmentation allows two speakers at once, but Whisper writes one stream of text, and a
  line gets only one speaker.
- **Similar voices** can be merged; **one voice in very different conditions** (headset, then laptop mic) can be
  split.
- **Very short contributions** ("yes", "ok") may not get a reliable print or a speaker at all.
- The 0.95 recognition threshold is strict on purpose: a wrong name is worse than "Speaker 2".

## 🧪 Try it

> 🧪 **Try it.** Measure how alike two voice prints are with cosine similarity, the operation at the heart of
> linking windows and recognizing voices. Save as `cosine.cs` and run `dotnet run cosine.cs` (.NET 10 or later):
>
> ```csharp
> // The vectors are illustrative "prints"; real ones come from the WeSpeaker model.
> float[] anaMonday  = [0.9f, 0.1f, 0.3f];
> float[] anaFriday  = [0.8f, 0.2f, 0.35f];
> float[] bruno      = [0.1f, 0.9f, 0.2f];
>
> Console.WriteLine($"Ana vs Ana:   {Cosine(anaMonday, anaFriday):0.000}");
> Console.WriteLine($"Ana vs Bruno: {Cosine(anaMonday, bruno):0.000}");
>
> static float Cosine(float[] a, float[] b)
> {
>     double dot = 0, na = 0, nb = 0;
>     for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
>     return (float)(dot / Math.Sqrt(na * nb));   // same formula as VoiceLibrary.Cosine
> }
> ```
>
> Then try `earshot transcribe <a podcast clip>.mp3 --diarize --no-save --print` with
> `$env:EARSHOT_HOME` pointing to a temporary folder (it offers to download the models there first).

## Going deeper

- 📚 [sherpa-onnx speaker diarization documentation](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [sherpa-onnx repository](https://github.com/k2-fsa/sherpa-onnx)
- 📚 [pyannote segmentation 3.0 model card](https://huggingface.co/pyannote/segmentation-3.0)
- 📚 [pyannote.audio](https://github.com/pyannote/pyannote-audio)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [VoxCeleb dataset](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [ONNX](https://onnx.ai/) and [ONNX Runtime](https://onnxruntime.ai/)

## Self-check

1. What is the difference between speaker diarization and speaker recognition?
   <details><summary>Answer</summary>Diarization finds who spoke when, with anonymous labels (speaker 0, 1...). Recognition puts a known name on a voice by comparing it with voices learned before.</details>
2. What are the three steps of the classic diarization pipeline, and which model does each in Earshot?
   <details><summary>Answer</summary>Segmentation (pyannote segmentation 3.0), embeddings (WeSpeaker ResNet34 on VoxCeleb), clustering (agglomerative, in sherpa-onnx).</details>
3. You get too many speakers (one person split in two). Which setting do you change, and in which direction?
   <details><summary>Answer</summary>Raise `Transcription.DiarizationThreshold` (higher = fewer speakers), or set `Transcription.Speakers` if you know the count.</details>
4. Why does windowed diarization need voice prints for every speaker of every window?
   <details><summary>Answer</summary>Speaker numbers are local to each window. The prints are what `SpeakerLinker` compares to decide which local speakers across windows are the same person.</details>
5. Why are two speakers of the same window never linked?
   <details><summary>Answer</summary>Diarization saw both in that window and separated them; joining them would contradict that evidence.</details>
6. What does Earshot store about a known person, and where?
   <details><summary>Answer</summary>Only voice prints (vectors of numbers), never audio, in `%LOCALAPPDATA%\Earshot\voices.json` on this computer.</details>
7. Why is the recognition threshold as high as 0.95?
   <details><summary>Answer</summary>Calibrated on real calls: from 0.95 no one got a wrong name; below it, different people started to. A wrong name is worse than a number.</details>

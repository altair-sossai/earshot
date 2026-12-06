# Embeddings and cosine similarity

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** an embedding is a list of numbers a neural network produces to describe something (here, a
> voice) so that similar things get vectors pointing in similar directions, and cosine similarity measures how
> close two such directions are, from −1 to 1.

## The problem it solves

To tell whether two stretches of audio are the same person, comparing samples directly is useless: the same
person saying different words gives completely different samples. We need a description of **the voice itself**
(pitch range, timbre, accent, the shape of the vocal tract), independent of the words, the loudness and the
microphone.

A **speaker embedding** (Earshot calls it a **voice print**) is such a description: a fixed-length vector computed
by a neural network trained on thousands of speakers so that:

- the same speaker → vectors close together;
- different speakers → vectors far apart.

Then "same person?" becomes "are these two vectors close?".

## Analogy

> 💡 **Analogy.** Think of each voice as an arrow from the centre of a room. Ana's voice always points roughly
> towards the window, Bruno's towards the door. A new recording gives a new arrow; if it points near the window,
> it is probably Ana. Cosine similarity measures the angle between two arrows and ignores how long they are (how
> loud or long the recording was). Where it stops working: real embeddings have hundreds of dimensions, not three,
> and two different people *can* point in nearly the same direction.

## How it works

### The vector

Earshot's model, WeSpeaker ResNet34 trained on VoxCeleb (`wespeaker_en_voxceleb_resnet34.onnx`), turns any
amount of speech into one vector of a few hundred floats (the length is fixed by the model; Earshot never
assumes it). sherpa-onnx's `SpeakerEmbeddingExtractor` computes it: feed it audio
(`AcceptWaveform`), mark the end (`InputFinished`), and `Compute` returns the `float[]`.

### Cosine similarity

For two vectors **a** and **b**:

```
cos(a, b) = (a · b) / (|a| × |b|)
          = Σ aᵢbᵢ / ( √Σ aᵢ² × √Σ bᵢ² )
```

| Value | Meaning |
|---|---|
| 1 | same direction |
| 0 | perpendicular: unrelated |
| −1 | opposite direction |

Earshot's implementation (`VoiceLibrary.Cosine`):

```csharp
double dot = 0, na = 0, nb = 0;
for (var i = 0; i < a.Length; i++)
{
    dot += a[i] * b[i];
    na += a[i] * a[i];
    nb += b[i] * b[i];
}

return na == 0 || nb == 0 ? 0 : (float)(dot / Math.Sqrt(na * nb));
```

(It returns 0 when the lengths differ or a vector is all zeros.)

**Worked example** (from the test `Voices_less_alike_than_the_threshold_stay_apart`):

```
a = [1, 0]        b = [0.6, 0.8]
a · b = 1·0.6 + 0·0.8 = 0.6
|a| = 1, |b| = √(0.36 + 0.64) = 1
cos = 0.6
```

### Normalizing

Dividing a vector by its length makes it a **unit vector** (length 1). Then the cosine is just the dot product.
Earshot normalizes:

- every print added to the voice library (`VoiceLibrary.Add`): `[3, 4]` is stored as `[0.6, 0.8]` (test
  `Keeps_voices_by_name_across_loads`);
- every print before linking windows (`SpeakerLinker.Normalize`), so it can use the plain dot product.

### Averaging several samples

A person taught twice has two prints. `VoiceLibrary.Similarity` sums them (same direction as their average) and
compares the new print with that. Because each stored sample is a unit vector, each counts equally. Test
`Similarity_is_the_cosine_to_the_average_print`: samples `[1, 0]` and `[0, 1]` → sum `[1, 1]`; a print `[1, 1]`
scores 1.0, a print `[1, 0]` scores 0.707.

### Thresholds in Earshot

Two different thresholds, for two different jobs:

```mermaid
flowchart LR
    A[voice print] --> B{"compared with"}
    B -->|"another window's speaker"| C["link if average cos ≥ 0.7<br/>(1.2 − DiarizationThreshold)"]
    B -->|"a known person"| D["name if cos ≥ 0.95<br/>(VoiceThreshold)"]
```

| Use | Threshold | Why that strict |
|---|---|---|
| Joining the speakers of two diarization windows (`SpeakerLinker`) | 0.7 by default (`1.2 − DiarizationThreshold`) | Both prints come from the same meeting, same microphone, same day. |
| Naming a speaker after a known person (`SpeakerRecognizer.Match`) | **0.95** (`VoiceThreshold`) | Prints from different meetings and conditions; a wrong name is worse than "Speaker 2". *"Calibrated on real calls: from 0.95 no one got a wrong name; below it, different people started to."* |

### How much speech a print needs

Too little speech gives an unreliable print. Earshot's rules:

| Rule | Value | Where |
|---|---|---|
| Minimum total speech for a print | 3 s | `SherpaVoiceEmbedder.MinSpeech` |
| Taken from at most | 60 s, longest turns first | `SpeakerRecognizer.SampleLength`, `Sample` |
| Ignoring turns shorter than | 1 s | `SpeakerRecognizer.MinTurn` |
| Fallback for linking windows only | 0.5 s total, turns ≥ 0.2 s | `SherpaSpeakerDiarizer.MinLinkSpeech`, `MinLinkTurn` |

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-and-sherpavoiceembedder) | Computes a print from chosen stretches of a track. |
| [`SpeakerRecognizer`](../03-modules/core-diarization.md#speakerrecognizer) | Picks the stretches; matches prints with known voices (≥ 0.95, one-to-one). |
| [`SpeakerLinker`](../03-modules/core-diarization.md#localspeaker-and-speakerlinker) | Normalizes and compares prints of different windows (average cosine). |
| [`VoiceLibrary`](../03-modules/core-diarization.md#knownvoice-and-voicelibrary) | Stores normalized prints per person; `Cosine`, `Similarity`. |
| [`MeetingVoices`](../03-modules/core-diarization.md#meetingvoices) | Saves each meeting speaker's print by label. |
| [`VoiceTeacher`](../03-modules/core-diarization.md#voiceproblem-voicelesson-and-voiceteacher) | Learns a print; warns when it is ≥ 0.95 close to someone else. |
| sherpa-onnx clustering ([Clustering](clustering.md)) | Uses cosine *distance* (1 − cosine) between embeddings. |

The same idea (texts as vectors, compared by cosine) is used by search engines and language models; Earshot only
uses it for voices.

## 🧪 Try it

> 🧪 **Try it.** Reproduce Earshot's recognition rule: average a person's samples, compare a new print, apply the
> 0.95 threshold. Save as `voices.cs` and run `dotnet run voices.cs`:
>
> ```csharp
> float[][] anaSamples = [Normalize([0.9f, 0.1f, 0.3f]), Normalize([0.85f, 0.15f, 0.35f])];
> float[] newSpeaker = [0.88f, 0.12f, 0.33f];
> float[] otherSpeaker = [0.6f, 0.5f, 0.4f];
>
> var sum = new float[3];
> foreach (var s in anaSamples) for (var i = 0; i < 3; i++) sum[i] += s[i];
>
> foreach (var p in new[] { newSpeaker, otherSpeaker })
> {
>     var score = Cosine(sum, p);
>     Console.WriteLine($"score {score:0.000} → {(score >= 0.95f ? "Ana" : "Speaker N")}");
> }
>
> static float[] Normalize(float[] v) { var n = MathF.Sqrt(v.Sum(x => x * x)); return v.Select(x => x / n).ToArray(); }
> static float Cosine(float[] a, float[] b)
> {
>     double dot = 0, na = 0, nb = 0;
>     for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
>     return (float)(dot / Math.Sqrt(na * nb));
> }
> ```
>
> The first speaker scores about 1.00 and becomes "Ana". The second is "fairly similar" (about 0.87) but still
> below 0.95: it stays "Speaker N". That is the
> strictness the default threshold buys.

## Going deeper

- 📚 [Cosine similarity (Wikipedia)](https://en.wikipedia.org/wiki/Cosine_similarity)
- 📚 [sherpa-onnx: speaker identification / embeddings](https://k2-fsa.github.io/sherpa/onnx/speaker-identification/index.html)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [VoxCeleb](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [Microsoft Learn: Embeddings in .NET](https://learn.microsoft.com/en-us/dotnet/ai/conceptual/embeddings)

## Self-check

1. Why does Earshot compare voices with cosine similarity rather than the distance between vectors?
   <details><summary>Answer</summary>Cosine looks only at direction, not length, so the amount or loudness of speech that produced the print matters less. (With normalized vectors the two are equivalent anyway.)</details>
2. What is cos([1, 0], [0.6, 0.8])?
   <details><summary>Answer</summary>0.6.</details>
3. Why does `VoiceLibrary.Add` normalize prints?
   <details><summary>Answer</summary>So each sample has length 1 and counts equally when a person's samples are summed (averaged) for comparison.</details>
4. Why is the threshold for naming a person (0.95) so much higher than the one for joining windows (0.7)?
   <details><summary>Answer</summary>Window prints come from the same meeting and microphone, so lower similarity already means "same person"; naming compares across meetings, and a wrong name is worse than a number. 0.95 was calibrated so no one got a wrong name.</details>
5. What is the least speech a print for recognition is made from?
   <details><summary>Answer</summary>3 seconds in total (from turns of at least 1 s); less gives `null`.</details>

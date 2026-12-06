# Clustering

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** clustering groups items that are alike without being told what the groups are; in Earshot
> it groups voice prints so that each group is one person, and a threshold (or a known count) decides when to stop
> grouping.

## The problem it solves

Diarization produces many voice prints: one per short stretch where someone speaks
([Speaker diarization](../02-fundamentals/04-speaker-diarization.md)). Nobody has said how many people there are,
nor which print belongs to whom. We need to put prints of the same voice together and keep different voices apart.
That is **clustering**: unsupervised grouping by similarity.

Earshot does it twice:

1. **inside each diarization window**, by sherpa-onnx (prints of 10-second segmentation chunks → speakers of the
   window);
2. **across windows**, by Earshot's own `SpeakerLinker` (speakers of each window → speakers of the meeting).

## Analogy

> 💡 **Analogy.** You empty a jar of mixed buttons on a table and sort them without a list of colours: start with
> each button alone, keep putting together the two piles that look most alike, and stop when the remaining piles
> are clearly different. "Clearly different" is your threshold: strict, and you end with many small piles; lax, and
> you mix navy with black. Where it stops working: buttons do not change colour; a voice on a headset and the same
> voice on a laptop microphone can look like two "colours".

## How it works

### Agglomerative (hierarchical) clustering

1. Start: every item is its own cluster.
2. Find the two **closest** clusters; merge them.
3. Repeat until a stopping rule says stop.

"Closest" needs a distance between items and a rule for the distance between **groups** (the *linkage*):

| Linkage | Distance between groups | Behaviour |
|---|---|---|
| single | the closest pair of members | long chains; can join different people through one ambiguous print |
| **complete** | the farthest pair of members | compact groups: everyone in a group is close to everyone else |
| **average** | the average over all pairs | in between |

Stopping rules:

- **threshold**: stop when the closest remaining groups are farther apart than *t*;
- **count**: stop when *k* groups remain.

### Inside sherpa-onnx

sherpa-onnx's diarization clusters the embeddings with **complete linkage** on **cosine distance**
(1 − cosine similarity, see [Embeddings and cosine similarity](embeddings-and-cosine-similarity.md)). Earshot
passes:

- `Clustering.NumClusters` = `Transcription.Speakers` when known and the track is a single window, otherwise `-1`;
- `Clustering.Threshold` = `Transcription.DiarizationThreshold` (default **0.5**), used when the count is not given.

**Worked example** (*illustrative* prints, 2-D unit vectors given by their angle; threshold 0.5):

| Print | Angle |
|---|---|
| A1 | 0° |
| A2 | 10° |
| A3 | 20° |
| B1 | 80° |
| B2 | 90° |

Cosine distance = 1 − cos(angle difference): 10° → 0.015, 20° → 0.060, 70° → 0.658, 80° → 0.826, 90° → 1.000.

| Step | Closest groups (complete linkage) | Distance | Action |
|---|---|---|---|
| 1 | {A1} {A2} | 0.015 | merge |
| 2 | {B1} {B2} | 0.015 | merge |
| 3 | {A1,A2} {A3} | max(0.060, 0.015) = 0.060 | merge |
| 4 | {A1,A2,A3} {B1,B2} | max = d(A1,B2) = 1.000 | 1.000 > 0.5 → **stop** |

Two speakers. With a threshold of 1.1, step 4 would merge too: one speaker. With 0.01, nothing merges: five
speakers. That is the knob `DiarizationThreshold` exposes: **higher = fewer speakers**.

### Inside Earshot's `SpeakerLinker`

Joining windows is also agglomerative, written in C# in
[`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs), with three differences:

- **average linkage** on cosine **similarity** (higher = closer);
- a **cannot-link constraint**: two speakers of the same window are never in one group (diarization already told
  them apart there), and a speaker without a print cannot join anyone;
- stop when the best average similarity is below `1.2 − DiarizationThreshold` (0.7 by default), or, with
  `Transcription.Speakers` set, when that many groups remain.

```mermaid
flowchart TD
    A["every (window, speaker)<br/>its own group"] --> B["for every pair of groups<br/>that may join"]
    B --> C["average cosine of<br/>all member pairs"]
    C --> D{"best ≥ 0.7?<br/>(or count not reached)"}
    D -- yes --> E[merge the best pair]
    E --> B
    D -- no --> F["number groups by<br/>first window"]
```

**Worked example** (test `A_known_number_of_speakers_joins_the_most_alike_until_it_is_reached`): three windows,
one speaker each, prints `[1,0,0]`, `[0.6,0.8,0]`, `[0,0,1]`, `count = 2`, `minSimilarity = 0.99`. The most alike
pair is the first two (cosine 0.6). Without a count, 0.6 < 0.99 would stop it; with `count = 2` it merges anyway,
giving `[0, 0, 1]`.

### Choosing the threshold

| Symptom | Change |
|---|---|
| One person appears as "Speaker 1" and "Speaker 3" | raise `DiarizationThreshold` (e.g. 0.6), or set `Speakers` |
| Two people are merged into one speaker | lower `DiarizationThreshold` (e.g. 0.4) |
| You know exactly who attends | set `Transcription.Speakers` |

Validation: `DiarizationThreshold` must be > 0 and < 2 (cosine distance lies between 0 and 2); `Speakers` 0–20.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`SherpaSpeakerDiarizer.Config`](../03-modules/core-diarization.md#cachekey-diarization-config-dispose) | Passes `NumClusters` and `Threshold` to sherpa-onnx. |
| [`SherpaSpeakerDiarizer.LinkSimilarity`](../03-modules/core-diarization.md#static-helpers) | Turns the clustering threshold into the link similarity (`1.2 − t`, clamped 0.1–0.95). |
| [`SpeakerLinker.Link`](../03-modules/core-diarization.md#localspeaker-and-speakerlinker) | Constrained average-linkage clustering of the windows' speakers. |
| [`SpeakerRecognizer.Match`](../03-modules/core-diarization.md#speakerrecognizer) | Not clustering: a greedy one-to-one *matching* of speakers to known voices. |
| [`ConfigValidator`](../03-modules/core-configuration.md) | Range checks for the threshold and the speaker count. |

## 🧪 Try it

> 🧪 **Try it.** Run complete-linkage clustering on the worked example and change the threshold. Save as
> `cluster.cs` and run `dotnet run cluster.cs`:
>
> ```csharp
> double[] angles = [0, 10, 20, 80, 90];
> foreach (var threshold in new[] { 0.01, 0.5, 1.1 })
> {
>     var groups = angles.Select((_, i) => new List<int> { i }).ToList();
>     while (groups.Count > 1)
>     {
>         var (best, a, b) = (double.MaxValue, 0, 0);
>         for (var i = 0; i < groups.Count; i++)
>             for (var j = i + 1; j < groups.Count; j++)
>             {
>                 var d = groups[i].SelectMany(x => groups[j].Select(y => Distance(angles[x], angles[y]))).Max(); // complete linkage
>                 if (d < best) (best, a, b) = (d, i, j);
>             }
>         if (best > threshold) break;
>         groups[a].AddRange(groups[b]);
>         groups.RemoveAt(b);
>     }
>     Console.WriteLine($"threshold {threshold}: {groups.Count} speaker(s)");
> }
>
> static double Distance(double a, double b) => 1 - Math.Cos((a - b) * Math.PI / 180);   // cosine distance
> ```
>
> Expected: 5, 2 and 1 speakers.

## Going deeper

- 📚 [Hierarchical clustering (Wikipedia)](https://en.wikipedia.org/wiki/Hierarchical_clustering)
- 📚 [scikit-learn: Agglomerative clustering and linkage](https://scikit-learn.org/stable/modules/clustering.html#hierarchical-clustering)
- 📚 [sherpa-onnx speaker diarization](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [sherpa-onnx source: fast-clustering.cc](https://github.com/k2-fsa/sherpa-onnx/blob/master/sherpa-onnx/csrc/fast-clustering.cc)

## Self-check

1. In agglomerative clustering, what decides when to stop?
   <details><summary>Answer</summary>A threshold (stop when the closest groups are farther than it) or a target count of groups.</details>
2. Raising `DiarizationThreshold` from 0.5 to 0.7: more or fewer speakers?
   <details><summary>Answer</summary>Fewer: merging continues to larger distances, both inside windows and (through the lower link similarity) across windows.</details>
3. What is complete linkage, and why does it suit voices?
   <details><summary>Answer</summary>The distance between two groups is the distance between their farthest members. A group only grows if everyone in it is close, which avoids chaining different people through one ambiguous print.</details>
4. What constraint does `SpeakerLinker` add that sherpa-onnx's clustering does not have?
   <details><summary>Answer</summary>Two speakers of the same window can never be joined, and a speaker without a print joins nobody.</details>
5. Is matching speakers with known voices a clustering?
   <details><summary>Answer</summary>No. `SpeakerRecognizer.Match` is a greedy one-to-one matching against fixed known voices with a threshold (0.95).</details>

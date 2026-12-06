# Hallucinations and echo

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a *hallucination* is text Whisper writes that nobody said (typically "Thanks for watching!"
> in silence), and *echo* is the other participants' voices coming out of your speakers and back into your
> microphone, so the same sentence appears twice; Earshot removes both after transcription.

## The problem it solves

Two different kinds of wrong lines end up in a raw transcript:

1. **Hallucinations.** Whisper was trained on a huge amount of internet video with subtitles. Those subtitles end
   with "Thanks for watching", "Please subscribe", "Subtitles by the Amara.org community", or mark "[Music]". Given
   silence, noise or music, the decoder still has to write *something* likely, and those phrases are very likely
   in that training data. So it writes them.
2. **Echo.** Without headphones, the other people's voices come out of the laptop speakers and into your
   microphone. Earshot records the microphone (`me.wav`) and the computer's output (`others.wav`) separately, so
   the same sentence is transcribed **twice**: once as "Others" (the clean original) and once, a bit garbled, as
   "Me".

Both look like real lines and would mislead whoever reads the transcript, or an AI summarizing it.

## Analogy

> 💡 **Analogy.** A hallucination is a stenographer who dozes off and writes the closing line of their favourite
> TV show. Echo is a stenographer in a room with a loudspeaker who writes a guest's sentence twice: once from the
> guest, once from the loudspeaker, attributing the second to you. Where it stops working: a real stenographer
> knows when they made it up; Whisper gives no reliable sign, so Earshot needs rules.

## How it works

### Hallucinations: prevent, then filter

**Prevent.** Most hallucinations come from silence. Running a **VAD** first means Whisper mostly sees speech
([Voice activity detection](voice-activity-detection.md)). Chunks are cut around speech, padded by only 250 ms.

**Filter.** What still gets through is checked by `HallucinationFilter.IsHallucination`, on each segment Whisper
returns, *before* it is kept:

1. **Normalize** the text: lower case, remove accents (Unicode decomposition, drop the combining marks), turn
   punctuation into spaces, collapse spaces. `"[Música]"` → `"musica"`, `"Amara.org"` → `"amara org"`.
2. Drop the segment if the result is **empty** (only punctuation: `"..."`).
3. Drop it if the **whole** normalized text is a known phrase (English, Portuguese, Spanish): `thanks for watching`,
   `obrigado por assistir`, `gracias por ver`, `music`, `musica`, `silencio`, `applause`...
4. Drop it if it **contains** a subtitle-credit fragment anywhere: `amara org`, `legendas pela comunidade`,
   `subtitulos realizados por`.

Only *whole segments* that are a known phrase are dropped. Rule from the code comment: *"Only unambiguous
signatures: short real utterances ("obrigado", "thank you", "tchau") are common at the end of meetings and must be
kept."* Test `Keeps_real_speech`: "Obrigado!", "Thank you.", "Tchau, pessoal." are kept.

| Text from Whisper | Normalized | Dropped? |
|---|---|---|
| `Thanks for watching!` | `thanks for watching` | yes (known phrase) |
| `[Música]` | `musica` | yes |
| `Legendas pela comunidade Amara.org` | `legendas pela comunidade amara org` | yes (known phrase and fragment) |
| `...` | *(empty)* | yes |
| `Obrigado!` | `obrigado` | **no** |
| `Thanks for watching the demo, team.` | `thanks for watching the demo team` | **no** (not the whole phrase) |

`Transcription.FilterHallucinations` (default on) turns the filter off for testing.

### Echo: same words, same time

`EchoFilter.Remove` drops a **"Me"** segment when an **"Others"** segment:

1. **overlaps it in time**, allowing 1.5 s of slack on each side (the echo arrives a little late, and Whisper's
   timestamps are approximate), **and**
2. **contains most of its words**: the share of the Me segment's (normalized) words that also appear in the Others
   segment is **≥ 0.6**.

```mermaid
flowchart LR
    A["Me segment"] --> B{"an Others segment<br/>within ±1.5 s?"}
    B -- no --> K[keep]
    B -- yes --> C{"≥ 60% of my words<br/>in theirs?"}
    C -- no --> K
    C -- yes --> D[drop as echo]
```

**Worked example** (test `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

| Track | 2–8 s |
|---|---|
| Others | "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro." |
| Me | "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro." |

The Me line has 15 words; 13 of them appear in the Others line (all but "no", "final"): 13 / 15 ≈ 0.87 ≥ 0.6 →
echo, dropped. The microphone's copy is slightly garbled (it went through a speaker and a room), which is why the
rule tolerates differences.

Only "Me" lines are ever dropped: the loopback recording ("Others") is the digital original, the microphone's copy
is the echo.

Two tests show what is **kept**: the same sentence said a minute later (`Keeps_similar_text_said_at_a_different_time`)
and a different reply that overlaps in time (`Keeps_overlapping_but_different_speech`).

> ⚠️ **Watch out.** A real short answer that repeats the other person at the same moment ("Sim." while they say
> "Sim.") is also dropped. The rule cannot tell an echo of "Sim" from your own "Sim".

`Transcription.RemoveEcho` (default on) controls it. It runs at the meeting level in `SessionTranscriber`, after
both tracks are transcribed and before diarization (so the labels are still the generic "Me" and "Others").

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`HallucinationFilter`](../03-modules/core-transcription.md#hallucinationfilter) | Known phrases and fragments, `Normalize`. |
| [`WhisperTranscriber.TranscribeRegionsAsync`](../03-modules/core-transcription.md#transcriberegionsasync-chunk-by-chunk) | Applies the filter to each segment before caching it. |
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-finding-the-chunks) | VAD first, so Whisper rarely sees silence. |
| [`EchoFilter`](../03-modules/core-transcription.md#echofilter) | Drops "Me" lines that repeat overlapping "Others" lines. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | Runs `EchoFilter` when `RemoveEcho` is on. |
| [Text normalization and search](text-normalization-and-search.md) | The same accent-stripping idea is used for transcript search. |

## 🧪 Try it

> 🧪 **Try it.** Reproduce Earshot's normalization and echo similarity. Save as `echo.cs` and run `dotnet run echo.cs`:
>
> ```csharp
> using System.Globalization;
> using System.Text;
>
> var me = Words("O cliente precisa de uma integração com a API de pagamentos no final de janeiro.");
> var others = Words("O cliente precisa de uma integração com a API de pagamentos a fim de janeiro.").ToHashSet();
> Console.WriteLine($"similarity = {(double)me.Count(others.Contains) / me.Count:0.00}  (≥ 0.60 → echo)");
> Console.WriteLine(Normalize("[Música]"));
>
> static List<string> Words(string text) => Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
>
> static string Normalize(string text)   // same steps as HallucinationFilter.Normalize
> {
>     var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
>     var b = new StringBuilder();
>     var lastWasSpace = true;
>     foreach (var c in decomposed)
>     {
>         if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
>         if (char.IsLetterOrDigit(c)) { b.Append(c); lastWasSpace = false; }
>         else if (!lastWasSpace) { b.Append(' '); lastWasSpace = true; }
>     }
>     return b.ToString().Trim();
> }
> ```
>
> Expected: `similarity = 0.87` and `musica`.

## Going deeper

- 📚 [Whisper paper (section on long-form transcription and failure modes)](https://arxiv.org/abs/2212.04356)
- 📚 [OpenAI Whisper discussions on hallucinations](https://github.com/openai/whisper/discussions)
- 📚 [Microsoft Learn: Unicode normalization (`String.Normalize`)](https://learn.microsoft.com/en-us/dotnet/api/system.string.normalize)
- 📚 [Acoustic echo (Wikipedia)](https://en.wikipedia.org/wiki/Echo_suppression_and_cancellation)

## Self-check

1. Why does Whisper write "Thanks for watching" in silence?
   <details><summary>Answer</summary>It was trained on internet video subtitles where that phrase is very common; given no speech, the decoder writes text that was likely in its training data.</details>
2. Why is "Obrigado!" kept but "Obrigado por assistir." dropped?
   <details><summary>Answer</summary>Short real thanks are common at the end of meetings; only unambiguous stock phrases (the whole segment being "obrigado por assistir") are treated as hallucinations.</details>
3. Why does the echo filter only ever drop "Me" lines?
   <details><summary>Answer</summary>The "Others" track is the digital loopback, the original. The microphone's copy of the same sentence is the echo.</details>
4. What two conditions must hold for a "Me" line to be dropped as echo?
   <details><summary>Answer</summary>An "Others" line overlaps it within 1.5 s, and at least 60% of the Me line's normalized words appear in that Others line.</details>
5. What real speech can the echo filter lose?
   <details><summary>Answer</summary>A short reply that repeats what the other person says at the same moment (e.g. both say "Sim."), which looks exactly like echo.</details>

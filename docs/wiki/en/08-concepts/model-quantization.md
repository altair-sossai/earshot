# Model quantization

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** quantization stores a neural network's weights with fewer bits each (for example about 5
> instead of 16), so the model file is about three times smaller and runs faster, at the cost of a tiny loss of
> precision.

## The problem it solves

Whisper `large-v3` has about 1.55 billion weights. Stored as 16-bit floating-point numbers (the usual format for
inference), that is 3.1 GB: the size of `ggml-large-v3.bin` in Earshot's catalog. That much has to be downloaded,
kept on disk, read at every model load, and fit in GPU memory. Most laptop GPUs have 4–8 GB, shared with
everything else.

But a weight like `0.0123456` does not need 16 bits of precision for the network to work: the network is robust to
small errors in each weight. Quantization exploits that.

## Analogy

> 💡 **Analogy.** Quantization is like storing a photo as JPEG instead of a raw file: much smaller, and to the eye
> almost identical. Where it stops working: JPEG drops details the eye does not see; quantization rounds numbers
> the network barely depends on, and nobody can predict exactly which outputs change, so it has to be measured (as
> Earshot's author did).

## How it works

### Rounding to a few levels

With 5 bits, a number can take only 2⁵ = 32 different values. The trick is to choose *which* 32 values, separately
for each small **block** of weights, so they cover that block's range well.

### ggml's `q5_0` (block of 32 weights, one scale)

whisper.cpp's ggml format groups weights in blocks of 32. For `q5_0` each block stores:

- one **scale** `d` (a 16-bit float);
- 32 integers `q` of 5 bits each (0–31).

Each weight is rebuilt as `w ≈ d × (q − 16)`. Size per block: 16 + 32 × 5 = 176 bits → **5.5 bits per weight**.

`q5_1` adds a second 16-bit number, a **minimum** `m`, and rebuilds `w ≈ d × q + m`: better for blocks whose values
are not centred on zero. Size: 16 + 16 + 160 = 192 bits → **6 bits per weight**.

**Worked example** (*illustrative* block of 4 weights instead of 32, to keep it short):

```
weights      = [0.30, -0.12, 0.05, -0.45]
largest |w|  = 0.45  →  scale d = 0.45 / 15 = 0.03   (so ±15 steps cover ±0.45)
q − 16       = round(w / d) = [10, -4, 2, -15]
stored q     = [26, 12, 18, 1]            (5-bit numbers, 0..31)
rebuilt w    = d × (q − 16) = [0.30, -0.12, 0.06, -0.45]
error        = [0, 0, 0.01, 0]
```

### File sizes in Earshot's catalog

Divide the 16-bit size by 16 and multiply by the bits per weight (some small tensors stay unquantized, so the real
files are slightly bigger):

| Model | 16-bit file | Quantized | Expected (bits/16) | Catalog size |
|---|---|---|---|---|
| large-v3 | 3.1 GB | `q5_0` (5.5 bits) | 1.07 GB | 1.1 GB |
| medium | 1.5 GB | `q5_0` (5.5 bits) | 0.52 GB | 539 MB |
| small | 488 MB | `q5_1` (6 bits) | 183 MB | 190 MB |
| base | 148 MB | `q5_1` (6 bits) | 56 MB | 60 MB |
| large-v3-turbo | 1.6 GB | `q5_0` (5.5 bits) | 0.55 GB | 574 MB |

### Does it hurt accuracy?

A little, in theory. In practice, for Whisper large-v3, the README reports: *"The unquantized `large-v3` (3.1 GB)
wrote almost the same text as `large-v3-q5_0`, more slowly."* That is why Earshot's default is
`large-v3-q5_0` (`ModelOptions.Name`), described in the catalog as *"Best accuracy, quantized. Recommended with a
GPU."*

Smaller files are also **faster**: inference is often limited by how fast weights can be read from memory, and
there are three times fewer bytes to read. The GPU unpacks each block on the fly.

```mermaid
flowchart LR
    A["trained weights<br/>16-bit floats<br/>3.1 GB"] -->|"quantize once<br/>(by whisper.cpp project)"| B["q5_0 blocks<br/>scale + 32 × 5 bits<br/>1.1 GB"]
    B -->|download| C["ggml-large-v3-q5_0.bin"]
    C -->|"inference: unpack<br/>block by block"| D["≈ same text"]
```

Earshot does not quantize anything itself: it downloads files the whisper.cpp project already quantized and
published on Hugging Face. The local language model for meeting details uses the same idea in llama.cpp's `.gguf`
files (`Q4_K_M`, `Q4_0`: about 4 bits per weight).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-and-modelcatalog) | Lists quantized and unquantized variants (`-q5_0`, `-q5_1`, plain); default `large-v3-q5_0`. |
| [`ModelDownloader`](../03-modules/core-transcription.md#modeldownloader) | Downloads the chosen `.bin` from the whisper.cpp repository on Hugging Face. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Loads whatever file is configured; the cache key includes the file name **and size**, so switching between quantized and unquantized never reuses old text. |
| `earshot models list` / `earshot models download <name> --use` | Show and switch models ([CLI](../03-modules/cli-program-and-commands.md)). |
| [Meeting details](../03-modules/core-details.md) | `.gguf` language models, 4-bit quantized. |

## 🧪 Try it

> 🧪 **Try it.** Quantize random "weights" to 5 bits in blocks of 32, as `q5_0` does, and measure the error.
> Save as `quant.cs` and run `dotnet run quant.cs`:
>
> ```csharp
> var rng = new Random(42);
> var weights = Enumerable.Range(0, 32 * 1000).Select(_ => (float)(rng.NextDouble() * 2 - 1) * 0.1f).ToArray();
> double sumError = 0, sumSquare = 0;
> for (var b = 0; b < weights.Length; b += 32)
> {
>     var block = weights.AsSpan(b, 32);
>     var max = 0f;
>     foreach (var w in block) max = Math.Max(max, Math.Abs(w));
>     var d = max / 15f;                                     // scale: ±15 steps
>     foreach (var w in block)
>     {
>         var q = Math.Clamp((int)MathF.Round(w / d) + 16, 0, 31);   // 5-bit number
>         var rebuilt = d * (q - 16);
>         sumError += Math.Abs(w - rebuilt);
>         sumSquare += Math.Abs(w);
>     }
> }
> Console.WriteLine($"average relative error: {sumError / sumSquare:P1}, size: 5.5 bits instead of 16");
> ```
>
> Expect a few percent of error per weight. The network averages over thousands of weights per output, so the
> errors mostly cancel out.

## Going deeper

- 📚 [ggml: quantization types (source)](https://github.com/ggml-org/ggml)
- 📚 [whisper.cpp: quantization](https://github.com/ggml-org/whisper.cpp#quantization)
- 📚 [whisper.cpp models on Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Hugging Face: Quantization overview](https://huggingface.co/docs/optimum/concept_guides/quantization)

## Self-check

1. How many bits per weight does `q5_0` use, and why not exactly 5?
   <details><summary>Answer</summary>5.5: each block of 32 weights stores 32 × 5 bits plus a 16-bit scale (176 bits / 32).</details>
2. Why is `ggml-large-v3-q5_0.bin` about 1.1 GB when `ggml-large-v3.bin` is 3.1 GB?
   <details><summary>Answer</summary>3.1 GB × 5.5 / 16 ≈ 1.07 GB: each 16-bit weight becomes about 5.5 bits.</details>
3. What did the README report about quantized vs unquantized large-v3?
   <details><summary>Answer</summary>The unquantized model wrote almost the same text, more slowly. Hence the quantized default.</details>
4. Why does a smaller model often run faster, not only load faster?
   <details><summary>Answer</summary>Inference is often limited by memory bandwidth (reading weights); fewer bytes per weight means less to read.</details>
5. Does Earshot quantize models?
   <details><summary>Answer</summary>No. It downloads files already quantized by the whisper.cpp project.</details>

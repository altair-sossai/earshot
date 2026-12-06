# Quantização de modelos

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** a quantização guarda os pesos de uma rede neural com menos bits cada (por exemplo, cerca de 5 em
> vez de 16), de modo que o arquivo do modelo fica umas três vezes menor e roda mais rápido, ao custo de uma perda
> minúscula de precisão.

## O problema que resolve

O Whisper `large-v3` tem cerca de 1,55 bilhão de pesos. Guardados como números de ponto flutuante de 16 bits (o
formato usual para inferência), isso dá 3,1 GB: o tamanho do `ggml-large-v3.bin` no catálogo do Earshot. Tudo isso
precisa ser baixado, mantido em disco, lido a cada carregamento do modelo e caber na memória da GPU. A maioria das
GPUs de notebook tem 4–8 GB, compartilhados com todo o resto.

Mas um peso como `0.0123456` não precisa de 16 bits de precisão para a rede funcionar: a rede é robusta a pequenos
erros em cada peso. A quantização explora isso.

## Analogia

> 💡 **Analogia.** Quantizar é como guardar uma foto em JPEG em vez de um arquivo RAW: muito menor e, a olho nu,
> quase idêntica. Onde a analogia falha: o JPEG descarta detalhes que o olho não vê; a quantização arredonda números
> dos quais a rede mal depende, e ninguém consegue prever exatamente quais saídas mudam, então isso precisa ser
> medido (como o autor do Earshot fez).

## Como funciona

### Arredondando para poucos níveis

Com 5 bits, um número só pode assumir 2⁵ = 32 valores diferentes. O truque é escolher *quais* 32 valores,
separadamente para cada pequeno **bloco** de pesos, de modo que cubram bem a faixa daquele bloco.

### O `q5_0` do ggml (bloco de 32 pesos, uma escala)

O formato ggml do whisper.cpp agrupa os pesos em blocos de 32. No `q5_0` cada bloco guarda:

- uma **escala** `d` (um float de 16 bits);
- 32 inteiros `q` de 5 bits cada (0–31).

Cada peso é reconstruído como `w ≈ d × (q − 16)`. Tamanho por bloco: 16 + 32 × 5 = 176 bits → **5,5 bits por peso**.

O `q5_1` acrescenta um segundo número de 16 bits, um **mínimo** `m`, e reconstrói `w ≈ d × q + m`: melhor para
blocos cujos valores não estão centrados em zero. Tamanho: 16 + 16 + 160 = 192 bits → **6 bits por peso**.

**Exemplo completo** (bloco *ilustrativo* de 4 pesos em vez de 32, para ficar curto):

```
weights      = [0.30, -0.12, 0.05, -0.45]
largest |w|  = 0.45  →  scale d = 0.45 / 15 = 0.03   (so ±15 steps cover ±0.45)
q − 16       = round(w / d) = [10, -4, 2, -15]
stored q     = [26, 12, 18, 1]            (5-bit numbers, 0..31)
rebuilt w    = d × (q − 16) = [0.30, -0.12, 0.06, -0.45]
error        = [0, 0, 0.01, 0]
```

### Tamanhos de arquivo no catálogo do Earshot

Divida o tamanho em 16 bits por 16 e multiplique pelos bits por peso (alguns tensores pequenos ficam sem quantizar,
então os arquivos reais são um pouco maiores):

| Modelo | Arquivo de 16 bits | Quantizado | Esperado (bits/16) | Tamanho no catálogo |
|---|---|---|---|---|
| large-v3 | 3.1 GB | `q5_0` (5,5 bits) | 1.07 GB | 1.1 GB |
| medium | 1.5 GB | `q5_0` (5,5 bits) | 0.52 GB | 539 MB |
| small | 488 MB | `q5_1` (6 bits) | 183 MB | 190 MB |
| base | 148 MB | `q5_1` (6 bits) | 56 MB | 60 MB |
| large-v3-turbo | 1.6 GB | `q5_0` (5,5 bits) | 0.55 GB | 574 MB |

### Isso prejudica a precisão?

Um pouco, em teoria. Na prática, para o Whisper large-v3, o README relata: *"O `large-v3` sem quantização (3,1 GB)
escreveu quase o mesmo texto que o `large-v3-q5_0`, mais devagar."* É por isso que o padrão do Earshot é o
`large-v3-q5_0` (`ModelOptions.Name`), descrito no catálogo como *"Best accuracy, quantized. Recommended with a
GPU."* (no app: "Melhor precisão, compactado. Recomendado com placa de vídeo.").

Arquivos menores também são **mais rápidos**: a inferência costuma ser limitada pela velocidade com que os pesos
podem ser lidos da memória, e há três vezes menos bytes para ler. A GPU desempacota cada bloco na hora.

```mermaid
flowchart LR
    A["pesos treinados<br/>floats de 16 bits<br/>3.1 GB"] -->|"quantizado uma vez<br/>(pelo projeto whisper.cpp)"| B["blocos q5_0<br/>escala + 32 × 5 bits<br/>1.1 GB"]
    B -->|download| C["ggml-large-v3-q5_0.bin"]
    C -->|"inferência: desempacota<br/>bloco a bloco"| D["≈ o mesmo texto"]
```

O Earshot não quantiza nada por conta própria: ele baixa arquivos que o projeto whisper.cpp já quantizou e publicou
no Hugging Face. O modelo de linguagem local dos detalhes da reunião usa a mesma ideia nos arquivos `.gguf` do
llama.cpp (`Q4_K_M`, `Q4_0`: cerca de 4 bits por peso).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-e-modelcatalog) | Lista as variantes quantizadas e não quantizadas (`-q5_0`, `-q5_1`, simples); padrão `large-v3-q5_0`. |
| [`ModelDownloader`](../03-modules/core-transcription.md#modeldownloader) | Baixa o `.bin` escolhido do repositório do whisper.cpp no Hugging Face. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Carrega o arquivo que estiver configurado; a chave do cache inclui o nome do arquivo **e o tamanho**, então trocar entre quantizado e não quantizado nunca reaproveita texto antigo. |
| `earshot models list` / `earshot models download <name> --use` | Mostram e trocam os modelos ([CLI](../03-modules/cli-program-and-commands.md)). |
| [Detalhes da reunião](../03-modules/core-details.md) | Modelos de linguagem `.gguf`, quantizados em 4 bits. |

## 🧪 Experimente

> 🧪 **Experimente.** Quantize "pesos" aleatórios para 5 bits em blocos de 32, como o `q5_0` faz, e meça o erro.
> Salve como `quant.cs` e rode `dotnet run quant.cs`:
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
> Espere alguns por cento de erro por peso. A rede faz médias sobre milhares de pesos para cada saída, então os erros
> em grande parte se cancelam.

## Para ir mais fundo

- 📚 [ggml: quantization types (source)](https://github.com/ggml-org/ggml)
- 📚 [whisper.cpp: quantization](https://github.com/ggml-org/whisper.cpp#quantization)
- 📚 [whisper.cpp models on Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Hugging Face: Quantization overview](https://huggingface.co/docs/optimum/concept_guides/quantization)

## Autoavaliação

1. Quantos bits por peso o `q5_0` usa, e por que não exatamente 5?
   <details><summary>Resposta</summary>5,5: cada bloco de 32 pesos guarda 32 × 5 bits mais uma escala de 16 bits (176 bits / 32).</details>
2. Por que o `ggml-large-v3-q5_0.bin` tem cerca de 1,1 GB quando o `ggml-large-v3.bin` tem 3,1 GB?
   <details><summary>Resposta</summary>3,1 GB × 5,5 / 16 ≈ 1,07 GB: cada peso de 16 bits vira cerca de 5,5 bits.</details>
3. O que o README relatou sobre o large-v3 quantizado vs não quantizado?
   <details><summary>Resposta</summary>O modelo não quantizado escreveu quase o mesmo texto, mais devagar. Daí o padrão quantizado.</details>
4. Por que um modelo menor muitas vezes roda mais rápido, e não só carrega mais rápido?
   <details><summary>Resposta</summary>A inferência costuma ser limitada pela largura de banda da memória (ler os pesos); menos bytes por peso significa menos coisa para ler.</details>
5. O Earshot quantiza modelos?
   <details><summary>Resposta</summary>Não. Ele baixa arquivos já quantizados pelo projeto whisper.cpp.</details>

# Cuantización de modelos

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** la cuantización guarda los pesos de una red neuronal con menos bits cada uno (por ejemplo, unos
> 5 en lugar de 16), de modo que el archivo del modelo es unas tres veces más pequeño y se ejecuta más rápido, a
> cambio de una pérdida diminuta de precisión.

## El problema que resuelve

Whisper `large-v3` tiene unos 1.550 millones de pesos. Guardados como números de coma flotante de 16 bits (el
formato habitual para inferencia), son 3,1 GB: el tamaño de `ggml-large-v3.bin` en el catálogo de Earshot. Todo eso
hay que descargarlo, guardarlo en disco, leerlo cada vez que se carga el modelo y hacerlo caber en la memoria de la
GPU. La mayoría de las GPU de portátil tienen 4–8 GB, compartidos con todo lo demás.

Pero un peso como `0.0123456` no necesita 16 bits de precisión para que la red funcione: la red es robusta frente a
pequeños errores en cada peso. La cuantización aprovecha eso.

## Analogía

> 💡 **Analogía.** Cuantizar es como guardar una foto en JPEG en lugar de en un archivo RAW: mucho más pequeña y, a
> simple vista, casi idéntica. Dónde deja de funcionar: JPEG descarta detalles que el ojo no ve; la cuantización
> redondea números de los que la red apenas depende, y nadie puede predecir exactamente qué salidas cambian, así que
> hay que medirlo (como hizo el autor de Earshot).

## Cómo funciona

### Redondear a unos pocos niveles

Con 5 bits, un número solo puede tomar 2⁵ = 32 valores distintos. El truco está en elegir *qué* 32 valores, por
separado para cada pequeño **bloque** de pesos, de forma que cubran bien el rango de ese bloque.

### El `q5_0` de ggml (bloque de 32 pesos, una escala)

El formato ggml de whisper.cpp agrupa los pesos en bloques de 32. Para `q5_0` cada bloque guarda:

- una **escala** `d` (un float de 16 bits);
- 32 enteros `q` de 5 bits cada uno (0–31).

Cada peso se reconstruye como `w ≈ d × (q − 16)`. Tamaño por bloque: 16 + 32 × 5 = 176 bits → **5,5 bits por
peso**.

`q5_1` añade un segundo número de 16 bits, un **mínimo** `m`, y reconstruye `w ≈ d × q + m`: mejor para los bloques
cuyos valores no están centrados en cero. Tamaño: 16 + 16 + 160 = 192 bits → **6 bits por peso**.

**Ejemplo completo** (bloque *ilustrativo* de 4 pesos en lugar de 32, para abreviar):

```
weights      = [0.30, -0.12, 0.05, -0.45]
largest |w|  = 0.45  →  scale d = 0.45 / 15 = 0.03   (so ±15 steps cover ±0.45)
q − 16       = round(w / d) = [10, -4, 2, -15]
stored q     = [26, 12, 18, 1]            (5-bit numbers, 0..31)
rebuilt w    = d × (q − 16) = [0.30, -0.12, 0.06, -0.45]
error        = [0, 0, 0.01, 0]
```

### Tamaños de archivo en el catálogo de Earshot

Divide el tamaño en 16 bits entre 16 y multiplícalo por los bits por peso (algunos tensores pequeños se quedan sin
cuantizar, así que los archivos reales son algo mayores):

| Modelo | Archivo de 16 bits | Cuantizado | Esperado (bits/16) | Tamaño en el catálogo |
|---|---|---|---|---|
| large-v3 | 3,1 GB | `q5_0` (5,5 bits) | 1,07 GB | 1,1 GB |
| medium | 1,5 GB | `q5_0` (5,5 bits) | 0,52 GB | 539 MB |
| small | 488 MB | `q5_1` (6 bits) | 183 MB | 190 MB |
| base | 148 MB | `q5_1` (6 bits) | 56 MB | 60 MB |
| large-v3-turbo | 1,6 GB | `q5_0` (5,5 bits) | 0,55 GB | 574 MB |

### ¿Empeora la precisión?

Un poco, en teoría. En la práctica, para Whisper large-v3, el README informa: *"The unquantized `large-v3` (3.1 GB)
wrote almost the same text as `large-v3-q5_0`, more slowly."* (el `large-v3` sin cuantizar escribió casi el mismo
texto que `large-v3-q5_0`, más despacio). Por eso el valor predeterminado de Earshot es `large-v3-q5_0`
(`ModelOptions.Name`), descrito en el catálogo como *"Best accuracy, quantized. Recommended with a GPU."* (la mejor
precisión, cuantizado; recomendado con GPU).

Los archivos más pequeños también son **más rápidos**: la inferencia suele estar limitada por la velocidad a la que
se pueden leer los pesos de la memoria, y hay tres veces menos bytes que leer. La GPU desempaqueta cada bloque sobre
la marcha.

```mermaid
flowchart LR
    A["pesos entrenados<br/>floats de 16 bits<br/>3,1 GB"] -->|"cuantizar una vez<br/>(por el proyecto whisper.cpp)"| B["bloques q5_0<br/>escala + 32 × 5 bits<br/>1,1 GB"]
    B -->|descarga| C["ggml-large-v3-q5_0.bin"]
    C -->|"inferencia: desempaquetar<br/>bloque a bloque"| D["≈ el mismo texto"]
```

Earshot no cuantiza nada por sí mismo: descarga archivos que el proyecto whisper.cpp ya cuantizó y publicó en
Hugging Face. El modelo de lenguaje local para los detalles de las reuniones usa la misma idea en los archivos
`.gguf` de llama.cpp (`Q4_K_M`, `Q4_0`: unos 4 bits por peso).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-y-modelcatalog) | Lista las variantes cuantizadas y sin cuantizar (`-q5_0`, `-q5_1`, sin sufijo); predeterminado `large-v3-q5_0`. |
| [`ModelDownloader`](../03-modules/core-transcription.md#modeldownloader) | Descarga el `.bin` elegido del repositorio de whisper.cpp en Hugging Face. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Carga el archivo que esté configurado; la clave de la caché incluye el nombre del archivo **y su tamaño**, así que cambiar entre cuantizado y sin cuantizar nunca reutiliza texto viejo. |
| `earshot models list` / `earshot models download <name> --use` | Muestran y cambian de modelo ([CLI](../03-modules/cli-program-and-commands.md)). |
| [Detalles de la reunión](../03-modules/core-details.md) | Modelos de lenguaje `.gguf`, cuantizados a 4 bits. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Cuantiza "pesos" aleatorios a 5 bits en bloques de 32, como hace `q5_0`, y mide el error.
> Guárdalo como `quant.cs` y ejecuta `dotnet run quant.cs`:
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
> Espera un error de unos pocos por ciento por peso. La red promedia sobre miles de pesos por salida, así que los
> errores en su mayoría se compensan.

## Para profundizar

- 📚 [ggml: tipos de cuantización (código fuente)](https://github.com/ggml-org/ggml)
- 📚 [whisper.cpp: quantization](https://github.com/ggml-org/whisper.cpp#quantization)
- 📚 [Modelos de whisper.cpp en Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Hugging Face: Quantization overview](https://huggingface.co/docs/optimum/concept_guides/quantization)

## Autoevaluación

1. ¿Cuántos bits por peso usa `q5_0`, y por qué no exactamente 5?
   <details><summary>Respuesta</summary>5,5: cada bloque de 32 pesos guarda 32 × 5 bits más una escala de 16 bits (176 bits / 32).</details>
2. ¿Por qué `ggml-large-v3-q5_0.bin` ocupa unos 1,1 GB cuando `ggml-large-v3.bin` ocupa 3,1 GB?
   <details><summary>Respuesta</summary>3,1 GB × 5,5 / 16 ≈ 1,07 GB: cada peso de 16 bits pasa a ocupar unos 5,5 bits.</details>
3. ¿Qué informó el README sobre large-v3 cuantizado frente a sin cuantizar?
   <details><summary>Respuesta</summary>El modelo sin cuantizar escribió casi el mismo texto, más despacio. De ahí el valor predeterminado cuantizado.</details>
4. ¿Por qué un modelo más pequeño a menudo se ejecuta más rápido, y no solo carga más rápido?
   <details><summary>Respuesta</summary>La inferencia suele estar limitada por el ancho de banda de memoria (leer los pesos); menos bytes por peso significa menos que leer.</details>
5. ¿Earshot cuantiza modelos?
   <details><summary>Respuesta</summary>No. Descarga archivos ya cuantizados por el proyecto whisper.cpp.</details>

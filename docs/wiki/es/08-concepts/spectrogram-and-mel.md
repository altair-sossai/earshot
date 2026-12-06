# Espectrograma y escala mel

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un espectrograma es una imagen del sonido (el tiempo en horizontal, el tono en vertical, la
> intensidad como brillo), y la escala mel curva el eje del tono para que coincida con cómo oyen las personas;
> juntos, como *espectrograma log-mel*, son lo que Whisper realmente "ve".

## El problema que resuelve

Una pista WAV es una lista de valores de presión del aire a lo largo del tiempo ([Muestreo y PCM](sampling-and-pcm.md)).
Esa lista oculta lo que importa para la voz. La vocal "a" dicha dos veces da números completamente distintos, pero la
misma **mezcla de tonos** (frecuencias). La voz se reconoce por qué frecuencias son fuertes y cómo cambia eso con el
tiempo. Por eso, antes de que ninguna red neuronal mire la voz, el audio se convierte en una descripción de las
**frecuencias a lo largo del tiempo**.

## Analogía

> 💡 **Analogía.** Un espectrograma es como la partitura de una pieza de piano en lugar de una grabación de ella: a
> lo ancho de la página está el tiempo, a lo alto el tono, y lo oscura que es cada nota dice lo fuerte que suena. La
> escala mel es como el teclado de un piano: las teclas están igual de espaciadas para el oído, pero las frecuencias
> físicas no (cada octava duplica la frecuencia). Dónde se detiene la analogía: la voz no está hecha de notas
> limpias; cada trama contiene energía en muchas frecuencias a la vez, como un acorde con cientos de notas.

## Cómo funciona

### 1. Cortar el audio en tramas cortas

Se toma una ventana corta de audio, lo bastante corta como para que el sonido apenas cambie dentro de ella. Whisper
usa ventanas de **25 ms** (400 muestras a 16 kHz), que avanzan **10 ms** (160 muestras) cada vez. Las ventanas se
solapan.

30 segundos de audio ÷ 10 ms = **3000 tramas**.

### 2. Medir las frecuencias de cada trama (transformada de Fourier)

La **transformada de Fourier** (calculada rápidamente con el algoritmo FFT) responde: "¿cuánto de cada frecuencia hay
en esta trama?". El resultado para una trama es un **espectro**: energía por intervalo de frecuencia (bin), desde
0 Hz hasta la mitad de la frecuencia de muestreo. A 16 kHz, la frecuencia más alta es 8 kHz (la **frecuencia de
Nyquist**). La voz humana vive sobre todo por debajo de 8 kHz, por eso 16 kHz basta para el reconocimiento de voz, y
por eso Earshot graba a 16 kHz (`TrackWriter.SampleRate = 16000`).

Si se apilan los espectros de todas las tramas uno al lado de otro, se obtiene un **espectrograma**.

```
pitch ↑
8 kHz │ ░░░░          ░░░
      │ ▒▒▒░    ░░    ▒▒░░
      │ ▓▓▒▒░  ░▒▒░   ▓▒▒░
0 Hz  │ ████▓░ ▒▓▓▒░  ██▓▒
      └──────────────────────→ time
        "bom"   "dia"  "a todos"      (illustrative)
```

### 3. Curvar el eje del tono: la escala mel

El oído no percibe la frecuencia de forma lineal. De 100 Hz a 200 Hz suena como un gran salto (una octava); de
7 000 Hz a 7 100 Hz apenas se nota. La **escala mel** convierte los hercios en una unidad de "tono percibido". Una
fórmula habitual:

```
mel(f) = 2595 · log10(1 + f / 700)
```

Valores calculados:

| Frecuencia | Mel |
|---|---|
| 100 Hz | 150 |
| 1 000 Hz | 1 000 |
| 4 000 Hz | 2 146 |
| 8 000 Hz | 2 840 |

De 0 a 1 000 Hz se usan 1 000 mel; de 1 000 a 8 000 Hz (un tramo siete veces más ancho) solo 1 840. Un **banco de
filtros mel** es un conjunto de filtros triangulares solapados, espaciados de forma uniforme en mel: estrechos en las
frecuencias bajas, anchos en las altas. Cada filtro suma la energía que cae bajo él en un solo número. Whisper usa
**80** filtros (**128** para `large-v3` y `large-v3-turbo`, la familia del modelo predeterminado de Earshot,
`large-v3-q5_0`).

### 4. Tomar el logaritmo

La intensidad también se percibe de forma logarítmica ([RMS y decibelios](rms-and-decibels.md)). Tomar el logaritmo
de la energía de cada filtro comprime el enorme rango entre un susurro y un grito. El resultado es el
**espectrograma log-mel**: para 30 s de audio, una cuadrícula de 3000 × 80 (o 3000 × 128) números. Whisper lo
normaliza y se lo da a su encoder.

```mermaid
flowchart LR
    A["muestras de 16 kHz<br/>480 000 para 30 s"] --> B["tramas de 25 ms<br/>cada 10 ms"]
    B --> C["FFT por trama<br/>(espectro 0–8 kHz)"]
    C --> D["banco de filtros mel<br/>80 o 128 filtros"]
    D --> E["log"]
    E --> F["espectrograma log-mel<br/>3000 × 128"]
    F --> G[Encoder de Whisper]
```

### Por qué los 30 segundos son fijos

El encoder de Whisper se entrenó con exactamente 3000 tramas. El audio más corto se rellena con silencio y el más
largo se corta en ventanas. Por eso Earshot corta la voz en trozos de como mucho **28 segundos**
(`WhisperTranscriber.MaxChunk`), y cada uno cabe en una ventana.

## Dónde aparece en Earshot

Earshot nunca calcula un espectrograma por sí mismo: lo hace whisper.cpp, dentro de la biblioteca nativa. El
concepto explica varias de las decisiones de Earshot.

| Clase | Qué hace con ello |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md) | Remuestrea cada pista a 16 kHz mono: la frecuencia que espera el espectrograma de Whisper. |
| [`PcmTrackReader.OpenWhisperTrack`](../03-modules/core-audio.md) | Rechaza las pistas que no son de 16 kHz. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Trozos de ≤ 28 s (una ventana de espectrograma de 30 s); rellena con silencio los trozos de < 1,2 s. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-y-modelcatalog) | Los archivos de modelo ggml contienen los filtros mel junto con los pesos. |
| Modelos de sherpa-onnx ([Diarización](../03-modules/core-diarization.md)) | Los modelos de segmentación y de embeddings calculan sus propias características espectrales a partir del mismo audio de 16 kHz. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Calcula el valor mel de algunas frecuencias y la energía de un tono puro en unas cuantas bandas de
> frecuencia, con una transformada de Fourier ingenua. Guárdalo como `mel.cs` y ejecuta `dotnet run mel.cs` (.NET 10
> o posterior):
>
> ```csharp
> const int rate = 16000;
> foreach (var f in new[] { 100, 440, 1000, 4000, 8000 })
>     Console.WriteLine($"{f,5} Hz = {2595 * Math.Log10(1 + f / 700.0),6:0} mel");
>
> // 25 ms frame (400 samples) of a 440 Hz tone.
> var frame = new double[400];
> for (var n = 0; n < frame.Length; n++) frame[n] = Math.Sin(2 * Math.PI * 440 * n / rate);
>
> // Energy at a few frequencies (a real FFT computes all 201 bins at once).
> foreach (var f in new[] { 200, 400, 440, 480, 1000, 3000 })
> {
>     double re = 0, im = 0;
>     for (var n = 0; n < frame.Length; n++)
>     {
>         re += frame[n] * Math.Cos(2 * Math.PI * f * n / rate);
>         im -= frame[n] * Math.Sin(2 * Math.PI * f * n / rate);
>     }
>     Console.WriteLine($"{f,5} Hz energy: {Math.Log10(1e-9 + re * re + im * im),6:0.0} (log10)");
> }
> ```
>
> La energía tiene su pico cerca de 440 Hz. Con solo 400 muestras, las frecuencias cercanas (400, 480 Hz) también
> muestran energía: una trama de 25 ms no puede separar frecuencias más próximas que unos 40 Hz. Ese es el
> compromiso entre tiempo y frecuencia que hace todo espectrograma.

## Para profundizar

- 📚 [Artículo de Whisper (sección 2.2, modelo)](https://arxiv.org/abs/2212.04356)
- 📚 [whisper.cpp: `whisper_pcm_to_mel` y los filtros mel](https://github.com/ggml-org/whisper.cpp)
- 📚 [MDN: Visualizations with Web Audio API (datos de frecuencia)](https://developer.mozilla.org/en-US/docs/Web/API/Web_Audio_API/Visualizations_with_Web_Audio_API)
- 📚 [Mel scale (Wikipedia)](https://en.wikipedia.org/wiki/Mel_scale)

## Autoevaluación

1. ¿Cuántas tramas de espectrograma ve Whisper para 30 segundos de audio, y por qué?
   <details><summary>Respuesta</summary>3000: una trama cada 10 ms (salto de 160 muestras a 16 kHz), cada una calculada sobre 25 ms.</details>
2. ¿Por qué 16 kHz basta para el reconocimiento de voz?
   <details><summary>Respuesta</summary>Una señal de 16 kHz contiene frecuencias de hasta 8 kHz (Nyquist), y la información de la voz está sobre todo por debajo de eso.</details>
3. ¿Qué cambia la escala mel, y por qué?
   <details><summary>Respuesta</summary>Espacia las bandas de frecuencia como el oído percibe el tono: bandas estrechas en las frecuencias bajas, anchas en las altas. Más detalle donde las diferencias de la voz son audibles.</details>
4. ¿Por qué Earshot limita los trozos de transcripción a 28 segundos?
   <details><summary>Respuesta</summary>El encoder de Whisper recibe un espectrograma fijo de 30 segundos (3000 tramas). Un trozo de ≤ 28 s cabe en una ventana con margen.</details>
5. ¿Cuántos filtros mel usa el modelo predeterminado de Earshot?
   <details><summary>Respuesta</summary>128: el predeterminado `large-v3-q5_0` pertenece a la familia large-v3, que usa 128 bins mel en lugar de 80.</details>

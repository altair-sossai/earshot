# Detección de actividad de voz

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** la detección de actividad de voz (VAD, *voice activity detection*) marca qué tramos de una pista
> de audio contienen a alguien hablando, para que los pasos costosos (Whisper, huellas de voz) solo se ejecuten
> sobre la voz.

## El problema que resuelve

Una pista de reunión *no* es voz en su mayor parte. En la pista del micrófono estás en silencio mientras hablan los
demás; en la pista "Others" hay pausas, tecleo, ruido de fondo. Whisper sobre silencio es:

- **lento**: cada ventana de 30 segundos cuesta lo mismo, haya voz o no;
- **arriesgado**: ante el silencio o el ruido, Whisper tiende a "oír" frases hechas ("Thanks for watching",
  "[Music]"); consulta [Alucinaciones y eco](hallucinations-and-echo.md).

Un VAD responde a una pregunta mucho más fácil que el reconocimiento de voz: **¿hay voz o no en esta trama corta?**
Se ejecuta rápido, incluso en la CPU, y permite que Whisper se salte el resto.

## Analogía

> 💡 **Analogía.** Un VAD es como un secretario judicial que solo despierta al taquígrafo cuando alguien en el
> estrado empieza a hablar. El secretario no necesita entender las palabras, solo notar una voz. Dónde deja de
> funcionar: un secretario simple (el detector de energía) también despierta al taquígrafo por un portazo; uno
> entrenado (Silero) distingue una puerta de una voz.

## Cómo funciona

### VAD basado en energía (el simple)

Se corta el audio en tramas cortas, se calcula la intensidad de cada trama como el **RMS** (raíz de la media
cuadrática) de sus muestras, y se considera que una trama es "voz" cuando el RMS supera un umbral
([RMS y decibelios](rms-and-decibels.md)). Las tramas de voz consecutivas forman un rango.

El `EnergySpeechDetector` de Earshot: tramas de **30 ms** (480 muestras a 16 kHz), umbral **0,01** (las muestras
están en [−1, 1]; 0,01 ≈ −40 dBFS).

**Ejemplo completo** (valores de RMS *ilustrativos*, uno por cada trama de 30 ms):

| Trama | 0 | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| RMS | 0,002 | 0,004 | 0,05 | 0,08 | 0,03 | 0,006 | 0,003 |
| ¿≥ 0,01? | no | no | **sí** | **sí** | **sí** | no | no |

→ un rango, tramas 2–4: de 60 ms a 150 ms.

Puntos débiles: cualquier ruido fuerte es "voz"; alguien que habla bajo puede quedar por debajo del umbral; las
pausas entre palabras dividen una frase en muchos trozos cortos.

### VAD basado en un modelo (Silero)

**Silero VAD** es una pequeña red neuronal entrenada con muchas horas de voz y de no-voz (ruido, música, silencio).
Para cada trama corta de audio de 16 kHz produce una **probabilidad de voz** entre 0 y 1. Después, unas reglas
convierten las probabilidades en rangos. Los ajustes de Earshot (`WhisperTranscriber`):

| Regla | Valor | Efecto |
|---|---|---|
| Umbral | 0,5 | probabilidad ≥ 0,5 = voz |
| Voz mínima | 250 ms | las ráfagas más cortas (un chasquido, una tos) se descartan |
| Silencio mínimo | 500 ms | un rango solo termina tras 500 ms por debajo del umbral, así que las pausas entre palabras no lo dividen |
| Relleno de voz | 200 ms | se añade alrededor de cada rango para no cortar los bordes de las palabras |

Earshot ejecuta Silero a través del **VAD propio de whisper.cpp** (`WhisperVadFactory` en Whisper.net), con el
archivo de modelo `ggml-silero-v6.2.0.bin` en la carpeta de modelos.

### De los rangos a los trozos para Whisper

```mermaid
flowchart LR
    A["pista"] --> B["ventanas de 5 min"]
    B --> C["Silero (o energía)"]
    C --> D["rangos"]
    D --> E["relleno de 250 ms"]
    E --> F["unir huecos ≤ 1 s<br/>máximo 28 s"]
    F --> G["trozos para Whisper"]
```

Ejemplo *ilustrativo*: Silero encuentra 10,0–14,0 s y 14,6–20,0 s. Tras 250 ms de relleno quedan 9,75–14,25 y
14,35–20,25; el hueco es de 0,1 s, así que se unen en un trozo de 9,75–20,25 s (10,5 s, por debajo de 28 s).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-encontrar-los-fragmentos) | Ejecuta Silero (o el detector de energía) sobre ventanas de 5 minutos de una pista; guarda en caché las ventanas completas. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Carga Silero con los umbrales de arriba; recurre una vez a la energía si falta o está roto. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md#energyspeechdetector) | El VAD alternativo: RMS por trama de 30 ms ≥ 0,01. |
| [`SpeechRegions`](../03-modules/core-transcription.md#timerange-y-speechregions) | Rellena, une y divide los rangos del VAD en trozos. |
| [`ChunkCache`](../03-modules/core-transcription.md#chunkcache) | Guarda los rangos de cada ventana completa de 5 minutos, para que una pista que crece se analice una sola vez. |
| [`VoiceTeacher.Speech`](../03-modules/core-diarization.md#voiceproblem-voicelesson-y-voiceteacher) | Usa el detector de energía dentro de una línea de la transcripción, y luego une los huecos de menos de 0,3 s, para encontrar la voz de la que se toma una huella de voz. |
| [`ModelDownloader.DownloadVadAsync`](../03-modules/core-transcription.md#modeldownloader) | Descarga el modelo de Silero. |
| Ajuste `Model.UseVad` | `true` (por defecto) = Silero; `false` = detector de energía. |

El modelo de segmentación de pyannote de la [diarización](../02-fundamentals/04-speaker-diarization.md) también
detecta la voz, como parte de su trabajo; no se usa como VAD para Whisper.

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Ejecuta la lógica del detector de energía de Earshot sobre una señal sintética: 1 s de casi
> silencio, 1 s de un tono, 1 s de casi silencio. Guárdalo como `vad.cs` y ejecuta `dotnet run vad.cs` (.NET 10 o
> posterior):
>
> ```csharp
> const int rate = 16000, frame = rate * 30 / 1000;   // 30 ms = 480 samples, as in EnergySpeechDetector
> var rng = new Random(1);
> var samples = new float[rate * 3];
> for (var i = 0; i < samples.Length; i++)
> {
>     var noise = (float)(rng.NextDouble() - 0.5) * 0.004f;               // RMS ≈ 0.001
>     var tone = i >= rate && i < 2 * rate ? 0.1f * MathF.Sin(2 * MathF.PI * 220 * i / rate) : 0;
>     samples[i] = noise + tone;
> }
>
> int? start = null;
> for (var f = 0; f < samples.Length / frame; f++)
> {
>     double sum = 0;
>     for (var i = f * frame; i < (f + 1) * frame; i++) sum += samples[i] * samples[i];
>     var speech = Math.Sqrt(sum / frame) >= 0.01;
>     if (speech) start ??= f;
>     else if (start is { } s) { Console.WriteLine($"speech {s * 0.03:0.00}s – {f * 0.03:0.00}s"); start = null; }
> }
> if (start is { } open) Console.WriteLine($"speech {open * 0.03:0.00}s – end");   // a range still open at the end
> ```
>
> Imprime un rango, de aproximadamente 0,99 s a 2,01 s (límites de trama, de 30 ms cada una). Sube el ruido a
> `0.05f` y verás cómo la "voz" se extiende por toda la pista: el motivo por el que se prefiere un VAD entrenado
> como Silero.

## Para profundizar

- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [whisper.cpp (README, sección sobre detección de actividad de voz)](https://github.com/ggml-org/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Voice activity detection (Wikipedia)](https://en.wikipedia.org/wiki/Voice_activity_detection)

## Autoevaluación

1. Nombra dos motivos por los que Earshot ejecuta un VAD antes de Whisper.
   <details><summary>Respuesta</summary>Velocidad (se salta el silencio) y menos alucinaciones (Whisper tiende a inventar frases hechas en el silencio o el ruido).</details>
2. ¿Qué evita la regla de Silero "silencio mínimo de 500 ms"?
   <details><summary>Respuesta</summary>Que las pausas cortas entre palabras dividan una frase en muchos rangos: un rango solo termina tras 500 ms por debajo del umbral.</details>
3. ¿Cuándo usa Earshot el detector de energía en lugar de Silero?
   <details><summary>Respuesta</summary>Cuando `Model.UseVad` es false, cuando falta el archivo del modelo de Silero, o cuando falla al cargarse (en ese caso, durante el resto de la vida de ese transcriptor).</details>
4. ¿Por qué Earshot añade 250 ms de relleno a los rangos de voz antes de unirlos?
   <details><summary>Respuesta</summary>Para conservar los bordes de las palabras cortados por el VAD o por el límite de una ventana de 5 minutos, y para que los rangos partidos en el límite de una ventana se solapen y vuelvan a unirse en un solo trozo.</details>
5. ¿Qué umbral usa el detector de energía, en dBFS?
   <details><summary>Respuesta</summary>Un RMS de 0,01, que es 20·log10(0,01) = −40 dBFS.</details>

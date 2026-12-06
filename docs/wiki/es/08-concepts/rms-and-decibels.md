# RMS y decibelios

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el *pico* (peak) es la muestra más grande de un tramo de audio, el *RMS* es su energía media, y
> los *decibelios* expresan cualquiera de los dos en una escala logarítmica, para que "el doble de fuerte" y "cien
> veces más bajo" sean números fáciles de manejar.

## El problema que resuelve

Un programa a menudo necesita responder "¿qué tan fuerte es esto?": para dibujar un medidor de nivel, para decidir
si un tramo es silencio, para normalizar una grabación. Pero un bloque de audio son miles de números que suben y
bajan alrededor de cero; su media simple es aproximadamente cero sea cual sea el volumen. Necesitamos un único
número por bloque que crezca con la intensidad. Y como el oído humano abarca un rango enorme (de un susurro a un
motor a reacción hay aproximadamente un billón de veces más potencia), necesitamos una escala que lo comprima.

## Analogía

> 💡 **Analogía.** Las olas de un lago. El **pico** es la altura de la ola más alta que viste en el último minuto:
> una sola ola grande lo hace alto, aunque el resto del tiempo el lago estuviera en calma. El **RMS** es como la
> "agitación" media del agua: solo crece si las olas siguen llegando. Los **decibelios** son como la escala de
> Richter para los terremotos: cada paso de 20 dB es diez veces la amplitud. Dónde se detiene la analogía: la
> intensidad tal como se *oye* también depende de la frecuencia (el oído es más sensible alrededor de 2–5 kHz); el
> RMS lo ignora.

## Cómo funciona

### Pico

```
peak = max(|x₁|, |x₂|, ..., |xₙ|)
```

Barato (una comparación por muestra) y estupendo para comprobar la **saturación** (clipping) y para medidores que
deben reaccionar al instante. Pero un solo chasquido da un pico alto.

### RMS (raíz de la media cuadrática)

```
RMS = sqrt( (x₁² + x₂² + ... + xₙ²) / n )
```

Eleva al cuadrado cada muestra (para que cuenten las negativas), haz la media y saca la raíz cuadrada. El RMS mide
la **energía** del bloque y sigue la intensidad percibida mejor que el pico. Para una onda senoidal de amplitud *A*,
RMS = *A* / √2 ≈ 0,707 × *A*.

### Decibelios y dBFS

El decibelio compara un valor con una referencia, en escala logarítmica. Para amplitudes (pico, RMS):

```
dB = 20 × log10(value / reference)
```

En audio digital la referencia es la **escala completa** (full scale: 1,0 para muestras float, 32.768 para int16),
así que los valores están en **dBFS**, siempre ≤ 0 para una señal que no satura.

| Lineal (0..1) | dBFS | Significado |
|---|---|---|
| 1,0 | 0 | Escala completa, el máximo |
| 0,5 | −6,0 | La mitad de la amplitud |
| 0,354 | −9,0 | RMS de una senoide de amplitud 0,5 |
| 0,1 | −20 | Una décima parte |
| **0,01** | **−40** | **El umbral de energía de Earshot para la voz** |
| 0,001 | −60 | Muy bajo |
| 1/32768 | −90,3 | Un escalón de audio de 16 bits |

Reglas prácticas: **+6 dB duplica la amplitud**, +20 dB la multiplica por diez. Para la *potencia* (energía), la
fórmula es 10 × log10 en lugar de 20 × log10. La potencia crece con el cuadrado de la amplitud, así que ambas
fórmulas dan el mismo número de dB para el mismo cambio: duplicar la amplitud cuadruplica la potencia, y son +6 dB
en ambos casos.

### Un ejemplo completo con los números de Earshot

`EnergySpeechDetector` corta el audio de 16 kHz en tramas de 30 ms = 480 muestras y calcula el RMS de cada trama:

| Contenido de la trama (*ilustrativo*) | RMS | dBFS | ¿≥ 0,01? |
|---|---|---|---|
| Silencio digital (ceros) | 0 | −∞ | no |
| Ruido de una sala tranquila, muestras de alrededor de ±0,003 | ≈ 0,003 | ≈ −50 | no |
| Una "palabra" de las pruebas: senoide de amplitud 0,1 (`AudioFactory.WriteWordsWav`) | 0,0707 | −23 | **sí** |
| Voz normal con picos de 0,5 | ≈ 0,1–0,2 | ≈ −20 a −14 | sí |

Las tramas consecutivas por encima del umbral forman un rango de voz.

### Medidores: lineales o no

Un medidor que lleva el pico lineal (0..1) directamente a una barra muestra la voz normal (pico 0,1–0,3) como una
barra pequeña. Un truco habitual es curvar la escala. El medidor de la consola de Earshot (`Ui.Meter`) rellena
`sqrt(level) × 12` bloques: un pico de 0,25 llena la mitad de la barra (6 de 12 bloques), un pico de 0,01 llena un
bloque. La página Inicio de la app enlaza el mismo valor 0..1 a una `ProgressBar` simple (`Minimum 0`,
`Maximum 1`), así que el mismo sonido se ve allí como una barra más corta.

```mermaid
flowchart LR
    S["muestras de un buffer"] --> P["pico = max |x|"]
    P --> L["TrackWriter.Level (0..1)"]
    L --> C["medidor de la CLI: √level × 12 bloques"]
    L --> A["medidor de la app: ProgressBar 0..1"]
    S2["muestras de 16 kHz"] --> F["tramas de 30 ms"]
    F --> R["RMS por trama"]
    R --> T{"¿≥ 0,01<br/>(−40 dBFS)?"}
    T -->|sí| SP[voz]
    T -->|no| SI[silencio]
```

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | `Level` = pico del último buffer de captura (0..1). El grabador y el estado del motor lo exponen como `MicLevel` / `SystemLevel`. |
| `Ui.Meter` ([`Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs)) | Dibuja el nivel como bloques `█`/`░` con una escala de raíz cuadrada, en el panel de la terminal y en `earshot record`. |
| `HomeView.xaml` / `HomeViewModel` ([App](../03-modules/app-pages.md)) | Muestra el mismo nivel en una `ProgressBar` de 0 a 1 (lineal). |
| `EnergySpeechDetector` ([`Transcription/EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs)) | RMS sobre tramas de 30 ms, umbral 0,01: la alternativa cuando falta el modelo Silero VAD ("Conservative: it prefers keeping a bit of silence over dropping speech", conservador: prefiere conservar un poco de silencio a descartar voz). Consulta [Detección de actividad de voz](voice-activity-detection.md). |
| `VoiceTeacher` ([Diarización](../03-modules/core-diarization.md)) | Usa `EnergySpeechDetector` para conservar solo las partes habladas de las líneas de una persona antes de calcular una huella de voz ("silence makes everyone's prints alike", el silencio hace que las huellas de todos se parezcan). |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Suma dos pistas sin bajarlas: cuando las dos tienen picos cerca de 0 dBFS a la vez, la suma satura. |

## 🧪 Pruébalo

Guárdalo como `levels.cs` y ejecuta `dotnet run levels.cs` (.NET 10 o posterior):

```csharp
const int rate = 16000;
foreach (var amplitude in new[] { 1.0, 0.5, 0.1, 0.01, 0.003 })
{
    var frame = Enumerable.Range(0, 480)                       // 30 ms at 16 kHz
        .Select(i => amplitude * Math.Sin(2 * Math.PI * 220 * i / rate)).ToArray();
    var peak = frame.Max(Math.Abs);
    var rms = Math.Sqrt(frame.Average(x => x * x));
    Console.WriteLine($"amp {amplitude,5}: peak {peak:F4} ({20 * Math.Log10(peak),6:F1} dBFS)  " +
                      $"RMS {rms:F4} ({20 * Math.Log10(rms),6:F1} dBFS)  speech? {rms >= 0.01}");
}
```

Fíjate en que, para una senoide, el RMS siempre queda unos 3 dB por debajo del pico, y en que la senoide de 0,01
(pico −40 dBFS) **no** cuenta como voz: su RMS es 0,007.

## Para profundizar

- 📚 [Root mean square](https://en.wikipedia.org/wiki/Root_mean_square) y [dBFS](https://en.wikipedia.org/wiki/DBFS) (Wikipedia)
- 📚 [Decibel](https://en.wikipedia.org/wiki/Decibel) (Wikipedia: magnitudes de potencia frente a magnitudes de campo)
- 📚 [Audio digital](../02-fundamentals/01-digital-audio.md#10-silencio): el silencio en esta wiki.

## Autoevaluación

1. ¿Por qué no usar la media simple de las muestras como medida de intensidad?
   <details><summary>Respuesta</summary>El audio oscila alrededor de cero: las muestras positivas y negativas se
   anulan, así que la media se acerca a 0 sea cual sea el volumen. El RMS primero las eleva al cuadrado.</details>
2. ¿Cuánto es −40 dBFS como valor lineal, y dónde lo usa Earshot?
   <details><summary>Respuesta</summary>10^(−40/20) = 0,01. Es el umbral RMS predeterminado de
   `EnergySpeechDetector` para que una trama de 30 ms cuente como voz.</details>
3. Un buffer tiene un chasquido a 0,9 y por lo demás casi silencio. ¿Qué es alto, su pico o su RMS?
   <details><summary>Respuesta</summary>El pico (0,9). El RMS sigue bajo porque una muestra entre cientos apenas
   mueve la energía media.</details>
4. ¿Por qué el medidor de la consola usa una raíz cuadrada?
   <details><summary>Respuesta</summary>Los picos de la voz suelen estar muy por debajo de 1,0; la raíz cuadrada
   separa los valores bajos para que la voz normal llene una parte visible de la barra (0,25 → la mitad).</details>
5. ¿Cuántos dB más fuerte es una senoide de amplitud 0,5 que una de 0,25?
   <details><summary>Respuesta</summary>20 × log10(2) ≈ 6 dB.</details>

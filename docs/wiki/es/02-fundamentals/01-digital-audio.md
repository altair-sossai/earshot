# Audio digital

[← Glosario](../01-overview/04-glossary.md) · [Inicio](../README.md) · Siguiente: [Audio de Windows y WASAPI →](02-windows-audio-and-wasapi.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página enseña, desde cero, cómo el sonido se convierte en números dentro de un equipo, y luego muestra
exactamente cómo Earshot usa cada idea. Si sabes C# pero nunca trabajaste con audio, léela antes del módulo
[Audio](../03-modules/core-audio.md). Cada sección termina con **En Earshot**, que apunta al código. Las páginas de
conceptos [Muestreo y PCM](../08-concepts/sampling-and-pcm.md), [Formato de archivo WAV](../08-concepts/wav-file-format.md),
[RMS y decibelios](../08-concepts/rms-and-decibels.md) y [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md)
profundizan en temas concretos.

## 1. El sonido es una onda de presión

Cuando hablas, tus cuerdas vocales empujan el aire hacia adelante y hacia atrás. La presión del aire en el oído de
quien te escucha sube y baja ligeramente alrededor de la presión atmosférica normal, cientos o miles de veces por
segundo. Esa variación **es** el sonido. Un micrófono la convierte en un voltaje que sube y baja de la misma manera.

Dos números describen una onda simple:

- **Frecuencia**: cuántos ciclos completos por segundo, en hercios (Hz). Una voz masculina grave tiene su
  fundamental alrededor de 100 Hz; las consonantes "s" y "f" tienen energía hasta 8 kHz y más allá. El oído humano
  cubre aproximadamente de 20 Hz a 20 kHz (menos con la edad).
- **Amplitud**: cuánto se aleja la presión del punto medio. Mayor amplitud = más fuerte.

El sonido real (voz, música) es una suma de muchas frecuencias a la vez, que cambian todo el tiempo. En un gráfico
de presión contra tiempo es una línea ondulada, la **forma de onda** (*waveform*).

```
pressure
  ^      _          _          _
  |    /   \      /   \      /   \       one cycle = 1/frequency seconds
  |---/-----\----/-----\----/-----\----> time
  |          \_/        \_/        \_/
```

## 2. Muestreo: medir la onda en instantes regulares

Un equipo no puede guardar una línea continua. La **muestrea**: mide el voltaje en instantes regulares y guarda la
lista de mediciones. Cada medición es una **muestra** (*sample*). El número de muestras por segundo es la
**frecuencia de muestreo** (*sample rate*).

```
voltage                 •
  ^          •       •     •
  |       •             ·      •           • = a sample, taken every 1/16000 s at 16 kHz
  |----•-------------------------•-------> time
  |  •                              •
```

### La regla de Nyquist

Una frecuencia de muestreo *f*ₛ solo puede representar frecuencias **por debajo de *f*ₛ / 2** (la *frecuencia de
Nyquist*). Intuitivamente, necesitas al menos dos muestras por ciclo (una arriba, una abajo) para siquiera ver una onda.

| Frecuencia de muestreo | Frecuencia más alta que puede contener | Uso típico |
|---|---|---|
| 8,000 Hz | 4 kHz | Telefonía clásica |
| **16,000 Hz** | **8 kHz** | **Reconocimiento de voz (Whisper), VoIP de banda ancha — las pistas de Earshot** |
| 32,000 Hz | 16 kHz | La exportación MP3 de Earshot (un requisito del codificador, ver sección 12) |
| 44,100 Hz | 22.05 kHz | CD de audio |
| 48,000 Hz | 24 kHz | Vídeo, la mayoría de las tarjetas de sonido de PC, la frecuencia habitual del modo compartido de Windows |

### Aliasing

¿Qué pasa con una frecuencia **por encima** de Nyquist? No desaparece: aparece disfrazada de una frecuencia más
baja. Un tono de 10 kHz muestreado a 16 kHz produce las muestras de un tono de 6 kHz (16 − 10 = 6; en una onda
senoidal salen invertidas, cosa que el oído no nota). Esto
es el **aliasing**, y una vez que está en las muestras no se puede quitar. Por eso todo conversor filtra las
frecuencias por encima de Nyquist **antes** de muestrear (un *filtro anti-aliasing*), y por eso remuestrear a una
frecuencia más baja también necesita un filtro (sección 8).

**En Earshot:** las pistas son de 16 kHz (`TrackWriter.SampleRate = 16000`), así que contienen todo hasta 8 kHz.
Eso cubre las frecuencias que hacen inteligible la voz; la sección 11 explica la elección.

## 3. Cuantización y profundidad de bits

Cada muestra es un número. ¿Con qué precisión? Esa es la **profundidad de bits** (*bit depth*).

- **Entero de 16 bits**: valores de −32,768 a +32,767. 65,536 escalones.
- **Entero de 24 bits**: unos 16.7 millones de escalones. Lo usan las interfaces de estudio.
- **Float de 32 bits**: un número de punto flotante, por convención entre −1.0 y +1.0 a escala completa. Los
  valores por encima de 1.0 pueden guardarse temporalmente (útil al mezclar), pero hay que devolverlos al rango
  antes de convertirlos a enteros.

Redondear el valor real al escalón más cercano añade un pequeño error, el **ruido de cuantización**. Cada bit extra
lo reduce a la mitad, lo que equivale a unos 6 dB menos de ruido por bit (decibelios: [RMS y decibelios](../08-concepts/rms-and-decibels.md)).
Así, 16 bits dan un rango dinámico de unos 96 dB entre el sonido más fuerte posible y el piso de ruido — mucho más
de lo que necesita una reunión.

El **clipping** (recorte) es lo que pasa cuando un valor supera la escala completa: se corta en el máximo. La forma
de onda queda con la parte de arriba plana, lo que suena como un chasquido áspero. Convertir un float mayor que 1.0
a `short` sin un clamp es peor: el cast **da la vuelta** a un número negativo grande, un clic fuerte.

**En Earshot:** las pistas son de 16 bits. `TrackWriter.WritePcm` aplica el clamp antes del cast:

```csharp
var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
```

## 4. Canales, frames e intercalado

Un **canal** es una señal independiente: mono tiene uno, estéreo dos (izquierdo, derecho), surround más. Un
**frame** (cuadro) es una muestra de cada canal en el mismo instante. Las APIs de audio entregan los canales
**intercalados** (*interleaved*): los bytes van L R L R L R...

```
stereo, 16-bit:  | L0 lo | L0 hi | R0 lo | R0 hi | L1 lo | L1 hi | R1 lo | R1 hi | ...
                 |<-------- frame 0 -------->|<-------- frame 1 -------->|
```

El **block align** es el tamaño de un frame en bytes: `canales × bytes por muestra` (estéreo float32: 2 × 4 = 8
bytes). Es la unidad por la que siempre debes cortar el audio: cortar a mitad de un frame intercambia izquierda y
derecha, o lee media muestra.

**En Earshot:** `SampleConverter.ToMono` lee frame a frame (`frameSize = bytesPerSample * channels`), y
`WavFile.Truncate` y `WriteClip` redondean cada corte hacia abajo a un `BlockAlign` entero.

## 5. PCM: entero y float

**PCM** (*pulse-code modulation*, modulación por impulsos codificados) simplemente significa "las muestras mismas,
una tras otra, sin comprimir". Un archivo WAV casi siempre contiene PCM. Los dos sabores que encuentras en Windows:

| | PCM entero | PCM float IEEE |
|---|---|---|
| Tamaño típico | 16 bits (2 bytes) | 32 bits (4 bytes) |
| Escala completa | −32,768 … 32,767 | −1.0 … 1.0 |
| Dónde | Archivos WAV, la entrada de Whisper | El motor de audio de Windows, la mayoría de los dispositivos de captura en modo compartido |
| Convertir al otro | int16 ÷ 32,768 → float | float × 32,767 → int16 (clamp primero) |

Los floats son más fáciles para calcular (sumar dos pistas es solo `a + b`; sin desbordamiento), los enteros son
compactos y universales. Los programas normalmente **calculan en float y guardan en enteros**. Earshot hace
exactamente eso.

> 🔎 **Por dentro: cómo se anuncia el formato.** Un formato de audio de Windows es una estructura `WAVEFORMATEX`:
> etiqueta de formato, canales, frecuencia de muestreo, bytes promedio por segundo, block align, bits por muestra.
> Para más de dos canales o más de 16 bits, Windows usa `WAVEFORMATEXTENSIBLE`, cuya etiqueta solo dice
> "extensible" y cuyo tipo real es un GUID en un campo `SubFormat` (`00000003-0000-0010-8000-00aa00389b71` para
> float, `00000001-...` para PCM entero). NAudio los expone como `WaveFormat` y `WaveFormatExtensible`. Olvidar el
> caso extensible es un bug clásico: leerías bytes float como enteros y obtendrías un ruido fuerte.
> `SampleConverter.IsFloat` comprueba ambos.

**En Earshot:** [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) lee int8, int16, int24, int32,
float32 y float64 y produce floats; `TrackWriter` escribe int16; `PcmTrackReader.Read` vuelve a leer int16 como
floats (÷ 32,768) para Whisper y los modelos de hablantes.

## 6. Tasa de datos: ¿cuánto ocupa el audio?

El tamaño sin comprimir es aritmética simple: **frecuencia de muestreo × canales × bytes por muestra**.

| Formato | Bytes por segundo | Por hora |
|---|---|---|
| 16 kHz, mono, 16 bits (la pista de Earshot) | 16,000 × 1 × 2 = 32,000 | 115.2 MB |
| Dos pistas así (`me.wav` + `others.wav`) | 64,000 | 230.4 MB |
| 48 kHz, estéreo, float32 (un formato de captura típico, *ilustrativo*) | 48,000 × 2 × 4 = 384,000 | 1.38 GB |
| MP3 a 48 kbps (la exportación de Earshot) | 6,000 | 21.6 MB |

El README indica "unos 230 MB por hora de reunión (dos pistas de 16 kHz)" y "unos 21 MB por hora" para el MP3:
los mismos números.

## 7. Downmix: de estéreo a mono

Para obtener mono a partir de varios canales, se promedian: `mono = (L + R) / 2`. No la suma: dos canales fuertes
sumarían por encima de la escala completa. Promediar tiene una debilidad conocida: si los dos canales son opuestos
(`L = −R`, raro en grabaciones reales), se cancelan en silencio.

¿Por qué mono? El reconocimiento de voz no necesita dirección, y el loopback de una app de reuniones es, de todas
formas, la misma voz en ambos canales. Mono reduce a la mitad el tamaño y el procesamiento.

**En Earshot:** `SampleConverter.ToMono` promedia los canales de cada buffer de captura a medida que llega.
`WavFile.MonoMixProvider` hace lo mismo al convertir un archivo existente (`earshot transcribe some.mp3`).

## 8. Remuestreo

El **remuestreo** (*resampling*) convierte audio de una frecuencia de muestreo a otra: de 48,000 a 16,000 muestras
por segundo.

¿Por qué no quedarse simplemente con una muestra de cada tres? Por el aliasing (sección 2): la señal de 48 kHz puede
contener energía entre 8 y 24 kHz (platillos, el siseo de una "s", ruido electrónico). Descartar muestras plegaría
todo eso hacia el rango de 0–8 kHz, como ruido audible. Un remuestreador correcto primero aplica un **filtro paso
bajo** que elimina todo lo que está por encima del nuevo Nyquist (8 kHz) y luego calcula las nuevas muestras. Cuando
la proporción no es un número entero (44.1 → 16 kHz), también debe **interpolar** valores entre las muestras
originales.

> 💡 **Analogía.** Reducir una foto a un tercio de su tamaño. Tomar uno de cada tres píxeles hace que las rayas
> finas se conviertan en feos patrones de moiré (eso es aliasing en imágenes). Un buen redimensionado primero
> desenfoca un poco y luego elige píxeles. Donde la analogía se rompe: en audio, el "desenfoque" es un filtro
> preciso diseñado para dejar intacto todo lo que está por debajo de 8 kHz.

Un filtro de remuestreo necesita algunas muestras del futuro para calcular la presente, así que un remuestreador
retiene dentro una pequeña cantidad de audio (su *latencia*) y la devuelve más tarde.

**En Earshot:** el `WdlResamplingSampleProvider` de NAudio (un port administrado del remuestreador WDL) convierte a
16 kHz cada captura en `TrackWriter`, cada archivo importado en `WavFile.ConvertToWhisperFormat`, y la mezcla de
16 kHz a 32 kHz para el MP3 en `MeetingAudioExporter`. Es un componente *pull* (`ISampleProvider.Read`); como la
captura *empuja* buffers, `TrackWriter` lo alimenta a través de una pequeña cola
([`SampleQueue`](../03-modules/core-audio.md#samplequeue-anidada)). Cuando el dispositivo ya funciona a 16 kHz, el
remuestreador se omite.

## 9. Relojes y deriva

Este es un hecho que sorprende a la mayoría de los programadores: **cada dispositivo de audio tiene su propio
reloj**. Los "48 kHz" de una tarjeta de sonido salen de un cristal de cuarzo en esa tarjeta. Tus auriculares USB
tienen otro cristal. Nunca son exactamente iguales: un cristal típico se desvía decenas de partes por millón
(*ilustrativo*: 50 ppm). El propio temporizador del equipo (`Stopwatch`, basado en `QueryPerformanceCounter`) es un
tercer reloj.

En una grabación larga esto se acumula. A 50 ppm (*ilustrativo*), una hora son 3,600 s × 0.00005 = 0.18 s de
diferencia. Dos pistas grabadas desde dos dispositivos y escritas simplemente una muestra tras otra van a
**derivar** (*drift*) entre sí, un poco más cada minuto.

Hay un segundo problema, mucho mayor, propio de la captura **loopback** (grabar lo que reproducen los altavoces):
Windows **no envía ningún dato** mientras no suena nada. Si escribes solo lo que recibes, una reunión de 1 hora en
la que los demás hablaron 20 minutos da un archivo de 20 minutos. Todas las marcas de tiempo después del primer
silencio son incorrectas.

La solución: **un reloj de referencia**, y cada pista medida contra él.

```mermaid
flowchart LR
    SW["Stopwatch<br/>(reloj compartido)"] --> M["escritor de me.wav:<br/>esperado = reloj × 16000"]
    SW --> O["escritor de others.wav:<br/>esperado = reloj × 16000"]
    MIC[buffers del micrófono] --> M
    LB["buffers del loopback<br/>(ninguno en silencio)"] --> O
    T["temporizador, cada 2 s"] -->|"rellenar con ceros<br/>hasta el reloj"| O
```

**En Earshot:** `DualTrackRecorder` arranca un `Stopwatch` antes de ambas capturas y les da a los dos `TrackWriter`
la función `() => _clock.Elapsed`. Cuando llega un buffer, el escritor calcula cuántas muestras *debería* tener el
archivo ahora (`reloj × 16000`) y, si después de este buffer seguiría más de **300 ms** atrasado, escribe ceros
primero:

```csharp
var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
var expected = (long)(_clock().TotalSeconds * SampleRate);
var gap = expected - (SamplesWritten + incoming);
if (gap > GapTolerance.TotalSeconds * SampleRate)
{
    WriteSilence(gap);
}
```

Y un temporizador rellena `others.wav` cada 2 segundos mientras el loopback está en silencio. En `Stop`, ambos
archivos se rellenan hasta el mismo tiempo final del reloj. El resultado: la muestra *n* de `me.wav` y la muestra
*n* de `others.wav` son el mismo instante, y la marca de tiempo `[00:12:31]` de la transcripción está a los 12 min
31 s de cualquiera de los dos archivos. Eso es lo que hace posible que la mezcla sea "solo sumar" y que exista el
filtro de eco (que compara las dos pistas).

> ⚠️ **Cuidado.** Este esquema corrige una pista que se queda **atrás** del reloj (insertando silencio), no una que
> va **adelantada**. Un reloj de dispositivo ligeramente más rápido que el `Stopwatch` hace que su pista quede un
> poco más larga que el reloj, y nada la recorta. Con cristales comunes eso es una fracción de segundo por hora.

> 🔎 **Por dentro: suspensión e hibernación.** El `Stopwatch` seguía contando mientras el equipo estaba suspendido
> (el commit `d6fa32d` lo encontró: al despertar, las pistas se rellenaban con toda la pausa en silencio). El motor
> ahora detecta un salto de más de 60 s entre sus comprobaciones, termina la reunión en la última comprobación y
> corta el relleno con `WavFile.Truncate`. Ver [Pipeline](../03-modules/core-pipeline.md).

## 10. Silencio

"Silencio" significa cosas distintas:

- **Silencio digital**: muestras que son exactamente cero. Earshot las escribe a propósito para llenar huecos
  (`TrackWriter.WriteSilence` escribe un buffer de bytes puesto a cero).
- **Silencio de la sala**: un micrófono en una sala tranquila nunca da ceros. Siempre hay algo de ruido
  (ventilador, electrónica), quizá al 1 % de la escala completa (*ilustrativo*).
- **"Sin voz"**: lo que le importa a un transcriptor. La música, el tecleo o una tos no son silencio, pero tampoco
  son voz.

Para medir la intensidad puedes usar el **pico** (la mayor muestra absoluta de un bloque — barato, bueno para
medidores) o el **RMS** (*root mean square*, la raíz cuadrada del promedio de los cuadrados — más cercano a lo fuerte
que se percibe algo). Ambos suelen expresarse en decibelios relativos a la escala completa (dBFS). Ver
[RMS y decibelios](../08-concepts/rms-and-decibels.md).

**En Earshot:**

| Uso | Medida | Dónde |
|---|---|---|
| Medidores de nivel (panel, `earshot record`, la página Inicio de la app) | Pico del último buffer, 0..1 | `TrackWriter.Level` |
| Detección de voz, normalmente | Silero VAD, una red neuronal | [Transcripción](../03-modules/core-transcription.md), [Detección de actividad de voz](../08-concepts/voice-activity-detection.md) |
| Detección de voz cuando falta el modelo VAD | RMS sobre frames de 30 ms, umbral 0.01 (−40 dBFS) | `EnergySpeechDetector` |
| Relleno de huecos | Ceros exactos | `TrackWriter.WriteSilence`, `PadToClock` |

## 11. Por qué 16 kHz, mono, 16 bits para la voz

Earshot guarda cada pista como **WAV PCM de 16 kHz, mono, 16 bits**. Cuatro razones:

1. **Es lo que Whisper recibe.** Los modelos de Whisper están entrenados con audio de 16 kHz y lo convierten en un
   espectrograma log-mel ([Espectrograma y escala mel](../08-concepts/spectrogram-and-mel.md)). Cualquier otra
   frecuencia tendría que convertirse de todos modos. Los modelos de hablantes (sherpa-onnx) y Silero VAD también
   trabajan a 16 kHz.
2. **La voz cabe en 8 kHz.** La mayor parte de la información que hace inteligibles las palabras está por debajo
   de 8 kHz; el teléfono se las arreglaba con menos de 4 kHz. Ir más arriba solo guarda más ruido.
3. **Tamaño.** 115 MB por hora por pista, frente a más de un gigabyte en el formato nativo del dispositivo.
4. **Un solo formato en todas partes.** La transcripción en vivo, la diarización, las huellas de voz, los clips y
   las exportaciones leen los mismos archivos con un único lector (`PcmTrackReader.OpenWhisperTrack`, que rechaza
   cualquier otra frecuencia).

La conversión ocurre **durante la grabación**, buffer a buffer, así que no hay que convertir nada después de la
reunión y la transcripción en vivo puede leer el archivo mientras crece.

## 12. Compresión y MP3, en breve

Un WAV con PCM está **sin comprimir**. La compresión es de dos tipos:

- **Sin pérdida** (FLAC, ZIP): las muestras originales vuelven bit a bit. Normalmente la mitad del tamaño para voz
  (*ilustrativo*).
- **Con pérdida** (MP3, AAC, Opus): descarta lo que es poco probable que un oyente note, usando un modelo del oído
  humano (*psicoacústica*: un sonido fuerte oculta sonidos más débiles en frecuencias cercanas; los detalles muy
  agudos y muy suaves apenas se oyen). Mucho más pequeño, pero las muestras originales se pierden para siempre.

Un codificador MP3 corta el audio en frames, analiza las frecuencias, decide cuántos bits merece cada banda de
frecuencia y guarda el resultado a una **tasa de bits** (*bitrate*, bits por segundo) elegida. MP3 (MPEG-1 Layer III)
admite un conjunto fijo de frecuencias de muestreo: 32, 44.1 y 48 kHz (las extensiones de MPEG-2 añaden otras más
bajas).

**En Earshot:** las pistas WAV siguen sin pérdida (alimentan a Whisper y pueden transcribirse de nuevo); la copia
junto a cada transcripción es un MP3 para escuchar, hecho por `MeetingAudioExporter` con el codificador MP3 **de
Windows** a través de Media Foundation: la mezcla de 16 kHz se remuestrea a **32 kHz** (la frecuencia más baja que
acepta ese codificador, según el comentario del código) y se codifica a **48 kbps** mono, unos 21.6 MB por hora.
Detalles en [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md).

## Cómo aplica Earshot todo esto — el camino de un buffer

```mermaid
flowchart TB
    A["Motor de audio de Windows<br/>modo compartido, p. ej. 48 kHz estéreo float32"] -->|"~cada 10 ms (ilustrativo)"| B["CaptureTrack.OnData<br/>(thread de captura de NAudio)"]
    B --> C["TrackWriter.Write"]
    C --> D["SampleConverter.ToMono<br/>bytes → floats mono, promedio de canales"]
    D --> E["Level = pico"]
    D --> F{"¿hueco respecto al reloj compartido<br/>&gt; 300 ms?"}
    F -->|sí| G["WriteSilence(gap)"]
    F -->|no| H
    G --> H["SampleQueue.Enqueue"]
    H --> I["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    I --> J["WritePcm: ×32767, clamp, int16 little-endian"]
    J --> K["WaveFileWriter → me.wav / others.wav"]
    K --> L["cada 5 s: Flush (tamaños del encabezado actualizados)"]
```

| Idea | La elección de Earshot | Código |
|---|---|---|
| Frecuencia de muestreo | 16 kHz para las pistas; 32 kHz para el MP3 | `TrackWriter.SampleRate`, `MeetingAudioExporter.Mp3SampleRate` |
| Profundidad de bits | Entero de 16 bits en disco, float32 en memoria | `TrackWriter.OutputFormat`, `SampleConverter` |
| Canales | Mono (promedio de los canales del dispositivo) | `SampleConverter.ToMono` |
| Remuestreo | Remuestreador WDL, omitido cuando ya es 16 kHz | `TrackWriter.CreatePipeline` |
| Reloj | Un `Stopwatch` para ambas pistas; el silencio llena huecos de más de 300 ms; loopback rellenado cada 2 s | `DualTrackRecorder`, `TrackWriter.Write`, `PadToClock` |
| Seguridad ante fallos | Tamaños del encabezado volcados cada 5 s; reparados más tarde a partir del tamaño del archivo | `TrackWriter.FlushPeriodically`, `WavFile.RepairHeader` |
| Intensidad | Pico para los medidores; RMS para el detector de voz de respaldo | `TrackWriter.Level`, `EnergySpeechDetector` |
| Compresión | WAV sin pérdida para procesar, MP3 de 48 kbps para escuchar | `MeetingAudioExporter` |

> 🧪 **Pruébalo.** Genera un tono de 440 Hz de un segundo como WAV de 16 kHz, mono, 16 bits usando solo .NET, y
> luego reprodúcelo. Guárdalo como `tone.cs` en una carpeta vacía y ejecuta `dotnet run tone.cs` (.NET 10 o posterior):
>
> ```csharp
> using var w = new BinaryWriter(File.Create("tone.wav"));
> const int rate = 16000; var n = rate;                       // one second
> w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
> w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
> w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
> w.Write("data"u8); w.Write(n * 2);
> for (var i = 0; i < n; i++) w.Write((short)(0.5 * 32767 * Math.Sin(2 * Math.PI * 440 * i / rate)));
> w.Flush();
> Console.WriteLine($"tone.wav: {new FileInfo("tone.wav").Length} bytes");   // 32,044 = 44 + 32,000
> ```
>
> Cambia `440` por `10000` y reprodúcelo de nuevo: oyes un tono de **6 kHz**, no de 10 kHz — aliasing (16 − 10 = 6).

## Autoevaluación

1. Un dispositivo entrega 48 kHz estéreo float32. ¿Cuántos bytes ocupan 100 ms, y en cuántas muestras se convierten
   en la pista de Earshot?
   <details><summary>Respuesta</summary>48,000 × 0.1 = 4,800 frames × 8 bytes = 38,400 bytes. En la pista: 1,600
   muestras (16 kHz × 0.1 s), 3,200 bytes.</details>
2. ¿Por qué las pistas de 16 kHz no pueden contener correctamente un silbido de 9 kHz?
   <details><summary>Respuesta</summary>Nyquist: 16 kHz solo contiene frecuencias por debajo de 8 kHz. El filtro del
   remuestreador elimina el silbido de 9 kHz antes de reducir la frecuencia (si no, se plegaría por aliasing a
   7 kHz).</details>
3. ¿Por qué Earshot promedia los canales en lugar de sumarlos?
   <details><summary>Respuesta</summary>Sumar dos canales a escala completa da 2.0, por encima de la escala
   completa, lo que produce clipping al convertir a 16 bits. Promediar se mantiene dentro de −1..1.</details>
4. El loopback no entregó nada entre el segundo 30 y el segundo 50. ¿Qué contiene `others.wav` ahí, y por qué?
   <details><summary>Respuesta</summary>Ceros. El temporizador de relleno de 2 segundos escribió silencio hasta el
   reloj compartido, así que el archivo mantiene la misma línea de tiempo que `me.wav` y que la reunión.</details>
5. ¿Cuál es la diferencia entre pico y RMS, y cuál usa cada función de Earshot?
   <details><summary>Respuesta</summary>El pico es la mayor muestra absoluta; el RMS es la raíz cuadrada de la media
   de los cuadrados (energía promedio). Los medidores usan el pico (`TrackWriter.Level`); el detector de voz de
   respaldo usa RMS sobre frames de 30 ms.</details>
6. ¿Por qué una muestra float de 1.2 necesita un clamp antes de `(short)` en C#?
   <details><summary>Respuesta</summary>1.2 × 32,767 = 39,320, fuera del rango de `short`. El cast sin comprobación
   daría la vuelta a un valor negativo (un clic fuerte). El clamp lo limita a 32,767 (un clipping leve).</details>
7. ¿Por qué las pistas se convierten durante la grabación y no después de la reunión?
   <details><summary>Respuesta</summary>Para que la transcripción en vivo y la diarización puedan leer los archivos
   en crecimiento en el formato de Whisper, los archivos ocupan 1/12 del tamaño nativo (*para 48 kHz estéreo
   float*), y no hay que convertir nada cuando termina la reunión.</details>

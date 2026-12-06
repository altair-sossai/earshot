# MP3 y compresión de audio

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** los códecs con pérdida como MP3 hacen que los archivos de audio sean diez o más veces más
> pequeños descartando lo que es poco probable que un oyente perciba, lo que es perfecto para volver a escuchar una
> reunión y un error para cualquier cosa que deba procesar las muestras originales.

## El problema que resuelve

El audio sin comprimir es grande: las dos pistas de Earshot ocupan unos 230 MB por hora de reunión. Conservadas
durante 30 días, una agenda llena acaba llenando un disco. Aun así, la gente quiere **escuchar** una reunión junto a
su transcripción ("¿dijo quince o cincuenta?"). La compresión da un archivo lo bastante pequeño como para guardarlo
junto a cada transcripción.

## Analogía

> 💡 **Analogía.** Resumir un correo largo. Un resumen **sin pérdida** es un archivo ZIP: más pequeño, pero vuelve
> cada palabra. Un resumen **con pérdida** conserva el sentido y descarta el relleno: mucho más corto, y no puedes
> reconstruir el original exacto. MP3 es del tipo con pérdida, guiado por lo que nota el oído humano. Dónde deja de
> funcionar la analogía: un MP3 se decodifica de vuelta a una forma de onda de longitud completa; suena casi igual,
> pero cada muestra es ligeramente distinta.

## Cómo funciona

### Sin pérdida frente a con pérdida

| | Sin pérdida (FLAC, ZIP de un WAV) | Con pérdida (MP3, AAC, Opus) |
|---|---|---|
| ¿Vuelven las muestras originales? | Exactamente | No, una aproximación |
| Proporción típica para voz | ~2:1 (*ilustrativo*) | 10:1 y más |
| Bueno para | Archivar, procesamiento posterior | Escuchar, streaming |

### Cómo decide un codificador con pérdida qué descartar (psicoacústica)

1. **Cortar en tramas.** MP3 (MPEG-1 Layer III) procesa tramas de 1152 muestras.
2. **Pasar al dominio de la frecuencia.** Un banco de filtros y una transformada (MDCT) convierten cada trama en la
   intensidad de muchas bandas de frecuencia.
3. **Modelar el oído.** Un *modelo psicoacústico* estima, por banda, cuánto ruido pasaría desapercibido:
   - **enmascaramiento**: un sonido fuerte oculta los sonidos más débiles en frecuencias cercanas (y justo antes y
     después de él en el tiempo);
   - **umbral de audición**: los sonidos muy débiles, y las frecuencias muy altas o muy bajas, apenas se oyen.
4. **Cuantizar a lo grueso donde nadie lo oirá.** Los bits van a las bandas que importan; las demás reciben pocos o
   ninguno.
5. **Empaquetar** el resultado al **bitrate** (tasa de bits, bits por segundo) elegido, con codificación Huffman.

El decodificador invierte los pasos 5 → 2 y obtiene una forma de onda que suena como la original.

### Bitrate, frecuencia de muestreo, tamaño

- El **bitrate** fija el tamaño: `bytes per second = bitrate / 8`. 48 kbps → 6000 bytes/s → **21,6 MB por hora**.
- **CBR** mantiene el bitrate constante; **VBR** lo varía según el contenido (Earshot le pide al codificador un
  bitrate objetivo y no configura VBR).
- **Frecuencias de muestreo**: MPEG-1 Layer III define 32, 44,1 y 48 kHz (MPEG-2 y 2.5 añaden 8–24 kHz).
- **Retardo del codificador**: los archivos MP3 suelen empezar con unos milisegundos de silencio extra añadidos por
  el codificador, así que un MP3 puede quedar muy ligeramente desplazado respecto a su origen (comportamiento general
  de MP3, *no medido para Earshot*). Para escuchar una reunión, es imperceptible.

### Los números de Earshot

| | `me.wav` / `others.wav` | `<transcript>.mp3` |
|---|---|---|
| Contenido | Un lado cada uno | Los dos lados mezclados (o un lado para `.me` / `.others`) |
| Formato | PCM, 16 kHz, mono, 16 bits | MP3, 32 kHz, mono, 48 kbps |
| Tamaño por hora | 115,2 MB cada uno | unos 21,6 MB |
| Se usa para | Whisper, diarización, huellas de voz, clips, retranscripción | Escuchar |
| Se conserva | Hasta la retención (`Audio.KeepAudio`) | Con la transcripción; la retención los borra juntos |

```mermaid
flowchart LR
    A["me.wav 16 kHz"] --> M["Mezcla: sumar muestras<br/>(mismo reloj)"]
    B["others.wav 16 kHz"] --> M
    M --> R["remuestreador WDL → 32 kHz"]
    R --> P["ToWaveProvider16 (PCM de 16 bits)"]
    P --> E["MediaFoundationEncoder.EncodeToMp3<br/>48 kbps (codificador MP3 de Windows)"]
    E --> F["0902-ms-teams.mp3"]
    E -.->|"falla (edición N de Windows)"| W["0902-ms-teams.wav en su lugar"]
```

Por qué estas elecciones (de [`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) y
del commit `18d918e`):

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;
```

- Se usa el codificador MP3 **de Windows** (al que se llega a través de Media Foundation), así que Earshot no
  incluye ninguna biblioteca de MP3.
- 32 kHz es la frecuencia más baja que acepta ese codificador; remuestrear al alza la mezcla de 16 kHz no añade nada
  ni pierde nada.
- Si falta Media Foundation (ediciones "N" de Windows), la exportación recurre a WAV.
- Las pistas WAV se mantienen **sin pérdida** porque todo lo que analiza el audio (Whisper, VAD, embeddings de
  hablantes) funciona mejor con las muestras originales, y a partir de ellas se puede volver a transcribir un
  fragmento.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Mezcla las pistas y codifica MP3 (32 kHz, 48 kbps), recurre a WAV; nombres `<base>.mp3`, `.me.mp3`, `.others.mp3`; `FilesOf` los encuentra para la retención. |
| [`WavFile.ConvertToWhisperFormat`](../03-modules/core-audio.md#wavfile) | Decodifica MP3/M4A/... con `MediaFoundationReader` para `earshot transcribe <file>` y para enseñar una voz a partir de un archivo. |
| `SessionTranscriber` ([Pipeline](../03-modules/core-pipeline.md)) | Llama al exportador cuando se escribe la transcripción, o en el modo solo grabación (nombre base `meeting` en la carpeta de la sesión, y luego borra los WAV si `Audio.KeepAudio = false`). |
| `RetentionService` ([Retención](../03-modules/core-retention.md)) | Borra el audio exportado junto con su transcripción. |
| `TranscriptAudioTests.Mp3_audio_is_much_smaller_than_wav` | 3 s de reunión: MP3 entre 1 KB y 40 KB (comentario: ~18 KB), WAV 96 KB; el MP3 se decodifica en 2,9–3,2 s. |

Ajustes: `Output.TranscriptAudio` (`["Meeting"]` por defecto; `Me`, `Others`, cualquier combinación, `[]` =
ninguno) y `Output.TranscriptAudioFormat` (`Mp3` o `Wav`).

## 🧪 Pruébalo

Codifica un tono de 10 segundos como lo hace Earshot y compara los tamaños. Guárdalo como `mp3.cs` y ejecuta
`dotnet run mp3.cs` (.NET 10 o posterior, Windows con Media Foundation):

```csharp
#:package NAudio.Wasapi@3.3.0
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

var tone = new SignalGenerator(16000, 1) { Frequency = 440, Gain = 0.3 }.Take(TimeSpan.FromSeconds(10));
WaveFileWriter.CreateWaveFile16("tone.wav", tone);

MediaFoundationApi.Startup();
using (var reader = new WaveFileReader("tone.wav"))
{
    var pcm = new WdlResamplingSampleProvider(reader.ToSampleProvider(), 32000).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, "tone.mp3", 48000);
}

Console.WriteLine($"WAV {new FileInfo("tone.wav").Length:N0} bytes, MP3 {new FileInfo("tone.mp3").Length:N0} bytes");
```

Espera unos 320 KB para el WAV (10 s × 32.000 bytes) y unos 60 KB para el MP3 (10 s × 6000 bytes).

## Para profundizar

- 📚 [MP3](https://en.wikipedia.org/wiki/MP3) y [Psychoacoustics](https://en.wikipedia.org/wiki/Psychoacoustics) (Wikipedia)
- 📚 [MP3 encoder (Media Foundation)](https://learn.microsoft.com/windows/win32/medfound/mp3-audio-encoder) (Microsoft Learn: formatos admitidos)
- 📚 [Media Foundation programming guide](https://learn.microsoft.com/windows/win32/medfound/media-foundation-programming-guide) (Microsoft Learn)
- 📚 [Audio digital § 12](../02-fundamentals/01-digital-audio.md#12-compresión-y-mp3-en-breve)

## Autoevaluación

1. ¿Por qué Earshot conserva las pistas WAV aunque guarde un MP3?
   <details><summary>Respuesta</summary>El MP3 es con pérdida: sus muestras difieren de las originales. Whisper, el
   VAD y los modelos de hablantes trabajan con el PCM original de 16 kHz, y a partir de él se puede volver a
   transcribir un fragmento.</details>
2. ¿Cuánto ocupa el MP3 de una reunión de 90 minutos a 48 kbps?
   <details><summary>Respuesta</summary>48.000 / 8 = 6000 bytes/s × 5400 s = 32,4 MB.</details>
3. ¿Por qué se remuestrea la mezcla a 32 kHz antes de codificarla?
   <details><summary>Respuesta</summary>El codificador MP3 de Windows solo acepta 32, 44,1 o 48 kHz; 32 kHz es la menor.</details>
4. ¿Qué pasa en una edición N de Windows sin el Media Feature Pack?
   <details><summary>Respuesta</summary>La codificación MP3 lanza una excepción; el MP3 a medio escribir se borra y el
   audio se guarda en su lugar como WAV junto a la transcripción.</details>
5. ¿Qué decide el modelo psicoacústico?
   <details><summary>Respuesta</summary>Para cada banda de frecuencia de cada trama, cuánto ruido de cuantización se
   puede ocultar (por enmascaramiento o por debajo del umbral de audición), para que los bits vayan solo adonde el
   oído lo notaría.</details>

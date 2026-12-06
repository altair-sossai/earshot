# Muestreo y PCM

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el audio digital es una lista de números, cada uno la altura de la onda sonora medida en un
> instante regular (una *muestra*); guardar esos números tal cual, uno detrás de otro, se llama PCM.

## El problema que resuelve

El sonido es un cambio continuo de la presión del aire. Un equipo solo guarda números discretos. Para grabar,
procesar y reproducir sonido, necesitamos una forma de convertir la onda continua en números **sin perder lo que
importa**, y de vuelta. El muestreo decide *cuándo* medimos; la cuantización decide *con cuánta precisión*; PCM es
la forma más simple de guardar el resultado.

## Analogía

> 💡 **Analogía.** Una cámara de cine no graba el movimiento: toma 24 fotos fijas por segundo, y tu cerebro ve
> movimiento. El muestreo hace lo mismo con el sonido: 16.000 "fotos" de la altura de la onda por segundo. Si algo se
> mueve demasiado rápido para la frecuencia de fotogramas (una rueda girando), la película lo muestra mal: la rueda
> parece girar hacia atrás. Eso es el **aliasing**, y el audio también lo tiene. Dónde se detiene la analogía: una
> onda sonora muestreada lo bastante rápido se puede reconstruir **exactamente** (no solo "parece suave"), que es la
> clave de la regla de Nyquist de más abajo.

## Cómo funciona

### Muestreo

Se mide la señal cada 1/*f*ₛ segundos, donde *f*ₛ es la **frecuencia de muestreo**. A 16 kHz (las pistas de
Earshot) eso es cada 62,5 microsegundos.

**Nyquist–Shannon:** una señal que solo contiene frecuencias por debajo de *f*ₛ/2 se puede reconstruir exactamente a
partir de sus muestras. *f*ₛ/2 es la **frecuencia de Nyquist**: 8 kHz para las pistas de Earshot. Todo lo que esté
por encima debe filtrarse **antes** de muestrear (o antes de reducir la frecuencia); si no, se pliega como una
frecuencia más baja falsa: un tono a *f* > *f*ₛ/2 aparece en |*f*ₛ − *f*| (para *f* entre *f*ₛ/2 y *f*ₛ).

### Cuantización

Cada muestra se redondea a un número con una precisión fija, la **profundidad de bits**:

| Formato | Rango | Escalones | Bytes |
|---|---|---|---|
| 8 bits sin signo | 0 … 255 (128 = cero) | 256 | 1 |
| 16 bits con signo | −32.768 … 32.767 | 65.536 | 2 |
| 24 bits con signo | −8.388.608 … 8.388.607 | 16,7 millones | 3 |
| 32 bits con signo | −2³¹ … 2³¹−1 | 4.300 millones | 4 |
| float IEEE de 32 bits | −1,0 … 1,0 por convención (se puede superar) | ~24 bits de precisión | 4 |

Cada bit añade unos 6 dB de rango dinámico: 16 bits ≈ 96 dB.

### PCM, tramas e intercalado

**PCM** (pulse-code modulation, modulación por impulsos codificados) es la lista cruda de muestras cuantizadas. Con
varios **canales**, las muestras de un instante forman una **trama** (frame), y las tramas se suceden:
`L R L R ...` (intercaladas). El **block align** es el tamaño de una trama en bytes, y el **byte rate** es
`sample rate × block align`.

### Un ejemplo completo con los formatos reales de Earshot

Un micrófono en modo compartido en Windows suele entregar 48 kHz, 2 canales, float de 32 bits (*ilustrativo*;
Earshot registra en el log el formato real en cada arranque). La pista de Earshot es de 16 kHz, 1 canal, entero de
16 bits.

| | Dispositivo (ilustrativo) | Pista de Earshot |
|---|---|---|
| Frecuencia de muestreo | 48.000 Hz | 16.000 Hz |
| Canales | 2 | 1 |
| Tipo de muestra | float32 | int16 |
| Block align | 8 bytes | 2 bytes |
| Byte rate | 384.000 B/s | 32.000 B/s |
| 100 ms | 4800 tramas = 38.400 bytes | 1600 muestras = 3200 bytes |

Convertir una trama: izquierda = 0,25, derecha = 0,35 (floats). Mezcla a mono: (0,25 + 0,35) / 2 = 0,30. Tras el
remuestreo, supongamos que una muestra de 16 kHz vale 0,30. A int16: 0,30 × 32.767 = 9830,1 → 9830 → bytes `66 26`
(little-endian: 9830 = 0x2666). Al leerlo de vuelta: 9830 / 32.768 = 0,29999.

```mermaid
flowchart LR
    A["bytes de WASAPI<br/>float32 L,R,L,R..."] -->|"SampleConverter.ToMono<br/>media de los canales"| B["float mono<br/>48 kHz"]
    B -->|"remuestreador WDL<br/>paso bajo + interpolar"| C["float mono<br/>16 kHz"]
    C -->|"× 32767, recortar,<br/>(short)"| D["int16 little-endian<br/>me.wav"]
    D -->|"PcmTrackReader<br/>÷ 32768"| E["float[] para Whisper"]
```

### Formatos enteros, decodificados

De [`SampleConverter.ReadSample`](../../../../src/Earshot.Core/Audio/SampleConverter.cs):

```csharp
4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
1 => (bytes[0] - 128) / 128f,
```

- **Little-endian**: el byte menos significativo va primero. WAV y el audio de Windows son siempre little-endian.
- **24 bits**: se desplazan los tres bytes a la parte alta de un int de 32 bits para que el bit de signo caiga en el
  bit 31, y luego se divide entre 2³¹.
- **8 bits es sin signo**: 128 es el centro, así que primero se resta 128.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) | Decodifica cualquier buffer PCM entero/float y lo mezcla a floats mono; reconoce el float oculto en `WAVE_FORMAT_EXTENSIBLE`. |
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Remuestrea a 16 kHz y escribe PCM int16; `SampleRate = 16000` es la frecuencia de referencia de Earshot. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Lee de vuelta el PCM int16 como floats por índice de muestra o por tiempo (redondeado hacia abajo a una muestra entera). |
| [`WavFile`](../03-modules/core-audio.md#wavfile) | Corta y recorta en tramas enteras (`BlockAlign`); convierte otros archivos a 16 kHz mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Suma pistas PCM alineadas muestra a muestra; remuestrea a 32 kHz para MP3. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md) | Le da a Whisper muestras float de 16 kHz leídas de las pistas. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md) | Trabaja con las muestras float en tramas de 30 ms (480 muestras a 16 kHz). |

## 🧪 Pruébalo

Guárdalo como `alias.cs` y ejecuta `dotnet run alias.cs` (.NET 10 o posterior). Muestrea una senoide de 10 kHz y otra
de 6 kHz a 16 kHz e imprime las primeras muestras una al lado de la otra:

```csharp
const int rate = 16000;
for (var n = 0; n < 8; n++)
{
    var tenK = Math.Sin(2 * Math.PI * 10000 * n / rate);
    var sixK = Math.Sin(2 * Math.PI * 6000 * n / rate);
    Console.WriteLine($"n={n}  10 kHz: {tenK,7:F3}   6 kHz: {sixK,7:F3}");
}
```

Las dos columnas tienen las mismas magnitudes con signos opuestos: a 16 kHz, un tono de 10 kHz **es** un tono de
6 kHz (con la fase invertida). Nada después del muestreo puede distinguirlos; por eso el filtro debe ir primero.

## Para profundizar

- 📚 [Nyquist–Shannon sampling theorem](https://en.wikipedia.org/wiki/Nyquist%E2%80%93Shannon_sampling_theorem) (Wikipedia)
- 📚 [WAVEFORMATEX structure](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) y [WAVEFORMATEXTENSIBLE](https://learn.microsoft.com/windows/win32/api/mmreg/ns-mmreg-waveformatextensible) (Microsoft Learn)
- 📚 [Pulse-code modulation](https://en.wikipedia.org/wiki/Pulse-code_modulation) (Wikipedia)
- 📚 [Audio digital](../02-fundamentals/01-digital-audio.md): la página de fundamentos de esta wiki.

## Autoevaluación

1. ¿Cuál es la frecuencia de Nyquist de las pistas de Earshot, y qué significa para la voz?
   <details><summary>Respuesta</summary>8 kHz (la mitad de 16 kHz). Se conservan las frecuencias de hasta 8 kHz, lo
   que cubre lo que hace inteligible la voz; las más altas se filtran.</details>
2. ¿Cuántos bytes ocupa un segundo de un archivo estéreo de 44,1 kHz y 16 bits?
   <details><summary>Respuesta</summary>44.100 × 2 × 2 = 176.400 bytes.</details>
3. ¿Por qué `SampleConverter` divide el int16 entre 32.768 pero `TrackWriter` multiplica por 32.767?
   <details><summary>Respuesta</summary>Al leer: dividir entre 32.768 lleva −32.768 exactamente a −1,0. Al escribir:
   multiplicar por 32.767 lleva +1,0 al mayor int16 positivo; los valores que lo superan se recortan. La diminuta
   asimetría (0,003 %) es inaudible.</details>
4. Una muestra de 24 bits está guardada como los bytes `00 00 80`. ¿Qué valor tiene?
   <details><summary>Respuesta</summary>Desplazada queda `0x80000000` = −2.147.483.648 → −1,0, el valor más negativo
   (escala completa).</details>
5. ¿Por qué un corte en un archivo PCM debe caer en un múltiplo del block align?
   <details><summary>Respuesta</summary>Si no, la trama siguiente empieza en medio de una muestra o de otro canal:
   las muestras se leen mal (ruido) o los canales se intercambian.</details>

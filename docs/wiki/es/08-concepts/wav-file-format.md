# Formato de archivo WAV

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un archivo WAV es una pequeña cabecera que describe el formato del audio, seguida de las
> muestras PCM crudas, todo organizado en "chunks" RIFF (un id de 4 letras, un tamaño de 4 bytes y luego el
> contenido).

## El problema que resuelve

Los bytes PCM crudos no significan nada por sí solos: ¿es 16 kHz o 48 kHz? ¿Mono o estéreo? ¿Enteros de 16 bits o
floats? Un formato de archivo debe llevar esa descripción junto con los datos, de forma lo bastante simple como para
que cualquier programa pueda leerla. WAV, creado por Microsoft e IBM en 1991, hace exactamente eso y nada más, por
eso sigue siendo el formato universal para el audio sin comprimir, y el formato en el que graba Earshot.

## Analogía

> 💡 **Analogía.** Un contenedor de transporte con una etiqueta en la puerta: "contenido: 32.000 bytes de audio de
> 16 kHz, mono, 16 bits". La etiqueta (cabecera) es pequeña; la carga (las muestras) es todo lo demás. Dónde se
> detiene la analogía: la etiqueta indica el **tamaño** de la carga, y ese número solo se puede escribir cuando la
> carga ha terminado; si el camión sale antes de tiempo (una caída), la etiqueta es incorrecta. Todo el manejo de
> caídas de Earshot consiste en arreglar esa etiqueta.

## Cómo funciona

### Chunks RIFF

Un archivo WAV es un archivo **RIFF** (Resource Interchange File Format). Todo es un chunk:

```
offset size  content
0      4     "RIFF"
4      4     size of the rest of the file (file length − 8), little-endian uint32
8      4     "WAVE"
12     ...   chunks: each = id (4 ASCII chars) + size (uint32) + body (+ 1 pad byte if size is odd)
```

Los dos chunks que necesita todo WAV:

- **`fmt `** (con un espacio): el formato. Para PCM, 16 bytes:

| Offset en el cuerpo | Tamaño | Campo | Pista de Earshot |
|---|---|---|---|
| 0 | 2 | etiqueta de formato (1 = PCM, 3 = float IEEE, 0xFFFE = extensible) | 1 |
| 2 | 2 | canales | 1 |
| 4 | 4 | frecuencia de muestreo | 16.000 |
| 8 | 4 | byte rate (frecuencia × block align) | 32.000 |
| 12 | 2 | block align (canales × bytes por muestra) | 2 |
| 14 | 2 | bits por muestra | 16 |

- **`data`**: las muestras, PCM intercalado, little-endian.

Pueden aparecer otros chunks (`LIST` con metadatos, `fact` para formatos que no son PCM); un lector debe saltarse
los chunks que no conoce, usando su tamaño, y tener en cuenta el byte de relleno tras un cuerpo de tamaño impar.

### La cabecera canónica de 44 bytes: un volcado real

Los bytes de abajo los produjo el `WaveFileWriter` de NAudio 3.3.0 (la clase y la versión que usa Earshot) para un
archivo de 16 kHz, mono, 16 bits, con 64 bytes de muestras, justo después de un `Flush()`:

```
52 49 46 46  64 00 00 00  57 41 56 45  66 6D 74 20    "RIFF" 100 "WAVE" "fmt "
10 00 00 00  01 00 01 00  80 3E 00 00  00 7D 00 00    16 | PCM, 1 ch | 16000 Hz | 32000 B/s
02 00 10 00  64 61 74 61  40 00 00 00  ...samples...   align 2, 16 bit | "data" | 64 bytes
```

- `64 00 00 00` en el offset 4 = 100 = 108 (longitud del archivo) − 8.
- `80 3E 00 00` = 0x3E80 = 16.000; `00 7D 00 00` = 0x7D00 = 32.000.
- `40 00 00 00` en el **offset 40** = 64 bytes de datos. Las muestras empiezan en el offset 44.

### Los dos tamaños y el problema de las caídas

El tamaño RIFF (offset 4) y el tamaño de los datos (offset 40 en la disposición canónica) dependen de cuánto audio
haya. Un escritor que graba durante una hora solo los conoce al final. Un escritor típico pone ceros al principio y
escribe los valores reales cuando se cierra el archivo. Si el proceso muere antes, la cabecera dice "0 bytes de
audio" mientras el archivo contiene una hora: muchos reproductores muestran entonces un archivo vacío.

Dos defensas, ambas usadas por Earshot:

1. **Actualizar la cabecera con regularidad** mientras se escribe. El `WaveFileWriter.Flush()` de NAudio reescribe
   los dos tamaños con los valores actuales (como se ve en el volcado de arriba). `TrackWriter` hace flush cada 5
   segundos.
2. **Repararla a posteriori**: el tamaño real de los datos es "todo desde el principio del cuerpo de `data` hasta el
   final del archivo", redondeado hacia abajo a muestras enteras. `WavFile.RepairHeader` escribe eso.

```mermaid
flowchart TB
    A["Grabación: TrackWriter escribe muestras"] --> B{"¿5 s desde el último flush?"}
    B -->|sí| C["WaveFileWriter.Flush():<br/>tamaños de los offsets 4 y 40 actualizados"]
    B -->|no| A
    C --> A
    A -->|"proceso matado"| D["Archivo en disco: cabecera desfasada como mucho ~5 s"]
    D --> E["Siguiente arranque: sesión reanudada"]
    E --> F["SessionTranscriber: WavFile.RepairHeader<br/>tamaño de datos = longitud − 44, par"]
    F --> G["Whisper lee la pista completa"]
```

### Límites

Los tamaños son enteros sin signo de 32 bits: un WAV no puede describir más de 4 GiB. A los 32.000 bytes por segundo
de Earshot, una pista llega a ese límite tras unas 37 horas. (Formatos como RF64 o W64 eliminan el límite; Earshot no
los necesita). `RepairHeader` limita el valor a `uint.MaxValue` en cualquier caso.

### Leer un archivo mientras se escribe

El tamaño de los datos de la cabecera le dice a un lector cuánto audio leer. Otro proceso (u otra parte del mismo
programa) puede abrir un WAV que todavía se está grabando y leer hasta el último tamaño escrito por el flush, **si**
lo abre con un modo de compartición que tolere a un escritor (`FileShare.ReadWrite`). El `PcmTrackReader` de Earshot
hace exactamente eso para la transcripción en vivo: ve la pista hasta el último flush de 5 segundos.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Escribe `me.wav` / `others.wav` a través de `WaveFileWriter`; `FlushPeriodically` actualiza los tamaños cada 5 s. |
| [`WavFile.RepairHeader`](../03-modules/core-audio.md#wavfile) | Encuentra el chunk `data` y reescribe los dos tamaños a partir de la longitud del archivo (muestras enteras de 16 bits). Se llama antes de cada transcripción. |
| [`WavFile.Truncate`](../03-modules/core-audio.md#wavfile) | Lee `byteRate`/`blockAlign` de `fmt `, corta el archivo en un bloque entero y luego lo repara (se usa para quitar el silencio de una suspensión). |
| `WavFile.TryReadRiffHeader`, `ReadChunks`, `RiffChunk` | El parser RIFF mínimo: comprobación de `RIFF....WAVE`, recorrido de los chunks con bytes de relleno. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Abre con `FileShare.ReadWrite \| FileShare.Delete` para leer pistas en vivo; comprueba PCM de 16 bits mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Escribe un `.wav` junto a la transcripción cuando `TranscriptAudioFormat = Wav`, o cuando falla la codificación MP3. |
| `WavFileTests` | [`tests/Earshot.Tests/Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs): reparación tras caídas, chunks impares, archivos AVI, archivos cortos. |

## 🧪 Pruébalo

Escribe un WAV diminuto y vuelve a leer su cabecera, solo con PowerShell. (No se toca ningún dato de Earshot).

```powershell
$path = "$env:TEMP\header-demo.wav"
$data = [byte[]]::new(64)                                   # 32 samples of silence
$ms = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($ms)
$w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $data.Length)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
$w.Write([Text.Encoding]::ASCII.GetBytes('fmt ')); $w.Write([int]16); $w.Write([int16]1); $w.Write([int16]1)
$w.Write([int]16000); $w.Write([int]32000); $w.Write([int16]2); $w.Write([int16]16)
$w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$data.Length); $w.Write($data); $w.Flush()
[IO.File]::WriteAllBytes($path, $ms.ToArray())
$b = [IO.File]::ReadAllBytes($path)
($b[0..43] | ForEach-Object { $_.ToString('X2') }) -join ' '
"sample rate = " + [BitConverter]::ToInt32($b, 24) + ", data bytes = " + [BitConverter]::ToInt32($b, 40)
```

La cabecera que imprime es, byte a byte, la que NAudio escribió en el volcado de arriba. Después simula una caída
poniendo a cero el tamaño de los datos, `[Array]::Clear($b, 40, 4); [IO.File]::WriteAllBytes($path, $b)`, y abre el
archivo en un reproductor: parece vacío, aunque las muestras siguen ahí. Ese es el estado que arregla
`RepairHeader`.

## Para profundizar

- 📚 [Resource Interchange File Format (RIFF)](https://learn.microsoft.com/windows/win32/xaudio2/resource-interchange-file-format--riff-) (Microsoft Learn)
- 📚 [WAVEFORMATEX](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) (el cuerpo de `fmt `)
- 📚 [WAVE PCM soundfile format](http://soundfile.sapp.org/doc/WaveFormat/) (una descripción clásica de una página)
- 📚 `WaveFileWriter` y `WaveFileReader` de NAudio ([código fuente en GitHub](https://github.com/naudio/NAudio))

## Autoevaluación

1. ¿En qué offsets están los dos tamaños de una cabecera WAV canónica de 44 bytes, y qué cuentan?
   <details><summary>Respuesta</summary>Offset 4: el tamaño RIFF, longitud del archivo − 8. Offset 40: el tamaño de
   los datos, los bytes de muestras después del offset 44.</details>
2. Un WAV con el formato de Earshot mide 1.600.045 bytes y su tamaño de datos dice 0. ¿Qué escribe `RepairHeader`?
   <details><summary>Respuesta</summary>Datos = 1.600.045 − 44 = 1.600.001 → redondeado a muestras enteras,
   1.600.000. RIFF = 1.600.045 − 8 = 1.600.037.</details>
3. ¿Por qué un lector de chunks debe sumar un byte después de un chunk de tamaño impar?
   <details><summary>Respuesta</summary>RIFF alinea los chunks en límites de 2 bytes: un cuerpo impar va seguido de
   un byte de relleno que el tamaño no cuenta.</details>
4. ¿Por qué la transcripción en vivo puede leer `me.wav` mientras se graba, y cuánto ve de él?
   <details><summary>Respuesta</summary>`PcmTrackReader` lo abre con `FileShare.ReadWrite`, así que el handle del
   escritor no lo bloquea. Ve tanto como indique el tamaño de los datos de la cabecera, actualizado por el flush de
   5 segundos.</details>
5. ¿Por qué `WavFile` rechaza un archivo que empieza por `RIFF....AVI ` aunque sea un archivo RIFF?
   <details><summary>Respuesta</summary>`TryReadRiffHeader` también comprueba que el tipo de formulario en el offset 8
   sea `WAVE`; un AVI es otro tipo de RIFF.</details>

# Audio

[← Detección](core-detection.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Transcripción →](core-transcription.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Audio/`](../../../../src/Earshot.Core/Audio/)

```
src/Earshot.Core/Audio/
├── AudioDevices.cs          ← lista micrófonos/altavoces y encuentra uno por id, por parte de su nombre, o el predeterminado de Windows
├── DualTrackRecorder.cs     ← graba "me.wav" (micrófono) y "others.wav" (loopback) con un mismo reloj; sigue los cambios de dispositivo; reinicia las capturas perdidas
├── RestartBudget.cs         ← decide si una captura que se detuvo puede reiniciarse una vez más (20 caídas seguidas, se reinicia tras 1 min de captura estable)
├── SampleConverter.cs       ← convierte los bytes de captura entrelazados en bruto (int16/24/32, float32/64) en muestras float mono
├── TrackWriter.cs           ← escribe un WAV de 16 kHz mono de 16 bits a medida que llegan los buffers: mezcla a mono, remuestrea, rellena huecos con silencio, vuelca la cabecera cada 5 s
├── WavFile.cs               ← repara/trunca cabeceras WAV, convierte cualquier audio a 16 kHz mono, recorta fragmentos; PcmTrackReader lee una pista por tiempo
├── MeetingAudioExporter.cs  ← mezcla las pistas y guarda "<transcript>.mp3" (o .wav), ".me.mp3", ".others.mp3" junto a la transcripción
└── ReplayRecording.cs       ← solo copias de prueba: una reunión grabada reproducida de nuevo como la reunión que se está grabando (ReplayTrack, ReplayRecording)
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Dónde | Papel |
|---|---|---|
| `RecordingEngine` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Crea un `DualTrackRecorder` por reunión (mediante una fábrica), lo arranca con el micrófono de la aplicación de reuniones (y su salida, con `Audio.FollowAppOutput` activado), llama a `SwitchMicrophone` / `SwitchOutput`, `Stop`, y a `WavFile.Truncate` después de una suspensión. Consulta [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Construye el motor con `() => new DualTrackRecorder(options.Audio)`, o, en una copia de prueba con `EARSHOT_REPLAY` definida, con `ReplayRecording` como fuente del micrófono, grabador y fuente del título. |
| `TaskReplay` | [`TaskDetection/TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | `earshot tasks replay`: vuelve a escribir poco a poco las pistas de una reunión grabada con `ReplayTrack`. Ver [Detección de tareas](core-task-detection.md). |
| `RecordCommand` | [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: usa `DualTrackRecorder` directamente, muestra los medidores `MicLevel` / `SystemLevel`. |
| `DevicesCommand`, `ConfigCommands`, `RecordingViewModel` | CLI y App | `AudioDevices.List()` para `earshot devices`, el asistente de configuración y la lista de micrófonos de la app. |
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Llama a `WavFile.RepairHeader` antes de transcribir, y a `MeetingAudioExporter.Export` al escribir la transcripción (o en el modo solo grabación). |
| `WhisperTranscriber`, `SpeakerDiarizer`, `VoiceEmbedder`, `VoiceTeacher` | Transcripción y Diarización | Leen las pistas mediante `PcmTrackReader` (`OpenWhisperTrack`, `LiveMargin`). |
| `TranscribeCommand` | [`Cli/Commands/TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs) | `WavFile.IsWhisperFormat`, `ConvertToWhisperFormat`, `WriteClip` para `earshot transcribe <file> --from --to`. |
| `RecordingsCommands` | [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export`: repara las cabeceras y exporta el audio de reuniones anteriores. |
| `RetentionService` | [`Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | `MeetingAudioExporter.FilesOf` para borrar el audio junto a una transcripción caducada. |
| `AudioOptions`, `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `MicDevice`, `CaptureSystemAudio`, `SystemDevice`, `FollowAppOutput`, `KeepAudio`, `TranscriptAudio`, `TranscriptAudioFormat`. |
| Pruebas | [`tests/Earshot.Tests/Audio/`](../../../../tests/Earshot.Tests/Audio/), [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs), [`Support/AudioFactory.cs`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs) | Consulta [Pruebas](#pruebas). |

## Para qué sirve

> 📖 **Desde cero:** [Muestreo y PCM](../08-concepts/sampling-and-pcm.md), [Formato de archivo WAV](../08-concepts/wav-file-format.md),
> [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md), [COM interop](../08-concepts/com-interop.md)
> y [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md). Las páginas de fundamentos
> [Audio digital](../02-fundamentals/01-digital-audio.md) y [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md)
> cuentan la historia completa.

Cuando [Detección](core-detection.md) dice "empezó una reunión en Teams, con el micrófono de los auriculares", alguien tiene que
convertir el sonido en archivos. Ese es este módulo. El problema tiene más aristas de lo que parece:

1. **Dos fuentes, una línea de tiempo.** Tu voz viene del micrófono. Las demás personas salen de tus
   altavoces o auriculares. Earshot graba las dos, como dos archivos separados (`me.wav` y `others.wav`), para que la
   transcripción pueda decir quién es "Me" y quién es "Others" sin adivinar. Pero los dos archivos deben seguir
   **alineados**: el segundo 754 de un archivo debe ser el segundo 754 del otro, y de la reunión.
2. **Los altavoces están en silencio la mayor parte del tiempo, y entonces no entregan nada.** La captura *loopback* de Windows (la
   copia de lo que reproducen los altavoces) no envía ningún dato mientras no suena nada. Un escritor ingenuo haría un
   archivo más corto que la reunión y que se desfasa respecto a la pista del micrófono.
3. **Los dispositivos van y vienen.** Se conectan unos auriculares Bluetooth, se desenchufan unos auriculares USB, la aplicación de reuniones pasa a
   otro micrófono o (seguida solo con `Audio.FollowAppOutput` activado) suena en otra salida. La grabación debe seguirlos y
   no debe detenerse.
4. **El proceso puede morir.** Un fallo, un corte de luz, una actualización. Lo que se haya grabado debe seguir siendo un archivo de audio válido.
5. **Whisper quiere un formato.** 16 kHz, mono, PCM de 16 bits. Los dispositivos dan lo que les parece (a menudo 48 kHz
   estéreo en float de 32 bits).
6. **La gente quiere escuchar después.** Un MP3 pequeño junto a cada transcripción, con los dos lados mezclados.

Las respuestas, en una línea cada una: un único `Stopwatch` compartido por las dos pistas y silencio escrito en cada hueco
(`DualTrackRecorder`, `TrackWriter`); escuchar los eventos de dispositivo predeterminado de Windows y reiniciar las capturas perdidas
(`CaptureTrack`, `RestartBudget`); volcar la cabecera WAV cada 5 segundos y repararla a partir de la longitud del archivo
después de un fallo (`TrackWriter`, `WavFile.RepairHeader`); convertir cada buffer en cuanto llega (`SampleConverter`,
remuestreador WDL); mezclar y codificar con Media Foundation al final (`MeetingAudioExporter`).

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine
    participant Rec as DualTrackRecorder
    participant Mic as CaptureTrack (Me)
    participant Sys as CaptureTrack (Others)
    participant W as TrackWriter
    participant Win as WASAPI (Windows)
    Eng->>Rec: Start(dir, micDeviceId, outputDeviceId)
    Rec->>Rec: _clock.Restart()
    Rec->>Mic: Start() → AudioDevices.Find → WasapiCapture
    Rec->>Sys: Start() → WasapiLoopbackCapture
    Rec->>Rec: temporizador de relleno (2 s), vigila los dispositivos predeterminados
    loop cada ~100 ms de sonido
        Win-->>Mic: DataAvailable(bytes)
        Mic->>W: Write(bytes)
        W->>W: ToMono → ¿hueco? silencio → remuestrear → int16 → archivo
    end
    loop cada 2 s
        Rec->>Sys: PadToClock() (el loopback puede estar en silencio)
    end
    Win-->>Rec: DefaultDeviceChanged
    Rec->>Sys: SwitchTo(null) en un thread de trabajo
    Eng->>Rec: Stop()
    Rec->>Mic: Stop() + PadToClock
    Rec->>Sys: Stop() + PadToClock
    Rec->>W: Dispose() → cabecera final
```

## Los archivos en disco

Cada reunión tiene una carpeta bajo `Output.AudioDir` (por defecto `%LOCALAPPDATA%\Earshot\recordings`), creada por
`SessionStore.Create` en el [Pipeline](core-pipeline.md): `20261203-090200-ms-teams\`. Dentro:

| Archivo | Lo escribe | Contenido |
|---|---|---|
| `me.wav` | `TrackWriter` (mediante el `CaptureTrack` Me) | Micrófono, PCM de 16 kHz mono de 16 bits |
| `others.wav` | `TrackWriter` (mediante el `CaptureTrack` Others) | Loopback del dispositivo de salida, mismo formato; no existe cuando `CaptureSystemAudio` está desactivado o el loopback falló |
| `session.json` | `SessionStore` | El estado de la sesión, incluida la lista de pistas que devuelve `DualTrackRecorder.Start` |

A 16.000 muestras por segundo × 2 bytes, cada pista crece 32.000 bytes por segundo: 115,2 MB por hora, unos
230 MB por hora entre las dos (el README da la misma cifra). El MP3 junto a la transcripción (48 kbps) ocupa
unos 21,6 MB por hora.

---

## AudioDeviceInfo

```csharp
public sealed record AudioDeviceInfo(string Id, string Name, bool IsInput, bool IsDefault);
```

Una descripción simple de un endpoint de audio, para mostrarla: `earshot devices` imprime una tabla con ellos, y el asistente
de configuración (`ConfigCommands.AskMicrophone`) y la página *Grabación* de la app listan las entradas. `Id` es el id del endpoint de
Windows (una cadena como `{0.0.1.00000000}.{GUID}`), `Name` el nombre amigable ("Headset Microphone (Jabra
Evolve2 65)", *ilustrativo*), `IsDefault` si es el predeterminado para el rol que usa Earshot (ver abajo).

## AudioDevices

[`AudioDevices.cs`](../../../../src/Earshot.Core/Audio/AudioDevices.cs): una clase estática con dos métodos. Es
el único lugar que convierte "¿qué dispositivo?" en un `MMDevice` de NAudio.

### `List()`

```csharp
public static IReadOnlyList<AudioDeviceInfo> List()
{
    using var enumerator = new MMDeviceEnumerator();
    var result = new List<AudioDeviceInfo>();
    foreach (var (flow, role) in new[] { (DataFlow.Capture, Role.Communications), (DataFlow.Render, Role.Multimedia) })
    {
        string? defaultId = null;
        if (enumerator.HasDefaultAudioEndpoint(flow, role))
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(flow, role);
            defaultId = defaultDevice.ID;
        }

        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (device)
            {
                result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, flow == DataFlow.Capture, device.ID == defaultId));
            }
        }
    }

    return result;
}
```

Línea por línea:

- `new MMDeviceEnumerator()` crea el objeto COM de Windows `IMMDeviceEnumerator` (consulta
  [COM interop](../08-concepts/com-interop.md)). `using` lo libera al final del método.
- El bucle se ejecuta dos veces: micrófonos (`DataFlow.Capture`) con el rol de **comunicaciones**, y después salidas
  (`DataFlow.Render`) con el rol **multimedia**. Son los mismos roles que usa `Find` para "el predeterminado",
  así que "Default: yes" en `earshot devices` significa exactamente "el dispositivo que elegiría Earshot". (Los roles se explican en
  [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md#3-dispositivos-predeterminados-y-roles).)
- `HasDefaultAudioEndpoint` primero, porque `GetDefaultAudioEndpoint` lanza una excepción cuando no hay ninguno (un PC sin
  micrófono).
- `EnumerateAudioEndPoints(flow, DeviceState.Active)` lista solo los dispositivos presentes y habilitados; los desenchufados
  o deshabilitados quedan fuera.
- Cada `MMDevice` se libera justo después de copiar su id y su nombre: cada uno tiene una referencia COM.

### `Find(selector, input)`

```csharp
public static MMDevice? Find(string? selector, bool input)
{
    // Disposed here: a device it returns holds a COM reference of its own.
    using var enumerator = new MMDeviceEnumerator();
    var flow = input ? DataFlow.Capture : DataFlow.Render;

    if (string.IsNullOrWhiteSpace(selector))
    {
        var role = input ? Role.Communications : Role.Multimedia;
        return enumerator.HasDefaultAudioEndpoint(flow, role) ? enumerator.GetDefaultAudioEndpoint(flow, role) : null;
    }

    MMDevice? byName = null;
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        if (device.ID.Equals(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName?.Dispose();
            return device;
        }

        if (byName is null && device.FriendlyName.Contains(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName = device;
            continue;
        }

        device.Dispose();
    }

    return byName;
}
```

Qué hace:

1. **Selector vacío → el predeterminado de Windows** para el rol: micrófono de comunicaciones, salida multimedia. O
   `null` si no existe tal dispositivo.
2. **Si no, gana un id exacto.** El bucle guarda el primer dispositivo cuyo nombre amigable *contiene* el selector
   (`byName`), pero sigue buscando: si un dispositivo posterior tiene exactamente ese id, devuelve ese y libera la
   coincidencia por nombre. Por eso `Audio.MicDevice` puede contener un id completo o "parte de un nombre" (`"Jabra"`).
3. Cada dispositivo que no se devuelve se libera (`device.Dispose()`), así que no se pierde ninguna referencia COM.
4. `null` cuando nada coincidió. Quien llama decide qué hacer (`CaptureTrack.StartCapture` recurre al
   predeterminado y registra una advertencia).

> ⚠️ **Cuidado.** El `using var enumerator` se libera cuando `Find` retorna, pero el `MMDevice` que devolvió
> sigue siendo utilizable. Eso no es obvio con COM, y fue un cambio: el commit `0ef35d3` (05/12/2026) hizo que `Find`
> liberara su enumerador de inmediato "instead of leaving it to the finalizer (every capture start and device switch
> made one)". La prueba `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` demuestra que el dispositivo sigue
> funcionando después de que el enumerador desaparezca y después de una recolección de basura forzada.

## IAudioRecorder, TrackKind, RecordedTrack

```csharp
public interface IAudioRecorder : IDisposable
{
    bool IsRecording { get; }
    TimeSpan Elapsed { get; }
    float MicLevel { get; }
    float SystemLevel { get; }
    IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null);
    void SwitchMicrophone(string micDeviceId)
    {
    }

    void SwitchOutput(string outputDeviceId)
    {
    }

    void Stop();
}

public enum TrackKind { Me, Others }

public sealed record RecordedTrack(TrackKind Kind, string FileName);
```

`IAudioRecorder` existe por una razón: las pruebas. `RecordingEngine` recibe una fábrica `Func<IAudioRecorder>`, así que
las pruebas del motor usan un `FakeRecorder` ([`tests/Earshot.Tests/Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs))
que escribe un segundo de silencio por pista en lugar de abrir dispositivos reales.

- `Elapsed` es el reloj de la grabación. El motor lo usa para los desplazamientos de las capturas de pantalla, la duración de los fragmentos del modo continuo,
  las pasadas de la transcripción en vivo y la detección de suspensiones.
- `MicLevel` / `SystemLevel` son niveles de pico entre 0 y 1, que el panel, `earshot record`
  y la app muestran como medidores.
- `Start` devuelve la lista de archivos de pista que *producirá*: `[Me "me.wav"]`, más `[Others "others.wav"]` cuando
  el loopback arrancó. El motor guarda esa lista en `session.json`, para que el código posterior sepa qué archivos existen.
- `micDeviceId` / `outputDeviceId` son el micrófono desde el que captura la aplicación de reuniones y la salida en la que
  reproduce a los demás participantes, tal como los vio la detección (los dos se ignoran cuando la configuración fija un dispositivo).
  El motor pasa `outputDeviceId` solo con `Audio.FollowAppOutput` activado; si no, es null (la salida predeterminada).
- `SwitchMicrophone` y `SwitchOutput` tienen una **implementación por defecto** (una característica de C# 8: un método de interfaz
  con cuerpo) que no hace nada. Un grabador que no puede cambiar de dispositivo no necesita implementarlos.

`TrackKind` decide la etiqueta de las líneas de cada pista antes de la diarización ("Me" / "Others", a partir de
`Output.MeLabel` / `OthersLabel`) y qué archivo va a las exportaciones `.me.mp3` / `.others.mp3`.

## DualTrackRecorder

[`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs): el grabador real. Lo crea
el motor para cada reunión (`() => new DualTrackRecorder(options.Audio)` en `RunCommand`), y directamente
`earshot record`. Recibe el objeto `AudioOptions` en la construcción; como la fábrica lee
`options.Audio` cada vez, un cambio de configuración se aplica desde la siguiente reunión.

### Estado

| Campo | Significado |
|---|---|
| `_clock` (`Stopwatch`) | **El reloj compartido.** Las dos pistas le preguntan "¿qué hora es?" (`() => _clock.Elapsed`). `Elapsed` lo expone. |
| `_gate` (`Lock`) | Protege los campos de abajo: `Start`, `Stop`, `SwitchMicrophone`, `SwitchOutput` y el manejador de cambio de dispositivo lo toman. |
| `_mic`, `_system` (`CaptureTrack?`) | Las dos pistas. `_system` es null cuando el loopback está desactivado o falló. |
| `_padTimer` (`Timer?`) | Cada 2 s, rellena `others.wav` con silencio hasta el reloj. |
| `_deviceEvents`, `_deviceNotifications` | Un `MMDeviceEnumerator` y el cliente de notificaciones de NAudio, para enterarse de que "cambió el dispositivo predeterminado". |
| `_micFollowsDefault`, `_systemFollowsDefault` | Si cada pista se mueve cuando Windows cambia el dispositivo predeterminado. |
| `IsRecording` | True entre un `Start` correcto y `Stop`. |

Constantes: `MicFileName = "me.wav"`, `SystemFileName = "others.wav"`.

### `Start(directory, micDeviceId, outputDeviceId)` línea por línea

```csharp
lock (_gate)
{
    if (IsRecording)
    {
        throw new InvalidOperationException("Already recording.");
    }

    Directory.CreateDirectory(directory);
    _clock.Restart();
    var tracks = new List<RecordedTrack>();
```

El reloj arranca **antes** que cualquiera de las capturas. El instante cero de los dos archivos es este momento, así que las dos pistas lo comparten.

```csharp
    var micSelector = string.IsNullOrWhiteSpace(options.MicDevice) ? micDeviceId : options.MicDevice;
    _mic = new CaptureTrack(TrackKind.Me, Path.Combine(directory, MicFileName), micSelector, loopback: false, () => _clock.Elapsed);
    try
    {
        _mic.Start();
    }
    catch
    {
        _mic.Dispose();
        _mic = null;
        throw;
    }

    tracks.Add(new RecordedTrack(TrackKind.Me, MicFileName));
```

¿Qué micrófono? **Gana un dispositivo fijado** (`Audio.MicDevice`, un id o parte de un nombre). Si no, el dispositivo que usa la
aplicación de reuniones, que la detección averiguó a partir de la sesión de audio de la aplicación (`micDeviceId`, consulta
[Detección](core-detection.md#audiosessionmicusagesource)). Si no (`null`), el micrófono de comunicaciones predeterminado de
Windows. Esta regla viene del commit `73aeb10` ("Record from the meeting app's microphone"): grabar el
micrófono predeterminado mientras la aplicación de reuniones usa otro graba a la persona equivocada, o a nadie.

El micrófono es **obligatorio**: si no puede arrancar, la excepción sube y el motor registra "Could not start
recording", borra la carpeta de la sesión y vuelve a intentarlo 30 s después (`RetryDelay`).

```csharp
    if (options.CaptureSystemAudio)
    {
        var systemSelector = string.IsNullOrWhiteSpace(options.SystemDevice) ? outputDeviceId : options.SystemDevice;
        var system = new CaptureTrack(TrackKind.Others, Path.Combine(directory, SystemFileName), systemSelector, loopback: true, () => _clock.Elapsed);
        try
        {
            system.Start();
            _system = system;
            tracks.Add(new RecordedTrack(TrackKind.Others, SystemFileName));

            // Loopback is silent (no callbacks) while nothing plays: keep its file growing.
            _padTimer = new Timer(_ => _system?.PadToClock(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            // No output device (or it is busy): still record the microphone.
            system.Dispose();
            SafeFile.TryDelete(Path.Combine(directory, SystemFileName));
            Log.Warning($"System audio capture unavailable, recording the microphone only: {ex.Message}");
        }
    }
```

¿Qué salida? **Gana un dispositivo fijado** (`Audio.SystemDevice`); si no, con `Audio.FollowAppOutput` activado, la salida
en la que suena la aplicación de reuniones, que la detección averiguó a partir de las sesiones de la aplicación en las salidas
(`outputDeviceId`, consulta [Detección](core-detection.md#audiosessionmicusagesource)); si no (`null`: la opción desactivada,
lo predeterminado, o la salida de la aplicación todavía desconocida), la salida multimedia predeterminada de Windows, como
siempre. Hacer loopback del predeterminado mientras la aplicación suena en unos auriculares que no son el predeterminado graba
silencio: para eso es la opción.

El loopback es **opcional**: si falla (ningún dispositivo de salida, un error del controlador), la reunión se sigue
grabando, solo con el micrófono. El `others.wav` creado a medias (el `TrackWriter` crea el archivo con una cabecera
antes de que empiece la captura) se borra para no dejar ninguna pista vacía y para que `session.json` no la liste. Esta
tolerancia también viene del commit `73aeb10` ("tolerate missing loopback").

El **temporizador de relleno** es la respuesta al problema 2 de [Para qué sirve](#para-qué-sirve): el loopback de WASAPI no emite
eventos `DataAvailable` mientras el equipo no reproduce nada. Sin el temporizador, `others.wav` dejaría de crecer
durante los silencios; se arreglaría con el siguiente sonido (el relleno de huecos de `TrackWriter.Write`) pero un lector en vivo
(la transcripción en vivo) vería un archivo corto, y la cabecera no se volcaría. Cada 2 segundos el
temporizador escribe ceros hasta el reloj.

```csharp
    _micFollowsDefault = string.IsNullOrWhiteSpace(options.MicDevice) && string.IsNullOrWhiteSpace(micDeviceId);
    _systemFollowsDefault = _system is not null && string.IsNullOrWhiteSpace(options.SystemDevice) && string.IsNullOrWhiteSpace(outputDeviceId);
    if (_micFollowsDefault || _systemFollowsDefault)
    {
        WatchDefaultDevices();
    }

    IsRecording = true;
    return tracks;
}
```

Una pista **sigue al predeterminado de Windows** solo cuando nadie eligió su dispositivo: ningún dispositivo fijado y ningún
dispositivo conocido por la aplicación de reuniones (su micrófono para *Me*, su salida para *Others*, que solo se da con
`Audio.FollowAppOutput` activado). Un dispositivo fijado nunca se mueve ("Pinned devices are kept",
commit `0d850aa`).

### `Stop()` y `Dispose()`

```csharp
lock (_gate)
{
    if (!IsRecording) return;

    _padTimer?.Dispose();
    _padTimer = null;
    StopWatchingDefaultDevices();
    _mic?.Stop();
    _system?.Stop();
    _clock.Stop();
    _mic?.Dispose();
    _system?.Dispose();
    _mic = null;
    _system = null;
    IsRecording = false;
}
```

El orden importa. El temporizador y los eventos de dispositivo van primero, para que nada reinicie una captura mientras se está
deteniendo. Cada `CaptureTrack.Stop()` detiene su captura y **rellena su archivo hasta el reloj**, así que los dos archivos terminan en
el mismo instante. Después el reloj se detiene, y `Dispose` cierra los escritores, lo que escribe la cabecera WAV final.
`Dispose()` simplemente llama a `Stop()`; llamar a `Stop` dos veces es inofensivo.

### `SwitchMicrophone(micDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _mic is not { } mic || !string.IsNullOrWhiteSpace(options.MicDevice) || string.IsNullOrWhiteSpace(micDeviceId))
    {
        return;
    }

    _micFollowsDefault = false;
    if (!string.Equals(mic.DeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another microphone; recording from it.");
        _ = Task.Run(() => mic.SwitchTo(micDeviceId));
    }
}
```

Lo llama el motor (`RecordingEngine.FollowDevices`) cuando la detección ve la sesión de captura de la aplicación de reuniones
en otro micrófono. Se ignora cuando hay un micrófono fijado. A partir de ese momento el micrófono sigue a la **aplicación**, no
al predeterminado de Windows (`_micFollowsDefault = false`). El cambio en sí se ejecuta en una tarea del thread pool: abrir un
dispositivo lleva tiempo, y el bucle del motor no debe esperarlo.

### `SwitchOutput(outputDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _system is not { } system || !string.IsNullOrWhiteSpace(options.SystemDevice) || string.IsNullOrWhiteSpace(outputDeviceId))
    {
        return;
    }

    _systemFollowsDefault = false;
    if (!string.Equals(system.DeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another output; recording the other participants from it.");
        _ = Task.Run(() => system.SwitchTo(outputDeviceId));
    }
}
```

El espejo de `SwitchMicrophone` para la pista *Others*, llamado por el mismo `RecordingEngine.FollowDevices` cuando la
detección ve que la aplicación de reuniones suena en otra salida (el usuario elige los auriculares en Teams), solo con
`Audio.FollowAppOutput` activado (si no, el `AppOutput` del motor da null, y una salida null nunca se sigue). Se ignora cuando
`Audio.SystemDevice` fija una salida o no hay pista de loopback. A partir de ese momento el loopback sigue a la **aplicación**,
no al predeterminado de Windows (`_systemFollowsDefault = false`).

### Seguir al dispositivo predeterminado

```csharp
private void WatchDefaultDevices()
{
    try
    {
        _deviceEvents = new MMDeviceEnumerator();
        _deviceNotifications = _deviceEvents.CreateNotificationClient(useSynchronizationContext: false);
        _deviceNotifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
    }
    catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
    {
        Log.Warning($"Cannot follow default device changes: {ex.Message}");
        StopWatchingDefaultDevices();
    }
}
```

NAudio registra un `IMMNotificationClient` en Windows. Windows lo llama después (en uno de **sus propios** threads de
audio, de ahí `useSynchronizationContext: false`) cada vez que cambia un dispositivo predeterminado. Un fallo aquí no es
fatal: la grabación continúa, simplemente no seguirá los cambios.

```csharp
private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
{
    CaptureTrack? track = null;
    lock (_gate)
    {
        if (!IsRecording) return;

        // The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
        if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
        {
            track = _system;
        }
        else if (e.Flow == DataFlow.Capture && e.Role == Role.Communications && _micFollowsDefault)
        {
            track = _mic;
        }
    }

    if (track is null || string.IsNullOrEmpty(e.DeviceId) || string.Equals(track.DeviceId, e.DeviceId, StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    _ = Task.Run(() => track.SwitchTo(null));
}
```

- Windows emite un evento **por rol** (consola, multimedia, comunicaciones). Solo importa el rol que usa Earshot para
  esa dirección; los demás se ignoran, así que un cambio mueve la pista una sola vez.
- El lock se mantiene solo para leer los campos. El cambio se ejecuta en una tarea: el comentario XML de `WatchDefaultDevices`
  dice que este callback se ejecuta "on an audio worker thread: never block it".
- `SwitchTo(null)` significa "cambia a lo que sea el predeterminado ahora" (volviendo a leerlo en lugar de fiarse de
  `e.DeviceId`).

Por qué existe, del commit `0d850aa` (04/12/2026): *"The loopback stayed on the old output when Windows switched
the default (e.g. a Bluetooth headset connected while the speakers were still present), so the rest of the
meeting had no 'Others' audio."* El commit se probó de verdad cambiando de salida a mitad de una grabación. Así es como
sigue moviéndose el loopback por defecto. Con `Audio.FollowAppOutput` activado, el loopback arranca en la salida de la
aplicación de reuniones cuando la detección la conoce, y seguir al predeterminado solo importa mientras la salida de la
aplicación es desconocida (y no hay `Audio.SystemDevice`).

## CaptureTrack (anidada en DualTrackRecorder)

`private sealed class CaptureTrack(TrackKind kind, string path, string? deviceSelector, bool loopback, Func<TimeSpan> clock)`

Una pista: una captura de dispositivo (`WasapiCapture` o `WasapiLoopbackCapture`) que alimenta un `TrackWriter`. El objeto
de captura puede **sustituirse** muchas veces durante una reunión (cambio de dispositivo, reinicio tras una caída); el escritor y su
archivo son los mismos durante toda la reunión.

| Miembro | Significado |
|---|---|
| `MaxRestarts = 20`, `StableCapture = 1 min` | El presupuesto de reinicios (consulta [RestartBudget](#restartbudget)). |
| `_sync` (`Lock`) | Protege `_capture`, `_writer`, `DeviceId`, `deviceSelector`. |
| `_capture` | La captura de NAudio actual, o null mientras se reinicia. |
| `_writer` | El `TrackWriter`, creado en el primer arranque correcto. |
| `_stopping` (`volatile bool`) | Lo activan `Stop`/`Dispose`; todos los caminos de reinicio lo comprueban. |
| `Level` | El nivel de pico del escritor. |
| `DeviceId` | Id del dispositivo que se está capturando, null mientras se reinicia. |

### `StartCapture()`

```csharp
// Not disposed here: the capture keeps using the device's audio client.
var device = AudioDevices.Find(deviceSelector, input: !loopback);
if (device is null && !string.IsNullOrWhiteSpace(deviceSelector))
{
    Log.Warning($"{(loopback ? "Output" : "Microphone")} '{deviceSelector}' not found (unplugged, disabled or renamed): using the Windows default.");
    device = AudioDevices.Find(null, input: !loopback);
}

if (device is null)
{
    throw new InvalidOperationException(loopback ? "No audio output device found for loopback capture." : "No microphone found.");
}
```

Un dispositivo elegido que no está **no es un error**: se usa el predeterminado y el log lo dice (commit `6894840`,
"Microphone: say so when the chosen one is missing"). Fíjate en que el loopback se captura de un dispositivo de **reproducción**
(`input: !loopback` → `false`): se hace loopback de una *salida*.

```csharp
#pragma warning disable CS0618
_capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100);
#pragma warning restore CS0618
```

- `WasapiCapture(device, useEventSync: true, 100)`: captura en modo compartido, **dirigida por eventos** (Windows señala un
  evento cuando hay datos listos, en lugar de que NAudio consulte), con un buffer de 100 ms. El modo compartido significa que la aplicación de reuniones
  y Earshot leen el mismo micrófono a la vez sin conflicto.
- `WasapiLoopbackCapture(device)`: captura en modo compartido de lo que reproduce el dispositivo de reproducción.
- El `#pragma` silencia la advertencia CS0618 (obsoleto). El comentario del código: *"NAudio 3 marks the event-based
  capture classes obsolete in favour of WasapiRecorder; they remain supported and battle-tested. Migrating is
  tracked as a future improvement."*

```csharp
if (_writer is null)
{
    _writer = new TrackWriter(path, _capture.WaveFormat, clock);
}
else
{
    _writer.ChangeInputFormat(_capture.WaveFormat);
}
```

El primer arranque crea el archivo. Un arranque posterior (dispositivo nuevo) conserva el archivo y solo le dice al escritor que el
**formato de entrada** cambió: el nuevo dispositivo puede funcionar a 44,1 kHz mono donde el anterior funcionaba a 48 kHz estéreo.

```csharp
_capture.DataAvailable += OnData;
_capture.RecordingStopped += OnStopped;
_capture.StartRecording();
_restarts.Started(clock());
DeviceId = device.ID;
Log.Info($"Capturing {kind} from '{device.FriendlyName}' ({_capture.WaveFormat.SampleRate} Hz, {_capture.WaveFormat.Channels} ch).");
```

`StartRecording` hace que NAudio arranque su thread de captura. A partir de ahí, `OnData` se llama en ese thread con
cada buffer. La línea de log muestra el formato real del dispositivo, útil en soporte.

### `OnData`, `OnStopped`, `HandleStopped`

```csharp
private void OnData(object? sender, WaveInEventArgs e)
{
    // A capture being replaced may still deliver a buffer in its old format: drop it.
    if (ReferenceEquals(sender, _capture))
    {
        _writer?.Write(e.BufferSpan);
    }
}

// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

Dos puntos sutiles:

- `ReferenceEquals(sender, _capture)`: durante un cambio, la captura vieja puede entregar un último buffer **en el formato
  viejo** después de que se le haya comunicado el nuevo al escritor. Interpretar bytes float estéreo de 48 kHz como int16 mono de 16 kHz
  escribiría ruido. Así que se descartan los buffers de cualquier captura que ya no sea la actual.
- `OnStopped` **no** gestiona la parada en el thread de la captura. Gestionarla significa liberar la captura, y
  liberar una captura espera a que su thread termine: precisamente el thread en el que estaríamos. Eso es un deadlock. Así que
  salta a una tarea del thread pool.

```csharp
private void HandleStopped(object? sender, StoppedEventArgs e)
{
    lock (_sync)
    {
        if (_stopping || !ReferenceEquals(sender, _capture))
        {
            return; // stopping, or a capture already replaced by a device switch
        }

        // Device lost (unplugged / default changed): restart on whatever is available now.
        Log.Warning($"{kind} capture stopped unexpectedly: {e.Exception?.Message ?? "no error"}. Restarting.");
        DisposeCapture();
        ScheduleRestart();
    }
}
```

Una captura se detiene "inesperadamente" cuando su dispositivo desaparece (auriculares desenchufados) o queda invalidado. Una parada que pedimos
nosotros (`_stopping`) o la de una captura que ya sustituimos se ignora.

### `ScheduleRestart()`

```csharp
if (!_restarts.TryTake(clock()))
{
    Log.Error($"{kind} capture gave up after {MaxRestarts} restarts in a row.");
    return;
}

_ = Task.Run(async () =>
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    try
    {
        lock (_sync)
        {
            if (_stopping || _capture is not null) return;
            StartCapture();
        }
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not restart {kind} capture.", ex);
    }
});
```

- Primero, el presupuesto: un dispositivo que se cae una y otra vez se abandona después de 20 reinicios seguidos.
- Después espera un segundo (Windows necesita un momento para asentar el nuevo predeterminado tras desenchufar algo) y vuelve a arrancar con
  el mismo `deviceSelector`: si era un id que ya no existe, `StartCapture` recurre al predeterminado.
- `_capture is not null` significa que otro (un cambio de dispositivo) ya arrancó una captura entretanto.
- Mientras la pista no tiene captura, el archivo simplemente no crece; el siguiente `Write` rellena el hueco con silencio
  (consulta [TrackWriter](#trackwriter)), así que la pista sigue alineada.

> ⚠️ **Cuidado.** Si `StartCapture` lanza una excepción dentro de esa tarea (todavía no hay ningún dispositivo disponible un segundo después de
> desenchufar), el error se registra y **no se programa ningún reinicio más**. La pista se queda entonces sin captura
> hasta que algo llame a `SwitchTo` (un cambio de dispositivo predeterminado, para una pista que sigue al predeterminado, o la
> aplicación de reuniones pasando a otro dispositivo). Consulta
> [¿Y si...?](#y-si).

### `SwitchTo(selector)`

```csharp
lock (_sync)
{
    if (_stopping) return;

    // Windows raises the change more than once (one per role, sometimes twice): switch once.
    using (var target = AudioDevices.Find(selector, input: !loopback))
    {
        if (_capture is not null && target is not null && string.Equals(target.ID, DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
    }

    deviceSelector = selector;
    DisposeCapture();
    try
    {
        StartCapture();
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not move {kind} capture to the new device.", ex);
        ScheduleRestart();
    }
}
```

El primer bloque hace que el cambio sea **idempotente**: si ya estamos capturando el dispositivo de destino, no hace nada. Después se
sustituye el selector (para que los reinicios futuros usen el nuevo dispositivo), se libera la captura vieja y se arranca una nueva.
El archivo y el reloj de la pista no cambian, así que un cambio deja "at most a short silence" (el comentario XML).

### `Stop()`, `PadToClock()`, `DisposeCapture()`, `Dispose()`

| Método | Qué hace |
|---|---|
| `Stop()` | Activa `_stopping`, llama a `_capture.StopRecording()` (capturando `InvalidOperationException`/`COMException`, que se registran como advertencia), y después a `_writer.PadToClock()` para que el archivo llegue a la hora actual del reloj. |
| `PadToClock()` | Lo reenvía al escritor (el temporizador de 2 segundos lo llama para la pista de loopback). |
| `DisposeCapture()` | Desconecta `OnData`/`OnStopped`, pone `_capture` y `DeviceId` a null **antes** de liberar, y después libera la captura. Desconectar primero garantiza que no nos llegue ningún evento de la captura que está muriendo. |
| `Dispose()` | Activa `_stopping`, libera la captura y el escritor (que finaliza la cabecera WAV). |

### Threads y locks en una imagen

```mermaid
flowchart LR
    E["Bucle del motor<br/>Start / Stop / SwitchMicrophone / SwitchOutput"] -->|"_gate"| R[DualTrackRecorder]
    N["Thread de audio de Windows<br/>DefaultDeviceChanged"] -->|"_gate (solo lectura)"| R
    R -->|"Task.Run"| S["CaptureTrack.SwitchTo<br/>(_sync)"]
    C["Thread de captura de NAudio<br/>DataAvailable"] --> W["TrackWriter.Write<br/>(_gate del escritor)"]
    C -->|"RecordingStopped → Task.Run"| H["HandleStopped (_sync)"]
    T["Thread del temporizador (2 s)"] --> P["TrackWriter.PadToClock<br/>(_gate del escritor)"]
    H --> SR["ScheduleRestart → Task.Run<br/>tras 1 s (_sync)"]
```

Las reglas que evitan los deadlocks: los callbacks de Windows nunca bloquean (pasan el trabajo a `Task.Run`); el `OnData` del thread
de captura nunca toma `_sync`, solo el lock propio del escritor, así que liberar una captura bajo `_sync` puede esperar
a ese thread con seguridad; el `_gate` del grabador nunca se mantiene mientras se ejecuta un cambio.

## RestartBudget

[`RestartBudget.cs`](../../../../src/Earshot.Core/Audio/RestartBudget.cs): 27 líneas, `internal`, cada
`CaptureTrack` lo crea como `new RestartBudget(20, TimeSpan.FromMinutes(1))`.

```csharp
internal sealed class RestartBudget(int max, TimeSpan stableAfter)
{
    private int _used;
    private TimeSpan? _startedAt;

    public void Started(TimeSpan now) => _startedAt = now;

    public bool TryTake(TimeSpan now)
    {
        if (_startedAt is { } started && now - started >= stableAfter)
        {
            _used = 0;
        }

        _startedAt = null;
        return _used++ < max;
    }
}
```

- `Started(now)` se llama después de cada `StartCapture` correcto, con el reloj del grabador.
- `TryTake(now)` se llama cuando la captura se detuvo y queremos reiniciar. Si la captura que acaba de detenerse
  llevaba funcionando al menos `stableAfter` (1 minuto), la cuenta vuelve a cero: esa caída está "lejos"
  de la anterior.
- `_startedAt = null` significa "ninguna captura en marcha". Si un reinicio falla y se vuelve a llamar a `TryTake` sin un
  `Started` entre medias, ese intento cuenta como uno más **seguido**.
- `_used++ < max`: se permiten los primeros 20 reinicios seguidos, el 21 se rechaza.

Por qué, del commit `6809ce5` (05/12/2026): *"the 20-restart limit counts drops in a row, so a long meeting with
many separate device drops keeps its capture. A capture that ran for a minute since its last start begins a new
count; one that keeps dropping right away is still given up."* Antes, un límite fijo de 20 por reunión podía detener
la captura de una reunión de 3 horas con unos auriculares Bluetooth inestables.

## SampleConverter

[`SampleConverter.cs`](../../../../src/Earshot.Core/Audio/SampleConverter.cs): estática. Convierte los bytes en bruto que
entrega una captura en **muestras float mono** entre −1 y 1. Consulta
[Muestreo y PCM](../08-concepts/sampling-and-pcm.md) para los formatos.

```csharp
private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

public static bool IsFloat(WaveFormat format) =>
    format.Encoding == WaveFormatEncoding.IeeeFloat ||
    (format is WaveFormatExtensible extensible && extensible.SubFormat == IeeeFloatSubFormat);
```

Windows suele describir un formato de modo compartido como `WAVE_FORMAT_EXTENSIBLE`: el campo "encoding" solo dice
"extensible" y el tipo real es un GUID en `SubFormat`. `00000003-...` es el GUID de IEEE float (3 es el antiguo
código `WAVE_FORMAT_IEEE_FLOAT`). Comprobar solo `Encoding` trataría los datos float como enteros.

```csharp
public static int ToMono(ReadOnlySpan<byte> data, WaveFormat format, Span<float> output)
{
    var channels = Math.Max(1, format.Channels);
    var bytesPerSample = format.BitsPerSample / 8;
    var frameSize = bytesPerSample * channels;
    if (bytesPerSample == 0 || frameSize == 0) return 0;

    var frames = Math.Min(data.Length / frameSize, output.Length);
    var isFloat = IsFloat(format);

    for (var frame = 0; frame < frames; frame++)
    {
        var sum = 0f;
        var offset = frame * frameSize;
        for (var channel = 0; channel < channels; channel++)
        {
            sum += ReadSample(data.Slice(offset + (channel * bytesPerSample), bytesPerSample), bytesPerSample, isFloat);
        }

        output[frame] = sum / channels;
    }

    return frames;
}
```

- Un **frame** es una muestra de cada canal en el mismo instante (en estéreo: izquierdo, derecho). El audio está
  **entrelazado**: L R L R L R...
- La mezcla a mono es la **media** de los canales (`sum / channels`), no la suma: dos canales a plena escala
  sumarían 2,0, fuera del rango −1..1.
- Un frame parcial al final (menos bytes que un frame) se ignora.

```csharp
private static float ReadSample(ReadOnlySpan<byte> bytes, int bytesPerSample, bool isFloat) => bytesPerSample switch
{
    4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
    8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
    2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
    3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
    4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
    1 => (bytes[0] - 128) / 128f,
    _ => 0f,
};
```

| Bytes | Formato | Conversión |
|---|---|---|
| 4 + float | IEEE float de 32 bits (el formato habitual en modo compartido) | ya está en −1..1 |
| 8 + float | float de 64 bits | conversión a float |
| 2 | entero con signo de 16 bits (−32768..32767) | ÷ 32768 |
| 3 | entero con signo de 24 bits | los tres bytes se colocan en los tres bytes **superiores** de un `int` (`<< 8`, `<< 16`, `<< 24`), lo que deja el bit de signo en su sitio, y después ÷ 2³¹ |
| 4 | entero con signo de 32 bits | ÷ 2³¹ |
| 1 | 8 bits **sin signo** (0..255, 128 = silencio) | (b − 128) ÷ 128 |

> 💡 **Por dentro del truco de 24 bits.** Una muestra de 24 bits `0x400000` (media escala) llega como los bytes `00 00 40` (little-endian).
> Desplazarlos dentro de un `int` como `0x40000000` da 1.073.741.824; ÷ 2.147.483.648 = 0,5. Una muestra negativa como
> `0xC00000` se convierte en `0xC0000000`, que como `int` es negativo: no hace falta código de extensión de signo. La prueba
> `Converts_pcm16_and_pcm24` comprueba exactamente este valor.

`FrameCount(byteCount, format)` es el número de frames completos de un buffer, que `TrackWriter` usa para dimensionar su
array de trabajo.

## TrackWriter

[`TrackWriter.cs`](../../../../src/Earshot.Core/Audio/TrackWriter.cs): public, sealed. Escribe **una** pista como
WAV PCM de 16 kHz mono de 16 bits a medida que llegan los buffers, y la mantiene alineada con el reloj compartido. La crea
`CaptureTrack.StartCapture` (y las pruebas).

### Constantes y estado

```csharp
public const int SampleRate = 16000;

private static readonly WaveFormat OutputFormat = new(SampleRate, 16, 1);
private static readonly TimeSpan GapTolerance = TimeSpan.FromMilliseconds(300);
private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);
```

`TrackWriter.SampleRate` es **la** constante de 16 kHz de Earshot: `WavFile`, `PcmTrackReader.OpenWhisperTrack` y
los conversores se refieren a ella.

| Campo | Significado |
|---|---|
| `_gate` | Lock: `Write` se ejecuta en el thread de captura, `PadToClock` en el thread del temporizador, `ChangeInputFormat` en una tarea de cambio. |
| `_clock` | El reloj compartido del grabador. |
| `_writer` (`WaveFileWriter`) | El escritor de WAV de NAudio, abierto en `path` con `OutputFormat`. |
| `_inputFormat`, `_queue`, `_resampled` | El pipeline de conversión para el formato de entrada actual (ver abajo). |
| `_mono` | Array de trabajo de floats mono, que crece cuando llega un buffer más grande. |
| `_resampleBuffer` (16.000 floats), `_pcmBuffer` (32.000 bytes) | Un segundo de muestras / bytes de salida, reutilizado. |
| `_lastFlush` | Hora del reloj del último volcado de la cabecera. |
| `SamplesWritten` | Muestras de salida que hay en el archivo hasta ahora; `Duration` = `SamplesWritten / 16000`. |
| `Level` | Pico (0..1) del último buffer, para los medidores. |

### El pipeline

```csharp
private static (WaveFormat, SampleQueue, ISampleProvider) CreatePipeline(WaveFormat inputFormat)
{
    var queue = new SampleQueue(WaveFormat.CreateIeeeFloatWaveFormat(inputFormat.SampleRate, 1));
    ISampleProvider resampled = inputFormat.SampleRate == SampleRate ? queue : new WdlResamplingSampleProvider(queue, SampleRate);
    return (inputFormat, queue, resampled);
}
```

```mermaid
flowchart LR
    B["bytes de captura<br/>(p. ej. 48 kHz, 2 canales, float32)"] -->|SampleConverter.ToMono| M["floats mono<br/>48 kHz"]
    M -->|Enqueue| Q[SampleQueue]
    Q -->|Read| R["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    R -->|WritePcm ×32767| F["me.wav / others.wav<br/>16 kHz mono int16"]
```

Los remuestreadores de NAudio son componentes de tipo **pull** (`ISampleProvider.Read`: "dame N muestras"), pero una captura
**empuja** (push) buffers. `SampleQueue` une los dos mundos: el escritor empuja muestras mono dentro de ella, y el remuestreador
tira de ella. `WdlResamplingSampleProvider` es la adaptación de NAudio del remuestreador WDL (de la biblioteca WDL de Cockos), un
remuestreador totalmente administrado con un filtro anti-aliasing (consulta [Audio digital](../02-fundamentals/01-digital-audio.md#8-remuestreo)).
Cuando el dispositivo ya funciona a 16 kHz, el remuestreador se omite.

### `Write(data)` línea por línea

```csharp
lock (_gate)
{
    if (_disposed) return;

    var frames = SampleConverter.FrameCount(data.Length, _inputFormat);
    if (frames == 0) return;

    if (_mono.Length < frames)
    {
        _mono = new float[frames];
    }

    var count = SampleConverter.ToMono(data, _inputFormat, _mono);
```

Convierte el buffer a floats mono a la frecuencia **del dispositivo**.

```csharp
    var peak = 0f;
    for (var i = 0; i < count; i++)
    {
        peak = Math.Max(peak, Math.Abs(_mono[i]));
    }

    Level = peak;
```

El medidor de nivel es el **pico** (la mayor muestra en valor absoluto) del buffer: barato, y suficiente para mostrar que "el
micrófono oye algo". (Pico frente a RMS: [RMS y decibelios](../08-concepts/rms-and-decibels.md).)

```csharp
    // Fill a gap (e.g. loopback was silent) before appending the new audio.
    var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    var gap = expected - (SamplesWritten + incoming);
    if (gap > GapTolerance.TotalSeconds * SampleRate)
    {
        WriteSilence(gap);
    }
```

**Esta es la regla de alineación**, el corazón del módulo:

- `incoming`: cuántas muestras de 16 kHz dará este buffer (p. ej. 4.800 muestras a 48 kHz → 1.600).
- `expected`: cuántas muestras *debería* tener el archivo ahora, según el reloj compartido.
- `gap`: cuánto quedaría el archivo todavía **por detrás** del reloj después de añadir este buffer.
- Si el hueco supera los 300 ms (4.800 muestras), se escriben ceros **antes** del buffer. El buffer llegó
  "ahora", así que su audio pertenece al final de la línea de tiempo, no justo después del buffer anterior.

Un ejemplo resuelto (números *ilustrativos*): el loopback entregó su último buffer en el segundo 10,0, y después nada
durante 5 segundos. En 15,1 s llega un buffer de 100 ms. `expected` = 15,1 × 16.000 = 241.600; `SamplesWritten` =
160.000 (10 s); `incoming` = 1.600. Hueco = 241.600 − 161.600 = 80.000 muestras = 5 s → se escriben 5 s de silencio,
y después el buffer. La prueba `Fills_gaps_with_silence_to_stay_aligned_with_the_clock` comprueba este escenario.

¿Por qué 300 ms de tolerancia y no cero? Los buffers de captura llegan a ráfagas (cada ~10 ms en la captura dirigida por eventos,
con algo de fluctuación, *ilustrativo*), y el remuestreador retiene unas cuantas muestras dentro de su filtro. Corregir cada diferencia
mínima salpicaría de silencios cortos el habla continua. 300 ms ignora la fluctuación pero corrige los huecos reales.

```csharp
    _queue.Enqueue(_mono.AsSpan(0, count));
    Drain();
    FlushPeriodically();
}
```

Empuja las muestras, saca todo lo que el remuestreador puede dar y lo escribe, y quizá vuelca la cabecera.

### `Drain`, `WritePcm`, `WriteSilence`

```csharp
private void Drain()
{
    int read;
    while ((read = _resampled.Read(_resampleBuffer)) > 0)
    {
        WritePcm(_resampleBuffer.AsSpan(0, read));
    }
}

private void WritePcm(ReadOnlySpan<float> samples)
{
    var bytes = 0;
    foreach (var sample in samples)
    {
        var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
        _pcmBuffer[bytes++] = (byte)value;
        _pcmBuffer[bytes++] = (byte)(value >> 8);
    }

    _writer.Write(_pcmBuffer, 0, bytes);
    SamplesWritten += samples.Length;
}
```

Float → 16 bits: multiplica por 32767, **limita** (clamp: un pico remuestreado puede pasarse ligeramente de 1,0; sin el límite la
conversión daría la vuelta y produciría un clic fuerte), convierte, y escribe los dos bytes en **little-endian** (primero el byte bajo,
como exige WAV).

`WriteSilence(samples)` pone a cero `_pcmBuffer` y lo escribe en bloques de hasta 16.000 muestras (un segundo) hasta
completar la cantidad pedida. Las cantidades negativas o cero no hacen nada.

### `PadToClock()`

```csharp
lock (_gate)
{
    if (_disposed) return;

    Drain();
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    WriteSilence(expected - SamplesWritten);
    FlushPeriodically();
}
```

A diferencia de `Write`, aquí no hay tolerancia: el archivo se lleva exactamente hasta el reloj. Se llama cada 2 s para la pista de
loopback y una vez en `Stop` para las dos, que es como los dos archivos terminan con la misma longitud.

### `FlushPeriodically()`: seguridad ante fallos

```csharp
var now = _clock();
if (now - _lastFlush >= FlushInterval)
{
    // Updates the RIFF header so the file stays valid if the process dies.
    _writer.Flush();
    _lastFlush = now;
}
```

Una cabecera WAV contiene dos tamaños (el del archivo entero y el de los datos de audio) que solo se conocen al final. El
`WaveFileWriter` de NAudio escribe ceros ahí al principio y los rellena en `Dispose`. **Su `Flush()` también los reescribe
con los tamaños actuales.** (Comprobado con NAudio 3.3.0, la versión que usa Earshot: tras `Flush()` en un escritor con 64
bytes de datos, los bytes 4–7 contenían 100 y los bytes 40–43 contenían 64.) Volcar cada 5 segundos da dos garantías:

1. Si se mata a Earshot, el archivo en disco dice que contiene como mínimo todo salvo los últimos ~5 s. Y
   `WavFile.RepairHeader` recupera el resto a partir de la longitud del archivo (ver abajo).
2. Un lector que abre el archivo **mientras se está grabando** (la transcripción en vivo, mediante `PcmTrackReader`)
   ve una cabecera que cubre todo salvo los últimos ~5 s.

Consulta [Formato de archivo WAV](../08-concepts/wav-file-format.md) para la disposición de la cabecera.

### `ChangeInputFormat(format)` y `Dispose()`

`ChangeInputFormat` vacía el pipeline viejo (para que se escriban las muestras ya encoladas) y construye uno nuevo para el
nuevo formato. `Dispose` vacía, libera el `WaveFileWriter` (cabecera final) y activa `_disposed`, tras lo cual todos los
métodos retornan de inmediato.

### SampleQueue (anidada)

```csharp
private sealed class SampleQueue(WaveFormat format) : ISampleProvider
{
    private float[] _buffer = new float[SampleRate * 4];
    private int _start;
    private int _count;
    // ...
    public void Enqueue(ReadOnlySpan<float> samples)
    {
        if (_start + _count + samples.Length > _buffer.Length)
        {
            // Compact, growing if needed.
            var size = Math.Max(_buffer.Length, (_count + samples.Length) * 2);
            var next = size == _buffer.Length ? _buffer : new float[size];
            Array.Copy(_buffer, _start, next, 0, _count);
            _buffer = next;
            _start = 0;
        }

        samples.CopyTo(_buffer.AsSpan(_start + _count));
        _count += samples.Length;
    }

    public int Read(Span<float> buffer)
    {
        var read = Math.Min(buffer.Length, _count);
        _buffer.AsSpan(_start, read).CopyTo(buffer);
        _start += read;
        _count -= read;
        if (_count == 0) _start = 0;
        return read;
    }
}
```

Una FIFO mínima de floats: `_start` es donde empiezan los datos no leídos, `_count` cuántos hay. Cuando se llega al final del
array, los datos no leídos se mueven al principio (se compactan), y el array solo se duplica si de verdad es
demasiado pequeño. `Read` devuelve menos muestras de las pedidas (incluso cero) cuando la cola se vacía: para un
`ISampleProvider`, devolver 0 significa "no hay nada más ahora", lo que termina el bucle de `Drain`. Capacidad inicial: 64.000
floats.

## WavFile

[`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs): helpers estáticos que trabajan sobre archivos enteros. Contexto
del formato: [Formato de archivo WAV](../08-concepts/wav-file-format.md).

| Método | Quién lo llama | Propósito |
|---|---|---|
| `RepairHeader(path)` | `SessionTranscriber` (antes de transcribir cada pista, y en el modo solo grabación), `earshot recordings export` | Corrige los tamaños de la cabecera a partir de la longitud real del archivo. Devuelve true cuando el tamaño de los datos cambió. |
| `Truncate(path, duration)` | `SessionTranscriber.CutTracks` (`SessionInfo.CutTo`: tras una suspensión o, con `Trigger.CutAfterRelease`, al soltarse el micrófono) | Recorta el archivo a sus primeros `duration`. |
| `ConvertToWhisperFormat(input, output)` | `earshot transcribe`, `VoiceTeacher` | Cualquier archivo de audio → WAV de 16 kHz mono de 16 bits. |
| `WriteClip(input, output, from, to)` | `earshot transcribe --from --to` | Copia un intervalo de tiempo de un WAV PCM; devuelve el inicio real. |
| `IsWhisperFormat(path)` | `earshot transcribe` | ¿El archivo ya es PCM de 16 kHz mono de 16 bits? |

### `RepairHeader(path)`

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
if (!TryReadRiffHeader(stream)) return false;

foreach (var chunk in ReadChunks(stream))
{
    if (chunk.Id == "data")
    {
        var actualData = stream.Length - chunk.Body;
        actualData -= actualData % 2; // whole 16-bit samples
        var actualRiff = stream.Length - 8;
        var changed = chunk.Size != actualData;

        Span<byte> value = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualData, uint.MaxValue));
        stream.Position = chunk.Start + 4;
        stream.Write(value);

        stream.Position = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualRiff, uint.MaxValue));
        stream.Write(value);
        return changed;
    }
}

return false;
```

- `FileShare.None`: nadie más puede tocar el archivo mientras se reescribe su cabecera.
- Se supone que el chunk `data` es el **último** chunk (cierto para las pistas de Earshot): todo lo que va desde su cuerpo hasta el
  final del archivo es audio.
- `actualData % 2`: un fallo puede dejar media muestra al final; el tamaño se redondea hacia abajo a muestras de 16 bits completas
  (prueba `Repair_counts_whole_samples_only`).
- Se escriben los dos tamaños: el tamaño de `data` en `chunk.Start + 4`, el tamaño RIFF (longitud del archivo − 8) en el desplazamiento 4.
- Los tamaños se limitan a `uint.MaxValue` (un WAV no puede describir más de 4 GiB; a 115 MB/hora una pista necesitaría
  unas 37 horas para llegar ahí).

### `Truncate(path, duration)` y `NewLength`

```csharp
using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    if (!TryReadRiffHeader(stream) || NewLength(stream, duration) is not { } newLength)
    {
        return false;
    }

    stream.SetLength(newLength);
}

RepairHeader(path);
return true;
```

`NewLength` recorre los chunks: lee `byteRate` y `blockAlign` del chunk `fmt `, y después, en el chunk `data`,
calcula `keep = duration × byteRate`, redondeado hacia abajo a un bloque completo (`keep -= keep % blockAlign`). Devuelve
null ("no hagas nada") cuando el archivo ya es más corto, cuando el chunk `fmt ` no venía antes de `data`,
o cuando no hay chunk `data`. Después `SetLength` recorta el archivo y `RepairHeader` corrige los dos tamaños.

Por qué existe: commit `d6fa32d` (04/12/2026), *"End the meeting where a sleep or hibernation began instead of
padding it with silence"*. Mientras el equipo estaba suspendido el `Stopwatch` seguía corriendo, así que al despertar las pistas se
rellenaban con toda la pausa en silencio. Ahora el motor detecta el hueco y corta ese silencio con `Truncate`
(consulta [Pipeline](core-pipeline.md)).

### `TryReadRiffHeader`, `ReadChunks`, `RiffChunk`

```csharp
private static bool TryReadRiffHeader(FileStream stream)
{
    if (stream.Length < 44) return false;

    Span<byte> header = stackalloc byte[12];
    stream.ReadExactly(header);
    return header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8);
}

private static IEnumerable<RiffChunk> ReadChunks(FileStream stream)
{
    var header = new byte[8];
    while (stream.Position + 8 <= stream.Length)
    {
        var start = stream.Position;
        stream.ReadExactly(header);
        var chunk = new RiffChunk(Encoding.ASCII.GetString(header, 0, 4), start, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
        yield return chunk;
        stream.Position = chunk.Start + 8 + chunk.Size + (chunk.Size % 2);
    }
}

private readonly record struct RiffChunk(string Id, long Start, uint Size)
{
    public long Body => Start + 8;
}
```

- Un archivo más corto que la cabecera canónica de 44 bytes, o que no dice `RIFF....WAVE`, se deja tal cual (la prueba
  `Files_they_cannot_read_are_left_as_they_are` incluye un archivo AVI, que también es RIFF).
- `ReadChunks` es un **iterador** (`yield return`): entrega cada chunk a quien llama con el stream posicionado
  en el cuerpo del chunk, para que quien llama pueda leerlo (como `NewLength` lee el cuerpo de `fmt `). Cuando quien llama pide
  el siguiente chunk, salta por encima del cuerpo **y del byte de relleno** de un chunk de tamaño impar (RIFF alinea los chunks a 2 bytes;
  prueba `Repair_and_truncate_skip_other_chunks_with_their_padding`).
- `"RIFF"u8` es un literal de cadena UTF-8 de C# 11: un `ReadOnlySpan<byte>` sin ninguna asignación de memoria.

Los tres métodos se unificaron en el commit `c0fd801` ("one reading of the RIFF header and chunks for repairing and
cutting a WAV").

### `ConvertToWhisperFormat(input, output)`

```csharp
using WaveStream reader = Path.GetExtension(input).Equals(".wav", StringComparison.OrdinalIgnoreCase)
    ? new WaveFileReader(input)
    : new MediaFoundationReader(input);
ISampleProvider samples = new MonoMixProvider(reader.ToSampleProvider());
if (samples.WaveFormat.SampleRate != TrackWriter.SampleRate)
{
    samples = new WdlResamplingSampleProvider(samples, TrackWriter.SampleRate);
}

WaveFileWriter.CreateWaveFile16(output, samples);
```

Los archivos WAV se leen directamente; cualquier otra cosa (mp3, m4a, ...) pasa por **Media Foundation**, el framework
multimedia de Windows, que tiene los decodificadores. Después: a muestras float, a mono (`MonoMixProvider`, abajo), remuestreo a 16 kHz
si hace falta, y escritura como PCM de 16 bits.

`MonoMixProvider` (anidada, privada) es la versión de tipo pull de `SampleConverter.ToMono`: lee
`buffer.Length × channels` floats entrelazados de su fuente y devuelve su media por frame.

### `WriteClip(input, output, from, to)`

```csharp
using var reader = new WaveFileReader(input);
var format = reader.WaveFormat;
long Offset(TimeSpan time) =>
    Math.Clamp((long)(Math.Max(0, time.TotalSeconds) * format.AverageBytesPerSecond) / format.BlockAlign * format.BlockAlign, 0, reader.Length);

var start = Offset(from);
var end = Math.Max(start, to is { } t ? Offset(t) : reader.Length);
// ... copies [start, end) in 64 KB blocks into a new WaveFileWriter ...
return TimeSpan.FromSeconds((double)start / format.AverageBytesPerSecond);
```

Los tiempos se convierten en desplazamientos en bytes alineados a un bloque completo (un frame), limitados al archivo. Devuelve dónde empieza
el fragmento **de verdad**, para que `earshot transcribe --from 12:20` pueda imprimir las marcas de tiempo según el reloj de la reunión.

### `IsWhisperFormat(path)`

True cuando el archivo se abre como WAV y es PCM, 16.000 Hz, 1 canal, 16 bits. Una `FormatException` (no es un WAV)
da false.

## PcmTrackReader

También en `WavFile.cs`. Acceso aleatorio a un WAV **PCM mono de 16 bits** como muestras float. Lo usan todos los componentes que
leen una pista: los fragmentos de Whisper, las ventanas de diarización, las huellas de voz.

```csharp
internal static readonly TimeSpan LiveMargin = TimeSpan.FromSeconds(30);

public PcmTrackReader(string path)
{
    _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    try
    {
        _reader = new WaveFileReader(_stream);
    }
    catch
    {
        _stream.Dispose();
        throw;
    }

    var format = _reader.WaveFormat;
    if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels != 1)
    {
        _reader.Dispose();
        _stream.Dispose();
        throw new InvalidDataException($"'{Path.GetFileName(path)}' must be 16-bit mono PCM.");
    }

    SampleRate = format.SampleRate;
    SampleCount = _reader.Length / 2;
}
```

- `FileShare.ReadWrite | FileShare.Delete`: el archivo puede **seguir escribiéndose** desde `TrackWriter` (transcripción
  en vivo), y puede borrarse (una reunión descartada) mientras está abierto. Sin `ReadWrite`, abrir un archivo en el que otro
  handle está escribiendo falla con una violación de uso compartido.
- `SampleCount` sale del tamaño de datos de la cabecera. Para una pista en vivo, es lo que cubrió el último volcado (hasta
  5 s por detrás).
- `LiveMargin` (30 s): mientras se graba una reunión, la transcripción y la diarización dejan en paz los últimos 30 segundos:
  "it is still being written, and speech that goes on may lengthen what ends there" (el comentario XML).
  El valor recibió un nombre único en el commit `37bc899`.

| Miembro | Qué hace |
|---|---|
| `OpenWhisperTrack(path)` | Abre y comprueba que la frecuencia es `TrackWriter.SampleRate` (16 kHz), o lanza `InvalidDataException("Expected 16000 Hz audio.")`. Unificado en el commit `2b6af4f`. |
| `Read(TimeSpan start, TimeSpan length)` | Convierte los dos a cantidades de muestras (redondeadas **hacia abajo**) y llama a la otra sobrecarga. |
| `Read(long startSample, int count)` | Se limita a la pista, lee los bytes (en bucle hasta terminar o llegar al EOF), convierte cada int16 a float (÷ 32768). |
| `Duration`, `SampleRate`, `SampleCount` | Tal como se leen de la cabecera. |

## MeetingAudioExporter

[`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs): estática. Guarda el
audio de la reunión **junto a su transcripción**, con el mismo nombre: `0902-teams.md` recibe `0902-teams.mp3` (los dos lados
mezclados), `0902-teams.me.mp3` y `0902-teams.others.mp3`, según pida `Output.TranscriptAudio`. Lo introdujo el commit
`18d918e` (03/12/2026). Contexto del formato: [MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md).

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;

private static readonly string[] Extensions = [".mp3", ".wav"];
```

### `Export(session, basePath, kinds, format)`

```csharp
var written = new List<string>();
foreach (var kind in kinds.Distinct(StringComparer.OrdinalIgnoreCase))
{
    var tracks = Tracks(session, kind);
    if (tracks.Count == 0) continue;

    try
    {
        written.Add(Write(tracks, basePath + Suffix(kind), format));
    }
    catch (Exception ex)
    {
        Log.Error($"Session {session.Id}: could not save the {kind.ToLowerInvariant()} audio next to the transcript.", ex);
        Log.Exception("Saving the audio next to the transcript failed.", ex);
    }
}

return written;
```

La regla en su comentario XML: *"a failure is logged without throwing: the transcript must never be lost because
of its audio."* `basePath` es la ruta de la transcripción sin extensión. Lo llaman `TranscriptWriter.Write` (mediante un
callback de `SessionTranscriber.WriteTranscript`), `SaveRecordingOnly` (modo solo grabación, nombre base
`meeting` en la carpeta de la sesión) y `earshot recordings export`.

| Helper | Qué hace |
|---|---|
| `Suffix(kind)` | `"Me"` → `.me`, `"Others"` → `.others`, cualquier otra cosa (`"Meeting"`) → sin sufijo. Sin distinguir mayúsculas. |
| `Tracks(session, kind)` | `Me` → las pistas Me, `Others` → las pistas Others, `Meeting` → todas las pistas, tipo desconocido → ninguna. Solo los archivos que existen (`others.wav` puede faltar). |
| `FilesOf(transcriptPath)` | Cada `<base>{"", .me, .others}{.mp3, .wav}` que exista. Lo usa la retención para borrarlos con la transcripción, y `recordings export` para omitir las reuniones que ya tienen audio. |

### `Write` y `EncodeMp3`

```csharp
if (format == AudioFileFormat.Mp3)
{
    var mp3 = pathWithoutExtension + ".mp3";
    try
    {
        EncodeMp3(tracks, mp3);
        return mp3;
    }
    catch (Exception ex)
    {
        // Windows "N" editions ship without Media Foundation: fall back to WAV.
        SafeFile.TryDelete(mp3);
        Log.Error($"MP3 encoding failed; saving {Path.GetFileName(pathWithoutExtension)} as WAV instead.", ex);
        Log.Exception("MP3 encoding failed.", ex);
    }
}

var wav = pathWithoutExtension + ".wav";
try
{
    using var mix = new Mix(tracks);
    WaveFileWriter.CreateWaveFile16(wav, mix.Provider);
    return wav;
}
catch
{
    SafeFile.TryDelete(wav); // a header-only file would pass for the audio
    throw;
}
```

```csharp
private static void EncodeMp3(IReadOnlyList<string> tracks, string path)
{
    MediaFoundationApi.Startup();
    using var mix = new Mix(tracks);
    var pcm = new WdlResamplingSampleProvider(mix.Provider, Mp3SampleRate).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, path, Mp3BitRate);
}
```

- La codificación MP3 usa el **codificador MP3 de Windows** a través de Media Foundation: no se distribuye ninguna biblioteca de codificación.
  Las ediciones "N" de Windows no traen Media Foundation salvo que se instale el Media Feature Pack, así que un fallo recurre
  a WAV, y se borra el MP3 escrito a medias.
- La mezcla de 16 kHz se **sobremuestrea a 32 kHz** primero, porque las frecuencias MPEG-1 Layer III del estándar MP3 (las que
  acepta el codificador de Windows, según el comentario del código) son 32, 44,1 y 48 kHz. Sobremuestrear no añade información; solo
  satisface al codificador.
- 48 kbps × 3.600 s ÷ 8 = 21,6 MB por hora. La prueba `Mp3_audio_is_much_smaller_than_wav` comprueba que un archivo de 3 segundos
  ocupa entre 1 KB y 40 KB (el comentario dice ~18 KB; en WAV serían 96 KB).
- Una escritura WAV que falla borra el archivo: un archivo con solo una cabecera "would pass for the audio".

### Mix y Sum (anidadas)

```csharp
private sealed class Mix : IDisposable
{
    private readonly List<WaveFileReader> _readers = [];

    public Mix(IReadOnlyList<string> tracks)
    {
        try
        {
            foreach (var track in tracks) _readers.Add(new WaveFileReader(track));

            var sources = _readers.Select(r => r.ToSampleProvider()).ToList();
            if (sources.Any(s => !s.WaveFormat.Equals(sources[0].WaveFormat)))
            {
                throw new InvalidDataException("The tracks have different formats.");
            }

            Provider = sources.Count == 1 ? sources[0] : new Sum(sources);
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    // ...
}
```

El comentario XML enuncia la idea clave: *"The tracks played together: they share the session's clock, so mixing
them is just adding them."* No hace falta ninguna alineación temporal **porque** `DualTrackRecorder` ya alineó los archivos
muestra a muestra. El constructor libera los lectores que ya abrió si algo falla (un patrón clásico
para constructores que adquieren varios recursos).

```csharp
private sealed class Sum(IReadOnlyList<ISampleProvider> sources) : ISampleProvider
{
    // ...
    public int Read(Span<float> buffer)
    {
        // ... grow _scratch ...
        buffer.Clear();
        var longest = 0;
        foreach (var source in sources)
        {
            var scratch = _scratch.AsSpan(0, buffer.Length);
            var read = 0;
            while (read < scratch.Length)
            {
                var count = source.Read(scratch[read..]);
                if (count == 0) break;
                read += count;
            }

            for (var i = 0; i < read; i++) buffer[i] += scratch[i];
            longest = Math.Max(longest, read);
        }

        return longest;
    }
}
```

Cada fuente se lee hasta llenar el buffer o hasta que termina, y después se suma a la salida. Una pista que terminó antes
aporta ceros, y la mezcla dura lo que la pista **más larga** (prueba `The_mix_lasts_as_long_as_the_longest_track`).

¿Por qué no el `MixingSampleProvider` de NAudio? El comentario XML: *"it needs System.Numerics.Tensors, which the trimmed
executable does not carry."* `earshot.exe` se publica con **trimming** (se elimina el código no usado, consulta
[Publicación de .NET](../02-fundamentals/06-dotnet-publishing.md)), y esa dependencia no se conservó.

> ⚠️ **Cuidado.** `Sum` suma sin bajar el volumen. Si tú y otra persona hablan a todo volumen en
> el mismo instante, la suma puede pasar de 1,0 y la conversión a 16 bits la recorta. Con niveles de habla normales esto
> casi nunca ocurre.

---

## ReplayRecording y ReplayTrack

[`ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs). Para probar Earshot de punta a punta sin
una llamada real: una reunión grabada se reproduce de nuevo **como la reunión que se está grabando**, de modo que el
motor real, la transcripción en vivo, la detección de tareas, el icono junto al reloj y la app funcionan sobre ella.
Solo en una copia de prueba de Earshot.

`ReplayTrack` (internal) copia un WAV grabado a otra carpeta hasta un momento: `WriteUpTo(at)` lee del original con el
`WaveFileReader` de NAudio y añade bloques enteros a un `WaveFileWriter`, y después lo vacía al disco (flush), para que
un `PcmTrackReader` vea la nueva longitud. `Level` es el pico de lo que se acaba de escribir (solo 16 bits), para los
medidores. `TaskReplay` (`earshot tasks replay`) también lo usa.

`ReplayRecording` es un `IMicUsageSource` y un `IMeetingTitleSource` (ver [Detección](core-detection.md)), y crea el
grabador:

| Miembro | Qué hace |
|---|---|
| `FromEnvironment()` | Null salvo que estén definidas `EARSHOT_HOME` **y** `EARSHOT_REPLAY` (la carpeta de una reunión grabada). Carga el `session.json` de esa carpeta (o lanza una excepción); `EARSHOT_REPLAY_SPEED` (mayor que 0, como mucho 20; por defecto 1) y `EARSHOT_REPLAY_MINUTES` (reproduce solo los primeros minutos). |
| `GetActive()` | La app falsa `meeting-replay` tiene el micrófono desde 3 s después del arranque (`StartDelay`) hasta que la reunión terminó de reproducirse. |
| `WindowTitles(app)`, `Title` | El título de la reunión grabada (o su id), como la ventana de su app. |
| `CreateRecorder()` | Un `Recorder` anidado (`IAudioRecorder`): `Start(directory)` abre un `ReplayTrack` por pista existente y las escribe cada 500 ms hasta `Elapsed` (tiempo real × velocidad, como mucho la duración de la reunión); `MicLevel` / `SystemLevel` son el `Level` de las pistas; `Stop()` escribe una vez más hasta `Elapsed` y las cierra. |

El motor ve entonces una reunión normal: empieza, crece, termina cuando la app falsa suelta el micrófono, y se
transcribe. `RunCommand` solo la usa en una copia de prueba, nunca en la instalación real
([CLI: Program y comandos](cli-program-and-commands.md)).

## ¿Y si...?

| Situación | Qué pasa | Dónde |
|---|---|---|
| El equipo no tiene dispositivo de salida, o el loopback no consigue arrancar | Advertencia "System audio capture unavailable, recording the microphone only"; `others.wav` se borra; la reunión solo tiene la pista *Me*. | `DualTrackRecorder.Start` |
| No hay ningún micrófono | `InvalidOperationException("No microphone found.")`; el motor registra "Could not start recording", borra la sesión y reintenta cada 30 s mientras la aplicación tenga el micrófono. | `CaptureTrack.StartCapture`, `RecordingEngine.StartSession` |
| `Audio.MicDevice` nombra un dispositivo que no está conectado | Advertencia "Microphone 'X' not found (unplugged, disabled or renamed): using the Windows default." La grabación continúa con el predeterminado. | `CaptureTrack.StartCapture` |
| Se desenchufan unos auriculares USB a mitad de la reunión | Su captura emite `RecordingStopped`; tras 1 s la pista se reinicia en el dispositivo que coincide con su selector, o en el predeterminado. El tiempo sin captura se convierte en silencio con el siguiente buffer. | `HandleStopped`, `ScheduleRestart`, `TrackWriter.Write` |
| Se conectan unos auriculares Bluetooth y Windows los hace la salida predeterminada | Salvo que `Audio.SystemDevice` esté definido: `DefaultDeviceChanged` (render, multimedia) → el loopback se mueve a ellos. Con `Audio.FollowAppOutput` activado, solo mientras la salida de la aplicación de reuniones es desconocida; una vez conocida, el loopback sigue a la aplicación. | `OnDefaultDeviceChanged` |
| La aplicación de reuniones cambia a otro micrófono | La detección ve el nuevo id de dispositivo → el motor llama a `SwitchMicrophone` → la pista *Me* se mueve. | `RecordingEngine.FollowDevices`, `SwitchMicrophone` |
| La aplicación de reuniones cambia a otra salida (altavoces → auriculares) | Con `Audio.FollowAppOutput` activado: la detección ve que la aplicación suena en la nueva salida → el motor llama a `SwitchOutput` → el loopback de *Others* se mueve; misma sesión, mismo reloj (salvo que `Audio.SystemDevice` fije una). Desactivado (lo predeterminado): el loopback se queda en la salida predeterminada de Windows. | `RecordingEngine.FollowDevices`, `SwitchOutput` |
| Un dispositivo se cae justo después de cada reinicio | Tras 20 reinicios seguidos: "Me capture gave up after 20 restarts in a row." La pista deja de crecer hasta que `Stop` la rellena. | `RestartBudget`, `ScheduleRestart` |
| El reinicio un segundo después de desenchufar falla (todavía no hay dispositivo) | Se registra "Could not restart ... capture."; no se programa ningún reinicio más. Una pista que sigue al predeterminado vuelve cuando Windows anuncia un nuevo predeterminado; un dispositivo fijado o elegido por la aplicación no. | `ScheduleRestart` (consulta los hallazgos) |
| Windows emite el cambio de dispositivo predeterminado varias veces | `SwitchTo` comprueba si ya está capturando el destino y retorna. | `SwitchTo` |
| Una captura vieja entrega un buffer después de ser sustituida | Se descarta (`ReferenceEquals(sender, _capture)`). | `OnData` |
| Se mata a Earshot a mitad de una reunión | La cabecera WAV tiene como mucho ~5 s de retraso. En el siguiente arranque el motor retoma la sesión (estado `Recording` → pendiente), y `SessionTranscriber` llama a `RepairHeader` antes de transcribir. | `FlushPeriodically`, `RecoverUnfinished`, `RepairHeader` |
| El equipo se suspende durante una reunión | El `Stopwatch` sigue contando, así que al despertar las pistas se rellenarían con la pausa; el motor detecta un hueco de más de 60 s entre sus comprobaciones, termina la reunión en la última comprobación y llama a `Truncate` para cortar el relleno. | `RecordingEngine.EndSessionAfterSleep`, `WavFile.Truncate` |
| Nadie reproduce ningún sonido durante una hora | El loopback no entrega nada; el temporizador de 2 s sigue escribiendo ceros, así que `others.wav` crece y su cabecera se vuelca. | `_padTimer`, `PadToClock` |
| Edición "N" de Windows (sin Media Foundation) | La exportación a MP3 falla → recurre a `.wav` junto a la transcripción; `earshot transcribe` con una entrada `.mp3` falla (necesita Media Foundation para decodificar). | `MeetingAudioExporter.Write`, `WavFile.ConvertToWhisperFormat` |
| Guardar el audio junto a la transcripción falla por cualquier motivo | Se registra; la transcripción se escribe igualmente. | `MeetingAudioExporter.Export` |
| Falta `others.wav` al exportar | `Meeting` = la pista *Me* sola; `Others` se omite. | `Tracks` |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Efecto | Cuándo se aplica |
|---|---|---|---|
| `Audio.MicDevice` | vacío | Fija el micrófono (id o parte de su nombre). Vacío = el micrófono de la aplicación de reuniones, y si no, el micrófono de comunicaciones predeterminado. Un micrófono fijado nunca se mueve. | Siguiente reunión (la fábrica del grabador lee `options.Audio` cada vez; `LiveConfig` sustituye la sección `Audio` en vivo). |
| `Audio.CaptureSystemAudio` | `true` | Graba `others.wav` por loopback. | Siguiente reunión. |
| `Audio.SystemDevice` | vacío | Fija el dispositivo de salida del que se hace loopback (id o parte de su nombre). Vacío = la salida multimedia predeterminada, o la salida en la que suena la aplicación de reuniones con `Audio.FollowAppOutput`; las dos se siguen cuando cambian. Una salida fijada nunca se mueve. | Siguiente reunión. |
| `Audio.FollowAppOutput` | `false` | Hacer loopback de la salida en la que suena la aplicación de reuniones (unos auriculares elegidos solo en Teams) y seguirla durante la llamada, en lugar de la salida predeterminada de Windows. Se ignora cuando `Audio.SystemDevice` está definido. | Siguiente sondeo del motor (lee la opción cada vez). |
| `Audio.KeepAudio` | `true` | Conserva `me.wav` / `others.wav` después de la transcripción (hasta la retención). Con solo grabación y `false`, los WAV se borran una vez guardado el audio exportado. | Siguiente transcripción. |
| `Output.TranscriptAudio` | `["Meeting"]` | Qué archivos van junto a la transcripción: `Meeting`, `Me`, `Others`, cualquier combinación, o `[]`. Lo valida `ConfigValidator` (los tipos desconocidos se rechazan). | Siguiente transcripción. |
| `Output.TranscriptAudioFormat` | `Mp3` | `Mp3` o `Wav`. | Siguiente transcripción. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | Dónde se crean las carpetas de sesión (y las pistas). | **Solo con reinicio** (`LiveConfig.RestartOnly`). |

Valores fijos en el código (no son ajustes): salida de 16 kHz mono de 16 bits, tolerancia de huecos de 300 ms, volcado de la cabecera cada 5 s, relleno del loopback
cada 2 s, buffer del micrófono de 100 ms, retraso de reinicio de 1 s, 20 reinicios seguidos / 1 minuto estable, MP3 a 32 kHz y 48 kbps.

## Pruebas

| Clase / método de prueba | Archivo | Qué demuestra |
|---|---|---|
| `SampleConverterTests.Downmixes_float_stereo` | [`Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs) | Los frames float estéreo (0,5, −0,5) y (1, 0) se convierten en 0 y 0,5: la media. |
| `SampleConverterTests.Converts_pcm16_and_pcm24` | ídem | ±16384 → ±0,5; 24 bits `00 00 40` → 0,5. |
| `SampleConverterTests.Recognizes_extensible_float` | ídem | `WaveFormatExtensible(48000, 32, 2)` es float; el de 16 bits simple no. |
| `TrackWriterTests.Resamples_48k_stereo_to_16k_mono` | ídem | 1 s de float estéreo a 48 kHz → un archivo de 16 kHz mono de ~1 s; `Level` > 0,4 para un seno de 0,5. |
| `TrackWriterTests.Fills_gaps_with_silence_to_stay_aligned_with_the_clock` | ídem | Un hueco de 5 s se rellena antes del siguiente buffer; `PadToClock` lleva el archivo a 8 s. |
| `TrackWriterTests.Accepts_a_new_input_format_mid_track` | ídem | 0,5 s de int16 a 16 kHz y después 0,5 s de float estéreo a 48 kHz → archivo de ~1 s. |
| `WavFileTests.Truncate_keeps_only_the_start_of_the_track` | ídem | 10 s → 4 s; una duración mayor y un archivo que no es WAV se dejan tal cual. |
| `WavFileTests.Repairs_a_header_left_unfinished_by_a_crash` | ídem | Los tamaños a cero (desplazamientos 4 y 40) se reparan; una segunda reparación no informa de cambios; se vuelven a leer 32.000 muestras. |
| `WavFileTests.Repair_and_truncate_skip_other_chunks_with_their_padding` | ídem | Un chunk `LIST` de tamaño impar antes de `fmt ` se salta con su byte de relleno; el truncado redondea a una muestra completa. |
| `WavFileTests.Repair_counts_whole_samples_only` | ídem | 32.001 bytes de datos → tamaño 32.000. |
| `WavFileTests.Files_they_cannot_read_are_left_as_they_are` | ídem | `data` antes de `fmt `, sin `data`, menos de 44 bytes, `AVI ` en lugar de `WAVE`: bytes sin cambios. |
| `WavFileTests.Reader_returns_requested_slice_and_clamps` | ídem | `PcmTrackReader` corta el trozo pedido y lo limita al final. |
| `WavFileTests.Reading_by_time_rounds_down_to_whole_samples_as_before` | ídem | `Read(TimeSpan, TimeSpan)` da exactamente lo que calculaban quienes lo llaman antes de que existiera. |
| `WavFileTests.A_track_for_whisper_must_be_16_khz` | ídem | Un archivo de 8 kHz se rechaza y se libera el handle del archivo. |
| `WavFileTests.Detects_whisper_format`, `Converts_any_wav_to_16k_mono`, `Writes_a_clip_of_a_recording` | ídem | `IsWhisperFormat`, `ConvertToWhisperFormat` (float estéreo a 44,1 kHz → 16 kHz mono), `WriteClip` (devuelve el inicio, el final abierto se limita). |
| `RestartBudgetTests` (3 pruebas) | [`Audio/RestartBudgetTests.cs`](../../../../tests/Earshot.Tests/Audio/RestartBudgetTests.cs) | Las caídas rápidas se abandonan después de `max`; las caídas separadas 5 min nunca; un reinicio fallido (sin `Started`) cuenta como seguido. |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | [`Audio/AudioDevicesTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioDevicesTests.cs) | En una máquina con dispositivos: el `MMDevice` encontrado funciona después de liberar su enumerador y de un GC; buscar por id devuelve el mismo dispositivo. Retorna antes en máquinas sin dispositivos de audio. |
| `TranscriptAudioTests.Meeting_audio_mixes_both_sides_on_the_same_clock` | [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs) | Me habla en el segundo 1, Others en el segundo 3: la mezcla tiene los dos, con silencio entre medias; `FilesOf` encuentra los tres archivos. |
| `TranscriptAudioTests.The_mix_lasts_as_long_as_the_longest_track`, `Mp3_audio_is_much_smaller_than_wav`, `Missing_tracks_and_unknown_kinds_are_skipped` | ídem | Duración de la mezcla; tamaño y duración del MP3 (decodificado con `MediaFoundationReader`); un `others.wav` que falta y el tipo desconocido `Video` se omiten. |
| `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` | ídem | La retención borra `.mp3`/`.me.wav`/`.others.mp3` junto a una transcripción caducada, no un `my-own.mp3` sin relación. |
| `RecordingEngineMicrophoneTests` (5 pruebas) | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | El motor arranca el grabador con el id del micrófono de la aplicación, y llama a `SwitchMicrophone` (no a una sesión nueva) cuando cambia. Con `Audio.FollowAppOutput` activado, lo mismo para la salida y `SwitchOutput` (`Records_the_other_participants_from_the_output_the_meeting_app_uses`, `Follows_the_meeting_app_to_another_output_without_a_new_session`); desactivado, el id de la salida se queda en null y nunca se cambia (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). Usa `FakeRecorder`. |
| `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it` | [`Pipeline/RecordingEnginePauseTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEnginePauseTests.cs) | Un salto de reloj de 45 minutos termina la primera reunión en la suspensión e inicia una segunda. |

Todo el audio de las pruebas es sintético ([`AudioFactory`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs): senos,
"palabras" de 0,35 s, silencio): su comentario dice *"tests never use real recordings."* `DualTrackRecorder` en sí no tiene
ninguna prueba unitaria: necesita dispositivos reales. Su comportamiento se probó a mano, como dicen varios mensajes de commit ("Tested for
real by switching the default output between two devices during a recording").

## Autoevaluación

1. ¿Por qué `DualTrackRecorder` arranca su `Stopwatch` antes que cualquiera de las capturas, y qué saldría mal si cada
   pista tuviera su propio reloj?
   <details><summary>Respuesta</summary>Las dos pistas miden "¿dónde debe ir mi siguiente muestra?" respecto al mismo
   cero. Dos relojes arrancados con unos milisegundos de diferencia harían que los archivos discreparan para siempre en ese desfase, y
   la mezcla o la detección de eco (que compara las dos pistas línea a línea) quedarían desajustadas.</details>
2. La pista de loopback no entrega datos durante 40 segundos. Describe exactamente cómo sigue creciendo `others.wav`.
   <details><summary>Respuesta</summary>El `_padTimer` de 2 segundos llama a `PadToClock`, que escribe ceros hasta
   `clock × 16000` muestras y vuelca la cabecera cada 5 s. Cuando vuelve el sonido, `Write` comprueba el hueco (para entonces por debajo de
   300 ms) y añade con normalidad.</details>
3. ¿Por qué `OnStopped` se gestiona con `Task.Run` en lugar de directamente?
   <details><summary>Respuesta</summary>Se emite en el propio thread de la captura. Gestionarlo libera la captura,
   y liberarla espera a que ese thread termine: un deadlock si se hace desde ese thread.</details>
4. Una muestra de 24 bits llega como los bytes `00 00 C0`. ¿Qué float produce `SampleConverter`?
   <details><summary>Respuesta</summary>Los bytes van a la parte superior de un int: `0xC0000000` = −1.073.741.824;
   ÷ 2.147.483.648 = −0,5.</details>
5. Después de un fallo, `me.wav` dice que sus datos ocupan 3.200.000 bytes, pero el archivo mide 3.360.045 bytes. ¿Qué escribe
   `RepairHeader`?
   <details><summary>Respuesta</summary>Tamaño de datos = 3.360.045 − 44 = 3.360.001, redondeado hacia abajo a un número par:
   3.360.000. Tamaño RIFF = 3.360.045 − 8 = 3.360.037. Devuelve true (el tamaño de los datos cambió).</details>
6. ¿Por qué `MeetingAudioExporter` puede mezclar las dos pistas simplemente sumando las muestras?
   <details><summary>Respuesta</summary>El grabador ya las alineó con un único reloj y las escribió en el mismo
   formato (16 kHz mono de 16 bits), así que la muestra *n* de cada archivo es el mismo instante.</details>
7. ¿Cuándo **no** sigue un micrófono al dispositivo predeterminado de Windows?
   <details><summary>Respuesta</summary>Cuando `Audio.MicDevice` fija uno, cuando se conocía el dispositivo de la aplicación de reuniones
   al arrancar (`micDeviceId`), o después de la primera llamada a `SwitchMicrophone`. Solo un micrófono que no eligió nadie
   sigue al predeterminado.</details>
8. ¿Por qué el MP3 se codifica a 32 kHz cuando las pistas son de 16 kHz?
   <details><summary>Respuesta</summary>El codificador MP3 de Windows (MPEG-1 Layer III) solo acepta 32, 44,1 o 48 kHz;
   32 kHz es la más baja, y sobremuestrear a ella el habla de 16 kHz no pierde nada.</details>

# Audio de Windows y WASAPI

[← Audio digital](01-digital-audio.md) · [Inicio](../README.md) · Siguiente: [Reconocimiento de voz con Whisper →](03-speech-recognition-with-whisper.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Earshot depende de Windows para dos cosas: **saber** que una app de reuniones usa el micrófono, y **grabar** el
micrófono y lo que reproducen los altavoces. Ambas pasan por las APIs *Core Audio* de Windows. Esta página las
explica desde cero — la pila de audio, los endpoints, los roles, el modo compartido de WASAPI, el loopback, las
sesiones de audio, el almacén de consentimiento de privacidad, las notificaciones de dispositivos — y NAudio, la
biblioteca .NET que Earshot usa para llegar a ellas. Cada sección termina con **En Earshot**. Las páginas de módulo
[Detección](../03-modules/core-detection.md) y [Audio](../03-modules/core-audio.md) tienen el código línea por línea.

> 📖 **Desde cero:** primero [Audio digital](01-digital-audio.md) (muestras, frecuencias, formatos). Páginas de
> conceptos: [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md), [COM interop](../08-concepts/com-interop.md),
> [Registro de Windows](../08-concepts/windows-registry.md).

## 1. La pila de audio de Windows

Desde Windows Vista, todo el audio de las aplicaciones normales pasa por un mismo camino:

```mermaid
flowchart TB
    subgraph Apps["Aplicaciones (modo usuario)"]
        T["Teams / Chrome / Zoom"]
        E["Earshot (NAudio)"]
    end
    subgraph APIs["APIs de audio"]
        H["Alto nivel: MME (waveIn/waveOut), DirectSound,<br/>Media Foundation, XAudio2..."]
        W["WASAPI + MMDevice API<br/>(Core Audio)"]
    end
    AE["Motor de audio<br/>(audiodg.exe: mezcla, convierte formatos, aplica efectos)"]
    D["Driver de audio (modo kernel)"]
    HW["Hardware: tarjeta de sonido, auriculares USB / Bluetooth"]
    T --> H --> W
    T --> W
    E --> W
    W --> AE --> D --> HW
```

- **Core Audio** es la familia de APIs COM de bajo nivel: la **MMDevice API** (encontrar dispositivos), **WASAPI**
  (Windows Audio Session API: abrir streams, leer y escribir muestras, gestionar sesiones), además del volumen del
  endpoint y la topología del dispositivo.
- Las APIs más antiguas y de más alto nivel (MME, DirectSound, el audio de Media Foundation, XAudio2) están
  construidas **sobre** WASAPI. Use la API que use una app de reuniones, su stream termina siendo un stream de
  WASAPI — por eso Earshot puede ver todas las apps de la misma manera.
- El **motor de audio** se ejecuta en un proceso aparte (`audiodg.exe`, "Windows Audio Device Graph Isolation").
  Mezcla los streams de todas las aplicaciones para cada salida, convierte formatos y aplica efectos (cancelación
  de eco, "mejoras").
- El servicio **Windows Audio** (`Audiosrv`) lo gestiona todo. Si se reinicia, todos los streams abiertos se rompen.

Todas estas APIs son interfaces **COM** (Component Object Model, el modelo de objetos binario de Windows). Un
programa .NET llega a ellas mediante interoperabilidad COM — ver [COM interop](../08-concepts/com-interop.md).

## 2. Endpoints: render y capture

Un **endpoint de audio** es un dispositivo tal como lo ve el usuario: "Altavoces (Realtek Audio)", "Micrófono de
auriculares (Jabra)". Unos auriculares físicos dan dos endpoints: un endpoint de **render** (reproduce: los
auriculares) y un endpoint de **capture** (graba: el micrófono).

| Término | Significado | NAudio |
|---|---|---|
| Flujo de datos *render* | Una salida: altavoces, auriculares, HDMI | `DataFlow.Render` |
| Flujo de datos *capture* | Una entrada: micrófono, entrada de línea | `DataFlow.Capture` |
| Id del endpoint | Una cadena estable que identifica el endpoint, p. ej. `{0.0.1.00000000}.{a GUID}` (los ids de render empiezan por `{0.0.0...`, los de captura por `{0.0.1...`) | `MMDevice.ID` |
| Nombre descriptivo | Lo que muestra Configuración: "Micrófono de auriculares (Jabra Evolve2 65)" (*ilustrativo*) | `MMDevice.FriendlyName` |
| Estado | Activo, deshabilitado, no presente, desconectado | `DeviceState` |

Los endpoints se encuentran con el objeto COM `IMMDeviceEnumerator`: enumerarlos por flujo y estado, obtener uno
por id, o pedir el predeterminado.

**En Earshot:** [`AudioDevices`](../03-modules/core-audio.md#audiodevices) envuelve esto. `List()` enumera los
endpoints activos de captura y de render (para `earshot devices`, el asistente de configuración y la lista de
micrófonos de la app); `Find(selector, input)` devuelve uno por id exacto, por parte de su nombre descriptivo, o el
predeterminado. Por eso el ajuste `Audio.MicDevice` acepta un id o parte de un nombre.

## 3. Dispositivos predeterminados y roles

Windows no tiene un único "micrófono predeterminado"; tiene uno por **rol**:

| Rol | Pensado para | Se define en la configuración de Sonido con |
|---|---|---|
| `eConsole` | Juegos, sonidos del sistema, uso general | "Establecer como dispositivo predeterminado" |
| `eMultimedia` | Música, películas | "Establecer como dispositivo predeterminado" (igual que console) |
| `eCommunications` | Chat de voz, llamadas | "Establecer como dispositivo de comunicación predeterminado" |

Así, puedes tener los altavoces como dispositivo predeterminado y los auriculares como dispositivo de
**comunicación** predeterminado. Teams, Zoom y similares usan por defecto el dispositivo de comunicaciones; un
reproductor multimedia usa el multimedia.

**En Earshot:** el grabador usa el micrófono que usa la propia app de reuniones, tal como Detección lo ve en sus
sesiones (y, con `Audio.FollowAppOutput` activado, la salida en la que suena). Cuando no se conocen (o, para la salida,
la opción está desactivada) y nadie eligió un dispositivo, el micrófono es el dispositivo de captura predeterminado de
**comunicaciones** (donde es más probable que hable una app de reuniones) y el loopback se toma del dispositivo de
render predeterminado **multimedia** (donde es más probable que suene la app). `AudioDevices.List` marca
"predeterminado" con esos mismos roles, y `DualTrackRecorder.OnDefaultDeviceChanged` solo reacciona a cambios de
esos dos roles:

```csharp
// The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
```

## 4. WASAPI: modo compartido, modo exclusivo, el formato de mezcla

Para leer o escribir muestras, una app activa un `IAudioClient` sobre un endpoint y lo inicializa en uno de dos
modos:

- **Modo compartido**: el motor de audio se sitúa entre la app y el dispositivo. Muchas apps pueden usar el mismo
  micrófono o los mismos altavoces a la vez. El formato del stream es el **formato de mezcla** (*mix format*) del
  motor para ese endpoint — típicamente float de 32 bits a 48 kHz estéreo (*ilustrativo*; depende del dispositivo y
  de su configuración).
- **Modo exclusivo**: una app se adueña del dispositivo y le habla en su formato nativo. Menor latencia, pero nadie
  más puede usar el dispositivo mientras tanto.

Después, para **capturar**, la app obtiene un `IAudioCaptureClient` y lee paquetes de un buffer. Hay dos formas de
saber cuándo hay datos:

- **Por eventos** (*event-driven*): Windows señala un evento cada vez que hay un período de datos listo; el thread
  de la app espera en él.
- **Por sondeo** (*polling*, guiado por temporizador): la app se despierta según su propio calendario y lee lo que
  haya.

**En Earshot:** toda captura es en **modo compartido**, así que Earshot graba el micrófono **al mismo tiempo que**
la app de reuniones sin molestarla (el modo exclusivo le quitaría el micrófono a Teams). El micrófono usa
`WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100)` de NAudio: por eventos, 100 ms de
buffer. El formato recibido es el formato de mezcla, por eso Earshot debe convertir cada buffer a 16 kHz mono
([`SampleConverter`](../03-modules/core-audio.md#sampleconverter), [`TrackWriter`](../03-modules/core-audio.md#trackwriter)).
La captura lo registra en el log: `Capturing Me from 'Headset Microphone (...)' (48000 Hz, 2 ch).` (*valores
ilustrativos*).

## 5. Captura loopback: grabar lo que reproducen los altavoces

WASAPI tiene un modo especial: abre un endpoint de **render** en modo compartido con el flag
`AUDCLNT_STREAMFLAGS_LOOPBACK`, y **capturas** la mezcla final del motor de audio para esa salida — exactamente lo
que están reproduciendo los altavoces o los auriculares, todas las apps juntas.

```mermaid
flowchart LR
    T[Teams: otras voces] --> MIX
    S[Spotify] --> MIX
    N[Sonidos de notificación] --> MIX
    MIX["Mezcla del motor de audio<br/>para 'Auriculares'"] --> HP[Auriculares]
    MIX -->|copia loopback| E[Earshot: others.wav]
```

Propiedades que conviene conocer:

- Es la **mezcla**: obtienes la reunión **más** cualquier otro sonido que se reproduzca en esa salida. Windows 10 y
  11 también ofrecen un *process loopback* (capturar solo el audio de un árbol de procesos); Earshot no lo usa.
- Es **posterior** al volumen: silenciar la salida o bajar el volumen afecta a lo que se captura en la mayoría de
  los dispositivos (*depende del driver*).
- **Cuando no suena nada, no llegan datos.** Ni paquetes ni eventos: el stream simplemente se queda callado. Un
  grabador que solo escribe lo que recibe produce un archivo más corto que la reunión.
- Sigue a **un** endpoint. Si Windows cambia la salida predeterminada a unos auriculares Bluetooth, un loopback
  abierto sobre los altavoces pasa a grabar silencio.

**En Earshot:** `others.wav` es un loopback de la salida multimedia predeterminada (o de `Audio.SystemDevice`) o, con
`Audio.FollowAppOutput` activado, de la salida en la que suena la app de reuniones (la predeterminada mientras no se
conoce). Los dos problemas anteriores tienen respuestas explícitas en `DualTrackRecorder` (commit `0d850aa` para la salida predeterminada):

| Problema | Respuesta |
|---|---|
| Sin datos durante el silencio | Un temporizador rellena `others.wav` con ceros cada 2 s; `TrackWriter.Write` llena cualquier hueco de más de 300 ms antes de añadir ([Audio digital § 9](01-digital-audio.md#9-relojes-y-deriva)). |
| La app de reuniones pasa a otra salida en mitad de la reunión (`Audio.FollowAppOutput` activado) | Detección ve su sesión en la nueva salida en el siguiente sondeo; el motor llama a `SwitchOutput` y el loopback se mueve ahí. |
| La salida predeterminada cambia en mitad de la reunión (opción desactivada, o salida de la app desconocida) | El grabador escucha los cambios de dispositivo predeterminado y mueve el loopback a la nueva salida. |
| No hay dispositivo de salida / el loopback falla | La reunión se graba solo con el micrófono ("tolerate missing loopback", commit `73aeb10`). |

> 💡 **Analogía.** El loopback es un cable de grabación enchufado a la salida de los altavoces *dentro* del equipo.
> Obtienes lo que va a los altavoces, todo, mezclado. Donde la analogía se rompe: un cable real transporta el
> silencio como una señal plana; el loopback no transporta *absolutamente nada* durante el silencio, así que el
> grabador tiene que inventarse el silencio por su cuenta.

## 6. Sesiones de audio: lo que muestra el mezclador de volumen

Cada stream que abre una app pertenece a una **sesión de audio**. Normalmente hay una sesión por proceso y por
endpoint. Las sesiones son lo que lista el **mezclador de volumen** de Windows ("Teams", "Chrome", "Sonidos del
sistema"), cada una con su propio control deslizante de volumen. Los endpoints de captura también tienen sesiones:
una por cada app que captura de ese micrófono.

Cada sesión tiene:

| Propiedad | Interfaz / método | Significado |
|---|---|---|
| Estado | `IAudioSessionControl::GetState` | **Inactive** (el stream existe pero no está en marcha), **Active** (al menos un stream en marcha), **Expired** |
| Proceso | `IAudioSessionControl2::GetProcessId` | El id del proceso propietario (0 en algunas sesiones entre procesos) |
| Sonidos del sistema | `IAudioSessionControl2::IsSystemSoundsSession` | La sesión especial para los sonidos de Windows |
| Nombre visible, icono | `GetDisplayName`, `GetIconPath` | Lo que muestra el mezclador |

Para listarlas: activa `IAudioSessionManager2` sobre un endpoint, llama a `GetSessionEnumerator` y recorre el
`IAudioSessionEnumerator`.

> 🔎 **Por dentro: por qué "Active" es la señal correcta.** Una app de reuniones a menudo abre el stream del
> micrófono al arrancar (para mostrar el nivel de entrada en su configuración) pero solo lo pone en marcha durante
> una llamada, o al revés, lo mantiene abierto pero detenido entre llamadas. *Active* significa que el stream está en
> marcha **ahora**. Una sesión de captura en estado Active sobre un micrófono significa "este proceso está grabando
> de este micrófono en este momento" — exactamente "hay una reunión en curso en esta app".

**En Earshot:** [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) hace esto
cada `PollSeconds` (2 s por defecto): para **cada endpoint de captura activo**, refresca la lista de sesiones, se
queda con las sesiones en estado *Active* que no son sonidos del sistema ni el propio proceso de Earshot, y
convierte cada id de proceso en un nombre de app y una ruta de ejecutable. También registra **en qué endpoint** está
la sesión: así es como Earshot sabe qué micrófono usa la app de reuniones, y graba ese (commit `73aeb10`). El nuevo
Teams y WhatsApp capturan desde un proceso hijo `msedgewebview2.exe`; Earshot sube por los procesos padre para
nombrar la app real (commit `012a9de`).

## 7. El almacén de consentimiento de privacidad

Windows 10 y 11 muestran un icono de micrófono en la barra de tareas mientras una app usa el micrófono, y
Configuración → Privacidad → Micrófono lista las apps "usadas recientemente". Los datos que hay detrás viven en el
registro, bajo la rama del usuario actual:

```
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
├── <PackageFamilyName>\          one subkey per Store (MSIX) app, e.g. MSTeams_8wekyb3d8bbwe
│     LastUsedTimeStart (QWORD)
│     LastUsedTimeStop  (QWORD)   0 while the app is using the microphone
└── NonPackaged\
      └── C:#Program Files#...#app.exe\   one subkey per desktop app: its path with '\' written as '#'
            LastUsedTimeStart, LastUsedTimeStop
```

Los tiempos son valores `FILETIME` (intervalos de 100 nanosegundos desde el 1 de enero de 1601 UTC). Una app está
usando el micrófono mientras tiene un tiempo de inicio y su tiempo de parada es 0. (Cada subclave también tiene un
`Value` con `Allow` o `Deny`, el consentimiento en sí; Earshot no lo lee.) Lo básico del registro:
[Registro de Windows](../08-concepts/windows-registry.md).

**En Earshot:** [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) lee estas claves
y aplica la regla `start > 0 && stop == 0`. No puede saber qué micrófono. Funciona junto con la fuente de sesiones
en un `CompositeMicUsageSource`, porque, como dice el comentario del código, las "usage timestamps are not
maintained on some builds" (las marcas de tiempo de uso del registro no se mantienen en algunas compilaciones de
Windows). El formato de clave del registro (`C:#Program Files#...`) es también el formato de identidad que Earshot
usa para cada app (`MicUsage.Key`), sea cual sea la fuente que la encontró.

> 🧪 **Pruébalo.** Lista las apps que Windows considera ahora mismo que están usando tu micrófono (solo lectura):
>
> ```powershell
> $root = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
> Get-ChildItem $root -Recurse | ForEach-Object {
>     $p = Get-ItemProperty $_.PSPath
>     if ($p.LastUsedTimeStart -gt 0 -and $p.LastUsedTimeStop -eq 0) { "IN USE: $($_.PSChildName)" }
> }
> ```
>
> Ejecútalo, luego abre la Grabadora de voz de Windows (o únete a una llamada de prueba) y ejecútalo otra vez.

## 8. Notificaciones de cambio de dispositivo

Los dispositivos cambian mientras un programa se ejecuta: se enchufan unos auriculares USB, se conecta un Bluetooth,
el usuario elige otro predeterminado. Un programa se entera registrando un `IMMNotificationClient` con
`IMMDeviceEnumerator::RegisterEndpointNotificationCallback`. Windows llama entonces a sus métodos:

| Callback | Cuándo |
|---|---|
| `OnDefaultDeviceChanged(flow, role, id)` | Cambió un predeterminado — **una vez por rol** (así que hasta tres llamadas por un solo cambio) |
| `OnDeviceAdded` / `OnDeviceRemoved` | Un endpoint apareció / desapareció |
| `OnDeviceStateChanged` | Un endpoint pasó a activo, deshabilitado, desconectado... |
| `OnPropertyValueChanged` | Cambió una propiedad (nombre, formato...) |

Los callbacks se ejecutan en un thread de audio de Windows. La documentación de Microsoft pide que retornen rápido
y no esperen en locks — bloquearlos puede atascar el sistema de audio.

Por otro lado, una captura en marcha cuyo dispositivo desaparece simplemente **se detiene**: NAudio lanza
`RecordingStopped` con el error.

**En Earshot:** `DualTrackRecorder.WatchDefaultDevices` se registra a través de NAudio (`CreateNotificationClient`)
y solo maneja `DefaultDeviceChanged`, solo para los dos roles que usa y solo para las pistas que siguen al
predeterminado. El manejador lee su estado bajo un lock y delega el cambio real a `Task.Run` — "never block it"
(nunca bloquearlo). Una captura detenida la reinicia `CaptureTrack.HandleStopped` tras 1 s, dentro de un presupuesto
de 20 reinicios seguidos ([`RestartBudget`](../03-modules/core-audio.md#restartbudget)). Los cambios de micrófono y de
salida de la **app de reuniones** no son eventos de Windows en absoluto: Detección ve la sesión de la app en otro
endpoint en el siguiente sondeo, y el motor llama a `SwitchMicrophone` o (con `Audio.FollowAppOutput` activado) a
`SwitchOutput`. El diagrama de abajo es el caso de un loopback que sigue al predeterminado (la opción desactivada, lo
predeterminado, o la salida de la app desconocida).

```mermaid
sequenceDiagram
    participant U as Usuario
    participant Win as Windows
    participant R as DualTrackRecorder
    participant S as CaptureTrack (Others)
    U->>Win: conecta unos auriculares Bluetooth
    Win->>R: OnDefaultDeviceChanged(Render, Console, id)
    R-->>R: el rol no es Multimedia: ignorado
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id)
    R->>S: Task.Run(SwitchTo(null))
    S->>S: Find default → nuevo dispositivo, ¿ya lo está capturando? no
    S->>S: libera el loopback viejo, arranca uno nuevo, mismo archivo y reloj
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id) otra vez
    R->>S: Task.Run(SwitchTo(null))
    S->>S: ya lo está capturando → return
```

## 9. NAudio

[NAudio](https://github.com/naudio/NAudio) es una biblioteca de audio .NET de código abierto. Earshot usa la versión
**3.3.0**, dos paquetes (ver `Directory.Packages.props`):

- **NAudio.Core**: formatos (`WaveFormat`, `WaveFormatExtensible`), lectura y escritura de WAV (`WaveFileReader`,
  `WaveFileWriter`), el pipeline de sample providers (`ISampleProvider`, `WdlResamplingSampleProvider`, `ToWaveProvider16`).
- **NAudio.Wasapi**: los wrappers de Core Audio (`NAudio.CoreAudioApi`) y Media Foundation (`NAudio.MediaFoundation`,
  `MediaFoundationReader`, `MediaFoundationEncoder`).

Cómo se corresponden los conceptos de Windows con las clases de NAudio que usa Earshot:

| Concepto de Windows | NAudio | Código de Earshot |
|---|---|---|
| `IMMDeviceEnumerator` | `MMDeviceEnumerator` | `AudioDevices`, `AudioSessionMicUsageSource`, `DualTrackRecorder` |
| `IMMDevice` (un endpoint) | `MMDevice` (`ID`, `FriendlyName`, `AudioSessionManager`) | en todos los anteriores |
| Captura en modo compartido (`IAudioClient` + `IAudioCaptureClient`) | `WasapiCapture` | `CaptureTrack.StartCapture` (micrófono) |
| Captura loopback | `WasapiLoopbackCapture` | `CaptureTrack.StartCapture` (others) |
| `IAudioSessionManager2`, enumerador de sesiones | `AudioSessionManager` (`RefreshSessions`, `Sessions`) | `AudioSessionMicUsageSource` |
| `IAudioSessionControl2` | `AudioSessionControl` (`State`, `GetProcessID`, `IsSystemSoundsSession`) | ídem |
| `IMMNotificationClient` | `CreateNotificationClient`, evento `DefaultDeviceChanged` | `DualTrackRecorder.WatchDefaultDevices` |
| `WAVEFORMATEX` / `WAVEFORMATEXTENSIBLE` | `WaveFormat`, `WaveFormatExtensible` | `SampleConverter` |
| Decodificación de Media Foundation / codificación MP3 | `MediaFoundationReader`, `MediaFoundationEncoder.EncodeToMp3` | `WavFile.ConvertToWhisperFormat`, `MeetingAudioExporter` |

Las clases de captura de NAudio ejecutan **su propio thread**: `StartRecording` lo arranca, `DataAvailable` se
lanza en él con cada buffer, y `RecordingStopped` cuando termina. Liberar (*dispose*) una captura espera a ese
thread — así que el código nunca debe liberar una captura desde dentro de su propio manejador de `RecordingStopped`
(Earshot salta a `Task.Run`, ver [CaptureTrack](../03-modules/core-audio.md#capturetrack-anidada-en-dualtrackrecorder)).

> ⚠️ **Cuidado.** NAudio 3 marca `WasapiCapture`/`WasapiLoopbackCapture` como obsoletas en favor de un
> `WasapiRecorder` más nuevo. Earshot mantiene las clases viejas (con el warning `CS0618` suprimido) porque "they
> remain supported and battle-tested. Migrating is tracked as a future improvement" (siguen soportadas y probadas en
> batalla; la migración queda registrada como mejora futura; comentario en `DualTrackRecorder.cs`).

> ⚠️ **Cuidado.** Cada `MMDevice`, sesión y enumerador mantiene referencias COM. Earshot los libera con `using` en
> cuanto puede; el commit `0ef35d3` corrigió un caso en el que cada búsqueda de dispositivo dejaba su enumerador al
> finalizador. Más en [COM interop](../08-concepts/com-interop.md).

## 10. Media Foundation

**Media Foundation** es el framework multimedia de Windows (el sucesor de DirectShow): decodifica y codifica
formatos de audio y vídeo con códecs que vienen con Windows. Earshot lo usa para dos cosas, ambas a través de NAudio:

- **Decodificar** todo lo que no sea WAV (mp3, m4a...) para `earshot transcribe <file>` y para enseñar una voz a
  partir de un archivo (`WavFile.ConvertToWhisperFormat` → `MediaFoundationReader`).
- **Codificar MP3** para el audio guardado junto a cada transcripción (`MeetingAudioExporter` →
  `MediaFoundationEncoder.EncodeToMp3`), así que Earshot no incluye ninguna biblioteca de MP3.

Las ediciones "N" de Windows (vendidas en Europa sin las funciones multimedia) no tienen Media Foundation a menos
que se instale el *Media Feature Pack*. Earshot entonces recurre a WAV para el audio exportado (comentario en
`MeetingAudioExporter.Write`).

## Cómo usa Earshot todo esto

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine (cada 2 s)
    participant Det as Fuentes de detección
    participant Win as Windows Core Audio
    participant Rec as DualTrackRecorder
    Eng->>Det: GetActive()
    Det->>Win: enumera endpoints de captura → sesiones (estado, id de proceso)
    Det->>Win: lee ConsentStore\microphone (registro)
    Det-->>Eng: [ms-teams en {id del micrófono de los auriculares}]
    Eng->>Rec: Start(carpeta, "{id del micrófono de los auriculares}", null)
    Rec->>Win: WasapiCapture(micrófono de los auriculares), compartido, por eventos
    Rec->>Win: WasapiLoopbackCapture(salida multimedia predeterminada)
    Rec->>Win: registra IMMNotificationClient
    Win-->>Rec: buffers de DataAvailable (formato de mezcla)
    Win-->>Rec: DefaultDeviceChanged → mueve el loopback
    Eng->>Det: GetActive() → ms-teams ahora en {id del micrófono del portátil}
    Eng->>Rec: SwitchMicrophone("{id del micrófono del portátil}")
    Eng->>Det: GetActive() → nadie durante 20 s
    Eng->>Rec: Stop()
```

Con `Audio.FollowAppOutput` activado (y sin `Audio.SystemDevice`), cuando alguien captura Detección también enumera
los endpoints de render: quién suena dónde, y quién está sonando ahí ahora mismo (el medidor de pico de la sesión).
`Start` recibe entonces la salida de la app (`Start(carpeta, "{id del micrófono de los auriculares}", "{id de los
auriculares}")`), el loopback se abre en los auriculares, y un cambio posterior de la app se convierte en
`SwitchOutput("{id de los altavoces}")` en lugar de un `DefaultDeviceChanged`.

| Función de Windows | Se usa para | Clase de Earshot |
|---|---|---|
| Enumeración de MMDevice | Listar dispositivos, encontrarlos por id/nombre/predeterminado | `AudioDevices` |
| Roles (comunicaciones, multimedia) | Elegir los predeterminados | `AudioDevices.Find`, `DualTrackRecorder.OnDefaultDeviceChanged` |
| Captura WASAPI en modo compartido | Grabar el micrófono junto con la app de reuniones | `CaptureTrack` (`WasapiCapture`) |
| Loopback de WASAPI | Grabar a los demás participantes | `CaptureTrack` (`WasapiLoopbackCapture`) |
| Sesiones de audio (`IAudioSessionManager2`) | Detectar qué app captura, desde qué micrófono y (con `Audio.FollowAppOutput`) en qué salida reproduce y suena | `AudioSessionMicUsageSource` |
| Registro ConsentStore | Segunda fuente de detección | `RegistryMicUsageSource` |
| `IMMNotificationClient` | Seguir una nueva salida predeterminada (o micrófono) mientras la pista no sigue la de la app de reuniones | `DualTrackRecorder.WatchDefaultDevices` |
| APIs de procesos (`QueryFullProcessImageName`, `NtQueryInformationProcess`) | Nombrar la app detrás de una sesión, incluso protegida o alojada en WebView2 | `AudioSessionMicUsageSource` |
| Enumeración de ventanas (`EnumWindows`, `GetWindowText`) | Leer el nombre de la reunión | `WindowTitleSource` |
| Media Foundation | Decodificar archivos importados, codificar MP3 | `WavFile`, `MeetingAudioExporter` |

> 🧪 **Pruébalo.** Mira tus endpoints como los ve Earshot, con una carpeta home desechable para que nada toque tus
> datos reales de Earshot:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"
> earshot devices
> Get-PnpDevice -Class AudioEndpoint | Format-Table Status, FriendlyName -AutoSize
> ```
>
> Luego abre *Configuración → Sistema → Sonido → Mezclador de volumen* mientras hay una llamada en curso: cada app
> que aparece ahí tiene una sesión.

## Para profundizar

- 📚 [About the Windows Core Audio APIs](https://learn.microsoft.com/windows/win32/coreaudio/about-the-windows-core-audio-apis) (Microsoft Learn)
- 📚 [Audio endpoint devices](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) y [Device roles](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Loopback recording](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording)
- 📚 [Audio sessions](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions) y [IAudioSessionManager2](https://learn.microsoft.com/windows/win32/api/audiopolicy/nn-audiopolicy-iaudiosessionmanager2)
- 📚 [IMMNotificationClient](https://learn.microsoft.com/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient)
- 📚 [NAudio en GitHub](https://github.com/naudio/NAudio) (carpeta docs: captura WASAPI, loopback, Media Foundation)

## Autoevaluación

1. ¿Por qué Earshot abre el micrófono en modo compartido y no en modo exclusivo?
   <details><summary>Respuesta</summary>El modo exclusivo daría el dispositivo a una sola app: Earshot y la app de
   reuniones no podrían usar ambas el micrófono. El modo compartido permite que el motor de audio sirva a las
   dos.</details>
2. Pones los altavoces como "Dispositivo predeterminado" y unos auriculares como "Dispositivo de comunicación
   predeterminado". ¿De qué dispositivo graba Earshot por defecto para *Me* y para *Others*?
   <details><summary>Respuesta</summary>A menos que se conozca el micrófono de la app de reuniones (normalmente se
   conoce, por su sesión), *Me* viene del micrófono de los auriculares (captura predeterminada de comunicaciones);
   *Others* es un loopback de los altavoces (render predeterminado multimedia), salvo que `Audio.FollowAppOutput`
   esté activado y se vea a la app sonando en los auriculares.</details>
3. ¿Qué entrega el loopback mientras nadie habla y no suena nada, y qué hace Earshot al respecto?
   <details><summary>Respuesta</summary>Nada en absoluto (ningún paquete). Earshot rellena `others.wav` con ceros
   hasta el reloj compartido cada 2 s y llena los huecos mayores antes del siguiente buffer.</details>
4. ¿Por qué `AudioSessionMicUsageSource` se queda solo con las sesiones en estado *Active*?
   <details><summary>Respuesta</summary>Una app puede mantener un stream abierto pero detenido (inactivo) fuera de
   las llamadas. Active significa que está capturando ahora, que es la señal de una reunión en curso.</details>
5. ¿Qué sabe el almacén de consentimiento que las sesiones no saben, y al revés?
   <details><summary>Respuesta</summary>El almacén de consentimiento es lo que usa el icono de micrófono de la barra
   de tareas, por identidad de app, y funciona incluso para apps cuyas sesiones son difíciles de atribuir. Las
   sesiones conocen el id del proceso y el micrófono exacto, y se mantienen actualizadas en todas las compilaciones
   de Windows. Earshot combina ambos.</details>
6. Windows llama a `OnDefaultDeviceChanged` tres veces por un solo cambio. ¿Cómo evita Earshot tres cambios de
   dispositivo?
   <details><summary>Respuesta</summary>Ignora los roles que no usa (console, y communications para render /
   multimedia para captura), y `SwitchTo` retorna de inmediato cuando ya está capturando el dispositivo de
   destino.</details>
7. ¿Por qué un manejador de `RecordingStopped` no debe liberar la captura directamente?
   <details><summary>Respuesta</summary>Se ejecuta en el propio thread de la captura, y liberar espera a que ese
   thread termine: un deadlock (bloqueo mutuo). Earshot lo maneja en una tarea del thread pool.</details>

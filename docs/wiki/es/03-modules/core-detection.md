# Detección

[← Configuración](core-configuration.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Audio →](core-audio.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Carpeta: [`src/Earshot.Core/Detection/`](../../../../src/Earshot.Core/Detection/) (más un archivo en `Pipeline/`)

```
src/Earshot.Core/Detection/
├── MicUsage.cs                     ← record "la aplicación X tiene el micrófono (en el dispositivo Y, suena en las salidas Z)" + la interfaz IMicUsageSource
├── AudioSessionMicUsageSource.cs   ← quién captura de un micrófono, enumerando las sesiones de audio WASAPI (+ CompositeMicUsageSource)
├── RegistryMicUsageSource.cs       ← quién usa el micrófono, según el ConsentStore de privacidad del registro
├── MicActivityTracker.cs           ← máquina de estados pura: instantáneas → Started / Ended / Switched (retraso de inicio, gracia, filtros)
├── WindowTitleSource.cs            ← títulos de las ventanas visibles del ejecutable de la aplicación de reuniones (+ IMeetingTitleSource)
├── AppNames.cs                     ← los nombres con los que se conocen las aplicaciones ("ms-teams" → "Microsoft Teams"), para lo que Earshot muestra; los archivos, la búsqueda y el servidor MCP conservan el nombre corto; `Display(app, chosen)` pone primero los nombres del usuario (`Output.AppNames`)
└── MeetingTitle.cs                 ← título de ventana → nombre de la reunión ("Sprint Review | Microsoft Teams" → "Sprint Review"), slug para nombres de archivo

src/Earshot.Core/Pipeline/
└── MeetingTitleSampler.cs          ← lee las ventanas cada 10 s mientras graba y se queda con el nombre visto más veces
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Dónde | Papel |
|---|---|---|
| `RecordingEngine.MicActivityLoopAsync` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | El bucle que consulta las fuentes cada `PollSeconds`, alimenta al rastreador y reacciona a sus eventos. Consulta [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Construye las fuentes reales: `new CompositeMicUsageSource(new AudioSessionMicUsageSource(readOutputs), new RegistryMicUsageSource())` y `new WindowTitleSource()`. `readOutputs` es `options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true }` con `SystemDevice` vacío, leído en cada sondeo. |
| `TriggerOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Mode`, `PollSeconds`, `StartSeconds`, `GraceSeconds`, `CutAfterRelease`, `MinSessionSeconds`, `IgnoredApps`, `OnlyApps`. |
| `FileNameTemplate` | [`Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | Convierte el título de la reunión en la parte `{title}` del nombre de archivo con `MeetingTitle.Slug`. |
| `TranscriptWriter` | [`Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Escribe `title:` en el front matter de la transcripción. |
| `DualTrackRecorder` | [`Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) | Graba desde los dispositivos que encontró la detección (`MicUsage.DeviceId` para el micrófono; con `Audio.FollowAppOutput` activado, la salida que el tracker elige entre `MicUsage.OutputDeviceIds` / `SoundingOutputDeviceIds` para el loopback). Consulta [Audio](core-audio.md). |
| Pruebas | [`tests/Earshot.Tests/Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs), [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs), pruebas del motor | Consulta [Pruebas](#pruebas). |

## Para qué sirve

> 📖 **Desde cero:** [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md),
> [Registro de Windows](../08-concepts/windows-registry.md), [COM interop](../08-concepts/com-interop.md) y
> [P/Invoke](../08-concepts/p-invoke.md). La página de fundamentos
> [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) explica el lado de Windows.

Earshot graba las reuniones **sin que nadie se lo diga**. No tiene ningún plug-in en Teams, Zoom o Meet, y no lee
tu calendario. Usa una señal que produce toda aplicación de reuniones: **una aplicación de reuniones abre el micrófono**. Cuando
entras en una llamada, Teams (o Chrome para Google Meet, o Zoom...) empieza a capturar de un micrófono; cuando sales,
deja de hacerlo. Windows lo sabe, y lo expone en dos lugares:

1. **Sesiones de audio**: cada aplicación que abre un flujo de audio tiene una *sesión* en ese dispositivo (es lo que lista el
   mezclador de volumen). Una sesión de captura en estado *Active* en un micrófono significa "este proceso está capturando ahora".
2. **El almacén de consentimiento de privacidad** del registro: los mismos datos que hay detrás del icono del micrófono en la barra de tareas
   ("Teams está usando tu micrófono").

La detección convierte esa señal en decisiones:

- **¿Hay una reunión en curso, y en qué aplicación?** No toda aplicación que abre el micrófono es una reunión: una
  herramienta de dictado, la Grabadora de voz de Windows, el chat de voz de un juego. Los filtros deciden (`IgnoredApps`, `OnlyApps`).
- **¿Cuándo empieza y cuándo termina?** Los micrófonos se cortan un segundo cuando silencias en algunas aplicaciones o cambias de auriculares.
  Un periodo de gracia mantiene una reunión en una sola transcripción. Un retraso de inicio opcional omite una prueba de micrófono de 3 segundos.
- **¿Pasaste de una reunión a otra?** Salir de una llamada de Meet y entrar en una de Teams debería dar dos
  transcripciones, no una.
- **¿Qué micrófono usa la reunión, y en qué salida suenan los demás?** Para que la grabación use los mismos (la salida
  solo con `Audio.FollowAppOutput` activado; desactivado por defecto, se graba la salida predeterminada de Windows).
- **¿Cómo se llama la reunión?** La ventana de Teams dice "Sprint Review | Microsoft Teams": la transcripción puede
  llamarse `1400-ms-teams-sprint-review.md`.

```mermaid
flowchart LR
    subgraph Windows
        S["Sesiones de audio WASAPI<br/>(por micrófono y por salida)"]
        R["Registro ConsentStore<br/>\\microphone"]
        W["Ventanas de nivel superior<br/>(títulos)"]
    end
    S --> A[AudioSessionMicUsageSource]
    R --> G[RegistryMicUsageSource]
    A --> C[CompositeMicUsageSource]
    G --> C
    C -->|"lista de MicUsage<br/>cada PollSeconds"| T[MicActivityTracker]
    T -->|"Started / Ended / Switched<br/>CurrentDeviceId, CurrentOutputDeviceId"| E[RecordingEngine]
    W --> WT[WindowTitleSource]
    T -->|CurrentUsage| MS[MeetingTitleSampler]
    WT --> MS
    MS -->|"MeetingTitle.FromWindowTitle<br/>MostSeen"| E
    E -->|"session.Title"| O["nombre de la transcripción<br/>y front matter"]
```

---

## MicUsage e IMicUsageSource

[`MicUsage.cs`](../../../../src/Earshot.Core/Detection/MicUsage.cs)

```csharp
public sealed record MicUsage(string Key, string AppName, bool IsPackaged)
{
    public string? DeviceId { get; init; }

    public IReadOnlyList<string> OutputDeviceIds { get; init; } = [];

    public IReadOnlyList<string> SoundingOutputDeviceIds { get; init; } = [];

    public static MicUsage FromExecutablePath(string path) => FromRegistryKey(path.Replace('\\', '#'), isPackaged: false);

    public static MicUsage FromRegistryKey(string key, bool isPackaged) { /* ... */ }

    public string? ExecutablePath => IsPackaged ? null : Key.Replace('#', '\\');
}

public interface IMicUsageSource
{
    IReadOnlyList<MicUsage> GetActive();
}
```

Un `MicUsage` dice "esta aplicación tiene el micrófono ahora mismo". Es un **record**, así que dos instancias con la misma
`Key`, `AppName`, `IsPackaged` y `DeviceId` son iguales (`OutputDeviceIds` y `SoundingOutputDeviceIds` son listas,
comparadas por referencia), y
`usage with { DeviceId = ... }` hace una copia con una propiedad cambiada.

| Propiedad | Significado | Ejemplo |
|---|---|---|
| `Key` | La identidad en el formato del almacén de consentimiento del registro: un package family name para las aplicaciones de la Store (MSIX), o la ruta completa del ejecutable con `\` sustituida por `#` para las aplicaciones de escritorio. | `MSTeams_8wekyb3d8bbwe`; `C:#Program Files#Google#Chrome#Application#chrome.exe` |
| `AppName` | Un nombre amigable corto, que se usa en los logs, en el id y el nombre de carpeta de la sesión (`20261203-090200-ms-teams`), y en `{app}` del nombre de archivo. | `MSTeams`, `chrome`, `ms-teams` |
| `IsPackaged` | True para las aplicaciones de la Store/MSIX. | |
| `DeviceId` | El micrófono del que captura la aplicación, **cuando se conoce**. Solo la fuente de sesiones de audio lo conoce. | `{0.0.1.00000000}.{GUID}` |
| `OutputDeviceIds` | Las salidas (altavoces, auriculares) en las que la aplicación suena **ahora mismo** (un stream abierto, aunque esté en silencio): donde se oye a los demás participantes. Vacía cuando no se conoce o cuando no suena en ninguna; solo la fuente de sesiones de audio la rellena, y solo con `Audio.FollowAppOutput` activado. | `[{0.0.0.00000000}.{GUID}]` |
| `SoundingOutputDeviceIds` | Las de `OutputDeviceIds` en las que la aplicación está **sonando** ahora mismo (medidor de pico de la sesión por encima de 0.001): cuando reproduce en dos a la vez (un tono de llamada en los altavoces, la llamada en los auriculares), aquella en la que se oye a los demás participantes. Se rellena junto con `OutputDeviceIds`. | `[{0.0.0.00000000}.{GUID}]` |
| `ExecutablePath` | Para las aplicaciones de escritorio, la ruta reconstruida a partir de la clave. Null para las aplicaciones empaquetadas. | `C:\Program Files\Google\Chrome\Application\chrome.exe` |

¿Por qué las dos fuentes usan el formato de clave del registro? Porque la fuente del registro llegó primero (commit `3bd2d91`,
el primer commit), y un único formato permite que los filtros y la fuente compuesta traten igual a las dos fuentes.
`FromExecutablePath` (commit `a1a5445`, "a desktop app known by its executable path") convierte una ruta real a
ese formato.

### `FromRegistryKey`

```csharp
string name;
if (isPackaged)
{
    // e.g. "MSTeams_8wekyb3d8bbwe" -> "MSTeams", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
    var withoutPublisher = key.Split('_')[0];
    name = withoutPublisher.Contains('.') ? withoutPublisher[(withoutPublisher.LastIndexOf('.') + 1)..] : withoutPublisher;
}
else
{
    // e.g. "C:#Program Files#Google#Chrome#Application#chrome.exe" -> "chrome"
    var file = key[(key.LastIndexOf('#') + 1)..];
    name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
}

return new MicUsage(key, string.IsNullOrWhiteSpace(name) ? key : name, isPackaged);
```

- Un **package family name** es `<Name>_<PublisherId>`; la parte del nombre puede llevar un prefijo del fabricante con puntos
  (`5319275A.WhatsAppDesktop`). El nombre amigable es la última parte separada por puntos antes del `_`.
- El nombre de una aplicación de escritorio es el nombre de archivo de su ejecutable sin `.exe`.
- Si eso da una cadena vacía, el nombre es la clave entera (nunca vacío).

## RegistryMicUsageSource

[`RegistryMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/RegistryMicUsageSource.cs). Contexto:
[Registro de Windows](../08-concepts/windows-registry.md).

```csharp
private const string MicrophoneKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
```

Bajo `HKEY_CURRENT_USER\...\ConsentStore\microphone`, Windows guarda una subclave por cada aplicación que pidió el
micrófono:

```
microphone\
├── MSTeams_8wekyb3d8bbwe\                         ← una aplicación empaquetada: subclave con el nombre de su package family
│     LastUsedTimeStart = 0x01db...  (QWORD)
│     LastUsedTimeStop  = 0           (QWORD)     ← 0 = en uso ahora mismo
└── NonPackaged\
      └── C:#Program Files#Google#Chrome#Application#chrome.exe\
            LastUsedTimeStart = ...
            LastUsedTimeStop  = ...
```

(Valores *ilustrativos*; las horas son números `FILETIME` de Windows: intervalos de 100 ns desde 1601.)

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new List<MicUsage>();
    try
    {
        using var root = Registry.CurrentUser.OpenSubKey(MicrophoneKey);
        if (root is null) return result;

        foreach (var name in root.GetSubKeyNames())
        {
            if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
            {
                using var nonPackaged = root.OpenSubKey(name);
                if (nonPackaged is null) continue;

                foreach (var appName in nonPackaged.GetSubKeyNames())
                {
                    using var app = nonPackaged.OpenSubKey(appName);
                    if (app is not null && IsInUse(app))
                    {
                        result.Add(MicUsage.FromRegistryKey(appName, isPackaged: false));
                    }
                }

                continue;
            }

            using var packaged = root.OpenSubKey(name);
            if (packaged is not null && IsInUse(packaged))
            {
                result.Add(MicUsage.FromRegistryKey(name, isPackaged: true));
            }
        }
    }
    catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
    {
        Log.Warning($"Could not read microphone usage from the registry: {ex.Message}");
    }

    return result;
}

internal static bool IsInUse(long? start, long? stop) => start is > 0 && stop is 0;
```

- Cada subclave salvo `NonPackaged` es una aplicación empaquetada; `NonPackaged` contiene una subclave por cada ejecutable de escritorio.
- **En uso** = empezó en algún momento (`LastUsedTimeStart > 0`) y no ha parado (`LastUsedTimeStop == 0`).
  Cuando la aplicación libera el micrófono, Windows escribe la hora de parada.
- `ToLong` acepta valores `long` (QWORD) o `int` (DWORD); cualquier otra cosa es "desconocido" → no está en uso.
- Cada `RegistryKey` se libera (`using`). El acceso de solo lectura a tu propia rama de usuario no necesita permisos, pero los errores
  se capturan y se registran igualmente.
- Esta fuente **nunca conoce el dispositivo**: `DeviceId` queda en null y `OutputDeviceIds` / `SoundingOutputDeviceIds` vacíos.

¿Por qué conservarla, si las sesiones son mejores? El comentario XML de `AudioSessionMicUsageSource` dice que las
"usage timestamps are not maintained on some builds" del registro; las dos fuentes se combinan para que cada una cubra los huecos de la otra.

## AudioSessionMicUsageSource

[`AudioSessionMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/AudioSessionMicUsageSource.cs). Contexto:
[Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md).

> Finds applications capturing from any active microphone by enumerating WASAPI audio sessions (the same
> information the Windows volume mixer uses). Works on every Windows 10/11 build and for every kind of app (Store,
> desktop, browsers), unlike the privacy registry, whose usage timestamps are not maintained on some builds. When
> `readOutputs` says so, the same sessions on the outputs tell where each of those apps plays the other
> participants (`MicUsage.OutputDeviceIds`); otherwise the outputs are not read at all.
> — comentario XML de la clase

La clase tiene un constructor primario, `AudioSessionMicUsageSource(Func<bool>? readOutputs = null)`: "whether to read
the outputs (asked on every poll; `AudioOptions.FollowAppOutput`). Default: never." (si leer las salidas, preguntado en
cada sondeo; por defecto, nunca). `RunCommand` pasa una lambda que solo es true con `Audio.FollowAppOutput` y
`Audio.CaptureSystemAudio` activados y sin `Audio.SystemDevice`.

### Estado

| Campo | Significado |
|---|---|
| `readOutputs` (parámetro del constructor) | Se pregunta en cada sondeo si leer también las salidas; null = nunca. |
| `SoundPeak` (constante, `0.001f`) | Un pico de sesión por encima de este valor es sonido, no silencio (el medidor va de 0 a 1). |
| `_ownProcessId` | `Environment.ProcessId`: las propias sesiones de captura de Earshot (¡mientras graba!) no deben contar. |
| `_lastErrorLog` | Para `LogThrottled`: como mucho una advertencia cada 10 minutos, ya que esto se ejecuta cada 2 segundos. |

### `GetActive()` y `CollectActiveSessions`

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new Dictionary<int, MicUsage>();
    try
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (device)
            {
                CollectActiveSessions(device, result);
            }
        }

        if (result.Count > 0 && readOutputs?.Invoke() == true)
        {
            var playing = new List<PlayingSession>();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    CollectPlayingSessions(device, playing);
                }
            }

            return WithOutputs(result, playing, Describe);
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not enumerate microphone sessions: {ex.Message}");
    }

    return result.Values.ToList();
}
```

Se recorre cada **endpoint de captura activo** (cada micrófono conectado), no solo el predeterminado: una aplicación
de reuniones puede usar los auriculares mientras el predeterminado es el micrófono del portátil. El resultado se indexa por **id de proceso**, así que un
proceso con sesiones en dos micrófonos se informa una sola vez (con el primer dispositivo visto).

Solo cuando alguna aplicación captura el micrófono **y** `readOutputs` devuelve true (`Audio.FollowAppOutput` activado) se
recorren también los **endpoints de render** (salidas): quién suena dónde, y quién está sonando ahí (consulta
[`WithOutputs`](#withoutputs-y-collectplayingsessions-dónde-suena-la-aplicación) más abajo). Sin nadie en el micrófono no hay
reunión, y con la opción desactivada (lo predeterminado) nadie necesita las salidas: ni se leen, y `OutputDeviceIds` queda
vacío.

```csharp
private void CollectActiveSessions(MMDevice device, Dictionary<int, MicUsage> result)
{
    try
    {
        var manager = device.AudioSessionManager;
        manager.RefreshSessions();
        var sessions = manager.Sessions;
        for (var i = 0; i < sessions.Count; i++)
        {
            using var session = sessions[i];
            if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession)
            {
                continue;
            }

            var processId = (int)session.GetProcessID;
            if (processId == 0 || processId == _ownProcessId || result.ContainsKey(processId))
            {
                continue;
            }

            if (Describe(processId) is { } usage)
            {
                result[processId] = usage with { DeviceId = device.ID };
            }
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not read sessions of '{device.FriendlyName}': {ex.Message}");
    }
}
```

Línea por línea:

- `device.AudioSessionManager` es el wrapper de NAudio sobre `IAudioSessionManager2`, activado en ese endpoint.
  `RefreshSessions()` pide a Windows un `IAudioSessionEnumerator` nuevo.
- Una sesión tiene un estado: **Inactive** (la aplicación abrió un flujo pero no está capturando), **Active** (capturando ahora)
  o **Expired**. Solo cuenta *Active*. Eso es lo que hace precisa a esta fuente: una aplicación que simplemente tiene el
  micrófono configurado no lo está "usando".
- `IsSystemSoundsSession`: la sesión especial de los sonidos del sistema de Windows, nunca una reunión.
- `GetProcessID` (`IAudioSessionControl2::GetProcessId`): qué proceso es dueño de la sesión. 0 significa una sesión no
  ligada a un proceso. Nuestro propio proceso se omite.
- `Describe(processId)` convierte un id de proceso en un `MicUsage`, y después `with { DeviceId = device.ID }` registra
  **qué micrófono**: la información que permite al grabador grabar el micrófono de la aplicación de reuniones (commit
  `73aeb10`, "WASAPI detection now reports which microphone the app captures from").
- Cada objeto de sesión se libera (`using var session`): cada uno envuelve interfaces COM.

### `WithOutputs` y `CollectPlayingSessions`: dónde suena la aplicación

`CollectPlayingSessions(device, playing)` lee las sesiones de una salida exactamente como `CollectActiveSessions` lee las
de un micrófono (activas, no la sesión de sonidos del sistema, no el proceso 0, no el propio Earshot), pero solo reúne un
`PlayingSession(ProcessId, DeviceId, Sounding)`: "este proceso tiene un stream abierto en esta salida ahora mismo, aunque esté
en silencio, y está (o no) sonando ahí". `Sounding` sale de `IsSounding(session)`: el medidor de pico de la sesión
(`AudioMeterInformation.MasterPeakValue`, el que muestra el mezclador de volumen) por encima de `SoundPeak` (0.001); una
`COMException` al leerlo cuenta como silencio. Después una función pura los asigna a las aplicaciones que capturan:

```csharp
internal readonly record struct PlayingSession(int ProcessId, string DeviceId, bool Sounding);

internal static IReadOnlyList<MicUsage> WithOutputs(
    IReadOnlyDictionary<int, MicUsage> capturing,
    IEnumerable<PlayingSession> playing,
    Func<int, MicUsage?> describe)
{
    var known = capturing.ToDictionary(pair => pair.Key, pair => (MicUsage?)pair.Value);
    var outputs = new Dictionary<string, (List<string> All, List<string> Sounding)>(StringComparer.OrdinalIgnoreCase);
    foreach (var (processId, deviceId, sounding) in playing)
    {
        if (!known.TryGetValue(processId, out var usage))
        {
            usage = describe(processId);
            known[processId] = usage;
        }

        if (usage is null || !capturing.Values.Any(app => string.Equals(app.Key, usage.Key, StringComparison.OrdinalIgnoreCase)))
        {
            continue;
        }

        if (!outputs.TryGetValue(usage.Key, out var devices))
        {
            devices = ([], []);
            outputs[usage.Key] = devices;
        }

        AddOnce(devices.All, deviceId);
        if (sounding)
        {
            AddOnce(devices.Sounding, deviceId);
        }
    }

    return capturing.Values
        .Select(app => outputs.TryGetValue(app.Key, out var devices)
            ? app with { OutputDeviceIds = devices.All, SoundingOutputDeviceIds = devices.Sounding }
            : app)
        .ToList();

    static void AddOnce(List<string> devices, string deviceId) { /* add unless already there, case ignored */ }
}
```

- El proceso que suena a menudo **no** es el que captura: el nuevo Teams captura y suena desde procesos WebView2
  distintos, Chrome suena desde su servicio de audio. Así que un proceso que suena pertenece a una aplicación que captura
  cuando `Describe` le da la misma `Key` (ruta del ejecutable o paquete), no el mismo id de proceso.
- `known` guarda las descripciones: un proceso que captura nunca se vuelve a describir, cualquier otro una vez por sondeo.
- Cada aplicación recibe sus salidas en el orden en que se vieron, sin duplicados (ids comparados sin distinguir mayúsculas),
  y, aparte, aquellas en las que está sonando: una salida cuenta como sonando cuando cualquiera de los procesos de la
  aplicación suena ahí. Cuál grabar lo decide el tracker ([`PickOutput`](#update-now-active-la-máquina-de-estados)).
- `internal static` con `describe` pasado como parámetro, para que la prueba use procesos y dispositivos falsos
  (`Outputs_are_matched_to_the_capturing_app_by_executable`): otro proceso de Teams que suena en los auriculares se asigna a
  Teams, un reproductor de música en los altavoces no, una aplicación que no suena en ninguna salida conserva la lista vacía, y
  solo los auriculares, donde suena un proceso de Teams, están en `SoundingOutputDeviceIds`.

### `Describe(processId)`: id de proceso → aplicación

```csharp
using var process = Process.GetProcessById(processId);

// Process.MainModule needs full access and fails for protected processes (games with
// anti-cheat, elevated apps); QueryFullProcessImageName only needs limited access.
var path = GetExecutablePath(processId) ?? process.ProcessName + ".exe";

// Apps built on WebView2 (new WhatsApp, new Teams, ...) capture audio from a shared
// msedgewebview2.exe process: report the app that owns it instead.
if (IsGenericHost(path) && FindOwnerApp(processId) is { } owner)
{
    path = owner;
}

return MicUsage.FromExecutablePath(path);
```

Aquí se resuelven dos problemas, cada uno con su propio commit:

1. **Leer la ruta de otro proceso.** `Process.MainModule.FileName` necesita `PROCESS_QUERY_INFORMATION` y
   `PROCESS_VM_READ`, que Windows deniega para procesos protegidos y elevados. Entonces un juego iniciado por Steam no tenía
   ruta, y la regla de ignorar `steam` (que coincide con la carpeta de instalación `Steam\steamapps\...`) no podía aplicarse.
   El commit `ce7aa76` pasó a `QueryFullProcessImageName`, que solo necesita `PROCESS_QUERY_LIMITED_INFORMATION`
   (`0x1000`). Si incluso eso falla, se usa `ProcessName + ".exe"` (un nombre de archivo suelto, sin carpeta).
2. **Hosts de WebView2.** Las aplicaciones construidas sobre Microsoft Edge WebView2 (el nuevo Teams, el nuevo WhatsApp) ejecutan su contenido web en
   procesos hijos llamados `msedgewebview2.exe`, y la sesión de audio pertenece a ese hijo. Las sesiones aparecían como
   "msedgewebview2" y la regla de ignorar `whatsapp` no podía coincidir. El commit `012a9de` sube por la cadena de padres hasta
   la aplicación dueña (`ms-teams.exe`, `WhatsApp.Root.exe`).

`ArgumentException` (el proceso terminó entretanto) e `InvalidOperationException` dan `null`: la sesión se
omite esta vez.

### `FindOwnerApp`, `GetParentProcessId`, `GetExecutablePath`: las llamadas Win32

```csharp
internal static string? FindOwnerApp(int processId)
{
    var current = processId;
    for (var depth = 0; depth < MaxParentDepth; depth++)
    {
        var parent = GetParentProcessId(current);
        if (parent is not { } parentId || parentId == 0 || parentId == current) return null;

        var path = GetExecutablePath(parentId);
        if (path is null) return null;

        if (!IsGenericHost(path)) return path;

        current = parentId;
    }

    return null;
}
```

Hasta `MaxParentDepth = 8` padres. Los procesos de WebView2 pueden estar anidados (un renderizador bajo un proceso de navegador bajo
la aplicación), así que el recorrido continúa mientras el padre siga siendo `msedgewebview2.exe`.

```csharp
internal static int? GetParentProcessId(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var info = new ProcessBasicInformation();
    var status = NtQueryInformationProcess(handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _);
    return status == 0 ? (int)info.InheritedFromUniqueProcessId : null;
}
```

- `OpenProcess(0x1000, ...)` devuelve un `SafeProcessHandle` (commit `a1a5445`: "process handles are SafeHandles"),
  que se cierra solo en `Dispose`, incluso si se produce una excepción.
- `NtQueryInformationProcess` con la clase `0` (`ProcessBasicInformation`) es la llamada de ntdll documentada pero interna
  que devuelve una estructura `PROCESS_BASIC_INFORMATION`. El struct privado `ProcessBasicInformation` reproduce
  su disposición: seis campos del tamaño de un puntero; el sexto, `InheritedFromUniqueProcessId`, es el id del padre. El estado `0`
  es `STATUS_SUCCESS`.
- El id del padre puede estar obsoleto: si el padre terminó, Windows puede haber reutilizado el id. Las comprobaciones `parentId == 0`
  y `parentId == current` detienen los bucles evidentes; el límite de profundidad detiene el resto.

```csharp
internal static string? GetExecutablePath(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var buffer = new char[MaxPathLength];
    var size = (uint)buffer.Length;
    return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
}
```

`MaxPathLength = 32768` caracteres: la ruta más larga que Windows puede dar (rutas largas incluidas). A la entrada, `size` es
la longitud del buffer; a la salida, el número de caracteres escritos. `WindowTitleSource` reutiliza este método.

Las declaraciones de P/Invoke (consulta [P/Invoke](../08-concepts/p-invoke.md)):

```csharp
[DllImport("ntdll.dll")]
private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, ref ProcessBasicInformation information, int length, out int returnLength);

[DllImport("kernel32.dll", SetLastError = true)]
private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);
```

| Miembro pequeño | Qué hace |
|---|---|
| `GenericHosts = ["msedgewebview2.exe"]` | Los ejecutables que alojan el audio de otras aplicaciones. |
| `IsGenericHost(path)` | Compara el nombre de archivo, sin distinguir mayúsculas. |
| `LogThrottled(message)` | Registra una advertencia solo si la última fue hace más de 10 minutos. |

## CompositeMicUsageSource

Al final de `AudioSessionMicUsageSource.cs`:

```csharp
public sealed class CompositeMicUsageSource(params IMicUsageSource[] sources) : IMicUsageSource
{
    public IReadOnlyList<MicUsage> GetActive() =>
        sources.SelectMany(source => source.GetActive())
            .GroupBy(usage => usage.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
}
```

La unión de varias fuentes: una aplicación que informan las dos cuenta una sola vez (mismo `AppName`, sin distinguir mayúsculas). **El orden
importa**: `RunCommand` pasa primero la fuente de sesiones, así que cuando las dos informan de `chrome`, la entrada que se conserva es la
**que tiene `DeviceId`** (y sus `OutputDeviceIds` / `SoundingOutputDeviceIds`). `GroupBy` mantiene el orden de primera aparición, así que las aplicaciones de la fuente de sesiones también van primero en
la lista, y el rastreador inicia una sesión para la **primera** aplicación relevante.

> ⚠️ **Cuidado.** Las dos fuentes no siempre nombran igual a una aplicación. El nuevo Teams es `MSTeams` en el
> registro (su package family) pero `ms-teams` en la fuente de sesiones (su ejecutable). Entonces las dos entradas sobreviven
> a la unión. No hace daño en el caso normal (aparecen y desaparecen juntas), y la entrada de la fuente de sesiones
> va primero.

## MicActivityTracker

[`MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs): el cerebro de la
detección. El comentario XML lo dice bien: *"Turns periodic microphone-usage snapshots into session start/end
events, applying the ignore/only filters and a grace period so short mic drops (mute, device switch) do not split
a meeting in two, and an optional start delay so a mic test does not start one. Pure logic: no I/O, easy to
test."* Recibe la hora como parámetro (`now`), nunca lee un reloj: por eso sus pruebas unitarias pueden reproducir
escenarios enteros de minutos en microsegundos.

### MicActivityEvent

```csharp
public enum MicActivityEvent
{
    None,
    Started,
    Ended,

    /// <summary>The app that started the session let go of the mic while another one holds it: a new meeting.</summary>
    Switched,
}
```

### Estado

| Campo / propiedad | Significado |
|---|---|
| `_ignored`, `_only` | Patrones sin espacios en los extremos y no vacíos de `IgnoredApps` / `OnlyApps`. |
| `_grace` | `GraceSeconds`: cuánto debe durar una liberación para terminar la sesión. |
| `_start` | `StartSeconds`: cuánto tiempo debe una aplicación tener el micrófono antes de que empiece una sesión. |
| `_ownExecutable` | La ruta del propio ejecutable de Earshot (`Environment.ProcessPath`), nunca relevante. |
| `_firstSeen` | Cuándo se vio por primera vez una aplicación relevante sin ninguna sesión activa (para el retraso de inicio). |
| `_lastSeen` | La última vez que se vio **cualquier** aplicación relevante (para el final). |
| `_currentLastSeen` | La última vez que se vio **la aplicación de la sesión** (para el cambio). |
| `IsActive` | Hay una sesión en curso. |
| `CurrentApp` | El `AppName` de la aplicación que inició la sesión. |
| `CurrentUsage` | El último `MicUsage` de esa aplicación (el muestreador de títulos lee sus ventanas). |
| `CurrentDeviceId` | El micrófono que usa esa aplicación, siempre actualizado. |
| `CurrentOutputDeviceId` | La salida en la que esa aplicación reproduce a los demás participantes, siempre actualizada (`PickOutput`); se conserva la última mientras la aplicación no suena en ninguna. Siempre null con `Audio.FollowAppOutput` desactivado, ya que las salidas no se leen. |
| `OutputSettle` (estático, 5 s) | Cuánto tiempo debe sonar la aplicación solo en otra de las salidas en las que reproduce antes de que la grabación se mueva ahí: una notificación en los altavoces en un momento tranquilo de la llamada no la mueve. |
| `_outputCandidate`, `_outputCandidateSince` | La otra salida en la que suena la aplicación, y desde cuándo (para `OutputSettle`). Se reinician cuando una sesión empieza, cambia o termina. |
| `ReleasedAt` | Cuándo se usó el micrófono por última vez, definido solo con `Ended` (null en otro caso): el motor termina la reunión ahí con `Trigger.CutAfterRelease` activado. |

`Configure(...)` sustituye los filtros, la gracia y el retraso de inicio. El motor lo llama cuando el archivo de configuración
cambió (`LiveConfig` sustituye la sección `Trigger`; el bucle lo detecta con `ReferenceEquals(trigger, _options.Trigger)`).
El estado se conserva, así que un nuevo retraso de inicio se aplica a la **siguiente** sesión (prueba
`A_start_delay_set_while_running_applies_to_the_next_session`).

### `IsRelevant(usage)`: los filtros

```csharp
public bool IsRelevant(MicUsage usage)
{
    if (_ownExecutable is not null && usage.ExecutablePath is { } path &&
        string.Equals(path, _ownExecutable, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    if (_ignored.Any(ignored => Matches(usage, ignored)))
    {
        return false;
    }

    return _only.Count == 0 || _only.Any(only => Matches(usage, only));
}
```

Tres reglas, en orden: nunca el propio Earshot; nunca una aplicación ignorada; y si `OnlyApps` está definida, solo esas.
(Earshot queda excluido por triplicado: por id de proceso en la fuente de sesiones, por ejecutable aquí, y por la entrada
`"earshot"` por defecto de `IgnoredApps`.)

### `Matches` y la coincidencia al inicio de palabra

```csharp
public static bool Matches(MicUsage usage, string pattern) =>
    ContainsWord(usage.AppName, pattern) || ContainsWord(usage.Key, pattern) || AppNames.AreSameApp(usage.AppName, pattern);

internal static bool ContainsWord(string text, string pattern)
{
    for (var i = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(pattern, i + 1, StringComparison.OrdinalIgnoreCase))
    {
        if (IsWordStart(text, i)) return true;
    }

    return false;
}

/// <summary>Start of the text, after a separator or digit/letter change, or a camel-case hump ("MS|Teams", "Whats|App").</summary>
private static bool IsWordStart(string text, int index)
{
    if (index == 0) return true;

    var previous = text[index - 1];
    var current = text[index];
    if (!char.IsLetterOrDigit(previous) || !char.IsLetterOrDigit(current) || char.IsDigit(previous) != char.IsDigit(current))
    {
        return true;
    }

    return char.IsUpper(current) &&
           (char.IsLower(previous) || (index + 1 < text.Length && char.IsLower(text[index + 1])));
}
```

Un patrón coincide con el nombre de la aplicación **o con la clave** (la ruta completa para las aplicaciones de escritorio), pero solo **al inicio de una
palabra**. Se prueban todas las apariciones, no solo la primera. Una posición es inicio de palabra cuando:

1. es el inicio del texto; o
2. el carácter anterior es un separador (`\`, `#`, `-`, `_`, `.`, espacio...); o
3. la clase del carácter cambia entre dígito y letra (`left4|dead2`); o
4. es una joroba de camel case: una letra mayúscula después de una minúscula (`Whats|App`, `Sound|Recorder`), o una
   letra mayúscula que empieza una palabra con mayúscula inicial después de otras mayúsculas (`MS|Teams`: a la `T` le sigue la `e`
   minúscula).

Cualquier nombre de una aplicación conocida coincide también con los demás (`AppNames.AreSameApp`). Windows informa del
nuevo Teams dos veces, por su proceso (`ms-teams`) y por su paquete (`MSTeams`): ignorar solo uno seguiría grabando el otro.

| Texto | Patrón | ¿Coincide? | Por qué |
|---|---|---|---|
| `MSTeams` | `teams` | sí | la `T` empieza "Teams" (el siguiente carácter, `e`, es minúscula) |
| `MSTeams` | `steam` | **no** | la `S` va después de la `M`, las dos mayúsculas, y la siguiente `T` es mayúscula: no es inicio de palabra |
| `ms-teams` | `teams` | sí | después de `-` |
| `steamwebhelper` | `steam` | sí | inicio del texto |
| `left4dead2` | `dead` | sí | dígito → letra |
| `Discord` | `cord` | no | la `c` va después de la `s`, las dos minúsculas |
| `zoom` | `ZOOM` | sí | sin distinguir mayúsculas |

El porqué, del commit `e4925b2` (02/12/2026): *"IgnoredApps/OnlyApps entries matched anywhere in the app name or
path, so the "steam" entry the README recommends also matched "WindowsApps\MSTeams_...\ms-teams.exe" and new Teams
was never recorded."* La tabla de solución de problemas del README sigue recomendando `steam` para ignorar los juegos de Steam; ahora
cubre `E:\Steam\steamapps\...\left4dead2.exe` y `steamwebhelper.exe` pero no Teams (prueba
`Steam_in_the_ignore_list_does_not_hide_teams`).

### `Update(now, active)`: la máquina de estados

```csharp
public MicActivityEvent Update(DateTimeOffset now, IReadOnlyList<MicUsage> active)
{
    var relevant = active.Where(IsRelevant).ToList();

    if (relevant.Count > 0)
    {
        _lastSeen = now;
        if (!IsActive)
        {
            _firstSeen ??= now;
            if (now - _firstSeen < _start)
            {
                return MicActivityEvent.None;
            }

            _firstSeen = null;
            IsActive = true;
            Follow(relevant, now);
            return MicActivityEvent.Started;
        }
```

**Inicio.** Alguna aplicación relevante tiene el micrófono y no hay ninguna sesión activa: recuerda cuándo empezó esto (`_firstSeen ??=`
conserva la primera vez). Hasta que pasen `StartSeconds`, no ocurre nada. Después la sesión pasa a estar activa y
sigue a la **primera** aplicación relevante. Con `StartSeconds = 0` (por defecto), la primera instantánea la inicia.

```csharp
        if (relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } current)
        {
            _currentLastSeen = now;
            CurrentUsage = current[0];

            // The app may move to another microphone mid-meeting (chosen in its settings, headset connected).
            if (current.Select(u => u.DeviceId).FirstOrDefault(id => id is not null) is { } deviceId)
            {
                CurrentDeviceId = deviceId;
            }

            // And to another output (speakers to headset).
            CurrentOutputDeviceId = PickOutput(current, CurrentOutputDeviceId, now);

            return MicActivityEvent.None;
        }
```

**En curso.** La aplicación de la sesión sigue ahí: actualiza su hora de última vez vista y su `MicUsage`, y **actualiza su
micrófono** si una fuente lo conoce. Una fuente que no lo conoce (el registro) deja el último dispositivo conocido
(prueba `Follows_the_triggering_app_to_another_microphone`). Lo mismo con su **salida**, mediante `PickOutput` (más abajo;
prueba `Follows_the_triggering_app_to_another_output`). El motor compara después `CurrentDeviceId` y
`CurrentOutputDeviceId` (mediante `AppOutput`, null salvo que `Audio.FollowAppOutput` esté activado) con los dispositivos
que se están grabando y llama a `FollowDevices` (seguimiento del micrófono: commit `0d850aa`).

```csharp
        // Only other apps hold the mic. Within the grace period it may still be a mic drop of the
        // current app; after it, the user left that meeting and joined another one.
        if (_currentLastSeen is { } currentLastSeen && now - currentLastSeen >= _grace)
        {
            Follow(relevant, now);
            return MicActivityEvent.Switched;
        }

        return MicActivityEvent.None;
    }
```

**Cambio.** Otras aplicaciones relevantes tienen el micrófono, pero no la aplicación de la sesión. Si eso ha durado
`GraceSeconds`, el usuario ha salido de la primera reunión y está en otra: `Switched`. El motor termina la primera
sesión e inicia una nueva para la nueva aplicación (commit `e4925b2`: *"instead of appending the second meeting to the
first transcript"*).

```csharp
    _firstSeen = null; // released before the start delay: a mic test, not a meeting
    if (IsActive && _lastSeen is { } lastSeen && now - lastSeen >= _grace)
    {
        IsActive = false;
        CurrentApp = null;
        CurrentUsage = null;
        CurrentDeviceId = null;
        CurrentOutputDeviceId = null;
        _outputCandidate = null;
        _lastSeen = null;
        _currentLastSeen = null;
        return MicActivityEvent.Ended;
    }

    return MicActivityEvent.None;
}
```

**Final.** Ninguna aplicación relevante tiene el micrófono. Un retraso de inicio pendiente se cancela (una prueba de micrófono de 3 s con
`StartSeconds = 6` nunca inicia nada; prueba `A_mic_test_shorter_than_the_start_delay_never_starts_a_session`).
Si hay una sesión activa y el micrófono lleva libre `GraceSeconds`, la sesión termina y todo se
reinicia.

```csharp
private void Follow(IReadOnlyList<MicUsage> relevant, DateTimeOffset now)
{
    CurrentApp = relevant[0].AppName;
    CurrentUsage = relevant[0];
    CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
    _outputCandidate = null;
    CurrentOutputDeviceId = PickOutput(relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList(), current: null, now);
    _currentLastSeen = now;
}
```

> ⚠️ **Cuidado.** `Follow` toma el primer `DeviceId` conocido entre **todas** las aplicaciones relevantes, no solo el de `relevant[0]`.
> Si la primera aplicación viene del registro (sin dispositivo) y una segunda aplicación relevante tiene dispositivo, la sesión
> grabaría el micrófono de la segunda aplicación. En la práctica la fuente de sesiones va primero (consulta
> [CompositeMicUsageSource](#compositemicusagesource)), así que `relevant[0]` suele tener su propio dispositivo. La salida,
> en cambio, se toma solo de las entradas de la aplicación de la sesión (prueba `Remembers_the_output_of_the_triggering_app`:
> la reunión recibe la salida de Chrome, no la de una herramienta de dictado ignorada, y la pierde cuando termina).

```csharp
private string? PickOutput(IReadOnlyList<MicUsage> app, string? current, DateTimeOffset now)
{
    var outputs = Distinct(app.SelectMany(u => u.OutputDeviceIds));
    var sounding = Distinct(app.SelectMany(u => u.SoundingOutputDeviceIds));
    if (current is null || !outputs.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        // The first choice, or the app left the output being recorded (the user picked another one in it).
        _outputCandidate = null;
        return outputs.Count switch
        {
            0 => current,
            1 => outputs[0],
            _ => sounding.FirstOrDefault() ?? current,
        };
    }

    if (sounding.Count == 0 || sounding.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        _outputCandidate = null;
        return current;
    }

    // Plays on the current output too, but sounds only on another one: move only if that lasts.
    var candidate = sounding[0];
    if (!string.Equals(candidate, _outputCandidate, StringComparison.OrdinalIgnoreCase))
    {
        _outputCandidate = candidate;
        _outputCandidateSince = now;
        return current;
    }

    if (now - _outputCandidateSince < OutputSettle)
    {
        return current;
    }

    _outputCandidate = null;
    return candidate;

    static List<string> Distinct(IEnumerable<string> ids) => ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
```

¿En qué salida suena la reunión? Una aplicación puede tener streams abiertos en dos salidas a la vez (un tono de llamada o
notificaciones en los altavoces, la llamada en los auriculares), así que tener un stream no basta; lo decide estar sonando
(`SoundingOutputDeviceIds`):

| Situación | Elección |
|---|---|
| Todavía no hay salida actual, o la aplicación **ya no reproduce** en la actual (el usuario eligió otra salida en ella) | Una salida: esa, de inmediato. Varias: la primera en la que suena, si no la actual (al empezar null: mientras tanto se graba la predeterminada de Windows, prueba `Playing_on_two_outputs_the_one_with_sound_is_chosen`). Ninguna: la actual. Prueba `Leaving_the_recorded_output_moves_at_once`. |
| La aplicación sigue reproduciendo en la salida actual y suena también ahí, o no suena en ninguna | La actual. |
| La aplicación sigue reproduciendo en la salida actual pero suena **solo en otra** | Se conserva hasta que esa misma otra salida haya sonado sola durante `OutputSettle` (5 s) seguidos; entonces la grabación se mueve ahí. Un sonido corto (una notificación en un momento tranquilo de la llamada) no la mueve (prueba `A_short_sound_on_another_output_does_not_move_the_recording`). |
| La aplicación no suena en ninguna salida ahora mismo (nadie habla y cerró su stream) | La actual: lo más probable es que vuelva a ella. |

Con `Ended` vuelve a null. Todo esto solo ocurre con `Audio.FollowAppOutput` activado: si no, la fuente no lee las salidas,
todas las listas están vacías y `CurrentOutputDeviceId` se queda en null.

### La máquina de estados como diagrama

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Waiting: aplicación relevante vista (StartSeconds > 0)
    Idle --> Active: aplicación relevante vista (StartSeconds = 0) / Started
    Waiting --> Idle: ninguna aplicación relevante (prueba de micrófono)
    Waiting --> Active: mantenido ≥ StartSeconds / Started
    Active --> Active: aplicación de la sesión vista (actualiza el micrófono y la salida)
    Active --> OthersOnly: solo otras aplicaciones relevantes
    OthersOnly --> Active: la aplicación de la sesión vuelve antes de la gracia
    OthersOnly --> Active: aplicación de la sesión ausente ≥ gracia / Switched (nueva aplicación)
    Active --> Released: ninguna aplicación relevante
    OthersOnly --> Released: ninguna aplicación relevante
    Released --> Active: la aplicación de la sesión vuelve antes de la gracia
    Released --> OthersOnly: aparece otra aplicación antes de la gracia
    Released --> Idle: libre ≥ gracia / Ended
```

`Waiting`, `OthersOnly` y `Released` no se guardan como nombres; son combinaciones de los campos de arriba
(`_firstSeen` definido; `_currentLastSeen` antiguo; ninguna aplicación relevante en la instantánea).

### Una línea de tiempo

Con los valores por defecto (`PollSeconds = 2`, `StartSeconds = 0`, `GraceSeconds = 20`), tiempos *ilustrativos*:

| t (s) | Instantánea (relevantes) | Evento | Por qué |
|---|---|---|---|
| 0 | — | None | en reposo |
| 2 | chrome | **Started** (aplicación chrome) | primera aplicación relevante |
| 4–60 | chrome | None | en curso |
| 62 | chrome, MSTeams | None | la previa de Teams abre el micrófono; la aplicación de la sesión sigue ahí |
| 64 | MSTeams | None | chrome se fue, pero hace solo 2 s |
| 66–80 | MSTeams | None | chrome se vio por última vez en 62, hace menos de 20 s |
| 82 | MSTeams | **Switched** (aplicación MSTeams) | chrome lleva fuera 82 − 62 = 20 s mientras Teams tiene el micrófono |
| 84–300 | MSTeams | None | |
| 302–318 | — | None | liberado, esperando la gracia |
| 320 | — | **Ended** | libre durante 320 − 300 = 20 s |

Este es el escenario de la prueba `Leaving_one_meeting_and_joining_another_starts_a_new_session`.

### Cómo reacciona el motor

El bucle del motor ([`RecordingEngine.MicActivityLoopAsync`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
explicado en [Pipeline](core-pipeline.md)):

```csharp
var change = tracker.Update(now, _micSource.GetActive());
if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
{
    _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
}

switch (change)
{
    case MicActivityEvent.Started:
        Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.Ended:
        Log.Info("Microphone released. Ending session.");
        EndSession(discardIfShort: true);
        break;
    case MicActivityEvent.Switched:
        Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
        EndSession(discardIfShort: true);
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
        // A previous start failed (e.g. device busy): try again.
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None:
        FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
        break;
}

SampleTitle(now, tracker.CurrentUsage);
```

Puntos que vale la pena notar:

- El rastreador dice "hay una reunión activa"; el **motor** decide si graba. Un inicio puede rechazarse (en pausa,
  el usuario descartó esta reunión, el dispositivo falló). El caso `None when tracker.IsActive && _current is null`
  reintenta cada 30 s. Ese mismo caso es el que inicia una nueva sesión justo después de una suspensión: el motor terminó la
  reunión al suspenderse, pero el rastreador sigue viendo la aplicación con el micrófono.
- Una sesión que terminó con menos de `MinSessionSeconds` (60 s) y sin capturas de pantalla se borra (`discardIfShort`).
- El micrófono y la salida solo se siguen cuando no pasó nada más en esa consulta (`FollowDevices` no hace nada sin
  grabador, e ignora un dispositivo desconocido o que no cambió).
- `AppOutput(tracker)` es `tracker.CurrentOutputDeviceId` solo con `Audio.FollowAppOutput` activado (leído en cada
  sondeo), si no null: entonces la salida nunca se sigue y el grabador mantiene la predeterminada de Windows.

---

## MeetingTitle

[`MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs): estática, `partial` (por las
expresiones regulares generadas por el source generator). La introdujo el commit `1a876cd` (04/12/2026), *"Name each transcript after its
meeting when the app shows the meeting's name"*.

### Constantes y listas

| Miembro | Valor | Propósito |
|---|---|---|
| `MaxLength` | 80 | Un nombre más largo que esto se corta. |
| `MaxSlugLength` | 50 | El slug más largo para los nombres de archivo. |
| `Browsers` | chrome, msedge, firefox, brave, opera, vivaldi, arc, iexplore | Nombres de aplicación que son navegadores: sus ventanas muestran el título de la **pestaña activa**. |
| `Generic` | "Microsoft Teams", "Teams", "Chat", "Activity", "Atividade", "Calendar", "Calendário", ... "New tab", "Nova guia", "Untitled", "Sem título" | Nombres que son secciones o nombres de la aplicación, nunca una reunión (en inglés y en portugués). |
| `MeetingViews` | "Meeting compact view", "Compact meeting view" y dos formas en portugués | Etiquetas de una vista de reunión de Teams, seguidas del nombre de la reunión. |

Las expresiones regulares generadas (`[GeneratedRegex]` crea el código de comparación en tiempo de compilación, lo que es
más rápido y funciona con trimming):

| Regex | Patrón | Quita / detecta |
|---|---|---|
| `AppSuffix` | `\s+[\|\-–—]\s+(Microsoft\s?Teams\|Teams\|Google Chrome\|Microsoft\s?Edge\|...\|Webex)\s*$` | Un "` | Microsoft Teams`", "` - Google Chrome`" al final... |
| `MeetPrefix` | `^Meet\s*[-–—:]\s*` | El prefijo "`Meet - `" de Google Meet |
| `MeetCode` | `^[a-z]{3}-[a-z]{4}-[a-z]{3}$` | Un código de Meet como `abc-defg-hij` (no es un nombre) |
| `UnreadCount` | `^\(\d+\)\s*` | Un contador de no leídos "`(2) `" |
| `BrowserTabCount` | `\s+and\s+\d+\s+other\s+(tabs?\|pages?)\s*$` y la forma en portugués | El "` and 2 other pages`" de Edge |

### `FromWindowTitle(app, windowTitle)` paso a paso

```csharp
if (string.IsNullOrWhiteSpace(windowTitle)) return null;

var title = Normalize(windowTitle);
var isBrowser = Browsers.Any(b => string.Equals(app, b, StringComparison.OrdinalIgnoreCase));
if (isBrowser)
{
    var isMeeting = MeetPrefix().IsMatch(title) ||
                    title.Contains("Microsoft Teams", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("Zoom", StringComparison.OrdinalIgnoreCase);
    if (!isMeeting)
    {
        return null; // any other tab (mail, docs...) says nothing about the meeting
    }
}
```

1. **Normalizar**: quita los caracteres invisibles (espacios de ancho cero `U+200B`–`U+200F`, `U+2060`, el BOM `U+FEFF`) y
   convierte cualquier tipo de espacio en blanco en un espacio normal. El comentario lo explica: *"Edge writes "Microsoft​ Edge" with a
   zero-width space"*; sin esto, la regex del sufijo no coincidiría.
2. **Navegadores**: el título de la ventana de un navegador es el título de su **pestaña activa**. Mientras estás en una llamada de Meet puedes
   estar mirando el correo. Solo cuentan las pestañas que parecen una reunión: Google Meet ("Meet - ..."), Teams en la web,
   o Zoom en la web. "Inbox (3) - Gmail - Google Chrome" no da nada.

```csharp
// Strip "... | Microsoft Teams", "... - Google Chrome" and the like, possibly several.
for (var previous = ""; previous != title;)
{
    previous = title;
    title = AppSuffix().Replace(title, "").Trim();
    title = BrowserTabCount().Replace(title, "").Trim();
}

title = MeetPrefix().Replace(title, "").Trim();
title = UnreadCount().Replace(title, "").Trim();
```

3. **Quitar sufijos hasta que nada cambie**: "Kickoff do projeto | Microsoft Teams - Google Chrome" pierde
   "- Google Chrome" en la primera vuelta y "| Microsoft Teams" en la segunda. Después el prefijo de Meet y un contador
   de no leídos.

```csharp
// Teams joins parts with " | ". A section first ("Chat | Ana Silva", "Calendar | Calendar") is the main
// window showing a chat or a page, not a meeting; a meeting view first is followed by the meeting's name.
var parts = title.Split(" | ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
if (parts.Count > 1 && MeetingViews.Contains(parts[0]))
{
    parts.RemoveAt(0);
}

var part = parts.FirstOrDefault();
if (part is null || Generic.Contains(part) || MeetingViews.Contains(part) || MeetCode().IsMatch(part) || part.Length < 3)
{
    return null;
}

return part.Length <= MaxLength ? part : part[..MaxLength].TrimEnd();
```

4. **Solo cuenta la primera parte.** La ventana principal de Teams dice "Chat | Ana Silva | Microsoft Teams" cuando muestra un chat.
   La primera parte, "Chat", es genérica → null. **Por eso se rechazan los chats**: el nombre de la persona es la segunda
   parte, y la segunda parte nunca se mira. Una ventana de reunión dice "Sprint Review | Microsoft Teams" (primera parte
   = la reunión) o "Meeting compact view | Sprint Review | Microsoft Teams" (la etiqueta de la vista se omite).
5. Rechaza los nombres genéricos, las etiquetas de vista, los códigos de Meet y cualquier cosa de menos de 3 caracteres. Corta en 80 caracteres.

| Título de la ventana | Aplicación | Resultado |
|---|---|---|
| `Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `(2) Daily do time \| Microsoft Teams` | ms-teams | `Daily do time` |
| `Chat \| Ana Silva \| Microsoft Teams` | ms-teams | null (un chat) |
| `Calendar \| Calendar \| Microsoft Teams` | ms-teams | null (una página de la aplicación) |
| `Meeting compact view \| Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `Meet - Planejamento Q1 - Google Chrome` | chrome | `Planejamento Q1` |
| `Meet – abc-defg-hij - Google Chrome` | chrome | null (un código) |
| `Inbox (3) - Gmail - Google Chrome` | chrome | null (no es una pestaña de reunión) |
| `Meet - Revisão do contrato and 2 other pages - Microsoft​ Edge` | msedge | `Revisão do contrato` |
| `Zoom Meeting` | Zoom | null (genérico) |

(Todo sale de la prueba `Reads_the_meeting_name_from_a_window_title`.)

### `MostSeen(titles)` y `Slug(title)`

```csharp
public static string? MostSeen(IEnumerable<string> titles) =>
    titles.Select((t, i) => (t, i))
        .GroupBy(x => x.t, StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Min(x => x.i))
        .Select(g => g.First().t)
        .FirstOrDefault();
```

El nombre visto más veces, sin distinguir mayúsculas; en caso de empate, el visto **primero** (`Min(x => x.i)` es el índice de la
primera aparición del grupo). La grafía devuelta es la primera vista en ese grupo.

`Slug` convierte un nombre en un trozo seguro para un nombre de archivo: "Reunião de Alinhamento: Q1" → `reuniao-de-alinhamento-q1`.

```csharp
foreach (var c in title.Normalize(NormalizationForm.FormD))
{
    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

    if (char.IsAsciiLetterOrDigit(c))
    {
        builder.Append(char.ToLowerInvariant(c));
    }
    else if (builder.Length > 0 && builder[^1] != '-')
    {
        builder.Append('-');
    }
}

var slug = builder.ToString().Trim('-');
if (slug.Length > MaxSlugLength)
{
    slug = slug[..MaxSlugLength];
    var cut = slug.LastIndexOf('-');
    slug = (cut > 20 ? slug[..cut] : slug).Trim('-');
}
```

- `Normalize(FormD)` separa "ã" en "a" + una tilde combinable (una *marca sin espacio*, non-spacing mark), que después se descarta: los acentos
  desaparecen. (Más en [Normalización de texto y búsqueda](../08-concepts/text-normalization-and-search.md).)
- Solo se conservan las letras y los dígitos ASCII, en minúsculas; cualquier secuencia de otros caracteres se convierte en un único `-`.
- Más largo que 50: se corta en 50, y después se retrocede hasta el último `-` si eso conserva más de 20 caracteres, para no cortar una palabra
  por la mitad (prueba `Long_titles_are_cut_at_a_word`).

`FileNameTemplate.Render` llama a `Slug` para el token `{title}`, y quita el token con su separador cuando el
slug está vacío: `{time:HHmm}-{app}-{title}` da `1400-ms-teams-sprint-review` o solo `1400-ms-teams`.

## IMeetingTitleSource y WindowTitleSource

[`WindowTitleSource.cs`](../../../../src/Earshot.Core/Detection/WindowTitleSource.cs)

```csharp
public interface IMeetingTitleSource
{
    IReadOnlyList<string> WindowTitles(MicUsage app);
}
```

La interfaz permite que las pruebas proporcionen títulos falsos (`FakeTitles` en `MeetingTitleSamplerTests`).

```csharp
public IReadOnlyList<string> WindowTitles(MicUsage app)
{
    var titles = new List<string>();
    var paths = new Dictionary<uint, string?>();
    EnumWindows((window, _) =>
    {
        if (!IsWindowVisible(window)) return true;

        var length = GetWindowTextLength(window);
        if (length == 0) return true;

        GetWindowThreadProcessId(window, out var processId);
        if (!paths.TryGetValue(processId, out var path))
        {
            path = AudioSessionMicUsageSource.GetExecutablePath((int)processId);
            paths[processId] = path;
        }

        if (path is not null && Belongs(app, path))
        {
            var text = new StringBuilder(length + 1);
            if (GetWindowText(window, text, text.Capacity) > 0)
            {
                titles.Add(text.ToString());
            }
        }

        return true;
    }, IntPtr.Zero);
    return titles;
}
```

- `EnumWindows` llama a un callback una vez por cada **ventana de nivel superior** del escritorio. Devolver `true` significa "continúa".
  El callback es una lambda de C# convertida en un puntero a función nativa mientras dura la llamada
  ([P/Invoke](../08-concepts/p-invoke.md)).
- Las ventanas invisibles y las ventanas sin título se omiten.
- `GetWindowThreadProcessId` da el proceso de la ventana; la ruta de su ejecutable se busca una vez por proceso
  (caché `paths`), con la misma llamada de acceso limitado que la fuente de sesiones.
- `GetWindowText` con un buffer de `length + 1` (espacio para el null final).

```csharp
internal static bool Belongs(MicUsage app, string processPath) =>
    app.ExecutablePath is { } executable
        ? string.Equals(executable, processPath, StringComparison.OrdinalIgnoreCase)
        : string.Equals(Path.GetFileNameWithoutExtension(processPath), app.AppName, StringComparison.OrdinalIgnoreCase);
```

Una aplicación de escritorio es dueña de una ventana cuando las rutas son iguales. Una aplicación empaquetada (sin ruta) es dueña cuando el nombre del ejecutable
es igual al nombre de la aplicación (`MSTeams` ↔ `MSTeams.exe`).

> 💡 **Por qué el recorrido de WebView2 también importa aquí.** Para el nuevo Teams, la fuente de sesiones informa del **dueño**
> `ms-teams.exe`, no del hijo `msedgewebview2.exe` que captura. Las ventanas de la reunión pertenecen a `ms-teams.exe`, así que
> `Belongs` las encuentra.

## MeetingTitleSampler

[`Pipeline/MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs): `internal`,
lo crea una vez el motor con su `IMeetingTitleSource` (null cuando el motor no tiene ninguno, como en la mayoría de las pruebas).
Se extrajo del motor en el commit `75483ef` ("the meeting name read by a sampler").

```csharp
internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

private readonly List<string> _samples = [];
private DateTimeOffset _last = DateTimeOffset.MinValue;

public void Reset()
{
    _samples.Clear();
    _last = DateTimeOffset.MinValue;
}

public IReadOnlyList<string>? Read(DateTimeOffset now, MicUsage? app)
{
    if (source is null || app is null || now - _last < Interval) return null;

    _last = now;
    IReadOnlyList<string> windows;
    try
    {
        windows = source.WindowTitles(app);
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
    {
        return null;
    }

    return windows.Select(w => MeetingTitle.FromWindowTitle(app.AppName, w)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

public string? Add(IReadOnlyList<string> titles)
{
    _samples.AddRange(titles);
    return MeetingTitle.MostSeen(_samples);
}
```

- `Read` se limita a una vez cada 10 segundos, lee las ventanas de la aplicación, convierte cada título y se queda con los nombres
  no nulos, cada nombre una vez por lectura. Los errores de Win32 dan null ("no se pudo leer").
- `Add` acumula cada lectura de la reunión y devuelve el nombre visto más veces.
- `Reset` (que `StartSession` llama para cada reunión nueva) olvida la reunión anterior y hace que el siguiente `Read`
  ocurra de inmediato (prueba `A_new_meeting_reads_the_windows_again_at_once`).

¿Por qué "el visto más veces" y no "el último visto"? Los títulos de las ventanas cambian durante una reunión: se abre un chat encima, se
comparte una presentación, la ventana cambia de nombre. El comentario de la clase: *"keeps the name seen most often (window titles change: a chat
opens, a slide is shared)"*. El commit `1a876cd` se "tested for real with a window titled 'Revisão do contrato |
Microsoft Teams' holding the microphone (renamed to a chat midway)": la transcripción conservó el nombre de la reunión.

El `SampleTitle` del motor guarda el mejor nombre en `session.Title` (y guarda `session.json`) solo cuando cambia.

---

## ¿Y si...?

| Situación | Qué pasa | Dónde |
|---|---|---|
| Pruebas tu micrófono durante 3 s en los ajustes de Teams | Con `StartSeconds = 0`: empieza una sesión que dura < 60 s, así que se borra al final (`MinSessionSeconds`). Con `StartSeconds = 6`: no empieza nada. | `Update`, `RecordingEngine.Finish` |
| Silencias en una aplicación de reuniones que libera el micrófono al silenciar | La sesión sigue activa durante `GraceSeconds` (20 s). Si quitas el silencio dentro de ese tiempo, no cambia nada; si sigues en silencio más tiempo, la reunión termina (y empieza una nueva cuando quitas el silencio). | rama de final de `Update` |
| Una herramienta de dictado (Handy, Typeless) abre el micrófono | Se ignora por defecto (`IgnoredApps` contiene `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder`, `earshot`). | `IsRelevant` |
| Un juego de Steam con chat de voz | Se graba, salvo que añadas `steam` a `IgnoredApps` (el README lo recomienda); la fuente de sesiones lee la ruta con acceso limitado, así que incluso los juegos protegidos coinciden. | `Describe`, `Matches` |
| Dos aplicaciones tienen el micrófono cuando empieza una sesión | Gana la primera de la lista (primero las aplicaciones de la fuente de sesiones, después las que solo están en el registro). | `Follow` |
| Sales de una llamada de Meet en Chrome y entras en Teams | Después de `GraceSeconds` solo con Teams: `Switched`, dos transcripciones. | rama de cambio de `Update` |
| La aplicación de reuniones pasa a otro micrófono | `CurrentDeviceId` cambia → el motor llama a `SwitchMicrophone`. | `Update`, `FollowDevices` |
| La aplicación de reuniones cambia a otra salida (altavoces → auriculares) | Solo con `Audio.FollowAppOutput` activado: su sesión aparece en la nueva salida → `CurrentOutputDeviceId` cambia → el motor llama a `SwitchOutput`. Sonar en dos salidas (un tono de llamada, notificaciones) conserva la actual salvo que la aplicación suene solo en la otra durante `OutputSettle` (5 s); no sonar en ninguna conserva la última. Desactivado (lo predeterminado): las salidas no se leen y el grabador se queda en la salida predeterminada de Windows. | `WithOutputs`, `PickOutput`, `FollowDevices` |
| El proceso termina entre la enumeración de sesiones y `Describe` | `ArgumentException` → esa sesión se omite en esta consulta. | `Describe` |
| La ruta de un proceso no se puede leer ni siquiera con acceso limitado | El nombre recurre a `ProcessName + ".exe"`, sin carpeta: las reglas de ignorar basadas en la ruta (`steam` en la carpeta) no pueden coincidir. | `Describe` |
| El servicio de audio se está reiniciando (errores COM) | Se registra como mucho una vez cada 10 minutos; la instantánea está vacía en esa consulta (cuenta como "liberado"). | `LogThrottled` |
| La clave del registro no existe | Lista vacía. | `RegistryMicUsageSource.GetActive` |
| El propio Earshot graba | Sus sesiones se omiten (id de proceso propio, ejecutable propio, patrón `earshot`). | tres lugares |
| La reunión está en un navegador y cambias a la pestaña del correo | El título de la ventana es ahora el de la pestaña del correo: esa muestra no da nombre; el nombre visto más veces se mantiene. | `FromWindowTitle`, `MostSeen` |
| En pausa / reunión descartada | El rastreador sigue rastreando; el motor se niega a iniciar. Después de `Ended` o `Switched`, se limpia la marca de descarte. | bucle del motor |
| `IgnoredApps` cambió en `config.json` con el grabador en marcha | Se aplica en la siguiente consulta mediante `Configure`. `PollSeconds` y `Mode` necesitan un reinicio. | `MicActivityLoopAsync` |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Validación | Efecto | ¿En vivo? |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | `Continuous` se salta la detección por completo (graba en fragmentos). | Solo con reinicio |
| `Trigger.PollSeconds` | 2 | 1–60 | Cada cuánto se leen las fuentes (el periodo del `PeriodicTimer`). | Solo con reinicio |
| `Trigger.StartSeconds` | 0 | 0–600 | Retraso de inicio; los primeros segundos de una reunión no se graban. | Siguiente sesión |
| `Trigger.GraceSeconds` | 20 | 0–600 | Tiempo de liberación antes de `Ended`; ausencia de la aplicación de la sesión antes de `Switched`. | Siguiente consulta |
| `Trigger.CutAfterRelease` | false | — | `Ended` termina la reunión en `ReleasedAt` en lugar de ahora. | Siguiente consulta |
| `Trigger.MinSessionSeconds` | 60 | ≥ 0 | Las sesiones más cortas y sin capturas de pantalla se borran (motor). | Siguiente final de sesión |
| `Trigger.IgnoredApps` | `earshot, handy, typeless, SpeechUXWiz, WindowsSoundRecorder, VoiceRecorder` | — | Patrones de inicio de palabra sobre el nombre de la aplicación o la clave. | Siguiente consulta |
| `Trigger.OnlyApps` | vacío | — | Cuando está definida, solo estas aplicaciones inician sesiones. | Siguiente consulta |
| `Audio.MicDevice` | vacío | — | Cuando está definido, el grabador ignora el `DeviceId` detectado. | Siguiente reunión |
| `Audio.SystemDevice` | vacío | — | Cuando está definido, las salidas no se leen (`readOutputs` es false) y el grabador mantiene la salida fijada. | Siguiente reunión |
| `Audio.FollowAppOutput` | `false` | — | Activado: la fuente lee las salidas (`OutputDeviceIds`, `SoundingOutputDeviceIds`), el tracker elige una y el motor la graba y la sigue (`AppOutput`). Desactivado: nada de eso; se graba la salida predeterminada de Windows. También necesita `Audio.CaptureSystemAudio`. | Siguiente consulta |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | tokens | Dónde va el nombre de la reunión. | Siguiente transcripción |

> ⚠️ **Cuidado.** Los comentarios XML de `IgnoredApps` y `OnlyApps` en `EarshotOptions.cs` todavía dicen
> "substring match"; desde el commit `e4925b2` la coincidencia es al **inicio de una palabra**, como dice el README.

## Pruebas

| Clase / método de prueba | Archivo | Qué demuestra |
|---|---|---|
| `MicUsageTests.Derives_friendly_names` | [`Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs) | `MSTeams_8wekyb3d8bbwe` → MSTeams, `5319275A.WhatsAppDesktop_...` → WhatsAppDesktop, `...#chrome.exe` → chrome. |
| `MicUsageTests.Non_packaged_keys_map_to_executable_paths` | ídem | `#` ↔ `\`; las aplicaciones empaquetadas no tienen ruta. |
| `MicUsageTests.In_use_only_when_started_and_not_stopped` | ídem | La regla del registro `start > 0 && stop == 0`. |
| `MicUsageSourceTests.Composite_merges_sources_without_duplicates` | ídem | `chrome` de dos fuentes (rutas y mayúsculas distintas) cuenta una vez. |
| `MicUsageSourceTests.Describes_a_running_process_by_its_executable`, `Unknown_process_ids_are_skipped`, `Resolves_executable_path_with_limited_access` | ídem | `Describe` / `GetExecutablePath` sobre el propio proceso de la prueba y sobre un id inexistente. |
| `MicUsageSourceTests.Finds_the_parent_process`, `A_child_process_leads_back_to_its_parent` | ídem | `NtQueryInformationProcess` da el padre real de un hijo `cmd.exe`; `FindOwnerApp` devuelve la ruta del ejecutor de las pruebas. |
| `MicUsageSourceTests.Recognizes_generic_webview_hosts`, `A_desktop_app_is_known_by_its_executable_path` | ídem | `msedgewebview2.exe` es un host; `FromExecutablePath` es igual a `FromRegistryKey` con `#`. |
| `MicUsageSourceTests.Audio_session_enumeration_does_not_throw` | ídem | La enumeración WASAPI real funciona en la máquina (se admite una lista vacía). |
| `MicUsageSourceTests.Outputs_are_matched_to_the_capturing_app_by_executable` | ídem | `WithOutputs`: otro proceso de Teams que suena en los auriculares (y en un monitor) le da a Teams esas salidas, sin duplicados (sin distinguir mayúsculas), y solo los auriculares, donde suena, como `SoundingOutputDeviceIds`; la salida de un reproductor de música no va a nadie; Zoom, que no suena en ninguna, conserva la lista vacía; cada proceso se describe como mucho una vez. |
| `MicActivityTrackerTests` (20 pruebas) | ídem | Inicio/final con gracia; cortes breves; aplicaciones ignoradas; proceso propio; `OnlyApps`; dispositivo recordado y seguido; salida recordada y seguida (`Remembers_the_output_of_the_triggering_app`, `Follows_the_triggering_app_to_another_output`: la salida de otra aplicación, un tono de llamada en dos salidas y un momento sin sonar en ninguna no la mueven); sonando en dos salidas se elige la que tiene sonido, null hasta entonces (`Playing_on_two_outputs_the_one_with_sound_is_chosen`); un sonido corto en otra salida no la mueve, `OutputSettle` de sonido solo ahí sí (`A_short_sound_on_another_output_does_not_move_the_recording`); dejar la salida grabada la mueve de inmediato (`Leaving_the_recorded_output_moves_at_once`); gracia cero; retraso de inicio (y cambiado en vivo, y prueba de micrófono más corta que él); `steam` frente a Teams; tabla de inicio de palabra; cambio entre reuniones; un corte breve mientras otra aplicación tiene el micrófono no provoca un cambio. |
| `MeetingTitleTests` | ídem | La tabla de títulos de ventana de arriba; slugs (acentos, espacios, `???`, null); títulos largos cortados en una palabra; el visto más veces; `Belongs`. |
| `MeetingTitleSamplerTests` (4 pruebas) | [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs) | Límite de 10 segundos; null sin fuente/aplicación/ventanas legibles (un `Win32Exception(5)` = acceso denegado); el visto más veces se conserva hasta `Reset`; `Reset` vuelve a leer de inmediato. |
| `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts` | [`Pipeline/RecordingEngineLifecycleTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineLifecycleTests.cs) | `Switched` de principio a fin a través del motor. |
| `RecordingEngineMicrophoneTests` | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | El micrófono (y, con `Audio.FollowAppOutput` activado, la salida) detectados llegan al grabador, y un cambio de cualquiera de los dos se convierte en `SwitchMicrophone` / `SwitchOutput` en la misma sesión. Con la opción desactivada la salida se queda en null y nunca se cambia (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). |

## Autoevaluación

1. ¿Por qué Earshot prefiere las sesiones de audio al registro, y por qué sigue leyendo el registro?
   <details><summary>Respuesta</summary>Las sesiones funcionan en todos los builds de Windows 10/11 y para todo tipo de aplicación, y
   dicen qué micrófono usa la aplicación. Las marcas de tiempo del registro no se mantienen en algunos builds, pero
   es una segunda opinión: la fuente compuesta toma la unión.</details>
2. El nuevo Teams captura desde un proceso `msedgewebview2.exe`. ¿Cómo acaba Earshot con "ms-teams"?
   <details><summary>Respuesta</summary>`Describe` ve un host genérico y llama a `FindOwnerApp`, que sube por la
   cadena de padres con `NtQueryInformationProcess` (hasta 8 niveles) hasta un ejecutable que no sea
   `msedgewebview2.exe`.</details>
3. Con `IgnoredApps = ["steam"]`, ¿se ignora `C:\Program Files\WindowsApps\MSTeams_...\ms-teams.exe`? ¿Por qué?
   <details><summary>Respuesta</summary>No. En `MSTeams` la `S` de "steam" va después de una `M` mayúscula y le sigue
   una `T` mayúscula: no es inicio de palabra. En `ms-teams.exe`, "steam" no aparece. Solo coinciden los inicios de palabra.</details>
4. `GraceSeconds = 20`. Chrome inició la sesión y se vio por última vez en t = 100 s; a partir de ahí solo Teams tiene
   el micrófono. ¿Qué pasa en las consultas de t = 110 s y t = 120 s?
   <details><summary>Respuesta</summary>En 110 s: `None` (Chrome lleva fuera solo 10 s, puede ser un corte del micrófono). En 120 s:
   `Switched`: 120 − 100 = 20 s ≥ gracia; el motor termina la sesión de Chrome e inicia una nueva para Teams.</details>
5. ¿Por qué `MeetingTitle` mira solo la primera parte separada por `" | "` de un título de Teams?
   <details><summary>Respuesta</summary>Teams pone la página primero: una ventana de chat es "Chat | Ana Silva | Microsoft
   Teams". Mirar la primera parte rechaza el chat ("Chat" es genérico) sin tomar nunca el nombre de la persona
   como nombre de una reunión.</details>
6. En un navegador, ¿qué pestañas pueden dar nombre a una reunión?
   <details><summary>Respuesta</summary>Solo los títulos con el prefijo "Meet - " de Google Meet, o que contienen "Microsoft
   Teams" o "Zoom". Cualquier otra pestaña (correo, documentos) da null.</details>
7. ¿Por qué `MicActivityTracker` recibe `now` en lugar de leer `DateTimeOffset.Now`?
   <details><summary>Respuesta</summary>Para que sea lógica pura: las pruebas pasan la hora que quieren y reproducen minutos de
   escenario al instante, y el motor pasa la hora de su `TimeProvider` (que las pruebas también pueden falsear, p. ej. para
   simular una suspensión).</details>

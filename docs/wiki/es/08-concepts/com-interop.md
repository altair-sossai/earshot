# COM interop

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** COM es la forma de Windows, independiente del lenguaje, de que los programas expongan objetos a
> través de interfaces (tablas de punteros a funciones, con un contador gestionado por `AddRef`/`Release`); *COM
> interop* es cómo .NET envuelve esos objetos para que C# pueda llamarlos y, en el caso de Earshot, el camino por el
> que cada llamada a Core Audio llega a Windows.

## El problema que resuelve

Muchas funciones de Windows no son simples funciones de C sino **objetos**: el enumerador de dispositivos de audio,
un cliente de audio, un gestor de sesiones, los codificadores de Media Foundation. Se escribieron en C++ mucho antes
que .NET, y tienen que poder usarse igual desde C, C++, VB, lenguajes de scripting y .NET. COM (Component Object
Model, 1993) define un estándar **binario** para ello: cómo se disponen en memoria los métodos de un objeto, cómo se
crea, cómo se gestiona su tiempo de vida, cómo se informa de los errores. .NET necesita un puente para tratar esos
objetos como objetos .NET: ese puente es COM interop.

## Analogía

> 💡 **Analogía.** Un libro de biblioteca con una ficha de préstamo. Cada persona que se lleva el libro (una
> referencia al objeto) firma la ficha (`AddRef`); cada persona que lo devuelve tacha su línea (`Release`). Cuando la
> ficha está vacía, la biblioteca puede tirar el libro (el objeto se libera a sí mismo). Dónde se acaba la analogía:
> nadie comprueba que hayas devuelto el libro. Si olvidas un `Release`, el objeto (y el dispositivo o la memoria que
> tenga) vive hasta que termina el proceso; si lo llamas dos veces, el objeto puede destruirse mientras otra persona
> todavía lo está leyendo.

## Cómo funciona

### Lo esencial de COM

| Idea | Qué es | Ejemplo en Core Audio |
|---|---|---|
| **Interfaz** | Una tabla de punteros a funciones (una *vtable*) con un orden fijo; se identifica con un GUID, el **IID** | `IMMDeviceEnumerator` (IID `A95664D2-9614-4F35-A746-DE8DB63617E6`) |
| **IUnknown** | La base de toda interfaz: `QueryInterface` (pedir otra interfaz), `AddRef`, `Release` | — |
| **Clase** | Un objeto que se puede crear, identificado por un **CLSID** | `MMDeviceEnumerator` (CLSID `BCDE0395-E52F-467C-8E3D-C4579291692E`) |
| **Creación** | `CoCreateInstance(clsid, ..., iid)` devuelve un puntero a una interfaz; otros objetos se obtienen de métodos (`GetDefaultAudioEndpoint`, `Activate`) | — |
| **HRESULT** | Todo método devuelve un estado de 32 bits: 0 = `S_OK`, negativo = error (p. ej. `0x88890004` *AUDCLNT_E_DEVICE_INVALIDATED*, según la lista de Microsoft) | — |
| **Conteo de referencias** | El objeto vive mientras su contador está por encima de cero | cada `MMDevice`, sesión, enumerador |
| **Apartments** | Reglas de threads: un objeto STA tiene que llamarse desde el thread que lo creó; los objetos MTA, desde cualquier thread | NAudio documenta la trampa STA/MTA (más abajo) |
| **Callbacks** | Tú implementas una interfaz COM y se la das a Windows, que te llama (en sus propios threads) | `IMMNotificationClient` |

### Cómo envuelve .NET a COM

Existen dos generaciones:

1. **COM interop integrado** (interfaces `[ComImport]`, `new SomeCoclass()`): el runtime crea un **Runtime Callable
   Wrapper** (RCW) por cada objeto COM. El RCW llama a `Release` cuando el recolector de basura lo recoge (en un
   momento que no controlas) o cuando llamas a `Marshal.ReleaseComObject`. Depende de generación de código en tiempo
   de ejecución, algo que no les gusta ni al trimming ni a Native AOT.
2. **COM generado por código fuente** (.NET 8+): interfaces marcadas con `[GeneratedComInterface]` y una instancia de
   `StrategyBasedComWrappers`; el código de marshalling se genera en tiempo de compilación, así que funciona con
   trimming. Los wrappers pueden crearse como *instancias únicas* cuyo tiempo de vida controla quien llama
   (`Dispose`).

Earshot no declara interfaces COM por su cuenta: usa **NAudio 3.3.0**, que usa el segundo enfoque. Su clase
`ComActivation` está documentada como activadora de objetos "mediante `CoCreateInstance` en bruto" que los proyecta
"sobre wrappers `GeneratedComInterfaceAttribute` usando `StrategyBasedComWrappers`". Sus observaciones dan los
motivos:

> This is the modern replacement for the `new SomeComImportCoclass()` activation pattern. The legacy pattern produces
> a thread-affine RCW that fails with `InvalidComObjectException` when accessed across an apartment boundary [...]
> Returned objects own the underlying COM reference. Cast to `IDisposable` or use a `using` statement to release
> deterministically — the wrappers are produced with `CreateObjectFlags.UniqueInstance`, which means the caller is
> responsible for their lifetime.
> — NAudio.Wasapi 3.3.0, documentación XML de `ComActivation`

(En resumen: es el reemplazo moderno del patrón `new SomeComImportCoclass()`, cuyo RCW está atado a un thread y
falla al usarse desde otro apartment; los objetos devueltos son dueños de la referencia COM y quien llama tiene que
liberarlos con `Dispose` o `using`.)

Esa es la regla que Earshot sigue en todas partes: **haz `Dispose` de cada objeto Core Audio de NAudio en cuanto
termines con él.**

### Errores

Un HRESULT de error se convierte en .NET en una `COMException` (con `HResult` definido). El código de audio se
encuentra con ellas cuando un dispositivo desaparece a mitad de una llamada, cuando se reinicia el servicio de audio
o cuando una sesión se esfuma mientras se lee. Earshot captura `COMException` en cada frontera donde "esta vez no hay
respuesta" es aceptable.

### Callbacks y threads

Cuando Windows llama a un callback COM que registraste (una notificación de cambio de dispositivo), lo llama en
**su** thread, no en el tuyo. Tienes que volver rápido, no debes bloquearte en locks que el sistema de audio pueda
necesitar y no debes destruir el objeto que te está llamando. El patrón: copia la información, programa el trabajo en
otro sitio (`Task.Run`) y vuelve.

```mermaid
sequenceDiagram
    participant C as Código de Earshot
    participant N as Wrapper de NAudio
    participant W as Objeto COM de Windows
    C->>N: new MMDeviceEnumerator()
    N->>W: CoCreateInstance(CLSID, IID) → puntero (refcount 1)
    C->>N: GetDefaultAudioEndpoint(...)
    N->>W: llamada por la vtable → IMMDevice* (refcount 1)
    N-->>C: MMDevice (dueño de esa referencia)
    C->>N: enumerator.Dispose()
    N->>W: Release() sobre el enumerador
    Note over C,W: el MMDevice sigue siendo válido: tiene su propia referencia
    C->>N: device.Dispose()
    N->>W: Release() sobre el dispositivo → liberado
```

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Crea y libera un `MMDeviceEnumerator` por llamada; hace `Dispose` de cada `MMDevice` que no devuelve. Commit `0ef35d3`: "buscar un dispositivo libera su MMDeviceEnumerator en el acto en lugar de dejárselo al finalizador (cada inicio de captura y cada cambio de dispositivo creaba uno)". El comentario: "Disposed here: a device it returns holds a COM reference of its own." |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | Demuestra ese punto: después de que el enumerador ya no existe y de un `GC.Collect()` forzado, el dispositivo sigue funcionando (`CreateAudioClient().MixFormat`). |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | `using` sobre el enumerador, cada dispositivo y cada sesión (`using var session = sessions[i]`); captura `COMException` y la registra en el log como mucho una vez cada 10 minutos. |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Registra un notification client (un callback COM) con `useSynchronizationContext: false`; su manejador solo lee el estado y entrega el cambio a `Task.Run`. Captura `COMException` al registrarse y al detener una captura. |
| [`CaptureTrack`](../03-modules/core-audio.md#capturetrack-anidada-en-dualtrackrecorder) | **No** libera el `MMDevice` del que captura: "la captura sigue usando el cliente de audio del dispositivo". |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | `MediaFoundationApi.Startup()` y luego `MediaFoundationEncoder.EncodeToMp3`: Media Foundation también es COM. |
| `RecordingViewModel` (App) | Captura `COMException` al listar los micrófonos, para que la página de ajustes se abra aunque el servicio de audio esté caído. |

Earshot también llama a **funciones** Win32 normales (no COM), como `OpenProcess`, `QueryFullProcessImageName` o
`EnumWindows`, a través de [P/Invoke](p-invoke.md), que es un mecanismo distinto.

## 🧪 Pruébalo

Es fácil tocar objetos COM desde PowerShell, que los envuelve automáticamente. Esto usa el objeto COM del Shell de
Windows (tiene un ProgID, así que `New-Object -ComObject` puede crearlo) y lo libera de forma explícita:

```powershell
$shell = New-Object -ComObject Shell.Application
[System.Runtime.InteropServices.Marshal]::IsComObject($shell)     # True: an RCW
$shell.Windows().Count                                            # open Explorer windows, via COM calls
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) # remaining reference count: 0
```

Para ver una `COMException` de Core Audio, usa el programa de endpoints de
[Endpoints y sesiones de audio](audio-endpoints-and-sessions.md#-pruébalo) y pide un id de dispositivo que no existe:
`enumerator.GetDevice("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}")`. Espera una excepción con el
HRESULT del error en lugar de un resultado null. (`AudioDevices.Find` nunca llama a `GetDevice`: enumera los
dispositivos activos y compara ids y nombres, lo que además permite al usuario escribir solo parte de un nombre.)

## Para profundizar

- 📚 [Component Object Model (COM)](https://learn.microsoft.com/windows/win32/com/component-object-model--com--portal) (Microsoft Learn)
- 📚 [COM interop en .NET](https://learn.microsoft.com/dotnet/standard/native-interop/cominterop) y [generación de código fuente para COM](https://learn.microsoft.com/dotnet/standard/native-interop/comwrappers-source-generation)
- 📚 [Runtime Callable Wrapper](https://learn.microsoft.com/dotnet/standard/native-interop/runtime-callable-wrapper)
- 📚 [MMDevice API](https://learn.microsoft.com/windows/win32/coreaudio/mmdevice-api)

## Autoevaluación

1. ¿Qué pasa si una referencia COM nunca se libera?
   <details><summary>Respuesta</summary>El contador del objeto nunca llega a cero: el objeto (y lo que tenga, como un
   handle de dispositivo o un cliente de audio) vive hasta que termina el proceso, o hasta que un finalizador llega a
   él.</details>
2. En `AudioDevices.Find`, el enumerador se libera antes de que el método devuelva un dispositivo. ¿Por qué el
   dispositivo sigue siendo utilizable?
   <details><summary>Respuesta</summary>El wrapper del dispositivo es dueño de su propia referencia al `IMMDevice`;
   liberar el enumerador solo suelta la referencia del enumerador.</details>
3. ¿Por qué NAudio 3 usa wrappers COM generados por código fuente en lugar de los RCW clásicos?
   <details><summary>Respuesta</summary>Los RCW clásicos están atados a un thread (fallan entre apartments), el GC los
   libera en momentos impredecibles y necesitan generación de código en tiempo de ejecución. Los wrappers generados
   funcionan entre threads, se liberan con `Dispose` y sobreviven al trimming, lo que importa para el `earshot.exe`
   recortado de Earshot.</details>
4. ¿Por qué el manejador de cambio de dispositivo de `DualTrackRecorder` usa `Task.Run` en lugar de cambiar la
   captura directamente?
   <details><summary>Respuesta</summary>Es un callback COM en un thread de audio de Windows; cambiar la captura abre y
   cierra dispositivos y toma locks. Bloquear ese thread puede atascar el sistema de audio.</details>
5. ¿Cómo aparece en C# un HRESULT de error?
   <details><summary>Respuesta</summary>Como una `System.Runtime.InteropServices.COMException` cuyo `HResult`
   contiene el código.</details>

# Objetos del kernel con nombre

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** un objeto del kernel con nombre (un mutex, un evento...) es un pequeño objeto que guarda el
> propio Windows y que cualquier proceso de la misma sesión de usuario puede encontrar por su nombre, de modo que
> procesos separados pueden ponerse de acuerdo y enviarse señales.

## El problema que resuelve

Earshot son varios programas: el grabador, la línea de comandos (`earshot stop`, `earshot pause`...), la app, el
panel de la terminal. No comparten memoria (consulta [Proceso y thread](process-and-thread.md)). Aun así, deben:

- saber si ya hay un grabador en marcha, para que nunca dos graben la misma reunión;
- decirle al grabador "detente", "reintenta", "vuelve a leer la pausa", "salta esta reunión";
- mantener una sola ventana de Earshot abierta, y traerla al frente cuando el usuario vuelve a abrir Earshot;
- dejar que el grabador y la app escriban por turnos el mismo archivo de tareas (`tasks.json`), para que ninguno pierda el cambio del otro.

Un `lock` o un `SemaphoreSlim` vive en la memoria de un proceso y no puede hacer esto. Los objetos deben vivir
**fuera** de todos los procesos: en el kernel de Windows.

## Analogía

> 💡 **Analogía.** Imagina la recepción de un hotel. Un huésped puede dejar allí una llave con nombre
> ("Earshot.Run"); cualquiera puede preguntar en recepción "¿hay una llave llamada Earshot.Run?" (un mutex). Un
> huésped también puede pedir a recepción que toque un timbre con nombre ("Earshot.Stop") que despierta a quien
> espera junto a él (un evento).
>
> Dónde deja de funcionar: la recepción tira una llave en cuanto su último poseedor se va, incluso uno que solo pidió
> mirarla. Y un timbre suena para una persona que espera y luego se rearma solo (auto-reset), a diferencia de un
> timbre real.

## Cómo funciona

### Objetos del kernel y handles

Windows guarda muchos tipos de objetos en el kernel: procesos, threads, archivos, **mutexes**, **eventos**,
**semáforos**, jobs. Un proceso nunca los toca directamente. Tiene un **handle** (un número en su tabla de handles).
Cuando se cierra el último handle de un objeto, Windows borra el objeto. Cuando un proceso termina, Windows cierra
todos sus handles: por eso un Earshot que se cae nunca deja un lock atascado.

Un objeto puede tener un **nombre**. Abrir un objeto por su nombre desde otro proceso devuelve un handle nuevo al
*mismo* objeto.

### Mutex

Un **mutex** ("mutual exclusion", exclusión mutua) es un lock que solo un thread puede poseer a la vez.

- `new Mutex(initiallyOwned, name, out createdNew)` lo abre, creándolo si hace falta. `createdNew` dice si lo
  creamos *nosotros*.
- `WaitOne(timeout)` espera a poseerlo. `ReleaseMutex()` lo suelta; debe llamarse en el **thread** que lo posee, o
  .NET lanza `ApplicationException`.
- Si el thread que lo posee termina sin soltarlo (caída, proceso matado), el mutex queda **abandonado**. El
  siguiente `WaitOne` tiene éxito, pero lanza `AbandonedMutexException` para avisar de que el dueño anterior pudo
  dejar datos compartidos a medio cambiar.
- `Mutex.TryOpenExisting(name, out m)` lo abre solo si existe: una forma de preguntar "¿alguien tiene este
  nombre?".

### Evento

Un **evento** es una bandera que está *señalizada* o *no señalizada*. Los threads esperan en él; `Set()` lo
señaliza.

| Tipo | Después de `Set()` |
|---|---|
| Auto-reset (`EventResetMode.AutoReset`) | Despierta a **un** thread que espera y luego vuelve solo a no señalizado. Si nadie espera, sigue señalizado hasta la siguiente espera, que lo consume. |
| Manual-reset (`EventResetMode.ManualReset`) | Sigue señalizado, despertando a todos los que esperan, hasta que alguien llama a `Reset()`. |

Un evento no lleva datos: dice "algo pasó", nada más.

### Espacios de nombres y sesiones

Windows tiene **sesiones**: la sesión 0 para los servicios, y luego una sesión por cada usuario que ha iniciado
sesión (cambio rápido de usuario, Escritorio remoto). Los nombres viven en un espacio de nombres:

| Prefijo | Alcance | Ejemplo |
|---|---|---|
| `Local\` | Solo la sesión actual. Dos usuarios en el mismo PC tienen cada uno su propio objeto. | `Local\Earshot.Run` |
| `Global\` | Todas las sesiones. Lo usan los servicios para hablar con los programas de escritorio. | *(Earshot no lo usa)* |
| ninguno | Igual que `Local\` para un programa de escritorio. | |

Earshot es un programa por usuario, así que usa `Local\` en todas partes. Cada usuario con sesión iniciada puede
ejecutar su propio Earshot, con su propio `Local\Earshot.Run`, sin conflictos.

### Tres formas en que Earshot usa un mutex

```mermaid
flowchart LR
    subgraph A["Ficha de presencia (EngineControl)"]
        A1["Grabador: new Mutex(true, name, out createdNew)"] --> A2{"¿createdNew?"}
        A2 -- sí --> A3["Yo soy el grabador"]
        A2 -- no --> A4["salir con 1: ya está en marcha"]
        A5["Los demás: Mutex.TryOpenExisting(name)"] --> A6["existe = hay un grabador en marcha"]
    end
    subgraph B["Posesión real (FrontWindow)"]
        B1["Thread poseedor: WaitOne(wait)"] --> B2["lo posee mientras vive la ventana"]
        B2 --> B3["mismo thread: ReleaseMutex()"]
        B1 -. "AbandonedMutexException" .-> B2
    end
    subgraph C["Un cerrojo alrededor de una escritura (TaskStore)"]
        C1["Grabador o app: WaitOne(30 s)"] --> C2["lee, cambia, escribe tasks.json"]
        C2 --> C3["mismo thread: ReleaseMutex()"]
        C1 -. "sin posesión en 30 s" .-> C4["IOException: no escribe nada"]
    end
```

**Ficha de presencia.** A `EngineControl` solo le importa si el nombre *existe*. El grabador lo crea y mantiene el
handle abierto; todos los demás preguntan con `TryOpenExisting`. Como `ReleaseMutex` debe ejecutarse en el thread
dueño, y el `Release()` del grabador se ejecuta después de muchos `await`, captura la `ApplicationException` y
simplemente cierra el handle:

```csharp
// EngineControl.cs
public static bool TryAcquire()
{
    _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
    if (!createdNew)
    {
        _mutex.Dispose();
        _mutex = null;
    }

    return createdNew;
}
```

**Posesión real.** `FrontWindow` debe *esperar* a que una ventana que se está cerrando le pase el relevo. Así que un
thread dedicado posee el mutex durante toda la vida de la ventana, y trata un mutex abandonado como "el papel es
nuestro":

```csharp
// FrontWindow.cs, Hold
using var mutex = new Mutex(initiallyOwned: false, Name);
try
{
    if (!mutex.WaitOne(wait))
    {
        claimed.SetResult(false);
        return;
    }
}
catch (AbandonedMutexException)
{
    // The previous window was closed abruptly (or handed over and exited): the role is ours.
}
```

**Un cerrojo alrededor de una escritura.** `TaskStore` (detección de tareas) usa un mutex como se usa un `lock`
dentro de un proceso, pero entre procesos: lo posee, lee el archivo, lo cambia, lo escribe y lo libera, todo en un
mismo thread y sin ningún `await`. Nunca escribe sin el mutex: una escritura que podría deshacer el cambio del otro
proceso es peor que una que falla.

```csharp
// TaskFile.cs, TaskStore.Locked
using var mutex = new Mutex(false, EarshotPaths.KernelObjectName("Tasks"));
bool owned;
try
{
    owned = mutex.WaitOne(TimeSpan.FromSeconds(30));
}
catch (AbandonedMutexException)
{
    owned = true; // the other process died while writing: the file is whole anyway (written aside first)
}

if (!owned)
{
    // Never write without the lock: the other writer's change would be lost. Callers handle IOException.
    throw new IOException("The task files are busy: another Earshot process did not let go of them.");
}
```

Aquí el mutex abandonado no hace daño, porque el propio archivo se escribe a través de un archivo temporal
([Escrituras atómicas de archivos](atomic-file-writes.md)): un escritor que murió dejó el archivo viejo o el nuevo,
nunca la mitad.

### Ejemplo completo: los nombres que usa Earshot

Todos los nombres los construye `EarshotPaths.KernelObjectName`:

```csharp
// EarshotPaths.cs
internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

| Nombre | Tipo | Lo crea | Se usa para |
|---|---|---|---|
| `Local\Earshot.Run` | Mutex | El grabador | "Hay un grabador en marcha." |
| `Local\Earshot.Stop` | Evento auto-reset | El grabador | `earshot stop`, el Stop de la app. Se escucha una vez. |
| `Local\Earshot.Retry` | Evento auto-reset | El grabador | `earshot retry`, la app. |
| `Local\Earshot.Pause` | Evento auto-reset | El grabador | "Vuelve a leer `pause.json`" (pausar y reanudar). |
| `Local\Earshot.Skip` | Evento auto-reset | El grabador | "No grabes esta reunión." |
| `Local\Earshot.Dashboard` | Mutex | El thread poseedor de la ventana abierta | Una sola ventana de Earshot a la vez. |
| `Local\Earshot.Dashboard.Show` | Evento auto-reset | La ventana abierta | "Ven al frente." |
| `Local\Earshot.Dashboard.Close` | Evento auto-reset | El panel de la terminal abierto | "Cédele el paso a la app." |
| `Local\Earshot.Tasks` | Mutex | El proceso que escriba primero un archivo de tareas (grabador o app) | Un solo escritor de `tasks.json` / `<nombre>.tasks.json` a la vez. |

Con `EARSHOT_HOME=C:\earshot-test` (ruta *ilustrativa*), cada nombre recibe un sufijo: `Local\Earshot.Run.` seguido
de 16 dígitos hexadecimales (los primeros 8 bytes del SHA-256 de la ruta completa en mayúsculas). El commit
`a8bd62d` explica por qué: una copia portátil o de desarrollo "no longer reports 'already running' (or stops the
installed one) while the installed Earshot is recording" (ya no informa "ya está en marcha", ni detiene la copia
instalada, mientras el Earshot instalado está grabando). Sin `EARSHOT_HOME` los nombres no cambian.

### Quién espera, y cómo

El grabador no dedica un thread a cada evento. Le pide al thread pool que espere por él:

```csharp
// EngineControl.cs
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

El thread poseedor de `FrontWindow`, en cambio, espera en varios handles a la vez con `WaitHandle.WaitAny([stop,
show, close])`, porque ya existe para poseer el mutex.

## Dónde aparece en Earshot

| Clase | Qué hace con los objetos con nombre |
|---|---|
| [`EarshotPaths`](../03-modules/core-configuration.md) | Construye todos los nombres (`KernelObjectName`, `InstanceName`). |
| [`EngineControl`](../03-modules/core-platform.md) | El mutex de presencia `Run`; crea, escucha y señaliza los eventos Stop/Retry/Pause/Skip. |
| [`FrontWindow`](../03-modules/core-platform.md) | El mutex `Dashboard` con posesión real; eventos Show y Close; `AllowSetForegroundWindow` antes de señalizar. |
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | `TryAcquire` al arrancar; listeners para los cuatro eventos; `Release` en el `finally` de `Program.cs`. |
| [`StopCommand`, comandos de control](../03-modules/cli-program-and-commands.md) | Señalizan los eventos; consultan periódicamente `IsRunningElsewhere`. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | El lado de la app: `IsRunning`, `Stop`, `Pause`, `Skip`, `RetryFailed` a través de `EngineControl`. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | Usa `InstanceName` para los nombres de las credenciales (no es un objeto del kernel, la misma idea del sufijo). |
| [`StartupRegistration`](../03-modules/core-platform.md) | Usa `InstanceName` para su valor en la clave Run (commit `ffd3ac5`). |
| [`TaskStore`](../03-modules/core-task-detection.md) | El mutex `Tasks` alrededor de cada escritura de un archivo de tareas (`Update`, `UpdateMeeting`, `Move`); espera hasta 30 s. |

## 🧪 Pruébalo

Usa tus **propios** nombres de demostración (`Local\EarshotWikiDemo...`), nunca los de Earshot: activar
`Local\Earshot.Stop` detendría el grabador real.

**1. Un mutex de presencia.** Abre dos ventanas de PowerShell. En la primera:

```powershell
$created = $false
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Run', [ref]$created)
"created new: $created"   # True
```

En la segunda, ejecuta las mismas líneas: imprime `False`. Luego pregunta "¿existe?":

```powershell
$h = $null
[System.Threading.Mutex]::TryOpenExisting('Local\EarshotWikiDemo.Run', [ref]$h)   # True
$h.Dispose()
```

Cierra la **primera** ventana y vuelve a ejecutar `TryOpenExisting` en la segunda... sigue imprimiendo `True`,
porque la segunda ventana también tiene un handle de `new Mutex(...)`. Ejecuta `$m.Dispose()` allí, y ahora imprime
`False`. Esa es la regla de "el último handle lo cierra".

**2. Un mutex abandonado.** En la ventana A, toma posesión de un mutex y luego cierra la ventana con la X:

```powershell
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Window')
```

En la ventana B (abierta antes de que se cierre A):

```powershell
$m = [System.Threading.Mutex]::new($false, 'Local\EarshotWikiDemo.Window')
try { $m.WaitOne(5000) } catch { $_.Exception.InnerException.GetType().Name }
```

Antes de que se cierre A, `WaitOne(5000)` devuelve `False` al cabo de 5 s. Después de que se cierre A, imprime
`AbandonedMutexException`, y B pasa a poseer el mutex, exactamente como espera `FrontWindow`.

**3. Un evento auto-reset entre procesos.** La ventana A espera:

```powershell
$e = [System.Threading.EventWaitHandle]::new($false, 'AutoReset', 'Local\EarshotWikiDemo.Stop')
"waiting..."; $e.WaitOne(60000)
```

La ventana B señaliza, como hace `earshot stop`:

```powershell
$h = $null
if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\EarshotWikiDemo.Stop', [ref]$h)) { $h.Set(); $h.Dispose(); 'signaled' } else { 'nobody listens' }
```

La ventana A imprime `True` al instante.

**4. Mira los objetos reales (solo lectura).** [WinObj](https://learn.microsoft.com/sysinternals/downloads/winobj)
de Sysinternals los muestra en `\Sessions\<your session>\BaseNamedObjects`. Busca `Earshot.Run` mientras Earshot
está en marcha. Solo mira.

## Para profundizar

- 📚 [Mutex objects](https://learn.microsoft.com/windows/win32/sync/mutex-objects) y
  [Event objects](https://learn.microsoft.com/windows/win32/sync/event-objects): Win32.
- 📚 [Kernel object namespaces](https://learn.microsoft.com/windows/win32/termserv/kernel-object-namespaces): `Local\` y `Global\`.
- 📚 [`System.Threading.Mutex`](https://learn.microsoft.com/dotnet/api/system.threading.mutex) y
  [`EventWaitHandle`](https://learn.microsoft.com/dotnet/api/system.threading.eventwaithandle).
- 📚 [`ThreadPool.RegisterWaitForSingleObject`](https://learn.microsoft.com/dotnet/api/system.threading.threadpool.registerwaitforsingleobject).
- En esta wiki: [Comunicación entre procesos](inter-process-communication.md),
  [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md),
  [Variables de entorno](environment-variables.md) (para `EARSHOT_HOME`).

## Autoevaluación

1. ¿Por qué el `lock (_gate)` del grabador no puede impedir que arranque un segundo grabador?
   <details><summary>Respuesta</summary>Un `lock` vive en la memoria de un proceso. Un segundo proceso tiene su
   propia memoria y su propio `_gate`. Solo un objeto del kernel, encontrado por su nombre, es compartido.</details>

2. `EngineControl.Release` ignora la `ApplicationException` de `ReleaseMutex`. ¿Por qué se sigue viendo el grabador
   como detenido?
   <details><summary>Respuesta</summary>Los otros procesos solo comprueban si el nombre existe. `Dispose` cierra el
   handle del grabador; cuando se cierra el último handle, el objeto y su nombre desaparecen.</details>

3. ¿Cuál es la diferencia entre un evento auto-reset y uno manual-reset, y por qué las señales de Earshot son
   auto-reset?
   <details><summary>Respuesta</summary>Auto-reset despierta a un thread que espera y se desactiva solo;
   manual-reset sigue activo hasta que se reinicia. Cada `earshot retry` debe causar exactamente un reintento, y el
   evento debe quedar listo para el siguiente sin que nadie lo reinicie.</details>

4. ¿Cuándo recibe `FrontWindow` una `AbandonedMutexException`, y qué hace?
   <details><summary>Respuesta</summary>Cuando el thread poseedor de la ventana anterior terminó sin soltar el mutex
   (el proceso fue matado o se cayó). Windows le da el mutex al nuevo thread que espera con esa excepción;
   `FrontWindow` lo trata como "el papel es nuestro".</details>

5. ¿Por qué los nombres llevan un sufijo cuando `EARSHOT_HOME` está definido?
   <details><summary>Respuesta</summary>Para que una copia portátil o de pruebas tenga su propio lock y sus propias
   señales: no informa "ya está en marcha", ni detiene el grabador instalado, mientras el Earshot instalado está
   grabando (commit `a8bd62d`).</details>

6. ¿Por qué `Local\` y no `Global\`?
   <details><summary>Respuesta</summary>Earshot es por usuario. `Local\` mantiene separados los objetos de cada
   usuario con sesión iniciada, así que dos usuarios en el mismo PC tienen cada uno su propio grabador.</details>

7. ¿Por qué `TaskStore` trata una `AbandonedMutexException` como "posesión", y por qué lanza una excepción en lugar
   de escribir cuando se agota la espera?
   <details><summary>Respuesta</summary>El archivo de tareas se escribe aparte y luego se mueve a su sitio, así que un
   escritor que murió dejó un archivo entero: quedarse con el mutex es seguro. Escribir sin él podría sobrescribir un
   cambio que el otro proceso (grabador o app) está haciendo, así que lanza una `IOException` y no escribe
   nada.</details>

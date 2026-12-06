# Proceso y thread

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un *proceso* es un programa en ejecución con su propia memoria, y un *thread* (hilo) es un
> camino de ejecución dentro de él; un proceso tiene uno o más threads, que comparten su memoria.

## El problema que resuelve

Un equipo ejecuta muchos programas a la vez, y un programa a menudo necesita hacer varias cosas a la vez. Earshot
debe capturar audio de forma continua, comprobar el micrófono cada 2 segundos, transcribir una reunión terminada y
responder a un clic en su icono junto al reloj, todo sin que una de estas cosas congele a las demás.

De ahí salen dos necesidades:

- **Aislamiento entre programas.** Una caída o un bug en un programa no debe corromper a otro. Eso es el *proceso*.
- **Trabajo en paralelo dentro de un programa.** Varias actividades deben avanzar al mismo tiempo y compartir datos.
  Eso es el *thread*.

## Analogía

> 💡 **Analogía.** Un proceso es un taller con sus propias herramientas, sus materiales y una puerta cerrada con
> llave. Los threads son los trabajadores que hay dentro: todos usan las mismas herramientas y materiales. Dos
> talleres no pueden tocar los materiales del otro; para cooperar tienen que enviarse mensajes por la puerta
> (consulta [Comunicación entre procesos](inter-process-communication.md)).
>
> Dónde deja de funcionar: los trabajadores reales ven lo que hacen los demás. Los threads no: dos threads pueden
> cambiar el mismo objeto en el mismo instante sin "verse", salvo que el código los haga ponerse de acuerdo (un
> lock).

## Cómo funciona

### Un proceso

Cuando Windows arranca un programa, crea un **proceso**. El proceso recibe:

- un **espacio de direcciones virtual** privado (su memoria; otro proceso no puede leerla directamente);
- una tabla de **handles**: números que hacen referencia a los objetos del kernel que abrió (archivos, eventos,
  mutexes, otros procesos);
- un **token de acceso** (con qué identidad se ejecuta);
- un identificador (**PID**), una línea de comandos, variables de entorno y un directorio actual;
- al menos un **thread**, que empieza a ejecutarse en el punto de entrada del programa.

Cuando el proceso termina (con normalidad, por una caída o porque lo matan), Windows libera su memoria y **cierra
todos sus handles**. Earshot depende mucho de este último punto (los mutexes con nombre desaparecen, los archivos de
lock se borran, un job mata a los hijos).

Un proceso puede arrancar otro: el nuevo es un **proceso hijo**. En Windows, un hijo no muere cuando termina su
padre, salvo que ambos se pongan de acuerdo (un [job object](job-objects.md)).

### Un thread

Un **thread** tiene su propia pila (variables locales, direcciones de retorno) y sus propios valores de registros,
pero comparte el heap del proceso (todos los objetos). El **planificador** de Windows elige qué threads se ejecutan
en qué núcleos de la CPU, unos pocos milisegundos cada vez, y puede interrumpir un thread entre dos instrucciones de
máquina cualesquiera.

```mermaid
flowchart TB
    subgraph P["Proceso: earshot.exe (PID 4120, ilustrativo)"]
        H["Heap: RecordingEngine, opciones, sesiones..."]
        T1["Thread: principal"] --- H
        T2["Thread: worker del pool"] --- H
        T3["Thread: 'Earshot tray' (STA)"] --- H
        T4["Thread: captura WASAPI"] --- H
    end
    subgraph Q["Proceso: earshot-app.exe"]
        H2["Heap: view-models..."]
        U1["Thread: interfaz WPF"] --- H2
    end
    P -. "solo a través de objetos del kernel y archivos" .- Q
```

### Tipos de thread en .NET

| Tipo | Lo crea | Notas |
|---|---|---|
| Thread principal | Windows, al arrancar el proceso | Ejecuta `Main` (o las instrucciones de nivel superior de `Program.cs`). |
| Thread dedicado | `new Thread(...)` | Tú controlas su nombre, su apartamento (STA/MTA) y si es un thread *en segundo plano*. |
| Thread del thread pool | `Task.Run`, temporizadores, continuaciones de `await`, `RegisterWaitForSingleObject` | Se reutilizan; no los bloquees mucho tiempo. |
| Threads nativos | Bibliotecas nativas (whisper.cpp, sherpa-onnx, la pila de audio) | No los gestiona .NET; pueden llamar de vuelta a código .NET. |

Un thread **en segundo plano** (`IsBackground = true`) no mantiene vivo el proceso: cuando termina el último thread
en primer plano, el proceso termina y los threads en segundo plano se detienen. Los threads del pool son threads en
segundo plano.

### Ejemplo completo: el grabador de Earshot durante una reunión

La lista real de threads en `earshot.exe run --background` mientras se graba una reunión y se transcribe la anterior
(según el código; el número de threads del pool y nativos varía):

| Thread | Origen en el código | Por qué existe |
|---|---|---|
| Principal | `Program.cs` → `RunCommand.RunEngineAsync` | Lo arranca todo y luego espera al motor. |
| Bucle del motor (pool) | `RecordingEngine.MicActivityLoopAsync` | Un tick de `PeriodicTimer` cada 2 s. |
| Worker (pool) | `RecordingEngine.WorkerLoopAsync` vía `Task.Run` | Transcribe la cola, una reunión cada vez. |
| "Earshot tray" | `StaMessageLoop` en `TrayIcon` | Windows Forms necesita un thread STA con un bucle de mensajes. |
| "Earshot screenshots" | `StaMessageLoop` en `ScreenshotHotkey` | Recibe el mensaje `WM_HOTKEY`. |
| Threads de captura | `WasapiCapture`, `WasapiLoopbackCapture` de NAudio | Entregan buffers de audio cada 100 ms. |
| Threads de inferencia | whisper.cpp, sherpa-onnx | `SherpaThreads.For(background)`: una cuarta parte de los núcleos (≤ 4) junto a una llamada en vivo, la mitad (≤ 8) en otro caso. |

Y los **procesos** que intervienen a lo largo de un día:

| Proceso | Papel |
|---|---|
| `earshot.exe run --background` (de vida corta) | El *lanzador* que arranca al iniciar sesión: arranca el grabador y termina. |
| `earshot.exe` (grabador) | Tiene `Local\Earshot.Run`; graba y transcribe. |
| `earshot.exe` (cualquier comando) | `earshot`, `earshot stop`, `earshot mcp`...: hablan con el grabador. |
| `earshot-app.exe` | La ventana WPF; lee `status.json`, envía señales. |
| `llama-server.exe` | Hijo de quien escribe los detalles de las reuniones; en un job, muere con su padre. |
| `cmd.exe` | Ejecuta el comando `OnSessionComplete` del usuario. |

## Dónde aparece en Earshot

| Clase | Qué hace con procesos o threads |
|---|---|
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Arranca el grabador como hijo sin ventana (`CreateNoWindow`, `EARSHOT_BACKGROUND=1`). |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | Ejecuta su bucle y su worker como tareas en el pool; protege los campos compartidos con `_gate`. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | Ejecuta cada pasada en vivo con `Task.Run`, una cada vez. |
| [`DualTrackRecorder`](../03-modules/core-audio.md) | Reacciona a los eventos de captura sacando el trabajo del thread de captura de NAudio. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md) | Crea un thread STA en segundo plano, con nombre y con un bucle de mensajes. |
| [`FrontWindow`](../03-modules/core-platform.md) | Un thread dedicado "Earshot window" posee el mutex de la ventana. |
| [`ChildProcessJob`](../03-modules/core-platform.md) | Ata `llama-server.exe` a la vida de Earshot. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Arranca `cmd.exe /d /s /c <command>` y espera 30 min como máximo. |
| [`UpdateService`](../03-modules/core-updates.md) | Arranca la nueva versión con `--after-update <pid>`; la nueva espera a que termine el PID viejo. |
| [`SherpaThreads`](../03-modules/core-diarization.md) | Elige cuántos threads nativos puede usar la diarización. |

## 🧪 Pruébalo

**En PowerShell**, mira el proceso y los threads de tu propio shell (solo lectura):

```powershell
$p = Get-Process -Id $PID
"{0} (PID {1}) has {2} threads and {3} handles" -f $p.ProcessName, $p.Id, $p.Threads.Count, $p.HandleCount
$p.Threads | Select-Object -First 5 Id, ThreadState, WaitReason
```

Puedes hacer lo mismo con `Get-Process earshot -ErrorAction SilentlyContinue` para *mirar* un Earshot en marcha:
solo lee contadores y no cambia nada. No lo detengas.

**En C#**, observa el thread principal, un thread dedicado y threads del pool. Guárdalo como `app.cs` en una carpeta
vacía y ejecuta `dotnet run app.cs`:

```csharp
using System.Threading;

Console.WriteLine($"Main: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}");

var dedicated = new Thread(() =>
    Console.WriteLine($"Dedicated: id {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()}"))
{ IsBackground = true, Name = "demo" };
dedicated.SetApartmentState(ApartmentState.STA); // like Earshot's tray thread
dedicated.Start();
dedicated.Join();

await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
    Console.WriteLine($"Task {i}: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}"))));

await Task.Delay(100);
Console.WriteLine($"After await: id {Environment.CurrentManagedThreadId} (often not the main thread any more)");
```

Fíjate en la última línea: después de `await`, un programa de consola suele continuar en un thread del pool. Por eso
el `EngineControl.Release` de Earshot debe tolerar ejecutarse en un thread distinto del que tomó el mutex.

## Para profundizar

- 📚 [Processes and threads (Win32)](https://learn.microsoft.com/windows/win32/procthread/processes-and-threads): Microsoft Learn.
- 📚 [Managed threading basics](https://learn.microsoft.com/dotnet/standard/threading/managed-threading-basics): .NET.
- 📚 [The managed thread pool](https://learn.microsoft.com/dotnet/standard/threading/the-managed-thread-pool).
- 📚 [Foreground and background threads](https://learn.microsoft.com/dotnet/standard/threading/foreground-and-background-threads).
- En esta wiki: [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md),
  [Bucle de mensajes y STA](message-loop-and-sta.md), [Job objects](job-objects.md).

## Autoevaluación

1. ¿Puede la app leer directamente el objeto `RecordingEngine` del grabador? ¿Por qué?
   <details><summary>Respuesta</summary>No. Son procesos distintos con memoria separada. En su lugar, la app lee
   `status.json` y envía eventos con nombre.</details>

2. ¿Por qué los threads del icono junto al reloj y de capturas se crean con `IsBackground = true`?
   <details><summary>Respuesta</summary>Para que no mantengan vivo el proceso. Cuando el thread principal termina el
   apagado, el proceso termina aunque un bucle de mensajes siga en marcha.</details>

3. ¿Qué hace Windows con los handles de un proceso cuando este se cae, y qué funciones de Earshot dependen de ello?
   <details><summary>Respuesta</summary>Los cierra todos. El mutex con nombre `Local\Earshot.Run` desaparece (así
   puede arrancar un grabador nuevo), `details.lock` se borra (`DeleteOnClose`) y el job object se cierra, matando
   a `llama-server.exe`.</details>

4. ¿Se mata `llama-server.exe` cuando su padre termina, por defecto?
   <details><summary>Respuesta</summary>No: Windows no mata a los hijos junto con su padre. Earshot lo mete en un job
   object con "matar al cerrar el job" para conseguir ese comportamiento.</details>

5. ¿Por qué la diarización en vivo usa menos threads que la final?
   <details><summary>Respuesta</summary>Se ejecuta junto a una reunión que se está grabando;
   `SherpaThreads.For(background: true)` deja CPU para la llamada (una cuarta parte de los núcleos, 4 como
   máximo).</details>

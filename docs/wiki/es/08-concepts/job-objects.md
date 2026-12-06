# Job objects

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un job object (objeto de trabajo) es un objeto del kernel de Windows que agrupa procesos para
> que se puedan gestionar como una unidad; con el límite "matar al cerrar el job", todos los procesos del grupo
> terminan en cuanto se cierra el último handle del job, lo que ocurre automáticamente cuando muere el proceso que
> lo creó.

## El problema que resuelve

En Windows, un proceso hijo **no** muere con su padre. Si el programa A arranca el programa B y A se cae, B sigue
en marcha, ahora huérfano y sin nadie que lo detenga.

Normalmente eso no es un problema. Sí lo es cuando B es costoso. Earshot puede arrancar `llama-server.exe`, el
modelo de lenguaje local que escribe los detalles de las reuniones: mientras se ejecuta ocupa varios gigabytes de
RAM y de memoria de la tarjeta gráfica. Earshot lo detiene con cortesía después de cada lote
(`LlamaServer.DisposeAsync`). Pero "con cortesía" requiere que Earshot siga vivo para hacerlo. Si Earshot se mata
desde el Administrador de tareas, se cae, o Windows cierra la sesión del usuario, el camino cortés nunca se
ejecuta, y el modelo de lenguaje seguiría consumiendo la GPU hasta el siguiente reinicio.

La solución debe funcionar **incluso cuando Earshot no tiene ocasión de ejecutar ningún código**. Solo el sistema
operativo puede garantizarlo, y los job objects son la forma de pedírselo.

## Analogía

> 💡 **Analogía.** Una entrada de grupo en un museo, en manos de un guía. Los niños (procesos hijos) van en la
> entrada del guía. Cuando el guía sale del museo, por el motivo que sea, aunque se desmaye y lo saquen en brazos,
> el museo acompaña también a la salida a todos los niños de esa entrada. Nadie necesita que el guía diga "hora de
> irse".
>
> Dónde deja de funcionar: en un museo, un niño puede alejarse del grupo. Aquí, un proceso puesto en un job no
> puede salir de él (salvo que el job se haya creado permitiendo "breakaway", cosa que Earshot no hace), y los
> procesos que arranca entran en el mismo job por defecto.

## Cómo funciona

Un job object se crea con `CreateJobObject`, se configura con `SetInformationJobObject`, y los procesos se meten en
él con `AssignProcessToJobObject`. Los jobs pueden limitar el tiempo de CPU, la memoria, el número de procesos, el
acceso a la interfaz y más. Earshot usa exactamente un límite:

| Flag | Valor | Significado |
|---|---|---|
| `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` | `0x2000` | "Causes all processes associated with the job to terminate when the last handle to the job is closed." (Hace que todos los procesos asociados al job terminen cuando se cierra el último handle del job). |

El truco está en "el último handle". Earshot crea el job y **nunca cierra su handle**. Cuando el proceso de
Earshot termina, por cualquier motivo, Windows cierra todos los handles que tenía el proceso. El último handle del
job desaparece, así que Windows termina todos los procesos del job.

```mermaid
sequenceDiagram
    participant E as earshot.exe
    participant K as Kernel de Windows
    participant L as llama-server.exe
    E->>K: CreateJobObjectW(NULL, NULL) → handle J
    E->>K: SetInformationJobObject(J, ExtendedLimitInformation, KILL_ON_JOB_CLOSE)
    E->>L: Process.Start
    E->>K: AssignProcessToJobObject(J, llama)
    Note over E: ... earshot.exe es matado (Administrador de tareas)
    K->>K: cierra todos los handles de earshot.exe → J se queda sin handles
    K->>L: terminar (job cerrado)
```

### Por dentro: la estructura que lleva el flag

El flag de matar al cerrar forma parte de `JOBOBJECT_BASIC_LIMIT_INFORMATION.LimitFlags`, pero Windows solo lo
acepta a través de la estructura **extendida**, `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` (clase de información `9`).
Por eso el código C# declara la estructura extendida completa, rellena un campo y deja todo lo demás a cero:

```csharp
var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
var size = Marshal.SizeOf<ExtendedLimitInformation>();
var buffer = Marshal.AllocHGlobal(size);
try
{
    Marshal.StructureToPtr(info, buffer, false);
    if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
    {
        CloseHandle(job);
        return 0;
    }
}
finally
{
    Marshal.FreeHGlobal(buffer);
}
```

`Marshal.StructureToPtr` copia el struct administrado a memoria no administrada con la disposición exacta de C
(`LayoutKind.Sequential`), y el tamaño que se pasa debe ser el de esa disposición (en x64, los campos `SIZE_T` miden
8 bytes, por eso se declaran como `nuint`). Consulta [P/Invoke](p-invoke.md).

### Por dentro: jobs anidados y el orden de las operaciones

Desde Windows 8, un proceso puede estar en varios jobs anidados. Así Earshot puede poner su proceso auxiliar en su
propio job aunque el propio Earshot se haya arrancado dentro de un job (por una terminal, un IDE o un runner de
pruebas), cosa que las versiones antiguas de Windows rechazaban.

Un proceso solo se puede asignar *después* de que exista. `Process.Start` lo crea y lo arranca, y solo entonces
puede ejecutarse `AssignProcessToJobObject`. Entre las dos llamadas (microsegundos) el hijo aún no está protegido,
y cualquier proceso que arrancara en ese instante tampoco estaría en el job. Los programas que necesitan una
garantía perfecta arrancan el hijo suspendido (`CREATE_SUSPENDED`), lo asignan y luego lo reanudan; la clase
`Process` de .NET no ofrece eso. Para un proceso auxiliar que se arranca unas pocas veces al día, Earshot acepta
esa ventana diminuta.

## Dónde aparece en Earshot

| Clase | Qué hace con un job object | Enlace |
|---|---|---|
| `ChildProcessJob` | Crea un job sin nombre por proceso de Earshot, de forma perezosa (`Lazy<nint>`), con `KILL_ON_JOB_CLOSE`; nunca lo cierra; `Add(process)` asigna un proceso y devuelve `false` (nunca lanza excepción) cuando Windows lo rechaza | [Plataforma](../03-modules/core-platform.md#childprocessjob) |
| `LlamaServer.StartAsync` | Llama a `ChildProcessJob.Add(process)` justo después de arrancar `llama-server.exe` | [Detalles de la reunión](../03-modules/core-details.md) |

El commit `db5b6a5` introdujo ambos, describiendo llama.cpp como "started only for the job as a child process tied
to Earshot" (arrancado solo para la tarea como proceso hijo atado a Earshot). El comentario de la clase: "so a
helper process (the local language model) never outlives it holding memory and the graphics card" (para que un
proceso auxiliar, el modelo de lenguaje local, nunca le sobreviva ocupando memoria y la tarjeta gráfica).

Lo que Earshot **no** pone en un job: el grabador en segundo plano arrancado por la app o por la CLI (debe
sobrevivir a la ventana que lo arrancó), el ejecutable reiniciado tras una actualización (sustituye al viejo) y el
comando `OnSessionComplete` (la herramienta propia del usuario).

## 🧪 Pruébalo

Este programa crea un job con matar al cerrar, arranca el Bloc de notas dentro de él y luego termina sin cerrar
nada. El Bloc de notas desaparece con él. Guárdalo como `job.cs` y ejecuta `dotnet run job.cs` (.NET 10 o
posterior):

```csharp
using System.Diagnostics;
using System.Runtime.InteropServices;

var job = CreateJobObjectW(0, null);
var info = new Extended { Basic = new Basic { LimitFlags = 0x2000 } }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
var size = Marshal.SizeOf<Extended>();
var buffer = Marshal.AllocHGlobal(size);
Marshal.StructureToPtr(info, buffer, false);
Console.WriteLine($"Set limit: {SetInformationJobObject(job, 9, buffer, (uint)size)}");

var notepad = Process.Start("notepad.exe");
Console.WriteLine($"Assigned: {AssignProcessToJobObject(job, notepad.Handle)}");
Console.WriteLine("Notepad is open. Press Enter: this program exits and Windows closes Notepad with it.");
Console.ReadLine();

[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint attributes, string? name);
[DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);
[DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);

struct Basic { public long A, B; public uint LimitFlags; public nuint MinWs, MaxWs; public uint ActiveProcessLimit; public nuint Affinity; public uint Priority, Scheduling; }
struct Io { public ulong R, W, O, RT, WT, OT; }
struct Extended { public Basic Basic; public Io Io; public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcess, PeakJob; }
```

(En Windows 11, el Bloc de notas es una app empaquetada y el proceso que arrancas puede pasarle el relevo a otro;
si el Bloc de notas sobrevive, prueba en su lugar `cmd.exe /k echo inside the job`, que sigue siendo un hijo
normal).

Mira también los jobs desde PowerShell: Process Explorer (Sysinternals) muestra una pestaña "Job" para los procesos
que están en un job, con sus límites.

## Para profundizar

- 📚 [Job Objects (Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/job-objects): el
  panorama general: límites, anidamiento, notificaciones.
- 📚 [`JOBOBJECT_BASIC_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information):
  todos los flags de límite, incluido `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`.
- 📚 [`SetInformationJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-setinformationjobobject)
  y [`AssignProcessToJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject).
- 📚 [Nested Jobs](https://learn.microsoft.com/windows/win32/procthread/nested-jobs).
- Páginas relacionadas: [Proceso y thread](process-and-thread.md), [P/Invoke](p-invoke.md),
  [Objetos del kernel con nombre](named-kernel-objects.md) (el job de aquí no tiene nombre: nadie más necesita
  encontrarlo).

## Autoevaluación

1. ¿Por qué `LlamaServer.DisposeAsync` por sí solo no puede garantizar que `llama-server.exe` se detenga?
   <details><summary>Respuesta</summary>Es código de Earshot; solo se ejecuta si Earshot está vivo y se cierra con
   normalidad. Una caída, un kill o un cierre de sesión se lo saltan, y Windows no mata a los hijos junto con su
   padre.</details>
2. ¿Por qué `ChildProcessJob` nunca cierra el handle del job?
   <details><summary>Respuesta</summary>Cerrar el último handle es lo que dispara el kill. Mantenerlo abierto toda
   la vida del proceso significa que el kill ocurre exactamente cuando termina el proceso de Earshot, sea cual sea
   el motivo, porque entonces es Windows quien cierra el handle.</details>
3. ¿Por qué el job se crea a través de `Lazy<nint>`?
   <details><summary>Respuesta</summary>Para que se cree una sola vez, de forma segura entre threads, y solo si
   alguna vez se arranca un proceso auxiliar; un grabador que nunca escribe detalles de reuniones nunca crea un
   job.</details>
4. ¿Qué devuelve `ChildProcessJob.Add` cuando Windows lo rechaza, y el proceso auxiliar sigue ejecutándose?
   <details><summary>Respuesta</summary><code>false</code>; el proceso auxiliar sigue ejecutándose, solo que sin
   la garantía de morir con Earshot.</details>
5. ¿Por qué se declara la estructura extendida completa si solo se activa un flag?
   <details><summary>Respuesta</summary>Windows acepta <code>KILL_ON_JOB_CLOSE</code> solo a través de
   <code>JobObjectExtendedLimitInformation</code> (clase 9), y el buffer que se pasa debe tener el tamaño y la
   disposición exactos de esa estructura.</details>

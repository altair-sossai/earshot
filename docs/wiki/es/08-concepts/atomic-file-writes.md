# Escrituras atómicas de archivos

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** una escritura atómica reemplaza un archivo de forma que cualquier lector, o un fallo, vea o
> bien todo el contenido antiguo o bien todo el contenido nuevo, nunca una mezcla escrita a medias.

## El problema que resuelve

Escribir un archivo no es un solo paso. `File.WriteAllText(path, text)` abre el archivo, **lo trunca a cero
bytes**, luego escribe los bytes nuevos por partes y después lo cierra. Entre esos pasos el archivo queda
temporalmente vacío o incompleto. Pueden salir mal dos cosas:

1. **Un lector en otro proceso lo lee a mitad.** El grabador de Earshot reescribe `status.json` cada segundo; el
   icono junto al reloj, la ventana del panel, `earshot status` y el servidor MCP lo leen todo el tiempo. Una
   lectura que cae entre "truncar" y "escribir" ve un JSON vacío o cortado y no consigue analizarlo.
2. **El proceso muere a mitad** (un fallo, un corte de luz, Windows matándolo al cerrar sesión). El archivo se
   queda escrito a medias. Para `session.json` eso significaría una reunión cuyo estado ya no se puede leer, así
   que nunca se podría recuperar.

## Analogía

> 💡 **Analogía.** Cambiar la pizarra de precios de una tienda. Si borras los precios antiguos y escribes los nuevos
> en la misma pizarra, un cliente que llega a mitad ve una pizarra medio vacía. En su lugar, preparas una pizarra
> nueva en la trastienda y, cuando está completa, cambias una por otra de un solo movimiento. Los clientes siempre
> ven una pizarra completa: la antigua o la nueva.
>
> Dónde deja de funcionar: cambiar una pizarra física lleva un momento, durante el cual no hay pizarra. En un
> sistema de archivos el cambio (un renombrado) lo hace el sistema de archivos como una sola operación; no hay
> ningún momento sin archivo.

## Cómo funciona

### El patrón: escribir un archivo temporal y luego renombrarlo encima del destino

```mermaid
sequenceDiagram
    participant W as Escritor
    participant FS as Sistema de archivos (misma carpeta)
    participant R as Lector
    W->>FS: escribe status.json.tmp (todos los bytes)
    R->>FS: lee status.json (antiguo, completo)
    W->>FS: mueve status.json.tmp encima de status.json (reemplaza)
    R->>FS: lee status.json (nuevo, completo)
```

La implementación de Earshot, sin el reintento (ver
[la otra mitad](#la-otra-mitad-cómo-abre-el-archivo-el-lector)), está en [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs):

```csharp
public static void WriteAllTextAtomic(string path, string text)
{
    var temp = path + ".tmp";
    File.WriteAllText(temp, text, Utf8NoBom);
    File.Move(temp, path, overwrite: true);
}
```

1. El archivo temporal está **en la misma carpeta** (`status.json.tmp` junto a `status.json`). Eso importa: un
   movimiento dentro de un mismo volumen es un **renombrado** de una entrada de directorio (los datos no se
   copian), que el sistema de archivos hace en un solo paso. Un movimiento a otra unidad sería una copia más un
   borrado, que no es atómico.
2. `File.WriteAllText(temp, ...)` puede tomarse su tiempo e incluso fallar: nadie lee el `.tmp`.
3. `File.Move(temp, path, overwrite: true)` reemplaza el destino. En Windows, .NET lo implementa con la función
   Win32 `MoveFileEx` y su flag de "reemplazar el existente".

Un fallo en cualquier punto deja o bien el `status.json` antiguo (y quizá un `.tmp` suelto, que se ignora), o bien
el nuevo.

### Por dentro: lo que "atómico" promete y lo que no

- **Atómico con respecto a otros procesos**: sí. Un lector que abre `status.json` obtiene una versión u otra.
- **Duradero frente a un corte de luz**: no está garantizado. `WriteAllText` vuelve cuando los bytes están en la
  caché del sistema operativo, no necesariamente en el disco. NTFS registra en su journal sus *metadatos* (el
  renombrado), pero no el *contenido* de los archivos por defecto, así que tras un corte de luz repentino es
  posible, aunque raro, encontrar el renombrado hecho y el contenido del archivo nuevo no del todo en el disco. Los
  programas que necesitan esa garantía vuelcan el archivo al disco antes del renombrado
  (`FileStream.Flush(flushToDisk: true)`). Earshot no lo hace: sus archivos son pequeños, se reescriben a menudo y
  se reconstruyen o se vuelven a derivar tras un reinicio.
- **Escritores concurrentes**: el patrón protege a los lectores, no a los escritores. Dos escritores que usen el
  mismo nombre `.tmp` a la vez chocarían. En Earshot la mayoría de estos archivos tienen un único escritor (el
  publicador de estado escribe `status.json`, el motor escribe `session.json` bajo su lock); los archivos que cambia
  una persona, como `config.json` desde la app o con `earshot config set`, se escriben tan rara vez que no se
  esperan dos escrituras en el mismo instante.

### La otra mitad: cómo abre el archivo el lector

En Windows, un archivo que algún proceso tiene abierto solo se puede borrar o reemplazar si ese proceso lo
permitió, con el flag de compartición `FILE_SHARE_DELETE`. Si el icono junto al reloj abriera `status.json` sin
ese flag justo en el momento en que el grabador lo renombra por encima, el movimiento del **escritor** fallaría.
Así que el lector de Earshot lo pide:

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
```

Con `FileShare.Delete`, el renombrado funciona y el lector sigue leyendo la versión antigua que abrió (los datos
antiguos siguen vivos hasta que el lector los cierra). Otros lectores, como un antivirus o el `File.ReadAllText` de otro
proceso de Earshot, no lo piden, así que `WriteAllTextAtomic` intenta el movimiento otra vez durante un momento (cada
10 ms, hasta 20 veces) antes de rendirse. Y, de todos modos, el escritor del estado es defensivo:

```csharp
try
{
    StatusFile.Write(snapshot());
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // Transient (e.g. a reader has the file open); try again next second.
}
```

### Las otras operaciones "seguras" de `SafeFile`

La misma clase contiene los borrados silenciosos que se usan en todas partes (`Try`, `TryDelete`,
`TryDeleteDirectory`): devuelven `false` cuando el sistema de archivos se niega (archivo en uso, protegido, ya
eliminado) en lugar de lanzar una excepción. La retención los usa para que un MP3 bloqueado simplemente se vuelva a
intentar una hora después.

## Dónde aparece en Earshot

| Clase | Archivo escrito de forma atómica | Por qué importa |
|---|---|---|
| [`SessionStore.Save`](../03-modules/core-pipeline.md#sessionstore) | `session.json` en cada carpeta de grabación | Es la cola duradera: un archivo cortado haría irrecuperable una reunión. |
| [`StatusFile.Write`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | `status.json`, cada segundo | Lo leen constantemente otros procesos. |
| [`PauseState.Write`](../03-modules/core-pipeline.md#pausestate) | `pause.json` | Lo lee el grabador cuando otro proceso le avisa. |
| [`ConfigStore.Save`](../03-modules/core-configuration.md) | `config.json` | El grabador en ejecución lo recarga cuando cambia su fecha de modificación. |
| [`VoiceLibrary`](../03-modules/core-diarization.md) | el archivo de voces conocidas | Lo comparten la app, la CLI y el grabador. |
| [`JsonCacheFile<T>.Save`](../03-modules/core-shared.md) | `*.chunks.json`, `*.diarization.json` junto a una pista | Una caché cortada se ignoraría (trabajo desperdiciado), nunca sería incorrecta. |
| [`MeetingDetailsFile.Write`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | `<name>.details.json` | La lista de reuniones de la app puede leerlo en cualquier momento. |

No se escriben de forma atómica: la transcripción en sí (`TranscriptWriter.Write` usa `File.WriteAllText` sobre un
nombre de archivo nuevo y único, que nadie lee antes de que aparezca en la lista), y las ediciones en el sitio
`RelinkAudio` / `LinkAudioFiles`.

## 🧪 Pruébalo

Guarda esto como `atomic.cs` en una carpeta vacía y ejecuta `dotnet run atomic.cs`. Un thread lector analiza un
archivo JSON mientras un escritor lo reescribe tan rápido como puede, primero en el sitio y después de forma
atómica:

```csharp
using System.Text.Json;

var path = Path.Combine(Path.GetTempPath(), "atomic-demo.json");
File.WriteAllText(path, "{\"s\":\"\"}");

foreach (var atomic in new[] { false, true })
{
    var stop = false;
    var broken = 0;
    var reader = Task.Run(() =>
    {
        while (!Volatile.Read(ref stop))
        {
            try
            {
                using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                JsonDocument.Parse(s);
            }
            catch (JsonException) { broken++; }   // empty or cut file
            catch (IOException) { }               // the writer held it exclusively: not a torn read
        }
    });

    var text = "{\"s\":\"" + new string('x', 50_000) + "\"}";
    for (var i = 0; i < 2000; i++)
    {
        try
        {
            if (atomic) { File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, overwrite: true); }
            else { File.WriteAllText(path, text); }
        }
        catch (IOException) { }                   // the reader held it at that instant
    }

    Volatile.Write(ref stop, true);
    await reader;
    Console.WriteLine($"{(atomic ? "atomic " : "in place")}: {broken} torn reads");
}
```

En la mayoría de los equipos la ejecución en el sitio informa de muchas lecturas rotas y la atómica informa de
**0** (los números exactos varían: dependen de los tiempos).

## Para profundizar

- 📚 [File.Move(String, String, Boolean)](https://learn.microsoft.com/dotnet/api/system.io.file.move#system-io-file-move(system-string-system-string-system-boolean))
- 📚 [MoveFileExW (Win32)](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-movefileexw)
- 📚 [Enumeración FileShare](https://learn.microsoft.com/dotnet/api/system.io.fileshare)
- 📚 [File.Replace](https://learn.microsoft.com/dotnet/api/system.io.file.replace) (una alternativa que puede conservar una copia de seguridad)
- 📚 [FileStream.Flush(Boolean)](https://learn.microsoft.com/dotnet/api/system.io.filestream.flush#system-io-filestream-flush(system-boolean)) (forzar los datos al disco)

## Autoevaluación

1. ¿Por qué el archivo temporal tiene que estar en la misma carpeta que el destino?
   <details><summary>Respuesta</summary>Para que el movimiento final sea un renombrado en el mismo volumen, que el
   sistema de archivos hace como una sola operación. Entre unidades, un movimiento es una copia seguida de un
   borrado, que no es atómico.</details>

2. ¿Qué aporta `FileShare.Delete` del lado del lector?
   <details><summary>Respuesta</summary>Permite que otro proceso borre o reemplace el archivo mientras está abierto,
   así que el renombrado del escritor no falla solo porque un lector estuviera leyendo en ese momento.</details>

3. ¿El patrón protege contra dos escritores a la vez?
   <details><summary>Respuesta</summary>No. Ambos usarían el mismo nombre <code>.tmp</code>. Protege a los lectores
   (y la consistencia ante fallos); Earshot mantiene un escritor por archivo.</details>

4. Tras un corte de luz, ¿puede `session.json` quedar vacío aunque Earshot use este patrón?
   <details><summary>Respuesta</summary>Es poco probable pero posible, porque el contenido no se vuelca al disco
   antes del renombrado. El patrón garantiza la atomicidad entre procesos, no la durabilidad completa.</details>

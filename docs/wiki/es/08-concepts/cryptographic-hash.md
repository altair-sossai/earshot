# Hash criptográfico

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** una función hash criptográfica como SHA-256 convierte cualquier cantidad de datos en una
> huella corta y de tamaño fijo (32 bytes) que cambia por completo cuando cambia un solo bit de la entrada, y a
> partir de la cual nadie puede construir una entrada distinta con la misma huella.

## El problema que resuelve

Earshot descarga archivos grandes de internet: una actualización de sí mismo de 100 MB, 600 MB de bibliotecas
CUDA, un modelo de lenguaje de 3 GB. Surgen tres preguntas:

1. **¿Llegó el archivo intacto?** Una conexión que se corta a mitad, un proxy que trunca, un error de disco.
2. **¿Es el archivo que quería el editor?** Alguien en el camino de red, un mirror comprometido, una caché que
   sirve otra cosa.
3. **¿Es el *mismo* archivo que la última vez?** Por ejemplo, "¿esta caché se hizo con los mismos ajustes que
   ahora?"

Comparar el archivo entero con una copia buena conocida respondería a las tres, pero no tienes una copia buena
conocida: precisamente por eso lo estás descargando. Un hash permite al editor enviar un string de 64 caracteres en
lugar del archivo entero. Tú calculas la misma huella sobre lo que recibiste y comparas.

Earshot también usa hashes para una tarea más discreta: convertir un texto largo e incómodo (la ruta de una
carpeta, una lista de ajustes) en un nombre corto, seguro y estable.

## Analogía

> 💡 **Analogía.** Una huella dactilar. Cada persona tiene una; es diminuta comparada con la persona; en la práctica
> dos personas nunca comparten la misma; y a partir de una huella no puedes reconstruir a la persona. Un policía que
> tiene tu huella en el archivo puede comprobar que la persona que tiene delante eres tú sin necesitar un segundo
> tú con quien comparar.
>
> Dónde deja de funcionar la analogía: una huella real no cambia cuando te cortas el pelo. Un hash cambia por
> completo cuando cambia un bit de la entrada (el "efecto avalancha"). Y una huella en el archivo no dice nada de
> *quién la archivó*: si un falsificador sustituyera la ficha junto con la persona, la comprobación pasaría. Esa
> última parte es justo el límite de un checksum publicado (ver más abajo).

## Cómo funciona

Una función hash `H` toma bytes de cualquier longitud y devuelve un número fijo de bytes. SHA-256 (de la familia
SHA-2, estandarizada por el NIST en FIPS 180-4) devuelve 256 bits = 32 bytes, que normalmente se escriben como 64
caracteres hexadecimales.

Un hash **criptográfico** tiene que tener tres propiedades:

| Propiedad | Significado | Lo que le da a Earshot |
|---|---|---|
| Resistencia a la preimagen | Dado un hash, no puedes encontrar *ninguna* entrada que lo produzca | Un hash publicado no revela el archivo y no se puede "invertir" |
| Resistencia a la segunda preimagen | Dada una entrada, no puedes encontrar una entrada *distinta* con el mismo hash | Un atacante no puede fabricar un `earshot.exe` malicioso que coincida con el hash del real |
| Resistencia a colisiones | No puedes encontrar *dos entradas cualesquiera* con el mismo hash | Nadie puede preparar un archivo bueno y uno malo que compartan hash |

"No puedes" significa "haría falta mucha más capacidad de cálculo de la que existe". Para SHA-256 no se conoce ningún
ataque práctico contra ninguna de las tres. (MD5 y SHA-1, funciones más antiguas, están rotas en cuanto a colisiones
y no deberían usarse para esto.)

### Un ejemplo práctico con valores reales

El SHA-256 de los tres bytes `abc` es el vector de prueba estándar:

```
SHA-256("abc") = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
SHA-256("abd") = a52d159f262b2c6ddb724a61840befc36eb30c88877a4030b65cbe86298449c9
```

Una letra cambiada en un bit (`c` = `0x63`, `d` = `0x64`), y las dos huellas no comparten nada visible: ese es el
efecto avalancha.

### Por dentro: cómo procesa SHA-256 un stream

SHA-256 lee su entrada en **bloques de 64 bytes**. Mantiene un estado interno de 32 bytes y, para cada bloque, lo
mezcla en el estado mediante 64 rondas de sumas, rotaciones y operaciones bit a bit. Después del último bloque
(rellenado con la longitud de la entrada), el estado *es* el hash. Hay dos consecuencias que importan a los
programadores:

- Puedes darle los datos **por partes** de cualquier tamaño y obtener exactamente el mismo hash que dándoselos todos
  de una vez. .NET lo expone como `IncrementalHash`: `AppendData(piece)` muchas veces y luego `GetHashAndReset()`.
- Calcular el hash es rápido (cientos de MB por segundo en una CPU moderna, aún más con las instrucciones SHA por
  hardware), así que puede hacerse *mientras* se descarga sin coste visible.

```mermaid
flowchart LR
    N["red: partes de 1 MB"] --> B[buffer]
    B --> H["IncrementalHash.AppendData"]
    B --> F["FileStream.WriteAsync"]
    H --> R["GetHashAndReset → 32 bytes"]
    R --> C{"¿= .sha256 publicado?"}
    C -- sí --> OK[instalar]
    C -- no --> X[borrar el archivo, rechazar]
```

### Checksum publicado frente a firma

Un archivo de checksum publicado **junto a** la descarga (`earshot-win-x64.exe.sha256` en la misma release de
GitHub) demuestra que los bytes que recibiste son los bytes que se subieron. Protege contra la corrupción y contra
cualquiera que pueda manipular la descarga *en tránsito* pero no la propia release. Con HTTPS el tránsito ya está
protegido, así que el principal aporte del checksum es detectar descargas truncadas o corruptas, y detectar una
discrepancia entre lo que dice la página de la release y lo que sirvió una redirección.

**No** demuestra quién compiló el archivo: quien pueda subir a la release puede subir un checksum que coincida. Ese
es el trabajo de una firma digital, que usa una clave privada que el atacante no tiene. Consulta
[Firma de código](code-signing.md).

Un hash **fijado** (pinned) es más fuerte: el hash esperado está escrito en el propio código fuente de Earshot (para
CUDA, llama.cpp y los modelos de lenguaje). Un atacante tendría que cambiar tanto el archivo remoto como el binario
de Earshot en el que ya confías.

### Hashes truncados como nombres

A veces los 32 bytes completos son más de lo necesario. Tomar los primeros 8 bytes (16 caracteres hexadecimales, 64
bits) sigue dando un nombre que dos entradas *distintas* comparten con una probabilidad despreciable cuando hay
pocas entradas: por la "cota del cumpleaños", las colisiones solo se vuelven probables hacia las 2^32 (unos 4 mil
millones) entradas distintas. Earshot tiene, como mucho, un puñado de carpetas de datos o de combinaciones de ajustes
por equipo. Truncar está bien para dar nombres; no estaría bien para la seguridad.

## Dónde aparece en Earshot

| Clase | Qué hace con un hash | Enlace |
|---|---|---|
| `HashedDownload` | Calcula el SHA-256 de cada descarga mientras la escribe, con `IncrementalHash`; devuelve hexadecimal en minúsculas | [Actualizaciones](../03-modules/core-updates.md#hasheddownload) |
| `UpdateService.DownloadFileAsync` | Primero obtiene `<asset>.sha256` por HTTPS; rechaza un checksum ilegible; compara; borra si no coincide | [Actualizaciones](../03-modules/core-updates.md) |
| `UpdateService.ParseChecksum` | Acepta el formato de `sha256sum`: la primera palabra, exactamente 64 dígitos hexadecimales | [Actualizaciones](../03-modules/core-updates.md) |
| `release.yml` (paso Package) | `Get-FileHash -Algorithm SHA256`, escribe `"<hash>  <file>"` para los dos ejecutables y el instalador | [CI y release](../05-operations/02-ci-and-release.md) |
| `CudaRuntime`, `DetailsSetup` | Comparan las descargas con hashes **fijados** en el código fuente | [Transcripción](../03-modules/core-transcription.md), [Detalles de reuniones](../03-modules/core-details.md) |
| `ModelDownloader` | No tiene un hash con el que comparar: solo comprueba que el archivo llegó entero (modelos de Whisper y de personas) | [Transcripción](../03-modules/core-transcription.md) |
| `EarshotPaths.InstanceName` | SHA-256 de la ruta completa de `EARSHOT_HOME` en mayúsculas, primeros 8 bytes → sufijo de los nombres de objetos del kernel, el prefijo de la caja fuerte de claves y la entrada de inicio | [Configuración](../03-modules/core-configuration.md#earshot_home-y-los-nombres-por-copia) |
| `CacheKey.For` | SHA-256 de los ajustes unidos con `\u001f`, primeros 16 caracteres hexadecimales → clave de las cachés de transcripción y diarización | [Helpers compartidos](../03-modules/core-shared.md#jsoncachefile-icachedata-y-cachekey) |

Dos valores reales de Earshot:

```
EarshotPaths.KernelObjectName("Run", @"C:\EarshotA")
  normalized: "C:\EARSHOTA"
  SHA-256:    9800038960192DE4FEAF242C6D412DA0AE586CF08BF224DCE1E493DB207061E0
  name:       Local\Earshot.Run.9800038960192DE4

CacheKey.For("model", "pt", null)
  input:      "model" + U+001F + "pt" + U+001F + ""
  result:     A58671AD14EE9862          (pinned by a test: old caches stay valid)
```

## 🧪 Pruébalo

Calcula el hash de un archivo con PowerShell (cualquier archivo; este es inofensivo):

```powershell
Get-FileHash -Algorithm SHA256 $env:WINDIR\notepad.exe
```

Comprueba una release de Earshot descargada como lo hace `UpdateService` (antes, descarga los dos archivos de la
página de la release en una carpeta):

```powershell
$expected = (Get-Content .\earshot-win-x64.exe.sha256 -Raw).Split(' ', [StringSplitOptions]::RemoveEmptyEntries)[0]
$actual = (Get-FileHash .\earshot-win-x64.exe -Algorithm SHA256).Hash
if ($actual -ieq $expected) { 'OK: the file matches its published checksum' } else { 'MISMATCH: do not run it' }
```

Observa el efecto avalancha y los nombres por carpeta de Earshot con un pequeño programa en C#. Guárdalo como
`hash.cs` y ejecuta `dotnet run hash.cs` (.NET 10 o posterior):

```csharp
using System.Security.Cryptography;
using System.Text;

static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

Console.WriteLine(Hex("abc"));
Console.WriteLine(Hex("abd"));

// Same rule as EarshotPaths.InstanceName:
string home = @"C:\EarshotA";
string normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
Console.WriteLine(@"Local\Earshot.Run." + Convert.ToHexString(hash, 0, 8));

// Feeding pieces gives the same hash as feeding everything:
using var incremental = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
incremental.AppendData("a"u8);
incremental.AppendData("bc"u8);
Console.WriteLine(Convert.ToHexStringLower(incremental.GetHashAndReset()));
```

La primera y la última línea son iguales; la segunda no comparte nada con ellas.

## Para profundizar

- 📚 [NIST FIPS 180-4, Secure Hash Standard](https://csrc.nist.gov/pubs/fips/180-4/upd1/final): la definición de
  SHA-256.
- 📚 [Clase `SHA256` (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.security.cryptography.sha256)
  y [`IncrementalHash`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.incrementalhash).
- 📚 [`Get-FileHash` (Microsoft Learn)](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-filehash).
- 📚 [RFC 6234](https://www.rfc-editor.org/rfc/rfc6234): US Secure Hash Algorithms, con código de ejemplo y vectores
  de prueba.
- 📚 [GitHub: verificar los artefactos de una release](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases):
  qué son una release y sus assets.

## Autoevaluación

1. ¿Por qué Earshot puede calcular el hash de una descarga de 3 GB sin leer el archivo una segunda vez?
   <details><summary>Respuesta</summary>SHA-256 procesa los datos bloque a bloque con un estado interno, así que a
   <code>IncrementalHash.AppendData</code> se le puede ir dando cada parte de 1 MB a medida que llega; el hash final
   es igual al hash del archivo entero.</details>
2. El archivo `.sha256` y el `.exe` vienen de la misma release de GitHub. ¿Contra qué protege compararlos, y contra
   qué no?
   <details><summary>Respuesta</summary>Detecta descargas truncadas o corruptas y cualquier cambio por el camino. No
   protege contra alguien que pueda publicar en la propia release, porque puede publicar un checksum que coincida;
   para eso hace falta una firma.</details>
3. ¿Por qué el commit `babb5a0` hizo que un checksum ilegible detuviera la actualización en lugar de saltarse la
   comprobación?
   <details><summary>Respuesta</summary>Si una página de error (por ejemplo, una página de límite de peticiones) en
   lugar del checksum significara "saltar", un atacante o un fallo podría desactivar la verificación simplemente
   haciendo ilegible el checksum. Una comprobación que no se puede hacer tiene que contar como fallida.</details>
4. `EarshotPaths.InstanceName` se queda solo con 8 de los 32 bytes. ¿Por qué es aceptable ahí pero no lo sería para
   verificar descargas?
   <details><summary>Respuesta</summary>Para dar nombre a un puñado de carpetas de datos, 64 bits hacen
   prácticamente imposible una colisión accidental. En seguridad, un atacante busca deliberadamente, y 64 bits
   están al alcance de cálculos grandes; hacen falta los 256 bits completos.</details>
5. ¿Cuál es la diferencia entre un checksum publicado y uno fijado en Earshot?
   <details><summary>Respuesta</summary>Un checksum publicado se descarga de la misma release que el archivo
   (actualizaciones). Un checksum fijado está escrito en el código fuente de Earshot (CUDA, llama.cpp, modelos de
   lenguaje), así que un atacante también tendría que cambiar el binario de Earshot ya instalado.</details>

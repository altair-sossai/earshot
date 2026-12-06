# Administrador de credenciales

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el Administrador de credenciales de Windows (Credential Manager) es una caja fuerte por usuario
> integrada en Windows donde un programa puede guardar un secreto (una contraseña, un token, una clave de API) con
> un nombre, cifrado por Windows con el inicio de sesión del usuario, y volver a leerlo después, de forma que el
> programa nunca tiene que guardar el secreto en sus propios archivos.

## El problema que resuelve

Earshot puede enviar reuniones a un proveedor de IA (Anthropic, OpenAI, Google). Para ello necesita la **clave de
API** del usuario: un string como `sk-…` que permite a cualquiera que lo tenga gastar el dinero del usuario en ese
proveedor. Earshot tiene que conservarla entre ejecuciones. ¿Dónde?

| Opción | Problema |
|---|---|
| En `config.json` | Texto plano. Se copia con las copias de seguridad, se sincroniza con carpetas en la nube, se pega en informes de bugs, lo puede leer cualquier cosa que lea el archivo. |
| En una variable de entorno | La heredan todos los procesos hijos; es visible en muchas herramientas; es fácil que se filtre a los logs. |
| Cifrada por Earshot con su propia clave | ¿Dónde guarda Earshot *esa* clave? El mismo problema, un nivel más abajo. |
| **Administrador de credenciales de Windows** | Cifrada por Windows con una clave derivada del inicio de sesión del usuario; guardada fuera de los archivos de la app; no viaja a otros equipos si se pide que no lo haga; el usuario puede ver y borrar las entradas en el Panel de control. |

El comentario de la clase `ApiKeyVault` lo llama "lo que Windows recomienda para las apps de escritorio".

## Analogía

> 💡 **Analogía.** Las cajas de seguridad de la recepción de un hotel. Le das al recepcionista un sobre con una
> etiqueta ("Earshot/openai"); el recepcionista lo guarda en una caja que solo se abre con la llave de tu habitación
> (tu inicio de sesión de Windows). Más tarde pides "Earshot/openai" y te lo devuelven. Los demás huéspedes (otros
> usuarios de Windows) no pueden abrir tu caja, y la caja no viaja contigo a otro hotel (otro equipo).
>
> Dónde deja de funcionar: cualquiera que ya esté **en tu habitación con tu llave** (un programa que se ejecuta como
> tú) también puede pedirle tu sobre al recepcionista. La caja fuerte protege frente a otras personas y otros
> equipos, no frente a un malware que se ejecuta como tú.

## Cómo funciona

### Credenciales, targets y blobs

Una **credencial** es un registro con, entre otros, estos campos:

| Campo | Significado | Valor de Earshot |
|---|---|---|
| `Type` | `CRED_TYPE_GENERIC` (1) para secretos de apps; los demás tipos son para inicios de sesión de Windows en servidores/dominios | `1` |
| `TargetName` | El nombre único con el que se busca | `Earshot/openai` |
| `CredentialBlob`, `CredentialBlobSize` | El propio secreto, como bytes (hasta 2,560 bytes para las credenciales genéricas) | Los bytes UTF-8 de la clave (como mucho 512 caracteres) |
| `Persist` | Cuánto tiempo vive y dónde: solo la sesión, el equipo local o enterprise (viaja con un perfil móvil) | `CRED_PERSIST_LOCAL_MACHINE` (2): "solo este equipo: nunca viaja" |
| `UserName` | Texto libre para las credenciales genéricas | el ID del proveedor |
| `Comment` | Texto libre | `Earshot: API key used to write meeting details` |

Windows guarda el blob **cifrado con DPAPI** (la Data Protection API), cuya clave se deriva del secreto de inicio de
sesión del usuario. Otro usuario de Windows en el mismo equipo no puede descifrarlo; copiar los archivos a otro
equipo tampoco sirve de nada.

### Las cuatro funciones Win32

Todas en `advapi32.dll`, llamadas desde C# con [P/Invoke](p-invoke.md):

| Función | Qué hace |
|---|---|
| `CredWriteW(ref CREDENTIALW, flags)` | Crea o **reemplaza** la credencial con ese target y ese tipo. |
| `CredReadW(target, type, flags, out PCREDENTIALW)` | Devuelve un puntero a una credencial reservada por Windows. Falla con `ERROR_NOT_FOUND` (1168) si no hay ninguna. |
| `CredDeleteW(target, type, flags)` | La borra; `ERROR_NOT_FOUND` si no había ninguna. |
| `CredFree(pointer)` | Libera la memoria que reservó `CredReadW`. **Hay que** llamarla. |

La `W` indica las versiones Unicode (UTF-16); Earshot declara `CharSet = CharSet.Unicode`.

### Ejemplo práctico: guardar y leer la clave de OpenAI de Earshot

De [`ApiKeyVault.Save`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs):

```csharp
key = key.Trim();
if (Problem(key) is { } problem) throw new ArgumentException(problem, nameof(key));

var blob = Encoding.UTF8.GetBytes(key);
var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
try
{
    var credential = new Credential
    {
        Type = CredTypeGeneric,                       // 1
        TargetName = TargetOf(provider),              // "Earshot/openai"
        Comment = "Earshot: API key used to write meeting details",
        CredentialBlobSize = (uint)blob.Length,
        CredentialBlob = handle.AddrOfPinnedObject(),
        Persist = CredPersistLocalMachine,            // 2
        UserName = provider,
    };
    if (!CredWriteW(ref credential, 0))
        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
}
finally
{
    CryptographicOperations.ZeroMemory(blob);
    handle.Free();
}
```

Paso a paso:

1. **Validar** primero la clave (`Problem`): no vacía, no más de 512 caracteres, sin espacios en blanco, caracteres
   de control ni caracteres no ASCII, al menos 16 caracteres. Las claves reales tienen entre 40 y 200 caracteres
   ASCII (el comentario del código).
2. **Codificar** a bytes UTF-8. El blob son solo bytes; a Windows no le importa qué significan.
3. **Fijar** (pin) el array (`GCHandle.Alloc(…, Pinned)`) para que el recolector de basura no pueda moverlo mientras
   Windows lee de su dirección.
4. Llamar a `CredWriteW`. Si falla, `Marshal.GetLastWin32Error()` (habilitado por `SetLastError = true`) da el
   código de error de Windows.
5. **Poner a cero** el array de bytes después, para que esta copia de la clave no se quede en memoria hasta que el
   GC reutilice el espacio.

La lectura ([`ApiKeyVault.Read`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)) es la imagen especular:
`CredReadW` → `Marshal.PtrToStructure<Credential>` → copiar `CredentialBlobSize` bytes desde `CredentialBlob` →
decodificar UTF-8 → poner a cero la copia → **siempre** `CredFree` en un `finally`. `ERROR_NOT_FOUND` (1168)
significa "no hay clave" y devuelve `null`; cualquier otro error lanza `Win32Exception`.

```mermaid
sequenceDiagram
    participant A as App Earshot
    participant V as ApiKeyVault
    participant W as advapi32 (CredWriteW / CredReadW)
    participant D as Almacén DPAPI (por usuario)
    A->>V: Save("openai", "sk-…")
    V->>V: ¿Problem(key)? fija los bytes
    V->>W: CredWriteW("Earshot/openai", blob, LOCAL_MACHINE)
    W->>D: cifra con la clave de inicio de sesión del usuario
    V->>V: pone los bytes a cero
    Note over A,D: más tarde, en el proceso del grabador (mismo usuario)
    V->>W: CredReadW("Earshot/openai")
    W->>D: descifra
    W-->>V: puntero a CREDENTIALW
    V->>V: copia el blob → string, pone la copia a cero, CredFree
```

### Una entrada por proveedor, por copia de Earshot

El nombre del target es `{prefix}/{provider}`. El prefijo es `EarshotPaths.InstanceName("Earshot")`:

- normalmente solo `Earshot` → `Earshot/anthropic`, `Earshot/openai`, `Earshot/google`;
- con `EARSHOT_HOME` definido (una copia portable o de prueba), `Earshot.` más 16 caracteres hexadecimales del
  SHA-256 de la ruta completa de la carpeta home → por ejemplo `Earshot.3F2A9C0D1B7E4A55/openai` (hash
  *ilustrativo*).

Así, una copia de prueba nunca ve, sobrescribe ni borra las claves reales
([Variables de entorno](environment-variables.md), [Hash criptográfico](cryptographic-hash.md)). Las pruebas
unitarias usan su propio prefijo, `EarshotTests.<12 hex>`, y eliminan sus entradas al terminar.

### Mostrar una clave sin mostrarla

La UI y la CLI nunca muestran entera una clave guardada. `Hint` devuelve `…` y los **4 últimos caracteres**
(`…x9F2`), suficiente para reconocer de qué clave se trata:

```csharp
public string? Hint(string provider) => Read(provider) is { Length: > 4 } key ? "…" + key[^4..] : null;
```

`TryHint` hace lo mismo pero devuelve `null` si no se puede leer el Administrador de credenciales, para los lugares
que solo muestran un estado.

### Contra qué no protege

La propia observación de la clase: "Como cualquier almacén de secretos de escritorio, no protege una clave frente a
un programa malicioso que ya se está ejecutando como el mismo usuario." Cualquier proceso que se ejecute como tú
puede llamar a `CredReadW` con el mismo target. Por eso Earshot añade otras capas: la clave solo se envía al propio
host HTTPS del proveedor, nunca se escribe en el log y se elimina de los mensajes de error; y el README aconseja un
**límite de gasto** en el sitio del proveedor.

> ⚠️ **Cuidado.** Un `string` de .NET no se puede poner a cero. `ApiKeyVault` pone a cero sus buffers de bytes,
> pero la clave que devuelve `Read` es un `string` que vive hasta que el recolector de basura lo recupera, y los
> clientes de los SDK guardan su propia copia. Poner a cero reduce las copias; no las elimina.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) ([Plataforma](../03-modules/core-platform.md)) | El único código que llama a `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree`. `Save`, `Read`, `Has`, `Hint`, `TryHint`, `Remove`, `Problem`, `TargetOf`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Lee la clave del proveedor al principio de un lote; `Problem` usa `Has` para decir "no hay clave de API de …". |
| [`ApiKeySection`](../../../../src/Earshot.App/ViewModels/AiSections.cs) ([Páginas de la aplicación](../03-modules/app-pages.md)) | El único lugar donde se **guarda** una clave: desde el cuadro de contraseña de la página Resúmenes con IA; después la prueba; la elimina tras una confirmación. |
| [`DetailsKeyCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details key`: lista las pistas (hints) y los nombres de target, prueba (`--test`), elimina (`--remove`). **Nunca añade**: las claves escritas en una línea de comandos acaban en el historial del shell. |
| [`DetailsModelsCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | Muestra `key …x9F2` o `no key` por proveedor. |
| [`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Da a una copia con su propio `EARSHOT_HOME` su propio prefijo. |
| [`TestVault`](../../../../tests/Earshot.Tests/Support/TestVault.cs) | La caja fuerte de las pruebas, con un prefijo aleatorio, que se limpia en `Dispose`. |

## 🧪 Pruébalo

> 🧪 **Lista las credenciales genéricas** (las tuyas, incluidas las de Earshot si guardaste una clave) en PowerShell:
>
> ```powershell
> cmdkey /list | Select-String -Context 0,3 "Earshot"
> ```
>
> O abre **Panel de control → Administrador de credenciales → Credenciales de Windows → Credenciales genéricas**.

> 🧪 **Escribe, lee y borra una credencial de demostración** con la misma API que usa Earshot. Usa su propio nombre
> de target, `EarshotWikiDemo/test`, así que nunca toca las entradas de Earshot. Guárdalo como `cred.cs` y ejecuta
> `dotnet run cred.cs`:
>
> ```csharp
> using System.ComponentModel;
> using System.Runtime.InteropServices;
> using System.Text;
>
> const string Target = "EarshotWikiDemo/test";
> var secret = Encoding.UTF8.GetBytes("demo-secret-0123456789");
> var pin = GCHandle.Alloc(secret, GCHandleType.Pinned);
> try
> {
>     var c = new Credential { Type = 1, TargetName = Target, CredentialBlobSize = (uint)secret.Length,
>                              CredentialBlob = pin.AddrOfPinnedObject(), Persist = 2, UserName = "demo" };
>     if (!CredWriteW(ref c, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
> }
> finally { pin.Free(); }
>
> if (CredReadW(Target, 1, 0, out var p))
> {
>     var read = Marshal.PtrToStructure<Credential>(p);
>     var bytes = new byte[read.CredentialBlobSize];
>     Marshal.Copy(read.CredentialBlob, bytes, 0, bytes.Length);
>     CredFree(p);
>     Console.WriteLine($"Read back: {Encoding.UTF8.GetString(bytes)}");
> }
>
> Console.WriteLine("Look for it with 'cmdkey /list', then press Enter to delete it.");
> Console.ReadLine();
> Console.WriteLine(CredDeleteW(Target, 1, 0) ? "Deleted." : $"Not deleted (error {Marshal.GetLastWin32Error()}).");
> Console.WriteLine(CredReadW(Target, 1, 0, out _) ? "Still there?!" : $"Gone: error {Marshal.GetLastWin32Error()} (1168 = not found).");
>
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredWriteW(ref Credential credential, uint flags);
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredReadW(string target, uint type, uint flags, out nint credential);
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredDeleteW(string target, uint type, uint flags);
> [DllImport("advapi32.dll")]
> static extern void CredFree(nint buffer);
>
> [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
> struct Credential
> {
>     public uint Flags; public uint Type; public string TargetName; public string? Comment; public long LastWritten;
>     public uint CredentialBlobSize; public nint CredentialBlob; public uint Persist; public uint AttributeCount;
>     public nint Attributes; public string? TargetAlias; public string? UserName;
> }
> ```
>
> El struct es el mismo que el de Earshot: `LastWritten` es un `FILETIME` de Windows (dos mitades de 32 bits),
> declarado como un único `long`.

## Para profundizar

- 📚 [CredWriteW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew),
  [CredReadW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credreadw),
  [CREDENTIALW](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) (tipos, valores de
  persist, límite de tamaño del blob) en Microsoft Learn.
- 📚 [Data Protection API (DPAPI)](https://learn.microsoft.com/dotnet/standard/security/how-to-use-data-protection).
- 📚 [`cmdkey`](https://learn.microsoft.com/windows-server/administration/windows-commands/cmdkey).
- Relacionado: [P/Invoke](p-invoke.md), [Variables de entorno](environment-variables.md),
  [Modelo de amenazas](../06-security-and-privacy/01-threat-model.md).

## Autoevaluación

1. ¿Por qué Earshot guarda las claves de API en el Administrador de credenciales y no en `config.json`?
   <details><summary>Respuesta</summary>`config.json` es texto plano que se copia, se sincroniza y se comparte. El
   Administrador de credenciales guarda la clave cifrada por Windows (DPAPI) para este usuario, fuera de los
   archivos de Earshot, solo en este equipo, y permite al usuario verla y borrarla.</details>

2. ¿Qué significa `CRED_PERSIST_LOCAL_MACHINE`, y por qué lo eligió Earshot?
   <details><summary>Respuesta</summary>La credencial persiste entre inicios de sesión en este equipo, pero no viaja
   con un perfil móvil a otros equipos. El comentario de Earshot: "solo este equipo: nunca viaja a otros equipos con
   el perfil".</details>

3. ¿Por qué `Save` fija el array de bytes antes de llamar a `CredWriteW`, y lo pone a cero después?
   <details><summary>Respuesta</summary>Fijarlo impide que el recolector de basura mueva el array mientras Windows
   lee de su dirección. Ponerlo a cero elimina esa copia de la clave de la memoria en lugar de dejarla ahí hasta que
   el GC reutilice el espacio.</details>

4. Una copia de prueba de Earshot se ejecuta con `EARSHOT_HOME=C:\Temp\earshot-dev`. ¿Puede leer la clave de OpenAI
   del Earshot instalado?
   <details><summary>Respuesta</summary>No a través de Earshot: su prefijo pasa a ser `Earshot.<16 hex del SHA-256
   de la ruta>`, así que busca `Earshot.XXXX…/openai`, no `Earshot/openai`. (Cualquier programa que se ejecute como
   el mismo usuario podría leer igualmente cualquiera de las dos entradas con `CredReadW` directamente.)</details>

5. ¿Contra qué *no* protege el Administrador de credenciales?
   <details><summary>Respuesta</summary>Contra un programa malicioso que ya se está ejecutando como el mismo usuario:
   puede llamar a `CredReadW` para el mismo target. Por eso Earshot además restringe adónde se envía la clave, nunca
   la escribe en el log, y el README recomienda un límite de gasto.</details>

6. ¿Por qué `earshot details key` puede eliminar y probar claves pero no añadirlas?
   <details><summary>Respuesta</summary>Una clave escrita como argumento de línea de comandos se queda en el
   historial del shell y es visible en la lista de procesos; el cuadro de contraseña de la app evita las dos cosas
   (el comentario de `DetailsKeyCommand`: "para que queden fuera del historial del shell y de la vista de otros
   programas").</details>

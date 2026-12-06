# P/Invoke

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** P/Invoke ("platform invoke", invocación de plataforma) permite que C# llame a una función
> exportada por una DLL nativa de Windows (`kernel32.dll`, `user32.dll`...) declarándola con `[DllImport]`, mientras
> .NET convierte los argumentos entre sus formas administrada y nativa (*marshaling*).

## El problema que resuelve

.NET cubre la mayor parte de lo que necesita un programa, pero no todo lo que puede hacer Windows. Earshot necesita
unas cuantas funciones de Windows que no tienen API en .NET:

- atar la vida de un proceso hijo a la suya (un **job object**);
- saber cuándo se cierra la ventana de la consola, para poder terminar la grabación;
- registrar un **atajo de teclado global** para las capturas de pantalla;
- dejar que otro proceso pase al primer plano;
- guardar claves de API en el **Administrador de credenciales**;
- leer títulos de ventanas y encontrar el padre de un proceso.

Esas funciones existen como funciones de C en DLL de Windows. P/Invoke es el puente hacia ellas.

## Analogía

> 💡 **Analogía.** Llamar a una función nativa es como telefonear a una oficina en el extranjero a través de un
> intérprete. Dices lo que quieres en C#; el intérprete (el marshaler) traduce nombres, números y texto al formato
> de la otra oficina y traduce la respuesta de vuelta. Tienes que decirle al intérprete el formato exacto que espera
> el otro lado (disposición de los structs, codificación de las cadenas, el tamaño de un "sí/no").
>
> Dónde deja de funcionar: un intérprete real preguntaría si algo suena raro. El marshaler no: dale una declaración
> incorrecta y el programa lee basura o se cae, sin ningún error útil.

## Cómo funciona

### Una declaración

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);
```

| Parte | Significado |
|---|---|
| `[DllImport("kernel32.dll")]` | La DLL que exporta la función. .NET la carga en la primera llamada. |
| `static extern` | Sin cuerpo en C#: el cuerpo es la función nativa. |
| Nombre del método | Debe coincidir con el nombre exportado, salvo que se indique `EntryPoint = "..."`. |
| `nint` (o `IntPtr`) | Un entero del tamaño de un puntero: el tipo adecuado para los handles (`HANDLE`, `HWND`). |
| `SetLastError = true` | Justo después de la llamada, .NET guarda el código de "último error" de Windows, para que `Marshal.GetLastWin32Error()` pueda leerlo. |
| `[return: MarshalAs(UnmanagedType.Bool)]` | La función nativa devuelve un `BOOL` de 4 bytes (0 o distinto de 0); se convierte a `bool` de C#. |

### Llamarla

```mermaid
sequenceDiagram
    participant CS as "Código C#"
    participant M as "Marshaler (stub)"
    participant DLL as "kernel32.dll"
    CS->>M: AssignProcessToJobObject(job, process.Handle)
    M->>M: copia/convierte los argumentos
    M->>DLL: llamada nativa
    DLL-->>M: BOOL (int)
    M->>M: guarda el último error (SetLastError = true)
    M-->>CS: bool
```

### Cadenas

Las funciones de Windows suelen venir en dos versiones: `...A` (ANSI) y `...W` (UTF-16, "wide"). Earshot siempre usa
la versión wide, ya sea por el nombre o con `CharSet.Unicode`:

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

// WindowTitleSource.cs
[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
```

Un `string` entra como una cadena nativa de solo lectura. Para recibir texto **de vuelta**, se pasa un
`StringBuilder` con capacidad suficiente: el código nativo escribe en su buffer.

### Structs

Cuando una función nativa recibe un struct, el struct de C# debe tener **los mismos campos, en el mismo orden, con
los mismos tamaños**. `[StructLayout(LayoutKind.Sequential)]` le dice a .NET que mantenga el orden tal como está
escrito:

```csharp
// ChildProcessJob.cs
[StructLayout(LayoutKind.Sequential)]
private struct BasicLimitInformation
{
    public long PerProcessUserTimeLimit;
    public long PerJobUserTimeLimit;
    public uint LimitFlags;
    public nuint MinimumWorkingSetSize;
    public nuint MaximumWorkingSetSize;
    public uint ActiveProcessLimit;
    public nuint Affinity;
    public uint PriorityClass;
    public uint SchedulingClass;
}
```

Esto refleja `JOBOBJECT_BASIC_LIMIT_INFORMATION` campo a campo: `LARGE_INTEGER` → `long`, `DWORD` → `uint`,
`SIZE_T` / `ULONG_PTR` → `nuint`. Luego `ExtendedLimitInformation` lo anida, junto con `IoCounters` y cuatro campos
de memoria `nuint`, exactamente como `JOBOBJECT_EXTENDED_LIMIT_INFORMATION`.

### Ejemplo completo: activar "matar al cerrar el job"

`SetInformationJobObject` recibe un puntero sin tipo y una longitud, así que Earshot copia él mismo el struct a
memoria nativa:

```csharp
// ChildProcessJob.cs, Create
var job = CreateJobObjectW(0, null);
if (job == 0)
{
    return 0;
}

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

return job; // never closed: Windows closes it when Earshot exits, which kills the children
```

Línea a línea:

1. `CreateJobObjectW(0, null)`: sin atributos de seguridad, sin nombre. Devuelve un handle, o 0 si falla.
2. Rellenar el struct: solo `LimitFlags = KillOnJobClose` (`0x2000`, `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
3. `Marshal.SizeOf<T>()`: el tamaño **nativo** del struct, que Windows compara con el argumento de longitud.
4. `AllocHGlobal` + `StructureToPtr`: copiar el struct a memoria no administrada que el GC no moverá.
5. `JobObjectExtendedLimitInformation = 9`: el número de "clase de información" de los headers de Windows.
6. `FreeHGlobal` en el `finally`: el GC nunca libera la memoria no administrada.
7. Si falla, `CloseHandle(job)` para no perderlo. Si tiene éxito, el handle se conserva durante toda la vida del
   proceso.

### Fijar memoria administrada

La alternativa a copiar es **fijar** (pinning): decirle al GC que no mueva un array mientras el código nativo lo lee.
`ApiKeyVault` fija los bytes de la clave mientras `CredWriteW` los lee, y los borra justo después:

```csharp
// ApiKeyVault.cs, Save (shortened)
var blob = Encoding.UTF8.GetBytes(key);
var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
try
{
    var credential = new Credential
    {
        // ...
        CredentialBlobSize = (uint)blob.Length,
        CredentialBlob = handle.AddrOfPinnedObject(),
        // ...
    };
    if (!CredWriteW(ref credential, 0))
    {
        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
    }
}
finally
{
    CryptographicOperations.ZeroMemory(blob);
    handle.Free();
}
```

`SetLastError = true` en `CredWriteW` es lo que hace que `Marshal.GetLastWin32Error()` tenga sentido aquí: sin él,
una llamada posterior hecha por el runtime podría sobrescribir el último error de Windows.

### Callbacks: código nativo que llama a C#

Algunas funciones te llaman **a ti** de vuelta. Pasas un delegado de C#; el marshaler le da al código nativo un
puntero a función hacia un stub que llama al delegado.

La pregunta crucial es **durante cuánto tiempo** conserva el código nativo ese puntero:

| Función | Conserva el puntero | Qué hace Earshot |
|---|---|---|
| `EnumWindows(callback, 0)` (`WindowTitleSource`) | Solo durante la llamada | Pasa una lambda directamente. No puede ser recolectada mientras `EnumWindows` se ejecuta. |
| `SetConsoleCtrlHandler(handler, true)` (`ConsoleWindow`) | Hasta que se quita; se llama más tarde desde otro thread | Guarda el delegado en un **campo estático** para que viva tanto como el proceso. |

```csharp
// ConsoleWindow.cs
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

private delegate bool HandlerRoutine(int controlType);

public static void OnClose(Action onClose)
{
    _closeHandler = controlType =>
    {
        // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
        if (controlType is 2 or 5 or 6)
        {
            onClose();
            return true;
        }

        return false;
    };
    SetConsoleCtrlHandler(_closeHandler, true);
}
```

Sin el campo estático, nada en .NET haría referencia al delegado después de que `OnClose` vuelva. El GC podría
recolectarlo y, cuando el usuario cerrara la ventana, Windows llamaría a memoria liberada: una caída en el peor
momento posible.

### Ventanas solo de mensajes: recibir mensajes de Windows

`RegisterHotKey` no recibe un callback; publica un mensaje `WM_HOTKEY` en una ventana. `ScreenshotHotkey` crea una
**ventana solo de mensajes** invisible (padre `HWND_MESSAGE` = `-3`) con el `NativeWindow` de Windows Forms, y
ejecuta un bucle de mensajes en su thread STA:

```csharp
// ScreenshotHotkey.cs (shortened)
if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
{
    var message = $"The screenshot shortcut {_hotkey} is already used by another app. ...";
    // ... log and notify, then return
}

// HotkeyWindow : NativeWindow
protected override void WndProc(ref Message m)
{
    if (m.Msg == WmHotkey && m.WParam == HotkeyId)
    {
        _pressed();
        return;
    }

    base.WndProc(ref m);
}
```

Consulta [Atajos de teclado globales](global-hotkeys.md) y [Bucle de mensajes y STA](message-loop-and-sta.md).

### Una línea con un gran efecto

```csharp
// FrontWindow.cs
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY
```

Windows solo permite traer una ventana al frente al proceso con el que el usuario acaba de interactuar. Cuando
vuelves a abrir Earshot, el proceso nuevo (que recibió tu clic) llama a esto antes de señalizar el evento Show de la
ventana abierta, para que esa ventana pueda pasar al frente en lugar de solo parpadear en la barra de tareas.

### Por dentro: el stub, y por qué el trimming no lo rompe

En la primera llamada, el runtime genera un pequeño **stub de marshaling** para cada `DllImport`: código que
convierte los argumentos, llama a la función nativa, guarda el último error y convierte el resultado. La CLI se
publica con trimming y ReadyToRun (consulta [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md)); el
trimmer conserva los métodos `DllImport` porque el código hace referencia a ellos. Las versiones más nuevas de .NET
también ofrecen `[LibraryImport]`, que genera el stub en tiempo de compilación; Earshot no lo usa (las 44
declaraciones nativas son `DllImport`).

## Dónde aparece en Earshot

| Clase | DLL | Funciones | Por qué |
|---|---|---|---|
| [`ChildProcessJob`](../03-modules/core-platform.md) | kernel32 | `CreateJobObjectW`, `SetInformationJobObject`, `AssignProcessToJobObject`, `CloseHandle` | `llama-server.exe` muere con Earshot. |
| [`ConsoleWindow`](../03-modules/cli-program-and-commands.md) | kernel32, user32 | `SetConsoleCtrlHandler`, `Get/SetConsoleMode`, `GetConsoleWindow`, `SetForegroundWindow`... | Manejador de cierre, evitar el congelamiento de QuickEdit, traer el panel de la terminal al frente. |
| [`FrontWindow`](../03-modules/core-platform.md) | user32 | `AllowSetForegroundWindow` | Dejar que la ventana abierta pase al frente. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md) | user32 | `RegisterHotKey`, `UnregisterHotKey`, `SetThreadDpiAwarenessContext` | El atajo global de captura de pantalla, en píxeles físicos. |
| [`WindowCapture`, `CaptureFeedback`](../03-modules/cli-screenshots.md) | user32, gdi32, dwmapi | Límites de la ventana, copia de la pantalla, el contorno de la captura | Capturas de pantalla. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | advapi32 | `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree` | Claves de API en el Administrador de credenciales. |
| [`WindowTitleSource`](../03-modules/core-detection.md) | user32 | `EnumWindows`, `GetWindowTextW`, `GetWindowThreadProcessId`... | El título de la reunión a partir de los títulos de las ventanas. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md) | kernel32, ntdll | `OpenProcess`, `QueryFullProcessImageNameW`, `NtQueryInformationProcess` | Encontrar el exe de un proceso y su padre (p. ej., la app dueña de una sesión de audio de WebView2). `OpenProcess` se declara devolviendo un `SafeProcessHandle`, así que `using var handle = OpenProcess(...)` lo cierra incluso si hay excepciones. |

El audio (WASAPI) también es nativo, pero es **COM**, al que se llega a través del interop de NAudio, no a través de
`DllImport`. Consulta [COM interop](com-interop.md).

## 🧪 Pruébalo

Llama a dos funciones inofensivas de Windows desde C#. Guárdalo como `app.cs` y ejecuta `dotnet run app.cs`:

```csharp
using System.Runtime.InteropServices;
using System.Text;

// 1. A simple call with a string coming back.
var title = new StringBuilder(256);
var console = GetConsoleWindow();
GetWindowText(console, title, title.Capacity);
Console.WriteLine($"Console window handle: 0x{console:X}, title: '{title}'");

// 2. SetLastError: ask for a job object that does not exist, read the error code.
var job = OpenJobObjectW(0x1F001F, false, @"Local\EarshotWikiDemo.NoSuchJob");
Console.WriteLine($"OpenJobObject returned {job}, last error {Marshal.GetLastWin32Error()} (2 = not found)");

// 3. A callback used only during the call.
var count = 0;
EnumWindows((_, _) => { count++; return true; }, 0);
Console.WriteLine($"Top-level windows: {count}");

[DllImport("kernel32.dll")] static extern nint GetConsoleWindow();

[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
static extern int GetWindowText(nint window, StringBuilder text, int maxCount);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
static extern nint OpenJobObjectW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
static extern bool EnumWindows(EnumProc callback, nint parameter);

delegate bool EnumProc(nint window, nint parameter);
```

Ahora quita `SetLastError = true` de `OpenJobObjectW` y vuelve a ejecutarlo: puede que el código de error ya no sea
fiable.

> ⚠️ **Cuidado.** No experimentes con `SetConsoleCtrlHandler` sin mantener vivo el delegado, y nunca pruebes
> `AssignProcessToJobObject` con un proceso que te importe: cuando tu demo termine, el job lo matará.

## Para profundizar

- 📚 [Platform Invoke (P/Invoke)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke): .NET.
- 📚 [Type marshaling](https://learn.microsoft.com/dotnet/standard/native-interop/type-marshalling) y
  [Native interop best practices](https://learn.microsoft.com/dotnet/standard/native-interop/best-practices).
- 📚 [Source-generated P/Invokes (`LibraryImport`)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke-source-generation).
- 📚 [`JOBOBJECT_EXTENDED_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information),
  [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler),
  [`RegisterHotKey`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey).
- En esta wiki: [Job objects](job-objects.md), [Administrador de credenciales](credential-manager.md),
  [Atajos de teclado globales](global-hotkeys.md), [Consola y terminal](console-and-terminal.md), [COM interop](com-interop.md).

## Autoevaluación

1. ¿Por qué `_closeHandler` es un campo estático en `ConsoleWindow`, mientras que `WindowTitleSource` pasa una
   lambda directamente a `EnumWindows`?
   <details><summary>Respuesta</summary>`SetConsoleCtrlHandler` conserva el puntero a función y lo llama más tarde,
   desde otro thread; el delegado debe seguir vivo, o el GC puede recolectarlo. `EnumWindows` solo llama de vuelta
   durante la llamada, mientras la lambda sigue referenciada.</details>

2. ¿Qué hace `SetLastError = true`, y por qué lo necesita `ApiKeyVault`?
   <details><summary>Respuesta</summary>Hace que .NET guarde el código de último error de Windows justo después de
   la llamada, antes de que otro código pueda sobrescribirlo. `ApiKeyVault` lo lee con
   `Marshal.GetLastWin32Error()` para distinguir "no encontrado" de errores reales.</details>

3. ¿Por qué `ChildProcessJob` usa `Marshal.AllocHGlobal` y `StructureToPtr` en lugar de pasar el struct?
   <details><summary>Respuesta</summary>`SetInformationJobObject` recibe un puntero sin tipo más una longitud (una
   sola función para muchas clases de información). Earshot copia el struct a memoria no administrada, pasa su
   dirección y su tamaño nativo, y lo libera en el `finally`.</details>

4. ¿Qué pasa si falta un campo en `BasicLimitInformation`?
   <details><summary>Respuesta</summary>El tamaño nativo y los desplazamientos de los campos posteriores serían
   incorrectos. Windows rechazaría la longitud o leería los flags del lugar equivocado; ninguna comprobación del
   compilador ni del runtime lo detectaría.</details>

5. ¿Por qué `ApiKeyVault` fija los bytes de la clave y luego los pone a cero?
   <details><summary>Respuesta</summary>Fijarlos impide que el GC mueva el array mientras `CredWriteW` lo lee a
   través de un puntero crudo. Ponerlos a cero elimina el secreto de la memoria en cuanto Windows lo tiene.</details>

6. ¿Por qué `FrontWindow` llama a `AllowSetForegroundWindow(-1)` antes de señalizar?
   <details><summary>Respuesta</summary>Windows solo permite fijar la ventana en primer plano al proceso que recibió
   la entrada del usuario. El proceso nuevo recibió el clic, así que cede ese derecho a cualquier proceso
   (`ASFW_ANY`), y la ventana ya abierta puede pasar al frente.</details>

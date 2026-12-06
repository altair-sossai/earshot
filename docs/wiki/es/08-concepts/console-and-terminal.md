# Consola y terminal

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un programa de consola de Windows habla con una *consola* (una pantalla de texto con un buffer
> de entrada y modos, alojada por conhost o por Windows Terminal) a través de tres streams estándar, y se le puede
> avisar de Ctrl+C, del cierre de la ventana o del apagado de Windows mediante *eventos de control*.

## El problema que resuelve

`earshot.exe` es un programa de consola, pero uno poco habitual. Puede:

- mostrar un panel en vivo que se redibuja cada segundo en un terminal;
- ejecutarse durante horas sin ninguna ventana (el grabador en segundo plano);
- que el usuario lo cierre con la ✕ de la ventana mientras graba, y aun así guardar el audio;
- arrancarlo un agente de IA que habla con él por stdin/stdout (`earshot mcp`), donde una sola línea de texto suelta
  rompería el protocolo;
- ejecutarlo las pruebas, que necesitan texto plano sin colores.

Cada una de estas cosas depende de cómo funciona la consola de Windows. Esta página da el modelo que hay detrás.

## Analogía

> 💡 **Analogía.** La consola es una **máquina de escribir compartida con un panel de control**. El programa escribe
> en el papel (stdout/stderr) y lee del teclado (stdin). El panel de control tiene interruptores (los *modos* de la
> consola, como QuickEdit) y un teléfono rojo (los eventos de control) que suena cuando alguien pulsa Ctrl+C o quiere
> tirar la máquina de escribir. Windows Terminal es una sala más nueva y más bonita que contiene la misma máquina.
> Dónde deja de funcionar: varios programas pueden compartir una consola a la vez (un shell y el programa que
> arrancó), así que los interruptores y el papel son compartidos, y cambiar un interruptor afecta a todos los que
> están en esa máquina.

## Cómo funciona

### Programas de consola y programas GUI

Todo `.exe` de Windows está marcado con uno de dos *subsistemas*:

| Subsistema | Ajuste de .NET | Arrancado desde el Explorador | Arrancado desde un terminal |
|---|---|---|---|
| Consola | `<OutputType>Exe</OutputType>` | Recibe una ventana de consola nueva | Comparte la consola del terminal; el shell lo espera |
| GUI | `<OutputType>WinExe</OutputType>` | Sin consola | El shell no lo espera; sin consola asociada |

`earshot.exe` es un programa de consola (`src/Earshot.Cli/Earshot.Cli.csproj` dice `<OutputType>Exe</OutputType>`),
aunque también muestra un icono junto al reloj. La app de escritorio (`Earshot.App`) es un programa GUI.

Para ejecutar un programa de consola **sin** ventana, su proceso padre pasa `CREATE_NO_WINDOW`. En .NET eso es
`ProcessStartInfo.CreateNoWindow = true` con `UseShellExecute = false`. Earshot lo hace para el grabador en segundo
plano, y lo marca con una variable de entorno para que sepa su papel:

```csharp
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
};
// ...
info.Environment[Variable] = "1";
```

(`BackgroundMode.CreateStartInfo`; `Variable` es `"EARSHOT_BACKGROUND"`.)

### conhost y Windows Terminal

El **console host** (`conhost.exe`) es la clásica ventana negra. Es dueño del buffer de pantalla, del buffer de
entrada y de los modos. **Windows Terminal** es una app aparte que aloja consolas a través de una *pseudo consola*
(ConPTY). Por compatibilidad, toda consola sigue teniendo un handle de ventana de consola (`GetConsoleWindow`). En
Windows Terminal esa ventana es una sustituta oculta, **propiedad** de la ventana real del terminal. El
`BringToFront` de Earshot maneja los dos casos:

```csharp
var owner = GetWindow(console, 4); // GW_OWNER
var window = owner != IntPtr.Zero ? owner : console;
if (IsIconic(window))
{
    ShowWindow(window, 9); // SW_RESTORE
}

SetForegroundWindow(window);
```

`SetForegroundWindow` solo funciona si Windows lo permite (un proceso no puede robar el foco a su antojo). El proceso
que pide el panel llama primero a `AllowSetForegroundWindow(ASFW_ANY)` (`FrontWindow.AllowAnyToTakeForeground`) para
que la copia en ejecución pueda pasar al frente.

### Streams estándar y redirección

Todo proceso tiene stdin, stdout y stderr. Apuntan a la consola, o a un archivo o una pipe si quien lo llamó los
**redirigió**. .NET te lo dice: `Console.IsInputRedirected`, `Console.IsOutputRedirected`. Earshot lo usa para decidir
si hay una persona delante:

```csharp
public static bool Interactive => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;
```

(de `Ui`). Sin persona, se omiten las preguntas y no se dibuja el panel en vivo. `earshot mcp` va más allá: si stdin
**no** está redirigido, es que lo arrancaron a mano, así que muestra cómo conectar un agente; si lo está, "stdout
lleva solo el protocolo: no se puede escribir nada más en él" (consulta [JSON-RPC y MCP](json-rpc-and-mcp.md)).

### Codificación

La consola tiene su propia *página de códigos*. Earshot pone UTF-8 al arrancar para que los nombres y los símbolos
"✗"/"✓" lleguen intactos:

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
```

(las primeras líneas de `Program.cs`). `false` significa "sin marca de orden de bytes" (BOM), que si no aparecería
como basura al principio de la salida redirigida.

### Secuencias de escape ANSI

Los colores, la negrita y los movimientos del cursor se envían como **secuencias de escape** dentro del texto:
`ESC [ 1 m` para negrita, `ESC [ 0 m` para restablecer, `ESC [ 2 J` para borrar. Las consolas modernas de Windows las
entienden (virtual terminal processing). Spectre.Console las escribe por ti (consulta
[apps de consola con Spectre](../02-fundamentals/09-console-apps-with-spectre.md)). Cuando la salida se captura, son
ruido. El ejecutor de pruebas de Earshot desactiva los colores y elimina lo que queda:

```csharp
start.Environment["EARSHOT_LANG"] = "en";
start.Environment["NO_COLOR"] = "1";
start.Environment["COLUMNS"] = "240";
// ...
// Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
return new CliResult(process.ExitCode, System.Text.RegularExpressions.Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
```

(`tests/Earshot.Tests/Support/CliRunner.cs`). `COLUMNS=240` le da a Spectre una consola virtual ancha para que las
tablas no se corten en mitad de una palabra.

### Modos de la consola y QuickEdit

`GetConsoleMode`/`SetConsoleMode` leen y cambian flags del buffer de entrada. **QuickEdit** (`0x0040`) permite al
usuario seleccionar texto con el ratón. Mientras hay una selección activa, la consola **detiene** las escrituras del
programa, así que cualquier thread que escriba en la consola se bloquea. Para un panel en vivo, eso es una
congelación. Earshot lo desactiva al arrancar:

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`EnableExtendedFlags` (`0x0080`) tiene que estar activado para que se tenga en cuenta el bit de QuickEdit. El modo no
se restaura al salir, y la consola se comparte con el shell, así que en una ventana clásica de conhost QuickEdit
sigue desactivado después de un comando `earshot`. Windows Terminal gestiona él mismo la selección con el ratón.

### Eventos de control: Ctrl+C, cierre, cierre de sesión, apagado

La consola envía **eventos de control** a todos los procesos asociados a ella:

| Valor | Evento | Cuándo |
|---|---|---|
| 0 | `CTRL_C_EVENT` | El usuario pulsa Ctrl+C |
| 1 | `CTRL_BREAK_EVENT` | El usuario pulsa Ctrl+Break (Ctrl+Pausa) |
| 2 | `CTRL_CLOSE_EVENT` | Se cierra la ventana de la consola |
| 5 | `CTRL_LOGOFF_EVENT` | El usuario cierra sesión (consulta la salvedad más abajo) |
| 6 | `CTRL_SHUTDOWN_EVENT` | Windows se apaga (consulta la salvedad más abajo) |

**Ctrl+C** en .NET es `Console.CancelKeyPress`. Poner `e.Cancel = true` mantiene vivo el proceso para que el
programa pueda detenerse de forma limpia. Earshot lo envuelve en `CtrlCCancellation`, un `CancellationTokenSource` que
se cancela con Ctrl+C. Puede haber varios ámbitos abiertos a la vez: una pulsación cancela todos los ámbitos abiertos
y mantiene vivo el proceso; cuando ya no queda ninguno, la siguiente pulsación termina el proceso como de costumbre
(consulta [cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#ctrlccancellation) y
[async/await y cancelación](async-await-and-cancellation.md)).

**El cierre, el cierre de sesión y el apagado** necesitan el `SetConsoleCtrlHandler` de Win32. Windows llama al
manejador **en un thread nuevo** y, después de que devuelva `TRUE` (o tras un timeout de unos pocos segundos),
termina el proceso. El manejador de Earshot:

```csharp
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
```

El delegado se guarda en un campo estático "durante toda la vida del proceso (el sistema operativo lo llama desde
otro thread)". Si solo lo tuviera el código nativo, el recolector de basura podría liberarlo, y Windows llamaría a
memoria liberada.

`run` registra la acción:

```csharp
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
```

```mermaid
sequenceDiagram
    participant U as Usuario
    participant C as Consola
    participant H as Thread del manejador (nuevo)
    participant M as Código principal de Earshot
    U->>C: hace clic en ✕
    C->>H: CTRL_CLOSE_EVENT (2)
    H->>M: cts.Cancel()
    M->>M: detiene la grabación, finaliza los archivos WAV
    M-->>H: stopped.Set()
    H-->>C: return true (esperó 4 s como mucho)
    C->>C: termina el proceso
```

Una salvedad de la documentación de Microsoft: un proceso que carga `user32.dll` (cualquier ventana, icono junto al
reloj o WinForms) **no** recibe `CTRL_LOGOFF_EVENT` ni `CTRL_SHUTDOWN_EVENT` a través de este manejador; en su lugar
recibe mensajes de ventana (`WM_QUERYENDSESSION`, `WM_ENDSESSION`). El grabador con icono junto al reloj es uno de
esos procesos. Así que, en el apagado, Earshot también se apoya en su recuperación de grabaciones sin terminar
(consulta [Formato de archivo WAV](wav-file-format.md)). *No está verificado por ninguna prueba de este
repositorio.*

## Dónde aparece en Earshot

| Clase / archivo | Qué hace |
|---|---|
| `Program.cs` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md)) | Salida en UTF-8, `DisableQuickEdit`, título de la consola. |
| [`ConsoleWindow`](../03-modules/cli-background-and-tray.md#consolewindow) | QuickEdit, manejador de cierre, traer la ventana (o su terminal) al frente. |
| [`CtrlCCancellation`](../03-modules/cli-background-and-tray.md#ctrlccancellation) | Ctrl+C cancela todos los ámbitos de cancelación abiertos; si no hay ninguno, termina el proceso. |
| [`Ui`](../03-modules/cli-background-and-tray.md#ui) | `Interactive`: hay una persona solo si Spectre lo dice y stdin no está redirigido. |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md#backgroundmode) | Arranca el grabador sin ventana: `CreateNoWindow`, `EARSHOT_BACKGROUND=1`. |
| `RunCommand` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runcommand)) | Registra `OnClose`; pone `Console.Title` según el estado. |
| `McpCommand` | Reserva stdout para el protocolo; detecta un servidor arrancado a mano mediante `IsInputRedirected`. |
| `CliRunner` (pruebas) | `NO_COLOR`, `COLUMNS`, `EARSHOT_LANG`, elimina los códigos ANSI. |

## 🧪 Pruébalo

Observa la redirección y los códigos de salida desde PowerShell, con una carpeta de Earshot aparte para no tocar nada
real:

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-console-test"
earshot --version                      # to the console
earshot --version | Out-String         # stdout redirected into a pipe
earshot status --nonsense; $LASTEXITCODE   # strict parsing: an error and a non-zero exit code
$env:NO_COLOR = "1"; earshot --help    # no colours
Remove-Item Env:NO_COLOR, Env:EARSHOT_HOME
```

Y un programa diminuto (`dotnet run app.cs`) para observar los eventos de control:

```csharp
Console.CancelKeyPress += (_, e) => { e.Cancel = true; Console.WriteLine("Ctrl+C: cleaning up, not dying"); };
Console.WriteLine($"stdin redirected: {Console.IsInputRedirected}, stdout redirected: {Console.IsOutputRedirected}");
Console.WriteLine("Press Ctrl+C a few times, then close the window.");
while (true) Thread.Sleep(1000);
```

Prueba `echo hi | dotnet run app.cs` para ver `stdin redirected: True`. (Un ejemplo genérico, no el código de
Earshot.)

## Para profundizar

- 📚 [Consolas (Microsoft Learn)](https://learn.microsoft.com/windows/console/consoles)
- 📚 [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler) y [`HandlerRoutine`](https://learn.microsoft.com/windows/console/handlerroutine) (lee las observaciones sobre user32)
- 📚 [`SetConsoleMode`](https://learn.microsoft.com/windows/console/setconsolemode) (QuickEdit, extended flags, virtual terminal processing)
- 📚 [Secuencias de terminal virtual de la consola](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences)
- 📚 [Pseudo consola (ConPTY)](https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session)
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress)
- 📚 [NO_COLOR](https://no-color.org/)

## Autoevaluación

1. ¿Por qué el grabador en segundo plano no tiene ventana, aunque `earshot.exe` sea un programa de consola?
   <details><summary>Respuesta</summary>Se arranca con <code>CreateNoWindow = true</code> (<code>CREATE_NO_WINDOW</code>) y <code>UseShellExecute = false</code>.</details>
2. ¿Qué se congela cuando QuickEdit está activado y el usuario hace clic dentro de la consola, y por qué?
   <details><summary>Respuesta</summary>La consola detiene la salida mientras hay una selección activa, así que cualquier thread que escriba en ella (el panel) se bloquea hasta que termina la selección.</details>
3. ¿Por qué el delegado del manejador de cierre se guarda en un campo estático?
   <details><summary>Respuesta</summary>Después de <code>SetConsoleCtrlHandler</code> solo lo tiene el código nativo; sin una referencia administrada, el recolector de basura podría recogerlo y Windows llamaría a memoria liberada.</details>
4. ¿Qué hace Windows después de que el manejador de cierre devuelve `true`?
   <details><summary>Respuesta</summary>Termina el proceso. Por eso el manejador de Earshot espera primero (hasta 4 s) a que se detenga la grabación.</details>
5. ¿Por qué a `earshot mcp` le importa si stdin está redirigido?
   <details><summary>Respuesta</summary>Un stdin redirigido significa que lo arrancó un agente; entonces stdout solo puede llevar mensajes del protocolo. Si no está redirigido, lo arrancó una persona, así que muestra una ayuda en su lugar.</details>
6. En Windows Terminal, ¿qué ventana trae al frente `BringToFront`?
   <details><summary>Respuesta</summary>La propietaria de la ventana de consola oculta (<code>GetWindow(..., GW_OWNER)</code>), que es la propia ventana del terminal.</details>

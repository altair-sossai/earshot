# Apps de consola en Windows con Spectre.Console

[← WPF y MVVM](08-wpf-and-mvvm.md) · [Fundamentos](../README.md) · [Inicio](../README.md) · Siguiente: [Módulos →](../03-modules/README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

`earshot.exe` es un programa de consola con unos 40 comandos, un panel en vivo, barras de progreso, un asistente de
configuración interactivo y un modo oculto en segundo plano. Esta página enseña las piezas desde cero (qué es un
programa de consola en Windows, los argumentos, los códigos de salida, Ctrl+C), después la biblioteca sobre la que
se construye Earshot, **Spectre.Console** (dibujo) y **Spectre.Console.Cli** (comandos), y muestra dónde vive cada
idea en el código.

> 📖 **Desde cero:** [Consola y terminal](../08-concepts/console-and-terminal.md) para la parte de Windows, y
> [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md) para los tokens que se usan en todas
> partes.

## 1. Un programa de consola en Windows

Un ejecutable de Windows dice en su encabezado a qué **subsistema** pertenece: *consola* o *GUI*. Un proyecto .NET
con `<OutputType>Exe</OutputType>` es un programa de consola (`WinExe` sería GUI). `earshot.exe` es `Exe`
([`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); `earshot-app.exe` (WPF) es GUI.

Qué significa "consola" en la práctica:

| Situación | Qué hace Windows |
|---|---|
| Se inicia desde una terminal | Comparte la consola de la terminal: misma ventana, misma entrada y salida. |
| Se inicia con doble clic, desde el menú Inicio o desde la clave Run del registro | Windows **crea una consola nueva** (una ventana) para él. |
| Se inicia con `CREATE_NO_WINDOW` | Recibe una consola sin ventana: no se ve nada. |
| Salida redirigida (`earshot status > out.txt`, un pipe, una prueba) | stdout es un archivo o un pipe, no una pantalla: sin colores, sin movimientos del cursor, sin preguntas. |

Esto explica una de las decisiones de diseño de Earshot: al iniciar sesión, `earshot run --background` abriría una
ventana negra, así que inicia una copia oculta de sí mismo y sale
([BackgroundMode](../03-modules/cli-background-and-tray.md#backgroundmode)).

### Por dentro: conhost y Windows Terminal

La *consola* es un objeto de Windows (buffer de entrada, buffer de pantalla, modos). Algo tiene que dibujarla:
históricamente **conhost.exe** (la clásica ventana negra); en Windows 11, a menudo **Windows Terminal**, que aloja la
consola a través de una "pseudoconsola". Algunos comportamientos difieren: la ventana clásica tiene *QuickEdit*
(clic para seleccionar, lo que pausa la salida) y `GetConsoleWindow()` es la ventana visible; en Windows Terminal, la
ventana de consola es un sustituto oculto que pertenece a la ventana de la terminal. Earshot gestiona ambos casos en
[ConsoleWindow](../03-modules/cli-background-and-tray.md#consolewindow).

## 2. Argumentos, opciones y códigos de salida

Un programa recibe sus **argumentos** como un array de strings (`args`). El shell divide la línea de comandos por
los espacios y quita las comillas: `earshot search deploy "nota fiscal"` da `["search", "deploy", "nota fiscal"]`.

Convenciones que siguen la mayoría de las CLI, y también Earshot:

| Tipo | Ejemplo | Significado |
|---|---|---|
| Comando (verbo) | `earshot models download` | Qué hacer; puede anidarse (`models` es una *rama*). |
| Argumento (posicional) | `transcribe meeting.m4a` | `<FILE>` obligatorio o `[NAME]` opcional. |
| Opción con valor | `--minutes 30`, `-n 5` | Forma larga `--name`, forma corta `-x`. |
| Flag (opción sin valor) | `--dry-run`, `--yes` | Presente = true. |

Cuando el programa termina, devuelve un **código de salida**, un entero que quien lo llamó puede comprobar.
Convención: `0` = éxito, cualquier otro = fallo. En PowerShell es `$LASTEXITCODE`; en cmd, `%ERRORLEVEL%`; en un
script, `earshot stop; if ($LASTEXITCODE -ne 0) { ... }`. Earshot usa solo 0 y 1, con la regla "0 cuando lo que se
pidió se cumple ahora" ([códigos de salida](../03-modules/cli-program-and-commands.md#los-códigos-de-salida-de-un-vistazo)).

> 🧪 **Pruébalo.** Con Earshot instalado, en PowerShell, usando una carpeta de datos desechable:
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"; earshot cleanup --dryrun; $LASTEXITCODE   # 1: unknown option
> earshot cleanup --dry-run; $LASTEXITCODE                                                # 0
> Remove-Item Env:EARSHOT_HOME
> ```

## 3. Ctrl+C

Pulsar Ctrl+C en una consola envía un *evento de control* a todos los procesos conectados a ella. Por defecto, un
programa .NET **termina de inmediato**. Eso está mal para un grabador: los encabezados de los archivos WAV nunca se
finalizarían. .NET permite que un programa lo intercepte (un ejemplo genérico, no el código de Earshot):

```csharp
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;   // keep the process alive
    cts.Cancel();      // ask the work to stop cleanly
};
```

El contrato habitual: la primera pulsación = parada educada, la segunda = parada forzosa. Earshot lo implementa con
ámbitos de cancelación en [CtrlCCancellation](../03-modules/cli-background-and-tray.md#ctrlccancellation). Cerrar la
ventana, cerrar la sesión y apagar el equipo son eventos distintos, que se capturan con `SetConsoleCtrlHandler`
([ConsoleWindow.OnClose](../03-modules/cli-background-and-tray.md#onclose)).

## 4. Spectre.Console: dibujar en la consola

[Spectre.Console](https://spectreconsole.net) (versión `0.57.2` en
[`Directory.Packages.props`](../../../../Directory.Packages.props)) dibuja salida enriquecida: colores, tablas,
paneles, árboles, barras de progreso, pantallas en vivo y preguntas. Detecta lo que admite la terminal (colores,
Unicode, interactividad) y se degrada cuando la salida está redirigida.

El punto de entrada es la clase estática `AnsiConsole` (o una instancia de `IAnsiConsole`, que las pruebas pueden
reemplazar).

### Markup y escape

El **markup** de Spectre es un minilenguaje entre corchetes:

```csharp
AnsiConsole.MarkupLine("[red]✗[/] Could not start recording.");
AnsiConsole.MarkupLine("[bold green]large-v3[/] [grey](active)[/]");
AnsiConsole.MarkupLine("[link]C:\\Users\\me\\Documents\\Earshot\\Transcripts[/]");
```

`[style]` abre, `[/]` cierra. Estilos: colores (`red`, `grey`, `deepskyblue1`, `grey23`...), `bold`, `link`...

La trampa: **cualquier texto con corchetes se interpreta como markup**. Una reunión titulada `Sprint [beta]`, una
ruta, un mensaje de excepción con `[0]`, lanzarían una excepción (`Could not find color or style 'beta'`) o
quedarían destrozados. El remedio es `Markup.Escape(text)`, que duplica los corchetes (`[` → `[[`, `]` → `]]`), para
que se impriman literalmente.

La regla en Earshot: **todo lo que viene de fuera del código se escapa** antes de meterlo en el markup: nombres de
aplicaciones, títulos de ventanas, rutas de archivos, mensajes de error, descripciones de modelos, resultados de
búsqueda. Ejemplos:

| Dónde | Código |
|---|---|
| Todos los mensajes | `Ui.Error(m)` = `AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(m)}")` |
| Panel | `$"[red bold]● Recording[/] {Markup.Escape(status.CurrentApp ?? "")} ..."` |
| Confirmación de skip | `AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) ...")` |
| Lista de modelos del asistente | `Markup.Escape($"{m.Name,-20} ..." + " [downloaded]")`: el `[downloaded]` literal se muestra como texto |
| Resaltado de la búsqueda | escapar cada tramo y *luego* envolver las coincidencias en `[yellow]...[/]` (`SearchCommand.Highlight`) |

Cuando el texto no debe interpretarse en absoluto, usa `AnsiConsole.WriteLine(text)` (sin markup) o un simple
`Console.Out.Write`: `earshot config path` y `skill install --print` hacen eso.

> ⚠️ **Cuidado.** Escapa *antes* de insertar tus propias etiquetas, nunca después: escapar un string que ya
> contiene `[yellow]` imprimiría la etiqueta. Y no escapes un texto que ya es markup.

### Renderables

Todo lo que dibuja Spectre es un `IRenderable`: `Markup`, `Text`, `Table`, `Grid`, `Panel`, `Rule`, `Rows`... Los
renderables se componen:

```csharp
var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();
grid.AddRow(new Markup("[grey]State[/]"), new Markup(state));
return new Panel(grid)
    .Header($"[bold]Earshot[/] [grey]{Markup.Escape(status.Version)} · {status.Mode}[/]")
    .Border(BoxBorder.Rounded)
    .Expand();
```

(de [`Dashboard.Overview`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs)). `Table` tiene encabezados y
bordes (`TableBorder.Rounded`, `TableBorder.None`); `Grid` es una tabla sin bordes, para listas de
etiqueta/valor; `Panel` enmarca un renderable; `Rows` apila varios; `Rule` es una línea horizontal con un título (el
"Earshot setup" del asistente).

### Pantallas en vivo

`AnsiConsole.Live(renderable).StartAsync(async ctx => ...)` dibuja un renderable y te permite reemplazarlo con
`ctx.UpdateTarget(...)`; Spectre vuelve a subir el cursor y redibuja **en el sitio**. Eso es el panel:

```csharp
console.Live(RenderSnapshot(read(), footer))
    .AutoClear(false)
    .Overflow(VerticalOverflow.Ellipsis)
    .StartAsync(async live =>
    {
        while (!done())
        {
            // ...
            live.UpdateTarget(RenderSnapshot(snapshot, footer));
            await wait();
        }
    });
```

(`RunCommand.ShowLiveAsync`). `AutoClear(false)` conserva el último fotograma; `VerticalOverflow.Ellipsis` corta lo
que no cabe, porque una pantalla en vivo que se desplaza no puede volver arriba para redibujar.

### Por dentro: cómo funciona "en el sitio"

Las terminales entienden las **secuencias de escape ANSI**: bytes que empiezan por `ESC [` (`\u001b[`) y que mueven
el cursor (`ESC[3A` = subir 3 líneas), borran (`ESC[2K` = borrar la línea) o definen colores (`ESC[31m` = rojo). Una
pantalla en vivo recuerda cuántas líneas dibujó, sube esas mismas líneas y escribe el nuevo fotograma. Las consolas
de Windows 10+ las entienden cuando está activado el "procesamiento de terminal virtual", que .NET y Spectre
activan. En las pruebas, el `CliRunner` de Earshot las quita de la salida capturada con la expresión regular
`\u001b\[[0-9;]*[A-Za-z]`, y `RunCommandTests` crea una consola con `Ansi = AnsiSupport.Yes` y un `StringWriter`, para
que los movimientos del cursor se escriban como códigos en lugar de tocar una consola real.

### Spinners de estado y barras de progreso

| API | Uso en Earshot |
|---|---|
| `AnsiConsole.Status().Start("Moving models...", ctx => ...)` | Un spinner con una etiqueta; `ctx.Status(...)` cambia la etiqueta (`FolderMove` nombra cada archivo). |
| `AnsiConsole.Progress().Columns(...).StartAsync(async ctx => { var t = ctx.AddTask("...", maxValue: 1); t.Value = ...; })` | `Ui.TaskProgress()` (descripción, barra, %, tiempo transcurrido) para la transcripción; `Ui.DownloadProgress()` (añade bytes descargados, velocidad, tiempo restante) para las descargas. |

Las tareas de progreso se actualizan desde cualquier thread; Earshot las alimenta con `InlineProgress<T>`, un
`IProgress<T>` que llama a la lambda de forma síncrona (consulta [cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#recordsettings-y-recordcommand)).

### Preguntas

| API | Muestra | Se usa en |
|---|---|---|
| `AnsiConsole.Confirm(question, default)` | `[y/n]`, Enter = valor por defecto | `skip` (por defecto **No**), preguntas de sí/no del asistente, "Download it now?" |
| `new SelectionPrompt<T>().Title(...).AddChoices(...).UseConverter(...)` | Una lista que se recorre con las flechas | Asistente: idioma, modelo, modo de disparo, micrófono |
| `new TextPrompt<T>(...).DefaultValue(...).Validate(...).AllowEmpty()` | Entrada escrita, convertida a `T`, que se vuelve a pedir hasta que es válida | Asistente: carpetas, etiqueta de hablante, días de retención |

Las preguntas necesitan una consola **interactiva**. Earshot lo comprueba primero con `Ui.Interactive`
(`AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`) y, si no lo es, se niega (asistente de
`config`, `skip` sin `--yes`) en lugar de quedarse colgado en una pregunta que nadie puede responder.

Las pruebas manejan las preguntas con `TestConsole().Interactive()` de `Spectre.Console.Testing` y teclas encoladas
(`PushKey(ConsoleKey.DownArrow)`, `PushTextWithEnter("7")`), asignadas a `AnsiConsole.Console`
([`ConfigWizardTests`](../../../../tests/Earshot.Tests/Cli/ConfigWizardTests.cs)).

## 5. Spectre.Console.Cli: comandos

Spectre.Console.Cli convierte `args` en un objeto de **settings** tipado y ejecuta una clase de **comando**.

### Comandos y settings

```csharp
public sealed class CleanupSettings : CommandSettings
{
    [CommandOption("--dry-run")]
    [Description("Only list what would be deleted.")]
    public bool DryRun { get; init; }

    [CommandOption("--days <DAYS>")]
    [Description("Override Retention.Days for this run.")]
    public int? Days { get; init; }

    public override ValidationResult Validate() =>
        Days is < 1 ? ValidationResult.Error("--days must be at least 1.") : ValidationResult.Success();
}

public sealed class CleanupCommand : Command<CleanupSettings>
{
    public override int Execute(CommandContext context, CleanupSettings settings, CancellationToken cancellationToken)
    {
        // ...
        return 0;
    }
}
```

(de [`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)).

| Elemento | Significado |
|---|---|
| `[CommandOption("-m|--minutes <MINUTES>")]` | Nombres corto y largo; `<VALUE>` = valor obligatorio, `[VALUE]` = valor opcional, sin valor = flag. |
| `[CommandArgument(0, "<FILE>")]` | Argumento posicional número 0, obligatorio (`<>`) u opcional (`[]`); una propiedad `string[]` toma todas las palabras restantes (`search <query>`). |
| `[Description(...)]` | Texto de `--help`. |
| Tipo de la propiedad | Spectre convierte: `int`, `int?`, `bool`, enums (`--format Wav`), `string[]`, `FlagValue<string>` (`--project [FOLDER]`). Un valor incorrecto es un error de análisis. |
| `Validate()` | Comprobaciones entre campos después del análisis, antes de `Execute`. |
| `Command<T>` / `AsyncCommand<T>` | `Execute` devuelve `int`, `ExecuteAsync` devuelve `Task<int>`: el código de salida. |
| `EmptyCommandSettings` | Para comandos sin opciones. |

### La app y el árbol

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    // ...
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    // ...
    config.AddCommand<StopCommand>("stop").WithDescription("Stop the background recorder.");
    // ...
    config.AddBranch("models", branch =>
    {
        branch.SetDescription("List or download Whisper models.");
        branch.SetDefaultCommand<ModelsListCommand>();
        // ...
    });
    // ...
});

int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
// ...
```

(abreviado de [`Program.cs`](../../../../src/Earshot.Cli/Program.cs)). Spectre crea las clases de comando y de
settings por **reflexión**; esa es una de las razones por las que el build recortado conserva entero el ensamblado
de Spectre (comentario del csproj: "the reflection they use (JSON settings, command-line binding...)"). Consulta
[IL, JIT y compilación anticipada](../08-concepts/il-jit-and-ahead-of-time.md).

### Validación y errores

Pueden fallar tres cosas, cada una con su tipo de excepción:

```mermaid
flowchart LR
    A["args"] --> P["Parse"]
    P -- "opción desconocida, valor incorrecto, argumento que falta" --> E1["CommandParseException"]
    P --> V["Settings.Validate()"]
    V -- "ValidationResult.Error" --> E2["CommandRuntimeException"]
    V --> X["Execute"]
    X -- "cualquier cosa lanzada" --> E3["otra excepción"]
    E1 --> H["SetExceptionHandler"]
    E2 --> H
    E3 --> H
    H --> R["código de salida"]
```

El manejador de Earshot imprime cada una con `✗` y solo registra en el log el tercer tipo
([la regla del "✗"](../03-modules/cli-program-and-commands.md#el-manejador-de-excepciones-y-la-regla-del-)).

### Análisis estricto

Por defecto, Spectre no rechaza una opción que no conoce: la guarda en `context.Remaining` (para programas que
reenvían argumentos extra). El peligro, descubierto en Earshot: `cleanup --dryrun` ejecutó una limpieza real.
`config.UseStrictParsing()` convierte las opciones desconocidas en una `CommandParseException`
([la regla de las opciones desconocidas](../03-modules/cli-program-and-commands.md#la-regla-de-la-opción-desconocida-usestrictparsing)).

### Tokens de cancelación

En la versión que usa Earshot (0.57.2), `Execute(CommandContext, TSettings, CancellationToken)` recibe un token: el
que se pasa a `app.RunAsync(args, token)`. Spectre.Console.Cli **no** intercepta Ctrl+C por su cuenta (su ensamblado
no tiene ninguna referencia a `Console.CancelKeyPress`), y Earshot llama a `RunAsync(arguments)` sin token, así que
los comandos reciben `CancellationToken.None` y construyen su propio ámbito de Ctrl+C con
`Ui.CancelOnCtrlC(cancellationToken)`.

## 6. Cómo estructura Earshot su CLI

| Capa | Dónde | Tarea |
|---|---|---|
| Punto de entrada | `Program.cs` | Preparación de la consola, limpieza tras una actualización, árbol de comandos, manejador de excepciones, reinicio después de una actualización. |
| Comandos | `Commands/*.cs` | Analizar los settings, llamar a Core, imprimir, devolver 0/1. Finos: sin audio, sin Whisper, sin lógica de formato de archivos. |
| Ayudantes de interfaz | `Infrastructure/Ui.cs`, `Dashboard.cs` | El vocabulario `✓ ✗ • !`, configuración válida, descargas de modelos, barras de progreso, el dibujo del panel. |
| Fontanería de procesos | `Infrastructure/*`, `Background/*` | Ctrl+C, eventos de cierre, ventana única, proceso oculto, icono junto al reloj. |
| Lógica | `Earshot.Core` | Todo lo demás, compartido con la app WPF. |

Hábitos visibles en todos los comandos:

1. **Cargar una configuración válida o parar**: `var options = Ui.LoadValidConfig(new ConfigStore()); if (options is null) return 1;`.
2. **Sobrescribir en memoria, nunca en disco** las opciones de una sola ejecución (`transcribe --language`,
   `details run --provider`).
3. **Hablar con el grabador mediante señales**, nunca directamente: `EngineControl.RequestStop/RequestSkip/...`.
4. **Negarse en lugar de bloquearse**: nada de preguntas sin una consola; `Close Earshot first (...)` cuando un
   grabador en marcha estorbaría.
5. **Un solo vocabulario de mensajes**: `Ui.Success/Info/Warning/Error`, siempre escapado.

## Autoevaluación

1. ¿Cuál es la diferencia entre `<VALUE>` y `[VALUE]` en una plantilla de opción o de argumento de Spectre?
   <details><summary>Respuesta</summary>Corchetes angulares: el valor es obligatorio. Corchetes: es opcional (para una opción, <code>FlagValue&lt;T&gt;</code> indica si se dio la flag y con qué valor).</details>
2. ¿Por qué hay que aplicar `Markup.Escape` al título de una ventana antes de imprimirlo con `MarkupLine`?
   <details><summary>Respuesta</summary>Un título puede contener corchetes, que Spectre interpretaría como etiquetas de estilo, lanzando un error u ocultando texto. Escaparlo los duplica para que se impriman literalmente.</details>
3. ¿Qué excepción produce un `Validate()` fallido y cómo la trata Earshot?
   <details><summary>Respuesta</summary><code>CommandRuntimeException</code>; el manejador imprime su mensaje con "✗", devuelve 1 y no la registra en el log como error no controlado.</details>
4. ¿Qué haría `earshot cleanup --dryrun` sin el análisis estricto?
   <details><summary>Respuesta</summary>Spectre pondría <code>--dryrun</code> en los argumentos restantes y ejecutaría <code>cleanup</code> sin dry-run, borrando archivos de verdad.</details>
5. ¿Cómo redibuja una pantalla en vivo sin desplazarse?
   <details><summary>Respuesta</summary>Escribe secuencias de escape ANSI que suben el cursor sobre las líneas que dibujó y luego escribe el nuevo fotograma encima; el contenido más alto que la ventana se corta (puntos suspensivos) porque las líneas desplazadas ya no se pueden alcanzar.</details>
6. ¿Por qué `earshot run --background` no se convierte simplemente en el grabador cuando se inicia al iniciar sesión?
   <details><summary>Respuesta</summary>Un programa de consola iniciado fuera de una terminal recibe una ventana de consola nueva. Inicia una copia oculta (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1) y sale, para que no quede ninguna ventana abierta.</details>

## Para profundizar

- 📚 [Documentación de Spectre.Console](https://spectreconsole.net) (markup, live, prompts, Cli).
- 📚 [Consolas (Microsoft Learn)](https://learn.microsoft.com/windows/console/), incluidas las
  [secuencias de terminal virtual de la consola](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences).
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress).
- 📚 [Códigos de salida / `Environment.ExitCode`](https://learn.microsoft.com/dotnet/api/system.environment.exitcode).

# Shell y servicios de la app

[← Capturas de pantalla](cli-screenshots.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Páginas de la aplicación →](app-pages.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.App/`](../../../../src/Earshot.App/) (todo excepto `ViewModels/` y `Views/`, que están en
[Páginas de la aplicación](app-pages.md))

```
src/Earshot.App/
├── App.xaml                  ← la Application: modo de cierre y los cinco diccionarios de recursos combinados
├── App.xaml.cs               ← arranque: regla de una sola ventana, ajustes, primera ejecución o ventana principal, abrir en una página pedida, reabrir tras actualización/cambio de idioma
├── app.manifest              ← asInvoker, Windows 10/11, conciencia del DPI por monitor (PerMonitorV2)
├── Earshot.App.csproj        ← WinExe + WPF, publicación single-file (sin trimming), MahApps, IconPacks, CommunityToolkit.Mvvm
├── Controls/
│   ├── Converters.cs         ← InverseBoolToVisibilityConverter, NotConverter
│   ├── HelpButton.cs         ← el "?" redondo que muestra la ayuda de un ajuste (ratón, clic, Tab+Enter, Esc) y se nombra a sí mismo para los lectores de pantalla
│   ├── IconLabel.cs          ← el contenido de un botón: icono y luego texto, nunca una parada de Tab
│   └── SettingRow.cs         ← SettingRow (un ajuste: nombre, "?", descripción, control; un grupo con nombre de UI Automation), PageHeader, SettingsCard
├── Localization/
│   ├── Loc.cs                ← AppLanguage, LanguageChoice, Loc (elección de idioma, T/F/Optional, cultura), TExtension ({l:T key})
│   └── Strings.cs            ← los 593 textos, cada uno en inglés, portugués (Brasil) y español
├── Services/
│   ├── AppPreferences.cs     ← ThemeChoice, AccentChoice, AppPreferences (app.json: tema, color de énfasis, idioma)
│   ├── AppUpdater.cs         ← "Buscar actualizaciones": preguntar a GitHub, ejecutar "earshot update", detectar que la app en disco es más nueva
│   ├── DetailsService.cs     ← escribe los detalles de las reuniones desde la app, un lote a la vez, con progreso y cancelación
│   ├── Dialogs.cs            ← IDialogs (confirmar, avisar, selectores de carpeta y de archivo) y su implementación con MahApps
│   ├── DownloadEstimate.cs   ← cuánto le falta a una descarga, y su tamaño en palabras
│   ├── DownloadProblem.cs    ← por qué falló una descarga, en el idioma de la app, diciendo qué hacer
│   ├── EngineClient.cs       ← habla con el grabador: status.json, iniciar, detener, pausar, descartar, reintentar, ejecutar la CLI
│   ├── ModelSetup.cs         ← descarga lo que necesita una configuración (Whisper, VAD, modelos de personas, LLM local)
│   ├── SettingsService.cs    ← SaveResult, SettingsService: edita config.json como "earshot config set"
│   └── ThemeService.cs       ← claro/oscuro y color de énfasis siguiendo a Windows, pinceles de énfasis con contraste WCAG AA
└── Themes/
    ├── Dark.xaml             ← la paleta oscura (pinceles E.*)
    ├── Light.xaml            ← la paleta clara (mismas claves)
    └── Styles.xaml           ← todos los estilos y templates compartidos (botones, filas, tarjetas, elementos de navegación, filas de modelos...)
```

**Piezas fuera de la carpeta que participan:**

| Pieza | Dónde | Papel aquí |
|---|---|---|
| `FrontWindow` | [Core: plataforma](core-platform.md) (`Platform/FrontWindow.cs`) | El mutex de "una sola ventana de Earshot" y sus eventos de mostrar/cerrar, compartidos con el panel de la CLI |
| `AppPageRequest` | [Core: plataforma](core-platform.md) (`Platform/AppPageRequest.cs`) | La página que el icono junto al reloj pide a la app que muestre (`open-page.txt` en `EarshotPaths.LocalDir`, ignorado pasado un minuto), leída una vez al arrancar o cuando la ventana pasa al frente |
| `EngineControl` | [Core: plataforma](core-platform.md) | El lock del grabador y sus eventos con nombre (detener, pausar, descartar, reintentar) que `EngineClient` activa |
| `Executables` | [Core: plataforma](core-platform.md) | Encuentra `earshot.exe` junto a la app (`FindCli`, `EARSHOT_CLI`) y el nombre instalado de un archivo `.old` actualizado |
| `StartupRegistration`, `Shell`, `ApiKeyVault` | [Core: plataforma](core-platform.md) | Iniciar con Windows, abrir archivos/carpetas, claves de API en el Administrador de credenciales |
| `StatusFile`, `StatusSnapshot`, `PauseState` | [Core: pipeline](core-pipeline.md) | Lo que el grabador publica cada segundo, y el archivo de pausa |
| `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotOptions`, `EarshotPaths` | [Core: configuración](core-configuration.md) | Leer, validar y guardar `config.json`; qué cambios necesitan un reinicio |
| `UpdateService` | [Core: actualizaciones](core-updates.md) | `CheckAsync` para "Buscar actualizaciones"; `CleanUpOldVersion` al arrancar |
| `ModelRequirements`, `ModelDownloader`, `ModelCatalog`, `DetailsSetup`, `DetailsGenerator` | [Core: transcripción](core-transcription.md), [Core: detalles](core-details.md) | Qué falta, y las descargas |
| `Log`, `AppInfo` | [Core: compartido](core-shared.md) | Log; la versión de la app |
| `DashboardWindow`, `TrayIcon.ShowStatus`, `TrayIcon.ShowForPage` | [CLI: segundo plano e icono junto al reloj](cli-background-and-tray.md) | El otro lado de la regla de una sola ventana; el "Open Earshot" del icono junto al reloj abre la app; un globo de tarea la abre en Tareas |
| `TaskStore`, `AgentHandoff`, `TaskDetectionOptions` | [Detección de tareas](core-task-detection.md) | Lo que las páginas Tareas y Tareas con IA leen, escriben y abren |
| Pruebas | `tests/Earshot.App.Tests/` | `ThemeTests`, `LocalizationTests`, `SettingsTests`, `EngineClientTests`, `FrontWindowTests`, `ExecutablesTests`, `ViewsTests` (ver [Pruebas](#pruebas)) |
| Manual de uso | [`docs/manual.es.md`](../../../manual.es.md) | Lo que ve el usuario: primera ejecución, *Ayuda en cada opción*, Preferencias |
| README | [The app and the command line](../../../../README.md) | Las cinco reglas (un grabador, una ventana, los mismos ajustes, actualizados juntos, idioma y aspecto) |

## Para qué sirve

> 📖 **Desde cero:** [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md) y
> [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md), [Data binding](../08-concepts/data-binding.md),
> [Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md),
> [Contraste de color (WCAG)](../08-concepts/color-contrast-wcag.md),
> [Localización y culturas](../08-concepts/localization-and-cultures.md).

`earshot-app.exe` es una **ventana sobre un grabador que se ejecuta en otro lugar**. El grabador es siempre
`earshot.exe run --background` (el icono junto al reloj). La app:

1. nunca debe grabar por sí misma, o una reunión podría grabarse dos veces;
2. debe ser la única ventana de Earshot: el panel del terminal (`earshot run`) y la app comparten un único papel de
   "ventana de Earshot";
3. edita el mismo `config.json` que `earshot config set`, así que ninguno de los dos programas es el "dueño" de los
   ajustes;
4. habla tres idiomas y sigue el modo claro/oscuro y el color de énfasis de Windows, manteniendo el texto legible sea
   cual sea el color de énfasis que ofrezca Windows;
5. funciona para quienes usan el teclado y lectores de pantalla.

Esta página trata del **shell** (arranque y ciclo de vida), de los **servicios** que usan las páginas y del
**aspecto compartido** (controles, paletas, estilos, textos). Las páginas en sí están en
[Páginas de la aplicación](app-pages.md).

## Cómo arranca la app

```mermaid
sequenceDiagram
    participant W as Windows
    participant A as App.OnStartup
    participant F as FrontWindow (mutex)
    participant S as SettingsService
    participant E as EngineClient
    participant R as earshot.exe (grabador)
    W->>A: earshot-app.exe
    A->>A: UpdateService.CleanUpOldVersion()
    A->>A: Loc.Language = Resolve(prefs.Language)
    A->>A: ThemeService.Apply(prefs)
    A->>F: RequestClose() (pide a un panel abierto que se cierre)
    A->>F: TryClaim(bringToFront, wait)
    alt otra ventana de la app tiene el papel
        F-->>A: false (se le pidió pasar al frente)
        A->>A: Shutdown()
    else el papel es nuestro
        A->>E: CliPath (¿earshot.exe junto a la app?)
        A->>S: Load() config.json
        alt todavía no hay config.json
            A->>A: ShowSetup (SetupWindow)
        else
            A->>E: ¿IsRunning?
            E-->>A: no
            A->>R: Task.Run(engine.Start) → "earshot run --background"
            A->>A: ShowMain (MainWindow + MainViewModel)
        end
    end
```

---

## App

Archivos: [`App.xaml`](../../../../src/Earshot.App/App.xaml), [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs).

**Qué es.** La `Application` de WPF. `App.xaml` declara `ShutdownMode="OnExplicitShutdown"` y los diccionarios
combinados (primero la paleta oscura de Earshot, los controles, fuentes y tema `Dark.Blue` de MahApps, y luego el
`Styles.xaml` de Earshot). El porqué de cada elección se explica en
[WPF y MVVM → Por dentro: el objeto Application](../02-fundamentals/08-wpf-and-mvvm.md#por-dentro-el-objeto-application-y-el-cierre).

**Estado.**

| Miembro | Significado |
|---|---|
| `HandoverVariable = "EARSHOT_APP_HANDOVER"` | Vale `1` en el entorno de un nuevo proceso de la app iniciado para sustituir a este (después de una actualización o de un cambio de idioma) |
| `PageVariable = "EARSHOT_APP_PAGE"` | La clave de la página en la que se abre la ventana sustituta (p. ej. `preferences`); sin ella, la página que pidió el icono junto al reloj (`AppPageRequest.Take()`) |
| `_preferences` | `AppPreferences.Load()`: `app.json`, leído cuando se crea el objeto `App` |
| `_main` | La `MainWindow`, una vez mostrada |
| `_reopening` | Protección para que la ventana sustituta se inicie una sola vez |

### OnStartup, línea por línea

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    DispatcherUnhandledException += OnUnhandledException;
    new UpdateService(executablePath: Environment.ProcessPath).CleanUpOldVersion();
    Loc.Language = Loc.Resolve(_preferences.Language);
    ThemeService.Apply(this, _preferences);
```

1. `DispatcherUnhandledException`: cualquier excepción en el thread de interfaz se registra en el log y se muestra,
   en lugar de matar la ventana (`OnUnhandledException`, más abajo).
2. `CleanUpOldVersion()`: una actualización renombra el `earshot-app.exe` en ejecución a `earshot-app.exe.old` (un
   archivo en ejecución no se puede sobrescribir, pero sí renombrar) y pone el archivo nuevo en su lugar. El siguiente
   arranque borra el resto (ver [Core: actualizaciones](core-updates.md)).
3. El idioma se fija **antes de crear cualquier ventana**, porque cada `{l:T key}` del XAML lo lee una sola vez cuando
   se carga el elemento.
4. El tema también se aplica antes de cualquier ventana, para que el primer fotograma ya tenga los colores correctos.

```csharp
    if (!ClaimWindow())
    {
        Shutdown();
        return;
    }
```

5. **La regla de una sola ventana.** Si otra ventana de la app ya tiene el papel, se le acaba de pedir que pase al
   frente, y este proceso termina. No se mostró nada, así que basta con un simple `Shutdown()`.

```csharp
    var settings = new SettingsService();
    var engine = new EngineClient();
    if (engine.CliPath is null)
    {
        MessageBox.Show(Loc.T("app.nocli"), "Earshot", MessageBoxButton.OK, MessageBoxImage.Error);
        ExitApp(1);
        return;
    }
```

6. Sin `earshot.exe` al lado, la app no puede grabar nada: dice "Vuelve a instalar Earshot" y sale (`ExitApp` también
   suelta el papel de ventana).

```csharp
    if (!TryLoadSettings(settings))
    {
        ExitApp(1);
        return;
    }

    if (!settings.Exists)
    {
        ShowSetup(settings, engine);
        return;
    }
```

7. Un `config.json` roto (JSON inválido) se explica y se le ofrece al usuario abrirlo en el editor predeterminado. La
   app **no** lo sustituye en silencio por los valores por defecto: eso descartaría los ajustes del usuario.
8. Si no hay ningún `config.json`, es la primera ejecución: la ventana de configuración inicial.

```csharp
    if (!engine.IsRunning)
    {
        // The recorder normally starts with Windows; when it is not running, opening the app starts it.
        _ = Task.Run(engine.Start);
    }

    ShowMain(settings, engine);
}
```

9. Iniciar el grabador puede tardar hasta 20 s (`EngineClient.Start` espera a su lock). Se ejecuta en un thread del
   pool, así que la ventana aparece enseguida y muestra "Iniciando…" hasta que el grabador publica su estado.

### Los demás métodos

| Método | Qué hace |
|---|---|
| `TryLoadSettings(settings)` | `settings.Load()`; ante `InvalidOperationException` (la forma en que `ConfigStore` informa de un JSON inválido) muestra `app.badconfig` con Sí/No; Sí abre el archivo con `Shell.Open`. Devuelve false. |
| `ShowSetup(settings, engine)` | Crea `SetupViewModel` y `SetupWindow` y la hace `MainWindow`. En `Completed` muestra la ventana principal **y después** cierra la de configuración, empieza la descarga del modelo de los resúmenes cuando el usuario los pidió (3 GB, con Earshot ya en uso) y muestra el `Notice` de la configuración, si lo hay (un asistente que no se pudo conectar). En `Closed`, si no existe ventana principal (el usuario cerró la configuración), sale con 0. |
| `ShowMain(settings, engine)` | Crea `Notifier`, `StatusMonitor(engine)`, el `MainViewModel`; conecta `RestartAppRequested` (actualización) y `Preferences.ReopenRequested` (idioma) a `Reopen`; navega a `EARSHOT_APP_PAGE`, o si no a la página que pidió el icono junto al reloj (`AppPageRequest.Take()`), y borra esa variable; muestra la ventana; cerrarla hace salir de la app. |
| `ClaimWindow()` | Ver abajo. |
| `BringToFront()` | Primero, si el icono junto al reloj pidió una página (`AppPageRequest.Take()`, p. ej. `tasks` desde un globo de tarea), navega a ella. Luego restaura una ventana minimizada, `Show()`, `Activate()`, y luego `Topmost = true; Topmost = false;`: un truco habitual para forzar la ventana por encima de las demás cuando las reglas de foco de Windows solo harían parpadear el botón de la barra de tareas. |
| `Reopen(reason, page)` | Ver abajo. |
| `ExitApp(code)` | `FrontWindow.Release()` y luego `Shutdown(code)`. |
| `OnUnhandledException` | `Log.Error`, un cuadro de mensaje con el mensaje de la excepción, `e.Handled = true`. |

### ClaimWindow: el papel compartido de "ventana de Earshot"

```csharp
private bool ClaimWindow()
{
    var handover = Environment.GetEnvironmentVariable(HandoverVariable) == "1";
    var dashboardClosing = FrontWindow.RequestClose();
    var wait = handover ? TimeSpan.FromSeconds(10) : dashboardClosing ? TimeSpan.FromSeconds(5) : TimeSpan.Zero;
    return FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), onCloseRequested: null, wait);
}
```

`FrontWindow` (en Core) es un **mutex** con nombre más dos **eventos** con nombre, `.Show` y `.Close`
([Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md)). Quien tiene el mutex es "la ventana de
Earshot".

- `RequestClose()` activa el evento `.Close`. Solo lo escucha quien lo tenga y haya registrado un manejador de
  cierre: el panel en vivo de la CLI lo hace; la app no. Devuelve `true` si alguien escucha, es decir, si hay un panel
  abierto.
- La **espera** cubre una ventana que está a mitad de salida: 10 s cuando este proceso *es* el sustituto de una
  ventana de app más antigua (que todavía está saliendo), 5 s cuando se le acaba de pedir a un panel que se cierre, y
  0 en otro caso (quien no suelta enseguida es otra ventana de la app: pedirle que pase al frente).
- `TryClaim(bringToFront, onCloseRequested: null, wait)`. Pasar `null` como manejador de cierre es deliberado: una
  segunda app no puede hacer que se cierre la primera (lo comprueba la prueba `TheAppDoesNotCloseWhenAskedToGiveWay`).
  El callback `bringToFront` se ejecuta en el propio thread de segundo plano de `FrontWindow`, así que se envuelve en
  `Dispatcher.BeginInvoke` para llegar al thread de interfaz.

Cuando `TryClaim` falla, ya ha llamado a `AskToShow()`, así que la ventana abierta pasa al frente.

> ⚠️ **Cuidado.** `TryClaim` bloquea el thread que llama hasta que el thread retenedor tiene el mutex o se agota la
> espera. Durante el arranque no pasa nada (todavía no hay nada en pantalla), pero es la razón de que los valores de
> espera sean pequeños.

### Reopen: sustituir la ventana por un proceso nuevo

```csharp
private void Reopen(string reason, string? page = null)
{
    if (_reopening || Environment.ProcessPath is not { } running)
    {
        return;
    }

    var exe = Executables.InstalledPath(running); // not the ".old" file this window still runs from

    _reopening = true; // the status is read twice a second: start the new window only once
    Log.Info(reason);
    var info = new ProcessStartInfo(exe) { UseShellExecute = false };
    info.Environment[HandoverVariable] = "1";
    if (page is not null)
    {
        info.Environment[PageVariable] = page;
    }

    FrontWindow.AllowAnyToTakeForeground();
    Process.Start(info);
    ExitApp(0);
}
```

Dos motivos para reabrir:

- **Después de una actualización.** `MainViewModel` nota que el grabador ejecuta una versión más nueva y que el
  archivo de la app en disco cambió (`AppUpdater.AppOnDiskIsNewer`), o el usuario instaló una actualización desde el
  pie de la ventana. El proceso en marcha es el código viejo; solo un proceso nuevo ejecuta el código nuevo.
- **Después de un cambio de idioma.** Todos los textos se leyeron una vez al construir la ventana; la forma correcta
  más sencilla de mostrar otro idioma es una ventana nueva. El nuevo proceso se abre en `preferences`, donde estaba
  el usuario.

Línea por línea:

- `Executables.InstalledPath(running)`: después de una actualización, Windows sigue informando que la imagen en
  ejecución es `earshot-app.exe.old` (o `.old2`...). El sustituto debe iniciar el nombre *instalado*,
  `earshot-app.exe`.
- `_reopening`: `Refresh` se ejecuta en cada consulta del estado (600 ms); sin el flag, una salida lenta podría
  iniciar varias ventanas nuevas.
- `EARSHOT_APP_HANDOVER=1` hace que el nuevo proceso espere hasta 10 s a que este suelte el mutex.
- `AllowAnyToTakeForeground()` llama a `AllowSetForegroundWindow(ASFW_ANY)`: Windows solo deja que un proceso se
  quede con el primer plano si el proceso en primer plano lo permite. Este proceso tiene el primer plano (el usuario
  acaba de hacer clic), así que cede ese derecho.
- `ExitApp(0)` suelta el mutex y cierra.

---

## app.manifest y Earshot.App.csproj

[`app.manifest`](../../../../src/Earshot.App/app.manifest) pide `asInvoker` (nunca elevado), declara Windows 10/11 y
DPI por monitor v2 (explicado en
[WPF y MVVM → Por dentro: el manifiesto y el DPI](../02-fundamentals/08-wpf-and-mvvm.md#por-dentro-el-manifiesto-y-el-dpi)).

[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj), las partes que importan:

```xml
<!-- Single-file publishing, like earshot.exe. WPF does not support trimming, so this one is not trimmed. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <!-- WPF's DirectWriteForwarder is a mixed (C++/CLI) assembly that cannot load from inside the bundle. -->
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
</PropertyGroup>
```

- **Single-file** (un único archivo): un solo `earshot-app.exe` que descargar y sustituir en una actualización. Ver
  [Publicación de .NET](../02-fundamentals/06-dotnet-publishing.md).
- **Sin trimming**: WPF depende de la reflexión (XAML, bindings), que el trimmer no puede seguir.
- **`IncludeAllContentForSelfExtract`**: normalmente una app single-file carga los ensamblados administrados
  directamente desde el paquete. Un ensamblado **de modo mixto** (código administrado + nativo, C++/CLI) como el
  `DirectWriteForwarder` de WPF debe ser un archivo real en disco, así que todo se extrae a una carpeta temporal en el
  primer arranque.
- `ApplicationIcon` reutiliza el `favicon.ico` de la CLI; `assets/favicon.png` se incrusta como el recurso WPF
  `Assets/logo.png` (lo usan los iconos de las ventanas y la página Acerca de mediante
  `pack://application:,,,/earshot-app;component/Assets/logo.png`).
- `InternalsVisibleTo Earshot.App.Tests` permite que las pruebas llamen a miembros `internal` como
  `ThemeService.Contrast`, `SetupViewModel.UseLabelsFor` y `AiViewModel.TestKey`.

---

## Controles

Pequeños controles personalizados que usan todas las páginas. Su aspecto está en `Styles.xaml` (estilos implícitos
por tipo); el C# contiene las dependency properties y la accesibilidad.

### InverseBoolToVisibilityConverter y NotConverter

Archivo: [`Controls/Converters.cs`](../../../../src/Earshot.App/Controls/Converters.cs).

| Clase | `Convert` | `ConvertBack` | Clave del recurso | Uso típico |
|---|---|---|---|---|
| `InverseBoolToVisibilityConverter` | `true` → `Collapsed`, si no `Visible` | `Visible` → `false` | `InverseBoolToVisibility` | Tarjeta de "todavía no hay reuniones" cuando `HasRecent` es false; "Obtener clave" cuando `Key.HasKey` es false |
| `NotConverter` | `value is not true` | igual | `Not` | `IsEnabled="{Binding IsWorking, Converter={StaticResource Not}}"` en la ventana de configuración inicial |

Fíjate en `value is true`: un `null` (binding todavía no resuelto) cuenta como false, así que el elemento queda
visible / habilitado en lugar de lanzar una excepción.

### HelpButton

Archivo: [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs). Añadido en `3bff4b4` ("a ?
with clear help next to every option").

**Qué es.** Una subclase de `Button` dibujada como un icono "?" redondo (`HelpCircleOutline`). Muestra un tooltip con
el nombre del ajuste en negrita y su texto de ayuda. Se puede abrir **dejando el ratón encima**, **haciendo clic** o
con **Tab + Enter/Espacio**, y se cierra al apartarse, al mover el foco o con **Esc**. Los lectores de pantalla
reciben el mismo texto.

**Quién lo usa.** El template de `SettingRow` (`InfoIcon`, enlazado al `Label` y al `Info` de la fila), el cuadro de
búsqueda de Reuniones, la cabecera "Quién los escribe" de la página de IA y las cabeceras *Otras herramientas*,
*Proyectos* y *Prompt enviado al agente* de la página Tareas con IA.

**Dependency properties.** `Title` (el nombre del ajuste) y `Text` (la ayuda). Ambas tienen `OnTextChanged`, que
llama a `Build()`.

**Constructor, línea por línea.**

```csharp
// A tooltip set as ToolTip must keep StaysOpen = true (WPF refuses otherwise): it is closed below instead.
private readonly ToolTip _tip = new() { Placement = PlacementMode.Bottom };

public HelpButton()
{
    _tip.PlacementTarget = this;
    ToolTip = _tip;
    ToolTipService.SetInitialShowDelay(this, 150);
    ToolTipService.SetShowDuration(this, 60_000);
    LostKeyboardFocus += (_, _) => _tip.IsOpen = false;
    MouseLeave += (_, _) => _tip.IsOpen = false;
    PreviewKeyDown += (_, e) =>
    {
        if (e.Key == System.Windows.Input.Key.Escape && _tip.IsOpen)
        {
            _tip.IsOpen = false;
            e.Handled = true;
        }
    };
    Build();
}
```

- Se crea un único objeto `ToolTip` y se conserva. Usar el mismo objeto para pasar el ratón (el servicio de tooltips
  de WPF) y para el clic (`IsOpen = true` a mano) hace que ambos muestren un contenido idéntico.
- Retardo inicial de 150 ms (más rápido que el de WPF por defecto) y hasta 60 s en pantalla, para poder leer una
  ayuda larga.
- El comentario explica una regla de WPF: un tooltip asignado a `ToolTip` no puede tener `StaysOpen = false`; una
  prueba (`AssertEveryRowHasHelp`) comprueba que `tip.StaysOpen` es true. El cierre al "hacer clic en otro sitio" se
  hace con `LostKeyboardFocus`.
- `Esc` cierra el tooltip y marca la tecla como manejada, para que no cierre además un diálogo o la ventana.

```csharp
protected override void OnClick()
{
    base.OnClick();
    _tip.IsOpen = !_tip.IsOpen;
}
```

Un clic (o `Enter`/`Espacio`, que `Button` convierte en un clic) alterna el tooltip.

**`Build()`**:

```csharp
var panel = new StackPanel();
if (Title is { Length: > 0 } title)
{
    panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
}

panel.Children.Add(new TextBlock { Text = Text ?? "", TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
_tip.Content = panel;
AutomationProperties.SetName(this, Title is { Length: > 0 } t ? $"{Loc.T("common.help")}: {t}" : Loc.T("common.help"));
AutomationProperties.SetHelpText(this, Text ?? "");
```

El contenido del tooltip se reconstruye cada vez que cambia `Title` o `Text`. Para los lectores de pantalla, el botón
se llama "Ayuda: *nombre del ajuste*" (para que una lista de botones no diga "Ayuda, Ayuda, Ayuda") y su **texto de
ayuda** es la explicación del ajuste.

**Su estilo** (`Styles.xaml`, `TargetType="c:HelpButton"`): 22×22, círculo transparente, color de énfasis y borde al
pasar el ratón o tener el foco, y un **trigger de estilo que colapsa el botón cuando `Text` es `null`**: una fila sin
ayuda no muestra ningún "?".

### IconLabel

Archivo: [`Controls/IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs). Añadido en `11d758f`.

Un `Control` sin aspecto propio (lookless) con tres dependency properties: `Kind` (`PackIconMaterialKind`, por
defecto `None`), `Text` (`""`) e `IconSize` (`14.0`). Su template (`Styles.xaml`) es un `StackPanel` horizontal con un
`PackIconMaterial` y un `TextBlock`. El estilo pone `Focusable=False` e `IsTabStop=False`: el **botón** que lo
contiene es la parada de Tab. El comentario de documentación dice "the button keeps its own accessible name" (el
botón conserva su propio nombre accesible): un botón cuyo contenido es un control (no una cadena) no tiene nombre
automático, así que cada uno de esos botones define `AutomationProperties.Name` en el XAML (lo comprueba
`AssertEveryButtonHasAName`).

### SettingRow

Archivo: [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs). Su accesibilidad la rehízo el
commit `f83b4a4` ("screen readers hear each setting's name: a setting row is a group named after it,
with what it does as help, and its control without text of its own takes the same name").

**Qué es.** Un `ContentControl` para una línea de una tarjeta de ajustes. Propiedades:

| Dependency property | Por defecto | Se muestra como |
|---|---|---|
| `Label` | `""` | El nombre del ajuste, en seminegrita, a la izquierda |
| `Info` | `null` | El "?" (`HelpButton`) junto al nombre; sin "?" cuando es `null` |
| `Description` | `null` | Una línea gris corta bajo el nombre (una ruta, un estado); oculta cuando es `null` o `""` |
| `Content` (heredada) | — | El control de la derecha (interruptor, cuadro combinado, cuadro numérico, botón...) |

El template (`Styles.xaml`) es un `Border` (línea divisoria superior) que contiene un `Grid` de dos columnas: etiqueta
+ "?" + descripción a la izquierda (`MaxWidth="330"`), el `ContentPresenter` a la derecha. Los triggers del template
colapsan el `InfoIcon` cuando `Info` es null y el `DescriptionText` cuando `Description` es null o vacío. Un trigger
de estilo quita la línea divisoria en la primera fila de una tarjeta (`ItemsControl.AlternationIndex = 0`).

#### OnContentChanged: dar al control el nombre de la fila

```csharp
protected override void OnContentChanged(object oldContent, object newContent)
{
    base.OnContentChanged(oldContent, newContent);
    if (oldContent is DependencyObject old && BindingOperations.GetBinding(old, AutomationProperties.NameProperty)?.Source == this)
    {
        BindingOperations.ClearBinding(old, AutomationProperties.NameProperty);
    }

    if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
        string.IsNullOrEmpty(AutomationProperties.GetName(control)))
    {
        BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
    }
}
```

El problema: un `ComboBox` o un `ToggleSwitch` no tiene texto propio. Un lector de pantalla que llegue a él solo diría
"cuadro combinado". La etiqueta de la fila, visualmente a su lado, no está conectada con él.

1. Si el contenido **anterior** tenía un binding de nombre que creó *esta fila*, se quita (el contenido se puede
   sustituir).
2. Si el contenido **nuevo** es un control, **y** no es un control de contenido con texto propio (un `Button` cuyo
   `Content` es la cadena "Cambiar…" ya tiene nombre), **y** nadie le puso un nombre, se enlaza su
   `AutomationProperties.Name` al `Label` de la fila.

Usar un **binding** (no una copia) significa que el nombre sigue a la etiqueta si la etiqueta cambia; la prueba cambia
una etiqueta a portugués y comprueba que el nombre del cuadro combinado la sigue. La mayoría de las vistas también
definen un `AutomationProperties.Name` explícito en sus controles; un nombre explícito nunca se sobrescribe.

#### SettingRowAutomationPeer: la fila como grupo con nombre

```csharp
protected override AutomationPeer OnCreateAutomationPeer() => new SettingRowAutomationPeer(this);

private sealed class SettingRowAutomationPeer(SettingRow row) : FrameworkElementAutomationPeer(row)
{
    protected override string GetNameCore() => AutomationProperties.GetName(row) is { Length: > 0 } name ? name : row.Label;

    protected override string GetHelpTextCore() => AutomationProperties.GetHelpText(row) is { Length: > 0 } help ? help : row.Info ?? row.Description ?? "";

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(SettingRow);
}
```

Un **automation peer** es el objeto que WPF entrega a UI Automation para describir un elemento
([Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md)). El peer personalizado dice:

- **Nombre**: un `AutomationProperties.Name` explícito si existe; si no, el `Label`.
- **Texto de ayuda**: uno explícito; si no, `Info` (el texto del "?"); si no, `Description`.
- **Tipo de control**: `Group`: un lector de pantalla anuncia "Idioma de las reuniones, grupo" al entrar en la fila, y
  luego el control que contiene.
- **Nombre de clase**: `SettingRow`, útil para las herramientas de automatización.

### PageHeader

En `SettingRow.cs`. Un `Control` sin aspecto propio con `Title` y `Text`. Su template es el título de la página
(`E.PageTitle`, 20 pt seminegrita) encima de una descripción de una frase. Toda página de ajustes empieza con uno
(commit `d11ef56`, "every settings page opens with its name and what it is for"). `Focusable=False`.

### SettingsCard

En `SettingRow.cs`. Un `ItemsControl` cuyo constructor pone `AlternationCount = int.MaxValue`. Su template es un
`Border` de tarjeta redondeada alrededor de un `ItemsPresenter`, con un `StackPanel` vertical como panel. Como los
hijos son `UIElement`s (`SettingRow`s), cada hijo **es su propio contenedor de elemento**, así que recibe
`ItemsControl.AlternationIndex` directamente: así sabe el estilo de `SettingRow` que es la primera (índice 0) y quita
su línea superior.

---

## Localización

### AppLanguage y LanguageChoice

Archivo: [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs).

- `AppLanguage { English, Portuguese, Spanish }`: los idiomas que la app sabe hablar de verdad.
- `LanguageChoice { System, English, Portuguese, Spanish }`: lo que eligió el usuario en Preferencias
  (`System` = "Igual que Windows"). Se guarda en `app.json`.

Dos enums porque una *elección* (`System`) no es un *idioma*: `Loc.Resolve` convierte lo primero en lo segundo.

### Loc

Una clase estática: el idioma actual, la búsqueda de textos y la cultura usada para fechas y números. El contexto
completo está en [Localización y culturas](../08-concepts/localization-and-cultures.md).

```csharp
public const string Variable = "EARSHOT_LANG";

public static AppLanguage Language { get; set; } = Resolve(LanguageChoice.System);

public static CultureInfo Culture => CultureFor(Language);
```

**`Resolve`: quién gana:**

```csharp
public static AppLanguage Resolve(LanguageChoice choice) =>
    FromCode(Environment.GetEnvironmentVariable(Variable)) ?? choice switch
    {
        LanguageChoice.English => AppLanguage.English,
        LanguageChoice.Portuguese => AppLanguage.Portuguese,
        LanguageChoice.Spanish => AppLanguage.Spanish,
        _ => FromCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English,
    };
```

1. `EARSHOT_LANG=en|pt|es` (para pruebas y capturas de pantalla) gana a todo.
2. Después, la elección explícita del usuario.
3. Después, el idioma de **visualización** de Windows (`CurrentUICulture`), si es uno de los tres.
4. Si no, inglés (un Windows en alemán recibe inglés: prueba `WindowsInAnotherLanguageMeansEnglish`).

`FromCode` recorta espacios y pasa a minúsculas (`" en "`, `"PT"` funcionan) y devuelve `null` para cualquier otra
cosa. `Code` devuelve el código de dos letras (`"pt"`), que usa la ventana de configuración inicial para sugerir el
idioma de las reuniones y que usan las dos páginas de tareas para escribir el prompt del agente en el idioma de la
app cuando el idioma de las reuniones no tiene prompt predeterminado (`AgentHandoff.PromptLanguage`).

**`T`: un texto:**

```csharp
public static string T(string key)
{
    if (!Strings.Table.TryGetValue(key, out var text))
    {
        return key;
    }

    var value = Language switch
    {
        AppLanguage.Portuguese => text.Pt,
        AppLanguage.Spanish => text.Es,
        _ => text.En,
    };
    return value.Length > 0 ? value : text.En;
}
```

- Una **clave que falta muestra la propia clave** ("home.titel" en pantalla) en lugar de hacer caer la app; una prueba
  hace fallar el build antes (`EveryKeyUsedByTheAppIsTranslated`).
- Una traducción vacía recurre al inglés.

| Miembro | Qué hace |
|---|---|
| `F(key, args)` | `string.Format(Culture, T(key), args)`: los marcadores como `{0}` se formatean con la cultura de la app |
| `Optional(key)` | El texto si la clave existe *y* no está vacía en el idioma actual; si no, `null`. Se usa para las descripciones de modelos: `model.base` está vacía en inglés (se usa la descripción en inglés del catálogo), traducida en pt y es |
| `CultureFor(language)` (privado) | Si la cultura de **formato** de Windows (`CurrentCulture`) está en el mismo idioma (pt-PT, es-MX), la usa; si no, `pt-BR`, `es-ES` o `en-US` |

### TExtension

`{l:T key}` y `{l:T key, Upper=True}` en XAML (las cabeceras de sección van en mayúsculas: "GENERAL"). El paso a
mayúsculas usa `Loc.Culture`, no la cultura invariante, porque las reglas de mayúsculas cambian según el idioma.
`ProvideValue` se ejecuta una vez por elemento; ver [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md#xaml-marcado-que-se-convierte-en-objetos).

### Strings

Archivo: [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs). Una clase
`internal static` con un único campo:

```csharp
public static readonly IReadOnlyDictionary<string, (string En, string Pt, string Es)> Table = new Dictionary<string, (string En, string Pt, string Es)>
{
    // ---- Navigation, banners and footer ----
    ["nav.title"] = ("Pages", "Páginas", "Páginas"),
    ["nav.home"] = ("Home", "Início", "Inicio"),
    // ...
```

593 entradas en secciones (navegación, comunes, estados, una por página, configuración inicial, detección de
tareas). Las claves son `page.thing`; una clave `.info` (hay 92) es la ayuda detrás de un "?". Las tres traducciones están **en la misma
línea**, así que en la revisión un cambio en una se ve claramente como un cambio en las tres.

| Prefijo | Entradas | Prefijo | Entradas |
|---|---|---|---|
| `tasks.*` (las dos páginas de tareas) | 113 | | |
| `people.*` | 58 | `about.*` | 15 |
| `details.*` | 53 | `setup.*` | 58 |
| `recording.*`, `prefs.*` | 31 cada uno | `nav.*` | 14 |
| `files.*` | 29 | `state.*` / `model.*` | 12 / 11 |
| `ai.*` | 34 | `download.*` | 8 |
| `meetings.*`, `home.*` | 23 cada uno | `common.*` | 7 |
| `transcription.*` | 22 | `update.*`, `footer.*`, `banner.*`, `restart.*`, `phase.*`, `app.*`, `settings.*`, `language.*` | 31 entre todos |
| `models.*` | 20 | | |

Algunas claves se construyen en tiempo de ejecución: `"prefs.accent." + accent`, `"details.tier." + tier`,
`"model." + name`, `"details.model." + name`, `"tasks.sensitivity." + value`, `"tasks.notify." + value`. La prueba de localización encuentra las claves con una expresión
regular sobre los literales `Loc.T("...")`/`Loc.F("...")` y `{l:T ...}`, así que esas claves compuestas no quedan
cubiertas por ella (ver [¿Y si...?](#y-si)).

---

## Servicios

### ThemeChoice, AccentChoice y AppPreferences

Archivo: [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs). Añadido en
`d964d9e`.

- `ThemeChoice { System, Light, Dark }`.
- `AccentChoice { System, Blue, Teal, Green, Purple, Pink, Red, Orange, Graphite }`.
- `AppPreferences`: las preferencias **propias de la app** (aspecto e idioma), "kept apart from the recorder's
  configuration" (separadas de la configuración del grabador): el grabador no las necesita, y `config.json` sigue
  tratando solo de la grabación.

```csharp
private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

public ThemeChoice Theme { get; set; } = ThemeChoice.System;
public AccentChoice Accent { get; set; } = AccentChoice.System;
public LanguageChoice Language { get; set; } = LanguageChoice.System;

public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "app.json");
```

- Los enums se guardan **como nombres** (`"Spanish"`, no `3`): legibles, y robustos si un enum gana un miembro en
  medio (la prueba `ChoicesAreRemembered` comprueba que el archivo contiene `"Spanish"`).
- El archivo es `app.json` en `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`, o `EARSHOT_HOME`).
- `Load(path)` devuelve los valores por defecto cuando el archivo falta **o está dañado** (`JsonException`,
  `IOException`, `UnauthorizedAccessException`): una preferencia de aspecto rota nunca debe impedir que arranque la
  app (prueba `ADamagedFileMeansTheDefaults`).
- `Save(path)` crea la carpeta y escribe; ante `IOException`/`UnauthorizedAccessException` solo registra una
  advertencia en el log.

### AppUpdater

Archivo: [`Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs). Introducido en `e6dd80a`
("updating from the window goes through AppUpdater, the command line runs through EngineClient").

Una clase estática con tres tareas.

| Miembro | Qué hace |
|---|---|
| `StartedFrom` (static readonly) | El `(LastWriteTimeUtc, Length)` del archivo instalado de la app **cuando arrancó esta ventana**. El constructor de `MainViewModel` lo toca (`_ = AppUpdater.StartedFrom;`) para forzar que el inicializador estático se ejecute pronto, antes de que una actualización pueda sustituir el archivo. |
| `CheckAsync(cli, updates)` | `new UpdateService(executablePath: cli).CheckAsync(repository, includePrereleases, AppInfo.ParsedVersion ?? 0.0, ...)`: pregunta a GitHub Releases si hay una versión más nueva. Pasa la ruta de la **CLI** porque la CLI es lo que sustituirá `earshot update`. Lanza una excepción cuando no puede preguntar (la atrapa `MainViewModel.CheckUpdates`). |
| `InstallAsync(engine)` | `Task.Run(() => engine.RunCli("update"))`: la CLI hace la descarga, la comprobación SHA-256 y el cambio de archivos de los dos programas. |
| `AppOnDiskIsNewer(recorderVersion)` | True cuando el grabador informa una versión más nueva que esta ventana **y** la marca del archivo instalado de la app es distinta de `StartedFrom`. |
| `Stamp()` (privado) | `FileInfo(Executables.InstalledPath(Environment.ProcessPath))` → `(LastWriteTimeUtc, Length)`, o `null`. |

¿Por qué una marca y no la versión del archivo? El comentario lo responde: *"Its version cannot be read from here:
Windows answers with the version of the image this window runs, even once an update replaced the file; a different
file is enough."* (su versión no se puede leer desde aquí: Windows responde con la versión de la imagen que ejecuta
esta ventana, incluso cuando una actualización ya sustituyó el archivo; basta con que el archivo sea distinto). Exigir
**las dos** condiciones evita reabrir cuando solo se actualizó la CLI (sin cambio en el archivo de la app), lo que
entraría en un bucle infinito.

### DetailsService

Archivo: [`Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs).

**Qué es.** Un `ObservableObject` que escribe los **detalles de las reuniones** (asunto, etiquetas, personas, resumen
corto; ver [Core: detalles](core-details.md)) desde la app, para reuniones más antiguas o para una reunión otra vez.
El grabador los escribe solo después de cada reunión nueva; este servicio es para los botones de la app. `MainViewModel`
crea una instancia que **comparten** la página Reuniones (una reunión) y la página Resúmenes con IA (todas las
reuniones), así que ambas ven el mismo `IsRunning` y el mismo progreso.

| Miembro | Significado |
|---|---|
| `IsRunning` (`[ObservableProperty]`) | Hay un lote en curso |
| `ProgressText` (`[ObservableProperty]`) | "Escribiendo detalles: 3 de 18 reunión(es)…" (`details.progress`), `null` cuando está inactivo |
| Evento `Described` | Se lanza después de cada reunión cuyos detalles se escribieron (la página Reuniones recarga su lista) |
| `Ready(options, vault)` | `DetailsGenerator.Problem(options, vault) is null`: el modelo local está descargado, o el proveedor tiene una clave |
| `Cancel()` | Cancela el lote en curso |

**`RunAsync(options, transcripts)`**, línea por línea:

```csharp
if (IsRunning || transcripts.Count == 0)
{
    return (0, 0, null);
}

IsRunning = true;
_cancel = new CancellationTokenSource();
var written = 0;
var failed = 0;
ProgressText = Loc.F("details.progress", 0, transcripts.Count);
```

Un lote a la vez; una segunda llamada mientras está ocupado no hace nada.

```csharp
await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
{
    if (result.Details is null) { failed++; }
    else { written++; Described?.Invoke(result.TranscriptPath); }
    ProgressText = Loc.F("details.progress", written + failed, transcripts.Count);
}, _cancel.Token);
return (written, failed, null);
```

El callback se ejecuta después de cada reunión. Como Core no usa `ConfigureAwait(false)`, las continuaciones vuelven
al thread de interfaz que hizo el await, así que es seguro actualizar `ProgressText` y lanzar `Described` ahí.

```csharp
catch (OperationCanceledException) { return (written, failed, null); }
catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException or UnauthorizedAccessException)
{
    Log.Warning($"Could not write meeting details from the app: {ex.Message}");
    return (written, failed, ex.Message);
}
finally
{
    _cancel.Dispose(); _cancel = null; IsRunning = false; ProgressText = null;
}
```

Cancelar no es un error. Los fallos esperados (el `llama-server` local no arrancó, el proveedor agotó el tiempo...)
devuelven su mensaje a quien llama, que lo muestra. El `finally` siempre deja libre el servicio.

### IDialogs y Dialogs

Archivo: [`Services/Dialogs.cs`](../../../../src/Earshot.App/Services/Dialogs.cs).

`IDialogs` es la única interfaz de la app. Existe para que las pruebas puedan responder preguntas sin pantalla
(`NoDialogs` en `tests/Earshot.App.Tests/Support/Fakes.cs` responde "no" y cancela los selectores).

| Método | Implementación en `Dialogs` |
|---|---|
| `ConfirmAsync(title, message, yes)` | `ShowMessageAsync` de MahApps **dentro** de la `MetroWindow` principal, con `yes` y "Cancelar", **foco en Cancelar** (`DefaultButtonFocus = Negative`: Enter no confirma por accidente una acción destructiva), sin animaciones. Si todavía no hay `MetroWindow`, usa un `MessageBox` de Windows. |
| `AlertAsync(title, message)` | Igual, con un único botón "OK". |
| `PickFolder(initial)` | El `OpenFolderDialog` de WPF (nuevo en .NET 8), empezando en `initial` si existe. |
| `PickFile(filter)` | `OpenFileDialog` con `CheckFileExists = true`. |

### EngineClient

Archivo: [`Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs).

**Qué es.** La única puerta de la app hacia el grabador. Nunca graba; lee lo que publica el grabador y le envía las
mismas señales que la CLI y el menú del icono junto al reloj. Todos los miembros son `virtual` para que las pruebas
puedan sustituirlo (`StoppedEngine` devuelve "no está en marcha, no hay CLI").

```mermaid
flowchart LR
    App["EngineClient (app)"] -- "Mutex.TryOpenExisting(lock Run)" --> Lock[("Local\\Earshot.Run")]
    App -- "StatusFile.Read()" --> Status[("status.json")]
    App -- "Activa eventos con nombre: Stop, Pause, Skip, Retry" --> Rec["earshot run --background"]
    App -- "PauseState.Write / Clear" --> Pause[("archivo de pausa")]
    App -- "Process.Start" --> Rec
    Rec -- "retiene" --> Lock
    Rec -- "escribe cada segundo" --> Status
```

| Miembro | Cómo |
|---|---|
| `BackgroundVariable = "EARSHOT_BACKGROUND"` | Marca el proceso iniciado como el grabador en segundo plano (igual que `BackgroundMode.Variable` en la CLI) |
| `CliPath` | `Executables.FindCli()`: `EARSHOT_CLI` si está definida y el archivo existe; si no, `earshot.exe` junto a la app; si no, `null` |
| `IsRunning` | `EngineControl.IsRunningElsewhere()`: ¿se puede abrir el mutex con nombre del grabador? |
| `Status()` | `null` si no está en marcha; si no, `StatusFile.Read()`, y también `null` si la instantánea está **desactualizada** (más de 5 s: el grabador se colgó o murió sin limpiar) |
| `Start()` | Ver abajo |
| `RunCli(params args)` | Ejecuta `earshot.exe` con los argumentos, sin ventana, espera **hasta 10 minutos**, true si salió con 0. Se usa para `update` y `connect`. |
| `Stop()` | `!EngineControl.RequestStop() \|\| WaitUntilStopped(30 s)`: si nadie escucha "stop", ya está detenido (true) |
| `Restart()` | `Stop() && Start()`: para que los ajustes que necesitan un reinicio surtan efecto |
| `Pause(duration)` | Escribe la hora de fin de la pausa (`PauseState.Write`) y le indica al grabador que la recargue |
| `Resume()` | Borra el archivo de pausa y envía la señal |
| `Skip()` | `EngineControl.RequestSkip()`: "Descartar": detener y borrar la reunión que se está grabando |
| `RetryFailed()` | `EngineControl.RequestRetry()`: volver a transcribir las reuniones que fallaron |
| `IsBusy(status)` (static) | Grabando, transcribiendo, o reuniones en la cola: un reinicio ahora interrumpiría trabajo |

**`Start()`**:

```csharp
var info = new ProcessStartInfo(cli)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(cli) ?? Environment.CurrentDirectory,
};
info.ArgumentList.Add("run");
info.ArgumentList.Add("--background");
info.Environment[BackgroundVariable] = "1";
try
{
    using var process = Process.Start(info);
    return process is not null && EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20));
}
catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start the recorder.", ex); return false; }
```

- `ArgumentList` (no una única cadena `Arguments`) evita errores de entrecomillado.
- `CreateNoWindow` + `EARSHOT_BACKGROUND=1`: la CLI arranca sin consola y sabe que es el grabador en segundo plano
  (solo muestra el icono junto al reloj). Esto replica `BackgroundMode.CreateStartInfo` de la CLI.
- No espera a que el proceso *termine* (funciona durante días); espera hasta que el grabador **tiene su lock**
  (consultando hasta 20 s), lo que significa que arrancó de verdad.
- Liberar el objeto `Process` solo libera el handle; el grabador sigue funcionando.

Cómo funcionan las señales entre procesos se explica en
[Comunicación entre procesos](../08-concepts/inter-process-communication.md).

### ModelSetup

Archivo: [`Services/ModelSetup.cs`](../../../../src/Earshot.App/Services/ModelSetup.cs).

Descarga lo que necesita una configuración, "like the command line does" (como lo hace la línea de comandos). La regla
de *qué* se necesita vive en Core (`ModelRequirements.Missing`, commit `a224991` "one rule for which models a
configuration still needs"), así que el aviso de la app, la ventana de configuración inicial y la CLI coinciden.

| Miembro | Qué hace |
|---|---|
| `Missing(options)` | `ModelRequirements.Missing(options)`: Whisper y VAD al transcribir, modelos de personas al diarizar, el modelo de lenguaje local cuando este equipo escribe los detalles |
| `Step(options, model)` | El nombre del paso que se informa con el progreso: el nombre del modelo Whisper, `"vad"`, `"diarization"` o `"details"` |
| `DownloadModelAsync(options, model, progress, ct)` | Crea la carpeta, `ModelDownloader.DownloadAsync` con un callback `(received, total)` convertido en progreso de 0 a 1 (solo cuando se conoce el tamaño), registra en el log |
| `DownloadMissingAsync(options, progress, ct)` | Para cada elemento que falta: informa su paso en 0, descarga (VAD, diarización, detalles vía `DetailsSetup.DownloadMissingAsync`, Whisper vía `DownloadModelAsync`), informa el paso en 1. Cada informe es un `DownloadProgress(Step, Value, Received, Total)`; los bytes vienen con Whisper, el más grande |

El progreso usa `IProgress<T>` / `Progress<T>`: un `Progress<T>` creado en el thread de interfaz publica sus
callbacks de vuelta en ese thread, así que la barra de progreso de la ventana de configuración inicial se puede
actualizar desde una descarga que se ejecuta en cualquier thread.

### DownloadProblem y DownloadEstimate

Archivos: [`Services/DownloadProblem.cs`](../../../../src/Earshot.App/Services/DownloadProblem.cs),
[`Services/DownloadEstimate.cs`](../../../../src/Earshot.App/Services/DownloadEstimate.cs).

El mensaje de una excepción viene en inglés o en el idioma de Windows y dice qué se rompió, no qué hacer.
`Describe(ex)` lo registra en el log y devuelve una frase en el idioma de la app: el servidor se negó (con su código),
sin conexión (también para `DownloadInterruptedException`), un archivo dañado, el disco lleno, un archivo en uso, o un
archivo que no se pudo guardar. `Is(ex)` distingue una descarga fallida de un bug, que sigue saliendo a la luz. La
configuración inicial, la página de modelos, la de IA y la descarga del pie usan lo mismo.

`DownloadEstimate` guarda los últimos 15 segundos de `(hora, bytes)` y divide lo que falta por esa velocidad; en los dos
primeros segundos no dice nada. `Describe` da "faltan unos 5 min" o "falta menos de un minuto", `Size` da "1,1 GB" o
"574 MB" con el separador decimal del idioma.

### SaveResult y SettingsService

Archivo: [`Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs).

`SaveResult(bool Saved, IReadOnlyList<string> Errors, bool NeedsRestart)`: qué pasó con un cambio.

`SettingsService` "reads and writes the same configuration file as `earshot config set`" (lee y escribe el mismo
archivo de configuración que `earshot config set`). Guarda dos copias de las opciones:

| Campo | Significado |
|---|---|
| `Options` | Lo que leen y editan las páginas (público, se sustituye al recargar) |
| `_saved` | Una copia profunda de lo que hay en disco, para comparar y para deshacer |

```mermaid
flowchart TB
    E["Edit(edit)"] --> A["edit(Options)"]
    A --> V{"ConfigValidator.Validate(Options)"}
    V -- errores --> U["Options = Clone(_saved); Reloaded()"] --> R1["SaveResult(false, errors, false)"]
    V -- ok --> C["changed = LiveConfig.Changed(_saved, Options)"]
    C --> W["ConfigStore.Save(Options) (atómico)"]
    W --> S["_saved = Clone(Options)"]
    S --> R2["SaveResult(true, [], changed.Any(IsRestartOnly))"]
```

| Miembro | Qué hace |
|---|---|
| `Path`, `Exists` | El archivo de configuración (`EARSHOT_CONFIG`; si no, `%APPDATA%\Earshot\config.json`, o `EARSHOT_HOME`) y si existe |
| `Load()` | `Options = store.Load()`; `_saved = Clone(Options)`; lanza `Reloaded` |
| `ReloadIfChanged()` | Carga el archivo; si `LiveConfig.Changed(onDisk, _saved)` está vacío, no hace nada. Un archivo que se está escribiendo o que se rompió a mano (`InvalidOperationException`, `IOException`) se ignora: "keep what we have" (quedarse con lo que tenemos). Si no, `Load()`. Se llama cada vez que se selecciona una página, para que aparezca un cambio hecho con `earshot config set`. |
| `Save()` | Valida; si hay errores, los devuelve **sin tocar el archivo**; si no, calcula las claves cambiadas, guarda, actualiza `_saved` e informa si alguna clave cambiada solo se aplica al reiniciar (`LiveConfig.IsRestartOnly`: `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`) |
| `Edit(edit)` | Aplica, `Save()`; si no se guardó, restaura `Options` a partir de `_saved` y lanza `Reloaded` para que todas las páginas vuelvan a leer |
| `Preview(edit)` | Una copia con el cambio aplicado y los errores del validador, sin conservarla ni guardarla: así comprueba la configuración inicial las respuestas, y sabe qué descargar, antes de que exista `config.json` |
| `Clone` (privado) | Serializa con `ConfigStore.Serialize` y deserializa: una copia profunda que usa exactamente las reglas JSON del archivo |

El evento `Reloaded` es lo que mantiene coherente toda la app: `SettingsPage` se suscribe con
`OnPropertyChanged(string.Empty)` (todos los bindings vuelven a leer), `TranscriptionViewModel` recarga su lista de
vocabulario, `HomeViewModel` recarga las reuniones recientes, `AiViewModel` recarga sus secciones, `TasksViewModel`
vuelve a leer los archivos de tareas, `TaskSettingsViewModel` recarga proyectos, herramientas y botones de envío,
`MainViewModel` refresca los modelos.

### ThemeService

Archivo: [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs). De `d964d9e`: "Theme and
accent follow Windows' app mode and accent color (and change with them) until the user picks their own. Any accent
stays readable: the fill, the text on it and the accent as text keep WCAG AA contrast." (El tema y el color de énfasis
siguen el modo de apps y el color de énfasis de Windows, y cambian con ellos, hasta que el usuario elige los suyos.
Cualquier color de énfasis sigue siendo legible: el relleno, el texto sobre él y el énfasis como texto mantienen
contraste WCAG AA.)

**Estado.** `EarshotBlue = #1784B4`; `Presets` (Blue = azul de Earshot, Teal `#00838F`, Green `#2E8B57`, Purple
`#7B4FC9`, Pink `#C23B80`, Red `#C73E3A`, Orange `#C86A10`, Graphite `#5D6B7A`); `_current` (las preferencias que se
siguen); `DarkCard = #2B2B2E` y `LightWindow = #F4F5F7` (copiados de las paletas, ver abajo).

| Miembro | Qué hace |
|---|---|
| `IsDark(choice)` | `Dark` → true, `Light` → false, `System` → `WindowsUsesDarkApps()` |
| `AccentColor(choice)` | `System` → `WindowsAccent() ?? EarshotBlue`; un preset → su color |
| `Apply(app, preferences)` | Ver abajo |
| `AccentBrushes(accent, dark)` | Los tres colores de énfasis, ajustados por contraste |
| `Readable(color, toward, against)` | Mezcla `color` hacia `toward` en pasos de 5 % hasta que el contraste sea ≥ 4.5 |
| `IsPalette(uri)` | ¿Es este diccionario combinado el `Dark.xaml`/`Light.xaml` de Earshot? |
| `Contrast(a, b)`, `Luminance(color)` | Fórmulas de WCAG 2 |
| `Mix(color, with, amount)` | Mezcla lineal por canal, redondeada |
| `Follow(app, preferences)` | Se suscribe una vez a los cambios de preferencias de Windows |
| `WindowsUsesDarkApps()` | Registro `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, `AppsUseLightTheme == 0` |
| `WindowsAccent()` | Registro `HKCU\Software\Microsoft\Windows\DWM`: `AccentColor` (ABGR); si no, `ColorizationColor` (ARGB); si no, `null` |

**`Apply`, línea por línea:**

```csharp
var dark = IsDark(preferences.Theme);
var accent = AccentColor(preferences.Accent);
var theme = ThemeManager.Current.AddTheme(RuntimeThemeGenerator.Current.GenerateRuntimeTheme(dark ? "Dark" : "Light", accent)!);
ThemeManager.Current.ChangeTheme(app, theme);
```

1. MahApps/ControlzEx construye un tema completo (todos los pinceles propios de MahApps) a partir de una base
   (`Dark`/`Light`) y de cualquier color, y lo pone en la aplicación. Esto cambia el color de los controles de MahApps
   (interruptores, cuadros combinados, anillos de progreso).

```csharp
var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/earshot-app;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
var merged = app.Resources.MergedDictionaries;
var old = merged.FirstOrDefault(d => IsPalette(d.Source));
if (old is not null) { merged[merged.IndexOf(old)] = palette; }
else { merged.Insert(0, palette); }
```

2. La paleta propia de Earshot sustituye a la anterior **en la misma posición**. `IsPalette` debe reconocer las dos
   formas de escribirla: `App.xaml` la nombra `"Themes/Dark.xaml"` (relativa), y un cambio posterior usa la URI
   `pack://` completa. El commit `d964d9e` anota "Switching theme now replaces the palette App.xaml loads"; la prueba
   `ThePaletteIsFoundHoweverItIsNamed` lee el `App.xaml` real para mantener las dos sincronizadas, y
   `The_palette_follows_the_theme` comprueba que hay exactamente una paleta combinada.

```csharp
foreach (var (key, color) in AccentBrushes(accent, dark))
{
    var brush = new SolidColorBrush(color);
    brush.Freeze();
    app.Resources[key] = brush;
}

Follow(app, preferences);
```

3. Los pinceles de énfasis van **directamente** a `app.Resources`, donde se busca *antes* que en los diccionarios
   combinados; así sustituyen los valores `E.Accent`, `E.AccentFill` y `E.OnAccent` de los archivos de paleta. Todas
   las vistas usan `DynamicResource`, así que sustituir la entrada cambia el color de la ventana abierta. `Freeze()`
   hace el pincel inmutable y más barato (sin seguimiento de cambios, compartible entre threads).
4. `Follow` sigue vigilando a Windows.

**`AccentBrushes`:**

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);
var text = dark ? Readable(accent, Colors.White, DarkCard) : Readable(accent, Colors.Black, LightWindow);
yield return ("E.AccentFill", fill);
yield return ("E.OnAccent", Colors.White);
yield return ("E.Accent", text);
```

| Clave | Se usa para | Regla |
|---|---|---|
| `E.AccentFill` | Botones de énfasis, el elemento seleccionado de la barra lateral, la insignia "En uso" | Se oscurece hasta que el texto **blanco** sobre él llega a 4.5:1 |
| `E.OnAccent` | Texto sobre el relleno | Siempre blanco |
| `E.Accent` | El énfasis usado *como texto o icono* sobre la ventana (texto del logotipo, enlaces, bordes de foco, anillos) | Tema oscuro: se aclara hasta 4.5:1 contra la tarjeta más oscura; tema claro: se oscurece hasta 4.5:1 contra la ventana más clara |

Valores reales (calculados con las fórmulas del código): el azul de Earshot `#1784B4` solo tiene 4.20:1 contra el
blanco, así que el relleno pasa a `#167DAB` (un paso de 5 % hacia el negro, 4.61:1). Como texto sobre tarjetas oscuras
pasa a `#459DC3` (20 % hacia el blanco); sobre la ventana clara, `#1577A2`. Un amarillo pálido `#FFD700` se convierte
en un relleno `#806C00`. La derivación paso a paso está en [Contraste de color (WCAG)](../08-concepts/color-contrast-wcag.md).

**`Follow`:**

```csharp
var subscribed = _current is not null;
_current = preferences;
if (subscribed) { return; }

SystemEvents.UserPreferenceChanged += (_, e) =>
{
    if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle &&
        _current is { } current && (current.Theme == ThemeChoice.System || current.Accent == AccentChoice.System))
    {
        app.Dispatcher.BeginInvoke(() => Apply(app, current));
    }
};
```

- Se suscribe **una vez** por proceso; las llamadas posteriores solo sustituyen `_current`.
- Windows informa un cambio de modo de apps o de color de énfasis como un cambio de preferencia `General` (o
  `Color`/`VisualStyle`). Volver a aplicar solo importa si algo sigue a Windows.
- `BeginInvoke` porque `SystemEvents` puede lanzar el evento en su propio thread.
- (`is A or B or C && ...` se interpreta como `(is A or B or C) && ...`: los combinadores de patrones tienen más
  precedencia que `&&`.)

---

## Temas

### Dark.xaml y Light.xaml

[`Themes/Dark.xaml`](../../../../src/Earshot.App/Themes/Dark.xaml), [`Themes/Light.xaml`](../../../../src/Earshot.App/Themes/Light.xaml).
Las mismas 19 claves en ambos, todas `SolidColorBrush`:

| Clave | Oscuro | Claro | Se usa para |
|---|---|---|---|
| `E.Window` | `#232325` | `#F4F5F7` | Fondo de la ventana |
| `E.Sidebar` | `#1E1E20` | `#ECEDF0` | Barra lateral, pie, barra de título |
| `E.Card` | `#2B2B2E` | `#FFFFFF` | Tarjetas |
| `E.CardBorder` | `#3A3A3E` | `#E0E2E6` | Bordes de tarjetas y campos, brillo de la ventana |
| `E.Divider` | `#343438` | `#ECEDF0` | Líneas entre filas; fondo de los medidores |
| `E.Text` | `#ECECEE` | `#1F2328` | Texto principal |
| `E.SubText` | `#A3A3AA` | `#5C636E` | Texto secundario, iconos |
| `E.Header` | `#8E8E96` | `#6B7280` | Cabeceras de sección (GENERAL) |
| `E.Hover` | `#303034` | `#E4E6EA` | Fondo al pasar el ratón |
| `E.Accent`, `E.AccentFill`, `E.OnAccent` | `#12B9F8`, `#1784B4`, blanco | `#0E9BD6`, `#1784B4`, blanco | `ThemeService` los sustituye al arrancar (ver arriba) |
| `E.Input` | `#252528` | `#FFFFFF` | Cuadros de texto, botones |
| `E.Recording`, `E.Working`, `E.Ok`, `E.Idle` | `#F0504A`, `#F5A524`, `#3CC47C`, `#8E8E96` | `#D93A33`, `#C98200`, `#1E9E5A`, `#8A9099` | Punto de estado e iconos |
| `E.Banner`, `E.BannerBorder` | `#3A3220`, `#6B5A2A` | `#FFF6DD`, `#E8CF8A` | Avisos y notas |

`ThemeService.DarkCard` y `LightWindow` son copias de `E.Card` (oscuro) y `E.Window` (claro): el comentario lo dice, y
cambiar uno sin el otro rompería la garantía de contraste.

### Styles.xaml

[`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml), 621 líneas. Todo lo siguiente lo comparten
todas las páginas:

| Clave / destino | Tipo | Qué es |
|---|---|---|
| `BoolToVisibility`, `InverseBoolToVisibility`, `Not` | Converters | Ver [Controles](#inversebooltovisibilityconverter-y-notconverter) |
| `E.SectionHeader`, `E.PageTitle`, `E.TextStyle`, `E.SubTextStyle`, `E.CardTitle`, `E.NoteText` | Estilos de `TextBlock` | Escala tipográfica: 11.5 / 20 / 13 / 12 / 14 / 12.5 pt |
| `c:PageHeader` | Estilo implícito + template | Título + una frase |
| `E.CardStyle`, `E.BannerCard`, `E.Notice` | Estilos de `Border` | Tarjeta (esquinas de 8 px), tarjeta de aviso, caja de nota suave |
| `E.PageBody` | Estilo de `StackPanel` | Los mismos márgenes (`24,6,24,24`) y `MaxWidth="780"` en todas las páginas |
| `E.Busy` | Estilo de `ProgressRing` | Anillo del color de énfasis, colapsado mientras `IsActive` es false |
| `c:IconLabel`, `c:SettingsCard`, `c:SettingRow`, `c:HelpButton` | Estilos implícitos + templates | Ver [Controles](#controles) |
| `E.NavItem` | Estilo de `ListBoxItem` | Entrada de la barra lateral: título de sección opcional encima (`{Binding Section}`), fondo al pasar el ratón, relleno de énfasis cuando está seleccionada |
| `E.Button`, `E.AccentButton`, `E.Tag`, `E.IconButton`, `E.LinkButton` | Estilos de `Button` | Cada uno con su propio trigger de **foco de teclado** (`6aefd0d`); el botón de énfasis dibuja un anillo *por dentro* en el color del texto, porque un borde de énfasis no se vería sobre el relleno de énfasis |
| `ToolTip` (implícito) | `BasedOn MahApps.Styles.ToolTip` | `MaxWidth 380`, padding y un `DataTemplate` para contenido `string` que **hace saltos de línea** |
| `E.Toggle`, `E.Combo`, `E.TextBox`, `E.Number` | Estilos de controles de MahApps | Sin texto On/Off, 32 px de alto, esquinas de 6 px, fondo `E.Input` |
| `E.ChoiceList`, `E.ChoiceCard`, `E.ChoiceRow` | Estilos de `ListBox` / de elementos | Una lista dispuesta en la página; tarjetas con borde de énfasis y marca de verificación cuando están seleccionadas (proveedor); filas con un anillo y un punto tipo botón de opción (modelos) |
| `E.Meter` | Estilo de `ProgressBar` | Medidor de nivel de 6 px, 0–1 |
| `E.ModelRow` | `DataTemplate` | Una fila de modelo descargable: nombre, tamaño, "En uso", descripción, progreso, Descargar / Usar / marca de verificación |

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Se abre la app cuando ya está abierta | `TryClaim` falla, se le pide a la ventana abierta que pase al frente (evento `.Show` → `BringToFront`), el nuevo proceso sale. |
| Se abre la app con el panel del terminal abierto | `RequestClose()` hace que el panel se cierre (el grabador sigue); la app espera hasta 5 s por el papel. |
| Se abre el panel con la app abierta | El propio `TryClaim` del panel falla y le pide a la app que pase al frente. La app nunca registra un manejador de cierre, así que no se la puede cerrar de esta forma. |
| Falta `earshot.exe` junto a la app | "No se encontró earshot.exe junto a la aplicación. Vuelve a instalar Earshot." y código de salida 1. `EARSHOT_CLI` puede apuntar un build de desarrollo a una CLI en otro lugar. |
| `config.json` tiene JSON inválido | Un mensaje con el error del parser, la oferta de abrir el archivo, código de salida 1. El archivo no se sobrescribe. |
| `earshot config set` cambia `config.json` con la app abierta | La siguiente selección de página llama a `ReloadIfChanged()`; las páginas vuelven a leer a través de `Reloaded`. |
| Un valor escrito en la app es inválido | `ConfigValidator` lo rechaza, el archivo no se toca, `Options` se restaura, la página muestra el valor anterior y el pie dice "Este valor no se guardó:" con el mensaje (en inglés) del validador. |
| La ventana de configuración inicial se cierra durante la descarga | `config.json` todavía no existe, así que el siguiente arranque vuelve a mostrar la configuración y la descarga continúa donde paró. |
| El grabador muere o se cuelga | `status.json` se vuelve más antiguo que 5 s, `Status()` devuelve `null`; sin el lock, `IsRunning` es false y aparece el aviso "Earshot no se está ejecutando" con un botón Iniciar. |
| Una actualización sustituyó `earshot-app.exe` con la ventana abierta | La ventana sigue ejecutando el código viejo desde `earshot-app.exe.old`. Cuando el grabador (reiniciado con la nueva versión) informa una versión más nueva y la marca del archivo cambió, `Reopen` inicia el archivo instalado y sale. |
| Windows cambia al modo oscuro | Si el tema o el color de énfasis siguen a Windows, `UserPreferenceChanged` → `Apply` en el thread de interfaz; cada pincel `DynamicResource` se actualiza en su sitio. |
| Windows ofrece un color de énfasis muy pálido o muy oscuro | `AccentBrushes` lo oscurece o aclara hasta llegar a 4.5:1; `AnyAccentStaysReadable` prueba blanco, negro, amarillo, azul marino y otros. |
| `app.json` está dañado | Valores por defecto (seguir a Windows), sin mostrar ningún error. |
| Se hace clic en un globo de tarea junto al reloj | El icono escribe `tasks` con `AppPageRequest.Write` y abre la app. Una ventana nueva navega a ella en `ShowMain`; una ya abierta, en `BringToFront`. `Take()` borra el archivo, y un pedido de más de un minuto se ignora. |
| Falta una clave de traducción | Se muestra la propia clave; `EveryKeyUsedByTheAppIsTranslated` falla en la CI para las claves literales. Las claves compuestas en tiempo de ejecución (`prefs.accent.*`, `details.tier.*`) no quedan cubiertas por esa prueba. |
| Una excepción escapa de un comando | `OnUnhandledException` la registra en el log y muestra su mensaje; la ventana sigue abierta. |

## Ajustes que afectan a este módulo

**Preferencias de la app (`app.json`, no `config.json`):**

| Clave | Valores | Por defecto | Se aplica |
|---|---|---|---|
| `Theme` | `System`, `Light`, `Dark` | `System` | Al instante (`ThemeService.Apply`) |
| `Accent` | `System`, `Blue`, `Teal`, `Green`, `Purple`, `Pink`, `Red`, `Orange`, `Graphite` | `System` | Al instante |
| `Language` | `System`, `English`, `Portuguese`, `Spanish` | `System` | La ventana se reabre en Preferencias |

**Variables de entorno** ([Variables de entorno](../08-concepts/environment-variables.md)):

| Variable | Efecto aquí |
|---|---|
| `EARSHOT_LANG` | `en`/`pt`/`es`: se impone a la elección de idioma y a Windows |
| `EARSHOT_CLI` | Ruta del `earshot.exe` que maneja la app (builds de desarrollo, pruebas) |
| `EARSHOT_HOME` | Reubica `app.json`, `config.json` y los nombres de los objetos del kernel (una copia de prueba no ve la instalada) |
| `EARSHOT_CONFIG` | Ruta de `config.json` |
| `EARSHOT_APP_HANDOVER`, `EARSHOT_APP_PAGE` | Internas: las define `Reopen` para el proceso sustituto |
| `EARSHOT_BACKGROUND` | Interna: la define `EngineClient.Start` para el proceso del grabador |

**Claves de `EarshotOptions` que leen los servicios:** `Updates.Repository` y `Updates.IncludePrereleases`
(`AppUpdater.CheckAsync`), `Details.*` y `Model.*` (`DetailsService`, `ModelSetup`). Qué claves necesitan reiniciar el
grabador lo dice `LiveConfig.RestartOnly` (arriba); para ellas la app muestra el aviso "Algunos cambios se aplican
cuando Earshot se reinicia.".

## Pruebas

Todas en [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/). Ver también [Pruebas](../04-tests/01-tests.md).

| Clase de prueba | Métodos | Qué demuestra |
|---|---|---|
| `ThemeTests` | `EverythingFollowsWindowsUntilTheUserPicks`, `ChoicesAreRemembered`, `ADamagedFileMeansTheDefaults` | Valores por defecto de `AppPreferences`, ida y vuelta con nombres de enum, archivo dañado → valores por defecto |
| | `AnyAccentStaysReadable` (8 colores × oscuro/claro) | Relleno frente a texto blanco y texto de énfasis frente al fondo son ≥ 4.5:1 para cualquier color de énfasis |
| | `ContrastMatchesWcag`, `PresetAccentsAreTheirOwnColors` | La fórmula da 21:1 para negro/blanco y 1:1 para colores iguales; los presets son distintos entre sí |
| | `ThePaletteIsFoundHoweverItIsNamed` | `IsPalette` reconoce la paleta tal como la nombra de verdad `App.xaml`, y la forma `pack://`; no el tema de MahApps |
| `LocalizationTests` | `EveryKeyUsedByTheAppIsTranslated` | Toda clave literal en `.xaml` y `.cs` existe en `Strings.Table` |
| | `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | Ningún texto pt/es vacío (en solo puede estar vacío para `model.*`); `{0}`, `{1}`... coinciden entre idiomas |
| | `EveryModelHasADescriptionInEveryLanguage`, `ModelDescriptionsFallBackToTheCatalogInEnglish` | `model.<name>` existe para cada modelo del catálogo; `Optional` devuelve null en inglés |
| | `LanguageFollowsTheSwitch`, `LanguageCodes`, `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish` | `T`/`F` por idioma; una clave que falta devuelve la clave; `FromCode`; orden de `Resolve` |
| | `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Los mensajes compuestos no tienen fragmentos en inglés ni espacios dobles (commit `95eeb31`) |
| `SettingsTests` | `AValidChangeIsSaved`, `AnInvalidChangeIsUndoneAndNotSaved`, `SomeChangesNeedARestart`, `ChangesMadeByTheCommandLineAreReloaded` | `SettingsService.Edit`, validación y deshacer, `NeedsRestart`, `ReloadIfChanged` |
| `EngineClientTests` | `Running_the_command_line_says_whether_it_ended_well`, `Without_the_command_line_nothing_runs`, `Installing_an_update_runs_earshot_update` | Códigos de salida de `RunCli` (con `cmd.exe` en lugar de `earshot.exe`); `AppUpdater.InstallAsync` ejecuta `update` |
| `FrontWindowTests` | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`, `TheAppDoesNotCloseWhenAskedToGiveWay` | La regla de una sola ventana, con **nombres de objetos del kernel solo para pruebas** para no tocar nunca un Earshot real |
| `SetupDownloadTests` | `TheDownloadSaysHowMuchAndHowLong`, `EachProblemHasItsOwnWords` | `DownloadEstimate` y `DownloadProblem`, en el idioma de la app |
| `ExecutablesTests` | `AnUpdatedWindowFindsItsInstalledFile`, `FindsTheOtherProgramNextToIt` | `.exe.old`, `.exe.old2` → nombre instalado (`.exe.older` no); la app y la CLI se encuentran mutuamente |
| `ViewsTests` | `The_palette_follows_the_theme`, `The_shared_styles_work` | Una sola paleta después de `Apply`; `E.Busy` se colapsa; `IconLabel` no es una parada de Tab; **`SettingRow` se nombra según su etiqueta con `Info` como ayuda, su cuadro combinado toma la etiqueta como nombre y sigue un cambio de etiqueta, un botón "Cambiar…" conserva sus palabras**; cada estilo de botón tiene un trigger de foco de teclado |
| `TestSetup` | (inicializador de módulo) | Los logs van a `%TEMP%\earshot-app-tests\logs`, no a la carpeta del usuario (`e900061`) |

## Autoevaluación

1. ¿Por qué la app pasa `onCloseRequested: null` a `FrontWindow.TryClaim`, mientras que el panel de la CLI pasa un manejador?
   <details><summary>Respuesta</summary>Solo el panel debe ceder el paso: abrir la app cierra un panel abierto.
   Sin manejador de cierre, la app nunca escucha el evento `.Close`, así que una segunda app (o cualquier otra cosa) no
   puede hacer que se cierre; en su lugar, una segunda app le pide que pase al frente y sale.</details>
2. Después de `earshot update`, ¿por qué la app no puede simplemente leer el recurso de versión de `earshot-app.exe`
   para saber que se actualizó?
   <details><summary>Respuesta</summary>Windows responde con la versión de la imagen que está ejecutando la ventana,
   incluso después de que el archivo se sustituyó. Por eso `AppUpdater` compara la hora y el tamaño del archivo
   instalado con la marca tomada al arrancar, y además exige que el grabador informe una versión más nueva.</details>
3. El usuario elige "Rojo" como color de énfasis en modo oscuro. ¿Qué recursos cambian, y por qué se actualizan los
   controles abiertos?
   <details><summary>Respuesta</summary>`ThemeService.Apply` regenera el tema de MahApps en tiempo de ejecución a
   partir del rojo, vuelve a combinar `Dark.xaml` en la posición de la paleta y escribe en `app.Resources` nuevos
   pinceles congelados para `E.AccentFill`, `E.OnAccent` y `E.Accent` (ajustados por contraste). Todas las vistas
   referencian los pinceles con `DynamicResource`, que se vuelve a resolver cuando se sustituye la entrada.</details>
4. Un ajuste se cambia a un valor inválido. Recorre lo que hace `SettingsService` y lo que ve el usuario.
   <details><summary>Respuesta</summary>`Edit` aplica el cambio a `Options`, `Save` ejecuta `ConfigValidator`; hay
   errores, así que no se escribe nada. `Edit` restaura `Options` a partir de `_saved` y lanza `Reloaded`;
   `SettingsPage.Save` muestra "Este valor no se guardó:" más los errores en el pie, y `OnPropertyChanged` hace que el
   control muestre el valor anterior.</details>
5. ¿Qué anuncia un lector de pantalla cuando el Tab llega al cuadro combinado de idioma de una fila de ajustes, y qué
   código hace que ocurra?
   <details><summary>Respuesta</summary>La fila es un `Group` con el nombre de su etiqueta y el texto del "?" como
   ayuda (`SettingRowAutomationPeer`), y el cuadro combinado también lleva el nombre de la etiqueta: ya sea por su
   `AutomationProperties.Name` explícito en el XAML o por el binding que añade `SettingRow.OnContentChanged` cuando no
   tiene nombre.</details>
6. ¿Por qué `Loc.T` devuelve la clave en lugar de lanzar una excepción cuando falta una clave?
   <details><summary>Respuesta</summary>Un texto que falta no debe hacer caer una ventana delante de un usuario;
   mostrar la clave hace visible el error, y la prueba `EveryKeyUsedByTheAppIsTranslated` atrapa las claves literales
   antes de la release.</details>
7. ¿Por qué `EngineClient.Start` espera con `EngineControl.WaitUntilRunning` en lugar de `process.WaitForExit`?
   <details><summary>Respuesta</summary>El grabador está pensado para funcionar durante días, así que nunca termina; lo
   que importa es que llegó al punto de tener su lock (arrancó de verdad). La espera está limitada a 20 s.</details>

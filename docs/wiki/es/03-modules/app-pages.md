# Páginas de la aplicación

[← Shell y servicios de la app](app-shell-and-services.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Skill para agentes →](agent-skill.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpetas: [`src/Earshot.App/ViewModels/`](../../../../src/Earshot.App/ViewModels/) y
[`src/Earshot.App/Views/`](../../../../src/Earshot.App/Views/)

```
src/Earshot.App/
├── ViewModels/
│   ├── Common.cs               ← Choice<T>, EngineKind, StatusMonitor (sondea status.json), Notifier (toast + banner de reinicio), IPageShown, SettingsPage
│   ├── MainViewModel.cs        ← NavItem, MainViewModel: barra lateral, página actual, pie, banners, actualizaciones, reapertura
│   ├── SetupViewModel.cs       ← AssistantChoice, SetupViewModel: primera ejecución en tres pasos, con la descarga por detrás; arranca el grabador
│   ├── HomeViewModel.cs        ← QueueItem, HomeViewModel: qué hace Earshot ahora, cola, fallos, reuniones recientes
│   ├── MeetingsViewModel.cs    ← FoundLine, MeetingItem, MeetingsViewModel: lista y búsqueda de reuniones pasadas
│   ├── RecordingViewModel.cs   ← iniciar con Windows, disparador, tiempos, micrófono, salida de los demás, capturas
│   ├── AppsViewModel.cs        ← las aplicaciones de las reuniones: el nombre con que se muestra cada una, grabada o ignorada; AppRow.cs es una línea
│   ├── TranscriptionViewModel.cs ← transcribir o no, idioma, en vivo, vocabulario, prompt, VAD, filtros
│   ├── DownloadableModel.cs    ← clase base de una fila de modelo: descargado / en uso / descargando, Descargar y Usar
│   ├── ModelsViewModel.cs      ← ModelItem, ModelsViewModel: modelos Whisper, GPU/CUDA, modelos de personas, descargas faltantes
│   ├── PeopleViewModel.cs      ← ajustes de diarización y nombres en el texto; aloja VoicesViewModel
│   ├── VoicesViewModel.cs      ← VoiceItem, VoicesViewModel: voces conocidas, enseñar desde una reunión o un archivo, quitar
│   ├── AiViewModel.cs          ← LanguageModelItem, ProviderChoice, ApiModelChoice, AiState, KeyCheck, AiViewModel
│   ├── AiSections.cs           ← AiSection, ApiKeySection, ApiModelPicker, LocalModels, DescribeAllSection, AgentsSection
│   ├── AgentLink.cs            ← Claude o Codex: conectado o no, y el botón que lo cambia
│   ├── TasksViewModel.cs       ← TasksState, TaskCard, SendButton, TaskMeeting, TasksStatus, TasksViewModel: las tarjetas de las tareas detectadas
│   ├── TaskSettingsViewModel.cs ← ProjectRow, ToolRow, TaskSettingsViewModel: la página de ajustes "Tareas con IA"
│   ├── FilesViewModel.cs       ← carpeta de transcripciones, audio guardado, retención, configuración y logs
│   ├── PreferencesViewModel.cs ← AccentOption, PreferencesViewModel: idioma, tema, color de énfasis, notificaciones, actualizaciones, hook
│   └── AboutViewModel.cs       ← versión y enlaces
└── Views/
    ├── MainWindow.xaml(.cs)    ← MetroWindow: barra lateral, banners, área de página, toast, pie
    ├── SetupWindow.xaml(.cs)   ← la ventana de la primera ejecución; rehace su contenido cuando cambia el idioma
    ├── SetupView.xaml(.cs)     ← ese contenido: los tres pasos y la línea con la descarga y los botones
    ├── HomeView.xaml           ← tarjeta "Ahora", cola, fallos, reuniones recientes
    ├── MeetingsView.xaml       ← búsqueda, período, lista de tarjetas de reuniones
    ├── RecordingView.xaml, TranscriptionView.xaml, ModelsView.xaml, PeopleView.xaml, FilesView.xaml,
    │   PreferencesView.xaml    ← páginas de ajustes: PageHeader + encabezados de sección + SettingsCards de SettingRows
    ├── AppsView.xaml           ← la página de AppsViewModel: una línea por aplicación (cuadro del nombre, interruptor) e "Ignorar otra aplicación"
    ├── AiView.xaml(.cs)        ← resúmenes con IA; el code-behind maneja el PasswordBox de la clave de API
    ├── TasksView.xaml          ← línea de estado, luego un bloque por reunión con sus tarjetas de tarea y botones de envío
    ├── TaskSettingsView.xaml   ← "Tareas con IA": detección, quién lee, adónde van, otras herramientas, proyectos, prompt, velocidad
    └── AboutView.xaml          ← logo, versión, privacidad, enlaces, créditos
```

Los `*.xaml.cs` de todas las páginas excepto `AiView.xaml.cs` contienen solo `InitializeComponent()`.

**Piezas fuera de estas carpetas que participan:**

| Pieza | Dónde | Papel aquí |
|---|---|---|
| `SettingsService`, `EngineClient`, `DetailsService`, `ModelSetup`, `AppUpdater`, `IDialogs`, `ThemeService`, `AppPreferences` | [Shell y servicios de la app](app-shell-and-services.md) | Los servicios que usa cada página |
| `SettingRow`, `SettingsCard`, `PageHeader`, `HelpButton`, `IconLabel`, `Styles.xaml`, `Loc`/`{l:T}` | [Shell y servicios de la app](app-shell-and-services.md) | Los bloques con los que se construye cada vista |
| `StatusSnapshot`, `QueueEntry`, `TranscriptionProgress`, `PauseState` | [Pipeline del núcleo](core-pipeline.md) | Lo que lee `StatusMonitor` |
| `TranscriptLibrary`, `MeetingFilter`, `MeetingEntry`, `RecentTranscripts` | [Salida del núcleo](core-output.md) | Lista y búsqueda de reuniones |
| `VoiceLibrary`, `VoiceTeacher`, `VoiceLesson` | [Diarización del núcleo](core-diarization.md) | Página Personas |
| `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `CudaRuntime` | [Transcripción del núcleo](core-transcription.md) | Página Modelos, primera ejecución |
| `AgentConnector` | [Skill para agentes](agent-skill.md#conectar-claude-y-codex-earshot-connect) | Página Resúmenes con IA, primera ejecución: ¿está aquí Claude o Codex, y conectado? |
| `ApiCatalog`, `ApiDetails`, `DetailsCatalog`, `DetailsSetup`, `DetailsGenerator` | [Detalles del núcleo](core-details.md) | Página Resúmenes con IA |
| `TaskStore`, `TaskFile`, `DetectedTask`, `AgentHandoff`, `TaskModels`, `TaskDetectionStatus` | [Detección de tareas](core-task-detection.md) | Páginas Tareas y Tareas con IA |
| `AudioDevices` | [Audio del núcleo](core-audio.md) | Lista de micrófonos |
| `StartupRegistration`, `Shell`, `ApiKeyVault`, `Executables` | [Plataforma del núcleo](core-platform.md) | Entrada de inicio, abrir archivos, claves de API, ruta del CLI |
| `EarshotOptions`, `ConfigValidator`, `LiveConfig` | [Configuración del núcleo](core-configuration.md) | Cada ajuste que editan las páginas |
| Pruebas | `tests/Earshot.App.Tests/` | `ViewsTests`, `StateTests`, `SettingsTests`, `DetailsTests`, `DownloadableModelTests`, `SetupTests`, `SetupDownloadTests`, `AgentLinkTests`, `LocalizationTests`, `TasksTests` |
| Manual de uso | [`docs/manual.es.md`](../../../manual.es.md) | Una sección por página (Inicio, Reuniones, Grabación, Aplicaciones, Transcripción, Modelos, Personas, Resúmenes con IA, Detección de tareas para Tareas y Tareas con IA, Archivos, Preferencias, Acerca de) |

## Para qué sirve

> 📖 **Desde cero:** [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md),
> [Data binding](../08-concepts/data-binding.md), [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md),
> [Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md).

El grabador (`earshot.exe run --background`) no tiene pantalla propia aparte de un icono junto al reloj. Estas
páginas le dan a quien prefiere los clics a una terminal todo lo que ofrece el CLI: ver qué está pasando, encontrar
reuniones pasadas, cambiar cualquier ajuste, descargar modelos, enseñar voces, configurar los resúmenes con IA, entregar a un
agente de IA una tarea encontrada durante una reunión. Cada página es un **view-model** (C#, que se puede probar sin pantalla) y una **vista** (XAML con binding a él). Las
páginas nunca graban y nunca hablan directamente entre sí: comparten el mismo `SettingsService` (un único
`config.json`), el mismo `StatusMonitor` (una única lectura de `status.json`) y el mismo `Notifier` (una única línea
de mensajes).

## Cómo se conectan las páginas

`MainViewModel` construye todas las páginas en su constructor y las conserva durante toda la vida de la ventana:

```mermaid
flowchart TB
    App["App.ShowMain"] --> MVM[MainViewModel]
    App --> Mon["StatusMonitor (DispatcherTimer 600 ms)"]
    App --> Not[Notifier]
    MVM --> Home[HomeViewModel]
    MVM --> Meet[MeetingsViewModel]
    MVM --> Rec[RecordingViewModel]
    MVM --> App2[AppsViewModel]
    MVM --> Tra[TranscriptionViewModel]
    MVM --> Mod[ModelsViewModel]
    MVM --> Ai[AiViewModel]
    MVM --> Tas[TasksViewModel]
    MVM --> TSe[TaskSettingsViewModel]
    MVM --> Peo[PeopleViewModel]
    MVM --> Fil[FilesViewModel]
    MVM --> Pre[PreferencesViewModel]
    MVM --> Abo[AboutViewModel]
    Peo --> Voi[VoicesViewModel]
    Peo -. "comparte" .-> Mod
    Ai --> Sec["Key · Model · Local · All · Agents"]
    DS[DetailsService] --- Meet
    DS --- Sec
    Mon -- Updated --> MVM
    Mon -- Updated --> Home
    Mon -- Updated --> Tas
    Mon -- Updated --> TSe
```

Y esto es lo que ocurre cada 600 ms mientras la ventana está abierta:

```mermaid
sequenceDiagram
    participant T as DispatcherTimer (hilo de la UI)
    participant M as StatusMonitor
    participant E as EngineClient
    participant MV as MainViewModel
    participant H as HomeViewModel
    T->>M: Refresh()
    M->>E: IsRunning (abre el mutex del grabador)
    M->>E: Status() (lee status.json, lo descarta si tiene más de 5 s)
    M->>M: cambian Running, Status, Kind
    M->>MV: Updated → Refresh(): pie, banners, verificación de versión
    M->>H: Updated → Refresh(): tarjeta de estado, medidores, cola, fallos
```

---

## Common.cs

Archivo: [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs).

### Choice&lt;T&gt;

```csharp
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
```

Una opción de una lista desplegable: el valor que se guarda (`TriggerMode.Continuous`, `"pt"`) y el texto que se
muestra. Las vistas hacen binding con
`DisplayMemberPath="Label" SelectedValuePath="Value" SelectedValue="{Binding X}"`, así que la propiedad del
view-model guarda el **valor** y el combo box muestra la **etiqueta**. La sobrescritura de `ToString()` es para los
lectores de pantalla: un elemento de una lista se anuncia con su `ToString()` cuando no tiene otro nombre. Los records
imprimen `Choice { Value = ..., Label = ... }` por defecto; el commit `d58126a` corrigió las listas que "leían cada
elemento como su tipo".

### EngineKind

`Stopped`, `Starting`, `Listening`, `Recording`, `Working`, `Paused`: los seis estados que muestran el punto del pie
y la tarjeta de Inicio. Es la simplificación propia de la aplicación del `EngineState` del grabador más la cola y la
pausa.

### StatusMonitor

"Lee lo que publica el grabador, dos veces por segundo, para todas las páginas." (El intervalo es de 600 ms, así que en
realidad es un poco menos de dos veces por segundo.)

```csharp
public StatusMonitor(EngineClient engine, bool poll = true)
{
    _engine = engine;
    if (poll)
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
        _timer.Start();
    }
}
```

- `poll: false` es para las pruebas (`ViewsTests`), que no llaman nada con un temporizador.
- Un `DispatcherTimer` hace tic **en el hilo de la UI**, así que `Refresh` puede asignar propiedades a las que las
  vistas tienen binding.

```csharp
public void Refresh()
{
    Running = _engine.IsRunning;
    Status = Running ? _engine.Status() : null;
    OnPropertyChanged(nameof(Kind));
    Updated?.Invoke();
}

public static EngineKind Describe(bool running, StatusSnapshot? status) => (running, status) switch
{
    (false, _) => EngineKind.Stopped,
    (true, null) => EngineKind.Starting,
    (true, { State: EngineState.Recording }) => EngineKind.Recording,
    (true, { PausedUntil: not null }) or (true, { State: EngineState.Paused }) => EngineKind.Paused,
    (true, { TranscribingSession: not null }) or (true, { QueueLength: > 0 }) => EngineKind.Working,
    _ => EngineKind.Listening,
};
```

El **orden** de las ramas del switch es la prioridad: grabar gana a la pausa, la pausa gana a trabajar. En ejecución
pero sin un estado reciente es "Starting" (el grabador tiene su lock pero todavía no ha escrito `status.json`). La
prueba `StateTests.KindFollowsTheRecorder` cubre cada rama, incluida "grabando con dos reuniones en cola sigue siendo
Recording".

### Notifier

La línea de mensajes en la parte inferior de la ventana y el banner de reinicio.

| Miembro | Significado |
|---|---|
| `Message` | El texto que se muestra; `null` oculta el toast (un `DataTrigger` sobre `{x:Null}` en `MainWindow.xaml`) |
| `IsError` | Icono rojo de alerta en lugar de una marca verde |
| `RestartPending` | Muestra el banner "Algunos cambios se aplican cuando Earshot se reinicia" |
| `Info(msg)`, `Error(msg)` | Muestran el mensaje y (re)inician un `DispatcherTimer` de 6 segundos que borra `Message` |

### IPageShown

```csharp
public interface IPageShown
{
    void OnShown();
}
```

"Una página que se pone al día cada vez que se abre." El commit `38016c0` sustituyó "un switch sobre los tipos de
página" por esta interfaz: `MainViewModel.OnSelectedChanged` simplemente llama a `OnShown()` en las páginas que la
implementan. La prueba `ThePagesThatShowWhatChangesAreBroughtUpToDateWhenOpened` fija la lista: Inicio, Reuniones,
Personas, Transcripción, Modelos y Resúmenes con IA la implementan; Grabación, Archivos, Preferencias y Acerca de no
(solo muestran ajustes, que `Reloaded` ya actualiza). Tareas y Tareas con IA también la implementan (los archivos de
tareas y las apps instaladas cambian fuera de los ajustes); la prueba no las incluye.

### SettingsPage

La clase base de Grabación, Transcripción, Modelos, Personas, Resúmenes con IA, Tareas, Tareas con IA, Archivos y
Preferencias.

```csharp
protected SettingsPage(SettingsService settings, Notifier notifier)
{
    Settings = settings;
    Notifier = notifier;
    settings.Reloaded += () => OnPropertyChanged(string.Empty);
}

protected internal EarshotOptions O => Settings.Options;

protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}

protected internal void Save(Action<EarshotOptions> edit)
{
    var result = Settings.Edit(edit);
    if (!result.Saved)
    {
        Notifier.Error(Loc.T("settings.invalid") + " " + string.Join(" ", result.Errors));
    }
    else if (result.NeedsRestart)
    {
        Notifier.RestartPending = true;
    }
}
```

- `O` es un nombre corto para "las opciones que se están editando", así que las propiedades se leen como
  `O.Audio.KeepAudio`.
- `Set` usa `[CallerMemberName]`: en el setter de `KeepAudio`, `property` es `"KeepAudio"`.
- `Save` está separado y es `protected internal` para que las secciones de la página de IA (que no son
  `SettingsPage`) puedan guardar a través de la página y decir ellas mismas qué cambió.
- En **cualquier** recarga (`Reloaded`, que también se dispara con una edición inválida),
  `OnPropertyChanged(string.Empty)` hace que todos los bindings de la página vuelvan a leer.

---

## MainViewModel y MainWindow

Archivos: [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs),
[`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml).

### NavItem

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

Una entrada de la barra lateral: una clave estable (`"home"`, `"preferences"`, que usan `Navigate` y
`EARSHOT_APP_PAGE`), el título traducido, el icono, el view-model de la página y un pequeño título de sección opcional
que se muestra encima (el título "CONFIGURACIÓN" encima de Grabación, desde `248f6ef`). `ToString()` devuelve `Title`
para que un lector de pantalla diga "Reuniones", no el record (prueba
`The_main_window_shows_every_page_and_says_its_title`, desde `681388f`).

### MainViewModel

**Constructor.** Crea un único `DetailsService` (compartido por Reuniones y Resúmenes con IA), luego las trece páginas
y luego `Pages`:

| Clave | Clave del título | Icono | View-model | Sección |
|---|---|---|---|---|
| `home` | `nav.home` | `HomeOutline` | `HomeViewModel` | |
| `meetings` | `nav.meetings` | `History` | `MeetingsViewModel` | |
| `tasks` | `nav.tasks` | `ClipboardCheckOutline` | `TasksViewModel` (recibe el `StatusMonitor`) | |
| `recording` | `nav.recording` | `MicrophoneOutline` | `RecordingViewModel` | CONFIGURACIÓN |
| `apps` | `nav.apps` | `ApplicationOutline` | `AppsViewModel` | |
| `transcription` | `nav.transcription` | `TextBoxEditOutline` | `TranscriptionViewModel` | |
| `models` | `nav.models` | `Chip` | `ModelsViewModel` | |
| `people` | `nav.people` | `AccountVoice` | `PeopleViewModel` (comparte `Models`) | |
| `ai` | `nav.ai` | `CreationOutline` | `AiViewModel` | |
| `tasksettings` | `nav.tasksettings` | `RobotOutline` | `TaskSettingsViewModel` (recibe el `StatusMonitor` y `IDialogs`) | |
| `files` | `nav.files` | `FolderOutline` | `FilesViewModel` | |
| `preferences` | `nav.preferences` | `CogOutline` | `PreferencesViewModel` | |
| `about` | `nav.about` | `InformationOutline` | `AboutViewModel` | |

Después conecta los eventos entre páginas:

```csharp
Meetings.TeachVoiceRequested += meeting =>
{
    Navigate("people");
    People.Load(meeting.Path);
};
settings.Reloaded += () => Models.Refresh();
_ = AppUpdater.StartedFrom; // read the app file's stamp now, before any update can replace it
monitor.Updated += Refresh;
Refresh();
```

**Propiedades.**

| Propiedad | Tipo | Significado |
|---|---|---|
| `Selected` | `[ObservableProperty]` | Página actual (two-way con el `ListBox.SelectedItem` de la barra lateral) |
| `FooterState` | `[ObservableProperty]` | Título del estado actual ("Esperando una reunión") |
| `Kind` | `[ObservableProperty]` | Define el color del punto del pie |
| `UpdateText`, `IsUpdating` | `[ObservableProperty]` | "Buscar actualizaciones" / "Buscando…" / "Instalando 0.1.36…" |
| `UpdateAvailable`, `UpdateAvailableText` | `[ObservableProperty]` | Muestran el banner "Earshot 0.1.48 está disponible": el grabador encontró (`StatusSnapshot.AvailableUpdate`) una versión más nueva que esta ventana |
| `ModelsMissing` | `[ObservableProperty]` | Muestra el banner de los archivos que faltan |
| `ModelsText` | `[ObservableProperty]` | Su texto: faltan archivos para transcribir, o solo falta el modelo de lenguaje de los resúmenes (grabar y transcribir ya funciona), o qué se está descargando y cuánto lleva |
| `ModelText` | calculada | El nombre del modelo Whisper, o "solo grabación" cuando la transcripción está desactivada |
| `IsStopped` | calculada | Muestra el banner "Earshot no se está ejecutando" |
| `Version` | calculada | `"v" + AppInfo.Version` |
| `Monitor`, `Notifier`, `Home`...`Preferences`, `Pages` | solo lectura | Expuestas para los bindings (`Home.StartCommand`, `Notifier.Message`...) |

**`OnSelectedChanged`** recarga `config.json` si cambió en el disco y llama a `OnShown()` en la página.

**Comandos.**

| Comando | Qué hace |
|---|---|
| `NavigateCommand(key)` | `Navigate` es `public` y también un `[RelayCommand]`: las vistas lo llaman con `CommandParameter="meetings"` a través de `RelativeSource AncestorType=Window`, y `App` lo llama con la página de `EARSHOT_APP_PAGE` o de un globo de la bandeja (`AppPageRequest`, ver [Shell de la app](app-shell-and-services.md#app)). Las claves desconocidas no hacen nada. |
| `RestartEngineCommand` | Si el grabador está ocupado (`EngineClient.IsBusy`), primero pregunta ("Reiniciar ahora detiene la grabación y retoma la transcripción después"). Luego `Task.Run(Engine.Restart)`; `RestartPending` sigue en true si falló. |
| `DownloadMissingCommand` | `Models.DownloadMissingAsync()`: el botón Descargar del banner. |
| `CheckUpdatesCommand` | Ver abajo. |

**`CheckUpdates`:**

```csharp
var update = await AppUpdater.CheckAsync(cli, _settings.Options.Updates);
if (update is null) { Notifier.Info(Loc.T("footer.update.latest")); return; }
if (!await _dialogs.ConfirmAsync(Loc.T("update.title"), Loc.F("update.message", update.Version), Loc.T("update.yes"))) { return; }

UpdateText = Loc.F("footer.update.installing", update.Version);
if (!await AppUpdater.InstallAsync(Monitor.Engine)) { Notifier.Error(Loc.T("update.failed")); return; }

// The recorder switches to the new version when it restarts; then this window reopens as the new app.
if (Monitor.Running && !EngineClient.IsBusy(Monitor.Status)) { await Task.Run(Monitor.Engine.Restart); }
else if (Monitor.Running) { Notifier.Info(Loc.T("update.later")); }

RestartAppRequested?.Invoke();
```

El CLI (`earshot update`) instala los dos programas. Si el grabador está inactivo, se reinicia ahora; si se está
grabando o transcribiendo una reunión, se deja en paz ("Earshot se reinicia con la nueva versión cuando termine la
reunión actual"). En cualquier caso la ventana se vuelve a abrir como la nueva aplicación. `HttpRequestException`,
`IOException`, `InvalidOperationException` y `JsonException` se convierten en un mensaje "No se pudo buscar
actualizaciones"; `finally` restablece el enlace del pie.

**`Refresh()`** (en cada sondeo del estado):

```csharp
Kind = Monitor.Kind;
FooterState = HomeViewModel.Describe(Kind, Monitor.Status).Title;
RefreshModels(); // ModelsMissing and ModelsText
RefreshUpdate(); // UpdateAvailable and UpdateAvailableText
OnPropertyChanged(nameof(ModelText));
OnPropertyChanged(nameof(IsStopped));
if (Monitor.Status is not { } status || status.Version == _seenRecorderVersion) { return; }

_seenRecorderVersion = status.Version;
if (status.Version == AppInfo.Version) { return; }

var reopen = AppUpdater.AppOnDiskIsNewer(status.Version);
Log.Info(...);
if (reopen) { RestartAppRequested?.Invoke(); }
```

La verificación de versión se ejecuta una vez por cada versión *nueva* del grabador (`_seenRecorderVersion`), así que
una diferencia se registra en el log una sola vez, no dos veces por segundo. Volver a abrir requiere a la vez un
grabador más nuevo y un archivo de la aplicación que haya cambiado (ver
[AppUpdater](app-shell-and-services.md#appupdater)).

### MainWindow.xaml

Una `MetroWindow` (920×800, mínimo 780×560) cuya barra de título y brillo usan los pinceles de la paleta.

| Región | XAML | Binding a |
|---|---|---|
| Plantillas de página | `<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>` ×12 | — |
| Estilo `E.StateDot` | `Ellipse` con `DataTrigger`s sobre `Kind` | Stopped/Starting/Paused gris, Recording rojo, Working naranja, el resto verde |
| Barra lateral | `ListBox ItemsSource="{Binding Pages}" SelectedItem="{Binding Selected}"`, `ItemContainerStyle="{StaticResource E.NavItem}"`, `AutomationProperties.Name="{l:T nav.title}"` | El icono y el título toman el `Foreground` del `ListBoxItem` (blanco sobre el relleno de énfasis cuando está seleccionado) |
| Banners | Cuatro `E.BannerCard`s | `IsStopped` + `Home.StartCommand`; `ModelsMissing` + `DownloadMissingCommand`; `Notifier.RestartPending` + `RestartEngineCommand`; `UpdateAvailable` + `CheckUpdatesCommand` |
| Página | `ContentControl Content="{Binding Selected.Page}"` | La plantilla implícita elige la vista |
| Toast | `Border` colapsado cuando `Notifier.Message` es null; el icono cambia según `Notifier.IsError` | `Notifier` |
| Pie | Punto, `FooterState`, `ModelText` a la izquierda; enlace `UpdateText` (`CheckUpdatesCommand`) y `Version` a la derecha | `MainViewModel` |

---

## SetupViewModel y SetupWindow

Archivos: [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs),
[`Views/SetupWindow.xaml`](../../../../src/Earshot.App/Views/SetupWindow.xaml) y
[`Views/SetupView.xaml`](../../../../src/Earshot.App/Views/SetupView.xaml). `App` la muestra cuando
`config.json` no existe. Vista del usuario: la sección *La primera vez* del manual.

La primera ejecución, en tres pasos cortos (`Step` de 0 a 2). El reconocimiento de voz se descarga en segundo plano desde
el final del primero, y "nada se guarda hasta que todo está listo: una configuración cerrada a medias vuelve la próxima
vez, y su descarga continúa donde se quedó".

| Propiedad | Valor inicial |
|---|---|
| **1. Idiomas** | |
| `UiLanguage` | El idioma de la aplicación (el de Windows). Cambiarlo guarda `app.json` y muestra la ventana en ese idioma al momento |
| `Language` | El idioma hablado en las reuniones: el de la aplicación hasta que el usuario elige uno, y `"auto"` con la aplicación en inglés, "lo que habla Windows en muchos equipos cuyas reuniones son en otro idioma" |
| `Model`, `ModelDescription` | En *Avanzado*: `ModelRecommendation.ForThisComputer()`; `Models` lista cada modelo del catálogo como `"name · size"` |
| `Diarization` | En *Avanzado*: `true` |
| **2. El asistente de IA** | |
| `Assistant`, `Assistants` | `none`: "un asistente que puede leer las reuniones nunca se da por supuesto". Tarjetas (`AssistantChoice`): Claude, Codex, ChatGPT, Otro y Ninguno; las dos primeras dicen si están en este equipo |
| `AssistantText` | Lo que hace la elección, dicho antes de hacerlo |
| `Summaries`, `SummariesText` | `false`; la nota avisa de que descarga 3 GB más y, sin una tarjeta gráfica potente, de que aquí tarda |
| **3. Qué se guarda** | |
| `TranscriptsDir` | `options.Output.TranscriptsDir`; `ChooseFolderCommand` abre un selector de carpetas |
| `AudioDays` | 30 (90, 365 o 0 = para siempre) |
| `KeepTranscripts` | `true`; `false` ("lo mismo que el audio") solo se puede elegir cuando el audio se borra (`CanDeleteTranscripts`) |
| `StartWithWindows` | `true` |
| **Debajo de cada paso** | |
| `FooterText`, `IsDownloading`, `Progress`, `Error` | Qué se va a descargar, cuánto lleva y cuánto tiempo falta ([`DownloadEstimate`](app-shell-and-services.md#downloadproblem-y-downloadestimate)), o que está listo |
| `IsWorking` | Se pulsó el último botón: esperando la descarga, y luego arrancando |

**`NextCommand`** empieza la descarga de camino al paso siguiente; en el último paso ejecuta `FinishAsync`:

1. `_settings.Preview(Apply)` comprueba las respuestas. Los errores se muestran y el proceso se detiene aquí.
2. `DownloadSpeechAsync()`: espera la descarga en curso, o la empieza de nuevo cuando falló o cuando cambió el modelo o
   la opción de distinguir quién habló (la anterior se cancela). Solo se descarga lo que transcribe: los 3 GB de los
   resúmenes esperan a la ventana principal.
3. `_settings.Edit(Apply)` escribe todas las respuestas. **`config.json` se crea solo ahora.**
4. Si `StartWithWindows`, `StartupRegistration.Enable(cli)` (la misma entrada Run que `earshot startup enable`).
5. `Task.Run(_engine.Start)`; si falla, muestra "Earshot no se inició. Mira los registros".
6. Claude o Codex, si se eligió y se encontró: `AgentLink.ConnectAsync` ejecuta `earshot connect`. Si no funciona, la
   configuración no se detiene: `Notice` dice que la página Resúmenes con IA puede intentarlo de nuevo.
7. `Completed` → `App` muestra la ventana principal, cierra esta y, con `Summaries`, empieza esa descarga.

Una descarga fallida pasa por [`DownloadProblem`](app-shell-and-services.md#downloadproblem-y-downloadestimate): "Falló
la descarga: … Continúa donde se quedó". El botón vuelve a estar disponible y lo intenta otra vez.

**`Apply(options)`** escribe idioma, modelo (y borra `Model.Path`), carpeta, `Details.Generate` y la retención:
`Days = AudioDays`, grabaciones y MP3 borrados, textos solo cuando el usuario lo dijo. Después, dos auxiliares estáticos:

- **`UseLabelsFor(options, language)`** (probado por `SetupTests`): si las tres etiquetas de la transcripción siguen
  siendo las predeterminadas en inglés, las cambia a `("Eu", "Outros", "Pessoa {n}")` para `pt` o a
  `("Yo", "Otros", "Persona {n}")` para `es`. Las etiquetas que el usuario ya cambió se conservan. El idioma es el de las
  reuniones, o el de la aplicación cuando se detecta.
- **`UseAssistant(tasks, assistant, isInstalled)`**: los botones de las tareas detectadas (la detección en sí sigue
  desactivada). El asistente pasa a ser el botón principal; los botones de Claude y Codex solo aparecen para el elegido y
  para las aplicaciones que están en este equipo; ChatGPT se añade como una herramienta que abre
  `https://chatgpt.com/?q={prompt}`.

**Vista.** `SetupWindow` es una `MetroWindow` que se puede redimensionar (700×650, nunca más alta que el área de trabajo)
cuyo contenido es una `SetupView`. Los textos de `{l:T}` se leen una vez, así que con `LanguageChanged` la ventana pone
una `SetupView` **nueva** en su lugar, con el foco otra vez en la lista de idiomas (`FocusLanguage`); las respuestas viven
en el view model y se conservan. La vista tiene el logo con "Paso 1 de 3", tres `StackPanel`s de los que un `DataTrigger`
sobre `Step` muestra uno, y una barra abajo: `FooterText`, el medidor (visible mientras `IsDownloading`), el error en
rojo, *Atrás* y el `E.AccentButton` "Continuar" / "Empezar a usar" (`IsDefault="True"`, así que Enter lo pulsa;
deshabilitado mientras `IsWorking`, igual que los pasos). El último paso también recuerda avisar a las personas de la
reunión de que se está grabando.

---

## HomeViewModel y HomeView

Archivos: [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs),
[`Views/HomeView.xaml`](../../../../src/Earshot.App/Views/HomeView.xaml). Vista del usuario: manual, *Inicio*.

"Lo que Earshot está haciendo ahora mismo (con los controles que actúan sobre ello: pausar, descartar, iniciar), las
reuniones que se están transcribiendo y las últimas transcripciones. Sin ajustes: esos viven en sus propias páginas."

### QueueItem

`record QueueItem(string Title, string Detail, double Progress, bool IsActive)`: una línea de la cola de
transcripción. Es un record para que `items.SequenceEqual(Queue)` compare por valor.

### Propiedades y comandos

| Miembro | Significado |
|---|---|
| `StateTitle`, `StateDetail`, `Kind` | De `Describe(Kind, status, downloading)` |
| `MicLevel`, `SystemLevel` | Niveles de 0 a 1 del estado (los medidores "Tú" y "Otros", visibles mientras se graba) |
| `FailedCount`, `HasFailed`, `FailedText` | "2 reunión(es) no se pudieron transcribir. El audio se guardó." |
| `LastTranscript` | `status.LastTranscript`, o si no el archivo más reciente de la carpeta de transcripciones |
| `Queue`, `HasQueue` | `ObservableCollection<QueueItem>` |
| `Recent`, `HasRecent` | Las cinco reuniones más recientes (`RecentCount = 5`) como `MeetingItem`s |
| `IsRecording`, `IsPaused`, `IsStopped`, `CanPause` | Qué botones son visibles |
| `PauseCommand` | `Engine.Pause(TimeSpan.FromHours(1))` |
| `ResumeCommand` | `Engine.Resume()` |
| `SkipCommand` | Confirma ("¿Descartar esta grabación?") y luego `Engine.Skip()` |
| `StartCommand` | "Iniciando Earshot…", `Task.Run(Engine.Start)`, error si falló, `Monitor.Refresh()` |
| `RetryCommand` | `Engine.RetryFailed()` y "Transcribiendo de nuevo…" |
| `OpenLastTranscriptCommand`, `OpenTranscriptsFolderCommand` | `Shell.Open`, `Shell.OpenFolder` |

### Refresh, línea por línea

```csharp
private void Refresh()
{
    var status = _monitor.Status;
    Kind = _monitor.Kind;
    MicLevel = status?.MicLevel ?? 0;
    SystemLevel = status?.SystemLevel ?? 0;
    FailedCount = status?.Failed?.Count ?? 0;
    LastTranscript = status?.LastTranscript ?? RecentTranscripts.Latest(TranscriptsDir);
    (StateTitle, StateDetail) = Describe(Kind, status, Kind == EngineKind.Starting && IsDownloadingModel(_settings.Options));
    UpdateQueue(status);
    OnPropertyChanged(nameof(IsRecording));
    // ... IsPaused, IsStopped, CanPause, HasFailed, FailedText

    // A new transcript: show it in the list.
    if (LastTranscript != _recentFor)
    {
        _recentFor = LastTranscript;
        _ = LoadRecentAsync();
    }
}
```

- Los setters de `[ObservableProperty]` solo disparan `PropertyChanged` cuando el valor cambia, así que sondear cada
  600 ms no provoca un redibujado cada 600 ms.
- La lista de recientes se recarga **solo cuando cambia la última transcripción** (y cuando se muestra la página, y al
  recargar los ajustes).

**`UpdateQueue`** construye un `QueueItem` por cada entrada de `status.Queue`: título `"<start time> · <app>"`, detalle
`"<phase> · about 3:20 left"`, progreso `0` cuando está en cola y si no `TranscriptionProgress.Overall` (una sola barra
que recorre las fases de transcripción y diarización), e `IsActive` para la primera entrada que no está en espera. Si
la nueva lista es igual a la anterior no hace nada, así el `ItemsControl` no parpadea.

**`Describe(kind, status, downloading)`** (internal static, también se usa para el pie): el título y el detalle de cada estado, por
ejemplo `("Recording · ms-teams", "1:02:05")`, `("Transcribing", "Meetings in line: 3")`, `("Paused", "Recording resumes at
15:30.")`, `("Waiting for a meeting", "Recording all the time (continuous mode).")`. La prueba
`RecordingShowsTheAppAndTheTime` fija estos textos en inglés. Mientras el grabador arranca y falta su modelo de Whisper, el
detalle dice que está descargando el reconocimiento de voz, en lugar de un "Iniciando…" vacío que dura minutos.

**`LoadRecentAsync`** lee hasta cinco reuniones en un hilo del pool con
`TranscriptLibrary.List(dir, MeetingsViewModel.WithDetails(new MeetingFilter(Limit: 5), options))` y llena `Recent`
después del `await` (en el hilo de la UI). Los errores de disco dejan la lista vacía.

### HomeView.xaml

- **Tarjeta "AHORA"**: un círculo de 40 px (`Halo`, 18 % de opacidad) y un icono cuyo `Kind` y color vienen de
  `DataTrigger`s sobre `Kind` (`EarHearing`, `PowerStandby`, `ProgressClock`, `Pause`, `RecordCircle`,
  `TextBoxEditOutline`); `StateTitle`/`StateDetail`; las dos barras `E.Meter` mientras se graba; los botones Descartar
  (mientras se graba), Pausar 1 h (`CanPause`), Reanudar e Iniciar (de énfasis). El contenido de cada botón es un
  `IconLabel` y cada uno tiene `AutomationProperties.Name`.
- **Tarjeta de la cola** (cuando `HasQueue`): un `ItemsControl` de título/detalle/progreso.
- **Banner de fallos** (cuando `HasFailed`) con "Reintentar".
- Botones "Abrir última transcripción" y "Abrir carpeta de transcripciones".
- **Reuniones recientes**: encabezado con "Ver todas" (un botón con aspecto de enlace que llama al `NavigateCommand`
  de la ventana con `meetings`), una tarjeta de estado vacío y una tarjeta que lista `Recent` con el truco del
  separador en la primera fila (`AlternationCount="100000"`). Cada fila tiene un botón de icono "abrir el resumen"
  cuando la reunión tiene uno, y Abrir.

---

## MeetingsViewModel y MeetingsView

Archivos: [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs),
[`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml). Vista del usuario: manual,
*Reuniones*.

### FoundLine

`record FoundLine(string Where, string Text)`: una línea encontrada: dónde (`"00:12:31 Speaker 2"`, o "Resumen" cuando
la coincidencia estaba en el resumen del agente) y su texto.

### MeetingItem

Una fila de la lista (también la usa Inicio). No es un `ObservableObject`: se reconstruye en cada carga, así que nada
en ella cambia. Es `partial` solo por sus `[RelayCommand]`s.

| Miembro | Valor |
|---|---|
| `Title` | El **asunto** de los detalles de la reunión, o si no el título de ventana que mostró la aplicación de la reunión, o si no el nombre de la aplicación |
| `Detail` | `"<start> · <app>: <shown title> · <duration>"`, construido para que no se repita la información que se convirtió en el título (ver el `switch` sobre `(Details?.Subject, Title)`) |
| `Lines`, `HasLines`, `MoreText` | Coincidencias de la búsqueda, y "y N más…" cuando hay más coincidencias que líneas mostradas |
| `HasSummary` | Existe un `.summary.md` de un agente junto a la transcripción |
| `About`, `HasAbout` | El resumen corto de los detalles |
| `Tags`, `HasTags`, `PeopleText`, `HasPeople` | De los detalles |
| `DetailsSource` | Tooltip: quién escribió los detalles: un agente de IA, el modelo local (`qwen3.5-4b`) o un proveedor y un modelo (`OpenAI (GPT) · gpt-…`) |
| `ToString()` | `Title, Detail, About`: lo que dice un lector de pantalla para la fila (`d58126a`) |
| `OpenCommand`, `RevealCommand`, `OpenSummaryCommand` | `Shell.Open`, `Shell.Reveal` (el Explorador con el archivo seleccionado), abrir el resumen |

Pruebas: `DetailsTests.AMeetingShowsItsSubjectAndKeepsTheTitleTheAppShowed`, `AMeetingSaysWhichProviderWroteItsDetails`,
`ViewsTests.A_meeting_shows_what_the_agent_summary_says`.

### MeetingsViewModel

| Miembro | Significado |
|---|---|
| `Query` (`[ObservableProperty]`) | Texto de búsqueda; `OnQueryChanged` → `LoadAsync(delay: true)` |
| `Period` | `"all"`, `"today"`, `"7d"`, `"30d"` (lista `Periods`); `OnPeriodChanged` → `LoadAsync()` |
| `IsLoading`, `IsEmpty`, `Summary` | Anillo de espera, tarjeta vacía, "12 reunión(es)" / "Encontrado en 3 reunión(es)" |
| `Items` | `ObservableCollection<MeetingItem>` |
| `Details`, `CanDescribe`, `DescribeError` | El `DetailsService` compartido; si "escribir detalles" puede ejecutarse (no está en curso, proveedor listo) |
| `RefreshCommand`, `OpenFolderCommand` | Recargar; abrir la carpeta de transcripciones |
| `SearchTagCommand(tag)` | Pone la etiqueta en el cuadro de búsqueda, entre comillas si tiene un espacio (`"Progress Tracker"`) |
| `DescribeCommand(item)` | `Details.RunAsync(options, [item.Meeting.Path])`; muestra el error o "falló" |
| `TeachVoiceCommand(item)` | Dispara `TeachVoiceRequested` → `MainViewModel` abre Personas con esa reunión |
| `WithDetails(filter, options)` (internal static) | `AgentDetails = ShowInList && FromSummary`, `LocalDetails = ShowInList`: leer los detalles cuesta tiempo de disco, así que no se leen cuando la lista no los muestra (`DetailsTests.TheListReadsDetailsAsTheSettingsSay`) |

**`LoadAsync(delay)`**, el patrón de búsqueda mientras escribes:

```csharp
_pending?.Cancel();
var cancel = _pending = new CancellationTokenSource();
try
{
    if (delay)
    {
        await Task.Delay(300, cancel.Token);
    }

    IsLoading = true;
    // ...
    var items = await Task.Run(() => query.Length > 0
        ? TranscriptLibrary.Search(dir, query, filter, linesPerMeeting: 3).Select(...).ToList()
        : TranscriptLibrary.List(dir, filter).Select(m => new MeetingItem(m, [], 0)).ToList(), cancel.Token);
    if (cancel.IsCancellationRequested) { return; }

    Items.Clear();
    foreach (var item in items) { Items.Add(item); }
    Summary = query.Length > 0 ? Loc.F("meetings.found", items.Count) : Loc.F("meetings.count", items.Count);
}
catch (OperationCanceledException) { }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Summary = ex.Message; }
finally
{
    if (_pending == cancel) { IsLoading = false; OnPropertyChanged(nameof(IsEmpty)); }
}
```

1. Cada pulsación de tecla **cancela** la carga anterior e inicia una nueva.
2. Una consulta escrita espera **300 ms** (un *debounce*): escribir "budget" rápido ejecuta una búsqueda, no seis.
3. La búsqueda se ejecuta en un hilo del pool; el token que se pasa a `Task.Run` solo impide que arranque una tarea que
   todavía no empezó: lo que descarta un resultado que llegó tarde es la comprobación de `IsCancellationRequested`
   después del `await`.
4. Solo la **última** carga apaga el anillo de espera (`_pending == cancel`).
5. Límites: 50 reuniones para una búsqueda, 200 para la lista simple.

La sintaxis de búsqueda (frases entre comillas, acentos ignorados) es la de `TranscriptLibrary`; ver
[Salida del núcleo](core-output.md) y
[Normalización de texto y búsqueda](../08-concepts/text-normalization-and-search.md).

### MeetingsView.xaml

Un `Grid` con: el encabezado de la sección; una fila con el `TextBox` de búsqueda
(`UpdateSourceTrigger=PropertyChanged`, marca de agua, botón para borrar, nombre y texto de ayuda para los lectores de
pantalla), un `HelpButton` que explica la sintaxis, el `ComboBox` del período y un botón de icono de carpeta; luego un
`DockPanel` con la línea de resumen, el progreso de los detalles (de énfasis, mientras `Details.IsRunning`), el error
de descripción (oculto cuando es `null`), el anillo de espera, la tarjeta vacía y el `ListBox` de reuniones.

El `ListBox` usa una plantilla de contenedor de elementos que es solo un `ContentPresenter` con un margen inferior (sin
aspecto de selección). Cada elemento es una tarjeta `E.CardStyle`: título y detalle; botones de icono "escribir
detalles" (`DataContext.DescribeCommand` del `ListBox`, visible cuando `CanDescribe`), "abrir el resumen", "enseñar
una voz", "mostrar en la carpeta" y "Abrir"; el resumen (tooltip = `DetailsSource`); las personas; las etiquetas como
botones `E.Tag` en un `WrapPanel` (clic = `SearchTagCommand`); las líneas encontradas como `Run`s con el lugar en el
color de énfasis; y "y N más…".

Los comandos de la *página* se alcanzan desde dentro de una plantilla de elemento con
`{Binding DataContext.XCommand, RelativeSource={RelativeSource AncestorType=ListBox}}` y el propio elemento como
`CommandParameter="{Binding}"`.

---

## RecordingViewModel y RecordingView

Archivos: [`ViewModels/RecordingViewModel.cs`](../../../../src/Earshot.App/ViewModels/RecordingViewModel.cs),
[`Views/RecordingView.xaml`](../../../../src/Earshot.App/Views/RecordingView.xaml). Vista del usuario: manual,
*Grabación*. "Cuándo empieza y termina una grabación, qué se graba y las capturas de pantalla durante una reunión."

| Propiedad | Ajuste | Control |
|---|---|---|
| `StartWithWindows` | No está en `config.json`: la entrada `Run` de HKCU (`StartupRegistration.Enable(cli)` / `Disable()`), que se vuelve a leer después de cada cambio | Interruptor, deshabilitado cuando `CliAvailable` es false |
| `TriggerMode` | `Trigger.Mode` (`MicActivity` / `Continuous`): **solo con reinicio** | Combo box |
| `StartSeconds`, `GraceSeconds`, `MinSessionSeconds` | `Trigger.*` (convertidos a `int`) | `NumericUpDown` 0–600, 0–600, 0–3600 de 5 en 5 |
| `CutAfterRelease` | `Trigger.CutAfterRelease` | Interruptor "Dejar esta espera fuera de la grabación" (`recording.cut`), justo debajo de *Esperar antes de terminar*, la espera a la que se refiere |
| `Microphone` | `Audio.MicDevice` (`null` = el micrófono de la app de reunión, si no el predeterminado de Windows) | Combo box de `Microphones` |
| `CaptureSystemAudio` | `Audio.CaptureSystemAudio` | Interruptor |
| `FollowAppOutput` | `Audio.FollowAppOutput` (desactivado = la salida predeterminada de Windows, como antes; activado = la salida en la que suena la app de reunión, seguida durante la llamada) | Interruptor "Usar los altavoces o auriculares de la aplicación de reunión" (`recording.appoutput`, `recording.appoutput.info`), debajo de *Grabar a las otras personas* y deshabilitado cuando este está desactivado |
| `ScreenshotsEnabled`, `ScreenshotHotkey`, `ScreenshotSound` | `Screenshots.*`: **solo con reinicio** | Interruptor, cuadro de texto, interruptor (los dos últimos deshabilitados cuando las capturas están desactivadas) |

**La lista de micrófonos** (constructor). `SafeInputs()` lista los dispositivos de entrada con `AudioDevices.List()`
y devuelve una lista vacía si COM falla. `Microphones` es "El mismo de la aplicación de reunión" (`recording.mic.default`)
más cada dispositivo por su nombre. Un dispositivo configurado desde el CLI por **id o parte de su nombre**
(`earshot config set Audio.MicDevice jabra`) se resuelve al nombre completo del dispositivo que coincide
(`_configuredMic`); si ninguno coincide (desconectado), se **agrega a la lista, marcado** ("… (no encontrado)") en
lugar de parecer en silencio el predeterminado. El getter de `Microphone` asocia el valor configurado a esa entrada.
Desde `6894840`; prueba `AMicrophoneThatIsNotConnectedDoesNotLookLikeTheDefault`.

---

## AppsViewModel, AppRow y AppsView

Archivos: [`ViewModels/AppsViewModel.cs`](../../../../src/Earshot.App/ViewModels/AppsViewModel.cs),
[`ViewModels/AppRow.cs`](../../../../src/Earshot.App/ViewModels/AppRow.cs),
[`Views/AppsView.xaml`](../../../../src/Earshot.App/Views/AppsView.xaml). Vista del usuario: manual, *Aplicaciones*.

**Qué aplicaciones aparecen** (`ShowApps`): las de las transcripciones, la que se está grabando ahora, las que tienen
nombre propio y las entradas de `Trigger.IgnoredApps`; primero las que se graban. `LoadAsync` lee las transcripciones al
abrir la página, fuera del thread de la interfaz. El audio transcrito a mano está entre ellas con el nombre de su
*archivo*, así que una aplicación solo cuenta si Windows la recuerda para el micrófono
(`RegistryMicUsageSource.GetRemembered`) o si `AppNames` la conoce.

| `AppRow` | Ajuste | Control |
|---|---|---|
| `Name` | `Output.AppNames`; vacío, o el nombre del propio Earshot, quita la entrada | Cuadro de texto |
| `IsRecorded` | Agrega la aplicación a `Trigger.IgnoredApps`, o la quita | Interruptor |
| `DecidedBy`, `CanSwitch` | Solo lectura: una entrada más amplia ("steam") o `Trigger.OnlyApps` decide por esta aplicación, con la misma regla que el grabador (`MicActivityTracker.Matches`) | Línea bajo el nombre; el interruptor se deshabilita |

`IgnoreAppCommand` agrega lo escrito en "Ignorar otra aplicación". Las líneas conservan su lugar tras un cambio, para que
la que está bajo el ratón no salte; el orden se rehace al abrir la página.

---

## TranscriptionViewModel y TranscriptionView

Archivos: [`ViewModels/TranscriptionViewModel.cs`](../../../../src/Earshot.App/ViewModels/TranscriptionViewModel.cs),
[`Views/TranscriptionView.xaml`](../../../../src/Earshot.App/Views/TranscriptionView.xaml). Vista del usuario: manual,
*Transcripción*.

| Propiedad | Ajuste |
|---|---|
| `TranscribeMeetings` | `Transcription.Enabled` (desactivado = "solo grabación"); deshabilita casi toda la página |
| `Language` | `Transcription.Language`, de `Languages`: `auto` (🌐 detectar), pt, en, es, fr, de, it, ja, zh (cada uno en su propio idioma) |
| `WhileRecording` | `Transcription.WhileRecording` (transcripción en vivo) |
| `WhileRecordingOnBattery` | `Transcription.WhileRecordingOnBattery` | Interruptor "Seguir transcribiendo con batería" (`transcription.live.battery`), justo debajo de *Transcribir durante la grabación* y deshabilitado cuando este está desactivado (`TranscribesWhileRecording`) |
| `ModelName` | Solo lectura: el nombre del modelo, o el nombre de archivo de un `Model.Path` personalizado; "Cambiar…" navega a Modelos |
| `Vocabulary`, `NewTerm`, `AddTermCommand`, `RemoveTermCommand` | `Transcription.Vocabulary` (términos que orientan a Whisper) |
| `InitialPrompt` | `Transcription.InitialPrompt` (vacío → `null`) |
| `UseVad` | `Model.UseVad` |
| `FilterHallucinations`, `RemoveEcho` | `Transcription.*` |

`Languages` es una propiedad **estática** para que `SetupViewModel` reutilice la misma lista. Los términos del
vocabulario se comparan sin distinguir mayúsculas de minúsculas; `Set(..., nameof(Vocabulary))` pasa el nombre de la
propiedad explícitamente porque el cambio viene de un comando, no de un setter. `LoadVocabulary` copia la lista
configurada en la `ObservableCollection`; también se ejecuta en `settings.Reloaded`. `OnShown` actualiza `ModelName`
(el modelo puede haber cambiado en la página Modelos).

La vista muestra el vocabulario como chips en un `WrapPanel`, cada uno con un pequeño botón de icono "×"
(`DataContext.RemoveTermCommand` del `UserControl`), y `Enter` en el cuadro ejecuta `AddTermCommand` mediante un
`KeyBinding`. Contexto sobre estos ajustes: [Reconocimiento de voz con
Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md), [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md).

---

## DownloadableModel

Archivo: [`ViewModels/DownloadableModel.cs`](../../../../src/Earshot.App/ViewModels/DownloadableModel.cs). Desde
`4302bed` ("las filas de modelos de las páginas Modelos y Resúmenes con IA comparten una clase y un flujo de
descarga").

Un `ObservableObject` abstracto para una fila de la plantilla `E.ModelRow`. Subclases: `ModelItem` (Whisper) y
`LanguageModelItem` (LLM local).

| Miembro | Significado |
|---|---|
| `IsDownloaded`, `IsInUse`, `IsDownloading`, `Progress` | `[ObservableProperty]`; los tres primeros llaman a `Changed()` desde sus hooks `On...Changed` |
| `CanDownload` | `!IsDownloaded && !IsDownloading` (botón Descargar) |
| `CanUse` | `IsDownloaded && !IsInUse` (botón Usar) |
| `IsReady` | `IsDownloaded && IsInUse` (la marca verde: el modelo elegido todavía puede estar esperando su descarga) |
| `Name`, `Description`, `Size` | Abstractos |
| `DownloadCommand`, `UseCommand` | Llaman a los abstractos `DownloadThisAsync()` / `UseThis()`, "que ejecuta la página dueña de la lista" |

**`RunDownloadAsync(model, download, notifier, refresh, downloaded)`** (internal static), el flujo compartido:

```csharp
model.IsDownloading = true;
model.Progress = 0;
try
{
    await download(new Progress<double>(v => model.Progress = v));
    notifier.Info(Loc.F("models.downloaded", model.Name));
    downloaded?.Invoke();
}
catch (Exception ex) when (DownloadProblem.Is(ex))
{
    notifier.Error(Loc.F("models.download.failed", model.Name, DownloadProblem.Describe(ex)));
}
finally
{
    model.IsDownloading = false;
    refresh();
}
```

Los fallos esperados se explican y la fila queda libre; las excepciones **inesperadas** no se tragan (prueba
`OtherErrorsAreNotSwallowed`), pero la fila igualmente queda libre y se actualiza.

---

## ModelsViewModel y ModelsView

Archivos: [`ViewModels/ModelsViewModel.cs`](../../../../src/Earshot.App/ViewModels/ModelsViewModel.cs),
[`Views/ModelsView.xaml`](../../../../src/Earshot.App/Views/ModelsView.xaml). Vista del usuario: manual, *Modelos*.

### ModelItem

`ModelItem(ModelInfo info, ModelsViewModel owner) : DownloadableModel`: `Name` y `Size` del catálogo; `Description`
es el `model.<name>` traducido o el texto en inglés del catálogo; Descargar y Usar llaman al dueño.

### ModelsViewModel

| Miembro | Significado |
|---|---|
| `Models` | Un `ModelItem` por cada `ModelCatalog.Models` |
| `UseGpu` | `Model.UseGpu` |
| `CudaInstalled`, `CudaText` | Si el runtime de CUDA está presente; si no, "… (N MB)" a partir de `CudaRuntime.DownloadSize` |
| `InstallCudaCommand` | Lanza `earshot gpu install` **en su propia ventana de consola** (`UseShellExecute = true`): "la descarga de CUDA es larga (~600 MB) y verbosa" |
| `SpeakerModelsPresent`, `SpeakerModelsText`, `DownloadSpeakerModelsCommand` | Los modelos de personas (diarización): **se muestran en la página Personas**, pero viven aquí para que una sola clase sea dueña de todas las descargas |
| `IsDownloadingExtras` | Hay en curso una descarga que no es de Whisper (modelos de personas o el banner de "faltantes"); una a la vez (`4fa7d97`) |
| `ModelsFolder`, `OpenFolderCommand` | `ModelCatalog.Directory(Model)` |
| `Refresh()` | Para cada fila: descargado = el archivo existe; en uso = no hay `Model.Path` personalizado y el nombre coincide. Luego notifica las propiedades calculadas. Se ejecuta al mostrar la página, después de las descargas y en `settings.Reloaded`. |
| `DownloadAsync(item)` | `RunDownloadAsync` con `ModelSetup.DownloadModelAsync` |
| `Use(item)` | Asigna `Model.Name`, borra `Model.Path`, actualiza, "Usando …" |
| `DownloadMissingAsync()` | El banner: `ModelSetup.DownloadMissingAsync` con `DownloadText` ("Descargando: … (40%)"), que el banner muestra hasta que termina |
| `DownloadFailed(what, error)` (internal static) | El mensaje de fallo en el idioma de la aplicación, sin ningún fragmento en inglés (`95eeb31`); `error` viene de `DownloadProblem.Describe` |

**Vista.** Encabezado; una tarjeta con un `ItemsControl` de `Models` que usa la plantilla compartida `E.ModelRow`; una
tarjeta *Velocidad* con la fila de la GPU (botón para instalar CUDA cuando falta + interruptor) y la fila de la carpeta
de modelos; un anillo de espera con binding a `IsDownloadingExtras`.

---

## PeopleViewModel, VoicesViewModel y PeopleView

Archivos: [`ViewModels/PeopleViewModel.cs`](../../../../src/Earshot.App/ViewModels/PeopleViewModel.cs),
[`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs),
[`Views/PeopleView.xaml`](../../../../src/Earshot.App/Views/PeopleView.xaml). Vista del usuario: manual, *Personas*.
Contexto: [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md).

### PeopleViewModel

"Todo lo relacionado con quién dijo qué, en un solo lugar."

| Propiedad | Ajuste |
|---|---|
| `Diarization` | `Transcription.Diarization`; **activarlo** también inicia la descarga de los modelos de personas; actualiza `Voices` |
| `Speakers` | `Transcription.Speakers` (redondeado a entero; 0 = automático, el validador permite 0–20) |
| `DiarizationThreshold`, `VoiceThreshold` | `Transcription.*` (redondeados a 2 decimales); rango en la vista 0.30–0.95 |
| `DiarizeMicrophone` | `Transcription.DiarizeMicrophone` |
| `MeLabel`, `OthersLabel`, `SpeakerLabel` | `Output.MeLabel`, `Output.OthersLabel`, `Output.SpeakerLabelTemplate` (sin espacios sobrantes) |
| `Voices` | Un `VoicesViewModel`; su evento `ModelsNeeded` inicia `Models.DownloadSpeakerModels()` |
| `Models` | El **mismo** `ModelsViewModel` de la página Modelos; cuando cambia su `SpeakerModelsPresent`, `Voices.Refresh()` |

`OnShown` y `Load(meetingPath)` recargan las voces y la lista de reuniones.

### VoiceItem

`record VoiceItem(string Name, string Detail)`: un detalle al estilo "Ana · 3 muestra(s) · agregada el 04/12/2026".

### VoicesViewModel

| Miembro | Significado |
|---|---|
| `Voices`, `HasVoices` | Voces conocidas, ordenadas por nombre (`VoiceLibrary.Load()`) |
| `Meetings` | Hasta 60 reuniones recientes **cuya carpeta de audio todavía existe** (una voz se aprende del audio) |
| `Meeting`, `Speakers`, `Speaker` | La reunión elegida; sus etiquetas de hablantes **excepto el usuario**; la etiqueta elegida |
| `Name`, `IsBusy`, `Result` | El nombre de la persona; anillo de espera; el texto del resultado |
| `ModelsMissing`, `DiarizationOff` | Avisos que se muestran en la página |
| `Load(meetingPath)` | Llena las voces y las reuniones; selecciona `meetingPath` (desde "enseñar una voz" de Reuniones) o la primera; dice que "la grabación de esa reunión no se guardó" cuando esa reunión no está en la lista |
| `OnMeetingChanged` | Llena `Speakers` con `VoiceTeacher.Speakers(path)` menos las etiquetas que `VoiceTeacher.IsMe` reconoce; mantiene seleccionado el mismo hablante cuando se recarga la misma reunión |
| `LearnFromMeetingCommand` | `VoiceTeacher.FromTranscript(options, library, Name, path, speaker)` |
| `LearnFromAudioCommand` | Elegir un archivo `.wav/.mp3/.m4a/.aac/.wma/.mp4`, `VoiceTeacher.FromAudio(...)` |
| `RemoveCommand(voice)` | Confirmar, `library.Remove(name)`, `Save()`, recargar |
| `DownloadModelsCommand` | Dispara `ModelsNeeded` |
| `Describe(lesson)`, `Problem(lesson)` (internal static) | El resultado en el idioma de la aplicación (ver abajo) |

**`LearnAsync(teach)`**: comprueba que se escribió un nombre y que existen los modelos de personas, activa `IsBusy`,
ejecuta `teach` en un hilo del pool (`Task.Run`, calcula embeddings de voz), muestra `Describe(lesson)`; si sale bien,
un toast y borra el nombre; los errores de E/S y de datos muestran su mensaje; `finally` recarga las listas
manteniendo la reunión seleccionada.

**Por qué importa `IsMe`** (`d785746`): después de que el usuario renombró "Me" a "Eu", las reuniones antiguas
todavía tenían "Me" (y "Me / Speaker 1" cuando se diarizaba el micrófono). La página ofrecía "Me" como alguien a quien
enseñar. Ahora `IsMe` reconoce la etiqueta actual, las predeterminadas y las de cada idioma (Me, Eu, Yo). Prueba
`AnOlderMeetingDoesNotOfferTheUserAsSomeoneToTeach`.

**Mensajes en el idioma de la aplicación.** `VoiceLesson` viene del Core con un `Error` en inglés (el texto del CLI) y
un código `VoiceProblem`. `Problem(lesson)` asocia cada código a un texto traducido; para `NoLines` y `NoSpeech` extrae
el nombre del hablante de entre las comillas del mensaje en inglés (`Quoted`). `Describe` compone el texto de éxito:
las muestras aprendidas (de las huellas de voz guardadas de la reunión, o N segundos de habla), un aviso de "poca
habla" y "se parece a X (0.82)" para voces conocidas similares. La prueba
`WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` comprueba que cada `VoiceProblem` tiene un texto.

### PeopleView.xaml

Cuatro secciones: *Quién habló* (interruptor de diarización; las filas de número de personas, umbrales y micrófono,
deshabilitadas cuando la diarización está desactivada; la fila de los modelos de personas con un anillo de espera y
Descargar, o una marca verde); *Nombres en el texto* (tres cuadros de texto, certeza del reconocimiento); *Voces que
Earshot conoce* (un aviso cuando la diarización está desactivada, una tarjeta vacía o la lista de voces con un icono
de borrar por voz); *Enseñar una voz* (nombre, reunión, hablante + "Aprender", "De un archivo de audio" con "Elegir
archivo…"; la tarjeta se deshabilita mientras `Voices.IsBusy`). Debajo: anillo de espera y `Voices.Result`.

---

## AiViewModel y las secciones de IA

Archivos: [`ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs),
[`ViewModels/AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs),
[`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml),
[`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs). Vista del usuario: manual, *Resúmenes con
IA*. Contexto: [Modelos de lenguaje, locales y por API](../02-fundamentals/05-language-models-local-and-api.md),
[Detalles del núcleo](core-details.md).

Historia: `248f6ef` dio a los resúmenes con IA su propia página; `fd3bf05` la hizo paso a paso ("elige quién escribe
los resúmenes, luego la clave y el modelo"); `c2bfd9b` dividió la clase única de la página en secciones: "AiViewModel
tenía la clave, el modelo del proveedor, los modelos locales, 'escribirlos todos' y los agentes en una sola clase.
Ahora son ApiKeySection (Key.\*), ApiModelPicker (Model.\*), LocalModels (Local.\*), DescribeAllSection (All.\*) y
AgentsSection (Agents.\*); la página conserva el proveedor, Generate y el estado."

### Tipos pequeños en AiViewModel.cs

| Tipo | Qué es |
|---|---|
| `LanguageModelItem(LanguageModel, LocalModels)` | Una fila `DownloadableModel` para un LLM local (descripción `details.model.<name>`, `SizeText`) |
| `ProviderChoice(Value, Label, Note, Icon)` | Una tarjeta de "quién los escribe": este equipo (`Laptop`) o un proveedor (`CloudOutline`); `ToString() => Label` |
| `ApiModelChoice(Id, Name, Note, Cost)` | Una fila de los modelos del proveedor: `From(ApiModel)` (nivel "El más capaz/Equilibrado/El más barato" y "unos US$ X por hora de reunión") u `Other()` (`Id = null`, "Otro modelo"); `IsCustom => Id is null` |
| `AiState` | `Off`, `NeedsSetup`, `Ready`: la línea de estado de arriba |
| `KeyCheck` | `None`, `Checking`, `Works`, `Failed`: la última prueba de la clave |

### AiViewModel (la página)

| Miembro | Significado |
|---|---|
| `Providers` | "Este equipo", luego una tarjeta por cada `ApiCatalog.Providers` (4 en total en las pruebas: local + Anthropic, OpenAI, Google) |
| `Provider` | `Details.Provider` (los valores desconocidos se leen como local). Asignarlo guarda, cierra el cuadro de la clave, olvida "Otro modelo", actualiza y, si los detalles están activados pero no listos, dice qué hacer |
| `ApiProvider`, `UsesApi`, `UsesLocal` | El proveedor elegido o `null` |
| `ConnectTitle`, `PrivacyText` | "Conectar Anthropic (Claude)"; qué se envía y que puede costar dinero |
| `Generate`, `ShowInList` | `Details.Generate`, `Details.ShowInList` |
| `Ready`, `State`, `StateText` | `DetailsService.Ready(O, Vault)`; la línea "Activado: Anthropic (Claude) escribe los resúmenes con Claude Opus 5.5." o lo que falta |
| `IsContactingProvider` (`[ObservableProperty]`) | Hay en curso una prueba de clave o un "Cargar mis modelos" (uno a la vez) |
| `Vault` | `ApiKeyVault` (Administrador de credenciales de Windows); las pruebas pasan su propio nombre de bóveda |
| `TestKey`, `ListModels` (internal) | Delegados que por defecto son `ApiDetails.TestAsync` / `ListModelsAsync`; las pruebas los sustituyen "para que no se envíe nada" |
| `Key`, `Model`, `Local`, `All`, `Agents` | Las cinco secciones. `OnShown` también actualiza `Agents`: la configuración de Claude o de Codex puede cambiar fuera de la app |
| `Refresh()` | Actualiza las filas locales, la pista de la clave y la lista de modelos del proveedor; olvida la prueba de la clave cuando es local; notifica las propiedades relacionadas con el proveedor |
| `OnStateChanged()` (internal) | Notifica `Ready`, `State`, `StateText` y `All.StateChanged()` |

En `settings.Reloaded` se ejecutan el `Reload()` de cada sección (`OnPropertyChanged(string.Empty)`) y `Refresh()`.

### AiSection

```csharp
public abstract class AiSection(AiViewModel page) : ObservableObject
{
    protected AiViewModel Page { get; } = page;
    protected EarshotOptions O => Page.O;
    protected Notifier Notifier => Page.Notifier;
    internal void Reload() => OnPropertyChanged(string.Empty);

    protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
    {
        Page.Save(edit);
        OnPropertyChanged(property);
    }
}
```

La misma idea de `Set` que en `SettingsPage`, pero guardando **a través de la página** (la validación, el banner de
reinicio y los errores quedan en un solo lugar). Las vistas hacen binding con una ruta que pasa por la sección:
`{Binding Key.KeyText}`, `{Binding Model.ApiModels}`.

### ApiKeySection (`Key.*`)

"La clave del proveedor de IA. Se escribe solo en el cuadro de contraseña de la página, se guarda solo en el
Administrador de credenciales de Windows y se muestra solo por sus últimos caracteres ("…x9F2"); una petición mínima
la prueba (no se envía ninguna reunión)."
Ver [Administrador de credenciales](../08-concepts/credential-manager.md).

| Miembro | Significado |
|---|---|
| `KeyHint` | El final de la clave guardada (`Vault.TryHint`), o `null`; su `On...Changed` notifica `HasKey`, `KeyText`, `ShowKeyBox`, `ShowSavedKey` y el estado de la página |
| `IsEditingKey` | "Cambiar" abrió el cuadro sobre una clave guardada |
| `HasKey`, `ShowKeyBox` (`!HasKey \|\| IsEditingKey`), `ShowSavedKey` | Qué parte de la tarjeta se muestra |
| `KeyText` | "Guardada en Windows, termina en x9F2." o dónde conseguir una clave |
| `KeyCheck`, `KeyCheckText` | Resultado de la última prueba, mostrado debajo de la clave |
| `SaveKeyAsync(key)` | Valida la forma (`ApiKeyVault.Problem`), `Vault.Save`, registra en el log (sin la clave), cierra el cuadro, actualiza la pista, "guardada" y luego **la prueba de inmediato** |
| `CheckKeyCommand` | Lee la clave de la bóveda, `Page.TestKey(provider, model, key)` → Works ("funciona con Claude Opus 5.5") o Failed (la explicación del proveedor) |
| `RemoveKeyCommand` | Confirmar, `Vault.Remove`, olvidar la prueba, actualizar |
| `EditKeyCommand`, `CancelEditKeyCommand`, `OpenKeysPageCommand` | Abrir/cerrar el cuadro; abrir la página de claves del proveedor |
| `ReadKey(provider)` (internal) | `Vault.Read`, o `null` con un toast de error cuando el Administrador de credenciales falla (`Win32Exception`) |

### ApiModelPicker (`Model.*`)

| Miembro | Significado |
|---|---|
| `ApiModels` | Los modelos más conocidos del proveedor, luego "Otro modelo" (`Fill(provider)`) |
| `OtherModels` | Modelos que la clave puede usar y que no están en la lista conocida ("Cargar mis modelos") |
| `ApiModel` | El ID del modelo en uso para este proveedor (`Details.ApiModel(id)` / `SetApiModel`) |
| `SelectedApiModel` | El modelo conocido que coincide con `ApiModel`, o la última línea ("Otro modelo") cuando el ID no es conocido **o** el usuario eligió "Otro modelo" (`_customPicked`) |
| `IsCustomModel`, `CustomModel` | Si "Otro modelo" está en uso; el ID escrito (se usa en cuanto se asigna) |
| `CostText` | "Unos US$ 0.10 por hora de reunión", o "Consulta el precio de este modelo en el sitio del proveedor" para un modelo personalizado |
| `RefreshModelsCommand` | `Page.ListModels(provider, key)`, conserva los IDs que no están en la lista conocida, toast "N modelos, M nuevos" |
| `Changed()` (internal) | Olvida una prueba de clave terminada (era para otro modelo), notifica todo, actualiza el estado de la página |

La prueba `AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` recorre toda la tarjeta: elegir Anthropic, ver tres modelos
conocidos más "Otro modelo" con sus costos, rechazar `"not a key"`, guardar una clave (se prueba una vez, el cuadro se
cierra, solo se muestra `…Q7rT`), cambiar de modelo (el resultado de la prueba se olvida), elegir "Otro modelo" y
escribir un ID, cargar los modelos, comprobar que `config.json` tiene el proveedor y el modelo **pero no la clave**,
quitar la clave, volver a local.

### LocalModels (`Local.*`)

Los modelos de lenguaje que se ejecutan en este equipo (`DetailsCatalog.Models`) como filas `LanguageModelItem`, y
`UseGpu` (`Details.UseGpu`). `DownloadAsync` instala primero el runtime de `llama.cpp` cuando falta
(`DetailsSetup.InstallRuntimeAsync`) y luego el modelo; después de una descarga correcta, "el primer modelo descargado
es el que se usa, salvo que ya haya uno en uso". `Use` asigna `Details.Model`.

### DescribeAllSection (`All.*`)

| Miembro | Significado |
|---|---|
| `Service` | El `DetailsService` compartido (sus cambios de `IsRunning`/`ProgressText` vuelven a notificar el estado de esta sección) |
| `CanDescribeAll` | Listo y no en curso |
| `StatusText` | El progreso mientras se ejecuta; si no, qué hace el botón o qué falta |
| `DescribeAllCommand` | `TranscriptLibrary.WithoutDetails(dir, agentDetails: FromSummary)` en un hilo del pool; ninguna → "Todas las reuniones ya tienen sus detalles"; si no, `Service.RunAsync` y "Detalles escritos para N reunión(es); M fallaron" o el error |
| `CancelCommand` | `Service.Cancel()` |

### AgentsSection (`Agents.*`)

`FromSummary` (`Details.FromSummary`: el `.summary.md` de un agente de IA cuenta como los detalles de la reunión), y
después quién puede buscar en las reuniones:

| Miembro | Significado |
|---|---|
| `Claude`, `Codex` | Un `AgentLink` cada uno ([`AgentLink.cs`](../../../../src/Earshot.App/ViewModels/AgentLink.cs)): `IsFound`, `IsConnected`, `StatusText` ("Conectado", "Conectado solo en: …", "No conectado", "… no se encontró en este equipo") y `ToggleCommand`, el botón *Conectar* / *Desconectar*. Con `IsPartial` (Claude conectado en su app y no en Claude Code, o al revés), *Conectar* hace el lugar que falta y un segundo botón, `DisconnectCommand`, deshace el otro |
| `McpEntry`, `CopyMcpCommand` | Para otras herramientas (Cursor, VS Code...): la entrada JSON del servidor MCP de Earshot, puesta en el portapapeles |

`AgentLink` solo mira a través de `AgentConnector`; para cambiar algo ejecuta `earshot connect <agente>` (`--remove` para
desconectar) sin ventana, dice el resultado en un toast y vuelve a mirar. Ver
[Skill para agentes](agent-skill.md#conectar-claude-y-codex-earshot-connect) y
[JSON-RPC y MCP](../08-concepts/json-rpc-and-mcp.md).

### AiView y su code-behind

**Estructura del XAML.** Encabezado; una tarjeta de estado (icono según `State`: menos gris, marca verde, alerta
naranja; `StateText`); la tarjeta *Detalles de las reuniones* (Escribir después de cada reunión, Mostrar en la lista
de Reuniones, "Escribir detalles" de las reuniones anteriores con anillo, Detener y botón); el encabezado "QUIÉN LOS
ESCRIBE" con un `HelpButton`; un `ListBox` con estilo `E.ChoiceList` + `E.ChoiceCard` en un `UniformGrid` de dos
columnas con binding a `Providers`/`Provider`; luego **o bien** la tarjeta del proveedor (`UsesApi`) **o bien** la
tarjeta local (`UsesLocal`); luego *Agentes de IA*.

La tarjeta del proveedor: título y aviso de privacidad; la fila del paso 1 "Clave de API" (Obtener clave ↗ cuando no
hay clave; Probar, Cambiar y un icono de borrar cuando está guardada); la fila del cuadro de contraseña (visible cuando
`ShowKeyBox`); el resultado de la última prueba (colapsado cuando `KeyCheck` es `None`); la fila del paso 2 "Modelo"
con el costo y "Cargar mis modelos"; el `ListBox` de modelos (`E.ChoiceRow`, al estilo de botones de radio). Dentro de
la plantilla de elemento, la fila "Otro modelo" contiene un **`ComboBox` editable** que un `MultiDataTrigger` muestra
solo cuando la fila es la personalizada *y* está seleccionada; su `Text` tiene binding a
`DataContext.Model.CustomModel` del `UserControl` con `UpdateSourceTrigger=LostFocus`.

**Code-behind** ([`AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs)):

```csharp
private async void SaveKey_Click(object sender, RoutedEventArgs e)
{
    var key = KeyBox.Password;
    KeyBox.Clear();
    if (key.Length > 0 && Page is { } page)
    {
        await page.SaveKeyAsync(key);
    }
}
```

| Handler | Por qué está en el code-behind |
|---|---|
| `SaveKey_Click` | `PasswordBox.Password` no admite binding. La clave se lee, el cuadro se vacía **antes** de guardar y el string va directo a la bóveda; ninguna propiedad del view-model la guarda nunca. `async void` es la forma aceptada para los handlers de eventos. |
| `KeyBox_KeyDown` | Enter guarda; Esc cancela cuando se está cambiando la clave |
| `ReplaceKey_Click` | Vacía, `EditKeyCommand` y luego da el foco al cuadro con `Dispatcher.BeginInvoke(..., DispatcherPriority.Input)`, después de que el binding lo haya hecho visible |
| `CancelKey_Click` | Vacía el cuadro, `CancelEditKeyCommand` |
| `CustomModel_KeyDown` | Enter envía ya el ID escrito al view-model (`GetBindingExpression(ComboBox.TextProperty).UpdateSource()`) en lugar de esperar a que se pierda el foco |
| `CustomModel_SelectionChanged` | Elegir un ID de "Cargar mis modelos" actualiza el texto *después* de la selección; se envía con prioridad `Background` para que se mande el texto nuevo |

---

## TasksViewModel y TasksView

Archivos: [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs),
[`Views/TasksView.xaml`](../../../../src/Earshot.App/Views/TasksView.xaml). Vista del usuario: manual, *Detección
de tareas*. De dónde salen las tareas (el detector, `tasks.json`, los enlaces): [Detección de tareas](core-task-detection.md).

"Las tareas encontradas en la reunión que se está grabando y en las recientes, cada una enviada a la app de Codex o
de Claude (o a una herramienta del usuario) solo cuando el usuario hace clic. Sus ajustes están en su propia página
("Tareas con IA")." La página no edita ningún ajuste: lee `TaskDetection.*` y escribe solo los archivos de tareas de
las reuniones.

### Tipos pequeños en TasksViewModel.cs

| Tipo | Qué es |
|---|---|
| `TasksState` | `Off`, `NeedsSetup`, `Ready`, `Listening`: la línea de estado de arriba en **las dos** páginas de tareas |
| `TaskCard(owner, filePath, meeting, task)` | Un `DetectedTask` como tarjeta. `Title` ("Tarea marcada a las 00:12:34" para una marca del atajo todavía sin cita), `Meta` ("00:12:34 · pedida por Ana · Financeiro · encontrada 18 s después"; "encontrada al final" para una tarea de la lectura final; "probable" para `Confidence == "medium"`), `Description`, `Quote` (entre comillas), `Questions` (una línea "• " cada una), `Folder`, `IsNew`, `IsDismissed`, `StateText` ("Enviada a Codex a las 10:32", `Enviada con "ChatGPT" a las …` para una herramienta, "Descartada"). Comandos `CopyPrompt`, `Dismiss`, `Restore`. |
| `SendButton(Text, Tip, IsMain, Command)` | Un botón de envío: "Codex", "Claude" o el nombre de una herramienta, la sugerencia "Enviar a Codex" y si es el principal (el primero). Una tarjeta crea uno por `SendTargets()` en su constructor. |
| `TaskMeeting(owner, filePath, file, cards)` | Las tareas de una reunión: `Title` (el título de la ventana, si no la app), `Subtitle` ("Ahora · 3 tareas", "Ahora, detección en pausa · …", o la fecha y hora de inicio; en vivo, el error de la última verificación), `IsLive` (estado distinto de `Done`), `HasNoTasks`, `Following` (two-way; apagarlo llama a `SetPaused`) |
| `TasksStatus` (internal static) | `Problem(o)`: por qué la detección no puede funcionar — transcripción desactivada, falta la clave de API del proveedor ("guárdala en la página Resúmenes con IA") o el modelo local no está descargado (`DetailsCatalog.Missing`); `null` cuando puede funcionar o está desactivada. `Describe(o, problem, status)`: `Off`; `NeedsSetup` con el problema; `Listening` cuando `status.Tasks.State` es `listening`, `finishing`, `error` o `paused`; si no, `Ready`, con el ID del modelo (`TaskModels.ModelId`). |

### TasksViewModel (la página)

Un `SettingsPage` (por `O` y `Notifier`) y un `IPageShown`.

| Miembro | Significado |
|---|---|
| `Meetings`, `HasMeetings` | `ObservableCollection<TaskMeeting>` |
| `State`, `StateText` (`[ObservableProperty]`) | Salen de `TasksStatus.Describe` |
| `OpenLink`, `CopyText`, `IsInstalled`, `CanOpenToolOverride` (internal) | Por defecto `AgentHandoff.Open`, `Clipboard.SetText`, `AgentHandoff.IsInstalled` y `AgentHandoff.CanOpen`; las pruebas los reemplazan para que no se abra nada |
| `SendTargets()`, `DisplayName(target)` (internal) | `TaskDetectionOptions.SendTargets()` (los botones, el principal primero); `AgentHandoff.DisplayName` |
| `Refresh()` | Vuelve a leer los archivos de tareas (abajo). Se ejecuta en el constructor, en `settings.Reloaded`, al mostrarse y después de cada acción |
| `Send`, `Copy`, `SetState`, `SetPaused` (internal) | Lo que hacen los botones y el interruptor de la reunión (abajo) |

**Siguiendo al grabador.** El constructor suscribe `OnStatus` a `StatusMonitor.Updated` (cada 600 ms). `OnStatus`
compara `(status.Tasks.File, status.Tasks.Revision)` con el último par visto. Solo un par nuevo llama a
`Refresh()`; si no, solo se actualiza la línea de estado. `status.json` nunca trae lo que se dijo, solo rutas,
cuentas y la revisión.

**`Refresh()`**, en orden:

1. `TaskStore.All(transcriptsDir, status.Tasks.File)` (el archivo en vivo primero), sin repetidos. Se carga cada
   archivo; se queda si la reunión no está `Done` o empezó en los últimos 7 días (`Recent`), hasta 12
   (`MaxMeetings`). Una `IOException` o `UnauthorizedAccessException` (un disco que se quitó) conserva lo ya leído.
2. Primero las reuniones en vivo, luego las más nuevas; una reunión terminada sin tareas queda fuera.
3. `Shown(...)` serializa a JSON lo que muestran las tarjetas (ruta, título, app, estado, pausa, inicio, error,
   tareas), los nombres de los botones de envío y el idioma de la app. **Solo cuando esa clave cambia** se vacía
   `Meetings` y se vuelven a crear todas las tarjetas (en una reunión: las descartadas al final, luego las más
   recientes primero). Cada verificación de una reunión sube la revisión y reescribe el archivo; rehacerlas cada
   15 s cerraría una sugerencia y perdería el foco y el botón bajo el mouse (prueba
   `A_check_that_changes_nothing_shown_keeps_the_cards`).
4. `TasksStatus.Problem` y `Describe` para la línea de estado.

**`Send(card, target)`**, detrás de cada botón de envío:

1. `AgentHandoff.Prompt(task, meeting, options, language)`, copiado de inmediato (`TryCopy`: un portapapeles
   ocupado, `ExternalException`, se ignora; el enlace lleva el prompt de todos modos).
2. Para `codex` y `claude`, `IsInstalled(target)`; para una herramienta, `CanOpenTool(target)`. Si no: "No se
   encontró en esta computadora lo que abre "X". El prompt se copió", y se detiene.
3. `AgentHandoff.LinkFor(target, prompt, folder, title, options)`; `null` → un error con `tasks.tools.badlink`.
4. `OpenLink(link)`; una `Win32Exception` o `InvalidOperationException` → "No se pudo abrir X (…). El prompt se copió."
5. `Change(..., f => AgentHandoff.MarkSent(f, card.Id, target))`: la tarea pasa a `Sent`, con `SentTo = target` y
   `SentAt = ahora`, en el archivo.
6. "Abierto en X con el prompt escrito: revísalo y envíalo allí. También se copió." Para Codex, cuando
   `AgentHandoff.CodexTrusts(folder)` es false, un aviso de que Codex preguntará si confías en la carpeta. Luego
   `Refresh()`.

El prompt queda **escrito, no enviado**: el usuario lo lee en la app del agente y lo envía allí.

**`Copy`** copia el prompt ("Prompt copiado."). **`SetState`** (Descartar, Restaurar) pone `TaskState.Dismissed` o
`New`. **`SetPaused`** (el interruptor de la reunión) pone `TaskFile.Paused`; entonces el detector ni acelera las
pasadas en vivo ni verifica esa reunión. Todos pasan por `Change(path, meeting, change)` →
`TaskStore.UpdateMeeting(path, sessionId, transcriptsDir, change)`: el archivo donde la página lo leyó, o junto a
la transcripción cuando la reunión terminó y el archivo se movió entretanto. `null` → "Las tareas de esta reunión ya
no están"; una `IOException` o `UnauthorizedAccessException` → su mensaje. Un fallo se dice, nunca se lanza.

### TasksView.xaml

- Encabezado (`nav.tasks`, `tasks.intro`), luego una **tarjeta de estado**: un icono elegido por `DataTrigger`s
  sobre `State` (menos gris para `Off`, check verde para `Ready`, `EarHearing` rojo para `Listening`, alerta naranja
  para `NeedsSetup`), `StateText` y un botón **Configurar** que llama al `NavigateCommand` de la ventana con
  `tasksettings`.
- "TAREAS ENCONTRADAS", una tarjeta vacía ("Ninguna tarea en los últimos 7 días…") cuando `HasMeetings` es false,
  y un `ItemsControl` de reuniones. Cada reunión: un punto rojo y el interruptor "Detectar tareas en esta reunión"
  mientras `IsLive`, título, subtítulo, una tarjeta "Ninguna tarea todavía" y un `ItemsControl` de tarjetas.
- Una **tarjeta** (`E.CardStyle`, opacidad 0.55 cuando está descartada): icono, título, meta, descripción, la cita
  en cursiva, un `E.Notice` "El agente preguntará antes:" con las preguntas, la carpeta. Mientras `IsNew`: los
  `SendButtons` en un `WrapPanel` (cada elemento tiene un `E.AccentButton` con el icono `Send` y un `E.Button` con
  `SendOutline`; `IsMain` muestra uno de los dos), luego Copiar y Descartar. Si no: un check, `StateText` y los
  botones de enlace "Copiar prompt" y, si está descartada, Restaurar. Cada botón tiene `AutomationProperties.Name`
  (los de envío usan `Tip`).

---

## TaskSettingsViewModel y TaskSettingsView

Archivos: [`ViewModels/TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs),
[`Views/TaskSettingsView.xaml`](../../../../src/Earshot.App/Views/TaskSettingsView.xaml). Vista del usuario: manual,
*Detección de tareas* (Ajustes). "Tareas con IA": "los ajustes de la detección de tareas (desactivada por defecto:
desactivada, Earshot funciona como sin ella). Quién lee la reunión, qué botones muestra cada tarea y dónde la abren,
y con qué rapidez."

### ProjectRow y ToolRow

| Tipo | Miembros |
|---|---|
| `ProjectRow(owner, TaskProject)` | `Name`, `Path`, `Keywords` (se muestran como `"a, b"`, separadas por `,`); cada setter recorta los espacios y llama a `owner.SaveProjects()`. `BrowseCommand` (selector de carpeta mediante `IDialogs`), `RemoveCommand`. |
| `ToolRow(owner, TaskTool)` | `Name`, `Link` (los setters recortan y llaman a `owner.SaveTools()`); `Problem` (`[ObservableProperty]`, `""` mientras está bien o todavía vacía); `IsComplete`; `RemoveCommand`. |

Las filas editan sus propias copias; la página guarda solo lo que está completo:

- **`SaveProjects()`** guarda los proyectos con nombre y carpeta; una fila nueva espera hasta tener los dos (prueba
  `A_project_is_saved_once_it_has_a_name_and_a_folder`).
- **`SaveTools()`** revisa cada fila: sin nombre o con más de 40 caracteres (`tasks.tools.noname`), el nombre de
  otro botón o de `codex`/`claude` (`TaskDetectionOptions.Targets`, sin distinguir mayúsculas;
  `tasks.tools.samename`), un enlace que `AgentHandoff.LinkProblem` rechaza (`tasks.tools.badlink`). Solo se guardan
  las filas sin problema; luego `TargetsChanged()`. Como mucho `TaskDetectionOptions.MaxTools` (5) filas
  (`CanAddTool`).

### TaskSettingsViewModel

| Propiedad | Ajuste (`TaskDetection.*`) | Control |
|---|---|---|
| `Enabled` | `Enabled` | Interruptor |
| `Sensitivity`, `Notify` | `Sensitivity` (`strict`, `normal`, `broad`), `Notify` (`each`, `quiet`, `off`); etiquetas `tasks.sensitivity.<valor>`, `tasks.notify.<valor>` | Listas desplegables |
| `Hotkey` | `Hotkey` (recortado) | Cuadro de texto |
| `KeepDays` | `KeepDays` | Número 0–3650 |
| `Provider` | `Provider`: `summaries` ("El mismo de Resúmenes con IA"), `local`, o uno por `ApiCatalog.Providers` | Lista desplegable |
| `Model`, `Models`, `UsesApi` | Con un proveedor (`TaskModels.Provider` resuelve `summaries`): `AnthropicModel`, `OpenAIModel` o `GoogleModel`; `Models` lista sus modelos conocidos, del más barato al más caro. En el equipo el modelo es `Details.Model` y no se elige aquí. | Lista desplegable editable, solo cuando `UsesApi` |
| `PrivacyText` | Qué sale del equipo: con un proveedor, cada pocos segundos, las líneas recién transcritas y los `ContextMinutes` anteriores, el título de la reunión, las tareas ya encontradas y los nombres y palabras clave de los proyectos (se muestra de nuevo cuando cambia `ContextMinutes`); en local, nada | Aviso |
| `ShowCodex`, `ShowClaude` | `ShowCodex`, `ShowClaude`; `CodexText`/`ClaudeText` dicen "Instalado" o "No instalado: el prompt solo se copia" | Interruptores |
| `ClaudeApp` | `ClaudeApp` (`code`: la pestaña Code en la carpeta; `chat`) | Lista desplegable, desactivada mientras el botón de Claude está oculto |
| `Target`, `Targets`, `HasTargets`, `TargetText` | `Target`: el botón principal, entre los botones que se muestran (Codex, Claude, luego las herramientas); `TargetText` avisa cuando no se muestra ninguno | Lista desplegable |
| `DefaultFolder`, `BrowseFolderCommand` | `DefaultFolder` (vacío → `null`) | Cuadro de texto y Examinar |
| `Tools`, `AddToolCommand` / `Projects`, `AddProjectCommand` | `Tools` / `Projects` | Filas (arriba) |
| `PromptTemplate`, `ResetPromptCommand` | `PromptTemplate`; `null` muestra `AgentHandoff.DefaultTemplate(idioma)`, y guardar ese texto sin cambios (o el cuadro vacío) vuelve a guardar `null` | Cuadro de texto de varias líneas |
| `IntervalSeconds`, `FastMargin`, `ContextMinutes` | `IntervalSeconds`, `FastMargin`, `ContextMinutes` | Número 5–120 (de 5 en 5), interruptor, número 0–10 |

**El botón principal sigue a los botones que se muestran.** `TargetsChanged()` se ejecuta después de que cambie
`ShowCodex`, `ShowClaude` o una herramienta: cuando el primero de `SendTargets()` no es `Target`, lo guarda como
`Target` ("cuando el principal se oculta, el primero que se muestra ocupa su lugar"); `LoadTargets()` rehace
`Targets` solo cuando cambiaron valores o etiquetas (prueba `The_buttons_follow_the_settings_and_the_main_one_comes_first`).

La línea de estado es la de la página Tareas (`TasksStatus`): `RefreshState()` recalcula el problema (constructor,
`Enabled`, `Provider`, recarga, al mostrarse), y `StatusMonitor.Updated` solo la vuelve a describir. En
`settings.Reloaded` se vuelven a cargar proyectos, herramientas y botones; `OnShown` además vuelve a comprobar qué
apps están instaladas.

### TaskSettingsView.xaml

Encabezado (`nav.tasksettings`, `tasks.settings.intro`), la misma tarjeta de estado que Tareas (sin el botón
Configurar), y luego: *Detección* (activar, sensibilidad, notificaciones, atajo, días guardados); *Quién lee la
reunión* (un `E.Notice` con `PrivacyText`, luego modelo de lenguaje y modelo); *Adónde van las tareas* (botón de
Codex, botón de Claude, Claude abre, botón principal, carpeta predeterminada); *Otras herramientas* y *Proyectos* (un
encabezado con `HelpButton` y un enlace "Agregar", luego una tarjeta vacía o una tarjeta de filas con el truco del
divisor en la primera fila; el `Problem` de una herramienta aparece en rojo debajo de ella con el estilo local
`ProblemText`, colapsado mientras está vacío); *Prompt enviado al agente* ("Restaurar el predeterminado", un cuadro
de varias líneas de 170 px); *Velocidad*. Los cuadros de texto de las filas y el prompt usan
`UpdateSourceTrigger=LostFocus`: un valor se guarda al salir del campo, no con cada tecla.

---

## FilesViewModel y FilesView

Archivos: [`ViewModels/FilesViewModel.cs`](../../../../src/Earshot.App/ViewModels/FilesViewModel.cs),
[`Views/FilesView.xaml`](../../../../src/Earshot.App/Views/FilesView.xaml). Vista del usuario: manual, *Archivos*.

| Propiedad / comando | Ajuste |
|---|---|
| `TranscriptsDir`, `ChooseTranscriptsDirCommand`, `OpenTranscriptsCommand` | `Output.TranscriptsDir` (el selector de carpetas empieza en la ruta expandida) |
| `TranscriptAudio` | `Output.TranscriptAudio` asociado a una de cuatro opciones (abajo) |
| `KeepAudio` | `Audio.KeepAudio` |
| `RecordingsDir`, `OpenRecordingsCommand` | `Output.ExpandedAudioDir` (solo lectura aquí) |
| `RetentionDays`, `DeleteAudio`, `DeleteTranscripts` | `Retention.*` (0–3650 días; 0 = guardar para siempre) |
| `DeleteMp3`, `KeepsTranscripts` | `Retention.DeleteTranscriptAudio`: borrar los MP3 antiguos aunque los textos se guarden. Activado y bloqueado mientras `DeleteTranscripts` está activado, ya que una transcripción borrada se lleva su MP3 |
| `ConfigPath`, `OpenConfigCommand`, `LogsDir`, `OpenLogsCommand` | `config.json` y la carpeta de logs |

`TranscriptAudio` convierte una lista en una opción y viceversa:

```csharp
get => O.Output.TranscriptAudio.Count switch
{
    0 => "none",
    3 => "all",
    1 when O.Output.TranscriptAudio[0] == TranscriptAudioKinds.Meeting => "meeting",
    _ => "tracks",
};
set => Set(o => o.Output.TranscriptAudio = value switch
{
    "none" => [],
    "all" => [.. TranscriptAudioKinds.All],
    "tracks" => [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others],
    _ => [TranscriptAudioKinds.Meeting],
});
```

Pruebas `AudioNextToTheTextMapsToTheConfiguration` y `AllThreeAudioFiles`. Ver [Retención del núcleo](core-retention.md)
para saber qué puede borrar la limpieza.

---

## PreferencesViewModel y PreferencesView

Archivos: [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs),
[`Views/PreferencesView.xaml`](../../../../src/Earshot.App/Views/PreferencesView.xaml). Vista del usuario: manual,
*Preferencias*.

### AccentOption

`record AccentOption(AccentChoice Value, string Label, Brush Swatch)` con `ToString() => Label`, "lo que dice un lector
de pantalla para el elemento". La plantilla de elemento del combo box dibuja un círculo de 14 px relleno con `Swatch` y
la etiqueta.

### PreferencesViewModel

Dos tipos de preferencias en una sola página:

| Propiedad | Se guarda en | Efecto |
|---|---|---|
| `UiLanguage` | `app.json` (`AppPreferences.Language`) | Se guarda; si el idioma resuelto es distinto del actual, `ReopenRequested` → `App.Reopen(..., "preferences")` |
| `Theme`, `Accent` | `app.json` | Se guarda y `ThemeService.Apply` de inmediato (`ApplyLook`) |
| `Notifications` | `config.json` `Output.Notifications` | Avisos de Windows del grabador |
| `AutoCheck`, `AutoInstall` | `config.json` `Updates.*` (solo con reinicio) | Actualizaciones automáticas; *Instalar actualizaciones automáticamente* se deshabilita cuando la búsqueda está desactivada |
| `OnSessionComplete` | `config.json` `Output.OnSessionComplete` | Comando después de cada reunión (vacío → `null`) |

`Accents` se construye una sola vez en el constructor a partir de cada `AccentChoice`, con un pincel de muestra
congelado de `ThemeService.AccentColor(a)` (para "Igual que Windows", el color de énfasis de Windows en ese momento).
`Languages` lista "Igual que Windows" y luego cada idioma **con su propio nombre** ("Português (Brasil)", "English",
"Español"): alguien que no sabe leer el idioma actual igual puede encontrar el suyo.

El setter de `UiLanguage` retorna enseguida cuando el valor no cambió; esto importa porque los combo boxes vuelven a
escribir el mismo valor cuando se carga la página.

---

## AboutViewModel y AboutView

Archivos: [`ViewModels/AboutViewModel.cs`](../../../../src/Earshot.App/ViewModels/AboutViewModel.cs),
[`Views/AboutView.xaml`](../../../../src/Earshot.App/Views/AboutView.xaml).

No es un `ObservableObject` (nada cambia). `Repository` es la constante con la URL del proyecto en GitHub; `Version`
es `AppInfo.Version`; `OpenLinkCommand(url)` abre una URL completa o antepone el repositorio a una relativa
(`/issues/new`, `/releases`, `/blob/main/docs/manual.md`). El enlace al manual de uso es a su vez un texto traducido
(`about.guide.link`), así que cada idioma abre su propio manual (`manual.md`, `manual.pt-BR.md`, `manual.es.md`).

La vista: una tarjeta con logo, "Earshot" + versión (dos `Run`s), lema y nota de privacidad; una tarjeta *Ayuda* de
`SettingRow`s con `Description` en lugar de `Info` (estas filas no tienen "?"); una tarjeta *Créditos* con un
`Hyperlink` al proyecto cuya disposición inspiró la ventana, con binding a `OpenLinkCommand`.

---

## Sondeo y actualización, en una tabla

| Qué | Cuándo se vuelve a leer |
|---|---|
| Estado del grabador, niveles, cola, fallos | Cada 600 ms (`StatusMonitor` → `MainViewModel.Refresh`, `HomeViewModel.Refresh`) |
| Reuniones recientes (Inicio) | Cuando cambia la última transcripción, cuando se muestra Inicio, al recargar los ajustes |
| Lista de reuniones | Al mostrarse, al cambiar la consulta (debounce de 300 ms) o el período, después de escribir detalles |
| Ajustes en cada página | `config.json` se vuelve a leer en cada selección de página si cambió (`ReloadIfChanged`), luego `Reloaded` |
| Modelos, CUDA, modelos de personas | Cuando se muestra Modelos/Resúmenes con IA, después de las descargas, al recargar los ajustes |
| Voces y reuniones de las que se puede aprender | Cuando se muestra Personas, después de aprender o quitar |
| Tarjetas de tareas | En un sondeo en el que cambió el archivo o la revisión de `status.Tasks`, al mostrarse Tareas, al recargar los ajustes, después de cada botón; las tarjetas se rehacen solo cuando cambió lo que muestran |
| Línea de estado de tareas (las dos páginas) | Cada 600 ms a partir de `status.Tasks`; lo que bloquea la detección (`TasksStatus.Problem`) al actualizar, al mostrarse y al recargar |
| Codex / Claude instalados | Al mostrarse Tareas con IA |
| Versión de la aplicación frente a versión del grabador | En cada sondeo, con acción una vez por cada nueva versión del grabador |

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| El grabador está detenido | Banner "Earshot no se está ejecutando…" con Iniciar; Inicio muestra Detenido y un botón Iniciar; el punto del pie es gris. |
| El grabador arrancó pero no ha escrito `status.json` | `Kind` es `Starting` ("Iniciando…"). |
| La ventana de configuración se cierra durante la descarga | No se guardó nada, así que el siguiente arranque vuelve a mostrar la configuración; la descarga continúa donde se quedó. |
| El asistente elegido en la configuración no se puede conectar | La configuración termina igual, y un mensaje dice que hagas clic en *Conectar* en la página Resúmenes con IA. |
| Se escribe un valor fuera del rango del validador (p. ej. 99 personas) | No se guarda, vuelve el valor anterior y el toast es un error (`AnInvalidValueShowsAnErrorAndKeepsTheOldOne`). Los rangos de los `NumericUpDown` de las vistas evitan la mayoría de estos casos. |
| Cambia un ajuste que solo se aplica con reinicio (modo de grabación, capturas, actualizaciones) | Se guarda; "Algunos cambios se aplican cuando Earshot se reinicia" con *Reiniciar ahora* (`ARestartOnlyChangeShowsTheRestartBanner`). Reiniciar mientras está ocupado pregunta primero. |
| Se desconecta el micrófono configurado | Sigue seleccionado, marcado como no encontrado; el grabador usa el predeterminado de Windows y lo registra en el log. |
| Se escribe una búsqueda rápido | Solo se ejecuta la última consulta (cancelación + debounce de 300 ms); los resultados tardíos se descartan. |
| Se pulsa "escribir detalles" en dos páginas | Se comparte un único `DetailsService`; la segunda llamada retorna de inmediato mientras `IsRunning`, y ambas páginas ocultan o deshabilitan sus botones. |
| La reunión elegida para "enseñar una voz" ya no tiene audio | La página Personas dice que el audio no se guardó (`people.noaudio`). |
| La clave de un proveedor es incorrecta | La prueba muestra la explicación del proveedor debajo de la clave; los detalles quedan en "necesita configuración" solo si no hay ninguna clave guardada (`Ready` comprueba que exista una clave, no que funcione). |
| No se puede leer el Administrador de credenciales | `ReadKey` muestra "details.key.error" y devuelve `null`; no se envía ninguna petición. |
| El usuario cambia el idioma de la interfaz | La ventana se cierra y un proceso nuevo se abre en Preferencias en el nuevo idioma. |
| Se instala una actualización mientras se graba una reunión | El grabador no se reinicia ("se reinicia … cuando termine la reunión actual"); la ventana se vuelve a abrir como la nueva aplicación. |
| Se envía una tarea a una app que no está instalada | El prompt se copia, el aviso dice qué no se encontró, y la tarea sigue nueva (`Without_the_app_only_the_prompt_is_copied`). |
| Se envía una tarea a Codex en una carpeta en la que todavía no confía | El aviso añade que Codex preguntará si confías en la carpeta (responde que sí para conservar el prompt). |
| Se hace clic en una tarjeta justo cuando termina su reunión | `TaskStore.UpdateMeeting` encuentra el archivo junto a la transcripción por su sesión; si ya no está, "Las tareas de esta reunión ya no están". |
| Una reunión se verifica otra vez y nada cambió en sus tarjetas | La revisión cambia, los archivos se leen, pero las tarjetas no se rehacen: las sugerencias y el foco se mantienen. |
| Todos los botones de envío están ocultos | Las tarjetas muestran solo Copiar y Descartar; Tareas con IA dice "No aparece ningún botón de envío" bajo Botón principal. |

## Ajustes que afectan a este módulo

Cada página edita `EarshotOptions` a través de `SettingsService`; las claves, los valores por defecto y la validación
están en [Configuración del núcleo](core-configuration.md). Mapa de página → claves:

| Página | Claves de `config.json` |
|---|---|
| Grabación | `Trigger.Mode`*, `Trigger.StartSeconds`, `Trigger.GraceSeconds`, `Trigger.CutAfterRelease`, `Trigger.MinSessionSeconds`, `Audio.MicDevice`, `Audio.CaptureSystemAudio`, `Audio.FollowAppOutput`, `Screenshots.Enabled`*, `Screenshots.Hotkey`*, `Screenshots.Sound`* (+ la entrada `Run` del registro) |
| Aplicaciones | `Output.AppNames`, `Trigger.IgnoredApps` |
| Transcripción | `Transcription.Enabled`, `.Language`, `.WhileRecording`, `.WhileRecordingOnBattery`, `.Vocabulary`, `.InitialPrompt`, `.FilterHallucinations`, `.RemoveEcho`, `Model.UseVad` |
| Modelos | `Model.Name`, `Model.Path` (se borra), `Model.UseGpu` |
| Personas | `Transcription.Diarization`, `.Speakers`, `.DiarizationThreshold`, `.DiarizeMicrophone`, `.VoiceThreshold`, `Output.MeLabel`, `.OthersLabel`, `.SpeakerLabelTemplate` |
| Resúmenes con IA | `Details.Generate`, `.ShowInList`, `.Provider`, `.Model`, `.UseGpu`, `.FromSummary`, el modelo de API de cada proveedor |
| Tareas | Ninguna (lee `TaskDetection.*` y `Output.TranscriptsDir`; escribe los archivos de tareas) |
| Tareas con IA | `TaskDetection.Enabled`, `.Sensitivity`, `.Notify`, `.Hotkey`, `.KeepDays`, `.Provider`, `.AnthropicModel`, `.OpenAIModel`, `.GoogleModel`, `.ShowCodex`, `.ShowClaude`, `.ClaudeApp`, `.Target`, `.DefaultFolder`, `.Tools`, `.Projects`, `.PromptTemplate`, `.IntervalSeconds`, `.FastMargin`, `.ContextMinutes` |
| Archivos | `Output.TranscriptsDir`, `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days`, `.DeleteAudio`, `.DeleteTranscriptAudio`, `.DeleteTranscripts` |
| Preferencias | `Output.Notifications`, `Updates.AutoCheck`*, `Updates.AutoInstall`*, `Output.OnSessionComplete` (+ `app.json`) |
| Primera ejecución | `Transcription.Language`, `.Diarization`, `Model.Name`, `Model.Path`, `Output.TranscriptsDir`, las tres etiquetas, `Details.Generate`, `Retention.*`, `TaskDetection.ShowClaude`, `.ShowCodex`, `.Tools`, `.Target` (+ el idioma en `app.json`) |

\* solo con reinicio (`LiveConfig.RestartOnly`).

## Pruebas

Todas en [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/).

| Clase / método de prueba | Qué demuestra |
|---|---|
| `ViewsTests.Every_page_loads` (oscuro+morado, claro+naranja) | Cada página se construye y se dispone con los estilos reales, **sin ningún error de binding** (un `TraceListener` sobre `PresentationTraceSources.DataBindingSource` hace fallar la prueba, desde `c2bfd9b`); cada botón visible tiene un nombre accesible; ningún elemento de lista se lee como el nombre de su tipo; cada fila de ajuste tiene un "?" cuyo nombre contiene la etiqueta, cuyo texto de ayuda es `Info`, cuyo tooltip permanece abierto y que se abre con Invoke. La página de IA se carga con y sin proveedor. |
| `ViewsTests.The_main_window_shows_every_page_and_says_its_title` | Los lectores de pantalla oyen las entradas de la barra lateral como los títulos de las páginas; cada página se puede seleccionar y disponer |
| `ViewsTests.The_first_run_window_loads`, `The_first_run_window_changes_its_language_at_once` | `SetupWindow` se dispone en los dos aspectos, un paso cada vez; elegir un idioma muestra la ventana en él, con las respuestas conservadas |
| `ViewsTests.A_meeting_shows_what_the_agent_summary_says` | Una reunión con un `.summary.md` de un agente muestra su asunto, etiquetas y personas |
| `StateTests` | `StatusMonitor.Describe`, los textos de `HomeViewModel.Describe`, `Durations.Short`, qué páginas implementan `IPageShown` |
| `AppsTests` | La página Aplicaciones: qué aplicaciones aparecen, nombres guardados y borrados, el interruptor, entradas más amplias ("steam"), `OnlyApps` |
| `SettingsTests` (a nivel de página) | La asociación de `FilesViewModel.TranscriptAudio`; un `Speakers` inválido se deshace con un error; el modo de grabación muestra el banner de reinicio; un micrófono desconectado aparece como faltante; las reuniones antiguas no ofrecen al usuario como hablante |
| `DetailsTests` | `WithDetails`; títulos y fuentes de `MeetingItem`; comillas en la búsqueda por etiqueta; los interruptores de la página de IA guardan y hay que descargar un modelo; el flujo completo proveedor/clave/modelo con una bóveda privada y `TestKey`/`ListModels` falsos |
| `DownloadableModelTests` | Reglas de `CanDownload`/`CanUse`/`IsReady` y notificaciones; los comandos llaman al dueño; `RunDownloadAsync` con éxito, los fallos esperados y los errores inesperados relanzados |
| `SetupTests` | `UseLabelsFor` para pt, es, otros idiomas y etiquetas ya cambiadas |
| `SetupDownloadTests` | La configuración inicial con una descarga y un grabador falsos: los ajustes se guardan solo después de la descarga; un fallo mantiene la ventana abierta y se reintenta; otro modelo detiene la descarga y empieza la suya; por defecto solo se va el audio antiguo y no se conecta ningún asistente; el asistente se conecta al final y es el botón principal de las tareas; las reuniones siguen el idioma de la aplicación. También los textos del progreso, de cada fallo y del banner de los archivos que faltan |
| `AgentLinkTests` | Un solo botón conecta y desconecta; un fallo se dice; Claude conectado en un solo lugar; un agente que no está aquí no se puede conectar |
| `TasksTests` | Tarjetas de una reunión reciente y la línea de estado en el idioma de la app; una verificación que no cambia nada de lo que se ve conserva las tarjetas; enviar abre `codex://` o `claude://code/new?` con el prompt, lo copia y marca la tarea como enviada; los botones siguen los ajustes, el principal primero; una herramienta del usuario se vuelve botón solo con un enlace válido; sin la app solo se copia el prompt; Descartar y Restaurar se guardan; desactivada lo dice, y activarla se guarda; un proyecto se guarda cuando tiene nombre y carpeta |

Las dos vistas de tareas no están en `Every_page_loads`; las presenta (con la comprobación de errores de binding)
`The_main_window_shows_every_page_and_says_its_title`, que selecciona cada página de la barra lateral.

`ViewsTests` se ejecuta en un único hilo STA con su propia `Application` (`Support/WpfApp.cs`): "un proceso solo puede
tener una", así que todas las pruebas de vistas se ejecutan en ella, una a la vez. Las vistas se muestran en
`Left = -10000`, fuera de la barra de tareas y sin activarse, para no molestar la pantalla del desarrollador. Ver
[Pruebas](../04-tests/01-tests.md) y [Pruebas automatizadas](../08-concepts/automated-tests.md).

## Autoevaluación

1. ¿Por qué Grabación, Archivos, Preferencias y Acerca de no implementan `IPageShown`, mientras que Inicio y Reuniones
   sí?
   <details><summary>Respuesta</summary>Solo muestran ajustes, que se actualizan con `SettingsService.Reloaded`
   (disparado por `ReloadIfChanged` cuando se selecciona una página). Inicio, Reuniones, Personas, Transcripción,
   Modelos y Resúmenes con IA muestran cosas que cambian fuera de los ajustes (transcripciones, voces, archivos
   descargados), así que se recargan al mostrarse.</details>
2. Escribes "budget" en la búsqueda de Reuniones. ¿Cuántas búsquedas se ejecutan, y por qué una búsqueda temprana y
   lenta no sobrescribe el resultado final?
   <details><summary>Respuesta</summary>Cada pulsación de tecla cancela el `CancellationTokenSource` anterior y espera
   300 ms antes de buscar, así que normalmente se ejecuta una sola búsqueda. Una búsqueda que ya empezó y termina tarde
   ve su token cancelado después del `await` y retorna sin tocar `Items`; solo la última carga apaga el anillo de
   espera.</details>
3. ¿Cómo hace el icono "enseñar una voz" de una tarjeta de reunión para terminar en la página Personas con esa reunión
   seleccionada?
   <details><summary>Respuesta</summary>El comando del icono es `MeetingsViewModel.TeachVoiceCommand` (alcanzado a
   través del `DataContext` del `ListBox`) con el elemento como parámetro; dispara `TeachVoiceRequested`, que
   `MainViewModel` maneja con `Navigate("people")` y `People.Load(meeting.Path)`; `VoicesViewModel.Load` selecciona esa
   reunión si su audio todavía se conserva.</details>
4. ¿Dónde vive la clave de API entre el momento en que se escribe y el momento en que se usa para una prueba?
   <details><summary>Respuesta</summary>En el `PasswordBox`, luego en una variable local de `SaveKey_Click` (el cuadro
   se vacía de inmediato) y luego `ApiKeyVault.Save` la escribe en el Administrador de credenciales de Windows.
   `CheckKey` la vuelve a leer de la bóveda con `ReadKey` para la petición. Ninguna propiedad del view-model ni ningún
   archivo la guarda; la prueba comprueba que `config.json` no la contiene.</details>
5. ¿Por qué el estado y la descarga de los modelos de personas están en `ModelsViewModel` aunque se muestran en la
   página Personas?
   <details><summary>Respuesta</summary>Para que un solo objeto sea dueño de todas las descargas que no son de Whisper,
   con un único indicador de ocupado (`IsDownloadingExtras`): los modelos de personas y el banner de "faltan modelos"
   nunca descargan al mismo tiempo, y los anillos de espera de las dos páginas siguen el mismo indicador.
   `PeopleViewModel` recibe la misma instancia de `ModelsViewModel`.</details>
6. ¿Qué devuelve `StatusMonitor.Describe` cuando el grabador está grabando y hay dos reuniones esperando en la cola, y
   por qué?
   <details><summary>Respuesta</summary>`EngineKind.Recording`: las ramas del switch están ordenadas por prioridad y la
   rama Recording va antes que la rama Working (cola).</details>
7. ¿Por qué `MainViewModel` guarda `_seenRecorderVersion`?
   <details><summary>Respuesta</summary>`Refresh` se ejecuta en cada sondeo. Sin él, una diferencia de versión se
   registraría en el log y se compararía con el sello del archivo cada 600 ms; con él, la comparación se ejecuta una
   vez por cada nueva versión del grabador.</details>
8. Durante una reunión el detector reescribe `tasks.json` en cada verificación. ¿Por qué el mouse no pierde el botón
   sobre el que está?
   <details><summary>Respuesta</summary>`TasksViewModel` vuelve a leer los archivos cuando cambia
   `status.Tasks.Revision`, pero rehace las tarjetas solo cuando cambió la clave `Shown` (lo que muestran las
   tarjetas, los nombres de los botones, el idioma). Una verificación que no encontró nada nuevo deja en su sitio los
   mismos objetos `TaskCard`, así que las sugerencias, el foco y el hover se mantienen.</details>

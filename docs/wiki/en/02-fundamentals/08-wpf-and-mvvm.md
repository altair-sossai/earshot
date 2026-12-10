# WPF and MVVM

[← Concurrency and processes](07-concurrency-and-processes.md) · [Home](../README.md) · Next: [Console apps with Spectre →](09-console-apps-with-spectre.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Earshot has two programs. `earshot.exe` is a console program (see [Console apps with
Spectre](09-console-apps-with-spectre.md)). `earshot-app.exe` is a **desktop window** built with **WPF**, the
**MVVM** pattern, the **CommunityToolkit.Mvvm** library and the **MahApps.Metro** look. This page teaches those
four things from zero, and then shows exactly where each one appears in `src/Earshot.App`.

> 📖 **From scratch:** [Message loop and STA](../08-concepts/message-loop-and-sta.md),
> [Data binding](../08-concepts/data-binding.md), [Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md).

The two module pages that document the app class by class are
[App shell and services](../03-modules/app-shell-and-services.md) and [App pages](../03-modules/app-pages.md).
The user's view of each page is in the [user guide](../../../manual.md).

---

## Part 1 — WPF from zero

### What WPF is

**WPF** (Windows Presentation Foundation) is Microsoft's .NET library for desktop windows. It arrived in 2006
and is still part of .NET on Windows. Its main ideas:

- **Retained mode.** You do not paint pixels in an `OnPaint` method. You build a **tree of objects**
  (`Window` → `Grid` → `Button` → `TextBlock`...). WPF keeps that tree and draws it with DirectX whenever
  something changes.
- **Vector and resolution independence.** Sizes are in *device-independent pixels* (1/96 inch). On a 150 %
  screen, a `Width="200"` sidebar is 300 physical pixels wide. The app's manifest asks Windows for per-monitor
  DPI awareness (see [Inside: the manifest and DPI](#inside-the-manifest-and-dpi)).
- **Markup plus code.** The look is written in **XAML** (an XML dialect); the behaviour is C#.
- **Data binding.** Controls can show and edit properties of plain C# objects without code that copies values
  back and forth. This is what makes MVVM possible.
- **Styles and templates.** A control's look is not fixed: a `Button` is just behaviour (click, focus,
  command) plus a replaceable **template** that says what to draw.

A project becomes a WPF project with one line in its `.csproj`. From
[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj):

```xml
<OutputType>WinExe</OutputType>
<UseWPF>true</UseWPF>
<RootNamespace>Earshot.App</RootNamespace>
<AssemblyName>earshot-app</AssemblyName>
```

`WinExe` means "a Windows program without a console". `UseWPF` adds the WPF assemblies and turns on the XAML
compiler. `AssemblyName` sets the file name (`earshot-app.exe`) and, as we will see, the name used in `pack://`
URIs.

### XAML: markup that becomes objects

XAML is a way to write "create these objects and set these properties" in XML. This line from
[`MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml):

```xml
<TextBlock Text="Earshot" FontSize="24" FontWeight="Bold" Margin="10,0,0,2" VerticalAlignment="Center"
           Foreground="{DynamicResource E.Accent}" />
```

means, in C#:

```csharp
var block = new TextBlock { Text = "Earshot", FontSize = 24, FontWeight = FontWeights.Bold,
                            Margin = new Thickness(10, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center };
block.SetResourceReference(TextBlock.ForegroundProperty, "E.Accent"); // what {DynamicResource} does
```

The pieces of XAML you meet in Earshot:

| XAML feature | Example in Earshot | What it does |
|---|---|---|
| **Namespaces** | `xmlns:mah="http://metro.mahapps.com/winfx/xaml/controls"`, `xmlns:c="clr-namespace:Earshot.App.Controls"` | Map an XML prefix to .NET namespaces. `c:SettingRow` is the class `Earshot.App.Controls.SettingRow`. |
| **`x:Class`** | `<mah:MetroWindow x:Class="Earshot.App.Views.MainWindow" ...>` | The XAML and the `.xaml.cs` file are two halves of one `partial class`. |
| **`InitializeComponent()`** | `public MainWindow() => InitializeComponent();` | Generated method that loads the compiled XAML and builds the tree. |
| **`x:Name`** | `<PasswordBox x:Name="KeyBox" .../>` in `AiView.xaml` | Creates a field `KeyBox` in the code-behind. |
| **Content** | `<Button><c:IconLabel .../></Button>` | The child element becomes the `Content` property. |
| **Property elements** | `<Grid.ColumnDefinitions>`, `<Border.Style>` | Set a property whose value is an object too complex for an attribute. |
| **Attached properties** | `Grid.Column="1"`, `DockPanel.Dock="Right"`, `AutomationProperties.Name="..."` | A property defined by one class (Grid) stored on another object (a child). |
| **Markup extensions** | `{Binding ...}`, `{StaticResource ...}`, `{DynamicResource ...}`, `{x:Static ...}`, `{x:Null}`, `{l:T key}` | Code that runs while the XAML loads and returns the value to set. |

> 💡 **Analogy.** XAML is like a recipe card and `InitializeComponent()` is the cook. The card says "a grid
> with two columns, a list on the left"; the cook builds it. Where it stops working: a recipe is followed once,
> but bindings and dynamic resources keep the dish "live" after it is served.

**The XAML is compiled.** At build time, the XAML compiler turns each `.xaml` file into **BAML** (a binary form)
embedded in the assembly, and generates the `InitializeComponent` and `x:Name` fields. At run time WPF reads the
BAML. This is why a typo in a property name is a build error, but a typo in a *binding path* (a string) is only a
silent trace message at run time — Earshot's view tests turn those messages into failures (see
[App pages → Tests](../03-modules/app-pages.md#tests)).

**Custom markup extensions.** Earshot writes its own: `{l:T home.title}` returns the translated text of a key.
From [`Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs):

```csharp
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public bool Upper { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        Upper ? Loc.T(Key).ToUpper(Loc.Culture) : Loc.T(Key);
}
```

XAML drops the `Extension` suffix, so `TExtension` is written `{l:T ...}`. `ProvideValue` runs **once**, when the
element is created. That single fact explains why changing the interface language reopens the whole window
(see [Localization and cultures](../08-concepts/localization-and-cultures.md)).

### The logical tree and the visual tree

When XAML is loaded you get a **logical tree**: the elements you wrote. A `Button` with an `IconLabel` inside
has two logical nodes. But a `Button` draws itself through its **template**, which adds more objects: a
`Border`, a `ContentPresenter`, and inside the `IconLabel`'s own template a `StackPanel`, a `PackIconMaterial`
and a `TextBlock`. All of those together form the **visual tree** — what is actually rendered.

```mermaid
flowchart TB
    subgraph Logical["Logical tree (what you wrote)"]
        B1[Button] --> L1[IconLabel]
    end
    subgraph Visual["Visual tree (what is drawn)"]
        B2[Button] --> BO[Border 'Back']
        BO --> CP[ContentPresenter]
        CP --> L2[IconLabel]
        L2 --> SP[StackPanel]
        SP --> PI[PackIconMaterial]
        SP --> TB[TextBlock]
    end
```

Two things travel along the trees:

- **Resource lookup** walks *up* from an element to its parents, then to the `Application`.
- **Routed events** (`Click`, `KeyDown`, `PreviewKeyDown`...) travel up (bubbling) or down (tunneling, the
  `Preview...` events) the tree. `HelpButton` listens to `PreviewKeyDown` so it sees `Esc` before its child
  elements do.

`VisualTreeHelper` lets code walk the visual tree. Earshot's view tests use it to find every `SettingRow`,
`HelpButton` and `ButtonBase` of a page ([`ViewsTests.Descendants<T>`](../../../../tests/Earshot.App.Tests/ViewsTests.cs)).

### Resources, resource dictionaries and lookup

A **resource** is any object stored under a key so that many places can share it: a brush, a style, a
converter, a template. A `ResourceDictionary` holds them. [`App.xaml`](../../../../src/Earshot.App/App.xaml)
builds the application's dictionary from five **merged dictionaries**:

```xml
<ResourceDictionary.MergedDictionaries>
    <ResourceDictionary Source="Themes/Dark.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml" />
    <ResourceDictionary Source="Themes/Styles.xaml" />
</ResourceDictionary.MergedDictionaries>
```

`pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml` is a **pack URI**: "the resource
`Styles/Controls.xaml` compiled into the assembly `MahApps.Metro`". Earshot's own files are reached the same way
with `/earshot-app;component/...` (the assembly name from the `.csproj`).

When an element asks for `E.Card`, WPF looks:

1. in the element's own `Resources`, then each parent's, up to the window;
2. in `Application.Current.Resources` — **first its own entries, then the merged dictionaries, the last merged
   one first**;
3. in the system resources and the theme (default) styles.

The "own entries before merged dictionaries" rule matters: `ThemeService` writes the accent brushes directly
into `app.Resources[key]`, so they win over the `E.Accent` values written in `Dark.xaml` and `Light.xaml`
(details in [App shell → ThemeService](../03-modules/app-shell-and-services.md#themeservice)).

**`StaticResource` vs `DynamicResource`:**

| | `{StaticResource E.Button}` | `{DynamicResource E.Card}` |
|---|---|---|
| When it is looked up | Once, when the XAML loads | Every time the resource under that key changes |
| Cost | Cheaper | Keeps a live reference |
| Earshot uses it for | Styles, converters, templates (never change) | Every **color** (`E.Window`, `E.Text`, `E.Accent`...), because the theme can switch while the window is open |

> ⚠️ **Watch out.** If a color were referenced with `StaticResource`, switching from dark to light in
> Preferences would leave that one element with the old color. Every brush in `Styles.xaml` and the views is
> `DynamicResource` for this reason.

### Styles, templates and triggers

A **style** is a list of property setters applied to every element that uses it:

```xml
<Style x:Key="E.SectionHeader" TargetType="TextBlock">
    <Setter Property="FontSize" Value="11.5" />
    <Setter Property="FontWeight" Value="SemiBold" />
    <Setter Property="Foreground" Value="{DynamicResource E.Header}" />
    <Setter Property="Margin" Value="4,22,0,8" />
</Style>
```

- A style **with `x:Key`** is used only where asked: `Style="{StaticResource E.SectionHeader}"`.
- A style **without `x:Key`** (only `TargetType`) is an **implicit style**: it applies to every element of that
  type in scope. Earshot's `<Style TargetType="c:SettingRow">`, `<Style TargetType="c:HelpButton">` and
  `<Style TargetType="ToolTip" ...>` are implicit.
- **`BasedOn`** inherits another style: `E.AccentButton` is `BasedOn="{StaticResource E.Button}"`, and
  `E.Combo` is based on MahApps' `MahApps.Styles.ComboBox`.

A **control template** replaces how a control is drawn. `E.Button` keeps the `Button` behaviour but draws a
rounded `Border`:

```xml
<ControlTemplate TargetType="Button">
    <Border x:Name="Back" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
            BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="6" Padding="{TemplateBinding Padding}">
        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="Back" Property="Background" Value="{DynamicResource E.Hover}" />
        </Trigger>
        <Trigger Property="IsKeyboardFocused" Value="True">
            <Setter TargetName="Back" Property="BorderBrush" Value="{DynamicResource E.Accent}" />
        </Trigger>
        <!-- ... -->
    </ControlTemplate.Triggers>
</ControlTemplate>
```

- **`TemplateBinding`** connects a template element to a property of the control being templated ("use the
  button's own `Padding`").
- **`ContentPresenter`** is the hole where the button's `Content` goes.
- **Triggers** change setters while a condition holds, and undo them when it stops:
  - `Trigger` watches a property of the control (`IsMouseOver`, `IsKeyboardFocused`, `IsEnabled`).
  - `DataTrigger` watches a **binding** (`<DataTrigger Binding="{Binding Kind}" Value="Recording">` colors the
    status dot red).
  - `MultiDataTrigger` needs all its conditions (the "Another model" box on the AI page appears only when the
    row is the custom one **and** it is selected).

> ⚠️ **Watch out.** Earshot's templates set `FocusVisualStyle="{x:Null}"`, which removes the dotted rectangle
> Windows draws around the focused control. Without a replacement, keyboard users would not see where they are.
> Every template therefore has its own `IsKeyboardFocused` trigger, and a test checks it (commit `6aefd0d`,
> "the accent, icon and link buttons show keyboard focus").

### Dependency properties

Most WPF properties are not ordinary C# properties backed by a field. They are **dependency properties**:
values stored in a per-object table managed by WPF's property system. That system adds what bindings, styles,
triggers, animations and inheritance need:

- **Change notification** without `INotifyPropertyChanged`.
- **Many value sources with a precedence order.** From strongest to weakest: coercion, animation, **local value**
  (set in XAML or code), template-parent values, implicit style, **style triggers**, template triggers, **style
  setters**, the default theme style, **inheritance** from parents (`FontSize`, `Foreground`), and the default
  value in the metadata. A trigger "wins" over a setter and is undone when its condition ends, because both are
  layers and WPF recomputes the effective value.
- **Memory.** A `Button` has dozens of properties; only those actually set use memory.

How you declare one — from [`IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs):

```csharp
public static readonly DependencyProperty IconSizeProperty =
    DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(IconLabel), new PropertyMetadata(14.0));

public double IconSize
{
    get => (double)GetValue(IconSizeProperty);
    set => SetValue(IconSizeProperty, value);
}
```

The static field is the **identifier**; the C# property is a convenience wrapper. XAML and bindings use the
identifier directly, so **never put logic in the wrapper** — WPF can bypass it. Logic goes in a
`PropertyChangedCallback`, as [`HelpButton`](../../../../src/Earshot.App/Controls/HelpButton.cs) does:

```csharp
public static readonly DependencyProperty TextProperty =
    DependencyProperty.Register(nameof(Text), typeof(string), typeof(HelpButton), new PropertyMetadata(null, OnTextChanged));

private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((HelpButton)d).Build();
```

**Attached properties** are dependency properties that one class defines and any element can carry.
`AutomationProperties.Name` (for screen readers), `Grid.Column`, `DockPanel.Dock`, MahApps'
`mah:TextBoxHelper.Watermark` and `mah:ControlsHelper.CornerRadius` are all attached properties.

**Custom controls with a default style.** `IconLabel`, `HelpButton`, `SettingRow`, `PageHeader` and
`SettingsCard` all have this static constructor:

```csharp
static IconLabel() =>
    DefaultStyleKeyProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(typeof(IconLabel)));
```

It says "my look is the style whose key is my type". Earshot then provides that style as an implicit style in
`Styles.xaml` (`<Style TargetType="c:IconLabel">`). This is the classic "lookless control" design: C# holds the
properties, XAML holds the look.

### Data binding (in one section)

A **binding** connects a *target* (a dependency property of a control) to a *source* (usually a property of a
C# object). The full mechanics have their own concept page, [Data binding](../08-concepts/data-binding.md); here
is what you need to read Earshot's XAML:

```xml
<mah:ToggleSwitch Style="{StaticResource E.Toggle}" IsOn="{Binding CaptureSystemAudio}" />
```

- The source object is the element's **`DataContext`**, inherited from parents. In Earshot, the window's
  `DataContext` is a `MainViewModel`, and each page's `DataContext` is that page's view-model.
- `CaptureSystemAudio` is the **path**: a property on the view-model.
- `ToggleSwitch.IsOn` binds **two-way** by default, so flipping the switch calls the property's setter, which
  saves the configuration.
- When the view-model raises `PropertyChanged("CaptureSystemAudio")`, the switch reads the property again.

Variations you will see:

| Syntax | Meaning | Example |
|---|---|---|
| `{Binding Query, UpdateSourceTrigger=PropertyChanged}` | Write back on every keystroke, not only when focus leaves | Meetings search box |
| `{Binding Progress, Mode=OneWay}` | Read-only | `ProgressBar.Value` (its default is two-way) |
| `{Binding Home.StartCommand}` | A path through several objects | The "Start" banner in `MainWindow.xaml` |
| `{Binding DataContext.NavigateCommand, RelativeSource={RelativeSource AncestorType=Window}}` | Use an ancestor element as the source | "See all" on Home navigates through the window's view-model |
| `{Binding}` | The data context itself | A tag button whose content is the tag string |
| `{Binding IsWorking, Converter={StaticResource Not}}` | Transform the value on the way | Disable the setup form while it works |

### Commands

A button should not call view-model code through a `Click` handler in the code-behind. Instead it binds to an
**`ICommand`**:

```csharp
public interface ICommand
{
    event EventHandler? CanExecuteChanged;
    bool CanExecute(object? parameter);
    void Execute(object? parameter);
}
```

```xml
<Button Style="{StaticResource E.Button}" Content="{l:T common.add}" Command="{Binding AddTermCommand}" />
```

A button with a command **disables itself** when `CanExecute` returns false and re-checks when
`CanExecuteChanged` fires. `CommandParameter` passes a value to `Execute`: on the Meetings page every row's
"teach a voice" button sends its own `MeetingItem` with `CommandParameter="{Binding}"`.

Commands also bind to keys. In `TranscriptionView.xaml`, `Enter` in the vocabulary box adds the term:

```xml
<TextBox.InputBindings>
    <KeyBinding Key="Enter" Command="{Binding AddTermCommand}" />
</TextBox.InputBindings>
```

Earshot keeps **one** place where buttons use `Click` handlers in code-behind: the API key box of the AI page
(`AiView.xaml.cs`). A `PasswordBox`'s password is deliberately not a dependency property, so it cannot be bound;
the handler reads it, empties the box, and hands the key to the view-model (see
[App pages → AiView](../03-modules/app-pages.md#aiview-and-its-code-behind)).

### Converters

A **value converter** transforms a value between source and target. WPF ships `BooleanToVisibilityConverter`
(`true` → `Visible`, `false` → `Collapsed`). Earshot adds two in
[`Converters.cs`](../../../../src/Earshot.App/Controls/Converters.cs):

```csharp
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    // ...
}

public sealed class NotConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    // ...
}
```

They are instantiated once as resources at the top of `Styles.xaml` (`BoolToVisibility`,
`InverseBoolToVisibility`, `Not`) and used everywhere as `Converter={StaticResource ...}`.

> 💡 **Analogy.** A converter is a plug adapter: the socket gives `bool`, the device wants `Visibility`. It
> stops working as an analogy when you notice that a converter can also convert *back* (`ConvertBack`), for
> two-way bindings.

### Data templates and item lists

A **`DataTemplate`** says how to draw a piece of *data* (not a control). Two uses in Earshot:

**1. Lists.** An `ItemsControl` (or `ListBox`, `ComboBox`) takes an `ItemsSource` and draws each item with an
`ItemTemplate`. Each item gets a **container** (`ContentPresenter` for `ItemsControl`, `ListBoxItem` for
`ListBox`) whose `DataContext` is the item. The `ItemsPanel` decides the layout: a `WrapPanel` for vocabulary
chips and tags, a `UniformGrid Columns="2"` for the provider cards on the AI page.

**2. Page switching by type.** `MainWindow.xaml` declares one *implicit* data template per view-model type:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>
<DataTemplate DataType="{x:Type vm:MeetingsViewModel}"><v:MeetingsView /></DataTemplate>
<!-- ... one per page ... -->
```

and the page area is just:

```xml
<ContentControl Grid.Row="1" Content="{Binding Selected.Page}" Focusable="False" />
```

When `Selected.Page` is a `MeetingsViewModel`, WPF finds the template whose `DataType` matches and creates a
`MeetingsView` with that view-model as its `DataContext`. Navigation is therefore *just setting a property* —
there is no frame, no page URI, no navigation service.

> 🧪 **Try it.** Read `MainWindow.xaml` and `MainViewModel.Pages` side by side: every `NavItem.Page` object has
> exactly one `DataTemplate` whose `DataType` is its class. Remove one (in a scratch copy) and the page would
> show the view-model's `ToString()` text instead of a view.

**The "no line above the first row" trick.** Cards draw a thin line between rows by giving each row a top border
and removing it on the first one. WPF can number containers with `AlternationCount` / `AlternationIndex`
(meant for zebra stripes). Earshot sets a huge count (`AlternationCount="100000"`, or `int.MaxValue` in
`SettingsCard`) so the index is simply the position, and a trigger removes the border at index 0:

```xml
<Trigger Property="ItemsControl.AlternationIndex" Value="0">
    <Setter TargetName="Row" Property="BorderThickness" Value="0" />
</Trigger>
```

### The Dispatcher and the UI thread

WPF objects have **thread affinity**: a control may only be touched by the thread that created it. That thread
runs a **message loop** (see [Message loop and STA](../08-concepts/message-loop-and-sta.md)); in WPF the loop is
wrapped by the **`Dispatcher`**, a queue of work items with priorities.

Rules you need:

- Code started by the UI (a click, a command, a timer tick) already runs on the UI thread.
- Background work (`Task.Run`) must not touch controls, nor `ObservableCollection`s bound to controls.
- To get back to the UI thread: `Dispatcher.BeginInvoke(action)` (queue it, return at once) or
  `Dispatcher.Invoke(action)` (wait for it).
- `await` inside UI code resumes **on the UI thread**, because WPF installs a
  `DispatcherSynchronizationContext` (see [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md)).
  Earshot's pattern is therefore: `var items = await Task.Run(() => SlowDiskWork());` then fill the collection
  after the `await`, safely on the UI thread.

Where Earshot uses the dispatcher directly:

| Code | Why |
|---|---|
| `StatusMonitor`: `new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, ...)` | A timer whose ticks run **on the UI thread**, so the tick can update bound properties directly. `Background` priority means "after input and rendering". |
| `Notifier`: a 6-second `DispatcherTimer` | Hides the toast message. |
| `App.ClaimWindow`: `FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), ...)` | The "show yourself" signal arrives on a background thread that waits on a kernel event; it must hop to the UI thread. |
| `ThemeService.Follow`: `app.Dispatcher.BeginInvoke(() => Apply(app, current))` | Windows' `SystemEvents.UserPreferenceChanged` may be raised on another thread. |
| `AiView.ReplaceKey_Click`: `Dispatcher.BeginInvoke(() => KeyBox.Focus(), DispatcherPriority.Input)` | The key box only becomes visible after the binding updates; focus it once that has been processed. |
| `ViewsTests`: `Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle)` | "Wait until everything queued before idle has run" — lets layout and bindings settle in tests. |

### Inside: the Application object and shutdown

Every WPF program has one `Application`. Its generated `Main` creates it, calls `InitializeComponent` (which
loads `App.xaml` resources) and `Run()`, which starts the dispatcher loop and raises `Startup` (`OnStartup`).

`App.xaml` sets `ShutdownMode="OnExplicitShutdown"`. By default WPF exits when the last window closes
(`OnLastWindowClose`). Earshot switches windows at startup (the setup window closes *after* the main window
opens) and sometimes wants to exit before any window exists, so it decides itself when to call `Shutdown()`
(`App.ExitApp`).

`Application.DispatcherUnhandledException` catches exceptions thrown on the UI thread. Earshot logs them,
shows the message and sets `e.Handled = true`, so a bug in one button does not kill the window.

### Inside: the manifest and DPI

[`app.manifest`](../../../../src/Earshot.App/app.manifest) is embedded in the `.exe` and read by Windows before
any code runs:

```xml
<requestedExecutionLevel level="asInvoker" uiAccess="false" />
...
<dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/PM</dpiAware>
<dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
```

- `asInvoker`: never ask for administrator rights.
- `PerMonitorV2`: the window is told when it moves to a monitor with another scale, and WPF re-renders sharply
  instead of letting Windows stretch a bitmap. `true/PM` is the older form for systems that do not know
  `dpiAwareness`.
- `supportedOS Id="{8e0f7a12-...}"` declares Windows 10/11 compatibility.

---

## Part 2 — MVVM

### The pattern

**MVVM** (Model–View–ViewModel) splits a screen in three:

| Part | What it is | In Earshot |
|---|---|---|
| **Model** | The data and the rules, with no idea a window exists | `Earshot.Core`: `EarshotOptions`, `ConfigStore`, `TranscriptLibrary`, `VoiceTeacher`, `StatusSnapshot`... |
| **ViewModel** | A C# class shaped for one screen: properties to show, commands to run. No controls. | `src/Earshot.App/ViewModels/*` |
| **View** | XAML that binds to the view-model. Almost no C#. | `src/Earshot.App/Views/*` |

```mermaid
flowchart LR
    V["View (XAML)"] -- "bindings read properties" --> VM["ViewModel (C#)"]
    V -- "commands / two-way bindings" --> VM
    VM -- "PropertyChanged" --> V
    VM -- "calls" --> M["Model (Earshot.Core)"]
    M -- "results" --> VM
```

Why bother:

- **Testable without a screen.** `SettingsTests` creates `RecordingViewModel` and sets `TriggerMode`; it never
  creates a window. `DetailsTests` drives the whole AI page (`AiViewModel`) through its properties and commands.
- **The view can be redesigned freely.** Commit `11d758f` replaced hand-written XAML with shared styles
  "pixel for pixel" without touching a view-model.
- **One-way dependency.** The view-model never references a view (with one deliberate exception: the
  dialog service, hidden behind `IDialogs` so tests can answer "no").

### The building block: `INotifyPropertyChanged`

For a binding to update, the source must announce changes:

```csharp
public interface INotifyPropertyChanged
{
    event PropertyChangedEventHandler? PropertyChanged;
}
```

Raising `PropertyChanged` with a property name tells WPF "re-read this one". Raising it with an **empty name**
means "re-read everything" — Earshot does this when the configuration file is reloaded from disk:

```csharp
settings.Reloaded += () => OnPropertyChanged(string.Empty);   // SettingsPage, Common.cs
```

Lists use **`ObservableCollection<T>`**, which raises `CollectionChanged` on add/remove/clear so the
`ItemsControl` adds or removes rows.

### CommunityToolkit.Mvvm

Writing `PropertyChanged` plumbing by hand is repetitive. Earshot uses **CommunityToolkit.Mvvm** 8.4.2
(`Directory.Packages.props`), Microsoft's MVVM library. It has a base class and two **source generators**.

**`ObservableObject`** implements `INotifyPropertyChanged` and gives `OnPropertyChanged(name)` and
`SetProperty(ref field, value)`.

**`[ObservableProperty]`** on a private field generates a public property. In
[`DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs):

```csharp
public sealed partial class DetailsService : ObservableObject
{
    [ObservableProperty]
    private bool _isRunning;
    // ...
}
```

The generator writes, in a hidden part of the same `partial` class, something equivalent to this
(*illustrative sketch* — the real generated file has more attributes and caching):

```csharp
public bool IsRunning
{
    get => _isRunning;
    set
    {
        if (!EqualityComparer<bool>.Default.Equals(_isRunning, value))
        {
            OnIsRunningChanging(value);
            OnPropertyChanging(nameof(IsRunning));
            _isRunning = value;
            OnIsRunningChanged(value);
            OnPropertyChanged(nameof(IsRunning));
        }
    }
}

partial void OnIsRunningChanging(bool value);
partial void OnIsRunningChanged(bool value);
```

The **`partial void On...Changed`** hooks are how Earshot reacts to a change. From `MainViewModel`:

```csharp
[ObservableProperty]
private NavItem _selected;

partial void OnSelectedChanged(NavItem value)
{
    _settings.ReloadIfChanged();
    (value.Page as IPageShown)?.OnShown();
}
```

Selecting a page in the sidebar sets `Selected` (two-way `SelectedItem` binding), which runs this hook. If no
hook is written, the `partial void` declaration has no body and the compiler removes the call entirely.

**`[RelayCommand]`** on a method generates an `ICommand` property named after it plus `Command`:

```csharp
[RelayCommand]
private void Pause() => _monitor.Engine.Pause(TimeSpan.FromHours(1));   // → PauseCommand (IRelayCommand)

[RelayCommand]
private async Task Skip() { ... }                                        // → SkipCommand (IAsyncRelayCommand)

[RelayCommand]
private void SearchTag(string? tag) { ... }                              // → SearchTagCommand (IRelayCommand<string?>)
```

- A method returning `Task` becomes an **`AsyncRelayCommand`**. By default it refuses to run twice at once:
  while the first run is in progress, `CanExecute` is false, so the bound button **greys out by itself**. That
  is why "Download", "Check for updates" or "Write details for all" cannot be double-clicked into two downloads.
- An `Async` suffix is dropped from the name (`FooAsync` → `FooCommand`).
- A parameter becomes the command parameter (`CommandParameter="{Binding}"`).
- The method can be `private`; the generated property is public.

> ⚠️ **Watch out.** An `AsyncRelayCommand` whose task throws re-throws the exception on the UI thread (the
> default behaviour), where `App.OnUnhandledException` catches it. Earshot's async commands therefore catch
> the expected failures themselves (`HttpRequestException`, `IOException`...) and show them through the
> `Notifier`; only unexpected bugs reach the global handler.

#### Inside: what a source generator is

A **source generator** is a plugin for the C# compiler (Roslyn). While compiling, it reads your code (here: it
looks for fields marked `[ObservableProperty]` and methods marked `[RelayCommand]`), and **adds new C# files** to
the compilation. Nothing happens at run time — no reflection. That is why the classes must be `partial`: the
generator adds the other part. You can see the generated files in Visual Studio under *Dependencies →
Analyzers → CommunityToolkit.Mvvm.SourceGenerators*, or in `obj/` with `EmitCompilerGeneratedFiles=true`.

#### Earshot's own twist: properties that are the configuration

Settings pages do **not** use `[ObservableProperty]` for settings. A setting's value lives in one place, the
`EarshotOptions` object that `SettingsService` loaded from `config.json`; copying it into fields would create a
second truth. Instead each setting is a hand-written property that reads and writes the options directly:

```csharp
public bool CaptureSystemAudio
{
    get => O.Audio.CaptureSystemAudio;
    set => Set(o => o.Audio.CaptureSystemAudio = value);
}
```

`Set` (in `SettingsPage`, [`Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs)) validates and saves
the change, then raises `PropertyChanged` with the caller's name thanks to `[CallerMemberName]`:

```csharp
protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}
```

If the value was invalid, `SettingsService.Edit` restores the last saved options, and the `PropertyChanged`
makes the control show the old value again. The full flow is drawn in
[App shell → SettingsService](../03-modules/app-shell-and-services.md#saveresult-and-settingsservice).

---

## Part 3 — MahApps.Metro and IconPacks

### MahApps.Metro

**MahApps.Metro** (2.4.11) is an open-source library that gives WPF a modern, flat look and extra controls.
It is built on **ControlzEx**, which provides its theme manager.

What Earshot uses from it:

| Piece | Where | What it gives |
|---|---|---|
| `MetroWindow` | `MainWindow`, `SetupWindow` | A window that draws its own title bar: `WindowTitleBrush`, `TitleForeground`, `GlowBrush`, `TitleCharacterCasing="Normal"` (MahApps upper-cases titles by default), `ShowIconOnTitleBar`. |
| `Styles/Controls.xaml`, `Styles/Fonts.xaml` | `App.xaml` | Default styles for standard controls (`MahApps.Styles.ComboBox`, `MahApps.Styles.TextBox`, `MahApps.Styles.ToolTip`) and fonts. |
| `Styles/Themes/Dark.Blue.xaml` | `App.xaml` | A starting theme; replaced at once by `ThemeService.Apply`. |
| `ThemeManager.Current` + `RuntimeThemeGenerator` | `ThemeService.Apply` | Builds a light or dark theme **from any accent color** at run time and applies it to the application. |
| `ToggleSwitch` | Every on/off setting | A switch; Earshot's `E.Toggle` hides its "On/Off" text. |
| `NumericUpDown` | Seconds, speakers, thresholds, retention days | A number box with arrows, `Minimum`/`Maximum`/`Interval`, `StringFormat="0.00"`. |
| `ProgressRing` | `E.Busy` style | A spinning ring; `E.Busy` collapses it when `IsActive` is false. |
| `TextBoxHelper.Watermark`, `TextBoxHelper.ClearTextButton` | Text boxes, the key box | Grey hint text inside an empty box; an "x" to clear the search. |
| `ControlsHelper.CornerRadius` | `E.Combo`, `E.TextBox`, `E.Number` | Rounded corners without re-templating. |
| `ShowMessageAsync` (dialogs) | `Dialogs.ConfirmAsync`, `AlertAsync` | A question drawn **inside** the window instead of a separate Windows message box. |

> 💡 **Analogy.** MahApps is a paint job plus some extra parts for a car WPF already built. Earshot repaints
> almost every surface again with its own `E.*` brushes, but keeps MahApps' engine for themes, its title bar and
> its controls.

### IconPacks

**MahApps.Metro.IconPacks.Material** (6.2.1) provides the **Material Design Icons** set as a WPF control,
`PackIconMaterial`, drawn from vector paths (crisp at any size). You choose the icon with an enum:

```xml
<icons:PackIconMaterial Kind="FolderOpenOutline" Width="15" Height="15" />
```

`Kind` is a `PackIconMaterialKind` enum value, so the sidebar's `NavItem` record can carry its icon as data
(`PackIconMaterialKind.HomeOutline`) and the template binds `Kind="{Binding Icon}"`.

---

## Part 4 — How Earshot's app puts it together

### A map from concepts to files

| Concept | Earshot's code |
|---|---|
| Application, startup, shutdown | [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) — [App shell → App](../03-modules/app-shell-and-services.md#app) |
| Merged dictionaries, palette, accent brushes | `App.xaml`, `Themes/Dark.xaml`, `Themes/Light.xaml`, `ThemeService` |
| Shared styles, templates, triggers | [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) |
| Custom controls with dependency properties | `Controls/IconLabel.cs`, `HelpButton.cs`, `SettingRow.cs` (`SettingRow`, `PageHeader`, `SettingsCard`) |
| Custom markup extension | `Localization/Loc.cs` (`TExtension`) |
| Converters | `Controls/Converters.cs` |
| View-models with source generators | Every class in `ViewModels/` |
| Page switching by `DataTemplate` | `MainWindow.xaml` + `MainViewModel.Pages` |
| Dispatcher timer polling | `StatusMonitor` in `ViewModels/Common.cs` |
| Dialog service behind an interface | `Services/Dialogs.cs` (`IDialogs`, `Dialogs`) |
| UI Automation (screen readers) | `SettingRow.SettingRowAutomationPeer`, `HelpButton`, `ToString()` overrides — see [Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md) |

### One setting, end to end

Follow the "Record the other people" switch of the Recording page (it turns capturing the computer's sound on or off):

```mermaid
sequenceDiagram
    participant U as User
    participant T as ToggleSwitch (RecordingView)
    participant VM as RecordingViewModel
    participant SP as SettingsPage.Set
    participant S as SettingsService
    participant C as config.json
    participant R as Recorder (earshot.exe)
    U->>T: click
    T->>VM: IsOn binding → CaptureSystemAudio = false
    VM->>SP: Set(o => o.Audio.CaptureSystemAudio = false)
    SP->>S: Edit(edit)
    S->>S: ConfigValidator.Validate(Options)
    S->>C: ConfigStore.Save (atomic write)
    S-->>SP: SaveResult(Saved, Errors, NeedsRestart)
    SP->>VM: OnPropertyChanged("CaptureSystemAudio")
    VM-->>T: binding re-reads the value
    R->>C: notices the change and reloads it live
```

1. **View.** `RecordingView.xaml` has
   `<mah:ToggleSwitch ... IsOn="{Binding CaptureSystemAudio}" AutomationProperties.Name="{l:T recording.system}" />`
   inside a `c:SettingRow`.
2. **Binding.** The page's `DataContext` is a `RecordingViewModel` (chosen by the implicit `DataTemplate`).
   `IsOn` is two-way, so a click calls the setter.
3. **View-model.** The setter calls `Set(...)` with a lambda that edits the options.
4. **Service.** `SettingsService.Edit` validates, writes `config.json` atomically, and reports whether the change
   needs a restart of the recorder (it does not, for this one).
5. **Back to the view.** `OnPropertyChanged` with the property's own name makes the switch read the value again.
6. **Recorder.** The background recorder watches `config.json` and applies live settings within seconds
   (see [Configuration](../03-modules/core-configuration.md)).

The app and the command line therefore edit the same file; neither talks to the other directly about
settings.

### What the app deliberately does not do

- **It never records.** Recording is always `earshot.exe run --background`; the app reads `status.json` and
  sends named-event signals ([App shell → EngineClient](../03-modules/app-shell-and-services.md#engineclient)).
- **It does not use a navigation framework or a DI container.** `App.ShowMain` builds the services and the
  `MainViewModel` by hand; `MainViewModel` builds each page's view-model. With twelve pages, explicit `new` is
  easier to read than a container.
- **It does not localize with `.resx` files.** All texts are in one C# dictionary (`Strings.Table`) with English,
  Portuguese and Spanish side by side, which a test checks for missing keys and placeholders
  ([Localization and cultures](../08-concepts/localization-and-cultures.md)).

---

## Going deeper

- 📚 [WPF overview (Microsoft Learn)](https://learn.microsoft.com/dotnet/desktop/wpf/overview/)
- 📚 [XAML in WPF](https://learn.microsoft.com/dotnet/desktop/wpf/xaml/)
- 📚 [Trees in WPF](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/trees-in-wpf)
- 📚 [Dependency property value precedence](https://learn.microsoft.com/dotnet/desktop/wpf/properties/dependency-property-value-precedence)
- 📚 [Resources in WPF (lookup and merged dictionaries)](https://learn.microsoft.com/dotnet/desktop/wpf/systems/xaml-resources-overview)
- 📚 [Styles and templates](https://learn.microsoft.com/dotnet/desktop/wpf/controls/styles-templates-overview)
- 📚 [Threading model (Dispatcher)](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
- 📚 [CommunityToolkit.Mvvm introduction](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) — and
  [ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty),
  [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [MahApps.Metro documentation](https://mahapps.com/docs/) and [IconPacks](https://github.com/MahApps/MahApps.Metro.IconPacks)

## Self-check

1. Why does Earshot use `DynamicResource` for every brush but `StaticResource` for styles and converters?
   <details><summary>Answer</summary>Brushes change when the theme or accent changes while the window is open; a
   dynamic reference re-reads the resource when its key is replaced. Styles and converters never change, so the
   cheaper one-time lookup is enough.</details>
2. What does `[RelayCommand] private async Task Skip()` generate, and why can't the button be clicked twice?
   <details><summary>Answer</summary>A public `SkipCommand` property of type `IAsyncRelayCommand`. While the task
   runs, the command's `CanExecute` returns false (concurrent executions are off by default), so the bound button
   disables itself.</details>
3. The user picks "Meetings" in the sidebar. Which code runs, and how does a `MeetingsView` appear?
   <details><summary>Answer</summary>The `ListBox`'s `SelectedItem` binding sets `MainViewModel.Selected`; the
   generated setter calls `OnSelectedChanged`, which reloads the configuration if it changed on disk and calls
   `OnShown()` on the page (the Meetings page reloads its list). The `ContentControl` bound to `Selected.Page`
   now holds a `MeetingsViewModel`, and the implicit `DataTemplate` for that type creates a `MeetingsView`.</details>
4. Why must logic for `HelpButton.Text` live in `OnTextChanged` and not in the `Text` property's setter?
   <details><summary>Answer</summary>XAML, bindings and styles set dependency properties through the property
   system (`SetValue` on the identifier) and can bypass the C# wrapper. Only the registered
   `PropertyChangedCallback` is guaranteed to run.</details>
5. A background task finished reading transcripts from disk. Where is it safe to `Items.Add(...)`?
   <details><summary>Answer</summary>On the UI thread. In Earshot the pattern is
   `var items = await Task.Run(...)` from UI code: the code after `await` resumes on the UI thread through the
   dispatcher's synchronization context, and fills the `ObservableCollection` there.</details>
6. Why does `App.xaml` use `ShutdownMode="OnExplicitShutdown"`?
   <details><summary>Answer</summary>The app switches from the setup window to the main window (the setup window
   closes after the main one opens) and sometimes exits before any window exists; it calls `Shutdown` itself in
   `ExitApp` instead of letting WPF exit when "the last window" closes.</details>
7. Why can the API key box not be bound to the view-model like the other text boxes?
   <details><summary>Answer</summary>`PasswordBox.Password` is deliberately not a dependency property, so it cannot
   be a binding target; Earshot also wants the key never to sit in a view-model property. The code-behind reads it,
   clears the box, and passes it to `SaveKeyAsync`.</details>

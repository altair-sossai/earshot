# WPF y MVVM

[← Concurrencia y procesos](07-concurrency-and-processes.md) · [Inicio](../README.md) · Siguiente: [Apps de consola con Spectre →](09-console-apps-with-spectre.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Earshot tiene dos programas. `earshot.exe` es un programa de consola (consulta [Apps de consola con
Spectre](09-console-apps-with-spectre.md)). `earshot-app.exe` es una **ventana de escritorio** construida con
**WPF**, el patrón **MVVM**, la biblioteca **CommunityToolkit.Mvvm** y el aspecto de **MahApps.Metro**. Esta página
enseña esas cuatro cosas desde cero y luego muestra exactamente dónde aparece cada una en `src/Earshot.App`.

> 📖 **Desde cero:** [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md),
> [Data binding](../08-concepts/data-binding.md), [Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md).

Las dos páginas de módulos que documentan la app clase por clase son
[Shell y servicios de la app](../03-modules/app-shell-and-services.md) y [Páginas de la aplicación](../03-modules/app-pages.md).
La visión del usuario de cada página está en la [guía del usuario](../../../manual.es.md).

---

## Parte 1 — WPF desde cero

### Qué es WPF

**WPF** (Windows Presentation Foundation) es la biblioteca .NET de Microsoft para ventanas de escritorio. Llegó en
2006 y sigue formando parte de .NET en Windows. Sus ideas principales:

- **Modo retenido.** No pintas píxeles en un método `OnPaint`. Construyes un **árbol de objetos**
  (`Window` → `Grid` → `Button` → `TextBlock`...). WPF guarda ese árbol y lo dibuja con DirectX cada vez que algo
  cambia.
- **Vectores e independencia de la resolución.** Los tamaños están en *píxeles independientes del dispositivo*
  (1/96 de pulgada). En una pantalla al 150 %, una barra lateral de `Width="200"` mide 300 píxeles físicos. El
  manifiesto de la app pide a Windows conciencia de DPI por monitor (consulta
  [Por dentro: el manifiesto y el DPI](#por-dentro-el-manifiesto-y-el-dpi)).
- **Marcado más código.** El aspecto se escribe en **XAML** (un dialecto de XML); el comportamiento, en C#.
- **Data binding** (enlace de datos). Los controles pueden mostrar y editar propiedades de objetos C# simples sin
  código que copie valores de un lado a otro. Esto es lo que hace posible MVVM.
- **Estilos y templates.** El aspecto de un control no es fijo: un `Button` es solo comportamiento (clic, foco,
  comando) más un **template** (plantilla) reemplazable que dice qué dibujar.

Un proyecto pasa a ser un proyecto WPF con una línea en su `.csproj`. De
[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj):

```xml
<OutputType>WinExe</OutputType>
<UseWPF>true</UseWPF>
<RootNamespace>Earshot.App</RootNamespace>
<AssemblyName>earshot-app</AssemblyName>
```

`WinExe` significa "un programa de Windows sin consola". `UseWPF` añade los ensamblados de WPF y activa el
compilador de XAML. `AssemblyName` define el nombre del archivo (`earshot-app.exe`) y, como veremos, el nombre que se
usa en las URI `pack://`.

### XAML: marcado que se convierte en objetos

XAML es una forma de escribir en XML "crea estos objetos y asigna estas propiedades". Esta línea de
[`MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml):

```xml
<TextBlock Text="Earshot" FontSize="24" FontWeight="Bold" Margin="10,0,0,2" VerticalAlignment="Center"
           Foreground="{DynamicResource E.Accent}" />
```

significa, en C#:

```csharp
var block = new TextBlock { Text = "Earshot", FontSize = 24, FontWeight = FontWeights.Bold,
                            Margin = new Thickness(10, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center };
block.SetResourceReference(TextBlock.ForegroundProperty, "E.Accent"); // what {DynamicResource} does
```

Las piezas de XAML que te encuentras en Earshot:

| Característica de XAML | Ejemplo en Earshot | Qué hace |
|---|---|---|
| **Espacios de nombres** | `xmlns:mah="http://metro.mahapps.com/winfx/xaml/controls"`, `xmlns:c="clr-namespace:Earshot.App.Controls"` | Asocian un prefijo XML a espacios de nombres de .NET. `c:SettingRow` es la clase `Earshot.App.Controls.SettingRow`. |
| **`x:Class`** | `<mah:MetroWindow x:Class="Earshot.App.Views.MainWindow" ...>` | El XAML y el archivo `.xaml.cs` son dos mitades de una misma `partial class`. |
| **`InitializeComponent()`** | `public MainWindow() => InitializeComponent();` | Método generado que carga el XAML compilado y construye el árbol. |
| **`x:Name`** | `<PasswordBox x:Name="KeyBox" .../>` en `AiView.xaml` | Crea un campo `KeyBox` en el code-behind. |
| **Contenido** | `<Button><c:IconLabel .../></Button>` | El elemento hijo se convierte en la propiedad `Content`. |
| **Elementos de propiedad** | `<Grid.ColumnDefinitions>`, `<Border.Style>` | Asignan una propiedad cuyo valor es un objeto demasiado complejo para un atributo. |
| **Propiedades adjuntas** | `Grid.Column="1"`, `DockPanel.Dock="Right"`, `AutomationProperties.Name="..."` | Una propiedad definida por una clase (Grid) y guardada en otro objeto (un hijo). |
| **Extensiones de marcado** | `{Binding ...}`, `{StaticResource ...}`, `{DynamicResource ...}`, `{x:Static ...}`, `{x:Null}`, `{l:T key}` | Código que se ejecuta mientras se carga el XAML y devuelve el valor a asignar. |

> 💡 **Analogía.** El XAML es como una ficha de receta e `InitializeComponent()` es el cocinero. La ficha dice "una
> cuadrícula con dos columnas, una lista a la izquierda"; el cocinero la construye. Donde deja de funcionar: una
> receta se sigue una vez, pero los bindings y los recursos dinámicos mantienen el plato "vivo" después de
> servirlo.

**El XAML se compila.** En tiempo de build, el compilador de XAML convierte cada archivo `.xaml` en **BAML** (una
forma binaria) incrustado en el ensamblado, y genera `InitializeComponent` y los campos de `x:Name`. En tiempo de
ejecución, WPF lee el BAML. Por eso un error tipográfico en el nombre de una propiedad es un error de build, pero un
error tipográfico en una *ruta de binding* (un string) es solo un mensaje de traza silencioso en tiempo de
ejecución — las pruebas de vistas de Earshot convierten esos mensajes en fallos (consulta
[Páginas de la app → Pruebas](../03-modules/app-pages.md#pruebas)).

**Extensiones de marcado propias.** Earshot escribe la suya: `{l:T home.title}` devuelve el texto traducido de una
clave. De [`Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs):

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

XAML omite el sufijo `Extension`, así que `TExtension` se escribe `{l:T ...}`. `ProvideValue` se ejecuta **una
vez**, cuando se crea el elemento. Ese único hecho explica por qué cambiar el idioma de la interfaz vuelve a abrir
toda la ventana (consulta [Localización y culturas](../08-concepts/localization-and-cultures.md)).

### El árbol lógico y el árbol visual

Cuando se carga el XAML obtienes un **árbol lógico**: los elementos que escribiste. Un `Button` con un `IconLabel`
dentro tiene dos nodos lógicos. Pero un `Button` se dibuja a través de su **template**, que añade más objetos: un
`Border`, un `ContentPresenter` y, dentro del template propio del `IconLabel`, un `StackPanel`, un
`PackIconMaterial` y un `TextBlock`. Todos ellos juntos forman el **árbol visual** — lo que realmente se renderiza.

```mermaid
flowchart TB
    subgraph Logical["Árbol lógico (lo que escribiste)"]
        B1[Button] --> L1[IconLabel]
    end
    subgraph Visual["Árbol visual (lo que se dibuja)"]
        B2[Button] --> BO[Border 'Back']
        BO --> CP[ContentPresenter]
        CP --> L2[IconLabel]
        L2 --> SP[StackPanel]
        SP --> PI[PackIconMaterial]
        SP --> TB[TextBlock]
    end
```

Dos cosas viajan por los árboles:

- La **búsqueda de recursos** sube desde un elemento hacia sus padres y luego hasta la `Application`.
- Los **eventos enrutados** (`Click`, `KeyDown`, `PreviewKeyDown`...) suben (bubbling) o bajan (tunneling, los
  eventos `Preview...`) por el árbol. `HelpButton` escucha `PreviewKeyDown` para ver `Esc` antes que sus elementos
  hijos.

`VisualTreeHelper` permite al código recorrer el árbol visual. Las pruebas de vistas de Earshot lo usan para
encontrar cada `SettingRow`, `HelpButton` y `ButtonBase` de una página
([`ViewsTests.Descendants<T>`](../../../../tests/Earshot.App.Tests/ViewsTests.cs)).

### Recursos, diccionarios de recursos y búsqueda

Un **recurso** es cualquier objeto guardado bajo una clave para que muchos lugares puedan compartirlo: un pincel,
un estilo, un converter, un template. Un `ResourceDictionary` los contiene.
[`App.xaml`](../../../../src/Earshot.App/App.xaml) construye el diccionario de la aplicación a partir de cinco
**diccionarios fusionados** (merged dictionaries):

```xml
<ResourceDictionary.MergedDictionaries>
    <ResourceDictionary Source="Themes/Dark.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml" />
    <ResourceDictionary Source="Themes/Styles.xaml" />
</ResourceDictionary.MergedDictionaries>
```

`pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml` es una **pack URI**: "el recurso
`Styles/Controls.xaml` compilado dentro del ensamblado `MahApps.Metro`". A los archivos propios de Earshot se llega
de la misma forma con `/earshot-app;component/...` (el nombre del ensamblado del `.csproj`).

Cuando un elemento pide `E.Card`, WPF busca:

1. en los `Resources` del propio elemento, luego en los de cada padre, hasta la ventana;
2. en `Application.Current.Resources` — **primero sus propias entradas, luego los diccionarios fusionados, el último
   fusionado primero**;
3. en los recursos del sistema y en los estilos del tema (por defecto).

La regla "las entradas propias antes que los diccionarios fusionados" importa: `ThemeService` escribe los pinceles
de acento directamente en `app.Resources[key]`, así que ganan sobre los valores de `E.Accent` escritos en
`Dark.xaml` y `Light.xaml` (detalles en [Estructura de la app → ThemeService](../03-modules/app-shell-and-services.md#themeservice)).

**`StaticResource` frente a `DynamicResource`:**

| | `{StaticResource E.Button}` | `{DynamicResource E.Card}` |
|---|---|---|
| Cuándo se busca | Una vez, cuando se carga el XAML | Cada vez que cambia el recurso que hay bajo esa clave |
| Coste | Más barato | Mantiene una referencia viva |
| Earshot lo usa para | Estilos, converters, templates (nunca cambian) | Cada **color** (`E.Window`, `E.Text`, `E.Accent`...), porque el tema puede cambiar con la ventana abierta |

> ⚠️ **Cuidado.** Si un color se referenciara con `StaticResource`, cambiar de oscuro a claro en Preferencias
> dejaría ese elemento con el color viejo. Por esta razón, todos los pinceles de `Styles.xaml` y de las vistas son
> `DynamicResource`.

### Estilos, templates y triggers

Un **estilo** es una lista de asignaciones de propiedades que se aplica a cada elemento que lo usa:

```xml
<Style x:Key="E.SectionHeader" TargetType="TextBlock">
    <Setter Property="FontSize" Value="11.5" />
    <Setter Property="FontWeight" Value="SemiBold" />
    <Setter Property="Foreground" Value="{DynamicResource E.Header}" />
    <Setter Property="Margin" Value="4,22,0,8" />
</Style>
```

- Un estilo **con `x:Key`** solo se usa donde se pide: `Style="{StaticResource E.SectionHeader}"`.
- Un estilo **sin `x:Key`** (solo con `TargetType`) es un **estilo implícito**: se aplica a todos los elementos de
  ese tipo en su ámbito. `<Style TargetType="c:SettingRow">`, `<Style TargetType="c:HelpButton">` y
  `<Style TargetType="ToolTip" ...>` de Earshot son implícitos.
- **`BasedOn`** hereda de otro estilo: `E.AccentButton` es `BasedOn="{StaticResource E.Button}"`, y `E.Combo` se
  basa en `MahApps.Styles.ComboBox` de MahApps.

Un **control template** reemplaza la forma en que se dibuja un control. `E.Button` conserva el comportamiento de
`Button` pero dibuja un `Border` redondeado:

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

- **`TemplateBinding`** conecta un elemento del template con una propiedad del control al que se aplica ("usa el
  `Padding` del propio botón").
- **`ContentPresenter`** es el hueco donde va el `Content` del botón.
- Los **triggers** cambian asignaciones mientras se cumple una condición, y las deshacen cuando deja de cumplirse:
  - `Trigger` vigila una propiedad del control (`IsMouseOver`, `IsKeyboardFocused`, `IsEnabled`).
  - `DataTrigger` vigila un **binding** (`<DataTrigger Binding="{Binding Kind}" Value="Recording">` pinta de rojo
    el punto de estado).
  - `MultiDataTrigger` necesita que se cumplan todas sus condiciones (el cuadro "Otro modelo" de la página de IA
    solo aparece cuando la fila es la personalizada **y** está seleccionada).

> ⚠️ **Cuidado.** Los templates de Earshot definen `FocusVisualStyle="{x:Null}"`, lo que quita el rectángulo
> punteado que Windows dibuja alrededor del control con el foco. Sin un sustituto, quienes usan el teclado no verían
> dónde están. Por eso cada template tiene su propio trigger de `IsKeyboardFocused`, y una prueba lo comprueba
> (commit `6aefd0d`, "the accent, icon and link buttons show keyboard focus").

### Dependency properties

La mayoría de las propiedades de WPF no son propiedades C# normales respaldadas por un campo. Son **dependency
properties** (propiedades de dependencia): valores guardados en una tabla por objeto que gestiona el sistema de
propiedades de WPF. Ese sistema añade lo que necesitan los bindings, los estilos, los triggers, las animaciones y la
herencia:

- **Notificación de cambios** sin `INotifyPropertyChanged`.
- **Muchas fuentes de valor con un orden de precedencia.** De la más fuerte a la más débil: coerción, animación,
  **valor local** (asignado en XAML o en código), valores del padre del template, estilo implícito, **triggers del
  estilo**, triggers del template, **setters del estilo**, el estilo del tema por defecto, **herencia** de los padres
  (`FontSize`, `Foreground`) y el valor por defecto de los metadatos. Un trigger "gana" a un setter y se deshace
  cuando termina su condición, porque ambos son capas y WPF recalcula el valor efectivo.
- **Memoria.** Un `Button` tiene decenas de propiedades; solo las que se asignan de verdad ocupan memoria.

Cómo se declara una — de [`IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs):

```csharp
public static readonly DependencyProperty IconSizeProperty =
    DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(IconLabel), new PropertyMetadata(14.0));

public double IconSize
{
    get => (double)GetValue(IconSizeProperty);
    set => SetValue(IconSizeProperty, value);
}
```

El campo estático es el **identificador**; la propiedad C# es un envoltorio de conveniencia. XAML y los bindings
usan el identificador directamente, así que **nunca pongas lógica en el envoltorio** — WPF puede saltárselo. La
lógica va en un `PropertyChangedCallback`, como hace [`HelpButton`](../../../../src/Earshot.App/Controls/HelpButton.cs):

```csharp
public static readonly DependencyProperty TextProperty =
    DependencyProperty.Register(nameof(Text), typeof(string), typeof(HelpButton), new PropertyMetadata(null, OnTextChanged));

private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((HelpButton)d).Build();
```

Las **propiedades adjuntas** (attached properties) son dependency properties que define una clase y que cualquier
elemento puede llevar. `AutomationProperties.Name` (para lectores de pantalla), `Grid.Column`, `DockPanel.Dock`,
`mah:TextBoxHelper.Watermark` y `mah:ControlsHelper.CornerRadius` de MahApps son todas propiedades adjuntas.

**Controles personalizados con un estilo por defecto.** `IconLabel`, `HelpButton`, `SettingRow`, `PageHeader` y
`SettingsCard` tienen todos este constructor estático:

```csharp
static IconLabel() =>
    DefaultStyleKeyProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(typeof(IconLabel)));
```

Dice "mi aspecto es el estilo cuya clave es mi tipo". Earshot proporciona luego ese estilo como estilo implícito en
`Styles.xaml` (`<Style TargetType="c:IconLabel">`). Es el diseño clásico de "control sin aspecto" (lookless control):
el C# tiene las propiedades, el XAML tiene el aspecto.

### Data binding (en una sección)

Un **binding** conecta un *destino* (una dependency property de un control) con un *origen* (normalmente una
propiedad de un objeto C#). La mecánica completa tiene su propia página de concepto,
[Data binding](../08-concepts/data-binding.md); aquí va lo que necesitas para leer el XAML de Earshot:

```xml
<mah:ToggleSwitch Style="{StaticResource E.Toggle}" IsOn="{Binding CaptureSystemAudio}" />
```

- El objeto de origen es el **`DataContext`** del elemento, heredado de los padres. En Earshot, el `DataContext` de
  la ventana es un `MainViewModel`, y el `DataContext` de cada página es el view-model de esa página.
- `CaptureSystemAudio` es la **ruta** (path): una propiedad del view-model.
- `ToggleSwitch.IsOn` se enlaza **en dos sentidos** por defecto, así que mover el interruptor llama al setter de la
  propiedad, que guarda la configuración.
- Cuando el view-model lanza `PropertyChanged("CaptureSystemAudio")`, el interruptor vuelve a leer la propiedad.

Variaciones que verás:

| Sintaxis | Significado | Ejemplo |
|---|---|---|
| `{Binding Query, UpdateSourceTrigger=PropertyChanged}` | Escribir de vuelta con cada pulsación de tecla, no solo cuando sale el foco | Cuadro de búsqueda de Reuniones |
| `{Binding Progress, Mode=OneWay}` | Solo lectura | `ProgressBar.Value` (su valor por defecto es en dos sentidos) |
| `{Binding Home.StartCommand}` | Una ruta a través de varios objetos | El banner "Iniciar" de `MainWindow.xaml` |
| `{Binding DataContext.NavigateCommand, RelativeSource={RelativeSource AncestorType=Window}}` | Usar un elemento antecesor como origen | "Ver todas" en Inicio navega a través del view-model de la ventana |
| `{Binding}` | El propio contexto de datos | Un botón de etiqueta cuyo contenido es el string de la etiqueta |
| `{Binding IsWorking, Converter={StaticResource Not}}` | Transformar el valor por el camino | Desactivar el formulario de configuración inicial mientras trabaja |

### Comandos

Un botón no debería llamar al código del view-model a través de un manejador `Click` en el code-behind. En su lugar,
se enlaza a un **`ICommand`**:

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

Un botón con un comando **se desactiva solo** cuando `CanExecute` devuelve false y vuelve a comprobarlo cuando se
lanza `CanExecuteChanged`. `CommandParameter` pasa un valor a `Execute`: en la página Reuniones, el botón "Enseñar
una voz de esta reunión" de cada fila envía su propio `MeetingItem` con `CommandParameter="{Binding}"`.

Los comandos también se enlazan a teclas. En `TranscriptionView.xaml`, `Enter` en el cuadro de vocabulario añade el
término:

```xml
<TextBox.InputBindings>
    <KeyBinding Key="Enter" Command="{Binding AddTermCommand}" />
</TextBox.InputBindings>
```

Earshot mantiene **un solo** lugar en el que los botones usan manejadores `Click` en el code-behind: el cuadro de la
clave de API de la página de IA (`AiView.xaml.cs`). La contraseña de un `PasswordBox` deliberadamente no es una
dependency property, así que no se puede enlazar; el manejador la lee, vacía el cuadro y entrega la clave al
view-model (consulta [Páginas de la app → AiView](../03-modules/app-pages.md#aiview-y-su-code-behind)).

### Converters

Un **value converter** (convertidor de valores) transforma un valor entre el origen y el destino. WPF incluye
`BooleanToVisibilityConverter` (`true` → `Visible`, `false` → `Collapsed`). Earshot añade dos en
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

Se instancian una vez como recursos al principio de `Styles.xaml` (`BoolToVisibility`, `InverseBoolToVisibility`,
`Not`) y se usan en todas partes como `Converter={StaticResource ...}`.

> 💡 **Analogía.** Un converter es un adaptador de enchufe: la toma da `bool`, el aparato quiere `Visibility`. Deja
> de funcionar como analogía cuando te das cuenta de que un converter también puede convertir *de vuelta*
> (`ConvertBack`), para los bindings en dos sentidos.

### Data templates y listas de elementos

Un **`DataTemplate`** dice cómo dibujar un *dato* (no un control). Dos usos en Earshot:

**1. Listas.** Un `ItemsControl` (o `ListBox`, `ComboBox`) recibe un `ItemsSource` y dibuja cada elemento con un
`ItemTemplate`. Cada elemento recibe un **contenedor** (`ContentPresenter` para `ItemsControl`, `ListBoxItem` para
`ListBox`) cuyo `DataContext` es el elemento. El `ItemsPanel` decide la disposición: un `WrapPanel` para las fichas
del vocabulario y las etiquetas, un `UniformGrid Columns="2"` para las tarjetas de los proveedores en la página de
IA.

**2. Cambio de página por tipo.** `MainWindow.xaml` declara un data template *implícito* por cada tipo de
view-model:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>
<DataTemplate DataType="{x:Type vm:MeetingsViewModel}"><v:MeetingsView /></DataTemplate>
<!-- ... one per page ... -->
```

y el área de la página es simplemente:

```xml
<ContentControl Grid.Row="1" Content="{Binding Selected.Page}" Focusable="False" />
```

Cuando `Selected.Page` es un `MeetingsViewModel`, WPF encuentra el template cuyo `DataType` coincide y crea un
`MeetingsView` con ese view-model como `DataContext`. Navegar es, por tanto, *simplemente asignar una propiedad* — no
hay frame, ni URI de página, ni servicio de navegación.

> 🧪 **Pruébalo.** Lee `MainWindow.xaml` y `MainViewModel.Pages` uno al lado del otro: cada objeto `NavItem.Page`
> tiene exactamente un `DataTemplate` cuyo `DataType` es su clase. Quita uno (en una copia de pruebas) y la página
> mostraría el texto de `ToString()` del view-model en lugar de una vista.

**El truco de "sin línea encima de la primera fila".** Las tarjetas dibujan una línea fina entre filas dando a cada
fila un borde superior y quitándoselo a la primera. WPF puede numerar los contenedores con `AlternationCount` /
`AlternationIndex` (pensados para filas alternas tipo cebra). Earshot pone un recuento enorme
(`AlternationCount="100000"`, o `int.MaxValue` en `SettingsCard`) para que el índice sea simplemente la posición, y
un trigger quita el borde en el índice 0:

```xml
<Trigger Property="ItemsControl.AlternationIndex" Value="0">
    <Setter TargetName="Row" Property="BorderThickness" Value="0" />
</Trigger>
```

### El Dispatcher y el thread de la interfaz

Los objetos de WPF tienen **afinidad de thread**: un control solo lo puede tocar el thread que lo creó. Ese thread
ejecuta un **bucle de mensajes** (consulta [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md)); en
WPF el bucle lo envuelve el **`Dispatcher`**, una cola de elementos de trabajo con prioridades.

Reglas que necesitas:

- El código iniciado por la interfaz (un clic, un comando, un tick de temporizador) ya se ejecuta en el thread de la
  interfaz.
- El trabajo en segundo plano (`Task.Run`) no debe tocar controles, ni `ObservableCollection`s enlazadas a controles.
- Para volver al thread de la interfaz: `Dispatcher.BeginInvoke(action)` (lo encola y vuelve enseguida) o
  `Dispatcher.Invoke(action)` (espera a que se ejecute).
- `await` dentro del código de la interfaz se reanuda **en el thread de la interfaz**, porque WPF instala un
  `DispatcherSynchronizationContext` (consulta [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md)).
  El patrón de Earshot es, por tanto: `var items = await Task.Run(() => SlowDiskWork());` y luego rellenar la
  colección después del `await`, con seguridad en el thread de la interfaz.

Dónde usa Earshot el dispatcher directamente:

| Código | Por qué |
|---|---|
| `StatusMonitor`: `new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, ...)` | Un temporizador cuyos ticks se ejecutan **en el thread de la interfaz**, así que el tick puede actualizar directamente las propiedades enlazadas. La prioridad `Background` significa "después de la entrada y el renderizado". |
| `Notifier`: un `DispatcherTimer` de 6 segundos | Oculta el mensaje emergente (toast). |
| `App.ClaimWindow`: `FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), ...)` | La señal "muéstrate" llega en un thread de segundo plano que espera un evento del kernel; tiene que saltar al thread de la interfaz. |
| `ThemeService.Follow`: `app.Dispatcher.BeginInvoke(() => Apply(app, current))` | El `SystemEvents.UserPreferenceChanged` de Windows puede lanzarse en otro thread. |
| `AiView.ReplaceKey_Click`: `Dispatcher.BeginInvoke(() => KeyBox.Focus(), DispatcherPriority.Input)` | El cuadro de la clave solo se hace visible después de que se actualiza el binding; se le da el foco una vez procesado eso. |
| `ViewsTests`: `Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle)` | "Espera hasta que se haya ejecutado todo lo encolado antes del reposo" — deja que el layout y los bindings se asienten en las pruebas. |

### Por dentro: el objeto Application y el cierre

Todo programa WPF tiene una `Application`. Su `Main` generado la crea, llama a `InitializeComponent` (que carga los
recursos de `App.xaml`) y a `Run()`, que arranca el bucle del dispatcher y lanza `Startup` (`OnStartup`).

`App.xaml` define `ShutdownMode="OnExplicitShutdown"`. Por defecto, WPF sale cuando se cierra la última ventana
(`OnLastWindowClose`). Earshot cambia de ventana al arrancar (la ventana de configuración inicial se cierra
*después* de abrirse la ventana principal) y a veces quiere salir antes de que exista ninguna ventana, así que
decide él mismo cuándo llamar a `Shutdown()` (`App.ExitApp`).

`Application.DispatcherUnhandledException` captura las excepciones lanzadas en el thread de la interfaz. Earshot las
registra en el log, muestra el mensaje y pone `e.Handled = true`, para que un bug en un botón no mate la ventana.

### Por dentro: el manifiesto y el DPI

[`app.manifest`](../../../../src/Earshot.App/app.manifest) va incrustado en el `.exe` y Windows lo lee antes de que
se ejecute ningún código:

```xml
<requestedExecutionLevel level="asInvoker" uiAccess="false" />
...
<dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/PM</dpiAware>
<dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
```

- `asInvoker`: nunca pedir derechos de administrador.
- `PerMonitorV2`: se avisa a la ventana cuando se mueve a un monitor con otra escala, y WPF vuelve a renderizar con
  nitidez en lugar de dejar que Windows estire un mapa de bits. `true/PM` es la forma antigua para sistemas que no
  conocen `dpiAwareness`.
- `supportedOS Id="{8e0f7a12-...}"` declara la compatibilidad con Windows 10/11.

---

## Parte 2 — MVVM

### El patrón

**MVVM** (Model–View–ViewModel) divide una pantalla en tres:

| Parte | Qué es | En Earshot |
|---|---|---|
| **Model** | Los datos y las reglas, sin la menor idea de que existe una ventana | `Earshot.Core`: `EarshotOptions`, `ConfigStore`, `TranscriptLibrary`, `VoiceTeacher`, `StatusSnapshot`... |
| **ViewModel** | Una clase C# con la forma de una pantalla: propiedades que mostrar, comandos que ejecutar. Sin controles. | `src/Earshot.App/ViewModels/*` |
| **View** | XAML que se enlaza al view-model. Casi nada de C#. | `src/Earshot.App/Views/*` |

```mermaid
flowchart LR
    V["View (XAML)"] -- "los bindings leen propiedades" --> VM["ViewModel (C#)"]
    V -- "comandos / bindings en dos sentidos" --> VM
    VM -- "PropertyChanged" --> V
    VM -- "llama a" --> M["Model (Earshot.Core)"]
    M -- "resultados" --> VM
```

Por qué molestarse:

- **Se puede probar sin pantalla.** `SettingsTests` crea un `RecordingViewModel` y asigna `TriggerMode`; nunca crea
  una ventana. `DetailsTests` maneja toda la página de IA (`AiViewModel`) a través de sus propiedades y comandos.
- **La vista se puede rediseñar libremente.** El commit `11d758f` reemplazó XAML escrito a mano por estilos
  compartidos "píxel a píxel" sin tocar ningún view-model.
- **Dependencia en un solo sentido.** El view-model nunca referencia una vista (con una excepción deliberada: el
  servicio de diálogos, escondido detrás de `IDialogs` para que las pruebas puedan responder "no").

### La pieza básica: `INotifyPropertyChanged`

Para que un binding se actualice, el origen debe anunciar los cambios:

```csharp
public interface INotifyPropertyChanged
{
    event PropertyChangedEventHandler? PropertyChanged;
}
```

Lanzar `PropertyChanged` con el nombre de una propiedad le dice a WPF "vuelve a leer esta". Lanzarlo con un **nombre
vacío** significa "vuelve a leerlo todo" — Earshot lo hace cuando el archivo de configuración se recarga desde disco:

```csharp
settings.Reloaded += () => OnPropertyChanged(string.Empty);   // SettingsPage, Common.cs
```

Las listas usan **`ObservableCollection<T>`**, que lanza `CollectionChanged` al añadir/quitar/vaciar para que el
`ItemsControl` añada o quite filas.

### CommunityToolkit.Mvvm

Escribir a mano la fontanería de `PropertyChanged` es repetitivo. Earshot usa **CommunityToolkit.Mvvm** 8.4.2
(`Directory.Packages.props`), la biblioteca MVVM de Microsoft. Tiene una clase base y dos **generadores de código
fuente** (source generators).

**`ObservableObject`** implementa `INotifyPropertyChanged` y ofrece `OnPropertyChanged(name)` y
`SetProperty(ref field, value)`.

**`[ObservableProperty]`** sobre un campo privado genera una propiedad pública. En
[`DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs):

```csharp
public sealed partial class DetailsService : ObservableObject
{
    [ObservableProperty]
    private bool _isRunning;
    // ...
}
```

El generador escribe, en una parte oculta de la misma clase `partial`, algo equivalente a esto (*esbozo
ilustrativo* — el archivo generado real tiene más atributos y caché):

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

Los ganchos **`partial void On...Changed`** son la forma en que Earshot reacciona a un cambio. De `MainViewModel`:

```csharp
[ObservableProperty]
private NavItem _selected;

partial void OnSelectedChanged(NavItem value)
{
    _settings.ReloadIfChanged();
    (value.Page as IPageShown)?.OnShown();
}
```

Elegir una página en la barra lateral asigna `Selected` (binding en dos sentidos de `SelectedItem`), lo que ejecuta
este gancho. Si no se escribe ningún gancho, la declaración `partial void` no tiene cuerpo y el compilador elimina
la llamada por completo.

**`[RelayCommand]`** sobre un método genera una propiedad `ICommand` con su nombre más `Command`:

```csharp
[RelayCommand]
private void Pause() => _monitor.Engine.Pause(TimeSpan.FromHours(1));   // → PauseCommand (IRelayCommand)

[RelayCommand]
private async Task Skip() { ... }                                        // → SkipCommand (IAsyncRelayCommand)

[RelayCommand]
private void SearchTag(string? tag) { ... }                              // → SearchTagCommand (IRelayCommand<string?>)
```

- Un método que devuelve `Task` se convierte en un **`AsyncRelayCommand`**. Por defecto se niega a ejecutarse dos
  veces a la vez: mientras la primera ejecución está en curso, `CanExecute` es false, así que el botón enlazado **se
  pone gris solo**. Por eso "Descargar", "Buscar actualizaciones" o "Escribir detalles" (de todas las reuniones) no se
  pueden convertir en dos descargas con un doble clic.
- El sufijo `Async` se quita del nombre (`FooAsync` → `FooCommand`).
- Un parámetro se convierte en el parámetro del comando (`CommandParameter="{Binding}"`).
- El método puede ser `private`; la propiedad generada es pública.

> ⚠️ **Cuidado.** Un `AsyncRelayCommand` cuya task lanza una excepción la vuelve a lanzar en el thread de la
> interfaz (el comportamiento por defecto), donde la captura `App.OnUnhandledException`. Por eso los comandos
> asíncronos de Earshot capturan ellos mismos los fallos esperados (`HttpRequestException`, `IOException`...) y los
> muestran a través del `Notifier`; solo los bugs inesperados llegan al manejador global.

#### Por dentro: qué es un source generator

Un **source generator** (generador de código fuente) es un plugin del compilador de C# (Roslyn). Mientras compila,
lee tu código (aquí: busca campos marcados con `[ObservableProperty]` y métodos marcados con `[RelayCommand]`) y
**añade nuevos archivos C#** a la compilación. No ocurre nada en tiempo de ejecución — no hay reflexión. Por eso las
clases deben ser `partial`: el generador añade la otra parte. Puedes ver los archivos generados en Visual Studio en
*Dependencias → Analizadores → CommunityToolkit.Mvvm.SourceGenerators*, o en `obj/` con
`EmitCompilerGeneratedFiles=true`.

#### El toque propio de Earshot: propiedades que son la configuración

Las páginas de ajustes **no** usan `[ObservableProperty]` para los ajustes. El valor de un ajuste vive en un solo
lugar, el objeto `EarshotOptions` que `SettingsService` cargó de `config.json`; copiarlo en campos crearía una
segunda verdad. En su lugar, cada ajuste es una propiedad escrita a mano que lee y escribe las opciones
directamente:

```csharp
public bool CaptureSystemAudio
{
    get => O.Audio.CaptureSystemAudio;
    set => Set(o => o.Audio.CaptureSystemAudio = value);
}
```

`Set` (en `SettingsPage`, [`Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs)) valida y guarda el
cambio, y luego lanza `PropertyChanged` con el nombre de quien llama gracias a `[CallerMemberName]`:

```csharp
protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}
```

Si el valor no era válido, `SettingsService.Edit` restaura las últimas opciones guardadas, y el `PropertyChanged`
hace que el control vuelva a mostrar el valor viejo. El flujo completo está dibujado en
[Estructura de la app → SettingsService](../03-modules/app-shell-and-services.md#saveresult-y-settingsservice).

---

## Parte 3 — MahApps.Metro e IconPacks

### MahApps.Metro

**MahApps.Metro** (2.4.11) es una biblioteca de código abierto que da a WPF un aspecto moderno y plano y controles
adicionales. Está construida sobre **ControlzEx**, que proporciona su gestor de temas.

Lo que Earshot usa de ella:

| Pieza | Dónde | Qué aporta |
|---|---|---|
| `MetroWindow` | `MainWindow`, `SetupWindow` | Una ventana que dibuja su propia barra de título: `WindowTitleBrush`, `TitleForeground`, `GlowBrush`, `TitleCharacterCasing="Normal"` (MahApps pone los títulos en mayúsculas por defecto), `ShowIconOnTitleBar`. |
| `Styles/Controls.xaml`, `Styles/Fonts.xaml` | `App.xaml` | Estilos por defecto para los controles estándar (`MahApps.Styles.ComboBox`, `MahApps.Styles.TextBox`, `MahApps.Styles.ToolTip`) y fuentes. |
| `Styles/Themes/Dark.Blue.xaml` | `App.xaml` | Un tema de partida; `ThemeService.Apply` lo reemplaza enseguida. |
| `ThemeManager.Current` + `RuntimeThemeGenerator` | `ThemeService.Apply` | Construye en tiempo de ejecución un tema claro u oscuro **a partir de cualquier color de acento** y lo aplica a la aplicación. |
| `ToggleSwitch` | Cada ajuste de activar/desactivar | Un interruptor; el `E.Toggle` de Earshot oculta su texto "On/Off". |
| `NumericUpDown` | Segundos, hablantes, umbrales, días de retención | Un cuadro numérico con flechas, `Minimum`/`Maximum`/`Interval`, `StringFormat="0.00"`. |
| `ProgressRing` | Estilo `E.Busy` | Un anillo que gira; `E.Busy` lo oculta cuando `IsActive` es false. |
| `TextBoxHelper.Watermark`, `TextBoxHelper.ClearTextButton` | Cuadros de texto, el cuadro de la clave | Texto de ayuda gris dentro de un cuadro vacío; una "x" para borrar la búsqueda. |
| `ControlsHelper.CornerRadius` | `E.Combo`, `E.TextBox`, `E.Number` | Esquinas redondeadas sin rehacer el template. |
| `ShowMessageAsync` (diálogos) | `Dialogs.ConfirmAsync`, `AlertAsync` | Una pregunta dibujada **dentro** de la ventana en lugar de un cuadro de mensaje de Windows aparte. |

> 💡 **Analogía.** MahApps es una mano de pintura más algunas piezas extra para un coche que WPF ya construyó.
> Earshot vuelve a pintar casi todas las superficies con sus propios pinceles `E.*`, pero conserva el motor de
> MahApps para los temas, su barra de título y sus controles.

### IconPacks

**MahApps.Metro.IconPacks.Material** (6.2.1) ofrece el conjunto **Material Design Icons** como un control WPF,
`PackIconMaterial`, dibujado a partir de trazados vectoriales (nítido a cualquier tamaño). Eliges el icono con un
enum:

```xml
<icons:PackIconMaterial Kind="FolderOpenOutline" Width="15" Height="15" />
```

`Kind` es un valor del enum `PackIconMaterialKind`, así que el record `NavItem` de la barra lateral puede llevar su
icono como dato (`PackIconMaterialKind.HomeOutline`) y el template enlaza `Kind="{Binding Icon}"`.

---

## Parte 4 — Cómo lo junta todo la app de Earshot

### Un mapa de conceptos a archivos

| Concepto | Código de Earshot |
|---|---|
| Aplicación, arranque, cierre | [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) — [Estructura de la app → App](../03-modules/app-shell-and-services.md#app) |
| Diccionarios fusionados, paleta, pinceles de acento | `App.xaml`, `Themes/Dark.xaml`, `Themes/Light.xaml`, `ThemeService` |
| Estilos, templates y triggers compartidos | [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) |
| Controles personalizados con dependency properties | `Controls/IconLabel.cs`, `HelpButton.cs`, `SettingRow.cs` (`SettingRow`, `PageHeader`, `SettingsCard`) |
| Extensión de marcado propia | `Localization/Loc.cs` (`TExtension`) |
| Converters | `Controls/Converters.cs` |
| View-models con source generators | Todas las clases de `ViewModels/` |
| Cambio de página por `DataTemplate` | `MainWindow.xaml` + `MainViewModel.Pages` |
| Sondeo con temporizador del dispatcher | `StatusMonitor` en `ViewModels/Common.cs` |
| Servicio de diálogos detrás de una interfaz | `Services/Dialogs.cs` (`IDialogs`, `Dialogs`) |
| UI Automation (lectores de pantalla) | `SettingRow.SettingRowAutomationPeer`, `HelpButton`, sobrescrituras de `ToString()` — consulta [Accesibilidad y UI Automation](../08-concepts/accessibility-and-ui-automation.md) |

### Un ajuste, de punta a punta

Sigue el interruptor "Grabar a las otras personas" (la captura del sonido del equipo) de la página Grabación:

```mermaid
sequenceDiagram
    participant U as Usuario
    participant T as ToggleSwitch (RecordingView)
    participant VM as RecordingViewModel
    participant SP as SettingsPage.Set
    participant S as SettingsService
    participant C as config.json
    participant R as Grabador (earshot.exe)
    U->>T: clic
    T->>VM: binding de IsOn → CaptureSystemAudio = false
    VM->>SP: Set(o => o.Audio.CaptureSystemAudio = false)
    SP->>S: Edit(edit)
    S->>S: ConfigValidator.Validate(Options)
    S->>C: ConfigStore.Save (escritura atómica)
    S-->>SP: SaveResult(Saved, Errors, NeedsRestart)
    SP->>VM: OnPropertyChanged("CaptureSystemAudio")
    VM-->>T: el binding vuelve a leer el valor
    R->>C: detecta el cambio y lo recarga en vivo
```

1. **Vista.** `RecordingView.xaml` tiene
   `<mah:ToggleSwitch ... IsOn="{Binding CaptureSystemAudio}" AutomationProperties.Name="{l:T recording.system}" />`
   dentro de un `c:SettingRow`.
2. **Binding.** El `DataContext` de la página es un `RecordingViewModel` (elegido por el `DataTemplate` implícito).
   `IsOn` es en dos sentidos, así que un clic llama al setter.
3. **View-model.** El setter llama a `Set(...)` con una lambda que edita las opciones.
4. **Servicio.** `SettingsService.Edit` valida, escribe `config.json` de forma atómica e informa de si el cambio
   necesita reiniciar el grabador (en este caso no).
5. **De vuelta a la vista.** `OnPropertyChanged` con el nombre de la propia propiedad hace que el interruptor vuelva
   a leer el valor.
6. **Grabador.** El grabador en segundo plano vigila `config.json` y aplica los ajustes en vivo en cuestión de
   segundos (consulta [Configuración](../03-modules/core-configuration.md)).

Así que la app y la línea de comandos editan el mismo archivo; ninguna habla directamente con la otra sobre los
ajustes.

### Lo que la app no hace a propósito

- **Nunca graba.** La grabación siempre es `earshot.exe run --background`; la app lee `status.json` y envía señales
  por eventos con nombre ([Estructura de la app → EngineClient](../03-modules/app-shell-and-services.md#engineclient)).
- **No usa un framework de navegación ni un contenedor de inyección de dependencias.** `App.ShowMain` construye los
  servicios y el `MainViewModel` a mano; `MainViewModel` construye el view-model de cada página. Con diez páginas,
  un `new` explícito se lee mejor que un contenedor.
- **No localiza con archivos `.resx`.** Todos los textos están en un único diccionario C# (`Strings.Table`) con
  inglés, portugués y español uno al lado del otro, y una prueba comprueba que no falten claves ni marcadores
  ([Localización y culturas](../08-concepts/localization-and-cultures.md)).

---

## Para profundizar

- 📚 [Introducción a WPF (Microsoft Learn)](https://learn.microsoft.com/dotnet/desktop/wpf/overview/)
- 📚 [XAML en WPF](https://learn.microsoft.com/dotnet/desktop/wpf/xaml/)
- 📚 [Árboles en WPF](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/trees-in-wpf)
- 📚 [Precedencia de valores de las dependency properties](https://learn.microsoft.com/dotnet/desktop/wpf/properties/dependency-property-value-precedence)
- 📚 [Recursos en WPF (búsqueda y diccionarios fusionados)](https://learn.microsoft.com/dotnet/desktop/wpf/systems/xaml-resources-overview)
- 📚 [Estilos y templates](https://learn.microsoft.com/dotnet/desktop/wpf/controls/styles-templates-overview)
- 📚 [Modelo de threads (Dispatcher)](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
- 📚 [Introducción a CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) — y
  [ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty),
  [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [Documentación de MahApps.Metro](https://mahapps.com/docs/) e [IconPacks](https://github.com/MahApps/MahApps.Metro.IconPacks)

## Autoevaluación

1. ¿Por qué Earshot usa `DynamicResource` para todos los pinceles pero `StaticResource` para los estilos y los
   converters?
   <details><summary>Respuesta</summary>Los pinceles cambian cuando cambia el tema o el acento con la ventana
   abierta; una referencia dinámica vuelve a leer el recurso cuando se reemplaza su clave. Los estilos y los
   converters nunca cambian, así que basta con la búsqueda única, más barata.</details>
2. ¿Qué genera `[RelayCommand] private async Task Skip()`, y por qué no se puede pulsar el botón dos veces?
   <details><summary>Respuesta</summary>Una propiedad pública `SkipCommand` de tipo `IAsyncRelayCommand`. Mientras
   la task se ejecuta, el `CanExecute` del comando devuelve false (las ejecuciones concurrentes están desactivadas
   por defecto), así que el botón enlazado se desactiva solo.</details>
3. El usuario elige "Reuniones" en la barra lateral. ¿Qué código se ejecuta y cómo aparece un `MeetingsView`?
   <details><summary>Respuesta</summary>El binding de `SelectedItem` del `ListBox` asigna `MainViewModel.Selected`;
   el setter generado llama a `OnSelectedChanged`, que recarga la configuración si cambió en disco y llama a
   `OnShown()` en la página (la página Reuniones recarga su lista). El `ContentControl` enlazado a `Selected.Page`
   tiene ahora un `MeetingsViewModel`, y el `DataTemplate` implícito de ese tipo crea un `MeetingsView`.</details>
4. ¿Por qué la lógica de `HelpButton.Text` debe vivir en `OnTextChanged` y no en el setter de la propiedad `Text`?
   <details><summary>Respuesta</summary>XAML, los bindings y los estilos asignan las dependency properties a través
   del sistema de propiedades (`SetValue` sobre el identificador) y pueden saltarse el envoltorio C#. Solo el
   `PropertyChangedCallback` registrado tiene garantizada su ejecución.</details>
5. Una task en segundo plano terminó de leer transcripciones del disco. ¿Dónde es seguro hacer `Items.Add(...)`?
   <details><summary>Respuesta</summary>En el thread de la interfaz. En Earshot el patrón es
   `var items = await Task.Run(...)` desde el código de la interfaz: el código después del `await` se reanuda en el
   thread de la interfaz a través del contexto de sincronización del dispatcher, y rellena la
   `ObservableCollection` allí.</details>
6. ¿Por qué `App.xaml` usa `ShutdownMode="OnExplicitShutdown"`?
   <details><summary>Respuesta</summary>La app pasa de la ventana de configuración inicial a la ventana principal
   (la de configuración se cierra después de abrirse la principal) y a veces sale antes de que exista ninguna
   ventana; llama ella misma a `Shutdown` en `ExitApp` en lugar de dejar que WPF salga cuando se cierra "la última
   ventana".</details>
7. ¿Por qué el cuadro de la clave de API no se puede enlazar al view-model como los demás cuadros de texto?
   <details><summary>Respuesta</summary>`PasswordBox.Password` deliberadamente no es una dependency property, así
   que no puede ser destino de un binding; además, Earshot quiere que la clave nunca esté en una propiedad de un
   view-model. El code-behind la lee, vacía el cuadro y se la pasa a `SaveKeyAsync`.</details>

# Data binding

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el data binding (enlace de datos) es un vínculo declarado entre una propiedad de la pantalla (el
> estado de una casilla, el texto de un cuadro de texto) y una propiedad de un objeto normal, que el framework de UI
> mantiene sincronizadas en una o en las dos direcciones, para que el código nunca tenga que copiar valores a los
> controles a mano.

## El problema que resuelve

Imagina la página *Grabación* sin binding. Cuando se abre la página, el código tiene que leer `config.json` y hacer
`toggle.IsOn = options.Audio.CaptureSystemAudio`. Cuando el usuario cambia el interruptor, un manejador de eventos
tiene que volver a leer `toggle.IsOn` y guardarlo. Cuando `config.json` cambia en el disco (el usuario ejecutó
`earshot config set` en un terminal), el código tiene que volver a encontrar el interruptor y actualizarlo.
Multiplícalo por unos 60 ajustes, una línea de estado que cambia dos veces por segundo y listas que crecen y
encogen: el código se convierte casi todo en "copia este valor a ese control" y "copia ese control de vuelta", y cada
copia es un sitio donde olvidarse de una.

El binding sustituye todas esas copias por una declaración por control:

```xml
<mah:ToggleSwitch IsOn="{Binding CaptureSystemAudio}" />
```

Así el código solo trata con *datos* (una propiedad del view-model), nunca con *controles*. Eso es también lo que
hace que las páginas se puedan probar sin pantalla: una prueba hace `page.CaptureSystemAudio = false` y comprueba
`config.json`.

## Analogía

> 💡 **Analogía.** Un binding es como una celda vinculada en una hoja de cálculo. La celda B1 contiene `=A1`: nunca
> copias A1 en B1, la hoja de cálculo lo hace cada vez que cambia A1. Un binding bidireccional es una celda vinculada
> en la que además puedes escribir, y lo que escribes vuelve a A1. La hoja de cálculo solo sabe que A1 cambió porque
> es dueña de las celdas; WPF es dueño de los controles pero no de tus objetos, así que tu objeto tiene que
> **anunciar** sus cambios (`INotifyPropertyChanged`).

## Cómo funciona

### Las cuatro partes de un binding

| Parte | En `IsOn="{Binding CaptureSystemAudio}"` |
|---|---|
| **Destino** (target): una dependency property de un control | `ToggleSwitch.IsOn` |
| **Origen** (source): un objeto | El `DataContext` del control: el `RecordingViewModel` |
| **Ruta** (path): qué propiedad del origen | `CaptureSystemAudio` |
| **Modo** (mode): en qué dirección fluyen los valores | Aquí, bidireccional (la propiedad de destino está declarada para enlazarse en las dos direcciones por defecto) |

El **`DataContext`** se hereda hacia abajo por el árbol de elementos: lo defines una vez en una ventana o en un
`UserControl`, y todos los bindings de dentro lo usan salvo que se indique otra cosa. En Earshot, el `DataContext`
de `MainWindow` es el `MainViewModel`, y la zona de la página es

```xml
<ContentControl Content="{Binding Selected.Page}" />
```

Cuando un `ContentControl` muestra un objeto no visual (un `HomeViewModel`), WPF busca un `DataTemplate` para ese
tipo y convierte el objeto en el `DataContext` del contenido de la plantilla. `MainWindow.xaml` declara uno por
página:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}">
    <v:HomeView />
</DataTemplate>
```

Así que dentro de `HomeView.xaml`, `{Binding StateTitle}` significa `HomeViewModel.StateTitle`. Ninguna vista crea
su view-model, y ningún view-model conoce su vista.

### Cómo viaja un cambio, paso a paso

Toma el título de la página Inicio mientras Earshot graba una reunión (los valores son textos reales del código, la
hora es *ilustrativa*):

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer (600 ms)
    participant VM as HomeViewModel
    participant B as Binding
    participant TB as TextBlock.Text
    Timer->>VM: Refresh()
    VM->>VM: StateTitle = "Grabando · ms-teams"
    VM-->>B: PropertyChanged("StateTitle")
    B->>VM: lee StateTitle
    B->>TB: "Grabando · ms-teams"
```

1. El view-model asigna una propiedad. Con CommunityToolkit.Mvvm, `[ObservableProperty] private string _stateTitle`
   genera una propiedad `StateTitle` cuyo setter lanza `PropertyChanged("StateTitle")` **solo cuando el valor ha
   cambiado**.
2. El binding está suscrito al `PropertyChanged` de su origen. Ve el nombre de su ruta, lee el nuevo valor y lo
   escribe en el destino.
3. El control se redibuja.

La dirección contraria (bidireccional):

1. El usuario cambia el interruptor; `IsOn` cambia.
2. El binding escribe el valor en el origen: se ejecuta el setter de `RecordingViewModel.CaptureSystemAudio`.
3. El setter guarda (`Set(o => o.Audio.CaptureSystemAudio = value)` → `config.json`) y lanza `PropertyChanged`.

¿Cuándo escribe de vuelta un cuadro de texto? `TextBox.Text` usa por defecto `UpdateSourceTrigger=LostFocus` (al
salir del cuadro). La búsqueda de Reuniones usa `UpdateSourceTrigger=PropertyChanged` para que cada pulsación llegue
a `Query` y pueda empezar la búsqueda mientras escribes; el cuadro "Otro modelo" de la página Resúmenes con IA mantiene
`LostFocus` y empuja el valor él mismo al pulsar Enter (`GetBindingExpression(...).UpdateSource()` en
`AiView.xaml.cs`).

### Colecciones

Un control de lista (`ItemsControl`, `ListBox`) enlaza `ItemsSource` a una colección. Si la colección implementa
`INotifyCollectionChanged`, como `ObservableCollection<T>`, añadir o quitar un elemento añade o quita una fila en la
pantalla. La cola de Earshot en Inicio es una `ObservableCollection<QueueItem>`; `UpdateQueue` construye la nueva
lista y no hace nada cuando es igual a la anterior (`SequenceEqual` sobre records compara por valor), para que la
lista no parpadee cada 600 ms.

### Converters

Un binding puede pasar el valor por un `IValueConverter` (convertidor). Las vistas de Earshot sobre todo enlazan un
`bool` a `Visibility`:

```xml
Visibility="{Binding Key.HasKey, Converter={StaticResource InverseBoolToVisibility}}"
```

`BoolToVisibility` es el `BooleanToVisibilityConverter` de WPF; `InverseBoolToVisibility` y `Not` son propios de
Earshot ([Controles](../03-modules/app-shell-and-services.md#inversebooltovisibilityconverter-y-notconverter)).

### Llegar fuera del DataContext actual

Dentro de una plantilla de elemento, el `DataContext` es el elemento (un `MeetingItem`), pero el comando "escribir
detalles" vive en la página. El binding sube por el árbol hasta el `ListBox` y toma *su* `DataContext`:

```xml
Command="{Binding DataContext.DescribeCommand, RelativeSource={RelativeSource AncestorType=ListBox}}"
CommandParameter="{Binding}"
```

`{Binding}` sin ruta significa "el propio `DataContext`"; aquí, la reunión.

### Los comandos también son bindings

El `Command` de un botón se enlaza a una propiedad `ICommand` del view-model. `[RelayCommand] private void Pause()`
genera `PauseCommand`. Un método `async Task` se convierte en un `AsyncRelayCommand`, que se declara no ejecutable
mientras está en marcha, así que el botón se pone gris y un doble clic no inicia el trabajo dos veces.

### Cuando un binding está mal

Una ruta mal escrita no lanza ninguna excepción. WPF escribe una línea en una traza
(`System.Windows.Data Error: 40 : BindingExpression path error: 'Titel' property not found ...`) y el control
simplemente no muestra nada. Por eso las pruebas de vistas de Earshot escuchan esa traza y fallan si se escribió
algo (desde `c2bfd9b`):

```csharp
var bindingErrors = new BindingErrors();
System.Diagnostics.PresentationTraceSources.Refresh();
System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
// ... load every page ...
Assert.Empty(bindingErrors.Lines);
```

> ⚠️ **Cuidado.** Los bindings leen y escriben en el **thread de la UI**. Una propiedad de view-model cambiada desde
> un thread del pool (`Task.Run`) lanza `PropertyChanged` allí; WPF lo tolera para propiedades simples, pero una
> `ObservableCollection` cambiada fuera del thread de la UI lanza una excepción. Los view-models de Earshot hacen la
> parte lenta en `Task.Run` y rellenan las colecciones después del `await`, que se reanuda en el thread de la UI
> (consulta [Async/await y cancelación](async-await-and-cancellation.md)).

> ⚠️ **Cuidado.** `PropertyChanged` con un **nombre vacío** significa "han cambiado todas las propiedades".
> `SettingsPage` lo lanza cuando se recarga `config.json` para que todos los bindings de la página vuelvan a leer.

## Dónde aparece en Earshot

| Clase / archivo | Qué hace ahí el binding |
|---|---|
| [`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml) | `SelectedItem` de la barra lateral ↔ `MainViewModel.Selected`; página por `DataTemplate`; banners y toast por `Visibility` |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `SettingsPage.Set` lanza la propiedad cambiada; `Reloaded` lanza `string.Empty` |
| [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs) | Campos `[ObservableProperty]` refrescados en cada sondeo; colección de la cola |
| [`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml) | Texto de búsqueda con `UpdateSourceTrigger=PropertyChanged`; comandos con `RelativeSource AncestorType=ListBox` |
| [`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml) | Rutas a través de secciones (`Key.KeyText`, `Model.ApiModels`); `MultiDataTrigger` sobre dos valores enlazados |
| [`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs) | La excepción: `PasswordBox.Password` no se puede enlazar, así que la clave se lee en código |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Crea un binding en código (`SetBinding`) del nombre accesible del control a la etiqueta de la fila |
| [`tests/Earshot.App.Tests/ViewsTests.cs`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) | Hace fallar una prueba ante cualquier error de binding |

Páginas de módulos: [Páginas de la aplicación](../03-modules/app-pages.md), [Shell y servicios de la app](../03-modules/app-shell-and-services.md),
y la página de fundamentos [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md).

## 🧪 Pruébalo

Tanto Windows PowerShell como `pwsh` arrancan en un single-threaded apartment (STA), que es lo que necesita WPF. Esto
construye una ventana diminuta a partir de texto XAML, sin proyecto y sin tocar nada de Earshot:

```powershell
Add-Type -AssemblyName PresentationFramework
$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Binding demo" Width="360" Height="170">
  <StackPanel Margin="12">
    <TextBox x:Name="Box" Text="type here" />
    <TextBlock Text="{Binding Text, ElementName=Box}" />
    <TextBlock Text="{Binding Text.Length, ElementName=Box}" />
    <TextBlock Text="{Binding Name}" />
  </StackPanel>
</Window>
'@
$window = [Windows.Markup.XamlReader]::Parse($xaml)
$window.DataContext = [pscustomobject]@{ Name = 'from the DataContext' }
$window.ShowDialog() | Out-Null
```

Qué observar:

- La segunda línea sigue al cuadro de texto **mientras escribes**: un binding con `ElementName` lee `TextBox.Text`,
  una dependency property, que anuncia sus propios cambios.
- La tercera línea muestra `Text.Length`: una ruta puede bajar varios niveles.
- La cuarta línea viene del `DataContext`, definido una vez en la ventana y heredado por el `TextBlock`.
- Cambia el último binding a `{Binding Nmae}` y vuelve a ejecutar: ningún error, solo una línea vacía. Ese silencio
  es la razón por la que las pruebas de Earshot escuchan la traza de binding.

## Para profundizar

- 📚 [Información general sobre el enlace de datos (WPF)](https://learn.microsoft.com/dotnet/desktop/wpf/data/):
  orígenes, modos, desencadenadores de actualización, convertidores.
- 📚 [Cómo implementar la notificación de cambios de propiedad](https://learn.microsoft.com/dotnet/desktop/wpf/data/how-to-implement-property-change-notification)
- 📚 [CommunityToolkit.Mvvm: ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty)
  y [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [Información general sobre plantillas de datos](https://learn.microsoft.com/dotnet/desktop/wpf/data/data-templating-overview)

## Autoevaluación

1. Una propiedad del view-model cambia pero la pantalla no. Di dos causas probables.
   <details><summary>Respuesta</summary>La propiedad no lanza `PropertyChanged` (una auto-propiedad normal en lugar de
   `[ObservableProperty]`, o una propiedad calculada que nadie vuelve a notificar), o la ruta del binding está mal
   escrita (WPF solo escribe una línea en la traza). Una tercera: el `DataContext` del control no es el objeto que
   crees.</details>
2. ¿Por qué el cuadro de búsqueda de Reuniones usa `UpdateSourceTrigger=PropertyChanged`?
   <details><summary>Respuesta</summary>`TextBox.Text` normalmente solo escribe de vuelta cuando el cuadro pierde el
   foco. La búsqueda mientras escribes necesita cada pulsación en `Query`; después el view-model aplica un debounce
   con un retardo de 300 ms.</details>
3. En la plantilla de la tarjeta de una reunión, ¿cómo llega un botón a `MeetingsViewModel.DescribeCommand`?
   <details><summary>Respuesta</summary>`RelativeSource AncestorType=ListBox` encuentra la lista, cuyo `DataContext`
   es la página; la ruta `DataContext.DescribeCommand` lee el comando, y `CommandParameter="{Binding}"` pasa la
   propia reunión de la tarjeta.</details>
4. ¿Por qué la clave de API no puede ser una propiedad enlazada?
   <details><summary>Respuesta</summary>`PasswordBox.Password` no es una dependency property a propósito, así que no
   puede ser destino de un binding; eso mantiene el secreto fuera de las propiedades enlazables. Earshot la lee en el
   code-behind y la envía directamente al Administrador de credenciales.</details>
5. ¿Qué hace `OnPropertyChanged(string.Empty)`, y cuándo lo usa Earshot?
   <details><summary>Respuesta</summary>Le dice a todos los bindings de ese objeto que vuelvan a leer. `SettingsPage`
   y `AiSection` lo lanzan cuando se ha recargado `config.json` o se ha deshecho una edición no válida.</details>
6. ¿Por qué es peligrosa una errata en la ruta de un binding, y cómo la detectan las pruebas de Earshot?
   <details><summary>Respuesta</summary>No lanza ninguna excepción; el control simplemente no muestra nada.
   `ViewsTests` añade un `TraceListener` a `PresentationTraceSources.DataBindingSource` con nivel `Error` y comprueba
   que no ha recibido ninguna línea después de cargar todas las páginas.</details>

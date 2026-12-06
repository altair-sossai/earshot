# Data binding

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** data binding is a declared link between a property on the screen (a check box's state, a
> text box's text) and a property of a plain object, which the UI framework keeps in step in one or both
> directions, so the code never has to copy values into controls by hand.

## The problem it solves

Imagine the *Recording* page without binding. When the page opens, code must read `config.json` and set
`toggle.IsOn = options.Audio.CaptureSystemAudio`. When the user flips the switch, an event handler must read
`toggle.IsOn` back and save it. When `config.json` changes on disk (the user ran `earshot config set` in a
terminal), code must find the toggle again and update it. Multiply by about 60 settings, a status line that
changes twice a second, and lists that grow and shrink: the code becomes mostly "copy this value to that control"
and "copy that control back", and every copy is a place to forget one.

Binding replaces all of those copies with one declaration per control:

```xml
<mah:ToggleSwitch IsOn="{Binding CaptureSystemAudio}" />
```

The code then only deals with *data* (a view-model property), never with *controls*. That is also what makes the
pages testable without a screen: a test sets `page.CaptureSystemAudio = false` and checks `config.json`.

## Analogy

> 💡 **Analogy.** A binding is like a linked cell in a spreadsheet. Cell B1 contains `=A1`: you never copy A1 into
> B1, the spreadsheet does it whenever A1 changes. A two-way binding is a linked cell you can also type into, and
> what you type flows back to A1. The spreadsheet only knows A1 changed because it owns the cells; WPF owns the
> controls but not your objects, so your object must **announce** its changes (`INotifyPropertyChanged`).

## How it works

### The four parts of a binding

| Part | In `IsOn="{Binding CaptureSystemAudio}"` |
|---|---|
| **Target** — a dependency property of a control | `ToggleSwitch.IsOn` |
| **Source** — an object | The control's `DataContext`: the `RecordingViewModel` |
| **Path** — which property of the source | `CaptureSystemAudio` |
| **Mode** — which way values flow | Two-way here (the target property is declared to bind two-way by default) |

The **`DataContext`** is inherited down the element tree: set it once on a window or a `UserControl`, and every
binding inside uses it unless told otherwise. In Earshot, `MainWindow`'s `DataContext` is the `MainViewModel`, and
the page area is

```xml
<ContentControl Content="{Binding Selected.Page}" />
```

When a `ContentControl` shows a non-visual object (a `HomeViewModel`), WPF looks for a `DataTemplate` for that type
and makes the object the `DataContext` of the template's content. `MainWindow.xaml` declares one per page:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}">
    <v:HomeView />
</DataTemplate>
```

So inside `HomeView.xaml`, `{Binding StateTitle}` means `HomeViewModel.StateTitle`. No view creates its view-model,
and no view-model knows its view.

### How a change travels, step by step

Take the Home page's title while Earshot records a meeting (the values are real strings from the code, the time
is *illustrative*):

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer (600 ms)
    participant VM as HomeViewModel
    participant B as Binding
    participant TB as TextBlock.Text
    Timer->>VM: Refresh()
    VM->>VM: StateTitle = "Recording · ms-teams"
    VM-->>B: PropertyChanged("StateTitle")
    B->>VM: read StateTitle
    B->>TB: "Recording · ms-teams"
```

1. The view-model sets a property. With CommunityToolkit.Mvvm, `[ObservableProperty] private string _stateTitle`
   generates a `StateTitle` property whose setter raises `PropertyChanged("StateTitle")` **only when the value
   changed**.
2. The binding is subscribed to `PropertyChanged` of its source. It sees the name of its path, reads the new value
   and writes it to the target.
3. The control redraws.

The opposite direction (two-way):

1. The user flips the switch; `IsOn` changes.
2. The binding writes the value to the source: the setter of `RecordingViewModel.CaptureSystemAudio` runs.
3. The setter saves (`Set(o => o.Audio.CaptureSystemAudio = value)` → `config.json`) and raises `PropertyChanged`.

When does a text box write back? `TextBox.Text` defaults to `UpdateSourceTrigger=LostFocus` (on leaving the box).
The Meetings search uses `UpdateSourceTrigger=PropertyChanged` so each keystroke reaches `Query` and the
search-as-you-type can start; the AI page's "another model" box keeps `LostFocus` and pushes the value itself on
Enter (`GetBindingExpression(...).UpdateSource()` in `AiView.xaml.cs`).

### Collections

A list control (`ItemsControl`, `ListBox`) binds `ItemsSource` to a collection. If the collection implements
`INotifyCollectionChanged`, like `ObservableCollection<T>`, adding or removing an item adds or removes one row on the
screen. Earshot's queue on Home is `ObservableCollection<QueueItem>`; `UpdateQueue` builds the new list and does
nothing when it equals the old one (`SequenceEqual` on records compares by value), so the list does not flicker
every 600 ms.

### Converters

A binding can pass the value through an `IValueConverter`. Earshot's views mostly bind a `bool` to `Visibility`:

```xml
Visibility="{Binding Key.HasKey, Converter={StaticResource InverseBoolToVisibility}}"
```

`BoolToVisibility` is WPF's `BooleanToVisibilityConverter`; `InverseBoolToVisibility` and `Not` are Earshot's own
([Controls](../03-modules/app-shell-and-services.md#inversebooltovisibilityconverter-and-notconverter)).

### Reaching outside the current DataContext

Inside an item template, `DataContext` is the item (a `MeetingItem`), but the "write details" command lives on the
page. The binding climbs the tree to the `ListBox` and takes *its* `DataContext`:

```xml
Command="{Binding DataContext.DescribeCommand, RelativeSource={RelativeSource AncestorType=ListBox}}"
CommandParameter="{Binding}"
```

`{Binding}` with no path means "the `DataContext` itself" — here the meeting.

### Commands are bindings too

A button's `Command` binds to an `ICommand` property of the view-model. `[RelayCommand] private void Pause()`
generates `PauseCommand`. An `async Task` method becomes an `AsyncRelayCommand`, which reports itself as not
executable while it runs, so the button greys out and a double click does not start the work twice.

### When a binding is wrong

A misspelt path does not throw. WPF writes a line to a trace (`System.Windows.Data Error: 40 : BindingExpression
path error: 'Titel' property not found ...`) and the control just shows nothing. That is why Earshot's view tests
listen to that trace and fail if anything was written (from `c2bfd9b`):

```csharp
var bindingErrors = new BindingErrors();
System.Diagnostics.PresentationTraceSources.Refresh();
System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
// ... load every page ...
Assert.Empty(bindingErrors.Lines);
```

> ⚠️ **Watch out.** Bindings read and write on the **UI thread**. A view-model property changed from a pool thread
> (`Task.Run`) raises `PropertyChanged` there; WPF tolerates it for simple properties, but an
> `ObservableCollection` changed off the UI thread throws. Earshot's view-models do the slow part in `Task.Run`
> and fill collections after the `await`, which resumes on the UI thread (see
> [Async/await and cancellation](async-await-and-cancellation.md)).

> ⚠️ **Watch out.** `PropertyChanged` with an **empty name** means "every property changed". `SettingsPage` raises
> it when `config.json` is reloaded so every binding on the page reads again.

## Where it appears in Earshot

| Class / file | What binding does there |
|---|---|
| [`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml) | Sidebar `SelectedItem` ↔ `MainViewModel.Selected`; page by `DataTemplate`; banners and toast by `Visibility` |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `SettingsPage.Set` raises the changed property; `Reloaded` raises `string.Empty` |
| [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs) | `[ObservableProperty]` fields refreshed every poll; queue collection |
| [`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml) | Search text with `UpdateSourceTrigger=PropertyChanged`; `RelativeSource AncestorType=ListBox` commands |
| [`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml) | Paths through sections (`Key.KeyText`, `Model.ApiModels`); `MultiDataTrigger` on two bound values |
| [`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs) | The exception: `PasswordBox.Password` cannot be bound, so the key is read in code |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Creates a binding in code (`SetBinding`) from the control's accessible name to the row's label |
| [`tests/Earshot.App.Tests/ViewsTests.cs`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) | Fails a test on any binding error |

Module pages: [App pages](../03-modules/app-pages.md), [App shell and services](../03-modules/app-shell-and-services.md),
and the fundamentals page [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md).

## 🧪 Try it

Windows PowerShell and `pwsh` both start in a single-threaded apartment, which WPF needs. This builds a tiny
window from XAML text, with no project and nothing of Earshot's touched:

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

What to notice:

- The second line follows the text box **as you type**: an `ElementName` binding reads `TextBox.Text`, a dependency
  property, which announces its own changes.
- The third line shows `Text.Length`: a path can go several levels deep.
- The fourth line comes from the `DataContext`, set once on the window and inherited by the `TextBlock`.
- Change the last binding to `{Binding Nmae}`, run again: no error, just an empty line. That silence is why
  Earshot's tests listen to the binding trace.

## Going deeper

- 📚 [Data binding overview (WPF)](https://learn.microsoft.com/dotnet/desktop/wpf/data/) — sources, modes, update
  triggers, converters.
- 📚 [How to: implement property change notification](https://learn.microsoft.com/dotnet/desktop/wpf/data/how-to-implement-property-change-notification)
- 📚 [CommunityToolkit.Mvvm: ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty)
  and [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [Data templating overview](https://learn.microsoft.com/dotnet/desktop/wpf/data/data-templating-overview)

## Self-check

1. A view-model property changes but the screen does not. Name two likely causes.
   <details><summary>Answer</summary>The property does not raise `PropertyChanged` (a plain auto-property instead of
   `[ObservableProperty]`, or a computed property nobody re-raises), or the binding's path is misspelt (WPF only
   writes a trace line). A third: the control's `DataContext` is not the object you think.</details>
2. Why does the Meetings search box use `UpdateSourceTrigger=PropertyChanged`?
   <details><summary>Answer</summary>`TextBox.Text` normally writes back only when the box loses focus. Search as
   you type needs each keystroke in `Query`; the view-model then debounces with a 300 ms delay.</details>
3. In a meeting card's template, how does a button reach `MeetingsViewModel.DescribeCommand`?
   <details><summary>Answer</summary>`RelativeSource AncestorType=ListBox` finds the list, whose `DataContext` is the
   page; the path `DataContext.DescribeCommand` reads the command, and `CommandParameter="{Binding}"` passes the
   card's own meeting.</details>
4. Why can the API key not be a bound property?
   <details><summary>Answer</summary>`PasswordBox.Password` is deliberately not a dependency property, so it cannot
   be a binding target; that keeps the secret out of bindable properties. Earshot reads it in the code-behind and
   sends it straight to the Credential Manager.</details>
5. What does `OnPropertyChanged(string.Empty)` do, and when does Earshot use it?
   <details><summary>Answer</summary>It tells every binding on that object to read again. `SettingsPage` and
   `AiSection` raise it when `config.json` was reloaded or an invalid edit was undone.</details>
6. Why is a typo in a binding path dangerous, and how do Earshot's tests catch it?
   <details><summary>Answer</summary>It does not throw; the control silently shows nothing. `ViewsTests` adds a
   `TraceListener` to `PresentationTraceSources.DataBindingSource` at `Error` level and asserts it received no
   lines after loading every page.</details>

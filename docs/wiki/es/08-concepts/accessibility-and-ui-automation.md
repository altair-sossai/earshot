# Accesibilidad y UI Automation

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** UI Automation es la interfaz de Windows a través de la cual los lectores de pantalla y otras
> herramientas de apoyo le preguntan a un programa "qué hay en pantalla, cómo se llama, qué hace y cómo lo pulso",
> y una app accesible es aquella cuyas respuestas son verdaderas y útiles.

## El problema que resuelve

Una persona ciega usa Windows con un **lector de pantalla** (Narrador, NVDA, JAWS): un software que dice en voz
alta lo que tiene el foco del teclado y permite a la persona moverse por una ventana con teclas. Una persona con
baja visión puede usar lupa y alto contraste; una persona que no puede usar un ratón se mueve con Tab y Enter.
Ninguna de estas herramientas puede mirar píxeles y adivinar que un pequeño icono de engranaje significa
"Configuración". Necesitan que el programa se *describa* a sí mismo.

Sin esa descripción, la página Inicio de Earshot se leería como "botón, botón, botón" (tres botones de icono sin
texto), la barra lateral como "Earshot.App.ViewModels.NavItem" seis veces, y los ajustes como una larga lista de
interruptores sin nombre: activado, desactivado, activado. Eso es exactamente lo que corrigió el commit `681388f`:
"La lista de páginas leía el tipo y los campos del elemento; los botones con un icono y texto, o solo con un icono,
no tenían nombre."

## Analogía

> 💡 **Analogía.** Piensa en un museo con audioguía. Los cuadros (los píxeles) son los mismos para todos, pero la
> audioguía necesita una **etiqueta** para cada uno: su título, una breve descripción y en qué sala está. UI
> Automation es el catálogo de la audioguía. Si un cuadro no tiene etiqueta, la guía solo puede decir "cuadro".

## Cómo funciona

### El árbol que ve un lector de pantalla

UI Automation expone cada ventana como un árbol de **elementos**. Cada elemento tiene, entre otras:

| Propiedad | Pregunta que responde | Ejemplo en Earshot |
|---|---|---|
| `ControlType` | ¿Qué tipo de cosa es? | Button, ComboBox, Group, ListItem |
| `Name` | ¿Cómo se llama? | "Pausar 1 h", "Idioma de las reuniones" |
| `HelpText` | ¿Qué hace? (se lee a petición, después del nombre) | "El idioma que se habla." |
| `ClassName` | ¿Qué clase lo implementa? | `SettingRow` |
| Patrones | ¿Qué puedo hacer con él? | Invoke (pulsar), Toggle, Selection, Value |

Un lector de pantalla dice algo como "Idioma de las reuniones, grupo" cuando el foco entra en una fila de ajuste, y
luego "Idioma de las reuniones, cuadro combinado, Português" en la lista desplegable.

### Quién responde por un control WPF: el automation peer

WPF construye el árbol a partir de **automation peers** (pares de automatización). Cada control crea uno en
`OnCreateAutomationPeer()`; un `Button` devuelve un `ButtonAutomationPeer` que informa el tipo de control Button,
admite Invoke y toma su nombre de:

1. `AutomationProperties.Name` si se definió en el control; si no,
2. el contenido del control, **si el contenido es texto**; si no,
3. nada.

La regla 2 es la razón por la que un botón de icono no tiene nombre: su contenido es un `PackIconMaterial`, no un
string. La solución de Earshot es definir el nombre de forma explícita, a partir del mismo texto traducido que el
tooltip o la etiqueta visible:

```xml
<Button ... Visibility="{Binding CanPause, Converter={StaticResource BoolToVisibility}}"
        AutomationProperties.Name="{l:T home.pause}">
```

### Los elementos de una lista se leen con `ToString()`

Cuando un `ListBox` o un `ComboBox` contiene objetos (no strings), el peer de cada elemento toma su nombre del
`ToString()` del elemento si nada más le da nombre. Los records de C# se imprimen como
`NavItem { Key = home, Title = Home, ... }`. Los records de Earshot que aparecen en listas lo sobrescriben:

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

Lo mismo se hace para `Choice<T>`, `AccentOption` ("lo que dice un lector de pantalla para el elemento"),
`ProviderChoice` y `MeetingItem` (título, detalle y resumen), desde `681388f` y `d58126a`.

### Un control propio: SettingRow y su peer personalizado

Los ajustes de Earshot son filas: una etiqueta, un botón "?" y un control. Visualmente la etiqueta está junto al
interruptor, pero nada le decía a un lector de pantalla que van juntos. El último commit, `f83b4a4`, hizo dos cosas
en [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs):

**1. La fila es un grupo con nombre.** Devuelve su propio peer:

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

Cada método `...Core` responde a una pregunta. Un valor explícito de `AutomationProperties` sigue teniendo
prioridad; si no lo hay, la etiqueta de la fila es el nombre y el texto de ayuda (el texto del "?") es la ayuda.

**2. Un control sin palabras toma el nombre de la fila.** Un interruptor o una lista desplegable no tienen texto
propio, así que cuando pasan a ser el contenido de la fila reciben un **binding** de su nombre accesible a la
etiqueta de la fila (un binding, para que un cambio de idioma también lo renombre). Un botón que ya dice lo que hace
("Cambiar…") conserva sus palabras:

```csharp
if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
    string.IsNullOrEmpty(AutomationProperties.GetName(control)))
{
    BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
}
```

### El botón "?"

[`HelpButton`](../03-modules/app-shell-and-services.md) se nombra a sí mismo "Ayuda: Idioma de las reuniones" y
pone la explicación en su texto de ayuda, para que quien usa un lector de pantalla pueda encontrar y oír la misma
ayuda que quien usa el ratón. Su tooltip se abre al hacer clic o con Enter (no solo al pasar el ratón por encima),
y se cierra con Esc.

### El foco del teclado tiene que ser visible

La accesibilidad no es solo cosa de lectores de pantalla. Quien usa el teclado tiene que *ver* dónde está el foco.
Los estilos de Earshot quitan el rectángulo de foco punteado del sistema (`FocusVisualStyle = {x:Null}`) porque
queda fuera de lugar en botones redondeados, así que cada estilo tiene que dibujar el foco por su cuenta. Commit
`6aefd0d`: "los botones de acento, de icono y de enlace muestran el foco del teclado (un anillo dentro del botón de
acento, un borde de acento o un subrayado en los demás)":

```xml
<Trigger Property="IsKeyboardFocused" Value="True">
    <Setter TargetName="Back" Property="BorderBrush" Value="{DynamicResource E.Accent}" />
</Trigger>
```

El contraste es la otra mitad visual: consulta [Contraste de color (WCAG)](color-contrast-wcag.md).

### Probarlo sin un lector de pantalla

UI Automation es solo una API, así que las pruebas pueden hacer las mismas preguntas que hace un lector de pantalla.
[`ViewsTests`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) carga cada página y comprueba:

| Helper | Regla |
|---|---|
| `AssertEveryButtonHasAName` | Todo botón visible (salvo partes de template y barras de desplazamiento) tiene un nombre de peer no vacío |
| `AssertEveryItemHasAName` | Ningún elemento de lista se lee vacío, como el nombre completo de su tipo ni como `TypeName { ... }` |
| `AssertEveryRowHasHelp` | Todo `SettingRow` tiene `Info`; su "?" es visible, lleva el nombre de la etiqueta, tiene la información como texto de ayuda y se abre con Invoke |
| `The_shared_styles_work` | El nombre y la ayuda del peer de una fila; un combo dentro toma el nombre de la fila; "Cambiar…" conserva el suyo; renombrar la fila (cambio de idioma) renombra el combo; cada estilo de botón tiene un trigger `IsKeyboardFocused` |

```csharp
var row = UIElementAutomationPeer.CreatePeerForElement(rows.Children[0]);
Assert.Equal("Meeting language", row.GetName());
Assert.Equal("The language spoken.", row.GetHelpText());
Assert.Equal("Meeting language", UIElementAutomationPeer.CreatePeerForElement(combo).GetName());
```

(Namespaces abreviados con respecto al archivo de prueba.)

## Dónde aparece en Earshot

| Clase / archivo | Qué hace por la accesibilidad |
|---|---|
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Peer de grupo con el nombre del ajuste; da nombre a su control sin palabras |
| [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs) | Nombre "Ayuda: <ajuste>", texto de ayuda, se abre con el teclado |
| [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | `NavItem.ToString()` → el título de la página |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `Choice<T>.ToString()` → la etiqueta |
| [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs) | `MeetingItem.ToString()` → título, detalle, resumen |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | `AccentOption.ToString()` → el nombre del color |
| `Views/*.xaml` | `AutomationProperties.Name` en botones de icono, cuadro de búsqueda, listas (`{l:T ...}` para que se traduzca) |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | Triggers `IsKeyboardFocused` en cada template de botón |
| [`ThemeService`](../03-modules/app-shell-and-services.md#themeservice) | Colores de acento ajustados a un contraste legible |

Páginas de módulos: [Shell y servicios de la app](../03-modules/app-shell-and-services.md), [Páginas de la aplicación](../03-modules/app-pages.md).

## 🧪 Pruébalo

**Con Narrador.** Pulsa `Ctrl+Win+Enter` para activar el Narrador de Windows (las mismas teclas lo desactivan).
Abre cualquier app y muévete con Tab: Narrador dice el nombre y luego el tipo. Si tienes Earshot instalado, abre su
ventana y recorre con Tab Configuración → Transcripción; cada fila se anuncia con el nombre de su ajuste. Narrador
solo lee; no cambia nada.

**Con un script.** Este PowerShell lista el árbol de automatización de una ventana del Bloc de notas, tal como lo ve
un lector de pantalla. Solo lee:

```powershell
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Start-Process notepad
Start-Sleep -Seconds 2
$A = [System.Windows.Automation.AutomationElement]
$byClass = New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty, 'Notepad')
$window = $A::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $byClass)
$window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
    ForEach-Object { '{0,-12} "{1}"' -f ($_.Current.ControlType.ProgrammaticName -replace '^ControlType\.'), $_.Current.Name } |
    Select-Object -First 40
```

Busca líneas como `Button ""`: un elemento al que un lector de pantalla no podría dar nombre. Para mirar la ventana
de Earshot en su lugar, sustituye la condición por `NameProperty` y `'Earshot'` mientras su ventana está abierta;
las filas de ajuste aparecen como `Group "Meeting language"` (o con el nombre en el idioma de la app).

Para una vista gráfica, la herramienta gratuita de Microsoft **Accessibility Insights for Windows** muestra el mismo
árbol con cada propiedad y señala los problemas habituales.

## Para profundizar

- 📚 [Información general de UI Automation](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-overview)
- 📚 [Procedimientos recomendados de accesibilidad](https://learn.microsoft.com/dotnet/framework/ui-automation/accessibility-best-practices)
- 📚 [UI Automation de un control personalizado de WPF](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-of-a-wpf-custom-control)
  — automation peers y sobrescrituras `...Core`.
- 📚 [Guía completa del Narrador](https://support.microsoft.com/windows/complete-guide-to-narrator-e4397a0d-ef4f-b386-d8ae-c172f109bdb1)
- 📚 [Accessibility Insights](https://accessibilityinsights.io/)
- 📚 [WCAG 2.2](https://www.w3.org/TR/WCAG22/) — criterios de conformidad 4.1.2 *Nombre, función, valor* y 2.4.7 *Foco visible*.

## Autoevaluación

1. ¿Por qué un botón que solo contiene un `PackIconMaterial` no tiene nombre accesible, y cómo lo corrige Earshot?
   <details><summary>Respuesta</summary>El peer del botón toma su nombre del contenido de texto; un icono no es
   texto. Earshot define `AutomationProperties.Name="{l:T ...}"` en esos botones, con un texto traducido.</details>
2. Antes de `681388f`, ¿qué decía un lector de pantalla para una entrada de la barra lateral, y por qué?
   <details><summary>Respuesta</summary>El `ToString()` por defecto del record, es decir, su tipo y sus campos
   (`NavItem { Key = home, ... }`). Los elementos sin otro nombre se leen con `ToString()`; ahora `NavItem` devuelve
   `Title`.</details>
3. ¿Qué devuelven las tres sobrescrituras `GetNameCore`, `GetHelpTextCore` y `GetAutomationControlTypeCore` de
   `SettingRowAutomationPeer` para una fila con la etiqueta "Meeting language"?
   <details><summary>Respuesta</summary>"Meeting language" (salvo que se haya definido un nombre explícito), el
   `Info` de la fila (o su `Description`) y `Group`.</details>
4. ¿Por qué `SettingRow` *enlaza* (binding) el nombre del control a `Label` en lugar de copiar el string una vez?
   <details><summary>Respuesta</summary>Para que el nombre siga a la etiqueta si esta cambia; la prueba renombra la
   fila a "Idioma da reunião" y comprueba que el nombre del combo box la sigue.</details>
5. ¿Por qué todo estilo de botón de `Styles.xaml` tiene que tener un trigger `IsKeyboardFocused`?
   <details><summary>Respuesta</summary>Los estilos desactivan el rectángulo de foco del sistema
   (`FocusVisualStyle` null), así que sin su propio trigger quien usa el teclado no podría ver qué botón tiene el
   foco. Una prueba comprueba los cinco estilos de botón.</details>
6. ¿Cómo puede una prueba comprobar la accesibilidad sin ejecutar un lector de pantalla?
   <details><summary>Respuesta</summary>Creando ella misma los automation peers
   (`UIElementAutomationPeer.CreatePeerForElement`) y pidiendo `GetName()`, `GetHelpText()` o un patrón como
   Invoke, exactamente lo que preguntaría un lector de pantalla a través de UI Automation.</details>

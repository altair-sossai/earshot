# Accessibility and UI Automation

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** UI Automation is the Windows interface through which screen readers and other assistive
> tools ask a program "what is on screen, what is it called, what does it do, and how do I press it", and an
> accessible app is one whose answers are true and useful.

## The problem it solves

A blind person uses Windows with a **screen reader** (Narrator, NVDA, JAWS): software that speaks what has
keyboard focus and lets the person move around a window with keys. A person with low vision may use magnification
and high contrast; a person who cannot use a mouse moves with Tab and Enter. None of these tools can look at
pixels and guess that a small gear icon means "Settings". They need the program to *describe* itself.

Without that description, Earshot's Home page would read as "button, button, button" (three icon buttons with
no text), the sidebar as "Earshot.App.ViewModels.NavItem" six times, and the settings as a long list of unnamed
switches: on, off, on. That is exactly what commit `681388f` fixed: "The page list read the item's type and
fields; buttons with an icon and text, or only an icon, had no name."

## Analogy

> 💡 **Analogy.** Think of a museum with an audio guide. The paintings (pixels) are the same for everyone, but the
> audio guide needs a **label** for each one: its title, a short description, and which room it is in. UI
> Automation is the audio guide's catalogue. If a painting has no label, the guide can only say "painting".

## How it works

### The tree a screen reader sees

UI Automation exposes each window as a tree of **elements**. Each element has, among others:

| Property | Question it answers | Earshot example |
|---|---|---|
| `ControlType` | What kind of thing is it? | Button, ComboBox, Group, ListItem |
| `Name` | What is it called? | "Pause 1 h", "Meeting language" |
| `HelpText` | What does it do? (read on request, after the name) | "The language spoken." |
| `ClassName` | Which class implements it? | `SettingRow` |
| Patterns | What can I do with it? | Invoke (press), Toggle, Selection, Value |

A screen reader says something like "Meeting language, group" when focus enters a setting row, then "Meeting
language, combo box, Português" on the drop-down.

### Who answers for a WPF control: the automation peer

WPF builds the tree from **automation peers**. Every control creates one in `OnCreateAutomationPeer()`; a `Button`
returns a `ButtonAutomationPeer` that reports control type Button, supports Invoke, and takes its name from:

1. `AutomationProperties.Name` if it was set on the control, else
2. the control's content, **if the content is text**, else
3. nothing.

Rule 2 is why an icon button is nameless: its content is a `PackIconMaterial`, not a string. Earshot's fix is to
set the name explicitly, from the same translated string as the tooltip or visible label:

```xml
<Button ... Visibility="{Binding CanPause, Converter={StaticResource BoolToVisibility}}"
        AutomationProperties.Name="{l:T home.pause}">
```

### Items of a list are spoken by `ToString()`

When a `ListBox` or `ComboBox` holds objects (not strings), each item's peer takes its name from the item's
`ToString()` if nothing else names it. C# records print as `NavItem { Key = home, Title = Home, ... }`. Earshot's
records that appear in lists override it:

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

The same is done for `Choice<T>`, `AccentOption` ("what a screen reader says for the item"), `ProviderChoice`, and
`MeetingItem` (title, detail and summary), from `681388f` and `d58126a`.

### A control of its own: SettingRow and its custom peer

Earshot's settings are rows: a label, a "?" button, and a control. Visually the label sits next to the switch,
but nothing told a screen reader that they belong together. The latest commit, `f83b4a4`, did two things in
[`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs):

**1. The row is a named group.** It returns its own peer:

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

Each `...Core` method answers one question. An explicit `AutomationProperties` value still wins; otherwise the
row's label is the name and the help text (the "?" text) is the help.

**2. A control without words takes the row's name.** A switch or a drop-down has no text of its own, so when it
becomes the row's content it gets a **binding** from its accessible name to the row's label (a binding, so a
language change renames it too). A button that already says what it does ("Change…") keeps its words:

```csharp
if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
    string.IsNullOrEmpty(AutomationProperties.GetName(control)))
{
    BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
}
```

### The "?" button

[`HelpButton`](../03-modules/app-shell-and-services.md) names itself "Help: Meeting language" and puts the
explanation in its help text, so a screen reader user can find and hear the same help as a mouse user. Its
tooltip opens on click or Enter (not only on hover), and closes with Esc.

### Keyboard focus must be visible

Accessibility is not only screen readers. A keyboard user must *see* where focus is. Earshot's styles remove the
system's dotted focus rectangle (`FocusVisualStyle = {x:Null}`) because it looks out of place on rounded
buttons, so each style must draw focus itself. Commit `6aefd0d`: "the accent, icon and link buttons show keyboard
focus (a ring inside the accent button, an accent border or underline on the others)":

```xml
<Trigger Property="IsKeyboardFocused" Value="True">
    <Setter TargetName="Back" Property="BorderBrush" Value="{DynamicResource E.Accent}" />
</Trigger>
```

Contrast is the other visual half: see [Color contrast (WCAG)](color-contrast-wcag.md).

### Testing it without a screen reader

UI Automation is just an API, so tests can ask the same questions a screen reader asks.
[`ViewsTests`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) loads every page and checks:

| Helper | Rule |
|---|---|
| `AssertEveryButtonHasAName` | Every visible button (except template parts and scroll bars) has a non-empty peer name |
| `AssertEveryItemHasAName` | No list item reads as empty, as its type's full name, or as `TypeName { ... }` |
| `AssertEveryRowHasHelp` | Every `SettingRow` has `Info`; its "?" is visible, named with the label, has the info as help text, and opens on Invoke |
| `The_shared_styles_work` | A row's peer name and help; a combo inside takes the row's name; "Change…" keeps its own; renaming the row (language change) renames the combo; each button style has an `IsKeyboardFocused` trigger |

```csharp
var row = UIElementAutomationPeer.CreatePeerForElement(rows.Children[0]);
Assert.Equal("Meeting language", row.GetName());
Assert.Equal("The language spoken.", row.GetHelpText());
Assert.Equal("Meeting language", UIElementAutomationPeer.CreatePeerForElement(combo).GetName());
```

(Namespaces shortened with respect to the test file.)

## Where it appears in Earshot

| Class / file | What it does for accessibility |
|---|---|
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Group peer named after the setting; names its wordless control |
| [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs) | "Help: <setting>" name, help text, opens with keyboard |
| [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | `NavItem.ToString()` → the page title |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `Choice<T>.ToString()` → the label |
| [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs) | `MeetingItem.ToString()` → title, detail, summary |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | `AccentOption.ToString()` → the color's name |
| `Views/*.xaml` | `AutomationProperties.Name` on icon buttons, search box, lists (`{l:T ...}` so it is translated) |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | `IsKeyboardFocused` triggers in each button template |
| [`ThemeService`](../03-modules/app-shell-and-services.md#themeservice) | Accent colors adjusted to readable contrast |

Module pages: [App shell and services](../03-modules/app-shell-and-services.md), [App pages](../03-modules/app-pages.md).

## 🧪 Try it

**With Narrator.** Press `Ctrl+Win+Enter` to turn Windows Narrator on (same keys to turn it off). Open any app and
move with Tab: Narrator says name, then type. If Earshot is installed, open its window and Tab through Settings →
Transcription; each row is announced by its setting's name. Narrator only reads; it changes nothing.

**With a script.** This PowerShell lists the automation tree of a Notepad window, the way a screen reader sees it.
It only reads:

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

Look for lines like `Button ""`: an element a screen reader could not name. To look at Earshot's window instead,
replace the condition with `NameProperty` and `'Earshot'` while its window is open; setting rows appear as
`Group "Meeting language"`.

For a graphical view, Microsoft's free **Accessibility Insights for Windows** shows the same tree with every
property and flags common problems.

## Going deeper

- 📚 [UI Automation overview](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-overview)
- 📚 [Accessibility best practices](https://learn.microsoft.com/dotnet/framework/ui-automation/accessibility-best-practices)
- 📚 [UI Automation of a WPF custom control](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-of-a-wpf-custom-control)
  — automation peers and `...Core` overrides.
- 📚 [Complete guide to Narrator](https://support.microsoft.com/windows/complete-guide-to-narrator-e4397a0d-ef4f-b386-d8ae-c172f109bdb1)
- 📚 [Accessibility Insights](https://accessibilityinsights.io/)
- 📚 [WCAG 2.2](https://www.w3.org/TR/WCAG22/) — success criteria 4.1.2 *Name, Role, Value* and 2.4.7 *Focus Visible*.

## Self-check

1. Why does a button containing only a `PackIconMaterial` have no accessible name, and how does Earshot fix it?
   <details><summary>Answer</summary>The button's peer takes its name from text content; an icon is not text.
   Earshot sets `AutomationProperties.Name="{l:T ...}"` on such buttons, using a translated string.</details>
2. Before `681388f`, what did a screen reader say for an entry of the sidebar, and why?
   <details><summary>Answer</summary>The record's default `ToString()`, i.e. its type and fields
   (`NavItem { Key = home, ... }`). Items without another name are read by `ToString()`; `NavItem` now returns
   `Title`.</details>
3. What do the three overrides `GetNameCore`, `GetHelpTextCore` and `GetAutomationControlTypeCore` of
   `SettingRowAutomationPeer` return for a row labelled "Meeting language"?
   <details><summary>Answer</summary>"Meeting language" (unless an explicit name was set), the row's `Info` (or
   `Description`), and `Group`.</details>
4. Why does `SettingRow` *bind* the control's name to `Label` instead of copying the string once?
   <details><summary>Answer</summary>So the name follows the label if it changes; the test renames the row to
   "Idioma da reunião" and checks the combo box's name follows.</details>
5. Why must every button style in `Styles.xaml` have an `IsKeyboardFocused` trigger?
   <details><summary>Answer</summary>The styles turn off the system focus rectangle (`FocusVisualStyle` null), so
   without their own trigger a keyboard user could not see which button has focus. A test checks the five button
   styles.</details>
6. How can a test check accessibility without running a screen reader?
   <details><summary>Answer</summary>By creating the automation peers itself
   (`UIElementAutomationPeer.CreatePeerForElement`) and asking for `GetName()`, `GetHelpText()` or a pattern like
   Invoke, exactly what a screen reader would ask through UI Automation.</details>

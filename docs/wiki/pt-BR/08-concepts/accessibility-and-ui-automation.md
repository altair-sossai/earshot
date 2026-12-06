# Acessibilidade e UI Automation

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** UI Automation é a interface do Windows pela qual leitores de tela e outras ferramentas
> assistivas perguntam a um programa "o que está na tela, como isso se chama, o que faz e como eu aciono", e um
> app acessível é aquele cujas respostas são verdadeiras e úteis.

## O problema que resolve

Uma pessoa cega usa o Windows com um **leitor de tela** (Narrador, NVDA, JAWS): um software que fala o que está
com o foco do teclado e permite à pessoa percorrer uma janela com teclas. Uma pessoa com baixa visão pode usar
lupa e alto contraste; uma pessoa que não consegue usar o mouse se move com Tab e Enter. Nenhuma dessas
ferramentas consegue olhar para pixels e adivinhar que um pequeno ícone de engrenagem significa "Configurações".
Elas precisam que o programa se *descreva*.

Sem essa descrição, a página Início do Earshot seria lida como "botão, botão, botão" (três botões de ícone sem
texto), a barra lateral como "Earshot.App.ViewModels.NavItem" seis vezes, e as configurações como uma longa lista
de chaves sem nome: ligado, desligado, ligado. Foi exatamente isso que o commit `681388f` corrigiu: "The page list
read the item's type and fields; buttons with an icon and text, or only an icon, had no name."

## Analogia

> 💡 **Analogia.** Pense em um museu com audioguia. As pinturas (os pixels) são as mesmas para todo mundo, mas o
> audioguia precisa de uma **etiqueta** para cada uma: o título, uma descrição curta e a sala onde ela está. UI
> Automation é o catálogo do audioguia. Se uma pintura não tem etiqueta, o guia só consegue dizer "pintura".

## Como funciona

### A árvore que um leitor de tela vê

UI Automation expõe cada janela como uma árvore de **elementos**. Cada elemento tem, entre outras:

| Propriedade | Pergunta que responde | Exemplo no Earshot |
|---|---|---|
| `ControlType` | Que tipo de coisa é? | Button, ComboBox, Group, ListItem |
| `Name` | Como se chama? | "Pausar 1 h", "Idioma das reuniões" |
| `HelpText` | O que faz? (lido sob demanda, depois do nome) | "O idioma falado nas suas reuniões." |
| `ClassName` | Qual classe o implementa? | `SettingRow` |
| Padrões (patterns) | O que posso fazer com ele? | Invoke (acionar), Toggle, Selection, Value |

Um leitor de tela diz algo como "Idioma das reuniões, grupo" quando o foco entra em uma linha de configuração, e
depois "Idioma das reuniões, caixa de combinação, Português" na lista suspensa.

### Quem responde por um controle WPF: o automation peer

O WPF monta a árvore a partir de **automation peers**. Todo controle cria um em `OnCreateAutomationPeer()`; um
`Button` devolve um `ButtonAutomationPeer` que informa o tipo de controle Button, suporta Invoke e tira seu nome de:

1. `AutomationProperties.Name`, se foi definido no controle; senão
2. o conteúdo do controle, **se o conteúdo for texto**; senão
3. nada.

A regra 2 é o motivo de um botão de ícone não ter nome: o conteúdo dele é um `PackIconMaterial`, não uma string. A
correção do Earshot é definir o nome explicitamente, a partir da mesma string traduzida da dica (tooltip) ou do
rótulo visível:

```xml
<Button ... Visibility="{Binding CanPause, Converter={StaticResource BoolToVisibility}}"
        AutomationProperties.Name="{l:T home.pause}">
```

### Os itens de uma lista são falados por `ToString()`

Quando um `ListBox` ou `ComboBox` contém objetos (e não strings), o peer de cada item tira o nome do `ToString()`
do item se nada mais lhe der um nome. Records do C# são impressos como `NavItem { Key = home, Title = Home, ... }`.
Os records do Earshot que aparecem em listas sobrescrevem esse método:

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

O mesmo é feito para `Choice<T>`, `AccentOption` ("o que um leitor de tela diz para o item"), `ProviderChoice` e
`MeetingItem` (título, detalhe e resumo), a partir de `681388f` e `d58126a`.

### Um controle próprio: SettingRow e seu peer personalizado

As configurações do Earshot são linhas: um rótulo, um botão "?" e um controle. Visualmente o rótulo fica ao lado
da chave, mas nada dizia a um leitor de tela que eles andam juntos. O commit mais recente, `f83b4a4`, fez duas
coisas em [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs):

**1. A linha é um grupo com nome.** Ela devolve o seu próprio peer:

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

Cada método `...Core` responde a uma pergunta. Um valor explícito de `AutomationProperties` continua tendo
prioridade; caso contrário, o rótulo da linha é o nome e o texto de ajuda (o texto do "?") é a ajuda.

**2. Um controle sem palavras recebe o nome da linha.** Uma chave ou uma lista suspensa não tem texto próprio,
então, quando vira o conteúdo da linha, ganha um **binding** do seu nome acessível para o rótulo da linha (um
binding, para que uma troca de idioma também o renomeie). Um botão que já diz o que faz ("Alterar…") mantém as
próprias palavras:

```csharp
if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
    string.IsNullOrEmpty(AutomationProperties.GetName(control)))
{
    BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
}
```

### O botão "?"

[`HelpButton`](../03-modules/app-shell-and-services.md) se nomeia "Ajuda: Idioma das reuniões" e coloca a
explicação no seu texto de ajuda, para que quem usa leitor de tela encontre e ouça a mesma ajuda que quem usa
mouse. A dica dele abre com clique ou Enter (não só ao passar o mouse) e fecha com Esc.

### O foco do teclado precisa ser visível

Acessibilidade não é só leitor de tela. Quem usa o teclado precisa *ver* onde está o foco. Os estilos do Earshot
removem o retângulo pontilhado de foco do sistema (`FocusVisualStyle = {x:Null}`) porque ele fica deslocado em
botões arredondados, então cada estilo precisa desenhar o foco por conta própria. Commit `6aefd0d`: "the accent,
icon and link buttons show keyboard focus (a ring inside the accent button, an accent border or underline on the
others)" (os botões de destaque, de ícone e de link mostram o foco do teclado: um anel dentro do botão de
destaque, uma borda na cor de destaque ou um sublinhado nos outros):

```xml
<Trigger Property="IsKeyboardFocused" Value="True">
    <Setter TargetName="Back" Property="BorderBrush" Value="{DynamicResource E.Accent}" />
</Trigger>
```

O contraste é a outra metade visual: veja [Contraste de cores (WCAG)](color-contrast-wcag.md).

### Testando sem um leitor de tela

UI Automation é só uma API, então os testes podem fazer as mesmas perguntas que um leitor de tela faz.
[`ViewsTests`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) carrega todas as páginas e verifica:

| Helper | Regra |
|---|---|
| `AssertEveryButtonHasAName` | Todo botão visível (exceto partes de template e barras de rolagem) tem um nome de peer não vazio |
| `AssertEveryItemHasAName` | Nenhum item de lista é lido como vazio, como o nome completo do seu tipo ou como `TypeName { ... }` |
| `AssertEveryRowHasHelp` | Toda `SettingRow` tem `Info`; o "?" dela está visível, tem como nome o rótulo, tem a informação como texto de ajuda e abre com Invoke |
| `The_shared_styles_work` | Nome e ajuda do peer de uma linha; uma combo dentro dela recebe o nome da linha; "Alterar…" mantém o próprio nome; renomear a linha (troca de idioma) renomeia a combo; cada estilo de botão tem um trigger `IsKeyboardFocused` |

```csharp
var row = UIElementAutomationPeer.CreatePeerForElement(rows.Children[0]);
Assert.Equal("Meeting language", row.GetName());
Assert.Equal("The language spoken.", row.GetHelpText());
Assert.Equal("Meeting language", UIElementAutomationPeer.CreatePeerForElement(combo).GetName());
```

(Namespaces encurtados em relação ao arquivo de teste.)

## Onde aparece no Earshot

| Classe / arquivo | O que faz pela acessibilidade |
|---|---|
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Peer de grupo com o nome da configuração; dá nome ao seu controle sem palavras |
| [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs) | Nome "Ajuda: <configuração>", texto de ajuda, abre pelo teclado |
| [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | `NavItem.ToString()` → o título da página |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `Choice<T>.ToString()` → o rótulo |
| [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs) | `MeetingItem.ToString()` → título, detalhe, resumo |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | `AccentOption.ToString()` → o nome da cor |
| `Views/*.xaml` | `AutomationProperties.Name` em botões de ícone, caixa de pesquisa, listas (`{l:T ...}` para ser traduzido) |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | Triggers `IsKeyboardFocused` em cada template de botão |
| [`ThemeService`](../03-modules/app-shell-and-services.md#themeservice) | Cores de destaque ajustadas para um contraste legível |

Páginas de módulo: [Shell e serviços do app](../03-modules/app-shell-and-services.md), [Páginas do app](../03-modules/app-pages.md).

## 🧪 Experimente

**Com o Narrador.** Pressione `Ctrl+Win+Enter` para ligar o Narrador do Windows (as mesmas teclas desligam).
Abra qualquer app e navegue com Tab: o Narrador diz o nome e depois o tipo. Se o Earshot estiver instalado, abra a
janela dele e percorra com Tab Configurações → Transcrição; cada linha é anunciada pelo nome da sua configuração.
O Narrador só lê; não altera nada.

**Com um script.** Este PowerShell lista a árvore de automação de uma janela do Bloco de Notas, do jeito que um
leitor de tela a vê. Ele só lê:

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

Procure linhas como `Button ""`: um elemento que um leitor de tela não conseguiria nomear. Para olhar a janela do
Earshot em vez disso, troque a condição por `NameProperty` e `'Earshot'` enquanto a janela dele estiver aberta; as
linhas de configuração aparecem como `Group "Idioma das reuniões"` (no idioma em que o app estiver).

Para uma visão gráfica, o **Accessibility Insights for Windows**, gratuito, da Microsoft, mostra a mesma árvore
com todas as propriedades e aponta problemas comuns.

## Para ir mais fundo

- 📚 [Visão geral de UI Automation](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-overview)
- 📚 [Boas práticas de acessibilidade](https://learn.microsoft.com/dotnet/framework/ui-automation/accessibility-best-practices)
- 📚 [UI Automation de um controle personalizado WPF](https://learn.microsoft.com/dotnet/framework/ui-automation/ui-automation-of-a-wpf-custom-control)
  — automation peers e sobrescritas `...Core`.
- 📚 [Guia completo do Narrador](https://support.microsoft.com/windows/complete-guide-to-narrator-e4397a0d-ef4f-b386-d8ae-c172f109bdb1)
- 📚 [Accessibility Insights](https://accessibilityinsights.io/)
- 📚 [WCAG 2.2](https://www.w3.org/TR/WCAG22/) — critérios de sucesso 4.1.2 *Name, Role, Value* (nome, função,
  valor) e 2.4.7 *Focus Visible* (foco visível).

## Autoavaliação

1. Por que um botão que contém só um `PackIconMaterial` não tem nome acessível, e como o Earshot corrige isso?
   <details><summary>Resposta</summary>O peer do botão tira o nome do conteúdo de texto; um ícone não é texto.
   O Earshot define `AutomationProperties.Name="{l:T ...}"` nesses botões, usando uma string traduzida.</details>
2. Antes do `681388f`, o que um leitor de tela dizia para uma entrada da barra lateral, e por quê?
   <details><summary>Resposta</summary>O `ToString()` padrão do record, ou seja, o tipo e os campos dele
   (`NavItem { Key = home, ... }`). Itens sem outro nome são lidos por `ToString()`; `NavItem` agora devolve
   `Title`.</details>
3. O que as três sobrescritas `GetNameCore`, `GetHelpTextCore` e `GetAutomationControlTypeCore` de
   `SettingRowAutomationPeer` devolvem para uma linha com o rótulo "Meeting language"?
   <details><summary>Resposta</summary>"Meeting language" (a menos que um nome explícito tenha sido definido), o
   `Info` da linha (ou `Description`) e `Group`.</details>
4. Por que `SettingRow` faz *binding* do nome do controle com `Label` em vez de copiar a string uma vez?
   <details><summary>Resposta</summary>Para que o nome acompanhe o rótulo se ele mudar; o teste renomeia a linha
   para "Idioma da reunião" e verifica que o nome da caixa de combinação acompanha.</details>
5. Por que todo estilo de botão em `Styles.xaml` precisa ter um trigger `IsKeyboardFocused`?
   <details><summary>Resposta</summary>Os estilos desligam o retângulo de foco do sistema (`FocusVisualStyle`
   nulo), então, sem um trigger próprio, quem usa o teclado não conseguiria ver qual botão tem o foco. Um teste
   verifica os cinco estilos de botão.</details>
6. Como um teste pode verificar a acessibilidade sem rodar um leitor de tela?
   <details><summary>Resposta</summary>Criando ele mesmo os automation peers
   (`UIElementAutomationPeer.CreatePeerForElement`) e pedindo `GetName()`, `GetHelpText()` ou um padrão como
   Invoke, exatamente o que um leitor de tela pediria por meio do UI Automation.</details>

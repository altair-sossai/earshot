# Data binding

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** data binding (vinculação de dados) é uma ligação declarada entre uma propriedade na tela (o
> estado de uma caixa de seleção, o texto de uma caixa de texto) e uma propriedade de um objeto comum, que o
> framework de interface mantém sincronizadas em uma ou nas duas direções, para que o código nunca precise copiar
> valores para os controles à mão.

## O problema que resolve

Imagine a página *Gravação* sem binding. Quando a página abre, o código precisa ler o `config.json` e definir
`toggle.IsOn = options.Audio.CaptureSystemAudio`. Quando o usuário vira a chave, um handler de evento precisa ler
`toggle.IsOn` de volta e salvá-lo. Quando o `config.json` muda no disco (o usuário rodou `earshot config set` num
terminal), o código precisa achar a chave de novo e atualizá-la. Multiplique isso por umas 60 configurações, uma
linha de status que muda duas vezes por segundo e listas que crescem e encolhem: o código vira basicamente "copie
este valor para aquele controle" e "copie aquele controle de volta", e cada cópia é um lugar onde se pode esquecer
alguma coisa.

O binding substitui todas essas cópias por uma declaração por controle:

```xml
<mah:ToggleSwitch IsOn="{Binding CaptureSystemAudio}" />
```

O código passa então a lidar só com *dados* (uma propriedade do view-model), nunca com *controles*. É isso também
que torna as páginas testáveis sem uma tela: um teste define `page.CaptureSystemAudio = false` e confere o
`config.json`.

## Analogia

> 💡 **Analogia.** Um binding é como uma célula vinculada numa planilha. A célula B1 contém `=A1`: você nunca copia
> A1 para B1, a planilha faz isso sempre que A1 muda. Um binding de duas vias é uma célula vinculada em que você
> também pode digitar, e o que você digita volta para A1. A planilha só sabe que A1 mudou porque é dona das
> células; o WPF é dono dos controles, mas não dos seus objetos, então o seu objeto precisa **anunciar** as suas
> mudanças (`INotifyPropertyChanged`).

## Como funciona

### As quatro partes de um binding

| Parte | Em `IsOn="{Binding CaptureSystemAudio}"` |
|---|---|
| **Target** (destino) — uma dependency property de um controle | `ToggleSwitch.IsOn` |
| **Source** (origem) — um objeto | O `DataContext` do controle: o `RecordingViewModel` |
| **Path** (caminho) — qual propriedade da origem | `CaptureSystemAudio` |
| **Mode** (modo) — em que direção os valores fluem | Duas vias aqui (a propriedade de destino é declarada como de duas vias por padrão) |

O **`DataContext`** é herdado para baixo na árvore de elementos: defina-o uma vez numa janela ou num `UserControl`,
e todo binding lá dentro o usa, a menos que se diga outra coisa. No Earshot, o `DataContext` da `MainWindow` é o
`MainViewModel`, e a área da página é

```xml
<ContentControl Content="{Binding Selected.Page}" />
```

Quando um `ContentControl` mostra um objeto não visual (um `HomeViewModel`), o WPF procura um `DataTemplate` para
esse tipo e torna o objeto o `DataContext` do conteúdo do template. A `MainWindow.xaml` declara um por página:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}">
    <v:HomeView />
</DataTemplate>
```

Então, dentro de `HomeView.xaml`, `{Binding StateTitle}` significa `HomeViewModel.StateTitle`. Nenhuma view cria o
seu view-model, e nenhum view-model conhece a sua view.

### Como uma mudança viaja, passo a passo

Pegue o título da página Início enquanto o Earshot grava uma reunião (os valores são textos reais do app, o horário
é *ilustrativo*):

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer (600 ms)
    participant VM as HomeViewModel
    participant B as Binding
    participant TB as TextBlock.Text
    Timer->>VM: Refresh()
    VM->>VM: StateTitle = "Gravando · ms-teams"
    VM-->>B: PropertyChanged("StateTitle")
    B->>VM: lê StateTitle
    B->>TB: "Gravando · ms-teams"
```

1. O view-model define uma propriedade. Com o CommunityToolkit.Mvvm, `[ObservableProperty] private string
   _stateTitle` gera uma propriedade `StateTitle` cujo setter dispara `PropertyChanged("StateTitle")` **só quando o
   valor mudou**.
2. O binding está inscrito no `PropertyChanged` da sua origem. Ele vê o nome do seu caminho, lê o novo valor e o
   escreve no destino.
3. O controle se redesenha.

A direção oposta (duas vias):

1. O usuário vira a chave; `IsOn` muda.
2. O binding escreve o valor na origem: o setter de `RecordingViewModel.CaptureSystemAudio` roda.
3. O setter salva (`Set(o => o.Audio.CaptureSystemAudio = value)` → `config.json`) e dispara `PropertyChanged`.

Quando uma caixa de texto escreve de volta? `TextBox.Text` usa por padrão `UpdateSourceTrigger=LostFocus` (ao sair
da caixa). A pesquisa de Reuniões usa `UpdateSourceTrigger=PropertyChanged` para que cada tecla chegue a `Query` e a
pesquisa enquanto você digita possa começar; a caixa "Outro modelo" da página Resumos com IA mantém o `LostFocus` e
envia o valor ela mesma no Enter (`GetBindingExpression(...).UpdateSource()` em `AiView.xaml.cs`).

### Coleções

Um controle de lista (`ItemsControl`, `ListBox`) faz binding do `ItemsSource` com uma coleção. Se a coleção
implementa `INotifyCollectionChanged`, como a `ObservableCollection<T>`, adicionar ou remover um item adiciona ou
remove uma linha na tela. A fila do Earshot na página Início é uma `ObservableCollection<QueueItem>`; `UpdateQueue`
monta a nova lista e não faz nada quando ela é igual à antiga (`SequenceEqual` sobre records compara por valor),
para que a lista não pisque a cada 600 ms.

### Conversores

Um binding pode passar o valor por um `IValueConverter`. As views do Earshot fazem binding principalmente de um
`bool` com `Visibility`:

```xml
Visibility="{Binding Key.HasKey, Converter={StaticResource InverseBoolToVisibility}}"
```

`BoolToVisibility` é o `BooleanToVisibilityConverter` do WPF; `InverseBoolToVisibility` e `Not` são do próprio
Earshot ([Controles](../03-modules/app-shell-and-services.md#inversebooltovisibilityconverter-e-notconverter)).

### Alcançando algo fora do DataContext atual

Dentro de um template de item, o `DataContext` é o item (um `MeetingItem`), mas o comando de "escrever detalhes"
fica na página. O binding sobe a árvore até o `ListBox` e pega o `DataContext` *dele*:

```xml
Command="{Binding DataContext.DescribeCommand, RelativeSource={RelativeSource AncestorType=ListBox}}"
CommandParameter="{Binding}"
```

`{Binding}` sem caminho significa "o próprio `DataContext`" — aqui, a reunião.

### Comandos também são bindings

O `Command` de um botão faz binding com uma propriedade `ICommand` do view-model. `[RelayCommand] private void
Pause()` gera `PauseCommand`. Um método `async Task` vira um `AsyncRelayCommand`, que se declara não executável
enquanto roda, então o botão fica acinzentado e um clique duplo não inicia o trabalho duas vezes.

### Quando um binding está errado

Um caminho escrito errado não lança exceção. O WPF escreve uma linha num trace (`System.Windows.Data Error: 40 :
BindingExpression path error: 'Titel' property not found ...`) e o controle simplesmente não mostra nada. É por isso
que os testes de view do Earshot escutam esse trace e falham se algo foi escrito nele (a partir de `c2bfd9b`):

```csharp
var bindingErrors = new BindingErrors();
System.Diagnostics.PresentationTraceSources.Refresh();
System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
// ... load every page ...
Assert.Empty(bindingErrors.Lines);
```

> ⚠️ **Atenção.** Os bindings leem e escrevem na **thread de UI**. Uma propriedade de view-model alterada a partir
> de uma thread do pool (`Task.Run`) dispara o `PropertyChanged` ali; o WPF tolera isso para propriedades simples,
> mas uma `ObservableCollection` alterada fora da thread de UI lança exceção. Os view-models do Earshot fazem a
> parte lenta em `Task.Run` e preenchem as coleções depois do `await`, que retoma na thread de UI (veja
> [Async/await e cancelamento](async-await-and-cancellation.md)).

> ⚠️ **Atenção.** `PropertyChanged` com um **nome vazio** significa "todas as propriedades mudaram". `SettingsPage`
> o dispara quando o `config.json` é recarregado, para que todos os bindings da página leiam de novo.

## Onde aparece no Earshot

| Classe / arquivo | O que o binding faz ali |
|---|---|
| [`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml) | `SelectedItem` da barra lateral ↔ `MainViewModel.Selected`; página por `DataTemplate`; faixas de aviso e notificação (toast) por `Visibility` |
| [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs) | `SettingsPage.Set` dispara a propriedade alterada; `Reloaded` dispara `string.Empty` |
| [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs) | Campos `[ObservableProperty]` atualizados a cada verificação periódica; coleção da fila |
| [`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml) | Texto da pesquisa com `UpdateSourceTrigger=PropertyChanged`; comandos com `RelativeSource AncestorType=ListBox` |
| [`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml) | Caminhos através de seções (`Key.KeyText`, `Model.ApiModels`); `MultiDataTrigger` sobre dois valores com binding |
| [`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs) | A exceção: `PasswordBox.Password` não pode ter binding, então a chave é lida no código |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | Cria um binding no código (`SetBinding`) do nome acessível do controle para o rótulo da linha |
| [`tests/Earshot.App.Tests/ViewsTests.cs`](../../../../tests/Earshot.App.Tests/ViewsTests.cs) | Faz um teste falhar em qualquer erro de binding |

Páginas de módulo: [Páginas do app](../03-modules/app-pages.md), [Shell e serviços do app](../03-modules/app-shell-and-services.md),
e a página de fundamentos [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md).

## 🧪 Experimente

O Windows PowerShell e o `pwsh` iniciam num single-threaded apartment (STA), que é do que o WPF precisa. Isto monta
uma janelinha a partir de texto XAML, sem projeto nenhum e sem tocar em nada do Earshot:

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

O que observar:

- A segunda linha acompanha a caixa de texto **enquanto você digita**: um binding com `ElementName` lê
  `TextBox.Text`, uma dependency property, que anuncia as próprias mudanças.
- A terceira linha mostra `Text.Length`: um caminho pode descer vários níveis.
- A quarta linha vem do `DataContext`, definido uma vez na janela e herdado pelo `TextBlock`.
- Troque o último binding por `{Binding Nmae}` e rode de novo: nenhum erro, só uma linha vazia. Esse silêncio é o
  motivo de os testes do Earshot escutarem o trace de binding.

## Para ir mais fundo

- 📚 [Visão geral de data binding (WPF)](https://learn.microsoft.com/dotnet/desktop/wpf/data/) — origens, modos,
  gatilhos de atualização, conversores.
- 📚 [Como implementar a notificação de alteração de propriedade](https://learn.microsoft.com/dotnet/desktop/wpf/data/how-to-implement-property-change-notification)
- 📚 [CommunityToolkit.Mvvm: ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty)
  e [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [Visão geral de data templates](https://learn.microsoft.com/dotnet/desktop/wpf/data/data-templating-overview)

## Autoavaliação

1. Uma propriedade do view-model muda, mas a tela não. Cite duas causas prováveis.
   <details><summary>Resposta</summary>A propriedade não dispara `PropertyChanged` (uma auto-propriedade comum em
   vez de `[ObservableProperty]`, ou uma propriedade calculada que ninguém dispara de novo), ou o caminho do
   binding está escrito errado (o WPF só escreve uma linha de trace). Uma terceira: o `DataContext` do controle não é
   o objeto que você imagina.</details>
2. Por que a caixa de pesquisa de Reuniões usa `UpdateSourceTrigger=PropertyChanged`?
   <details><summary>Resposta</summary>`TextBox.Text` normalmente só escreve de volta quando a caixa perde o foco. A
   pesquisa enquanto se digita precisa de cada tecla em `Query`; o view-model então aplica um debounce com um atraso
   de 300 ms.</details>
3. No template do cartão de uma reunião, como um botão alcança `MeetingsViewModel.DescribeCommand`?
   <details><summary>Resposta</summary>`RelativeSource AncestorType=ListBox` encontra a lista, cujo `DataContext` é
   a página; o caminho `DataContext.DescribeCommand` lê o comando, e `CommandParameter="{Binding}"` passa a própria
   reunião do cartão.</details>
4. Por que a chave de API não pode ser uma propriedade com binding?
   <details><summary>Resposta</summary>`PasswordBox.Password` propositalmente não é uma dependency property, então
   não pode ser destino de um binding; isso mantém o segredo fora de propriedades vinculáveis. O Earshot a lê no
   code-behind e a envia direto para o Gerenciador de Credenciais.</details>
5. O que `OnPropertyChanged(string.Empty)` faz, e quando o Earshot o usa?
   <details><summary>Resposta</summary>Diz a todos os bindings daquele objeto para lerem de novo. `SettingsPage` e
   `AiSection` o disparam quando o `config.json` foi recarregado ou uma edição inválida foi desfeita.</details>
6. Por que um erro de digitação num caminho de binding é perigoso, e como os testes do Earshot o pegam?
   <details><summary>Resposta</summary>Ele não lança exceção; o controle simplesmente não mostra nada, em silêncio.
   `ViewsTests` adiciona um `TraceListener` a `PresentationTraceSources.DataBindingSource` no nível `Error` e
   afirma que ele não recebeu nenhuma linha depois de carregar todas as páginas.</details>

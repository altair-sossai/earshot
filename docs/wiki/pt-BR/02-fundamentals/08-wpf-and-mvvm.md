# WPF e MVVM

[← Concorrência e processos](07-concurrency-and-processes.md) · [Início](../README.md) · Próximo: [Apps de console com Spectre →](09-console-apps-with-spectre.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

O Earshot tem dois programas. O `earshot.exe` é um programa de console (veja [Apps de console com
Spectre](09-console-apps-with-spectre.md)). O `earshot-app.exe` é uma **janela de desktop** feita com **WPF**, o
padrão **MVVM**, a biblioteca **CommunityToolkit.Mvvm** e o visual do **MahApps.Metro**. Esta página ensina essas
quatro coisas do zero e depois mostra exatamente onde cada uma aparece em `src/Earshot.App`.

> 📖 **Do zero:** [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md),
> [Data binding](../08-concepts/data-binding.md), [Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md).

As duas páginas de módulo que documentam o app classe por classe são
[Shell e serviços do app](../03-modules/app-shell-and-services.md) e [Páginas do app](../03-modules/app-pages.md).
A visão do usuário de cada página está no [guia do usuário](../../../manual.pt-BR.md).

---

## Parte 1 — WPF do zero

### O que é o WPF

O **WPF** (Windows Presentation Foundation) é a biblioteca .NET da Microsoft para janelas de desktop. Ele chegou em
2006 e ainda faz parte do .NET no Windows. As ideias principais dele:

- **Modo retido (retained mode).** Você não pinta pixels num método `OnPaint`. Você monta uma **árvore de objetos**
  (`Window` → `Grid` → `Button` → `TextBlock`...). O WPF guarda essa árvore e a desenha com DirectX sempre que algo
  muda.
- **Vetorial e independente de resolução.** Os tamanhos são em *pixels independentes de dispositivo* (1/96 de
  polegada). Numa tela a 150 %, uma barra lateral com `Width="200"` tem 300 pixels físicos de largura. O manifesto do
  app pede ao Windows reconhecimento de DPI por monitor (veja
  [Por dentro: o manifesto e o DPI](#por-dentro-o-manifesto-e-o-dpi)).
- **Marcação mais código.** O visual é escrito em **XAML** (um dialeto de XML); o comportamento é C#.
- **Data binding.** Os controles podem mostrar e editar propriedades de objetos C# comuns sem código que copie valores
  de um lado para o outro. É isso que torna o MVVM possível.
- **Estilos e templates.** O visual de um controle não é fixo: um `Button` é só comportamento (clique, foco, comando)
  mais um **template** substituível que diz o que desenhar.

Um projeto vira um projeto WPF com uma linha no seu `.csproj`. Do
[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj):

```xml
<OutputType>WinExe</OutputType>
<UseWPF>true</UseWPF>
<RootNamespace>Earshot.App</RootNamespace>
<AssemblyName>earshot-app</AssemblyName>
```

`WinExe` quer dizer "um programa do Windows sem console". `UseWPF` acrescenta os assemblies do WPF e liga o compilador
de XAML. `AssemblyName` define o nome do arquivo (`earshot-app.exe`) e, como veremos, o nome usado nas URIs
`pack://`.

### XAML: marcação que vira objetos

XAML é um jeito de escrever "crie estes objetos e defina estas propriedades" em XML. Esta linha do
[`MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml):

```xml
<TextBlock Text="Earshot" FontSize="24" FontWeight="Bold" Margin="10,0,0,2" VerticalAlignment="Center"
           Foreground="{DynamicResource E.Accent}" />
```

quer dizer, em C#:

```csharp
var block = new TextBlock { Text = "Earshot", FontSize = 24, FontWeight = FontWeights.Bold,
                            Margin = new Thickness(10, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center };
block.SetResourceReference(TextBlock.ForegroundProperty, "E.Accent"); // what {DynamicResource} does
```

As peças de XAML que você encontra no Earshot:

| Recurso do XAML | Exemplo no Earshot | O que faz |
|---|---|---|
| **Namespaces** | `xmlns:mah="http://metro.mahapps.com/winfx/xaml/controls"`, `xmlns:c="clr-namespace:Earshot.App.Controls"` | Mapeiam um prefixo XML para namespaces .NET. `c:SettingRow` é a classe `Earshot.App.Controls.SettingRow`. |
| **`x:Class`** | `<mah:MetroWindow x:Class="Earshot.App.Views.MainWindow" ...>` | O XAML e o arquivo `.xaml.cs` são as duas metades de uma mesma `partial class`. |
| **`InitializeComponent()`** | `public MainWindow() => InitializeComponent();` | Método gerado que carrega o XAML compilado e monta a árvore. |
| **`x:Name`** | `<PasswordBox x:Name="KeyBox" .../>` no `AiView.xaml` | Cria um campo `KeyBox` no code-behind. |
| **Conteúdo** | `<Button><c:IconLabel .../></Button>` | O elemento filho vira a propriedade `Content`. |
| **Elementos de propriedade** | `<Grid.ColumnDefinitions>`, `<Border.Style>` | Definem uma propriedade cujo valor é um objeto complexo demais para um atributo. |
| **Attached properties** | `Grid.Column="1"`, `DockPanel.Dock="Right"`, `AutomationProperties.Name="..."` | Uma propriedade definida por uma classe (Grid) guardada em outro objeto (um filho). |
| **Markup extensions** | `{Binding ...}`, `{StaticResource ...}`, `{DynamicResource ...}`, `{x:Static ...}`, `{x:Null}`, `{l:T key}` | Código que roda enquanto o XAML carrega e devolve o valor a definir. |

> 💡 **Analogia.** O XAML é como uma ficha de receita, e o `InitializeComponent()` é o cozinheiro. A ficha diz "um
> grid com duas colunas, uma lista à esquerda"; o cozinheiro monta. Onde a analogia para de funcionar: uma receita é
> seguida uma vez, mas os bindings e os recursos dinâmicos mantêm o prato "vivo" depois de servido.

**O XAML é compilado.** Na hora do build, o compilador de XAML transforma cada arquivo `.xaml` em **BAML** (uma forma
binária) embutido no assembly, e gera o `InitializeComponent` e os campos de `x:Name`. Em tempo de execução, o WPF lê o
BAML. É por isso que um erro de digitação no nome de uma propriedade é erro de build, mas um erro de digitação num
*caminho de binding* (uma string) é só uma mensagem de trace silenciosa em tempo de execução — os testes de view do
Earshot transformam essas mensagens em falhas (veja [Páginas do app → Testes](../03-modules/app-pages.md#testes)).

**Markup extensions customizadas.** O Earshot escreve a sua própria: `{l:T home.title}` devolve o texto traduzido de
uma chave. Do [`Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs):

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

O XAML tira o sufixo `Extension`, então `TExtension` é escrito `{l:T ...}`. O `ProvideValue` roda **uma vez**, quando
o elemento é criado. Esse único fato explica por que mudar o idioma da interface reabre a janela inteira (veja
[Localização e culturas](../08-concepts/localization-and-cultures.md)).

### A árvore lógica e a árvore visual

Quando o XAML é carregado, você obtém uma **árvore lógica**: os elementos que você escreveu. Um `Button` com um
`IconLabel` dentro tem dois nós lógicos. Mas um `Button` se desenha através do seu **template**, que acrescenta mais
objetos: um `Border`, um `ContentPresenter` e, dentro do próprio template do `IconLabel`, um `StackPanel`, um
`PackIconMaterial` e um `TextBlock`. Todos eles juntos formam a **árvore visual** — o que é realmente renderizado.

```mermaid
flowchart TB
    subgraph Logical["Árvore lógica (o que você escreveu)"]
        B1[Button] --> L1[IconLabel]
    end
    subgraph Visual["Árvore visual (o que é desenhado)"]
        B2[Button] --> BO[Border 'Back']
        BO --> CP[ContentPresenter]
        CP --> L2[IconLabel]
        L2 --> SP[StackPanel]
        SP --> PI[PackIconMaterial]
        SP --> TB[TextBlock]
    end
```

Duas coisas viajam pelas árvores:

- A **busca de recursos** sobe a partir de um elemento para os pais, depois até a `Application`.
- Os **routed events** (`Click`, `KeyDown`, `PreviewKeyDown`...) sobem (bubbling) ou descem (tunneling, os eventos
  `Preview...`) pela árvore. O `HelpButton` escuta o `PreviewKeyDown` para ver o `Esc` antes dos elementos filhos.

O `VisualTreeHelper` permite ao código percorrer a árvore visual. Os testes de view do Earshot o usam para encontrar
cada `SettingRow`, `HelpButton` e `ButtonBase` de uma página
([`ViewsTests.Descendants<T>`](../../../../tests/Earshot.App.Tests/ViewsTests.cs)).

### Recursos, resource dictionaries e busca

Um **recurso** é qualquer objeto guardado sob uma chave para que muitos lugares possam compartilhá-lo: um brush, um
estilo, um converter, um template. Um `ResourceDictionary` os guarda. O [`App.xaml`](../../../../src/Earshot.App/App.xaml)
monta o dicionário da aplicação a partir de cinco **dicionários mesclados** (*merged dictionaries*):

```xml
<ResourceDictionary.MergedDictionaries>
    <ResourceDictionary Source="Themes/Dark.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml" />
    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml" />
    <ResourceDictionary Source="Themes/Styles.xaml" />
</ResourceDictionary.MergedDictionaries>
```

`pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml` é uma **pack URI**: "o recurso
`Styles/Controls.xaml` compilado no assembly `MahApps.Metro`". Os arquivos do próprio Earshot são alcançados do mesmo
jeito, com `/earshot-app;component/...` (o nome do assembly vindo do `.csproj`).

Quando um elemento pede `E.Card`, o WPF procura:

1. nos `Resources` do próprio elemento, depois nos de cada pai, até a janela;
2. em `Application.Current.Resources` — **primeiro as entradas próprias, depois os dicionários mesclados, do último
   mesclado para o primeiro**;
3. nos recursos do sistema e nos estilos do tema (padrão).

A regra "entradas próprias antes dos dicionários mesclados" importa: o `ThemeService` escreve os brushes de destaque
direto em `app.Resources[key]`, então eles ganham dos valores de `E.Accent` escritos em `Dark.xaml` e `Light.xaml`
(detalhes em [Casca do app → ThemeService](../03-modules/app-shell-and-services.md#themeservice)).

**`StaticResource` vs `DynamicResource`:**

| | `{StaticResource E.Button}` | `{DynamicResource E.Card}` |
|---|---|---|
| Quando é procurado | Uma vez, quando o XAML carrega | Toda vez que o recurso sob aquela chave muda |
| Custo | Mais barato | Mantém uma referência viva |
| O Earshot usa para | Estilos, converters, templates (nunca mudam) | Toda **cor** (`E.Window`, `E.Text`, `E.Accent`...), porque o tema pode mudar com a janela aberta |

> ⚠️ **Atenção.** Se uma cor fosse referenciada com `StaticResource`, trocar de escuro para claro em Preferências
> deixaria aquele elemento com a cor antiga. Todo brush em `Styles.xaml` e nas views é `DynamicResource` por esse
> motivo.

### Estilos, templates e triggers

Um **estilo** é uma lista de setters de propriedades aplicada a todo elemento que o usa:

```xml
<Style x:Key="E.SectionHeader" TargetType="TextBlock">
    <Setter Property="FontSize" Value="11.5" />
    <Setter Property="FontWeight" Value="SemiBold" />
    <Setter Property="Foreground" Value="{DynamicResource E.Header}" />
    <Setter Property="Margin" Value="4,22,0,8" />
</Style>
```

- Um estilo **com `x:Key`** só é usado onde é pedido: `Style="{StaticResource E.SectionHeader}"`.
- Um estilo **sem `x:Key`** (só com `TargetType`) é um **estilo implícito**: vale para todo elemento daquele tipo no
  escopo. Os `<Style TargetType="c:SettingRow">`, `<Style TargetType="c:HelpButton">` e
  `<Style TargetType="ToolTip" ...>` do Earshot são implícitos.
- **`BasedOn`** herda de outro estilo: `E.AccentButton` é `BasedOn="{StaticResource E.Button}"`, e `E.Combo` é baseado
  no `MahApps.Styles.ComboBox` do MahApps.

Um **control template** substitui o jeito como um controle é desenhado. O `E.Button` mantém o comportamento do
`Button`, mas desenha um `Border` arredondado:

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

- **`TemplateBinding`** liga um elemento do template a uma propriedade do controle que está usando o template ("use o
  `Padding` do próprio botão").
- **`ContentPresenter`** é o buraco onde entra o `Content` do botão.
- Os **triggers** mudam setters enquanto uma condição vale, e os desfazem quando ela deixa de valer:
  - `Trigger` observa uma propriedade do controle (`IsMouseOver`, `IsKeyboardFocused`, `IsEnabled`).
  - `DataTrigger` observa um **binding** (`<DataTrigger Binding="{Binding Kind}" Value="Recording">` pinta de vermelho o
    ponto de status).
  - `MultiDataTrigger` exige todas as suas condições (a caixa "Outro modelo" na página de IA só aparece quando a linha
    é a personalizada **e** está selecionada).

> ⚠️ **Atenção.** Os templates do Earshot definem `FocusVisualStyle="{x:Null}"`, o que remove o retângulo pontilhado
> que o Windows desenha em volta do controle com foco. Sem um substituto, quem usa o teclado não veria onde está.
> Cada template tem, por isso, o seu próprio trigger de `IsKeyboardFocused`, e um teste confere isso (commit
> `6aefd0d`, "the accent, icon and link buttons show keyboard focus").

### Dependency properties

A maioria das propriedades do WPF não são propriedades C# comuns apoiadas num campo. São **dependency properties**:
valores guardados numa tabela por objeto, gerenciada pelo sistema de propriedades do WPF. Esse sistema acrescenta o
que bindings, estilos, triggers, animações e herança precisam:

- **Notificação de mudança** sem `INotifyPropertyChanged`.
- **Muitas fontes de valor com uma ordem de precedência.** Da mais forte para a mais fraca: coerção, animação, **valor
  local** (definido no XAML ou no código), valores do template-pai, estilo implícito, **triggers do estilo**, triggers
  do template, **setters do estilo**, o estilo padrão do tema, **herança** dos pais (`FontSize`, `Foreground`) e o
  valor padrão nos metadados. Um trigger "ganha" de um setter e é desfeito quando a sua condição termina, porque os
  dois são camadas e o WPF recalcula o valor efetivo.
- **Memória.** Um `Button` tem dezenas de propriedades; só as que foram de fato definidas ocupam memória.

Como se declara uma — do [`IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs):

```csharp
public static readonly DependencyProperty IconSizeProperty =
    DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(IconLabel), new PropertyMetadata(14.0));

public double IconSize
{
    get => (double)GetValue(IconSizeProperty);
    set => SetValue(IconSizeProperty, value);
}
```

O campo estático é o **identificador**; a propriedade C# é um invólucro de conveniência. O XAML e os bindings usam o
identificador diretamente, então **nunca ponha lógica no invólucro** — o WPF pode passar por cima dele. A lógica vai
num `PropertyChangedCallback`, como faz o [`HelpButton`](../../../../src/Earshot.App/Controls/HelpButton.cs):

```csharp
public static readonly DependencyProperty TextProperty =
    DependencyProperty.Register(nameof(Text), typeof(string), typeof(HelpButton), new PropertyMetadata(null, OnTextChanged));

private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((HelpButton)d).Build();
```

As **attached properties** são dependency properties que uma classe define e qualquer elemento pode carregar.
`AutomationProperties.Name` (para leitores de tela), `Grid.Column`, `DockPanel.Dock`, o `mah:TextBoxHelper.Watermark`
e o `mah:ControlsHelper.CornerRadius` do MahApps são todas attached properties.

**Controles customizados com estilo padrão.** `IconLabel`, `HelpButton`, `SettingRow`, `PageHeader` e `SettingsCard`
têm todos este construtor estático:

```csharp
static IconLabel() =>
    DefaultStyleKeyProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(typeof(IconLabel)));
```

Ele diz "o meu visual é o estilo cuja chave é o meu tipo". O Earshot então fornece esse estilo como estilo implícito
em `Styles.xaml` (`<Style TargetType="c:IconLabel">`). Esse é o desenho clássico de "lookless control" (controle sem
visual próprio): o C# guarda as propriedades, o XAML guarda o visual.

### Data binding (em uma seção)

Um **binding** liga um *alvo* (uma dependency property de um controle) a uma *fonte* (normalmente uma propriedade de um
objeto C#). A mecânica completa tem a sua própria página de conceito, [Data binding](../08-concepts/data-binding.md);
aqui está o que você precisa para ler o XAML do Earshot:

```xml
<mah:ToggleSwitch Style="{StaticResource E.Toggle}" IsOn="{Binding CaptureSystemAudio}" />
```

- O objeto fonte é o **`DataContext`** do elemento, herdado dos pais. No Earshot, o `DataContext` da janela é um
  `MainViewModel`, e o `DataContext` de cada página é o view-model daquela página.
- `CaptureSystemAudio` é o **caminho** (*path*): uma propriedade do view-model.
- `ToggleSwitch.IsOn` faz binding **de mão dupla** (two-way) por padrão, então virar o interruptor chama o setter da
  propriedade, que salva a configuração.
- Quando o view-model dispara `PropertyChanged("CaptureSystemAudio")`, o interruptor lê a propriedade de novo.

Variações que você vai ver:

| Sintaxe | Significado | Exemplo |
|---|---|---|
| `{Binding Query, UpdateSourceTrigger=PropertyChanged}` | Escreve de volta a cada tecla, não só quando o foco sai | Caixa de busca de Reuniões |
| `{Binding Progress, Mode=OneWay}` | Só leitura | `ProgressBar.Value` (o padrão dele é two-way) |
| `{Binding Home.StartCommand}` | Um caminho através de vários objetos | O banner "Iniciar" no `MainWindow.xaml` |
| `{Binding DataContext.NavigateCommand, RelativeSource={RelativeSource AncestorType=Window}}` | Usa um elemento ancestral como fonte | "Ver todas" no Início navega pelo view-model da janela |
| `{Binding}` | O próprio data context | Um botão de tag cujo conteúdo é a string da tag |
| `{Binding IsWorking, Converter={StaticResource Not}}` | Transforma o valor no caminho | Desabilita o formulário de configuração inicial enquanto ele trabalha |

### Comandos

Um botão não deveria chamar código do view-model por um handler de `Click` no code-behind. Em vez disso, ele faz
binding com um **`ICommand`**:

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

Um botão com comando **se desabilita sozinho** quando `CanExecute` devolve false e confere de novo quando
`CanExecuteChanged` dispara. O `CommandParameter` passa um valor para o `Execute`: na página Reuniões, o botão "Ensinar
uma voz desta reunião" de cada linha envia o seu próprio `MeetingItem` com `CommandParameter="{Binding}"`.

Os comandos também se ligam a teclas. No `TranscriptionView.xaml`, `Enter` na caixa de vocabulário acrescenta o termo:

```xml
<TextBox.InputBindings>
    <KeyBinding Key="Enter" Command="{Binding AddTermCommand}" />
</TextBox.InputBindings>
```

O Earshot mantém **um** lugar onde botões usam handlers de `Click` no code-behind: a caixa da chave de API da página de
IA (`AiView.xaml.cs`). A senha de um `PasswordBox` deliberadamente não é uma dependency property, então não pode ter
binding; o handler a lê, esvazia a caixa e entrega a chave ao view-model (veja
[Páginas do app → AiView](../03-modules/app-pages.md#aiview-e-seu-code-behind)).

### Converters

Um **value converter** transforma um valor entre a fonte e o alvo. O WPF traz o `BooleanToVisibilityConverter`
(`true` → `Visible`, `false` → `Collapsed`). O Earshot acrescenta dois em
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

Eles são instanciados uma vez como recursos no topo do `Styles.xaml` (`BoolToVisibility`, `InverseBoolToVisibility`,
`Not`) e usados em todo lugar como `Converter={StaticResource ...}`.

> 💡 **Analogia.** Um converter é um adaptador de tomada: a tomada dá `bool`, o aparelho quer `Visibility`. A analogia
> para de funcionar quando você nota que um converter também pode converter *de volta* (`ConvertBack`), para bindings
> two-way.

### Data templates e listas de itens

Um **`DataTemplate`** diz como desenhar um pedaço de *dado* (não um controle). Dois usos no Earshot:

**1. Listas.** Um `ItemsControl` (ou `ListBox`, `ComboBox`) recebe um `ItemsSource` e desenha cada item com um
`ItemTemplate`. Cada item ganha um **contêiner** (`ContentPresenter` no `ItemsControl`, `ListBoxItem` no `ListBox`)
cujo `DataContext` é o item. O `ItemsPanel` decide o layout: um `WrapPanel` para os chips de vocabulário e as tags, um
`UniformGrid Columns="2"` para os cartões de provedores na página de IA.

**2. Troca de página por tipo.** O `MainWindow.xaml` declara um data template *implícito* por tipo de view-model:

```xml
<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>
<DataTemplate DataType="{x:Type vm:MeetingsViewModel}"><v:MeetingsView /></DataTemplate>
<!-- ... one per page ... -->
```

e a área da página é só:

```xml
<ContentControl Grid.Row="1" Content="{Binding Selected.Page}" Focusable="False" />
```

Quando `Selected.Page` é um `MeetingsViewModel`, o WPF encontra o template cujo `DataType` combina e cria uma
`MeetingsView` com aquele view-model como `DataContext`. A navegação, portanto, é *só definir uma propriedade* — não há
frame, nem URI de página, nem serviço de navegação.

> 🧪 **Experimente.** Leia o `MainWindow.xaml` e o `MainViewModel.Pages` lado a lado: cada objeto `NavItem.Page` tem
> exatamente um `DataTemplate` cujo `DataType` é a sua classe. Remova um (numa cópia de rascunho) e a página mostraria
> o texto do `ToString()` do view-model em vez de uma view.

**O truque do "sem linha acima da primeira linha".** Os cartões desenham uma linha fina entre as linhas dando a cada
linha uma borda superior e removendo-a da primeira. O WPF consegue numerar os contêineres com `AlternationCount` /
`AlternationIndex` (feitos para listras alternadas, tipo zebra). O Earshot define uma contagem enorme
(`AlternationCount="100000"`, ou `int.MaxValue` no `SettingsCard`) para que o índice seja simplesmente a posição, e um
trigger remove a borda no índice 0:

```xml
<Trigger Property="ItemsControl.AlternationIndex" Value="0">
    <Setter TargetName="Row" Property="BorderThickness" Value="0" />
</Trigger>
```

### O Dispatcher e a thread de UI

Os objetos do WPF têm **afinidade de thread**: um controle só pode ser tocado pela thread que o criou. Essa thread roda
um **message loop** (veja [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md)); no WPF o laço é embrulhado pelo
**`Dispatcher`**, uma fila de itens de trabalho com prioridades.

Regras de que você precisa:

- Código iniciado pela UI (um clique, um comando, um tick de timer) já roda na thread de UI.
- Trabalho em segundo plano (`Task.Run`) não pode tocar em controles, nem em `ObservableCollection`s ligadas a
  controles.
- Para voltar à thread de UI: `Dispatcher.BeginInvoke(action)` (põe na fila e retorna na hora) ou
  `Dispatcher.Invoke(action)` (espera terminar).
- Um `await` dentro de código de UI retoma **na thread de UI**, porque o WPF instala um
  `DispatcherSynchronizationContext` (veja [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md)).
  O padrão do Earshot, portanto, é: `var items = await Task.Run(() => SlowDiskWork());` e depois preencher a coleção
  após o `await`, em segurança na thread de UI.

Onde o Earshot usa o dispatcher diretamente:

| Código | Por quê |
|---|---|
| `StatusMonitor`: `new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, ...)` | Um timer cujos ticks rodam **na thread de UI**, para que o tick possa atualizar propriedades com binding diretamente. A prioridade `Background` quer dizer "depois da entrada e da renderização". |
| `Notifier`: um `DispatcherTimer` de 6 segundos | Esconde a mensagem do toast. |
| `App.ClaimWindow`: `FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), ...)` | O sinal "apareça" chega numa thread em segundo plano que espera um evento do kernel; ele precisa pular para a thread de UI. |
| `ThemeService.Follow`: `app.Dispatcher.BeginInvoke(() => Apply(app, current))` | O `SystemEvents.UserPreferenceChanged` do Windows pode ser disparado em outra thread. |
| `AiView.ReplaceKey_Click`: `Dispatcher.BeginInvoke(() => KeyBox.Focus(), DispatcherPriority.Input)` | A caixa da chave só fica visível depois que o binding atualiza; dá foco a ela assim que isso tiver sido processado. |
| `ViewsTests`: `Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle)` | "Espere até tudo o que foi enfileirado antes do ocioso ter rodado" — deixa o layout e os bindings se assentarem nos testes. |

### Por dentro: o objeto Application e o encerramento

Todo programa WPF tem uma `Application`. O `Main` gerado a cria, chama `InitializeComponent` (que carrega os recursos do
`App.xaml`) e `Run()`, que inicia o laço do dispatcher e dispara `Startup` (`OnStartup`).

O `App.xaml` define `ShutdownMode="OnExplicitShutdown"`. Por padrão, o WPF sai quando a última janela fecha
(`OnLastWindowClose`). O Earshot troca de janela na inicialização (a janela de configuração inicial fecha *depois* que a
janela principal abre) e às vezes quer sair antes de existir qualquer janela, então ele mesmo decide quando chamar
`Shutdown()` (`App.ExitApp`).

`Application.DispatcherUnhandledException` captura exceções lançadas na thread de UI. O Earshot as registra no log,
mostra a mensagem e define `e.Handled = true`, para que um bug num botão não mate a janela.

### Por dentro: o manifesto e o DPI

O [`app.manifest`](../../../../src/Earshot.App/app.manifest) é embutido no `.exe` e lido pelo Windows antes de qualquer
código rodar:

```xml
<requestedExecutionLevel level="asInvoker" uiAccess="false" />
...
<dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/PM</dpiAware>
<dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
```

- `asInvoker`: nunca pedir direitos de administrador.
- `PerMonitorV2`: a janela é avisada quando vai para um monitor com outra escala, e o WPF redesenha com nitidez em vez
  de deixar o Windows esticar um bitmap. `true/PM` é a forma antiga, para sistemas que não conhecem `dpiAwareness`.
- `supportedOS Id="{8e0f7a12-...}"` declara compatibilidade com Windows 10/11.

---

## Parte 2 — MVVM

### O padrão

O **MVVM** (Model–View–ViewModel) divide uma tela em três:

| Parte | O que é | No Earshot |
|---|---|---|
| **Model** | Os dados e as regras, sem ideia de que existe uma janela | `Earshot.Core`: `EarshotOptions`, `ConfigStore`, `TranscriptLibrary`, `VoiceTeacher`, `StatusSnapshot`... |
| **ViewModel** | Uma classe C# moldada para uma tela: propriedades para mostrar, comandos para executar. Sem controles. | `src/Earshot.App/ViewModels/*` |
| **View** | XAML que faz binding com o view-model. Quase nada de C#. | `src/Earshot.App/Views/*` |

```mermaid
flowchart LR
    V["View (XAML)"] -- "bindings leem propriedades" --> VM["ViewModel (C#)"]
    V -- "comandos / bindings two-way" --> VM
    VM -- "PropertyChanged" --> V
    VM -- "chama" --> M["Model (Earshot.Core)"]
    M -- "resultados" --> VM
```

Por que dar-se ao trabalho:

- **Testável sem tela.** O `SettingsTests` cria um `RecordingViewModel` e define `TriggerMode`; nunca cria uma janela.
  O `DetailsTests` conduz a página de IA inteira (`AiViewModel`) pelas suas propriedades e comandos.
- **A view pode ser redesenhada à vontade.** O commit `11d758f` substituiu XAML escrito à mão por estilos
  compartilhados "pixel for pixel" (pixel por pixel) sem tocar num view-model.
- **Dependência num sentido só.** O view-model nunca referencia uma view (com uma exceção deliberada: o serviço de
  diálogos, escondido atrás de `IDialogs` para que os testes possam responder "não").

### O bloco básico: `INotifyPropertyChanged`

Para um binding se atualizar, a fonte precisa anunciar as mudanças:

```csharp
public interface INotifyPropertyChanged
{
    event PropertyChangedEventHandler? PropertyChanged;
}
```

Disparar `PropertyChanged` com o nome de uma propriedade diz ao WPF "releia esta". Dispará-lo com um **nome vazio** quer
dizer "releia tudo" — o Earshot faz isso quando o arquivo de configuração é recarregado do disco:

```csharp
settings.Reloaded += () => OnPropertyChanged(string.Empty);   // SettingsPage, Common.cs
```

As listas usam **`ObservableCollection<T>`**, que dispara `CollectionChanged` ao acrescentar/remover/limpar, para que o
`ItemsControl` acrescente ou remova linhas.

### CommunityToolkit.Mvvm

Escrever à mão o encanamento do `PropertyChanged` é repetitivo. O Earshot usa o **CommunityToolkit.Mvvm** 8.4.2
(`Directory.Packages.props`), a biblioteca MVVM da Microsoft. Ela tem uma classe base e dois **source generators**.

**`ObservableObject`** implementa `INotifyPropertyChanged` e oferece `OnPropertyChanged(name)` e
`SetProperty(ref field, value)`.

**`[ObservableProperty]`** num campo privado gera uma propriedade pública. No
[`DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs):

```csharp
public sealed partial class DetailsService : ObservableObject
{
    [ObservableProperty]
    private bool _isRunning;
    // ...
}
```

O gerador escreve, numa parte escondida da mesma classe `partial`, algo equivalente a isto (*esboço ilustrativo* — o
arquivo gerado de verdade tem mais atributos e cache):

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

Os ganchos **`partial void On...Changed`** são o jeito como o Earshot reage a uma mudança. Do `MainViewModel`:

```csharp
[ObservableProperty]
private NavItem _selected;

partial void OnSelectedChanged(NavItem value)
{
    _settings.ReloadIfChanged();
    (value.Page as IPageShown)?.OnShown();
}
```

Selecionar uma página na barra lateral define `Selected` (binding two-way de `SelectedItem`), o que roda este gancho.
Se nenhum gancho for escrito, a declaração `partial void` não tem corpo e o compilador remove a chamada inteiramente.

**`[RelayCommand]`** num método gera uma propriedade `ICommand` com o nome dele mais `Command`:

```csharp
[RelayCommand]
private void Pause() => _monitor.Engine.Pause(TimeSpan.FromHours(1));   // → PauseCommand (IRelayCommand)

[RelayCommand]
private async Task Skip() { ... }                                        // → SkipCommand (IAsyncRelayCommand)

[RelayCommand]
private void SearchTag(string? tag) { ... }                              // → SearchTagCommand (IRelayCommand<string?>)
```

- Um método que devolve `Task` vira um **`AsyncRelayCommand`**. Por padrão ele se recusa a rodar duas vezes ao mesmo
  tempo: enquanto a primeira execução está em andamento, `CanExecute` é false, então o botão ligado a ele **fica cinza
  sozinho**. É por isso que "Baixar", "Procurar atualizações" ou "Escrever detalhes" (para todas) não podem ser
  clicados duas vezes e virar dois downloads.
- Um sufixo `Async` é tirado do nome (`FooAsync` → `FooCommand`).
- Um parâmetro vira o parâmetro do comando (`CommandParameter="{Binding}"`).
- O método pode ser `private`; a propriedade gerada é pública.

> ⚠️ **Atenção.** Um `AsyncRelayCommand` cuja task lança exceção relança a exceção na thread de UI (o comportamento
> padrão), onde o `App.OnUnhandledException` a captura. Os comandos assíncronos do Earshot, portanto, capturam eles
> mesmos as falhas esperadas (`HttpRequestException`, `IOException`...) e as mostram pelo `Notifier`; só os bugs
> inesperados chegam ao handler global.

#### Por dentro: o que é um source generator

Um **source generator** é um plugin para o compilador C# (Roslyn). Durante a compilação, ele lê o seu código (aqui:
procura campos marcados com `[ObservableProperty]` e métodos marcados com `[RelayCommand]`) e **acrescenta novos
arquivos C#** à compilação. Nada acontece em tempo de execução — sem reflection. É por isso que as classes precisam ser
`partial`: o gerador acrescenta a outra parte. Dá para ver os arquivos gerados no Visual Studio em *Dependencies →
Analyzers → CommunityToolkit.Mvvm.SourceGenerators*, ou em `obj/` com `EmitCompilerGeneratedFiles=true`.

#### O toque próprio do Earshot: propriedades que são a configuração

As páginas de configurações **não** usam `[ObservableProperty]` para as configurações. O valor de uma configuração mora
num só lugar, o objeto `EarshotOptions` que o `SettingsService` carregou do `config.json`; copiá-lo para campos criaria
uma segunda verdade. Em vez disso, cada configuração é uma propriedade escrita à mão que lê e escreve as opções
diretamente:

```csharp
public bool CaptureSystemAudio
{
    get => O.Audio.CaptureSystemAudio;
    set => Set(o => o.Audio.CaptureSystemAudio = value);
}
```

O `Set` (em `SettingsPage`, [`Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs)) valida e salva a mudança,
e depois dispara `PropertyChanged` com o nome de quem chamou, graças ao `[CallerMemberName]`:

```csharp
protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}
```

Se o valor for inválido, o `SettingsService.Edit` restaura as últimas opções salvas, e o `PropertyChanged` faz o
controle mostrar o valor antigo de novo. O fluxo completo está desenhado em
[Casca do app → SettingsService](../03-modules/app-shell-and-services.md#saveresult-e-settingsservice).

---

## Parte 3 — MahApps.Metro e IconPacks

### MahApps.Metro

O **MahApps.Metro** (2.4.11) é uma biblioteca de código aberto que dá ao WPF um visual moderno e plano, além de
controles extras. Ele é construído sobre o **ControlzEx**, que fornece o seu gerenciador de temas.

O que o Earshot usa dele:

| Peça | Onde | O que oferece |
|---|---|---|
| `MetroWindow` | `MainWindow`, `SetupWindow` | Uma janela que desenha a sua própria barra de título: `WindowTitleBrush`, `TitleForeground`, `GlowBrush`, `TitleCharacterCasing="Normal"` (o MahApps põe os títulos em maiúsculas por padrão), `ShowIconOnTitleBar`. |
| `Styles/Controls.xaml`, `Styles/Fonts.xaml` | `App.xaml` | Estilos padrão para os controles comuns (`MahApps.Styles.ComboBox`, `MahApps.Styles.TextBox`, `MahApps.Styles.ToolTip`) e fontes. |
| `Styles/Themes/Dark.Blue.xaml` | `App.xaml` | Um tema inicial; substituído na hora pelo `ThemeService.Apply`. |
| `ThemeManager.Current` + `RuntimeThemeGenerator` | `ThemeService.Apply` | Monta um tema claro ou escuro **a partir de qualquer cor de destaque** em tempo de execução e o aplica à aplicação. |
| `ToggleSwitch` | Toda configuração de liga/desliga | Um interruptor; o `E.Toggle` do Earshot esconde o texto "On/Off" dele. |
| `NumericUpDown` | Segundos, falantes, limiares, dias de retenção | Uma caixa de número com setas, `Minimum`/`Maximum`/`Interval`, `StringFormat="0.00"`. |
| `ProgressRing` | Estilo `E.Busy` | Um anel girando; o `E.Busy` o recolhe quando `IsActive` é false. |
| `TextBoxHelper.Watermark`, `TextBoxHelper.ClearTextButton` | Caixas de texto, a caixa da chave | Texto de dica cinza dentro de uma caixa vazia; um "x" para limpar a busca. |
| `ControlsHelper.CornerRadius` | `E.Combo`, `E.TextBox`, `E.Number` | Cantos arredondados sem refazer o template. |
| `ShowMessageAsync` (diálogos) | `Dialogs.ConfirmAsync`, `AlertAsync` | Uma pergunta desenhada **dentro** da janela em vez de uma caixa de mensagem separada do Windows. |

> 💡 **Analogia.** O MahApps é uma pintura mais algumas peças extras para um carro que o WPF já montou. O Earshot
> repinta quase toda superfície de novo com os seus próprios brushes `E.*`, mas mantém o motor do MahApps para os temas,
> a barra de título e os controles.

### IconPacks

O **MahApps.Metro.IconPacks.Material** (6.2.1) fornece o conjunto **Material Design Icons** como um controle WPF, o
`PackIconMaterial`, desenhado a partir de caminhos vetoriais (nítido em qualquer tamanho). Você escolhe o ícone com um
enum:

```xml
<icons:PackIconMaterial Kind="FolderOpenOutline" Width="15" Height="15" />
```

`Kind` é um valor do enum `PackIconMaterialKind`, então o record `NavItem` da barra lateral pode carregar o seu ícone
como dado (`PackIconMaterialKind.HomeOutline`) e o template faz binding com `Kind="{Binding Icon}"`.

---

## Parte 4 — Como o app do Earshot junta tudo

### Um mapa dos conceitos para os arquivos

| Conceito | Código do Earshot |
|---|---|
| Application, inicialização, encerramento | [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) — [Casca do app → App](../03-modules/app-shell-and-services.md#app) |
| Dicionários mesclados, paleta, brushes de destaque | `App.xaml`, `Themes/Dark.xaml`, `Themes/Light.xaml`, `ThemeService` |
| Estilos, templates e triggers compartilhados | [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) |
| Controles customizados com dependency properties | `Controls/IconLabel.cs`, `HelpButton.cs`, `SettingRow.cs` (`SettingRow`, `PageHeader`, `SettingsCard`) |
| Markup extension customizada | `Localization/Loc.cs` (`TExtension`) |
| Converters | `Controls/Converters.cs` |
| View-models com source generators | Todas as classes em `ViewModels/` |
| Troca de página por `DataTemplate` | `MainWindow.xaml` + `MainViewModel.Pages` |
| Consulta periódica com timer do dispatcher | `StatusMonitor` em `ViewModels/Common.cs` |
| Serviço de diálogos atrás de uma interface | `Services/Dialogs.cs` (`IDialogs`, `Dialogs`) |
| UI Automation (leitores de tela) | `SettingRow.SettingRowAutomationPeer`, `HelpButton`, sobrescritas de `ToString()` — veja [Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md) |

### Uma configuração, de ponta a ponta

Siga o interruptor "Gravar as outras pessoas" (a captura do som do computador) da página Gravação:

```mermaid
sequenceDiagram
    participant U as Usuário
    participant T as ToggleSwitch (RecordingView)
    participant VM as RecordingViewModel
    participant SP as SettingsPage.Set
    participant S as SettingsService
    participant C as config.json
    participant R as Gravador (earshot.exe)
    U->>T: clique
    T->>VM: binding IsOn → CaptureSystemAudio = false
    VM->>SP: Set(o => o.Audio.CaptureSystemAudio = false)
    SP->>S: Edit(edit)
    S->>S: ConfigValidator.Validate(Options)
    S->>C: ConfigStore.Save (escrita atômica)
    S-->>SP: SaveResult(Saved, Errors, NeedsRestart)
    SP->>VM: OnPropertyChanged("CaptureSystemAudio")
    VM-->>T: o binding relê o valor
    R->>C: percebe a mudança e a recarrega ao vivo
```

1. **View.** O `RecordingView.xaml` tem
   `<mah:ToggleSwitch ... IsOn="{Binding CaptureSystemAudio}" AutomationProperties.Name="{l:T recording.system}" />`
   dentro de um `c:SettingRow`.
2. **Binding.** O `DataContext` da página é um `RecordingViewModel` (escolhido pelo `DataTemplate` implícito). `IsOn`
   é two-way, então um clique chama o setter.
3. **View-model.** O setter chama `Set(...)` com uma lambda que edita as opções.
4. **Serviço.** O `SettingsService.Edit` valida, grava o `config.json` de forma atômica e informa se a mudança precisa
   de um reinício do gravador (para esta, não precisa).
5. **De volta à view.** O `OnPropertyChanged` com o próprio nome da propriedade faz o interruptor ler o valor de novo.
6. **Gravador.** O gravador em segundo plano observa o `config.json` e aplica as configurações ao vivo em poucos
   segundos (veja [Configuração](../03-modules/core-configuration.md)).

O app e a linha de comando, portanto, editam o mesmo arquivo; nenhum dos dois conversa diretamente com o outro sobre
configurações.

### O que o app deliberadamente não faz

- **Ele nunca grava.** A gravação é sempre `earshot.exe run --background`; o app lê o `status.json` e envia sinais por
  eventos nomeados ([Casca do app → EngineClient](../03-modules/app-shell-and-services.md#engineclient)).
- **Ele não usa um framework de navegação nem um contêiner de DI.** O `App.ShowMain` monta os serviços e o
  `MainViewModel` à mão; o `MainViewModel` monta o view-model de cada página. Com doze páginas, um `new` explícito é
  mais fácil de ler que um contêiner.
- **Ele não localiza com arquivos `.resx`.** Todos os textos estão num dicionário C# (`Strings.Table`) com inglês,
  português e espanhol lado a lado, que um teste confere em busca de chaves e placeholders faltando
  ([Localização e culturas](../08-concepts/localization-and-cultures.md)).

---

## Para ir mais fundo

- 📚 [Visão geral do WPF (Microsoft Learn)](https://learn.microsoft.com/dotnet/desktop/wpf/overview/)
- 📚 [XAML no WPF](https://learn.microsoft.com/dotnet/desktop/wpf/xaml/)
- 📚 [Árvores no WPF](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/trees-in-wpf)
- 📚 [Precedência de valores de dependency properties](https://learn.microsoft.com/dotnet/desktop/wpf/properties/dependency-property-value-precedence)
- 📚 [Recursos no WPF (busca e dicionários mesclados)](https://learn.microsoft.com/dotnet/desktop/wpf/systems/xaml-resources-overview)
- 📚 [Estilos e templates](https://learn.microsoft.com/dotnet/desktop/wpf/controls/styles-templates-overview)
- 📚 [Modelo de threads (Dispatcher)](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
- 📚 [Introdução ao CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) — e
  [ObservableProperty](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/observableproperty),
  [RelayCommand](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/generators/relaycommand)
- 📚 [Documentação do MahApps.Metro](https://mahapps.com/docs/) e [IconPacks](https://github.com/MahApps/MahApps.Metro.IconPacks)

## Autoavaliação

1. Por que o Earshot usa `DynamicResource` para todo brush, mas `StaticResource` para estilos e converters?
   <details><summary>Resposta</summary>Os brushes mudam quando o tema ou a cor de destaque mudam com a janela aberta;
   uma referência dinâmica relê o recurso quando a sua chave é substituída. Estilos e converters nunca mudam, então a
   busca única, mais barata, basta.</details>
2. O que `[RelayCommand] private async Task Skip()` gera, e por que o botão não pode ser clicado duas vezes?
   <details><summary>Resposta</summary>Uma propriedade pública `SkipCommand` do tipo `IAsyncRelayCommand`. Enquanto a
   task roda, o `CanExecute` do comando devolve false (execuções concorrentes ficam desligadas por padrão), então o
   botão ligado a ele se desabilita sozinho.</details>
3. O usuário escolhe "Reuniões" na barra lateral. Que código roda, e como uma `MeetingsView` aparece?
   <details><summary>Resposta</summary>O binding de `SelectedItem` do `ListBox` define `MainViewModel.Selected`; o
   setter gerado chama `OnSelectedChanged`, que recarrega a configuração se ela mudou no disco e chama `OnShown()` na
   página (a página Reuniões recarrega a sua lista). O `ContentControl` ligado a `Selected.Page` agora contém um
   `MeetingsViewModel`, e o `DataTemplate` implícito para esse tipo cria uma `MeetingsView`.</details>
4. Por que a lógica de `HelpButton.Text` precisa morar em `OnTextChanged`, e não no setter da propriedade `Text`?
   <details><summary>Resposta</summary>O XAML, os bindings e os estilos definem dependency properties pelo sistema de
   propriedades (`SetValue` no identificador) e podem passar por cima do invólucro C#. Só o `PropertyChangedCallback`
   registrado tem garantia de rodar.</details>
5. Uma task em segundo plano terminou de ler transcrições do disco. Onde é seguro fazer `Items.Add(...)`?
   <details><summary>Resposta</summary>Na thread de UI. No Earshot o padrão é `var items = await Task.Run(...)` a
   partir do código de UI: o código depois do `await` retoma na thread de UI pelo contexto de sincronização do
   dispatcher, e preenche a `ObservableCollection` ali.</details>
6. Por que o `App.xaml` usa `ShutdownMode="OnExplicitShutdown"`?
   <details><summary>Resposta</summary>O app troca da janela de configuração inicial para a janela principal (a de
   configuração fecha depois que a principal abre) e às vezes sai antes de existir qualquer janela; ele mesmo chama
   `Shutdown` em `ExitApp` em vez de deixar o WPF sair quando "a última janela" fecha.</details>
7. Por que a caixa da chave de API não pode ter binding com o view-model como as outras caixas de texto?
   <details><summary>Resposta</summary>`PasswordBox.Password` deliberadamente não é uma dependency property, então não
   pode ser alvo de binding; o Earshot também quer que a chave nunca fique parada numa propriedade de view-model. O
   code-behind a lê, limpa a caixa e a passa para o `SaveKeyAsync`.</details>

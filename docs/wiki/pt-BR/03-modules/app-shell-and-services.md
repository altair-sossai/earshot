# Shell e serviços do app

[← Capturas de tela](cli-screenshots.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Páginas do app →](app-pages.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.App/`](../../../../src/Earshot.App/) (tudo exceto `ViewModels/` e `Views/`, que estão em
[Páginas do app](app-pages.md))

```
src/Earshot.App/
├── App.xaml                  ← o Application: modo de encerramento e os cinco resource dictionaries mesclados
├── App.xaml.cs               ← inicialização: regra de uma janela só, configurações, primeira execução ou janela principal, abrir numa página pedida, reabrir após atualização/troca de idioma
├── app.manifest              ← asInvoker, Windows 10/11, consciência de DPI por monitor (PerMonitorV2)
├── Earshot.App.csproj        ← WinExe + WPF, publicação single-file (sem trimming), MahApps, IconPacks, CommunityToolkit.Mvvm
├── Controls/
│   ├── Converters.cs         ← InverseBoolToVisibilityConverter, NotConverter
│   ├── HelpButton.cs         ← o "?" redondo que mostra a ajuda de uma configuração (mouse, clique, Tab+Enter, Esc) e se nomeia para leitores de tela
│   ├── IconLabel.cs          ← o conteúdo de um botão: ícone e depois texto, nunca uma parada de Tab
│   └── SettingRow.cs         ← SettingRow (uma configuração: nome, "?", descrição, controle; um grupo nomeado de UI Automation), PageHeader, SettingsCard
├── Localization/
│   ├── Loc.cs                ← AppLanguage, LanguageChoice, Loc (escolha de idioma, T/F/Optional, cultura), TExtension ({l:T key})
│   └── Strings.cs            ← os 593 textos, cada um em inglês, português (Brasil) e espanhol
├── Services/
│   ├── AppPreferences.cs     ← ThemeChoice, AccentChoice, AppPreferences (app.json: tema, cor de destaque, idioma)
│   ├── AppUpdater.cs         ← "Procurar atualizações": consulta o GitHub, roda "earshot update", detecta que o app no disco é mais novo
│   ├── DetailsService.cs     ← escreve os detalhes das reuniões a partir do app, um lote por vez, com progresso e cancelamento
│   ├── Dialogs.cs            ← IDialogs (confirmar, alertar, seletores de pasta e arquivo) e sua implementação com MahApps
│   ├── DownloadEstimate.cs   ← quanto falta para um download, e o tamanho dele em palavras
│   ├── DownloadProblem.cs    ← por que um download falhou, no idioma do app, dizendo o que fazer
│   ├── EngineClient.cs       ← conversa com o gravador: status.json, iniciar, parar, pausar, pular, tentar de novo, rodar a CLI
│   ├── ModelSetup.cs         ← baixa o que uma configuração precisa (Whisper, VAD, modelos de pessoas que falam, LLM local)
│   ├── SettingsService.cs    ← SaveResult, SettingsService: edita o config.json como o "earshot config set"
│   └── ThemeService.cs       ← claro/escuro e cor de destaque seguindo o Windows, pincéis de destaque mantidos com contraste WCAG AA
└── Themes/
    ├── Dark.xaml             ← a paleta escura (pincéis E.*)
    ├── Light.xaml            ← a paleta clara (mesmas chaves)
    └── Styles.xaml           ← todo estilo e template compartilhado (botões, linhas, cartões, itens de navegação, linhas de modelo...)
```

**Peças fora da pasta que participam:**

| Peça | Onde | Papel aqui |
|---|---|---|
| `FrontWindow` | [Core platform](core-platform.md) (`Platform/FrontWindow.cs`) | O mutex de "uma janela do Earshot" e seus eventos de mostrar/fechar, compartilhados com o dashboard da CLI |
| `AppPageRequest` | [Core platform](core-platform.md) (`Platform/AppPageRequest.cs`) | A página que o ícone perto do relógio pede ao app para mostrar (`open-page.txt` em `EarshotPaths.LocalDir`, ignorado depois de um minuto), lida uma vez na inicialização ou quando a janela vem para a frente |
| `EngineControl` | [Core platform](core-platform.md) | A trava do gravador e seus eventos nomeados (stop, pause, skip, retry) que o `EngineClient` sinaliza |
| `Executables` | [Core platform](core-platform.md) | Encontra o `earshot.exe` ao lado do app (`FindCli`, `EARSHOT_CLI`) e o nome instalado de um arquivo `.old` atualizado |
| `StartupRegistration`, `Shell`, `ApiKeyVault` | [Core platform](core-platform.md) | Iniciar com o Windows, abrir arquivos/pastas, chaves de API no Gerenciador de Credenciais |
| `StatusFile`, `StatusSnapshot`, `PauseState` | [Core pipeline](core-pipeline.md) | O que o gravador publica a cada segundo, e o arquivo de pausa |
| `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotOptions`, `EarshotPaths` | [Core configuration](core-configuration.md) | Ler, validar e salvar o `config.json`; quais mudanças exigem reinício |
| `UpdateService` | [Core updates](core-updates.md) | `CheckAsync` para "Procurar atualizações"; `CleanUpOldVersion` na inicialização |
| `ModelRequirements`, `ModelDownloader`, `ModelCatalog`, `DetailsSetup`, `DetailsGenerator` | [Core transcription](core-transcription.md), [Core details](core-details.md) | O que falta, e os downloads |
| `Log`, `AppInfo` | [Core shared](core-shared.md) | Log; a versão do app |
| `DashboardWindow`, `TrayIcon.ShowStatus`, `TrayIcon.ShowForPage` | [CLI: segundo plano e ícone perto do relógio](cli-background-and-tray.md) | O outro lado da regra de uma janela só; o "Open Earshot" do ícone perto do relógio abre o app; um balão de tarefa o abre em Tarefas |
| `TaskStore`, `AgentHandoff`, `TaskDetectionOptions` | [Detecção de tarefas](core-task-detection.md) | O que as páginas Tarefas e Tarefas com IA leem, gravam e abrem |
| Testes | `tests/Earshot.App.Tests/` | `ThemeTests`, `LocalizationTests`, `SettingsTests`, `EngineClientTests`, `FrontWindowTests`, `ExecutablesTests`, `ViewsTests` (veja [Testes](#testes)) |
| Guia do usuário | [`docs/manual.pt-BR.md`](../../../manual.pt-BR.md) | O que o usuário vê: primeira execução, *ajuda em cada opção*, Preferências |
| README | [O app e a linha de comando](../../../../README.pt-BR.md) | As cinco regras (um gravador, uma janela, as mesmas configurações, atualizados juntos, idioma e aparência) |

## Para que serve

> 📖 **Do zero:** [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md) e
> [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md), [Data binding](../08-concepts/data-binding.md),
> [Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md),
> [Contraste de cores (WCAG)](../08-concepts/color-contrast-wcag.md),
> [Localização e culturas](../08-concepts/localization-and-cultures.md).

O `earshot-app.exe` é uma **janela sobre um gravador que roda em outro lugar**. O gravador é sempre o
`earshot.exe run --background` (o ícone perto do relógio). O app:

1. nunca pode gravar sozinho, senão uma reunião poderia ser gravada duas vezes;
2. precisa ser a única janela do Earshot — o dashboard do terminal (`earshot run`) e o app dividem um único papel
   de "janela do Earshot";
3. edita o mesmo `config.json` que o `earshot config set`, então nenhum dos dois programas é o "dono" das
   configurações;
4. fala três idiomas e segue o modo claro/escuro e a cor de destaque do Windows, mantendo o texto legível seja qual
   for a cor de destaque que o Windows ofereça;
5. funciona para quem usa teclado e leitor de tela.

Esta página trata do **shell** (inicialização e ciclo de vida), dos **serviços** que as páginas usam e da
**aparência compartilhada** (controles, paletas, estilos, textos). As páginas em si estão em
[Páginas do app](app-pages.md).

## Como o app inicia

```mermaid
sequenceDiagram
    participant W as Windows
    participant A as App.OnStartup
    participant F as FrontWindow (mutex)
    participant S as SettingsService
    participant E as EngineClient
    participant R as earshot.exe (gravador)
    W->>A: earshot-app.exe
    A->>A: UpdateService.CleanUpOldVersion()
    A->>A: Loc.Language = Resolve(prefs.Language)
    A->>A: ThemeService.Apply(prefs)
    A->>F: RequestClose() (pede a um dashboard aberto que feche)
    A->>F: TryClaim(bringToFront, wait)
    alt outra janela do app tem o papel
        F-->>A: false (ela foi chamada para a frente)
        A->>A: Shutdown()
    else o papel é nosso
        A->>E: CliPath (earshot.exe ao lado do app?)
        A->>S: Load() do config.json
        alt ainda não há config.json
            A->>A: ShowSetup (SetupWindow)
        else
            A->>E: IsRunning?
            E-->>A: não
            A->>R: Task.Run(engine.Start) → "earshot run --background"
            A->>A: ShowMain (MainWindow + MainViewModel)
        end
    end
```

---

## App

Arquivos: [`App.xaml`](../../../../src/Earshot.App/App.xaml), [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs).

**O que é.** O `Application` do WPF. O `App.xaml` declara `ShutdownMode="OnExplicitShutdown"` e os dicionários
mesclados (primeiro a paleta escura do Earshot, depois os controles, as fontes e o tema `Dark.Blue` do MahApps, e
então o `Styles.xaml` do Earshot). O porquê de cada escolha está explicado em
[WPF e MVVM → Por dentro: o objeto Application](../02-fundamentals/08-wpf-and-mvvm.md#por-dentro-o-objeto-application-e-o-encerramento).

**Estado.**

| Membro | Significado |
|---|---|
| `HandoverVariable = "EARSHOT_APP_HANDOVER"` | Definida como `1` no ambiente de um novo processo do app iniciado para substituir este (depois de uma atualização ou de uma troca de idioma) |
| `PageVariable = "EARSHOT_APP_PAGE"` | A chave da página em que a janela substituta abre (por exemplo `preferences`); sem ela, a página pedida pelo ícone perto do relógio (`AppPageRequest.Take()`) |
| `_preferences` | `AppPreferences.Load()` — o `app.json`, lido quando o objeto `App` é criado |
| `_main` | A `MainWindow`, depois de mostrada |
| `_reopening` | Proteção para que uma janela substituta seja iniciada só uma vez |

### OnStartup, linha a linha

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    DispatcherUnhandledException += OnUnhandledException;
    new UpdateService(executablePath: Environment.ProcessPath).CleanUpOldVersion();
    Loc.Language = Loc.Resolve(_preferences.Language);
    ThemeService.Apply(this, _preferences);
```

1. `DispatcherUnhandledException` — qualquer exceção na thread de interface vai para o log e é mostrada, em vez de
   matar a janela (`OnUnhandledException`, abaixo).
2. `CleanUpOldVersion()` — uma atualização renomeia o `earshot-app.exe` em execução para `earshot-app.exe.old` (um
   arquivo em execução não pode ser sobrescrito, mas pode ser renomeado) e põe o arquivo novo no lugar. O próximo
   início apaga a sobra (veja [Core updates](core-updates.md)).
3. O idioma é fixado **antes de qualquer janela ser criada**, porque todo `{l:T key}` no XAML o lê uma única vez,
   quando o elemento carrega.
4. O tema também é aplicado antes de qualquer janela, para que o primeiro quadro já tenha as cores certas.

```csharp
    if (!ClaimWindow())
    {
        Shutdown();
        return;
    }
```

5. **A regra de uma janela só.** Se outra janela do app já tem o papel, ela acabou de ser chamada para a frente, e
   este processo sai. Nada foi mostrado, então um simples `Shutdown()` basta.

```csharp
    var settings = new SettingsService();
    var engine = new EngineClient();
    if (engine.CliPath is null)
    {
        MessageBox.Show(Loc.T("app.nocli"), "Earshot", MessageBoxButton.OK, MessageBoxImage.Error);
        ExitApp(1);
        return;
    }
```

6. Sem o `earshot.exe` ao lado, o app não consegue gravar nada: ele diz "Reinstale o Earshot" e sai (`ExitApp`
   também libera o papel de janela).

```csharp
    if (!TryLoadSettings(settings))
    {
        ExitApp(1);
        return;
    }

    if (!settings.Exists)
    {
        ShowSetup(settings, engine);
        return;
    }
```

7. Um `config.json` quebrado (JSON inválido) é explicado, e o app oferece abri-lo no editor padrão. O app **não** o
   substitui em silêncio pelos padrões: isso descartaria as configurações do usuário.
8. Nenhum `config.json` quer dizer primeira execução: a janela de configuração inicial.

```csharp
    if (!engine.IsRunning)
    {
        // The recorder normally starts with Windows; when it is not running, opening the app starts it.
        _ = Task.Run(engine.Start);
    }

    ShowMain(settings, engine);
}
```

9. Iniciar o gravador pode levar até 20 s (`EngineClient.Start` espera pela trava dele). Isso roda numa thread do
   pool, então a janela aparece na hora e mostra "Iniciando…" até o gravador publicar seu status.

### Os outros métodos

| Método | O que faz |
|---|---|
| `TryLoadSettings(settings)` | `settings.Load()`; diante de `InvalidOperationException` (como o `ConfigStore` informa JSON inválido) mostra `app.badconfig` com Sim/Não; Sim abre o arquivo com `Shell.Open`. Devolve false. |
| `ShowSetup(settings, engine)` | Cria o `SetupViewModel` e a `SetupWindow` e a torna a `MainWindow`. No `Completed`, mostra a janela principal e **só então** fecha a janela de configuração, inicia o download do modelo dos resumos quando o usuário os pediu (3 GB, com o Earshot já em uso) e mostra o `Notice` da configuração, se houver (um assistente que não pôde ser conectado). No `Closed`, se não existe janela principal (o usuário fechou a configuração), sai com 0. |
| `ShowMain(settings, engine)` | Cria o `Notifier`, o `StatusMonitor(engine)`, o `MainViewModel`; liga `RestartAppRequested` (atualização) e `Preferences.ReopenRequested` (idioma) ao `Reopen`; navega para `EARSHOT_APP_PAGE`, ou então para a página pedida pelo ícone perto do relógio (`AppPageRequest.Take()`), e limpa essa variável; mostra a janela; fechá-la encerra o app. |
| `ClaimWindow()` | Veja abaixo. |
| `BringToFront()` | Primeiro, se o ícone perto do relógio pediu uma página (`AppPageRequest.Take()`, por exemplo `tasks` de um balão de tarefa), navega para ela. Depois restaura uma janela minimizada, `Show()`, `Activate()`, depois `Topmost = true; Topmost = false;` — um truque comum para forçar a janela acima das outras quando as regras de foco do Windows só fariam piscar o botão na barra de tarefas. |
| `Reopen(reason, page)` | Veja abaixo. |
| `ExitApp(code)` | `FrontWindow.Release()` e depois `Shutdown(code)`. |
| `OnUnhandledException` | `Log.Error`, uma caixa de mensagem com a mensagem da exceção, `e.Handled = true`. |

### ClaimWindow: o papel compartilhado de "janela do Earshot"

```csharp
private bool ClaimWindow()
{
    var handover = Environment.GetEnvironmentVariable(HandoverVariable) == "1";
    var dashboardClosing = FrontWindow.RequestClose();
    var wait = handover ? TimeSpan.FromSeconds(10) : dashboardClosing ? TimeSpan.FromSeconds(5) : TimeSpan.Zero;
    return FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), onCloseRequested: null, wait);
}
```

O `FrontWindow` (no Core) é um **mutex** nomeado mais dois **eventos** nomeados, `.Show` e `.Close`
([Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md)). Quem segura o mutex é "a janela do
Earshot".

- `RequestClose()` sinaliza o evento `.Close`. Só quem segura o mutex e registrou um handler de fechamento o escuta —
  o dashboard ao vivo da CLI faz isso; o app não. Devolve `true` se alguém escuta, ou seja, se há um dashboard
  aberto.
- A **espera** cobre uma janela que está no meio da saída: 10 s quando este processo *é* o substituto de uma janela
  mais antiga do app (aquela ainda está saindo), 5 s quando um dashboard acabou de ser chamado a fechar, e 0 nos
  outros casos (quem segura o mutex e não sai na hora é outra janela do app: peça a ela que venha para a frente).
- `TryClaim(bringToFront, onCloseRequested: null, wait)`. Passar `null` como handler de fechamento é deliberado: um
  segundo app não consegue fazer o primeiro fechar (o teste `TheAppDoesNotCloseWhenAskedToGiveWay` confere isso). O
  callback `bringToFront` roda na própria thread de segundo plano do `FrontWindow`, então é embrulhado em
  `Dispatcher.BeginInvoke` para chegar à thread de interface.

Quando o `TryClaim` falha, ele já chamou `AskToShow()`, então a janela aberta vem para a frente.

> ⚠️ **Atenção.** O `TryClaim` bloqueia a thread chamadora até que a thread que segura o mutex o tenha obtido ou a
> espera se esgote. Durante a inicialização isso não tem problema (nada está na tela ainda), mas é o motivo de os
> valores de espera serem pequenos.

### Reopen: substituindo a janela por um novo processo

```csharp
private void Reopen(string reason, string? page = null)
{
    if (_reopening || Environment.ProcessPath is not { } running)
    {
        return;
    }

    var exe = Executables.InstalledPath(running); // not the ".old" file this window still runs from

    _reopening = true; // the status is read twice a second: start the new window only once
    Log.Info(reason);
    var info = new ProcessStartInfo(exe) { UseShellExecute = false };
    info.Environment[HandoverVariable] = "1";
    if (page is not null)
    {
        info.Environment[PageVariable] = page;
    }

    FrontWindow.AllowAnyToTakeForeground();
    Process.Start(info);
    ExitApp(0);
}
```

Dois motivos para reabrir:

- **Depois de uma atualização.** O `MainViewModel` percebe que o gravador roda uma versão mais nova e que o arquivo
  do app no disco mudou (`AppUpdater.AppOnDiskIsNewer`), ou o usuário instalou uma atualização pelo rodapé. O
  processo em execução é o código antigo; só um processo novo roda o código novo.
- **Depois de uma troca de idioma.** Todos os textos foram lidos uma vez, quando a janela foi montada; o jeito
  correto mais simples de mostrar outro idioma é uma janela nova. O processo novo abre em `preferences`, onde o
  usuário estava.

Linha a linha:

- `Executables.InstalledPath(running)` — depois de uma atualização, o Windows ainda informa a imagem em execução
  como `earshot-app.exe.old` (ou `.old2`...). O substituto precisa iniciar o nome *instalado*, `earshot-app.exe`.
- `_reopening` — o `Refresh` roda a cada consulta de status (600 ms); sem a flag, uma saída lenta poderia iniciar
  várias janelas novas.
- `EARSHOT_APP_HANDOVER=1` faz o processo novo esperar até 10 s para que este libere o mutex.
- `AllowAnyToTakeForeground()` chama `AllowSetForegroundWindow(ASFW_ANY)`: o Windows só deixa um processo roubar o
  primeiro plano se o processo em primeiro plano permitir. Este processo está em primeiro plano (o usuário acabou
  de clicar), então repassa esse direito.
- `ExitApp(0)` libera o mutex e encerra.

---

## app.manifest e Earshot.App.csproj

O [`app.manifest`](../../../../src/Earshot.App/app.manifest) pede `asInvoker` (nunca elevado), declara Windows
10/11 e DPI por monitor v2 (explicado em
[WPF e MVVM → Por dentro: o manifest e o DPI](../02-fundamentals/08-wpf-and-mvvm.md#por-dentro-o-manifesto-e-o-dpi)).

[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj), as partes que importam:

```xml
<!-- Single-file publishing, like earshot.exe. WPF does not support trimming, so this one is not trimmed. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <!-- WPF's DirectWriteForwarder is a mixed (C++/CLI) assembly that cannot load from inside the bundle. -->
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
</PropertyGroup>
```

- **Single-file**: um único `earshot-app.exe` para baixar e substituir numa atualização. Veja
  [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md).
- **Sem trimming**: o WPF depende de reflection (XAML, bindings), que o trimmer não consegue acompanhar.
- **`IncludeAllContentForSelfExtract`**: normalmente um app single-file carrega os assemblies gerenciados direto do
  pacote. Um assembly de **modo misto** (código gerenciado + nativo, C++/CLI), como o `DirectWriteForwarder` do WPF,
  precisa ser um arquivo de verdade no disco, então tudo é extraído para uma pasta temporária no primeiro início.
- `ApplicationIcon` reaproveita o `favicon.ico` da CLI; `assets/favicon.png` é embutido como o recurso WPF
  `Assets/logo.png` (usado pelos ícones das janelas e pela página Sobre por meio de
  `pack://application:,,,/earshot-app;component/Assets/logo.png`).
- `InternalsVisibleTo Earshot.App.Tests` permite que os testes chamem membros `internal` como
  `ThemeService.Contrast`, `SetupViewModel.UseLabelsFor` e `AiViewModel.TestKey`.

---

## Controles

Pequenos controles personalizados usados por todas as páginas. A aparência deles fica no `Styles.xaml` (estilos
implícitos por tipo); o C# guarda as dependency properties e a acessibilidade.

### InverseBoolToVisibilityConverter e NotConverter

Arquivo: [`Controls/Converters.cs`](../../../../src/Earshot.App/Controls/Converters.cs).

| Classe | `Convert` | `ConvertBack` | Chave do recurso | Uso típico |
|---|---|---|---|---|
| `InverseBoolToVisibilityConverter` | `true` → `Collapsed`, senão `Visible` | `Visible` → `false` | `InverseBoolToVisibility` | O cartão de "nenhuma reunião ainda" quando `HasRecent` é false; "Obter chave" quando `Key.HasKey` é false |
| `NotConverter` | `value is not true` | o mesmo | `Not` | `IsEnabled="{Binding IsWorking, Converter={StaticResource Not}}"` na janela de configuração inicial |

Repare no `value is true`: um `null` (binding ainda não resolvido) conta como false, então o elemento fica visível /
habilitado em vez de lançar uma exceção.

### HelpButton

Arquivo: [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs). Acrescentado em `3bff4b4`
("a ? with clear help next to every option").

**O que é.** Uma subclasse de `Button` desenhada como um ícone "?" redondo (`HelpCircleOutline`). Ela mostra um
tooltip com o nome da configuração em negrito e o texto de ajuda dela. Pode ser aberta **repousando o mouse**,
**clicando** ou com **Tab + Enter/Espaço**, e fechada afastando o mouse, movendo o foco ou com **Esc**. Os leitores
de tela recebem o mesmo texto.

**Quem a usa.** O template do `SettingRow` (`InfoIcon`, ligado ao `Label` e ao `Info` da linha), a caixa de busca
da página Reuniões, o cabeçalho "Quem escreve" da página de IA e os cabeçalhos *Outras ferramentas*, *Projetos* e
*Prompt enviado ao agente* da página Tarefas com IA.

**Dependency properties.** `Title` (o nome da configuração) e `Text` (a ajuda). As duas têm `OnTextChanged`, que
chama `Build()`.

**Construtor, linha a linha.**

```csharp
// A tooltip set as ToolTip must keep StaysOpen = true (WPF refuses otherwise): it is closed below instead.
private readonly ToolTip _tip = new() { Placement = PlacementMode.Bottom };

public HelpButton()
{
    _tip.PlacementTarget = this;
    ToolTip = _tip;
    ToolTipService.SetInitialShowDelay(this, 150);
    ToolTipService.SetShowDuration(this, 60_000);
    LostKeyboardFocus += (_, _) => _tip.IsOpen = false;
    MouseLeave += (_, _) => _tip.IsOpen = false;
    PreviewKeyDown += (_, e) =>
    {
        if (e.Key == System.Windows.Input.Key.Escape && _tip.IsOpen)
        {
            _tip.IsOpen = false;
            e.Handled = true;
        }
    };
    Build();
}
```

- Um único objeto `ToolTip` é criado e guardado. Usar o mesmo objeto para o passar do mouse (o serviço de tooltips
  do WPF) e para o clique (`IsOpen = true` à mão) faz os dois mostrarem conteúdo idêntico.
- Atraso inicial de 150 ms (mais rápido que o padrão do WPF) e até 60 s na tela, para que uma ajuda longa possa ser
  lida.
- O comentário explica uma regra do WPF: um tooltip atribuído a `ToolTip` não pode ter `StaysOpen = false`; um
  teste (`AssertEveryRowHasHelp`) confere que `tip.StaysOpen` é true. O fechamento ao "clicar em outro lugar" é feito
  com `LostKeyboardFocus` no lugar disso.
- `Esc` fecha a dica e marca a tecla como tratada, para que ela não feche também um diálogo ou a janela.

```csharp
protected override void OnClick()
{
    base.OnClick();
    _tip.IsOpen = !_tip.IsOpen;
}
```

Um clique (ou `Enter`/`Espaço`, que o `Button` transforma em clique) alterna a dica.

**`Build()`**:

```csharp
var panel = new StackPanel();
if (Title is { Length: > 0 } title)
{
    panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
}

panel.Children.Add(new TextBlock { Text = Text ?? "", TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
_tip.Content = panel;
AutomationProperties.SetName(this, Title is { Length: > 0 } t ? $"{Loc.T("common.help")}: {t}" : Loc.T("common.help"));
AutomationProperties.SetHelpText(this, Text ?? "");
```

O conteúdo do tooltip é reconstruído sempre que `Title` ou `Text` mudam. Para os leitores de tela, o botão se chama
"Ajuda: *nome da configuração*" (para que uma lista de botões não diga "Ajuda, Ajuda, Ajuda") e o **texto de ajuda**
dele é a explicação da configuração.

**O estilo dele** (`Styles.xaml`, `TargetType="c:HelpButton"`): 22×22, círculo transparente, cor de destaque e
borda no passar do mouse/foco, e um **trigger de estilo que recolhe o botão quando `Text` é `null`** — uma linha sem
ajuda não mostra "?".

### IconLabel

Arquivo: [`Controls/IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs). Acrescentado em `11d758f`.

Um `Control` lookless (sem aparência própria) com três dependency properties: `Kind` (`PackIconMaterialKind`,
padrão `None`), `Text` (`""`) e `IconSize` (`14.0`). O template dele (`Styles.xaml`) é um `StackPanel` horizontal
com um `PackIconMaterial` e um `TextBlock`. O estilo define `Focusable=False` e `IsTabStop=False`: o **botão** que o
contém é a parada de Tab. O comentário de documentação diz "the button keeps its own accessible name": um botão cujo
conteúdo é um controle (e não uma string) não tem nome automático, então todo botão desse tipo define
`AutomationProperties.Name` no XAML (conferido por `AssertEveryButtonHasAName`).

### SettingRow

Arquivo: [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs). A acessibilidade dele foi
refeita pelo commit `f83b4a4` ("screen readers hear each setting's name: a setting row is a group
named after it, with what it does as help, and its control without text of its own takes the same name").

**O que é.** Um `ContentControl` para uma linha de um cartão de configurações. Propriedades:

| Dependency property | Padrão | Mostrada como |
|---|---|---|
| `Label` | `""` | O nome da configuração, em seminegrito, à esquerda |
| `Info` | `null` | O "?" (`HelpButton`) ao lado do nome; sem "?" quando `null` |
| `Description` | `null` | Uma linha curta em cinza sob o nome (um caminho, um estado); escondida quando `null` ou `""` |
| `Content` (herdada) | — | O controle à direita (chave, caixa de combinação, caixa numérica, botão...) |

O template (`Styles.xaml`) é um `Border` (linha divisória em cima) que contém um `Grid` de duas colunas: rótulo +
"?" + descrição à esquerda (`MaxWidth="330"`), o `ContentPresenter` à direita. Triggers do template recolhem o
`InfoIcon` quando `Info` é null e o `DescriptionText` quando `Description` é null ou vazio. Um trigger de estilo
remove a linha divisória na primeira linha de um cartão (`ItemsControl.AlternationIndex = 0`).

#### OnContentChanged: dando ao controle o nome da linha

```csharp
protected override void OnContentChanged(object oldContent, object newContent)
{
    base.OnContentChanged(oldContent, newContent);
    if (oldContent is DependencyObject old && BindingOperations.GetBinding(old, AutomationProperties.NameProperty)?.Source == this)
    {
        BindingOperations.ClearBinding(old, AutomationProperties.NameProperty);
    }

    if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
        string.IsNullOrEmpty(AutomationProperties.GetName(control)))
    {
        BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
    }
}
```

O problema: um `ComboBox` ou um `ToggleSwitch` não tem texto próprio. Um leitor de tela que caísse nele diria só
"caixa de combinação". O rótulo da linha, visualmente ao lado, não está ligado a ele.

1. Se o conteúdo **antigo** tinha um binding de nome criado por *esta linha*, remova-o (o conteúdo pode ser
   substituído).
2. Se o conteúdo **novo** é um controle, **e** não é um content control com texto próprio (um `Button` cujo
   `Content` é a string "Alterar…" já tem nome), **e** ninguém definiu um nome nele, ligue o
   `AutomationProperties.Name` dele ao `Label` da linha.

Usar um **binding** (e não uma cópia) faz o nome acompanhar o rótulo se o rótulo mudar; o teste troca um rótulo
para português e confere que o nome da caixa de combinação acompanha. A maioria das views também define um
`AutomationProperties.Name` explícito nos seus controles; um nome explícito nunca é sobrescrito.

#### SettingRowAutomationPeer: a linha como um grupo nomeado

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

Um **automation peer** é o objeto que o WPF entrega à UI Automation para descrever um elemento
([Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md)). O peer personalizado diz:

- **Nome**: um `AutomationProperties.Name` explícito, se definido; senão o `Label`.
- **Texto de ajuda**: um explícito; senão o `Info` (o texto do "?"); senão a `Description`.
- **Tipo de controle**: `Group` — um leitor de tela anuncia "Idioma das reuniões, grupo" ao entrar na linha, e
  depois o controle dentro dela.
- **Nome da classe**: `SettingRow`, útil para ferramentas de automação.

### PageHeader

Em `SettingRow.cs`. Um `Control` lookless com `Title` e `Text`. O template dele é o título da página
(`E.PageTitle`, 20 pt seminegrito) acima de uma descrição de uma frase. Toda página de configurações começa com um
(commit `d11ef56`, "every settings page opens with its name and what it is for"). `Focusable=False`.

### SettingsCard

Em `SettingRow.cs`. Um `ItemsControl` cujo construtor define `AlternationCount = int.MaxValue`. O template dele é um
`Border` de cartão arredondado em volta de um `ItemsPresenter`, com um `StackPanel` vertical como painel. Como os
filhos são `UIElement`s (`SettingRow`s), cada filho **é o seu próprio contêiner de item**, então recebe
`ItemsControl.AlternationIndex` diretamente — é assim que o estilo do `SettingRow` sabe que é o primeiro (índice 0)
e dispensa a linha de cima.

---

## Localização

### AppLanguage e LanguageChoice

Arquivo: [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs).

- `AppLanguage { English, Portuguese, Spanish }` — os idiomas que o app realmente fala.
- `LanguageChoice { System, English, Portuguese, Spanish }` — o que o usuário escolheu em Preferências (`System` =
  "Igual ao Windows"). Salvo no `app.json`.

Dois enums porque uma *escolha* (`System`) não é um *idioma*: `Loc.Resolve` transforma a primeira no segundo.

### Loc

Uma classe estática: o idioma atual, a busca dos textos e a cultura usada para datas e números. Todo o contexto em
[Localização e culturas](../08-concepts/localization-and-cultures.md).

```csharp
public const string Variable = "EARSHOT_LANG";

public static AppLanguage Language { get; set; } = Resolve(LanguageChoice.System);

public static CultureInfo Culture => CultureFor(Language);
```

**`Resolve` — quem vence:**

```csharp
public static AppLanguage Resolve(LanguageChoice choice) =>
    FromCode(Environment.GetEnvironmentVariable(Variable)) ?? choice switch
    {
        LanguageChoice.English => AppLanguage.English,
        LanguageChoice.Portuguese => AppLanguage.Portuguese,
        LanguageChoice.Spanish => AppLanguage.Spanish,
        _ => FromCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English,
    };
```

1. `EARSHOT_LANG=en|pt|es` (para testes e capturas de tela) vence tudo.
2. Depois, a escolha explícita do usuário.
3. Depois, o idioma de **exibição** do Windows (`CurrentUICulture`), se for um dos três.
4. Senão, inglês (um Windows em alemão recebe inglês: teste `WindowsInAnotherLanguageMeansEnglish`).

`FromCode` apara e passa para minúsculas (`" en "`, `"PT"` funcionam) e devolve `null` para qualquer outra coisa.
`Code` devolve o código de duas letras (`"pt"`), usado pela janela de configuração inicial para sugerir o idioma das
reuniões e pelas duas páginas de tarefas para escrever o prompt do agente no idioma do app quando o idioma das
reuniões não tem prompt padrão (`AgentHandoff.PromptLanguage`).

**`T` — um texto:**

```csharp
public static string T(string key)
{
    if (!Strings.Table.TryGetValue(key, out var text))
    {
        return key;
    }

    var value = Language switch
    {
        AppLanguage.Portuguese => text.Pt,
        AppLanguage.Spanish => text.Es,
        _ => text.En,
    };
    return value.Length > 0 ? value : text.En;
}
```

- Uma **chave que falta mostra a própria chave** ("home.titel" na tela) em vez de derrubar o app; um teste faz o
  build falhar antes (`EveryKeyUsedByTheAppIsTranslated`).
- Uma tradução vazia recorre ao inglês.

| Membro | O que faz |
|---|---|
| `F(key, args)` | `string.Format(Culture, T(key), args)` — marcadores como `{0}` formatados com a cultura do app |
| `Optional(key)` | O texto, se a chave existe *e* não está vazia no idioma atual; senão `null`. Usado nas descrições de modelos: `model.base` é vazio em inglês (no lugar dele é usada a descrição em inglês do catálogo), traduzido em pt e es |
| `CultureFor(language)` (privado) | Se a cultura de **formatos** do Windows (`CurrentCulture`) é do mesmo idioma (pt-PT, es-MX), usa-a; senão `pt-BR`, `es-ES` ou `en-US` |

### TExtension

`{l:T key}` e `{l:T key, Upper=True}` no XAML (os cabeçalhos de seção ficam em maiúsculas: "AJUDA"). A conversão
para maiúsculas usa `Loc.Culture`, e não a cultura invariante, porque as regras de maiúsculas variam conforme o
idioma. `ProvideValue` roda uma vez por elemento; veja [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md#xaml-marcação-que-vira-objetos).

### Strings

Arquivo: [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs). Uma classe
`internal static` com um único campo:

```csharp
public static readonly IReadOnlyDictionary<string, (string En, string Pt, string Es)> Table = new Dictionary<string, (string En, string Pt, string Es)>
{
    // ---- Navigation, banners and footer ----
    ["nav.title"] = ("Pages", "Páginas", "Páginas"),
    ["nav.home"] = ("Home", "Início", "Inicio"),
    // ...
```

593 entradas em seções (navegação, comuns, estados, uma por página, configuração inicial, detecção de tarefas). As
chaves são `pagina.coisa`; uma chave `.info` (são 92) é a ajuda por trás de um "?". As três traduções ficam **na mesma linha**,
então mudar uma aparece, na revisão, como uma mudança nas três.

| Prefixo | Entradas | Prefixo | Entradas |
|---|---|---|---|
| `tasks.*` (as duas páginas de tarefas) | 113 | | |
| `people.*` | 58 | `about.*` | 15 |
| `details.*` | 53 | `setup.*` | 58 |
| `recording.*`, `prefs.*` | 31 cada | `nav.*` | 14 |
| `files.*` | 29 | `state.*` / `model.*` | 12 / 11 |
| `ai.*` | 34 | `download.*` | 8 |
| `meetings.*`, `home.*` | 23 cada | `common.*` | 7 |
| `transcription.*` | 22 | `update.*`, `footer.*`, `banner.*`, `restart.*`, `phase.*`, `app.*`, `settings.*`, `language.*` | 31 juntos |
| `models.*` | 20 | | |

Algumas chaves são montadas em tempo de execução: `"prefs.accent." + accent`, `"details.tier." + tier`,
`"model." + name`, `"details.model." + name`, `"tasks.sensitivity." + value`, `"tasks.notify." + value`. O teste de localização encontra as chaves com uma regex sobre os
literais `Loc.T("...")`/`Loc.F("...")` e `{l:T ...}`, então essas chaves compostas não são cobertas por ele (veja
[E se...?](#e-se)).

---

## Serviços

### ThemeChoice, AccentChoice e AppPreferences

Arquivo: [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs). Acrescentado em
`d964d9e`.

- `ThemeChoice { System, Light, Dark }`.
- `AccentChoice { System, Blue, Teal, Green, Purple, Pink, Red, Orange, Graphite }`.
- `AppPreferences` — as preferências **do próprio app** (aparência e idioma), "kept apart from the recorder's
  configuration" (mantidas separadas da configuração do gravador): o gravador não tem uso para elas, e o
  `config.json` continua tratando só de gravação.

```csharp
private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

public ThemeChoice Theme { get; set; } = ThemeChoice.System;
public AccentChoice Accent { get; set; } = AccentChoice.System;
public LanguageChoice Language { get; set; } = LanguageChoice.System;

public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "app.json");
```

- Os enums são salvos **pelo nome** (`"Spanish"`, e não `3`): legível, e robusto se um enum ganhar um membro no meio
  (o teste `ChoicesAreRemembered` confere que o arquivo contém `"Spanish"`).
- O arquivo é o `app.json` em `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`, ou `EARSHOT_HOME`).
- `Load(path)` devolve os padrões quando o arquivo não existe **ou está danificado** (`JsonException`,
  `IOException`, `UnauthorizedAccessException`): uma preferência de aparência quebrada nunca pode impedir o app de
  abrir (teste `ADamagedFileMeansTheDefaults`).
- `Save(path)` cria a pasta e grava; diante de `IOException`/`UnauthorizedAccessException` só registra um aviso no
  log.

### AppUpdater

Arquivo: [`Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs). Introduzido em `e6dd80a`
("updating from the window goes through AppUpdater, the command line runs through EngineClient").

Uma classe estática com três funções.

| Membro | O que faz |
|---|---|
| `StartedFrom` (static readonly) | O `(LastWriteTimeUtc, Length)` do arquivo instalado do app **quando esta janela iniciou**. O construtor do `MainViewModel` o toca (`_ = AppUpdater.StartedFrom;`) para forçar o inicializador estático a rodar cedo, antes que uma atualização possa substituir o arquivo. |
| `CheckAsync(cli, updates)` | `new UpdateService(executablePath: cli).CheckAsync(repository, includePrereleases, AppInfo.ParsedVersion ?? 0.0, ...)` — pergunta ao GitHub Releases se há uma versão mais nova. Passa o caminho **da CLI** porque é a CLI que o `earshot update` vai substituir. Lança exceção quando não consegue perguntar (capturada por `MainViewModel.CheckUpdates`). |
| `InstallAsync(engine)` | `Task.Run(() => engine.RunCli("update"))` — a CLI faz o download, a conferência de SHA-256 e a troca dos arquivos dos dois programas. |
| `AppOnDiskIsNewer(recorderVersion)` | True quando o gravador informa uma versão mais nova que a desta janela **e** a marca do arquivo instalado do app é diferente de `StartedFrom`. |
| `Stamp()` (privado) | `FileInfo(Executables.InstalledPath(Environment.ProcessPath))` → `(LastWriteTimeUtc, Length)`, ou `null`. |

Por que uma marca e não a versão do arquivo? O comentário responde: *"Its version cannot be read from here: Windows
answers with the version of the image this window runs, even once an update replaced the file; a different file is
enough."* (A versão não pode ser lida daqui: o Windows responde com a versão da imagem que esta janela roda, mesmo
depois que uma atualização substituiu o arquivo; um arquivo diferente basta.) Exigir **as duas** condições evita
reabrir quando só a CLI foi atualizada (sem mudança no arquivo do app), o que entraria num loop eterno.

### DetailsService

Arquivo: [`Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs).

**O que é.** Um `ObservableObject` que escreve os **detalhes das reuniões** (assunto, tags, pessoas, resumo curto —
veja [Core details](core-details.md)) a partir do app, para reuniões antigas ou para uma reunião de novo. O gravador
os escreve sozinho depois de cada reunião nova; este serviço é para os botões do app. Uma instância é criada pelo
`MainViewModel` e **compartilhada** pela página Reuniões (uma reunião) e pela página Resumos com IA (todas as
reuniões), para que as duas vejam o mesmo `IsRunning` e o mesmo progresso.

| Membro | Significado |
|---|---|
| `IsRunning` (`[ObservableProperty]`) | Um lote está em andamento |
| `ProgressText` (`[ObservableProperty]`) | "Escrevendo detalhes: 3 de 18 reunião(ões)…" (`details.progress`), `null` quando ocioso |
| Evento `Described` | Disparado depois de cada reunião cujos detalhes foram escritos (a página Reuniões recarrega a lista) |
| `Ready(options, vault)` | `DetailsGenerator.Problem(options, vault) is null` — o modelo local está baixado, ou o provedor tem uma chave |
| `Cancel()` | Cancela o lote em andamento |

**`RunAsync(options, transcripts)`**, linha a linha:

```csharp
if (IsRunning || transcripts.Count == 0)
{
    return (0, 0, null);
}

IsRunning = true;
_cancel = new CancellationTokenSource();
var written = 0;
var failed = 0;
ProgressText = Loc.F("details.progress", 0, transcripts.Count);
```

Um lote por vez; uma segunda chamada enquanto está ocupado não faz nada.

```csharp
await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
{
    if (result.Details is null) { failed++; }
    else { written++; Described?.Invoke(result.TranscriptPath); }
    ProgressText = Loc.F("details.progress", written + failed, transcripts.Count);
}, _cancel.Token);
return (written, failed, null);
```

O callback roda depois de cada reunião. Como o Core não usa `ConfigureAwait(false)`, as continuações voltam para a
thread de interface que fez o await, então atualizar `ProgressText` e disparar `Described` ali é seguro.

```csharp
catch (OperationCanceledException) { return (written, failed, null); }
catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException or UnauthorizedAccessException)
{
    Log.Warning($"Could not write meeting details from the app: {ex.Message}");
    return (written, failed, ex.Message);
}
finally
{
    _cancel.Dispose(); _cancel = null; IsRunning = false; ProgressText = null;
}
```

Cancelar não é um erro. Falhas esperadas (o `llama-server` local não iniciou, o provedor demorou demais...) devolvem
a mensagem ao chamador, que a mostra. O `finally` sempre libera o serviço.

### IDialogs e Dialogs

Arquivo: [`Services/Dialogs.cs`](../../../../src/Earshot.App/Services/Dialogs.cs).

`IDialogs` é a única interface do app. Ela existe para que os testes possam responder perguntas sem uma tela
(`NoDialogs` em `tests/Earshot.App.Tests/Support/Fakes.cs` responde "não" e cancela os seletores).

| Método | Implementação em `Dialogs` |
|---|---|
| `ConfirmAsync(title, message, yes)` | `ShowMessageAsync` do MahApps **dentro** da `MetroWindow` principal, com `yes` e "Cancelar", **foco no Cancelar** (`DefaultButtonFocus = Negative`: Enter não confirma uma ação destrutiva por acidente), sem animações. Recorre a um `MessageBox` do Windows quando ainda não há `MetroWindow`. |
| `AlertAsync(title, message)` | O mesmo, com um único botão "OK". |
| `PickFolder(initial)` | O `OpenFolderDialog` do WPF (novo no .NET 8), começando em `initial` se existir. |
| `PickFile(filter)` | `OpenFileDialog` com `CheckFileExists = true`. |

### EngineClient

Arquivo: [`Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs).

**O que é.** A única porta do app para o gravador. Ele nunca grava; lê o que o gravador publica e envia a ele os
mesmos sinais que a CLI e o menu do ícone perto do relógio. Todos os membros são `virtual` para que os testes possam
substituí-lo (`StoppedEngine` devolve "não está rodando, sem CLI").

```mermaid
flowchart LR
    App["EngineClient (app)"] -- "Mutex.TryOpenExisting(trava Run)" --> Lock[("Local\\Earshot.Run")]
    App -- "StatusFile.Read()" --> Status[("status.json")]
    App -- "Sinaliza eventos nomeados: Stop, Pause, Skip, Retry" --> Rec["earshot run --background"]
    App -- "PauseState.Write / Clear" --> Pause[("arquivo de pausa")]
    App -- "Process.Start" --> Rec
    Rec -- "segura" --> Lock
    Rec -- "grava a cada segundo" --> Status
```

| Membro | Como |
|---|---|
| `BackgroundVariable = "EARSHOT_BACKGROUND"` | Marca o processo iniciado como o gravador em segundo plano (o mesmo que `BackgroundMode.Variable` na CLI) |
| `CliPath` | `Executables.FindCli()` — `EARSHOT_CLI` se definida e o arquivo existir, senão o `earshot.exe` ao lado do app, senão `null` |
| `IsRunning` | `EngineControl.IsRunningElsewhere()`: o mutex nomeado do gravador pode ser aberto? |
| `Status()` | `null` se não está rodando; senão `StatusFile.Read()`, e `null` também se o snapshot estiver **desatualizado** (mais velho que 5 s: o gravador travou ou morreu sem limpar) |
| `Start()` | Veja abaixo |
| `RunCli(params args)` | Roda o `earshot.exe` com os argumentos, sem janela, espera **até 10 minutos**, true se saiu com 0. Usado para `update` e `connect`. |
| `Stop()` | `!EngineControl.RequestStop() \|\| WaitUntilStopped(30 s)` — se ninguém escuta o "stop", ele já está parado (true) |
| `Restart()` | `Stop() && Start()` — para que configurações que exigem reinício passem a valer |
| `Pause(duration)` | Grava o horário até o qual pausar (`PauseState.Write`) e sinaliza o gravador para relê-lo |
| `Resume()` | Limpa o arquivo de pausa e sinaliza |
| `Skip()` | `EngineControl.RequestSkip()` — "Descartar": parar e apagar a reunião sendo gravada |
| `RetryFailed()` | `EngineControl.RequestRetry()` — transcrever de novo as reuniões que falharam |
| `IsBusy(status)` (estático) | Gravando, transcrevendo ou com reuniões na fila: um reinício agora interromperia trabalho |

**`Start()`**:

```csharp
var info = new ProcessStartInfo(cli)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(cli) ?? Environment.CurrentDirectory,
};
info.ArgumentList.Add("run");
info.ArgumentList.Add("--background");
info.Environment[BackgroundVariable] = "1";
try
{
    using var process = Process.Start(info);
    return process is not null && EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20));
}
catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start the recorder.", ex); return false; }
```

- `ArgumentList` (e não uma única string `Arguments`) evita bugs de aspas.
- `CreateNoWindow` + `EARSHOT_BACKGROUND=1`: a CLI inicia sem console e sabe que é o gravador em segundo plano (ela
  mostra só o ícone perto do relógio). Isso espelha `BackgroundMode.CreateStartInfo` na CLI.
- Ele não espera o processo *terminar* (ele roda por dias); espera até o gravador **segurar sua trava** (consultando
  por até 20 s), o que quer dizer que ele de fato iniciou.
- Descartar o objeto `Process` só libera o handle; o gravador continua rodando.

Como os sinais funcionam entre processos está explicado em
[Comunicação entre processos](../08-concepts/inter-process-communication.md).

### ModelSetup

Arquivo: [`Services/ModelSetup.cs`](../../../../src/Earshot.App/Services/ModelSetup.cs).

Baixa o que uma configuração precisa, "like the command line does" (como a linha de comando faz). A regra do *que*
é necessário fica no Core (`ModelRequirements.Missing`, commit `a224991` "one rule for which models a configuration
still needs"), para que o banner do app, a janela de configuração inicial e a CLI concordem.

| Membro | O que faz |
|---|---|
| `Missing(options)` | `ModelRequirements.Missing(options)`: Whisper e VAD quando transcreve, modelos de pessoas que falam quando faz diarização, o modelo de linguagem local quando este computador escreve os detalhes |
| `Step(options, model)` | O nome do passo informado com o progresso: o nome do modelo do Whisper, `"vad"`, `"diarization"` ou `"details"` |
| `DownloadModelAsync(options, model, progress, ct)` | Cria a pasta, `ModelDownloader.DownloadAsync` com um callback `(received, total)` transformado em progresso de 0–1 (só quando o tamanho é conhecido), registra no log |
| `DownloadMissingAsync(options, progress, ct)` | Para cada item que falta: informa o passo em 0, baixa (VAD, diarização, detalhes via `DetailsSetup.DownloadMissingAsync`, Whisper via `DownloadModelAsync`), informa o passo em 1. Cada informe é um `DownloadProgress(Step, Value, Received, Total)`; os bytes vêm no Whisper, o maior |

O progresso usa `IProgress<T>` / `Progress<T>`: um `Progress<T>` criado na thread de interface posta seus callbacks
de volta para a thread de interface, então a barra de progresso da janela de configuração inicial pode ser
atualizada a partir de um download rodando em qualquer thread.

### DownloadProblem e DownloadEstimate

Arquivos: [`Services/DownloadProblem.cs`](../../../../src/Earshot.App/Services/DownloadProblem.cs),
[`Services/DownloadEstimate.cs`](../../../../src/Earshot.App/Services/DownloadEstimate.cs).

A mensagem de uma exceção vem em inglês ou no idioma do Windows e diz o que quebrou, não o que fazer. `Describe(ex)` a
registra no log e devolve uma frase no idioma do app: o servidor recusou (com o código dele), sem conexão (também para
`DownloadInterruptedException`), um arquivo danificado, disco cheio, um arquivo em uso, ou um arquivo que não pôde ser
salvo. `Is(ex)` separa um download que falhou de um bug, que continua aparecendo. A configuração inicial, a página de
modelos, a página de IA e o download do rodapé usam a mesma coisa.

`DownloadEstimate` guarda os últimos 15 segundos de `(hora, bytes)` e divide o que falta por essa velocidade; nos dois
primeiros segundos não diz nada. `Describe` dá "faltam cerca de 5 min" ou "falta menos de um minuto", `Size` dá "1,1 GB" ou
"574 MB" com o separador decimal do idioma.

### SaveResult e SettingsService

Arquivo: [`Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs).

`SaveResult(bool Saved, IReadOnlyList<string> Errors, bool NeedsRestart)` — o que aconteceu com uma mudança.

O `SettingsService` "reads and writes the same configuration file as `earshot config set`" (lê e grava o mesmo
arquivo de configuração que o `earshot config set`). Ele guarda duas cópias das opções:

| Campo | Significado |
|---|---|
| `Options` | O que as páginas leem e editam (público, substituído ao recarregar) |
| `_saved` | Uma cópia profunda do que está no disco, para comparar e para desfazer |

```mermaid
flowchart TB
    E["Edit(edit)"] --> A["edit(Options)"]
    A --> V{"ConfigValidator.Validate(Options)"}
    V -- erros --> U["Options = Clone(_saved); Reloaded()"] --> R1["SaveResult(false, errors, false)"]
    V -- ok --> C["changed = LiveConfig.Changed(_saved, Options)"]
    C --> W["ConfigStore.Save(Options) (atômico)"]
    W --> S["_saved = Clone(Options)"]
    S --> R2["SaveResult(true, [], changed.Any(IsRestartOnly))"]
```

| Membro | O que faz |
|---|---|
| `Path`, `Exists` | O arquivo de configuração (`EARSHOT_CONFIG`, senão `%APPDATA%\Earshot\config.json`, ou `EARSHOT_HOME`) e se ele existe |
| `Load()` | `Options = store.Load()`; `_saved = Clone(Options)`; dispara `Reloaded` |
| `ReloadIfChanged()` | Carrega o arquivo; se `LiveConfig.Changed(onDisk, _saved)` está vazio, não faz nada. Um arquivo sendo gravado ou quebrado à mão (`InvalidOperationException`, `IOException`) é ignorado — "keep what we have" (fique com o que temos). Senão, `Load()`. Chamado toda vez que uma página é selecionada, para que uma mudança feita com `earshot config set` apareça. |
| `Save()` | Valida; com erros, devolve-os **sem tocar no arquivo**; senão calcula as chaves alteradas, salva, atualiza `_saved` e informa se alguma chave alterada só vale após reiniciar (`LiveConfig.IsRestartOnly`: `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`) |
| `Edit(edit)` | Aplica, `Save()`; se não salvou, restaura `Options` a partir de `_saved` e dispara `Reloaded`, para que toda página releia |
| `Preview(edit)` | Uma cópia com a mudança aplicada e os erros do validador, sem guardar nem salvar: é como a configuração inicial confere as respostas, e sabe o que baixar, antes de o `config.json` existir |
| `Clone` (privado) | Serializa com `ConfigStore.Serialize` e desserializa: uma cópia profunda usando exatamente as regras de JSON do arquivo |

O evento `Reloaded` é como o app inteiro se mantém consistente: o `SettingsPage` o assina com
`OnPropertyChanged(string.Empty)` (todo binding relê), o `TranscriptionViewModel` recarrega a lista de vocabulário,
o `HomeViewModel` recarrega as reuniões recentes, o `AiViewModel` recarrega suas seções, o `TasksViewModel` lê de
novo os arquivos de tarefas, o `TaskSettingsViewModel` recarrega projetos, ferramentas e botões de envio, o
`MainViewModel` atualiza os modelos.

### ThemeService

Arquivo: [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs). Do `d964d9e`: "Theme
and accent follow Windows' app mode and accent color (and change with them) until the user picks their own. Any
accent stays readable: the fill, the text on it and the accent as text keep WCAG AA contrast." (Tema e cor de
destaque seguem o modo de apps e a cor de destaque do Windows, e mudam com eles, até o usuário escolher os seus.
Qualquer cor de destaque continua legível: o preenchimento, o texto sobre ele e a cor de destaque usada como texto
mantêm contraste WCAG AA.)

**Estado.** `EarshotBlue = #1784B4`; `Presets` (Blue = azul do Earshot, Teal `#00838F`, Green `#2E8B57`, Purple
`#7B4FC9`, Pink `#C23B80`, Red `#C73E3A`, Orange `#C86A10`, Graphite `#5D6B7A`); `_current` (as preferências sendo
seguidas); `DarkCard = #2B2B2E` e `LightWindow = #F4F5F7` (copiadas das paletas, veja abaixo).

| Membro | O que faz |
|---|---|
| `IsDark(choice)` | `Dark` → true, `Light` → false, `System` → `WindowsUsesDarkApps()` |
| `AccentColor(choice)` | `System` → `WindowsAccent() ?? EarshotBlue`; um preset → a cor dele |
| `Apply(app, preferences)` | Veja abaixo |
| `AccentBrushes(accent, dark)` | As três cores de destaque, ajustadas para contraste |
| `Readable(color, toward, against)` | Mistura `color` em direção a `toward` em passos de 5 % até o contraste ser ≥ 4.5 |
| `IsPalette(uri)` | Este dicionário mesclado é o `Dark.xaml`/`Light.xaml` do Earshot? |
| `Contrast(a, b)`, `Luminance(color)` | Fórmulas do WCAG 2 |
| `Mix(color, with, amount)` | Mistura linear por canal, arredondada |
| `Follow(app, preferences)` | Assina uma vez as mudanças de preferência do Windows |
| `WindowsUsesDarkApps()` | Registro `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, `AppsUseLightTheme == 0` |
| `WindowsAccent()` | Registro `HKCU\Software\Microsoft\Windows\DWM`: `AccentColor` (ABGR), senão `ColorizationColor` (ARGB), senão `null` |

**`Apply`, linha a linha:**

```csharp
var dark = IsDark(preferences.Theme);
var accent = AccentColor(preferences.Accent);
var theme = ThemeManager.Current.AddTheme(RuntimeThemeGenerator.Current.GenerateRuntimeTheme(dark ? "Dark" : "Light", accent)!);
ThemeManager.Current.ChangeTheme(app, theme);
```

1. O MahApps/ControlzEx monta um tema completo (todos os pincéis próprios do MahApps) a partir de uma base
   (`Dark`/`Light`) e de qualquer cor, e o troca na aplicação. Isso recolore os controles do MahApps (chaves, caixas
   de combinação, anéis de progresso).

```csharp
var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/earshot-app;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
var merged = app.Resources.MergedDictionaries;
var old = merged.FirstOrDefault(d => IsPalette(d.Source));
if (old is not null) { merged[merged.IndexOf(old)] = palette; }
else { merged.Insert(0, palette); }
```

2. A paleta própria do Earshot substitui a anterior **na mesma posição**. `IsPalette` precisa reconhecer as duas
   grafias: o `App.xaml` a chama de `"Themes/Dark.xaml"` (relativo), uma troca posterior usa o URI `pack://`
   completo. O commit `d964d9e` anota "Switching theme now replaces the palette App.xaml loads"; o teste
   `ThePaletteIsFoundHoweverItIsNamed` lê o `App.xaml` de verdade para manter os dois em sincronia, e
   `The_palette_follows_the_theme` confere que exatamente uma paleta está mesclada.

```csharp
foreach (var (key, color) in AccentBrushes(accent, dark))
{
    var brush = new SolidColorBrush(color);
    brush.Freeze();
    app.Resources[key] = brush;
}

Follow(app, preferences);
```

3. Os pincéis de destaque vão **diretamente** para `app.Resources`, que é pesquisado *antes* dos dicionários
   mesclados; assim eles sobrescrevem os valores `E.Accent`, `E.AccentFill` e `E.OnAccent` dos arquivos de paleta.
   Toda view usa `DynamicResource`, então substituir a entrada recolore a janela aberta. `Freeze()` torna o pincel
   imutável e mais barato (sem rastreamento de mudanças, compartilhável entre threads).
4. `Follow` continua observando o Windows.

**`AccentBrushes`:**

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);
var text = dark ? Readable(accent, Colors.White, DarkCard) : Readable(accent, Colors.Black, LightWindow);
yield return ("E.AccentFill", fill);
yield return ("E.OnAccent", Colors.White);
yield return ("E.Accent", text);
```

| Chave | Usada para | Regra |
|---|---|---|
| `E.AccentFill` | Botões de destaque, o item selecionado da barra lateral, o selo "Em uso" | Escurecida até o texto **branco** sobre ela chegar a 4.5:1 |
| `E.OnAccent` | Texto sobre o preenchimento | Sempre branco |
| `E.Accent` | Cor de destaque usada *como texto ou ícone* na janela (texto do logo, links, bordas de foco, anéis) | Tema escuro: clareada até 4.5:1 contra o cartão mais escuro; tema claro: escurecida até 4.5:1 contra a janela mais clara |

Valores reais (calculados com as fórmulas do código): o azul do Earshot `#1784B4` tem só 4.20:1 contra o branco,
então o preenchimento vira `#167DAB` (um passo de 5 % em direção ao preto, 4.61:1). Como texto sobre cartões escuros
ele vira `#459DC3` (20 % em direção ao branco); sobre a janela clara, `#1577A2`. Um amarelo-claro `#FFD700` vira um
preenchimento de `#806C00`. A dedução passo a passo está em [Contraste de cores (WCAG)](../08-concepts/color-contrast-wcag.md).

**`Follow`:**

```csharp
var subscribed = _current is not null;
_current = preferences;
if (subscribed) { return; }

SystemEvents.UserPreferenceChanged += (_, e) =>
{
    if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle &&
        _current is { } current && (current.Theme == ThemeChoice.System || current.Accent == AccentChoice.System))
    {
        app.Dispatcher.BeginInvoke(() => Apply(app, current));
    }
};
```

- Assina **uma vez** por processo; as chamadas seguintes só substituem `_current`.
- O Windows informa uma mudança de modo de apps ou de cor de destaque como uma mudança de preferência `General` (ou
  `Color`/`VisualStyle`). Reaplicar só importa se alguma coisa segue o Windows.
- `BeginInvoke` porque o `SystemEvents` pode disparar o evento na thread dele.
- (`is A or B or C && ...` é interpretado como `(is A or B or C) && ...`: os combinadores de padrão têm precedência
  maior que `&&`.)

---

## Temas

### Dark.xaml e Light.xaml

[`Themes/Dark.xaml`](../../../../src/Earshot.App/Themes/Dark.xaml), [`Themes/Light.xaml`](../../../../src/Earshot.App/Themes/Light.xaml).
As mesmas 19 chaves nos dois, todas `SolidColorBrush`:

| Chave | Escuro | Claro | Usada para |
|---|---|---|---|
| `E.Window` | `#232325` | `#F4F5F7` | Fundo da janela |
| `E.Sidebar` | `#1E1E20` | `#ECEDF0` | Barra lateral, rodapé, barra de título |
| `E.Card` | `#2B2B2E` | `#FFFFFF` | Cartões |
| `E.CardBorder` | `#3A3A3E` | `#E0E2E6` | Bordas de cartões e campos, brilho da janela |
| `E.Divider` | `#343438` | `#ECEDF0` | Linhas entre as linhas; fundo do medidor |
| `E.Text` | `#ECECEE` | `#1F2328` | Texto principal |
| `E.SubText` | `#A3A3AA` | `#5C636E` | Texto secundário, ícones |
| `E.Header` | `#8E8E96` | `#6B7280` | Cabeçalhos de seção (AJUDA) |
| `E.Hover` | `#303034` | `#E4E6EA` | Fundo sob o mouse |
| `E.Accent`, `E.AccentFill`, `E.OnAccent` | `#12B9F8`, `#1784B4`, branco | `#0E9BD6`, `#1784B4`, branco | Sobrescritas na inicialização pelo `ThemeService` (veja acima) |
| `E.Input` | `#252528` | `#FFFFFF` | Caixas de texto, botões |
| `E.Recording`, `E.Working`, `E.Ok`, `E.Idle` | `#F0504A`, `#F5A524`, `#3CC47C`, `#8E8E96` | `#D93A33`, `#C98200`, `#1E9E5A`, `#8A9099` | Ponto de estado e ícones |
| `E.Banner`, `E.BannerBorder` | `#3A3220`, `#6B5A2A` | `#FFF6DD`, `#E8CF8A` | Banners e avisos |

`ThemeService.DarkCard` e `LightWindow` são cópias de `E.Card` (escuro) e `E.Window` (claro): o comentário diz isso,
e mudar um sem o outro quebraria a garantia de contraste.

### Styles.xaml

[`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml), 621 linhas. Tudo abaixo é compartilhado por
todas as páginas:

| Chave / alvo | Tipo | O que é |
|---|---|---|
| `BoolToVisibility`, `InverseBoolToVisibility`, `Not` | Conversores | Veja [Controles](#inversebooltovisibilityconverter-e-notconverter) |
| `E.SectionHeader`, `E.PageTitle`, `E.TextStyle`, `E.SubTextStyle`, `E.CardTitle`, `E.NoteText` | Estilos de `TextBlock` | Escala tipográfica: 11.5 / 20 / 13 / 12 / 14 / 12.5 pt |
| `c:PageHeader` | Estilo implícito + template | Título + uma frase |
| `E.CardStyle`, `E.BannerCard`, `E.Notice` | Estilos de `Border` | Cartão (cantos de 8 px), cartão de banner, caixa de nota suave |
| `E.PageBody` | Estilo de `StackPanel` | As mesmas margens (`24,6,24,24`) e `MaxWidth="780"` em todas as páginas |
| `E.Busy` | Estilo de `ProgressRing` | Anel na cor de destaque, recolhido enquanto `IsActive` é false |
| `c:IconLabel`, `c:SettingsCard`, `c:SettingRow`, `c:HelpButton` | Estilos implícitos + templates | Veja [Controles](#controles) |
| `E.NavItem` | Estilo de `ListBoxItem` | Entrada da barra lateral: título de seção opcional acima (`{Binding Section}`), fundo no passar do mouse, preenchimento de destaque quando selecionada |
| `E.Button`, `E.AccentButton`, `E.Tag`, `E.IconButton`, `E.LinkButton` | Estilos de `Button` | Cada um com seu próprio trigger de **foco pelo teclado** (`6aefd0d`); o botão de destaque desenha um anel *por dentro* na cor do texto, porque uma borda na cor de destaque não apareceria sobre o preenchimento de destaque |
| `ToolTip` (implícito) | `BasedOn MahApps.Styles.ToolTip` | `MaxWidth 380`, espaçamento interno e um `DataTemplate` para conteúdo `string` que **quebra linha** |
| `E.Toggle`, `E.Combo`, `E.TextBox`, `E.Number` | Estilos de controles do MahApps | Sem texto On/Off, 32 px de altura, cantos de 6 px, fundo `E.Input` |
| `E.ChoiceList`, `E.ChoiceCard`, `E.ChoiceRow` | Estilos de `ListBox` / item | Uma lista disposta na página; cartões com borda na cor de destaque e marca de seleção quando selecionados (provedor); linhas com um anel e um ponto parecidos com botões de opção (modelos) |
| `E.Meter` | Estilo de `ProgressBar` | Medidor de nível de 6 px, 0–1 |
| `E.ModelRow` | `DataTemplate` | Uma linha de modelo baixável: nome, tamanho, "Em uso", descrição, progresso, Baixar / Usar / marca de seleção |

---

## E se...?

| Situação | O que acontece |
|---|---|
| O app é aberto quando já está aberto | O `TryClaim` falha, a janela aberta é chamada para a frente (evento `.Show` → `BringToFront`), o processo novo sai. |
| O app é aberto enquanto o dashboard do terminal está aberto | `RequestClose()` faz o dashboard fechar (o gravador continua); o app espera até 5 s pelo papel. |
| O dashboard é aberto enquanto o app está aberto | O próprio `TryClaim` do dashboard falha e pede ao app que venha para a frente. O app nunca registra um handler de fechamento, então não pode ser fechado dessa forma. |
| Falta o `earshot.exe` ao lado do app | "O earshot.exe não foi encontrado junto do aplicativo. Reinstale o Earshot." e código de saída 1. `EARSHOT_CLI` pode apontar um build de desenvolvimento para uma CLI em outro lugar. |
| O `config.json` tem JSON inválido | Uma mensagem com o erro do parser, uma oferta de abrir o arquivo, código de saída 1. O arquivo não é sobrescrito. |
| O `config.json` é alterado pelo `earshot config set` com o app aberto | A próxima seleção de página chama `ReloadIfChanged()`; as páginas releem por meio do `Reloaded`. |
| Um valor digitado no app é inválido | O `ConfigValidator` o rejeita, o arquivo não é tocado, `Options` é restaurado, a página mostra o valor antigo e o rodapé diz "Este valor não foi salvo:" com a mensagem (em inglês) do validador. |
| A janela de configuração inicial é fechada durante o download | O `config.json` ainda não existe, então a próxima abertura mostra a configuração de novo e o download continua de onde parou. |
| O gravador morre ou trava | O `status.json` fica mais velho que 5 s, `Status()` devolve `null`; sem a trava, `IsRunning` é false e aparece o banner "O Earshot não está rodando" com um botão Iniciar. |
| Uma atualização substituiu o `earshot-app.exe` com a janela aberta | A janela continua rodando o código antigo a partir do `earshot-app.exe.old`. Quando o gravador (reiniciado na versão nova) informa uma versão mais nova e a marca do arquivo mudou, o `Reopen` inicia o arquivo instalado e sai. |
| O Windows passa para o modo escuro | Se o tema ou a cor de destaque seguem o Windows, `UserPreferenceChanged` → `Apply` na thread de interface; todo pincel `DynamicResource` se atualiza no lugar. |
| O Windows oferece uma cor de destaque muito clara ou muito escura | `AccentBrushes` a escurece ou clareia até chegar a 4.5:1; `AnyAccentStaysReadable` testa branco, preto, amarelo, azul-marinho e outras. |
| O `app.json` está danificado | Padrões (seguir o Windows), sem mostrar erro. |
| Um balão de tarefa perto do relógio é clicado | O ícone grava `tasks` com `AppPageRequest.Write` e abre o app. Uma janela nova navega para ela no `ShowMain`; uma já aberta, no `BringToFront`. O `Take()` apaga o arquivo, e um pedido com mais de um minuto é ignorado. |
| Falta uma chave de tradução | A própria chave é mostrada; `EveryKeyUsedByTheAppIsTranslated` falha na CI para chaves literais. As chaves compostas em tempo de execução (`prefs.accent.*`, `details.tier.*`) não são cobertas por esse teste. |
| Uma exceção escapa de um comando | `OnUnhandledException` a registra no log e mostra a mensagem; a janela continua aberta. |

## Configurações que afetam este módulo

**Preferências do app (`app.json`, não `config.json`):**

| Chave | Valores | Padrão | Aplicada |
|---|---|---|---|
| `Theme` | `System`, `Light`, `Dark` | `System` | Na hora (`ThemeService.Apply`) |
| `Accent` | `System`, `Blue`, `Teal`, `Green`, `Purple`, `Pink`, `Red`, `Orange`, `Graphite` | `System` | Na hora |
| `Language` | `System`, `English`, `Portuguese`, `Spanish` | `System` | A janela reabre em Preferências |

**Variáveis de ambiente** ([Variáveis de ambiente](../08-concepts/environment-variables.md)):

| Variável | Efeito aqui |
|---|---|
| `EARSHOT_LANG` | `en`/`pt`/`es`: sobrescreve a escolha de idioma e o Windows |
| `EARSHOT_CLI` | Caminho do `earshot.exe` que o app comanda (builds de desenvolvimento, testes) |
| `EARSHOT_HOME` | Realoca o `app.json`, o `config.json` e os nomes dos objetos do kernel (uma cópia de teste não enxerga a instalada) |
| `EARSHOT_CONFIG` | Caminho do `config.json` |
| `EARSHOT_APP_HANDOVER`, `EARSHOT_APP_PAGE` | Internas: definidas pelo `Reopen` para o processo substituto |
| `EARSHOT_BACKGROUND` | Interna: definida pelo `EngineClient.Start` para o processo do gravador |

**Chaves de `EarshotOptions` que os serviços leem:** `Updates.Repository` e `Updates.IncludePrereleases`
(`AppUpdater.CheckAsync`), `Details.*` e `Model.*` (`DetailsService`, `ModelSetup`). Quais chaves exigem reiniciar o
gravador é definido por `LiveConfig.RestartOnly` (acima); para elas o app mostra o banner "Algumas mudanças só valem
depois que o Earshot reiniciar."

## Testes

Todos em [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/). Veja também [Testes](../04-tests/01-tests.md).

| Classe de teste | Métodos | O que prova |
|---|---|---|
| `ThemeTests` | `EverythingFollowsWindowsUntilTheUserPicks`, `ChoicesAreRemembered`, `ADamagedFileMeansTheDefaults` | Padrões de `AppPreferences`, ida e volta com nomes de enum, arquivo danificado → padrões |
| | `AnyAccentStaysReadable` (8 cores × escuro/claro) | Preenchimento vs. texto branco e texto de destaque vs. fundo ficam ≥ 4.5:1 para qualquer cor de destaque |
| | `ContrastMatchesWcag`, `PresetAccentsAreTheirOwnColors` | A fórmula dá 21:1 para preto/branco e 1:1 para cores iguais; os presets são distintos |
| | `ThePaletteIsFoundHoweverItIsNamed` | `IsPalette` reconhece a paleta como o `App.xaml` de fato a nomeia, e a forma `pack://`; não o tema do MahApps |
| `LocalizationTests` | `EveryKeyUsedByTheAppIsTranslated` | Toda chave literal em `.xaml` e `.cs` existe em `Strings.Table` |
| | `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | Nenhum texto pt/es vazio (en só pode ficar vazio em `model.*`); `{0}`, `{1}`... batem entre os idiomas |
| | `EveryModelHasADescriptionInEveryLanguage`, `ModelDescriptionsFallBackToTheCatalogInEnglish` | `model.<name>` existe para todo modelo do catálogo; `Optional` devolve null em inglês |
| | `LanguageFollowsTheSwitch`, `LanguageCodes`, `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish` | `T`/`F` por idioma; chave que falta devolve a chave; `FromCode`; a ordem do `Resolve` |
| | `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Mensagens compostas não têm fragmentos em inglês nem espaços duplos (commit `95eeb31`) |
| `SettingsTests` | `AValidChangeIsSaved`, `AnInvalidChangeIsUndoneAndNotSaved`, `SomeChangesNeedARestart`, `ChangesMadeByTheCommandLineAreReloaded` | `SettingsService.Edit`, validação e desfazer, `NeedsRestart`, `ReloadIfChanged` |
| `EngineClientTests` | `Running_the_command_line_says_whether_it_ended_well`, `Without_the_command_line_nothing_runs`, `Installing_an_update_runs_earshot_update` | Códigos de saída do `RunCli` (com o `cmd.exe` no lugar do `earshot.exe`); `AppUpdater.InstallAsync` roda `update` |
| `FrontWindowTests` | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`, `TheAppDoesNotCloseWhenAskedToGiveWay` | A regra de uma janela só, com **nomes de objetos do kernel exclusivos dos testes**, para que um Earshot de verdade nunca seja tocado |
| `SetupDownloadTests` | `TheDownloadSaysHowMuchAndHowLong`, `EachProblemHasItsOwnWords` | `DownloadEstimate` e `DownloadProblem`, no idioma do app |
| `ExecutablesTests` | `AnUpdatedWindowFindsItsInstalledFile`, `FindsTheOtherProgramNextToIt` | `.exe.old`, `.exe.old2` → nome instalado (`.exe.older` não); o app e a CLI se encontram |
| `ViewsTests` | `The_palette_follows_the_theme`, `The_shared_styles_work` | Uma paleta depois do `Apply`; `E.Busy` se recolhe; `IconLabel` não é parada de Tab; **o `SettingRow` recebe o nome do seu rótulo com o `Info` como ajuda, a caixa de combinação dele recebe o rótulo como nome e acompanha uma mudança de rótulo, um botão "Alterar…" mantém suas palavras**; todo estilo de botão tem um trigger de foco pelo teclado |
| `TestSetup` | (inicializador de módulo) | Os logs vão para `%TEMP%\earshot-app-tests\logs`, não para a pasta do usuário (`e900061`) |

## Autoavaliação

1. Por que o app passa `onCloseRequested: null` para `FrontWindow.TryClaim`, enquanto o dashboard da CLI passa um handler?
   <details><summary>Resposta</summary>Só o dashboard deve ceder o lugar: abrir o app fecha um dashboard aberto.
   Sem handler de fechamento, o app nunca escuta o evento `.Close`, então um segundo app (ou qualquer outra coisa) não
   consegue fazê-lo fechar; em vez disso, um segundo app pede a ele que venha para a frente e sai.</details>
2. Depois de um `earshot update`, por que o app não pode simplesmente ler o recurso de versão do `earshot-app.exe`
   para saber que foi atualizado?
   <details><summary>Resposta</summary>O Windows responde com a versão da imagem que a janela está rodando, mesmo
   depois que o arquivo foi substituído. Por isso o `AppUpdater` compara a data e o tamanho do arquivo instalado com a
   marca tirada na inicialização, e também exige que o gravador informe uma versão mais nova.</details>
3. O usuário escolhe "Vermelho" como cor de destaque no modo escuro. Quais recursos mudam, e por que os controles
   abertos se atualizam?
   <details><summary>Resposta</summary>`ThemeService.Apply` gera de novo o tema de runtime do MahApps a partir do
   vermelho, mescla de novo o `Dark.xaml` no índice da paleta e grava novos pincéis congelados para `E.AccentFill`,
   `E.OnAccent` e `E.Accent` em `app.Resources` (ajustados para contraste). Todas as views referenciam os pincéis com
   `DynamicResource`, que é resolvido de novo quando a entrada é substituída.</details>
4. Uma configuração recebe um valor inválido. Percorra o que o `SettingsService` faz e o que o usuário vê.
   <details><summary>Resposta</summary>`Edit` aplica a mudança em `Options`, `Save` roda o `ConfigValidator`; há
   erros, então nada é gravado. `Edit` restaura `Options` a partir de `_saved` e dispara `Reloaded`; o
   `SettingsPage.Save` mostra "Este valor não foi salvo:" mais os erros no rodapé, e o `OnPropertyChanged` faz o
   controle mostrar o valor antigo.</details>
5. O que um leitor de tela anuncia quando o Tab chega à caixa de combinação de idioma de uma linha de configuração,
   e qual código faz isso acontecer?
   <details><summary>Resposta</summary>A linha é um `Group` com o nome do seu rótulo e o texto do "?" como ajuda
   (`SettingRowAutomationPeer`), e a caixa de combinação também recebe o nome do rótulo — seja pelo
   `AutomationProperties.Name` explícito no XAML, seja pelo binding que `SettingRow.OnContentChanged` acrescenta
   quando ela não tem nome.</details>
6. Por que `Loc.T` devolve a chave em vez de lançar uma exceção quando uma chave falta?
   <details><summary>Resposta</summary>Um texto que falta não pode derrubar uma janela na frente de um usuário;
   mostrar a chave torna o erro visível, e o teste `EveryKeyUsedByTheAppIsTranslated` pega as chaves literais antes
   da release.</details>
7. Por que o `EngineClient.Start` espera por `EngineControl.WaitUntilRunning` em vez de `process.WaitForExit`?
   <details><summary>Resposta</summary>O gravador foi feito para rodar por dias, então nunca termina; o que importa é
   que ele chegou ao ponto de segurar sua trava (ele de fato iniciou). A espera tem um teto de 20 s.</details>

# Páginas do app

[← Shell e serviços do app](app-shell-and-services.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Skill do agente →](agent-skill.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pastas: [`src/Earshot.App/ViewModels/`](../../../../src/Earshot.App/ViewModels/) e
[`src/Earshot.App/Views/`](../../../../src/Earshot.App/Views/)

```
src/Earshot.App/
├── ViewModels/
│   ├── Common.cs               ← Choice<T>, EngineKind, StatusMonitor (consulta o status.json), Notifier (toast + banner de reinício), IPageShown, SettingsPage
│   ├── MainViewModel.cs        ← NavItem, MainViewModel: barra lateral, página atual, rodapé, banners, atualizações, reabertura
│   ├── SetupViewModel.cs       ← AssistantChoice, SetupViewModel: primeira execução em três passos, com o download por trás; inicia o gravador
│   ├── HomeViewModel.cs        ← QueueItem, HomeViewModel: o que o Earshot está fazendo agora, fila, falhas, reuniões recentes
│   ├── MeetingsViewModel.cs    ← FoundLine, MeetingItem, MeetingsViewModel: lista e pesquisa de reuniões passadas
│   ├── RecordingViewModel.cs   ← iniciar com o Windows, gatilho, tempos, microfone, saída das outras pessoas, capturas de tela
│   ├── AppsViewModel.cs        ← os apps das reuniões: o nome com que cada um aparece, gravado ou ignorado; AppRow.cs é uma linha
│   ├── TranscriptionViewModel.cs ← transcrever ou não, idioma, ao vivo, vocabulário, prompt, VAD, filtros
│   ├── DownloadableModel.cs    ← classe base de uma linha de modelo: baixado / em uso / baixando, Baixar e Usar
│   ├── ModelsViewModel.cs      ← ModelItem, ModelsViewModel: modelos Whisper, GPU/CUDA, modelos de pessoas, downloads que faltam
│   ├── PeopleViewModel.cs      ← configurações de diarização e nomes no texto; hospeda o VoicesViewModel
│   ├── VoicesViewModel.cs      ← VoiceItem, VoicesViewModel: vozes conhecidas, ensinar a partir de uma reunião ou de um arquivo, remover
│   ├── AiViewModel.cs          ← LanguageModelItem, ProviderChoice, ApiModelChoice, AiState, KeyCheck, AiViewModel
│   ├── AiSections.cs           ← AiSection, ApiKeySection, ApiModelPicker, LocalModels, DescribeAllSection, AgentsSection
│   ├── AgentLink.cs            ← Claude ou Codex: conectado ou não, e o botão que muda isso
│   ├── TasksViewModel.cs       ← TasksState, TaskCard, SendButton, TaskMeeting, TasksStatus, TasksViewModel: os cards das tarefas detectadas
│   ├── TaskSettingsViewModel.cs ← ProjectRow, ToolRow, TaskSettingsViewModel: a página de configuração "Tarefas com IA"
│   ├── FilesViewModel.cs       ← pasta das transcrições, áudio guardado, retenção, configuração e logs
│   ├── PreferencesViewModel.cs ← AccentOption, PreferencesViewModel: idioma, tema, cor de destaque, avisos, atualizações, hook
│   └── AboutViewModel.cs       ← versão e links
└── Views/
    ├── MainWindow.xaml(.cs)    ← MetroWindow: barra lateral, banners, área da página, toast, rodapé
    ├── SetupWindow.xaml(.cs)   ← a janela da primeira execução; refaz o conteúdo quando o idioma muda
    ├── SetupView.xaml(.cs)     ← esse conteúdo: os três passos e a linha com o download e os botões
    ├── HomeView.xaml           ← card "Agora", fila, falhas, reuniões recentes
    ├── MeetingsView.xaml       ← pesquisa, período, lista de cards de reunião
    ├── RecordingView.xaml, TranscriptionView.xaml, ModelsView.xaml, PeopleView.xaml, FilesView.xaml,
    │   PreferencesView.xaml    ← páginas de configuração: PageHeader + cabeçalhos de seção + SettingsCards de SettingRows
    ├── AppsView.xaml           ← a página do AppsViewModel: uma linha por app (caixa do nome, chave) e "Ignorar outro app"
    ├── AiView.xaml(.cs)        ← resumos com IA; o code-behind cuida do PasswordBox da chave de API
    ├── TasksView.xaml          ← linha de estado, depois um bloco por reunião com seus cards de tarefa e botões de envio
    ├── TaskSettingsView.xaml   ← "Tarefas com IA": detecção, quem lê, para onde vão, outras ferramentas, projetos, prompt, velocidade
    └── AboutView.xaml          ← logo, versão, privacidade, links, créditos
```

O `*.xaml.cs` de toda página, exceto `AiView.xaml.cs`, contém apenas `InitializeComponent()`.

**Peças fora das pastas que participam:**

| Peça | Onde | Papel aqui |
|---|---|---|
| `SettingsService`, `EngineClient`, `DetailsService`, `ModelSetup`, `AppUpdater`, `IDialogs`, `ThemeService`, `AppPreferences` | [Shell e serviços do app](app-shell-and-services.md) | Os serviços que toda página usa |
| `SettingRow`, `SettingsCard`, `PageHeader`, `HelpButton`, `IconLabel`, `Styles.xaml`, `Loc`/`{l:T}` | [Shell e serviços do app](app-shell-and-services.md) | Os blocos de montagem de toda view |
| `StatusSnapshot`, `QueueEntry`, `TranscriptionProgress`, `PauseState` | [Core pipeline](core-pipeline.md) | O que o `StatusMonitor` lê |
| `TranscriptLibrary`, `MeetingFilter`, `MeetingEntry`, `RecentTranscripts` | [Core output](core-output.md) | Lista e pesquisa de reuniões |
| `VoiceLibrary`, `VoiceTeacher`, `VoiceLesson` | [Core diarization](core-diarization.md) | Página Pessoas |
| `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `CudaRuntime` | [Core transcription](core-transcription.md) | Página Modelos, primeira execução |
| `AgentConnector` | [Skill do agente](agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect) | Página Resumos com IA, primeira execução: o Claude ou o Codex está aqui, e conectado? |
| `ApiCatalog`, `ApiDetails`, `DetailsCatalog`, `DetailsSetup`, `DetailsGenerator` | [Core details](core-details.md) | Página Resumos com IA |
| `TaskStore`, `TaskFile`, `DetectedTask`, `AgentHandoff`, `TaskModels`, `TaskDetectionStatus` | [Detecção de tarefas](core-task-detection.md) | Páginas Tarefas e Tarefas com IA |
| `AudioDevices` | [Core audio](core-audio.md) | Lista de microfones |
| `StartupRegistration`, `Shell`, `ApiKeyVault`, `Executables` | [Core platform](core-platform.md) | Entrada de inicialização, abrir arquivos, chaves de API, caminho da CLI |
| `EarshotOptions`, `ConfigValidator`, `LiveConfig` | [Core configuration](core-configuration.md) | Toda configuração que as páginas editam |
| Testes | `tests/Earshot.App.Tests/` | `ViewsTests`, `StateTests`, `SettingsTests`, `DetailsTests`, `DownloadableModelTests`, `SetupTests`, `SetupDownloadTests`, `AgentLinkTests`, `LocalizationTests`, `TasksTests` |
| Manual do usuário | [`docs/manual.pt-BR.md`](../../../manual.pt-BR.md) | Uma seção por página (Início, Reuniões, Gravação, Apps, Transcrição, Modelos, Pessoas, Resumos com IA, Detecção de tarefas para Tarefas e Tarefas com IA, Arquivos, Preferências, Sobre) |

## Para que serve

> 📖 **Do zero:** [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md),
> [Data binding](../08-concepts/data-binding.md), [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md),
> [Acessibilidade e UI Automation](../08-concepts/accessibility-and-ui-automation.md).

O gravador (`earshot.exe run --background`) não tem tela própria além de um ícone perto do relógio (área de
notificação). Estas páginas dão a quem prefere cliques a um terminal tudo o que a CLI oferece: ver o que está
acontecendo, encontrar reuniões passadas, mudar qualquer configuração, baixar modelos, ensinar vozes, configurar os
resumos com IA, entregar a um agente de IA uma tarefa encontrada durante uma reunião. Cada página é um **view-model** (C#, testável sem tela) e uma **view** (XAML ligado a ele por
binding). As páginas nunca gravam e nunca conversam diretamente entre si: elas compartilham o mesmo
`SettingsService` (um `config.json`), o mesmo `StatusMonitor` (uma leitura do `status.json`) e o mesmo `Notifier`
(uma linha de mensagem).

## Como as páginas se ligam

O `MainViewModel` cria todas as páginas no seu construtor e as mantém enquanto a janela existir:

```mermaid
flowchart TB
    App["App.ShowMain"] --> MVM[MainViewModel]
    App --> Mon["StatusMonitor (DispatcherTimer 600 ms)"]
    App --> Not[Notifier]
    MVM --> Home[HomeViewModel]
    MVM --> Meet[MeetingsViewModel]
    MVM --> Rec[RecordingViewModel]
    MVM --> App2[AppsViewModel]
    MVM --> Tra[TranscriptionViewModel]
    MVM --> Mod[ModelsViewModel]
    MVM --> Ai[AiViewModel]
    MVM --> Tas[TasksViewModel]
    MVM --> TSe[TaskSettingsViewModel]
    MVM --> Peo[PeopleViewModel]
    MVM --> Fil[FilesViewModel]
    MVM --> Pre[PreferencesViewModel]
    MVM --> Abo[AboutViewModel]
    Peo --> Voi[VoicesViewModel]
    Peo -. "compartilha" .-> Mod
    Ai --> Sec["Key · Model · Local · All · Agents"]
    DS[DetailsService] --- Meet
    DS --- Sec
    Mon -- Updated --> MVM
    Mon -- Updated --> Home
    Mon -- Updated --> Tas
    Mon -- Updated --> TSe
```

E isto é o que acontece a cada 600 ms enquanto a janela está aberta:

```mermaid
sequenceDiagram
    participant T as DispatcherTimer (thread da UI)
    participant M as StatusMonitor
    participant E as EngineClient
    participant MV as MainViewModel
    participant H as HomeViewModel
    T->>M: Refresh()
    M->>E: IsRunning (abre o mutex do gravador)
    M->>E: Status() (lê o status.json, descarta se tiver mais de 5 s)
    M->>M: Running, Status, Kind mudaram
    M->>MV: Updated → Refresh(): rodapé, banners, checagem de versão
    M->>H: Updated → Refresh(): card de estado, medidores, fila, falhas
```

---

## Common.cs

Arquivo: [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs).

### Choice&lt;T&gt;

```csharp
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
```

Uma opção de uma lista suspensa: o valor salvo (`TriggerMode.Continuous`, `"pt"`) e o texto mostrado. As views
fazem o binding com `DisplayMemberPath="Label" SelectedValuePath="Value" SelectedValue="{Binding X}"`, então a
propriedade do view-model guarda o **valor** e a combo box mostra o **rótulo**. O override de `ToString()` é para
leitores de tela: um item de uma lista é anunciado pelo seu `ToString()` quando não tem outro nome. Por padrão,
records imprimem `Choice { Value = ..., Label = ... }`; o commit `d58126a` corrigiu listas que "liam cada item como
o seu tipo".

### EngineKind

`Stopped`, `Starting`, `Listening`, `Recording`, `Working`, `Paused` — os seis estados que a bolinha do rodapé e o
card da página Início mostram. É uma simplificação própria do app para o `EngineState` do gravador, somando a fila e
a pausa.

### StatusMonitor

"Lê o que o gravador publica, duas vezes por segundo, para todas as páginas." (O intervalo é de 600 ms, então na
verdade é um pouco menos que duas vezes por segundo.)

```csharp
public StatusMonitor(EngineClient engine, bool poll = true)
{
    _engine = engine;
    if (poll)
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
        _timer.Start();
    }
}
```

- `poll: false` é para os testes (`ViewsTests`), que não chamam nada por timer.
- Um `DispatcherTimer` dispara **na thread da UI**, então o `Refresh` pode alterar propriedades às quais as views
  estão ligadas.

```csharp
public void Refresh()
{
    Running = _engine.IsRunning;
    Status = Running ? _engine.Status() : null;
    OnPropertyChanged(nameof(Kind));
    Updated?.Invoke();
}

public static EngineKind Describe(bool running, StatusSnapshot? status) => (running, status) switch
{
    (false, _) => EngineKind.Stopped,
    (true, null) => EngineKind.Starting,
    (true, { State: EngineState.Recording }) => EngineKind.Recording,
    (true, { PausedUntil: not null }) or (true, { State: EngineState.Paused }) => EngineKind.Paused,
    (true, { TranscribingSession: not null }) or (true, { QueueLength: > 0 }) => EngineKind.Working,
    _ => EngineKind.Listening,
};
```

A **ordem** dos braços do switch é a prioridade: gravando vence pausado, pausado vence trabalhando. Rodando sem um
status recente é "Starting" (o gravador já segura o seu lock, mas ainda não escreveu o `status.json`). O teste
`StateTests.KindFollowsTheRecorder` cobre cada braço, inclusive "gravando com duas reuniões na fila continua sendo
Recording".

### Notifier

A linha de mensagem na parte de baixo da janela e o banner de reinício.

| Membro | Significado |
|---|---|
| `Message` | O texto mostrado; `null` esconde o toast (um `DataTrigger` em `{x:Null}` no `MainWindow.xaml`) |
| `IsError` | Ícone de alerta vermelho em vez de um check verde |
| `RestartPending` | Mostra o banner "Algumas mudanças só valem depois que o Earshot reiniciar" |
| `Info(msg)`, `Error(msg)` | Mostram a mensagem e (re)iniciam um `DispatcherTimer` de 6 segundos que limpa `Message` |

### IPageShown

```csharp
public interface IPageShown
{
    void OnShown();
}
```

"Uma página que se atualiza toda vez que é aberta." O commit `38016c0` trocou "um switch sobre os tipos de página"
por esta interface: o `MainViewModel.OnSelectedChanged` simplesmente chama `OnShown()` nas páginas que a
implementam. O teste `ThePagesThatShowWhatChangesAreBroughtUpToDateWhenOpened` fixa a lista: Início, Reuniões,
Pessoas, Transcrição, Modelos e IA implementam; Gravação, Arquivos, Preferências e Sobre não (elas só mostram
configurações, que o `Reloaded` já atualiza). Tarefas e Tarefas com IA também implementam (os arquivos de tarefas e
os apps instalados mudam fora das configurações); o teste não as lista.

### SettingsPage

A classe base de Gravação, Transcrição, Modelos, Pessoas, IA, Tarefas, Tarefas com IA, Arquivos e Preferências.

```csharp
protected SettingsPage(SettingsService settings, Notifier notifier)
{
    Settings = settings;
    Notifier = notifier;
    settings.Reloaded += () => OnPropertyChanged(string.Empty);
}

protected internal EarshotOptions O => Settings.Options;

protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}

protected internal void Save(Action<EarshotOptions> edit)
{
    var result = Settings.Edit(edit);
    if (!result.Saved)
    {
        Notifier.Error(Loc.T("settings.invalid") + " " + string.Join(" ", result.Errors));
    }
    else if (result.NeedsRestart)
    {
        Notifier.RestartPending = true;
    }
}
```

- `O` é um nome curto para "as opções sendo editadas", para que as propriedades se leiam como `O.Audio.KeepAudio`.
- `Set` usa `[CallerMemberName]`: no setter de `KeepAudio`, `property` vale `"KeepAudio"`.
- `Save` é separado e `protected internal` para que as seções da página de IA (que não são `SettingsPage`s) possam
  salvar através da página e dizer elas mesmas o que mudou.
- Em **qualquer** recarga (`Reloaded`, disparado também por uma edição inválida), `OnPropertyChanged(string.Empty)`
  faz todos os bindings da página lerem de novo.

---

## MainViewModel e MainWindow

Arquivos: [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs),
[`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml).

### NavItem

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

Uma entrada da barra lateral: uma chave estável (`"home"`, `"preferences"`, usada pelo `Navigate` e pelo
`EARSHOT_APP_PAGE`), o título traduzido, o ícone, o view-model da página e um pequeno título de seção opcional
mostrado acima dela (o título "CONFIGURAÇÕES" acima de Gravação, do `248f6ef`). `ToString()` devolve `Title` para que
um leitor de tela diga "Reuniões", e não o record (teste `The_main_window_shows_every_page_and_says_its_title`, do
`681388f`).

### MainViewModel

**Construtor.** Cria um `DetailsService` (compartilhado por Reuniões e IA), depois as treze páginas, depois `Pages`:

| Chave | Chave do título | Ícone | View-model | Seção |
|---|---|---|---|---|
| `home` | `nav.home` | `HomeOutline` | `HomeViewModel` | |
| `meetings` | `nav.meetings` | `History` | `MeetingsViewModel` | |
| `tasks` | `nav.tasks` | `ClipboardCheckOutline` | `TasksViewModel` (recebe o `StatusMonitor`) | |
| `recording` | `nav.recording` | `MicrophoneOutline` | `RecordingViewModel` | CONFIGURAÇÕES |
| `apps` | `nav.apps` | `ApplicationOutline` | `AppsViewModel` | |
| `transcription` | `nav.transcription` | `TextBoxEditOutline` | `TranscriptionViewModel` | |
| `models` | `nav.models` | `Chip` | `ModelsViewModel` | |
| `people` | `nav.people` | `AccountVoice` | `PeopleViewModel` (compartilha `Models`) | |
| `ai` | `nav.ai` | `CreationOutline` | `AiViewModel` | |
| `tasksettings` | `nav.tasksettings` | `RobotOutline` | `TaskSettingsViewModel` (recebe o `StatusMonitor` e o `IDialogs`) | |
| `files` | `nav.files` | `FolderOutline` | `FilesViewModel` | |
| `preferences` | `nav.preferences` | `CogOutline` | `PreferencesViewModel` | |
| `about` | `nav.about` | `InformationOutline` | `AboutViewModel` | |

Em seguida liga os eventos entre páginas:

```csharp
Meetings.TeachVoiceRequested += meeting =>
{
    Navigate("people");
    People.Load(meeting.Path);
};
settings.Reloaded += () => Models.Refresh();
_ = AppUpdater.StartedFrom; // read the app file's stamp now, before any update can replace it
monitor.Updated += Refresh;
Refresh();
```

**Propriedades.**

| Propriedade | Tipo | Significado |
|---|---|---|
| `Selected` | `[ObservableProperty]` | Página atual (two-way com o `ListBox.SelectedItem` da barra lateral) |
| `FooterState` | `[ObservableProperty]` | Título do estado atual ("Aguardando uma reunião") |
| `Kind` | `[ObservableProperty]` | Define a cor da bolinha do rodapé |
| `UpdateText`, `IsUpdating` | `[ObservableProperty]` | "Procurar atualizações" / "Procurando…" / "Instalando 0.1.36…" |
| `UpdateAvailable`, `UpdateAvailableText` | `[ObservableProperty]` | Mostram o banner "O Earshot 0.1.48 está disponível": o gravador achou (`StatusSnapshot.AvailableUpdate`) uma versão mais nova que esta janela |
| `ModelsMissing` | `[ObservableProperty]` | Mostra o banner dos arquivos que faltam |
| `ModelsText` | `[ObservableProperty]` | O texto dele: faltam arquivos para transcrever, ou falta só o modelo de linguagem dos resumos (gravar e transcrever já funciona), ou o que está baixando e quanto já foi |
| `ModelText` | calculada | O nome do modelo Whisper, ou "só gravação" quando a transcrição está desligada |
| `IsStopped` | calculada | Mostra o banner "O Earshot não está rodando" |
| `Version` | calculada | `"v" + AppInfo.Version` |
| `Monitor`, `Notifier`, `Home`...`Preferences`, `Pages` | só leitura | Expostas para os bindings (`Home.StartCommand`, `Notifier.Message`...) |

**`OnSelectedChanged`** recarrega o `config.json` se ele mudou no disco e chama `OnShown()` na página.

**Comandos.**

| Comando | O que faz |
|---|---|
| `NavigateCommand(key)` | `Navigate` é `public` e também um `[RelayCommand]`: as views o chamam com `CommandParameter="meetings"` via `RelativeSource AncestorType=Window`, e o `App` o chama com a página vinda do `EARSHOT_APP_PAGE` ou de um balão da bandeja (`AppPageRequest`, veja [Shell do app](app-shell-and-services.md#app)). Chaves desconhecidas não fazem nada. |
| `RestartEngineCommand` | Se o gravador está ocupado (`EngineClient.IsBusy`), pergunta antes ("Reiniciar agora encerra a gravação e retoma a transcrição em seguida"). Depois `Task.Run(Engine.Restart)`; `RestartPending` continua true se falhou. |
| `DownloadMissingCommand` | `Models.DownloadMissingAsync()` — o botão Baixar do banner. |
| `CheckUpdatesCommand` | Veja abaixo. |

**`CheckUpdates`:**

```csharp
var update = await AppUpdater.CheckAsync(cli, _settings.Options.Updates);
if (update is null) { Notifier.Info(Loc.T("footer.update.latest")); return; }
if (!await _dialogs.ConfirmAsync(Loc.T("update.title"), Loc.F("update.message", update.Version), Loc.T("update.yes"))) { return; }

UpdateText = Loc.F("footer.update.installing", update.Version);
if (!await AppUpdater.InstallAsync(Monitor.Engine)) { Notifier.Error(Loc.T("update.failed")); return; }

// The recorder switches to the new version when it restarts; then this window reopens as the new app.
if (Monitor.Running && !EngineClient.IsBusy(Monitor.Status)) { await Task.Run(Monitor.Engine.Restart); }
else if (Monitor.Running) { Notifier.Info(Loc.T("update.later")); }

RestartAppRequested?.Invoke();
```

A CLI (`earshot update`) instala os dois programas. Se o gravador está ocioso, ele é reiniciado na hora; se uma
reunião está sendo gravada ou transcrita, ele é deixado em paz ("O Earshot reinicia com a nova versão quando a
reunião atual terminar"). De um jeito ou de outro, a janela reabre como o app novo. `HttpRequestException`,
`IOException`, `InvalidOperationException` e `JsonException` viram uma mensagem "Não foi possível procurar
atualizações"; o `finally` restaura o link do rodapé.

**`Refresh()`** (a cada consulta do status):

```csharp
Kind = Monitor.Kind;
FooterState = HomeViewModel.Describe(Kind, Monitor.Status).Title;
RefreshModels(); // ModelsMissing and ModelsText
RefreshUpdate(); // UpdateAvailable and UpdateAvailableText
OnPropertyChanged(nameof(ModelText));
OnPropertyChanged(nameof(IsStopped));
if (Monitor.Status is not { } status || status.Version == _seenRecorderVersion) { return; }

_seenRecorderVersion = status.Version;
if (status.Version == AppInfo.Version) { return; }

var reopen = AppUpdater.AppOnDiskIsNewer(status.Version);
Log.Info(...);
if (reopen) { RestartAppRequested?.Invoke(); }
```

A checagem de versão roda uma vez para cada versão *nova* do gravador (`_seenRecorderVersion`), então uma diferença
é registrada no log uma vez, e não duas vezes por segundo. Reabrir exige as duas coisas: um gravador mais novo e um
arquivo do app que mudou (veja [AppUpdater](app-shell-and-services.md#appupdater)).

### MainWindow.xaml

Uma `MetroWindow` (920×800, mínimo 780×560) cuja barra de título e brilho usam os pincéis da paleta.

| Região | XAML | Ligada a |
|---|---|---|
| Templates das páginas | `<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>` ×12 | — |
| Estilo `E.StateDot` | `Ellipse` com `DataTrigger`s em `Kind` | Stopped/Starting/Paused cinza, Recording vermelho, Working laranja, senão verde |
| Barra lateral | `ListBox ItemsSource="{Binding Pages}" SelectedItem="{Binding Selected}"`, `ItemContainerStyle="{StaticResource E.NavItem}"`, `AutomationProperties.Name="{l:T nav.title}"` | Ícone e título usam o `Foreground` do `ListBoxItem` (branco sobre o preenchimento da cor de destaque quando selecionado) |
| Banners | Quatro `E.BannerCard`s | `IsStopped` + `Home.StartCommand`; `ModelsMissing` + `DownloadMissingCommand`; `Notifier.RestartPending` + `RestartEngineCommand`; `UpdateAvailable` + `CheckUpdatesCommand` |
| Página | `ContentControl Content="{Binding Selected.Page}"` | O template implícito escolhe a view |
| Toast | `Border` recolhido quando `Notifier.Message` é null; o ícone muda conforme `Notifier.IsError` | `Notifier` |
| Rodapé | Bolinha, `FooterState`, `ModelText` à esquerda; link `UpdateText` (`CheckUpdatesCommand`) e `Version` à direita | `MainViewModel` |

---

## SetupViewModel e SetupWindow

Arquivos: [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs),
[`Views/SetupWindow.xaml`](../../../../src/Earshot.App/Views/SetupWindow.xaml) e
[`Views/SetupView.xaml`](../../../../src/Earshot.App/Views/SetupView.xaml). Mostrada pelo `App` quando o
`config.json` não existe. Visão do usuário: a seção *A primeira vez* do manual.

A primeira execução, em três passos curtos (`Step` de 0 a 2). O reconhecimento de fala baixa em segundo plano a partir
do fim do primeiro, e "nada é salvo até tudo estar pronto: uma configuração fechada no meio volta na próxima vez, e o
download dela continua de onde parou".

| Propriedade | Valor inicial |
|---|---|
| **1. Idiomas** | |
| `UiLanguage` | O idioma do app (o do Windows). Mudá-lo salva o `app.json` e mostra a janela nesse idioma na hora |
| `Language` | O idioma falado nas reuniões: o do app até o usuário escolher um, e `"auto"` com o app em inglês, "o que o Windows fala em muitos computadores cujas reuniões são em outro idioma" |
| `Model`, `ModelDescription` | Em *Avançado*: `ModelRecommendation.ForThisComputer()`; `Models` lista todos os modelos do catálogo como `"name · size"` |
| `Diarization` | Em *Avançado*: `true` |
| **2. O assistente de IA** | |
| `Assistant`, `Assistants` | `none`: "um assistente que pode ler as reuniões nunca é presumido". Cards (`AssistantChoice`): Claude, Codex, ChatGPT, Outro e Nenhum; os dois primeiros dizem se estão neste computador |
| `AssistantText` | O que a escolha faz, dito antes de ser feito |
| `Summaries`, `SummariesText` | `false`; a nota avisa que baixa mais 3 GB e, sem uma placa de vídeo forte, que aqui é demorado |
| **3. O que fica guardado** | |
| `TranscriptsDir` | `options.Output.TranscriptsDir`; o `ChooseFolderCommand` abre um seletor de pasta |
| `AudioDays` | 30 (90, 365 ou 0 = para sempre) |
| `KeepTranscripts` | `true`; `false` ("o mesmo que o áudio") só pode ser escolhido quando o áudio é apagado (`CanDeleteTranscripts`) |
| `StartWithWindows` | `true` |
| **Embaixo de todo passo** | |
| `FooterText`, `IsDownloading`, `Progress`, `Error` | O que vai ser baixado, quanto já foi e quanto tempo falta ([`DownloadEstimate`](app-shell-and-services.md#downloadproblem-e-downloadestimate)), ou que está pronto |
| `IsWorking` | O último botão foi clicado: esperando o download, depois iniciando |

**`NextCommand`** inicia o download a caminho do passo seguinte; no último passo roda o `FinishAsync`:

1. `_settings.Preview(Apply)` confere as respostas. Erros são mostrados e param tudo aqui.
2. `DownloadSpeechAsync()`: espera o download em andamento, ou começa de novo quando ele falhou ou quando o modelo ou a
   escolha de separar quem falou mudou (o antigo é cancelado). Só baixa o que transcreve: os 3 GB dos resumos esperam a
   janela principal.
3. `_settings.Edit(Apply)` grava todas as respostas. **O `config.json` só é criado agora.**
4. Se `StartWithWindows`, `StartupRegistration.Enable(cli)` (a mesma entrada Run do `earshot startup enable`).
5. `Task.Run(_engine.Start)`; uma falha mostra "O Earshot não iniciou. Veja os registros".
6. Claude ou Codex, se escolhido e encontrado: `AgentLink.ConnectAsync` roda `earshot connect`. Se não der certo, a
   configuração não para: o `Notice` diz que a página Resumos com IA pode tentar de novo.
7. `Completed` → o `App` mostra a janela principal, fecha esta e, com `Summaries`, inicia aquele download.

Um download que falha passa pelo [`DownloadProblem`](app-shell-and-services.md#downloadproblem-e-downloadestimate):
"Falha no download: … Ele continua de onde parou". O botão volta a ficar utilizável e tenta mais uma vez.

**`Apply(options)`** grava idioma, modelo (e limpa `Model.Path`), pasta, `Details.Generate` e a retenção: `Days =
AudioDays`, gravações e MP3 apagados, textos só quando o usuário disse que sim. Depois, dois auxiliares estáticos:

- **`UseLabelsFor(options, language)`** (testado por `SetupTests`): se os três rótulos da transcrição ainda são os
  padrões em inglês, troca-os por `("Eu", "Outros", "Pessoa {n}")` para `pt` ou `("Yo", "Otros", "Persona {n}")` para
  `es`. Rótulos que o usuário já mudou são mantidos. O idioma é o das reuniões, ou o do app quando ele é detectado.
- **`UseAssistant(tasks, assistant, isInstalled)`**: os botões das tarefas detectadas (a detecção em si continua
  desligada). O assistente vira o botão principal; os botões do Claude e do Codex só aparecem para o escolhido e para os
  apps que estão neste computador; o ChatGPT entra como uma ferramenta que abre `https://chatgpt.com/?q={prompt}`.

**View.** A `SetupWindow` é uma `MetroWindow` redimensionável (700×650, nunca mais alta que a área de trabalho) cujo
conteúdo é uma `SetupView`. Os textos de `{l:T}` são lidos uma vez, então no `LanguageChanged` a janela coloca uma
`SetupView` **nova** no lugar, com o foco de volta na lista de idiomas (`FocusLanguage`); as respostas moram no view model
e ficam. A view tem o logo com "Passo 1 de 3", três `StackPanel`s dos quais um `DataTrigger` em `Step` mostra um, e uma
barra embaixo: `FooterText`, o medidor (visível enquanto `IsDownloading`), o erro em vermelho, *Voltar* e o
`E.AccentButton` "Continuar" / "Começar a usar" (`IsDefault="True"`, então Enter o aciona; desabilitado enquanto
`IsWorking`, assim como os passos). O último passo também lembra de avisar as pessoas da reunião que ela está sendo
gravada.

---

## HomeViewModel e HomeView

Arquivos: [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs),
[`Views/HomeView.xaml`](../../../../src/Earshot.App/Views/HomeView.xaml). Visão do usuário: manual, *Início*.

"O que o Earshot está fazendo agora (com os controles que agem sobre isso: pausar, descartar, iniciar), as reuniões
sendo transcritas e as últimas transcrições. Nenhuma configuração: elas ficam nas suas próprias páginas."

### QueueItem

`record QueueItem(string Title, string Detail, double Progress, bool IsActive)` — uma linha da fila de transcrição.
É um record para que `items.SequenceEqual(Queue)` compare por valor.

### Propriedades e comandos

| Membro | Significado |
|---|---|
| `StateTitle`, `StateDetail`, `Kind` | Vêm de `Describe(Kind, status, downloading)` |
| `MicLevel`, `SystemLevel` | Níveis de 0 a 1 vindos do status (os medidores "Você" e "Outros", mostrados durante a gravação) |
| `FailedCount`, `HasFailed`, `FailedText` | "2 reunião(ões) não puderam ser transcritas. O áudio foi guardado." |
| `LastTranscript` | `status.LastTranscript`, senão o arquivo mais novo da pasta das transcrições |
| `Queue`, `HasQueue` | `ObservableCollection<QueueItem>` |
| `Recent`, `HasRecent` | As cinco reuniões mais recentes (`RecentCount = 5`) como `MeetingItem`s |
| `IsRecording`, `IsPaused`, `IsStopped`, `CanPause` | Quais botões ficam visíveis |
| `PauseCommand` | `Engine.Pause(TimeSpan.FromHours(1))` |
| `ResumeCommand` | `Engine.Resume()` |
| `SkipCommand` | Confirma ("Descartar esta gravação?"), depois `Engine.Skip()` |
| `StartCommand` | "Iniciando o Earshot…", `Task.Run(Engine.Start)`, erro se falhou, `Monitor.Refresh()` |
| `RetryCommand` | `Engine.RetryFailed()` e "Transcrevendo de novo…" |
| `OpenLastTranscriptCommand`, `OpenTranscriptsFolderCommand` | `Shell.Open`, `Shell.OpenFolder` |

### Refresh, linha por linha

```csharp
private void Refresh()
{
    var status = _monitor.Status;
    Kind = _monitor.Kind;
    MicLevel = status?.MicLevel ?? 0;
    SystemLevel = status?.SystemLevel ?? 0;
    FailedCount = status?.Failed?.Count ?? 0;
    LastTranscript = status?.LastTranscript ?? RecentTranscripts.Latest(TranscriptsDir);
    (StateTitle, StateDetail) = Describe(Kind, status, Kind == EngineKind.Starting && IsDownloadingModel(_settings.Options));
    UpdateQueue(status);
    OnPropertyChanged(nameof(IsRecording));
    // ... IsPaused, IsStopped, CanPause, HasFailed, FailedText

    // A new transcript: show it in the list.
    if (LastTranscript != _recentFor)
    {
        _recentFor = LastTranscript;
        _ = LoadRecentAsync();
    }
}
```

- Os setters de `[ObservableProperty]` só disparam `PropertyChanged` quando o valor muda, então consultar a cada
  600 ms não provoca uma nova renderização a cada 600 ms.
- A lista de recentes é recarregada **só quando a última transcrição muda** (e quando a página é mostrada, e numa
  recarga das configurações).

**`UpdateQueue`** cria um `QueueItem` por entrada de `status.Queue`: título `"<start time> · <app>"`, detalhe
`"<phase> · about 3:20 left"`, progresso `0` quando está esperando, senão `TranscriptionProgress.Overall` (uma barra
única atravessando as fases de transcrição e diarização), e `IsActive` para a primeira entrada que não está
esperando. Se a nova lista é igual à antiga, não faz nada, e assim o `ItemsControl` não pisca.

**`Describe(kind, status, downloading)`** (internal static, usado também pelo rodapé): o título e o detalhe de cada estado, por
exemplo `("Recording · ms-teams", "1:02:05")`, `("Transcribing", "Meetings in line: 3")`, `("Paused", "Recording resumes at
15:30.")`, `("Waiting for a meeting", "Recording all the time (continuous mode).")`. O teste
`RecordingShowsTheAppAndTheTime` fixa esses textos em inglês. Enquanto o gravador inicia e falta o modelo Whisper dele, o
detalhe diz que está baixando o reconhecimento de fala, em vez de um "Iniciando…" vazio que dura minutos.

**`LoadRecentAsync`** lê até cinco reuniões numa thread do pool com
`TranscriptLibrary.List(dir, MeetingsViewModel.WithDetails(new MeetingFilter(Limit: 5), options))` e preenche
`Recent` depois do `await` (na thread da UI). Erros de disco deixam a lista vazia.

### HomeView.xaml

- **Card "AGORA"**: um círculo de 40 px (`Halo`, 18 % de opacidade) e um ícone cujo `Kind` e cor vêm de
  `DataTrigger`s em `Kind` (`EarHearing`, `PowerStandby`, `ProgressClock`, `Pause`, `RecordCircle`,
  `TextBoxEditOutline`); `StateTitle`/`StateDetail`; as duas barras `E.Meter` durante a gravação; os botões
  Descartar (durante a gravação), Pausar 1 h (`CanPause`), Retomar e Iniciar (com a cor de destaque). O conteúdo de
  cada botão é um `IconLabel` e cada um tem `AutomationProperties.Name`.
- **Card da fila** (quando `HasQueue`): um `ItemsControl` de título/detalhe/progresso.
- **Banner de falhas** (quando `HasFailed`) com "Tentar de novo".
- Botões "Abrir última transcrição" e "Abrir pasta das transcrições".
- **Reuniões recentes**: cabeçalho com "Ver todas" (um botão em forma de link que chama o `NavigateCommand` da janela
  com `meetings`), um card de estado vazio e um card que lista `Recent` com o truque do divisor na primeira linha
  (`AlternationCount="100000"`). Cada linha tem um botão de ícone "Abrir o resumo" quando a reunião tem um, e Abrir.

---

## MeetingsViewModel e MeetingsView

Arquivos: [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs),
[`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml). Visão do usuário: manual, *Reuniões*.

### FoundLine

`record FoundLine(string Where, string Text)` — uma linha encontrada: onde (`"00:12:31 Speaker 2"`, ou "Resumo"
quando o resultado estava no resumo do agente) e o seu texto.

### MeetingItem

Uma linha da lista (usada também pela página Início). Não é um `ObservableObject`: é recriada a cada carga, então
nada nela muda. É `partial` só por causa dos seus `[RelayCommand]`s.

| Membro | Valor |
|---|---|
| `Title` | O **assunto** dos detalhes da reunião, senão o título da janela que o app de reunião mostrava, senão o nome do app |
| `Detail` | `"<start> · <app>: <shown title> · <duration>"`, montado de forma a não repetir a informação que virou o título (veja o `switch` sobre `(Details?.Subject, Title)`) |
| `Lines`, `HasLines`, `MoreText` | Resultados da pesquisa, e "e mais N…" quando há mais ocorrências do que linhas mostradas |
| `HasSummary` | Existe um `.summary.md` de um agente ao lado da transcrição |
| `About`, `HasAbout` | O resumo curto dos detalhes |
| `Tags`, `HasTags`, `PeopleText`, `HasPeople` | Vêm dos detalhes |
| `DetailsSource` | Tooltip: quem escreveu os detalhes — um agente de IA, o modelo local (`qwen3.5-4b`) ou um provedor e modelo (`OpenAI (GPT) · gpt-…`) |
| `ToString()` | `Title, Detail, About` — o que um leitor de tela diz para a linha (`d58126a`) |
| `OpenCommand`, `RevealCommand`, `OpenSummaryCommand` | `Shell.Open`, `Shell.Reveal` (Explorer com o arquivo selecionado), abrir o resumo |

Testes: `DetailsTests.AMeetingShowsItsSubjectAndKeepsTheTitleTheAppShowed`, `AMeetingSaysWhichProviderWroteItsDetails`,
`ViewsTests.A_meeting_shows_what_the_agent_summary_says`.

### MeetingsViewModel

| Membro | Significado |
|---|---|
| `Query` (`[ObservableProperty]`) | Texto da pesquisa; `OnQueryChanged` → `LoadAsync(delay: true)` |
| `Period` | `"all"`, `"today"`, `"7d"`, `"30d"` (lista `Periods`); `OnPeriodChanged` → `LoadAsync()` |
| `IsLoading`, `IsEmpty`, `Summary` | Anel de carregamento, card vazio, "12 reunião(ões)" / "Encontrado em 3 reunião(ões)" |
| `Items` | `ObservableCollection<MeetingItem>` |
| `Details`, `CanDescribe`, `DescribeError` | O `DetailsService` compartilhado; se "escrever detalhes" pode rodar (não está rodando, provedor pronto) |
| `RefreshCommand`, `OpenFolderCommand` | Recarregar; abrir a pasta das transcrições |
| `SearchTagCommand(tag)` | Coloca a tag na caixa de pesquisa, entre aspas se tiver espaço (`"Progress Tracker"`) |
| `DescribeCommand(item)` | `Details.RunAsync(options, [item.Meeting.Path])`; mostra o erro ou "falhou" |
| `TeachVoiceCommand(item)` | Dispara `TeachVoiceRequested` → o `MainViewModel` abre Pessoas com aquela reunião |
| `WithDetails(filter, options)` (internal static) | `AgentDetails = ShowInList && FromSummary`, `LocalDetails = ShowInList` — ler os detalhes custa tempo de disco, então eles não são lidos quando a lista não os mostra (`DetailsTests.TheListReadsDetailsAsTheSettingsSay`) |

**`LoadAsync(delay)`**, o padrão de pesquisar enquanto se digita:

```csharp
_pending?.Cancel();
var cancel = _pending = new CancellationTokenSource();
try
{
    if (delay)
    {
        await Task.Delay(300, cancel.Token);
    }

    IsLoading = true;
    // ...
    var items = await Task.Run(() => query.Length > 0
        ? TranscriptLibrary.Search(dir, query, filter, linesPerMeeting: 3).Select(...).ToList()
        : TranscriptLibrary.List(dir, filter).Select(m => new MeetingItem(m, [], 0)).ToList(), cancel.Token);
    if (cancel.IsCancellationRequested) { return; }

    Items.Clear();
    foreach (var item in items) { Items.Add(item); }
    Summary = query.Length > 0 ? Loc.F("meetings.found", items.Count) : Loc.F("meetings.count", items.Count);
}
catch (OperationCanceledException) { }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Summary = ex.Message; }
finally
{
    if (_pending == cancel) { IsLoading = false; OnPropertyChanged(nameof(IsEmpty)); }
}
```

1. Cada tecla **cancela** a carga anterior e começa uma nova.
2. Uma pesquisa digitada espera **300 ms** (um *debounce*): digitar "budget" rapidamente roda uma pesquisa, não seis.
3. A pesquisa roda numa thread do pool; o token passado ao `Task.Run` só impede que uma tarefa ainda não iniciada
   comece — é a checagem de `IsCancellationRequested` depois do `await` que descarta um resultado que chegou tarde.
4. Só a carga **mais recente** desliga o anel de carregamento (`_pending == cancel`).
5. Limites: 50 reuniões para uma pesquisa, 200 para a lista simples.

A sintaxe da pesquisa (frases entre aspas, acentos ignorados) é a do `TranscriptLibrary`; veja
[Core output](core-output.md) e [Normalização de texto e busca](../08-concepts/text-normalization-and-search.md).

### MeetingsView.xaml

Um `Grid` com: o cabeçalho da seção; uma linha com o `TextBox` da pesquisa (`UpdateSourceTrigger=PropertyChanged`,
marca d'água, botão de limpar, nome e texto de ajuda para leitores de tela), um `HelpButton` que explica a sintaxe,
a `ComboBox` do período e um botão de ícone de pasta; depois um `DockPanel` com a linha de resumo, o progresso dos
detalhes (na cor de destaque, enquanto `Details.IsRunning`), o erro de descrição (escondido quando `null`), o anel de
carregamento, o card vazio e o `ListBox` das reuniões.

O `ListBox` usa um template de contêiner de item que é só um `ContentPresenter` com margem inferior (sem aparência
de seleção). Cada item é um card `E.CardStyle`: título e detalhe; botões de ícone "escrever os detalhes"
(`DataContext.DescribeCommand` do `ListBox`, visível quando `CanDescribe`), "abrir o resumo", "ensinar uma voz",
"mostrar na pasta" e "Abrir"; o resumo (tooltip = `DetailsSource`); as pessoas; as tags como botões `E.Tag` num
`WrapPanel` (clique = `SearchTagCommand`); as linhas encontradas como `Run`s, com o lugar na cor de destaque; e
"e mais N…".

Os comandos da *página* são alcançados de dentro de um template de item com
`{Binding DataContext.XCommand, RelativeSource={RelativeSource AncestorType=ListBox}}` e o próprio item como
`CommandParameter="{Binding}"`.

---

## RecordingViewModel e RecordingView

Arquivos: [`ViewModels/RecordingViewModel.cs`](../../../../src/Earshot.App/ViewModels/RecordingViewModel.cs),
[`Views/RecordingView.xaml`](../../../../src/Earshot.App/Views/RecordingView.xaml). Visão do usuário: manual,
*Gravação*. "Quando uma gravação começa e termina, o que é gravado, e capturas de tela durante uma reunião."

| Propriedade | Configuração | Controle |
|---|---|---|
| `StartWithWindows` | Não está no `config.json`: é a entrada `Run` em HKCU (`StartupRegistration.Enable(cli)` / `Disable()`), relida após cada mudança | Chave liga/desliga, desabilitada quando `CliAvailable` é false |
| `TriggerMode` | `Trigger.Mode` (`MicActivity` / `Continuous`) — **só vale após reiniciar** | Combo box |
| `StartSeconds`, `GraceSeconds`, `MinSessionSeconds` | `Trigger.*` (convertidos para `int`) | `NumericUpDown` 0–600, 0–600, 0–3600 de 5 em 5 |
| `CutAfterRelease` | `Trigger.CutAfterRelease` | Chave liga/desliga "Deixar essa espera fora da gravação" (`recording.cut`), logo abaixo de *Esperar antes de encerrar*, a espera de que ela trata |
| `Microphone` | `Audio.MicDevice` (`null` = o microfone do app de reunião, senão o padrão do Windows) | Combo box de `Microphones` |
| `CaptureSystemAudio` | `Audio.CaptureSystemAudio` | Chave liga/desliga |
| `FollowAppOutput` | `Audio.FollowAppOutput` (desligado = a saída padrão do Windows, como antes; ligado = a saída em que o app de reunião toca, acompanhada durante a chamada) | Chave liga/desliga "Usar a caixa de som ou o fone do app da reunião" (`recording.appoutput`, `recording.appoutput.info`), abaixo de *Gravar as outras pessoas* e desabilitada quando ela está desligada |
| `ScreenshotsEnabled`, `ScreenshotHotkey`, `ScreenshotSound` | `Screenshots.*` — **só valem após reiniciar** | Chave, caixa de texto, chave (as duas últimas desabilitadas quando as capturas estão desligadas) |

**A lista de microfones** (construtor). `SafeInputs()` lista os dispositivos de entrada com `AudioDevices.List()`,
devolvendo uma lista vazia se o COM falhar. `Microphones` é "O mesmo do app da reunião" (`recording.mic.default`) mais
cada dispositivo pelo nome. Um dispositivo definido pela CLI por **id ou parte do nome**
(`earshot config set Audio.MicDevice jabra`) é resolvido para o nome completo do dispositivo correspondente (`_configuredMic`); se nenhum corresponde (desconectado), ele é
**adicionado à lista, marcado** ("… (não encontrado)") em vez de parecer silenciosamente o padrão. O getter de
`Microphone` mapeia o valor configurado para essa entrada. Do `6894840`; teste
`AMicrophoneThatIsNotConnectedDoesNotLookLikeTheDefault`.

---

## AppsViewModel, AppRow e AppsView

Arquivos: [`ViewModels/AppsViewModel.cs`](../../../../src/Earshot.App/ViewModels/AppsViewModel.cs),
[`ViewModels/AppRow.cs`](../../../../src/Earshot.App/ViewModels/AppRow.cs),
[`Views/AppsView.xaml`](../../../../src/Earshot.App/Views/AppsView.xaml). Visão do usuário: manual, *Apps*.

**Quais apps aparecem** (`ShowApps`): os das transcrições, o que está sendo gravado agora, os que têm nome próprio e os
itens de `Trigger.IgnoredApps`; primeiro os gravados. O `LoadAsync` lê as transcrições quando a página é aberta, fora da
thread da interface. Áudio transcrito à mão está entre elas com o nome do *arquivo*, então um app só conta quando o
Windows se lembra dele para o microfone (`RegistryMicUsageSource.GetRemembered`) ou o `AppNames` o conhece.

| `AppRow` | Configuração | Controle |
|---|---|---|
| `Name` | `Output.AppNames`; vazio, ou o nome do próprio Earshot, tira o item | Caixa de texto |
| `IsRecorded` | Põe o app em `Trigger.IgnoredApps`, ou tira | Chave liga/desliga |
| `DecidedBy`, `CanSwitch` | Só leitura: um item mais amplo ("steam") ou `Trigger.OnlyApps` decide por este app, com a mesma regra do gravador (`MicActivityTracker.Matches`) | Linha abaixo do nome; a chave fica desabilitada |

O `IgnoreAppCommand` adiciona o que foi escrito em "Ignorar outro app". As linhas ficam no lugar depois de uma mudança,
para a que está sob o mouse não pular; a ordem é refeita quando a página é aberta.

---

## TranscriptionViewModel e TranscriptionView

Arquivos: [`ViewModels/TranscriptionViewModel.cs`](../../../../src/Earshot.App/ViewModels/TranscriptionViewModel.cs),
[`Views/TranscriptionView.xaml`](../../../../src/Earshot.App/Views/TranscriptionView.xaml). Visão do usuário: manual,
*Transcrição*.

| Propriedade | Configuração |
|---|---|
| `TranscribeMeetings` | `Transcription.Enabled` (desligado = "só gravação"); desabilita a maior parte da página |
| `Language` | `Transcription.Language`, de `Languages`: `auto` (🌐 detectar), pt, en, es, fr, de, it, ja, zh (cada um no seu próprio idioma) |
| `WhileRecording` | `Transcription.WhileRecording` (transcrição ao vivo) |
| `WhileRecordingOnBattery` | `Transcription.WhileRecordingOnBattery` | Chave liga/desliga "Continuar transcrevendo na bateria" (`transcription.live.battery`), logo abaixo de *Transcrever durante a gravação* e desabilitada quando ela está desligada (`TranscribesWhileRecording`) |
| `ModelName` | Só leitura: o nome do modelo, ou o nome do arquivo de um `Model.Path` personalizado; "Alterar…" navega para Modelos |
| `Vocabulary`, `NewTerm`, `AddTermCommand`, `RemoveTermCommand` | `Transcription.Vocabulary` (termos que puxam o Whisper na direção certa) |
| `InitialPrompt` | `Transcription.InitialPrompt` (vazio → `null`) |
| `UseVad` | `Model.UseVad` |
| `FilterHallucinations`, `RemoveEcho` | `Transcription.*` |

`Languages` é uma propriedade **estática**, para que o `SetupViewModel` reaproveite a mesma lista. Os termos do
vocabulário são comparados sem diferenciar maiúsculas de minúsculas; `Set(..., nameof(Vocabulary))` passa o nome da
propriedade explicitamente porque a mudança vem de um comando, não de um setter. `LoadVocabulary` copia a lista
configurada para a `ObservableCollection`; ele também roda no `settings.Reloaded`. `OnShown` atualiza `ModelName`
(o modelo pode ter mudado na página Modelos).

A view mostra o vocabulário como chips num `WrapPanel`, cada um com um pequeno botão de ícone "×"
(`DataContext.RemoveTermCommand` do `UserControl`), e `Enter` na caixa roda o `AddTermCommand` por meio de um
`KeyBinding`. Contexto sobre essas configurações: [Reconhecimento de fala com
Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md), [Alucinações e eco](../08-concepts/hallucinations-and-echo.md).

---

## DownloadableModel

Arquivo: [`ViewModels/DownloadableModel.cs`](../../../../src/Earshot.App/ViewModels/DownloadableModel.cs). Do
`4302bed` ("as linhas de modelo das páginas Modelos e Resumos com IA compartilham uma classe e um fluxo de
download").

Um `ObservableObject` abstrato para uma linha do template `E.ModelRow`. Subclasses: `ModelItem` (Whisper) e
`LanguageModelItem` (LLM local).

| Membro | Significado |
|---|---|
| `IsDownloaded`, `IsInUse`, `IsDownloading`, `Progress` | `[ObservableProperty]`; as três primeiras chamam `Changed()` nos seus hooks `On...Changed` |
| `CanDownload` | `!IsDownloaded && !IsDownloading` (botão Baixar) |
| `CanUse` | `IsDownloaded && !IsInUse` (botão Usar) |
| `IsReady` | `IsDownloaded && IsInUse` (o check verde: o modelo escolhido ainda pode estar esperando o download) |
| `Name`, `Description`, `Size` | Abstratos |
| `DownloadCommand`, `UseCommand` | Chamam os abstratos `DownloadThisAsync()` / `UseThis()` — "que a página dona da lista executa" |

**`RunDownloadAsync(model, download, notifier, refresh, downloaded)`** (internal static), o fluxo compartilhado:

```csharp
model.IsDownloading = true;
model.Progress = 0;
try
{
    await download(new Progress<double>(v => model.Progress = v));
    notifier.Info(Loc.F("models.downloaded", model.Name));
    downloaded?.Invoke();
}
catch (Exception ex) when (DownloadProblem.Is(ex))
{
    notifier.Error(Loc.F("models.download.failed", model.Name, DownloadProblem.Describe(ex)));
}
finally
{
    model.IsDownloading = false;
    refresh();
}
```

As falhas esperadas são explicadas e a linha é liberada; exceções **inesperadas** não são engolidas (teste
`OtherErrorsAreNotSwallowed`), mas a linha ainda assim é liberada e atualizada.

---

## ModelsViewModel e ModelsView

Arquivos: [`ViewModels/ModelsViewModel.cs`](../../../../src/Earshot.App/ViewModels/ModelsViewModel.cs),
[`Views/ModelsView.xaml`](../../../../src/Earshot.App/Views/ModelsView.xaml). Visão do usuário: manual, *Modelos*.

### ModelItem

`ModelItem(ModelInfo info, ModelsViewModel owner) : DownloadableModel` — `Name` e `Size` vêm do catálogo;
`Description` é o `model.<name>` traduzido ou o texto em inglês do catálogo; Baixar e Usar chamam o dono.

### ModelsViewModel

| Membro | Significado |
|---|---|
| `Models` | Um `ModelItem` por `ModelCatalog.Models` |
| `UseGpu` | `Model.UseGpu` |
| `CudaInstalled`, `CudaText` | Se o runtime CUDA está presente; senão "… (cerca de N MB)" a partir de `CudaRuntime.DownloadSize` |
| `InstallCudaCommand` | Inicia `earshot gpu install` **na sua própria janela de console** (`UseShellExecute = true`): "o download do CUDA é longo (~600 MB) e verboso" |
| `SpeakerModelsPresent`, `SpeakerModelsText`, `DownloadSpeakerModelsCommand` | Os modelos de pessoas (diarização) — **mostrados na página Pessoas**, mantidos aqui para que uma única classe seja dona de todos os downloads |
| `IsDownloadingExtras` | Um download que não é de Whisper está rodando (modelos de pessoas ou banner de "faltando"); um de cada vez (`4fa7d97`) |
| `ModelsFolder`, `OpenFolderCommand` | `ModelCatalog.Directory(Model)` |
| `Refresh()` | Para cada linha: baixado = o arquivo existe; em uso = nenhum `Model.Path` personalizado e o nome bate. Depois dispara as propriedades calculadas. Roda ao mostrar a página, depois de downloads e no `settings.Reloaded`. |
| `DownloadAsync(item)` | `RunDownloadAsync` com `ModelSetup.DownloadModelAsync` |
| `Use(item)` | Define `Model.Name`, limpa `Model.Path`, atualiza, "Usando …" |
| `DownloadMissingAsync()` | O banner: `ModelSetup.DownloadMissingAsync` com o `DownloadText` ("Baixando: … (40%)"), que o banner mostra até terminar |
| `DownloadFailed(what, error)` (internal static) | A mensagem de falha no idioma do app, sem nenhum fragmento em inglês (`95eeb31`); o `error` vem do `DownloadProblem.Describe` |

**View.** Cabeçalho; um card com um `ItemsControl` de `Models` usando o template compartilhado `E.ModelRow`; um card
*Velocidade* com a linha da GPU (botão de instalar o CUDA quando falta + chave) e a linha da pasta dos modelos; um
anel de carregamento ligado a `IsDownloadingExtras`.

---

## PeopleViewModel, VoicesViewModel e PeopleView

Arquivos: [`ViewModels/PeopleViewModel.cs`](../../../../src/Earshot.App/ViewModels/PeopleViewModel.cs),
[`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs),
[`Views/PeopleView.xaml`](../../../../src/Earshot.App/Views/PeopleView.xaml). Visão do usuário: manual, *Pessoas*.
Contexto: [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md).

### PeopleViewModel

"Tudo sobre quem disse o quê, num só lugar."

| Propriedade | Configuração |
|---|---|
| `Diarization` | `Transcription.Diarization`; **ligá-la** também começa a baixar os modelos de pessoas; atualiza `Voices` |
| `Speakers` | `Transcription.Speakers` (arredondado para int; 0 = automático, o validador aceita de 0 a 20) |
| `DiarizationThreshold`, `VoiceThreshold` | `Transcription.*` (arredondados para 2 casas decimais); faixa na view de 0.30 a 0.95 |
| `DiarizeMicrophone` | `Transcription.DiarizeMicrophone` |
| `MeLabel`, `OthersLabel`, `SpeakerLabel` | `Output.MeLabel`, `Output.OthersLabel`, `Output.SpeakerLabelTemplate` (sem espaços nas pontas) |
| `Voices` | Um `VoicesViewModel`; o seu evento `ModelsNeeded` inicia `Models.DownloadSpeakerModels()` |
| `Models` | O **mesmo** `ModelsViewModel` da página Modelos; quando o seu `SpeakerModelsPresent` muda, `Voices.Refresh()` |

`OnShown` e `Load(meetingPath)` recarregam as vozes e a lista de reuniões.

### VoiceItem

`record VoiceItem(string Name, string Detail)` — detalhe no estilo "Ana · 3 amostra(s) · adicionada em 04/12/2026".

### VoicesViewModel

| Membro | Significado |
|---|---|
| `Voices`, `HasVoices` | Vozes conhecidas, ordenadas pelo nome (`VoiceLibrary.Load()`) |
| `Meetings` | Até 60 reuniões recentes **cuja pasta de áudio ainda existe** (uma voz é aprendida a partir do áudio) |
| `Meeting`, `Speakers`, `Speaker` | A reunião escolhida; os rótulos de quem fala nela **exceto o usuário**; o rótulo escolhido |
| `Name`, `IsBusy`, `Result` | O nome da pessoa; anel de carregamento; o texto do resultado |
| `ModelsMissing`, `DiarizationOff` | Avisos mostrados na página |
| `Load(meetingPath)` | Preenche vozes e reuniões; seleciona `meetingPath` (vindo do "ensinar uma voz" de Reuniões) ou a primeira; avisa que "a gravação dessa reunião não foi guardada" quando aquela reunião não está na lista |
| `OnMeetingChanged` | Preenche `Speakers` com `VoiceTeacher.Speakers(path)` menos os rótulos que `VoiceTeacher.IsMe` reconhece; mantém selecionada a mesma pessoa quando a mesma reunião é recarregada |
| `LearnFromMeetingCommand` | `VoiceTeacher.FromTranscript(options, library, Name, path, speaker)` |
| `LearnFromAudioCommand` | Escolhe um arquivo `.wav/.mp3/.m4a/.aac/.wma/.mp4`, `VoiceTeacher.FromAudio(...)` |
| `RemoveCommand(voice)` | Confirma, `library.Remove(name)`, `Save()`, recarrega |
| `DownloadModelsCommand` | Dispara `ModelsNeeded` |
| `Describe(lesson)`, `Problem(lesson)` (internal static) | O resultado no idioma do app (veja abaixo) |

**`LearnAsync(teach)`**: confere que um nome foi digitado e que os modelos de pessoas existem, liga `IsBusy`, roda
`teach` numa thread do pool (`Task.Run`, ele calcula embeddings de voz), mostra `Describe(lesson)`, em caso de
sucesso exibe um toast e limpa o nome; erros de I/O e de dados mostram a sua mensagem; o `finally` recarrega as
listas mantendo a reunião selecionada.

**Por que `IsMe` importa** (`d785746`): depois que o usuário renomeou "Me" para "Eu", reuniões mais antigas ainda
tinham "Me" (e "Me / Speaker 1" quando o microfone era diarizado). A página oferecia "Me" como alguém a ensinar.
Agora `IsMe` reconhece o rótulo atual, os padrões e os rótulos de cada idioma (Me, Eu, Yo). Teste
`AnOlderMeetingDoesNotOfferTheUserAsSomeoneToTeach`.

**Mensagens no idioma do app.** `VoiceLesson` vem do Core com um `Error` em inglês (o texto da CLI) e um código
`VoiceProblem`. `Problem(lesson)` mapeia cada código para um texto traduzido; para `NoLines` e `NoSpeech`, ele
extrai o nome da pessoa de dentro das aspas da mensagem em inglês (`Quoted`). `Describe` compõe o texto de sucesso:
amostras aprendidas (das impressões de voz guardadas da reunião, ou N segundos de fala), um aviso de "pouca fala" e
"parece com X (0.82)" para vozes conhecidas parecidas. O teste `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage`
confere que todo `VoiceProblem` tem um texto.

### PeopleView.xaml

Quatro seções: *Quem falou* (chave de diarização; as linhas de número de pessoas, limiares e microfone desabilitadas
quando a diarização está desligada; a linha dos modelos de pessoas com um anel de carregamento e Baixar, ou um check
verde); *Nomes no texto* (três caixas de texto, limiar de voz); *Vozes que o Earshot conhece* (um aviso quando a
diarização está desligada, um card vazio ou a lista de vozes com um ícone de apagar por voz); *Ensinar uma voz*
(nome, reunião, pessoa + "Aprender", "Escolher arquivo…"; o card fica desabilitado enquanto `Voices.IsBusy`).
Embaixo: anel de carregamento e `Voices.Result`.

---

## AiViewModel e as seções de IA

Arquivos: [`ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs),
[`ViewModels/AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs),
[`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml),
[`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs). Visão do usuário: manual, *Resumos com IA*.
Contexto: [Modelos de linguagem, locais e por API](../02-fundamentals/05-language-models-local-and-api.md),
[Core details](core-details.md).

Histórico: o `248f6ef` deu aos resumos com IA uma página própria; o `fd3bf05` a tornou passo a passo ("escolha quem
escreve os resumos, depois a chave e o modelo"); o `c2bfd9b` dividiu a classe única da página em seções: "AiViewModel
guardava a chave, o modelo do provedor, os modelos locais, 'escrever todos' e os agentes numa só classe. Agora são
ApiKeySection (Key.\*), ApiModelPicker (Model.\*), LocalModels (Local.\*), DescribeAllSection (All.\*) e
AgentsSection (Agents.\*); a página fica com o provedor, o Generate e o estado."

### Tipos pequenos em AiViewModel.cs

| Tipo | O que é |
|---|---|
| `LanguageModelItem(LanguageModel, LocalModels)` | Uma linha `DownloadableModel` para um LLM local (descrição `details.model.<name>`, `SizeText`) |
| `ProviderChoice(Value, Label, Note, Icon)` | Um card de "quem escreve": este computador (`Laptop`) ou um provedor (`CloudOutline`); `ToString() => Label` |
| `ApiModelChoice(Id, Name, Note, Cost)` | Uma linha dos modelos do provedor: `From(ApiModel)` (nível "O mais capaz/Equilibrado/O mais barato" e "cerca de US$ X por hora de reunião") ou `Other()` (`Id = null`, "Outro modelo"); `IsCustom => Id is null` |
| `AiState` | `Off`, `NeedsSetup`, `Ready` — a linha de status no topo |
| `KeyCheck` | `None`, `Checking`, `Works`, `Failed` — o último teste da chave |

### AiViewModel (a página)

| Membro | Significado |
|---|---|
| `Providers` | "Este computador", depois um card por `ApiCatalog.Providers` (4 no total nos testes: local + Anthropic, OpenAI, Google) |
| `Provider` | `Details.Provider` (valores desconhecidos são lidos como local). Definir salva, fecha a caixa da chave, esquece o "Outro modelo", atualiza e, se os detalhes estão ligados mas não prontos, diz o que fazer |
| `ApiProvider`, `UsesApi`, `UsesLocal` | O provedor escolhido ou `null` |
| `ConnectTitle`, `PrivacyText` | "Conectar Anthropic (Claude)"; o que é enviado e que isso pode custar dinheiro |
| `Generate`, `ShowInList` | `Details.Generate`, `Details.ShowInList` |
| `Ready`, `State`, `StateText` | `DetailsService.Ready(O, Vault)`; a linha "Ligado: a Anthropic escreve os resumos com o Claude Opus 5.5." ou o que está faltando |
| `IsContactingProvider` (`[ObservableProperty]`) | Um teste de chave ou "Carregar meus modelos" está em andamento (um de cada vez) |
| `Vault` | `ApiKeyVault` (Gerenciador de Credenciais do Windows); os testes passam o seu próprio nome de cofre |
| `TestKey`, `ListModels` (internal) | Delegates cujo padrão é `ApiDetails.TestAsync` / `ListModelsAsync`; os testes os substituem "para que nada seja enviado" |
| `Key`, `Model`, `Local`, `All`, `Agents` | As cinco seções. O `OnShown` também atualiza o `Agents`: as configurações do Claude ou do Codex podem mudar fora do app |
| `Refresh()` | Atualiza as linhas locais, a dica da chave, a lista de modelos do provedor; esquece o teste da chave quando é local; dispara as propriedades ligadas ao provedor |
| `OnStateChanged()` (internal) | Dispara `Ready`, `State`, `StateText` e `All.StateChanged()` |

No `settings.Reloaded`, rodam o `Reload()` de cada seção (`OnPropertyChanged(string.Empty)`) e o `Refresh()`.

### AiSection

```csharp
public abstract class AiSection(AiViewModel page) : ObservableObject
{
    protected AiViewModel Page { get; } = page;
    protected EarshotOptions O => Page.O;
    protected Notifier Notifier => Page.Notifier;
    internal void Reload() => OnPropertyChanged(string.Empty);

    protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
    {
        Page.Save(edit);
        OnPropertyChanged(property);
    }
}
```

A mesma ideia de `Set` do `SettingsPage`, mas salvando **através da página** (validação, banner de reinício e erros
ficam num só lugar). As views fazem o binding com um caminho que passa pela seção: `{Binding Key.KeyText}`,
`{Binding Model.ApiModels}`.

### ApiKeySection (`Key.*`)

"A chave do provedor de IA. Ela só é digitada na caixa de senha da página, só é guardada no Gerenciador de
Credenciais do Windows e só é mostrada pelos seus últimos caracteres ("…x9F2"); uma requisição minúscula a testa
(nenhuma reunião é enviada)." Veja [Gerenciador de Credenciais](../08-concepts/credential-manager.md).

| Membro | Significado |
|---|---|
| `KeyHint` | O final da chave salva (`Vault.TryHint`), ou `null`; o seu `On...Changed` dispara `HasKey`, `KeyText`, `ShowKeyBox`, `ShowSavedKey` e o estado da página |
| `IsEditingKey` | "Trocar" abriu a caixa por cima de uma chave salva |
| `HasKey`, `ShowKeyBox` (`!HasKey \|\| IsEditingKey`), `ShowSavedKey` | Qual parte do card aparece |
| `KeyText` | "Salva no Windows, terminada em …x9F2" ou onde conseguir uma chave |
| `KeyCheck`, `KeyCheckText` | Resultado do último teste, mostrado embaixo da chave |
| `SaveKeyAsync(key)` | Valida o formato (`ApiKeyVault.Problem`), `Vault.Save`, registra no log (sem a chave), fecha a caixa, atualiza a dica, "salva", e então **a testa na hora** |
| `CheckKeyCommand` | Lê a chave do cofre, `Page.TestKey(provider, model, key)` → Works ("funciona com o Claude Opus 5.5") ou Failed (a explicação do provedor) |
| `RemoveKeyCommand` | Confirma, `Vault.Remove`, esquece o teste, atualiza |
| `EditKeyCommand`, `CancelEditKeyCommand`, `OpenKeysPageCommand` | Abrir/fechar a caixa; abrir a página de chaves do provedor |
| `ReadKey(provider)` (internal) | `Vault.Read`, ou `null` com um toast de erro quando o Gerenciador de Credenciais falha (`Win32Exception`) |

### ApiModelPicker (`Model.*`)

| Membro | Significado |
|---|---|
| `ApiModels` | Os modelos mais conhecidos do provedor, depois "Outro modelo" (`Fill(provider)`) |
| `OtherModels` | Modelos que a chave pode usar e que não estão na lista conhecida ("Carregar meus modelos") |
| `ApiModel` | O ID do modelo em uso para este provedor (`Details.ApiModel(id)` / `SetApiModel`) |
| `SelectedApiModel` | O modelo conhecido que corresponde a `ApiModel`, ou a última linha ("Outro modelo") quando o ID não é conhecido **ou** o usuário escolheu "Outro modelo" (`_customPicked`) |
| `IsCustomModel`, `CustomModel` | Se "Outro modelo" está em uso; o ID digitado (usado assim que é definido) |
| `CostText` | "Cerca de US$ 0.10 por hora de reunião", ou "veja o preço deste modelo no site do provedor" para um modelo personalizado |
| `RefreshModelsCommand` | `Page.ListModels(provider, key)`, guarda os IDs que não estão na lista conhecida, toast "N modelos, M novos" |
| `Changed()` (internal) | Esquece um teste de chave terminado (era para outro modelo), dispara tudo, atualiza o estado da página |

O teste `AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` percorre o card inteiro: escolhe a Anthropic, vê três
modelos conhecidos mais "Outro modelo" com custos, rejeita `"not a key"`, salva uma chave (testada uma vez, a caixa
fecha, só `…Q7rT` aparece), troca de modelo (o resultado do teste é esquecido), escolhe "Outro modelo" e digita um
ID, carrega os modelos, confere que o `config.json` tem o provedor e o modelo **mas não a chave**, remove a chave e
volta para o local.

### LocalModels (`Local.*`)

Os modelos de linguagem que rodam neste computador (`DetailsCatalog.Models`) como linhas `LanguageModelItem`, e
`UseGpu` (`Details.UseGpu`). `DownloadAsync` instala primeiro o runtime do `llama.cpp` quando ele falta
(`DetailsSetup.InstallRuntimeAsync`), depois o modelo; depois de um download bem-sucedido, "o primeiro modelo baixado
é o que fica em uso, a não ser que já exista um em uso". `Use` define `Details.Model`.

### DescribeAllSection (`All.*`)

| Membro | Significado |
|---|---|
| `Service` | O `DetailsService` compartilhado (as mudanças no seu `IsRunning`/`ProgressText` disparam de novo o estado desta seção) |
| `CanDescribeAll` | Pronto e não rodando |
| `StatusText` | O progresso enquanto roda; senão, o que o botão faz ou o que está faltando |
| `DescribeAllCommand` | `TranscriptLibrary.WithoutDetails(dir, agentDetails: FromSummary)` numa thread do pool; nenhuma → "Todas as reuniões já têm detalhes"; senão `Service.RunAsync` e "Detalhes escritos para N reunião(ões); M falharam" ou o erro |
| `CancelCommand` | `Service.Cancel()` |

### AgentsSection (`Agents.*`)

`FromSummary` (`Details.FromSummary`: o `.summary.md` de um agente de IA conta como os detalhes da reunião), e depois quem
pode pesquisar as reuniões:

| Membro | Significado |
|---|---|
| `Claude`, `Codex` | Um `AgentLink` cada ([`AgentLink.cs`](../../../../src/Earshot.App/ViewModels/AgentLink.cs)): `IsFound`, `IsConnected`, `StatusText` ("Conectado", "Conectado só em: …", "Não conectado", "… não foi encontrado neste computador") e `ToggleCommand`, o botão *Conectar* / *Desconectar*. Com `IsPartial` (o Claude conectado no app e não no Claude Code, ou o contrário), *Conectar* faz o lugar que falta e um segundo botão, `DisconnectCommand`, desfaz o outro |
| `McpEntry`, `CopyMcpCommand` | Para outras ferramentas (Cursor, VS Code...): a entrada JSON do servidor MCP do Earshot, colocada na área de transferência |

O `AgentLink` só olha através do `AgentConnector`; para mudar alguma coisa ele roda `earshot connect <agente>`
(`--remove` para desconectar) sem janela, diz o resultado num toast e olha de novo. Veja
[Skill do agente](agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect) e
[JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md).

### AiView e seu code-behind

**Estrutura do XAML.** Cabeçalho; um card de status (ícone conforme `State`: sinal de menos cinza, check verde,
alerta laranja; `StateText`); card *Detalhes das reuniões* ("Escrever depois de cada reunião", "Mostrar na lista de
Reuniões", "Reuniões anteriores" com anel, Parar e o botão "Escrever detalhes"); cabeçalho "QUEM ESCREVE" com um
`HelpButton`; um `ListBox` com estilo `E.ChoiceList` + `E.ChoiceCard` num `UniformGrid` de duas colunas ligado a
`Providers`/`Provider`; depois **ou** o card do provedor (`UsesApi`) **ou** o card local (`UsesLocal`); depois
*Agentes de IA*.

O card do provedor: título e aviso de privacidade; passo 1, a linha "Chave de API" ("Obter chave ↗" quando não há
chave; Testar, Trocar e um ícone de apagar quando está salva); a linha da caixa de senha (visível quando
`ShowKeyBox`); o resultado do último teste (recolhido quando `KeyCheck` é `None`); passo 2, a linha "Modelo" com
custo e "Carregar meus modelos"; o `ListBox` dos modelos (`E.ChoiceRow`, no estilo de botões de opção). Dentro do
template de item, a linha "Outro modelo" contém uma **`ComboBox` editável** mostrada por um `MultiDataTrigger` só
quando a linha é a personalizada *e* está selecionada; o seu `Text` faz binding com
`DataContext.Model.CustomModel` do `UserControl` com `UpdateSourceTrigger=LostFocus`.

**Code-behind** ([`AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs)):

```csharp
private async void SaveKey_Click(object sender, RoutedEventArgs e)
{
    var key = KeyBox.Password;
    KeyBox.Clear();
    if (key.Length > 0 && Page is { } page)
    {
        await page.SaveKeyAsync(key);
    }
}
```

| Handler | Por que está no code-behind |
|---|---|
| `SaveKey_Click` | `PasswordBox.Password` não aceita binding. A chave é lida, a caixa é esvaziada **antes** de salvar, e a string vai direto para o cofre; nenhuma propriedade de view-model a guarda em momento algum. `async void` é a forma aceita para handlers de eventos. |
| `KeyBox_KeyDown` | Enter salva; Esc cancela ao trocar a chave |
| `ReplaceKey_Click` | Limpa, `EditKeyCommand`, depois foca a caixa com `Dispatcher.BeginInvoke(..., DispatcherPriority.Input)` — depois que o binding a deixou visível |
| `CancelKey_Click` | Limpa a caixa, `CancelEditKeyCommand` |
| `CustomModel_KeyDown` | Enter envia o ID digitado ao view-model na hora (`GetBindingExpression(ComboBox.TextProperty).UpdateSource()`) em vez de esperar a perda de foco |
| `CustomModel_SelectionChanged` | Escolher um ID de "Carregar meus modelos" atualiza o texto *depois* da seleção; envia com prioridade `Background` para que o texto novo seja o enviado |

---

## TasksViewModel e TasksView

Arquivos: [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs),
[`Views/TasksView.xaml`](../../../../src/Earshot.App/Views/TasksView.xaml). Visão do usuário: manual, *Detecção de
tarefas*. De onde vêm as tarefas (o detector, o `tasks.json`, os links): [Detecção de tarefas](core-task-detection.md).

"As tarefas encontradas na reunião em gravação e nas recentes, cada uma enviada ao app do Codex ou do Claude (ou a
uma ferramenta do usuário) só quando o usuário clica. As configurações ficam numa página própria ("Tarefas com
IA")." A página não edita nenhuma configuração: lê `TaskDetection.*` e grava só os arquivos de tarefas das reuniões.

### Tipos pequenos em TasksViewModel.cs

| Tipo | O que é |
|---|---|
| `TasksState` | `Off`, `NeedsSetup`, `Ready`, `Listening` — a linha de estado no topo das **duas** páginas de tarefas |
| `TaskCard(owner, filePath, meeting, task)` | Um `DetectedTask` como card. `Title` ("Tarefa marcada às 00:12:34" para uma marca do atalho ainda sem citação), `Meta` ("00:12:34 · pedida por Ana · Financeiro · encontrada 18 s depois"; "encontrada no fim" para uma tarefa da leitura final; "provável" para `Confidence == "medium"`), `Description`, `Quote` (entre aspas), `Questions` (uma linha "• " cada), `Folder`, `IsNew`, `IsDismissed`, `StateText` ("Enviada ao Codex às 10:32", `Enviada com "ChatGPT" às …` para uma ferramenta, "Descartada"). Comandos `CopyPrompt`, `Dismiss`, `Restore`. |
| `SendButton(Text, Tip, IsMain, Command)` | Um botão de envio: "Codex", "Claude" ou o nome de uma ferramenta, a dica "Enviar ao Codex" e se é o principal (o primeiro). Um card monta um por `SendTargets()` no construtor. |
| `TaskMeeting(owner, filePath, file, cards)` | As tarefas de uma reunião: `Title` (o título da janela, senão o app), `Subtitle` ("Agora · 3 tarefas", "Agora, detecção pausada · …", ou a data e a hora de início; ao vivo, o erro da última verificação), `IsLive` (estado diferente de `Done`), `HasNoTasks`, `Following` (two-way; desligar chama `SetPaused`) |
| `TasksStatus` (internal static) | `Problem(o)`: por que a detecção não pode rodar — transcrição desligada, sem chave de API do provedor ("salve na página Resumos com IA") ou o modelo local não baixado (`DetailsCatalog.Missing`); `null` quando pode rodar ou está desligada. `Describe(o, problem, status)`: `Off`; `NeedsSetup` com o problema; `Listening` quando `status.Tasks.State` é `listening`, `finishing`, `error` ou `paused`; senão `Ready`, com o ID do modelo (`TaskModels.ModelId`). |

### TasksViewModel (a página)

Um `SettingsPage` (pelo `O` e pelo `Notifier`) e um `IPageShown`.

| Membro | Significado |
|---|---|
| `Meetings`, `HasMeetings` | `ObservableCollection<TaskMeeting>` |
| `State`, `StateText` (`[ObservableProperty]`) | Vêm de `TasksStatus.Describe` |
| `OpenLink`, `CopyText`, `IsInstalled`, `CanOpenToolOverride` (internal) | Por padrão `AgentHandoff.Open`, `Clipboard.SetText`, `AgentHandoff.IsInstalled` e `AgentHandoff.CanOpen`; os testes os trocam para que nada abra |
| `SendTargets()`, `DisplayName(target)` (internal) | `TaskDetectionOptions.SendTargets()` (os botões, o principal primeiro); `AgentHandoff.DisplayName` |
| `Refresh()` | Lê os arquivos de tarefas de novo (abaixo). Roda no construtor, no `settings.Reloaded`, quando a página é mostrada e depois de cada ação |
| `Send`, `Copy`, `SetState`, `SetPaused` (internal) | O que os botões e a chave da reunião fazem (abaixo) |

**Acompanhando o gravador.** O construtor inscreve `OnStatus` em `StatusMonitor.Updated` (a cada 600 ms). O
`OnStatus` compara `(status.Tasks.File, status.Tasks.Revision)` com o último par visto. Só um par novo chama
`Refresh()`; fora isso, só a linha de estado é atualizada. O `status.json` nunca traz o que foi dito, só caminhos,
contagens e a revisão.

**`Refresh()`**, em ordem:

1. `TaskStore.All(transcriptsDir, status.Tasks.File)` (o arquivo ao vivo primeiro), sem repetidos. Cada arquivo é
   carregado; fica se a reunião não está `Done` ou começou nos últimos 7 dias (`Recent`), até 12 (`MaxMeetings`).
   Um `IOException` ou `UnauthorizedAccessException` (um disco que foi removido) mantém o que já foi lido.
2. Reuniões ao vivo primeiro, depois as mais novas; uma reunião encerrada sem tarefa fica de fora.
3. `Shown(...)` serializa em JSON o que os cards mostram (caminho, título, app, estado, pausa, início, erro,
   tarefas), os nomes dos botões de envio e o idioma do app. **Só quando essa chave muda** o `Meetings` é limpo e
   todo card é feito de novo (numa reunião: as descartadas por último, depois as mais recentes primeiro). Cada
   verificação de uma reunião aumenta a revisão e regrava o arquivo; refazer os cards a cada 15 s fecharia uma
   dica e faria perder o foco e o botão sob o mouse (teste `A_check_that_changes_nothing_shown_keeps_the_cards`).
4. `TasksStatus.Problem` e `Describe` para a linha de estado.

**`Send(card, target)`**, por trás de cada botão de envio:

1. `AgentHandoff.Prompt(task, meeting, options, language)`, copiado na hora (`TryCopy`: uma área de transferência
   ocupada, `ExternalException`, é ignorada; o link leva o prompt de qualquer forma).
2. Para `codex` e `claude`, `IsInstalled(target)`; para uma ferramenta, `CanOpenTool(target)`. Se não: "Não foi
   encontrado neste computador o que abre "X". O prompt foi copiado", e para.
3. `AgentHandoff.LinkFor(target, prompt, folder, title, options)`; `null` → um erro com `tasks.tools.badlink`.
4. `OpenLink(link)`; um `Win32Exception` ou `InvalidOperationException` → "Não foi possível abrir o X (…). O prompt
   foi copiado."
5. `Change(..., f => AgentHandoff.MarkSent(f, card.Id, target))`: a tarefa vira `Sent`, com `SentTo = target` e
   `SentAt = agora`, no arquivo.
6. "Aberto no X com o prompt escrito: revise e envie por lá. Ele também foi copiado." Para o Codex, quando
   `AgentHandoff.CodexTrusts(folder)` é false, um aviso de que o Codex vai perguntar se confia na pasta. Depois
   `Refresh()`.

O prompt é **escrito, não enviado**: o usuário o lê no app do agente e envia por lá.

**`Copy`** copia o prompt ("Prompt copiado."). **`SetState`** (Descartar, Restaurar) põe `TaskState.Dismissed` ou
`New`. **`SetPaused`** (a chave da reunião) põe `TaskFile.Paused`; o detector então nem acelera as passagens ao
vivo nem verifica essa reunião. Todos passam por `Change(path, meeting, change)` →
`TaskStore.UpdateMeeting(path, sessionId, transcriptsDir, change)`: o arquivo onde a página o leu, ou ao lado da
transcrição quando a reunião terminou e o arquivo foi movido nesse meio-tempo. `null` → "As tarefas desta reunião
não estão mais lá"; um `IOException` ou `UnauthorizedAccessException` → a mensagem dele. Uma falha é dita, nunca
lançada.

### TasksView.xaml

- Cabeçalho (`nav.tasks`, `tasks.intro`), depois um **card de estado**: um ícone escolhido por `DataTrigger`s em
  `State` (menos cinza para `Off`, check verde para `Ready`, `EarHearing` vermelho para `Listening`, alerta laranja
  para `NeedsSetup`), o `StateText` e um botão **Configurar** que chama o `NavigateCommand` da janela com
  `tasksettings`.
- "TAREFAS ENCONTRADAS", um card vazio ("Nenhuma tarefa nos últimos 7 dias…") quando `HasMeetings` é false, e um
  `ItemsControl` de reuniões. Cada reunião: um ponto vermelho e a chave "Detectar tarefas nesta reunião" enquanto
  `IsLive`, título, subtítulo, um card "Nenhuma tarefa ainda" e um `ItemsControl` de cards.
- Um **card** (`E.CardStyle`, opacidade 0.55 quando descartado): ícone, título, meta, descrição, a citação em
  itálico, um `E.Notice` "O agente vai perguntar antes:" com as perguntas, a pasta. Enquanto `IsNew`: os
  `SendButtons` num `WrapPanel` (cada item tem um `E.AccentButton` com o ícone `Send` e um `E.Button` com
  `SendOutline`; `IsMain` mostra um deles), depois Copiar e Descartar. Senão: um check, o `StateText` e os botões
  de link "Copiar prompt" e, quando descartada, Restaurar. Todo botão tem `AutomationProperties.Name` (os de envio
  usam o `Tip`).

---

## TaskSettingsViewModel e TaskSettingsView

Arquivos: [`ViewModels/TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs),
[`Views/TaskSettingsView.xaml`](../../../../src/Earshot.App/Views/TaskSettingsView.xaml). Visão do usuário: manual,
*Detecção de tarefas* (Configurações). "Tarefas com IA": "as configurações da detecção de tarefas (desligada por
padrão: com ela desligada, o Earshot funciona como sem ela). Quem lê a reunião, quais botões cada tarefa mostra e
onde eles a abrem, e com que rapidez."

### ProjectRow e ToolRow

| Tipo | Membros |
|---|---|
| `ProjectRow(owner, TaskProject)` | `Name`, `Path`, `Keywords` (mostradas como `"a, b"`, separadas por `,`); cada setter apara os espaços e chama `owner.SaveProjects()`. `BrowseCommand` (seletor de pasta via `IDialogs`), `RemoveCommand`. |
| `ToolRow(owner, TaskTool)` | `Name`, `Link` (os setters aparam e chamam `owner.SaveTools()`); `Problem` (`[ObservableProperty]`, `""` enquanto está certa ou ainda vazia); `IsComplete`; `RemoveCommand`. |

As linhas editam cópias próprias; a página salva só o que está completo:

- **`SaveProjects()`** salva os projetos com nome e pasta; uma linha nova espera até ter os dois (teste
  `A_project_is_saved_once_it_has_a_name_and_a_folder`).
- **`SaveTools()`** confere cada linha: sem nome ou com mais de 40 caracteres (`tasks.tools.noname`), o nome de
  outro botão ou de `codex`/`claude` (`TaskDetectionOptions.Targets`, sem diferenciar maiúsculas;
  `tasks.tools.samename`), um link que `AgentHandoff.LinkProblem` recusa (`tasks.tools.badlink`). Só as linhas sem
  problema são salvas; depois `TargetsChanged()`. No máximo `TaskDetectionOptions.MaxTools` (5) linhas
  (`CanAddTool`).

### TaskSettingsViewModel

| Propriedade | Configuração (`TaskDetection.*`) | Controle |
|---|---|---|
| `Enabled` | `Enabled` | Chave |
| `Sensitivity`, `Notify` | `Sensitivity` (`strict`, `normal`, `broad`), `Notify` (`each`, `quiet`, `off`); rótulos `tasks.sensitivity.<valor>`, `tasks.notify.<valor>` | Caixas de combinação |
| `Hotkey` | `Hotkey` (aparado) | Caixa de texto |
| `KeepDays` | `KeepDays` | Número 0–3650 |
| `Provider` | `Provider`: `summaries` ("O mesmo dos Resumos com IA"), `local`, ou um por `ApiCatalog.Providers` | Caixa de combinação |
| `Model`, `Models`, `UsesApi` | Para um provedor (`TaskModels.Provider` resolve `summaries`): `AnthropicModel`, `OpenAIModel` ou `GoogleModel`; `Models` lista os modelos conhecidos dele, do mais barato ao mais caro. No computador o modelo é o `Details.Model` e não se escolhe aqui. | Caixa de combinação editável, só quando `UsesApi` |
| `PrivacyText` | O que sai do computador: com um provedor, a cada poucos segundos, as linhas recém-transcritas e os `ContextMinutes` anteriores, o título da reunião, as tarefas já encontradas e os nomes e palavras-chave dos projetos (mostrado de novo quando `ContextMinutes` muda); localmente, nada | Aviso |
| `ShowCodex`, `ShowClaude` | `ShowCodex`, `ShowClaude`; `CodexText`/`ClaudeText` dizem "Instalado" ou "Não instalado: o prompt só é copiado" | Chaves |
| `ClaudeApp` | `ClaudeApp` (`code`: a aba Code na pasta; `chat`) | Caixa de combinação, desabilitada enquanto o botão do Claude está escondido |
| `Target`, `Targets`, `HasTargets`, `TargetText` | `Target`: o botão principal, entre os botões mostrados (Codex, Claude, depois as ferramentas); `TargetText` avisa quando nenhum aparece | Caixa de combinação |
| `DefaultFolder`, `BrowseFolderCommand` | `DefaultFolder` (vazio → `null`) | Caixa de texto e Procurar |
| `Tools`, `AddToolCommand` / `Projects`, `AddProjectCommand` | `Tools` / `Projects` | Linhas (acima) |
| `PromptTemplate`, `ResetPromptCommand` | `PromptTemplate`; `null` mostra `AgentHandoff.DefaultTemplate(idioma)`, e salvar esse texto sem mudança (ou a caixa vazia) guarda `null` de novo | Caixa de texto de várias linhas |
| `IntervalSeconds`, `FastMargin`, `ContextMinutes` | `IntervalSeconds`, `FastMargin`, `ContextMinutes` | Número 5–120 (de 5 em 5), chave, número 0–10 |

**O botão principal segue os botões mostrados.** `TargetsChanged()` roda depois que `ShowCodex`, `ShowClaude` ou
uma ferramenta muda: quando o primeiro de `SendTargets()` não é o `Target`, ele o salva como `Target` ("quando o
principal é escondido, o primeiro mostrado toma o lugar dele"); `LoadTargets()` refaz `Targets` só quando valores
ou rótulos mudaram (teste `The_buttons_follow_the_settings_and_the_main_one_comes_first`).

A linha de estado é a da página Tarefas (`TasksStatus`): `RefreshState()` recalcula o problema (construtor,
`Enabled`, `Provider`, recarga, página mostrada), e o `StatusMonitor.Updated` só a descreve de novo. No
`settings.Reloaded` projetos, ferramentas e botões são carregados de novo; o `OnShown` também confere de novo quais
apps estão instalados.

### TaskSettingsView.xaml

Cabeçalho (`nav.tasksettings`, `tasks.settings.intro`), o mesmo card de estado da página Tarefas (sem o botão
Configurar), e então: *Detecção* (ligar, sensibilidade, notificações, atalho, dias guardados); *Quem lê a reunião*
(um `E.Notice` com o `PrivacyText`, depois modelo de linguagem e modelo); *Para onde vão as tarefas* (botão do Codex,
botão do Claude, o Claude abre, botão principal, pasta padrão); *Outras ferramentas* e *Projetos* (um cabeçalho com
`HelpButton` e um link "Adicionar", depois um card vazio ou um card de linhas com o truque do divisor na primeira
linha; o `Problem` de uma ferramenta aparece em vermelho embaixo dela pelo estilo local `ProblemText`, recolhido
enquanto vazio); *Prompt enviado ao agente* ("Restaurar o padrão", uma caixa de várias linhas de 170 px);
*Velocidade*. As caixas de texto das linhas e o prompt usam `UpdateSourceTrigger=LostFocus`: um valor é salvo ao
sair do campo, não a cada tecla.

---

## FilesViewModel e FilesView

Arquivos: [`ViewModels/FilesViewModel.cs`](../../../../src/Earshot.App/ViewModels/FilesViewModel.cs),
[`Views/FilesView.xaml`](../../../../src/Earshot.App/Views/FilesView.xaml). Visão do usuário: manual, *Arquivos*.

| Propriedade / comando | Configuração |
|---|---|
| `TranscriptsDir`, `ChooseTranscriptsDirCommand`, `OpenTranscriptsCommand` | `Output.TranscriptsDir` (o seletor de pasta começa no caminho expandido) |
| `TranscriptAudio` | `Output.TranscriptAudio` mapeado para uma de quatro opções (abaixo) |
| `KeepAudio` | `Audio.KeepAudio` |
| `RecordingsDir`, `OpenRecordingsCommand` | `Output.ExpandedAudioDir` (só leitura aqui) |
| `RetentionDays`, `DeleteAudio`, `DeleteTranscripts` | `Retention.*` (0–3650 dias; 0 = guardar para sempre) |
| `DeleteMp3`, `KeepsTranscripts` | `Retention.DeleteTranscriptAudio`: apagar os MP3 antigos mesmo quando os textos ficam. Ligado e travado enquanto `DeleteTranscripts` está ligado, já que uma transcrição apagada leva o MP3 junto |
| `ConfigPath`, `OpenConfigCommand`, `LogsDir`, `OpenLogsCommand` | O `config.json` e a pasta de logs |

`TranscriptAudio` transforma uma lista numa escolha e vice-versa:

```csharp
get => O.Output.TranscriptAudio.Count switch
{
    0 => "none",
    3 => "all",
    1 when O.Output.TranscriptAudio[0] == TranscriptAudioKinds.Meeting => "meeting",
    _ => "tracks",
};
set => Set(o => o.Output.TranscriptAudio = value switch
{
    "none" => [],
    "all" => [.. TranscriptAudioKinds.All],
    "tracks" => [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others],
    _ => [TranscriptAudioKinds.Meeting],
});
```

Testes `AudioNextToTheTextMapsToTheConfiguration` e `AllThreeAudioFiles`. Veja [Core retention](core-retention.md)
para saber o que a limpeza pode apagar.

---

## PreferencesViewModel e PreferencesView

Arquivos: [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs),
[`Views/PreferencesView.xaml`](../../../../src/Earshot.App/Views/PreferencesView.xaml). Visão do usuário: manual,
*Preferências*.

### AccentOption

`record AccentOption(AccentChoice Value, string Label, Brush Swatch)` com `ToString() => Label`, "o que um leitor de
tela diz para o item". O template de item da combo box desenha um círculo de 14 px preenchido com `Swatch` e o
rótulo.

### PreferencesViewModel

Dois tipos de preferência numa mesma página:

| Propriedade | Guardada em | Efeito |
|---|---|---|
| `UiLanguage` | `app.json` (`AppPreferences.Language`) | Salva; se o idioma resolvido for diferente do atual, `ReopenRequested` → `App.Reopen(..., "preferences")` |
| `Theme`, `Accent` | `app.json` | Salvos e `ThemeService.Apply` na hora (`ApplyLook`) |
| `Notifications` | `config.json` `Output.Notifications` | Avisos do Windows vindos do gravador |
| `AutoCheck`, `AutoInstall` | `config.json` `Updates.*` (só valem após reiniciar) | Atualizações automáticas; *Instalar atualizações automaticamente* fica desabilitado quando a procura está desligada |
| `OnSessionComplete` | `config.json` `Output.OnSessionComplete` | Comando após cada reunião (vazio → `null`) |

`Accents` é montada uma vez no construtor a partir de cada `AccentChoice`, com um pincel de amostra congelado de
`ThemeService.AccentColor(a)` (para "Igual ao Windows", a cor de destaque do Windows naquele momento). `Languages`
lista "Igual ao Windows" e depois cada idioma **no seu próprio nome** ("Português (Brasil)", "English", "Español") —
uma pessoa que não consegue ler o idioma atual ainda assim encontra o seu.

O setter de `UiLanguage` retorna cedo quando o valor não mudou; isso importa porque as combo boxes escrevem de volta
o mesmo valor quando a página carrega.

---

## AboutViewModel e AboutView

Arquivos: [`ViewModels/AboutViewModel.cs`](../../../../src/Earshot.App/ViewModels/AboutViewModel.cs),
[`Views/AboutView.xaml`](../../../../src/Earshot.App/Views/AboutView.xaml).

Não é um `ObservableObject` (nada muda). `Repository` é a constante com a URL do projeto no GitHub; `Version` é
`AppInfo.Version`; `OpenLinkCommand(url)` abre uma URL completa, ou prefixa uma relativa (`/issues/new`,
`/releases`, `/blob/main/docs/manual.md`) com o repositório. O link do manual do usuário é ele mesmo uma string
traduzida (`about.guide.link`), então cada idioma abre o seu próprio manual (`manual.md`, `manual.pt-BR.md`,
`manual.es.md`).

A view: um card com logo, "Earshot" + versão (dois `Run`s), slogan e nota de privacidade; um card *Ajuda* de
`SettingRow`s com `Description` em vez de `Info` (essas linhas não têm "?"); um card *Créditos* com um `Hyperlink`
para o projeto cuja disposição inspirou a janela, ligado ao `OpenLinkCommand`.

---

## Polling e atualização, numa tabela

| O quê | Quando é lido de novo |
|---|---|
| Estado do gravador, níveis, fila, falhas | A cada 600 ms (`StatusMonitor` → `MainViewModel.Refresh`, `HomeViewModel.Refresh`) |
| Reuniões recentes (Início) | Quando a última transcrição muda, quando Início é mostrada, numa recarga das configurações |
| Lista de reuniões | Ao ser mostrada, ao mudar a pesquisa (debounce de 300 ms) ou o período, depois que detalhes foram escritos |
| Configurações de todas as páginas | O `config.json` é relido a cada seleção de página se tiver mudado (`ReloadIfChanged`), depois `Reloaded` |
| Modelos, CUDA, modelos de pessoas | Quando Modelos/IA é mostrada, depois de downloads, numa recarga das configurações |
| Vozes e reuniões que podem ensinar | Quando Pessoas é mostrada, depois de aprender ou remover |
| Cards de tarefa | Numa consulta em que o arquivo ou a revisão de `status.Tasks` mudou, quando Tarefas é mostrada, na recarga das configurações, depois de cada botão; os cards só são feitos de novo quando o que eles mostram mudou |
| Linha de estado das tarefas (as duas páginas) | A cada 600 ms a partir de `status.Tasks`; o que bloqueia a detecção (`TasksStatus.Problem`) na atualização, ao mostrar e na recarga |
| Codex / Claude instalados | Quando Tarefas com IA é mostrada |
| Versão do app vs. versão do gravador | A cada consulta, com ação uma vez por versão nova do gravador |

## E se...?

| Situação | O que acontece |
|---|---|
| O gravador está parado | Banner "O Earshot não está rodando…" com Iniciar; Início mostra Parado e um botão Iniciar; a bolinha do rodapé fica cinza. |
| O gravador iniciou mas ainda não escreveu o `status.json` | `Kind` é `Starting` ("Iniciando…"). |
| A janela de configuração é fechada durante o download | Nada foi salvo, então a próxima abertura mostra a configuração de novo; o download continua de onde parou. |
| O assistente escolhido na configuração não pode ser conectado | A configuração termina do mesmo jeito, e uma mensagem diz para clicar em *Conectar* na página Resumos com IA. |
| É digitado um valor fora da faixa do validador (por exemplo, 99 pessoas) | Não é salvo, o valor antigo volta, o toast é de erro (`AnInvalidValueShowsAnErrorAndKeepsTheOldOne`). As faixas dos `NumericUpDown` nas views evitam a maioria desses casos. |
| Muda uma configuração que só vale após reiniciar (modo de gravação, capturas de tela, atualizações) | Salva; "Algumas mudanças só valem depois que o Earshot reiniciar" com *Reiniciar agora* (`ARestartOnlyChangeShowsTheRestartBanner`). Reiniciar enquanto está ocupado pergunta antes. |
| O microfone configurado está desconectado | Ele continua selecionado, marcado como não encontrado; o gravador usa o padrão do Windows e registra isso no log. |
| Uma pesquisa é digitada rapidamente | Só a última consulta roda (cancelamento + debounce de 300 ms); resultados atrasados são descartados. |
| "Escrever detalhes" é clicado em duas páginas | Há um único `DetailsService` compartilhado; a segunda chamada retorna na hora enquanto `IsRunning`, e as duas páginas escondem ou desabilitam os seus botões. |
| A reunião escolhida para "ensinar uma voz" não tem mais áudio | A página Pessoas avisa que a gravação não foi guardada (`people.noaudio`). |
| A chave de um provedor está errada | O teste mostra a explicação do provedor embaixo da chave; os detalhes só ficam em "precisa de configuração" se nenhuma chave estiver salva (`Ready` confere que existe uma chave, não que ela funciona). |
| O Gerenciador de Credenciais não pode ser lido | `ReadKey` mostra "details.key.error" e devolve `null`; nenhuma requisição é enviada. |
| O usuário muda o idioma da interface | A janela fecha e um novo processo abre em Preferências no idioma novo. |
| Uma atualização é instalada enquanto uma reunião é gravada | O gravador não é reiniciado ("reinicia … quando a reunião atual terminar"); a janela reabre como o app novo. |
| Uma tarefa é enviada a um app que não está instalado | O prompt é copiado, o aviso diz o que não foi encontrado, e a tarefa continua nova (`Without_the_app_only_the_prompt_is_copied`). |
| Uma tarefa é enviada ao Codex numa pasta em que ele ainda não confia | O aviso acrescenta que o Codex vai perguntar se confia na pasta (responda que sim para manter o prompt). |
| Um card é clicado bem quando a reunião termina | `TaskStore.UpdateMeeting` acha o arquivo ao lado da transcrição pela sessão; se ele sumiu, "As tarefas desta reunião não estão mais lá". |
| Uma reunião é verificada de novo e nada mudou nos cards | A revisão muda, os arquivos são lidos, mas os cards não são refeitos: dicas e foco ficam. |
| Todo botão de envio está escondido | Os cards mostram só Copiar e Descartar; Tarefas com IA diz "Nenhum botão de envio aparece" sob Botão principal. |

## Configurações que afetam este módulo

Toda página edita `EarshotOptions` através do `SettingsService`; as chaves, os padrões e a validação estão em
[Core configuration](core-configuration.md). Mapa de página → chaves:

| Página | Chaves do `config.json` |
|---|---|
| Gravação | `Trigger.Mode`*, `Trigger.StartSeconds`, `Trigger.GraceSeconds`, `Trigger.CutAfterRelease`, `Trigger.MinSessionSeconds`, `Audio.MicDevice`, `Audio.CaptureSystemAudio`, `Audio.FollowAppOutput`, `Screenshots.Enabled`*, `Screenshots.Hotkey`*, `Screenshots.Sound`* (+ a entrada `Run` do registro) |
| Apps | `Output.AppNames`, `Trigger.IgnoredApps` |
| Transcrição | `Transcription.Enabled`, `.Language`, `.WhileRecording`, `.WhileRecordingOnBattery`, `.Vocabulary`, `.InitialPrompt`, `.FilterHallucinations`, `.RemoveEcho`, `Model.UseVad` |
| Modelos | `Model.Name`, `Model.Path` (limpo), `Model.UseGpu` |
| Pessoas | `Transcription.Diarization`, `.Speakers`, `.DiarizationThreshold`, `.DiarizeMicrophone`, `.VoiceThreshold`, `Output.MeLabel`, `.OthersLabel`, `.SpeakerLabelTemplate` |
| Resumos com IA | `Details.Generate`, `.ShowInList`, `.Provider`, `.Model`, `.UseGpu`, `.FromSummary`, o modelo de API de cada provedor |
| Tarefas | Nenhuma (lê `TaskDetection.*` e `Output.TranscriptsDir`; grava os arquivos de tarefas) |
| Tarefas com IA | `TaskDetection.Enabled`, `.Sensitivity`, `.Notify`, `.Hotkey`, `.KeepDays`, `.Provider`, `.AnthropicModel`, `.OpenAIModel`, `.GoogleModel`, `.ShowCodex`, `.ShowClaude`, `.ClaudeApp`, `.Target`, `.DefaultFolder`, `.Tools`, `.Projects`, `.PromptTemplate`, `.IntervalSeconds`, `.FastMargin`, `.ContextMinutes` |
| Arquivos | `Output.TranscriptsDir`, `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days`, `.DeleteAudio`, `.DeleteTranscriptAudio`, `.DeleteTranscripts` |
| Preferências | `Output.Notifications`, `Updates.AutoCheck`*, `Updates.AutoInstall`*, `Output.OnSessionComplete` (+ `app.json`) |
| Configuração inicial | `Transcription.Language`, `.Diarization`, `Model.Name`, `Model.Path`, `Output.TranscriptsDir`, os três rótulos, `Details.Generate`, `Retention.*`, `TaskDetection.ShowClaude`, `.ShowCodex`, `.Tools`, `.Target` (+ o idioma no `app.json`) |

\* só vale após reiniciar (`LiveConfig.RestartOnly`).

## Testes

Todos em [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/).

| Classe / método de teste | O que prova |
|---|---|
| `ViewsTests.Every_page_loads` (escuro+roxo, claro+laranja) | Toda página é montada e diagramada com os estilos reais, **sem nenhum erro de binding** (um `TraceListener` em `PresentationTraceSources.DataBindingSource` faz o teste falhar, do `c2bfd9b`); todo botão visível tem um nome acessível; nenhum item de lista é lido como o nome do seu tipo; toda linha de configuração tem um "?" cujo nome contém o rótulo, cujo texto de ajuda é o `Info`, cujo tooltip fica aberto e que abre ao ser invocado. A página de IA é carregada com e sem provedor. |
| `ViewsTests.The_main_window_shows_every_page_and_says_its_title` | Leitores de tela ouvem as entradas da barra lateral como os títulos das páginas; toda página pode ser selecionada e diagramada |
| `ViewsTests.The_first_run_window_loads`, `The_first_run_window_changes_its_language_at_once` | A `SetupWindow` é diagramada nas duas aparências, um passo por vez; escolher um idioma mostra a janela nele, com as respostas mantidas |
| `ViewsTests.A_meeting_shows_what_the_agent_summary_says` | Uma reunião com um `.summary.md` de agente mostra o seu assunto, tags e pessoas |
| `StateTests` | `StatusMonitor.Describe`, os textos de `HomeViewModel.Describe`, `Durations.Short`, quais páginas implementam `IPageShown` |
| `AppsTests` | A página Apps: quais apps aparecem, nomes salvos e apagados, a chave, itens mais amplos ("steam"), `OnlyApps` |
| `SettingsTests` (no nível da página) | O mapeamento de `FilesViewModel.TranscriptAudio`; um `Speakers` inválido é desfeito com um erro; o modo de gravação dispara o banner de reinício; um microfone desconectado é listado como ausente; reuniões mais antigas não oferecem o usuário como alguém que fala |
| `DetailsTests` | `WithDetails`; títulos e fontes de `MeetingItem`; aspas na pesquisa por tag; as chaves da página de IA salvam e um modelo precisa ser baixado; o fluxo completo de provedor/chave/modelo com um cofre privado e `TestKey`/`ListModels` falsos |
| `DownloadableModelTests` | As regras e notificações de `CanDownload`/`CanUse`/`IsReady`; os comandos chamam o dono; `RunDownloadAsync` com sucesso, as falhas esperadas e erros inesperados relançados |
| `SetupTests` | `UseLabelsFor` para pt, es, outros idiomas e rótulos já alterados |
| `SetupDownloadTests` | A configuração inicial com um download e um gravador falsos: as configurações só são salvas depois do download; uma falha mantém a janela aberta e é tentada de novo; outro modelo para o download e começa o seu; por padrão só o áudio antigo vai embora e nenhum assistente é conectado; o assistente é conectado no fim e é o botão principal das tarefas; as reuniões seguem o idioma do app. Também os textos do progresso, de cada falha e do banner dos arquivos que faltam |
| `AgentLinkTests` | Um só botão conecta e desconecta; uma falha é dita; o Claude conectado em um lugar só; um agente que não está aqui não pode ser conectado |
| `TasksTests` | Cards de uma reunião recente e a linha de estado no idioma do app; uma verificação que não muda nada do que aparece mantém os cards; enviar abre `codex://` ou `claude://code/new?` com o prompt, copia-o e marca a tarefa como enviada; os botões seguem as configurações, o principal primeiro; uma ferramenta do usuário vira botão só com um link válido; sem o app só o prompt é copiado; Descartar e Restaurar são salvos; desligada, diz isso, e ligá-la é salvo; um projeto é salvo quando tem nome e pasta |

As duas views de tarefas não estão em `Every_page_loads`; elas são montadas (com a verificação de erros de binding)
por `The_main_window_shows_every_page_and_says_its_title`, que seleciona cada página da barra lateral.

`ViewsTests` roda numa única thread STA com o seu próprio `Application` (`Support/WpfApp.cs`): "um processo só pode
ter um", então todo teste de view roda nele, um de cada vez. As views são mostradas em `Left = -10000`, fora da barra
de tarefas e sem ativação, para não atrapalhar a tela de quem está desenvolvendo. Veja [Testes](../04-tests/01-tests.md)
e [Testes automatizados](../08-concepts/automated-tests.md).

## Autoavaliação

1. Por que Gravação, Arquivos, Preferências e Sobre não implementam `IPageShown`, enquanto Início e Reuniões
   implementam?
   <details><summary>Resposta</summary>Elas só mostram configurações, que são atualizadas pelo
   `SettingsService.Reloaded` (disparado pelo `ReloadIfChanged` quando uma página é selecionada). Início, Reuniões,
   Pessoas, Transcrição, Modelos e IA mostram coisas que mudam fora das configurações (transcrições, vozes, arquivos
   baixados), então recarregam ao serem mostradas.</details>
2. Você digita "budget" na pesquisa de Reuniões. Quantas pesquisas rodam, e por que uma pesquisa antiga e lenta não
   sobrescreve o resultado final?
   <details><summary>Resposta</summary>Cada tecla cancela o `CancellationTokenSource` anterior e espera 300 ms antes
   de pesquisar, então normalmente roda uma única pesquisa. Uma pesquisa que já tinha começado e termina tarde vê o
   seu token cancelado depois do `await` e retorna sem mexer em `Items`; só a carga mais recente desliga o anel de
   carregamento.</details>
3. Como o ícone "ensinar uma voz" num card de reunião acaba na página Pessoas com aquela reunião selecionada?
   <details><summary>Resposta</summary>O comando do ícone é o `MeetingsViewModel.TeachVoiceCommand` (alcançado pelo
   `DataContext` do `ListBox`) com o item como parâmetro; ele dispara `TeachVoiceRequested`, que o `MainViewModel`
   trata com `Navigate("people")` e `People.Load(meeting.Path)`; o `VoicesViewModel.Load` seleciona aquela reunião se
   o áudio dela ainda estiver guardado.</details>
4. Onde fica a chave de API entre o momento em que é digitada e o momento em que é usada num teste?
   <details><summary>Resposta</summary>No `PasswordBox`, depois numa variável local de `SaveKey_Click` (a caixa é
   limpa na hora), depois o `ApiKeyVault.Save` a grava no Gerenciador de Credenciais do Windows. O `CheckKey` a lê de
   volta do cofre com `ReadKey` para a requisição. Nenhuma propriedade de view-model e nenhum arquivo a guarda; o
   teste confere que o `config.json` não a contém.</details>
5. Por que o estado e o download dos modelos de pessoas ficam no `ModelsViewModel`, embora sejam mostrados na página
   Pessoas?
   <details><summary>Resposta</summary>Para que um único objeto seja dono de todos os downloads que não são de Whisper,
   com uma única flag de ocupado (`IsDownloadingExtras`): os modelos de pessoas e o banner de "modelos faltando"
   nunca baixam ao mesmo tempo, e os anéis de carregamento das duas páginas seguem a mesma flag. O
   `PeopleViewModel` recebe a mesma instância de `ModelsViewModel`.</details>
6. O que `StatusMonitor.Describe` devolve quando o gravador está gravando e duas reuniões esperam na fila, e por quê?
   <details><summary>Resposta</summary>`EngineKind.Recording`: os braços do switch estão ordenados por prioridade, e
   o braço de Recording vem antes do braço de Working (fila).</details>
7. Por que o `MainViewModel` guarda `_seenRecorderVersion`?
   <details><summary>Resposta</summary>O `Refresh` roda a cada consulta. Sem ele, uma diferença de versão seria
   registrada no log e comparada com o carimbo do arquivo a cada 600 ms; com ele, a comparação roda uma vez por
   versão nova do gravador.</details>
8. Durante uma reunião o detector regrava o `tasks.json` a cada verificação. Por que o mouse não perde o botão em
   que está?
   <details><summary>Resposta</summary>O `TasksViewModel` lê os arquivos de novo quando `status.Tasks.Revision` muda,
   mas só refaz os cards quando a chave `Shown` (o que os cards mostram, os nomes dos botões, o idioma) mudou. Uma
   verificação que não achou nada novo deixa os mesmos objetos `TaskCard` no lugar, então dicas, foco e hover
   ficam.</details>

# CLI: modo em segundo plano, ícone perto do relógio e infraestrutura de console

[← CLI: Program e comandos](cli-program-and-commands.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [CLI: capturas de tela →](cli-screenshots.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pastas: [`src/Earshot.Cli/Background`](../../../../src/Earshot.Cli/Background) e
[`src/Earshot.Cli/Infrastructure`](../../../../src/Earshot.Cli/Infrastructure)

```
src/Earshot.Cli/
├── Background/
│   ├── BackgroundMode.cs     ← inicia "earshot run --background" oculto (CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1)
│   └── TrayIcon.cs           ← ícone da área de notificação: selos, tooltip, balões, menu do clique direito
│                               (+ TrayActions, TrayMenuState, TrayBadge, TrayMemory, TrayNotice)
└── Infrastructure/
    ├── AfterUpdate.cs        ← remove "--after-update <pid>" dos argumentos
    ├── ConsoleWindow.cs      ← console Win32: QuickEdit desligado, handler de fechamento/logoff/desligamento, trazer para a frente
    ├── CtrlCCancellation.cs  ← Ctrl+C como um CancellationTokenSource, um por escopo aberto
    ├── Dashboard.cs          ← desenha um StatusSnapshot como painéis do Spectre (estado, fila, eventos)
    ├── DashboardWindow.cs    ← "uma janela do Earshot": reivindicar, ceder ao app, reabrir após uma atualização
    ├── GlobalHotkey.cs       ← um atalho global que roda uma ação (o atalho de tarefa); veja global-hotkeys.md
    ├── RestartRequest.cs     ← "instale esta atualização e reinicie depois do desligamento"
    ├── StaMessageLoop.cs     ← uma thread com um loop de mensagens do Windows Forms (ícone, atalhos de captura e de tarefa)
    └── Ui.cs                 ← mensagens ✓ ✗ • !, config válida, downloads de modelos, barras de progresso, medidores
```

Peças fora destas pastas que participam:

| Peça | Papel aqui |
|---|---|
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Cria o ícone perto do relógio, o loop do dashboard, o handler de fechamento; veja [cli-program-and-commands.md](cli-program-and-commands.md#runcommand). |
| [`Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Chama `ConsoleWindow.DisableQuickEdit`, `AfterUpdate.Strip`, lê `RestartRequest.Pending`. |
| [`Core/Platform/FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) | Os objetos do kernel por trás do `DashboardWindow`, compartilhados com o app WPF. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | A trava e os sinais do gravador (`IsRunningElsewhere`, `ListenForStop`...). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `StatusSnapshot` e `status.json`, lidos pelo ícone e pelo dashboard. |
| [`Core/Platform/Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs), [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Abrir um arquivo/pasta; encontrar o `earshot-app.exe` ao lado do `earshot.exe`. |
| [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | O lado do app na regra de uma janela só (`FrontWindow.RequestClose`, `TryClaim`), e a página pedida por um balão de tarefa (`AppPageRequest.Take`). Veja [app-shell-and-services.md](app-shell-and-services.md). |
| [`Core/Platform/AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs) | `open-page.txt` na pasta de dados local: a página que um clique num balão pede ao app para mostrar. |
| `Output.Notifications` | Balões ligados ou desligados (lido ao vivo). |
| `TaskDetection.Notify` | Quais balões de tarefa o `RunCommand` pede (`each`, `quiet`, `off`). |
| Testes | [`TrayIconTests`](../../../../tests/Earshot.Tests/Cli/TrayIconTests.cs), [`StaMessageLoopTests`](../../../../tests/Earshot.Tests/Cli/StaMessageLoopTests.cs), [`CtrlCCancellationTests`](../../../../tests/Earshot.Tests/Cli/CtrlCCancellationTests.cs), [`DashboardWindowTests`](../../../../tests/Earshot.Tests/Cli/DashboardWindowTests.cs). |

## Para que serve

O Earshot grava o dia todo, então precisa viver **sem janela**: um pequeno ícone perto do relógio, um tooltip que
diz o que ele está fazendo, um ponto vermelho durante a gravação, um balão quando uma transcrição fica pronta, um
menu para pausar ou pular. Isso é o processo em segundo plano e o seu ícone perto do relógio (área de
notificação).

Mas o Earshot também é um programa de console. Rodar `earshot` num terminal precisa mostrar um dashboard ao vivo
desse gravador invisível; fechar o dashboard não pode parar a gravação; abrir o Earshot duas vezes não pode empilhar
duas janelas; o app WPF e o dashboard não podem ficar abertos ao mesmo tempo. E o próprio console tem armadilhas no
Windows: clicar nele pode congelar o programa (QuickEdit), fechá-lo mata o programa em poucos segundos, Ctrl+C o
mata na hora. Este módulo reúne as pecinhas que lidam com tudo isso.

> 📖 **Do zero:** [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md),
> [Console e terminal](../08-concepts/console-and-terminal.md), [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md),
> [Processo e thread](../08-concepts/process-and-thread.md), [P/Invoke](../08-concepts/p-invoke.md) e
> [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md).

## Como os processos se encaixam

```mermaid
sequenceDiagram
    participant U as Usuário (menu Iniciar / terminal)
    participant D as earshot (dashboard)
    participant R as earshot run --background (oculto)
    participant T as Thread do ícone (STA)
    participant F as status.json
    participant A as earshot-app.exe
    U->>D: earshot
    D->>R: BackgroundMode.Start() (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1)
    R->>R: EngineControl.TryAcquire() (Local\Earshot.Run)
    R->>T: TrayIcon.Start() → StaMessageLoop
    loop a cada segundo
        R->>F: StatusFile.Write(snapshot)
        T->>F: StatusFile.Read() → ícone, tooltip, balões
    end
    D->>D: DashboardWindow.TryClaim() (Local\Earshot.Dashboard)
    loop a cada 500 ms
        D->>F: StatusFile.Read() → Dashboard.Render
    end
    U->>A: abre o app
    A->>D: FrontWindow.RequestClose() (evento ...Dashboard.Close)
    D-->>D: CloseRequested → sai, Release()
    A->>A: FrontWindow.TryClaim()
    U->>T: clique direito → Exit Earshot
    T->>R: TrayActions.Exit → cts.Cancel()
    R->>F: StatusFile.Delete()
```

## BackgroundMode

[`BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), uma classe estática.

```csharp
internal static class BackgroundMode
{
    public const string Variable = "EARSHOT_BACKGROUND";

    public static bool IsBackgroundProcess => Environment.GetEnvironmentVariable(Variable) == "1";

    public static bool Start()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        var info = CreateStartInfo(exe, ["run", "--background"]);
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("Could not start Earshot in the background.", ex);
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment[Variable] = "1";
        return info;
    }
}
```

Linha a linha:

- `Environment.ProcessPath`: o caminho completo do `earshot.exe` em execução. A cópia em segundo plano é o **mesmo
  executável**, iniciado de novo.
- `UseShellExecute = false`: inicia o processo diretamente com `CreateProcess` (não pelo shell do Windows), o que é
  necessário para definir variáveis de ambiente e `CreateNoWindow`.
- `CreateNoWindow = true`: a flag `CREATE_NO_WINDOW`. Um programa de console normalmente ganha uma janela de
  console; com esta flag ele ganha um console **sem janela**. Nada pisca na tela.
- `WorkingDirectory`: a pasta de instalação, e não onde quer que estivesse o terminal do usuário. Um gravador que
  roda por semanas não deve manter uma pasta qualquer "em uso" (o Windows se recusa a apagar uma pasta que é o
  diretório atual de algum processo).
- `ArgumentList.Add`: cada argumento é posto entre aspas corretamente pelo .NET (sem aspas manuais em caminhos com
  espaços).
- `info.Environment[Variable] = "1"`: o filho herda o ambiente do pai **mais** esta variável. É assim que o filho
  sabe o seu papel: `run --background` com a variável definida quer dizer "seja o gravador"; sem ela, "inicie uma
  cópia oculta". Veja [variáveis de ambiente](../08-concepts/environment-variables.md).
- `using var process`: não esperamos pelo filho; descartar o objeto `Process` só fecha o nosso handle para ele, e o
  filho continua rodando.

Chamadores: o `RunCommand` (caminhos padrão e `--background`) e, indiretamente, o app WPF, que inicia o próprio
`earshot.exe run --background`. O `Program.cs` lê `IsBackgroundProcess` para reiniciar oculto um gravador em segundo
plano depois de uma atualização.

## TrayIcon

[`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs). Criado por `RunCommand.RunEngineAsync` só no
`EngineHostMode.Tray`:

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
```

Os cinco delegates preenchem, em ordem, `TrayActions(Exit, RetryFailed, DiscardCurrent, Pause, Resume)`.

O ícone nunca fala com o engine para *ler* o estado dele: ele lê o `status.json`, exatamente como o dashboard e o
app. Ele só *chama* o engine para ações, por meio do record `TrayActions`. Tudo de que precisa chega como delegates,
o que o mantém livre do tipo do engine.

### Campos e constantes

| Membro | Significado |
|---|---|
| `_status`, `_notifications`, `_actions` | Os três delegates acima. |
| `_loop` | `StaMessageLoop("Earshot tray", Run)`: a thread dona de todo objeto Windows Forms do ícone. |
| `_icon` | O `NotifyIcon` (o ícone de fato, perto do relógio). |
| `_idleIcon`, `_recordingIcon`, `_pausedIcon` | Ícones desenhados de antemão. |
| `_transcribingIcons` | `Icon?[ProgressSteps + 1]` = 9 posições, desenhadas sob demanda, uma por oitavo de progresso. |
| `_last` | `TrayMemory`: o que o último status dizia, para detectar o que é *novo*. |
| `_balloonFile` | O arquivo que um clique no balão atual abre (a transcrição que ficou pronta). |
| `_balloonPage` | A página do app que um clique no balão atual abre (`"tasks"` para um balão de tarefa); tem prioridade sobre `_balloonFile`. |
| `BalloonMs = 5000` | Quanto tempo um balão pede para ficar; no fim quem decide é o Windows. |
| `TooltipMax = 120` | O Windows recusa um texto de ícone de notificação com 128 caracteres ou mais (`NotifyIcon.Text` lança exceção). |
| `IconSize = 32` | Os selos são desenhados numa cópia 32×32 do ícone. |
| `BadgeHalo (15,15,17,17)`, `BadgeBounds (17,17,13,13)`, `ProgressBounds (19,19,9,9)`, `StartedDot (22,22,3,3)`, `PauseBars` | A geometria dos selos, em pixels, no canto inferior direito. O commit `6d7a9ea` deu nomes a eles. |
| `ProgressSteps = 8` | O progresso é mostrado em oitavos. |

### Run: o corpo da thread do ícone

```csharp
private void Run()
{
    try
    {
        Application.EnableVisualStyles();
        _loop.CreateInvoker();

        _idleIcon = LoadAppIcon();
        _recordingIcon = WithRecordingDot(_idleIcon);
        _pausedIcon = WithPausedBadge(_idleIcon);

        var menu = BuildMenu();

        _icon = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = "Earshot",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ShowStatus();
        _icon.BalloonTipClicked += (_, _) => OpenBalloonTarget();

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => Refresh();
        timer.Start();

        _loop.Run();

        timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
    }
    catch (Exception ex)
    {
        // The tray is a convenience: recording keeps working without it.
        Log.Error("Tray icon unavailable.", ex);
        _loop.Release();
    }
}
```

- Isto roda na thread STA criada pelo `StaMessageLoop`. **Todo** objeto Windows Forms (ícone, menu, timer) é criado
  aqui, porque uma janela pertence à thread que a criou e só essa thread pode mexer nela.
- `Application.EnableVisualStyles()`: o menu usa o tema atual do Windows em vez da aparência do Windows 95.
- `_loop.CreateInvoker()`: um `Control` oculto cujo handle permite que *outras* threads postem trabalho para esta
  (o `ShowWarning` e o `ShowForPage` usam isso).
- `System.Windows.Forms.Timer` (não `System.Threading.Timer`): o `Tick` dele é uma mensagem `WM_TIMER`, então o
  `Refresh` roda **nesta thread**, onde mexer em `_icon` é permitido.
- `_loop.Run()` bloqueia, bombeando mensagens, até o `Dispose`. Depois que ele retorna, o ícone é escondido e
  descartado: sem `Visible = false`, um ícone "fantasma" pode ficar perto do relógio até o mouse passar por cima.
- `catch`: se algo falhar (sem shell, sem handles GDI...), o erro vai para o log e `Release()` desbloqueia o
  `Start()`. A gravação não é afetada.

### BuildMenu

```csharp
var menu = new ContextMenuStrip();
var show = new ToolStripMenuItem(Executables.FindApp() is null ? "Show status" : "Open Earshot", null, (_, _) => ShowStatus())
    { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
menu.Items.Add(show);
var last = new ToolStripMenuItem("Open last transcript", null, (_, _) => OpenLastTranscript());
menu.Items.Add(last);
menu.Items.Add(new ToolStripMenuItem("Open transcripts folder", null, (_, _) => OpenTranscripts()));
menu.Items.Add(new ToolStripSeparator());
var discard = new ToolStripMenuItem("Don't record this meeting", null, (_, _) => ConfirmDiscard());
var pause = new ToolStripMenuItem("Pause recording for 1 hour", null, (_, _) => Task.Run(() => _actions.Pause(TimeSpan.FromHours(1))));
var resume = new ToolStripMenuItem("Resume recording", null, (_, _) => Task.Run(_actions.Resume));
var retry = new ToolStripMenuItem("Retry failed transcriptions", null, (_, _) => Task.Run(_actions.RetryFailed));
menu.Items.AddRange([discard, pause, resume, retry]);
menu.Items.Add(new ToolStripSeparator());
menu.Items.Add(new ToolStripMenuItem("Exit Earshot", null, (_, _) => _actions.Exit()));
menu.Opening += (_, _) =>
{
    var status = _status();
    var items = MenuState(status);
    last.Enabled = items.OpenLast;
    discard.Visible = items.Discard;
    pause.Visible = items.Pause;
    resume.Visible = items.Resume;
    resume.Text = items.ResumeText;
    retry.Visible = items.Retry;
    retry.Text = items.RetryText;
};
```

- O primeiro item está em negrito: por convenção do Windows, o item em negrito é o que um clique duplo faz.
- Ele diz "Open Earshot" quando o `earshot-app.exe` está instalado ao lado do `earshot.exe`, e "Show status" caso
  contrário.
- **As ações rodam no thread pool** (`Task.Run`): pausar para uma gravação e pode levar um instante; fazer isso na
  thread do ícone congelaria o ícone e o menu.
- `menu.Opening` recalcula o menu **toda vez que ele abre**, a partir de um status novo. A decisão em si é a função
  pura `MenuState`, que os testes chamam diretamente.

### MenuState e TrayMenuState

```csharp
internal static TrayMenuState MenuState(StatusSnapshot? status)
{
    var failed = status?.Failed?.Count ?? 0;
    var paused = status?.PausedUntil is not null;
    return new TrayMenuState(
        OpenLast: status is not null,
        Discard: status?.State == EngineState.Recording,
        Pause: status is not null && !paused,
        Resume: paused,
        ResumeText: status?.PausedUntil is { } until ? $"Resume recording (paused until {until:HH:mm})" : "Resume recording",
        Retry: failed > 0,
        RetryText: $"Retry failed transcriptions ({failed})");
}
```

`TrayMenuState` é um record de sete valores: quais itens estão habilitados ou visíveis, e dois textos. "Don't record
this meeting" só aparece durante a gravação; "Pause" e "Resume" se excluem; "Retry" mostra a contagem.

### Refresh

```csharp
private void Refresh()
{
    if (_icon is null || _status() is not { } status)
    {
        return;
    }

    var look = Describe(status);
    _icon.Icon = look.Badge switch
    {
        TrayBadge.Recording => _recordingIcon,
        TrayBadge.Paused => _pausedIcon,
        TrayBadge.Transcribing => _transcribingIcons[look.Step] ??= WithTranscribingBadge(_idleIcon!, look.Step),
        _ => _idleIcon,
    };
    _icon.Text = Truncate(look.Text);

    if (_notifications())
    {
        foreach (var notice in Notices(_last, status))
        {
            Notify(notice.Title, notice.Text, notice.File, notice.Kind);
        }
    }

    _last = TrayMemory.Of(status);
}
```

Uma vez por segundo: lê o status, decide a aparência (`Describe`), define o ícone e o tooltip, mostra os balões que
a mudança pede (`Notices`) e guarda este status. `??=` desenha um ícone de transcrição só na primeira vez em que
aquele passo é necessário e depois o reutiliza: no máximo 9 são desenhados. Como o status é lido do arquivo, um
arquivo ausente (`null`) deixa o ícone como estava.

### Describe: ícone e tooltip

```csharp
internal static (TrayBadge Badge, int Step, string Text) Describe(StatusSnapshot status)
{
    var transcribing = status.TranscribingSession is not null;
    var waiting = status.QueueLength > 0 ? $", +{status.QueueLength} waiting" : "";
    var transcribingText = transcribing
        ? $"transcribing {status.TranscribingProgress.ToString("P0", System.Globalization.CultureInfo.InvariantCulture)}{PhaseNote(status)}{waiting}"
        : status.QueueLength > 0 ? $"{status.QueueLength} meeting(s) waiting to be transcribed" : null;

    if (status.PausedUntil is { } pausedUntil && status.State != EngineState.Recording)
    {
        var text = $"Earshot - paused until {pausedUntil:HH:mm} (right-click to resume)";
        return (TrayBadge.Paused, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
    }

    if (status.State == EngineState.Recording)
    {
        var text = $"Earshot - recording {status.CurrentApp} ({Durations.Short(status.RecordingElapsed)})";
        return (TrayBadge.Recording, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
    }

    if (transcribingText is not null)
    {
        var step = transcribing ? (int)Math.Floor(Math.Clamp(status.TranscribingProgress, 0, 1) * ProgressSteps) : 0;
        return (TrayBadge.Transcribing, step, $"Earshot - {transcribingText}");
    }

    return (TrayBadge.None, 0, status.Failed is { Count: > 0 } failed
        ? $"Earshot - listening; {failed.Count} transcription(s) failed (right-click to retry)"
        : "Earshot - listening");
}
```

Prioridade: **em pausa** (quando não está gravando) > **gravando** > **transcrevendo** (também quando há reuniões só
esperando) > **ocioso**. O selo mostra a coisa mais importante, o tooltip menciona tudo (`recording ms-teams (01:05);
transcribing 50%`). O passo é `floor(progresso × 8)` limitado a 0..8: 40 % é o passo 3 (três oitavos), 120 % é o
passo 8. `PhaseNote` acrescenta ` (identifying speakers)` durante a diarização, lido da primeira entrada ativa da
fila (gravadores mais antigos, sem fila, não recebem nada).

### Selos: WithBadge, WithRecordingDot, WithPausedBadge, WithTranscribingBadge

```csharp
private static Icon WithBadge(Icon icon, Action<Graphics> badge)
{
    using var bitmap = new Bitmap(IconSize, IconSize);
    using (var g = Graphics.FromImage(bitmap))
    using (var sized = new Icon(icon, IconSize, IconSize))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawIcon(sized, new Rectangle(0, 0, IconSize, IconSize));
        g.FillEllipse(Brushes.White, BadgeHalo);
        badge(g);
    }

    return Icon.FromHandle(bitmap.GetHicon());
}
```

1. Um bitmap transparente de 32×32; `new Icon(icon, 32, 32)` escolhe a imagem de 32 pixels do `.ico` (um arquivo de
   ícone guarda vários tamanhos).
2. Antialiasing, para que os círculos tenham bordas suaves.
3. Desenha o ícone do app, depois um **halo branco** (para o selo se destacar sobre qualquer cor de ícone), depois o
   próprio selo.
4. `bitmap.GetHicon()` converte para um handle de ícone Win32; `Icon.FromHandle` o embrulha.

| Selo | Desenho |
|---|---|
| Gravando | Círculo vermelho `RGB(230,32,32)` em `BadgeBounds`. |
| Em pausa | Círculo cinza `RGB(120,120,120)` e duas barras brancas. |
| Transcrevendo | Círculo laranja `RGB(240,120,0)` com uma fatia de pizza branca de `360 × step / 8` graus começando no topo (`-90°`); círculo cheio no passo 8; um ponto branco de 3 pixels no passo 0 "para que o selo nunca pareça vazio". |

`LoadAppIcon` extrai o ícone embutido no `earshot.exe` (`Icon.ExtractAssociatedIcon`, o `favicon.ico` definido por
`<ApplicationIcon>` no csproj) e, na falta dele, usa o ícone genérico de aplicativo do Windows.

### Notices, TrayMemory e TrayNotice: balões

```csharp
internal static IReadOnlyList<TrayNotice> Notices(TrayMemory previous, StatusSnapshot current)
{
    var notices = new List<TrayNotice>();
    if (current.State == EngineState.Recording && previous.State is not null and not EngineState.Recording)
    {
        notices.Add(new("Recording started", $"{current.CurrentApp} is using the microphone. Earshot is recording this meeting.", null, ToolTipIcon.Info));
    }

    if (current.LastTranscript is { } transcript && transcript != previous.Transcript && previous.State is not null)
    {
        notices.Add(new("Transcript ready", Path.GetFileName(transcript) + " (click to open)", transcript, ToolTipIcon.Info));
    }

    var failed = current.Failed?.Count ?? 0;
    if (failed > (previous.Failed ?? failed) && current.Failed is { Count: > 0 } list)
    {
        var meeting = list[^1];
        notices.Add(new("Transcription failed", $"The meeting of {meeting.StartedAt:dd/MM HH:mm} ({meeting.App}) could not be transcribed. Its audio is kept: right-click this icon and choose Retry.", null, ToolTipIcon.Error));
    }
    else if (current.LastError is { } error && error != previous.Error && previous.State is not null)
    {
        notices.Add(new("Earshot problem", error, null, ToolTipIcon.Warning));
    }

    return notices;
}
```

- `TrayMemory(State, Transcript, Error, Failed)` é um `readonly record struct` com as quatro coisas que importam.
  `default(TrayMemory)` tem `State == null`: representa "o ícone ainda não olhou".
- **Detecção de borda, não de nível.** Um balão é mostrado quando algo *muda*: a gravação começa (estado anterior
  conhecido e sem gravação), uma última transcrição diferente, mais falhas que antes. Na primeiríssima olhada
  (`previous.State is null`) nada é anunciado, para que iniciar o Earshot não repita notícias velhas.
- Uma contagem de falhas que cai (um retry deu certo) não diz nada; uma falha substitui um balão genérico de
  "problem" (`else if`), porque uma transcrição que falhou normalmente também define `LastError`.
- Os balões são devolvidos em ordem; o Windows os mostra um depois do outro, um posterior substituindo um anterior.
- `TrayNotice(Title, Text, File, Kind)` é o balão; `Kind` é `ToolTipIcon.Info/Warning/Error`.

O commit `f1de999` ("CLI: the tray decides its balloons in a pure function") tirou isto do `Refresh` para que possa
ser testado sem um ícone.

### Notify, ShowWarning, ShowForPage e OpenBalloonTarget

| Método | Comportamento |
|---|---|
| `Notify(title, text, file, kind)` | Guarda `file` em `_balloonFile`, limpa `_balloonPage` e chama `ShowBalloonTip(5000, ...)`. Só na thread do ícone. |
| `ShowWarning(title, text)` | **Qualquer thread** (usado pelos atalhos de captura de tela e de tarefa). Ignorado quando as notificações estão desligadas ou o invoker não está pronto; senão `invoker.BeginInvoke(() => Notify(...))` o posta para a thread do ícone. Exceções de um loop que está encerrando são engolidas. |
| `ShowForPage(title, text, page)` | **Qualquer thread**, com as mesmas proteções do `ShowWarning`. Posta um balão `Info` e depois define `_balloonPage = page` (depois do `Notify`, que o limpou). Usado pelos balões de tarefa. |
| `OpenBalloonTarget()` | No clique no balão: com um `_balloonPage`, `OpenApp(page)`; senão abre `_balloonFile` se ele ainda existir (`Shell.Open`, isto é, o app padrão para `.md`). |
| `OpenApp(page)` | `internal static`. `AppPageRequest.Write(page)` grava a página em `open-page.txt`, depois `ShowStatus()` abre o app ou o traz para a frente. O app pega o pedido (`AppPageRequest.Take`) quando inicia ou vem para a frente, e mostra aquela página; um pedido com mais de um minuto é ignorado. Sem o app, o dashboard abre e o pedido expira. |

Os balões de tarefa vêm do `RunCommand` (veja [cli-program-and-commands.md](cli-program-and-commands.md#runengineasync-o-próprio-gravador)),
não do `Notices`: são eventos do detector de tarefas, não mudanças no `status.json`.

| Balão | Quando | Com `TaskDetection.Notify` |
|---|---|---|
| "Task detected (12:34)", texto = o título da tarefa | `TaskDetector.Found`: uma tarefa foi encontrada durante a reunião | só `each` |
| "Tasks from the meeting", "N task(s) detected in ..., waiting for you." | `TaskDetector.Finished`: a lista foi movida para o lado da transcrição, e N > 0 tarefas ainda estão *New* | `each` e `quiet` |
| "Task marked", "Earshot will read what was said just before 12:34." | O atalho de tarefa, com uma reunião acompanhada | qualquer valor |
| "Task not marked" (aviso) | O atalho de tarefa, sem reunião acompanhada | qualquer valor (`ShowWarning`) |

Todos também precisam de `Output.Notifications` e de um ícone perto do relógio (`run --background`). Um clique em
qualquer um, menos o último, abre o app na página Tarefas.

### ShowStatus, ConfirmDiscard, OpenLastTranscript, OpenTranscripts, Truncate, Dispose

| Método | Comportamento |
|---|---|
| `ShowStatus()` | O app quando instalado; senão `Shell.Open(earshot.exe)`, que abre um console rodando `earshot` = o dashboard. Nos dois casos, a regra de uma janela só traz uma janela aberta para a frente em vez de abrir uma segunda. |
| `ConfirmDiscard()` | Um `MessageBox` (Sim/Não, **Não é o botão padrão**: `MessageBoxDefaultButton.Button2`) citando o app e a duração; no Sim, `DiscardCurrent` no thread pool. Uma ação destrutiva nunca fica a um clique de distância. |
| `OpenLastTranscript()` | A última transcrição do status, se o arquivo existir; senão `RecentTranscripts.Latest(dir)`; senão um balão de aviso "No transcript yet". |
| `OpenTranscripts()` | `Shell.OpenFolder(status.TranscriptsDir)` (cria a pasta se necessário). |
| `Truncate(text)` | Mantém 120 caracteres; senão 117 + `...`. |
| `Dispose()` | `_loop.Dispose()`: encerra o loop de mensagens; o `Run` então esconde e descarta o ícone. |

### TrayActions e TrayBadge

```csharp
internal sealed record TrayActions(Action Exit, Action RetryFailed, Action DiscardCurrent, Action<TimeSpan> Pause, Action Resume);

internal enum TrayBadge { None, Recording, Transcribing, Paused }
```

## StaMessageLoop

[`StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs). O ícone perto do relógio, o
atalho de captura de tela e o atalho de tarefa (`GlobalHotkey`) precisam todos do que qualquer interface gráfica do
Windows precisa: uma thread no **single-threaded apartment** (STA) que roda um **loop de mensagens**. A thread
principal do Earshot está ocupada com código assíncrono e não é STA, então cada um deles ganha sua própria thread. O
commit `6bd4874` extraiu esta classe das duas cópias do mesmo código que os dois primeiros tinham.

```csharp
internal sealed class StaMessageLoop : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;

    public StaMessageLoop(string name, ThreadStart body)
    {
        _thread = new Thread(body) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public Control? Invoker { get; private set; }

    public void Start()
    {
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(10));
    }

    public Control CreateInvoker()
    {
        Invoker = new Control();
        Invoker.CreateControl();
        return Invoker;
    }

    public void Run()
    {
        _context = new ApplicationContext();
        _ready.Set();
        Application.Run(_context);
    }

    public void Release() => _ready.Set();

    public void Dispose()
    {
        try
        {
            if (Invoker is { IsHandleCreated: true } invoker && _context is { } context)
            {
                invoker.Invoke(context.ExitThread);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }
}
```

| Linha | Por quê |
|---|---|
| `IsBackground = true` | Uma thread de segundo plano não mantém o processo vivo. Se o gravador retornar, o processo pode sair mesmo que o loop esteja travado. |
| `SetApartmentState(ApartmentState.STA)` | Precisa ser chamado **antes** do `Start`. O Windows Forms (e o ícone de notificação do shell, a área de transferência, o arrastar e soltar, o COM) exigem STA. |
| `_ready.Wait(10 s)` no `Start` | O `Start` só retorna quando o corpo está no seu loop (ou desistiu), para que o chamador saiba que o ícone existe ou que o atalho está registrado. O teto de 10 s impede que um corpo travado congele a inicialização. |
| `CreateInvoker` | Um `Control` com um handle de janela de verdade nesta thread. `Control.Invoke/BeginInvoke` a partir de outra thread posta uma mensagem para essa janela, então o delegate roda na thread do loop. Esse é o jeito padrão do WinForms de encaminhar chamadas entre threads. |
| `Run` | `ApplicationContext` é um loop de mensagens sem formulário principal; `Application.Run(context)` bombeia mensagens até `context.ExitThread()`. `_ready.Set()` logo antes: o loop está prestes a rodar. |
| `Release` | Para um corpo que falha ou decide não entrar no loop (atalho já ocupado): o `Start` para de esperar na hora, em vez de depois de 10 s. |
| `Dispose` | `invoker.Invoke(context.ExitThread)` pede ao loop, **a partir da própria thread dele**, que termine (encerrar um loop de mensagens a partir de outra thread não é permitido). Depois espera até 3 s pela thread. Erros quando o loop já se foi são ignorados. |

## AfterUpdate

```csharp
public static string[] Strip(string[] args, out int? previousProcessId)
{
    previousProcessId = null;
    var result = new List<string>(args.Length);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] != UpdateService.AfterUpdateArgument)
        {
            result.Add(args[i]);
            continue;
        }

        previousProcessId = 0;
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
        {
            previousProcessId = pid;
            i++;
        }
    }

    return [.. result];
}
```

`--after-update` pode aparecer em qualquer posição (ele é acrescentado no final por `UpdateService.Restart`, depois
dos argumentos originais). Quando encontrado, o resultado é pelo menos `0` (que quer dizer "depois de uma
atualização, pid desconhecido") e o pid é consumido se puder ser interpretado. `CultureInfo.InvariantCulture`: um
pid é feito de dígitos, seja qual for a localidade do usuário. Os argumentos restantes vão para o Spectre.

## RestartRequest

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

Uma caixa de correio de uma posição entre `RunCommand.UpdateLoopAsync` (que a preenche) e o final do `Program.cs`
(que a lê). Um campo estático serve: há um gravador por processo. `NewExecutable` é o arquivo baixado a instalar; um
`null` significaria "só reiniciar". Ganhou um arquivo próprio no commit `efa30b8`.

## ConsoleWindow

[`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs): três helpers Win32 via
[P/Invoke](../08-concepts/p-invoke.md) (`kernel32.dll`, `user32.dll`).

### DisableQuickEdit

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`StdInputHandle` é a constante `-10` (`STD_INPUT_HANDLE`). No console clássico do Windows (conhost), o *modo
QuickEdit* permite selecionar texto com o mouse. Enquanto uma seleção está ativa, o console **para de ler a saída do
programa**: qualquer `Console.Write` bloqueia. Para um dashboard ao vivo (e o comentário da classe diz: "our UI
thread"), isso significa uma tela congelada depois de um clique perdido. O método lê o modo de entrada, limpa
`ENABLE_QUICK_EDIT_MODE (0x40)` e liga `ENABLE_EXTENDED_FLAGS (0x80)`, que o Windows exige para que o bit do
QuickEdit seja levado em conta. Quando o stdin não é um console (redirecionado), `GetConsoleMode` falha e nada
acontece. Veja [console e terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Atenção.** O modo do console pertence ao console, não ao processo. O Earshot não restaura o modo anterior
> quando sai, então numa janela de console clássica o QuickEdit fica desligado depois de qualquer comando `earshot`
> (o Windows Terminal tem sua própria seleção e não é afetado).

### OnClose

```csharp
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

// ...

public static void OnClose(Action onClose)
{
    _closeHandler = controlType =>
    {
        // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
        if (controlType is 2 or 5 or 6)
        {
            onClose();
            return true;
        }

        return false;
    };
    SetConsoleCtrlHandler(_closeHandler, true);
}
```

- `SetConsoleCtrlHandler` registra uma função que o Windows chama **numa thread nova** quando chega um evento de
  console. Para fechamento/logoff/desligamento, o Windows espera o handler retornar, mas só por alguns segundos
  (cerca de 5 s para um fechamento), e depois mata o processo. O handler do `RunCommand` cancela o gravador e espera
  até 4 s para ele finalizar os arquivos WAV.
- `return true` = "tratado". `false` para Ctrl+C (0) e Ctrl+Break (1) deixa o próximo handler (o do .NET, que
  dispara `Console.CancelKeyPress`) cuidar deles.
- **Por que um campo estático?** O delegate é convertido num ponteiro de função nativo. Se nada no .NET mantivesse
  uma referência ao delegate, o garbage collector poderia liberá-lo enquanto o Windows ainda guarda o ponteiro; o
  próximo evento de console então derrubaria o processo. Guardá-lo num campo estático o mantém vivo.

> ⚠️ **Atenção.** A documentação da Microsoft sobre `SetConsoleCtrlHandler` diz que um processo que carrega
> `user32.dll` ou `gdi32.dll` é tratado como aplicação gráfica e o handler dele **não** é chamado no logoff e no
> desligamento. O gravador do ícone perto do relógio usa Windows Forms, então na prática o handler cobre o
> fechamento de uma janela de console (`run --foreground`); um desligamento durante uma reunião depende da
> recuperação de gravações inacabadas que o Earshot faz no próximo início (`RecoverUnfinished`, reparo do cabeçalho
> WAV; veja [core-pipeline.md](core-pipeline.md)).

### BringToFront

```csharp
public static void BringToFront()
{
    var console = GetConsoleWindow();
    if (console == IntPtr.Zero)
    {
        return;
    }

    var owner = GetWindow(console, 4); // GW_OWNER
    var window = owner != IntPtr.Zero ? owner : console;
    if (IsIconic(window))
    {
        ShowWindow(window, 9); // SW_RESTORE
    }

    SetForegroundWindow(window);
}
```

Chamado quando outro `earshot` pede a este dashboard que venha para a frente. No console clássico,
`GetConsoleWindow` é a janela visível. No **Windows Terminal**, é um substituto oculto ("pseudo console window")
cujo *dono* é a janela real do terminal, então é o dono que é trazido para a frente. `IsIconic` = minimizada;
`SW_RESTORE` desfaz a minimização. `SetForegroundWindow` só funciona se o Windows permitir que este processo assuma
o primeiro plano; o processo que pediu chamou `AllowSetForegroundWindow(ASFW_ANY)` antes exatamente por isso (veja
`FrontWindow.Signal`).

## CtrlCCancellation

[`CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs), criado por meio de
`Ui.CancelOnCtrlC(token)`.

Por padrão, Ctrl+C **mata** um programa de console .NET imediatamente. Os comandos longos do Earshot querem
"primeiro Ctrl+C = parar de forma limpa" (finalizar a gravação, manter o áudio). O .NET expõe isso por meio de
`Console.CancelKeyPress`: um handler que define `e.Cancel = true` mantém o processo vivo.

```csharp
public sealed class CtrlCCancellation : CancellationTokenSource
{
    private static readonly Lock Gate = new();
    private static readonly List<CtrlCCancellation> Open = [];
    private static bool _hooked;

    private readonly CancellationTokenRegistration _link;

    public CtrlCCancellation(CancellationToken token)
    {
        lock (Gate)
        {
            if (!_hooked)
            {
                Console.CancelKeyPress += (_, e) => e.Cancel |= Press();
                _hooked = true;
            }

            Open.Add(this);
        }

        _link = token.Register(static state => ((CtrlCCancellation)state!).CancelQuietly(), this);
    }

    internal static bool Press()
    {
        CtrlCCancellation[] open;
        lock (Gate)
        {
            open = [.. Open.Where(c => !c.IsCancellationRequested)];
        }

        foreach (var scope in open)
        {
            scope.CancelQuietly();
        }

        return open.Length > 0;
    }
    private void CancelQuietly()
    {
        try
        {
            Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the lookup and the cancel: it no longer has anyone to stop.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (Gate)
            {
                Open.Remove(this);
            }

            _link.Dispose();
        }

        base.Dispose(disposing);
    }
}
```

Como funciona:

1. A classe **é** um `CancellationTokenSource`, então os chamadores a usam como qualquer outro (`cts.Token`,
   `using`).
2. **Um único** handler de `CancelKeyPress` para o processo inteiro, ligado na primeira vez em que um escopo é
   criado (`_hooked`). Cada escopo se acrescenta a `Open`.
3. Um toque cancela **todo escopo aberto ainda não cancelado** e diz ao .NET para manter o processo vivo
   (`e.Cancel |= true`) se cancelou pelo menos um. Se todos os escopos abertos já estão cancelados (o usuário
   apertou Ctrl+C uma segunda vez) ou nenhum está aberto, `Press` devolve false, `e.Cancel` continua false e **o
   processo termina**. Esse é o contrato usual de console: primeiro toque = parada educada, segundo toque = parada
   à força.
4. `token.Register(...)` liga um token externo: quando ele é cancelado, o escopo também é (como
   `CreateLinkedTokenSource`). `static state => ...` evita capturar `this` numa closure.
5. `Dispose` remove o escopo de `Open`, para que um escopo terminado não "pegue" mais a tecla.

O motivo deste desenho está no commit `5ad55f3`. Antes, `Ui.CancelOnCtrlC` criava uma fonte ligada e acrescentava
mais um handler de `CancelKeyPress` a cada chamada; os handlers nunca eram removidos. No `earshot record`, o handler
da gravação continuava registrado durante a transcrição: quando o usuário apertava Ctrl+C para parar a transcrição,
o handler antigo (já cancelado, mas ainda sendo o que respondia) o engolia. Agora o escopo da gravação é descartado
depois de gravar, e o próximo toque chega ao escopo da transcrição.

```mermaid
sequenceDiagram
    participant U as Usuário
    participant H as Handler de CancelKeyPress
    participant R as Escopo da gravação
    participant T as Escopo da transcrição
    Note over R: aberto
    U->>H: Ctrl+C
    H->>R: Cancel() → a gravação para
    Note over R: descartado (removido de Open)
    Note over T: aberto
    U->>H: Ctrl+C
    H->>T: Cancel() → a transcrição para, áudio mantido
    U->>H: Ctrl+C
    H-->>U: nenhum escopo aberto → e.Cancel = false → o processo termina
```

## Ui

[`Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs), um helper estático usado por todos os comandos.

| Membro | Comportamento |
|---|---|
| `Interactive` | `AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`: um console de verdade onde perguntas podem ser respondidas. False nos testes, em pipes, no gravador oculto. |
| `Error(message)` | `[red]✗[/] message`; **a mensagem é escapada** (`Markup.Escape`), então qualquer texto (caminhos, mensagens de exceção) é seguro. |
| `Success`, `Info`, `Warning` | O mesmo com `[green]✓[/]`, `[grey]•[/]`, `[yellow]![/]`. Esses quatro símbolos são todo o vocabulário de retorno do Earshot. |
| `RequireEarshotClosed(reason)` | True quando nenhum gravador está rodando; senão `✗ Close Earshot first (<reason>), then run this command again.` |
| `LoadValidConfig(store)` | `store.Load()` (uma `InvalidOperationException` por JSON quebrado vira `✗` + null), depois `ConfigValidator.Validate`; imprime `Invalid configuration (path):` e uma linha com `-` por erro. Null quer dizer "saída 1". |
| `EnsureModelsAsync(options, askFirst, token)` | Veja abaixo. |
| `TaskProgress()` | Um display `Progress` com descrição, barra, porcentagem, tempo decorrido (apagado ao terminar). |
| `DownloadProgress()` | Descrição, barra, porcentagem, bytes baixados, velocidade, tempo restante; `AutoClear(false)` para que fique na tela. |
| `DownloadModelAsync(model, path, token)` | Uma barra de progresso de download alimentada pelo callback `(received, total)` de `ModelDownloader.DownloadAsync`; `MaxValue` é definido quando o total fica conhecido (começa em 1). |
| `Meter(level, width = 12)` | Uma barra de nível `█████░░░░░░░` a partir de um nível RMS de 0..1, usando `sqrt(level)` para que a fala baixa ainda mexa a barra (a intensidade percebida não é linear; veja [RMS e decibéis](../08-concepts/rms-and-decibels.md)). |
| `CancelOnCtrlC(token)` | `new CtrlCCancellation(token)`. |

`EnsureModelsAsync` garante que o que a transcrição precisa está no disco:

1. **Modelo do Whisper** (`ModelRequirements.IsMissing(options, RequiredModel.Whisper)`): só um modelo do catálogo
   pode ser baixado (um `Model.Path` personalizado que não existe é um erro). Com `askFirst` num console interativo,
   ele pergunta `Model large-v3... (size) is not downloaded yet. Download it now?`; recusar devolve false.
2. **Modelo de VAD** (detecção de atividade de voz, quando `Model.UseVad`): baixado sob um spinner; num erro de rede,
   só um aviso, porque o código recorre a um detector baseado em energia. Veja
   [detecção de atividade de voz](../08-concepts/voice-activity-detection.md).
3. **Modelos de diarização** (~32 MB) quando a diarização é usada; a falha é um aviso ("speakers will not be told
   apart").

## Dashboard

[`Dashboard.cs`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs) transforma um `StatusSnapshot` em
*renderables* do Spectre (objetos que sabem se desenhar). Ele é puro: mesmo status e mesmo `now` na entrada, mesmo
desenho na saída.

```mermaid
flowchart TD
    S["StatusSnapshot?"] --> N{"null ou desatualizado?"}
    N -- sim --> P0["Painel: Earshot is not running + rodapé"]
    N -- não --> O["Painel de visão geral (grid)"]
    O --> Q{"fila ou gravando?"}
    Q -- sim --> QP["Painel da fila (tabela, uma barra por reunião)"]
    Q -- não --> E["Painel de eventos (últimas 8 linhas de log)"]
    QP --> E
    E --> FT["markup do rodapé"]
```

### Render

```csharp
public static IRenderable Render(StatusSnapshot? status, string footer, DateTimeOffset now)
{
    if (status is null || status.IsStale(now))
    {
        return new Rows(
            new Panel(new Markup("[yellow]Earshot is not running.[/]\n[grey]Start it with 'earshot' or 'earshot run --background'.[/]"))
                .Header("[bold]Earshot[/]")
                .Border(BoxBorder.Rounded)
                .Expand(),
            new Markup(footer));
    }

    var queue = QueueOf(status);
    var parts = new List<IRenderable> { Overview(status, queue.Count) };
    if (queue.Count > 0 || status.State == EngineState.Recording)
    {
        parts.Add(QueuePanel(status, queue, now));
    }

    parts.Add(EventsPanel(status));
    parts.Add(new Markup(footer));
    return new Rows(parts);
}
```

`Rows` empilha renderables na vertical; `Panel` desenha uma caixa com um cabeçalho; `.Expand()` a deixa tão larga
quanto o console.

### Overview

Um `Grid` de duas colunas (rótulo em cinza, valor): **State** (`● Recording ms-teams 12:34` em vermelho,
`● Listening` em verde com "(waiting for an app to use the microphone)" no modo de atividade do microfone,
`❚❚ Paused until 15:30`, `■ Stopped`, `… Starting`), **Levels** durante a gravação (`Me █████░░ Others ███░░░`),
**Transcription** "idle, nothing waiting" quando a fila está vazia, **Model** e idioma, a pasta **Transcripts** como
um `[link]` (um hyperlink clicável nos terminais que suportam), a transcrição **Last** (relativa à pasta de
transcrições quando está dentro dela), **Error**, reuniões **Failed** com a dica de `earshot retry`. O cabeçalho
mostra a versão e o modo de gatilho.

Todo valor que vem de fora (nome do app, caminhos, mensagens de erro, nome do modelo) passa por `Markup.Escape`.

### QueuePanel

Uma `Table` sem bordas com sete colunas: ícone, reunião (hora + app), duração do áudio, status, barra de progresso,
porcentagem, tempo restante. As entradas em espera ficam em cinza com a barra vazia; a ativa usa a cor da fase
(`deepskyblue1` transcrevendo, `mediumpurple1` diarizando, `green` salvando) e mostra `step/steps` quando há várias
fases. Durante a gravação, uma última linha vermelha diz "queued when the call ends". O cabeçalho conta as reuniões
e quantas estão esperando.

### EventsPanel e EventColor

As últimas linhas de log com seu horário; erros em vermelho, avisos em amarelo, "transcript written" em verde,
"session starting" em vermelho, o resto em branco. `EngineEvents.IsTranscriptWritten/IsSessionStarting` reconhecem
essas mensagens; o commit `fcd216b` pôs a escrita e o reconhecimento dessas mensagens de log num único lugar, no
Core.

### Helpers

| Helper | Comportamento |
|---|---|
| `QueueOf(status)` | A fila publicada; para um **gravador mais antigo** (sem `Queue` no JSON dele) reconstrói uma a partir de `TranscribingSession` e `QueueLength`. Um dashboard de uma versão nova pode mostrar um gravador antigo durante uma atualização. |
| `Bar(value, color, width = 24)` | `━` repetido: a parte cheia na cor, o resto em `grey23`. |
| `Percent(value)` | `P0` na cultura invariante sem espaços (`40%`, não `40 %`). |
| `Left(left)` | `<1 min left`, `~12 min left` (até 90 min), `~1.5 h left`. |
| `When(time, now)` | `HH:mm` hoje, `dd/MM HH:mm` em outro dia. |
| `Relative(path, root)` | Caminho relativo à pasta de transcrições, a menos que esteja fora dela. |

## DashboardWindow

[`DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) é a face da CLI para o
[`FrontWindow`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) (Core). A regra (README, "The app and the
command line"): **uma janela do Earshot por vez**, o app ou o dashboard do terminal.

| Membro | Comportamento |
|---|---|
| `Name` | Nome base do objeto do kernel, repassado para `FrontWindow.Name` (`Local\Earshot.Dashboard`, com sufixo para `EARSHOT_HOME`). Os testes definem um único. |
| `CloseRequested` | Evento disparado (na thread que segura o mutex) quando o app pede ao dashboard que feche. |
| `TryClaim(wait)` | `FrontWindow.TryClaim(ConsoleWindow.BringToFront, () => CloseRequested?.Invoke(), wait)`. |
| `IsOutdated(recorderVersion)` | True quando a versão do gravador é mais nova que a deste processo **e** o `earshot.exe` no disco (seu `ProductVersion`) é pelo menos dessa versão, ou seja, a atualização foi instalada no lugar. |
| `ReopenWithNewVersion()` | Libera o papel e inicia o `earshot.exe` de novo com `UseShellExecute = true` (uma nova janela de console). |
| `Release()` | `FrontWindow.Release()`. |

### Por dentro do FrontWindow

```csharp
public static bool TryClaim(Action bringToFront, Action? onCloseRequested = null, TimeSpan wait = default)
{
    // A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
    // threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
    var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var stop = new ManualResetEventSlim();
    var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
    holder.Start();
    if (claimed.Task.GetAwaiter().GetResult())
    {
        _holder = holder;
        _stop = stop;
        return true;
    }

    stop.Dispose();
    AskToShow();
    return false;
}

private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop, Action bringToFront, Action? onCloseRequested)
{
    using var mutex = new Mutex(initiallyOwned: false, Name);
    try
    {
        if (!mutex.WaitOne(wait))
        {
            claimed.SetResult(false);
            return;
        }
    }
    catch (AbandonedMutexException)
    {
        // The previous window was closed abruptly (or handed over and exited): the role is ours.
    }

    using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
    using var close = onCloseRequested is null ? null : new EventWaitHandle(false, EventResetMode.AutoReset, CloseEventName);
    claimed.SetResult(true);
    WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
    int signaled;
    while ((signaled = WaitHandle.WaitAny(handles)) != 0)
    {
        if (signaled == 1)
        {
            bringToFront();
        }
        else
        {
            onCloseRequested!();
        }
    }

    mutex.ReleaseMutex();
}
```

Os pontos-chave (veja [objetos nomeados do kernel](../08-concepts/named-kernel-objects.md)):

- **Por que uma thread dedicada?** Um mutex pertence a uma *thread*, e só essa thread pode liberá-lo. O código do
  dashboard é `async` e pode continuar em qualquer thread depois de um `await`. Então uma thread de segundo plano
  pega o mutex, fica viva esperando eventos e libera o mutex ela mesma. Isso também explica o teste: um segundo
  `TryClaim` no mesmo processo falha, porque a nova thread que o seguraria não é a dona.
- **`AbandonedMutexException`**: lançada quando a thread dona anterior terminou sem liberar (processo morto, ou um
  dashboard que passou o papel e saiu). A espera ainda assim deu certo: o papel é nosso.
- **Três eventos.** `stop` (local, vindo de `Release`), `...Dashboard.Show` (outro Earshot quer que esta janela
  venha para a frente) e `...Dashboard.Close` (o app quer que o dashboard ceda o lugar). O app reivindica com
  `onCloseRequested: null`, então nunca escuta o `Close`: o app não cede o lugar a um dashboard.
- **Perder a reivindicação** sinaliza o evento `Show` da outra janela (`AskToShow`). `Signal` primeiro chama
  `AllowSetForegroundWindow(ASFW_ANY)`: o Windows só deixa um processo assumir o primeiro plano se o processo em
  primeiro plano permitir, e o processo que acabou de iniciar (pelo clique do usuário) tem esse direito para dar.
- `wait`: 0 normalmente; 10 s numa passagem de papel depois de uma atualização; o app espera 5 s depois de pedir a
  um dashboard que feche.

## E se...?

| Situação | O que acontece |
|---|---|
| O shell (Explorer) não está rodando quando o gravador inicia | Criar o `NotifyIcon` pode falhar; isso vai para o log ("Tray icon unavailable.") e a gravação continua sem ícone. |
| `Output.Notifications` é false | `Refresh`, `ShowWarning` e `ShowForPage` pulam os balões; o ícone e o tooltip continuam atualizando. |
| Um balão de tarefa é clicado, mas o app não está instalado | `OpenApp` grava `open-page.txt` e `ShowStatus` abre o dashboard no console; o pedido é ignorado depois de um minuto. |
| O `status.json` não pode ser lido por um segundo | `_status()` devolve null; o ícone mantém a última aparência. |
| O tooltip teria 130 caracteres | Cortado em 117 + `...` (o Windows lançaria exceção com 128). |
| Dois dashboards são abertos ao mesmo tempo | O `TryClaim` do segundo falha, ele sinaliza `Show` e sai; o primeiro vem para a frente. |
| O processo do dashboard é morto | A thread que segurava o mutex morre sem liberar: o próximo a reivindicar recebe `AbandonedMutexException` e assume o papel. |
| O usuário abre o app enquanto um dashboard está aberto | O app sinaliza `Close`; o `GiveWay` do dashboard cancela o loop dele, que libera o mutex; a reivindicação do app (esperando até 5 s) dá certo. |
| O Earshot se atualiza enquanto um dashboard está aberto | O novo gravador informa uma versão mais nova; `IsOutdated` vê o arquivo novo no disco; o dashboard define `EARSHOT_DASHBOARD_HANDOVER=1`, inicia um novo `earshot` e sai; o novo espera até 10 s pelo papel. |
| Ctrl+C no dashboard | Cancela o escopo dele: o dashboard termina, o gravador continua gravando (outro processo). |
| A janela de console do dashboard é fechada | Só o dashboard morre; nenhum handler de fechamento está registrado ali. |

## Configurações que afetam este módulo

| Chave | Padrão | Efeito |
|---|---|---|
| `Output.Notifications` | `true` | Balões do ícone perto do relógio (ao vivo: lido por um delegate a cada segundo). |
| `TaskDetection.Notify` | `each` | Balões de tarefa: `each` (um por tarefa e a contagem no fim), `quiet` (só a contagem no fim), `off`. Lido pelo `RunCommand` a cada evento. |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | O que "Open transcripts folder" e o dashboard mostram (chega pelo status). |
| `EARSHOT_HOME` | não definida | Acrescenta um sufixo a `Local\Earshot.Dashboard`, `.Run`, `.Stop`..., para que um teste ou uma cópia portátil tenha seu próprio papel de janela e sua própria trava. |
| `EARSHOT_BACKGROUND` | definida pelo Earshot | Marca o processo oculto do gravador. |
| `EARSHOT_DASHBOARD_HANDOVER` | definida pelo Earshot | Um dashboard que se reabre depois de uma atualização espera pelo papel. |

## Testes

| Teste | O que prova |
|---|---|
| `TrayIconTests.Shows_a_progress_badge_while_transcribing` | 40 % → passo 3, 0 % → passo 0, 120 % → passo 8; tooltip `transcribing 40%`. |
| `TrayIconTests.Queued_meetings_keep_the_badge_and_are_counted` | Reuniões em espera mostram o selo; `+1 waiting`. |
| `TrayIconTests.Recording_wins_over_transcribing_but_the_tooltip_mentions_both` | Prioridade dos selos e tooltip combinado. |
| `TrayIconTests.Idle_shows_the_plain_icon`, `Tooltip_mentions_failed_transcriptions`, `Paused_icon_and_tooltip` | As outras aparências. |
| `TrayIconTests.Menu_offers_what_applies_to_the_current_state` | `MenuState` para gravando, em pausa e sem status. |
| `TrayIconTests.A_long_tooltip_is_cut_to_what_windows_accepts` | 120 mantidos, 130 cortados em 117 + `...`, sempre < 128. |
| `TrayIconTests.Badges_are_drawn_in_their_colors` | Lê pixels dos ícones desenhados: borda cinza e barra branca (em pausa), ponto vermelho, metade esquerda laranja e metade direita branca no passo 4. |
| `TrayIconTests.Nothing_is_announced_about_what_was_already_so_when_the_tray_first_looks` | Nenhum balão na primeira olhada, e nada duas vezes. |
| `TrayIconTests.A_recording_that_starts_and_a_transcript_that_is_ready_are_announced_in_that_order` | Ordem, textos, o arquivo que um clique abre. |
| `TrayIconTests.A_failed_transcription_is_announced_instead_of_a_new_problem` | A falha vence o problema; menos falhas ficam em silêncio; um problema conhecido não é repetido. |
| `StaMessageLoopTests.Runs_the_body_on_a_thread_of_its_own_until_disposed` | Thread nomeada, de segundo plano, STA; `Invoker.Invoke` roda nela; `Dispose` a encerra. |
| `StaMessageLoopTests.A_body_that_gives_up_releases_start_at_once` | `Release` desbloqueia o `Start` bem antes de 10 s. |
| `StaMessageLoopTests.The_tray_icon_starts_and_goes_away` | Um `TrayIcon` real inicia e para em menos de 5 s. |
| `CtrlCCancellationTests.A_scope_that_is_done_gives_the_key_to_the_next_one` | O bug do `record` de `5ad55f3`. |
| `CtrlCCancellationTests.The_first_press_cancels_and_a_second_one_ends_the_process` | `Press()` true, depois false. |
| `CtrlCCancellationTests.The_outer_token_cancels_it_too` | Token ligado; um escopo já cancelado não pega a tecla. |
| `DashboardWindowTests.Only_one_dashboard_window_at_a_time` | Reivindica, segunda reivindicação recusada, libera, reivindica de novo. |
| `DashboardWindowTests.An_older_recorder_never_makes_the_window_reopen` | `IsOutdated` false para uma versão mais antiga ou que não pode ser interpretada. |
| `RunCommandTests.*` | `ShowLiveAsync`, veja [cli-program-and-commands.md](cli-program-and-commands.md#testes). |

## Autoavaliação

1. Por que o ícone perto do relógio precisa de uma thread própria, e por que essa thread precisa ser STA?
   <details><summary>Resposta</summary>As janelas do Windows Forms (a janela oculta por trás do <code>NotifyIcon</code>, o menu, o timer) pertencem à thread que as criou e só recebem eventos enquanto essa thread roda um loop de mensagens. O Windows Forms e os objetos do shell que ele usa exigem um single-threaded apartment. A thread principal está ocupada com código assíncrono e não é STA, então o <code>StaMessageLoop</code> cria uma thread STA dedicada que roda <code>Application.Run</code>.</details>
2. Como o `ShowWarning`, chamado a partir de uma thread do thread pool, mostra um balão com segurança?
   <details><summary>Resposta</summary>Ele chama <code>BeginInvoke</code> no controle invoker do loop, o que posta uma mensagem para a janela desse controle; o loop de mensagens da thread do ícone então roda <code>Notify</code> na thread do ícone.</details>
3. Para que serve o `TrayMemory`, e o que `default(TrayMemory)` significa?
   <details><summary>Resposta</summary>Ele guarda o estado, a última transcrição, o último erro e a contagem de falhas do status anterior, para que <code>Notices</code> anuncie só as mudanças. O <code>default</code> tem estado null: "o ícone ainda não olhou", então nada é anunciado na primeira olhada.</details>
4. Por que o `ConsoleWindow` guarda o delegate do handler num campo estático?
   <details><summary>Resposta</summary>O Windows guarda um ponteiro nativo para ele. Sem uma referência gerenciada, o garbage collector poderia coletar o delegate, e o próximo evento de console chamaria memória liberada.</details>
5. O que acontece no terceiro Ctrl+C no `earshot record`?
   <details><summary>Resposta</summary>O primeiro cancela o escopo da gravação, o segundo (depois que esse escopo foi descartado) cancela o escopo da transcrição; no terceiro não há nenhum escopo aberto e não cancelado, então <code>Press</code> devolve false, <code>e.Cancel</code> continua false e o .NET encerra o processo.</details>
6. Por que o `FrontWindow` pega o mutex dele numa thread dedicada?
   <details><summary>Resposta</summary>Um mutex pertence à thread que o adquiriu e só essa thread pode liberá-lo; o código assíncrono de interface pode continuar em outras threads. Uma thread dedicada adquire o mutex, espera os eventos de show/close/stop e o libera.</details>
7. Quando um dashboard se reabre sozinho, e por que ele confere o arquivo no disco?
   <details><summary>Resposta</summary>Quando o gravador informa uma versão mais nova que a do dashboard. Ele também confere que o <code>earshot.exe</code> no disco é pelo menos dessa versão, para só reiniciar quando iniciar o arquivo realmente der a versão nova (a atualização foi instalada no lugar).</details>

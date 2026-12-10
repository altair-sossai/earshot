# CLI: capturas de tela durante uma reunião

[← CLI: segundo plano e ícone perto do relógio](cli-background-and-tray.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [App: shell e serviços →](app-shell-and-services.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Cli/Screenshots`](../../../../src/Earshot.Cli/Screenshots)

```
src/Earshot.Cli/Screenshots/
├── ScreenshotHotkey.cs   ← registra o atalho global (RegisterHotKey) numa thread STA própria; captura → salva → retorno
│                           (+ delegate ScreenshotSink, HotkeyWindow privada)
├── WindowCapture.cs      ← copia da tela a janela em primeiro plano (ou o monitor sob o mouse) com BitBlt
│                           (+ record CapturedImage)
├── CaptureFeedback.cs    ← um som curto e um contorno colorido que deixa o clique passar e se apaga (azul salvo, vermelho falhou)
│                           (+ FlashForm privada)
└── Tones.cs              ← gera os dois sons como arquivos WAV PCM de 16 bits em memória
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Papel |
|---|---|
| [`Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Interpreta `"Shift+Win+X"` em flags de modificadores e um código de tecla virtual; também usado pelo `ConfigValidator` e pelo atalho de tarefa ([`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs)). |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) (`ScreenshotOptions`) | `Screenshots.Enabled`, `Hotkey`, `Sound`, `Flash`. |
| [`Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) `SaveScreenshot` | O destino usado pelo `run`: anexa o PNG à reunião sendo gravada, ou devolve null. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) `SessionStore.AddScreenshot`, `SessionScreenshot` | Grava o PNG na pasta de transcrições, com o nome do momento da gravação, e o registra no `session.json`. |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | `ReserveBasePath` (a pasta com o nome da futura transcrição), a inserção das imagens na transcrição. Veja [core-output.md](core-output.md). |
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs), [`RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | Iniciam o atalho. |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) `ShowWarning` | Balões de falha (quando há ícone perto do relógio). |
| [`Infrastructure/StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs) | A thread e o loop de mensagens em que o atalho vive. |
| Testes | [`tests/Earshot.Tests/Screenshots/ScreenshotTests.cs`](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs), `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting`. |
| Documentação do usuário | README "Screenshots during a meeting". |

## Para que serve

Durante uma chamada, muitas vezes a coisa mais importante está **na tela**: o sistema que está sendo discutido, uma
planilha, uma mensagem de erro. A transcrição diz "este campo aqui", o que não quer dizer nada uma semana depois.
Então, enquanto uma reunião está sendo gravada, apertar **`Shift+Win+X`** (configurável) captura a janela que está
na frente, na hora, sem diálogos, e a anexa à reunião naquele segundo. A transcrição então mostra a imagem entre as
falas ditas em volta dela:

```markdown
**[00:12:30] Speaker 1:** This is the reconciliation screen with today's refunds...

![Screenshot 00:12:34 - Reconciliation - Google Chrome](1400-ms-teams/00-12-34.png)
```

O retorno não pode atrapalhar a reunião: nenhuma janela pega o foco, nada é clicado. Um tique discreto e um breve
contorno azul dizem "salvo"; um som mais grave e um contorno vermelho (e um balão do ícone perto do relógio) dizem
"não salvo".

O commit `6799fa8` ("Capture the foreground window during a meeting with a global shortcut") acrescentou a
funcionalidade, com esta lista de objetivos: capturar a janela da frente, ou o monitor sob o mouse quando a área de
trabalho/barra de tarefas está na frente; retorno discreto; imagens guardadas com a sessão no momento da gravação e
inseridas onde foram tiradas; funcionar no `run` e no `record`; a retenção as apaga junto com a transcrição.

> 📖 **Do zero:** [Teclas de atalho globais](../08-concepts/global-hotkeys.md), [Captura de tela](../08-concepts/screen-capture.md),
> [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md), [P/Invoke](../08-concepts/p-invoke.md) e
> [Formato de arquivo WAV](../08-concepts/wav-file-format.md).

## O fluxo de uma captura

```mermaid
sequenceDiagram
    participant K as Teclado
    participant W as Windows (user32)
    participant H as HotkeyWindow (thread STA)
    participant C as WindowCapture
    participant P as Thread pool
    participant S as Destino (RecordingEngine.SaveScreenshot)
    participant F as CaptureFeedback
    K->>W: Shift+Win+X
    W->>H: WM_HOTKEY (id 0x4553)
    H->>F: Dismiss() (remove o contorno antigo, DwmFlush)
    H->>C: CaptureForeground()
    C-->>H: CapturedImage (bitmap, limites, título)
    H->>P: Task.Run: ToPng(), sink(png, title)
    P->>S: SaveScreenshot(png, window)
    S-->>P: SessionScreenshot ou null
    P->>H: BeginInvoke (de volta à thread STA)
    alt salva
        H->>F: Saved(bounds): tique + contorno azul
    else null (sem reunião) ou erro
        H->>F: Failed(bounds): som grave + contorno vermelho
        H->>W: balão do ícone (notify)
    end
```

## ScreenshotSink

```csharp
/// <summary>Saves a screenshot (PNG) into the meeting being recorded; returns null when nothing is being recorded.</summary>
internal delegate SessionScreenshot? ScreenshotSink(byte[] png, string? window);
```

O atalho não sabe para onde vão as capturas. Ele recebe uma função:

| Chamador | Destino |
|---|---|
| `run` (`RunCommand.RunEngineAsync`) | `engine.SaveScreenshot` (method group): sob a trava do engine, null quando não está gravando; senão `SessionStore.AddScreenshot(current, output, recorder.Elapsed, png, window)`. |
| `record` (`RecordCommand`) | Uma lambda que pega uma trava local e devolve null quando a gravação está parando; senão `store.AddScreenshot(session, ...)`. |

`SessionStore.AddScreenshot` (Core) reserva o futuro caminho base da transcrição uma vez por sessão
(`TranscriptWriter.ReserveBasePath(output, app, start, title)` → por exemplo `<TranscriptsDir>\2026-12-02\1400-ms-teams`,
criado como pasta), grava ali `00-12-34.png` (`MakeUnique` acrescenta um sufixo para duas capturas no mesmo
segundo), acrescenta um `SessionScreenshot(offset, fullPath, window title)` à sessão e salva o `session.json`. Assim
a imagem está no disco **na pasta de transcrições na hora**, mesmo que o Earshot trave antes de a transcrição ser
gravada; e uma reunião com capturas sempre é mantida, mesmo que seja mais curta que `Trigger.MinSessionSeconds`
(README).

## ScreenshotHotkey

[`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs).

### Constantes e campos

| Membro | Valor | Significado |
|---|---|---|
| `HotkeyId` | `0x4553` | Um id escolhido por nós para o `RegisterHotKey`; `0x45 0x53` são os códigos ASCII de "ES" (Earshot). O `WM_HOTKEY` o traz de volta em `wParam`. |
| `ModNoRepeat` | `0x4000` | `MOD_NOREPEAT`: segurar as teclas não dispara o atalho repetidas vezes. |
| `PerMonitorAwareV2` | `-4` | `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`, um valor de pseudo-handle. |
| `_hotkey` | `Hotkey` | O atalho interpretado. |
| `_options` | `ScreenshotOptions` | `Sound` e `Flash` são lidos daqui. |
| `_save` | `ScreenshotSink` | Para onde vai o PNG. |
| `_notify` | `Action<string,string>?` | `(title, message)` em caso de falha: o `ShowWarning` do ícone perto do relógio, ou null. |
| `_loop` | `StaMessageLoop("Earshot screenshots", Run)` | A thread dona da janela do atalho. |
| `_feedback` | `CaptureFeedback?` | Criado na thread do loop. |
| `_busy` | `bool` | True enquanto um PNG está sendo codificado e salvo; só é tocado na thread do loop. |

### Start

```csharp
public static ScreenshotHotkey? Start(ScreenshotOptions options, ScreenshotSink save, Action<string, string>? notify)
{
    if (!options.Enabled)
    {
        return null;
    }

    if (!Hotkey.TryParse(options.Hotkey, out var hotkey, out var error))
    {
        Log.Warning($"Screenshots disabled: Screenshots.Hotkey is invalid ({error}).");
        return null;
    }

    var listener = new ScreenshotHotkey(hotkey, options, save, notify);
    listener._loop.Start();
    return listener;
}
```

Uma fábrica estática que pode devolver `null`, o que os chamadores tratam com `using var screenshots = ...` (um
`using` em null é permitido e não faz nada). `Start` bloqueia até o loop rodar ou o corpo desistir
(`StaMessageLoop.Start` espera até 10 s). O ramo de atalho inválido é uma rede de segurança: o `ConfigValidator` já
recusa um `Screenshots.Hotkey` inválido quando as capturas estão ligadas, então `run` e `record` não chegariam até
aqui.

### Run: o corpo da thread

```csharp
private void Run()
{
    HotkeyWindow? window = null;
    try
    {
        // Physical pixels for window bounds, screen copy and the outline, on every monitor.
        SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        _loop.CreateInvoker();
        _feedback = new CaptureFeedback(_options.Sound, _options.Flash);

        window = new HotkeyWindow(OnHotkey);
        if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
        {
            var message = $"The screenshot shortcut {_hotkey} is already used by another app. Choose another one with 'earshot config set Screenshots.Hotkey <keys>'.";
            Log.Warning(message);
            _notify?.Invoke("Screenshot shortcut unavailable", message);
            return;
        }

        Log.Info($"Screenshot shortcut: {_hotkey}.");
        _loop.Run();
        UnregisterHotKey(window.Handle, HotkeyId);
    }
    catch (Exception ex)
    {
        // Screenshots are a convenience: recording keeps working without them.
        Log.Error("Screenshot shortcut unavailable.", ex);
    }
    finally
    {
        window?.DestroyHandle();
        _feedback?.Dispose();
        _loop.Invoker?.Dispose();
        _loop.Release();
    }
}
```

Linha a linha:

1. **`SetThreadDpiAwarenessContext(PerMonitorAwareV2)`.** Numa tela a 150 %, uma thread *sem* consciência de DPI
   enxerga um sistema de coordenadas virtualizado e reduzido: os retângulos das janelas sairiam errados e a cópia
   ficaria borrada ou cortada. Fazer *esta thread* ter consciência de DPI por monitor significa que todo retângulo
   que ela lê (limites de janela, limites de monitor) e toda janela que ela cria (o contorno) estão em **pixels
   físicos**, em todos os monitores, mesmo com escalas diferentes. É definido por thread, então o resto do Earshot
   não é afetado. Veja [captura de tela](../08-concepts/screen-capture.md).
2. `CreateInvoker()`: permite que a continuação do thread pool volte para esta thread depois.
3. O `CaptureFeedback` carrega os dois sons agora, uma vez só.
4. `HotkeyWindow`: uma janela *message-only* (só de mensagens, veja abaixo) que vai receber o `WM_HOTKEY`.
5. **`RegisterHotKey(hwnd, id, modifiers | MOD_NOREPEAT, vk)`**. O Windows passa a enviar `WM_HOTKEY` para essa
   janela sempre que a combinação é apertada, **seja qual for o aplicativo com o foco**, e o toque de tecla não é
   repassado a esse aplicativo. Falha quando outro programa registrou a mesma combinação; então o usuário é avisado
   (log, e um balão quando há ícone perto do relógio), e o corpo retorna **sem** rodar um loop. Veja
   [Teclas de atalho globais](../08-concepts/global-hotkeys.md).
6. `_loop.Run()` bombeia mensagens até ser descartado; depois, `UnregisterHotKey`.
7. `finally`: destrói a janela, descarta o retorno (os players de som), descarta o invoker e chama `Release()` para
   que o `Start` retorne mesmo quando o corpo terminou cedo. O teste
   `A_screenshot_shortcut_already_taken_is_reported_without_waiting` registra `Ctrl+Alt+Shift+F24` duas vezes: o
   segundo início precisa informar "Screenshot shortcut unavailable" e retornar em menos de 5 s.

> ⚠️ **Atenção.** Um atalho é registrado para uma **janela**, e o `WM_HOTKEY` é postado para a thread dona dessa
> janela. É por isso que a janela, o registro e o loop de mensagens vivem todos na mesma thread dedicada.

### HotkeyWindow

```csharp
private sealed class HotkeyWindow : NativeWindow
{
    private const int WmHotkey = 0x0312;
    private static readonly IntPtr MessageOnly = -3; // HWND_MESSAGE
    private readonly Action _pressed;

    public HotkeyWindow(Action pressed)
    {
        _pressed = pressed;
        CreateHandle(new CreateParams { Parent = MessageOnly });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam == HotkeyId)
        {
            _pressed();
            return;
        }

        base.WndProc(ref m);
    }
}
```

`NativeWindow` é o invólucro mais fino do Windows Forms em torno de um handle de janela: sem formulário, sem
pintura. Uma janela cujo pai é `HWND_MESSAGE` (`-3`) é uma **message-only window**: invisível, não enumerável,
fora do Alt+Tab; ela existe só para receber mensagens. `WndProc` é o procedimento de janela: o Windows Forms o chama
para cada mensagem que o loop despacha para esta janela. `WM_HOTKEY = 0x0312`; `wParam` é o id que registramos.

### OnHotkey

```csharp
private void OnHotkey()
{
    if (_busy || _feedback is not { } feedback)
    {
        return; // the previous screenshot is still being saved
    }

    CapturedImage captured;
    try
    {
        feedback.Dismiss();
        captured = WindowCapture.CaptureForeground();
    }
    catch (Exception ex) when (ex is InvalidOperationException or ExternalException or ArgumentException)
    {
        Fail(null, $"Could not capture the screen: {ex.Message}");
        return;
    }

    // Encoding and writing the PNG takes a moment: keep the shortcut responsive meanwhile.
    _busy = true;
    Task.Run(() =>
    {
        using (captured)
        {
            return _save(captured.ToPng(), captured.Window);
        }
    }).ContinueWith(task => _loop.Invoker?.BeginInvoke(() =>
    {
        _busy = false;
        if (task.IsFaulted)
        {
            var error = task.Exception?.GetBaseException();
            Log.Error("Could not save the screenshot.", error);
            Fail(captured.Bounds, $"Could not save the screenshot: {error?.Message}");
        }
        else if (task.Result is null)
        {
            Log.Info("Screenshot not saved: no meeting is being recorded.");
            Fail(captured.Bounds, "No meeting is being recorded, so the screenshot was not saved.");
        }
        else
        {
            feedback.Saved(captured.Bounds);
        }
    }), TaskScheduler.Default);
}
```

O desenho divide o trabalho conforme o que precisa ser rápido e onde:

| Passo | Thread | Por quê |
|---|---|---|
| Verificação de `_busy` | STA | Um toque enquanto a captura anterior ainda está sendo salva é ignorado (não há fila de capturas). |
| `feedback.Dismiss()` | STA | O contorno anterior é removido **e a tela é atualizada** (`DwmFlush`) antes de copiar; senão a moldura azul da última captura apareceria nesta. |
| `CaptureForeground()` | STA | Copia os pixels **na hora**, enquanto a tela ainda mostra o que o usuário via ao apertar. Também precisa rodar na thread com consciência de DPI. |
| `ToPng()` + `_save(...)` | thread pool (`Task.Run`) | A codificação em PNG de uma janela 4K e a gravação em disco levam dezenas de milissegundos (*ilustrativo*); fazer isso na thread STA bloquearia o loop de mensagens (o timer de esmaecimento do contorno, o próximo atalho). |
| resultado → retorno | STA de novo (`BeginInvoke`) | O `CaptureFeedback` cria e anima uma janela Windows Forms: precisa rodar na thread que é dona dela. |

Detalhes:

- `using (captured)` descarta o bitmap assim que os bytes do PNG existem. `captured.Bounds` é um `Rectangle` (um
  valor), ainda utilizável depois do descarte.
- `ContinueWith(..., TaskScheduler.Default)`: a continuação em si roda no pool; ela só posta para a thread STA.
  Passar o scheduler explicitamente evita rodar em qualquer scheduler que por acaso seja o atual.
- Os três desfechos: uma exceção (no log, vermelho), `null` (nenhuma reunião sendo gravada: um log `Info`, contorno
  vermelho, um balão "No meeting is being recorded, so the screenshot was not saved.") ou uma captura salva (tique
  e contorno azul).
- As exceções de captura tratadas são as que o `WindowCapture` e o GDI+ podem lançar: `InvalidOperationException`
  ("The foreground window is not on screen."), `ExternalException` (a base da `Win32Exception` vinda do `BitBlt` e
  dos erros do GDI+), `ArgumentException` (o GDI+ recusa um bitmap enorme).

### Fail e Dispose

`Fail(area, message)` toca o retorno de falha (contorno só quando uma área é conhecida) e chama `_notify("Screenshot
not saved", message)`. `Dispose()` é `_loop.Dispose()`: encerra o loop, e o código do `Run` depois de `_loop.Run()`
cancela o registro do atalho e faz a limpeza.

### As declarações de P/Invoke

| Função | DLL | Uso |
|---|---|---|
| `RegisterHotKey(HWND, int, uint, uint)` | user32 | Registrar o atalho para o sistema todo. `SetLastError = true` para que `Marshal.GetLastWin32Error` pudesse dizer o motivo (não usado: qualquer falha é informada do mesmo jeito). |
| `UnregisterHotKey(HWND, int)` | user32 | Liberá-lo. |
| `SetThreadDpiAwarenessContext(IntPtr)` | user32 | Consciência de DPI por monitor para esta thread (Windows 10 1607+). |

## Hotkey (Core)

[`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) fica no Core porque o `ConfigValidator` também
precisa dele (um atalho errado é um erro de configuração que o `earshot config set` recusa na hora). O mesmo
interpretador confere `TaskDetection.Hotkey` (`Shift+Win+K` por padrão, quando não vazio) e é usado pelo
`GlobalHotkey`, o atalho de tarefa, que segue o mesmo padrão do `ScreenshotHotkey` com o próprio id `0x4554`
("ET"). Veja [atalhos globais](../08-concepts/global-hotkeys.md).

```csharp
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8 }

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

Os valores do enum são exatamente `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN`, então `(uint)_hotkey.Modifiers`
pode ser passado ao `RegisterHotKey` como está. `[Flags]` permite combiná-los com `|`.

### TryParse

```csharp
var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
if (parts.Length == 0 || parts.Any(p => p.Length == 0))
{
    error = "expected a shortcut such as \"Shift+Win+X\"";
    return false;
}

var modifiers = HotkeyModifiers.None;
foreach (var part in parts[..^1])
{
    if (!ModifierNames.TryGetValue(part, out var modifier))
    {
        error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
        return false;
    }

    if (modifiers.HasFlag(modifier))
    {
        error = $"modifier '{part}' is repeated";
        return false;
    }

    modifiers |= modifier;
}

if (!TryParseKey(parts[^1], out var code, out var name))
{
    error = ModifierNames.ContainsKey(parts[^1])
        ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
        : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
    return false;
}

var candidate = new Hotkey(modifiers, code, name);
if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
{
    error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
    return false;
}
```

- Divide em `+`, aparando espaços (`"win + shift + x"` funciona). Uma parte vazia (`"Shift+"`, `""`) é recusada.
- Tudo menos a última parte precisa ser um modificador: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`, sem
  diferenciar maiúsculas (`StringComparer.OrdinalIgnoreCase`). Repetições são recusadas.
- A última parte é a tecla. A mensagem de erro distingue "você terminou com um modificador" de "tecla
  desconhecida".
- **Uma tecla sozinha é recusada**, a menos que nunca seja digitada no uso normal: `CanStandAlone` é
  `PrintScreen (0x2C)`, `Pause (0x13)` ou `F13`–`F24 (0x7C–0x87)`. Registrar só `X` roubaria todo "x" que o usuário
  digitasse em qualquer aplicativo.

### TryParseKey

| Entrada | Código de tecla virtual | Por que esse código |
|---|---|---|
| Uma letra ou dígito ASCII | O próprio caractere em maiúscula (`'X'` = `0x58`, `'5'` = `0x35`) | Os códigos de tecla virtual do Windows para A–Z e 0–9 são iguais aos códigos ASCII. |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `VK_F1` é `0x70`, consecutivos. |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, setas, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | da tabela `NamedKeys` | Valores `VK_` fixos. |

`ToString()` reconstrói uma forma canônica numa ordem fixa (`Ctrl+Alt+Shift+Win+Key`), então `"win + shift + x"` é
mostrado e registrado como `Shift+Win+X`, e `PrtSc` como `PrintScreen`.

## WindowCapture e CapturedImage

[`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs).

```csharp
internal sealed record CapturedImage(Bitmap Image, Rectangle Bounds, string? Window) : IDisposable
{
    public byte[] ToPng()
    {
        using var stream = new MemoryStream();
        Image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public void Dispose() => Image.Dispose();
}
```

`Bounds` é onde a imagem estava na tela, em pixels físicos (usado para desenhar o contorno no mesmo lugar);
`Window` é o título da janela (mostrado na transcrição), null para um monitor inteiro.

### Por que copiar a tela?

O comentário da classe explica a decisão principal: **copiar a tela** (em vez de pedir à janela que se pinte, como
faz o `PrintWindow`) funciona com todo tipo de app, incluindo janelas Chromium/WebView2 renderizadas pela GPU, como
Teams, WhatsApp e navegadores. Essas janelas muitas vezes saem pretas ou vazias quando se pede que se desenhem fora
da tela. O custo: o que estiver cobrindo a janela (uma notificação, outra janela por cima) também sai na imagem.
Para um botão de "capturar o que estou vendo", essa é a troca certa.

### CaptureForeground

```csharp
public static CapturedImage CaptureForeground()
{
    var window = GetForegroundWindow();
    string? title = null;
    Rectangle bounds;
    if (window != IntPtr.Zero && !IsIconic(window) && !IsShell(window) && TryGetBounds(window, out bounds))
    {
        title = GetTitle(window);
    }
    else
    {
        bounds = MonitorUnderCursor();
    }

    bounds.Intersect(VirtualScreen());
    if (bounds.Width <= 0 || bounds.Height <= 0)
    {
        throw new InvalidOperationException("The foreground window is not on screen.");
    }

    var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
    try
    {
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var target = graphics.GetHdc();
            var screen = GetDC(IntPtr.Zero);
            try
            {
                // CAPTUREBLT includes layered windows (menus, tooltips, overlays) as they are shown.
                // (Graphics.CopyFromScreen rejects that flag combination.)
                if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt))
                {
                    throw new Win32Exception();
                }
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                graphics.ReleaseHdc(target);
            }
        }

        return new CapturedImage(bitmap, bounds, title);
    }
    catch
    {
        bitmap.Dispose();
        throw;
    }
}
```

1. **O que capturar.** A janela em primeiro plano (`GetForegroundWindow`), a menos que não haja nenhuma, que ela
   esteja minimizada (`IsIconic`), que seja a área de trabalho ou a barra de tarefas (`IsShell`), ou que seus
   limites não possam ser lidos. Nesses casos: o **monitor sob o mouse** inteiro. Apertar o atalho com a área de
   trabalho na frente quer dizer "a tela que estou olhando".
2. **Recortar pela tela virtual.** A *tela virtual* é o retângulo que contém todos os monitores
   (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN` = 76–79). Uma janela
   maximizada passa alguns pixels além do seu monitor; uma janela arrastada até a metade para fora da tela tem
   partes que não existem como pixels. `Intersect` mantém o que pode ser copiado. As coordenadas podem ser negativas
   (um monitor à esquerda do principal).
3. **Um bitmap de 24 bits** (sem alfa: a tela não tem, e o PNG fica menor).
4. **`BitBlt` a partir do DC da tela.** `GetDC(NULL)` é um device context da tela inteira. `graphics.GetHdc()` dá o
   DC do bitmap. `BitBlt` copia um retângulo de um para o outro com a operação raster `SRCCOPY | CAPTUREBLT`.
   `CAPTUREBLT (0x40000000)` pede para incluir as **janelas em camadas** (menus abertos, tooltips, sobreposições),
   que de outra forma ficam de fora. O `Graphics.CopyFromScreen` do .NET seria mais simples, mas recusa essa
   combinação de flags (comentário no código).
5. **Liberar no `finally`.** DCs da tela são um recurso limitado do sistema: `ReleaseDC` e `ReleaseHdc` sempre
   rodam.
6. **`catch { bitmap.Dispose(); throw; }`**: se algo falhar depois que o bitmap foi criado, ele é liberado antes de
   a exceção seguir (o chamador nunca o recebeu, então ninguém mais o liberaria).

### TryGetBounds: a moldura visível

```csharp
private static bool TryGetBounds(IntPtr window, out Rectangle bounds)
{
    if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out var rect, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(window, out rect))
    {
        bounds = Rectangle.Empty;
        return false;
    }

    bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
    return bounds.Width > 0 && bounds.Height > 0;
}
```

No Windows 10 e 11, `GetWindowRect` inclui uma **borda de redimensionamento invisível** de vários pixels em volta de
cada janela (a área em que o mouse vira uma seta de redimensionar). Capturar esse retângulo incluiria uma faixa do
que estiver atrás. `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)` pede ao Desktop Window Manager a moldura
visível. Ele devolve um `HRESULT` (0 = sucesso); só se ele falhar o código recorre ao `GetWindowRect`.

### Helpers

| Helper | Comportamento |
|---|---|
| `MonitorUnderCursor()` | `GetCursorPos`, `MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST = 2)`, `GetMonitorInfo` → o retângulo inteiro do monitor (`rcMonitor`, não a área de trabalho útil, então a barra de tarefas entra). Na falta, a tela virtual. |
| `VirtualScreen()` | `GetSystemMetrics(76..79)`. |
| `IsShell(window)` | O nome da classe (`GetClassName`) é `Progman` ou `WorkerW` (área de trabalho), `Shell_TrayWnd` ou `Shell_SecondaryTrayWnd` (barras de tarefas). |
| `GetTitle(window)` | `GetWindowTextLength` + `GetWindowText`; null quando vazio. |
| `Rect`, `NativePoint`, `MonitorInfo` | Structs `[StructLayout(LayoutKind.Sequential)]` que correspondem campo a campo a `RECT`, `POINT`, `MONITORINFO` do Win32. `MonitorInfo.Size` precisa ser definido como `Marshal.SizeOf<MonitorInfo>()` antes da chamada: o Win32 o usa para saber qual versão da struct recebeu. |

## CaptureFeedback e FlashForm

[`CaptureFeedback.cs`](../../../../src/Earshot.Cli/Screenshots/CaptureFeedback.cs). O comentário estabelece a regra:
"Discreet confirmation that never takes the focus" (confirmação discreta que nunca rouba o foco). Precisa ser usado
a partir da thread de interface das capturas.

```csharp
internal sealed class CaptureFeedback(bool sound, bool flash) : IDisposable
{
    private static readonly Color SavedColor = Color.FromArgb(0, 120, 212);
    private static readonly Color FailedColor = Color.FromArgb(214, 40, 40);

    private readonly SoundPlayer? _saved = sound ? Load(Tones.Success()) : null;
    private readonly SoundPlayer? _failed = sound ? Load(Tones.Failure()) : null;
    private FlashForm? _flash;

    public void Saved(Rectangle area)
    {
        Play(_saved);
        Flash(area, SavedColor);
    }

    public void Failed(Rectangle? area)
    {
        Play(_failed);
        if (area is { } bounds)
        {
            Flash(bounds, FailedColor);
        }
    }

    // ...
}
```

`RGB(0, 120, 212)` é o azul da cor de destaque padrão do Windows (`#0078D4`).

Ele usa um *primary constructor* do C# 12 (`(bool sound, bool flash)`): os parâmetros ficam disponíveis na classe
inteira. Com `Sound = false`, nenhum player chega a ser criado.

| Membro | Comportamento |
|---|---|
| `Load(wav)` | `new SoundPlayer(new MemoryStream(wav))` e `Load()` agora, para que tocar depois seja instantâneo. |
| `Play(player)` | `player?.Play()` (assíncrono, retorna na hora). `InvalidOperationException` / `TimeoutException` (sem dispositivo de áudio) são ignoradas: "the outline is still shown". |
| `Flash(area, color)` | Se o contorno está ligado: descarta qualquer contorno anterior, cria um `FlashForm`, assina o `Finished` dele (descartá-lo e limpar `_flash` se ainda for o atual) e o inicia. |
| `Dismiss()` | Descarta o contorno atual na hora e chama `DwmFlush()`, que espera até o Desktop Window Manager compor o próximo quadro, ou seja, até o contorno realmente sumir da tela. Chamado antes de cada captura. |
| `Dispose()` | Descarta o contorno e os dois players. |

### FlashForm

Um `Form` que **deixa o clique passar, nunca é ativado, fica por cima de tudo e se apaga sozinho**:

```csharp
private const int WsExTopmost = 0x8;
private const int WsExTransparent = 0x20;
private const int WsExToolWindow = 0x80;
private const int WsExNoActivate = 0x08000000;
private const int Thickness = 4;
private const int HoldMs = 250;
private const int FadeMs = 350;
private const double StartOpacity = 0.95;

// ...

public FlashForm(Rectangle area, Color color)
{
    _area = area;
    _color = color;
    FormBorderStyle = FormBorderStyle.None;
    ShowInTaskbar = false;
    StartPosition = FormStartPosition.Manual;
    AutoScaleMode = AutoScaleMode.None;
    BackColor = Color.Magenta;
    TransparencyKey = Color.Magenta; // the inside stays see-through
    Opacity = StartOpacity;
    Bounds = area;
    _timer.Tick += (_, _) => Tick();
}

protected override bool ShowWithoutActivation => true;

protected override CreateParams CreateParams
{
    get
    {
        var parameters = base.CreateParams;
        parameters.ExStyle |= WsExTopmost | WsExTransparent | WsExToolWindow | WsExNoActivate;
        return parameters;
    }
}
```

| Configuração | Efeito |
|---|---|
| `FormBorderStyle.None`, `ShowInTaskbar = false` | Sem barra de título, sem botão na barra de tarefas. |
| `BackColor = TransparencyKey = Magenta` | Todo pixel magenta é totalmente transparente: só a borda de 4 pixels pintada no `OnPaint` fica visível. |
| `Opacity = 0.95` | A janela passa a ser *em camadas*; a opacidade pode então ser animada. |
| `WS_EX_TOPMOST` | Acima das janelas normais. |
| `WS_EX_TRANSPARENT` | Os cliques do mouse passam **através** dela para a janela de baixo. |
| `WS_EX_TOOLWINDOW` | Fora do Alt+Tab. |
| `WS_EX_NOACTIVATE` + `ShowWithoutActivation` | Mostrá-la nunca rouba o foco do app da reunião (digitar num chat não é interrompido). |
| `AutoScaleMode.None`, `WndProc` ignorando `WM_DPICHANGED (0x02E0)` | Os limites já estão em pixels físicos (a thread tem consciência de DPI por monitor): o Windows Forms não deve reescalar nem mover o formulário quando ele cair num monitor com outro DPI. |

`Start()` mostra o formulário, define os limites **de novo** depois do `Show()` (pixels físicos; mostrar pode
ajustá-los) e inicia um timer de 15 ms. `OnPaint` preenche quatro retângulos (em cima, embaixo, à esquerda, à
direita) com `Thickness = 4`. `Tick` mantém a opacidade cheia por 250 ms e depois esmaece de forma linear ao longo
de 350 ms:

```csharp
var opacity = StartOpacity * (1 - ((elapsed - HoldMs) / FadeMs));
```

e dispara `Finished` quando chega a 0. O contorno inteiro dura 600 ms.

## Tones

[`Tones.cs`](../../../../src/Earshot.Cli/Screenshots/Tones.cs): "Short, quiet feedback sounds generated in memory
(no sound files to ship)" (sons de retorno curtos e baixos gerados em memória, sem arquivos de som para
distribuir).

```csharp
private const int SampleRate = 44100;

public static byte[] Success() => Wav([(1568, 0.04), (0, 0.025), (2093, 0.06)], volume: 0.12);
public static byte[] Failure() => Wav([(392, 0.09), (0, 0.035), (262, 0.16)], volume: 0.2);
```

| Som | Notas | Caráter |
|---|---|---|
| Sucesso | 1568 Hz (G6) por 40 ms, 25 ms de silêncio, 2093 Hz (C7) por 60 ms; volume 12 % | Dois bipes suaves, agudos, *ascendentes*. |
| Falha | 392 Hz (G4) por 90 ms, 35 ms de silêncio, 262 Hz (≈ C4) por 160 ms; volume 20 % | Duas notas mais graves, *descendentes*. |

(Os nomes das notas são os nomes padrão do temperamento igual para essas frequências.) Ascendente = bom,
descendente = ruim é uma convenção comum de design de som; a falha é mais alta e mais longa porque precisa de
atenção.

### Wav: síntese

```csharp
foreach (var (hz, seconds) in notes)
{
    var count = (int)(seconds * SampleRate);
    var fade = Math.Min(count / 2, SampleRate / 200); // 5 ms
    for (var i = 0; i < count; i++)
    {
        if (hz <= 0)
        {
            samples.Add(0);
            continue;
        }

        var envelope = Math.Min(1, Math.Min(i, count - 1 - i) / (double)Math.Max(fade, 1));
        var decay = Math.Exp(-3.0 * i / count);
        samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / SampleRate) * envelope * decay * volume * short.MaxValue));
    }
}
```

Cada amostra é uma senoide `sin(2π·f·t)` com `t = i / 44100`, multiplicada por:

- um **envelope**: uma rampa linear de subida nos primeiros 5 ms (`SampleRate / 200` = 220 amostras) e de descida
  nos últimos 5 ms. Começar ou parar uma senoide de forma abrupta produz um **clique** audível (um salto repentino
  na forma de onda);
- um **decaimento** `e^(-3·i/count)`: a nota se apaga até uns 5 % no final (`e^-3 ≈ 0.05`), como um sino tocado, o
  que soa mais suave que um bipe chapado;
- o **volume** e `short.MaxValue` (32767) para escalar para inteiros de 16 bits.

Exemplo resolvido: o som de sucesso tem `0.04 × 44100 = 1764` + `0.025 × 44100 = 1102` + `0.06 × 44100 = 2646` =
**5512 amostras** (125 ms), ou seja, `5512 × 2 = 11024` bytes de dados, 11068 bytes com o cabeçalho. O teste confere
que todo som tem entre 0.05 e 0.5 s.

### Wav: o cabeçalho do arquivo

```csharp
var dataBytes = samples.Count * 2;
writer.Write("RIFF"u8);
writer.Write(36 + dataBytes);
writer.Write("WAVE"u8);
writer.Write("fmt "u8);
writer.Write(16);
writer.Write((short)1); // PCM
writer.Write((short)1); // mono
writer.Write(SampleRate);
writer.Write(SampleRate * 2);
writer.Write((short)2);
writer.Write((short)16);
writer.Write("data"u8);
writer.Write(dataBytes);
```

| Escrita | Campo | Valor aqui |
|---|---|---|
| `"RIFF"`, `36 + dataBytes` | Id do chunk RIFF e tamanho de tudo o que vem depois deste campo | cabeçalho de 44 bytes menos os 8 primeiros, mais os dados |
| `"WAVE"` | Tipo do formato | |
| `"fmt "`, `16` | Id do chunk de formato e seu tamanho | 16 bytes para PCM |
| `(short)1` | Formato de áudio | 1 = PCM (inteiros, sem compressão) |
| `(short)1` | Canais | mono |
| `SampleRate` | Amostras por segundo | 44100 |
| `SampleRate * 2` | Bytes por segundo | 88200 (taxa × alinhamento de bloco) |
| `(short)2` | Alinhamento de bloco | canais × 2 bytes |
| `(short)16` | Bits por amostra | 16 |
| `"data"`, `dataBytes` | Id do chunk de dados e tamanho | amostras × 2 |

O cabeçalho canônico de 44 bytes de um WAV PCM, escrito à mão. `"RIFF"u8` é um literal de string UTF-8 (um
`ReadOnlySpan<byte>`), então os quatro bytes ASCII são gravados sem etapa de codificação. O `BinaryWriter` grava
inteiros little-endian, que é o que o WAV espera. Veja [formato de arquivo WAV](../08-concepts/wav-file-format.md) e
[amostragem e PCM](../08-concepts/sampling-and-pcm.md). Os sons tocam a 44,1 kHz, ao contrário das gravações, que
são de 16 kHz (o que o Whisper quer); um bipe de retorno é para ouvidos humanos.

## E se...?

| Situação | O que acontece |
|---|---|
| O atalho é apertado sem nenhuma reunião sendo gravada | O destino devolve null: som grave, contorno vermelho, balão "No meeting is being recorded, so the screenshot was not saved." (com ícone perto do relógio), log Info. |
| Outro app é dono de `Shift+Win+X` | `RegisterHotKey` falha: log de aviso, balão "Screenshot shortcut unavailable" com a dica de `config set`; gravação não afetada. |
| `Screenshots.Hotkey` é alterado com o Earshot rodando | `Screenshots.*` só vale após reiniciar (`LiveConfig`): o novo atalho passa a valer depois de um reinício (o README diz isso). |
| O atalho é inválido no `config.json` | O `ConfigValidator` recusa a configuração inteira ("Screenshots.Hotkey is invalid: ..."), então o Earshot não inicia até que seja corrigido ou que `Screenshots.Enabled` seja false. |
| A área de trabalho ou a barra de tarefas está na frente | O monitor inteiro sob o mouse é capturado, sem título de janela. |
| A janela em primeiro plano está minimizada | O mesmo: o monitor sob o mouse. |
| A janela está parcialmente fora da tela | Só a parte visível (recortada pela tela virtual) é capturada; o contorno é desenhado ali. |
| A janela está totalmente fora da tela | `InvalidOperationException("The foreground window is not on screen.")` → "Could not capture the screen", sem contorno (sem área). |
| Dois toques em sequência rápida | O segundo é ignorado enquanto o primeiro PNG está sendo salvo (`_busy`). |
| Duas capturas no mesmo segundo | `FileNameTemplate.MakeUnique` dá outro nome ao segundo arquivo. |
| Nenhum dispositivo de saída de áudio | O som falha em silêncio; o contorno é mostrado. |
| Uma tela com escala de 150 %, ou dois monitores com escalas diferentes | A thread tem consciência de DPI por monitor: limites, cópia e contorno estão em pixels físicos. |
| Compartilhando a tela *com o som do computador* | O tique toca nos alto-falantes e pode ser ouvido pelos outros (README); `Screenshots.Sound = false` o desliga. |
| Disco cheio ao salvar | O destino lança uma exceção; `task.IsFaulted` → log de erro, contorno vermelho, "Could not save the screenshot: ...". |
| Conteúdo protegido (vídeo com DRM) | Sem tratamento especial: copiar a tela dá o que o compositor devolver para ele (muitas vezes preto). *Não verificado no código.* |

## Configurações que afetam este módulo

| Chave | Padrão | Validação | Ao vivo? |
|---|---|---|---|
| `Screenshots.Enabled` | `true` | — | Reiniciar (`Screenshots.*` só vale após reiniciar). |
| `Screenshots.Hotkey` | `"Shift+Win+X"` | `Hotkey.TryParse` quando ligado | Reiniciar. |
| `Screenshots.Sound` | `true` | — | Reiniciar. |
| `Screenshots.Flash` | `true` | — | Reiniciar. |
| `Output.Notifications` | `true` | — | Ao vivo (só afeta os balões de falha, pelo ícone perto do relógio). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | — | Para onde as imagens vão (lido a cada captura por meio das opções). |

## Testes

| Teste | O que prova |
|---|---|
| `HotkeyTests.Parses_shortcuts` (8 casos) | Maiúsculas e espaços, os apelidos `Control`/`Windows`, teclas F, `PrtSc` → `PrintScreen`, `PrintScreen` e `F13` sozinhos; `ToString` canônico. |
| `HotkeyTests.Rejects_invalid_shortcuts` (10 casos) | null, vazio, `+` no final, termina com um modificador, modificador desconhecido, modificador repetido, tecla desconhecida, `X` sozinho, `F5` sozinho, `F25`. |
| `HotkeyTests.Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | O `ConfigValidator` informa `Screenshots.Hotkey` só quando ligado. |
| `ScreenshotTranscriptTests.Markdown_places_each_screenshot_before_the_next_paragraph` | Imagens ordenadas por tempo e colocadas entre parágrafos; o `[beta]` do título escapado e a quebra de linha achatada. |
| `ScreenshotTranscriptTests.Links_with_spaces_use_angle_brackets` | `![...](<14 00 (teams)/00-00-00.png>)`. |
| `ScreenshotTranscriptTests.Text_lists_screenshots_in_order` | A linha `[00:12:34] Screenshot: ... (title)` do formato `.txt`. |
| `ScreenshotTranscriptTests.Write_copies_screenshots_into_a_folder_named_after_the_transcript` | Pasta com o nome da transcrição; uma imagem que falta é pulada. |
| `ScreenshotTranscriptTests.Retention_deletes_the_screenshots_of_old_transcripts_but_not_other_files` | A retenção remove as imagens do Earshot (e conta os bytes delas), mas mantém um arquivo do usuário, e remove a pasta quando fica vazia. |
| `ToneTests.Feedback_sounds_are_short_valid_wav_files` | `RIFF`/`WAVE`, tamanhos corretos no cabeçalho, 0.05–0.5 s. |
| `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting` | Um atalho ocupado é informado por meio do `notify` e o `Start` retorna na hora. |

A captura em si (`WindowCapture`) e o contorno não têm testes unitários: precisam de uma área de trabalho de
verdade. O comentário do csproj diz que o atalho foi verificado à mão num build com trimming.

## Autoavaliação

1. Por que a janela do atalho, o `RegisterHotKey` e o loop de mensagens precisam estar na mesma thread?
   <details><summary>Resposta</summary>Um atalho é registrado para uma janela, e o Windows posta o <code>WM_HOTKEY</code> na fila de mensagens da thread dona dessa janela. Só um loop de mensagens nessa thread vai buscá-lo e despachá-lo para o <code>WndProc</code> da janela.</details>
2. Por que a thread de capturas chama `SetThreadDpiAwarenessContext(PER_MONITOR_AWARE_V2)`?
   <details><summary>Resposta</summary>Para que os limites das janelas, os limites dos monitores e a janela do contorno estejam todos em pixels físicos em todos os monitores. Uma thread sem consciência de DPI receberia coordenadas escaladas e virtualizadas e capturaria a área errada ou uma imagem borrada em telas com escala.</details>
3. Por que a imagem é capturada na thread STA, mas codificada e salva no thread pool?
   <details><summary>Resposta</summary>A cópia precisa acontecer na hora, enquanto a tela ainda mostra o que o usuário via, e na thread com consciência de DPI. A codificação em PNG e a gravação em disco são mais lentas e bloqueariam o loop de mensagens (a animação do contorno, o próximo atalho), então vão para o pool; o resultado volta com <code>BeginInvoke</code> porque a janela de retorno pertence à thread STA.</details>
4. O que `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` dá que o `GetWindowRect` não dá?
   <details><summary>Resposta</summary>A moldura visível da janela. No Windows 10/11, o <code>GetWindowRect</code> inclui bordas de redimensionamento invisíveis, que acrescentariam à captura uma faixa do fundo.</details>
5. O que faz o contorno deixar o clique passar e não conseguir roubar o foco?
   <details><summary>Resposta</summary><code>WS_EX_TRANSPARENT</code> (o mouse passa através), <code>WS_EX_NOACTIVATE</code> e <code>ShowWithoutActivation</code> (nunca é ativado), mais <code>WS_EX_TOOLWINDOW</code> (fora do Alt+Tab) e uma cor de transparência magenta, para que só a borda de 4 pixels fique visível.</details>
6. Por que os sons entram e saem num esmaecimento de 5 ms?
   <details><summary>Resposta</summary>Começar ou parar uma senoide de forma abrupta faz um salto repentino na forma de onda, ouvido como um clique. Uma rampa linear curta nas duas pontas o elimina.</details>
7. Por que `Shift+Win+X` é permitido, mas `X` sozinho é recusado, enquanto `F13` sozinho é permitido?
   <details><summary>Resposta</summary>Um atalho global engole a tecla em todo lugar. Uma tecla usada na digitação normal precisa de um modificador, senão o usuário não conseguiria mais digitá-la. PrintScreen, Pause e F13–F24 não são digitadas no uso normal, então podem ficar sozinhas.</details>

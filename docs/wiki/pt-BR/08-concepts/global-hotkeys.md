# Teclas de atalho globais

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** uma *tecla de atalho global* (global hotkey) é uma combinação de teclas que um programa pede ao
> Windows para reservar para ele, para que o programa seja avisado quando o usuário a pressionar, mesmo enquanto
> outro app tem o foco.

## O problema que resolve

Normalmente, as teclas pressionadas vão para a janela que tem o **foco do teclado**. Durante uma reunião, essa
janela é o Teams, um navegador ou uma apresentação de slides, nunca o Earshot (que pode nem ter uma janela
visível). Mesmo assim, o usuário quer que uma combinação de teclas, pressionada em qualquer lugar, tire uma captura
de tela e a anexe à reunião, e, com a detecção de tarefas ligada, que outra diga "tem uma tarefa aqui".

Há dois jeitos de ver as teclas pressionadas em outros apps:

| Jeito | Como | Custo |
|---|---|---|
| **Hook de teclado de baixo nível** (`SetWindowsHookEx(WH_KEYBOARD_LL)`) | O Windows chama você a **cada** tecla pressionada em qualquer app. | Você vê tudo o que o usuário digita (um mau cheiro de privacidade e segurança), deixa a digitação lenta se você for lento, e os antivírus desconfiam disso. |
| **Hotkey registrada** (`RegisterHotKey`) | Você nomeia **uma** combinação; o Windows só lhe manda uma mensagem quando ela é pressionada. | Só um app pode ser dono de uma combinação; você precisa escolher teclas que ninguém mais use. |

O Earshot usa o segundo: ele fica sabendo exatamente das combinações que registrou e de mais nada.

## Analogia

> 💡 **Analogia.** A recepção de um prédio. Um hook de baixo nível é como pedir à recepção para ler para você toda
> carta que chega para qualquer pessoa. Uma hotkey registrada é como reservar uma caixa postal: "tudo o que for
> endereçado a *Shift+Win+X* vem para mim". Só um morador pode ter uma determinada caixa postal; se ela já estiver
> ocupada, a recepção diz não.
> Onde a analogia falha: uma caixa postal de verdade guarda as cartas até você ir buscá-las, enquanto um toque na
> hotkey é uma mensagem na fila da sua thread: se a sua thread não roda um laço de mensagens, você nunca fica
> sabendo dele.

## Como funciona

### 1. Registrar

```c
BOOL RegisterHotKey(HWND hWnd, int id, UINT fsModifiers, UINT vk);
```

- `hWnd` — a janela que vai receber a mensagem. Ela pode ser invisível.
- `id` — um número seu para essa hotkey, para que uma janela possa ter várias.
- `fsModifiers` — uma máscara de bits: `MOD_ALT` 0x1, `MOD_CONTROL` 0x2, `MOD_SHIFT` 0x4, `MOD_WIN` 0x8, mais
  `MOD_NOREPEAT` 0x4000 (não enviar de novo enquanto a tecla continua pressionada).
- `vk` — o **código de tecla virtual** (virtual-key code) da tecla principal.

Ela devolve `FALSE` se outro programa (ou o próprio Windows) já registrou essa combinação.

### 2. Receber

Quando o usuário pressiona a combinação, o Windows posta `WM_HOTKEY` (0x0312) para a thread dona de `hWnd`, com
`wParam` = o `id`. O [laço de mensagens](message-loop-and-sta.md) da thread a despacha para o procedimento de janela.

### 3. Cancelar o registro

`UnregisterHotKey(hWnd, id)` libera a combinação. O Windows também a libera quando a janela é destruída ou o
processo termina, mas liberá-la explicitamente é boa educação.

### Códigos de tecla virtual

Um código de tecla virtual nomeia o **significado de uma tecla física**, não um caractere. Alguns valores que o
Earshot usa:

| Tecla | Código | Regra |
|---|---|---|
| `A`–`Z`, `0`–`9` | O código ASCII da letra maiúscula ou do dígito (`X` = 0x58) | `code = c` |
| `F1`–`F24` | 0x70–0x87 | `0x70 + number - 1` |
| `Space` | 0x20 | tabela de nomes |
| `PrintScreen` | 0x2C | tabela de nomes |
| `Pause` | 0x13 | tabela de nomes |

### Exemplo prático: `Shift+Win+X`

A hotkey padrão do Earshot é `Shift+Win+X`.

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'X'                              = 0x58
RegisterHotKey(hwnd, 0x4553, 0x400C, 0x58)
```

`0x4553` é o id do Earshot: os bytes ASCII de "ES".

O atalho de tarefa, `Shift+Win+K` por padrão (`TaskDetection.Hotkey`), funciona do mesmo jeito, numa thread e numa
janela próprias, com outro id:

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'K'                              = 0x4B
RegisterHotKey(hwnd, 0x4554, 0x400C, 0x4B)   // 0x4554 = "ET"
```

```mermaid
sequenceDiagram
    participant U as Usuário (no Teams)
    participant W as Windows
    participant Q as Thread "Earshot screenshots"
    participant H as HotkeyWindow (message-only)
    Note over Q,H: no início: RegisterHotKey(H, 0x4553, 0x400C, 0x58)
    U->>W: pressiona Shift+Win+X
    W->>Q: posta WM_HOTKEY (wParam = 0x4553)
    Q->>H: DispatchMessage
    H->>H: WndProc: Msg == 0x0312 e WParam == 0x4553 → OnHotkey()
    Note over U: o Teams nunca vê a tecla pressionada
```

### Para onde vai a mensagem: uma janela só de mensagens

`RegisterHotKey` precisa de uma janela, mas o Earshot não mostra nenhuma. A resposta é uma **janela só de
mensagens** (message-only window): uma janela cujo pai é `HWND_MESSAGE` (-3). Ela nunca é desenhada e não aparece
entre as janelas de nível superior; ela só recebe mensagens. No Earshot, é um `NativeWindow` minúsculo:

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

(de [`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs)). Passar `0` (nenhuma
janela) para `RegisterHotKey` também é permitido; aí o `WM_HOTKEY` vai para a fila da thread sem janela, e um laço do
WinForms não o despacharia para nenhum `WndProc`. Uma janela é mais simples.

### O registro e a sua falha

```csharp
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
```

Repare na ordem: registrar, rodar o laço (que bloqueia até o desligamento), cancelar o registro. As três coisas
acontecem na mesma thread, porque a hotkey pertence à thread dona da janela. Uma falha não interrompe a gravação:
as capturas de tela são uma conveniência.

[`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) é o mesmo código tornado genérico: um
nome (`"task"`) e uma `Action` no lugar da lógica de captura. `GlobalHotkey.Start(keys, name, pressed, notify)`
devolve null para teclas vazias, e para teclas que `Hotkey.TryParse` recusa (aviso "The task shortcut is invalid
(...)"). Quando `RegisterHotKey` falha, ele registra no log e mostra "Shortcut unavailable" com "The task shortcut
Shift+Win+K is already used by another app. Choose another one in the Earshot app."; quando dá certo, o log diz
"Task shortcut: Shift+Win+K.". Uma exceção lançada pela ação é capturada e registrada ("The task shortcut
failed."), então o laço continua rodando. A ação é `TaskDetector.MarkHere()`: um cartão provisório na hora, e a
próxima verificação relê os últimos 90 segundos (veja [core-task-detection.md](../03-modules/core-task-detection.md)).

### Escolhendo combinações seguras

Uma hotkey global rouba as teclas de todos os outros apps. Por isso o parser do Earshot recusa uma letra sozinha:

```csharp
/// <summary>Keys that may be used without a modifier (they are not typed in normal use).</summary>
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

Só `PrintScreen`, `Pause` e `F13`–`F24` podem ficar sozinhas. Todo o resto precisa de pelo menos um modificador,
"so normal typing is not captured" (para que a digitação normal não seja capturada). O próprio Windows é dono de
muitas combinações `Win+…`; escolher `Shift+Win+…` diminui a chance de conflito, mas qualquer app ainda pode pegar
uma antes.

## Onde aparece no Earshot

| Classe | O que faz |
|---|---|
| [`Hotkey`](../03-modules/cli-screenshots.md#hotkey-core) (Core) | Interpreta um texto como `Shift+Win+X` em modificadores (com os valores `MOD_*`) e um código de tecla virtual; imprime de volta numa ordem fixa. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | É dona da thread, da janela só de mensagens, de `RegisterHotKey`/`UnregisterHotKey` e de `OnHotkey`. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | O laço de mensagens que entrega o `WM_HOTKEY`. |
| [`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | O atalho de tarefa: a mesma thread, janela e registro, rodando qualquer `Action`. Iniciado pelo `RunCommand` só enquanto `TaskDetection.Enabled`. |
| `ConfigValidator` ([core-configuration.md](../03-modules/core-configuration.md)) | Recusa um `Screenshots.Hotkey` inválido quando as capturas de tela estão habilitadas, um `TaskDetection.Hotkey` inválido quando não está vazio, e um `TaskDetection.Hotkey` com as mesmas teclas do `Screenshots.Hotkey` enquanto as capturas estão habilitadas. |
| `TrayIcon` ([cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#trayicon)) | Mostra os balões "Screenshot shortcut unavailable" e "Shortcut unavailable" por meio do callback `notify`. |

As configurações `Screenshots.*` são lidas no início, então uma nova hotkey de captura exige reiniciar o gravador. O
atalho de tarefa acompanha as configurações ao vivo: `RunCommand.UpdateTaskHotkey` roda depois de cada recarga
aplicada da configuração e registra `TaskDetection.Hotkey` de novo quando as teclas ou `TaskDetection.Enabled`
mudaram (veja [cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runengineasync-o-próprio-gravador)).
Os dois atalhos precisam ser diferentes: só um deles poderia ser registrado (o de captura, que começa primeiro),
então, enquanto `Screenshots.Enabled` está ligado, o `ConfigValidator` recusa um `TaskDetection.Hotkey` com as mesmas
teclas, escritas em qualquer ordem ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (Shift+Win+X).").

## 🧪 Experimente

Um programinha (`dotnet run app.cs`, SDK do .NET 10+) que registra `Ctrl+Alt+Shift+F24` (muito improvável de estar
ocupada; a mesma combinação que os testes do Earshot usam) e imprime quando ela dispara. A maioria dos teclados não
tem a tecla F24, então ele também mostra o que acontece quando a combinação está livre, mas não é usada. Troque
`0x87` por `0x4B` (`K`) para experimentar uma tecla que você consegue pressionar.

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Runtime.InteropServices;
using System.Windows.Forms;

var window = new HotWindow();
bool ok = RegisterHotKey(window.Handle, 1, 0x2 | 0x1 | 0x4 | 0x4000, 0x87);
Console.WriteLine(ok ? "Registered. Press it, close with Ctrl+C." : $"Taken (error {Marshal.GetLastWin32Error()}).");
if (ok) Application.Run();

[DllImport("user32.dll", SetLastError = true)]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);

class HotWindow : NativeWindow
{
    public HotWindow() => CreateHandle(new CreateParams { Parent = -3 });
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) Console.WriteLine($"WM_HOTKEY id={m.WParam} at {DateTime.Now:T}");
        base.WndProc(ref m);
    }
}
```

Rode duas cópias ao mesmo tempo: a segunda imprime "Taken". É exatamente o caso que o Earshot informa como
"Screenshot shortcut unavailable". (Programa genérico; não mexe no Earshot.)

## Para ir mais fundo

- 📚 [`RegisterHotKey` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)
- 📚 [`WM_HOTKEY`](https://learn.microsoft.com/windows/win32/inputdev/wm-hotkey)
- 📚 [Códigos de tecla virtual](https://learn.microsoft.com/windows/win32/inputdev/virtual-key-codes)
- 📚 [Janelas só de mensagens](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)
- 📚 [Hooks de teclado de baixo nível (`LowLevelKeyboardProc`)](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc), a abordagem que o Earshot evita

## Autoavaliação

1. Por que o Earshot usa `RegisterHotKey` em vez de um hook de teclado?
   <details><summary>Resposta</summary>Ele só fica sabendo de uma combinação, nunca do que o usuário digita em outro lugar, e não fica no caminho de cada tecla pressionada.</details>
2. Qual é o valor de `fsModifiers` para `Ctrl+Shift+S` com `MOD_NOREPEAT`, e o `vk`?
   <details><summary>Resposta</summary>0x2 | 0x4 | 0x4000 = 0x4006; vk = 'S' = 0x53.</details>
3. Por que o `RegisterHotKey` falha, e o que o usuário vê?
   <details><summary>Resposta</summary>A combinação já está registrada por outro app (ou pelo Windows). O Earshot registra um aviso no log e mostra o aviso "Screenshot shortcut unavailable"; a gravação continua.</details>
4. Por que `F13` pode ser usada sozinha, mas `F5` não?
   <details><summary>Resposta</summary>F13–F24 não são digitadas no uso normal (a maioria dos teclados não as tem), então pegá-las sozinhas não rouba nada. A F5 é usada por navegadores e muitos apps.</details>
5. O que aconteceria se a thread que chamou `RegisterHotKey` não rodasse um laço de mensagens?
   <details><summary>Resposta</summary>O <code>WM_HOTKEY</code> ficaria na fila dela sem ser lido, então nada aconteceria quando o usuário pressionasse as teclas.</details>
6. Por que um novo `TaskDetection.Hotkey` vale sem reiniciar e um novo `Screenshots.Hotkey` não?
   <details><summary>Resposta</summary>O <code>RunCommand</code> escuta <code>ConfigReloader.Applied</code> e, quando as teclas de tarefa mudaram, descarta o <code>GlobalHotkey</code> antigo (que cancela o registro na própria thread) e inicia um novo. <code>Screenshots.*</code> só vale após reiniciar, então o <code>ScreenshotHotkey</code> é iniciado uma vez só.</details>

# Laço de mensagens e STA

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** uma thread de interface gráfica do Windows passa a vida num *laço de mensagens* (message loop),
> tirando mensagens (cliques, timers, atalhos de teclado, "por favor, rode isto") da sua fila uma de cada vez e
> entregando cada uma à janela certa, e uma thread assim precisa viver num *single-threaded apartment* (STA).

## O problema que resolve

O Windows não chama o seu código diretamente quando o mouse se move ou uma tecla é pressionada. Ele não pode: o seu
programa pode estar ocupado, e muitas threads podem querer reagir. Em vez disso, cada evento vira uma **mensagem** (um
registro pequeno: janela de destino, número da mensagem, dois parâmetros) colocada na **fila de mensagens** da thread
dona da janela de destino. Essa thread decide quando lê-la.

Isso dá um modelo simples e seguro: todo código que mexe numa janela roda em **uma** thread, uma mensagem de cada vez,
então as janelas não precisam de travas. O preço: alguém precisa ficar lendo a fila (o laço), e o código em outras
threads precisa **pedir** a essa thread que faça o trabalho de interface em vez de fazê-lo por conta própria.

O Earshot esbarra nisso duas vezes na linha de comando: o **ícone perto do relógio** e o **atalho de captura de
tela** são objetos do Windows Forms dentro de um programa de console cuja thread principal está ocupada com código
assíncrono. Cada um ganha uma thread própria rodando um laço:
[`StaMessageLoop`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs).

## Analogia

> 💡 **Analogia.** A cozinha de um restaurante com um chef e um trilho de comandas. Os garçons (o Windows, outras
> threads) nunca cozinham: eles prendem comandas no trilho (`PostMessage`). O chef pega a próxima comanda, prepara,
> pega a seguinte. Ninguém mais encosta no fogão, então não há colisões. Se o chef parar de pegar comandas (uma
> tarefa longa dentro de uma mensagem), os pedidos se acumulam e o restaurante "não está respondendo".
> Onde a analogia falha: um chef de verdade consegue preparar dois pratos ao mesmo tempo; um laço de mensagens trata
> estritamente uma mensagem de cada vez, e um tratador de mensagem que bloqueia congela tudo naquela thread.

## Como funciona

### O laço

No fundo, toda thread de interface gráfica roda isto (Win32, simplificado):

```c
MSG msg;
while (GetMessage(&msg, NULL, 0, 0) > 0)   // wait for the next message; 0 means WM_QUIT
{
    TranslateMessage(&msg);                 // turn key presses into characters
    DispatchMessage(&msg);                  // call the target window's procedure (WndProc)
}
```

O Windows Forms o embrulha: `Application.Run(context)` roda o laço até `context.ExitThread()`, e o
`WndProc(ref Message m)` de cada janela é chamado para as mensagens dela.

```mermaid
sequenceDiagram
    participant OS as Windows
    participant Q as Fila da thread de capturas
    participant L as Laço de mensagens (Application.Run)
    participant W as Janelas nessa thread
    OS->>Q: WM_HOTKEY (Shift+Win+X)
    L->>Q: GetMessage
    Q-->>L: WM_HOTKEY
    L->>W: HotkeyWindow.WndProc → OnHotkey copia a tela, o salvamento vai para o pool
    Note over Q: quando o PNG é salvo, o pool posta "mostre o contorno" (BeginInvoke)
    L->>Q: GetMessage
    Q-->>L: o delegate postado
    L->>W: roda o delegate: o FlashForm aparece
    OS->>Q: WM_TIMER (timer do FlashForm, a cada 15 ms)
    L->>W: o FlashForm esmaece um passo
```

O ícone perto do relógio tem o mesmo desenho na **sua própria** thread, com `WM_TIMER` a cada 1000 ms chamando
`Refresh`. Os dois laços são threads separadas ("Earshot tray" e "Earshot screenshots") que compartilham a classe
`StaMessageLoop`. O título do commit `6bd4874` diz que elas "share one message loop thread"; leia como "compartilham
uma classe de laço de mensagens".

### Afinidade de thread

Uma janela pertence à thread que a **criou**. As mensagens dela vão para a fila dessa thread, e o Windows Forms lança
`InvalidOperationException` ("Cross-thread operation not valid") se outra thread mexer num controle. Por isso, no
Earshot, o `NotifyIcon`, o menu e o timer do ícone perto do relógio são todos criados dentro de `TrayIcon.Run`, na
thread do ícone.

### Marshalling: Invoke e BeginInvoke

Para rodar código na thread do laço a partir de outro lugar, poste uma mensagem para uma das janelas dela:
`Control.BeginInvoke(action)` (retorna na hora) ou `Control.Invoke(action)` (espera o resultado).
`StaMessageLoop.CreateInvoker()` cria um `Control` oculto exatamente para isso. Usos reais:

| Código | De | Para |
|---|---|---|
| `TrayIcon.ShowWarning` → `invoker.BeginInvoke(() => Notify(...))` | Thread de capturas ou do pool | Thread do ícone |
| `ScreenshotHotkey.OnHotkey` → `_loop.Invoker?.BeginInvoke(...)` | Continuação no thread pool | Thread de capturas |
| `StaMessageLoop.Dispose` → `invoker.Invoke(context.ExitThread)` | Thread principal | A thread do laço (só ela pode encerrar o próprio laço) |

### Apartments e STA

*Apartments* são um conceito do COM (veja [Interop COM](com-interop.md)): regras sobre quais threads podem chamar
um objeto COM. Uma thread de **single-threaded apartment** (STA) promete que os objetos que ela cria só são chamados
nela, e roda um laço de mensagens para que chamadas vindas de outros apartments possam ser entregues como mensagens. O
ícone de notificação do shell, arrastar e soltar, a área de transferência, muitas caixas de diálogo e o próprio
Windows Forms exigem STA. No .NET, o apartment de uma thread precisa ser definido **antes** de ela começar:

```csharp
_thread = new Thread(body) { IsBackground = true, Name = name };
_thread.SetApartmentState(ApartmentState.STA);
```

(do `StaMessageLoop`). Um `Main` de WPF ou WinForms ganha isso com `[STAThread]`; a thread principal de um app de
console é MTA (multi-threaded apartment) por padrão, daí a thread dedicada.

### Timers que são mensagens

O `System.Windows.Forms.Timer` não usa outra thread: ele pede ao Windows mensagens `WM_TIMER`, então o seu `Tick`
roda **na thread do laço**, onde mexer no ícone é permitido. É por isso que o `TrayIcon` o usa (1000 ms) e o
`FlashForm` o usa para o esmaecimento (15 ms). Um `System.Threading.Timer` dispararia no thread pool.

### Janelas só de mensagens

Uma janela não precisa ser visível. Uma cuja janela-mãe é `HWND_MESSAGE` existe só para receber mensagens: a
`HotkeyWindow` do Earshot é uma delas, o destino do `WM_HOTKEY` (veja [Teclas de atalho globais](global-hotkeys.md)).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | Cria a thread STA em segundo plano, roda `Application.Run(ApplicationContext)`, oferece um `Invoker`, encerra o laço a partir da própria thread. |
| [`TrayIcon`](../03-modules/cli-background-and-tray.md#trayicon) | Cria o ícone, o menu e um timer do WinForms na thread do laço; as ações vão para o pool com `Task.Run` para que o laço nunca bloqueie. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Janela só de mensagens + `RegisterHotKey` na thread do seu laço; trabalho pesado no pool; resultado devolvido por marshalling. |
| [`CaptureFeedback.FlashForm`](../03-modules/cli-screenshots.md#capturefeedback-e-flashform) | Uma janela animada por um timer do WinForms na thread de capturas. |
| App WPF ([app-shell-and-services.md](../03-modules/app-shell-and-services.md)) | O `Dispatcher` do WPF é a mesma ideia: `Dispatcher.BeginInvoke(BringToFront)` a partir da thread da trava da janela. |

## 🧪 Experimente

Um programa minúsculo (`dotnet run app.cs` com o SDK do .NET 10+) que mostra a afinidade de thread e o marshalling:

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Windows.Forms;

var ready = new ManualResetEventSlim();
Control? invoker = null;
var ui = new Thread(() =>
{
    invoker = new Control();
    invoker.CreateControl();
    ready.Set();
    Application.Run();                       // the message loop
});
ui.SetApartmentState(ApartmentState.STA);
ui.IsBackground = true;
ui.Start();
ready.Wait();

Console.WriteLine($"main thread: {Environment.CurrentManagedThreadId}");
invoker!.Invoke(() => Console.WriteLine($"ran on UI thread: {Environment.CurrentManagedThreadId}, {Thread.CurrentThread.GetApartmentState()}"));
invoker.Invoke(Application.ExitThread);       // end the loop from its own thread
ui.Join();
```

Você deve ver dois ids de thread diferentes e `STA`. Remova a linha do `SetApartmentState` e tente mostrar uma
`MessageBox` a partir da thread de interface para ver o que o MTA quebra (o comportamento varia conforme o controle).

## Para ir mais fundo

- 📚 [About messages and message queues (Microsoft Learn)](https://learn.microsoft.com/windows/win32/winmsg/about-messages-and-message-queues)
- 📚 [`Application.Run(ApplicationContext)`](https://learn.microsoft.com/dotnet/api/system.windows.forms.application.run)
- 📚 [`Control.Invoke` / `BeginInvoke`](https://learn.microsoft.com/dotnet/api/system.windows.forms.control.begininvoke)
- 📚 [Processes, threads and apartments (COM)](https://learn.microsoft.com/windows/win32/com/processes--threads--and-apartments)
- 📚 [Message-only windows](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)

## Autoavaliação

1. Por que o `Refresh` do ícone perto do relógio não pode rodar num `System.Threading.Timer`?
   <details><summary>Resposta</summary>Esse timer dispara em threads do thread pool, mas o <code>NotifyIcon</code> pertence à thread do ícone. Um <code>System.Windows.Forms.Timer</code> entrega <code>WM_TIMER</code> ao laço, então o <code>Tick</code> roda na thread certa.</details>
2. O que acontece com o ícone perto do relógio se um tratador de clique no menu bloquear por 10 segundos?
   <details><summary>Resposta</summary>O laço não consegue ler outras mensagens: o ícone para de se atualizar e o menu para de responder. É por isso que o Earshot roda as ações com <code>Task.Run</code>.</details>
3. Quando `SetApartmentState(ApartmentState.STA)` precisa ser chamado?
   <details><summary>Resposta</summary>Antes de a thread começar; o apartment não pode ser mudado depois.</details>
4. Por que o `StaMessageLoop.Dispose` usa `Invoke(context.ExitThread)` em vez de chamar `ExitThread` diretamente?
   <details><summary>Resposta</summary>Encerrar um laço de mensagens precisa acontecer na thread que o roda; o <code>Invoke</code> posta a chamada para essa thread.</details>
5. Para que serve o `Control` oculto criado pelo `CreateInvoker`?
   <details><summary>Resposta</summary>Ele tem um handle de janela na thread do laço, então outras threads podem postar delegates para essa thread com <code>Invoke</code>/<code>BeginInvoke</code>.</details>

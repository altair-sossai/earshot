# P/Invoke

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o P/Invoke ("platform invoke") permite que o C# chame uma função exportada por uma DLL nativa do
> Windows (`kernel32.dll`, `user32.dll`...) declarando-a com `[DllImport]`, enquanto o .NET converte os argumentos
> entre as formas gerenciada e nativa (*marshaling*).

## O problema que resolve

O .NET cobre quase tudo de que um programa precisa, mas não tudo o que o Windows sabe fazer. O Earshot precisa de
alguns recursos do Windows que não têm API no .NET:

- amarrar a vida de um processo filho à sua própria (um **job object**);
- saber quando a janela do console é fechada, para poder finalizar a gravação;
- registrar um **atalho global** para capturas de tela;
- deixar outro processo assumir o primeiro plano;
- guardar chaves de API no **Gerenciador de Credenciais**;
- ler títulos de janelas e encontrar o processo pai de um processo.

Esses recursos existem como funções C em DLLs do Windows. O P/Invoke é a ponte até elas.

## Analogia

> 💡 **Analogia.** Chamar uma função nativa é como telefonar para um escritório no exterior por meio de um
> intérprete. Você diz o que quer em C#; o intérprete (o marshaler) traduz nomes, números e texto para o formato do
> outro escritório e traduz a resposta de volta. Você precisa dizer ao intérprete o formato exato que o outro lado
> espera (layout da struct, codificação das strings, o tamanho de um "sim/não").
>
> Onde a analogia falha: um intérprete de verdade perguntaria se algo soasse errado. O marshaler não pergunta: dê a
> ele uma declaração errada e o programa lê lixo ou trava, sem nenhum erro útil.

## Como funciona

### Uma declaração

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);
```

| Parte | Significado |
|---|---|
| `[DllImport("kernel32.dll")]` | A DLL que exporta a função. O .NET a carrega na primeira chamada. |
| `static extern` | Sem corpo em C#: o corpo é a função nativa. |
| Nome do método | Precisa bater com o nome exportado, a menos que se informe `EntryPoint = "..."`. |
| `nint` (ou `IntPtr`) | Um inteiro do tamanho de um ponteiro: o tipo certo para handles (`HANDLE`, `HWND`). |
| `SetLastError = true` | Logo depois da chamada, o .NET guarda o código de "last error" do Windows, para que `Marshal.GetLastWin32Error()` possa lê-lo. |
| `[return: MarshalAs(UnmanagedType.Bool)]` | A função nativa devolve um `BOOL` de 4 bytes (0 ou diferente de 0); converte-o para o `bool` do C#. |

### Chamando

```mermaid
sequenceDiagram
    participant CS as "Código C#"
    participant M as "Marshaler (stub)"
    participant DLL as "kernel32.dll"
    CS->>M: AssignProcessToJobObject(job, process.Handle)
    M->>M: copia/converte os argumentos
    M->>DLL: chamada nativa
    DLL-->>M: BOOL (int)
    M->>M: guarda o last error (SetLastError = true)
    M-->>CS: bool
```

### Strings

As funções do Windows costumam vir em duas versões: `...A` (ANSI) e `...W` (UTF-16, "wide"). O Earshot sempre usa a
versão wide, seja pelo nome, seja com `CharSet.Unicode`:

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

// WindowTitleSource.cs
[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
```

Uma `string` entra como uma string nativa somente leitura. Para receber texto **de volta**, passe um `StringBuilder`
com capacidade suficiente: o código nativo escreve no buffer dele.

### Structs

Quando uma função nativa recebe uma struct, a struct do C# precisa ter **os mesmos campos, na mesma ordem, com os
mesmos tamanhos**. `[StructLayout(LayoutKind.Sequential)]` diz ao .NET para manter a ordem em que foi escrita:

```csharp
// ChildProcessJob.cs
[StructLayout(LayoutKind.Sequential)]
private struct BasicLimitInformation
{
    public long PerProcessUserTimeLimit;
    public long PerJobUserTimeLimit;
    public uint LimitFlags;
    public nuint MinimumWorkingSetSize;
    public nuint MaximumWorkingSetSize;
    public uint ActiveProcessLimit;
    public nuint Affinity;
    public uint PriorityClass;
    public uint SchedulingClass;
}
```

Isso espelha `JOBOBJECT_BASIC_LIMIT_INFORMATION` campo a campo: `LARGE_INTEGER` → `long`, `DWORD` → `uint`,
`SIZE_T` / `ULONG_PTR` → `nuint`. `ExtendedLimitInformation` então a aninha, mais `IoCounters` e quatro campos de
memória `nuint`, exatamente como `JOBOBJECT_EXTENDED_LIMIT_INFORMATION`.

### Exemplo completo: ligando o "matar ao fechar o job"

`SetInformationJobObject` recebe um ponteiro sem tipo e um tamanho, então o Earshot copia a struct para a memória
nativa por conta própria:

```csharp
// ChildProcessJob.cs, Create
var job = CreateJobObjectW(0, null);
if (job == 0)
{
    return 0;
}

var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
var size = Marshal.SizeOf<ExtendedLimitInformation>();
var buffer = Marshal.AllocHGlobal(size);
try
{
    Marshal.StructureToPtr(info, buffer, false);
    if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
    {
        CloseHandle(job);
        return 0;
    }
}
finally
{
    Marshal.FreeHGlobal(buffer);
}

return job; // never closed: Windows closes it when Earshot exits, which kills the children
```

Linha a linha:

1. `CreateJobObjectW(0, null)`: sem atributos de segurança, sem nome. Devolve um handle, ou 0 em caso de falha.
2. Preenche a struct: só `LimitFlags = KillOnJobClose` (`0x2000`, `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
3. `Marshal.SizeOf<T>()`: o tamanho **nativo** da struct, que o Windows confere contra o argumento de tamanho.
4. `AllocHGlobal` + `StructureToPtr`: copia a struct para memória não gerenciada que o GC não vai mover.
5. `JobObjectExtendedLimitInformation = 9`: o número da "classe de informação" dos headers do Windows.
6. `FreeHGlobal` no `finally`: memória não gerenciada nunca é liberada pelo GC.
7. Em caso de falha, `CloseHandle(job)` para não vazá-lo. Em caso de sucesso, o handle é mantido durante toda a vida
   do processo.

### Fixando memória gerenciada (pinning)

A alternativa a copiar é **fixar** (pinning): dizer ao GC para não mover um array enquanto o código nativo o lê. O
`ApiKeyVault` fixa os bytes da chave enquanto o `CredWriteW` os lê, e os apaga logo depois:

```csharp
// ApiKeyVault.cs, Save (shortened)
var blob = Encoding.UTF8.GetBytes(key);
var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
try
{
    var credential = new Credential
    {
        // ...
        CredentialBlobSize = (uint)blob.Length,
        CredentialBlob = handle.AddrOfPinnedObject(),
        // ...
    };
    if (!CredWriteW(ref credential, 0))
    {
        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
    }
}
finally
{
    CryptographicOperations.ZeroMemory(blob);
    handle.Free();
}
```

O `SetLastError = true` no `CredWriteW` é o que dá sentido ao `Marshal.GetLastWin32Error()` aqui: sem ele, uma chamada
posterior feita pelo runtime poderia sobrescrever o last error do Windows.

### Callbacks: código nativo chamando o C#

Algumas funções chamam **você** de volta. Você passa um delegate do C#; o marshaler dá ao código nativo um ponteiro de
função para um stub que chama o delegate.

A pergunta crucial é **por quanto tempo** o código nativo guarda esse ponteiro:

| Função | Guarda o ponteiro | O que o Earshot faz |
|---|---|---|
| `EnumWindows(callback, 0)` (`WindowTitleSource`) | Só durante a chamada | Passa uma lambda diretamente. Ela não pode ser coletada enquanto o `EnumWindows` roda. |
| `SetConsoleCtrlHandler(handler, true)` (`ConsoleWindow`) | Até ser removido, chamado depois a partir de outra thread | Guarda o delegate num **campo estático** para que ele viva tanto quanto o processo. |

```csharp
// ConsoleWindow.cs
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

private delegate bool HandlerRoutine(int controlType);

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

Sem o campo estático, nada no .NET referenciaria o delegate depois que `OnClose` retornasse. O GC poderia coletá-lo, e
quando o usuário fechasse a janela, o Windows chamaria memória liberada: um travamento no pior momento possível.

### Janelas só de mensagens: recebendo mensagens do Windows

O `RegisterHotKey` não recebe um callback; ele posta uma mensagem `WM_HOTKEY` para uma janela. O `ScreenshotHotkey`
cria uma **janela só de mensagens** invisível (janela-mãe `HWND_MESSAGE` = `-3`) com o `NativeWindow` do Windows Forms,
e roda um laço de mensagens na sua thread STA:

```csharp
// ScreenshotHotkey.cs (shortened)
if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
{
    var message = $"The screenshot shortcut {_hotkey} is already used by another app. ...";
    // ... log and notify, then return
}

// HotkeyWindow : NativeWindow
protected override void WndProc(ref Message m)
{
    if (m.Msg == WmHotkey && m.WParam == HotkeyId)
    {
        _pressed();
        return;
    }

    base.WndProc(ref m);
}
```

Veja [Teclas de atalho globais](global-hotkeys.md) e [Laço de mensagens e STA](message-loop-and-sta.md).

### Uma linha com um efeito grande

```csharp
// FrontWindow.cs
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY
```

O Windows só deixa trazer uma janela para a frente o processo com o qual o usuário acabou de interagir. Quando você
abre o Earshot de novo, o novo processo (que recebeu o seu clique) chama isto antes de sinalizar o evento Show da
janela aberta, para que essa janela tenha permissão de vir para a frente em vez de só piscar na barra de tarefas.

### Por dentro: o stub, e por que o trimming não o quebra

Na primeira chamada, o runtime gera um pequeno **stub de marshaling** para cada `DllImport`: código que converte os
argumentos, chama a função nativa, guarda o last error e converte o resultado. A CLI é publicada com trimming e
ReadyToRun (veja [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md)); os métodos `DllImport` são mantidos
pelo trimmer porque são referenciados pelo código. O .NET mais recente também oferece `[LibraryImport]`, que gera o
stub em tempo de compilação; o Earshot não o usa (todas as 44 declarações nativas são `DllImport`).

## Onde aparece no Earshot

| Classe | DLL | Funções | Por quê |
|---|---|---|---|
| [`ChildProcessJob`](../03-modules/core-platform.md) | kernel32 | `CreateJobObjectW`, `SetInformationJobObject`, `AssignProcessToJobObject`, `CloseHandle` | O `llama-server.exe` morre junto com o Earshot. |
| [`ConsoleWindow`](../03-modules/cli-program-and-commands.md) | kernel32, user32 | `SetConsoleCtrlHandler`, `Get/SetConsoleMode`, `GetConsoleWindow`, `SetForegroundWindow`... | Tratador de fechamento, sem congelamento por QuickEdit, trazer o dashboard para a frente. |
| [`FrontWindow`](../03-modules/core-platform.md) | user32 | `AllowSetForegroundWindow` | Deixar a janela aberta vir para a frente. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md) | user32 | `RegisterHotKey`, `UnregisterHotKey`, `SetThreadDpiAwarenessContext` | O atalho global de captura de tela, em pixels físicos. |
| [`WindowCapture`, `CaptureFeedback`](../03-modules/cli-screenshots.md) | user32, gdi32, dwmapi | Limites da janela, cópia da tela, o contorno da captura | Capturas de tela. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | advapi32 | `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree` | Chaves de API no Gerenciador de Credenciais. |
| [`WindowTitleSource`](../03-modules/core-detection.md) | user32 | `EnumWindows`, `GetWindowTextW`, `GetWindowThreadProcessId`... | O título da reunião a partir dos títulos das janelas. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md) | kernel32, ntdll | `OpenProcess`, `QueryFullProcessImageNameW`, `NtQueryInformationProcess` | Encontrar o exe de um processo e o seu pai (por exemplo, o app dono de uma sessão de áudio do WebView2). `OpenProcess` é declarado devolvendo um `SafeProcessHandle`, então `using var handle = OpenProcess(...)` o fecha mesmo diante de exceções. |

O áudio (WASAPI) também é nativo, mas é **COM**, acessado pelo interop do NAudio, não por `DllImport`. Veja
[Interop COM](com-interop.md).

## 🧪 Experimente

Chame duas funções inofensivas do Windows a partir do C#. Salve como `app.cs` e rode `dotnet run app.cs`:

```csharp
using System.Runtime.InteropServices;
using System.Text;

// 1. A simple call with a string coming back.
var title = new StringBuilder(256);
var console = GetConsoleWindow();
GetWindowText(console, title, title.Capacity);
Console.WriteLine($"Console window handle: 0x{console:X}, title: '{title}'");

// 2. SetLastError: ask for a job object that does not exist, read the error code.
var job = OpenJobObjectW(0x1F001F, false, @"Local\EarshotWikiDemo.NoSuchJob");
Console.WriteLine($"OpenJobObject returned {job}, last error {Marshal.GetLastWin32Error()} (2 = not found)");

// 3. A callback used only during the call.
var count = 0;
EnumWindows((_, _) => { count++; return true; }, 0);
Console.WriteLine($"Top-level windows: {count}");

[DllImport("kernel32.dll")] static extern nint GetConsoleWindow();

[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
static extern int GetWindowText(nint window, StringBuilder text, int maxCount);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
static extern nint OpenJobObjectW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
static extern bool EnumWindows(EnumProc callback, nint parameter);

delegate bool EnumProc(nint window, nint parameter);
```

Agora remova `SetLastError = true` do `OpenJobObjectW` e rode de novo: o código de erro pode deixar de ser confiável.

> ⚠️ **Atenção.** Não faça experiências com `SetConsoleCtrlHandler` sem manter o delegate vivo — e nunca teste
> `AssignProcessToJobObject` num processo que lhe importa: quando a sua demonstração sair, o job o mata.

## Para ir mais fundo

- 📚 [Platform Invoke (P/Invoke)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke) — .NET.
- 📚 [Type marshaling](https://learn.microsoft.com/dotnet/standard/native-interop/type-marshalling) e
  [Native interop best practices](https://learn.microsoft.com/dotnet/standard/native-interop/best-practices).
- 📚 [Source-generated P/Invokes (`LibraryImport`)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke-source-generation).
- 📚 [`JOBOBJECT_EXTENDED_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information),
  [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler),
  [`RegisterHotKey`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey).
- Nesta wiki: [Job objects](job-objects.md), [Gerenciador de Credenciais](credential-manager.md),
  [Teclas de atalho globais](global-hotkeys.md), [Console e terminal](console-and-terminal.md), [Interop COM](com-interop.md).

## Autoavaliação

1. Por que `_closeHandler` é um campo estático no `ConsoleWindow`, enquanto o `WindowTitleSource` passa uma lambda
   direto para o `EnumWindows`?
   <details><summary>Resposta</summary>O `SetConsoleCtrlHandler` guarda o ponteiro de função e o chama depois, a partir
   de outra thread; o delegate precisa continuar vivo, senão o GC pode coletá-lo. O `EnumWindows` só chama de volta
   durante a chamada, enquanto a lambda ainda está referenciada.</details>

2. O que `SetLastError = true` faz, e por que o `ApiKeyVault` precisa dele?
   <details><summary>Resposta</summary>Faz o .NET guardar o código de last error do Windows logo depois da chamada,
   antes que outro código possa sobrescrevê-lo. O `ApiKeyVault` o lê com `Marshal.GetLastWin32Error()` para distinguir
   "não encontrado" de erros de verdade.</details>

3. Por que o `ChildProcessJob` usa `Marshal.AllocHGlobal` e `StructureToPtr` em vez de passar a struct?
   <details><summary>Resposta</summary>O `SetInformationJobObject` recebe um ponteiro sem tipo mais um tamanho (uma
   função para muitas classes de informação). O Earshot copia a struct para memória não gerenciada, passa o endereço e
   o tamanho nativo dela, e a libera no `finally`.</details>

4. O que acontece se faltar um campo em `BasicLimitInformation`?
   <details><summary>Resposta</summary>O tamanho nativo e os deslocamentos dos campos seguintes ficariam errados. O
   Windows rejeitaria o tamanho ou leria as flags do lugar errado; nenhuma verificação do compilador ou do runtime
   pegaria isso.</details>

5. Por que o `ApiKeyVault` fixa os bytes da chave e depois os zera?
   <details><summary>Resposta</summary>Fixar impede o GC de mover o array enquanto o `CredWriteW` o lê por um ponteiro
   cru. Zerar remove o segredo da memória assim que o Windows o tem.</details>

6. Por que o `FrontWindow` chama `AllowSetForegroundWindow(-1)` antes de sinalizar?
   <details><summary>Resposta</summary>O Windows só permite definir a janela de primeiro plano ao processo que recebeu
   a entrada do usuário. O novo processo recebeu o clique, então ele repassa esse direito a qualquer processo
   (`ASFW_ANY`), e a janela já aberta pode vir para a frente.</details>

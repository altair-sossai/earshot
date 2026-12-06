# Job objects

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um job object (objeto de job) é um objeto do kernel do Windows que agrupa processos para que
> sejam gerenciados como uma unidade; com o limite "matar ao fechar o job", todos os processos do grupo são
> encerrados assim que o último handle do job é fechado, o que acontece automaticamente quando o processo que o
> criou morre.

## O problema que resolve

No Windows, um processo filho **não** morre junto com o pai. Se o programa A inicia o programa B e A trava, B
continua rodando, agora um órfão que ninguém vai parar.

Normalmente isso não é problema. Passa a ser quando B é caro. O Earshot pode iniciar o `llama-server.exe`, o modelo
de linguagem local que escreve os detalhes da reunião: enquanto roda, ele ocupa vários gigabytes de RAM e de memória
da placa de vídeo. O Earshot o encerra educadamente depois de cada lote (`LlamaServer.DisposeAsync`). Mas
"educadamente" exige que o Earshot ainda esteja vivo para fazer isso. Se o Earshot for morto pelo Gerenciador de
Tarefas, travar, ou se o Windows fizer logoff do usuário, o caminho educado nunca roda, e o modelo de linguagem
continuaria comendo a GPU até o próximo reboot.

A solução precisa funcionar **mesmo quando o Earshot não tem chance de rodar código nenhum**. Só o sistema
operacional pode garantir isso, e job objects são a forma de pedir isso a ele.

## Analogia

> 💡 **Analogia.** Um ingresso de grupo num museu, que fica com um guia. As crianças (processos filhos) estão no
> ingresso do guia. Quando o guia sai do museu, por qualquer motivo, mesmo que desmaie e seja carregado para fora,
> o museu acompanha até a saída todas as crianças daquele ingresso também. Ninguém precisa que o guia diga "hora de
> ir".
>
> Onde a analogia falha: num museu, uma criança pode se afastar do grupo. Aqui, um processo colocado num job não
> pode sair dele (a menos que o job tenha sido criado permitindo "breakaway", o que o Earshot não faz), e os
> processos que ele inicia entram no mesmo job por padrão.

## Como funciona

Um job object é criado com `CreateJobObject`, configurado com `SetInformationJobObject`, e os processos são colocados
nele com `AssignProcessToJobObject`. Jobs podem limitar tempo de CPU, memória, número de processos, acesso à
interface e mais. O Earshot usa exatamente um limite:

| Flag | Valor | Significado |
|---|---|---|
| `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` | `0x2000` | "Faz com que todos os processos associados ao job terminem quando o último handle do job for fechado." |

O truque está em "o último handle". O Earshot cria o job e **nunca fecha o seu handle**. Quando o processo do
Earshot termina, por qualquer motivo, o Windows fecha todos os handles que o processo tinha. O último handle do job
desaparece, então o Windows encerra todos os processos do job.

```mermaid
sequenceDiagram
    participant E as earshot.exe
    participant K as Kernel do Windows
    participant L as llama-server.exe
    E->>K: CreateJobObjectW(NULL, NULL) → handle J
    E->>K: SetInformationJobObject(J, ExtendedLimitInformation, KILL_ON_JOB_CLOSE)
    E->>L: Process.Start
    E->>K: AssignProcessToJobObject(J, llama)
    Note over E: ... earshot.exe é morto (Gerenciador de Tarefas)
    K->>K: fecha todos os handles do earshot.exe → J fica sem handles
    K->>L: encerra (job fechado)
```

### Por dentro: a estrutura que carrega a flag

A flag de matar ao fechar faz parte de `JOBOBJECT_BASIC_LIMIT_INFORMATION.LimitFlags`, mas o Windows só a aceita
pela estrutura **estendida**, `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` (classe de informação `9`). Por isso o código
C# declara a estrutura estendida inteira, preenche um campo e deixa todo o resto em zero:

```csharp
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
```

`Marshal.StructureToPtr` copia a struct gerenciada para memória não gerenciada com o layout C exato
(`LayoutKind.Sequential`), e o tamanho passado precisa ser o tamanho desse layout (em x64, campos `SIZE_T` têm 8
bytes, e é por isso que são declarados como `nuint`). Veja [P/Invoke](p-invoke.md).

### Por dentro: jobs aninhados e a ordem das operações

Desde o Windows 8, um processo pode estar em vários jobs aninhados. Assim o Earshot consegue colocar o seu processo
auxiliar num job próprio mesmo que o próprio Earshot tenha sido iniciado dentro de um job (por um terminal, uma IDE
ou um executor de testes), o que versões mais antigas do Windows recusavam.

Um processo só pode ser atribuído *depois* de existir. `Process.Start` o cria e o inicia, e só então
`AssignProcessToJobObject` pode rodar. Entre as duas chamadas (microssegundos) o filho ainda não está protegido, e
qualquer processo que ele iniciasse naquele instante também não estaria no job. Programas que precisam de uma
garantia perfeita iniciam o filho suspenso (`CREATE_SUSPENDED`), o atribuem e depois o retomam; a classe `Process`
do .NET não oferece isso. Para um processo auxiliar iniciado poucas vezes por dia, o Earshot aceita essa janela
minúscula.

## Onde aparece no Earshot

| Classe | O que faz com um job object | Link |
|---|---|---|
| `ChildProcessJob` | Cria um job sem nome por processo do Earshot, sob demanda (`Lazy<nint>`), com `KILL_ON_JOB_CLOSE`; nunca o fecha; `Add(process)` atribui um processo e devolve `false` (nunca lança exceção) quando o Windows recusa | [Platform](../03-modules/core-platform.md#childprocessjob) |
| `LlamaServer.StartAsync` | Chama `ChildProcessJob.Add(process)` logo depois de iniciar o `llama-server.exe` | [Detalhes da reunião](../03-modules/core-details.md) |

O commit `db5b6a5` introduziu os dois, descrevendo o llama.cpp como "iniciado apenas para a tarefa, como um processo
filho preso ao Earshot". O comentário da classe: "para que um processo auxiliar (o modelo de linguagem local) nunca
sobreviva a ele segurando memória e a placa de vídeo".

O que o Earshot **não** coloca num job: o gravador em segundo plano iniciado pelo app ou pela CLI (ele precisa
sobreviver à janela que o iniciou), o executável reiniciado depois de uma atualização (ele substitui o antigo) e o
comando `OnSessionComplete` (a ferramenta do próprio usuário).

## 🧪 Experimente

Este programa cria um job com matar-ao-fechar, inicia o Bloco de Notas dentro dele e depois sai sem fechar nada. O
Bloco de Notas desaparece junto. Salve como `job.cs` e rode `dotnet run job.cs` (.NET 10 ou posterior):

```csharp
using System.Diagnostics;
using System.Runtime.InteropServices;

var job = CreateJobObjectW(0, null);
var info = new Extended { Basic = new Basic { LimitFlags = 0x2000 } }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
var size = Marshal.SizeOf<Extended>();
var buffer = Marshal.AllocHGlobal(size);
Marshal.StructureToPtr(info, buffer, false);
Console.WriteLine($"Set limit: {SetInformationJobObject(job, 9, buffer, (uint)size)}");

var notepad = Process.Start("notepad.exe");
Console.WriteLine($"Assigned: {AssignProcessToJobObject(job, notepad.Handle)}");
Console.WriteLine("Notepad is open. Press Enter: this program exits and Windows closes Notepad with it.");
Console.ReadLine();

[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint attributes, string? name);
[DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);
[DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);

struct Basic { public long A, B; public uint LimitFlags; public nuint MinWs, MaxWs; public uint ActiveProcessLimit; public nuint Affinity; public uint Priority, Scheduling; }
struct Io { public ulong R, W, O, RT, WT, OT; }
struct Extended { public Basic Basic; public Io Io; public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcess, PeakJob; }
```

(No Windows 11, o Bloco de Notas é um app empacotado e o processo que você inicia pode passar o controle para outro;
se o Bloco de Notas sobreviver, tente `cmd.exe /k echo inside the job`, que continua sendo um filho comum.)

Veja também os jobs a partir do PowerShell: o Process Explorer (Sysinternals) mostra uma aba "Job" para processos que estão
num job, com os seus limites.

## Para ir mais fundo

- 📚 [Job Objects (Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/job-objects) — a visão
  geral: limites, aninhamento, notificações.
- 📚 [`JOBOBJECT_BASIC_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)
  — todas as flags de limite, incluindo `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`.
- 📚 [`SetInformationJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-setinformationjobobject)
  e [`AssignProcessToJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject).
- 📚 [Nested Jobs](https://learn.microsoft.com/windows/win32/procthread/nested-jobs).
- Páginas relacionadas: [Processo e thread](process-and-thread.md), [P/Invoke](p-invoke.md),
  [Objetos nomeados do kernel](named-kernel-objects.md) (o job aqui não tem nome: ninguém mais precisa encontrá-lo).

## Autoavaliação

1. Por que o `LlamaServer.DisposeAsync` sozinho não consegue garantir que o `llama-server.exe` pare?
   <details><summary>Resposta</summary>Ele é código do Earshot; só roda se o Earshot estiver vivo e encerrar
   normalmente. Um travamento, um kill ou um logoff o pulam, e o Windows não mata os filhos junto com o pai.</details>
2. Por que o `ChildProcessJob` nunca fecha o handle do job?
   <details><summary>Resposta</summary>Fechar o último handle é o que dispara o kill. Mantê-lo aberto durante a vida
   inteira do processo significa que o kill acontece exatamente quando o processo do Earshot termina, seja qual for o
   motivo, porque aí o próprio Windows fecha o handle.</details>
3. Por que o job é criado por meio de `Lazy<nint>`?
   <details><summary>Resposta</summary>Para que seja criado uma única vez, de forma segura entre threads, e só se
   algum processo auxiliar chegar a ser iniciado; um gravador que nunca escreve detalhes de reunião nunca cria um
   job.</details>
4. O que o `ChildProcessJob.Add` devolve quando o Windows recusa, e o processo auxiliar continua rodando?
   <details><summary>Resposta</summary><code>false</code>; o processo auxiliar continua rodando, só que sem a
   garantia de morrer junto com o Earshot.</details>
5. Por que a estrutura estendida é declarada por inteiro quando só uma flag é definida?
   <details><summary>Resposta</summary>O Windows só aceita <code>KILL_ON_JOB_CLOSE</code> por meio de
   <code>JobObjectExtendedLimitInformation</code> (classe 9), e o buffer passado precisa ter o tamanho e o layout
   exatos dessa estrutura.</details>

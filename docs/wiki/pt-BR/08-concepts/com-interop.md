# Interop COM

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** COM é o jeito do Windows, independente de linguagem, de os programas exporem objetos por meio
> de interfaces (tabelas de ponteiros de função, contadas com `AddRef`/`Release`); *interop COM* é como o .NET
> embrulha esses objetos para que o C# possa chamá-los — e, no Earshot, é como toda chamada ao Core Audio chega ao
> Windows.

## O problema que resolve

Muitos recursos do Windows não são simples funções C, e sim **objetos**: o enumerador de dispositivos de áudio, um
cliente de áudio, um gerenciador de sessões, os codificadores do Media Foundation. Eles foram escritos em C++ muito
antes do .NET, e precisam poder ser usados igualmente a partir de C, C++, VB, linguagens de script e .NET. O COM
(Component Object Model, 1993) define um padrão **binário** para isso: como os métodos de um objeto ficam dispostos
na memória, como ele é criado, como seu tempo de vida é gerenciado, como os erros são informados. O .NET precisa de
uma ponte para tratar esses objetos como objetos .NET: essa ponte é o interop COM.

## Analogia

> 💡 **Analogia.** Um livro de biblioteca com uma ficha de empréstimo. Todo mundo que pega o livro (uma referência
> ao objeto) assina a ficha (`AddRef`); todo mundo que o devolve risca a sua linha (`Release`). Quando a ficha fica
> vazia, a biblioteca pode descartar o livro (o objeto se libera sozinho). Onde a analogia falha: ninguém confere se
> você devolveu o livro. Esqueça um `Release` e o objeto (e o dispositivo ou a memória que ele segura) vive até o
> processo terminar; chame duas vezes e o objeto pode ser destruído enquanto outra pessoa ainda o está lendo.

## Como funciona

### O essencial do COM

| Ideia | O que é | Exemplo no Core Audio |
|---|---|---|
| **Interface** | Uma tabela de ponteiros de função (uma *vtable*) com ordem fixa; identificada por um GUID, o **IID** | `IMMDeviceEnumerator` (IID `A95664D2-9614-4F35-A746-DE8DB63617E6`) |
| **IUnknown** | A base de toda interface: `QueryInterface` (pedir outra interface), `AddRef`, `Release` | — |
| **Classe** | Um objeto que pode ser criado, identificado por um **CLSID** | `MMDeviceEnumerator` (CLSID `BCDE0395-E52F-467C-8E3D-C4579291692E`) |
| **Criação** | `CoCreateInstance(clsid, ..., iid)` devolve um ponteiro de interface; outros objetos são obtidos por métodos (`GetDefaultAudioEndpoint`, `Activate`) | — |
| **HRESULT** | Todo método devolve um status de 32 bits: 0 = `S_OK`, negativo = erro (ex.: `0x88890004` *AUDCLNT_E_DEVICE_INVALIDATED*, conforme listado pela Microsoft) | — |
| **Contagem de referências** | O objeto vive enquanto a contagem dele está acima de zero | cada `MMDevice`, sessão, enumerador |
| **Apartments** | Regras de threads: um objeto STA precisa ser chamado da thread que o criou; objetos MTA, de qualquer thread | O NAudio documenta a armadilha STA/MTA (abaixo) |
| **Callbacks** | Você implementa uma interface COM e a entrega ao Windows, que chama você (nas threads dele) | `IMMNotificationClient` |

### Como o .NET embrulha o COM

Existem duas gerações:

1. **Interop COM embutido** (interfaces `[ComImport]`, `new SomeCoclass()`): o runtime cria um **Runtime Callable
   Wrapper** (RCW) por objeto COM. O RCW chama `Release` quando é coletado pelo garbage collector — num momento que
   você não controla — ou quando você chama `Marshal.ReleaseComObject`. Ele depende de geração de código em tempo de
   execução, algo de que o trimming e o Native AOT não gostam.
2. **COM gerado por source generator** (.NET 8+): interfaces marcadas com `[GeneratedComInterface]` e uma instância
   de `StrategyBasedComWrappers`; o código de marshalling é gerado em tempo de compilação, então funciona com
   trimming. Os wrappers podem ser criados como *instâncias únicas* cujo tempo de vida quem chama controla
   (`Dispose`).

O Earshot não declara interfaces COM por conta própria: ele usa o **NAudio 3.3.0**, que usa a segunda abordagem. A
classe `ComActivation` dele está documentada como ativando objetos "via raw `CoCreateInstance`" (via
`CoCreateInstance` direto) e projetando-os "onto `GeneratedComInterfaceAttribute` wrappers using
`StrategyBasedComWrappers`" (em wrappers `GeneratedComInterfaceAttribute` usando `StrategyBasedComWrappers`). As
observações dela explicam os motivos:

> This is the modern replacement for the `new SomeComImportCoclass()` activation pattern. The legacy pattern produces
> a thread-affine RCW that fails with `InvalidComObjectException` when accessed across an apartment boundary [...]
> Returned objects own the underlying COM reference. Cast to `IDisposable` or use a `using` statement to release
> deterministically — the wrappers are produced with `CreateObjectFlags.UniqueInstance`, which means the caller is
> responsible for their lifetime.
> — NAudio.Wasapi 3.3.0, documentação XML de `ComActivation`

(Em resumo: este é o substituto moderno do padrão de ativação `new SomeComImportCoclass()`; o padrão antigo produz
um RCW preso a uma thread, que falha com `InvalidComObjectException` quando acessado através da fronteira de um
apartment; os objetos devolvidos são donos da referência COM subjacente, e é preciso convertê-los para
`IDisposable` ou usar `using` para liberá-los de forma determinística, porque quem chama é responsável pelo tempo de
vida deles.)

Essa é a regra que o Earshot segue em todo lugar: **faça dispose de todo objeto Core Audio do NAudio assim que
terminar de usá-lo.**

### Erros

Um HRESULT de falha vira uma `COMException` (com `HResult` preenchido) no .NET. O código de áudio as encontra quando
um dispositivo some no meio de uma chamada, quando o serviço de áudio reinicia ou quando uma sessão desaparece
enquanto está sendo lida. O Earshot captura `COMException` em cada fronteira em que "sem resposta desta vez" é
aceitável.

### Callbacks e threads

Quando o Windows chama um callback COM que você registrou (uma notificação de mudança de dispositivo), ele chama na
thread **dele**, não na sua. Você precisa retornar rápido, não pode ficar bloqueado em locks de que o sistema de
áudio pode precisar e não pode destruir o objeto que está chamando você. O padrão: copiar a informação, agendar o
trabalho em outro lugar (`Task.Run`) e retornar.

```mermaid
sequenceDiagram
    participant C as Código do Earshot
    participant N as Wrapper do NAudio
    participant W as Objeto COM do Windows
    C->>N: new MMDeviceEnumerator()
    N->>W: CoCreateInstance(CLSID, IID) → ponteiro (refcount 1)
    C->>N: GetDefaultAudioEndpoint(...)
    N->>W: chamada pela vtable → IMMDevice* (refcount 1)
    N-->>C: MMDevice (dono dessa referência)
    C->>N: enumerator.Dispose()
    N->>W: Release() no enumerador
    Note over C,W: o MMDevice continua válido: ele segura a sua própria referência
    C->>N: device.Dispose()
    N->>W: Release() no dispositivo → liberado
```

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Cria e faz dispose de um `MMDeviceEnumerator` por chamada; faz dispose de todo `MMDevice` que não devolve. Commit `0ef35d3`: "looking up a device releases its MMDeviceEnumerator at once instead of leaving it to the finalizer (every capture start and device switch made one)" (procurar um dispositivo libera o seu MMDeviceEnumerator na hora, em vez de deixá-lo para o finalizador; cada início de captura e cada troca de dispositivo criava um). O comentário: "Disposed here: a device it returns holds a COM reference of its own." (Dispose feito aqui: um dispositivo que ele devolve segura uma referência COM própria.) |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | Prova esse ponto: depois que o enumerador some e um `GC.Collect()` forçado acontece, o dispositivo continua funcionando (`CreateAudioClient().MixFormat`). |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | `using` no enumerador, em cada dispositivo e em cada sessão (`using var session = sessions[i]`); captura `COMException` e a registra no log no máximo uma vez a cada 10 minutos. |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Registra um cliente de notificação (um callback COM) com `useSynchronizationContext: false`; o handler dele só lê o estado e entrega a troca para `Task.Run`. Captura `COMException` ao registrar e ao parar uma captura. |
| [`CaptureTrack`](../03-modules/core-audio.md#capturetrack-aninhada-no-dualtrackrecorder) | **Não** faz dispose do `MMDevice` de onde captura: "the capture keeps using the device's audio client" (a captura continua usando o cliente de áudio do dispositivo). |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | `MediaFoundationApi.Startup()` e depois `MediaFoundationEncoder.EncodeToMp3`: o Media Foundation também é COM. |
| `RecordingViewModel` (App) | Captura `COMException` ao listar os microfones, para que a página de configurações abra mesmo que o serviço de áudio esteja fora do ar. |

O Earshot também chama **funções** Win32 comuns (não COM) — `OpenProcess`, `QueryFullProcessImageName`,
`EnumWindows` — por meio de [P/Invoke](p-invoke.md), que é um mecanismo diferente.

## 🧪 Experimente

Objetos COM são fáceis de tocar a partir do PowerShell, que os embrulha automaticamente. Isto usa o objeto COM do
Shell do Windows (ele tem um ProgID, então `New-Object -ComObject` consegue criá-lo) e o libera explicitamente:

```powershell
$shell = New-Object -ComObject Shell.Application
[System.Runtime.InteropServices.Marshal]::IsComObject($shell)     # True: an RCW
$shell.Windows().Count                                            # open Explorer windows, via COM calls
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) # remaining reference count: 0
```

Para ver uma `COMException` vinda do Core Audio, use o programa de endpoints de
[Endpoints e sessões de áudio](audio-endpoints-and-sessions.md#-experimente) e peça um id de dispositivo que não existe:
`enumerator.GetDevice("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}")`. Espere uma exceção carregando o
HRESULT de falha, e não um resultado nulo. (`AudioDevices.Find` nunca chama `GetDevice`: ele enumera os
dispositivos ativos e compara ids e nomes, o que também permite ao usuário digitar só parte de um nome.)

## Para ir mais fundo

- 📚 [Component Object Model (COM)](https://learn.microsoft.com/windows/win32/com/component-object-model--com--portal) (Microsoft Learn)
- 📚 [Interop COM no .NET](https://learn.microsoft.com/dotnet/standard/native-interop/cominterop) e [geração de código COM](https://learn.microsoft.com/dotnet/standard/native-interop/comwrappers-source-generation)
- 📚 [Runtime Callable Wrapper](https://learn.microsoft.com/dotnet/standard/native-interop/runtime-callable-wrapper)
- 📚 [API MMDevice](https://learn.microsoft.com/windows/win32/coreaudio/mmdevice-api)

## Autoavaliação

1. O que acontece se uma referência COM nunca é liberada?
   <details><summary>Resposta</summary>A contagem do objeto nunca chega a zero: ele (e tudo o que ele segura, como um
   handle de dispositivo ou um cliente de áudio) vive até o processo terminar, ou até um finalizador chegar nele.</details>
2. Em `AudioDevices.Find`, o enumerador passa por dispose antes de o método devolver um dispositivo. Por que o
   dispositivo continua utilizável?
   <details><summary>Resposta</summary>O wrapper do dispositivo é dono da sua própria referência ao `IMMDevice`;
   liberar o enumerador só descarta a referência do enumerador.</details>
3. Por que o NAudio 3 usa wrappers COM gerados por source generator em vez dos RCWs clássicos?
   <details><summary>Resposta</summary>Os RCWs clássicos ficam presos a uma thread (falham entre apartments), são
   liberados pelo GC em momentos imprevisíveis e precisam de geração de código em tempo de execução. Os wrappers
   gerados funcionam entre threads, são liberados com `Dispose` e sobrevivem ao trimming — o que importa para o
   `earshot.exe` do Earshot, que passa por trimming.</details>
4. Por que o handler de mudança de dispositivo do `DualTrackRecorder` usa `Task.Run` em vez de trocar a captura
   diretamente?
   <details><summary>Resposta</summary>Ele é um callback COM numa thread de áudio do Windows; trocar a captura abre e
   fecha dispositivos e pega locks. Bloquear essa thread pode travar o sistema de áudio.</details>
5. Como um HRESULT de falha aparece no C#?
   <details><summary>Resposta</summary>Como uma `System.Runtime.InteropServices.COMException` cujo `HResult` guarda o
   código.</details>

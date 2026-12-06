# Publicação .NET: de um projeto a um único `earshot.exe`

[← Modelos de linguagem, locais e por API](05-language-models-local-and-api.md) · [Início](../README.md) · Próximo: [Concorrência e processos →](07-concurrency-and-processes.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Do zero:** [IL, JIT e compilação ahead-of-time](../08-concepts/il-jit-and-ahead-of-time.md) explica o que um
> programa .NET realmente contém antes de rodar. Leia primeiro se "IL" ou "JIT" forem palavras novas.

O Earshot é distribuído como **dois arquivos**: `earshot.exe` (a linha de comando, o ícone perto do relógio e o
gravador) e `earshot-app.exe` (a janela). O usuário baixa os dois e dá dois cliques. Não há ".NET runtime" para
instalar, nem pasta cheia de DLLs, nem diretório `runtimes\`. Esta página explica como uma solução .NET com três
projetos, vinte pacotes NuGet e centenas de megabytes de bibliotecas nativas vira esses dois arquivos, e por que
cada linha dos arquivos de build está lá.

Os arquivos que esta página explica, por completo:

| Arquivo | Papel |
|---|---|
| [`Directory.Build.props`](../../../../Directory.Build.props) | Configurações compartilhadas por **todos** os projetos (target framework, warnings, determinismo, versão) |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | A versão de cada pacote NuGet, num só lugar (gerenciamento central de pacotes) |
| [`Earshot.slnx`](../../../../Earshot.slnx) | A solução: quais projetos existem |
| [`src/Earshot.Core/Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) | A biblioteca: sem UI, toda a lógica |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `earshot.exe`: single-file, com trimming, ReadyToRun |
| [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | `earshot-app.exe`: single-file, WPF, sem trimming |
| [`tests/*/*.csproj`](../../../../tests) | Os dois projetos de teste ([Testes](../04-tests/01-tests.md)) |

---

## 1. O problema: um programa .NET precisa de um runtime

Quando você compila C#, não obtém código de máquina. Obtém **IL** (linguagem intermediária) dentro de arquivos
`.dll`. Para rodar, o IL precisa do **runtime do .NET** (o CLR, que inclui o compilador JIT que transforma IL em
código de máquina) e da **biblioteca de classes base** (`System.Private.CoreLib.dll`, `System.Net.Http.dll`, ...).
Esse runtime tem cerca de 70 MB de arquivos *(ilustrativo)*.

Então um programa .NET pode ser distribuído de dois jeitos:

| | **Framework-dependent** (dependente do framework) | **Self-contained** (autocontido) |
|---|---|---|
| O que você distribui | Só as suas DLLs (+ um pequeno `.exe` lançador) | As suas DLLs **e** o runtime do .NET inteiro |
| Do que o usuário precisa | A versão certa do .NET instalada | Nada |
| Tamanho | Pequeno (alguns MB) | Grande (dezenas de MB) |
| Quem atualiza o .NET | O Windows Update / o usuário | Você, distribuindo um build novo |

O Earshot é para pessoas que talvez nunca tenham ouvido falar de .NET, e usa o **.NET 11**, que a maioria das
máquinas não tem. Então ele é sempre publicado como **self-contained**: todo comando `dotnet publish` do repositório
passa `--self-contained` (veja [ci.yml](../../../../.github/workflows/ci.yml) e
[release.yml](../../../../.github/workflows/release.yml)):

```powershell
dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish
```

> 💡 **Analogia.** Um app framework-dependent é uma receita que supõe que a sua cozinha tem forno. Um app
> self-contained chega com o próprio forno na caixa. Mais pesado, mas cozinha em qualquer lugar. (Onde a analogia
> para de funcionar: o "forno" não é compartilhado; dois apps self-contained carregam cada um a sua cópia do .NET.)

### O runtime identifier (RID)

Um app self-contained carrega código nativo (o próprio runtime é nativo), então precisa ser compilado **para um
sistema operacional e um processador**. Esse alvo é o **runtime identifier**: `win-x64` quer dizer "Windows em
Intel/AMD de 64 bits". O Earshot só roda em Windows x64 (o áudio WASAPI e o registro do Windows só existem no
Windows), então o [`Directory.Build.props`](../../../../Directory.Build.props) o fixa para todos os projetos:

```xml
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
```

A `Condition` quer dizer "só se ninguém já tiver definido": `-r win-x64` na linha de comando continua ganhando. Um
efeito colateral que você vai notar: até um simples `dotnet build` coloca a saída numa pasta de RID, por exemplo
`src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/`.

---

## 2. Bundles single-file

Mesmo self-contained, um app .NET publicado é uma pasta com centenas de arquivos. A **publicação single-file**
(`PublishSingleFile=true`) empacota todos em um só `.exe`.

### Por dentro de um bundle single-file

```mermaid
flowchart LR
    subgraph exe["earshot.exe"]
        A["apphost<br/>(lançador nativo)"]
        M["manifesto<br/>(tabela de arquivos)"]
        B["arquivos empacotados<br/>(DLLs gerenciadas, nativas,<br/>conteúdo, json)"]
    end
    A -->|lê| M
    M -->|aponta para dentro de| B
```

O `.exe` é um pequeno programa nativo, o **apphost**, com uma carga (*payload*) anexada ao final: todos os arquivos
do app, mais uma tabela de onde cada arquivo começa e termina. Quando você o executa:

1. O apphost encontra a carga e a tabela.
2. Ele inicia o runtime do .NET **de dentro do bundle**.
3. Os assemblies gerenciados (DLLs de IL) são carregados **direto do bundle, na memória**: o runtime sabe lê-los da
   carga sem gravá-los no disco.
4. As **bibliotecas nativas** (arquivos `.dll` com código de máquina, como `whisper.dll`) são outra história: o
   Windows só consegue carregar uma DLL nativa a partir de um **arquivo no disco** (`LoadLibrary` recebe um
   caminho). Então as nativas precisam ser **extraídas**.

### Autoextração

Duas propriedades decidem o que é extraído para o disco na primeira execução:

| Propriedade | O que ela extrai |
|---|---|
| `IncludeNativeLibrariesForSelfExtract` | Só as bibliotecas nativas. As DLLs gerenciadas continuam carregando da memória. |
| `IncludeAllContentForSelfExtract` | **Tudo**: DLLs gerenciadas, nativas, arquivos de conteúdo. O app então roda a partir da pasta extraída, como um app normal (não single-file). |

A extração vai para uma pasta dentro do diretório temporário do usuário (por padrão `%TEMP%\.net\<app>\<id>`, segundo
a documentação do .NET; a variável `DOTNET_BUNDLE_EXTRACT_BASE_DIR` muda o lugar). Isso acontece uma vez: as
execuções seguintes encontram os arquivos já lá.

### Por que o Earshot extrai tudo

O `earshot.exe` define **`IncludeAllContentForSelfExtract`**, o modo mais amplo. O motivo está no arquivo do
projeto:

```xml
<!-- Single-file publishing ("dotnet publish -c Release" with self-contained enabled). Native whisper runtimes are
     content files under runtimes/, so they are bundled and extracted on first start. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
  <!-- Whisper.net probes runtimes/<backend>/win-x64 on disk, so content must be extracted (legacy mode is intended). -->
  <NoWarn>$(NoWarn);NETSDK1244</NoWarn>
</PropertyGroup>
```

O **Whisper.net** (o wrapper C# em volta do whisper.cpp, veja
[Reconhecimento de fala com o Whisper](03-speech-recognition-with-whisper.md)) não distribui as suas bibliotecas
nativas do jeito usual do NuGet ("runtime assets" que o SDK escolhe por RID). Os pacotes de runtime dele
(`Whisper.net.Runtime`, `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`) as trazem como **arquivos de
conteúdo**: cada pacote tem um arquivo `build/*.targets` que acrescenta itens `None` com `CopyToOutputDirectory` e um
`TargetPath` dentro de `runtimes/`. Nos pacotes 1.9.1 do cache do NuGet desta máquina, o layout é:

```
runtimes/
├── win-x64/whisper.dll, ggml-whisper.dll, ggml-base-whisper.dll, ggml-cpu-whisper.dll   (Whisper.net.Runtime: CPU)
├── win-x86/..., win-arm64/..., macos-x64/..., linux-x64/...                             (other platforms)
├── vulkan/win-x64/whisper.dll, ..., ggml-vulkan-whisper.dll                             (Whisper.net.Runtime.Vulkan)
└── vulkan/linux-x64/libwhisper.so, ...                                                  (removed by Earshot, see section 7)
```

Em tempo de execução, o loader do Whisper.net **procura essas pastas no disco**, ao lado da aplicação: ele tenta os
backends na ordem que o Earshot passa (`Cuda`, `Vulkan`, `Cpu`, de `Model.Runtimes`) e carrega o primeiro que
funcionar. Ele está sondando *caminhos*, então os arquivos precisam existir como arquivos de verdade. "Extrair só as
nativas" não basta: os arquivos de conteúdo ficariam dentro do bundle. Daí "extrair tudo".

`NETSDK1244` é o warning que o SDK emite sobre esse modo de extração; o comentário o chama de "legacy mode" (modo
legado) e diz que é intencional, então o warning é silenciado. Isso importa porque warnings são erros neste
repositório (veja `TreatWarningsAsErrors` abaixo).

A mesma sondagem explica onde mora o runtime CUDA opcional: `earshot gpu install` o grava em
`<models folder>\cuda\runtimes\cuda\win-x64\` e aponta o `RuntimeOptions.LibraryPath` do Whisper.net para essa pasta
([`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)):

```csharp
/// <summary>Where the libraries go: Whisper.net looks for "runtimes/cuda/win-x64" next to <see cref="LoaderPath"/>.</summary>
public static string LibraryDirectory(string directory) => Path.Combine(directory, "runtimes", "cuda", "win-x64");
```

### Por que o app também extrai tudo

O `earshot-app.exe` não tem as nativas do Whisper (ele nunca transcreve; ele comanda o `earshot.exe`). Mesmo assim
define `IncludeAllContentForSelfExtract`, por um motivo do WPF:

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

O `DirectWriteForwarder.dll` faz parte da renderização de texto do WPF. Ele é um assembly **de modo misto**: IL e
código nativo num só arquivo, compilado a partir de C++/CLI. O runtime não consegue carregar um arquivo assim da
memória (a metade nativa precisa do loader do Windows, que precisa de um caminho), então ele tem de estar no disco.
`IncludeNativeLibrariesForSelfExtract` não o pegaria, porque para o SDK ele parece um assembly gerenciado. Extrair
tudo pega.

### Compressão

`EnableCompressionInSingleFile=true` comprime os arquivos empacotados dentro do `.exe`. O download fica menor; o
preço é a descompressão na primeira execução. Como os dois executáveis extraem tudo para o disco de qualquer forma,
esse preço é pago uma vez por versão (a pasta de extração é reutilizada enquanto o bundle não muda).

> ⚠️ **Atenção.** A compressão só é permitida para apps single-file self-contained. Se algum dia você tentar um
> build single-file framework-dependent, remova-a.

---

## 3. Trimming: removendo código que ninguém chama

### A ideia

Um app self-contained carrega **todo** o .NET: parsers de XML, criptografia, LINQ, `System.Data`... O Earshot usa uma
pequena parte. O **trimming** (a ferramenta *ILLink*, executada durante o `dotnet publish` quando
`PublishTrimmed=true`) parte do ponto de entrada do programa, segue cada chamada de método, referência de tipo e
acesso a campo que consegue ver no IL, e apaga o que nunca alcança.

```mermaid
flowchart TD
    Main["Program.Main"] --> A["Spectre.Console.AnsiConsole"]
    Main --> B["RecordingEngine"]
    B --> C["System.Net.Http.HttpClient"]
    X["System.Xml.XmlDocument"]:::dead
    Y["System.Data.DataSet"]:::dead
    classDef dead fill:#eee,stroke:#999,color:#999,stroke-dasharray: 4 4
```

Os nós cinza nunca são alcançados a partir de `Main`: o trimming os remove. No Earshot isso levou o arquivo de
~84 MB para ~56 MB (commit `5170d16`, 02/12/2026, "Trim the published executable by default (84 MB -> 56 MB)").

### O perigo: reflection

O trimming só enxerga o que está **escrito no IL**. Código que encontra tipos ou membros **pelo nome em tempo de
execução** (reflection) é invisível para ele:

- o `System.Text.Json`, ao serializar `EarshotOptions`, lê as propriedades por reflection;
- o Spectre.Console.Cli liga as `--options` às propriedades de `CommandSettings` por reflection;
- o código WASAPI do NAudio usa interfaces COM declaradas com `[ComImport]`, criadas pelo suporte a COM embutido no
  runtime;
- os SDKs dos provedores de IA serializam os seus pedidos por reflection.

Se o trimming apagar uma propriedade de que o JSON precisava, o programa compila, publica, e depois falha (ou perde
uma configuração em silêncio) na máquina do usuário.

### Como o Earshot faz trimming com segurança: `TrimMode=partial`

```xml
<!-- Trimming: ~56 MB instead of ~84 MB (-p:EarshotTrim=false turns it off). Verified on a trimmed
     build: tray, screenshot shortcut, meeting detection, recording, transcription and diarization.
     Conservative: "partial" removes unused code only from .NET's own assemblies (annotated for it);
     Earshot, Spectre, NAudio, Whisper.net and sherpa-onnx are kept whole, so the reflection they use
     (JSON settings, command-line binding, COM audio interfaces) keeps working. Windows Forms is not
     annotated for trimming: its error is acknowledged here and it is rooted whole. -->
<PropertyGroup Condition="'$(EarshotTrim)' != 'false'">
  <PublishTrimmed>true</PublishTrimmed>
  <TrimMode>partial</TrimMode>
  <_SuppressWinFormsTrimError>true</_SuppressWinFormsTrimError>
  <BuiltInComInteropSupport>true</BuiltInComInteropSupport>
  <JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>
  <SuppressTrimAnalysisWarnings>true</SuppressTrimAnalysisWarnings>
</PropertyGroup>
```

Linha por linha:

| Linha | O que faz | Por quê |
|---|---|---|
| `Condition="'$(EarshotTrim)' != 'false'"` | O grupo inteiro vale, a não ser que você passe `-p:EarshotTrim=false` | O trimming é o padrão; a chave dá um build sem trimming para comparar quando algo quebra |
| `PublishTrimmed=true` | Roda o ILLink durante a publicação | Arquivo menor |
| `TrimMode=partial` | Faz trimming **só dos assemblies que se declaram trimáveis** (`IsTrimmable`). As bibliotecas do .NET se declaram; Earshot, Spectre, NAudio, Whisper.net e sherpa-onnx não, então ficam inteiros | Quase todo o ganho de tamanho está no próprio .NET, e a reflection arriscada está nas bibliotecas que ficam inteiras. `full` faria trimming de tudo e exigiria anotar cada uso de reflection |
| `_SuppressWinFormsTrimError=true` | Desliga o erro do SDK "Windows Forms is not supported with trimming" | O ícone perto do relógio e o atalho de captura de tela usam Windows Forms. O Earshot reconhece o risco e enraíza o Windows Forms inteiro (abaixo), então nada dele é removido |
| `BuiltInComInteropSupport=true` | Mantém o interop COM embutido no runtime, que apps com trimming desligam por padrão | O NAudio conversa com o WASAPI por interfaces `[ComImport]` (veja [Interop COM](../08-concepts/com-interop.md)) |
| `JsonSerializerIsReflectionEnabledByDefault=true` | Mantém o `System.Text.Json` baseado em reflection, que apps com trimming desligam por padrão | A configuração, o arquivo de status, os caches... são (des)serializados por reflection, sem source generators |
| `SuppressTrimAnalysisWarnings=true` | Esconde os warnings do ILLink do tipo "esta reflection pode quebrar" (IL2xxx) | Seriam muitos (as bibliotecas não são anotadas) e, com warnings como erros, fariam o build falhar. O modo conservador mais as raízes são a resposta a eles |

### Raízes: "mantenha isto inteiro, pense o que pensar"

Uma **raiz** (*root*) é um ponto de partida para o percurso do trimmer. `TrimmerRootAssembly` faz de um assembly
inteiro uma raiz: nada nele é removido, e tudo o que ele referencia também é mantido.

```xml
<ItemGroup Condition="'$(EarshotTrim)' != 'false'">
  <TrimmerRootAssembly Include="System.Windows.Forms" />
  <TrimmerRootAssembly Include="System.Windows.Forms.Primitives" />
  <TrimmerRootAssembly Include="System.Private.Windows.Core" />
  <TrimmerRootAssembly Include="System.Drawing.Common" />
  <!-- The AI providers' SDKs (meeting details through an API) serialize their requests by reflection. -->
  <TrimmerRootAssembly Include="Anthropic" />
  <TrimmerRootAssembly Include="OpenAI" />
  <TrimmerRootAssembly Include="System.ClientModel" />
  <TrimmerRootAssembly Include="Google.GenAI" />
  <TrimmerRootAssembly Include="Microsoft.Extensions.AI.Abstractions" />
  <TrimmerRootAssembly Include="Microsoft.Extensions.AI.OpenAI" />
</ItemGroup>
```

- **Windows Forms** (`System.Windows.Forms`, o seu `Primitives`, `System.Private.Windows.Core`,
  `System.Drawing.Common`): estes *são* assemblies do .NET, então o `partial` faria trimming deles, mas o Windows
  Forms não é anotado para trimming (usa reflection para designers, recursos, data binding). Enraizá-los os mantém
  intactos.
- **Os SDKs de IA** (`Anthropic`, `OpenAI`, `System.ClientModel`, `Google.GenAI`, `Microsoft.Extensions.AI.*`):
  acrescentados junto com o recurso de provedores (commit `2d3a5f9`, 05/12/2026: "The SDKs are kept whole in the
  trimmed executable"). Alguns deles se declaram trimáveis, então o `partial` faria trimming deles; mas eles
  serializam os pedidos HTTP por reflection, e um tipo de pedido podado só falharia quando a reunião de um usuário
  fosse enviada.

> ⚠️ **Atenção.** Acrescentar um pacote NuGet que usa reflection e **está marcado como trimável** é o jeito clássico
> de quebrar um build com trimming: os testes passam (testes nunca passam por trimming), o exe publicado falha.
> Depois de acrescentar um pacote assim, publique, rode o recurso a partir do `earshot.exe` publicado e enraíze o
> assembly se precisar.

### Por que o app não passa por trimming

O WPF não suporta trimming de jeito nenhum (ele depende do XAML, que carrega tipos pelo nome). O projeto do app não
tem linhas de trimming; o comentário diz isso: "WPF does not support trimming, so this one is not trimmed."

---

## 4. ReadyToRun: pré-compilando para iniciar mais rápido

### O custo do JIT na inicialização

Normalmente, cada método é compilado de IL para código de máquina **na primeira vez em que é chamado** (o JIT). Um
comando como `earshot status` toca milhares de métodos (configuração, tabelas do Spectre, listagem de arquivos) uma
vez cada, então a maior parte do tempo dele é gasta compilando, não executando.

### O que o ReadyToRun faz

O **ReadyToRun (R2R)** compila o IL para código de máquina **na hora da publicação** e guarda esse código dentro da
mesma DLL, ao lado do IL. Em tempo de execução, o runtime usa o código pré-compilado quando pode e mantém o IL para o
resto (instanciações genéricas que ele não conseguiu prever, código que precisa ser reotimizado: o
[compilador em camadas](../08-concepts/il-jit-and-ahead-of-time.md) ainda pode recompilar métodos quentes). O arquivo
fica maior (IL + código de máquina), a inicialização fica mais rápida.

```xml
<!-- ReadyToRun (-p:EarshotReadyToRun=false turns it off): code compiled ahead of time, so a command starts in
     ~110 ms instead of ~400 ms (measured: "earshot status" 465 -> 114 ms). Trimming rewrites .NET's own
     assemblies and drops the code they ship precompiled; this puts it back, and adds Earshot's, Spectre's...
     The AI providers' SDKs are left out: they are large (+46 MB) and only run when a meeting's details are
     written through an API. The file grows from ~61 MB to ~79 MB. Native AOT is not possible: the tray icon is
     Windows Forms, and the app is WPF, neither of which supports it. -->
<PropertyGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRun>true</PublishReadyToRun>
</PropertyGroup>

<ItemGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRunExclude Include="Anthropic.dll;OpenAI.dll;Google.GenAI.dll;System.ClientModel.dll" />
  <PublishReadyToRunExclude Include="Microsoft.Extensions.AI.Abstractions.dll;Microsoft.Extensions.AI.OpenAI.dll" />
</ItemGroup>
```

Três fatos desse comentário merecem estudo:

1. **Medido, não chutado:** `earshot status` foi de 465 ms para 114 ms (commit `8bab678`, 05/12/2026, "so a command
   starts about four times faster").
2. **Trimming e R2R interagem.** Os assemblies do .NET que a Microsoft distribui *já* são ReadyToRun. O trimming os
   reescreve (remove membros), e um assembly reescrito perde o seu código pré-compilado. Então o build com trimming
   mas sem R2R iniciava mais devagar do que se esperaria; o `PublishReadyToRun` os recompila, e também compila os
   assemblies do próprio Earshot e os do Spectre, que nunca tiveram código pré-compilado.
3. **O que fica de fora, e por quê.** `PublishReadyToRunExclude` deixa os seis assemblies dos SDKs de IA só como IL.
   Eles acrescentariam cerca de 46 MB, e só rodam quando os detalhes de uma reunião são enviados a um provedor de
   API, alguns segundos depois de uma reunião, quando algumas centenas de milissegundos de JIT não importam.

O app (`earshot-app.exe`) **não** é ReadyToRun: o projeto dele não tem essa linha.

### Por dentro: como é uma DLL ReadyToRun

Uma DLL ReadyToRun continua sendo um assembly .NET normal: mesmos metadados, mesmo IL. Ela acrescenta uma seção de
código nativo e uma tabela "método X → código nativo no offset Y", mais *fixups* (lugares que o runtime corrige na
hora do carregamento, porque o código pré-compilado não tem como saber onde os outros assemblies serão carregados).
Se algo não bater (uma versão diferente de uma dependência, um recurso de CPU ausente), o runtime descarta o código
pré-compilado daquele método e faz JIT do IL. É por isso que o R2R é sempre seguro: no pior caso, você volta à
velocidade do JIT. Dá para desligá-lo em tempo de execução com a variável de ambiente `DOTNET_ReadyToRun=0` para
medir a diferença (veja a [página de conceito](../08-concepts/il-jit-and-ahead-of-time.md)).

---

## 5. Por que não Native AOT?

O **Native AOT** vai até o fim: sem IL, sem JIT, sem pasta de runtime: o programa inteiro (e as partes do .NET que
ele usa) compilado em um único executável nativo. Inicialização em dezenas de milissegundos, arquivos menores. Seria
ideal para uma ferramenta de linha de comando. Não é possível aqui, como diz o comentário do projeto:

> Native AOT is not possible: the tray icon is Windows Forms, and the app is WPF, neither of which supports it.

(O Native AOT não é possível: o ícone perto do relógio é Windows Forms e o app é WPF, e nenhum dos dois o suporta.)

O Native AOT exige que o programa inteiro seja trimável, **sem** reflection que o compilador não consiga ver, e tanto
o Windows Forms quanto o WPF reprovam nesse teste. O Earshot também depende de bibliotecas que usam reflection
(binding do Spectre.Console.Cli, JSON baseado em reflection). R2R + trimming parcial é o melhor meio-termo
disponível.

| | Só JIT | ReadyToRun | Native AOT |
|---|---|---|---|
| Quando o IL vira código de máquina | Em tempo de execução | Na publicação (a maior parte) + em tempo de execução (o resto) | Na publicação (tudo) |
| IL ainda no arquivo | Sim | Sim | Não |
| Reflection, WinForms, WPF | Sim | Sim | Não / não / não |
| Inicialização de `earshot status` | ~465 ms | ~114 ms | (não é possível) |

---

## 6. Configurações compartilhadas: `Directory.Build.props`

O MSBuild importa automaticamente um arquivo chamado `Directory.Build.props` encontrado na pasta do projeto ou em
qualquer pasta acima. O do Earshot está na raiz do repositório, então **todos** os projetos (os três em `src/` e os
dois em `tests/`) recebem estas configurações antes de o próprio `.csproj` ser lido.

```xml
<Project>
  <PropertyGroup>
    <!-- v1 is Windows-only: WASAPI capture + registry-based microphone detection. -->
    <TargetFramework>net11.0-windows</TargetFramework>
    <RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <InvariantGlobalization>false</InvariantGlobalization>
    <Deterministic>true</Deterministic>
    <DebugType>embedded</DebugType>
    <Authors>Earshot contributors</Authors>
    <Product>Earshot</Product>
    <Copyright>Copyright (c) Earshot contributors</Copyright>
    <PackageLicenseExpression>MIT-0</PackageLicenseExpression>
    <Version>0.1.0</Version>
    <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
    <!-- Normalizes source paths embedded in binaries (no local folder names in releases). -->
    <ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
    <PathMap Condition="'$(GITHUB_ACTIONS)' != 'true'">$(MSBuildThisFileDirectory)=/_/</PathMap>
  </PropertyGroup>
</Project>
```

| Propriedade | Significado | Por que o Earshot a define |
|---|---|---|
| `TargetFramework=net11.0-windows` | Compilar contra o .NET 11 com as APIs exclusivas do Windows (registro, Windows Forms, WPF) disponíveis | O Earshot só roda no Windows: captura WASAPI e detecção de microfone pelo registro |
| `RuntimeIdentifier=win-x64` (se não for informado) | Compilar para Windows x64 | Single-file, self-contained e R2R precisam de um RID; também faz o `dotnet build` copiar as bibliotecas nativas certas |
| `LangVersion=latest` | A versão mais nova da linguagem C# que o SDK conhece | O código usa recursos recentes (primary constructors, collection expressions `[...]`, o tipo `Lock`) |
| `Nullable=enable` | Tipos de referência anuláveis: o compilador avisa quando um valor possivelmente nulo é usado | Com a próxima linha, um warning de nulo é um erro de build |
| `ImplicitUsings=enable` | Acrescenta `using`s globais para namespaces comuns (`System`, `System.IO`, `System.Linq`, ...) | Menos código repetitivo. WPF e Windows Forms mudam essa lista; veja as seções dos `.csproj` abaixo |
| `TreatWarningsAsErrors=true` | Qualquer warning do compilador faz o build falhar | Warnings nunca ficam se acumulando. [CONTRIBUTING.md](../../../../CONTRIBUTING.md): "Warnings are errors" |
| `InvariantGlobalization=false` | Manter os dados reais de cultura (ICU/NLS) | O Earshot compara texto sem acentos, formata datas e números e fala três idiomas; o modo invariante quebraria isso. Declarado explicitamente para ninguém ligá-lo para ganhar tamanho |
| `Deterministic=true` | Mesmo código-fonte + mesmas entradas → saída idêntica byte a byte | Builds reproduzíveis: dá para conferir que uma release foi compilada a partir do código que ela diz (é o padrão nos SDKs modernos; declarado aqui de propósito) |
| `DebugType=embedded` | Colocar o PDB (símbolos de depuração) **dentro** de cada DLL | Os stack traces no log ([`Log.Exception`](../../../../src/Earshot.Core/Diagnostics/Log.cs)) ganham nomes de arquivo e números de linha, sem arquivos `.pdb` para distribuir ao lado de um exe single-file |
| `Authors`, `Product`, `Copyright` | Gravados no recurso de versão de cada arquivo | O que o Windows mostra em *Propriedades → Detalhes* |
| `PackageLicenseExpression=MIT-0` | Metadado de licença | A licença (MIT No Attribution); o commit `2c62b4c` mudou a licença do projeto |
| `Version=0.1.0` | Versão padrão | Um build local diz `0.1.0`. As releases a sobrescrevem com `-p:Version=<tag>` (veja [CI e release](../05-operations/02-ci-and-release.md)) |
| `IncludeSourceRevisionInInformationalVersion=false` | Não acrescentar `+<git commit>` à versão informativa | `earshot --version` precisa imprimir exatamente `0.1.36`, que o workflow de release compara com a tag. O [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) também corta tudo depois do `+`, como segunda proteção |
| `ContinuousIntegrationBuild=true` no GitHub Actions | Diz ao compilador que este é um build oficial: os caminhos de código-fonte nos PDBs são normalizados | Nada de caminhos `D:\a\earshot\...` da máquina de build na release |
| `PathMap=<repo>=/_/` nos outros casos | Substitui a pasta do repositório por `/_/` nos caminhos que o compilador embute | Um build local também não vaza `C:\Users\<seu nome>\...` para os binários ou stack traces. O comentário: "no local folder names in releases" |

> 💡 **Analogia.** O `Directory.Build.props` é o regulamento da casa afixado na entrada: todo cômodo (projeto) o
> segue, e um cômodo pode acrescentar as próprias regras na porta (o `.csproj`).

---

## 7. A linha de comando: `Earshot.Cli.csproj`, linha por linha

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <RootNamespace>Earshot.Cli</RootNamespace>
    <AssemblyName>earshot</AssemblyName>
    <ApplicationIcon>favicon.ico</ApplicationIcon>
    <!-- Tray icon (NotifyIcon). Global WinForms usings are removed to avoid clashes with Spectre types. -->
    <UseWindowsForms>true</UseWindowsForms>
    <!-- Build with -p:EarshotCuda=true to bundle the CUDA runtime (requires the CUDA Toolkit on the machine). -->
    <EarshotCuda Condition="'$(EarshotCuda)' == ''">false</EarshotCuda>
  </PropertyGroup>
```

- `OutputType=Exe`: um programa de **console**. Mesmo assim ele não mostra janela de console no modo em segundo
  plano, porque o gravador em segundo plano é iniciado oculto (veja
  [CLI: segundo plano e ícone perto do relógio](../03-modules/cli-background-and-tray.md)).
- `AssemblyName=earshot`: o arquivo é `earshot.exe` (o projeto é `Earshot.Cli`). A autoatualização depende desse
  nome: o [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) só se autoatualiza num processo
  cujo nome de arquivo é `earshot`.
- `ApplicationIcon`: o ícone no Explorador e na barra de tarefas; o código do ícone perto do relógio também o extrai
  do exe em execução.
- `UseWindowsForms=true`: referencia o Windows Forms, para o ícone perto do relógio (`NotifyIcon`) e o message loop
  do atalho de captura de tela. Também acrescenta usings globais para `System.Windows.Forms` e `System.Drawing`,
  removidos mais abaixo.
- `EarshotCuda`: uma propriedade customizada, `false` a não ser que você passe `-p:EarshotCuda=true`. É usada abaixo
  para acrescentar o pacote do runtime CUDA. As releases normais **não** empacotam o CUDA: `earshot gpu install` o
  baixa sob demanda (o README: "usually unnecessary", normalmente desnecessário).

```xml
  <PropertyGroup>
    <PublishSingleFile>true</PublishSingleFile>
    <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
    <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
    <NoWarn>$(NoWarn);NETSDK1244</NoWarn>
  </PropertyGroup>
```

Explicado na [seção 2](#2-bundles-single-file). Note que `PublishSingleFile` só importa para o `dotnet publish`;
`dotnet build` e `dotnet run` produzem uma pasta normal com `earshot.exe` + `earshot.dll`.

Os blocos de trimming e ReadyToRun são explicados nas seções [3](#3-trimming-removendo-código-que-ninguém-chama) e
[4](#4-readytorun-pré-compilando-para-iniciar-mais-rápido).

### O target customizado que descarta nativas de outras plataformas

```xml
<!-- The Whisper.net runtime packages ship native libraries for every platform as content files
     (Vulkan for Linux alone is ~59 MB). Only win-x64 runs here: keep the others out of the release. -->
<Target Name="EarshotDropForeignNatives" AfterTargets="ComputeResolvedFilesToPublishList">
  <ItemGroup>
    <_EarshotForeignNative Include="@(ResolvedFileToPublish)"
                           Condition="$([System.String]::Copy('%(ResolvedFileToPublish.RelativePath)').Replace('\', '/').StartsWith('runtimes/')) And !$([System.String]::Copy('%(ResolvedFileToPublish.RelativePath)').Replace('\', '/').Contains('/win-x64/'))" />
    <ResolvedFileToPublish Remove="@(_EarshotForeignNative)" />
  </ItemGroup>
</Target>
```

Como as nativas do Whisper.net são *conteúdo*, a filtragem normal por RID do SDK não se aplica a elas: uma publicação
win-x64 incluiria também os builds de Linux, macOS, x86 e ARM64. Este target corrige isso.

Como funciona, passo a passo:

1. **Quando.** `AfterTargets="ComputeResolvedFilesToPublishList"`: o SDK acabou de calcular a lista de itens
   `ResolvedFileToPublish`, um item por arquivo que será publicado (e, aqui, empacotado). Cada item tem o metadado
   `RelativePath`, o caminho dele dentro da saída (por exemplo `runtimes/vulkan/linux-x64/libwhisper.so`, uma entrada
   real do pacote Vulkan).
2. **Selecionar.** `_EarshotForeignNative` pega todo item cujo `RelativePath`, com `\` trocado por `/`:
   - começa com `runtimes/`, **e**
   - **não** contém `/win-x64/`.

   `%(ResolvedFileToPublish.RelativePath)` é o **batching** do MSBuild: a condição é avaliada uma vez por item.
   `$([System.String]::Copy(...))` é uma *property function* do MSBuild (um jeito de chamar métodos de string do .NET
   dentro de uma condição; o `Copy` só transforma o valor do metadado num objeto string para que `.Replace`,
   `.StartsWith` e `.Contains` possam ser encadeados).
3. **Remover.** `ResolvedFileToPublish Remove=...` os tira da lista, então eles não são nem copiados nem empacotados.

Efeito: o commit `eefaf67` (02/12/2026) registra 103.6 MB → 83.7 MB para o executável, na época ainda sem trimming
("Publishing no longer bundles the Whisper natives for Linux, x86 and ARM64 (the Linux Vulkan library alone was
59 MB)").

> ⚠️ **Atenção.** A regra é genérica: *qualquer* pacote que coloque arquivos em
> `runtimes/<algo-que-não-seja-win-x64>/` os perde. É o que você quer para este app, mas se um pacote futuro precisar,
> digamos, de `runtimes/win/lib/...` (sem `x64` no caminho), o target também o removeria. Se uma publicação de
> repente ficar sem uma DLL, confira este target primeiro.

### O resto do arquivo

```xml
  <ItemGroup>
    <ProjectReference Include="..\Earshot.Core\Earshot.Core.csproj" />
  </ItemGroup>

  <ItemGroup>
    <!-- Agent skill (SKILL.md) that turns transcripts into project tasks; "earshot skill install" writes it out. -->
    <EmbeddedResource Include="..\..\skills\analyze-meeting\SKILL.md" LogicalName="Earshot.Skills.analyze-meeting.SKILL.md" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="Earshot.Tests" />
    <Using Remove="System.Windows.Forms" />
    <Using Remove="System.Drawing" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Spectre.Console" />
    <PackageReference Include="Spectre.Console.Cli" />
    <PackageReference Include="Whisper.net.Runtime" />
    <PackageReference Include="Whisper.net.Runtime.Vulkan" />
    <PackageReference Include="Whisper.net.Runtime.Cuda" Condition="'$(EarshotCuda)' == 'true'" />
  </ItemGroup>
```

- **`EmbeddedResource` com `LogicalName`:** o arquivo da skill para agentes, de `skills/analyze-meeting/SKILL.md`, é
  compilado *dentro* do `earshot.dll` com um nome de recurso fixo. `earshot skill install` o lê de volta com
  `GetManifestResourceStream("Earshot.Skills.analyze-meeting.SKILL.md")` e o grava nas pastas dos agentes
  ([Skill para agentes](../03-modules/agent-skill.md)). Um teste confere que a cópia do repositório e a cópia
  embutida são idênticas (`SkillInstallTests.Repository_copy_matches_the_embedded_skill`).
- **`InternalsVisibleTo Include="Earshot.Tests"`:** um item do MSBuild que gera
  `[assembly: InternalsVisibleTo("Earshot.Tests")]`, para os testes poderem chamar membros `internal`.
- **`Using Remove`:** o `UseWindowsForms` acrescenta usings globais para `System.Windows.Forms` e `System.Drawing`.
  Os dois têm tipos cujos nomes colidem com os do Spectre.Console (`Color`, `Table`, `Panel`...). Removê-los
  significa que um arquivo que precisa de Windows Forms diz isso com o seu próprio `using`.
- **Pacotes sem versão:** as versões vêm do `Directory.Packages.props` (próxima seção).
- **Os runtimes do Whisper são referenciados aqui, não no Core.** O Core referencia só o `Whisper.net` (gerenciado).
  Os backends nativos são uma escolha da *aplicação*: só o `earshot.exe` transcreve, então só ele carrega o
  `Whisper.net.Runtime` (CPU) e o `Whisper.net.Runtime.Vulkan` (qualquer GPU). O app, que nunca transcreve, fica
  livre deles. O CUDA depende de `EarshotCuda`.

---

## 8. O app: `Earshot.App.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <!-- The Earshot app: a window over the recorder that earshot.exe runs in the background, for people who
       prefer not to use a terminal. It never records by itself, so it can never record a meeting twice. -->
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <UseWPF>true</UseWPF>
    <RootNamespace>Earshot.App</RootNamespace>
    <AssemblyName>earshot-app</AssemblyName>
    <ApplicationIcon>..\Earshot.Cli\favicon.ico</ApplicationIcon>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>
  <!-- (single-file group, see section 2) -->
  <ItemGroup>
    <ProjectReference Include="..\Earshot.Core\Earshot.Core.csproj" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="MahApps.Metro" />
    <PackageReference Include="MahApps.Metro.IconPacks.Material" />
    <PackageReference Include="CommunityToolkit.Mvvm" />
  </ItemGroup>
  <ItemGroup>
    <Resource Include="..\..\assets\favicon.png" Link="Assets\logo.png" />
  </ItemGroup>
  <ItemGroup>
    <InternalsVisibleTo Include="Earshot.App.Tests" />
    <Using Include="System.IO" />
    <Using Include="System.Net.Http" />
  </ItemGroup>
</Project>
```

| Linha | Significado |
|---|---|
| `OutputType=WinExe` | Um programa com interface gráfica: o Windows não abre uma janela de console para ele |
| `UseWPF=true` | Referencia o WPF e compila o XAML ([WPF e MVVM](08-wpf-and-mvvm.md)) |
| `AssemblyName=earshot-app` | O arquivo é `earshot-app.exe`; [`Executables`](../../../../src/Earshot.Core/Platform/Executables.cs) o encontra ao lado do `earshot.exe` por esse nome |
| `ApplicationIcon` | Reaproveita o arquivo de ícone da CLI |
| `ApplicationManifest=app.manifest` | Um manifesto do Windows: `asInvoker` (nunca pede direitos de administrador), compatibilidade com Windows 10+ e **per-monitor DPI awareness v2** (texto nítido em telas de alto DPI e ao mover a janela entre monitores) |
| `Resource Include=... Link="Assets\logo.png"` | Embute o PNG como **recurso do WPF**, endereçável como `pack://application:,,,/Assets/logo.png`. O `Link` dá a ele um caminho dentro do projeto sem copiar o arquivo |
| `Using Include="System.IO"` / `System.Net.Http` | O SDK do WPF **remove** esses dois dos usings implícitos (os nomes colidem com tipos do WPF, ex.: `System.IO.Path` vs `System.Windows.Shapes.Path`); o app os acrescenta de volta |

Sem trimming (WPF), sem ReadyToRun, sem o target de nativas de outras plataformas (o app não tem pacotes de runtime
do Whisper; as nativas que ele carrega, como as do sherpa-onnx, vêm como runtime assets normais, específicos por RID).

---

## 9. A biblioteca e os testes

O [`Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) é o arquivo mais curto: um `OutputType`
padrão (biblioteca), os pacotes que ele usa (`Whisper.net`, `NAudio.Core`, `NAudio.Wasapi`, `org.k2fsa.sherpa.onnx`,
os SDKs de IA) e `InternalsVisibleTo Earshot.Tests`. Ele não tem referências de UI, por regra: "Keep `Earshot.Core`
free of UI code" ([CONTRIBUTING.md](../../../../CONTRIBUTING.md)).

Os projetos de teste são explicados em [Testes](../04-tests/01-tests.md). Dois detalhes de build importam aqui:

- O `Earshot.Tests` referencia o `Earshot.Cli` (um projeto `Exe`). Compilar os testes, portanto, copia o
  `earshot.exe` para junto deles, e é assim que o `CliRunner` consegue rodar a linha de comando **real** nos testes.
- O `Earshot.App.Tests` compila o `TempDirectory.cs` do outro projeto de teste com
  `<Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />`: um arquivo
  compartilhado por dois projetos sem um terceiro projeto de "utilitários de teste".

---

## 10. Gerenciamento central de pacotes: `Directory.Packages.props`

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Spectre.Console" Version="0.57.2" />
    <PackageVersion Include="Whisper.net" Version="1.9.1" />
    <!-- ... every package, with its version ... -->
  </ItemGroup>
</Project>
```

Com o **gerenciamento central de pacotes** (CPM, *central package management*), um projeto diz *qual* pacote usa
(`<PackageReference Include="Whisper.net" />`, sem versão) e este único arquivo diz *qual versão*. Vantagens:

- Os três projetos e os dois projetos de teste nunca podem usar duas versões diferentes do mesmo pacote.
- Atualizar é uma mudança de uma linha, revisada num só lugar.
- Os testes podem ler as versões: `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`
  abre o `Directory.Packages.props` com uma expressão regular e confere que o runtime CUDA que o
  `earshot gpu install` baixa é o build para a **mesma** versão do Whisper.net (`1.9.1`). Uma diferença carregaria
  uma biblioteca nativa compilada para outra versão do wrapper.

Os pacotes, agrupados como no arquivo:

| Grupo | Pacotes | Usados por |
|---|---|---|
| Console | `Spectre.Console`, `Spectre.Console.Cli`, `Spectre.Console.Testing` | Cli; Testing no Earshot.Tests |
| Fala | `Whisper.net`, `Whisper.net.Runtime`, `.Vulkan`, `.Cuda` | Core (gerenciado), Cli (nativas) |
| Áudio | `NAudio.Wasapi`, `NAudio.Core` | Core |
| Diarização | `org.k2fsa.sherpa.onnx` | Core |
| Provedores de IA | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` | Core |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` | App |
| Testes | `coverlet.collector`, `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` | Os dois projetos de teste |

---

## 11. O arquivo de solução: `Earshot.slnx`

`.slnx` é o formato de solução em XML (o sucessor do antigo formato texto `.sln`). Ele lista os projetos nas pastas
de solução `/src/` e `/tests/`, e uma pasta `/Solution Items/` com `Directory.Build.props`,
`Directory.Packages.props`, `.editorconfig` e `.gitignore` para que apareçam no Visual Studio. Todo comando da CI o
usa como alvo: `dotnet restore Earshot.slnx`, `dotnet build Earshot.slnx`, `dotnet test Earshot.slnx`. Os testes
também o usam como ponto de referência: sobem a partir da pasta de saída até encontrar o `Earshot.slnx`, para
localizar a raiz do repositório (para `config.example.json`, `Directory.Packages.props`, os arquivos XAML...).

---

## 12. As três chaves de build

| Chave | Padrão | Efeito | Quando usar |
|---|---|---|---|
| `-p:EarshotTrim=false` | trimming ligado | Publica sem trimming (~84 MB antes do R2R e dos SDKs de IA, segundo o comentário do projeto) | Algo funciona no `dotnet run` mas não no exe publicado: se o build sem trimming funciona, o trimming removeu alguma coisa |
| `-p:EarshotReadyToRun=false` | R2R ligado | Sem código pré-compilado: menor (~61 MB segundo o comentário), inicialização mais lenta | Comparar a inicialização, ou descartar o R2R ao depurar |
| `-p:EarshotCuda=true` | desligado | Acrescenta o `Whisper.net.Runtime.Cuda` ao bundle | Uma máquina sem internet que precisa rodar em CUDA. Exige o CUDA Toolkit na máquina de destino; normalmente o `earshot gpu install` é o caminho melhor |

As três são propriedades comuns do MSBuild. `-p:Name=value` na linha de comando define uma *propriedade global*, que
ganha do valor do próprio projeto; as condições `!= 'false'` / `== 'true'` a leem.

---

## Por dentro: o que acontece na primeira vez que o `earshot.exe` inicia

```mermaid
sequenceDiagram
    participant U as Usuário
    participant H as apphost (earshot.exe)
    participant D as %TEMP%\.net\earshot\<id>
    participant R as runtime do .NET
    participant W as loader do Whisper.net
    U->>H: dois cliques / "earshot status"
    H->>D: a pasta de extração deste bundle existe?
    alt primeira execução desta versão
        H->>D: descomprime e grava cada arquivo empacotado
    end
    H->>R: inicia o runtime a partir dos arquivos extraídos
    R->>R: carrega earshot.dll (código ReadyToRun, IL para o resto)
    Note over R: Program.Main roda
    R->>W: primeira transcrição: carrega whisper.dll
    W->>D: sonda runtimes/cuda/win-x64, runtimes/vulkan/win-x64, runtimes/win-x64
```

Consequências que você pode observar:

- A primeiríssima execução de uma versão nova é mais lenta (extração). As seguintes são rápidas.
- Uma atualização substitui o `earshot.exe`; o novo bundle tem uma nova identidade, então é extraído numa pasta nova.
  As pastas de extração antigas não são removidas pelo Earshot.
- Se a pasta temporária for limpa enquanto o Earshot não está rodando, a próxima inicialização simplesmente extrai de
  novo.

---

## E se...?

| Situação | O que acontece |
|---|---|
| Você publica sem `--self-contained` | Você está fora do que o repositório faz (todo comando documentado e da CI o passa). Trimming e compressão single-file só são suportados para apps self-contained, então espere que o SDK recuse ou produza algo que a release nunca distribui. Passe-o sempre |
| Um pacote novo usa reflection e é trimável | Os testes passam, o exe publicado falha em tempo de execução. Enraíze-o com `TrimmerRootAssembly`, ou teste com `-p:EarshotTrim=false` para confirmar |
| Você acrescenta um pacote com nativas em `runtimes/<os-arch>/` | Só as de `win-x64` são publicadas (pela seleção de RID ou pelo `EarshotDropForeignNatives`) |
| Um runtime (CUDA, Vulkan) não carrega na máquina de um usuário | O Whisper.net tenta o próximo em `Model.Runtimes`; a CPU é sempre acrescentada por último pelo `WhisperTranscriber.ConfigureRuntime`. `EARSHOT_LOG_LEVEL=Debug` registra no log por que um foi pulado |
| Aparece um warning do compilador | O build falha (`TreatWarningsAsErrors`). Corrija; não o suprima sem um comentário |
| Você compila localmente e olha um stack trace | Os caminhos mostram `/_/src/...` em vez da sua pasta (`PathMap`) |

---

## Autoavaliação

1. Por que o `earshot.exe` precisa de `IncludeAllContentForSelfExtract`, e não só de `IncludeNativeLibrariesForSelfExtract`?
   <details><summary>Resposta</summary>As bibliotecas nativas do Whisper.net vêm como arquivos de conteúdo em <code>runtimes/</code>, e o loader dele sonda essas pastas no disco. "Só as nativas" deixaria o conteúdo dentro do bundle, então tudo é extraído.</details>
2. Do que o `TrimMode=partial` faz trimming, e o que ele mantém?
   <details><summary>Resposta</summary>Ele só faz trimming dos assemblies marcados como trimáveis (basicamente os do próprio .NET). Earshot, Spectre, NAudio, Whisper.net e sherpa-onnx ficam inteiros. O Windows Forms e os SDKs de IA são mantidos inteiros pelo <code>TrimmerRootAssembly</code>.</details>
3. Por que os SDKs de IA são ao mesmo tempo enraizados para o trimming *e* excluídos do ReadyToRun?
   <details><summary>Resposta</summary>Enraizados porque serializam os pedidos por reflection (o trimming poderia quebrá-los). Excluídos do R2R porque pré-compilá-los acrescentaria cerca de 46 MB para um código que só roda segundos depois de uma reunião, quando o tempo de JIT não importa.</details>
4. Por que o trimming deixou o ReadyToRun mais valioso?
   <details><summary>Resposta</summary>O trimming reescreve os assemblies do próprio .NET, e os reescritos perdem o código pré-compilado que a Microsoft distribui; o R2R o coloca de volta (e acrescenta o do próprio Earshot).</details>
5. O que quebraria se `IncludeSourceRevisionInInformationalVersion` fosse removido?
   <details><summary>Resposta</summary>A versão informativa passaria a ser <code>0.1.36+&lt;commit&gt;</code>. O <code>AppInfo</code> corta no <code>+</code>, então o <code>--version</code> ainda imprimiria <code>0.1.36</code>; a propriedade é a primeira proteção, o <code>AppInfo</code> a segunda. O workflow de release compara o <code>--version</code> com a tag.</details>
6. Por que o Native AOT não é uma opção?
   <details><summary>Resposta</summary>Ele exige código totalmente trimável, sem reflection invisível; o ícone perto do relógio usa Windows Forms e o app usa WPF, e nenhum dos dois o suporta.</details>
7. O que o `EarshotDropForeignNatives` remove, e quando ele roda?
   <details><summary>Resposta</summary>Todo arquivo a publicar cujo caminho relativo começa com <code>runtimes/</code> e não contém <code>/win-x64/</code>. Ele roda logo depois de <code>ComputeResolvedFilesToPublishList</code>.</details>

📚 Para ir mais fundo:
[Implantação single-file](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview) ·
[Opções de trimming](https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options) ·
[ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run) ·
[Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) ·
[Gerenciamento central de pacotes](https://learn.microsoft.com/nuget/consume-packages/central-package-management) ·
[Personalize o seu build (Directory.Build.props)](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory) ·
[Property functions do MSBuild](https://learn.microsoft.com/visualstudio/msbuild/property-functions)

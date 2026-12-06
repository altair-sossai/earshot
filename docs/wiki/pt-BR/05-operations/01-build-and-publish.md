# Build e publicação

[← Testes](../04-tests/01-tests.md) · [Início](../README.md) · Próximo: [CI e release →](02-ci-and-release.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Do zero:** [Publicação no .NET](../02-fundamentals/06-dotnet-publishing.md) explica *por que* os arquivos
> de build são escritos do jeito que são (self-contained, arquivo único, trimming, ReadyToRun). Esta página é a
> parte prática: os comandos, o que cada um produz e como rodar o Earshot a partir do código-fonte sem atrapalhar
> uma cópia instalada.

| Peça | Papel |
|---|---|
| [`Earshot.slnx`](../../../../Earshot.slnx) | A solution que todo comando usa como alvo |
| [`Directory.Build.props`](../../../../Directory.Build.props), [`Directory.Packages.props`](../../../../Directory.Packages.props) | Configurações de build compartilhadas e versões dos pacotes |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj), [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | Os dois executáveis |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Gera o `earshot-setup.exe` a partir dos dois arquivos publicados ([Instalador](03-installer.md)) |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md), seção "Compilando" do README | A versão curta oficial desta página |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Onde ficam os dados, e como o `EARSHOT_HOME` muda todos eles de lugar |

---

## Do que você precisa

- **Windows 10 ou 11, x64.** O código usa WASAPI, o registro, Windows Forms e WPF; o target framework é
  `net11.0-windows` e o runtime identifier é `win-x64`.
- **O SDK do .NET 11.** Nada além disso: nenhum workload do Visual Studio é necessário (WPF e Windows Forms vêm com
  os Windows SDK packs que o SDK do .NET baixa no restore).
- Só para o instalador: **NSIS 3** (`makensis`). O `build.ps1` o instala com o Chocolatey se não o encontrar.
- Não é necessário: uma GPU, o CUDA Toolkit (a não ser que você faça o build com `-p:EarshotCuda=true`), um
  microfone (para os testes).

Não existe `global.json`: é usado o SDK mais novo instalado que consiga compilar `net11.0-windows`.

---

## Build e testes

```powershell
git clone https://github.com/altair-sossai/earshot.git
cd earshot
dotnet build            # Debug build of the solution (the folder has one .slnx)
dotnet test             # both test projects (see Tests)
```

`dotnet build` na raiz do repositório encontra o `Earshot.slnx` e compila os cinco projetos. Como o
`Directory.Build.props` define `RuntimeIdentifier=win-x64`, as saídas vão para pastas por RID:

```
src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/
├── earshot.exe                 ← apphost: um pequeno inicializador nativo
├── earshot.dll                 ← o programa (IL)
├── earshot.runtimeconfig.json  ← qual runtime do .NET usar (framework-dependent)
├── Earshot.Core.dll, Spectre.Console.dll, NAudio.*.dll, Whisper.net.dll, ...
├── onnxruntime.dll, sherpa-onnx-c-api.dll   ← nativos da diarização (assets de runtime normais, específicos do RID, achatados)
└── runtimes/
    ├── win-x64/whisper.dll, ggml-*.dll          ← backend de CPU do Whisper
    ├── vulkan/win-x64/...                       ← backend Vulkan do Whisper
    └── win-x86/..., win-arm64/..., vulkan/linux-x64/...   ← outras plataformas: o build as mantém, o publish as descarta
```

Este é um layout **framework-dependent**: ele roda no runtime do .NET 11 que veio com o seu SDK. É o que o
`dotnet run` usa.

Warnings são erros (`TreatWarningsAsErrors`): um novo warning de nullable ou de analisador faz o build falhar.
Corrija em vez de suprimir.

---

## Rodando a partir do código-fonte sem mexer no Earshot instalado

Se o Earshot está instalado e gravando na mesma máquina, uma cópia de desenvolvimento iniciada sem cuidado
compartilharia a configuração dele, a pasta de gravações, o lock (`Local\Earshot.Run`) e o `earshot stop`. Dê à
cópia de desenvolvimento **uma home própria**:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.Cli -- status
dotnet run --project src/Earshot.Cli -- run --foreground
```

O `--` separa as opções do próprio `dotnet run` dos argumentos do Earshot.

O que o `EARSHOT_HOME` muda (a partir do [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)):

| Item | Sem `EARSHOT_HOME` | Com `EARSHOT_HOME=X` |
|---|---|---|
| Configuração (`ConfigDir`) | `%APPDATA%\Earshot\config.json` | `X\config.json` |
| Modelos, logs, gravações, status, vozes (`LocalDir`) | `%LOCALAPPDATA%\Earshot\...` | `X\...` |
| Pasta padrão das transcrições | `Documents\Earshot\Transcripts` | `X\transcripts` |
| Objetos do kernel (lock e eventos de stop, pause, retry, skip) | `Local\Earshot.Run`, ... | `Local\Earshot.Run.<8 bytes do SHA-256 de X>` |
| Entradas do cofre de chaves de API | `Earshot/<provider>` | `Earshot.<hash>/<provider>` |
| Valor do registro de iniciar com o Windows | `Earshot` | `Earshot.<hash>` (commit `ffd3ac5`) |

```csharp
internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

A pasta é normalizada (caminho completo, sem separador no final, em maiúsculas) antes do hash, então
`C:\dev\home` e `c:\DEV\home\` geram os mesmos nomes: a mesma cópia de desenvolvimento sempre encontra o seu próprio
lock.

> ⚠️ **Atenção.** O `EARSHOT_HOME` precisa estar definido no **mesmo terminal** antes de cada `dotnet run`. Um
> terminal novo sem ele conversa com o Earshot instalado. O `EARSHOT_CONFIG` (um `config.json` específico) **não**
> separa os locks; use o `EARSHOT_HOME` para isolar.

> 🧪 **Experimente.** Com a variável definida, rode `dotnet run --project src/Earshot.Cli -- status`. O painel
> mostra `Config (defaults, not saved yet)` e `Transcripts ...\earshot-dev\transcripts`: a prova de que ele não
> está lendo a sua configuração real.

Um build a partir do código-fonte **não consegue se autoatualizar**: o
[`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) só atualiza um processo cujo arquivo é
`earshot.exe` *sem* um `earshot.dll` ao lado (um build de arquivo único).
`UpdateServiceTests.Running_from_source_cannot_self_update` confere isso.

Para testar o app a partir do código-fonte, rode-o **depois** de compilar a CLI, para que ele encontre o
`earshot.exe`:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.App
```

O app procura o `earshot.exe` ao lado do seu próprio arquivo
([`Executables.FindCli`](../../../../src/Earshot.Core/Platform/Executables.cs)). Num build a partir do código-fonte
os dois ficam em pastas `bin` diferentes, então aponte o app para a CLI com a variável feita para isso, a
`EARSHOT_CLI` ("Muda onde o app procura o earshot.exe (builds de desenvolvimento, testes)"):

```powershell
dotnet build
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
$env:EARSHOT_CLI  = "$PWD\src\Earshot.Cli\bin\Debug\net11.0-windows\win-x64\earshot.exe"
dotnet run --project src/Earshot.App
```

Ou publique os dois numa mesma pasta (abaixo) e rode a partir dela.

---

## Publicando os dois executáveis

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish       # single earshot.exe
dotnet publish src/Earshot.App -c Release -r win-x64 --self-contained -o publish-app   # earshot-app.exe
```

| Opção | Significado |
|---|---|
| `-c Release` | Build otimizado; os grupos de trimming e ReadyToRun se aplicam ao publish |
| `-r win-x64` | Runtime identifier (já é o padrão vindo do `Directory.Build.props`; escrito para deixar claro) |
| `--self-contained` | Inclui o runtime do .NET. Obrigatório: o trimming e a compressão de arquivo único precisam dele, e a autoatualização só funciona num build de arquivo único |
| `-o publish` | Pasta de saída |
| `-p:Version=1.2.3` | Opcional: a versão gravada nos arquivos (as releases passam a tag) |

O que você obtém:

| Arquivo | Conteúdo | Tamanho |
|---|---|---|
| `publish/earshot.exe` | Self-contained, arquivo único, comprimido, só os nativos de win-x64, trimming parcial, ReadyToRun (exceto os SDKs de IA) | "cerca de 80 MB no total" (README); o comentário do projeto diz ~79 MB |
| `publish-app/earshot-app.exe` | Self-contained, arquivo único, comprimido, WPF; sem trimming, sem ReadyToRun | Não registrado no repositório |

O histórico de tamanho do `earshot.exe`, segundo os comentários do projeto e as mensagens de commit:

```mermaid
flowchart LR
    A["103.6 MB<br/>nativos de todas as plataformas"] -->|"remove os nativos de fora<br/>(eefaf67)"| B["83.7 MB"]
    B -->|"trimming parcial<br/>(5170d16)"| C["~56 MB"]
    C -->|"+ SDKs dos provedores de IA<br/>(2d3a5f9)"| D["~61 MB"]
    D -->|"+ ReadyToRun<br/>(8bab678)"| E["~79 MB"]
```

As chaves de build (detalhes em [Publicação no .NET](../02-fundamentals/06-dotnet-publishing.md#12-as-três-chaves-de-build)):

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotTrim=false        # untrimmed
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotReadyToRun=false  # no AOT code
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotCuda=true         # bundle CUDA
```

### Coloque os dois lado a lado

O app comanda a linha de comando: ele encontra o `earshot.exe` **na sua própria pasta**. Para um par que funcione:

```powershell
Copy-Item publish-app/earshot-app.exe publish/
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
./publish/earshot-app.exe
```

> ⚠️ **Atenção.** Um `earshot.exe` publicado **consegue** se autoatualizar (ele é de arquivo único). Se você o rodar
> com `Updates.AutoInstall` ligado (o padrão) e existir uma release mais nova, ele pode se substituir pela release
> oficial. Para experimentos, rode-o com `EARSHOT_HOME` e execute antes
> `./publish/earshot.exe config set Updates.AutoCheck false`.

### Conferindo o que você gerou

```powershell
./publish/earshot.exe --version                       # the version (0.1.0 unless you passed -p:Version)
(Get-Item publish/earshot-app.exe).VersionInfo.ProductVersion
./publish/earshot.exe models list                     # the CI smoke test: starts, reads config, prints a table
Measure-Command { ./publish/earshot.exe --version }   # startup time (ReadyToRun on vs off)
```

São as mesmas checagens que a [CI](02-ci-and-release.md) roda a cada push.

---

## Gerando o instalador

```powershell
./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version 0.1.0 -Out publish/earshot-setup.exe
```

| Parâmetro | Obrigatório | Significado |
|---|---|---|
| `-Exe` | sim | O `earshot.exe` publicado |
| `-AppExe` | não | O `earshot-app.exe` publicado. Sem ele, o instalador instala só a CLI e os atalhos a abrem |
| `-Version` | sim | A versão mostrada pelo instalador e gravada em *Aplicativos instalados* |
| `-Out` | sim | Onde gravar o `earshot-setup.exe` |
| `-Test` | não | Depois do build, instala silenciosamente numa pasta temporária, confere, desinstala. **Mexe no PATH do seu usuário, no menu Iniciar e no registro de desinstalação** (e os restaura). A CI sempre faz isso |

O script imprime `Built <path> (<n> MB)`. A explicação linha por linha está em [Instalador](03-installer.md).

> ⚠️ **Atenção.** Não use `-Test` numa máquina onde o Earshot está instalado pelo instalador: o script detecta a
> chave `HKCU\...\Uninstall\Earshot` e pula o teste com um aviso, mas o mais seguro é testar o instalador num
> usuário limpo ou numa VM.

---

## E se...?

| Situação | Causa / solução |
|---|---|
| `error NETSDK...` sobre self-contained ou arquivo único | Você esqueceu o `--self-contained` |
| O exe publicado trava, mas o `dotnet run` funciona | Trimming ou arquivo único. Tente `-p:EarshotTrim=false`; se funcionar, faça o root do assembly que falta. Veja o log em `%LOCALAPPDATA%\Earshot\logs` (ou `EARSHOT_HOME\logs`) |
| `earshot --version` imprime `0.1.0` | Esperado em builds locais; as releases passam `-p:Version` |
| Uma execução de desenvolvimento parou o seu Earshot instalado | O `EARSHOT_HOME` não estava definido naquele terminal; o `earshot stop` então mirou o gravador de verdade |
| O `dotnet build` falha por causa de um warning | `TreatWarningsAsErrors`; corrija o warning |
| O app diz que não encontra o gravador | O `earshot.exe` não está na mesma pasta que o `earshot-app.exe`, e a `EARSHOT_CLI` não está definida |
| O `build.ps1` não encontra o `makensis` | Ele tenta o `PATH`, depois `Program Files (x86)\NSIS` e `Program Files\NSIS`, depois instala o NSIS com `choco` (precisa do Chocolatey) |

---

## Autoavaliação

1. Por que o `--self-contained` é obrigatório nos comandos de publish do Earshot?
   <details><summary>Resposta</summary>Os usuários não têm o .NET 11; o trimming e a compressão de arquivo único exigem um publish self-contained; e a autoatualização só funciona no build de arquivo único.</details>
2. Quais três coisas o `EARSHOT_HOME` separa além das pastas?
   <details><summary>Resposta</summary>Os nomes dos objetos do kernel (lock e eventos de controle), o prefixo no Gerenciador de Credenciais para as chaves de API e o nome do valor do registro de iniciar com o Windows.</details>
3. Por que um build rodado com `dotnet run` nunca consegue se substituir por uma release?
   <details><summary>Resposta</summary>O <code>UpdateService</code> só se autoatualiza quando o arquivo do processo é <code>earshot.exe</code> e não há um <code>earshot.dll</code> ao lado; um build a partir do código-fonte tem o <code>earshot.dll</code>.</details>
4. Como o app encontra o gravador, e o que isso significa para testar um par publicado?
   <details><summary>Resposta</summary>Ele procura o <code>earshot.exe</code> ao lado do seu próprio arquivo, a não ser que a <code>EARSHOT_CLI</code> indique um; coloque os dois executáveis na mesma pasta (ou defina a variável em desenvolvimento).</details>
5. Por onde o tamanho do `earshot.exe` passou de 103.6 MB para cerca de 79 MB?
   <details><summary>Resposta</summary>Remover os nativos de outras plataformas (para 83.7 MB), trimming parcial (~56 MB), depois adicionar os SDKs de IA (~61 MB) e o código ReadyToRun (~79 MB).</details>

📚 Para ir mais fundo:
[`dotnet publish`](https://learn.microsoft.com/dotnet/core/tools/dotnet-publish) ·
[`dotnet run`](https://learn.microsoft.com/dotnet/core/tools/dotnet-run) ·
[NSIS](https://nsis.sourceforge.io/Docs/)

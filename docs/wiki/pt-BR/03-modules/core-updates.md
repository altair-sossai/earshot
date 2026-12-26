# Atualizações

[← Retenção](core-retention.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Auxiliares compartilhados →](core-shared.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Pasta: [`src/Earshot.Core/Updates/`](../../../../src/Earshot.Core/Updates/)

```
Updates/
└── UpdateService.cs   ← UpdateInfo, InstallResult, UpdateService, GitHubRelease, GitHubAsset:
                         pergunta ao GitHub, escolhe uma release mais nova, baixa + SHA-256, troca o exe, reinicia, limpa

src/Earshot.Core/
└── HashedDownload.cs  ← o loop de download compartilhado: 1 MB por vez, SHA-256 durante a transferência, limite de tamanho
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Onde | Papel |
|---|---|---|
| `UpdateCommand` | [`src/Earshot.Cli/Commands/UpdateCommand.cs`](../../../../src/Earshot.Cli/Commands/UpdateCommand.cs) | `earshot update [--check]`: verifica, baixa com barra de progresso, instala na hora |
| `RunCommand.UpdateLoopAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Atualizações automáticas no gravador: verifica a cada N horas, instala só quando ocioso |
| `RestartRequest` | [`src/Earshot.Cli/Infrastructure/RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | "Instale este arquivo e reinicie depois do encerramento", definido pelo loop, lido pelo `Program.cs` |
| `AfterUpdate` | [`src/Earshot.Cli/Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs) | Remove `--after-update <pid>` dos argumentos do novo processo |
| `Program.cs` (início e fim) | [`src/Earshot.Cli/Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Limpa ao iniciar; instala e reinicia no final |
| `AppUpdater` | [`src/Earshot.App/Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs) | O *Procurar atualizações* do app; percebe quando ele é mais antigo que o arquivo no disco |
| `MainViewModel.CheckUpdates`, `Refresh` | [`src/Earshot.App/ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | O botão, a confirmação, reiniciar o gravador, reabrir a janela |
| `Executables.InstalledPath`, `FindApp` | [`src/Earshot.Core/Platform/Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Nomes dos dois programas, e de um programa rodando a partir do seu arquivo `.old` |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Publica os assets e os seus arquivos `.sha256` que este módulo baixa |
| Testes | [`tests/Earshot.Tests/Updates/`](../../../../tests/Earshot.Tests/Updates/) | `UpdateServiceTests`, `AfterUpdateTests`, `HashedDownloadTests` |

## Para que serve

> 📖 **Do zero:** [Versionamento semântico](../08-concepts/semantic-versioning.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md) e
> [Processo e thread](../08-concepts/process-and-thread.md).

O Earshot são dois executáveis single-file copiados para uma pasta (`%LOCALAPPDATA%\Programs\Earshot` com o
instalador). Ele se atualiza sozinho a partir das **GitHub Releases**, sem instalador e sem direitos de
administrador. Isso traz quatro problemas:

1. **Existe uma versão mais nova?** Perguntar à API REST do GitHub qual é a release mais recente, ler a tag dela
   (`v0.1.35`) como um número de versão e comparar com a nossa.
2. **O download é o arquivo verdadeiro?** Baixar só por HTTPS e comparar o SHA-256 dele com o arquivo `.sha256`
   publicado ao lado. Hash diferente = recusar.
3. **Como substituir um `.exe` em execução?** O Windows não deixa apagar nem sobrescrever um arquivo que é a
   imagem de um processo em execução, mas *deixa* renomeá-lo. Então: renomear `earshot.exe` para
   `earshot.exe.old`, mover o novo arquivo para `earshot.exe`, iniciá-lo e deixar que ele apague o arquivo `.old`
   quando o processo antigo tiver ido embora.
4. **Quando é seguro?** Nunca no meio de uma reunião. A atualização automática baixa cedo, mas espera até que
   nada esteja sendo gravado ou transcrito para reiniciar.

E mais um, desde que o app existe: o `earshot-app.exe` ao lado do `earshot.exe` precisa ser atualizado *junto*
com ele, e uma janela aberta do app precisa perceber isso e se reabrir como a nova versão.

```mermaid
sequenceDiagram
    participant L as UpdateLoopAsync (gravador v1)
    participant G as api.github.com
    participant S as UpdateService
    participant P as Program.cs (v1, após o encerramento)
    participant N as earshot.exe v2
    L->>L: espera 1 minuto após o início
    L->>S: CheckAsync(repo, prereleases, 1.x)
    S->>G: GET /repos/owner/name/releases/latest
    G-->>S: tag, assets
    S-->>L: UpdateInfo(v2, URLs do asset + .sha256)
    L->>S: DownloadAsync → earshot.exe.new (+ earshot-app.exe.new)
    S->>S: hash durante o download, compara com o .sha256
    loop enquanto engine.IsBusy
        L->>L: espera 10 s
    end
    L->>L: RestartRequest.Pending = arquivo, depois cancela tudo
    P->>P: EngineControl.Release() (lock liberado)
    P->>S: Install(earshot.exe.new)
    S->>S: earshot.exe → .old, .new → earshot.exe (o mesmo para o app)
    P->>N: Restart: mesmos argumentos + --after-update <pid v1>
    N->>N: AfterUpdate.Strip, CleanUpAfterUpdate(pid)
    N->>N: espera a v1 sair, apaga os arquivos .old
```

## O lado da release (o que este módulo espera)

O `release.yml` publica, para cada tag `vMAJOR.MINOR.PATCH` (opcionalmente com um `-sufixo`, que a torna uma
prerelease):

| Asset | Conteúdo |
|---|---|
| `earshot-win-x64.exe` | a linha de comando (`UpdateService.AssetName`) |
| `earshot-win-x64.exe.sha256` | `<64 lowercase hex>  earshot-win-x64.exe` (`ChecksumAssetName`) |
| `earshot-app-win-x64.exe` | o app (`AppAssetName`) |
| `earshot-app-win-x64.exe.sha256` | o checksum dele (`AppChecksumAssetName`) |
| `earshot-setup.exe` (+ `.sha256`) | o instalador; não é usado pela autoatualização |

A linha do checksum é escrita pelo PowerShell no job de release:
`"$hash  earshot-win-x64.exe" | Set-Content -NoNewline -Encoding ascii ...`, no mesmo layout da ferramenta Unix
`sha256sum` (hash, dois espaços, nome do arquivo). Veja [CI e release](../05-operations/02-ci-and-release.md).

## UpdateInfo e InstallResult

```csharp
public sealed record UpdateInfo(Version Version, string Tag, Uri AssetUrl, Uri? ChecksumUrl, Uri ReleasePage, Uri? AppAssetUrl = null, Uri? AppChecksumUrl = null);

public enum InstallResult
{
    Installed,
    Unsupported,
    HashMismatch,
    Failed,
}
```

`UpdateInfo` é "uma release mais nova": a versão interpretada, o texto da tag, de onde baixar a CLI e
(opcionalmente) o checksum dela, a página web da release e (opcionalmente) o app e o checksum dele.

`InstallResult` é o que `Install` devolve. `HashMismatch` é declarado mas **nunca devolvido**: um hash errado é
detectado antes, em `DownloadAsync`, que lança `InvalidDataException`. (Está nas constatações: valor morto.)

## UpdateService

Arquivo: [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs)

### Construção

```csharp
public const string AssetName = "earshot-win-x64.exe";
public const string ChecksumAssetName = AssetName + ".sha256";
public const string AppAssetName = "earshot-app-win-x64.exe";
public const string AppChecksumAssetName = AppAssetName + ".sha256";
public const string AfterUpdateArgument = "--after-update";
private const long MaxDownloadBytes = 512L * 1024 * 1024;

private readonly HttpClient _http;
private readonly string? _executablePath;

public UpdateService(HttpClient? http = null, string? executablePath = null)
{
    _http = http ?? CreateClient();
    _executablePath = executablePath ?? DetectSelfUpdatableExecutable();
}

public string? ExecutablePath => _executablePath;
public bool CanSelfUpdate => _executablePath is not null;
public string? AppPath => _executablePath is null ? null : Platform.Executables.FindApp(_executablePath);
```

Os dois parâmetros existem para os testes: um `HttpMessageHandler` falso e um `earshot.exe` temporário. Em
produção, `DetectSelfUpdatableExecutable` decide se este processo pode se atualizar sozinho:

```csharp
private static string? DetectSelfUpdatableExecutable()
{
    var path = Environment.ProcessPath;
    if (path is null || !Path.GetFileNameWithoutExtension(path).Equals("earshot", StringComparison.OrdinalIgnoreCase))
    {
        return null; // e.g. dotnet.exe when running from source
    }

    // A framework-dependent build has earshot.dll next to the exe; only single-file builds self-update.
    return File.Exists(Path.ChangeExtension(path, ".dll")) ? null : path;
}
```

- Com `dotnet run`, o processo é o `dotnet.exe`: sem autoatualização.
- A saída de um `dotnet build` normal tem `earshot.exe` **e** `earshot.dll` (o exe é um pequeno lançador da dll).
  Substituir só o exe o quebraria, então: sem autoatualização. Só o `earshot.exe` single-file publicado (tudo
  dentro de um arquivo; veja [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md)) se qualifica.
- O arquivo precisa se chamar `earshot.exe`. O README diz a quem baixa o asset cru que "salve-os como
  `earshot.exe` e `earshot-app.exe`"; um arquivo deixado como `earshot-win-x64.exe` não consegue se atualizar.

`AppPath` é o `earshot-app.exe` na mesma pasta, quando ele existe: "o app do Earshot instalado ao lado da linha
de comando, atualizado junto com ela".

O `HttpClient` padrão:

```csharp
private static HttpClient CreateClient()
{
    var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromMinutes(10),
    };
    client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Earshot", AppInfo.Version));
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    return client;
}
```

- `AllowAutoRedirect`: o `browser_download_url` do GitHub responde com um redirecionamento para o host de
  armazenamento dele.
- `PooledConnectionLifetime = 5 min`: um cliente de vida longa resolve o DNS de novo de tempos em tempos (uma
  armadilha clássica do `HttpClient` em clientes mantidos por horas, como o loop do gravador).
- `Timeout = 10 min`: cobre um download lento de um arquivo de ~100 MB.
- `User-Agent: Earshot/<version>`: a API do GitHub **rejeita requisições sem User-Agent**.
- `Accept: application/vnd.github+json`: o media type que a API REST do GitHub documenta.

### `CheckAsync` — perguntando ao GitHub

```csharp
public async Task<UpdateInfo?> CheckAsync(string repository, bool includePrereleases, Version current, CancellationToken cancellationToken)
{
    var url = includePrereleases
        ? $"https://api.github.com/repos/{repository}/releases?per_page=15"
        : $"https://api.github.com/repos/{repository}/releases/latest";

    using var response = await _http.GetAsync(url, cancellationToken);
    if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
    {
        return null; // no release published yet
    }

    response.EnsureSuccessStatusCode();
    await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
    List<GitHubRelease> releases;
    if (includePrereleases)
    {
        releases = await JsonSerializer.DeserializeAsync<List<GitHubRelease>>(stream, cancellationToken: cancellationToken) ?? [];
    }
    else
    {
        var latest = await JsonSerializer.DeserializeAsync<GitHubRelease>(stream, cancellationToken: cancellationToken);
        releases = latest is null ? [] : [latest];
    }

    return SelectUpdate(releases, current, includePrereleases);
}
```

| Configuração | Endpoint | O que o GitHub devolve |
|---|---|---|
| `Updates.IncludePrereleases = false` (padrão) | `GET /repos/{owner}/{repo}/releases/latest` | Uma release: a mais recente que não é nem rascunho (draft) nem prerelease |
| `true` | `GET /repos/{owner}/{repo}/releases?per_page=15` | As 15 releases mais recentes, prereleases incluídas |

`404 Not Found` significa "ainda não há release (elegível)" e não é um erro. Qualquer outra falha (`403` de limite
de taxa, `5xx`, sem rede) lança `HttpRequestException` a partir de `EnsureSuccessStatusCode`; os chamadores a
registram no log ou a mostram. Chamadas não autenticadas à API do GitHub são limitadas por endereço IP; uma
chamada a cada 6 horas fica muito abaixo de qualquer limite.

Só cinco campos JSON são lidos, por meio de duas pequenas classes `internal`:

```csharp
internal sealed class GitHubRelease
{
    [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
    [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = "";
    [JsonPropertyName("draft")] public bool Draft { get; set; }
    [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
    [JsonPropertyName("assets")] public List<GitHubAsset> Assets { get; set; } = [];
}

internal sealed class GitHubAsset
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("browser_download_url")] public string DownloadUrl { get; set; } = "";
}
```

(Mostradas aqui com os atributos na mesma linha; no arquivo, cada atributo fica na sua própria linha.)

### `SelectUpdate` — escolhendo a release

```csharp
internal static UpdateInfo? SelectUpdate(IEnumerable<GitHubRelease> releases, Version current, bool includePrereleases)
{
    UpdateInfo? best = null;
    foreach (var release in releases)
    {
        if (release.Draft || (release.Prerelease && !includePrereleases) || !AppInfo.TryParseVersion(release.TagName, out var version))
        {
            continue;
        }

        var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(AssetName, StringComparison.OrdinalIgnoreCase));
        if (asset is null || version <= current || (best is not null && version <= best.Version))
        {
            continue;
        }

        var checksum = Find(release, ChecksumAssetName);
        best = new UpdateInfo(version, release.TagName, new Uri(asset.DownloadUrl), checksum, new Uri(release.HtmlUrl),
            Find(release, AppAssetName), Find(release, AppChecksumAssetName));
    }

    return best;
}
```

Uma release só é candidata se:

1. não for um rascunho;
2. não for uma prerelease, a menos que prereleases tenham sido pedidas;
3. a tag dela for interpretável como versão (`AppInfo.TryParseVersion`: `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc`;
   `garbage` não é);
4. ela tiver o asset `earshot-win-x64.exe` (uma release ainda sendo enviada, ou uma quebrada, é pulada);
5. a versão dela for **estritamente maior** que a nossa, e maior que a melhor encontrada até ali.

A candidata mais nova vence, seja qual for a ordem em que o GitHub as lista. O asset do app é opcional e, neste
ponto, os checksums também (`Find` devolve `null` quando ausentes): o download recusa um arquivo sem checksum. O teste `Picks_the_newest_eligible_release` fornece seis
releases: uma normal, uma prerelease, uma normal mais nova, um rascunho, uma sem o asset e uma com uma tag
inválida, e espera a normal mais nova (`1.1.0`).

A comparação é a comparação de `System.Version`, e `TryParseVersion` **descarta** o sufixo de prerelease:
`1.2.3-beta.1` e `1.2.3` viram os dois `1.2.3`. Veja [Versionamento semântico](../08-concepts/semantic-versioning.md)
para o que isso significa (resumindo: um usuário na `1.2.3-beta.1` com prereleases ligadas não receberia a oferta
da `1.2.3`, que é "igual"). Com o padrão (prereleases desligadas), um usuário da versão estável nunca vê uma
prerelease.

### `DownloadAsync` — a CLI e, na base do melhor esforço, o app

```csharp
public async Task<string> DownloadAsync(UpdateInfo update, Action<long, long?>? progress, CancellationToken cancellationToken)
{
    if (_executablePath is null)
    {
        throw new InvalidOperationException("Self-update is only supported for the published single-file executable.");
    }

    var target = await DownloadFileAsync(update.AssetUrl, update.ChecksumUrl, _executablePath + ".new", progress, cancellationToken);
    Log.Info($"Update {update.Tag} downloaded (checksum verified).");

    if (AppPath is { } app)
    {
        if (update.AppAssetUrl is null)
        {
            Log.Warning($"Release {update.Tag} has no {AppAssetName}: the Earshot app keeps its current version.");
        }
        else
        {
            try
            {
                await DownloadFileAsync(update.AppAssetUrl, update.AppChecksumUrl, app + ".new", null, cancellationToken);
                Log.Info($"The Earshot app {update.Tag} downloaded.");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
            {
                Log.Error("Could not download the new version of the Earshot app; it keeps its current version.", ex);
                SafeFile.TryDelete(app + ".new");
            }
        }
    }

    return target;
}
```

1. A nova CLI é salva **ao lado da que está rodando** como `earshot.exe.new`. Mesma pasta significa mesmo volume,
   então a renomeação posterior é um `File.Move` instantâneo e atômico, e não uma cópia.
2. Uma falha aqui lança exceção: sem atualização.
3. O app só é baixado se estiver instalado ao lado da CLI (o teste
   `Without_the_app_installed_only_the_command_line_is_downloaded` confere que nenhuma requisição do app é sequer
   enviada).
4. Uma falha do app é **registrada no log e engolida**: a atualização da CLI segue em frente e o app mantém a sua
   versão. Commit `5e3d116`: "Um download do app que falha nunca bloqueia a atualização da linha de comando." O
   app funciona com um gravador mais novo (teste `A_bad_app_download_never_blocks_the_command_line_update`).

`DownloadFileAsync` faz a parte cuidadosa:

```csharp
private async Task<string> DownloadFileAsync(Uri asset, Uri? checksum, string target, Action<long, long?>? progress, CancellationToken cancellationToken)
{
    if (asset.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Updates must be downloaded over HTTPS.");
    }

    SafeFile.TryDelete(target);

    // A checksum that is missing or cannot be read is a failed check, never a skipped one.
    if (checksum is null)
    {
        throw new InvalidDataException("The release does not publish the update's SHA-256 checksum.");
    }

    if (checksum.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Update checksums must be downloaded over HTTPS.");
    }

    var checksumText = await _http.GetStringAsync(checksum, cancellationToken);
    var expectedHash = ParseChecksum(checksumText)
        ?? throw new InvalidDataException("The update's published SHA-256 checksum could not be read.");

    using var response = await _http.GetAsync(asset, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    response.EnsureSuccessStatusCode();
    var total = response.Content.Headers.ContentLength;
    if (total > MaxDownloadBytes)
    {
        throw new InvalidOperationException("Update package is unexpectedly large.");
    }

    var (_, actualHash) = await HashedDownload.ToFileAsync(
        response,
        target,
        FileMode.CreateNew,
        progress is null ? null : bytes => progress(bytes, total),
        cancellationToken,
        MaxDownloadBytes,
        () => new InvalidOperationException("Update package is unexpectedly large."));
    if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
    {
        SafeFile.TryDelete(target);
        throw new InvalidDataException("Downloaded update does not match its published SHA-256 checksum.");
    }

    return target;
}
```

Linha por linha:

1. **Só HTTPS**, para o asset e para o checksum. Um checksum buscado por HTTP puro poderia ser trocado, junto com
   o arquivo, por qualquer um no caminho da rede, o que tornaria a verificação inútil (teste
   `Rejects_a_checksum_that_is_not_fetched_over_https`).
2. Apaga um `.new` que tenha sobrado de uma tentativa interrompida.
3. **Primeiro o checksum.** Busca o pequeno arquivo `.sha256` e o interpreta *antes* de baixar 100 MB. O commit
   `babb5a0` ("um checksum publicado que não pode ser lido, ou que não é servido por HTTPS, interrompe a
   atualização em vez de pular a verificação") tornou fatal um checksum ilegível: antes dele, uma página HTML de
   limite de taxa servida no lugar do checksum teria desativado a verificação silenciosamente. O teste
   `Rejects_a_download_whose_published_checksum_cannot_be_read` cobre `not a hash`, um arquivo vazio e
   `<html>Rate limit exceeded</html>`.
4. `HttpCompletionOption.ResponseHeadersRead`: retorna assim que os cabeçalhos chegam, para que o corpo possa ser
   transmitido em fluxo em vez de ficar guardado na memória.
5. **Limite de tamanho, duas vezes.** Se o servidor anunciar mais de 512 MB (`Content-Length`), para agora. Se ele
   não anunciar um tamanho, ou mentir, o `HashedDownload` para em 512 MB durante a leitura.
6. Baixa com `FileMode.CreateNew`: falha se o arquivo existir (ele acabou de ser apagado; se voltou, outra coisa
   está escrevendo nele). Teste `A_file_that_must_be_new_is_never_overwritten`.
7. Compara os hashes ignorando maiúsculas/minúsculas; se forem diferentes, apaga o arquivo e lança exceção. Nada
   foi substituído ainda: o programa em execução fica intocado (teste
   `Rejects_a_download_whose_checksum_does_not_match`).

> ⚠️ **Atenção.** Quando uma release **não** tem um asset `.sha256`, `checksum` é `null` e nada é baixado: a
> atualização é recusada, como a que tem um checksum ilegível (teste
> `Rejects_a_release_without_a_checksum_before_downloading_it`). Até a `v0.1.46`, ela era instalada sem
> verificação. Toda release montada pelo `release.yml` publica os checksums, então isso só importa para uma
> release feita à mão: publique os arquivos `.sha256` junto.

`ParseChecksum` aceita a saída do `sha256sum`:

```csharp
internal static string? ParseChecksum(string text)
{
    var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
}
```

Divide em qualquer espaço em branco (separadores `null`), pega a primeira palavra, só a aceita se ela tiver
exatamente 64 dígitos hexadecimais (256 bits) e a converte para minúsculas.

> 💡 **Analogia.** O arquivo `.sha256` é o peso impresso numa embalagem lacrada. Se a embalagem que você recebe
> pesa diferente, algo foi acrescentado ou tirado no caminho. Onde a analogia deixa de funcionar: a etiqueta
> impressa vem da mesma loja que a embalagem. Se alguém tomou conta da loja (a própria release do GitHub), ele
> imprime uma etiqueta que bate. O hash protege contra corrupção e adulteração *no transporte*; ele não prova
> *quem* gerou o arquivo. Isso é trabalho da [assinatura de código](../08-concepts/code-signing.md).

### `Install` e `Swap` — substituindo um executável em execução

<a id="swap"></a>

```csharp
public InstallResult Install(string newExecutable)
{
    if (_executablePath is null)
    {
        return InstallResult.Unsupported;
    }

    var exe = _executablePath;
    try
    {
        if (!Swap(exe, newExecutable))
        {
            return InstallResult.Failed;
        }

        Log.Info("Update installed; restart required.");
        InstallApp();
        return InstallResult.Installed;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Log.Error("Could not install the update.", ex);
        SafeFile.TryDelete(newExecutable);
        return InstallResult.Failed;
    }
}
```

Primeiro a CLI; se isso deu certo, o app (`InstallApp`). O resultado da CLI é o que é devolvido: o app fica na
base do melhor esforço. O commit `640452d` ("a linha de comando e o app são colocados no lugar por uma única troca
que desfaz em caso de erro") deu aos dois o mesmo `Swap`:

```csharp
private static bool Swap(string current, string fresh)
{
    if (new FileInfo(current).LinkTarget is not null || new FileInfo(fresh).LinkTarget is not null)
    {
        return false;
    }

    WaitUntilReadable(fresh); // antivirus scanners may hold the fresh file briefly
    var old = FreeOldPath(current);
    File.Move(current, old);
    try
    {
        File.Move(fresh, current);
    }
    catch
    {
        File.Move(old, current);
        throw;
    }

    return true;
}
```

1. **Recusar links.** Se qualquer um dos arquivos for um link simbólico (ou junction), não faz nada. Renomear um
   link move o link, não o alvo dele; e seguir um link plantado poderia fazer o atualizador sobrescrever um
   arquivo em outro lugar.
2. **Esperar o antivírus.** Um `.exe` recém-baixado muitas vezes fica aberto com exclusividade por um scanner em
   tempo real por um instante. `WaitUntilReadable` tenta abri-lo com `FileShare.None` até 5 vezes, com 1 segundo
   de intervalo, e então segue mesmo assim (o move vai falhar se ele ainda estiver travado, e o rollback cuida
   disso).
3. **Escolher um nome `.old` livre** (abaixo).
4. **Tirar o exe em execução do caminho, renomeando-o.** O Windows proíbe apagar ou sobrescrever a imagem de um
   processo em execução (o arquivo está mapeado na memória), mas renomear dentro do mesmo volume é permitido: o
   processo continua rodando a partir do mesmo arquivo, com o novo nome.
5. **Mover o novo arquivo para o lugar.** Se isso falhar, **desfazer** (rollback): renomear o `.old` de volta e
   relançar a exceção. O programa instalado nunca fica faltando (teste
   `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated`, em que uma "verificação
   de antivírus que nunca termina" segura o arquivo `.new` do app).

```csharp
private static string FreeOldPath(string exe)
{
    for (var i = 1; ; i++)
    {
        var candidate = exe + ".old" + (i == 1 ? "" : i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SafeFile.TryDelete(candidate);
        if (!File.Exists(candidate) || i >= 50)
        {
            return candidate;
        }
    }
}
```

O commit `46248a5`, "Permitir que uma segunda atualização seja instalada enquanto o ".old" anterior ainda está
rodando", conta por que este loop existe:

> Instalar renomeia earshot.exe para earshot.exe.old. Se o app já tinha sido atualizado uma vez sem reiniciar,
> esse ".old" é a imagem do processo em execução, o Windows se recusa a apagá-lo, e a instalação seguinte falhava
> com "Cannot create a file when that file already exists" [...]. O executável substituído agora vai para
> ".old2", ".old3"... quando o ".old" está travado, e a limpeza da inicialização remove todo ".old<n>" que
> conseguir.

Tenta `.old`: apaga se possível; se sumiu, usa esse nome. Se estiver travado (uma imagem em execução), tenta
`.old2`, e assim por diante. Depois de 50 tentativas, devolve `.old50` mesmo que exista, e o `File.Move` vai
falhar e ser relatado: uma parada de segurança em vez de um loop sem fim. O teste
`A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` simula a imagem em execução com um
`FileStream` aberto.

`InstallApp` repete a troca para o `earshot-app.exe` quando o `earshot-app.exe.new` existe, registrando no log e
apagando o arquivo `.new` em qualquer falha. Uma janela aberta do app continua rodando a partir do
`earshot-app.exe.old`; o comentário da classe diz que ela "se reabre como a nova quando vê o gravador mais novo"
(veja [O app](#3-pelo-app)).

### `Restart` e o aperto de mão do `--after-update`

```csharp
public void Restart(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? hiddenEnvironment = null)
{
    if (_executablePath is null)
    {
        return;
    }

    var info = new ProcessStartInfo(_executablePath)
    {
        UseShellExecute = hiddenEnvironment is null,
        CreateNoWindow = hiddenEnvironment is not null,
        WorkingDirectory = Path.GetDirectoryName(_executablePath),
    };
    foreach (var (key, value) in hiddenEnvironment ?? new Dictionary<string, string>())
    {
        info.Environment[key] = value;
    }

    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    info.ArgumentList.Add(AfterUpdateArgument);
    info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    Process.Start(info);
}
```

- `_executablePath` é `...\earshot.exe`, que **agora é a nova versão**.
- Dois modos. O gravador em segundo plano passa `hiddenEnvironment = { EARSHOT_BACKGROUND = "1" }`: sem shell,
  sem janela, e com a variável que diz ao `RunCommand` "você é o gravador invisível". Um gravador de console passa
  `null`: iniciado pelo shell, então ganha uma janela de console própria.
- Os mesmos argumentos de antes (por exemplo `run --background`), mais `--after-update <nosso pid>`.

Do outro lado, as primeiríssimas linhas do `Program.cs`:

```csharp
// "--after-update <pid>" is appended by the previous version after a self-update.
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}
```

`AfterUpdate.Strip` remove o marcador para que o Spectre.Console nunca veja uma opção que não conhece (ele
interpreta de forma estrita desde o commit `95406e0`):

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

`null` = sem marcador; `0` = marcador sem um pid válido; caso contrário, o pid. Depois:

```csharp
public void CleanUpAfterUpdate(int? previousProcessId)
{
    if (previousProcessId is { } pid && pid > 0 && pid != Environment.ProcessId)
    {
        try
        {
            using var previous = Process.GetProcessById(pid);
            previous.WaitForExit(TimeSpan.FromSeconds(15));
        }
        catch (ArgumentException)
        {
            // already gone
        }
        catch (InvalidOperationException)
        {
        }
    }

    if (_executablePath is not null)
    {
        DeleteOldVersions(_executablePath);
        SafeFile.TryDelete(_executablePath + ".new");
    }

    if (AppPath is { } app)
    {
        DeleteOldVersions(app); // the one an open window still runs stays until it reopens
        SafeFile.TryDelete(app + ".new");
    }
}
```

1. Espera até 15 s o processo antigo sair: enquanto ele roda, a imagem dele (`earshot.exe.old`) não pode ser
   apagada. `GetProcessById` lança `ArgumentException` quando o processo já foi embora.
2. Apaga todo `.old`/`.oldN` que puder ser apagado, e qualquer `.new` que tenha sobrado.
3. O mesmo para o app, exceto que um `.old` ainda usado por uma janela aberta do app fica (está travado) até a
   próxima limpeza.

`CleanUpOldVersion` (em toda inicialização normal, tanto da CLI quanto do app) só roda `DeleteOldVersions` para o
executável em execução. Ele deixa o `.new` em paz de propósito: pode haver um download em andamento no gravador
(teste `Startup_cleanup_removes_only_the_previous_version`).

```csharp
private static void DeleteOldVersions(string exe)
{
    var directory = Path.GetDirectoryName(exe)!;
    var prefix = Path.GetFileName(exe) + ".old";
    foreach (var path in Directory.EnumerateFiles(directory, prefix + "*"))
    {
        var suffix = Path.GetFileName(path)[prefix.Length..];
        if (suffix.Length == 0 || suffix.All(char.IsAsciiDigit))
        {
            SafeFile.TryDelete(path);
        }
    }
}
```

`earshot.exe.old`, `.old2`, `.old3` são apagados; `earshot.exe.older` (que não é nosso) não. Os travados são
pulados silenciosamente pelo `SafeFile.TryDelete` e tentados de novo na próxima inicialização.

## As três formas de uma atualização acontecer

### 1. Automaticamente, no gravador

`RunCommand.UpdateLoopAsync` roda ao lado do engine, no processo do gravador:

```csharp
private static async Task UpdateLoopAsync(EarshotOptions options, RecordingEngine engine, Action<string?> publish, CancellationTokenSource cts)
{
    var updater = new UpdateService();
    if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
    {
        return;
    }

    try
    {
        await Task.Delay(FirstUpdateCheckDelay, cts.Token);
        while (!cts.IsCancellationRequested)
        {
            try
            {
                var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
                publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
                if (update is not null)
                {
                    Log.Info($"Version {update.Version} is available.");
                    if (options.Updates.AutoInstall)
                    {
                        var file = await updater.DownloadAsync(update, null, cts.Token);
                        while (engine.IsBusy)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                        }

                        Log.Info($"Restarting to install {update.Version}.");
                        RestartRequest.Pending = new RestartRequest(file);
                        await cts.CancelAsync();
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
            {
                Log.Warning($"Update check failed: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

- Absolutamente nada se `AutoCheck` estiver desligado, se o build não puder se autoatualizar ou se a nossa
  própria versão não puder ser interpretada.
- **Primeira verificação 1 minuto depois do início** (`FirstUpdateCheckDelay`), e não na hora: a inicialização
  (no logon) já é movimentada o bastante.
- **Instalação automática desligada: só avisa.** O `publish` entrega a versão ao `StatusSnapshot.AvailableUpdate`, e o app
  mostra um banner com o botão *Atualizar* (o mesmo que *Procurar atualizações*). Com ela ligada, o `publish` recebe null.
- **Primeiro baixa, depois espera.** O download acontece assim que uma atualização é encontrada, mesmo durante uma
  reunião (ele só usa a rede e o disco). O *reinício* espera até `engine.IsBusy` ser falso, conferido a cada 10 s.
- `RecordingEngine.IsBusy` é verdadeiro "enquanto uma reunião está sendo gravada ou há sessões esperando
  transcrição ou sendo transcritas" (no modo `Continuous`, os trechos de gravação não contam, senão esse modo
  nunca se atualizaria; o trecho interrompido é retomado depois do reinício).
- Então: define o `RestartRequest.Pending` estático e cancela o gravador inteiro. Tudo encerra normalmente
  (gravações finalizadas, ícone perto do relógio removido). O `UpdateLoopAsync` não consegue reiniciar o processo
  ele mesmo: o lock e o ícone perto do relógio precisam ser liberados antes.
- Qualquer falha é um aviso (warning); o loop dorme `CheckIntervalHours` e tenta de novo.

Como o loop lê `options.Updates` e essa seção nunca é trocada pelo recarregamento ao vivo, toda configuração
`Updates.*` só vale depois de reiniciar (veja [Configuração](core-configuration.md#liveconfig)).

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

Depois que `app.RunAsync` retorna e `EngineControl.Release()` libera o lock, o `Program.cs` age a partir dele:

```csharp
if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}
```

A instalação acontece **depois** de o gravador parar e **antes** de o novo processo iniciar. Repare que o reinício
acontece mesmo quando o `Install` falhou: aí a versão *antiga* inicia de novo (ela ainda é o `earshot.exe`), o que
mantém o Earshot gravando; a falha fica no log.

### 2. `earshot update`

O `UpdateCommand` faz os mesmos passos de forma interativa: imprime a versão atual, verifica (com um spinner),
imprime a nova versão e a página da release, para ali com `--check`, recusa educadamente se `CanSelfUpdate` for
falso ("running from source"), baixa com uma barra de progresso (`task.MaxValue = total` assim que o tamanho é
conhecido) e roda o `Install`. Ele **não** espera ficar ocioso e **não** reinicia nada: só troca os arquivos, o que
é seguro mesmo com o gravador rodando (o gravador continua rodando a partir do `earshot.exe.old`). Ele termina com
"A running 'earshot run' switches to it on its next restart."

### 3. Pelo app

O `AppUpdater` é uma classe estática do app:

```csharp
internal static readonly (DateTime Written, long Length)? StartedFrom = Stamp();

public static Task<UpdateInfo?> CheckAsync(string cli, UpdateOptions updates) =>
    new UpdateService(executablePath: cli).CheckAsync(
        updates.Repository, updates.IncludePrereleases, AppInfo.ParsedVersion ?? new Version(0, 0), CancellationToken.None);

public static Task<bool> InstallAsync(EngineClient engine) => Task.Run(() => engine.RunCli("update"));
```

- **Verifica** no próprio processo, usando o `UpdateService` do Core (é a versão do app que é comparada; o app e a
  CLI compartilham o número de versão, já que são lançados juntos).
- **Instala** rodando `earshot update` oculto e esperando (no máximo 10 minutos, em `EngineClient.RunCli`). O app
  nunca substitui arquivos ele mesmo: a CLI sabe substituir os dois programas. Commit `e6dd80a`: "atualizar pela
  janela passa pelo AppUpdater, a linha de comando roda pelo EngineClient".

Depois, `MainViewModel.CheckUpdates` decide sobre o gravador: se ele está rodando e **não está ocupado**
(`EngineClient.IsBusy`: gravando, transcrevendo, ou com fila), reinicia-o agora (`Engine.Restart` = parar +
iniciar); se está ocupado, mostra o aviso de "atualizar depois": ele vai pegar a nova versão no próximo reinício.
Por fim, dispara `RestartAppRequested`, e a janela se reabre a partir do caminho instalado.

A janela também detecta atualizações feitas *por outro* (a autoatualização do próprio gravador):

```csharp
internal static bool AppOnDiskIsNewer(string recorderVersion) =>
    AppInfo.TryParseVersion(recorderVersion, out var recorder) &&
    AppInfo.ParsedVersion is { } mine &&
    recorder > mine &&
    StartedFrom is { } started &&
    Stamp() is { } now &&
    now != started;

private static (DateTime Written, long Length)? Stamp()
{
    try
    {
        var file = Environment.ProcessPath is { } running ? new FileInfo(Executables.InstalledPath(running)) : null;
        return file is { Exists: true } ? (file.LastWriteTimeUtc, file.Length) : null;
    }
    catch (IOException)
    {
        return null;
    }
}
```

O gravador publica a sua versão no arquivo de status. Quando ela é mais nova que esta janela, a janela só se reabre
se o arquivo do app no disco **mudou** desde que a janela iniciou (outra data de escrita ou outro tamanho). O
comentário explica por que um carimbo e não uma versão: "A versão dele não pode ser lida daqui: o Windows responde
com a versão da imagem que esta janela roda, mesmo depois que uma atualização substituiu o arquivo; um arquivo
diferente basta." O `MainViewModel` lê `AppUpdater.StartedFrom` no seu construtor ("ler o carimbo do arquivo do
app agora, antes que qualquer atualização possa substituí-lo"). Se o gravador foi atualizado mas o app não (sem
asset do app, download que falhou), o carimbo não muda e a janela não fica se reabrindo em loop.

## HashedDownload

Arquivo: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) — a classe é documentada por
completo aqui; [Auxiliares compartilhados](core-shared.md#hasheddownload) tem uma entrada curta.

> "Salva um download num arquivo um megabyte por vez enquanto calcula o SHA-256 dele: o único loop dos downloads
> de modelos, CUDA, llama.cpp e atualizações. Cada chamador mantém as suas próprias regras (o hash que espera, um
> arquivo ".partial", um limite de tamanho)."

O commit `bfa24af` ("um único loop de download com SHA-256 para os modelos, o CUDA, o llama.cpp e as
atualizações") substituiu quatro cópias deste loop.

```csharp
private const int BufferSize = 1 << 20;

private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

public static async Task<(long Received, string Sha256)> ToFileAsync(
    HttpResponseMessage response,
    string destination,
    FileMode mode,
    Action<long>? progress,
    CancellationToken cancellationToken,
    long maxBytes = long.MaxValue,
    Func<Exception>? tooLarge = null)
{
    await using var target = new FileStream(destination, mode, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
    return await ToStreamAsync(response, target, progress, cancellationToken, maxBytes, tooLarge);
}

public static async Task<(long Received, string Sha256)> ToStreamAsync(
    HttpResponseMessage response,
    Stream target,
    Action<long>? progress,
    CancellationToken cancellationToken,
    long maxBytes = long.MaxValue,
    Func<Exception>? tooLarge = null,
    TimeSpan? stallTimeout = null)
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    long received = 0;
    await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
    {
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await ReadAsync(source, buffer, stallTimeout ?? StallTimeout, cancellationToken)) > 0)
        {
            received += read;
            if (received > maxBytes)
            {
                throw tooLarge?.Invoke() ?? new IOException($"The download is larger than {maxBytes} bytes.");
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            progress?.Invoke(received);
        }
    }

    return (received, Convert.ToHexStringLower(hash.GetHashAndReset()));
}
```

1. `IncrementalHash` calcula o SHA-256 **enquanto** os bytes passam: nenhuma segunda leitura de um arquivo de 1 GB.
   Alimentar os pedaços com `AppendData` dá exatamente o mesmo hash que calcular o hash do arquivo inteiro de uma
   vez.
2. `ToFileAsync` abre o arquivo com o `FileMode` do chamador (`CreateNew` para as atualizações, `Create` para o CUDA e os detalhes),
   `FileShare.None` (ninguém lê um arquivo escrito pela metade), um buffer de 1 MB e `useAsync: true` (E/S
   sobreposta, então nenhuma thread fica bloqueada esperando o disco). `ToStreamAsync` escreve num arquivo já aberto, a
   partir de onde ele está: é assim que o `ModelDownloader` continua um download interrompido.
3. Lê até 1 MB por vez. `ReadAsync` pode devolver menos bytes; `received` conta o que chegou de verdade. O `ReadAsync`
   privado dá 60 segundos a cada leitura (`StallTimeout`, um token vinculado com `CancelAfter`): quando nada chega, ou a
   conexão cai, ele lança `DownloadInterruptedException`. Sem isso, uma conexão que morreu em silêncio ficaria travada
   para sempre.
4. **O limite é conferido antes de escrever** o pedaço que o ultrapassa, então o arquivo nunca passa de `maxBytes`
   (teste `Stops_before_writing_past_the_limit`). O chamador escolhe a exceção (`tooLarge`).
5. Calcula o hash, escreve, informa o progresso (bytes até agora).
6. Devolve a contagem de bytes e o hash em **hexadecimal minúsculo** (`Convert.ToHexStringLower`).

O que cada chamador faz com o resultado:

| Chamador | Modo | Verificações |
|---|---|---|
| `UpdateService.DownloadFileAsync` | `CreateNew` | limite de 512 MB; hash = `.sha256` publicado |
| `CudaRuntime` | `Create` | hash = `package.Sha256` fixado |
| `DetailsSetup` (llama.cpp) | `Create` | tamanho = o esperado; hash = `file.Sha256` fixado |
| `ModelDownloader` (modelos do Whisper, de diarização e de linguagem) | `ToStreamAsync`, para um `.partial` aberto | tamanho = `Content-Length`; o hash do pedaço é **descartado** (`var (received, _)`): um modelo de linguagem é conferido inteiro no fim (`CheckAsync`) |

```csharp
public static HttpClient CreateClient()
{
    var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
    return client;
}
```

O cliente para downloads grandes (modelos, CUDA, llama.cpp) **não tem timeout**: um modelo de 3 GB numa conexão
lenta pode levar mais tempo que qualquer limite fixo. O que tem limite é o silêncio (60 segundos sem um byte, acima); o
cancelamento é feito pelo `CancellationToken`. O
atualizador usa o seu próprio cliente (timeout de 10 minutos, cabeçalhos do GitHub).

## E se...?

| Situação | O que acontece |
|---|---|
| Sem rede, ou o GitHub está fora do ar | `HttpRequestException`; o loop registra "Update check failed" e tenta de novo depois de `CheckIntervalHours`; `earshot update` imprime o erro, código de saída 1; o app mostra "update.check.failed". |
| O GitHub limita a requisição (403) | Igual ao caso acima: `EnsureSuccessStatusCode` lança exceção. |
| O repositório ainda não tem release | `404` → `null` → "You have the latest version." |
| A release mais nova não tem `earshot-win-x64.exe` | Ela é pulada; uma release elegível mais antiga ainda pode ser oferecida. |
| O download está corrompido ou foi adulterado | Hash diferente → `.new` apagado, `InvalidDataException`; o programa instalado fica intocado. |
| O arquivo `.sha256` é uma página HTML de erro | `ParseChecksum` → `null` → `InvalidDataException`: a atualização para (desde o `babb5a0`). |
| A release não tem arquivo `.sha256` | `InvalidDataException` antes de baixar qualquer coisa: a atualização é recusada. Sem o `.sha256` do app, só o app fica na sua versão. |
| Um antivírus segura o novo arquivo | `WaitUntilReadable` espera até 5 s; se o move ainda falhar, a renomeação é desfeita e o resultado é `Failed`. |
| O `earshot.exe.old` ainda está rodando (segunda atualização sem reiniciar) | O arquivo antigo vai para `.old2` (`FreeOldPath`). |
| Uma reunião está sendo gravada quando uma atualização é encontrada | Baixada na hora; o reinício espera até `IsBusy` ser falso (consultas a cada 10 s). |
| Uma reunião começa entre a última verificação de `IsBusy` e o cancelamento | A janela é o tempo de definir um campo estático e cancelar um token; uma sessão que acabou de começar é encerrada pelo caminho normal de desligamento, como qualquer parada. (Leitura do código; não testado.) |
| A instalação falha depois de o gravador parar | A versão antiga é reiniciada (o reinício é incondicional); a falha vai para o log. |
| O download do app falha | Registrado no log; CLI atualizada; o app fica na sua versão e continua funcionando com o novo gravador. |
| O app atualizado com `earshot update` enquanto o gravador está ocupado | Os arquivos são trocados; o app diz que o gravador vai mudar depois; o gravador roda a versão antiga até o próximo reinício. |
| `earshot.exe` é um link simbólico | `Swap` recusa (`Failed`). |
| Rodando com `dotnet run` | `CanSelfUpdate` é falso; `earshot update` diz "This build cannot update itself"; o loop não faz nada. |
| O processo antigo não sai em 15 s | `CleanUpAfterUpdate` segue em frente; o arquivo `.old` dele fica travado e é apagado numa inicialização posterior. |

## Configurações que afetam este módulo

| Chave | Padrão | Validação | Ao vivo? | Efeito |
|---|---|---|---|---|
| `Updates.AutoCheck` | `true` | — | reiniciar | Rodar ou não o loop de atualização |
| `Updates.AutoInstall` | `false` | — | reiniciar | Baixar e instalar (senão, registra "Version X is available" e oferece no banner do app) |
| `Updates.CheckIntervalHours` | `6` | 1–720 | reiniciar | Tempo de espera entre as verificações |
| `Updates.IncludePrereleases` | `false` | — | reiniciar | `releases?per_page=15` em vez de `releases/latest`; prereleases elegíveis |
| `Updates.Repository` | `altair-sossai/earshot` | `owner/name` | reiniciar | Onde procurar |

O assistente só pergunta "Install updates automatically?" e liga o `AutoCheck` sempre que o `AutoInstall` está
ligado.

## Testes

| Classe de teste (arquivo) | Teste | O que ele prova |
|---|---|---|
| `UpdateServiceTests` ([UpdateServiceTests.cs](../../../../tests/Earshot.Tests/Updates/UpdateServiceTests.cs)) | `Picks_the_newest_eligible_release` | rascunhos, prereleases (desligadas), asset ausente e tags inválidas são pulados; a mais nova vence |
| | `Prereleases_only_when_opted_in` | uma prerelease é escolhida quando permitido |
| | `No_update_when_current_is_newest` | versão igual → `null` |
| | `Parses_versions` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abcdef` → `1.2.3` |
| | `Parses_sha256sum_output` | hash em maiúsculas + nome do arquivo → hash em minúsculas; lixo → `null` |
| | `Downloads_verifies_and_installs_with_rename` | `.new` → troca → `.old` guarda o conteúdo antigo → a limpeza o apaga |
| | `Rejects_a_download_whose_checksum_does_not_match` | `InvalidDataException`, sem `.new`, exe antigo intacto |
| | `Rejects_a_download_whose_published_checksum_cannot_be_read` | não é hash / vazio / página HTML → recusado |
| | `Rejects_a_release_without_a_checksum_before_downloading_it` | sem asset `.sha256` → recusada, nada é requisitado |
| | `Rejects_a_checksum_that_is_not_fetched_over_https` | checksum `http://` → `InvalidOperationException` |
| | `Startup_cleanup_removes_only_the_previous_version` | `.old` apagado, `.new` mantido |
| | `A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` | `.old2` usado; `.old` travado sobrevive à limpeza; `.older` nunca é tocado |
| | `The_app_next_to_the_command_line_is_updated_with_it` | os dois arquivos baixados, verificados e trocados |
| | `A_bad_app_download_never_blocks_the_command_line_update` | checksum do app adulterado → CLI instalada mesmo assim |
| | `An_app_without_a_checksum_keeps_its_version_and_the_command_line_is_still_updated` | app sem checksum → app não baixado, CLI instalada mesmo assim |
| | `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated` | rollback da troca do app |
| | `Without_the_app_installed_only_the_command_line_is_downloaded` | nenhuma requisição para o asset do app |
| | `Running_from_source_cannot_self_update` | `Install` → `Unsupported` |
| `AfterUpdateTests` (mesmo arquivo) | `Strips_the_after_update_marker`, `Leaves_other_arguments_untouched` | marcador e pid removidos; outros argumentos intactos |
| `HashedDownloadTests` ([HashedDownloadTests.cs](../../../../tests/Earshot.Tests/Updates/HashedDownloadTests.cs)) | `Saves_the_body_and_returns_its_size_and_sha256` | carga de 2,5 MB: bytes certos, hash certo, pelo menos 3 informes de progresso de no máximo 1 MB cada |
| | `Stops_before_writing_past_the_limit` | limite de 1 MB: a exceção do chamador, arquivo nunca acima do limite |
| | `A_file_that_must_be_new_is_never_overwritten` | `CreateNew` num arquivo existente → `IOException`, conteúdo intacto |
| | `A_download_that_goes_silent_fails_instead_of_hanging` | nada chega durante o limite → `DownloadInterruptedException` |
| `EngineClientTests` ([EngineClientTests.cs](../../../../tests/Earshot.App.Tests/EngineClientTests.cs)) | (com `CmdEngine`) | `AppUpdater.InstallAsync` roda `earshot update` e relata a falha dele |

Os testes do serviço nunca tocam a rede: um `StubHandler` ou `RoutingHandler` (`HttpMessageHandler` próprio)
responde a toda requisição a partir da memória, calculando valores SHA-256 reais para os arquivos de checksum.

## Autoavaliação

1. Por que o `Swap` renomeia o `earshot.exe` em execução em vez de sobrescrevê-lo?
   <details><summary>Resposta</summary>O Windows não permite apagar nem escrever num arquivo que é a imagem de um
   processo em execução, mas permite renomeá-lo no mesmo volume. O processo continua rodando a partir do arquivo
   renomeado, e o novo arquivo pode ficar com o nome original.</details>
2. Que problema o commit `46248a5` corrigiu, e como?
   <details><summary>Resposta</summary>Uma segunda atualização sem reiniciar falhava porque o
   <code>earshot.exe.old</code> ainda era a imagem do processo em execução e não podia ser apagado. O
   <code>FreeOldPath</code> agora usa <code>.old2</code>, <code>.old3</code>... e a limpeza da inicialização apaga
   todo <code>.old&lt;n&gt;</code> que conseguir.</details>
3. Por que o arquivo `.sha256` é buscado *antes* do executável, e por que os dois precisam ser HTTPS?
   <details><summary>Resposta</summary>Buscá-lo primeiro significa que um checksum ruim ou ilegível interrompe a
   atualização antes de um download grande. Os dois precisam ser HTTPS porque um atacante que consegue alterar um
   download por HTTP puro no caminho consegue alterar os dois, o que torna a comparação inútil.</details>
4. O gravador encontra uma atualização durante uma reunião. O que acontece, passo a passo, até a nova versão
   rodar?
   <details><summary>Resposta</summary>Ele baixa o <code>earshot.exe.new</code> (e o do app) na hora e então
   consulta <code>engine.IsBusy</code> a cada 10 s. Quando fica ocioso, define <code>RestartRequest.Pending</code>
   e cancela. O <code>Program.cs</code> libera o lock, chama <code>Install</code> (troca com rollback) e depois
   <code>Restart</code> com os mesmos argumentos, <code>EARSHOT_BACKGROUND=1</code> e
   <code>--after-update &lt;pid&gt;</code>. O novo processo remove o marcador, espera o antigo e apaga os arquivos
   <code>.old</code>.</details>
5. Como uma janela aberta do app sabe que deve se reabrir como a nova versão, e por que ela não lê a versão do
   arquivo?
   <details><summary>Resposta</summary>O status do gravador informa uma versão mais nova, e a data de escrita ou o
   tamanho do arquivo do app instalado diferem de quando a janela iniciou
   (<code>AppUpdater.AppOnDiskIsNewer</code>). O Windows informa a versão da imagem que a janela roda, não a do
   arquivo substituído, então usa-se um carimbo alterado em vez disso.</details>
6. Quais downloads usam o `HashedDownload` mas não comparam o hash?
   <details><summary>Resposta</summary>O download dos modelos do Whisper (<code>ModelDownloader</code>) descarta o
   hash e só confere o tamanho. O CUDA, o llama.cpp e os modelos de linguagem comparam com hashes fixados; as
   atualizações, com o <code>.sha256</code> publicado.</details>
7. Por que o `DetectSelfUpdatableExecutable` recusa quando há um `earshot.dll` ao lado do `earshot.exe`?
   <details><summary>Resposta</summary>Isso é um build framework-dependent, em que o exe é um lançador da dll.
   Substituir só o exe por um build single-file deixaria um par incompatível; só o exe single-file publicado pode
   ser trocado sozinho.</details>

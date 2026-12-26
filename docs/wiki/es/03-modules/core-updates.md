# Actualizaciones

[← Retención](core-retention.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Helpers compartidos →](core-shared.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Carpeta: [`src/Earshot.Core/Updates/`](../../../../src/Earshot.Core/Updates/)

```
Updates/
└── UpdateService.cs   ← UpdateInfo, InstallResult, UpdateService, GitHubRelease, GitHubAsset:
                         pregunta a GitHub, elige una release más nueva, descarga + SHA-256, cambia el exe, reinicia, limpia

src/Earshot.Core/
└── HashedDownload.cs  ← el bucle de descarga compartido: 1 MB cada vez, SHA-256 sobre la marcha, límite de tamaño
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Dónde | Papel |
|---|---|---|
| `UpdateCommand` | [`src/Earshot.Cli/Commands/UpdateCommand.cs`](../../../../src/Earshot.Cli/Commands/UpdateCommand.cs) | `earshot update [--check]`: comprueba, descarga con una barra de progreso, instala ya |
| `RunCommand.UpdateLoopAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Actualizaciones automáticas en el grabador: comprueba cada N horas, instala solo cuando está inactivo |
| `RestartRequest` | [`src/Earshot.Cli/Infrastructure/RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | "Instala este archivo y reinicia después del apagado"; lo fija el bucle y lo lee `Program.cs` |
| `AfterUpdate` | [`src/Earshot.Cli/Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs) | Quita `--after-update <pid>` de los argumentos del nuevo proceso |
| `Program.cs` (principio y final) | [`src/Earshot.Cli/Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Limpia al arrancar; instala y reinicia al final |
| `AppUpdater` | [`src/Earshot.App/Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs) | El *Buscar actualizaciones* de la app; se da cuenta de que es más antigua que el archivo en disco |
| `MainViewModel.CheckUpdates`, `Refresh` | [`src/Earshot.App/ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | El botón, la confirmación, reiniciar el grabador, volver a abrir la ventana |
| `Executables.InstalledPath`, `FindApp` | [`src/Earshot.Core/Platform/Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Nombres de los dos programas, y de un programa que se ejecuta desde su archivo `.old` |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Publica los assets y sus archivos `.sha256` que descarga este módulo |
| Pruebas | [`tests/Earshot.Tests/Updates/`](../../../../tests/Earshot.Tests/Updates/) | `UpdateServiceTests`, `AfterUpdateTests`, `HashedDownloadTests` |

## Para qué sirve

> 📖 **Desde cero:** [Versionado semántico](../08-concepts/semantic-versioning.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md) y
> [Proceso y thread](../08-concepts/process-and-thread.md).

Earshot son dos ejecutables single-file copiados en una carpeta (`%LOCALAPPDATA%\Programs\Earshot` con el
instalador). Se actualiza solo desde las **GitHub Releases**, sin instalador y sin permisos de administrador.
Eso plantea cuatro problemas:

1. **¿Hay una versión más nueva?** Pregunta a la API REST de GitHub por la última release, lee su tag
   (`v0.1.35`) como número de versión y lo compara con el nuestro.
2. **¿La descarga es el archivo auténtico?** Descarga solo por HTTPS y compara su SHA-256 con el archivo
   `.sha256` publicado junto a él. Un hash distinto = se rechaza.
3. **¿Cómo se reemplaza un `.exe` en ejecución?** Windows no deja borrar ni sobrescribir un archivo que es la
   imagen de un proceso en ejecución, pero *sí* deja renombrarlo. Así que: renombra `earshot.exe` a
   `earshot.exe.old`, mueve el archivo nuevo a `earshot.exe`, lo inicia, y deja que borre el archivo `.old`
   cuando el proceso antiguo ya no esté.
4. **¿Cuándo es seguro?** Nunca en medio de una reunión. La actualización automática descarga pronto, pero
   espera a que no se esté grabando ni transcribiendo nada antes de reiniciar.

Y uno más desde que existe la app: `earshot-app.exe`, junto a `earshot.exe`, tiene que actualizarse *con* él, y
una ventana de la app abierta tiene que darse cuenta y volver a abrirse como la versión nueva.

```mermaid
sequenceDiagram
    participant L as UpdateLoopAsync (grabador v1)
    participant G as api.github.com
    participant S as UpdateService
    participant P as Program.cs (v1, tras el apagado)
    participant N as earshot.exe v2
    L->>L: espera 1 minuto tras el arranque
    L->>S: CheckAsync(repo, prereleases, 1.x)
    S->>G: GET /repos/owner/name/releases/latest
    G-->>S: tag, assets
    S-->>L: UpdateInfo(v2, URL del asset + .sha256)
    L->>S: DownloadAsync → earshot.exe.new (+ earshot-app.exe.new)
    S->>S: hash mientras descarga, compara con .sha256
    loop mientras engine.IsBusy
        L->>L: espera 10 s
    end
    L->>L: RestartRequest.Pending = archivo, luego cancela todo
    P->>P: EngineControl.Release() (bloqueo liberado)
    P->>S: Install(earshot.exe.new)
    S->>S: earshot.exe → .old, .new → earshot.exe (igual para la app)
    P->>N: Restart: mismos argumentos + --after-update <pid v1>
    N->>N: AfterUpdate.Strip, CleanUpAfterUpdate(pid)
    N->>N: espera a que v1 termine, borra los archivos .old
```

## El lado de la release (lo que espera este módulo)

`release.yml` publica, para cada tag `vMAJOR.MINOR.PATCH` (opcionalmente con un `-sufijo`, que la convierte en
prerelease):

| Asset | Contenido |
|---|---|
| `earshot-win-x64.exe` | la línea de comandos (`UpdateService.AssetName`) |
| `earshot-win-x64.exe.sha256` | `<64 lowercase hex>  earshot-win-x64.exe` (`ChecksumAssetName`) |
| `earshot-app-win-x64.exe` | la app (`AppAssetName`) |
| `earshot-app-win-x64.exe.sha256` | su checksum (`AppChecksumAssetName`) |
| `earshot-setup.exe` (+ `.sha256`) | el instalador; la autoactualización no lo usa |

La línea del checksum la escribe PowerShell en el job de release:
`"$hash  earshot-win-x64.exe" | Set-Content -NoNewline -Encoding ascii ...`, la misma disposición que la
herramienta Unix `sha256sum` (hash, dos espacios, nombre del archivo). Ver
[CI y release](../05-operations/02-ci-and-release.md).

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

`UpdateInfo` es "una release más nueva": su versión analizada, el texto del tag, de dónde descargar la CLI y
(opcional) su checksum, la página web de la release y (opcional) la app y su checksum.

`InstallResult` es lo que devuelve `Install`. `HashMismatch` está declarado pero **nunca se devuelve**: un hash
incorrecto se detecta antes, en `DownloadAsync`, que lanza `InvalidDataException`. (En los hallazgos: valor
muerto.)

## UpdateService

Archivo: [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs)

### Construcción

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

Los dos parámetros existen para las pruebas: un `HttpMessageHandler` falso y un `earshot.exe` temporal. En
producción, `DetectSelfUpdatableExecutable` decide si este proceso puede actualizarse solo:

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

- Con `dotnet run`, el proceso es `dotnet.exe`: no hay autoactualización.
- La salida de un `dotnet build` normal tiene `earshot.exe` **y** `earshot.dll` (el exe es un pequeño lanzador
  de la dll). Reemplazar solo el exe la rompería, así que: no hay autoactualización. Solo cumple el requisito el
  `earshot.exe` single-file publicado (todo dentro de un solo archivo; ver
  [Publicación .NET](../02-fundamentals/06-dotnet-publishing.md)).
- El archivo tiene que llamarse `earshot.exe`. El README pide a quien descarga el asset tal cual que los "save
  them as `earshot.exe` and `earshot-app.exe`" (los guarde como `earshot.exe` y `earshot-app.exe`); un archivo
  que se queda como `earshot-win-x64.exe` no puede actualizarse solo.

`AppPath` es `earshot-app.exe` en la misma carpeta, cuando existe: "the Earshot app installed next to the
command line, updated with it" (la app de Earshot instalada junto a la línea de comandos, actualizada con ella).

El `HttpClient` por defecto:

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

- `AllowAutoRedirect`: el `browser_download_url` de GitHub responde con una redirección a su host de
  almacenamiento.
- `PooledConnectionLifetime = 5 min`: un cliente de larga duración vuelve a resolver el DNS de vez en cuando
  (una trampa clásica de `HttpClient` en clientes que se mantienen durante horas, como el bucle del grabador).
- `Timeout = 10 min`: cubre una descarga lenta de un archivo de ~100 MB.
- `User-Agent: Earshot/<version>`: la API de GitHub **rechaza las solicitudes sin User-Agent**.
- `Accept: application/vnd.github+json`: el media type que documenta la API REST de GitHub.

### `CheckAsync` — preguntar a GitHub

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

| Ajuste | Endpoint | Lo que devuelve GitHub |
|---|---|---|
| `Updates.IncludePrereleases = false` (por defecto) | `GET /repos/{owner}/{repo}/releases/latest` | Una release: la más reciente que no es ni borrador (draft) ni prerelease |
| `true` | `GET /repos/{owner}/{repo}/releases?per_page=15` | Las 15 releases más recientes, prereleases incluidas |

`404 Not Found` significa "todavía no hay ninguna release (que cumpla los requisitos)" y no es un error.
Cualquier otro fallo (`403` por límite de tasa, `5xx`, sin red) lanza `HttpRequestException` desde
`EnsureSuccessStatusCode`; los llamadores lo registran en el log o lo muestran. Las llamadas sin autenticar a la
API de GitHub están limitadas por dirección IP; una llamada cada 6 horas está muy por debajo de cualquier
límite.

Solo se leen cinco campos JSON, mediante dos pequeñas clases `internal`:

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

(Aquí se muestran con los atributos en una sola línea; en el archivo cada atributo está en su propia línea.)

### `SelectUpdate` — elegir la release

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

Una release solo es candidata si:

1. no es un borrador;
2. no es una prerelease, salvo que se hayan pedido prereleases;
3. su tag se puede analizar como versión (`AppInfo.TryParseVersion`: `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc`;
   `garbage` no);
4. tiene el asset `earshot-win-x64.exe` (una release que todavía se está subiendo, o una rota, se omite);
5. su versión es **estrictamente mayor** que la nuestra, y mayor que la mejor encontrada hasta ese momento.

Gana la candidata más nueva, sea cual sea el orden en que GitHub las liste. El asset de la app es opcional y, en
este punto, los checksums también (`Find` devuelve `null` cuando no están): la descarga rechaza un archivo sin checksum. La prueba `Picks_the_newest_eligible_release` le pasa
seis releases: una normal, una prerelease, una normal más nueva, un borrador, una sin el asset y una con un tag
basura, y espera la normal más nueva (`1.1.0`).

La comparación es la de `System.Version`, y `TryParseVersion` **descarta** el sufijo de prerelease:
`1.2.3-beta.1` y `1.2.3` se convierten las dos en `1.2.3`. Ver
[Versionado semántico](../08-concepts/semantic-versioning.md) para lo que eso significa (en resumen: a un
usuario en `1.2.3-beta.1` con las prereleases activadas no se le ofrecería `1.2.3`, que es "igual"). Con el
valor por defecto (prereleases desactivadas), un usuario estable nunca ve una prerelease.

### `DownloadAsync` — la CLI y, si se puede, la app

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

1. La nueva CLI se guarda **junto a la que está en ejecución** como `earshot.exe.new`. La misma carpeta
   significa el mismo volumen, así que el cambio de nombre posterior es un `File.Move` instantáneo y atómico, no
   una copia.
2. Un fallo aquí lanza una excepción: no hay actualización.
3. La app solo se descarga si está instalada junto a la CLI (la prueba
   `Without_the_app_installed_only_the_command_line_is_downloaded` comprueba que ni siquiera se envía una
   solicitud para la app).
4. Un fallo de la app **se registra y se ignora**: la actualización de la CLI sigue adelante y la app conserva
   su versión. Commit `5e3d116`: "A failed app download never blocks the command line's update" (una descarga
   fallida de la app nunca bloquea la actualización de la línea de comandos). La app funciona con un grabador
   más nuevo (prueba `A_bad_app_download_never_blocks_the_command_line_update`).

`DownloadFileAsync` hace la parte delicada:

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

Línea a línea:

1. **Solo HTTPS**, para el asset y para el checksum. Un checksum obtenido por HTTP sin cifrar podría
   reemplazarlo, junto con el archivo, cualquiera que esté en la ruta de red, lo que haría inútil la
   comprobación (prueba `Rejects_a_checksum_that_is_not_fetched_over_https`).
2. Borra un `.new` que haya quedado de un intento interrumpido.
3. **Primero el checksum.** Obtiene el pequeño archivo `.sha256` y lo analiza *antes* de descargar 100 MB. El
   commit `babb5a0` ("a published checksum that cannot be read, or is not served over HTTPS, stops the update
   instead of skipping the check") hizo fatal un checksum ilegible: antes, una página HTML de límite de tasa
   servida en lugar del checksum habría desactivado la verificación sin hacer ruido. La prueba
   `Rejects_a_download_whose_published_checksum_cannot_be_read` cubre `not a hash`, un archivo vacío y
   `<html>Rate limit exceeded</html>`.
4. `HttpCompletionOption.ResponseHeadersRead`: vuelve en cuanto llegan los encabezados, para que el cuerpo se
   pueda transmitir por streaming en lugar de cargarse en memoria.
5. **Límite de tamaño, dos veces.** Si el servidor anuncia más de 512 MB (`Content-Length`), se detiene ya. Si no
   anuncia un tamaño, o miente, `HashedDownload` se detiene en 512 MB mientras lee.
6. Descarga con `FileMode.CreateNew`: falla si el archivo existe (se acaba de borrar; si ha vuelto, otra cosa lo
   está escribiendo). Prueba `A_file_that_must_be_new_is_never_overwritten`.
7. Compara los hashes ignorando mayúsculas; si no coinciden, borra el archivo y lanza una excepción. Todavía no
   se reemplazó nada: el programa en ejecución queda intacto (prueba
   `Rejects_a_download_whose_checksum_does_not_match`).

> ⚠️ **Cuidado.** Cuando una release **no** tiene asset `.sha256`, `checksum` es `null` y no se descarga nada: la
> actualización se rechaza, como la que tiene un checksum ilegible (prueba
> `Rejects_a_release_without_a_checksum_before_downloading_it`). Hasta la `v0.1.46` se instalaba sin
> verificación. Todas las releases que construye `release.yml` publican los checksums, así que esto solo importa
> para una release hecha a mano: publica los archivos `.sha256` con ella.

`ParseChecksum` acepta la salida de `sha256sum`:

```csharp
internal static string? ParseChecksum(string text)
{
    var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
}
```

Divide por cualquier espacio en blanco (separadores `null`), toma la primera palabra, la acepta solo si son
exactamente 64 dígitos hex (256 bits), y la pasa a minúsculas.

> 💡 **Analogía.** El archivo `.sha256` es el peso impreso en un paquete sellado. Si el paquete que recibes pesa
> distinto, se agregó o se quitó algo por el camino. Dónde deja de funcionar: la etiqueta impresa viene de la
> misma tienda que el paquete. Si alguien se apoderó de la tienda (la propia release de GitHub), imprime una
> etiqueta que coincide. El hash protege contra la corrupción y la manipulación *en tránsito*; no demuestra
> *quién* construyó el archivo. Ese es el trabajo de la [firma de código](../08-concepts/code-signing.md).

### `Install` y `Swap` — reemplazar un ejecutable en ejecución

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

Primero la CLI; si eso funcionó, la app (`InstallApp`). Lo que se devuelve es el resultado de la CLI: la app es
"si se puede". El commit `640452d` ("the command line and the app are put in place by one swap that rolls back")
dio a los dos el mismo `Swap`:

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

1. **Rechaza los enlaces.** Si alguno de los archivos es un enlace simbólico (o una junction), no hace nada.
   Renombrar un enlace mueve el enlace, no su destino; y seguir un enlace plantado podría hacer que el
   actualizador sobrescribiera un archivo en otro sitio.
2. **Espera al antivirus.** Un `.exe` recién descargado a menudo lo abre en exclusiva un escáner en tiempo real
   durante un momento. `WaitUntilReadable` intenta abrirlo con `FileShare.None` hasta 5 veces, con 1 segundo de
   separación, y después sigue de todos modos (el movimiento fallará si sigue bloqueado, y la marcha atrás se
   ocupa de ello).
3. **Elige un nombre `.old` libre** (más abajo).
4. **Aparta el exe en ejecución renombrándolo.** Windows prohíbe borrar o sobrescribir la imagen de un proceso
   en ejecución (el archivo está mapeado en memoria), pero permite renombrarlo dentro del mismo volumen: el
   proceso sigue ejecutándose desde el mismo archivo con su nuevo nombre.
5. **Mueve el archivo nuevo a su sitio.** Si eso falla, **da marcha atrás**: vuelve a renombrar el `.old` y
   relanza la excepción. El programa instalado nunca se queda sin archivo (prueba
   `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated`, donde un "análisis
   del antivirus que nunca termina" retiene el archivo `.new` de la app).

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

El commit `46248a5`, "Let a second update install while the previous ".old" is still running", cuenta por qué
existe este bucle:

> Installing renames earshot.exe to earshot.exe.old. If the app had already been updated once without a
> restart, that ".old" is the image of the running process, Windows refuses to delete it, and the next install
> failed with "Cannot create a file when that file already exists" [...]. The replaced executable now goes to
> ".old2", ".old3"... when ".old" is locked, and start-up cleanup removes every ".old<n>" it can.

(Instalar renombra earshot.exe a earshot.exe.old. Si la app ya se había actualizado una vez sin reiniciar, ese
".old" es la imagen del proceso en ejecución, Windows se niega a borrarlo, y la siguiente instalación fallaba con
"Cannot create a file when that file already exists" [...]. Ahora el ejecutable reemplazado va a ".old2",
".old3"... cuando ".old" está bloqueado, y la limpieza del arranque quita todos los ".old<n>" que puede.)

Prueba `.old`: lo borra si puede; si ya no está, lo usa. Si está bloqueado (una imagen en ejecución), prueba
`.old2`, y así sucesivamente. Después de 50 intentos devuelve `.old50` aunque exista, y el `File.Move` fallará y
se informará: una parada de seguridad en lugar de un bucle infinito. La prueba
`A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` simula la imagen en ejecución con
un `FileStream` abierto.

`InstallApp` repite el cambio para `earshot-app.exe` cuando existe `earshot-app.exe.new`, registrando el error en
el log y borrando el archivo `.new` ante cualquier fallo. Una ventana de la app abierta sigue ejecutándose desde
`earshot-app.exe.old`; el comentario de la clase dice que "reopens itself as the new one when it sees the newer
recorder" (se vuelve a abrir como la nueva cuando ve el grabador más nuevo; ver [La app](#3-desde-la-app)).

### `Restart` y el acuerdo de `--after-update`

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

- `_executablePath` es `...\earshot.exe`, que **ahora es la versión nueva**.
- Dos modos. El grabador en segundo plano pasa `hiddenEnvironment = { EARSHOT_BACKGROUND = "1" }`: sin shell,
  sin ventana, y con la variable que le dice a `RunCommand` "eres el grabador invisible". Un grabador de consola
  pasa `null`: se inicia mediante el shell, así que recibe una ventana de consola propia.
- Los mismos argumentos que antes (p. ej. `run --background`), más `--after-update <nuestro pid>`.

Al otro lado, las primerísimas líneas de `Program.cs`:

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

`AfterUpdate.Strip` quita el marcador para que Spectre.Console nunca vea una opción que no conoce (analiza de
forma estricta desde el commit `95406e0`):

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

`null` = sin marcador; `0` = marcador sin un pid válido; si no, el pid. Luego:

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

1. Espera hasta 15 s a que termine el proceso antiguo: mientras se ejecuta, su imagen (`earshot.exe.old`) no se
   puede borrar. `GetProcessById` lanza `ArgumentException` cuando el proceso ya no existe.
2. Borra todos los `.old`/`.oldN` que se puedan borrar, y cualquier `.new` que haya quedado.
3. Lo mismo para la app, salvo que un `.old` que todavía usa una ventana de la app abierta se queda (está
   bloqueado) hasta la siguiente limpieza.

`CleanUpOldVersion` (en cada arranque normal, tanto de la CLI como de la app) solo ejecuta `DeleteOldVersions`
para el ejecutable en marcha. Deja a propósito los `.new` en paz: puede haber una descarga en curso en el
grabador (prueba `Startup_cleanup_removes_only_the_previous_version`).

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

Se borran `earshot.exe.old`, `.old2`, `.old3`; `earshot.exe.older` (que no es nuestro) no. Los que están
bloqueados los omite sin ruido `SafeFile.TryDelete`, y se reintentan en el siguiente arranque.

## Las tres formas en que ocurre una actualización

### 1. Automáticamente, en el grabador

`RunCommand.UpdateLoopAsync` se ejecuta junto al motor en el proceso del grabador:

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

- No hace nada en absoluto si `AutoCheck` está desactivado, si el build no puede actualizarse solo, o si no se
  puede analizar nuestra propia versión.
- **Primera comprobación 1 minuto después del arranque** (`FirstUpdateCheckDelay`), no de inmediato: el arranque
  (al iniciar sesión) ya está bastante ocupado.
- **Instalación automática desactivada: solo avisa.** `publish` entrega la versión a `StatusSnapshot.AvailableUpdate`, y la
  app muestra un banner con el botón *Actualizar* (lo mismo que *Buscar actualizaciones*). Con ella activada, `publish` recibe null.
- **Primero descargar, después esperar.** La descarga ocurre en cuanto se encuentra una actualización, incluso
  durante una reunión (solo usa la red y el disco). El *reinicio* espera hasta que `engine.IsBusy` sea false,
  comprobado cada 10 s.
- `RecordingEngine.IsBusy` es true "while a meeting is being recorded or sessions wait for / undergo
  transcription" (mientras se graba una reunión o hay sesiones esperando o pasando por la transcripción); en el
  modo `Continuous`, los fragmentos de grabación no cuentan, porque si no ese modo nunca se actualizaría; el
  fragmento interrumpido se reanuda después del reinicio.
- Luego: fija el `RestartRequest.Pending` estático y cancela todo el grabador. Todo se apaga con normalidad
  (grabaciones finalizadas, icono junto al reloj quitado). `UpdateLoopAsync` no puede reiniciar el proceso por
  sí mismo: primero hay que liberar el bloqueo y el icono junto al reloj.
- Cualquier fallo es un aviso (warning); el bucle duerme `CheckIntervalHours` y lo vuelve a intentar.

Como el bucle lee `options.Updates` y esa sección nunca se reemplaza con la recarga en caliente, todos los ajustes
`Updates.*` solo se aplican al reiniciar (ver [Configuración](core-configuration.md#liveconfig)).

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

Después de que `app.RunAsync` vuelve y `EngineControl.Release()` ha liberado el bloqueo, `Program.cs` actúa en
consecuencia:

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

La instalación ocurre **después** de que el grabador se detuvo y **antes** de que arranque el nuevo proceso.
Fíjate en que el reinicio ocurre incluso cuando `Install` falló: entonces vuelve a arrancar la versión *antigua*
(sigue siendo `earshot.exe`), lo que mantiene a Earshot grabando; el fallo queda en el log.

### 2. `earshot update`

`UpdateCommand` hace los mismos pasos de forma interactiva: imprime la versión actual, comprueba (con un
spinner), imprime la nueva versión y su página de release, se detiene ahí con `--check`, se niega con educación
si `CanSelfUpdate` es false ("running from source"), descarga con una barra de progreso
(`task.MaxValue = total` en cuanto se conoce el tamaño) e instala con `Install`. **No** espera a que esté
inactivo y **no** reinicia nada: solo cambia los archivos, lo que es seguro incluso mientras el grabador está en
marcha (el grabador sigue ejecutándose desde `earshot.exe.old`). Termina con "A running 'earshot run' switches
to it on its next restart."

### 3. Desde la app

`AppUpdater` es una clase estática de la app:

```csharp
internal static readonly (DateTime Written, long Length)? StartedFrom = Stamp();

public static Task<UpdateInfo?> CheckAsync(string cli, UpdateOptions updates) =>
    new UpdateService(executablePath: cli).CheckAsync(
        updates.Repository, updates.IncludePrereleases, AppInfo.ParsedVersion ?? new Version(0, 0), CancellationToken.None);

public static Task<bool> InstallAsync(EngineClient engine) => Task.Run(() => engine.RunCli("update"));
```

- **Comprueba** dentro del proceso, usando el `UpdateService` de Core (se compara la versión de la app; la app y
  la CLI comparten número de versión porque se publican juntas).
- **Instala** ejecutando `earshot update` oculto y esperando (como mucho 10 minutos, en `EngineClient.RunCli`).
  La app nunca reemplaza archivos por sí misma: la CLI sabe cómo reemplazar los dos programas. Commit
  `e6dd80a`: "updating from the window goes through AppUpdater, the command line runs through EngineClient".

`MainViewModel.CheckUpdates` decide entonces qué hacer con el grabador: si está en marcha y **no está ocupado**
(`EngineClient.IsBusy`: grabando, transcribiendo o con cola), lo reinicia ya (`Engine.Restart` = detener +
iniciar); si está ocupado, muestra el aviso de "actualizar más tarde" ("Actualizado. Earshot se reinicia con la
nueva versión cuando termine la reunión actual."): tomará la nueva versión en su próximo reinicio. Por último
lanza `RestartAppRequested`, y la ventana se vuelve a abrir desde la ruta instalada.

La ventana también detecta las actualizaciones hechas por *otro* (la autoactualización del propio grabador):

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

El grabador publica su versión en su archivo de estado. Cuando es más nueva que esta ventana, la ventana solo se
vuelve a abrir si el archivo de la app en disco **cambió** desde que arrancó la ventana (otra fecha de escritura
u otro tamaño). El comentario explica por qué una marca y no una versión: "Its version cannot be read from here:
Windows answers with the version of the image this window runs, even once an update replaced the file; a
different file is enough." (Su versión no se puede leer desde aquí: Windows responde con la versión de la imagen
que ejecuta esta ventana, incluso después de que una actualización haya reemplazado el archivo; basta con que
sea un archivo distinto.) `MainViewModel` lee `AppUpdater.StartedFrom` en su constructor ("read the app file's
stamp now, before any update can replace it": lee ya la marca del archivo de la app, antes de que ninguna
actualización pueda reemplazarlo). Si el grabador se actualizó pero la app no (sin asset de la app, descarga
fallida), la marca no cambia y la ventana no se queda reabriéndose en bucle.

## HashedDownload

Archivo: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) — la clase se documenta por
completo aquí; [Helpers compartidos](core-shared.md#hasheddownload) tiene una entrada breve.

> "Guarda una descarga en un archivo de un megabyte en un megabyte mientras calcula su SHA-256: el único bucle
> de las descargas de los modelos, CUDA, llama.cpp y las actualizaciones. Cada llamador conserva sus propias
> reglas (el hash que espera, un archivo ".partial", un límite de tamaño)."

El commit `bfa24af` ("one download loop with SHA-256 for the models, CUDA, llama.cpp and updates") reemplazó
cuatro copias de este bucle.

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

1. `IncrementalHash` calcula el SHA-256 **mientras** pasan los bytes: no hay una segunda lectura de un archivo
   de 1 GB. Ir pasándole trozos con `AppendData` da exactamente el mismo hash que calcular el hash del archivo
   entero de una vez.
2. `ToFileAsync` abre el archivo con el `FileMode` del llamador (`CreateNew` para las actualizaciones, `Create` para
   CUDA y los detalles), `FileShare.None` (nadie lee un archivo escrito a medias), un buffer de 1 MB y `useAsync: true` (E/S
   superpuesta, así que ningún thread queda bloqueado esperando al disco). `ToStreamAsync` escribe en un archivo ya
   abierto, desde donde está: así continúa `ModelDownloader` una descarga interrumpida.
3. Lee hasta 1 MB cada vez. `ReadAsync` puede devolver menos bytes; `received` cuenta lo que llegó de verdad. El
   `ReadAsync` privado da 60 segundos a cada lectura (`StallTimeout`, un token vinculado con `CancelAfter`): cuando no
   llega nada, o se corta la conexión, lanza `DownloadInterruptedException`. Sin eso, una conexión muerta en silencio se
   quedaría colgada para siempre.
4. **El límite se comprueba antes de escribir** el trozo que lo cruza, así que el archivo nunca supera
   `maxBytes` (prueba `Stops_before_writing_past_the_limit`). El llamador elige la excepción (`tooLarge`).
5. Calcula el hash, escribe, informa del progreso (bytes hasta el momento).
6. Devuelve la cantidad de bytes y el hash en **hex en minúsculas** (`Convert.ToHexStringLower`).

Qué hace cada llamador con el resultado:

| Llamador | Modo | Comprobaciones |
|---|---|---|
| `UpdateService.DownloadFileAsync` | `CreateNew` | límite de 512 MB; hash = `.sha256` publicado |
| `CudaRuntime` | `Create` | hash = `package.Sha256` fijado |
| `DetailsSetup` (llama.cpp) | `Create` | tamaño = el esperado; hash = `file.Sha256` fijado |
| `ModelDownloader` (modelos Whisper, de diarización y de lenguaje) | `ToStreamAsync`, a un `.partial` abierto | tamaño = `Content-Length`; el hash del trozo se **descarta** (`var (received, _)`): un modelo de lenguaje se comprueba entero al final (`CheckAsync`) |

```csharp
public static HttpClient CreateClient()
{
    var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
    return client;
}
```

El cliente para las descargas grandes (modelos, CUDA, llama.cpp) **no tiene timeout**: un modelo de 3 GB en una
línea lenta puede tardar más que cualquier límite fijo. Lo que tiene límite es el silencio (60 segundos sin un byte,
más arriba); la cancelación va por el `CancellationToken`. El
actualizador usa en cambio su propio cliente (timeout de 10 minutos, encabezados de GitHub).

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| No hay red, o GitHub está caído | `HttpRequestException`; el bucle registra "Update check failed" y lo reintenta pasadas `CheckIntervalHours`; `earshot update` imprime el error y termina con 1; la app muestra "update.check.failed". |
| GitHub limita la tasa de la solicitud (403) | Igual que arriba: `EnsureSuccessStatusCode` lanza una excepción. |
| El repositorio todavía no tiene ninguna release | `404` → `null` → "You have the latest version." (en la app, "Ya tienes la versión más reciente."). |
| La release más nueva no tiene `earshot-win-x64.exe` | Se omite; todavía se puede ofrecer una release anterior que cumpla los requisitos. |
| La descarga está corrupta o manipulada | Los hashes no coinciden → `.new` borrado, `InvalidDataException`; el programa instalado queda intacto. |
| El archivo `.sha256` es una página HTML de error | `ParseChecksum` → `null` → `InvalidDataException`: la actualización se detiene (desde `babb5a0`). |
| La release no tiene archivo `.sha256` | `InvalidDataException` antes de descargar nada: la actualización se rechaza. Sin el `.sha256` de la app, solo la app se queda en su versión. |
| Un antivirus retiene el archivo nuevo | `WaitUntilReadable` espera hasta 5 s; si el movimiento sigue fallando, se deshace el cambio de nombre y el resultado es `Failed`. |
| `earshot.exe.old` todavía está en ejecución (segunda actualización sin reiniciar) | El archivo antiguo va a `.old2` (`FreeOldPath`). |
| Se está grabando una reunión cuando se encuentra una actualización | Se descarga ya; el reinicio espera a que `IsBusy` sea false (consultas cada 10 s). |
| Una reunión empieza entre la última comprobación de `IsBusy` y la cancelación | La ventana es el tiempo de fijar un campo estático y cancelar un token; una sesión que acaba de empezar se termina por el camino de apagado normal, como cualquier parada. (Lectura del código; no está probado.) |
| La instalación falla después de que el grabador se detuvo | Se reinicia la versión antigua (el reinicio es incondicional); el fallo queda en el log. |
| La descarga de la app falla | Se registra; la CLI se actualiza; la app se queda en su versión y sigue funcionando con el nuevo grabador. |
| La app se actualizó con `earshot update` mientras el grabador está ocupado | Los archivos se cambian; la app dice que el grabador cambiará más tarde; el grabador ejecuta la versión antigua hasta su próximo reinicio. |
| `earshot.exe` es un enlace simbólico | `Swap` se niega (`Failed`). |
| Se ejecuta con `dotnet run` | `CanSelfUpdate` es false; `earshot update` dice "This build cannot update itself"; el bucle no hace nada. |
| El proceso antiguo no termina en 15 s | `CleanUpAfterUpdate` sigue adelante; su archivo `.old` sigue bloqueado y se borra en un arranque posterior. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Validación | ¿En caliente? | Efecto |
|---|---|---|---|---|
| `Updates.AutoCheck` | `true` | — | reinicio | Si se ejecuta o no el bucle de actualización |
| `Updates.AutoInstall` | `false` | — | reinicio | Descarga e instala (si no, registra "Version X is available" y la ofrece en el banner de la app) |
| `Updates.CheckIntervalHours` | `6` | 1–720 | reinicio | Tiempo de espera entre comprobaciones |
| `Updates.IncludePrereleases` | `false` | — | reinicio | `releases?per_page=15` en lugar de `releases/latest`; las prereleases pasan a ser candidatas |
| `Updates.Repository` | `altair-sossai/earshot` | `owner/name` | reinicio | Dónde buscar |

El asistente solo pregunta "Install updates automatically?" y activa `AutoCheck` siempre que `AutoInstall` está
activado.

## Pruebas

| Clase de prueba (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `UpdateServiceTests` ([UpdateServiceTests.cs](../../../../tests/Earshot.Tests/Updates/UpdateServiceTests.cs)) | `Picks_the_newest_eligible_release` | se omiten los borradores, las prereleases (desactivadas), el asset ausente y los tags incorrectos; gana la más nueva |
| | `Prereleases_only_when_opted_in` | se elige una prerelease cuando están permitidas |
| | `No_update_when_current_is_newest` | versión igual → `null` |
| | `Parses_versions` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abcdef` → `1.2.3` |
| | `Parses_sha256sum_output` | hash en mayúsculas + nombre de archivo → hash en minúsculas; basura → `null` |
| | `Downloads_verifies_and_installs_with_rename` | `.new` → cambio → `.old` guarda el contenido antiguo → la limpieza lo borra |
| | `Rejects_a_download_whose_checksum_does_not_match` | `InvalidDataException`, ningún `.new`, el exe antiguo intacto |
| | `Rejects_a_download_whose_published_checksum_cannot_be_read` | no es un hash / vacío / página HTML → rechazado |
| | `Rejects_a_release_without_a_checksum_before_downloading_it` | sin asset `.sha256` → rechazada, no se solicita nada |
| | `Rejects_a_checksum_that_is_not_fetched_over_https` | checksum `http://` → `InvalidOperationException` |
| | `Startup_cleanup_removes_only_the_previous_version` | `.old` borrado, `.new` conservado |
| | `A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` | se usa `.old2`; el `.old` bloqueado sobrevive a la limpieza; `.older` nunca se toca |
| | `The_app_next_to_the_command_line_is_updated_with_it` | los dos archivos se descargan, se verifican y se cambian |
| | `A_bad_app_download_never_blocks_the_command_line_update` | checksum de la app manipulado → la CLI se instala igualmente |
| | `An_app_without_a_checksum_keeps_its_version_and_the_command_line_is_still_updated` | app sin checksum → la app no se descarga, la CLI se instala igualmente |
| | `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated` | marcha atrás del cambio de la app |
| | `Without_the_app_installed_only_the_command_line_is_downloaded` | ninguna solicitud para el asset de la app |
| | `Running_from_source_cannot_self_update` | `Install` → `Unsupported` |
| `AfterUpdateTests` (mismo archivo) | `Strips_the_after_update_marker`, `Leaves_other_arguments_untouched` | el marcador y el pid se quitan; los demás argumentos intactos |
| `HashedDownloadTests` ([HashedDownloadTests.cs](../../../../tests/Earshot.Tests/Updates/HashedDownloadTests.cs)) | `Saves_the_body_and_returns_its_size_and_sha256` | contenido de 2,5 MB: bytes correctos, hash correcto, al menos 3 informes de progreso de como mucho 1 MB cada uno |
| | `Stops_before_writing_past_the_limit` | límite de 1 MB: la excepción del llamador, el archivo nunca por encima del límite |
| | `A_file_that_must_be_new_is_never_overwritten` | `CreateNew` sobre un archivo existente → `IOException`, contenido intacto |
| | `A_download_that_goes_silent_fails_instead_of_hanging` | no llega nada durante el límite → `DownloadInterruptedException` |
| `EngineClientTests` ([EngineClientTests.cs](../../../../tests/Earshot.App.Tests/EngineClientTests.cs)) | (con `CmdEngine`) | `AppUpdater.InstallAsync` ejecuta `earshot update` e informa de su fallo |

Las pruebas del servicio nunca tocan la red: un `StubHandler` o un `RoutingHandler` (`HttpMessageHandler`
personalizado) responde a cada solicitud desde la memoria, calculando valores SHA-256 reales para los archivos de
checksum.

## Autoevaluación

1. ¿Por qué `Swap` renombra el `earshot.exe` en ejecución en lugar de sobrescribirlo?
   <details><summary>Respuesta</summary>Windows no permite borrar ni escribir un archivo que es la imagen de un
   proceso en ejecución, pero sí permite renombrarlo dentro del mismo volumen. El proceso sigue ejecutándose
   desde el archivo renombrado, y el archivo nuevo puede tomar el nombre original.</details>
2. ¿Qué problema resolvió el commit `46248a5`, y cómo?
   <details><summary>Respuesta</summary>Una segunda actualización sin reiniciar fallaba porque
   <code>earshot.exe.old</code> seguía siendo la imagen del proceso en ejecución y no se podía borrar. Ahora
   <code>FreeOldPath</code> usa <code>.old2</code>, <code>.old3</code>... y la limpieza del arranque borra todos
   los <code>.old&lt;n&gt;</code> que puede.</details>
3. ¿Por qué el archivo `.sha256` se obtiene *antes* que el ejecutable, y por qué los dos tienen que ir por HTTPS?
   <details><summary>Respuesta</summary>Obtenerlo primero significa que un checksum incorrecto o ilegible detiene
   la actualización antes de una descarga grande. Los dos tienen que ir por HTTPS porque un atacante que puede
   cambiar una descarga HTTP sin cifrar en la ruta puede cambiar las dos, lo que dejaría la comparación sin
   sentido.</details>
4. El grabador encuentra una actualización durante una reunión. ¿Qué ocurre, paso a paso, hasta que se ejecuta
   la nueva versión?
   <details><summary>Respuesta</summary>Descarga <code>earshot.exe.new</code> (y el de la app) enseguida, y luego
   consulta <code>engine.IsBusy</code> cada 10 s. Cuando está inactivo, fija <code>RestartRequest.Pending</code>
   y cancela. <code>Program.cs</code> libera el bloqueo, llama a <code>Install</code> (cambio con marcha atrás) y
   luego a <code>Restart</code> con los mismos argumentos, <code>EARSHOT_BACKGROUND=1</code> y
   <code>--after-update &lt;pid&gt;</code>. El nuevo proceso quita el marcador, espera al antiguo y borra los
   archivos <code>.old</code>.</details>
5. ¿Cómo sabe una ventana de la app abierta que debe volver a abrirse como la versión nueva, y por qué no lee la
   versión del archivo?
   <details><summary>Respuesta</summary>El estado del grabador informa de una versión más nueva, y la fecha de
   escritura o el tamaño del archivo de la app instalada difieren de los que tenía cuando arrancó la ventana
   (<code>AppUpdater.AppOnDiskIsNewer</code>). Windows informa de la versión de la imagen que ejecuta la ventana,
   no del archivo reemplazado, así que en su lugar se usa una marca que haya cambiado.</details>
6. ¿Qué descargas usan `HashedDownload` pero no comparan el hash?
   <details><summary>Respuesta</summary>La descarga de los modelos Whisper (<code>ModelDownloader</code>)
   descarta el hash y solo comprueba el tamaño. CUDA, llama.cpp y los modelos de lenguaje comparan con hashes
   fijados; las actualizaciones, con el <code>.sha256</code> publicado.</details>
7. ¿Por qué `DetectSelfUpdatableExecutable` se niega cuando hay un `earshot.dll` junto a `earshot.exe`?
   <details><summary>Respuesta</summary>Eso es un build dependiente del framework, en el que el exe es un
   lanzador de la dll. Reemplazar solo el exe por un build single-file dejaría una pareja que no encaja; solo el
   exe single-file publicado se puede cambiar solo.</details>

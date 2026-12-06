# Versionado semántico

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el versionado semántico (SemVer) escribe una versión como `MAJOR.MINOR.PATCH`, seguida
> opcionalmente de `-prerelease` y `+build`, para que tanto las personas como los programas puedan saber cuál de dos
> versiones es más nueva y, más o menos, cuán grande es el cambio.

## El problema que resuelve

Un programa que se actualiza a sí mismo debe responder a una pregunta muchas veces al día: "¿la versión del servidor
es más nueva que la mía?". Con nombres de versión libres ("Earshot diciembre", "v2-final-corregida") un programa no
puede responderla. Con números sí, pero solo si todos están de acuerdo en qué significan los números y en cómo
compararlos.

Compararlos tampoco es tan obvio como parece. Como **texto**, `"0.1.10"` es *menor* que `"0.1.9"` (porque el
carácter `1` va antes que `9`). Como **versiones**, `0.1.10` es más nueva. Un programa debe comparar las partes como
números, una por una.

## Analogía

> 💡 **Analogía.** Las ediciones de un libro. El número *major* es una nueva edición con capítulos reescritos (puede
> que las notas viejas ya no coincidan con los números de página). El número *minor* es una reimpresión con un
> capítulo añadido (las notas viejas siguen sirviendo). El número *patch* es una reimpresión que solo corrige
> erratas. Un "ejemplar de prensa" (prerelease) se imprime antes de la edición real y va antes que ella, aunque
> tenga el mismo número de edición.
>
> Dónde deja de funcionar: los libros no se comparan solos. Los programas sí, y SemVer tiene reglas precisas para
> los ejemplares de prensa (`1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-beta < 1.0.0`) que un programa simple puede no
> seguir; Earshot es uno de ellos (ver más abajo).

## Cómo funciona

La [especificación SemVer 2.0.0](https://semver.org/) dice:

```
MAJOR.MINOR.PATCH[-PRERELEASE][+BUILD]
  1  .  2  .  3   -beta.1      +sha.5114f85
```

| Parte | Se incrementa cuando... |
|---|---|
| `MAJOR` | haces cambios incompatibles |
| `MINOR` | añades funcionalidad de forma compatible con lo anterior |
| `PATCH` | haces correcciones de bugs compatibles con lo anterior |
| `-PRERELEASE` | (opcional) la versión aún no es estable: `-alpha`, `-beta.2`, `-rc.1` |
| `+BUILD` | (opcional) metadatos de la build, como un id de commit; se **ignoran** al comparar |

Reglas de comparación:

1. Compara `MAJOR`, luego `MINOR`, luego `PATCH`, **como números**: `0.1.9 < 0.1.10 < 0.2.0 < 1.0.0`.
2. Si son iguales, una versión **con** prerelease es **menor** que la que no lo tiene: `1.2.3-beta < 1.2.3`.
3. Dos prereleases se comparan identificador a identificador: `1.2.3-beta.2 < 1.2.3-beta.10 < 1.2.3-rc.1`.
4. Los metadatos de build nunca cambian el orden: `1.2.3+abc` es igual a `1.2.3+def`.

Antes de `1.0.0`, SemVer dice que "cualquier cosa puede cambiar en cualquier momento". Las versiones `0.1.x` de
Earshot están en esa fase: los números suben con cada release, sin promesa de compatibilidad.

### Cómo compara versiones Earshot

Earshot **no** implementa la comparación SemVer completa. Convierte un tag en `System.Version` (que tiene hasta
cuatro partes numéricas: major, minor, build, revision) después de cortar cualquier sufijo:

```csharp
var text = value.Trim().TrimStart('v', 'V');
var end = text.IndexOfAny(['+', '-']);
if (end >= 0)
{
    text = text[..end];
}

if (!System.Version.TryParse(text, out var parsed))
{
    return false;
}
```

(de [`AppInfo.TryParseVersion`](../03-modules/core-shared.md#appinfo))

Un ejemplo completo con la selección de actualizaciones (`UpdateService.SelectUpdate`, que se queda con la release
cuya versión es estrictamente mayor que la nuestra y que la de cualquier otra candidata):

| Nuestra versión | Tag de la release | Analizado | ¿Se ofrece? | SemVer completo diría |
|---|---|---|---|---|
| `0.1.35` | `v0.1.36` | `0.1.36` | sí | más nueva: sí |
| `0.1.9` | `v0.1.10` | `0.1.10` | sí (comparación numérica) | sí |
| `0.1.35` | `v0.1.35` | `0.1.35` | no (igual) | no |
| `0.1.35` | `v0.2.0-beta.1` (prereleases activadas) | `0.2.0` | sí | sí |
| `0.2.0-beta.1` | `v0.2.0` (prereleases activadas) | `0.2.0` | **no** (igual) | **sí**: `0.2.0` es más nueva que su beta |
| `0.2.0-beta.1` | `v0.2.0-beta.2` (prereleases activadas) | `0.2.0` | **no** (igual) | **sí** |

Las dos últimas filas muestran el precio de la simplificación: un usuario que activó las prereleases e instaló una
beta no pasa a la release final del mismo número, ni a la siguiente beta, hasta que se publica un número *mayor*.
Con los ajustes predeterminados (`Updates.IncludePrereleases = false`) Earshot solo le pide a GitHub
`releases/latest`, que nunca devuelve una prerelease, así que los usuarios de la versión estable nunca se encuentran
con este caso.

> ⚠️ **Cuidado.** `System.Version` trata una parte ausente como `-1`: `new Version("1.2") < new Version("1.2.0")`.
> El workflow de release de Earshot solo acepta tags de tres partes, así que nunca compara una versión de dos partes
> con una de tres.

### De dónde viene el número de versión

```mermaid
flowchart LR
    T["git tag v0.1.35"] --> W["release.yml: comprueba ^v[0-9]+\.[0-9]+\.[0-9]+(-...)?$"]
    W --> B["dotnet publish -p:Version=0.1.35"]
    B --> A["[assembly: AssemblyInformationalVersion(0.1.35)]"]
    A --> I["AppInfo.Version = 0.1.35"]
    W --> R["Release de GitHub v0.1.35<br/>(--prerelease si el tag tiene '-')"]
    R --> U["UpdateService lee tag_name"]
```

- El tag es la única fuente de verdad. `release.yml` lo valida con
  `^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$`, quita la `v` y pasa el resto como la propiedad `Version` de MSBuild.
- Un tag con un `-` crea una *prerelease* de GitHub (`gh release create ... --prerelease`).
- El SDK escribe la versión en el ensamblado; `AppInfo.ReadVersion` la vuelve a leer y descarta cualquier `+build`.
- Una build local a la que no se le da versión informa `0.1.0` (`Directory.Build.props`).
- Cuando la CI tiene éxito en `main`, `auto-release.yml` toma el tag `vX.Y.Z` más alto, suma 1 al número de patch
  (`v0.1.35` → `v0.1.36`; `v0.1.0` cuando no hay ninguno), hace push del tag y llama a `release.yml` con él;
  consulta [CI y release](../05-operations/02-ci-and-release.md).

## Dónde aparece en Earshot

| Clase / archivo | Qué hace con las versiones | Enlace |
|---|---|---|
| `AppInfo.Version` / `ParsedVersion` | Lee la versión informativa del ensamblado, sin `+build`; la analiza | [Helpers compartidos](../03-modules/core-shared.md#appinfo) |
| `AppInfo.TryParseVersion` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc` → `System.Version(1, 2, 3)` | [Helpers compartidos](../03-modules/core-shared.md#appinfo) |
| `UpdateService.SelectUpdate` | Salta los borradores, las prereleases (salvo que se activen) y los tags que no se pueden analizar; se queda con la versión más alta por encima de la nuestra | [Actualizaciones](../03-modules/core-updates.md#selectupdate--elegir-la-release) |
| `UpdateService.CreateClient` | Envía `User-Agent: Earshot/<version>` | [Actualizaciones](../03-modules/core-updates.md) |
| `AppUpdater.AppOnDiskIsNewer`, `DashboardWindow.IsOutdated` | Vuelven a abrir una ventana cuando el grabador informa una versión más alta | [Actualizaciones](../03-modules/core-updates.md#3-desde-la-app) |
| `release.yml` | Valida el formato del tag, fija `Version`, marca las prereleases | [CI y release](../05-operations/02-ci-and-release.md) |
| `Directory.Build.props` | `0.1.0` por defecto; no se añade el commit de git a la versión informativa | [Compilar y publicar](../05-operations/01-build-and-publish.md) |

## 🧪 Pruébalo

Mira por qué la comparación de texto está mal y cómo se comportan `System.Version` y el parser de Earshot. Guárdalo
como `ver.cs` y ejecuta `dotnet run ver.cs` (.NET 10 o posterior):

```csharp
Console.WriteLine(string.Compare("0.1.10", "0.1.9", StringComparison.Ordinal) < 0); // True: as text, 10 < 9
Console.WriteLine(new Version("0.1.10") > new Version("0.1.9"));                    // True: as versions
Console.WriteLine(new Version("1.2") < new Version("1.2.0"));                         // True: missing part = -1

static Version? Parse(string tag)
{
    var text = tag.Trim().TrimStart('v', 'V');
    var end = text.IndexOfAny(['+', '-']);
    if (end >= 0) text = text[..end];
    return Version.TryParse(text, out var v) ? v : null;
}

foreach (var tag in new[] { "v0.1.35", "0.2.0-beta.1", "0.2.0+abc", "garbage" })
{
    Console.WriteLine($"{tag,-14} -> {Parse(tag)?.ToString() ?? "(not a version)"}");
}

Console.WriteLine(Parse("0.2.0-beta.1") == Parse("0.2.0")); // True in Earshot; full SemVer says beta < final
```

Comprueba qué versión informa un Earshot instalado (no empieza a grabar):

```powershell
earshot --version
```

## Para profundizar

- 📚 [Semantic Versioning 2.0.0](https://semver.org/): la especificación, con las reglas de precedencia en la
  sección 11.
- 📚 [`System.Version` (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.version): cuatro partes,
  comparación, `-1` para las partes no definidas.
- 📚 [Versioning in .NET (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/versions/) y
  [MSBuild `Version`, `InformationalVersion`](https://learn.microsoft.com/dotnet/standard/assembly/versioning).
- 📚 [GitHub REST API: get the latest release](https://docs.github.com/rest/releases/releases#get-the-latest-release):
  "the most recent non-prerelease, non-draft release" (la release más reciente que no es prerelease ni borrador).
- 📚 [NuGet package versioning](https://learn.microsoft.com/nuget/concepts/package-versioning): una implementación
  completa de SemVer en el ecosistema .NET, para comparar.

## Autoevaluación

1. ¿Por qué `0.1.10` y `0.1.9` deben compararse como números, parte por parte?
   <details><summary>Respuesta</summary>Como texto, carácter a carácter, <code>"1"</code> &lt; <code>"9"</code>, así
   que <code>0.1.10</code> parecería más vieja que <code>0.1.9</code>.</details>
2. En SemVer completo, ¿cuál es más nueva: `1.4.0-rc.1` o `1.4.0`? ¿Y en Earshot?
   <details><summary>Respuesta</summary>SemVer: <code>1.4.0</code> (una prerelease es menor que su release). Earshot:
   son iguales, porque el sufijo se corta antes de comparar.</details>
3. Un usuario de la versión estable usa `0.1.35` con los ajustes predeterminados, y se publica `v0.2.0-beta.1`. ¿Se
   le ofrece?
   <details><summary>Respuesta</summary>No. Con <code>IncludePrereleases = false</code> Earshot le pide a GitHub
   <code>releases/latest</code>, que nunca devuelve una prerelease, y <code>SelectUpdate</code> también salta las
   prereleases.</details>
4. ¿Qué pasa con los metadatos `+build` en Earshot?
   <details><summary>Respuesta</summary><code>Directory.Build.props</code> impide que el SDK añada el commit,
   <code>AppInfo.ReadVersion</code> corta en <code>+</code> de todos modos, y <code>TryParseVersion</code> los
   ignora, en línea con la regla de SemVer de que los metadatos de build no afectan al orden.</details>
5. ¿Dónde se decide el número de versión de una release, y cómo llega a `AppInfo.Version`?
   <details><summary>Respuesta</summary>En el tag de git. <code>release.yml</code> lo valida, quita la
   <code>v</code> y compila con <code>-p:Version=...</code>; el SDK lo escribe en
   <code>AssemblyInformationalVersion</code>, que <code>AppInfo</code> lee en tiempo de ejecución.</details>

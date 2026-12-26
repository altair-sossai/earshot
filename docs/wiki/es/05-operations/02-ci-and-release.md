# CI y release

[← Compilar y publicar](01-build-and-publish.md) · [Inicio](../README.md) · Siguiente: [Instalador →](03-installer.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Desde cero:** [GitHub Actions](../08-concepts/github-actions.md) (workflows, eventos, jobs, runners,
> tokens), [Firma de código](../08-concepts/code-signing.md), [Hash criptográfico](../08-concepts/cryptographic-hash.md)
> y [Versionado semántico](../08-concepts/semantic-versioning.md).

Carpeta: [`.github/workflows/`](../../../../.github/workflows)

```
.github/
├── workflows/
│   ├── ci.yml              ← cada push/PR: restore, build, pruebas, publish de los dos exes, ejecutarlos, generar y probar el instalador
│   ├── auto-release.yml    ← después de que la CI pasa en main: calcula el siguiente tag de patch, lo hace push, llama a release.yml
│   └── release.yml         ← un tag: pruebas, publish, (firma), empaquetado con .sha256, generar el instalador, (firma), release de GitHub
├── ISSUE_TEMPLATE/         ← formularios de reporte de bug y de solicitud de funcionalidad (ver Soporte)
└── pull_request_template.md
.signpath/
├── README.md               ← cómo activar la firma (proyecto de SignPath, secrets, variables)
└── artifact-configurations/
    ├── executables.xml     ← qué firma SignPath en el artifact "unsigned-executables"
    └── installer.xml       ← qué firma SignPath en el artifact "unsigned-installer"
```

| Fuera de los workflows | Papel |
|---|---|
| [`installer/build.ps1`](../../../../installer/build.ps1) | Genera y (en la CI) prueba el instalador ([Instalador](03-installer.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | El consumidor de los assets de la release: `earshot update` y el actualizador automático ([Actualizaciones](../03-modules/core-updates.md)) |
| [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) | Lee la versión que inyectó la release |
| README "Code signing policy", "Building from source" | La descripción pública de las releases y de la firma |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | "Every push to `main` that passes CI is released automatically as the next patch version, so `main` must always be releasable" |

---

## Para qué sirve

Earshot no tiene un responsable de releases ni un día de release. **Cada commit que llega por push a `main` y pasa la
CI se convierte en una release pública unos minutos después**, y cada Earshot instalado la recoge a través de su
actualizador. Eso solo funciona si el pipeline es estricto y automático:

- La CI demuestra que el commit compila, pasa todas las pruebas, se publica, **arranca** y produce un instalador que
  instala y desinstala limpiamente.
- Un workflow aparte etiqueta el commit con la siguiente versión, sin intervención humana.
- El workflow de release genera los archivos **a partir de ese tag**, con la versión **inyectada**, comprueba que los
  archivos informan esa versión, opcionalmente los manda a **firmar**, calcula sus hashes y los publica donde el
  actualizador los busca.

```mermaid
flowchart TD
    P["git push a main"] --> CI["ci.yml<br/>build, pruebas, publish, smoke test, prueba del instalador"]
    PR["pull request"] --> CI
    CI -->|"completed + success + event=push"| AR["auto-release.yml: job tag<br/>calcula vX.Y.Z+1, push del tag"]
    AR -->|"workflow_call (tag)"| REL["release.yml<br/>pruebas, publish -p:Version, ¿firma?, empaquetado, instalador, ¿firma?, hash, gh release"]
    T["git push del tag v0.2.0<br/>(manual)"] -->|"push: tags v*"| REL
    WD["Interfaz de Actions: Run workflow<br/>(entrada tag)"] -->|workflow_dispatch| REL
    REL --> GH[("GitHub Release vX.Y.Z<br/>earshot-win-x64.exe (+.sha256)<br/>earshot-app-win-x64.exe (+.sha256)<br/>earshot-setup.exe (+.sha256)")]
    GH -->|"GET releases/latest"| U["earshot update / actualización automática<br/>en las máquinas de los usuarios"]
```

---

## `ci.yml`, línea por línea

```yaml
name: CI

on:
  push:
    branches: [main]
    paths-ignore: ['**.md', 'LICENSE']
  pull_request:
    branches: [main]
  workflow_dispatch:
```

**Disparadores.**

- `push` a `main`, **excepto** cuando todos los archivos cambiados coinciden con `**.md` o `LICENSE`. Un commit que
  solo edita el README, los manuales de uso o esta wiki no ejecuta la CI y, por lo tanto (ver abajo), **no se
  publica**. La documentación no necesita una nueva versión del programa.
- `pull_request` hacia `main`: se comprueba cada PR. Aquí no hay `paths-ignore`, así que un PR solo de documentación
  igual ejecuta la CI.
- `workflow_dispatch`: un botón "Run workflow" en la pestaña Actions, para volver a ejecutar a mano.

```yaml
concurrency:
  group: ci-${{ github.ref }}
  cancel-in-progress: true
```

**Concurrencia.** Las ejecuciones con el mismo `group` no pueden correr al mismo tiempo. El grupo es por ref
(`refs/heads/main`, `refs/pull/12/merge`...). Con `cancel-in-progress: true`, un push nuevo **cancela** la ejecución
de la CI que sigue en curso para el push anterior en la misma branch. En `main`, una ejecución cancelada termina como
`cancelled`, no como `success`, así que nunca se publica; la ejecución más nueva incluye sus cambios de todos modos.

```yaml
permissions:
  contents: read
```

**Permisos.** El `GITHUB_TOKEN` automático de este workflow solo puede leer el repositorio. La CI nunca necesita
escribir; un paso de build comprometido (un paquete malicioso, por ejemplo) no puede hacer push de código ni de tags
con él.

```yaml
jobs:
  build:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v5

      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x
```

Un único job en un runner **Windows** alojado por GitHub (Earshot es solo para Windows; el código de WPF y de WASAPI
lo necesita). `checkout@v5` y `setup-dotnet@v5` son las versiones de estas actions para Node 24 (commit `58442cb`,
02/12/2026). `11.0.x` instala el patch más reciente del SDK de .NET 11.

```yaml
      - name: Restore
        run: dotnet restore Earshot.slnx

      - name: Build
        run: dotnet build Earshot.slnx -c Release --no-restore

      - name: Test
        run: dotnet test Earshot.slnx -c Release --no-build --logger "trx;LogFileName=results.trx"
```

Restore una vez, build una vez (las advertencias son errores), pruebas sobre los binarios ya compilados
(`--no-build`). El logger `trx` escribe un archivo de resultados de pruebas (el formato XML de Visual Studio) en la
carpeta `TestResults` de cada proyecto de pruebas; el workflow no lo sube, así que solo sirve al depurar una
ejecución.

```yaml
      - name: Publish (smoke test)
        run: dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish

      - name: Publish the app (smoke test)
        run: dotnet publish src/Earshot.App/Earshot.App.csproj -c Release -r win-x64 --self-contained -o publish-app
```

**Publica los dos ejecutables exactamente como lo haría una release** (trimming, single-file, ReadyToRun). Las
pruebas corren sobre builds normales, sin trimming; solo un publish real puede mostrar que el trimming quitó algo o
que la publicación single-file falla. La versión es la predeterminada, `0.1.0`.

```yaml
      - name: Run the published executable
        shell: pwsh
        run: |
          ./publish/earshot.exe --version
          ./publish/earshot.exe models list
          if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

**Smoke test.** Un smoke test responde una sola pregunta: "¿arranca, al menos?". `--version` y `models list` cargan
la configuración, el catálogo de modelos y las tablas de Spectre.Console: suficiente para detectar un tipo eliminado
por el trimming o una biblioteca nativa que falta al arrancar. `$LASTEXITCODE` es, en PowerShell, el código de salida
del último comando nativo; la comprobación explícita hace fallar el paso cuando falla `models list`.

```yaml
      - name: Build and test the installer
        shell: pwsh
        run: ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version (./publish/earshot.exe --version).Trim() -Out installer-out/earshot-setup.exe
```

Genera `earshot-setup.exe` a partir de los dos archivos publicados, con la versión que informa el exe. En la CI
(`$env:CI = 'true'` en los runners de GitHub), `build.ps1` además **lo instala en silencio en una carpeta temporal,
comprueba la versión instalada, la entrada de desinstalación, el PATH y el acceso directo del menú Inicio, lo
desinstala y comprueba que todo desapareció y que el PATH quedó exactamente como antes**
([Instalador](03-installer.md#el-modo--test-que-usa-la-ci)). Lo agregó el commit `f53d1c5` (04/12/2026): "CI builds the
installer too and checks that it installs, reports the right version and uninstalls cleanly."

No se sube nada: los archivos de la CI se descartan. Las releases siempre se vuelven a generar a partir del tag.

---

## `auto-release.yml`, línea por línea

```yaml
name: Auto release

# After CI succeeds on main, tag the next patch version and publish it.
on:
  workflow_run:
    workflows: [CI]
    types: [completed]
    branches: [main]
```

**`workflow_run`** se dispara cuando termina *otro workflow*. Aquí: cuando se completa una ejecución del workflow
llamado `CI` en la branch `main` (con cualquier resultado). El evento trae los datos de la ejecución terminada:
`github.event.workflow_run.conclusion`, `.event`, `.head_sha`. Un workflow con `workflow_run` siempre ejecuta la
versión del archivo que está en la branch por defecto.

```yaml
permissions:
  contents: write

concurrency:
  group: auto-release
  cancel-in-progress: false
```

`contents: write` permite al job hacer push de un tag y al job de release crear la release de GitHub. El grupo de
concurrencia pone en fila las auto-releases, **sin** cancelar una que esté en curso: nunca deben calcularse dos tags
al mismo tiempo, o ambas podrían elegir el mismo número.

```yaml
jobs:
  tag:
    if: github.event.workflow_run.conclusion == 'success' && github.event.workflow_run.event == 'push'
    runs-on: ubuntu-latest
    outputs:
      tag: ${{ steps.next.outputs.tag }}
```

- Se ejecuta solo cuando la CI **pasó** y fue disparada por un **push** (no por un pull request ni por una ejecución
  manual con `workflow_dispatch`). Comprobar `event == 'push'` es lo que impide que un pull request en verde se
  publique.
- `ubuntu-latest`: etiquetar es solo `git` y `bash`, más barato y más rápido en Linux.
- `outputs.tag` expone el tag calculado al siguiente job (vacío cuando no se creó ningún tag).

```yaml
    steps:
      - uses: actions/checkout@v5
        with:
          fetch-depth: 0
```

`fetch-depth: 0` trae **todo el historial y todos los tags**; el clon superficial por defecto no tiene tags, y el
script los necesita para encontrar la última versión.

### El script que calcula el tag

```bash
git fetch --tags --force
if [ "$(git rev-parse origin/main)" != "$SHA" ]; then
  echo "A newer commit is on main; it will be released by its own run."; exit 0
fi
if git tag --points-at "$SHA" | grep -q '^v'; then
  echo "Commit already tagged."; exit 0
fi
latest="$(git tag -l 'v*' --sort=-v:refname | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | head -n 1)"
if [ -z "$latest" ]; then
  tag="v0.1.0"
else
  IFS=. read -r major minor patch <<< "${latest#v}"
  tag="v${major}.${minor}.$((patch + 1))"
fi
git tag "$tag" "$SHA"
git push origin "$tag"
echo "tag=$tag" >> "$GITHUB_OUTPUT"
```

`SHA` es `github.event.workflow_run.head_sha`, el commit que probó la CI.

| Línea | Qué hace | Por qué |
|---|---|---|
| `git fetch --tags --force` | Trae todos los tags del remoto, sobrescribiendo los locales | Hay que ver los tags creados por ejecuciones anteriores o a mano |
| `rev-parse origin/main != $SHA` → exit 0 | Si `main` avanzó más allá del commit probado, no hace nada | El commit más nuevo tiene (o tendrá) su propia ejecución de CI y su release; publicar ahora el más viejo publicaría una versión que queda obsoleta de inmediato, y dos ejecuciones podrían competir por el mismo número |
| `tag --points-at $SHA \| grep '^v'` → exit 0 | Si el commit ya tiene un tag `v`, no hace nada | Volver a ejecutar la CI sobre un commit ya publicado no debe crear una segunda versión del mismo código |
| `git tag -l 'v*' --sort=-v:refname` | Lista los tags `v` ordenados por **versión** (descendente), no alfabéticamente | Alfabéticamente `v0.1.9` > `v0.1.35`; el orden por versión lo hace bien |
| `grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$'` | Conserva solo `vMAJOR.MINOR.PATCH` simples | Una pre-release como `v0.2.0-rc.1` no debe ser la base del siguiente patch |
| `head -n 1` | El más alto | |
| `tag="v0.1.0"` | La primera release de todas | |
| `IFS=. read -r major minor patch <<< "${latest#v}"` | `${latest#v}` quita la `v`; `IFS=.` divide `0.1.35` en tres variables | Manejo de strings en Bash sin herramientas externas |
| `tag="v${major}.${minor}.$((patch + 1))"` | `v0.1.36` | La auto-release solo incrementa el número de **patch**. Un salto de minor o major se hace haciendo push de un tag a mano (`git tag v0.2.0 && git push origin v0.2.0`); la siguiente automática pasa a ser `v0.2.1` |
| `git tag "$tag" "$SHA"; git push origin "$tag"` | Crea un tag ligero sobre el commit probado y lo hace push | |
| `echo "tag=$tag" >> "$GITHUB_OUTPUT"` | Define la salida `tag` del paso | La lee `outputs.tag` de arriba |

> 💡 **Ejemplo resuelto.** Existen los tags `v0.1.9`, `v0.1.34`, `v0.1.35`, `v0.2.0-rc.1`. Orden por versión
> descendente: `v0.2.0-rc.1`, `v0.1.35`, `v0.1.34`, `v0.1.9`. La regex quita el rc. `latest = v0.1.35` →
> `tag = v0.1.36`.
> *(Lista de tags ilustrativa; `v0.1.35` era el tag más reciente cuando se escribió esta wiki; después `f83b4a4` se publicó como `v0.1.36`.)*

### Llamar al workflow de release

```yaml
  release:
    needs: tag
    if: needs.tag.outputs.tag != ''
    uses: ./.github/workflows/release.yml
    with:
      tag: ${{ needs.tag.outputs.tag }}
    secrets: inherit # the code signing token (see release.yml)
    permissions:
      contents: write
      id-token: write
      attestations: write
```

- `needs: tag` y el `if`: solo cuando el primer job realmente creó un tag.
- **`uses: ./.github/workflows/release.yml`** es una **llamada a un workflow reutilizable** (`workflow_call`): el
  workflow de release se ejecuta como un job de este workflow, con `tag` como entrada.
- `secrets: inherit` pasa los secrets del repositorio (aquí, `SIGNPATH_API_TOKEN`) al workflow llamado, que de otro
  modo no los vería (commit `022c4a9`: "the SIGNPATH_API_TOKEN secret, now passed on by the automatic release"). Las
  *variables* del repositorio (`vars.*`) son visibles para los workflows llamados sin esto.
- `permissions`: un workflow llamado no puede tener más permisos que el job que lo llama, así que los que necesita
  `release.yml` se repiten aquí (`id-token` y `attestations` son para la procedencia del build).

### ¿Por qué llamarlo, en lugar de dejar que lo dispare el tag enviado?

`release.yml` también se dispara con `push: tags: ['v*']`. Pero el tag de arriba se envía con el `GITHUB_TOKEN` del
workflow, y **GitHub no inicia nuevas ejecuciones de workflows por eventos causados por `GITHUB_TOKEN`** (excepto
`workflow_dispatch` y `repository_dispatch`), precisamente para evitar que los workflows se disparen unos a otros en
bucle. Así que el tag enviado no inicia nada; lo que ejecuta la release es el `workflow_call` explícito. Un tag
enviado por una **persona** sí dispara `release.yml` a través de `push: tags`.

```mermaid
sequenceDiagram
    participant Dev as Desarrollador
    participant GH as GitHub
    participant CI as ci.yml
    participant AR as auto-release.yml
    participant RL as release.yml
    Dev->>GH: git push (main)
    GH->>CI: evento push
    CI-->>GH: completed, success
    GH->>AR: evento workflow_run (head_sha)
    AR->>AR: job tag: v0.1.36 sobre head_sha
    AR->>GH: git push origin v0.1.36 (GITHUB_TOKEN: no dispara nada)
    AR->>RL: workflow_call(tag=v0.1.36), secrets heredados
    RL->>GH: gh release create v0.1.36 + 6 archivos
```

---

## `release.yml`, línea por línea

### Disparadores y ajustes del job

```yaml
on:
  push:
    tags: ['v*']
  workflow_dispatch:
    inputs:
      tag:
        description: 'Tag to release (e.g. v0.2.0). Created on the current commit if it does not exist.'
        required: true
  workflow_call:
    inputs:
      tag:
        required: true
        type: string

permissions:
  contents: write
  id-token: write # with attestations: the build provenance of the release files
  attestations: write
```

Tres formas de entrar: un tag enviado por una persona, el botón "Run workflow" con el nombre de un tag (que también
se usa para **volver a ejecutar** una release que falló: una release existente se actualiza, ver el último paso), o
una llamada desde `auto-release.yml`.

```yaml
# Code signing (SignPath Foundation, see "Code signing policy" in the README) runs only once the repository has
# the variable SIGNPATH_ORGANIZATION_ID and the secret SIGNPATH_API_TOKEN; until then releases are unsigned.
# Each signing request waits for an approver in SignPath (one per release), so the release waits too.
jobs:
  release:
    runs-on: windows-latest
    env:
      TAG: ${{ inputs.tag || github.ref_name }}
      SIGN: ${{ vars.SIGNPATH_ORGANIZATION_ID != '' }}
```

- `TAG`: la entrada cuando la hay (dispatch o llamada); si no, el nombre corto de la ref enviada (`v0.2.0` en un push
  de tag). `||` en una expresión de GitHub devuelve el primer valor verdadero.
- `SIGN`: la expresión se evalúa como `true` o `false`; como variable de entorno se convierte en el string
  `'true'` / `'false'`, que luego se compara con `if: env.SIGN == 'true'`. **La firma se activa por configuración, no
  editando el workflow**: en cuanto existe la variable del repositorio `SIGNPATH_ORGANIZATION_ID`, se ejecutan todos
  los pasos de firma.

### Resolver la versión

```yaml
      - uses: actions/checkout@v5
        with:
          fetch-depth: 0

      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x

      - name: Resolve version
        id: version
        shell: bash
        run: |
          if [[ ! "$TAG" =~ ^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
            echo "Invalid tag '$TAG' (expected vMAJOR.MINOR.PATCH)"; exit 1
          fi
          echo "version=${TAG#v}" >> "$GITHUB_OUTPUT"
          if [[ "$TAG" == *-* ]]; then echo "prerelease=--prerelease" >> "$GITHUB_OUTPUT"; fi
```

- La regex acepta `v1.2.3` y `v1.2.3-rc.1` (un sufijo de pre-release de [SemVer](../08-concepts/semantic-versioning.md))
  y rechaza cualquier otra cosa (`v1.2`, `release-5`...). Un tag incorrecto detiene la release de inmediato.
- `version` = el tag sin la `v` (`0.1.36`), que se usa en `-p:Version`.
- Un tag con `-` se convierte en una **pre-release** de GitHub (flag `--prerelease`), que `releases/latest` ignora,
  así que los Earshot instalados no se actualizan a ella salvo que `Updates.IncludePrereleases` esté activado.

```yaml
      - name: Create tag (manual runs)
        if: github.event_name == 'workflow_dispatch'
        shell: bash
        run: |
          if ! git rev-parse -q --verify "refs/tags/$TAG" >/dev/null; then
            git tag "$TAG" "$GITHUB_SHA"
            git push origin "$TAG"
          fi
```

Solo en una ejecución manual: si el tag todavía no existe, lo crea sobre el commit desde el que se inició la ejecución
(la branch elegida en el formulario "Run workflow") y lo envía. (Se envía con `GITHUB_TOKEN`, así que no dispara por
segunda vez el camino `push: tags`.)

### Pruebas y publish con la versión inyectada

```yaml
      - name: Test
        run: dotnet test Earshot.slnx -c Release

      - name: Publish single-file executable
        run: >
          dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained
          -p:Version=${{ steps.version.outputs.version }} -o publish

      - name: Publish the app
        run: >
          dotnet publish src/Earshot.App/Earshot.App.csproj -c Release -r win-x64 --self-contained
          -p:Version=${{ steps.version.outputs.version }} -o publish-app
```

Las pruebas se ejecutan otra vez: un tag manual puede apuntar a un commit que la CI nunca vio. `-p:Version=0.1.36`
sobrescribe el `<Version>0.1.0</Version>` de `Directory.Build.props`. El SDK deriva de él `AssemblyVersion`,
`FileVersion` e `InformationalVersion`; [`AppInfo.Version`](../../../../src/Earshot.Core/AppInfo.cs) lee la versión
informativa, que es exactamente `0.1.36` porque `IncludeSourceRevisionInInformationalVersion=false`. (`>` en YAML une
las dos líneas en un solo comando.)

### Firmar los ejecutables (solo cuando está configurado)

```yaml
      # The executables are signed before the installer is built, so the installer holds the signed ones.
      - name: Collect the executables to sign
        if: env.SIGN == 'true'
        shell: pwsh
        run: |
          New-Item -ItemType Directory -Force to-sign | Out-Null
          Copy-Item publish/earshot.exe, publish-app/earshot-app.exe to-sign/

      - name: Upload the executables to sign
        id: unsigned-exes
        if: env.SIGN == 'true'
        uses: actions/upload-artifact@v4
        with:
          name: unsigned-executables
          path: to-sign/
          if-no-files-found: error

      - name: Sign the executables
        if: env.SIGN == 'true'
        uses: signpath/github-action-submit-signing-request@v1
        with:
          api-token: ${{ secrets.SIGNPATH_API_TOKEN }}
          organization-id: ${{ vars.SIGNPATH_ORGANIZATION_ID }}
          project-slug: ${{ vars.SIGNPATH_PROJECT_SLUG || 'earshot' }}
          signing-policy-slug: ${{ vars.SIGNPATH_POLICY_SLUG || 'release-signing' }}
          artifact-configuration-slug: executables
          github-artifact-id: ${{ steps.unsigned-exes.outputs.artifact-id }}
          wait-for-completion: true
          wait-for-completion-timeout-in-seconds: 86400
          output-artifact-directory: signed

      - name: Use the signed executables
        if: env.SIGN == 'true'
        shell: pwsh
        run: |
          foreach ($file in 'signed/earshot.exe', 'signed/earshot-app.exe') {
            $signature = Get-AuthenticodeSignature $file
            if ($signature.Status -ne 'Valid') { throw "$file is not signed ($($signature.Status))" }
          }
          Copy-Item signed/earshot.exe publish/earshot.exe -Force
          Copy-Item signed/earshot-app.exe publish-app/earshot-app.exe -Force
```

Cómo funciona aquí la [firma de código](../08-concepts/code-signing.md) a través de **SignPath**:

1. Los dos exes se ponen en una carpeta y se suben como un **artifact del workflow** llamado `unsigned-executables`
   (un zip que GitHub guarda para esta ejecución). La salida `artifact-id` del paso lo identifica.
2. La action de SignPath envía una **solicitud de firma**: "firma el artifact `<id>` de esta ejecución, usando la
   configuración de artifact `executables` del proyecto `earshot`, bajo la política `release-signing`". SignPath
   descarga el artifact de GitHub por su cuenta, lo que le permite verificar que los archivos realmente vienen del
   workflow de este repositorio (GitHub Actions está registrado como el *sistema de build de confianza* del proyecto).
3. La política requiere **aprobación manual**: una persona aprueba la solicitud en SignPath. `wait-for-completion`
   hace que el paso espere (hasta `86400` s = 24 h) y luego descargue los archivos firmados en `signed/`.
4. `Get-AuthenticodeSignature` comprueba cada archivo: `Valid` significa firmado, sin alteraciones y encadenado a una
   raíz de confianza. Cualquier otra cosa hace fallar la release. Solo entonces los archivos firmados reemplazan a los
   no firmados.

La configuración de artifact le dice a SignPath qué hay dentro del zip y qué hacer con cada archivo
([`.signpath/artifact-configurations/executables.xml`](../../../../.signpath/artifact-configurations/executables.xml)):

```xml
<artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
  <zip-file>
    <pe-file path="earshot.exe" product-name="Earshot">
      <authenticode-sign />
    </pe-file>
    <pe-file path="earshot-app.exe" product-name="Earshot">
      <authenticode-sign />
    </pe-file>
  </zip-file>
</artifact-configuration>
```

`pe-file` = un ejecutable de Windows (formato Portable Executable); `product-name="Earshot"` es una restricción sobre
los metadatos del archivo: SignPath solo lo firma si su recurso de versión nombra el producto `Earshot` (definido por
`<Product>Earshot</Product>` en `Directory.Build.props`). `.signpath/README.md` también pide que la versión del
producto se haga cumplir en el editor de SignPath ("every file of a build reports the release's version");
`authenticode-sign` = firmarlo con el formato Authenticode de Microsoft. Un archivo que el zip no declara, o uno
declarado que falta, hace que SignPath rechace la solicitud. La configuración `installer.xml` es igual, con
`earshot-setup.exe`.

`vars.SIGNPATH_PROJECT_SLUG || 'earshot'` y `vars.SIGNPATH_POLICY_SLUG || 'release-signing'`: valores por defecto que
pueden sobrescribir variables opcionales del repositorio. [`.signpath/README.md`](../../../../.signpath/README.md)
lista la configuración que se hace una sola vez (crear el proyecto, pegar los dos archivos XML, definir el secret y la
variable, editar el estado de la firma en el README).

> ⚠️ **Cuidado.** En el momento de este commit la firma **no está activa** (README, *Code signing policy*: la
> SignPath Foundation pide antes más visibilidad pública); todos los pasos con `if: env.SIGN == 'true'` se saltan y las releases no están
> firmadas.

### Empaquetado y los archivos `.sha256`

```yaml
      - name: Package
        shell: pwsh
        run: |
          New-Item -ItemType Directory -Force artifacts | Out-Null
          Copy-Item publish/earshot.exe artifacts/earshot-win-x64.exe
          $hash = (Get-FileHash artifacts/earshot-win-x64.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-win-x64.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-win-x64.exe.sha256
          Copy-Item publish-app/earshot-app.exe artifacts/earshot-app-win-x64.exe
          $hash = (Get-FileHash artifacts/earshot-app-win-x64.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-app-win-x64.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-app-win-x64.exe.sha256
          $appVersion = (Get-Item publish-app/earshot-app.exe).VersionInfo.ProductVersion
          if (-not $appVersion.StartsWith('${{ steps.version.outputs.version }}')) { throw "The app reports version '$appVersion'" }
          $reported = (./publish/earshot.exe --version).Trim()
          if ($reported -ne '${{ steps.version.outputs.version }}') { throw "Executable reports version '$reported'" }
```

- **Los nombres de los assets llevan la plataforma** (`earshot-win-x64.exe`), mientras que los archivos instalados
  son `earshot.exe` y `earshot-app.exe`. El actualizador descarga por el nombre del asset y escribe el nombre
  instalado.
- **El formato del archivo `.sha256`** es el de la herramienta Unix `sha256sum`: `<64 hex en minúsculas>  <nombre del
  archivo>` (dos espacios), ASCII, sin salto de línea.
  [`UpdateService.ParseChecksum`](../../../../src/Earshot.Core/Updates/UpdateService.cs) toma el primer token
  separado por espacios y exige 64 dígitos hexadecimales.
- **Comprobaciones de versión sobre los archivos reales:** el `ProductVersion` de la aplicación debe empezar con la
  versión (la versión de producto del archivo puede llevar algo más, de ahí el `StartsWith`), y `earshot.exe --version`
  debe ser exactamente igual. Esto también demuestra que los archivos firmados (cuando la firma está activa) son los
  que se acaban de generar.

### El instalador, firmado y con su hash al final

```yaml
      # The installer is for new users; "earshot update" keeps using earshot-win-x64.exe (and
      # earshot-app-win-x64.exe for the app installed next to it).
      - name: Build and test the installer
        shell: pwsh
        run: |
          ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version '${{ steps.version.outputs.version }}' -Out artifacts/earshot-setup.exe
```

Se genera a partir de los ejecutables (posiblemente firmados), así que el instalador contiene archivos firmados; se
prueba igual que en la CI. Luego, cuando la firma está activa, la misma secuencia subir → firmar → verificar →
reemplazar se ejecuta para `earshot-setup.exe` con la configuración de artifact `installer`. El desinstalador que
genera NSIS (`uninstall.exe`) se escribe al momento de instalar y no está firmado (lo dice `.signpath/README.md`).

```yaml
      # Hashes last: "earshot update" checks the file it downloads against them.
      - name: Hash the installer
        shell: pwsh
        run: |
          $hash = (Get-FileHash artifacts/earshot-setup.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-setup.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-setup.exe.sha256
```

**El orden importa:** firmar modifica un archivo (la firma queda incrustada en él), lo que cambia su SHA-256. Por eso
cada hash se calcula **después** de la última firma del archivo. Los ejecutables reciben su hash en *Package*, después
de su firma; el instalador aquí, después de la suya.

### Atestiguar de dónde vienen los archivos

```yaml
      # Anyone can check that a file came from this workflow: "gh attestation verify" (see the README).
      - name: Attest the build provenance
        uses: actions/attest@v4
        with:
          subject-path: artifacts/*.exe
```

- Una **atestación de artefacto** es una declaración firmada por GitHub: "el archivo con este SHA-256 lo generó este
  workflow, a partir de este commit". Se guarda en GitHub y en un registro público, no en la release.
- Se ejecuta después del último cambio en los archivos (la firma, cuando está activa), porque está ligada a su SHA-256,
  y antes de crear la release: sin las atestaciones no hay release.
- `id-token: write` permite que el job demuestre qué workflow es; `attestations: write` permite guardar el resultado.
- Para comprobar un archivo (quien firma es el workflow reutilizable, por eso se indica):
  `gh attestation verify earshot-setup.exe --repo altair-sossai/earshot --signer-workflow altair-sossai/earshot/.github/workflows/release.yml`.
- `earshot update` **no** la comprueba: solo compara el SHA-256.

### Crear la release de GitHub

```yaml
      - name: Create GitHub release
        shell: bash
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          if gh release view "$TAG" >/dev/null 2>&1; then
            gh release upload "$TAG" artifacts/* --clobber
          else
            gh release create "$TAG" artifacts/* --title "$TAG" --generate-notes --verify-tag ${{ steps.version.outputs.prerelease }}
          fi
```

- `gh` es el CLI de GitHub, preinstalado en los runners; `GH_TOKEN` lo autentica con el token del workflow.
- Si la release ya existe (una nueva ejecución), **vuelve a subir** los seis archivos, reemplazando los que tienen el
  mismo nombre (`--clobber`). Si no, la **crea** con `--title` igual al tag, `--generate-notes` (GitHub escribe las
  notas a partir de los commits y PRs desde la release anterior), `--verify-tag` (falla si el tag no existe en lugar de
  crear uno) y `--prerelease` cuando el tag tiene un sufijo.

Los seis assets de cada release:

| Asset | Para |
|---|---|
| `earshot-setup.exe` + `.sha256` | Usuarios nuevos (README: "Download `earshot-setup.exe`") |
| `earshot-win-x64.exe` + `.sha256` | `earshot update` y los usuarios que prefieren no usar instalador |
| `earshot-app-win-x64.exe` + `.sha256` | `earshot update` cuando la aplicación está instalada junto al CLI |

---

## Cómo consume la release `earshot update`

El otro extremo de este pipeline es [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs)
(recorrido completo en [Actualizaciones](../03-modules/core-updates.md)):

```mermaid
sequenceDiagram
    participant E as earshot.exe (instalado)
    participant API as api.github.com
    participant DL as github.com (assets de la release)
    E->>API: GET /repos/altair-sossai/earshot/releases/latest
    API-->>E: tag_name v0.1.36, assets [...]
    E->>E: SelectUpdate: ¿más nueva que AppInfo.Version? ¿tiene earshot-win-x64.exe?
    E->>DL: GET earshot-win-x64.exe.sha256 (HTTPS obligatorio)
    E->>DL: GET earshot-win-x64.exe (HTTPS, ≤ 512 MB) → earshot.exe.new, SHA-256 mientras escribe
    E->>E: ¿hash == publicado? si no, borra y falla
    opt aplicación instalada al lado
        E->>DL: lo mismo para earshot-app-win-x64.exe → earshot-app.exe.new
    end
    E->>E: renombra earshot.exe → .old, .new → earshot.exe (revierte si hay error)
    E->>E: reinicia con --after-update <pid>, el proceso nuevo borra .old
```

El contrato entre el workflow y el actualizador, en código:

```csharp
public const string AssetName = "earshot-win-x64.exe";
public const string ChecksumAssetName = AssetName + ".sha256";
public const string AppAssetName = "earshot-app-win-x64.exe";
public const string AppChecksumAssetName = AppAssetName + ".sha256";
```

- La release se lee de `releases/latest` (o de las últimas 15 releases con `IncludePrereleases`), en el repositorio de
  `Updates.Repository` (por defecto `altair-sossai/earshot`).
- Las versiones se comparan numéricamente (`AppInfo.TryParseVersion` quita una `v` inicial y descarta un `-sufijo` o
  `+metadatos`).
- Cuando la release publica un `.sha256`, debe servirse por HTTPS y poder leerse, o la actualización **se detiene**
  (commit `babb5a0`: "a published checksum that cannot be read, or is not served over HTTPS, stops the update instead
  of skipping the check"). `UpdateServiceTests` cubre los checksums que no coinciden, ilegibles y sin HTTPS.
- Una release **sin** asset `.sha256` también se rechaza. Todas las releases que crea este workflow tienen uno; ver
  el [modelo de amenazas](../06-security-and-privacy/01-threat-model.md) para saber qué deja abierto un checksum.

> ⚠️ **Cuidado.** Renombrar un asset en `release.yml` rompe en silencio las actualizaciones de todas las copias
> instaladas (no encontrarían ningún `earshot-win-x64.exe` e informarían que no hay actualización). Los nombres de los
> assets son una API pública.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Un push solo cambia archivos `.md` | La CI no se ejecuta, no hay release. El cambio llega a los usuarios con la siguiente release de código |
| Un commit solo de documentación llega a `main` mientras la CI corre para un commit de código | Cuando esa CI termina, `origin/main` es el commit de documentación, no el probado: el job de tag sale ("A newer commit is on main...") y el commit de documentación nunca ejecuta la CI. **El commit de código no se publica hasta el siguiente push de código.** (Registrado en los hallazgos) |
| Dos pushes seguidos muy rápido | La primera ejecución de la CI se cancela (`cancel-in-progress`), la segunda se publica con los dos cambios |
| Las pruebas fallan en `main` | La CI falla, no hay tag, no hay release. Hay que corregir `main` (CONTRIBUTING: "`main` must always be releasable") |
| El tag se envió pero el job de release falló | Volver a ejecutar la CI dice "Commit already tagged". Usa *Actions → Release → Run workflow* con el tag: vuelve a generar y crea la release (o vuelve a subir a ella) |
| Se quiere una versión minor o major | Envía un tag a mano (`git tag v0.2.0 && git push origin v0.2.0`) o ejecuta *Release* con `v0.2.0`; la auto-release continúa desde `v0.2.1` |
| Se quiere una pre-release | Tag `v0.2.0-rc.1`: se publica como pre-release de GitHub, ignorada por `releases/latest` |
| La firma está configurada pero quien aprueba no aprueba | El paso de firma espera (su propio timeout es de 24 h, pero un job alojado por GitHub está limitado a 6 h), luego el job de release falla y no se publica nada |
| Un archivo firmado vuelve inválido | `Get-AuthenticodeSignature` no es `Valid` → `throw`, la release falla |
| El exe publicado informa una versión incorrecta | El paso *Package* lanza una excepción antes de que se publique nada |

---

## Autoevaluación

1. ¿Por qué un tag enviado por `auto-release.yml` no activa el disparador `push: tags` de `release.yml`, y cómo se inicia la release en su lugar?
   <details><summary>Respuesta</summary>Los eventos causados por <code>GITHUB_TOKEN</code> no inician nuevas ejecuciones de workflows (para evitar bucles). El workflow de auto-release llama a <code>release.yml</code> directamente como workflow reutilizable (<code>workflow_call</code>).</details>
2. ¿Contra qué protegen las dos líneas `exit 0` del principio del script del tag?
   <details><summary>Respuesta</summary>Contra publicar un commit que ya no es la punta de <code>main</code> (uno más nuevo se publicará con su propia ejecución, y dos ejecuciones podrían elegir el mismo número), y contra volver a etiquetar un commit ya publicado.</details>
3. ¿Por qué hace falta `--sort=-v:refname`, y por qué la regex que viene después?
   <details><summary>Respuesta</summary>El orden por versión pone <code>v0.1.35</code> por encima de <code>v0.1.9</code> (el orden alfabético no lo haría). La regex descarta los tags de pre-release para que nunca sean la base del siguiente patch.</details>
4. ¿Por qué los archivos `.sha256` se calculan después de firmar?
   <details><summary>Respuesta</summary>Firmar incrusta la firma en el archivo, lo que cambia sus bytes y por lo tanto su hash. El actualizador compara el archivo descargado con el hash publicado, así que el hash tiene que ser el del archivo final, ya firmado.</details>
5. ¿Cómo activa el workflow la firma sin editar el YAML?
   <details><summary>Respuesta</summary><code>SIGN</code> es <code>vars.SIGNPATH_ORGANIZATION_ID != ''</code>; cada paso de firma tiene <code>if: env.SIGN == 'true'</code>. Crear la variable del repositorio (y el secret) los activa.</details>
6. ¿Qué comprobaciones demuestran que los archivos publicados tienen la versión correcta?
   <details><summary>Respuesta</summary><code>earshot.exe --version</code> debe ser igual a la versión, el <code>ProductVersion</code> de la aplicación debe empezar con ella, y la prueba del instalador comprueba el <code>--version</code> del exe instalado y el <code>DisplayVersion</code> de la entrada de desinstalación.</details>
7. ¿Qué les pasaría a las copias instaladas si se renombrara `earshot-win-x64.exe` en el workflow?
   <details><summary>Respuesta</summary><code>SelectUpdate</code> se salta las releases sin ese asset, así que nunca verían una actualización.</details>

📚 Para profundizar:
[Eventos que disparan workflows](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows) ·
[`workflow_run`](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows#workflow_run) ·
[Workflows reutilizables](https://docs.github.com/actions/sharing-automations/reusing-workflows) ·
[`GITHUB_TOKEN` y la activación de workflows](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication) ·
[Concurrencia](https://docs.github.com/actions/writing-workflows/choosing-what-your-workflow-does/control-the-concurrency-of-workflows-and-jobs) ·
[Action de GitHub de SignPath](https://github.com/signpath/github-action-submit-signing-request) ·
[`gh release create`](https://cli.github.com/manual/gh_release_create)

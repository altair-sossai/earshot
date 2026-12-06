# GitHub Actions

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** GitHub Actions ejecuta scripts que describes en archivos YAML, en máquinas que proporciona
> GitHub, cada vez que pasa algo en tu repositorio (un push, un pull request, una tag, que termine otro workflow).

## El problema que resuelve

Un programa tiene que compilarse, probarse y empaquetarse de la misma forma cada vez, en una máquina limpia, y el
resultado tiene que publicarse en algún sitio donde los usuarios puedan descargarlo. Hecho a mano en el PC del
desarrollador, cada uno de esos pasos puede olvidarse, hacerse con el SDK equivocado o hacerse con un archivo local
que no está en el repositorio.

**Integración continua (CI)** significa: cada cambio se compila y se prueba automáticamente, en una máquina limpia,
en cuanto se hace push. **Entrega continua (CD)** va más allá: cada cambio que pasa también se empaqueta y se
publica. GitHub Actions es el servicio integrado de GitHub para las dos cosas. Earshot lo usa para las dos, sin
ningún paso humano entre `git push` y una release pública.

## Analogía

> 💡 **Analogía.** Un workflow es una ficha de receta clavada en la pared de la cocina con un disparador escrito
> arriba ("cuando llegue un pedido"). Cada vez que se dispara, GitHub contrata a un cocinero (un **runner**: una
> máquina virtual recién creada), le da una copia de la despensa (el repositorio), y este sigue la ficha paso a
> paso. Si un paso falla, el plato se tira y recibes una ✗ roja. La analogía se acaba en la memoria del cocinero: un
> runner lo olvida todo cuando termina el job, así que cualquier cosa que haya que conservar (un archivo compilado)
> tiene que subirse de forma explícita.

## Cómo funciona

### El vocabulario

| Término | Significado | Ejemplo en Earshot |
|---|---|---|
| **Workflow** | Un archivo YAML en `.github/workflows/` | `ci.yml`, `auto-release.yml`, `release.yml` |
| **Evento / disparador** (`on:`) | Lo que inicia una ejecución | `push` a `main`, `pull_request`, `push` de una tag `v*` |
| **Run** (ejecución) | Una ejecución de un workflow | "CI #212" *(número ilustrativo)* |
| **Job** | Un grupo de pasos que se ejecuta en **un** runner. Los jobs de un workflow se ejecutan en paralelo salvo que uno `needs` (necesite) a otro | `tag` y luego `release` en `auto-release.yml` |
| **Step** (paso) | Un comando (`run:`) o una **action** reutilizable (`uses:`) | `dotnet test ...`, `actions/checkout@v5` |
| **Action** | Un paso empaquetado publicado en un repositorio, referenciado como `owner/repo@version` | `actions/setup-dotnet@v5`, `signpath/github-action-submit-signing-request@v1` |
| **Runner** | La máquina en la que se ejecuta un job. Los runners alojados por GitHub son VMs nuevas (`windows-latest`, `ubuntu-latest`) | Windows para compilar, Ubuntu para crear la tag |
| **Expresión** `${{ ... }}` | GitHub la evalúa antes de ejecutar el paso | `${{ inputs.tag \|\| github.ref_name }}` |
| **Contextos** | Datos disponibles para las expresiones: `github`, `env`, `vars`, `secrets`, `steps`, `needs`, `inputs` | `github.event.workflow_run.head_sha` |
| **Secrets** / **variables** | Ajustes del repositorio: los secrets se cifran y se ocultan en los logs; las variables son texto plano | `secrets.SIGNPATH_API_TOKEN`, `vars.SIGNPATH_ORGANIZATION_ID` |
| **Artifact** (artefacto) | Un archivo que una ejecución sube para conservarlo (para jobs posteriores u otros servicios) | `unsigned-executables` |
| **`GITHUB_TOKEN`** | Un token que GitHub crea para cada ejecución, con los permisos que declara el workflow | `contents: read` en CI, `contents: write` para las releases |

### Anatomía de un workflow (el `ci.yml` de Earshot, abreviado)

```yaml
name: CI                              # the name other workflows refer to

on:                                   # triggers
  push:
    branches: [main]
    paths-ignore: ['**.md', 'LICENSE'] # a docs-only push does not run CI
  pull_request:
    branches: [main]
  workflow_dispatch:                  # a "Run workflow" button

concurrency:                          # one run per branch at a time
  group: ci-${{ github.ref }}
  cancel-in-progress: true            # a newer push cancels the older run

permissions:
  contents: read                      # what GITHUB_TOKEN may do

jobs:
  build:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v5     # clone the repository
      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x
      - name: Test
        run: dotnet test Earshot.slnx -c Release --no-build --logger "trx;LogFileName=results.trx"
      # ...
```

El código de salida de cada paso decide: un valor distinto de cero hace fallar el paso, que hace fallar el job, que
hace fallar la ejecución (salvo que el paso diga otra cosa).

### Workflows que inician workflows

Dos mecanismos conectan los tres workflows de Earshot ([CI y release](../05-operations/02-ci-and-release.md)):

```mermaid
flowchart LR
    CI["ci.yml"] -->|"workflow_run: completed"| AR["auto-release.yml"]
    AR -->|"uses: ./.github/workflows/release.yml<br/>(workflow_call)"| RL["release.yml"]
    TAG["una persona hace push de v0.2.0"] -->|"push: tags v*"| RL
```

- **`workflow_run`**: "ejecútame cuando termine el workflow X". La nueva ejecución recibe los datos de la anterior
  (`conclusion`, `event`, `head_sha`) y tiene que comprobarlos: una ejecución terminada puede haber fallado.
  `auto-release.yml` exige `conclusion == 'success' && event == 'push'`.
- **`workflow_call`** (un **workflow reutilizable**): un job puede ser otro workflow entero, con `inputs` tipados y,
  con `secrets: inherit`, los secrets de quien llama. El job `release` de `auto-release.yml` es `release.yml`.

### La regla del `GITHUB_TOKEN` que da forma al pipeline de Earshot

Los eventos causados por el propio `GITHUB_TOKEN` de la ejecución (hacer push de un commit o de una tag) **no inician
nuevas ejecuciones de workflows**, salvo `workflow_dispatch` y `repository_dispatch`. Esto evita que un workflow se
dispare a sí mismo para siempre. Así que cuando `auto-release.yml` hace push de `v0.1.36` con su token, el disparador
`push: tags` de `release.yml` **no** se activa. Por eso llama a `release.yml` explícitamente. Una tag de la que una
persona hace push, con sus propias credenciales, sí lo activa.

### Permisos: el mínimo privilegio

`permissions:` define lo que puede hacer el `GITHUB_TOKEN`. CI declara `contents: read`: si el script de build de
una dependencia fuera malicioso, el token que podría robar solo puede leer el código (público). Los workflows de
release necesitan `contents: write` para hacer push de tags y crear releases. Un workflow llamado nunca puede obtener
más de lo que concede el job que lo llama.

### Concurrencia

Un `concurrency.group` es un nombre; como mucho se ejecuta a la vez una ejecución (o un job) con ese nombre.

| Ajuste | Efecto | Earshot |
|---|---|---|
| `cancel-in-progress: true` | Una ejecución nueva cancela la que está en marcha | CI: por branch, solo importa el push más reciente |
| `cancel-in-progress: false` | Una ejecución nueva espera a la que está en marcha | Auto release: dos cálculos de tag nunca deben solaparse |

### Límites de los runners alojados que conviene conocer

| Límite | Valor | Relevancia |
|---|---|---|
| Tiempo de ejecución de un job en runners alojados por GitHub | 6 horas | `release.yml` espera la aprobación humana de la firma; su propio timeout es de 24 h, pero el job se detendría a las 6 h |
| Estado del runner | VM nueva en cada job | `release.yml` vuelve a compilar desde la tag en lugar de reutilizar los archivos del CI |
| Variable de entorno `CI` | `true` en los runners | `installer/build.ps1` solo ejecuta su prueba de instalación cuando está definida |

📚 Fuente: [Límites de uso](https://docs.github.com/actions/administering-github-actions/usage-limits-billing-and-administration).

## Dónde aparece en Earshot

| Archivo | Qué hace con Actions |
|---|---|
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Compila, prueba, publica los dos exe, hace una ejecución de humo con ellos, compila y prueba el instalador en cada push/PR |
| [`.github/workflows/auto-release.yml`](../../../../.github/workflows/auto-release.yml) | `workflow_run` después del CI: calcula la siguiente tag de patch y hace push de ella; llama a la release con `workflow_call` |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Tres disparadores; inyección de la versión; firma opcional con SignPath; `.sha256`; `gh release create` |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Usa `$env:CI` para decidir si ejecutar la prueba de instalación |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `ContinuousIntegrationBuild` cuando `GITHUB_ACTIONS` es `true` (rutas reproducibles en los binarios) |
| [`.signpath/`](../../../../.signpath) | GitHub Actions es el "sistema de build de confianza" del que SignPath acepta artefactos |
| `CONTRIBUTING.md` | "Every push to `main` that passes CI is released automatically" (cada push a `main` que pasa el CI se publica automáticamente) |

## 🧪 Pruébalo

Solo lectura, con la CLI de GitHub (`gh`, con sesión iniciada) desde la carpeta del repositorio:

```powershell
gh workflow list                                   # the three workflows and their state
gh run list --workflow CI --limit 5                # the last CI runs: event, branch, conclusion
gh run list --workflow "Auto release" --limit 5    # which ones produced a tag
gh release view --json tagName,assets --jq '.tagName, .assets[].name'   # what the updater will find
```

O, sin `gh`, mira la entrada del motor de expresiones: cada página de ejecución en GitHub tiene un paso "Set up job"
que lista los permisos del token que recibió; compara los del CI (`Contents: read`) con los de Release
(`Contents: write`).

## Para profundizar

- 📚 [Entender GitHub Actions](https://docs.github.com/actions/about-github-actions/understanding-github-actions)
- 📚 [Sintaxis de los workflows](https://docs.github.com/actions/writing-workflows/workflow-syntax-for-github-actions)
- 📚 [Eventos que disparan workflows (`workflow_run`, `workflow_dispatch`)](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows)
- 📚 [Reutilizar workflows (`workflow_call`, `secrets: inherit`)](https://docs.github.com/actions/sharing-automations/reusing-workflows)
- 📚 [`GITHUB_TOKEN`: permisos y reglas de disparo](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication)
- 📚 [Fortalecimiento de la seguridad de GitHub Actions](https://docs.github.com/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions)
- En esta wiki: [CI y release](../05-operations/02-ci-and-release.md), [Firma de código](code-signing.md),
  [Versionado semántico](semantic-versioning.md).

## Autoevaluación

1. ¿Cuál es la diferencia entre un job y un step?
   <details><summary>Respuesta</summary>Un job se ejecuta en un runner (una máquina nueva) y contiene steps; los steps se ejecutan en orden en esa máquina y comparten sus archivos. Los jobs separados no comparten archivos salvo que suban/descarguen artefactos u outputs.</details>
2. ¿Por qué `auto-release.yml` comprueba `conclusion == 'success'`?
   <details><summary>Respuesta</summary><code>workflow_run</code> con <code>types: [completed]</code> se dispara con cada ejecución terminada, incluidas las fallidas y las canceladas.</details>
3. ¿Por qué la tag de la que hace push `auto-release.yml` no inicia `release.yml`?
   <details><summary>Respuesta</summary>Los eventos creados con <code>GITHUB_TOKEN</code> no disparan nuevas ejecuciones de workflows (para evitar bucles). En su lugar, el workflow llama a <code>release.yml</code> directamente.</details>
4. ¿Qué hace `secrets: inherit`, y por qué lo necesita Earshot?
   <details><summary>Respuesta</summary>Pasa los secrets de quien llama a un workflow reutilizable. Sin él, <code>release.yml</code>, cuando se le llama, no vería <code>SIGNPATH_API_TOKEN</code>.</details>
5. El CI usa `cancel-in-progress: true` y auto-release usa `false`. ¿Por qué la diferencia?
   <details><summary>Respuesta</summary>En el CI solo importa el push más reciente de una branch, así que las ejecuciones anteriores pueden descartarse. Al crear tags, cancelar una ejecución a mitad podría dejar una tag con push hecho pero sin release, y las ejecuciones en paralelo podrían calcular el mismo número; en su lugar, las ejecuciones tienen que esperar en fila.</details>
6. ¿Contra qué protege `permissions: contents: read`?
   <details><summary>Respuesta</summary>Contra un paso comprometido (por ejemplo, el script de build de un paquete malicioso) que robe un token capaz de hacer push de código o de tags.</details>

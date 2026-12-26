# CI e release

[← Build e publicação](01-build-and-publish.md) · [Início](../README.md) · Próximo: [Instalador →](03-installer.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Do zero:** [GitHub Actions](../08-concepts/github-actions.md) (workflows, eventos, jobs, runners,
> tokens), [Assinatura de código](../08-concepts/code-signing.md), [Hash criptográfico](../08-concepts/cryptographic-hash.md)
> e [Versionamento semântico](../08-concepts/semantic-versioning.md).

Pasta: [`.github/workflows/`](../../../../.github/workflows)

```
.github/
├── workflows/
│   ├── ci.yml              ← todo push/PR: restore, build, testes, publish dos dois exes, execução deles, build e teste do instalador
│   ├── auto-release.yml    ← depois que a CI passa na main: calcula a próxima tag de patch, faz o push dela, chama o release.yml
│   └── release.yml         ← uma tag: testes, publish, (assinatura), empacotamento com .sha256, build do instalador, (assinatura), release no GitHub
├── ISSUE_TEMPLATE/         ← formulários de relato de bug e de pedido de funcionalidade (veja Suporte)
└── pull_request_template.md
.signpath/
├── README.md               ← como ligar a assinatura (projeto no SignPath, secrets, variáveis)
└── artifact-configurations/
    ├── executables.xml     ← o que o SignPath assina no artifact "unsigned-executables"
    └── installer.xml       ← o que o SignPath assina no artifact "unsigned-installer"
```

| Fora dos workflows | Papel |
|---|---|
| [`installer/build.ps1`](../../../../installer/build.ps1) | Gera e (na CI) testa o instalador ([Instalador](03-installer.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | O consumidor dos assets da release: o `earshot update` e o atualizador automático ([Atualizações](../03-modules/core-updates.md)) |
| [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) | Lê a versão que a release injetou |
| Seções "Política de assinatura de código" e "Compilando" do README | A descrição pública das releases e da assinatura |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | "Todo push para a `main` que passa na CI é publicado automaticamente como a próxima versão de patch, então a `main` precisa estar sempre pronta para release" |

---

## Para que serve

O Earshot não tem gerente de release nem dia de release. **Todo commit enviado para a `main` que passa na CI vira
uma release pública poucos minutos depois**, e todo Earshot instalado a recebe pelo seu atualizador. Isso só
funciona se o pipeline for rigoroso e automático:

- A CI prova que o commit compila, passa em todos os testes, é publicado, **inicia** e produz um instalador que
  instala e desinstala de forma limpa.
- Um workflow separado coloca no commit a tag da próxima versão, sem nenhuma pessoa.
- O workflow de release gera os arquivos **a partir dessa tag**, com a versão **injetada**, confere que os arquivos
  informam essa versão, opcionalmente os manda para **assinatura de código**, calcula o hash deles e os publica onde
  o atualizador procura.

```mermaid
flowchart TD
    P["git push para a main"] --> CI["ci.yml<br/>build, testes, publish, smoke test, teste do instalador"]
    PR["pull request"] --> CI
    CI -->|"completed + success + event=push"| AR["auto-release.yml: job tag<br/>calcula vX.Y.Z+1, faz push da tag"]
    AR -->|"workflow_call (tag)"| REL["release.yml<br/>testes, publish -p:Version, assina?, empacota, instalador, assina?, hash, gh release"]
    T["git push da tag v0.2.0<br/>(manual)"] -->|"push: tags v*"| REL
    WD["UI do Actions: Run workflow<br/>(entrada tag)"] -->|workflow_dispatch| REL
    REL --> GH[("Release do GitHub vX.Y.Z<br/>earshot-win-x64.exe (+.sha256)<br/>earshot-app-win-x64.exe (+.sha256)<br/>earshot-setup.exe (+.sha256)")]
    GH -->|"GET releases/latest"| U["earshot update / atualização automática<br/>nas máquinas dos usuários"]
```

---

## `ci.yml`, linha por linha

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

**Gatilhos.**

- `push` para a `main`, **exceto** quando todos os arquivos alterados correspondem a `**.md` ou `LICENSE`. Um commit
  que só edita o README, os manuais do usuário ou esta wiki não roda a CI e, por isso (veja abaixo), **não vira
  release**. Documentação não precisa de uma versão nova do programa.
- `pull_request` com destino à `main`: todo PR é verificado. Aqui não há `paths-ignore`, então um PR só de
  documentação ainda roda a CI.
- `workflow_dispatch`: um botão "Run workflow" na aba Actions, para rodar de novo à mão.

```yaml
concurrency:
  group: ci-${{ github.ref }}
  cancel-in-progress: true
```

**Concorrência.** Execuções com o mesmo `group` não podem rodar ao mesmo tempo. O grupo é por ref
(`refs/heads/main`, `refs/pull/12/merge`...). Com `cancel-in-progress: true`, um novo push **cancela** a execução da
CI que ainda está rodando para o push anterior no mesmo branch. Na `main`, uma execução cancelada termina como
`cancelled`, não `success`, então ela nunca vira release; a execução mais nova inclui as mudanças dela de qualquer
forma.

```yaml
permissions:
  contents: read
```

**Permissões.** O `GITHUB_TOKEN` automático deste workflow só consegue ler o repositório. A CI nunca precisa
escrever; um passo de build comprometido (um pacote malicioso, por exemplo) não consegue fazer push de código ou de
tags com ele.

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

Um único job num runner **Windows** hospedado pelo GitHub (o Earshot é só para Windows; o código de WPF e WASAPI
precisa dele). `checkout@v5` e `setup-dotnet@v5` são as versões Node 24 dessas actions (commit `58442cb`,
02/12/2026). `11.0.x` instala o patch mais novo do SDK do .NET 11.

```yaml
      - name: Restore
        run: dotnet restore Earshot.slnx

      - name: Build
        run: dotnet build Earshot.slnx -c Release --no-restore

      - name: Test
        run: dotnet test Earshot.slnx -c Release --no-build --logger "trx;LogFileName=results.trx"
```

Restore uma vez, build uma vez (warnings são erros), testes nos binários já compilados (`--no-build`). O logger
`trx` grava um arquivo de resultados de teste (o formato XML do Visual Studio) na pasta `TestResults` de cada
projeto de teste; o workflow não faz upload dele, então ele só é útil ao depurar uma execução.

```yaml
      - name: Publish (smoke test)
        run: dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish

      - name: Publish the app (smoke test)
        run: dotnet publish src/Earshot.App/Earshot.App.csproj -c Release -r win-x64 --self-contained -o publish-app
```

**Publica os dois executáveis exatamente como uma release faria** (trimming, arquivo único, ReadyToRun). Os testes
rodam em builds normais, sem trimming; só um publish de verdade consegue mostrar que o trimming removeu alguma coisa
ou que a publicação em arquivo único falha. A versão é a padrão, `0.1.0`.

```yaml
      - name: Run the published executable
        shell: pwsh
        run: |
          ./publish/earshot.exe --version
          ./publish/earshot.exe models list
          if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

**Smoke test.** Um smoke test responde a uma única pergunta: "isso pelo menos inicia?". `--version` e `models list`
carregam a configuração, o catálogo de modelos, as tabelas do Spectre.Console: o suficiente para pegar um tipo
removido pelo trimming ou uma biblioteca nativa faltando na inicialização. `$LASTEXITCODE` é o código de saída do
último comando nativo no PowerShell; a checagem explícita faz o passo falhar quando o `models list` falha.

```yaml
      - name: Build and test the installer
        shell: pwsh
        run: ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version (./publish/earshot.exe --version).Trim() -Out installer-out/earshot-setup.exe
```

Gera o `earshot-setup.exe` a partir dos dois arquivos publicados, com a versão que o exe informa. Na CI
(`$env:CI = 'true'` nos runners do GitHub), o `build.ps1` também **o instala silenciosamente numa pasta temporária,
confere a versão instalada, a entrada de desinstalação, o PATH e o atalho do menu Iniciar, o desinstala e confere
que tudo sumiu e que o PATH ficou exatamente como antes** ([Instalador](03-installer.md#o-modo--test-usado-pela-ci)).
Adicionado pelo commit `f53d1c5` (04/12/2026): "A CI também gera o instalador e confere que ele instala, informa a
versão certa e desinstala de forma limpa."

Nada é enviado: os arquivos da CI são jogados fora. As releases são sempre geradas de novo a partir da tag.

---

## `auto-release.yml`, linha por linha

```yaml
name: Auto release

# After CI succeeds on main, tag the next patch version and publish it.
on:
  workflow_run:
    workflows: [CI]
    types: [completed]
    branches: [main]
```

**`workflow_run`** dispara quando *outro workflow* termina. Aqui: quando uma execução do workflow chamado `CI` no
branch `main` é concluída (com qualquer resultado). O evento traz os dados da execução que terminou:
`github.event.workflow_run.conclusion`, `.event`, `.head_sha`. Um workflow de `workflow_run` sempre roda a versão
do arquivo que está no branch padrão.

```yaml
permissions:
  contents: write

concurrency:
  group: auto-release
  cancel-in-progress: false
```

`contents: write` permite que o job faça push de uma tag e que o job de release crie a release no GitHub. O grupo de
concorrência coloca os auto-releases em fila, **sem** cancelar um que esteja rodando: duas tags nunca podem ser
calculadas ao mesmo tempo, senão as duas poderiam escolher o mesmo número.

```yaml
jobs:
  tag:
    if: github.event.workflow_run.conclusion == 'success' && github.event.workflow_run.event == 'push'
    runs-on: ubuntu-latest
    outputs:
      tag: ${{ steps.next.outputs.tag }}
```

- Roda só quando a CI **passou** e foi disparada por um **push** (não por um pull request, nem por uma execução
  manual de `workflow_dispatch`). É a checagem `event == 'push'` que impede um pull request verde de virar release.
- `ubuntu-latest`: criar a tag é só `git` e `bash`, mais barato e mais rápido no Linux.
- `outputs.tag` expõe a tag calculada ao próximo job (vazia quando nenhuma tag foi criada).

```yaml
    steps:
      - uses: actions/checkout@v5
        with:
          fetch-depth: 0
```

`fetch-depth: 0` busca **o histórico completo e todas as tags**; o clone raso padrão não tem tags, e o script
precisa delas para encontrar a última versão.

### O script que calcula a tag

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

`SHA` é o `github.event.workflow_run.head_sha`, o commit que a CI testou.

| Linha | O que faz | Por quê |
|---|---|---|
| `git fetch --tags --force` | Traz todas as tags do remoto, sobrescrevendo as locais | As tags enviadas por execuções anteriores ou à mão precisam ser vistas |
| `rev-parse origin/main != $SHA` → exit 0 | Se a `main` já passou do commit testado, não faz nada | O commit mais novo tem (ou terá) a sua própria execução da CI e a sua release; publicar o mais antigo agora geraria uma versão já desatualizada, e duas execuções poderiam disputar o mesmo número |
| `tag --points-at $SHA \| grep '^v'` → exit 0 | Se o commit já tem uma tag `v`, não faz nada | Rodar a CI de novo num commit já publicado não pode criar uma segunda versão do mesmo código |
| `git tag -l 'v*' --sort=-v:refname` | Lista as tags `v` ordenadas por **versão** (decrescente), não em ordem alfabética | Em ordem alfabética, `v0.1.9` > `v0.1.35`; a ordenação por versão acerta |
| `grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$'` | Mantém só as `vMAJOR.MINOR.PATCH` simples | Uma pré-release como `v0.2.0-rc.1` não pode ser a base do próximo patch |
| `head -n 1` | A maior | |
| `tag="v0.1.0"` | A primeira release de todas | |
| `IFS=. read -r major minor patch <<< "${latest#v}"` | `${latest#v}` tira o `v`; `IFS=.` divide `0.1.35` em três variáveis | Manipulação de strings em Bash sem ferramentas externas |
| `tag="v${major}.${minor}.$((patch + 1))"` | `v0.1.36` | O auto-release só incrementa o número de **patch**. Um incremento de minor ou major é feito com o push de uma tag à mão (`git tag v0.2.0 && git push origin v0.2.0`); a próxima automática passa a ser `v0.2.1` |
| `git tag "$tag" "$SHA"; git push origin "$tag"` | Cria uma tag leve no commit testado e faz o push dela | |
| `echo "tag=$tag" >> "$GITHUB_OUTPUT"` | Define a saída `tag` do passo | Lida pelo `outputs.tag` acima |

> 💡 **Exemplo prático.** Existem as tags `v0.1.9`, `v0.1.34`, `v0.1.35`, `v0.2.0-rc.1`. Ordenação por versão,
> decrescente: `v0.2.0-rc.1`, `v0.1.35`, `v0.1.34`, `v0.1.9`. A regex remove a rc. `latest = v0.1.35` →
> `tag = v0.1.36`. *(Lista de tags ilustrativa; `v0.1.35` era a tag mais recente quando esta wiki foi escrita; depois o `f83b4a4` foi publicado como `v0.1.36`.)*

### Chamando o workflow de release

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

- `needs: tag` e o `if`: só quando o primeiro job realmente criou uma tag.
- **`uses: ./.github/workflows/release.yml`** é uma **chamada de workflow reutilizável** (`workflow_call`): o
  workflow de release roda como um job deste workflow, com `tag` como entrada.
- `secrets: inherit` repassa os secrets do repositório (aqui, o `SIGNPATH_API_TOKEN`) ao workflow chamado, que de
  outra forma não os veria (commit `022c4a9`: "o secret SIGNPATH_API_TOKEN, agora repassado pela release
  automática"). As *variáveis* do repositório (`vars.*`) ficam visíveis aos workflows chamados sem isso.
- `permissions`: um workflow chamado não pode ter mais permissões do que o job que o chama, então as que o
  `release.yml` precisa são repetidas aqui (`id-token` e `attestations` são para a procedência do build).

### Por que chamá-lo, em vez de deixar a tag enviada dispará-lo?

O `release.yml` também dispara com `push: tags: ['v*']`. Mas a tag acima é enviada com o `GITHUB_TOKEN` do workflow,
e **o GitHub não inicia novas execuções de workflow para eventos causados pelo `GITHUB_TOKEN`** (exceto
`workflow_dispatch` e `repository_dispatch`), justamente para impedir que workflows disparem uns aos outros em
loop. Então a tag enviada não inicia nada; é o `workflow_call` explícito que roda a release. Uma tag enviada por uma
**pessoa** dispara, sim, o `release.yml` através do `push: tags`.

```mermaid
sequenceDiagram
    participant Dev as Desenvolvedor
    participant GH as GitHub
    participant CI as ci.yml
    participant AR as auto-release.yml
    participant RL as release.yml
    Dev->>GH: git push (main)
    GH->>CI: evento push
    CI-->>GH: concluído, success
    GH->>AR: evento workflow_run (head_sha)
    AR->>AR: job tag: v0.1.36 no head_sha
    AR->>GH: git push origin v0.1.36 (GITHUB_TOKEN: não dispara nada)
    AR->>RL: workflow_call(tag=v0.1.36), secrets herdados
    RL->>GH: gh release create v0.1.36 + 6 arquivos
```

---

## `release.yml`, linha por linha

### Gatilhos e configurações do job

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

Três portas de entrada: uma tag enviada por uma pessoa, o botão "Run workflow" com o nome de uma tag (usado também
para **rodar de novo** uma release que falhou: uma release existente é atualizada, veja o último passo), ou uma
chamada vinda do `auto-release.yml`.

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

- `TAG`: a entrada, quando existe (dispatch ou chamada); senão, o nome curto da ref enviada (`v0.2.0` num push de
  tag). Numa expressão do GitHub, `||` devolve o primeiro valor verdadeiro.
- `SIGN`: a expressão resulta em `true` ou `false`; como variável de ambiente, vira a string `'true'` / `'false'`,
  comparada mais tarde com `if: env.SIGN == 'true'`. **A assinatura é ligada por configuração, não editando o
  workflow**: assim que a variável de repositório `SIGNPATH_ORGANIZATION_ID` existe, todos os passos de assinatura
  rodam.

### Resolução da versão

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

- A regex aceita `v1.2.3` e `v1.2.3-rc.1` (um sufixo de pré-release do [SemVer](../08-concepts/semantic-versioning.md))
  e rejeita todo o resto (`v1.2`, `release-5`...). Uma tag errada para a release na hora.
- `version` = a tag sem o `v` (`0.1.36`), usada no `-p:Version`.
- Uma tag com `-` vira uma **pré-release** no GitHub (flag `--prerelease`), que o `releases/latest` ignora; assim os
  Earshots instalados não se atualizam para ela, a não ser que `Updates.IncludePrereleases` esteja ligado.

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

Só numa execução manual: se a tag ainda não existe, ela é criada no commit a partir do qual a execução foi iniciada
(o branch escolhido no formulário "Run workflow") e enviada. (Enviada com o `GITHUB_TOKEN`, então ela não dispara o
caminho `push: tags` uma segunda vez.)

### Testes e publish com a versão injetada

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

Os testes rodam de novo: uma tag manual pode apontar para um commit que a CI nunca viu. `-p:Version=0.1.36`
sobrescreve o `<Version>0.1.0</Version>` do `Directory.Build.props`. O SDK deriva dele `AssemblyVersion`,
`FileVersion` e `InformationalVersion`; o [`AppInfo.Version`](../../../../src/Earshot.Core/AppInfo.cs) lê a versão
informacional, que é exatamente `0.1.36` porque `IncludeSourceRevisionInInformationalVersion=false`. (No YAML, o
`>` junta as duas linhas num só comando.)

### Assinando os executáveis (só quando configurado)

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

Como a [assinatura de código](../08-concepts/code-signing.md) pelo **SignPath** funciona aqui:

1. Os dois exes são colocados numa pasta e enviados como um **artifact do workflow** chamado `unsigned-executables`
   (um zip guardado pelo GitHub para esta execução). A saída `artifact-id` do passo o identifica.
2. A action do SignPath envia uma **solicitação de assinatura**: "assine o artifact `<id>` desta execução, usando a
   configuração de artifact `executables` do projeto `earshot`, sob a política `release-signing`". O próprio
   SignPath baixa o artifact do GitHub, o que lhe permite verificar que os arquivos realmente vêm do workflow deste
   repositório (o GitHub Actions está registrado como o *sistema de build confiável* do projeto).
3. A política exige **aprovação manual**: uma pessoa aprova a solicitação no SignPath. O `wait-for-completion` faz
   o passo esperar (até `86400` s = 24 h) e depois baixar os arquivos assinados para `signed/`.
4. O `Get-AuthenticodeSignature` confere cada arquivo: `Valid` significa assinado, não adulterado e encadeado a uma
   raiz confiável. Qualquer outra coisa faz a release falhar. Só então os arquivos assinados substituem os não
   assinados.

A configuração de artifact diz ao SignPath o que há dentro do zip e o que fazer com cada arquivo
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

`pe-file` = um executável do Windows (formato Portable Executable); `product-name="Earshot"` é uma restrição sobre
os metadados do arquivo: o SignPath só o assina se o seu recurso de versão der ao produto o nome `Earshot` (definido
por `<Product>Earshot</Product>` no `Directory.Build.props`). O `.signpath/README.md` também pede que a versão do
produto seja exigida no editor do SignPath ("todo arquivo de um build informa a versão da release");
`authenticode-sign` = assinar no formato Authenticode da Microsoft. Um arquivo que o zip não declara, ou um
declarado que está faltando, faz o SignPath rejeitar a solicitação. A configuração `installer.xml` é igual, com o
`earshot-setup.exe`.

`vars.SIGNPATH_PROJECT_SLUG || 'earshot'` e `vars.SIGNPATH_POLICY_SLUG || 'release-signing'`: padrões que variáveis
opcionais do repositório podem sobrescrever. O [`.signpath/README.md`](../../../../.signpath/README.md) lista a
configuração feita uma única vez (criar o projeto, colar os dois arquivos XML, definir o secret e a variável, editar
o status da assinatura no README).

> ⚠️ **Atenção.** Na data deste commit a assinatura **não está ativa** (README, *Política de assinatura de código*:
> a SignPath Foundation pede antes mais visibilidade pública); todo passo com `if: env.SIGN == 'true'` é pulado e as releases saem sem assinatura.

### Empacotamento e os arquivos `.sha256`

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

- **Os nomes dos assets trazem a plataforma** (`earshot-win-x64.exe`), enquanto os arquivos instalados são
  `earshot.exe` e `earshot-app.exe`. O atualizador baixa pelo nome do asset e grava com o nome instalado.
- **O formato do arquivo `.sha256`** é o da ferramenta Unix `sha256sum`: `<64 hex minúsculos>  <nome do arquivo>`
  (dois espaços), ASCII, sem quebra de linha. O
  [`UpdateService.ParseChecksum`](../../../../src/Earshot.Core/Updates/UpdateService.cs) pega o primeiro token
  separado por espaço e exige 64 dígitos hexadecimais.
- **Checagens de versão nos arquivos reais:** o `ProductVersion` do app precisa começar com a versão (a versão de
  produto do arquivo pode trazer mais coisa, daí o `StartsWith`), e o `earshot.exe --version` precisa ser exatamente
  igual a ela. Isso também prova que os arquivos assinados (quando a assinatura está ligada) são os que acabaram de
  ser gerados.

### O instalador, assinado e com hash por último

```yaml
      # The installer is for new users; "earshot update" keeps using earshot-win-x64.exe (and
      # earshot-app-win-x64.exe for the app installed next to it).
      - name: Build and test the installer
        shell: pwsh
        run: |
          ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version '${{ steps.version.outputs.version }}' -Out artifacts/earshot-setup.exe
```

Gerado a partir dos executáveis (possivelmente assinados), então o instalador contém arquivos assinados; testado
como na CI. Depois, quando a assinatura está ligada, a mesma sequência upload → assinatura → verificação →
substituição roda para o `earshot-setup.exe`, com a configuração de artifact `installer`. O desinstalador que o
NSIS gera (`uninstall.exe`) é gravado no momento da instalação e não é assinado (o `.signpath/README.md` diz isso).

```yaml
      # Hashes last: "earshot update" checks the file it downloads against them.
      - name: Hash the installer
        shell: pwsh
        run: |
          $hash = (Get-FileHash artifacts/earshot-setup.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-setup.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-setup.exe.sha256
```

**A ordem importa:** assinar modifica um arquivo (a assinatura é embutida nele), o que muda o seu SHA-256. Por isso
todo hash é calculado **depois** da última assinatura do arquivo. Os executáveis recebem o hash no *Package*, depois
da sua assinatura; o instalador, aqui, depois da dele.

### Atestando de onde vieram os arquivos

```yaml
      # Anyone can check that a file came from this workflow: "gh attestation verify" (see the README).
      - name: Attest the build provenance
        uses: actions/attest@v4
        with:
          subject-path: artifacts/*.exe
```

- Um **atestado de artefato** é uma declaração assinada pelo GitHub: "o arquivo com este SHA-256 foi gerado por este
  workflow, a partir deste commit". Ele fica guardado no GitHub e num registro público, não na release.
- Roda depois da última mudança nos arquivos (a assinatura, quando ativa), porque está preso ao SHA-256 deles, e antes
  de a release ser criada: sem os atestados, não há release.
- `id-token: write` permite que o job prove qual workflow ele é; `attestations: write` permite guardar o resultado.
- Para conferir um arquivo (quem assina é o workflow reutilizável, por isso ele é informado):
  `gh attestation verify earshot-setup.exe --repo altair-sossai/earshot --signer-workflow altair-sossai/earshot/.github/workflows/release.yml`.
- O `earshot update` **não** confere o atestado: ele compara só o SHA-256.

### Criando a release no GitHub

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

- O `gh` é a CLI do GitHub, pré-instalada nos runners; o `GH_TOKEN` o autentica com o token do workflow.
- Se a release já existe (uma nova execução), **reenvia** os seis arquivos, substituindo os que têm o mesmo nome
  (`--clobber`). Senão, **cria** a release com `--title` igual à tag, `--generate-notes` (o GitHub escreve as notas a
  partir dos commits e PRs desde a release anterior), `--verify-tag` (falha se a tag não existir, em vez de criar
  uma) e `--prerelease` quando a tag tem um sufixo.

Os seis assets de toda release:

| Asset | Para |
|---|---|
| `earshot-setup.exe` + `.sha256` | Usuários novos (README: "Baixe o `earshot-setup.exe`") |
| `earshot-win-x64.exe` + `.sha256` | O `earshot update` e os usuários que preferem não usar instalador |
| `earshot-app-win-x64.exe` + `.sha256` | O `earshot update` quando o app está instalado ao lado da CLI |

---

## Como o `earshot update` consome a release

A outra ponta deste pipeline é o [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs)
(passo a passo completo em [Atualizações](../03-modules/core-updates.md)):

```mermaid
sequenceDiagram
    participant E as earshot.exe (instalado)
    participant API as api.github.com
    participant DL as github.com (assets da release)
    E->>API: GET /repos/altair-sossai/earshot/releases/latest
    API-->>E: tag_name v0.1.36, assets [...]
    E->>E: SelectUpdate: mais nova que AppInfo.Version? tem earshot-win-x64.exe?
    E->>DL: GET earshot-win-x64.exe.sha256 (HTTPS obrigatório)
    E->>DL: GET earshot-win-x64.exe (HTTPS, ≤ 512 MB) → earshot.exe.new, SHA-256 durante a escrita
    E->>E: hash == publicado? senão apaga e falha
    opt app instalado ao lado
        E->>DL: o mesmo para earshot-app-win-x64.exe → earshot-app.exe.new
    end
    E->>E: renomeia earshot.exe → .old, .new → earshot.exe (desfaz em caso de erro)
    E->>E: reinicia com --after-update <pid>, o novo processo apaga o .old
```

O contrato entre o workflow e o atualizador, em código:

```csharp
public const string AssetName = "earshot-win-x64.exe";
public const string ChecksumAssetName = AssetName + ".sha256";
public const string AppAssetName = "earshot-app-win-x64.exe";
public const string AppChecksumAssetName = AppAssetName + ".sha256";
```

- A release é lida de `releases/latest` (ou das últimas 15 releases com `IncludePrereleases`), no repositório de
  `Updates.Repository` (padrão `altair-sossai/earshot`).
- As versões são comparadas numericamente (`AppInfo.TryParseVersion` tira um `v` do início e descarta um `-sufixo`
  ou `+metadados`).
- Quando a release publica um `.sha256`, ele precisa ser servido por HTTPS e ser legível, senão a atualização
  **para** (commit `babb5a0`: "um checksum publicado que não pode ser lido, ou que não é servido por HTTPS, para a
  atualização em vez de pular a checagem"). O `UpdateServiceTests` cobre checksums divergentes, ilegíveis e fora de
  HTTPS.
- Uma release **sem** um asset `.sha256` também é recusada. Toda release que este workflow cria tem um; veja o
  [modelo de ameaças](../06-security-and-privacy/01-threat-model.md) para o que um checksum deixa em aberto.

> ⚠️ **Atenção.** Renomear um asset no `release.yml` quebra silenciosamente as atualizações de todas as cópias
> instaladas (elas não encontrariam nenhum `earshot-win-x64.exe` e diriam que não há atualização). Os nomes dos
> assets são uma API pública.

---

## E se...?

| Situação | O que acontece |
|---|---|
| Um push só muda arquivos `.md` | A CI não roda, não há release. A mudança chega aos usuários com a próxima release de código |
| Um commit só de documentação chega à `main` enquanto a CI roda para um commit de código | Quando essa CI termina, `origin/main` é o commit de documentação, não o testado: o job de tag sai ("A newer commit is on main...") e o commit de documentação nunca roda a CI. **O commit de código não vira release até o próximo push de código.** (Registrado nas constatações) |
| Dois pushes em sequência rápida | A primeira execução da CI é cancelada (`cancel-in-progress`), a segunda vira release com as duas mudanças |
| Os testes falham na `main` | A CI falha, sem tag, sem release. A `main` precisa ser corrigida (CONTRIBUTING: "a `main` precisa estar sempre pronta para release") |
| A tag foi enviada, mas o job de release falhou | Rodar a CI de novo diz "Commit already tagged". Use *Actions → Release → Run workflow* com a tag: ele gera tudo de novo e cria a release (ou reenvia os arquivos para ela) |
| Quer-se uma versão minor ou major | Faça o push de uma tag à mão (`git tag v0.2.0 && git push origin v0.2.0`) ou rode o *Release* com `v0.2.0`; o auto-release continua a partir de `v0.2.1` |
| Quer-se uma pré-release | Tag `v0.2.0-rc.1`: publicada como pré-release no GitHub, ignorada pelo `releases/latest` |
| A assinatura está configurada, mas quem aprova não aprova | O passo de assinatura espera (o seu próprio timeout é de 24 h, mas um job hospedado pelo GitHub é limitado a 6 h), depois o job de release falha e nada é publicado |
| Um arquivo assinado volta inválido | `Get-AuthenticodeSignature` não é `Valid` → `throw`, a release falha |
| O exe publicado informa a versão errada | O passo *Package* lança uma exceção antes de qualquer coisa ser publicada |

---

## Autoavaliação

1. Por que uma tag enviada pelo `auto-release.yml` não dispara o gatilho `push: tags` do `release.yml`, e como a release é iniciada então?
   <details><summary>Resposta</summary>Eventos causados pelo <code>GITHUB_TOKEN</code> não iniciam novas execuções de workflow (para evitar loops). O workflow de auto-release chama o <code>release.yml</code> diretamente, como workflow reutilizável (<code>workflow_call</code>).</details>
2. Contra o que protegem as duas linhas `exit 0` do começo do script de tag?
   <details><summary>Resposta</summary>Contra publicar um commit que já não é a ponta da <code>main</code> (um mais novo será publicado pela sua própria execução, e duas execuções poderiam escolher o mesmo número), e contra colocar tag de novo num commit já publicado.</details>
3. Por que o `--sort=-v:refname` é necessário, e por que a regex depois dele?
   <details><summary>Resposta</summary>A ordenação por versão coloca <code>v0.1.35</code> acima de <code>v0.1.9</code> (a ordem alfabética não faria isso). A regex descarta as tags de pré-release, para que elas nunca sejam a base do próximo patch.</details>
4. Por que os arquivos `.sha256` são calculados depois da assinatura?
   <details><summary>Resposta</summary>A assinatura é embutida no arquivo, mudando os seus bytes e, portanto, o seu hash. O atualizador compara o arquivo baixado com o hash publicado, então o hash precisa ser o do arquivo final, assinado.</details>
5. Como o workflow liga a assinatura sem editar o YAML?
   <details><summary>Resposta</summary><code>SIGN</code> é <code>vars.SIGNPATH_ORGANIZATION_ID != ''</code>; todo passo de assinatura tem <code>if: env.SIGN == 'true'</code>. Criar a variável do repositório (e o secret) os liga.</details>
6. Quais checagens provam que os arquivos publicados têm a versão certa?
   <details><summary>Resposta</summary>O <code>earshot.exe --version</code> precisa ser igual à versão, o <code>ProductVersion</code> do app precisa começar com ela, e o teste do instalador confere o <code>--version</code> do exe instalado e o <code>DisplayVersion</code> da entrada de desinstalação.</details>
7. O que aconteceria com as cópias instaladas se o `earshot-win-x64.exe` fosse renomeado no workflow?
   <details><summary>Resposta</summary>O <code>SelectUpdate</code> pula releases sem esse asset, então elas nunca veriam uma atualização.</details>

📚 Para ir mais fundo:
[Eventos que disparam workflows](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows) ·
[`workflow_run`](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows#workflow_run) ·
[Workflows reutilizáveis](https://docs.github.com/actions/sharing-automations/reusing-workflows) ·
[`GITHUB_TOKEN` e o disparo de workflows](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication) ·
[Concorrência](https://docs.github.com/actions/writing-workflows/choosing-what-your-workflow-does/control-the-concurrency-of-workflows-and-jobs) ·
[Action do SignPath para GitHub](https://github.com/signpath/github-action-submit-signing-request) ·
[`gh release create`](https://cli.github.com/manual/gh_release_create)

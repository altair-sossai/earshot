# GitHub Actions

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o GitHub Actions roda scripts que você descreve em arquivos YAML, em máquinas que o GitHub
> fornece, sempre que algo acontece no seu repositório (um push, um pull request, uma tag, outro workflow
> terminando).

## O problema que resolve

Um programa precisa ser compilado, testado e empacotado do mesmo jeito toda vez, numa máquina limpa, e o resultado
precisa ser publicado em algum lugar de onde os usuários possam baixá-lo. Feitos à mão no PC de quem desenvolve,
cada um desses passos pode ser esquecido, feito com o SDK errado ou feito com um arquivo local que não está no
repositório.

**Integração contínua (CI)** significa: toda mudança é compilada e testada automaticamente, numa máquina limpa,
assim que recebe o push. **Entrega contínua (CD)** vai além: toda mudança que passa também é empacotada e publicada.
O GitHub Actions é o serviço embutido do GitHub para as duas coisas. O Earshot o usa para as duas, sem nenhum passo
humano entre o `git push` e uma release pública.

## Analogia

> 💡 **Analogia.** Um workflow é uma ficha de receita presa na parede da cozinha com um gatilho escrito no topo
> ("quando chegar um pedido"). Cada vez que o gatilho dispara, o GitHub contrata um cozinheiro (um **runner**: uma
> máquina virtual nova), entrega a ele uma cópia da despensa (o repositório), e ele segue a ficha passo a passo. Se
> um passo falha, o prato vai para o lixo e você recebe um ✗ vermelho. A analogia falha na memória do cozinheiro: um
> runner esquece tudo quando o job termina, então qualquer coisa que se queira guardar (um arquivo gerado) precisa
> ser enviada explicitamente.

## Como funciona

### O vocabulário

| Termo | Significado | Exemplo no Earshot |
|---|---|---|
| **Workflow** | Um arquivo YAML em `.github/workflows/` | `ci.yml`, `auto-release.yml`, `release.yml` |
| **Evento / gatilho** (`on:`) | O que inicia uma execução | `push` para a `main`, `pull_request`, `push` de uma tag `v*` |
| **Run** (execução) | Uma execução de um workflow | "CI #212" *(número ilustrativo)* |
| **Job** | Um grupo de passos que roda em **um** runner. Os jobs de um workflow rodam em paralelo, a menos que um declare `needs` de outro | `tag` e depois `release` em `auto-release.yml` |
| **Step** (passo) | Um comando (`run:`) ou uma **action** reutilizável (`uses:`) | `dotnet test ...`, `actions/checkout@v5` |
| **Action** | Um passo empacotado, publicado num repositório, referenciado como `owner/repo@version` | `actions/setup-dotnet@v5`, `signpath/github-action-submit-signing-request@v1` |
| **Runner** | A máquina em que um job roda. Os runners hospedados pelo GitHub são VMs novas (`windows-latest`, `ubuntu-latest`) | Windows para compilar, Ubuntu para criar a tag |
| **Expressão** `${{ ... }}` | Avaliada pelo GitHub antes de o passo rodar | `${{ inputs.tag \|\| github.ref_name }}` |
| **Contextos** | Dados disponíveis para as expressões: `github`, `env`, `vars`, `secrets`, `steps`, `needs`, `inputs` | `github.event.workflow_run.head_sha` |
| **Secrets** / **variáveis** | Configurações do repositório: secrets são criptografados e mascarados nos logs; variáveis são texto puro | `secrets.SIGNPATH_API_TOKEN`, `vars.SIGNPATH_ORGANIZATION_ID` |
| **Artefato** | Um arquivo que uma execução envia para guardar (para jobs posteriores ou outros serviços) | `unsigned-executables` |
| **`GITHUB_TOKEN`** | Um token que o GitHub cria para cada execução, com as permissões que o workflow declara | `contents: read` no CI, `contents: write` para as releases |

### Anatomia de um workflow (o `ci.yml` do Earshot, encurtado)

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

O código de saída de cada passo decide: diferente de zero faz o passo falhar, o que faz o job falhar, o que faz a
execução falhar (a menos que o passo diga outra coisa).

### Workflows que iniciam workflows

Dois mecanismos ligam os três workflows do Earshot ([CI e release](../05-operations/02-ci-and-release.md)):

```mermaid
flowchart LR
    CI["ci.yml"] -->|"workflow_run: completed"| AR["auto-release.yml"]
    AR -->|"uses: ./.github/workflows/release.yml<br/>(workflow_call)"| RL["release.yml"]
    TAG["uma pessoa faz push de v0.2.0"] -->|"push: tags v*"| RL
```

- **`workflow_run`**: "me rode quando o workflow X terminar". A nova execução recebe os dados da execução antiga
  (`conclusion`, `event`, `head_sha`) e precisa conferi-los: uma execução terminada pode ter falhado.
  O `auto-release.yml` exige `conclusion == 'success' && event == 'push'`.
- **`workflow_call`** (um **workflow reutilizável**): um job pode ser um outro workflow inteiro, com `inputs`
  tipados e, com `secrets: inherit`, os secrets de quem chama. O job `release` do `auto-release.yml` é o
  `release.yml`.

### A regra do `GITHUB_TOKEN` que molda o pipeline do Earshot

Eventos causados pelo próprio `GITHUB_TOKEN` da execução (fazer push de um commit ou de uma tag) **não iniciam
novas execuções de workflow**, exceto `workflow_dispatch` e `repository_dispatch`. Isso impede que um workflow
dispare a si mesmo para sempre. Então, quando o `auto-release.yml` faz push de `v0.1.36` com o seu token, o gatilho
`push: tags` do `release.yml` **não** dispara. É por isso que ele chama o `release.yml` explicitamente. Uma tag
enviada por uma pessoa, com as próprias credenciais, dispara o gatilho.

### Permissões: privilégio mínimo

`permissions:` define o que o `GITHUB_TOKEN` pode fazer. O CI declara `contents: read`: se o script de build de uma
dependência fosse malicioso, o token que ele conseguiria roubar só pode ler o código (que é público). Os workflows
de release precisam de `contents: write` para fazer push de tags e criar releases. Um workflow chamado nunca pode
receber mais do que o job que o chama concede.

### Concorrência

Um `concurrency.group` é um nome; no máximo uma execução (ou job) com esse nome roda por vez.

| Configuração | Efeito | Earshot |
|---|---|---|
| `cancel-in-progress: true` | Uma nova execução cancela a que está rodando | CI: por branch, só o push mais recente importa |
| `cancel-in-progress: false` | Uma nova execução espera a que está rodando | Auto release: dois cálculos de tag nunca podem se sobrepor |

### Limites dos runners hospedados que vale conhecer

| Limite | Valor | Relevância |
|---|---|---|
| Tempo de execução de um job em runners hospedados pelo GitHub | 6 horas | O `release.yml` espera uma aprovação humana de assinatura; o timeout dele é de 24 h, mas o job seria interrompido em 6 h |
| Estado do runner | VM nova a cada job | O `release.yml` recompila a partir da tag em vez de reaproveitar os arquivos do CI |
| Variável de ambiente `CI` | `true` nos runners | O `installer/build.ps1` só roda o teste de instalação quando ela está definida |

📚 Fonte: [Usage limits](https://docs.github.com/actions/administering-github-actions/usage-limits-billing-and-administration).

## Onde aparece no Earshot

| Arquivo | O que faz com o Actions |
|---|---|
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Compila, testa, publica os dois exes, faz um teste rápido rodando os dois, gera e testa o instalador a cada push/PR |
| [`.github/workflows/auto-release.yml`](../../../../.github/workflows/auto-release.yml) | `workflow_run` depois do CI: calcula e faz push da próxima tag de patch; chama a release com `workflow_call` |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Três gatilhos; injeção da versão; assinatura opcional pela SignPath; `.sha256`; `gh release create` |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Usa `$env:CI` para decidir se roda o teste de instalação |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `ContinuousIntegrationBuild` quando `GITHUB_ACTIONS` é `true` (caminhos reproduzíveis nos binários) |
| [`.signpath/`](../../../../.signpath) | O GitHub Actions é o "sistema de build confiável" do qual a SignPath aceita artefatos |
| `CONTRIBUTING.md` | "Every push to `main` that passes CI is released automatically" (todo push para a `main` que passa no CI é publicado automaticamente) |

## 🧪 Experimente

Só leitura, com a GitHub CLI (`gh`, com login feito), a partir da pasta do repositório:

```powershell
gh workflow list                                   # the three workflows and their state
gh run list --workflow CI --limit 5                # the last CI runs: event, branch, conclusion
gh run list --workflow "Auto release" --limit 5    # which ones produced a tag
gh release view --json tagName,assets --jq '.tagName, .assets[].name'   # what the updater will find
```

Ou, sem o `gh`, olhe a entrada do mecanismo de expressões: toda página de execução no GitHub tem um passo "Set up
job" que lista as permissões de token que ele recebeu; compare as do CI (`Contents: read`) com as do Release
(`Contents: write`).

## Para ir mais fundo

- 📚 [Understanding GitHub Actions](https://docs.github.com/actions/about-github-actions/understanding-github-actions)
- 📚 [Sintaxe de workflow](https://docs.github.com/actions/writing-workflows/workflow-syntax-for-github-actions)
- 📚 [Eventos que disparam workflows (`workflow_run`, `workflow_dispatch`)](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows)
- 📚 [Reutilizando workflows (`workflow_call`, `secrets: inherit`)](https://docs.github.com/actions/sharing-automations/reusing-workflows)
- 📚 [`GITHUB_TOKEN`: permissões e regras de disparo](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication)
- 📚 [Reforço de segurança para o GitHub Actions](https://docs.github.com/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions)
- Nesta wiki: [CI e release](../05-operations/02-ci-and-release.md), [Assinatura de código](code-signing.md),
  [Versionamento semântico](semantic-versioning.md).

## Autoavaliação

1. Qual a diferença entre um job e um step?
   <details><summary>Resposta</summary>Um job roda num runner (uma máquina nova) e contém steps; os steps rodam em ordem nessa máquina e compartilham os arquivos dela. Jobs separados não compartilham arquivos, a menos que enviem/baixem artefatos ou outputs.</details>
2. Por que o `auto-release.yml` confere `conclusion == 'success'`?
   <details><summary>Resposta</summary>O <code>workflow_run</code> com <code>types: [completed]</code> dispara para toda execução terminada, incluindo as que falharam e as canceladas.</details>
3. Por que a tag enviada pelo `auto-release.yml` não inicia o `release.yml`?
   <details><summary>Resposta</summary>Eventos criados com o <code>GITHUB_TOKEN</code> não disparam novas execuções de workflow (prevenção de laços). Em vez disso, o workflow chama o <code>release.yml</code> diretamente.</details>
4. O que `secrets: inherit` faz, e por que o Earshot precisa dele?
   <details><summary>Resposta</summary>Ele passa os secrets de quem chama para um workflow reutilizável. Sem ele, o <code>release.yml</code>, quando chamado, não veria o <code>SIGNPATH_API_TOKEN</code>.</details>
5. O CI usa `cancel-in-progress: true`, o auto-release usa `false`. Por que a diferença?
   <details><summary>Resposta</summary>Para o CI, só o push mais recente de uma branch importa, então as execuções mais antigas podem ser descartadas. Para criar tags, cancelar uma execução no meio poderia deixar uma tag enviada sem release, e execuções em paralelo poderiam calcular o mesmo número; as execuções precisam esperar na fila.</details>
6. Contra o que `permissions: contents: read` protege?
   <details><summary>Resposta</summary>Contra um passo comprometido (por exemplo, o script de build de um pacote malicioso) roubar um token capaz de fazer push de código ou de tags.</details>

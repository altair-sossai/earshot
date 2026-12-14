# La skill para agentes: analyze-meeting

[← App: páginas](app-pages.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Pruebas →](../04-tests/01-tests.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Carpeta: [`skills/analyze-meeting`](../../../../skills/analyze-meeting) y el instalador en
[`src/Earshot.Cli/Commands/SkillCommand.cs`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs)

```
skills/analyze-meeting/
└── SKILL.md               ← instrucciones para un agente de código: transcripción → informe + archivo de resumen (253 líneas)
src/Earshot.Cli/
├── Earshot.Cli.csproj     ← incrusta SKILL.md en earshot.exe como "Earshot.Skills.analyze-meeting.SKILL.md"
└── Commands/
    ├── SkillCommand.cs    ← "earshot skill install" y "skill remove": SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand, SkillRemoveCommand
    └── ConnectCommand.cs  ← "earshot connect": Claude y Codex buscan en las reuniones, y reciben también la skill
src/Earshot.Core/Agents/
├── AgentConnector.cs      ← quién está en este ordenador, quién está conectado; conecta y desconecta
├── CodexConfig.cs         ← la tabla de Earshot en el config.toml de Codex
└── ClaudeDesktopConfig.cs ← la entrada de Earshot en el claude_desktop_config.json de la app Claude
```

Piezas fuera de la carpeta que participan:

| Pieza | Papel |
|---|---|
| [`Core/Output/MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs) | `Suffix = ".summary.md"`: el archivo que la skill escribe y Earshot lee (nunca escribe). |
| [`Core/Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | Lee el front matter YAML (`subject`, `tags`, `people`, `summary`) que la skill pone al principio del resumen. Ver [core-output.md](core-output.md). |
| `Details.FromSummary` (`EarshotOptions`) | Por defecto `true`: usa los detalles que escribió un agente; tienen prioridad sobre los locales. |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Borra `<name>.summary.md` junto con su transcripción. |
| `earshot transcribe --from --to --no-save`, `earshot vocabulary`, `earshot config show` | Comandos que la skill le indica al agente que ejecute. Ver [cli-program-and-commands.md](cli-program-and-commands.md). |
| `earshot mcp` | La otra forma en que los agentes llegan a las reuniones (buscar/leer), ver [json-rpc y MCP](../08-concepts/json-rpc-and-mcp.md); `earshot connect` lo configura ([más abajo](#conectar-claude-y-codex-earshot-connect)). |
| [`tests/Earshot.Tests/Cli/SkillInstallTests.cs`](../../../../tests/Earshot.Tests/Cli/SkillInstallTests.cs) | Pruebas. |
| [`tests/Earshot.Tests/Cli/ConnectTests.cs`](../../../../tests/Earshot.Tests/Cli/ConnectTests.cs), [`AgentLinkTests.cs`](../../../../tests/Earshot.App.Tests/AgentLinkTests.cs) | Pruebas de `earshot connect` y de los botones *Conectar* de la app. |
| README "From transcript to tasks (AI agents)", "Daily workflow" | Documentación para el usuario. |

## Para qué sirve

Una transcripción es materia prima: una hora de "Speaker 2: entonces este campo de aquí...". Lo que el usuario
quiere de verdad después de una reunión con un cliente es **el trabajo**: qué se decidió, qué requisitos surgieron,
dónde cae cada uno en *su* código, las tareas en orden, las preguntas que hay que devolver. Un agente de código
(Claude Code, Codex, Copilot, Gemini CLI, Cursor, Antigravity) ya tiene el proyecto abierto y sabe leer código.
Solo hay que decirle *cómo* leer una transcripción de Earshot y *qué* producir.

Eso es una **skill**: un archivo Markdown (`SKILL.md`) en el formato abierto [Agent Skills](https://agentskills.io),
con front matter YAML (`name`, `description`) e instrucciones. Los agentes cargan la descripción de entrada y el
cuerpo solo cuando una petición coincide. Earshot incluye una, `analyze-meeting`, dentro de `earshot.exe`, y
`earshot skill install` la copia a las carpetas que leen los agentes.

> 📖 **Desde cero:** [Modelos de lenguaje grandes](../08-concepts/large-language-models.md),
> [Markdown y front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) y
> [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md) (por qué una transcripción debe leerse con espíritu crítico).

```mermaid
flowchart LR
    A["skills/analyze-meeting/SKILL.md (repo)"] -- "EmbeddedResource en el build" --> B["earshot.exe"]
    B -- "earshot skill install" --> C["~/.claude/skills/analyze-meeting/SKILL.md"]
    B --> D["~/.agents/skills/... (Codex, Copilot, Gemini CLI, Cursor)"]
    B --> E["~/.gemini/config/skills/... (Antigravity)"]
    B -- "--print" --> F["stdout (pegar en cualquier asistente)"]
    C --> G["Agente: 'analise a reunião de hoje'"]
    G --> H["Lee transcripción, capturas de pantalla, audio, código"]
    H --> I["Informe en el chat"]
    H --> J["1400-ms-teams.summary.md junto a la transcripción"]
    J -- "front matter" --> K["Lista de la app Earshot, búsqueda, MCP"]
```

## Lo que dice la skill, sección por sección

La skill son instrucciones para un modelo de lenguaje, así que su "código" es prosa. Cada sección se muestra con el
*porqué* de estar ahí. Los mensajes de commit citados salen de `git log -- skills/analyze-meeting/SKILL.md`.

### Front matter

```yaml
---
name: analyze-meeting
description: Turns Earshot meeting transcripts (Markdown with "Me", "Others" or "Speaker N" lines, screenshots, audio) into an analysis for the project in the workspace - decisions, requirements, where each lands in the code, tasks, open questions - and saves a plain-language summary next to the transcript (<name>.summary.md). Use it when the user shares a transcript or asks e.g. "analise a reunião de hoje", "faça a ata" or "what came out of this meeting?". Replies in the user's language.
---
```

- `name` es el nombre de la carpeta y la forma en que el usuario la invoca explícitamente (`/analyze-meeting <file>` en Claude Code).
- `description` es lo que el agente ve **antes** de decidir cargar la skill, así que lleva los disparadores: la
  forma de la entrada (líneas "Me", "Speaker N"), las salidas y peticiones de ejemplo, incluidas algunas en portugués
  ("analise a reunião de hoje", "faça a ata"), porque el dueño trabaja en portugués.
- Debe caber en **500 caracteres**: el límite de Codex (commit `eefaf67`; prueba `Description_fits_every_agent`).

### Introducción

Al agente se le asigna el papel de "el colega que estaba prestando atención *y* conoce el código", y se le pide
**responder en el idioma del usuario**, títulos incluidos, sea cual sea el idioma de la skill. La skill está escrita
en inglés (para que todo agente la lea bien), mientras que los títulos del informe de ejemplo están en portugués.

### 1. Encontrar y leer la transcripción

Lo que le enseña al agente sobre los archivos de Earshot (todo comprobado contra el código):

| Dato en la skill | De dónde viene |
|---|---|
| La carpeta de transcripciones es `Output.TranscriptsDir` en `%APPDATA%\Earshot\config.json`, por defecto `Documents\Earshot\Transcripts`; `earshot config show` la muestra | `EarshotPaths.ConfigDir`, `DefaultTranscriptsDir` |
| Agrupadas por día: `<TranscriptsDir>\2026-12-02\1400-ms-teams.md`; el nombre de una reunión puede estar en el nombre del archivo y en el front matter `title:` | `TranscriptWriter` / commit `1a876cd` |
| Capturas de pantalla en la carpeta del mismo nombre, incrustadas como `![Screenshot 00:12:34 - <title>](1400-ms-teams/00-12-34.png)` o como una línea de texto | [cli-screenshots.md](cli-screenshots.md) |
| Los archivos `.summary.md` no son transcripciones: nunca elegir uno como "la última reunión" | `MeetingSummary.Suffix` |
| Front matter `app`, `start`, `end`, `duration`, `language`; líneas `**[00:12:31] Speaker 1:** text` | `TranscriptWriter.RenderMarkdown` |
| Audio junto a la transcripción (`0902-teams.mp3`, `.me.mp3`, `.others.mp3` o `.wav`), listado como `audio_files:` | `Output.TranscriptAudio`, `MeetingAudioExporter` |
| Grabaciones originales `me.wav` / `others.wav` (16 kHz mono, mismo reloj) en la carpeta de la línea `audio:`, guardadas 30 días por defecto; transcripciones más antiguas: buscar el `session.json` cuyo `TranscriptPath` coincida | `SessionStore`, `Retention.Days = 30` |

También maneja **varias reuniones** ("las reuniones de hoy"): primero listarlas (hora, app, duración, tema), saltar
las vacías, una sección por reunión y después una única lista consolidada de tareas (commit `eefaf67`). Y le pide al
agente que confirme los archivos elegidos antes de un análisis largo: un archivo equivocado desperdicia una respuesta
larga y costosa.

### Comprobar un pasaje dudoso contra el audio

Cuando un nombre, número o importe no está claro, el agente no debe adivinar: o escucha el audio (si puede) o
**vuelve a transcribir solo ese tramo**:

```
earshot transcribe "<audio folder>\others.wav" --from 12:20 --to 13:10 --no-save
```

Por eso `TranscribeCommand` tiene `--from/--to` con marcas de tiempo de la grabación *completa* y `--no-save`
(imprimir, no escribir nada): el agente obtiene líneas que puede comparar una a una con la transcripción. Se sugieren
`--speaker Me`, `--diarize` y `--language en` para los casos correspondientes, y la ventana debe ser corta (una
reunión entera tarda mucho). El informe debe decir qué puntos se confirmaron con el audio.

### 2. Entender quién habla

`Me` es el usuario; `Others`, todos los demás; `Speaker N` son las voces anónimas de la diarización, **pistas, no
hechos** (dos personas fusionadas, una dividida; ver [clustering](../08-concepts/clustering.md)). Un nombre real como
etiqueta significa que Earshot reconoció una voz enseñada (`earshot voices add`): confía más en él, pero no a ciegas.
Los nombres y los roles se deducen de la conversación; "nunca inventar nombres".

### 3. Leer la transcripción con espíritu crítico

El reconocimiento de voz se equivoca con nombres y jerga; la skill da ejemplos en portugués con aspecto real
("pagar me" por Pagar.me, "es torno" por estorno, "cê esse vê" por CSV) y le pide al agente que recupere el
significado a partir del vocabulario del proyecto. Separa **decisiones**, **requisitos**, **ideas**,
**compromisos** y **preguntas abiertas**, y "gana la posición final" cuando alguien cambia de opinión.

### 4. Estudiar el proyecto antes de mapear el trabajo

Leer el README y la estructura, buscar en el código cada tema, clasificar cada requisito como **existe / parcial /
falta**, y anotar restricciones que el cliente quizá no conozca. "No cambies ningún código durante este análisis a
menos que el usuario lo pida." Esta sección es lo que convierte la skill en algo más que un resumidor: el valor está
en el vínculo con el código.

### 5. Escribir el informe

Una plantilla Markdown fija (títulos traducidos al idioma del usuario): Resumo, Participantes, Decisões (con
`[hh:mm:ss]`), Requisitos (tabla con tipo, prioridad y una breve evidencia citada con marca de tiempo), Impacto no
projeto (estado en el código con rutas de archivo, cambio, tamaño P/M/G), Tarefas sugeridas (ordenadas por
dependencia), Compromissos e prazos, Dúvidas para confirmar, Riscos y **Vocabulário para o Earshot**.

Pautas: cada afirmación cita una marca de tiempo; preferir afirmaciones verificables con rutas de archivo; marcar
las estimaciones; que se pueda leer de un vistazo; decir cada cosa una sola vez; una reunión sin sustancia recibe una
respuesta corta.

La sección de **vocabulario** cierra un ciclo: los términos que Whisper entendió mal (con la grafía correcta sacada
del código, la forma que salió y una marca de tiempo) se convierten en un comando `earshot vocabulary add ...` listo
para ejecutar. El agente debe ejecutar `earshot vocabulary` primero para saltar los términos ya conocidos, mantener
la lista corta (unos 600 caracteres; Whisper solo lee el final de su prompt, ver `VocabularyReport` en
[cli-program-and-commands.md](cli-program-and-commands.md)) y **no ejecutar el comando**: decide el usuario.

### 6. Guardar un resumen de la reunión junto a la transcripción

Añadida por el commit `37f142e` y ampliada por `9def4d5`. Cada análisis también escribe `<name>.summary.md` junto a
la transcripción (UTF-8, en el idioma del usuario), **sin que se lo pidan**, reescribiéndolo si ya existe. Es para
una persona semanas después, en frases sencillas, con un front matter fijo:

```markdown
---
subject: "<Assunto da reunião>"
tags: [<projeto>, <cliente>, <sistema ou módulo>, <tema principal>]
people: [<Nome>, <Nome>]
summary: "<Uma ou duas frases: por que a reunião aconteceu e o que saiu dela.>"
---
```

Esto es un **contrato con el código de Earshot**: `MeetingDetails` interpreta estas cuatro claves, la página
Reuniones de la app muestra el asunto como título con las etiquetas y las personas, y `earshot search` y el servidor
MCP buscan en ellos (`Details.FromSummary`). Por eso la skill es precisa con el formato: `subject` de unas 8 palabras
como máximo y nunca solo "Reunião"; de 3 a 6 tags, sin personas ni palabras genéricas; `people` nunca "Me" ni
"Speaker 1"; valores entre comillas dobles con `\"` escapado. Nada de rutas de archivo, IDs ni tablas en el resumen
(eso pertenece al informe).

### 7. Ofrecer los próximos pasos

Guardar el informe en el proyecto (`docs/meetings/...`), abrir issues, redactar un correo de seguimiento, empezar
una tarea: solo cuando el usuario esté de acuerdo. Y una regla de privacidad: las transcripciones pueden contener
información confidencial del cliente; no hacer commit de ellas ni enviarlas a servicios externos salvo que se pida.

## Cómo se incrusta

```xml
<ItemGroup>
  <!-- Agent skill (SKILL.md) that turns transcripts into project tasks; "earshot skill install" writes it out. -->
  <EmbeddedResource Include="..\..\skills\analyze-meeting\SKILL.md" LogicalName="Earshot.Skills.analyze-meeting.SKILL.md" />
</ItemGroup>
```

Un *recurso incrustado* (embedded resource) es un archivo copiado dentro del ensamblado en tiempo de build.
`LogicalName` fija el nombre con el que se busca (si no, MSBuild derivaría uno de la ruta de la carpeta). El archivo
del repositorio es la única fuente: la prueba `Repository_copy_matches_the_embedded_skill` sube desde la carpeta de
pruebas hasta `Earshot.slnx` y compara el archivo con la copia incrustada (con los finales de línea normalizados).
Como `earshot.exe` es un único archivo, la skill viaja con él y siempre es la versión que corresponde al Earshot
instalado.

## Cómo se instala

### SkillInstallSettings

| Opción | Tipo | Significado |
|---|---|---|
| `-a, --agent <AGENTS>` | `string?` | Separados por comas: `claude, codex, copilot, gemini, cursor, antigravity` o `all`. Por defecto: los agentes encontrados. |
| `-p, --project [FOLDER]` | `FlagValue<string>?` | Instalar en un proyecto. `[FOLDER]` entre corchetes = el valor es opcional: `--project` solo significa la carpeta actual. `FlagValue<T>` distingue "opción indicada" (`IsSet`) de su valor. |
| `--print` | flag | Solo imprime SKILL.md en stdout. |

`Validate()` ejecuta `SkillTargets.TryParse` sobre `--agent` para que un agente desconocido se rechace antes de
escribir nada.

### SkillTarget y SkillTargets

```csharp
public sealed record SkillTarget(string Id, string Agents, string UserFolder, string ProjectFolder);

public static readonly SkillTarget Claude = new("claude", "Claude Code", Path.Combine(".claude", "skills"), Path.Combine(".claude", "skills"));

public static readonly SkillTarget Shared = new(
    "agents",
    "Codex, GitHub Copilot, Gemini CLI, Cursor and other Agent Skills tools",
    Path.Combine(".agents", "skills"),
    Path.Combine(".agents", "skills"));

public static readonly SkillTarget Antigravity = new("antigravity", "Antigravity", Path.Combine(".gemini", "config", "skills"), Path.Combine(".agents", "skills"));
```

Tres carpetas cubren seis agentes: la mayoría lee la carpeta compartida `.agents/skills`; Claude Code y Antigravity
tienen sus propias carpetas de usuario. En un proyecto, Antigravity también lee `.agents/skills`.

| Nombre del agente | Destino |
|---|---|
| `claude` | Claude |
| `codex`, `copilot`, `gemini`, `cursor`, `agents` | Shared |
| `antigravity` | Antigravity |
| `all` | los tres |

| Método | Comportamiento |
|---|---|
| `TryParse(text, out targets, out error)` | Divide por `,`, `;` o espacio; nombre desconocido → `Unknown agent 'x'. Use: ...`. Los duplicados se fusionan y el resultado se pone en el orden fijo de `All` (así `antigravity,claude` da `claude antigravity`). Vacío → "No agent given." |
| `Detect(home)` | Mira el perfil del usuario: `.claude` → Claude; cualquiera de `.agents .codex .copilot .gemini .cursor` → Shared; `.gemini\antigravity`, `.gemini\config` o `.gemini\antigravity-cli` → Antigravity. **Si no encuentra nada → Claude y Shared**, para que el comando siempre instale en algún lugar útil. |
| `Folders(targets, project, home)` | Ruta completa por destino (perfil o proyecto), agrupada por ruta **sin distinguir mayúsculas y minúsculas**, de modo que una carpeta compartida por dos destinos se escribe una sola vez, con los nombres de los agentes unidos. En un proyecto, Shared y Antigravity apuntan ambos a `.agents/skills`: una sola escritura. |

### SkillInstallCommand

```csharp
public override int Execute(CommandContext context, SkillInstallSettings settings, CancellationToken cancellationToken)
{
    var content = ReadSkill();
    if (settings.Print)
    {
        Console.Out.Write(content);
        return 0;
    }

    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    var project = settings.Project is { IsSet: true } p
        ? Path.GetFullPath(string.IsNullOrWhiteSpace(p.Value) ? Environment.CurrentDirectory : p.Value)
        : null;
    IReadOnlyList<SkillTarget> targets;
    if (settings.Agent is not null)
    {
        SkillTargets.TryParse(settings.Agent, out targets, out _);
    }
    else
    {
        targets = project is null ? SkillTargets.Detect(home) : [SkillTargets.Claude, SkillTargets.Shared];
    }

    foreach (var (folder, agents) in SkillTargets.Folders(targets, project, home))
    {
        var target = Install(content, folder);
        Ui.Success($"Skill '{SkillName}' installed for {agents}: {target}");
    }
    // ... hints about how to ask, and about --agent
    return 0;
}
```

- `--print` escribe con `Console.Out.Write`, **no** con Spectre: el texto contiene `[` y `]` (enlaces Markdown,
  `[00:12:31]`) que Spectre leería como markup, y la salida está pensada para canalizarse (pipe) o pegarse tal cual
  (README "Using any other assistant").
- El resultado de `TryParse` no se comprueba aquí porque `Validate()` ya garantizó que tiene éxito.
- En un proyecto, sin `--agent`, escribe tanto `.claude/skills` como `.agents/skills` (detectar el perfil del
  usuario no significaría nada para un repositorio compartido con otras personas).
- `Install(content, root)` crea `<root>/analyze-meeting/SKILL.md` con `File.WriteAllText`, **sobrescribiendo** una
  versión anterior: volver a ejecutar el comando después de una actualización refresca la skill (el README lo dice).
- `ReadSkill()` lee el recurso del manifiesto `Earshot.Skills.analyze-meeting.SKILL.md`; un build sin él lanza
  "The embedded skill is missing from this build."

## Conectar Claude y Codex (`earshot connect`)

La skill le enseña a un agente a leer una transcripción que el usuario le entrega. Para **encontrar** una ("¿qué
decidimos sobre las facturas la semana pasada?") el agente necesita el [servidor MCP](../08-concepts/json-rpc-and-mcp.md)
de Earshot, es decir, una entrada en los ajustes del propio agente. Nadie debería tener que pegar un comando en un
terminal para eso, así que `earshot connect claude|codex|all` escribe la entrada e instala la skill. La app ejecuta este
mismo comando: al final de su configuración inicial y detrás de los botones *Conectar* de la página *Resúmenes con IA*
([App: páginas](app-pages.md#setupviewmodel-y-setupwindow)). Conectar no envía nada a nadie: el propio agente arranca
`earshot.exe mcp` cuando lo necesita.

[`AgentConnector`](../../../../src/Earshot.Core/Agents/AgentConnector.cs) (creado con `ForThisUser()`) conoce los lugares:

| Agente | Lugar | Cómo |
|---|---|---|
| Codex | `~/.codex/config.toml` (o la carpeta de `CODEX_HOME`) | `CodexConfig` añade la tabla `[mcp_servers.earshot]` con `command` y `args = ["mcp"]`; todas las demás líneas quedan byte a byte. |
| App Claude | `claude_desktop_config.json` en `%APPDATA%\Claude`, y en el AppData propio de la app cuando se instaló como paquete de Windows (`%LOCALAPPDATA%\Packages\Claude_*\LocalCache\Roaming\Claude`) | `ClaudeDesktopConfig` añade `mcpServers.earshot`; los demás servidores y ajustes se quedan. |
| Claude Code | su propio comando, encontrado en el `PATH` o en `~/.local/bin` | `claude mcp add earshot --scope user -- <earshot.exe> mcp` (un minuto como mucho). `~/.claude.json` solo se lee, para saber qué hay. |

| Miembro | Comportamiento |
|---|---|
| `IsFound(agent)` | Su app, su carpeta de ajustes o su comando está en este ordenador. |
| `Places(agent, exe)` | Un `AgentPlace(Name, Connected)` por cada lugar en que se usa el agente aquí: conectado cuando su entrada ejecuta **este** `earshot.exe`. Claude tiene dos, la app y Claude Code. |
| `IsConnected(agent, exe)` | Todos esos lugares están conectados. |
| `Connect(agent, exe)` | Un `AgentStep(Name, Ok, Detail)` por lugar; vacío cuando el agente no está en este ordenador. Una entrada que apunta a otra ruta (Earshot se movió o se reinstaló) se sustituye. |
| `Disconnect(agent, exe)` | Quita la entrada solo donde ejecuta este `earshot.exe`: la entrada de otra instalación nunca se toca. |
| `UserHome` | El perfil del usuario, o `<EARSHOT_HOME>\profile` para una copia con su propia carpeta de datos, que nunca llega a los agentes de verdad. |

Un archivo de ajustes que es de otro programa se cambia con cuidado: al lado queda una copia de cómo estaba antes de Earshot
(`<archivo>.earshot-backup`), el texto nuevo pasa por
[`SafeFile.WriteAllTextAtomic`](core-shared.md#safefile), y un archivo que no se puede entender (JSON roto, servidores
MCP escritos en una sola línea en el TOML) se deja como está, con un error que dice cuál es.

[`ConnectCommand`](../../../../src/Earshot.Cli/Commands/ConnectCommand.cs) imprime una línea por paso y después instala
la skill para el agente que conectó. Un agente pedido por su nombre y no encontrado es un error (código de salida 1); con
`all`, el que no está se salta. `--remove` deshace las entradas, no la skill; el desinstalador ejecuta
`earshot connect all --remove` y después `earshot skill remove` ([Instalador](../05-operations/03-installer.md)).

## Quitar la skill (`earshot skill remove`)

[`SkillRemoveCommand`](../../../../src/Earshot.Cli/Commands/SkillCommand.cs) borra la skill del perfil del usuario, en las
carpetas de todos los agentes, y cada carpeta `analyze-meeting` que quede vacía. Un archivo que el usuario cambió es suyo y
se queda. Para saberlo, compara el SHA-256 del archivo (sin contar los finales de línea) con `Published`, la lista de todos
los `SKILL.md` que Earshot ha publicado: **un cambio en la skill añade ahí su hash**, y una prueba falla hasta que se hace.
Las copias instaladas con `--project` son de los proyectos y no se buscan.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| No hay ninguna carpeta de agente en el perfil | Instala para Claude Code y en la carpeta compartida `.agents/skills`. |
| `--agent notepad` | `Validate` falla: `✗ Unknown agent 'notepad'. Use: ...`, código de salida 1, no se escribe nada. |
| El usuario editó su SKILL.md instalado | Se sobrescribe en el siguiente `skill install`; `skill remove` y el desinstalador lo dejan. |
| `--project` sin carpeta | La carpeta actual. |
| Un agente distinto de los seis | `--print` y pegar el texto como instrucciones del asistente. |
| El front matter del resumen está mal formado | El parser de Earshot no obtiene los detalles; la transcripción sigue funcionando. Ver [core-output.md](core-output.md). |
| Claude o Codex estaba abierto durante `earshot connect` | El comando avisa de que hay que cerrarlo y abrirlo de nuevo: los agentes leen sus ajustes al arrancar. |
| `config.toml` ya lista sus servidores como `mcp_servers = { ... }` | Se deja intacto; el paso falla y dice por qué, código de salida 1. |
| Se conecta un segundo Earshot desde otra carpeta | El agente tiene una sola entrada `earshot`: gana el último `connect`, y quitar la otra instalación no se la lleva. |
| La retención borró las grabaciones | La skill le dice al agente que use el `.mp3` junto a la transcripción, o que trabaje con el texto. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Efecto |
|---|---|---|
| `Details.FromSummary` | `true` | Usa el front matter de `.summary.md` como los detalles de la reunión (tiene prioridad sobre los locales). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Dónde busca el agente y dónde escribe los resúmenes. |
| `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days` | ver [core-configuration.md](core-configuration.md) | Si existe el audio que menciona la skill. |

## Pruebas

| Prueba | Qué demuestra |
|---|---|
| `SkillInstallTests.Embedded_skill_has_valid_front_matter` | Empieza con `---`, tiene `name: analyze-meeting`, una descripción y "reunião" (disparador en portugués). |
| `SkillInstallTests.Skill_saves_the_summary_where_earshot_expects_it` | La skill nombra `1400-ms-teams` + `MeetingSummary.Suffix` y tiene la sección 6: el código y las instrucciones coinciden en el nombre del archivo. |
| `SkillInstallTests.Install_writes_skill_md_and_overwrites_older_versions` | `<root>/analyze-meeting/SKILL.md`, sobrescrito. |
| `SkillInstallTests.Repository_copy_matches_the_embedded_skill` | El recurso incrustado es el archivo del repositorio. |
| `SkillInstallTests.Description_fits_every_agent` | Descripción de 1 a 500 caracteres. |
| `SkillInstallTests.Agents_map_to_skill_folders` (5 casos) | Nombres de agente → destinos, en orden fijo. |
| `SkillInstallTests.Unknown_agents_are_rejected` | El error nombra el agente inválido. |
| `SkillInstallTests.Detects_the_agents_installed_in_the_profile` | Valor por defecto, `.codex` solo, los tres. |
| `SkillInstallTests.Folders_are_written_once_per_path` | Tres carpetas de usuario; dos carpetas de proyecto, la segunda compartida con Antigravity. |
| `ConnectTests` (9 pruebas) | La tabla de Codex y la entrada de Claude se crean, cambian de ruta y se quitan mientras lo demás se queda; una ruta con comilla es TOML válido; lo que no se puede cambiar con seguridad se deja como está; un agente que no está aquí no crea nada; Claude Code se conecta con su propio comando (uno falso). |
| `AgentLinkTests` (App, 4 pruebas) | Un botón conecta y desconecta; un fallo se muestra; Claude conectado en un solo lugar dice dónde y ofrece los dos botones; un agente que no está aquí no se puede conectar. |

## Autoevaluación

1. ¿Por qué la descripción de la skill está limitada a 500 caracteres y por qué contiene frases en portugués?
   <details><summary>Respuesta</summary>Codex limita las descripciones de las skills a 500 caracteres. La descripción es lo que el agente lee para decidir si carga la skill, así que incluye las peticiones que el dueño escribe de verdad, en portugués.</details>
2. ¿Cómo vuelve a Earshot lo que produce la skill?
   <details><summary>Respuesta</summary>A través de <code>&lt;name&gt;.summary.md</code>: su front matter YAML (subject, tags, people, summary) lo lee <code>MeetingDetails</code>, y la app, <code>earshot search</code> y el servidor MCP lo muestran y buscan en él cuando <code>Details.FromSummary</code> está activado.</details>
3. ¿Por qué `skill install --print` usa `Console.Out.Write` en lugar de `AnsiConsole`?
   <details><summary>Respuesta</summary>La skill contiene corchetes que Spectre interpretaría como markup, y la salida está pensada para copiarse o canalizarse literalmente.</details>
4. ¿Por qué `earshot transcribe` conserva las marcas de tiempo de la grabación completa con `--from`?
   <details><summary>Respuesta</summary>Para que un agente que vuelve a comprobar un tramo obtenga líneas con los mismos tiempos que la transcripción y pueda compararlas directamente.</details>
5. ¿Cómo se mantiene el SKILL.md del repositorio idéntico al que está dentro de `earshot.exe`?
   <details><summary>Respuesta</summary>Es el mismo archivo, incrustado en tiempo de build con un <code>LogicalName</code> fijo; una prueba compara el archivo del repositorio con el recurso incrustado.</details>
6. ¿Por qué `SkillTargets.Folders` agrupa por ruta?
   <details><summary>Respuesta</summary>Varios destinos pueden apuntar a la misma carpeta (en un proyecto, Shared y Antigravity usan ambos <code>.agents/skills</code>); agrupar hace que se escriba una sola vez y nombra a todos los agentes atendidos.</details>

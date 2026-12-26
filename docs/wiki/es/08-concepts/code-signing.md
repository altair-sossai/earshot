# Firma de código

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** la firma de código añade a un ejecutable una firma digital, hecha con un certificado que una
> autoridad de confianza emitió al editor, para que Windows pueda saber **quién** publicó el archivo y que **ningún
> byte ha cambiado** desde entonces.

## El problema que resuelve

Cuando un usuario descarga `earshot-setup.exe`, importan dos preguntas:

1. **¿De verdad viene del proyecto Earshot?** Cualquiera puede llamar a un archivo `earshot-setup.exe`.
2. **¿Es exactamente el archivo que compiló el proyecto?** Podría haberlo modificado un mirror, un proxy o un
   malware por el camino.

Un [hash](cryptographic-hash.md) (los archivos `.sha256` de cada release) responde a la pregunta 2 solo si confías
en el origen del hash. Una **firma** responde a las dos, porque está ligada a una identidad verificada por un
tercero. Windows también la usa para la **reputación**: SmartScreen muestra "Windows protegió su PC... Editor
desconocido" ("Windows protected your PC... Unknown publisher") para una descarga sin firmar que no ha visto a
menudo. El README de Earshot avisa justo de esto: "el instalador todavía no tiene una firma digital de pago".

## Analogía

> 💡 **Analogía.** Un ejecutable firmado es una carta cerrada con un sello de lacre estampado con un anillo de
> sello. El anillo (la **clave privada**) se queda con el remitente; cualquiera puede comparar el sello con el
> dibujo conocido del remitente (el **certificado**, avalado por un notario: la **autoridad de certificación**). Un
> sello roto significa que la carta se abrió (los bytes cambiaron). La analogía se acaba en la copia: un sello de
> lacre se puede falsificar con habilidad, una firma digital no se puede falsificar sin la clave privada, y por eso
> la clave se guarda en hardware y nunca se entrega.

## Cómo funciona

### Las piezas

| Pieza | Qué es |
|---|---|
| **Par de claves** | Una clave privada (secreta, firma) y una clave pública (compartida, verifica) |
| **Certificado** | Un archivo que vincula la clave pública a un nombre ("Earshot", o el nombre de editor del servicio de firma), firmado por una autoridad de certificación (CA) |
| **Cadena de certificados** | Certificado del editor → CA intermedia → CA raíz. Windows trae una lista de raíces de confianza |
| **Authenticode** | El formato de Microsoft para firmas incrustadas en archivos de Windows (`.exe`, `.dll`, `.msi`) |
| **Sello de tiempo** (timestamp) | Un servidor de hora de confianza refrenda "esta firma existía en el momento T", para que la firma siga siendo válida después de que caduque el certificado |
| **HSM** | Hardware security module (módulo de seguridad de hardware): un dispositivo que guarda la clave privada y firma sin exportarla nunca. Hoy los certificados de firma de código tienen que guardarse en uno |

### Firmar y verificar

```mermaid
sequenceDiagram
    participant B as Build (release.yml)
    participant S as Servicio de firma (SignPath, HSM)
    participant U as Windows del usuario
    B->>S: earshot.exe (sin firmar)
    S->>S: calcula el hash del archivo (SHA-256)
    S->>S: firma el hash con la clave privada (en el HSM)
    S->>S: le pone un sello de tiempo
    S-->>B: earshot.exe + firma incrustada + cadena de certificados
    B->>U: descarga
    U->>U: vuelve a calcular el hash del archivo (mismas reglas)
    U->>U: comprueba la firma con la clave pública del certificado
    U->>U: comprueba la cadena hasta una raíz de confianza, y el sello de tiempo
    U-->>U: Válida → se muestra el nombre del editor, si no, aviso
```

Authenticode calcula el hash del archivo **excluyendo** la zona donde va la propia firma (la firma está dentro del
archivo). Así que firmar cambia los bytes del archivo y, por tanto, su SHA-256 simple; por eso Earshot calcula sus
archivos `.sha256` **después** de firmar.

### Quién puede firmar: SignPath Foundation

Un certificado de firma de código cuesta dinero cada año y exige comprobaciones de identidad y un HSM. La **SignPath
Foundation** lo ofrece gratis a proyectos de código abierto: guarda el certificado y el HSM, y solo firma archivos
que haya compilado el **sistema de build de confianza** del proyecto a partir de su repositorio público. Su primera
respuesta, en diciembre de 2026, fue que Earshot necesita más visibilidad pública antes de recibir un certificado
(README, *Code signing policy*). El workflow de release está listo para cuando eso ocurra:

```mermaid
flowchart LR
    P["dotnet publish<br/>earshot.exe, earshot-app.exe"] --> UA["upload-artifact<br/>unsigned-executables"]
    UA --> SR["acción de signpath:<br/>solicitud de firma (executables)"]
    SR --> AP{"una persona aprueba<br/>en SignPath"}
    AP --> DL["archivos firmados descargados<br/>en signed/"]
    DL --> V["¿Get-AuthenticodeSignature = Valid?"]
    V --> I["compilar el instalador con los exe firmados,<br/>firmarlo de la misma forma"]
    I --> H["calcular los .sha256 al final"]
```

- La **artifact configuration** (configuración del artefacto, `.signpath/artifact-configurations/*.xml`) describe
  qué hay dentro del zip subido y qué hacer con cada archivo:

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

- La **signing policy** (política de firma) `release-signing` exige **aprobación manual**: cada release espera a una
  persona.
- Todo está condicionado: `SIGN: ${{ vars.SIGNPATH_ORGANIZATION_ID != '' }}`. Mientras no exista la variable del
  repositorio, las releases se publican sin firmar, como hoy (commit `022c4a9`).

Más detalles en [CI y release](../05-operations/02-ci-and-release.md).

### Lo que la firma demuestra y lo que no

| Demuestra | No demuestra |
|---|---|
| El archivo lo firmó el titular de ese certificado | Que el código sea seguro o no tenga bugs |
| Ningún byte cambió desde la firma | Que el build del firmante no estuviera comprometido |
| (Con SignPath) salió del CI del proyecto, a partir de su repositorio | Que el equipo del usuario lo verifique al actualizar: el actualizador de Earshot comprueba el SHA-256, no la firma |

Aun sin certificado, cada release tiene una **atestación de artefacto**: el registro, firmado por GitHub, del workflow y
el commit que generaron cada archivo (ver [CI y release](../05-operations/02-ci-and-release.md)). SmartScreen la ignora,
pero cualquiera puede comprobarla con `gh attestation verify`.

## Dónde aparece en Earshot

| Lugar | Qué hace con la firma |
|---|---|
| [`release.yml`](../../../../.github/workflows/release.yml) | Pasos condicionados de SignPath para los ejecutables y el instalador; `Get-AuthenticodeSignature` tiene que ser `Valid` |
| [`.signpath/README.md`](../../../../.signpath/README.md) | Configuración de una sola vez: proyecto `earshot`, configuraciones `executables` e `installer`, política `release-signing`, secreto y variable |
| [`.signpath/artifact-configurations/`](../../../../.signpath/artifact-configurations) | Qué firmar en cada artefacto |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `<Product>Earshot</Product>`: el nombre de producto que exigen las configuraciones |
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `VIAddVersionKey "ProductName"`: el nombre de producto del instalador. El `uninstall.exe` generado no se firma |
| README, *Code signing policy* | Declaración pública: qué se firma, roles, aprobación, privacidad |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Solo verifica el SHA-256 (sin comprobar la firma); consulta el [modelo de amenazas](../06-security-and-privacy/01-threat-model.md) |

## 🧪 Pruébalo

Solo lectura, en PowerShell, sobre cualquier archivo de Windows:

```powershell
# A Microsoft-signed file
Get-AuthenticodeSignature "$env:SystemRoot\System32\notepad.exe" |
  Format-List Status, StatusMessage, SignatureType, @{n='Signer';e={$_.SignerCertificate.Subject}}, @{n='Timestamp';e={$_.TimeStamperCertificate.Subject}}

# Your installed Earshot (today: Status = NotSigned)
$exe = (Get-Command earshot -ErrorAction SilentlyContinue).Source
if ($exe) { Get-AuthenticodeSignature $exe | Format-List Status, StatusMessage }

# The plain hash, as in the .sha256 files
if ($exe) { (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant() }
```

El Explorador muestra lo mismo en *Propiedades → Firmas digitales* (la pestaña no aparece en los archivos sin
firmar).

## Para profundizar

- 📚 [Introducción a la firma de código (Microsoft Learn)](https://learn.microsoft.com/windows/win32/seccrypto/cryptography-tools)
- 📚 [`Get-AuthenticodeSignature`](https://learn.microsoft.com/powershell/module/microsoft.powershell.security/get-authenticodesignature)
- 📚 [SmartScreen y reputación](https://learn.microsoft.com/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/)
- 📚 [SignPath Foundation](https://signpath.org) · [Acción de GitHub de SignPath](https://github.com/signpath/github-action-submit-signing-request)
- En esta wiki: [Hash criptográfico](cryptographic-hash.md), [GitHub Actions](github-actions.md),
  [CI y release](../05-operations/02-ci-and-release.md).

## Autoevaluación

1. ¿Qué da una firma que no da un SHA-256 publicado por sí solo?
   <details><summary>Respuesta</summary>Una identidad comprobada por un tercero. Un hash solo demuestra que el archivo coincide con el hash, y un atacante que puede cambiar el archivo en la release normalmente también puede cambiar el hash que está a su lado.</details>
2. ¿Por qué los archivos `.sha256` tienen que calcularse después de firmar?
   <details><summary>Respuesta</summary>La firma está incrustada en el archivo, así que firmar cambia sus bytes y su SHA-256. El actualizador compara el archivo descargado (firmado) con el hash publicado.</details>
3. ¿Por qué un sello de tiempo forma parte de una buena firma?
   <details><summary>Respuesta</summary>Demuestra que la firma se hizo mientras el certificado era válido, así que el archivo sigue siendo válido después de que caduque el certificado.</details>
4. ¿Qué activa la firma en el workflow de release de Earshot?
   <details><summary>Respuesta</summary>La variable del repositorio <code>SIGNPATH_ORGANIZATION_ID</code> (más el secreto <code>SIGNPATH_API_TOKEN</code>); cada paso de firma tiene <code>if: env.SIGN == 'true'</code>.</details>
5. ¿Por qué la release firma los ejecutables antes de compilar el instalador?
   <details><summary>Respuesta</summary>Para que el instalador contenga los ejecutables firmados; firmar solo el instalador dejaría sin firmar los archivos instalados.</details>
6. Una vez activa la firma, ¿qué archivo de una instalación sigue sin firmar?
   <details><summary>Respuesta</summary><code>uninstall.exe</code>, que NSIS escribe en el momento de la instalación en el equipo del usuario.</details>

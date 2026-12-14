# Builds earshot-setup.exe from a published earshot.exe. On CI (or with -Test) it then installs it silently
# into a temporary folder, checks the installed executable, the uninstall entry and the PATH, and uninstalls it.
#
#   ./installer/build.ps1 -Exe publish/earshot.exe [-AppExe publish-app/earshot-app.exe] -Version 1.2.3 -Out artifacts/earshot-setup.exe [-Test]
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $AppExe,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Out,
    [switch] $Test
)

$ErrorActionPreference = 'Stop'

$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) {
    $makensis = @("${env:ProgramFiles(x86)}\NSIS\makensis.exe", "$env:ProgramFiles\NSIS\makensis.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $makensis) {
    choco install nsis -y --no-progress | Out-Null
    $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
}

$exePath = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null
$outPath = Join-Path (Resolve-Path (Split-Path -Parent $Out)).Path (Split-Path -Leaf $Out)
# The script is UTF-8 without a BOM: without saying so, makensis reads it as ANSI and the accents come out broken.
$defines = @('-INPUTCHARSET', 'UTF8', "-DVERSION=$Version", "-DEXE=$exePath", "-DOUTFILE=$outPath")
if ($AppExe) { $defines += "-DAPPEXE=$((Resolve-Path $AppExe).Path)" }
& $makensis -V2 @defines (Join-Path $PSScriptRoot 'earshot.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed ($LASTEXITCODE)" }
Write-Host "Built $outPath ($([math]::Round((Get-Item $outPath).Length / 1MB)) MB)"

# The install test writes the uninstall entry, Start menu shortcuts and a PATH entry of the current user (and
# removes them): only on CI runners, or when asked, and never where Earshot is installed with this installer.
if (-not ($Test -or $env:CI -eq 'true')) { return }
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot'
if (Test-Path $key) {
    Write-Warning 'Earshot is installed with this installer on this machine: skipping the install test.'
    return
}

function Get-UserPath { [string][Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') }
$pathBefore = Get-UserPath
$dir = Join-Path ([IO.Path]::GetTempPath()) "earshot-setup-test-$([guid]::NewGuid().ToString('N'))"
$env:EARSHOT_HOME = "$dir-home"
$install = Start-Process $outPath -ArgumentList '/S', "/D=$dir" -Wait -PassThru
if ($install.ExitCode -ne 0) { throw "Silent install failed ($($install.ExitCode))" }
$reported = (& "$dir\earshot.exe" --version).Trim()
if ($reported -ne $Version) { throw "Installed executable reports '$reported', expected '$Version'" }
if ((Get-ItemProperty $key).DisplayVersion -ne $Version) { throw 'Uninstall entry missing or wrong' }
if (-not ((Get-UserPath) -split ';' -contains $dir)) { throw 'The install folder was not added to PATH' }
if ($AppExe) {
    if (-not (Test-Path "$dir\earshot-app.exe")) { throw 'The app was not installed' }
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$([Environment]::GetFolderPath('Programs'))\Earshot\Earshot.lnk")
    if ($shortcut.TargetPath -ne "$dir\earshot-app.exe") { throw "The Start menu shortcut opens '$($shortcut.TargetPath)', not the app" }
}

# _?= runs the uninstaller in place and lets -Wait wait for it (normally it copies itself to %TEMP% and returns
# at once); it then cannot delete itself, so uninstall.exe stays behind here.
$uninstall = Start-Process "$dir\uninstall.exe" -ArgumentList '/S', "_?=$dir" -Wait -PassThru
if ($uninstall.ExitCode -ne 0) { throw "Silent uninstall failed ($($uninstall.ExitCode))" }
if ((Test-Path "$dir\earshot.exe") -or (Test-Path "$dir\earshot-app.exe") -or (Test-Path $key)) { throw 'Uninstall left files or its registry entry behind' }
$pathAfter = Get-UserPath
if ($pathAfter -cne $pathBefore) {
    Write-Host "PATH before uninstall test: [$pathBefore]"
    Write-Host "PATH after uninstall:       [$pathAfter]"
    throw 'Uninstall did not restore PATH'
}
Remove-Item -Recurse -Force $dir, $env:EARSHOT_HOME -ErrorAction SilentlyContinue
Write-Host 'Install, version, uninstall entry, PATH and uninstall checked.'

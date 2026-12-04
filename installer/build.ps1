# Builds earshot-setup.exe from a published earshot.exe, then installs it silently into a temporary folder,
# checks the installed executable and uninstalls it. Used by CI and the release workflow.
#
#   ./installer/build.ps1 -Exe publish/earshot.exe -Version 1.2.3 -Out artifacts/earshot-setup.exe
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Out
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
& $makensis -V2 "-DVERSION=$Version" "-DEXE=$exePath" "-DOUTFILE=$outPath" (Join-Path $PSScriptRoot 'earshot.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed ($LASTEXITCODE)" }

# Smoke test, isolated from any real installation: own folder, own data folder. Skipped where Earshot is
# installed with this installer, whose uninstall entry and shortcuts the test would replace and remove.
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot'
if (Test-Path $key) {
    Write-Warning "Earshot is installed on this machine: skipping the install test. Built $outPath"
    return
}

$dir = Join-Path ([IO.Path]::GetTempPath()) "earshot-setup-test-$([guid]::NewGuid().ToString('N'))"
$env:EARSHOT_HOME = "$dir-home"
$install = Start-Process $outPath -ArgumentList '/S', "/D=$dir" -Wait -PassThru
if ($install.ExitCode -ne 0) { throw "Silent install failed ($($install.ExitCode))" }
$reported = (& "$dir\earshot.exe" --version).Trim()
if ($reported -ne $Version) { throw "Installed executable reports '$reported', expected '$Version'" }
if ((Get-ItemProperty $key).DisplayVersion -ne $Version) { throw 'Uninstall entry missing or wrong' }

Start-Process "$dir\uninstall.exe" -ArgumentList '/S' | Out-Null
for ($i = 0; $i -lt 60 -and (Test-Path "$dir\earshot.exe"); $i++) { Start-Sleep 1 }
Start-Sleep 2
if ((Test-Path "$dir\earshot.exe") -or (Test-Path $key)) { throw 'Uninstall left files or its registry entry behind' }
Remove-Item -Recurse -Force $dir, $env:EARSHOT_HOME -ErrorAction SilentlyContinue
Write-Host "Built and tested $outPath ($([math]::Round((Get-Item $outPath).Length / 1MB)) MB)"

# Adds or removes a folder in the current user's PATH, keeping the other entries exactly as written
# (unexpanded %VARIABLES%, the value's registry type, any length). Run by the installer and uninstaller.
#
#   path.ps1 add|remove <folder> [<registry key under HKCU>]
param(
    [Parameter(Mandatory)] [ValidateSet('add', 'remove')] [string] $Action,
    [Parameter(Mandatory)] [string] $Dir,
    [string] $Key = 'Environment'
)

$ErrorActionPreference = 'Stop'
$dir = $Dir.TrimEnd('\')
$env = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key, $true)
try {
    $current = [string]$env.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $kind = if ($env.GetValueNames() -contains 'Path') { $env.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
    $entries = @($current -split ';' | Where-Object { $_ -ne '' })
    $same = { param($entry) $entry.TrimEnd('\') -ieq $dir }

    if ($Action -eq 'add') {
        if (@($entries | Where-Object { & $same $_ }).Count -gt 0) { return }
        $entries += $dir
    } else {
        $kept = @($entries | Where-Object { -not (& $same $_) })
        if ($kept.Count -eq $entries.Count) { return }
        $entries = $kept
    }

    if ($entries.Count -eq 0) {
        $env.DeleteValue('Path', $false)
    } else {
        $env.SetValue('Path', ($entries -join ';'), $kind)
    }
} finally {
    $env.Dispose()
}

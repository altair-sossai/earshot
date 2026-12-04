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

Add-Type -Namespace Earshot -Name Native -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);
'@

# The same folder can be written several ways (C:\Users\RUNNER~1\..., %LOCALAPPDATA%\..., a trailing \):
# compare the full, long, expanded form.
function Get-Canonical([string] $path) {
    $expanded = [Environment]::ExpandEnvironmentVariables($path).Trim().TrimEnd('\')
    if ($expanded -eq '') { return '' }
    try { $expanded = [IO.Path]::GetFullPath($expanded) } catch { return $expanded }
    $long = New-Object System.Text.StringBuilder 32768
    if ([Earshot.Native]::GetLongPathName($expanded, $long, 32768) -gt 0) { $expanded = $long.ToString() }
    return $expanded.TrimEnd('\')
}

$target = Get-Canonical $Dir
$env = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key, $true)
try {
    $current = [string]$env.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $kind = if ($env.GetValueNames() -contains 'Path') { $env.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
    # Only our own entry changes: the rest of the text (empty entries, a trailing ';') stays as it was, so an
    # uninstall gives back exactly the PATH from before the install.
    $entries = @($current -split ';')
    $isTarget = { param($entry) $entry -ne '' -and (Get-Canonical $entry) -ieq $target }

    if ($Action -eq 'add') {
        if (@($entries | Where-Object { & $isTarget $_ }).Count -gt 0) { return }
        $folder = $Dir.TrimEnd('\')
        $new = if ($current -eq '') { $folder } elseif ($current.EndsWith(';')) { "$current$folder;" } else { "$current;$folder" }
    } else {
        $kept = @($entries | Where-Object { -not (& $isTarget $_) })
        if ($kept.Count -eq $entries.Count) { return }
        $new = $kept -join ';'
    }

    if ($new -eq '') {
        $env.DeleteValue('Path', $false)
    } else {
        $env.SetValue('Path', $new, $kind)
    }
} finally {
    $env.Dispose()
}

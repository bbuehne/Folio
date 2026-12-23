<#
.SYNOPSIS
Keeps WebView2 on the graphics adapter chosen for it in Windows Settings (ADR 0852).

.DESCRIPTION
Windows stores that choice for the full path of a program, and WebView2's path contains its version, so every update loses it.
This script copies the choice of the newest version that has one to the newest installed version. It changes nothing else, never
replaces a choice, and needs no administrator rights: the choices are in the user's own part of the registry.

  (no switch)   copies the choice now, if it is missing
  -Install      copies the script to %LOCALAPPDATA%\WebView2GpuPin, runs it now, and adds a scheduled task for every sign-in
  -Uninstall    removes the task and the copy; the choices stay

For a developer's computer. Not part of Folio's installation.
#>
[CmdletBinding(DefaultParameterSetName = 'Update')]
param(
    [Parameter(ParameterSetName = 'Install', Mandatory)][switch] $Install,
    [Parameter(ParameterSetName = 'Uninstall', Mandatory)][switch] $Uninstall,
    # For tests.
    [string] $RuntimeRoot = "${env:ProgramFiles(x86)}\Microsoft\EdgeWebView\Application",
    [string] $PreferencesKey = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
)

$ErrorActionPreference = 'Stop'
$exe = 'msedgewebview2.exe'
$taskName = 'WebView2 GPU pin'
$home_ = Join-Path $env:LOCALAPPDATA 'WebView2GpuPin'

function ConvertTo-Version([string] $Text) {
    $version = $null
    if ([version]::TryParse($Text, [ref] $version)) { $version }
}

function Update-Pin {
    $newest = Get-ChildItem -LiteralPath $RuntimeRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { (ConvertTo-Version $_.Name) -and (Test-Path -LiteralPath (Join-Path $_.FullName $exe)) } |
        Sort-Object { ConvertTo-Version $_.Name } | Select-Object -Last 1
    if (-not $newest) { return "No WebView2 found in $RuntimeRoot. Nothing changed." }

    $target = Join-Path (Join-Path $RuntimeRoot $newest.Name) $exe
    $key = Get-Item -LiteralPath $PreferencesKey -ErrorAction SilentlyContinue
    $names = if ($key) { @($key.GetValueNames()) } else { @() }
    if ($names -contains $target) { return "WebView2 $($newest.Name) already has a choice. Nothing changed." }

    $pattern = '^' + [regex]::Escape($RuntimeRoot.TrimEnd('\')) + '\\([0-9.]+)\\' + [regex]::Escape($exe) + '$'
    $source = $names |
        Where-Object { $_ -match $pattern -and (ConvertTo-Version ($_ -replace $pattern, '$1')) -and $key.GetValue($_) -match 'SpecificAdapter=' } |
        Sort-Object { ConvertTo-Version ($_ -replace $pattern, '$1') } | Select-Object -Last 1
    if (-not $source) { throw "No earlier WebView2 version has a graphics adapter chosen, so there is nothing to copy. Choose one in Settings > System > Display > Graphics for $target." }

    New-ItemProperty -LiteralPath $PreferencesKey -Name $target -Value $key.GetValue($source) -PropertyType String | Out-Null
    "WebView2 $($newest.Name) now uses the adapter chosen for $($source -replace $pattern, '$1'). Programs that are running keep the old one until they are started again."
}

if ($Uninstall) {
    if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $taskName -Confirm:$false }
    $copy = Join-Path $home_ 'Update-GpuPin.ps1'
    if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy }
    if ((Test-Path -LiteralPath $home_) -and -not (Get-ChildItem -LiteralPath $home_ -Force)) { Remove-Item -LiteralPath $home_ }
    'Removed the sign-in task. The choices in Windows Settings stay.'
    return
}

Update-Pin
if (-not $Install) { return }

# A copy, so that the task does not depend on what is checked out here.
New-Item -ItemType Directory -Path $home_ -Force | Out-Null
$copy = Join-Path $home_ 'Update-GpuPin.ps1'
Copy-Item -LiteralPath $PSCommandPath -Destination $copy -Force
$me = [Security.Principal.WindowsIdentity]::GetCurrent().Name
# conhost --headless: no window flashes up at sign-in.
$action = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\conhost.exe" -Argument "--headless `"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$copy`""
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 2)
$principal = New-ScheduledTaskPrincipal -UserId $me -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $me) -Settings $settings -Principal $principal -Force `
    -Description 'Copies the graphics adapter chosen for WebView2 to its newest version.' | Out-Null
"Added the task '$taskName'. It runs when you sign in. To remove it, run this script with -Uninstall."

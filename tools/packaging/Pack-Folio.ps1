<#
.SYNOPSIS
    Builds a Velopack release of Folio: self-contained win-x64 publish (web layer included), then vpk pack.

.DESCRIPTION
    ADR 0700, 0701, docs/RELEASING.md. Runs locally with no secrets and no network access beyond NuGet and pnpm restores.
    It never installs anything, never touches %LOCALAPPDATA%\FolioApp, HKCU or the Start menu, and never publishes:
    the output is a folder of release files (Setup.exe, portable zip, full/delta nupkg, releases.<channel>.json).

    Steps:
      1. dotnet tool restore (vpk, pinned in dotnet-tools.json to the same version as the Velopack NuGet package)
      2. dotnet publish Folio.App.Wpf -c Release -r win-x64 --self-contained (this also runs the pnpm web build,
         src/Folio.App.Wpf/build/FolioWeb.targets, and copies dist\ to web\)
      3. checks the publish folder (Folio.exe, web\editor.html, the .NET runtime, Velopack.dll)
      4. vpk pack (packId FolioApp, channel win, WebView2 bootstrapper, Start menu shortcut only)
      5. prints the produced files and their sizes

.PARAMETER Version
    SemVer 2 version of the release. Default: 0.0.1-local.<UTC timestamp> (Velopack needs at least 0.0.1), so local runs never collide with a release.

.PARAMETER OutputDir
    Where the release files go. Default: artifacts\releases (git-ignored). Emptied first unless -KeepPrevious.

.PARAMETER KeepPrevious
    Keep earlier releases in OutputDir (the release workflow downloads the previous release there so vpk can build a delta).

.PARAMETER ReleaseNotes
    Optional Markdown file with the release notes (shown by Velopack and stored in the package).

.PARAMETER SignParams
    Optional signtool.exe parameters (without "sign"), passed to vpk --signParams. Folio has no certificate; releases are
    unsigned (ADR 0704). Never put a password here on a shared machine; use the certificate store (/sha1 or /n).

.PARAMETER AzureTrustedSignFile
    Optional path to an Azure Trusted Signing metadata.json, passed to vpk --azureTrustedSignFile (ADR 0704).

.EXAMPLE
    pwsh tools/packaging/Pack-Folio.ps1
    pwsh tools/packaging/Pack-Folio.ps1 -Version 1.0.0 -ReleaseNotes docs/release-notes/1.0.0.md
#>
[CmdletBinding()]
param(
    [string] $Version = ('0.0.1-local.' + [DateTime]::UtcNow.ToString('yyyyMMddHHmmss')),
    [string] $OutputDir = '',
    [switch] $KeepPrevious,
    [string] $ReleaseNotes = '',
    [string] $SignParams = '',
    [string] $AzureTrustedSignFile = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---- Fixed release identity. Folio.Core.Updates.UpdateFeed holds the same values; UpdateFeedConsistencyTests checks them. ----
$PackId = 'FolioApp'          # ADR 0010: never "Folio" (the data folder)
$Channel = 'win'              # UpdateFeed.StableChannel
$Runtime = 'win-x64'
$MainExe = 'Folio.exe'
$PackTitle = 'Folio'
$PackAuthors = 'Folio contributors'
$Framework = 'webview2'       # ADR 0701: WebView2 Evergreen bootstrapper; .NET is bundled (self-contained)
$Shortcuts = 'StartMenuRoot'  # no desktop shortcut

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ($OutputDir -eq '') { $OutputDir = Join-Path $RepoRoot 'artifacts\releases' }
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
$PublishDir = Join-Path $RepoRoot "artifacts\publish\$Runtime"
$Project = Join-Path $RepoRoot 'src\Folio.App.Wpf\Folio.App.Wpf.csproj'

function Invoke-Step([string] $Name, [scriptblock] $Body) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Body
    if ($LASTEXITCODE -ne 0) { throw "$Name failed (exit $LASTEXITCODE)" }
}

# SemVer 2 (what Velopack accepts): MAJOR.MINOR.PATCH[-prerelease][+build]
if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$') {
    throw "Version '$Version' is not a SemVer 2 version (for example 1.2.0 or 1.2.0-beta.1)."
}
if ($ReleaseNotes -ne '' -and -not (Test-Path -LiteralPath $ReleaseNotes -PathType Leaf)) {
    throw "Release notes file not found: $ReleaseNotes"
}

Write-Host "Folio $Version ($Runtime, self-contained) -> $OutputDir"
Push-Location $RepoRoot
try {
    Invoke-Step 'Restore local dotnet tools (vpk)' { dotnet tool restore }

    if (Test-Path -LiteralPath $PublishDir) { Remove-Item -LiteralPath $PublishDir -Recurse -Force }
    if (-not $KeepPrevious -and (Test-Path -LiteralPath $OutputDir)) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

    # SatelliteResourceLanguages=en: Folio's UI is English only, so the framework's localized resource folders are left out.
    Invoke-Step 'Publish Folio (self-contained, includes the web build)' {
        dotnet publish $Project -c Release -r $Runtime --self-contained true `
            "-p:Version=$Version" -p:PublishReadyToRun=false -p:DebugType=none -p:SatelliteResourceLanguages=en -o $PublishDir
    }

    foreach ($required in @($MainExe, 'web\editor.html', 'Velopack.dll', 'coreclr.dll', 'PresentationFramework.dll', 'Microsoft.Web.WebView2.Core.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $PublishDir $required))) {
            throw "The publish folder is missing $required; refusing to pack an incomplete app."
        }
    }

    $vpkArgs = @(
        'vpk', '--skip-updates', 'pack',
        '--packId', $PackId,
        '--packVersion', $Version,
        '--packDir', $PublishDir,
        '--mainExe', $MainExe,
        '--packTitle', $PackTitle,
        '--packAuthors', $PackAuthors,
        '--channel', $Channel,
        '--runtime', $Runtime,
        '--framework', $Framework,
        '--shortcuts', $Shortcuts,
        '--outputDir', $OutputDir
    )
    if ($ReleaseNotes -ne '') { $vpkArgs += @('--releaseNotes', (Resolve-Path -LiteralPath $ReleaseNotes).Path) }
    if ($SignParams -ne '') { $vpkArgs += @('--signParams', $SignParams) }
    if ($AzureTrustedSignFile -ne '') { $vpkArgs += @('--azureTrustedSignFile', $AzureTrustedSignFile) }
    if ($SignParams -eq '' -and $AzureTrustedSignFile -eq '') {
        Write-Warning 'No signing configured: the release is unsigned and Windows SmartScreen will warn on first run (ADR 0704).'
    }

    Invoke-Step 'vpk pack' { dotnet @vpkArgs }

    Write-Host ''
    Write-Host "Release files in ${OutputDir}:"
    Get-ChildItem -LiteralPath $OutputDir -File | Sort-Object Name | ForEach-Object {
        '{0,12:N0}  {1}' -f $_.Length, $_.Name
    }
    $publishBytes = (Get-ChildItem -LiteralPath $PublishDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
    $publishCount = (Get-ChildItem -LiteralPath $PublishDir -Recurse -File).Count
    Write-Host ('Publish folder: {0:N0} bytes in {1} files ({2})' -f $publishBytes, $publishCount, $PublishDir)
}
finally {
    Pop-Location
}

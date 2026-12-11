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
      3. dotnet publish Folio.Cli NativeAOT to bin\folio.exe (the `folio` command the install puts on the user's PATH, ADR 0722)
      4. checks the publish folder (Folio.exe, web\editor.html, the .NET runtime, Velopack.dll, bin\folio.exe alone in bin\)
      5. runs tests\Folio.Cli.Tests against that bin\folio.exe (arguments, exit codes, handles, git using it as its editor)
      6. vpk pack (packId FolioApp, channel win, WebView2 bootstrapper, Start menu shortcut only)
      7. prints the produced files and their sizes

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

.PARAMETER SkipLauncherTests
    Do not run tests\Folio.Cli.Tests against the published launcher (step 5). For quick local packs only.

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
    [string] $AzureTrustedSignFile = '',
    [switch] $SkipLauncherTests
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
# The app (self-contained) and the NativeAOT `folio` launcher both ship this patched .NET runtime instead of the SDK's
# bundled 10.0.10, which NuGet audit flags (GHSA-p3jp-9v83-76w9, Brotli decoder, fixed in 10.0.14). ADR 0701, 0722, folio-4x5.10.
$RuntimeVersion = '10.0.16'
$MinimumRuntime = [version]'10.0.14'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ($OutputDir -eq '') { $OutputDir = Join-Path $RepoRoot 'artifacts\releases' }
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
$PublishDir = Join-Path $RepoRoot "artifacts\publish\$Runtime"
$Project = Join-Path $RepoRoot 'src\Folio.App.Wpf\Folio.App.Wpf.csproj'
$LauncherProject = Join-Path $RepoRoot 'src\Folio.Cli\Folio.Cli.csproj'
$LauncherDir = Join-Path $PublishDir 'bin'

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
        dotnet publish $Project -c Release -r $Runtime --self-contained true "-p:RuntimeFrameworkVersion=$RuntimeVersion" `
            "-p:Version=$Version" -p:PublishReadyToRun=false -p:DebugType=none -p:SatelliteResourceLanguages=en -o $PublishDir
    }

    # NativeAOT links with the MSVC tools; their vcvarsall.bat calls vswhere.exe from PATH, which a plain shell may lack.
    $vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if ((Test-Path -LiteralPath (Join-Path $vsInstaller 'vswhere.exe')) -and -not (Get-Command vswhere.exe -ErrorAction SilentlyContinue)) {
        $env:PATH = "$vsInstaller;$env:PATH"
    }
    Invoke-Step 'Publish the folio launcher (NativeAOT) to bin\' {
        dotnet publish $LauncherProject -c Release -r $Runtime -p:FolioPublishLauncher=true "-p:RuntimeFrameworkVersion=$RuntimeVersion" `
            "-p:Version=$Version" -p:DebugType=none -o $LauncherDir
    }

    foreach ($required in @($MainExe, 'Assets\Markdown.ico', 'Assets\Html.ico', 'web\editor.html', 'Velopack.dll', 'coreclr.dll', 'PresentationFramework.dll', 'Microsoft.Web.WebView2.Core.dll', 'bin\folio.exe')) {
        if (-not (Test-Path -LiteralPath (Join-Path $PublishDir $required))) {
            throw "The publish folder is missing $required; refusing to pack an incomplete app."
        }
    }
    # The bundled runtime must carry the security fix (folio-4x5.10): check the runtime packs the publish actually used, from
    # the app's deps.json (native DLLs report build numbers, not the .NET version).
    $depsFile = Join-Path $PublishDir ([System.IO.Path]::ChangeExtension($MainExe, '.deps.json'))
    $packs = @((Get-Content -LiteralPath $depsFile -Raw | ConvertFrom-Json).libraries.PSObject.Properties.Name | Where-Object { $_ -like 'runtimepack.*' })
    if ($packs.Count -eq 0) { throw "No runtime packs listed in $depsFile; cannot check the bundled .NET runtime." }
    foreach ($pack in $packs) {
        $packVersion = [version](($pack -split '/')[1] -split '-')[0]
        if ($packVersion -lt $MinimumRuntime) {
            throw "$pack is older than $MinimumRuntime; the package must ship a patched .NET runtime (GHSA-p3jp-9v83-76w9)."
        }
        Write-Host "Runtime check: $pack"
    }

    # bin\ goes on the user's PATH: it must hold the launcher and nothing else (no DLLs other programs could pick up).
    $binFiles = @(Get-ChildItem -LiteralPath $LauncherDir -Force | ForEach-Object Name)
    if ($binFiles.Count -ne 1 -or $binFiles[0] -ne 'folio.exe') {
        throw "bin\ must contain only folio.exe, found: $($binFiles -join ', ')"
    }

    if (-not $SkipLauncherTests) {
        $env:FOLIO_LAUNCHER_UNDER_TEST = Join-Path $LauncherDir 'folio.exe'
        try {
            Invoke-Step 'Test the published launcher (tests\Folio.Cli.Tests)' {
                dotnet test --project (Join-Path $RepoRoot 'tests\Folio.Cli.Tests\Folio.Cli.Tests.csproj') -c Release
            }
        }
        finally {
            Remove-Item Env:\FOLIO_LAUNCHER_UNDER_TEST -ErrorAction SilentlyContinue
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
        '--icon', (Join-Path $RepoRoot 'src\Folio.App.Wpf\Assets\Folio.ico'),
        '--splashImage', (Join-Path $RepoRoot 'assets\brand\installer-splash.png'),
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

<#
.SYNOPSIS
    Builds a Velopack release of Folio: self-contained win-x64 publish (web layer included), then vpk pack.

.DESCRIPTION
    ADR 0700, 0701, docs/RELEASING.md. Runs locally with no secrets and no network access beyond NuGet and pnpm restores.
    It never installs anything, never touches %LOCALAPPDATA%\FolioApp, HKCU or the Start menu, and never publishes:
    the output is a folder of release files (Folio-Setup.exe, portable zip, full/delta nupkg, releases.<channel>.json).
    It never runs Folio-Setup.exe or Velopack's Setup except Folio-Setup.exe --dry-run, which shows and installs nothing.

    Steps:
      1. dotnet tool restore (vpk, pinned in dotnet-tools.json to the same version as the Velopack NuGet package)
      2. dotnet publish Folio.App.Wpf -c Release -r win-x64 --self-contained (this also runs the pnpm web build,
         src/Folio.App.Wpf/build/FolioWeb.targets, and copies dist\ to web\)
      3. dotnet publish Folio.Cli NativeAOT to bin\folio.exe (the `folio` command the install puts on the user's PATH, ADR 0722)
         and Folio.PreviewHandler self-contained into the same folder (the opt-in Explorer preview pane handler, ADR 0736;
         same .NET runtime, so it adds only its own few files)
      4. checks the publish folder (Folio.exe, Folio.PreviewHandler.exe, web\editor.html, web\explorer-preview.html, docs\USER_GUIDE.md and docs\GETTING_STARTED.md, the
         .NET runtime, Velopack.dll, bin\folio.exe alone in bin\)
      5. runs tests\Folio.Cli.Tests against that bin\folio.exe (arguments, exit codes, handles, git using it as its editor)
      6. vpk pack (packId FolioApp, channel win, WebView2 bootstrapper, Start menu shortcut only)
      7. publishes src\Folio.Setup NativeAOT as Folio-Setup.exe with Velopack's FolioApp-win-Setup.exe embedded (ADR 0732):
         the installer users download, which asks Install / Cancel before running Velopack's Setup. Velopack's own Setup
         moves out of the release folder to artifacts\velopack-setup\, and assets.<channel>.json lists Folio-Setup.exe as
         the installer, so `vpk upload` offers only Folio-Setup.exe (the update feed files are unchanged)
      8. signs Folio-Setup.exe the same way vpk signs everything else (-SignParams / -AzureTrustedSignFile), if configured
      9. runs Folio-Setup.exe --dry-run: the confirm text, the dialog's manifest and icon, and the embedded installer's SHA-256
     10. prints the produced files and their sizes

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
    Folio-Setup.exe is signed with the same parameters and vpk's own signtool.exe (ADR 0732).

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
# The Explorer preview pane handler (folio-4x5.4, ADR 0736): an out-of-process COM server beside Folio.exe.
$PreviewHandlerProject = Join-Path $RepoRoot 'src\Folio.PreviewHandler\Folio.PreviewHandler.csproj'
$PreviewHandlerExe = 'Folio.PreviewHandler.exe'
$PreviewHandlerPublishDir = Join-Path $RepoRoot "artifacts\publish\preview-handler-$Runtime"
# Files the app and the handler both publish but that legitimately differ: the app's copy stays. WindowsBase.dll is WPF's
# real assembly in the app and a small type-forwarding facade from the base runtime in the handler (which never loads it).
$PreviewHandlerKeepAppCopy = @('WindowsBase.dll')
# Folio-Setup.exe (ADR 0732): the file users download; Velopack's one-click Setup is embedded in it.
$SetupProject = Join-Path $RepoRoot 'src\Folio.Setup\Folio.Setup.csproj'
$SetupPublishDir = Join-Path $RepoRoot 'artifacts\publish\setup'
$VelopackSetupDir = Join-Path $RepoRoot 'artifacts\velopack-setup'
$VelopackSetupName = "$PackId-$Channel-Setup.exe"
$BootstrapperName = 'Folio-Setup.exe'

function Invoke-Step([string] $Name, [scriptblock] $Body) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Body
    if ($LASTEXITCODE -ne 0) { throw "$Name failed (exit $LASTEXITCODE)" }
}

# Signs one file the way vpk 1.2.161 signs the package (src/vpk/Velopack.Packaging.Windows: CodeSign.cs and
# WindowsPackCommandRunner.cs): vpk's bundled signtool.exe, "sign <SignParams> <file>" through cmd.exe, or for Azure
# Trusted Signing the same fixed parameters vpk uses with the Azure dlib that ships next to that signtool. ADR 0704, 0732.
function Invoke-SignFile([string] $File) {
    $vpkVersion = (Get-Content -LiteralPath (Join-Path $RepoRoot 'dotnet-tools.json') -Raw | ConvertFrom-Json).tools.vpk.version
    $packagesRoot = ((dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '').Trim()
    $signingDir = Join-Path $packagesRoot "vpk\$vpkVersion\vendor\signing"
    $signtool = Join-Path $signingDir 'signtool.exe'
    if (-not (Test-Path -LiteralPath $signtool)) { throw "vpk's signtool.exe was not found at $signtool." }
    if ($AzureTrustedSignFile -eq '') {
        $parameters = $SignParams
    }
    else { # vpk too prefers Azure Trusted Signing when both are given
        $dlib = Join-Path $signingDir 'Azure.CodeSigning.Dlib.dll'
        if (-not (Test-Path -LiteralPath $dlib)) { throw "Azure Trusted Signing dlib not found at $dlib." }
        $metadata = (Resolve-Path -LiteralPath $AzureTrustedSignFile).Path
        $parameters = "/d `"$PackTitle`" /fd SHA256 /tr http://timestamp.acs.microsoft.com /v /td SHA256 /dlib `"$dlib`" /dmdf `"$metadata`""
    }
    $command = "`"$signtool`" sign $parameters `"$File`""
    $process = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList "/S /C `"$command`"" -NoNewWindow -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Signing $File failed (signtool exit $($process.ExitCode))." }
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

    # Same runtime version and the same centrally pinned packages as the app, so the files both publish are identical. It
    # is published to its own folder and merged: never by timestamps, so the app's files can never be replaced.
    if (Test-Path -LiteralPath $PreviewHandlerPublishDir) { Remove-Item -LiteralPath $PreviewHandlerPublishDir -Recurse -Force }
    Invoke-Step 'Publish the Explorer preview handler (self-contained)' {
        dotnet publish $PreviewHandlerProject -c Release -r $Runtime --self-contained true "-p:RuntimeFrameworkVersion=$RuntimeVersion" `
            "-p:Version=$Version" -p:PublishReadyToRun=false -p:DebugType=none -p:SatelliteResourceLanguages=en -o $PreviewHandlerPublishDir
    }
    $added = 0
    foreach ($file in Get-ChildItem -LiteralPath $PreviewHandlerPublishDir -Recurse -File) {
        $relative = [System.IO.Path]::GetRelativePath($PreviewHandlerPublishDir, $file.FullName)
        $target = Join-Path $PublishDir $relative
        if (-not (Test-Path -LiteralPath $target)) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target
            $added++
        }
        elseif ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
            if ($PreviewHandlerKeepAppCopy -notcontains $relative) {
                throw "The preview handler and the app publish different $relative; refusing to pick one."
            }
            Write-Host "Preview handler: kept the app's $relative"
        }
    }
    Write-Host "Preview handler: added $added files beside $MainExe"

    # The running version's own release notes ship beside Folio.exe (ADR 0822): "What's new" after an update and in Settings reads
    # this copy, so it always matches the installed version (Folio.Core.Updates.ReleaseNotesFiles.BundledFileName).
    $bundledNotes = Join-Path $PublishDir 'release-notes.md'
    if ($ReleaseNotes -ne '') { Copy-Item -LiteralPath (Resolve-Path -LiteralPath $ReleaseNotes).Path -Destination $bundledNotes }

    foreach ($required in @($MainExe, 'Assets\Markdown.ico', 'Assets\Html.ico', 'Assets\Latex.ico', 'Assets\Text.ico', 'web\editor.html', 'web\explorer-preview.html', 'docs\USER_GUIDE.md', 'docs\GETTING_STARTED.md', 'Velopack.dll', 'coreclr.dll', 'PresentationFramework.dll', 'Microsoft.Web.WebView2.Core.dll', 'bin\folio.exe', $PreviewHandlerExe, 'Folio.PreviewHandler.dll', 'Folio.PreviewHandler.runtimeconfig.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $PublishDir $required))) {
            throw "The publish folder is missing $required; refusing to pack an incomplete app."
        }
    }
    if ($ReleaseNotes -ne '' -and -not (Test-Path -LiteralPath $bundledNotes)) { throw 'The release notes were not copied into the publish folder.' }
    # The bundled runtime must carry the security fix (folio-4x5.10): check the runtime packs the publish actually used, from
    # the app's deps.json (native DLLs report build numbers, not the .NET version).
    # The preview handler shares the folder's runtime files, so its packs are checked the same way.
    foreach ($exe in @($MainExe, $PreviewHandlerExe)) {
        $depsFile = Join-Path $PublishDir ([System.IO.Path]::ChangeExtension($exe, '.deps.json'))
        $packs = @((Get-Content -LiteralPath $depsFile -Raw | ConvertFrom-Json).libraries.PSObject.Properties.Name | Where-Object { $_ -like 'runtimepack.*' })
        if ($packs.Count -eq 0) { throw "No runtime packs listed in $depsFile; cannot check the bundled .NET runtime." }
        foreach ($pack in $packs) {
            $packVersion = [version](($pack -split '/')[1] -split '-')[0]
            if ($packVersion -lt $MinimumRuntime) {
                throw "$pack is older than $MinimumRuntime; the package must ship a patched .NET runtime (GHSA-p3jp-9v83-76w9)."
            }
            Write-Host "Runtime check ($exe): $pack"
        }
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

    # ---- Folio-Setup.exe: the confirm screen in front of Velopack's Setup (folio-4x5.13, ADR 0732) ----
    $velopackSetup = Join-Path $OutputDir $VelopackSetupName
    if (-not (Test-Path -LiteralPath $velopackSetup)) { throw "vpk pack did not produce $VelopackSetupName." }
    if (Test-Path -LiteralPath $VelopackSetupDir) { Remove-Item -LiteralPath $VelopackSetupDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $VelopackSetupDir | Out-Null
    $embeddedSetup = Join-Path $VelopackSetupDir $VelopackSetupName
    Move-Item -LiteralPath $velopackSetup -Destination $embeddedSetup   # not released on its own: it installs without asking

    if (Test-Path -LiteralPath $SetupPublishDir) { Remove-Item -LiteralPath $SetupPublishDir -Recurse -Force }
    Invoke-Step "Publish $BootstrapperName (NativeAOT, Velopack's Setup embedded)" {
        dotnet publish $SetupProject -c Release -r $Runtime "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:FolioPublishSetup=true `
            "-p:FolioSetupPayload=$embeddedSetup" "-p:Version=$Version" -p:DebugType=none -o $SetupPublishDir
    }
    $setupFiles = @(Get-ChildItem -LiteralPath $SetupPublishDir -Force | ForEach-Object Name)
    if ($setupFiles.Count -ne 1 -or $setupFiles[0] -ne $BootstrapperName) {
        throw "The bootstrapper publish must produce only $BootstrapperName, found: $($setupFiles -join ', ')"
    }
    $bootstrapper = Join-Path $OutputDir $BootstrapperName
    Copy-Item -LiteralPath (Join-Path $SetupPublishDir $BootstrapperName) -Destination $bootstrapper -Force
    if ($SignParams -ne '' -or $AzureTrustedSignFile -ne '') {
        Write-Host "==> Sign $BootstrapperName" -ForegroundColor Cyan
        Invoke-SignFile $bootstrapper
    }

    # The release offers Folio-Setup.exe instead of Velopack's Setup: vpk upload sends exactly the files listed in
    # assets.<channel>.json (vpk 1.2.161, GitReleaseUploadCommandRunner); releases.<channel>.json (the update feed) lists
    # only the nupkg packages and is not touched.
    $assetsFile = Join-Path $OutputDir "assets.$Channel.json"
    $assets = @(Get-Content -LiteralPath $assetsFile -Raw | ConvertFrom-Json)
    $installers = @($assets | Where-Object { $_.Type -eq 'Installer' })
    if ($installers.Count -ne 1 -or $installers[0].RelativeFileName -ne $VelopackSetupName) {
        throw "Expected exactly one Installer asset named $VelopackSetupName in $assetsFile; vpk's output format changed?"
    }
    $installers[0].RelativeFileName = $BootstrapperName
    Set-Content -LiteralPath $assetsFile -Value (ConvertTo-Json -InputObject $assets -Compress -Depth 3) -NoNewline -Encoding utf8NoBOM
    foreach ($asset in $assets) {
        if (-not (Test-Path -LiteralPath (Join-Path $OutputDir $asset.RelativeFileName))) { throw "Listed asset missing: $($asset.RelativeFileName)" }
    }
    if (Get-ChildItem -LiteralPath $OutputDir -Filter $VelopackSetupName) { throw "$VelopackSetupName must not be in the release folder." }

    # Dry run of the shipped exe: shows no window and installs nothing; extracts, verifies and deletes the embedded Setup.
    Write-Host "==> $BootstrapperName --dry-run" -ForegroundColor Cyan
    $dryOut = Join-Path $SetupPublishDir 'dry-run.out.txt'
    $dryErr = Join-Path $SetupPublishDir 'dry-run.err.txt'
    $dry = Start-Process -FilePath $bootstrapper -ArgumentList '--dry-run' -NoNewWindow -Wait -PassThru `
        -RedirectStandardOutput $dryOut -RedirectStandardError $dryErr
    $dryText = Get-Content -LiteralPath $dryOut -Raw
    Write-Host $dryText
    $dryErrors = Get-Content -LiteralPath $dryErr -Raw
    if ($dry.ExitCode -ne 0) { throw "$BootstrapperName --dry-run failed (exit $($dry.ExitCode)): $dryErrors" }
    $embeddedLength = (Get-Item -LiteralPath $embeddedSetup).Length
    foreach ($expected in @("Install Folio ${Version}?", 'Dialog: task dialog and Folio icon available.',
            "Installer: $embeddedLength bytes, SHA-256 verified", 'Temporary folder removed.')) {
        if (-not $dryText.Contains($expected)) { throw "$BootstrapperName --dry-run output lacks '$expected'." }
    }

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

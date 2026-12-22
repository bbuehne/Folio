<#
.SYNOPSIS
    Downloads the full package of the latest published Folio release, the base of the next delta package.

.DESCRIPTION
    A delta only helps a copy that has the base installed, so the base is what users have: the release GitHub marks as latest.
    `vpk download github` with the workflow's token also sees drafts and took an unpublished one (folio-9qg). Drafts are named as
    a warning, never used. Without any published release nothing is downloaded and the pack has no delta; every other failure
    throws, so a release never loses its delta unnoticed.
    Needs gh, signed in or with GH_TOKEN.

.PARAMETER Repository
    owner/name on GitHub.

.PARAMETER OutputDir
    Where the package goes (the folder Pack-Folio.ps1 -KeepPrevious packs into).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Repository,
    [Parameter(Mandatory)] [string] $OutputDir
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$json = gh release list --repo $Repository --limit 30 --json tagName,isLatest,isDraft
if ($LASTEXITCODE -ne 0) { throw "The releases of $Repository could not be listed (exit $LASTEXITCODE)." }
$releases = @($json | ConvertFrom-Json)

foreach ($draft in @($releases | Where-Object isDraft)) {
    Write-Host "::warning::$($draft.tagName) is an unpublished draft. It is not used as the base of the delta package."
}

$latest = @($releases | Where-Object isLatest)
if ($latest.Count -eq 0) {
    if (@($releases | Where-Object { -not $_.isDraft }).Count -gt 0) { throw 'No published release is marked as latest.' }
    Write-Host 'No published release yet: packing without a delta.'
    return
}

$tag = $latest[0].tagName
$json = gh release view $tag --repo $Repository --json assets
if ($LASTEXITCODE -ne 0) { throw "Release $tag could not be read (exit $LASTEXITCODE)." }
$packages = @(($json | ConvertFrom-Json).assets | Where-Object { $_.name -like '*-full.nupkg' })
if ($packages.Count -ne 1) { throw "Release $tag has $($packages.Count) full packages; expected one." }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
gh release download $tag --repo $Repository --pattern $packages[0].name --dir $OutputDir --clobber
if ($LASTEXITCODE -ne 0) { throw "$($packages[0].name) could not be downloaded (exit $LASTEXITCODE)." }

$file = Join-Path $OutputDir $packages[0].name
$digest = 'sha256:' + (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
if ($digest -ne $packages[0].digest) { throw "$($packages[0].name) does not match the checksum GitHub has for it." }
Write-Host "The delta's base is $tag ($($packages[0].name))."

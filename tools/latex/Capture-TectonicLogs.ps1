<#
.SYNOPSIS
    Regenerates the captured Tectonic output the log parser tests read (folio-7kw.3, ADR 0202).

.DESCRIPTION
    Copies each LaTeX test document (fixtures/latex and tests/Folio.Core.Tests/Latex/TestData/sources) to a temp folder, runs
    the real Tectonic on the copy with the arguments TectonicCompiler uses, and saves stdout, stderr and the .log under
    tests/Folio.Core.Tests/Latex/TestData/logs/<case>/. Temp paths in the output are replaced with <outdir> and <srcdir> so
    no machine path is committed. Originals are never written (fixtures are read-only by rule).

.PARAMETER Tectonic
    Full path of the pinned tectonic.exe (for example from a Folio data dir: <data>\local\Cache\Tectonic\bin\0.17.0\tectonic.exe).

.PARAMETER CacheDir
    TECTONIC_CACHE_DIR to use. Warm it first, or the first case's stdout lists every downloaded file.
#>
param(
    [Parameter(Mandatory)] [string] $Tectonic,
    [Parameter(Mandatory)] [string] $CacheDir
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$testData = Join-Path $repo 'tests\Folio.Core.Tests\Latex\TestData'
$cases = @(
    @{ Name = 'simple'; Source = 'fixtures\latex'; Root = 'simple.tex' },
    @{ Name = 'error'; Source = 'fixtures\latex'; Root = 'error.tex' },
    @{ Name = 'project'; Source = 'fixtures\latex\project'; Root = 'main.tex' },
    @{ Name = 'warnings'; Source = 'tests\Folio.Core.Tests\Latex\TestData\sources\warnings'; Root = 'warnings.tex' },
    @{ Name = 'missing-package'; Source = 'tests\Folio.Core.Tests\Latex\TestData\sources\missing-package'; Root = 'missing-package.tex' },
    @{ Name = 'nested-error'; Source = 'tests\Folio.Core.Tests\Latex\TestData\sources\nested-error'; Root = 'main.tex' },
    @{ Name = 'env-error'; Source = 'tests\Folio.Core.Tests\Latex\TestData\sources\env-error'; Root = 'env-error.tex' }
)

function Hide-Paths([string] $text, [string] $out, [string] $src) {
    foreach ($p in @($out, $src)) {
        $label = if ($p -eq $out) { '<outdir>' } else { '<srcdir>' }
        $text = $text.Replace($p, $label).Replace($p.Replace('\', '/'), $label)
    }
    return $text
}

$env:TECTONIC_CACHE_DIR = $CacheDir
foreach ($case in $cases) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("folio-capture-" + [guid]::NewGuid().ToString('N'))
    $src = Join-Path $work 'src'
    $out = Join-Path $work 'out'
    New-Item -ItemType Directory -Force $src, $out | Out-Null
    Copy-Item -Recurse (Join-Path $repo $case.Source '*') $src
    $root = Join-Path $src $case.Root
    Push-Location $out
    try {
        & $Tectonic --untrusted --synctex --keep-logs --color never --outdir $out $root > (Join-Path $work 'stdout.txt') 2> (Join-Path $work 'stderr.txt')
        Write-Host "$($case.Name): exit $LASTEXITCODE"
    } finally {
        Pop-Location
    }

    $dest = Join-Path $testData "logs\$($case.Name)"
    New-Item -ItemType Directory -Force $dest | Out-Null
    foreach ($name in 'stdout.txt', 'stderr.txt') {
        $text = Get-Content -Raw (Join-Path $work $name)
        if ($null -eq $text) { $text = '' }
        Set-Content -NoNewline -Encoding utf8NoBOM (Join-Path $dest $name) (Hide-Paths $text $out $src)
    }
    $log = Join-Path $out ([IO.Path]::GetFileNameWithoutExtension($case.Root) + '.log')
    if (Test-Path $log) { Copy-Item $log $dest }
    Remove-Item -Recurse -Force $work
}

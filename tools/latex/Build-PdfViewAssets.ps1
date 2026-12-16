<#
.SYNOPSIS
    Regenerates the PDFs the PDF view's tests read (folio-7kw.4, ADR 0203).

.DESCRIPTION
    Copies each source to a temp folder, compiles it with the real pinned Tectonic and the arguments TectonicCompiler uses
    (--untrusted, --synctex), and copies the PDF to src/Folio.Web/tests/e2e/assets/pdf/<name>.pdf. Sources:
      simple : fixtures/latex/simple.tex (read only, never written; fixtures are read-only by rule)
      pages  : src/Folio.Web/tests/e2e/assets/pdf/sources/pages.tex (six pages, a link, a repeated word)
      short  : src/Folio.Web/tests/e2e/assets/pdf/sources/short.tex (two pages: "pages" after an edit that removed pages)
    The App.Wpf tests copy the same PDFs into a temp build folder; nothing reads them from here at runtime.

.PARAMETER Tectonic
    Full path of the pinned tectonic.exe (for example from a Folio data dir: <data>\local\Cache\Tectonic\bin\0.17.0\tectonic.exe).

.PARAMETER CacheDir
    TECTONIC_CACHE_DIR to use (the TeX package cache; a warm one needs no network).
#>
param(
    [Parameter(Mandatory)] [string] $Tectonic,
    [Parameter(Mandatory)] [string] $CacheDir
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$assets = Join-Path $repo 'src\Folio.Web\tests\e2e\assets\pdf'
$cases = @(
    @{ Name = 'simple'; Source = Join-Path $repo 'fixtures\latex\simple.tex' },
    @{ Name = 'pages'; Source = Join-Path $assets 'sources\pages.tex' },
    @{ Name = 'short'; Source = Join-Path $assets 'sources\short.tex' }
)

$env:TECTONIC_CACHE_DIR = $CacheDir
foreach ($case in $cases) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("folio-pdfview-" + [Guid]::NewGuid().ToString('N'))
    $out = Join-Path $work 'out'
    New-Item -ItemType Directory -Force $out | Out-Null
    try {
        $source = Join-Path $work (Split-Path $case.Source -Leaf)
        Copy-Item $case.Source $source
        & $Tectonic --untrusted --synctex --color never --outdir $out $source
        if ($LASTEXITCODE -ne 0) { throw "Tectonic failed on $($case.Name) (exit $LASTEXITCODE)" }
        $pdf = Join-Path $out ([IO.Path]::ChangeExtension((Split-Path $source -Leaf), '.pdf'))
        Copy-Item $pdf (Join-Path $assets "$($case.Name).pdf") -Force
        Write-Host "$($case.Name).pdf: $((Get-Item $pdf).Length) bytes"
    }
    finally {
        Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
    }
}

param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'CodServerFilter.exe')
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$assets = Join-Path $PSScriptRoot 'Assets'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $assets 'CodServerFilter.ico'
$catalog = Join-Path $assets 'Catalog.json.gz'
$map = Join-Path $assets 'Regions.json.gz'
$sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$compilerArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/langversion:5', '/optimize+', '/codepage:65001'
    '/r:Microsoft.CSharp.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll'
    "/win32manifest:$manifest", "/win32icon:$icon", "/resource:$catalog,Catalog.json.gz", "/resource:$map,Regions.json.gz"
    "/out:$OutputPath"
)

& $compiler @compilerArgs @sources
if ($LASTEXITCODE -ne 0) { throw 'CodServerFilter build failed.' }
Get-Item -LiteralPath $OutputPath

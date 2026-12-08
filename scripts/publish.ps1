<#
.SYNOPSIS
    Publica Task Manager Pro como un único ejecutable portátil autocontenido (win-x64)
    en releases\TaskManagerPro.exe y muestra su tamaño y su hash SHA-256.
.DESCRIPTION
    - Autocontenido: no requiere tener .NET instalado.
    - Un solo archivo (PublishSingleFile) con las bibliotecas nativas incluidas.
    - Sin recorte (PublishTrimmed=false): WPF no es compatible con el recorte.
    - Sin símbolos de depuración (DebugType=None).
    - No usa empaquetadores ni ofuscadores de terceros.
.EXAMPLE
    .\scripts\publish.ps1
#>
param(
    [switch]$NoCompression
)

. (Join-Path $PSScriptRoot 'common.ps1')
Set-Location $script:Root

$publishDir = Join-Path $script:Root 'artifacts\publish'
$releaseDir = Join-Path $script:Root 'releases'
$exeName = 'TaskManagerPro.exe'

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$compression = if ($NoCompression) { 'false' } else { 'true' }

Invoke-Dotnet publish src\TaskManagerPro\TaskManagerPro.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -o $publishDir `
    "-p:PublishSingleFile=true" `
    "-p:IncludeNativeLibrariesForSelfExtract=true" `
    "-p:EnableCompressionInSingleFile=$compression" `
    "-p:PublishTrimmed=false" `
    "-p:PublishReadyToRun=false" `
    "-p:DebugType=None" `
    "-p:DebugSymbols=false" `
    "-p:SatelliteResourceLanguages=es"

$built = Join-Path $publishDir $exeName
if (-not (Test-Path $built)) { throw "No se generó $exeName." }

$others = Get-ChildItem $publishDir -File | Where-Object { $_.Name -ne $exeName }
if ($others) {
    Write-Warning ("La publicación generó archivos adicionales: " + ($others.Name -join ', '))
}

$target = Join-Path $releaseDir $exeName
Copy-Item $built $target -Force

$file = Get-Item $target
$hash = (Get-FileHash $target -Algorithm SHA256).Hash
$ver = $file.VersionInfo

Write-Host ''
Write-Host 'Publicación completada' -ForegroundColor Green
Write-Host "  Archivo:      $($file.FullName)"
Write-Host ("  Tamaño:       {0:N1} MB ({1:N0} bytes)" -f ($file.Length / 1MB), $file.Length)
Write-Host "  SHA-256:      $hash"
Write-Host "  Producto:     $($ver.ProductName) $($ver.ProductVersion)"
Write-Host "  Descripción:  $($ver.FileDescription)"
Write-Host "  Versión arch: $($ver.FileVersion)"

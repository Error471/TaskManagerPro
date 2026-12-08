<#
.SYNOPSIS
    Elimina los resultados de compilación del proyecto (bin, obj, artifacts, TestResults).
.DESCRIPTION
    Solo actúa dentro de la carpeta del proyecto. No toca TaskManagerPro-Icons, el código fuente,
    la carpeta .dotnet ni el ejecutable publicado en releases (use -Releases para borrarlo).
#>
param(
    [switch]$Releases
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$targets = @()
$targets += Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'tests') -Directory -Recurse -Force |
    Where-Object { $_.Name -in 'bin', 'obj' }
foreach ($name in 'artifacts', 'TestResults') {
    $p = Join-Path $root $name
    if (Test-Path $p) { $targets += Get-Item $p }
}
if ($Releases) {
    $targets += Get-ChildItem (Join-Path $root 'releases') -File -Filter '*.exe' -ErrorAction SilentlyContinue
}

foreach ($t in $targets) {
    $full = $t.FullName
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($full -like '*TaskManagerPro-Icons*') { continue }
    Write-Host "Eliminando $full"
    Remove-Item $full -Recurse -Force
}

Write-Host 'Limpieza completada.' -ForegroundColor Green

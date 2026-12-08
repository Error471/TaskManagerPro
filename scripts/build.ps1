<#
.SYNOPSIS
    Compila la solución y, opcionalmente, ejecuta las pruebas.
.EXAMPLE
    .\scripts\build.ps1
    .\scripts\build.ps1 -Configuration Release -Test
#>
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Test
)

. (Join-Path $PSScriptRoot 'common.ps1')
Set-Location $script:Root

Invoke-Dotnet restore TaskManagerPro.sln
Invoke-Dotnet build TaskManagerPro.sln -c $Configuration --no-restore

if ($Test) {
    # Las pruebas de integración que requieren administrador se omiten (no se dan por superadas)
    # si la consola no está elevada.
    Invoke-Dotnet test --project tests\TaskManagerPro.Tests\TaskManagerPro.Tests.csproj -c $Configuration --no-build
}

Write-Host "Compilación correcta ($Configuration)." -ForegroundColor Green

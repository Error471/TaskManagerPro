# Utilidades compartidas por los scripts de compilación de Task Manager Pro.
# Se usa el SDK portátil de .\.dotnet si existe; si no, el "dotnet" del PATH.

$ErrorActionPreference = 'Stop'
$script:Root = Split-Path -Parent $PSScriptRoot

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'

function Get-Dotnet {
    $local = Join-Path $script:Root '.dotnet\dotnet.exe'
    if (Test-Path $local) {
        $env:DOTNET_ROOT = Split-Path -Parent $local
        return $local
    }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) {
        throw 'No se encuentra el SDK de .NET 10. Instálelo o colóquelo en la carpeta .dotnet del proyecto.'
    }
    return $cmd.Source
}

function Invoke-Dotnet {
    # Función simple (no avanzada) para que argumentos como -o o -c no se interpreten
    # como parámetros comunes de PowerShell.
    $Arguments = [string[]]$args
    $dotnet = Get-Dotnet
    Write-Host "> dotnet $($Arguments -join ' ')" -ForegroundColor DarkGray
    & $dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet terminó con el código $LASTEXITCODE." }
}

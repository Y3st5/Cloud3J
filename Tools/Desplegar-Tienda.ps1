[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('development', 'production')]
    [string] $Entorno,

    [switch] $Confirmar
)

$ErrorActionPreference = 'Stop'
$solucion = Join-Path $PSScriptRoot '../Tienda/Tienda.sln'
$ugs = Get-Command ugs -ErrorAction Stop

dotnet test (Join-Path $PSScriptRoot '../Tienda/TestProject/TestProject.csproj') --configuration Release
if ($LASTEXITCODE -ne 0) {
    throw 'Las pruebas fallaron. No se inició el despliegue.'
}

$argumentos = @('deploy', $solucion, '--environment-name', $Entorno)
if (-not $Confirmar) {
    $argumentos += '--dry-run'
}
& $ugs @argumentos
if ($LASTEXITCODE -ne 0) {
    throw "La CLI no pudo completar la operación en $Entorno."
}

& $ugs cloud-code modules list --environment-name $Entorno
if ($LASTEXITCODE -ne 0) {
    throw "No se pudo consultar el módulo en $Entorno."
}


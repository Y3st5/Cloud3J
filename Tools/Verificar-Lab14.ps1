[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('development','production')]
    [string] $Ambiente,
    [string] $VersionEsperada,
    [switch] $Economia
)

$ErrorActionPreference = 'Stop'
if ($Economia -and $Ambiente -ne 'development') { throw 'La sesión económica requiere development.' }
if ($Ambiente -eq 'production' -and !$env:UGS_PLAYER_TOKEN) {
    throw 'Define UGS_PLAYER_TOKEN para verificar producción con un jugador existente.'
}
$proyecto = [guid]$env:UGS_PROJECT_ID
$salida = & ugs env list -p $proyecto --json
if ($LASTEXITCODE -ne 0) { throw 'No se pudo consultar el ambiente.' }
$entorno = ($salida -join "`n" | ConvertFrom-Json) | Where-Object name -EQ $Ambiente
if (!$entorno.id) { throw "No se encontró $Ambiente." }

$token = $env:UGS_PLAYER_TOKEN
if ($Ambiente -eq 'development') {
    try {
        $sesion = Invoke-RestMethod -Method Post -TimeoutSec 20 -ContentType 'application/json' -Body '{}' `
            -Uri 'https://player-auth.services.api.unity.com/v1/authentication/anonymous' `
            -Headers @{ProjectId = $proyecto.ToString(); UnityEnvironment = $Ambiente}
        $token = $sesion.idToken
    }
    catch { throw "Unity Authentication no pudo iniciar el perfil de prueba (HTTP $([int]$_.Exception.Response.StatusCode))." }
}
if (!$token) { throw 'Unity Authentication no entregó un token.' }

function Llamar([string]$Funcion, [hashtable]$Parametros) {
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    try {
        $respuesta = Invoke-RestMethod -Method Post -TimeoutSec 15 -ContentType 'application/json' `
            -Headers @{Authorization = "Bearer $token"} -Body (@{params = $Parametros} | ConvertTo-Json -Depth 8 -Compress) `
            -Uri "https://cloud-code.services.api.unity.com/v1/projects/$proyecto/modules/Tienda/$Funcion"
    }
        catch {
        if ($_.Exception.Response) { throw "$Funcion respondió HTTP $([int]$_.Exception.Response.StatusCode)." }
        throw "$Funcion no recibió respuesta HTTP ($($_.Exception.GetType().Name))."
    }
    Write-Host ("{0} | HTTP 200 | cliente {1:N0} ms" -f $Funcion, $reloj.Elapsed.TotalMilliseconds)
    return $respuesta.output
}

$relojVersion = [Diagnostics.Stopwatch]::StartNew()
do {
    $hora = $null
    try { $hora = Llamar 'HoraDelServidor' @{} }
    catch { Write-Host $_.Exception.Message }
    if ($hora -and $hora.entorno -ne $entorno.id) { throw 'Cloud Code respondió desde otro ambiente.' }
    if ($hora -and (!$VersionEsperada -or $hora.version -eq $VersionEsperada)) { break }
    if (!$VersionEsperada -or $relojVersion.Elapsed.TotalSeconds -ge 75) { throw 'La versión esperada no respondió.' }
    Start-Sleep -Seconds 5
} while ($true)
$version = if ($hora.version) { $hora.version } else { 'sin marcador S14' }
Write-Host "Entorno confirmado: $Ambiente | versión: $version"

if (!$Economia) { return }

$idCompra = [guid]::NewGuid().ToString('D')
$compra = Llamar 'ComprarHeroe' @{idCompra = 'COMPRA_GUERRERO'; idOperacion = $idCompra}
if (!$compra.Aceptada -or $compra.Repetida) { throw "La compra inicial no fue aceptada. Mensaje: $($compra.Mensaje)" }
$reintento = Llamar 'ComprarHeroe' @{idCompra = 'COMPRA_GUERRERO'; idOperacion = $idCompra}
if (!$reintento.Repetida -or $reintento.SaldoResultante -ne $compra.SaldoResultante) { throw 'El recibo no coincide.' }
Write-Host "Compra verificada | precio=$($compra.Precio) | reintento conserva el saldo"
$busqueda = Llamar 'BuscarRival' @{}
Write-Host "Búsqueda | consultas=$($busqueda.Consultas) | registros=$($busqueda.LecturasConsumidas) | defensa pública sin configurar en este perfil"
for ($i=1; $i -le 3; $i++) {
    $argumentos = @{equipo = @('HEROE_GUERRERO'); idRival = 'bandidos'; idOperacion = [guid]::NewGuid().ToString('D')}
    $combate = Llamar 'ResolverCombate' $argumentos
    if (!$combate.Exito -or $combate.Repetida) { throw "Falló el combate $i." }
    Write-Host "Combate $i | turnos=$($combate.Turnos) | puesto=$($combate.PuestoEnRanking)"
}
$repetido = Llamar 'ResolverCombate' $argumentos
if (!$repetido.Repetida -or $repetido.Semilla -ne $combate.Semilla -or $repetido.SaldoResultante -ne $combate.SaldoResultante) {
    throw 'El reintento del combate no conservó el recibo y el saldo.'
}
Write-Host 'Reintento de combate verificado.'
$temporada = Llamar 'VistaTemporada' @{}
Write-Host "Vista de temporada | puesto=$($temporada.Puesto)"



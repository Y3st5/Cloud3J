[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('development','production')]
    [string] $Ambiente,
    [switch] $Simular,
    [switch] $Confirmar,
    [switch] $VerificarEconomia,
    [string] $Revertir,
    [string] $DirectorioRespaldos = (Join-Path $PSScriptRoot '../respaldos')
)

$ErrorActionPreference = 'Stop'
if ($Ambiente -eq 'production' -and !$Simular -and !$Confirmar) {
    throw 'Producción requiere -Confirmar.'
}
if ($VerificarEconomia -and ($Simular -or $Ambiente -ne 'development' -or $Revertir)) {
    throw 'La verificación económica solo se ejecuta después de publicar en development.'
}
if ($Revertir -and $Simular) { throw 'Ejecuta la reversión por separado.' }

$proyecto = [guid]::Empty
if (![guid]::TryParse($env:UGS_PROJECT_ID, [ref]$proyecto) -or $proyecto -eq [guid]::Empty) {
    throw 'Define UGS_PROJECT_ID para el proyecto que deseas operar.'
}
$destino = @('-e', $Ambiente, '-p', $proyecto.ToString())
$raiz = Split-Path $PSScriptRoot
$solucion = Join-Path $raiz 'Tienda/Tienda.sln'
$recursos = @(
    'plantillas/S05-configuracion-base.rc', 'plantillas/S06-catalogo-economia.rc',
    'S08-rivales-npc.rc', 'S10-progresion.rc', 'S11-temporada.rc', 'S12-campana-evento.rc',
    'trofeos_dvsc.lb', 'S11-politica-ranking.ac'
) | ForEach-Object { Join-Path $raiz $_ }

function Fase($Nombre, [scriptblock]$Ejecutar) {
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    Write-Host "Inicio $Nombre"
    try { & $Ejecutar }
    finally { Write-Host ("Tiempo {0} {1:N2} s" -f $Nombre, $reloj.Elapsed.TotalSeconds) }
}

function Invoke-UgsJson([string[]]$Argumentos) {
    $salida = & ugs @Argumentos @destino --json 2>&1
    $codigo = $LASTEXITCODE
    $texto = $salida -join "`n"
    $json = $texto | ConvertFrom-Json -ErrorAction SilentlyContinue
    if ($codigo -ne 0 -or @($json | Where-Object Type -EQ 'Error').Count -gt 0) {
        if (($salida -join ' ') -match '403|Forbidden|Not authorized') {
            throw 'UGS devolvió HTTP 403. Revisa los permisos de la cuenta de servicio para esta fase.'
        }
        throw "Falló UGS en $Ambiente (código $codigo). Ejecuta la consulta puntual para ver el diagnóstico."
    }
    return $json
}

function Publicar([string[]]$Rutas) {
    $argsDeploy = @('deploy') + $Rutas
    if ($Simular) { $argsDeploy += '--dry-run' }
    $respuesta = Invoke-UgsJson $argsDeploy
    $filas = @($respuesta.Result | Where-Object { $_ })
    $estados = if ($Simular) { @('Loaded','Zipped Successfully','Created','Updated','Unchanged','Skipped','Deployed') } else { @('Created','Updated','Unchanged','Deployed','Deployed Successfully','Up to Date') }
    foreach ($fila in $filas) {
        Write-Host "$($fila.Name) | $($fila.Status)"
    }
    if ($filas.Count -eq 0 -or @($filas | Where-Object {
        $_.Severity -in @('Error','Fatal') -or $_.Status -notin $estados
    }).Count -gt 0) {
        throw 'El resultado del despliegue no confirma el estado esperado de los recursos.'
    }
}

if ($Revertir) {
    $archivo = Get-Item -LiteralPath $Revertir
    $proyectoCorto = $proyecto.ToString('N').Substring(0,8)
    if ($archivo.Name -notlike "$Ambiente-$proyectoCorto-*.ccmzip") {
        throw 'Selecciona un respaldo generado para ese proyecto y ambiente.'
    }
    Fase Reversion {
        $null = Invoke-UgsJson @('cloud-code','modules','import',$archivo.DirectoryName,$archivo.Name)
        Write-Host 'Importación aceptada. Verifica una llamada al módulo cuando termine la propagación.'
    }
    return
}

foreach ($ruta in @($solucion) + $recursos) {
    if (!(Test-Path -LiteralPath $ruta -PathType Leaf)) { throw "Falta $(Split-Path $ruta -Leaf)." }
}
Write-Host "Lab 14 | ambiente=$Ambiente | simulacion=$([bool]$Simular)"
Fase Pruebas {
    & dotnet test (Join-Path $raiz 'Tienda/TestProject/TestProject.csproj') -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron. Se detuvo el flujo antes del despliegue.' }
}
if (!$Simular) {
    Fase Respaldo {
        $carpeta = (New-Item -ItemType Directory -Force -Path $DirectorioRespaldos).FullName
        $proyectoCorto = $proyecto.ToString('N').Substring(0,8)
        $nombre = "$Ambiente-$proyectoCorto-$([datetime]::UtcNow.ToString('yyyyMMddTHHmmssfff')).ccmzip"
        $null = Invoke-UgsJson @('cloud-code','modules','export',$carpeta,$nombre)
        if (!(Test-Path -LiteralPath (Join-Path $carpeta $nombre))) { throw 'No se generó el respaldo.' }
        Write-Host 'Respaldo del módulo guardado.'
    }
}
Fase Configuracion {
    if (!$Simular) {
        $null = Invoke-UgsJson (@('deploy') + $recursos + @('--dry-run'))
    }
    Publicar $recursos
}
Fase Modulo {
    & dotnet build $solucion -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación del módulo.' }
    Publicar @($solucion)
}
if (!$Simular) {
    Fase Verificacion {
        & (Join-Path $PSScriptRoot 'Verificar-Lab14.ps1') -Ambiente $Ambiente -VersionEsperada 'cloud2026-s14-v1' -Economia:$VerificarEconomia
    }
}


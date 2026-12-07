# Laboratorio 14 Consumo y costos

Consulta de tarifas: 6 de diciembre de 2026. Moneda USD. Fuente: https://unity.com/products/gaming-services/pricing

## Alcance y medición

Sesión modelada: cargar economía y progresión en Protected, buscar rival (una franja con defensa publicada previamente), resolver tres combates NPC y consultar la temporada. El perfil nuevo compra el Guerrero una vez. Se excluyen del escenario la publicación de defensa, autenticación, recargas de UI después de cada acción y los reintentos. Para compararlo con una factura hay que contrastar Service Usage con mediciones controladas y confirmar cómo Unity contabiliza lotes y consultas.

La ejecución REST del módulo anterior en development confirmó HoraDelServidor y alcanzó ComprarHeroe. La oferta del Guerrero no estaba disponible para ese perfil. El circuito, los logs del módulo nuevo y el tiempo de cómputo real quedaron pendientes. Los conteos siguientes proceden de las rutas del código local.

| Momento | Cloud Save lecturas API | Remote Config peticiones | Protected lotes | Ranking publicación | Cloud Code invocaciones |
|---|---:|---:|---:|---:|---:|
| Inicio (economía y progresión) | 2 | 0 | 0 | 0 | 0 |
| Compra inicial | 1 | 2 | 1 | 0 | 1 |
| Búsqueda con defensa, primera franja | 2 | 0 | 0 | 0 | 1 |
| Combate NPC, por combate | 1 | 1 | 1 | 1 | 1 |
| Temporada | 0 | 1 | 0 | 0 | 1 |
| Reintento de compra o combate con recibo | 1 | 0 | 0 | 0 | 1 |
| Sesión recurrente | 7 | 4 | 3 | 3 | 5 |
| Sesión nueva con compra | 8 | 6 | 4 | 3 | 6 |

El primer lote de compra establece el saldo y el inventario del perfil nuevo. El lote de compra contiene tres claves y el lote de combate seis. Una búsqueda puede consultar hasta cinco franjas y una pelea PvP agrega una lectura de defensa pública. VistaTemporada consulta el puntaje propio y las versiones de Leaderboards. Los contadores de Tienda registran intentos de llamadas a los servicios; las claves y resultados de consulta son volúmenes separados.

## Proyección mensual

Escenario de 300 000 sesiones, 10 % de sesiones nuevas, y 0,5 segundos de cómputo hipotéticos por invocación. Para estimar Cloud Save se supone una unidad por petición de lectura o lote de escritura. La tarifa pública no detalla la equivalencia de lote y clave. Las cifras en USD son condicionales a esa hipótesis de facturación.

| Rubro | Proyección | Cuota gratuita mensual | Precio excedente | USD estimados |
|---|---:|---:|---:|---:|
| Cloud Code invocaciones | 1 530 000 | 1 000 000 | 1,50 por millón | 0,80 |
| Cloud Code cómputo | 765 000 s | 72 000 s | 0,00002 por s | 13,86 |
| Cloud Save lecturas | 2 130 000 | 1 000 000 | 0,009 por 10 000 | 1,02 |
| Cloud Save escrituras por lote | 930 000 | 1 000 000 | 0,025 por 10 000 | 0,00 |
| Remote Config | 1 260 000 peticiones | Gratuito | — | 0,00 |
| Leaderboards | 900 000 publicaciones | Gratuito por tiempo limitado | — | 0,00 |

Total sin redondear por fila: USD 15,67. Si cada clave escrita fuese una unidad, serían 5 490 000 escrituras y aproximadamente USD 11,23 adicionales. El cálculo excluye el almacenamiento y el egreso, para los que Unity publica cuotas separadas. A los reintentos debe sumarse una invocación y una petición Cloud Save por recibo encontrado.

## Dos optimizaciones para comparar

1. Consolidar el arranque en una misma petición Protected para saldos, inventario, perfil y progreso. Ahorro esperado: 300 000 peticiones y una lectura duplicada de inventario por sesión; hasta USD 0,27 en el modelo por petición. Comparar capturas de la secuencia de llamadas y latencias con el mismo perfil.
2. Reutilizar en la primera compra el catálogo que ya se solicita junto a la campaña para calcular el saldo inicial. Ahorro esperado: 30 000 peticiones Remote Config, 2,38 % del escenario mensual. La configuración se seguiría consultando por operación. Comparar duracionMs y lecturasRemoteConfig con perfiles nuevos y recurrentes equivalentes.

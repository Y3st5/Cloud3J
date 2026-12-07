using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models;
using Unity.Services.CloudSave.Models.Data.Player;
using Unity.Services.RemoteConfig;
using Unity.Services.CloudCode;
using Unity.Services.Core;

namespace Cloud2026.Services
{
    // --- CLASES DEL CATÁLOGO (JSON de Remote Config) ---
    [Serializable] public class MonedaCatalogo { public string id; public int inicial; }
    [Serializable] public class CatalogoEconomia { public MonedaCatalogo[] monedas; }

    // --- CLASES DE CLOUD SAVE ---
    [Serializable] public class MonedaSaldo { public string id; public int cantidad; }
    [Serializable] public class SaldosJugador { public int version = 1; public List<MonedaSaldo> monedas = new List<MonedaSaldo>(); }
    [Serializable] public class InventarioJugador { public int version = 1; public List<string> objetos = new List<string>(); public List<string> heroes = new List<string>(); }
    [Serializable] public class CompraCatalogo { public string id; public string cuestaMoneda; public int cuestaCantidad; public string entregaItem; public int entregaCantidad = 1; }
    [Serializable] public class CatalogoEconomiaParaCompra { public List<CompraCatalogo> compras; }
    public class UGSEconomiaService : MonoBehaviour
    {
        public SaldosJugador Saldos { get; private set; }
        public InventarioJugador Inventario { get; private set; }
        public Dictionary<string, string> Cerrojos { get; private set; } = new Dictionary<string, string>();
        [Tooltip("Cuando está activo, precios y transacciones se deciden en Cloud Code y se leen desde Protected.")]
        public bool UsarServidor = true;
        private string _operacionPendienteId;
        private string _ultimaOperacionCompraId;
        private string _ultimaCompraId;
        private bool _ultimaCompraAceptada;

        public static async Task VerificarConflictoS06Async()
        {
            try
            {
                var datos = CloudSaveService.Instance.Data.Player;
                var llaves = new HashSet<string> { "saldos", "inventario" };
                var antes = await datos.LoadAsync(llaves);
                var saldos = antes["saldos"].Value.GetAs<SaldosJugador>();
                var inventario = antes["inventario"].Value.GetAs<InventarioJugador>();
                var marca = JsonUtility.FromJson<SaldosJugador>(JsonUtility.ToJson(saldos));
                marca.version++;
                var nuevo = await datos.SaveAsync(new Dictionary<string, SaveItem>
                {
                    ["saldos"] = new SaveItem(marca, antes["saldos"].WriteLock)
                });
                try
                {
                    await datos.SaveAsync(new Dictionary<string, SaveItem>
                    {
                        ["saldos"] = new SaveItem(saldos, antes["saldos"].WriteLock),
                        ["inventario"] = new SaveItem(inventario, antes["inventario"].WriteLock)
                    });
                    Debug.LogError("[S06] El lote con el write lock caducado fue aceptado.");
                }
                catch (CloudSaveConflictException)
                {
                    var despues = await datos.LoadAsync(llaves);
                    var intacto = despues["inventario"].WriteLock == antes["inventario"].WriteLock
                        && despues["saldos"].WriteLock == nuevo["saldos"];
                    if (intacto)
                        Debug.Log("[S06] CONFLICTO confirmado: lote rechazado. Los write locks vigentes de saldos e inventario se conservaron.");
                    else
                        Debug.LogError("[S06] El lote fue rechazado, pero cambiaron los write locks vigentes.");
                }
                finally
                {
                    var vigente = await datos.LoadAsync(new HashSet<string> { "saldos" });
                    if (vigente["saldos"].WriteLock == nuevo["saldos"])
                        await datos.SaveAsync(new Dictionary<string, SaveItem>
                        {
                            ["saldos"] = new SaveItem(saldos, nuevo["saldos"])
                        });
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        public async Task CargarEconomia()
        {
            if (UsarServidor)
            {
                await RefrescarAsync();
                return;
            }

            // 1. Leer el catálogo que ya se descargó en el paso anterior
            var config = RemoteConfigService.Instance.appConfig;
            CatalogoEconomia catalogo = null;
            if (config.HasKey("catalogo_economia"))
            {
                catalogo = JsonUtility.FromJson<CatalogoEconomia>(config.GetJson("catalogo_economia", "{}"));
            }

            // 2. Pedir saldos e inventario a la nube (Paso 5 y 6)
            var llaves = new HashSet<string> { "saldos", "inventario" };
            var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(llaves);

            // Guardar los write locks para la compra segura del Paso 7
            Cerrojos.Clear();
            foreach (var par in datos)
            {
                Cerrojos[par.Key] = par.Value.WriteLock;
            }

            // 3. Procesar Saldos
            if (datos.TryGetValue("saldos", out var itemSaldos))
            {
                Saldos = itemSaldos.Value.GetAs<SaldosJugador>();
                Debug.Log($"[Economia] Saldos cargados desde la nube.");
            }
            else
            {
                // Jugador nuevo: crear saldo inicial desde el catálogo
                Saldos = new SaldosJugador();
                if (catalogo != null && catalogo.monedas != null)
                {
                    foreach (var m in catalogo.monedas)
                    {
                        Saldos.monedas.Add(new MonedaSaldo { id = m.id, cantidad = m.inicial });
                    }
                }

                // Guardar el nuevo saldo en la nube
                var cerrojosIniciales = await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object> { { "saldos", Saldos } });
                Cerrojos["saldos"] = cerrojosIniciales["saldos"];
                Debug.Log("[Economia] Jugador nuevo: saldo inicial creado desde el catálogo y guardado en la nube.");
            }

            // 4. Procesar Inventario
            if (datos.TryGetValue("inventario", out var itemInv))
            {
                Inventario = itemInv.Value.GetAs<InventarioJugador>();
                Debug.Log($"[Economia] Inventario cargado. Objetos: {Inventario.objetos.Count}, Héroes: {Inventario.heroes.Count}");
            }
            else
            {
                Inventario = new InventarioJugador();
                Debug.Log("[Economia] Inventario al iniciar sesión: VACÍO (0 ítems, no es un error).");
            }
        }
        public async Task<bool> RealizarCompra(string idCompra)
        {
            if (UsarServidor)
            {
                var resultadoServidor = await ComprarEnServidorAsync(idCompra);
                return resultadoServidor != null && resultadoServidor.Aceptada;
            }

            // 1. Leer el catálogo de Remote Config para buscar la regla de la compra
            var config = RemoteConfigService.Instance.appConfig;
            if (!config.HasKey("catalogo_economia")) return false;

            // Parseo rápido para encontrar la compra
            var catalogo = JsonUtility.FromJson<CatalogoEconomiaParaCompra>(config.GetJson("catalogo_economia", "{}"));
            CompraCatalogo compra = null;
            if (catalogo != null && catalogo.compras != null)
            {
                foreach (var c in catalogo.compras)
                {
                    if (c.id == idCompra) { compra = c; break; }
                }
            }
            if (compra == null) return false;

            // 2. Buscar el saldo actual de la moneda requerida
            if (compra.cuestaCantidad <= 0 || compra.entregaCantidad <= 0 || string.IsNullOrWhiteSpace(compra.entregaItem)) return false;
            var saldosNuevos = JsonUtility.FromJson<SaldosJugador>(JsonUtility.ToJson(Saldos));
            var inventarioNuevo = JsonUtility.FromJson<InventarioJugador>(JsonUtility.ToJson(Inventario));
            var monedaSaldo = saldosNuevos.monedas.Find(m => m.id == compra.cuestaMoneda);
            int saldoActual = monedaSaldo != null ? monedaSaldo.cantidad : 0;

            // Validación de fondos insuficientes (Paso 7 y 8)
            if (saldoActual < compra.cuestaCantidad)
            {
                Debug.LogWarning($"[Economia] COMPRA RECHAZADA: Te faltan {compra.cuestaCantidad - saldoActual} de {compra.cuestaMoneda} para {compra.id} (tienes {saldoActual}, cuesta {compra.cuestaCantidad}).");
                return false;
            }

            // 3. Aplicar el cobro y entregar el ítem sobre copias locales
            monedaSaldo.cantidad -= compra.cuestaCantidad;

            var destino = compra.entregaItem.StartsWith("HEROE_", StringComparison.Ordinal)
                ? inventarioNuevo.heroes : inventarioNuevo.objetos;
            for (int i = 0; i < compra.entregaCantidad; i++)
                destino.Add(compra.entregaItem);

            // 4. Guardar en Cloud Save usando UNA SOLA llamada con ambos cerrojos (Write Locks) (Paso 7)
            var datosGuardar = new Dictionary<string, SaveItem>
            {
                { "saldos", new SaveItem(saldosNuevos, Cerrojos.ContainsKey("saldos") ? Cerrojos["saldos"] : null) },
                { "inventario", new SaveItem(inventarioNuevo, Cerrojos.ContainsKey("inventario") ? Cerrojos["inventario"] : null) }
            };

            try
            {
                var cerrojosNuevos = await CloudSaveService.Instance.Data.Player.SaveAsync(datosGuardar);
                Saldos = saldosNuevos;
                Inventario = inventarioNuevo;
                Debug.Log($"[Economia] ¡COMPRA EXITOSA! Compraste {compra.entregaItem} por {compra.cuestaCantidad} de {compra.cuestaMoneda}.");

                foreach (var par in cerrojosNuevos) Cerrojos[par.Key] = par.Value;

                return true;
            }
            catch (CloudSaveConflictException)
            {
                Debug.LogWarning("[Economia] CONFLICTO: Otro dispositivo modificó los datos. La compra fue rechazada.");
                await CargarEconomia(); // Recargar el estado real de la nube
                return false;
            }
        }

        public async Task<HoraServidorCliente> ConsultarHoraServidorAsync()
        {
            try
            {
                var resultado = await CloudCodeService.Instance.CallModuleEndpointAsync<HoraServidorCliente>(
                    "Tienda", "HoraDelServidor", null);
                Debug.Log($"[Cloud Code] Hora UTC={resultado.horaUtc}, entorno={resultado.entorno}, jugador={resultado.playerId}");
                return resultado;
            }
            catch (CloudCodeException ex)
            {
                Debug.LogError($"[Cloud Code] No se pudo consultar el servidor ({ex.Reason}): {ex.Message}");
                return null;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[Cloud Code] Error de solicitud ({ex.ErrorCode}): {ex.Message}");
                return null;
            }
        }

        public async Task<ResultadoCompraCliente> ComprarEnServidorAsync(string idCompra)
        {
            if (string.IsNullOrWhiteSpace(_operacionPendienteId))
                _operacionPendienteId = Guid.NewGuid().ToString("D");

            var argumentos = new Dictionary<string, object>
            {
                { "idCompra", idCompra },
                { "idOperacion", _operacionPendienteId }
            };

            try
            {
                var resultado = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompraCliente>(
                    "Tienda", "ComprarHeroe", argumentos);
                if (resultado == null) return null;
                Telemetria.Compra(resultado);
                Debug.Log($"[Economia] Resultado autoritativo: {resultado.Mensaje}, saldo={resultado.SaldoResultante}, repetida={resultado.Repetida}");
                _ultimaOperacionCompraId = _operacionPendienteId;
                _ultimaCompraId = idCompra;
                _ultimaCompraAceptada = resultado.Aceptada;
                _operacionPendienteId = null;
                await RefrescarAsync();
                return resultado;
            }
            catch (CloudCodeException ex)
            {
                Debug.LogError($"[Economia] Cloud Code no completó la compra ({ex.Reason}): {ex.Message}");
                return null; // Conserva el GUID para un reintento seguro.
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[Economia] Falló la solicitud de compra ({ex.ErrorCode}): {ex.Message}");
                return null; // Conserva el GUID para un reintento seguro.
            }
        }

        /// <summary>Intento de laboratorio: demuestra que precio, saldo y jugador falsos no son parámetros de autoridad.</summary>
        public async Task<ResultadoCompraCliente> IntentarCompraManipuladaAsync(string idCompra)
        {
            var argumentos = new Dictionary<string, object>
            {
                { "idCompra", idCompra },
                { "idOperacion", Guid.NewGuid().ToString("D") },
                { "precio", 0 },
                { "saldo", 999999 },
                { "playerId", "jugador_ajeno_falso" }
            };
            try
            {
                var result = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompraCliente>(
                    "Tienda", "ComprarHeroe", argumentos);
                Debug.Log($"[Trampa S07] Precio/saldo/playerId extras ignorados por el endpoint. {result.Mensaje}; saldo devuelto={result.SaldoResultante}.");
                await RefrescarAsync();
                return result;
            }
            catch (CloudCodeException ex)
            {
                Debug.LogError($"[Trampa S07] Respuesta de Cloud Code ({ex.Reason}): {ex.Message}");
                return null;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[Trampa S07] Error de solicitud ({ex.ErrorCode}): {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Reenvía la última compra aceptada con su idOperacion original para evidenciar que el servidor no vuelve a cobrarla.
        /// </summary>
        public async Task<bool> ProbarIdempotenciaAsync()
        {
            if (string.IsNullOrWhiteSpace(_ultimaOperacionCompraId) ||
                string.IsNullOrWhiteSpace(_ultimaCompraId) || !_ultimaCompraAceptada)
            {
                Debug.LogWarning("[Idempotencia S07] Primero realiza una compra aceptada en esta sesión; no se envió ninguna compra de prueba.");
                return false;
            }

            await RefrescarAsync();
            var saldosAntes = Saldos.monedas.ToDictionary(m => m.id, m => m.cantidad);
            var heroesAntes = new List<string>(Inventario.heroes);
            var argumentos = new Dictionary<string, object>
            {
                { "idCompra", _ultimaCompraId },
                { "idOperacion", _ultimaOperacionCompraId }
            };

            try
            {
                var repetida = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompraCliente>(
                    "Tienda", "ComprarHeroe", argumentos);
                await RefrescarAsync();

                var saldoSinCambios = saldosAntes.Count == Saldos.monedas.Count && saldosAntes.All(
                    entry => Saldos.monedas.Any(actual => actual.id == entry.Key && actual.cantidad == entry.Value));
                var inventarioSinCambios = heroesAntes.SequenceEqual(Inventario.heroes);
                var correcto = repetida != null && repetida.Aceptada && repetida.Repetida &&
                    saldoSinCambios && inventarioSinCambios;

                Debug.Log($"[Idempotencia S07] {(correcto ? "CORRECTO" : "REVISAR")}: " +
                    $"reenvío de idOperacion={_ultimaOperacionCompraId}; respuesta repetida={repetida?.Repetida}; " +
                    $"saldo sin cambios={saldoSinCambios}; inventario sin cambios={inventarioSinCambios}.");
                return correcto;
            }
            catch (CloudCodeException ex)
            {
                Debug.LogError($"[Idempotencia S07] Cloud Code respondió {ex.Reason}: {ex.Message}");
                return false;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[Idempotencia S07] Falló la solicitud ({ex.ErrorCode}): {ex.Message}");
                return false;
            }
        }

        [ContextMenu("Lab 07/8 Intentar manipulación de precio, saldo y jugador")]
        private void EjecutarIntentoManipulado() => _ = IntentarCompraManipuladaAsync("COMPRA_COLOSO");

        [ContextMenu("Lab 07/9 Verificar idempotencia")]
        private void EjecutarPruebaIdempotencia() => _ = ProbarIdempotenciaAsync();

        public async Task RefrescarAsync()
        {
            try
            {
                var llaves = new HashSet<string> { "saldos", "inventario" };
                var opciones = new LoadOptions(new ProtectedReadAccessClassOptions());
                var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(llaves, opciones);
                Saldos = datos.TryGetValue("saldos", out var saldoItem)
                    ? saldoItem.Value.GetAs<SaldosJugador>() : new SaldosJugador();
                Inventario = datos.TryGetValue("inventario", out var inventarioItem)
                    ? inventarioItem.Value.GetAs<InventarioJugador>() : new InventarioJugador();
                Saldos.monedas ??= new List<MonedaSaldo>();
                Inventario.heroes ??= new List<string>();
                Inventario.objetos ??= new List<string>();
                Debug.Log("[Economia] Saldos e inventario actualizados desde Cloud Save Protected.");
            }
            catch (CloudSaveException ex)
            {
                Debug.LogError($"[Economia] No se pudo leer Protected: {ex.Message}");
                throw;
            }
            catch (RequestFailedException ex)
            {
                Debug.LogError($"[Economia] Falló la lectura de Protected ({ex.ErrorCode}): {ex.Message}");
                throw;
            }
        }
        public void ComprarGuerrero()
        {
            Debug.Log("Botón Guerrero presionado. Intentando compra...");
            _ = RealizarCompra("COMPRA_GUERRERO");
        }

        public void ComprarCajaBasica()
        {
            Debug.Log("Botón Caja Básica presionado. Intentando compra...");
            _ = RealizarCompra("COMPRA_CAJA_BASICA");
        }

    }

    [Serializable]
    public class ResultadoCompraCliente
    {
        public bool Aceptada;
        public bool Repetida;
        public string IdOperacion;
        public string Mensaje;
        public string IdItem;
        public int SaldoResultante;
        public string Moneda;
        public int Precio;
        public int Faltante;
    }

    [Serializable]
    public class HoraServidorCliente
    {
        public string horaUtc;
        public string entorno;
        public string playerId;
    }
}

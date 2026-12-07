using System;
using System.Linq;
using Cloud2026.Services;
using UnityEditor;
using UnityEngine;

namespace Cloud2026.Editor
{
    public static class Lab06EvidenceMenu
    {
        [MenuItem("Labs/S06/Verificar compra local")]
        private static async void VerificarCompra()
        {
            var service = UnityEngine.Object.FindFirstObjectByType<UGSEconomiaService>();
            if (!Application.isPlaying || service == null)
            {
                Debug.LogWarning("[S06] Inicia MainFlow en modo Play antes de verificar la compra.");
                return;
            }

            var modoAnterior = service.UsarServidor;
            try
            {
                service.UsarServidor = false;
                await service.CargarEconomia();
                Debug.Log("[S06] Antes: " + Estado(service));
                var primera = await service.RealizarCompra("COMPRA_GUERRERO");
                await service.CargarEconomia();
                Debug.Log($"[S06] Compra aceptada: {primera}. Cloud Save Default: {Estado(service)}");
                if (primera)
                {
                    var segunda = await service.RealizarCompra("COMPRA_GUERRERO");
                    await service.CargarEconomia();
                    Debug.Log($"[S06] Segunda compra aceptada: {segunda}. Cloud Save Default: {Estado(service)}");
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
            finally
            {
                service.UsarServidor = modoAnterior;
            }
        }

        [MenuItem("Labs/S06/Verificar write lock caducado")]
        private static void VerificarConflicto()
        {
            if (Application.isPlaying)
                _ = UGSEconomiaService.VerificarConflictoS06Async();
        }

        private static string Estado(UGSEconomiaService service)
        {
            var saldos = string.Join(", ", service.Saldos.monedas.Select(m => $"{m.id} {m.cantidad}"));
            var heroes = string.Join(", ", service.Inventario.heroes);
            return $"{saldos}; héroes ({service.Inventario.heroes.Count}): {heroes}";
        }
    }
}

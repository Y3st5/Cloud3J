using System.Collections.Generic;
using System.Linq;
using Cloud2026.Services;
using Unity.Services.Authentication;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models;
using Unity.Services.CloudSave.Models.Data.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Cloud2026.Editor
{
    /// <summary>Accesos de demostración para documentar los ejercicios 8 y 9 del laboratorio S07.</summary>
    public static class Lab07EvidenceMenu
    {
        [MenuItem("Labs/S07/2 - Consultar hora del servidor")]
        private static void ConsultarHoraDelServidor()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Inicia MainFlow en modo Play y espera la conexión a Unity Services.");
                return;
            }

            var service = Object.FindFirstObjectByType<UGSEconomiaService>(FindObjectsInactive.Include);
            if (service != null)
                _ = service.ConsultarHoraServidorAsync();
            else
                Debug.LogError("[S07] No se encontró el servicio de economía en MainFlow.");
        }

        [MenuItem("Labs/S07/Verificar compra y reintento")]
        private static async void VerificarCompra()
        {
            if (!Application.isPlaying) return;
            var service = Object.FindFirstObjectByType<UGSEconomiaService>(FindObjectsInactive.Include);
            if (service == null) return;

            try
            {
                await service.ConsultarHoraServidorAsync();
                await service.RefrescarAsync();
                Debug.Log($"[S07] Protected antes: {service.Saldos.monedas.Count} monedas, {service.Inventario.heroes.Count} héroes.");
                var compra = await service.ComprarEnServidorAsync("COMPRA_GUERRERO");
                if (compra == null || !compra.Aceptada) return;
                await service.ProbarIdempotenciaAsync();
                var rechazo = await service.ComprarEnServidorAsync("COMPRA_GUERRERO");
                var estado = string.Join(", ", service.Saldos.monedas.ConvertAll(m => $"{m.id} {m.cantidad}"));
                Debug.Log($"[S07] Compra nueva aceptada: {rechazo?.Aceptada}. Protected después: {estado}, héroes: {string.Join(", ", service.Inventario.heroes)}.");
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
        }

        [MenuItem("Labs/S07/8 - Enviar precio, saldo y jugador falsos")]
        private static void EjecutarIntentoManipulado()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Inicia MainFlow en Play Mode y autentica al jugador antes de ejecutar el ejercicio S07-8.");
                return;
            }

            var service = Object.FindFirstObjectByType<UGSEconomiaService>(FindObjectsInactive.Include);
            if (service == null)
            {
                Debug.LogError("No se encontró UGSEconomiaService en la escena activa.");
                return;
            }

            _ = service.IntentarCompraManipuladaAsync("COMPRA_COLOSO");
        }

        [MenuItem("Labs/S07/9 - Reenviar la última compra con el mismo GUID")]
        private static void EjecutarPruebaIdempotencia()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Inicia MainFlow en Play Mode y realiza primero una compra aceptada en esta sesión.");
                return;
            }

            var service = Object.FindFirstObjectByType<UGSEconomiaService>(FindObjectsInactive.Include);
            if (service == null)
            {
                Debug.LogError("No se encontró UGSEconomiaService en la escena activa.");
                return;
            }

            _ = service.ProbarIdempotenciaAsync();
        }

        [MenuItem("Labs/S07/8 - Verificar permiso de Protected")]
        private static async void VerificarPermisoProtected()
        {
            if (!Application.isPlaying) return;
            var auth = AuthenticationService.Instance;
            if (!auth.IsSignedIn || string.IsNullOrEmpty(Application.cloudProjectId)) return;

            try
            {
                var player = CloudSaveService.Instance.Data.Player;
                var keys = new HashSet<string> { "saldos" };
                var options = new LoadOptions(new ProtectedReadAccessClassOptions());
                var before = (await player.LoadAsync(keys, options))["saldos"];
                var current = before.Value.GetAs<SaldosJugador>();
                var body = new ProtectedPermissionCheck
                {
                    key = "saldos",
                    value = current,
                    writeLock = System.Guid.NewGuid().ToString("N")
                };
                var project = UnityWebRequest.EscapeURL(Application.cloudProjectId);
                var playerId = UnityWebRequest.EscapeURL(auth.PlayerId);
                var url = $"https://cloud-save.services.api.unity.com/v1/data/projects/{project}/players/{playerId}/protected/items";
                using var request = new UnityWebRequest(url, "POST");
                request.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 15;
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + auth.AccessToken);
                await request.SendWebRequest();

                var after = (await player.LoadAsync(keys, options))["saldos"];
                var unchanged = after.WriteLock == before.WriteLock;
                var summary = $"[S07 Protected] Escritura con sesión de jugador: HTTP {request.responseCode}. Write lock intacto: {unchanged}.";
                if ((request.responseCode == 401 || request.responseCode == 403) && unchanged)
                    Debug.Log(summary);
                else
                    Debug.LogWarning(summary);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning($"[S07 Protected] La comprobación no pudo terminar ({error.GetType().Name}).");
            }
        }

        [System.Serializable]
        private sealed class ProtectedPermissionCheck
        {
            public string key;
            public SaldosJugador value;
            public string writeLock;
        }

        [MenuItem("Labs/S07/8 - Verificar aislamiento de Default")]
        private static async void VerificarAislamientoDefault()
        {
            if (!Application.isPlaying) return;
            var service = Object.FindFirstObjectByType<UGSEconomiaService>();
            if (service == null || !service.UsarServidor) return;

            var player = CloudSaveService.Instance.Data.Player;
            try
            {
                await service.RefrescarAsync();
                var gems = service.Saldos.monedas.Single(m => m.id == "GEMAS").cantidad;
                if (gems != 10)
                {
                    Debug.LogWarning("[S07 Default] Usa el jugador del lab con 10 GEMAS en Protected.");
                    return;
                }

                var current = await player.LoadAsync(new HashSet<string> { "saldos" });
                var previous = current["saldos"].Value.GetAs<SaldosJugador>();
                var sample = JsonUtility.FromJson<SaldosJugador>(JsonUtility.ToJson(previous));
                sample.monedas.Single(m => m.id == "GEMAS").cantidad = 40;
                var written = await player.SaveAsync(new Dictionary<string, SaveItem>
                {
                    ["saldos"] = new SaveItem(sample, current["saldos"].WriteLock)
                });
                try
                {
                    var check = await player.LoadAsync(new HashSet<string> { "saldos" });
                    var defaultGems = check["saldos"].Value.GetAs<SaldosJugador>().monedas
                        .Single(m => m.id == "GEMAS").cantidad;
                    var result = await service.ComprarEnServidorAsync("COMPRA_COLOSO");
                    Debug.Log($"[S07 Default] Default={defaultGems} GEMAS. Cloud Code: {result?.Mensaje}");
                }
                finally
                {
                    await player.SaveAsync(new Dictionary<string, SaveItem>
                    {
                        ["saldos"] = new SaveItem(previous, written["saldos"])
                    });
                    Debug.Log("[S07 Default] Saldo Default original restaurado.");
                }
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
        }
    }
}

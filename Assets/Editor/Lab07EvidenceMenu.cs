using Cloud2026.Services;
using UnityEditor;
using UnityEngine;

namespace Cloud2026.Editor
{
    /// <summary>Accesos de demostración para documentar los ejercicios 8 y 9 del laboratorio S07.</summary>
    public static class Lab07EvidenceMenu
    {
        [MenuItem("Labs/S07/8 - Enviar precio, saldo y jugador falsos")]
        private static void EjecutarIntentoManipulado()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Inicia MainFlow en Play Mode y autentica al jugador antes de ejecutar el ejercicio S07-8.");
                return;
            }

            var service = Object.FindFirstObjectByType<UGSEconomiaService>();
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

            var service = Object.FindFirstObjectByType<UGSEconomiaService>();
            if (service == null)
            {
                Debug.LogError("No se encontró UGSEconomiaService en la escena activa.");
                return;
            }

            _ = service.ProbarIdempotenciaAsync();
        }
    }
}

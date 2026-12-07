using Unity.Services.Analytics;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UnityConsent;

namespace Cloud2026.Services
{
    public sealed class PrivacidadAnalytics : MonoBehaviour
    {
        private bool mostrar;

        private void OnGUI()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) return;
            var estado = EndUserConsent.GetConsentState().AnalyticsIntent;
            if (!mostrar && (estado == ConsentStatus.Granted || estado == ConsentStatus.Denied))
            {
                if (GUI.Button(new Rect(12, Screen.height - 42, 140, 30), "Privacidad")) mostrar = true;
                return;
            }
            var ancho = Mathf.Min(440, Screen.width - 24);
            GUILayout.BeginArea(new Rect(12, 12, ancho, 170), GUI.skin.box);
            GUILayout.Label("Analítica opcional");
            GUILayout.Label("Si aceptas, Unity recibirá eventos de juego para medir el tutorial, el combate y la tienda. Puedes cambiar tu decisión en Privacidad.", GUI.skin.label);
            if (GUILayout.Button("Política de privacidad de Unity"))
                Application.OpenURL(AnalyticsService.Instance.PrivacyUrl);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Rechazar")) Elegir(false);
            if (GUILayout.Button("Aceptar")) Elegir(true);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void Elegir(bool aceptar)
        {
            Telemetria.ElegirConsentimiento(aceptar);
            mostrar = false;
        }
    }
}

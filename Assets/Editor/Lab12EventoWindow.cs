using Cloud2026.Services;
using UnityEditor;
using UnityEngine;

namespace Cloud2026.Editor
{
    public sealed class Lab12EventoWindow : EditorWindow
    {
        private EventoLiveOps evento;
        private string cambios = "";

        [MenuItem("Labs/S12 - Festival de la Nube")]
        private static void Open() => GetWindow<Lab12EventoWindow>("Festival de la Nube");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("Inicia Play Mode con una sesión de jugador.", MessageType.Info);
                return;
            }

            if (!evento)
            {
                evento = new GameObject("Vista del Festival").AddComponent<EventoLiveOps>();
                evento.EventoCambio += RegistrarCambio;
            }

            var vista = evento.Vista;
            if (vista == null)
            {
                EditorGUILayout.LabelField("Consultando estado del festival");
                return;
            }

            var campana = vista.Campana;
            EditorGUILayout.LabelField(campana?.Nombre ?? "Festival inactivo", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Tiempo restante", evento.Contador());
            EditorGUILayout.LabelField("Ataque", (campana?.MultiplicadorDano ?? 1).ToString("0.##") + "×");
            EditorGUILayout.LabelField("Precio del Mago", evento.PrecioMostrado("HEROE_MAGO", 1200) + " ORO");
            EditorGUILayout.LabelField("Bonus", (vista.Bonus?.Cantidad ?? 0) + " ORO");
            EditorGUILayout.LabelField(cambios);
        }

        private void RegistrarCambio()
        {
            cambios = System.DateTime.UtcNow.ToString("HH:mm:ss") + " UTC · " +
                (evento.Vista?.Campana == null ? "Festival apagado" : "Festival encendido");
            Debug.Log("[S12] " + cambios);
        }

        private void OnDisable()
        {
            if (evento) DestroyImmediate(evento.gameObject);
        }
    }
}

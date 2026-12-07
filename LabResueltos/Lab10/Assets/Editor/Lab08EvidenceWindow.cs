using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cloud2026.Services;
using Unity.Services.Authentication;
using UnityEditor;
using UnityEngine;

namespace Cloud2026.Editor
{
    public sealed class Lab08EvidenceWindow : EditorWindow
    {
        private readonly Dictionary<string, int> damageByTarget = new();
        private ResultadoCombateCliente original;
        private ResultadoCombateCliente visible;
        private AccionCombateCliente action;
        private ReproductorCombate player;
        private GameObject preview;
        private bool busy;
        private string status = "Inicia MainFlow en Play Mode y espera la conexión.";

        [MenuItem("Labs/S08 - Combate autoritativo")]
        private static void Open() => GetWindow<Lab08EvidenceWindow>("Lab 8 Combate");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Combate autoritativo", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(status, MessageType.Info);
            using (new EditorGUI.DisabledScope(busy || !Application.isPlaying))
            {
                if (GUILayout.Button("Pelear contra Bandidos"))
                    _ = Run(async () => original = await player.PelearAsync(Team(), "bandidos"));
                if (GUILayout.Button("Repetir el último combate"))
                    _ = Run(async () =>
                    {
                        var replay = await player.RepetirAsync();
                        var equal = original != null && original.Semilla == replay.Semilla
                            && original.Victoria == replay.Victoria
                            && ReproductorCombate.MismoBattleLog(original.BattleLog, replay.BattleLog);
                        status = $"Repetición idéntica: {equal}. Premio del reenvío: {replay.RecompensaOro} ORO.";
                        Debug.Log("[S08] " + status);
                    });
                if (GUILayout.Button("Verificar datos adicionales y equipos inválidos"))
                    _ = Run(async () =>
                    {
                        await player.IntentarTrampaAsync(Team(), "guardia_real");
                        await player.EjecutarIntentosInvalidosAsync(Team());
                        status = "Casos de validación registrados en la consola.";
                    });
            }

            if (action != null)
                EditorGUILayout.LabelField($"Turno {action.Turno} · {action.Atacante} → {action.Objetivo} · daño {action.Dano} · vida {action.VidaRestante}");
            if (visible == null) return;

            EditorGUILayout.LabelField($"Semilla {visible.Semilla} · {visible.Turnos} turnos · {visible.BattleLog.Count} acciones");
            DrawTeam(visible.EquipoPropio);
            DrawTeam(visible.EquipoRival);
        }

        private void DrawTeam(IEnumerable<BattleHeroCliente> team)
        {
            foreach (var hero in team)
            {
                var remaining = damageByTarget.TryGetValue(hero.Id, out var health) ? health : hero.Vida;
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), remaining / (float)hero.Vida,
                    $"{hero.Id}  {remaining}/{hero.Vida}");
            }
        }

        private static List<string> Team() => new() { "HEROE_GUERRERO" };

        private async Task Run(System.Func<Task> operation)
        {
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                status = "Espera la autenticación del jugador de prueba.";
                return;
            }

            busy = true;
            status = "Consultando Cloud Code y reproduciendo el registro.";
            visible = null;
            action = null;
            damageByTarget.Clear();
            if (player == null)
            {
                preview = new GameObject("Reproductor Lab 8") { hideFlags = HideFlags.HideAndDontSave };
                player = preview.AddComponent<ReproductorCombate>();
                player.CombateIniciado += OnStart;
                player.AccionReproducida += OnAction;
                player.CombateTerminado += OnResult;
            }
            try
            {
                await operation();
            }
            catch (System.Exception error)
            {
                status = error.Message;
                Debug.LogWarning("[S08] " + status);
            }
            finally
            {
                busy = false;
                Repaint();
            }
        }

        private void OnStart(ResultadoCombateCliente result)
        {
            visible = result;
            action = null;
            damageByTarget.Clear();
            Repaint();
        }

        private void OnAction(AccionCombateCliente entry)
        {
            action = entry;
            damageByTarget[entry.Objetivo] = entry.VidaRestante;
            Repaint();
        }

        private void OnResult(ResultadoCombateCliente result)
        {
            visible = result;
            status = $"{(result.Victoria ? "Victoria" : "Derrota")} · {result.RecompensaOro} ORO de premio · saldo {result.SaldoResultante}";
            Debug.Log($"[S08] {status}. Rival={result.IdRival}; semilla={result.Semilla}; turnos={result.Turnos}; "
                + $"acciones={result.BattleLog.Count}; vida inicial={result.EquipoPropio.First().Vida}.");
            Repaint();
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.CombateIniciado -= OnStart;
                player.AccionReproducida -= OnAction;
                player.CombateTerminado -= OnResult;
            }
            if (preview != null) DestroyImmediate(preview);
        }
    }
}

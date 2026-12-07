using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cloud2026.Services;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEditor;
using UnityEngine;

namespace Cloud2026.Editor
{
    public sealed class Lab11RankingWindow : EditorWindow
    {
        private const string Warrior = "HEROE_GUERRERO";
        private readonly List<string> lines = new();
        private Vector2 scroll;
        private bool running;

        [MenuItem("Labs/S11 - Ranking global")]
        private static void Open() => GetWindow<Lab11RankingWindow>("Ranking global");

        [MenuItem("Labs/S11 - Probar cuatro perfiles")]
        private static void Run() => GetWindow<Lab11RankingWindow>("Ranking global").Refresh(true);

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Trofeos DVSC", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(running || !EditorApplication.isPlaying))
                if (GUILayout.Button("Consultar ranking y temporada")) Refresh(false);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var line in lines) EditorGUILayout.LabelField(line);
            EditorGUILayout.EndScrollView();
        }

        private async void Refresh(bool probarPerfiles)
        {
            if (running || !EditorApplication.isPlaying || !AuthenticationService.Instance.IsSignedIn) return;
            var auth = AuthenticationService.Instance;
            var original = auth.Profile;
            running = true;
            lines.Clear();
            try
            {
                if (probarPerfiles)
                {
                    var profiles = new[] { "lab09b", "lab09c", "lab09d", "lab09a" };
                    var names = new[] { "S11Bruno", "S11Carla", "S11Diego", "S11Ana" };
                    for (var i = 0; i < profiles.Length; i++)
                    {
                        await UseProfile(profiles[i]);
                        var current = await auth.GetPlayerNameAsync();
                        if (current?.StartsWith(names[i] + "#", StringComparison.Ordinal) != true && current != names[i])
                            await auth.UpdatePlayerNameAsync(names[i]);
                        await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompraCliente>(
                            "Tienda", "ComprarHeroe", new Dictionary<string, object>
                            {
                                ["idCompra"] = "COMPRA_GUERRERO",
                                ["idOperacion"] = Guid.NewGuid().ToString("D")
                            });
                        var fight = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCombateCliente>(
                            "Tienda", "ResolverCombate", new Dictionary<string, object> { ["equipo"] = new[] { Warrior }, ["idRival"] = "bandidos" });
                        Add(fight.Exito
                            ? $"{names[i]} · victoria {fight.Victoria} · puesto {fight.PuestoEnRanking}"
                            : $"{names[i]} · {fight.Mensaje}");
                    }
                }

                Add("Top 10");
                foreach (var row in await RankingCliente.RefrescarTopAsync()) Add(Format(row));
                var own = await RankingCliente.ConsultarPuestoAsync();
                Add("Mi posición · " + (own == null ? "sin entrada" : Format(own)));
                var neighbors = await RankingCliente.ConsultarVecinosAsync();
                Add("Vecinos ±5 · " + string.Join(", ", neighbors.Select(row => $"#{row.Puesto} {row.Nombre}")));
                var season = await RankingCliente.VistaTemporadaAsync();
                Add($"Temporada · {season.CierreUtc} · {season.SegundosRestantes} s");
                Add($"Nivel {season.Nivel} · premio previsto {season.Premio}");
            }
            catch (Exception error) { Add(error.GetType().Name + " · " + error.Message); }
            finally
            {
                if (probarPerfiles)
                {
                    try { await UseProfile(original); }
                    catch (Exception error) { Add("Restaurar perfil · " + error.Message); }
                }
                running = false;
                Repaint();
            }
        }

        private static async Task UseProfile(string name)
        {
            var auth = AuthenticationService.Instance;
            auth.SignOut(false);
            auth.SwitchProfile(name);
            await auth.SignInAnonymouslyAsync();
        }

        private static string Format(FilaRanking row) => $"#{row.Puesto}  {row.Nombre}  ·  {row.Trofeos} trofeos  ·  {row.Nivel}";

        private void Add(string line)
        {
            lines.Add(line);
            Debug.Log("[S11] " + line);
            Repaint();
        }
    }
}



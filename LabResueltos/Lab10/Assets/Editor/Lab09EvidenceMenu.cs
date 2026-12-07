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
    public static class Lab09EvidenceMenu
    {
        private static bool running;
        private const string Warrior = "HEROE_GUERRERO";

        [MenuItem("Labs/S09 - Verificar emparejamiento")]
        private static async void Verify()
        {
            if (!Application.isPlaying || running || !AuthenticationService.Instance.IsSignedIn) return;
            var auth = AuthenticationService.Instance;
            var original = auth.Profile;
            running = true;
            try
            {
                var defender = await UseProfile("lab09b");
                await BuyWarrior();
                await RivalesCliente.PublicarDefensaAsync("Defensa B", new[] { Warrior }, 19);

                var empty = await UseProfile("lab09c");
                await RivalesCliente.PublicarDefensaAsync("Defensa C", Array.Empty<string>(), 21);

                var unowned = await UseProfile("lab09d");
                await RivalesCliente.PublicarDefensaAsync("Defensa D", new[] { "HEROE_COLOSO" }, 23);

                var attacker = await UseProfile("lab09a");
                await BuyWarrior();
                await RivalesCliente.PublicarDefensaAsync("Equipo A", new[] { Warrior }, 20);
                var publicDefense = await RivalesCliente.LeerDefensaDeAsync(defender);
                Debug.Log($"[S09] Tres defensas publicadas. Lectura desde otra cuenta: {publicDefense?.nombre}, nivel {publicDefense?.nivelCuenta}.");
                await ReportSearch();
                await Fight("Defensa pública", defender);
                await Fight("Defensa vacía", empty);
                await Fight("Héroe no poseído", unowned);
                await Fight("Defensa propia", attacker);

                await RivalesCliente.PublicarDefensaAsync("Equipo A", new[] { Warrior }, 50);
                try { await ReportSearch(); }
                finally { await RivalesCliente.PublicarDefensaAsync("Equipo A", new[] { Warrior }, 20); }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[S09] " + error.Message);
            }
            finally
            {
                try { await UseProfile(original); }
                catch (Exception error) { Debug.LogWarning("[S09] Restaurar perfil: " + error.Message); }
                running = false;
            }
        }

        private static async Task<string> UseProfile(string name)
        {
            var auth = AuthenticationService.Instance;
            auth.SignOut(false);
            auth.SwitchProfile(name);
            await auth.SignInAnonymouslyAsync();
            return auth.PlayerId;
        }

        private static async Task BuyWarrior()
        {
            var response = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompraCliente>(
                "Tienda", "ComprarHeroe", new Dictionary<string, object>
                {
                    ["idCompra"] = "COMPRA_GUERRERO",
                    ["idOperacion"] = Guid.NewGuid().ToString("D")
                });
            Debug.Log("[S09] Preparar Guerrero: " + response.Mensaje);
        }

        private static async Task ReportSearch()
        {
            var result = await RivalesCliente.BuscarAsync();
            var names = string.Join(", ", result.Candidatos.Select(candidate => candidate.Defensa.nombre));
            Debug.Log($"[S09] Nivel {result.Nivel} · franja ±{result.Franja} · consultas {result.Consultas} · lecturas {result.LecturasConsumidas} · rivales {names}. {result.Mensaje}");
        }

        private static async Task Fight(string label, string rivalId)
        {
            var result = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCombateCliente>(
                "Tienda", "ResolverCombate", new Dictionary<string, object>
                {
                    ["equipo"] = new[] { Warrior },
                    ["idRival"] = rivalId
                });
            Debug.Log($"[S09] {label}: {(result.Exito ? $"combate en {result.Turnos} turnos, victoria={result.Victoria}" : result.Mensaje)}");
        }
    }
}

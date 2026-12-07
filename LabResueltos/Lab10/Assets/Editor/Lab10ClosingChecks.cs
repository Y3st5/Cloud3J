using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using UnityEngine;
using UnityEditor;
internal static class Lab10ClosingChecks
{
    private static bool running;

    [MenuItem("Labs/S10 - Verificar los casos finales")]
    private static async void Execute()
    {
        if (!EditorApplication.isPlaying || running || !AuthenticationService.Instance.IsSignedIn) return;
        running = true;
        try { await Verify(); }
        finally { running = false; }
    }
    private static async Task Verify()
    {
        var auth = AuthenticationService.Instance;
        var original = auth.Profile;
        try
        {
            auth.SignOut(false);
            auth.SwitchProfile("lab09b");
            await auth.SignInAnonymouslyAsync();
            if (auth.PlayerId != "1PqH6N6mvnrfPypOZxR0BGywfQH1") throw new InvalidOperationException("Perfil de laboratorio distinto.");
            await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string,object> {
                ["desbloqueos"] = new[] {"TALENTO_ATAQUE_1", "TALENTO_ATAQUE_2", "TALENTO_DEFENSA_1", "MAESTRIA"}
            });
            var node = await Call("DesbloquearNodo", new Dictionary<string,object>{["idNodo"]="MAESTRIA"});
            Debug.Log("[S10 CIERRE] Default: " + node["mensaje"]);
            var args = new Dictionary<string,object> {
                ["equipo"]=new[]{"HEROE_GUERRERO"}, ["idRival"]="bandidos",
                ["idOperacion"]="1a382a00-44f0-43c1-b3cc-05698fbff315"
            };
            var first = await Call("ResolverCombate",args);
            var repeat = await Call("ResolverCombate",args);
            Debug.Log($"[S10 CIERRE] nivel={first["nivelCuenta"]}; XP={first["experienciaGanada"]}; repetida={repeat["repetida"]}; saldo={first["saldoResultante"]}->{repeat["saldoResultante"]}.");
        }
        catch(Exception e) { Debug.LogWarning("[S10 CIERRE] " + e.Message); }
        finally
        {
            auth.SignOut(false);
            auth.SwitchProfile(original);
            await auth.SignInAnonymouslyAsync();
        }
    }
    private static Task<Dictionary<string,object>> Call(string method, Dictionary<string,object> args) =>
        CloudCodeService.Instance.CallModuleEndpointAsync<Dictionary<string,object>>("Tienda",method,args);
}

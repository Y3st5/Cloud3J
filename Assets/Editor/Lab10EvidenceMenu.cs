using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;
using UnityEditor;
internal static class Lab10EvidenceMenu
{
    private static bool running;

    [MenuItem("Labs/S10 - Verificar progresión")]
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
            auth.SwitchProfile("lab09a");
            await auth.SignInAnonymouslyAsync();
            await Node("TALENTO_ATAQUE_2");
            await Node("MAESTRIA");
            var args = new Dictionary<string,object> {
                ["equipo"] = new[] { "HEROE_GUERRERO" }, ["idRival"] = "bandidos",
                ["idOperacion"] = "f22afc16-47ba-48c4-b6c1-bb3b025a1660"
            };
            args["experiencia"] = 99999;
            args["nivel"] = 10;
            args["victoria"] = true;
            var fight = await Request("ResolverCombate", args);
            var repeat = await Request("ResolverCombate", args);
            Debug.Log($"[S10 LAB] turnos={fight["turnos"]}; XP={fight["experienciaGanada"]}; nivel={fight["nivelCuenta"]}; botín={fight.GetValueOrDefault("botin")}; oro={fight["saldoResultante"]}.");
            Debug.Log($"[S10 LAB] Repetida={repeat["repetida"]}; oro={repeat["saldoResultante"]}; mismo registro={Equals(fight["battleLog"].ToString(),repeat["battleLog"].ToString())}.");
            await Node("TALENTO_ATAQUE_1");
            await Node("TALENTO_ATAQUE_1");
            await Node("TALENTO_ATAQUE_2");
            await Node("INEXISTENTE");
        }
        catch (Exception e) { Debug.LogWarning("[S10 LAB] " + e.Message); }
        finally
        {
            auth.SignOut(false);
            auth.SwitchProfile(original);
            await auth.SignInAnonymouslyAsync();
        }
    }
    private static Task<Dictionary<string,object>> Request(string name, Dictionary<string,object> args)
        => CloudCodeService.Instance.CallModuleEndpointAsync<Dictionary<string,object>>("Tienda",name,args);
    private static async Task Node(string id)
    {
        var result=await Request("DesbloquearNodo",new Dictionary<string,object>{["idNodo"]=id});
        Debug.Log($"[S10 LAB] {id}: {result["mensaje"]} ORO={result["saldoOro"]}.");
    }
}

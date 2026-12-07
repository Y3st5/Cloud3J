using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using LoadOptions = Unity.Services.CloudSave.Models.Data.Player.LoadOptions;

namespace Cloud2026.Services
{
    public static class ProgresionCliente
    {
        public static async Task<EstadoProgresionCliente> RefrescarAsync()
        {
            var options = new LoadOptions(new ProtectedReadAccessClassOptions());
            var items = await CloudSaveService.Instance.Data.Player.LoadAsync(
                new HashSet<string> { "perfil", "progreso", "inventario" }, options);
            return new EstadoProgresionCliente
            {
                Perfil = items.TryGetValue("perfil", out var profile)
                    ? profile.Value.GetAs<PerfilProgresionCliente>() : new PerfilProgresionCliente(),
                Progreso = items.TryGetValue("progreso", out var progress)
                    ? progress.Value.GetAs<ProgresoCombatesCliente>() : new ProgresoCombatesCliente(),
                Inventario = items.TryGetValue("inventario", out var inventory)
                    ? inventory.Value.GetAs<InventarioProgresionCliente>() : new InventarioProgresionCliente()
            };
        }

        public static Task<ResultadoNodoCliente> DesbloquearNodoAsync(string idNodo) =>
            CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoNodoCliente>(
                "Tienda", "DesbloquearNodo", new Dictionary<string, object> { ["idNodo"] = idNodo });
    }

    public sealed class EstadoProgresionCliente
    {
        public PerfilProgresionCliente Perfil { get; set; }
        public ProgresoCombatesCliente Progreso { get; set; }
        public InventarioProgresionCliente Inventario { get; set; }
    }

    [Serializable]
    public class NivelExperienciaCliente
    {
        public int Nivel = 1;
        public int Experiencia;
    }

    [Serializable]
    public sealed class PerfilProgresionCliente : NivelExperienciaCliente
    {
        public List<string> Desbloqueos = new();
    }

    [Serializable]
    public sealed class ProgresoCombatesCliente
    {
        public int Ganados;
        public int Perdidos;
        public int Trofeos;
    }

    [Serializable]
    public sealed class InventarioProgresionCliente
    {
        public List<string> Heroes = new();
        public List<string> Objetos = new();
        public Dictionary<string, NivelExperienciaCliente> ProgresionHeroes = new();
    }

    [Serializable]
    public sealed class ResultadoNodoCliente
    {
        public bool Exito;
        public string Mensaje;
        public int SaldoOro;
    }
}

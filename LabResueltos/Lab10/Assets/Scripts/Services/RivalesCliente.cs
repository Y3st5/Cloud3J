using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using SaveOptions = Unity.Services.CloudSave.Models.Data.Player.SaveOptions;
using LoadOptions = Unity.Services.CloudSave.Models.Data.Player.LoadOptions;

namespace Cloud2026.Services
{
    [Serializable]
    public sealed class DefensaPublica
    {
        public string nombre;
        public int nivelCuenta;
        public int trofeos;
        public List<string> equipo;
        public string actualizadaUtc;
    }

    public static class RivalesCliente
    {
        public const string Defensa = "defensa";
        public const string Nivel = "nivel";

        public static Task<BusquedaRivalesCliente> BuscarAsync() =>
            CloudCodeService.Instance.CallModuleEndpointAsync<BusquedaRivalesCliente>("Tienda", "BuscarRival", null);

        public static async Task PublicarDefensaAsync(string nombre, IReadOnlyList<string> equipo, int nivel)
        {
            if (string.IsNullOrWhiteSpace(nombre))
                throw new ArgumentException("La defensa necesita un nombre.", nameof(nombre));
            if (nivel < 1)
                throw new ArgumentOutOfRangeException(nameof(nivel));
            if (equipo == null || equipo.Count > 3 || equipo.Any(string.IsNullOrWhiteSpace)
                || equipo.Distinct(StringComparer.Ordinal).Count() != equipo.Count)
                throw new ArgumentException("La defensa admite hasta tres héroes distintos.", nameof(equipo));

            var snapshot = new DefensaPublica
            {
                nombre = nombre.Trim(),
                nivelCuenta = nivel,
                equipo = new List<string>(equipo),
                actualizadaUtc = DateTime.UtcNow.ToString("o")
            };
            var options = new SaveOptions(new PublicWriteAccessClassOptions());
            await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object>
            {
                [Defensa] = snapshot,
                [Nivel] = nivel
            }, options);
        }

        public static async Task<DefensaPublica> LeerDefensaDeAsync(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
                throw new ArgumentException("Se necesita el identificador del jugador.", nameof(playerId));

            var options = new LoadOptions(new PublicReadAccessClassOptions(playerId));
            var items = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { Defensa }, options);
            return items.TryGetValue(Defensa, out var item) ? item.Value.GetAs<DefensaPublica>() : null;
        }
    }

    [Serializable]
    public sealed class CandidatoRivalCliente
    {
        public string PlayerId;
        public DefensaPublica Defensa;
    }

    [Serializable]
    public sealed class BusquedaRivalesCliente
    {
        public bool Hubo;
        public string Mensaje;
        public int Nivel;
        public int Franja;
        public int Consultas;
        public int LecturasConsumidas;
        public List<CandidatoRivalCliente> Candidatos;
    }
}

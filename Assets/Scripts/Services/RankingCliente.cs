using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.Leaderboards;
using Unity.Services.Leaderboards.Exceptions;
using Unity.Services.Leaderboards.Models;

namespace Cloud2026.Services
{
    public static class RankingCliente
    {
        public const string IdTabla = "trofeos_dvsc";

        public static async Task<IReadOnlyList<FilaRanking>> RefrescarTopAsync()
        {
            var scores = await LeaderboardsService.Instance.GetScoresAsync(
                IdTabla, new GetScoresOptions { Offset = 0, Limit = 10 });
            return scores.Results.Select(Format).ToArray();
        }

        public static async Task<FilaRanking> ConsultarPuestoAsync()
        {
            try
            {
                return Format(await LeaderboardsService.Instance.GetPlayerScoreAsync(IdTabla));
            }
            catch (LeaderboardsException error) when (error.Reason == LeaderboardsExceptionReason.EntryNotFound)
            {
                return null;
            }
        }

        public static async Task<IReadOnlyList<FilaRanking>> ConsultarVecinosAsync()
        {
            try
            {
                var scores = await LeaderboardsService.Instance.GetPlayerRangeAsync(
                    IdTabla, new GetPlayerRangeOptions { RangeLimit = 5 });
                return scores.Results.Select(Format).ToArray();
            }
            catch (LeaderboardsException error) when (error.Reason == LeaderboardsExceptionReason.EntryNotFound)
            {
                return Array.Empty<FilaRanking>();
            }
        }

        public static Task<TemporadaRankingCliente> VistaTemporadaAsync() =>
            CloudCodeService.Instance.CallModuleEndpointAsync<TemporadaRankingCliente>("Tienda", "VistaTemporada", null);

        private static FilaRanking Format(LeaderboardEntry row) => new()
        {
            Puesto = row.Rank + 1,
            Nombre = string.IsNullOrWhiteSpace(row.PlayerName) ? "Jugador" : row.PlayerName,
            Trofeos = (int)row.Score,
            Nivel = row.Tier
        };
    }

    public sealed class FilaRanking
    {
        public int Puesto { get; set; }
        public string Nombre { get; set; }
        public int Trofeos { get; set; }
        public string Nivel { get; set; }
    }

    [Serializable]
    public sealed class TemporadaRankingCliente
    {
        public int Puesto;
        public string Nivel;
        public string Premio;
        public string CierreUtc;
        public long SegundosRestantes;
    }
}

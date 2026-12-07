using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string DefenseKey = "defensa";
    private const string LevelKey = "nivel";

    private async Task<DefensaRival?> LoadDefense(IExecutionContext context, string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return null;
        var response = await _api.CloudSaveData.GetPublicItemsAsync(
            context, context.ServiceToken, context.ProjectId, playerId, new List<string> { DefenseKey });
        return FromValue<DefensaRival>(response.Data.Results.FirstOrDefault()?.Value);
    }

    [CloudCodeFunction("BuscarRival")]
    public Task<ResultadoBusqueda> BuscarRival(IExecutionContext context) =>
        Medir("BuscarRival", null, m => BuscarRivalCore(context, m), r => r.Hubo);

    private async Task<ResultadoBusqueda> BuscarRivalCore(IExecutionContext context, MetricasOperacion metricas)
    {
        RequirePlayer(context);
        var playerId = context.PlayerId!;
        var keys = new List<string> { DefenseKey, LevelKey };
        metricas.LeerCloudSave();
        var own = await _api.CloudSaveData.GetPublicItemsAsync(
            context, context.ServiceToken, context.ProjectId, playerId, keys);
        var ownItems = own.Data.Results;
        var levelValue = ownItems.FirstOrDefault(i => i.Key == LevelKey)?.Value;
        var level = int.TryParse(levelValue?.ToString(), out var parsedLevel) ? parsedLevel : 0;
        var result = new ResultadoBusqueda { Nivel = level, Consultas = 1, LecturasConsumidas = ownItems.Count };
        if (level < 1 || ownItems.All(i => i.Key != DefenseKey))
        {
            result.Mensaje = "Publica una defensa antes de buscar rivales.";
            return result;
        }

        for (var radius = 2; radius <= 10; radius += 2)
        {
            result.Franja = radius;
            var min = Math.Max(1, level - radius);
            var max = (int)Math.Min(int.MaxValue, (long)level + radius);
            var body = new QueryIndexBody(new List<FieldFilter>
            {
                new(LevelKey, min, FieldFilter.OpEnum.GE, true),
                new(LevelKey, max, FieldFilter.OpEnum.LE, true)
            }, keys, 0, 20);
            metricas.LeerCloudSave();
            var matches = await _api.CloudSaveData.QueryPublicPlayerDataAsync(
                context, context.ServiceToken, context.ProjectId, body);
            result.Consultas++;
            result.LecturasConsumidas += matches.Data.Results.Count;
            result.Candidatos = matches.Data.Results
                .Select(row => new RivalEncontrado
                {
                    PlayerId = row.Id.GetString(),
                    Defensa = FromValue<DefensaRival>(row.Data.FirstOrDefault(i => i.Key == DefenseKey)?.Value)
                })
                .Where(row => row.Defensa != null && !string.IsNullOrEmpty(row.PlayerId) && row.PlayerId != playerId)
                .OrderBy(row => Math.Abs((long)row.Defensa!.NivelCuenta - level))
                .ThenBy(row => row.PlayerId, StringComparer.Ordinal)
                .ToList();
            if (result.Candidatos.Count >= 2) break;
        }
        result.Hubo = result.Candidatos.Count > 0;
        result.Mensaje = result.Hubo ? "Rivales encontrados." :
            $"No hay rivales entre los niveles {Math.Max(1, level - result.Franja)} y {Math.Min(int.MaxValue, (long)level + result.Franja)}.";
        return result;
    }
}

public sealed class DefensaRival
{
    public string Nombre { get; set; } = "";
    public int NivelCuenta { get; set; }
    public List<string> Equipo { get; set; } = new();
}

public sealed class RivalEncontrado
{
    public string PlayerId { get; set; } = "";
    public DefensaRival? Defensa { get; set; }
}

public sealed class ResultadoBusqueda
{
    public bool Hubo { get; set; }
    public string Mensaje { get; set; } = "";
    public int Nivel { get; set; }
    public int Franja { get; set; }
    public int Consultas { get; set; }
    public int LecturasConsumidas { get; set; }
    public List<RivalEncontrado> Candidatos { get; set; } = new();
}

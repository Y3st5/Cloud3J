using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.Leaderboards.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string LeaderboardId = "trofeos_dvsc";
    private static readonly HttpClient RankingHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    private async Task<int> PublicarTrofeosAsync(IExecutionContext context, int total)
    {
        try
        {
            var response = await _api.Leaderboards.AddLeaderboardPlayerScoreAsync(
                context, context.ServiceToken, Guid.Parse(context.ProjectId), LeaderboardId,
                context.PlayerId!, new AddLeaderboardScore(total));
            return response.Data.Rank + 1;
        }
        catch (ApiException error)
        {
            _logger.LogWarning(error, "El combate se guardó, pero no se pudo publicar el ranking.");
            return 0;
        }
        catch (HttpRequestException error)
        {
            _logger.LogWarning(error, "El combate se guardó, pero Leaderboards no respondió.");
            return 0;
        }
    }

    [CloudCodeFunction("VistaTemporada")]
    public async Task<TemporadaRanking> VistaTemporada(IExecutionContext context)
    {
        RequirePlayer(context);
        var result = new TemporadaRanking();
        var project = Guid.Parse(context.ProjectId);
        try
        {
            var response = await _api.Leaderboards.GetLeaderboardPlayerScoreAsync(
                context, context.ServiceToken, project, LeaderboardId, context.PlayerId!);
            result.Puesto = response.Data.Rank + 1;
            result.Nivel = response.Data.Tier ?? "";
        }
        catch (ApiException error) when (StatusOf(error) == HttpStatusCode.NotFound)
        {
            result.Puesto = 0;
        }

        var config = await LoadRemoteConfig<ConfigTemporada>(context, "temporada");
        if (config?.Premios != null && config.Premios.TryGetValue(result.Nivel, out var prize))
            result.Premio = prize;

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://leaderboards.services.api.unity.com/v1/projects/{project}/leaderboards/{LeaderboardId}/versions");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", context.ServiceToken);
        using var incoming = await RankingHttp.SendAsync(request);
        incoming.EnsureSuccessStatusCode();
        var data = JsonConvert.DeserializeObject<JObject>(await incoming.Content.ReadAsStringAsync(), new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
        if (DateTimeOffset.TryParse(data?["nextReset"]?.ToString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var reset))
        {
            result.CierreUtc = reset.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            result.SegundosRestantes = Math.Max(0L, (long)(reset - DateTimeOffset.UtcNow).TotalSeconds);
        }
        return result;
    }
}

public sealed class ConfigTemporada
{
    public Dictionary<string, string> Premios { get; set; } = new();
}

public sealed class TemporadaRanking
{
    public int Puesto { get; set; }
    public string Nivel { get; set; } = "";
    public string Premio { get; set; } = "";
    public string CierreUtc { get; set; } = "";
    public long SegundosRestantes { get; set; }
}


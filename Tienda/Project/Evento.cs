using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;

namespace Tienda;

public sealed class CampanaEvento
{
    public bool Activo { get; set; }
    public string Id { get; set; } = "";
    public string Nombre { get; set; } = "";
    public DateTimeOffset InicioUtc { get; set; }
    public DateTimeOffset FinUtc { get; set; }
    public decimal MultiplicadorDano { get; set; } = 1;
    public decimal DescuentoTienda { get; set; }
    public List<string> HeroesEspeciales { get; set; } = new();
    public List<PremioBotin> BotinExclusivo { get; set; } = new();

    public bool Vigente(DateTimeOffset now) => Activo && InicioUtc <= now && now < FinUtc;
}

public sealed class BonusBienvenida
{
    public string Moneda { get; set; } = "ORO";
    public int Cantidad { get; set; }
}

public static class ReglasEvento
{
    public static int Ataque(int ataque, CampanaEvento? campana) =>
        (int)Math.Min(int.MaxValue, Math.Round(ataque * Math.Clamp(campana?.MultiplicadorDano ?? 1, 1, 10),
            MidpointRounding.AwayFromZero));

    public static int Precio(int precio, string item, CampanaEvento? campana) =>
        campana?.HeroesEspeciales?.Contains(item, StringComparer.Ordinal) == true
            ? Math.Max(1, (int)Math.Round(precio * (1 - Math.Clamp(campana.DescuentoTienda, 0, 1)),
                MidpointRounding.AwayFromZero))
            : precio;

    public static ConfigBotin Botin(ConfigBotin baseConfig, CampanaEvento? campana) =>
        new() { Premios = baseConfig.Premios.Concat(campana?.BotinExclusivo ?? new List<PremioBotin>()).ToList() };
}

public sealed partial class TiendaModule
{
    private static CampanaEvento? CampanaVigente(CampanaEvento? campana, DateTimeOffset now) =>
        campana?.Vigente(now) == true ? campana : null;

    [CloudCodeFunction("VistaEvento")]
    public async Task<object> VistaEvento(IExecutionContext context)
    {
        RequirePlayer(context);
        var state = await LoadPlayerState(context);
        var config = await LoadRemoteConfigs(context, "campana_evento");
        var now = DateTimeOffset.UtcNow;
        var campaign = CampanaVigente(config["campana_evento"]?.ToObject<CampanaEvento>(), now);
        var bonus = state.Profile.Nivel <= 1 && !state.Profile.BonoBienvenida ? await ConsultarBonus(context) : null;
        return new
        {
            campana = campaign,
            segundosRestantes = campaign == null ? 0L : (long)Math.Ceiling((campaign.FinUtc - now).TotalSeconds),
            nuevo = state.Profile.Nivel <= 1,
            bonus = state.Profile.Nivel <= 1 && !state.Profile.BonoBienvenida ? bonus : null
        };
    }

    [CloudCodeFunction("ReclamarBonusBienvenida")]
    public async Task<object> ReclamarBonusBienvenida(IExecutionContext context)
    {
        RequirePlayer(context);
        var state = await LoadPlayerState(context);
        if (state.Profile.BonoBienvenida)
            return new { aceptada = false, mensaje = "El bonus ya se reclamó." };
        if (state.Profile.Nivel > 1)
            return new { aceptada = false, mensaje = "El bonus es para jugadores nuevos." };

        var bonus = await ConsultarBonus(context);
        if (bonus == null || bonus.Moneda != "ORO" || bonus.Cantidad <= 0)
            return new { aceptada = false, mensaje = "El bonus no está disponible." };

        AddCurrency(state.Balances, bonus.Moneda, bonus.Cantidad);
        state.Profile.BonoBienvenida = true;
        try
        {
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(ProfileKey, state.Profile, state.WriteLocks)
            });
            return new { aceptada = true, mensaje = "Bonus reclamado.", cantidad = bonus.Cantidad,
                saldo = CurrencyAmount(state.Balances, bonus.Moneda) };
        }
        catch (ApiException error) when (StatusOf(error) == HttpStatusCode.Conflict)
        {
            return new { aceptada = false, mensaje = "El estado cambió. Vuelve a consultar el bonus." };
        }
    }

    private async Task<BonusBienvenida?> ConsultarBonus(IExecutionContext context)
    {
        try
        {
            var configs = await LoadRemoteConfigs(context, true, "bonus_bienvenida");
            return configs["bonus_bienvenida"]?.ToObject<BonusBienvenida>();
        }
        catch (ApiException error)
        {
            _logger.LogWarning(error, "No se pudo asignar el segmento de bienvenida.");
            return null;
        }
    }
}


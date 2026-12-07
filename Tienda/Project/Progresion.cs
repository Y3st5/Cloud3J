using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;

namespace Tienda;

public sealed class ConfigProgresion
{
    public ConfigExperiencia Experiencia { get; set; } = new();
    public ConfigNiveles Niveles { get; set; } = new();
    public ConfigBotin Botin { get; set; } = new();
    public List<NodoProgresion> Nodos { get; set; } = new();
}

public sealed class ConfigBotin
{
    public List<PremioBotin> Premios { get; set; } = new();
}

public sealed class PremioBotin
{
    public string Id { get; set; } = "";
    public string Tipo { get; set; } = "";
    public int Cantidad { get; set; }
    public int Peso { get; set; }
}

public sealed class NodoProgresion
{
    public string Id { get; set; } = "";
    public int NivelMinimo { get; set; } = 1;
    public int Costo { get; set; }
    public List<string> Requiere { get; set; } = new();
}

public class NivelExperiencia
{
    public int Nivel { get; set; } = 1;
    public int Experiencia { get; set; }

    public int Ganar(ConfigNiveles config, int cantidad)
    {
        var resultado = ReglasProgresion.Aplicar(config, Nivel, Experiencia, cantidad);
        Nivel = resultado.Nivel;
        Experiencia = resultado.Experiencia;
        return resultado.Subidas;
    }
}

public sealed class ConfigExperiencia
{
    public int Victoria { get; set; } = 50;
    public int Derrota { get; set; } = 15;
    public int PorTurno { get; set; } = 1;
    public int TopeTurnos { get; set; } = 20;
    public bool CaidosGanan { get; set; }
}

public sealed class ConfigNiveles
{
    public int Maximo { get; set; } = 10;
    public int CostoBase { get; set; } = 100;
}

public sealed class PerfilProgresion : NivelExperiencia
{
    public bool BonoBienvenida { get; set; }
    public List<string> Desbloqueos { get; set; } = new();
}

public sealed class ResultadoNodo
{
    public bool Exito { get; set; }
    public string Mensaje { get; set; } = "";
    public int SaldoOro { get; set; }
}

public sealed partial class TiendaModule
{
    [CloudCodeFunction("DesbloquearNodo")]
    public async Task<ResultadoNodo> DesbloquearNodo(IExecutionContext context, string idNodo)
    {
        RequirePlayer(context);
        var state = await LoadPlayerState(context);
        var saldo = CurrencyAmount(state.Balances, "ORO");
        var result = new ResultadoNodo { SaldoOro = saldo };
        var config = await LoadRemoteConfig<ConfigProgresion>(context, "progresion");
        var node = config?.Nodos?.FirstOrDefault(item => item.Id == idNodo);
        if (node == null || node.Costo < 0)
        {
            result.Mensaje = "El nodo no existe o no está disponible.";
            return result;
        }

        var unlocked = state.Profile.Desbloqueos ??= new List<string>();
        var missing = (node.Requiere ?? new List<string>()).Except(unlocked, StringComparer.Ordinal).ToArray();
        if (unlocked.Contains(node.Id, StringComparer.Ordinal))
            result.Mensaje = "El nodo ya está desbloqueado.";
        else if (missing.Length > 0)
            result.Mensaje = "Falta desbloquear antes: " + string.Join(", ", missing);
        else if (state.Profile.Nivel < node.NivelMinimo)
            result.Mensaje = $"Se requiere nivel de cuenta {node.NivelMinimo}.";
        else if (saldo < node.Costo)
            result.Mensaje = "Fondos insuficientes para desbloquear el nodo.";
        if (result.Mensaje.Length > 0) return result;

        AddCurrency(state.Balances, "ORO", -node.Costo);
        unlocked.Add(node.Id);
        try
        {
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(ProfileKey, state.Profile, state.WriteLocks)
            });
        }
        catch (ApiException error) when (StatusOf(error) == HttpStatusCode.Conflict)
        {
            result.Mensaje = "El estado cambió. Consulta el perfil y vuelve a intentar.";
            return result;
        }

        return new ResultadoNodo { Exito = true, Mensaje = "Nodo desbloqueado.", SaldoOro = saldo - node.Costo };
    }
}

public static class ReglasProgresion
{
    public static int CambioDeTrofeos(int actuales, bool victoria, int trofeosDelRival)
    {
        var saldo = Math.Max(0, actuales);
        var premio = Math.Max(0, trofeosDelRival);
        return victoria
            ? (int)Math.Min(int.MaxValue, (long)saldo + premio)
            : Math.Max(0, saldo - premio / 2);
    }
    public static PremioBotin? TirarBotin(ConfigBotin? config, int semilla)
    {
        var prizes = config?.Premios?.Where(prize => prize.Peso > 0 && prize.Cantidad >= 0
            && (prize.Cantidad == 0 || (!string.IsNullOrWhiteSpace(prize.Id) && prize.Tipo is "objeto" or "moneda")))
            .ToArray() ?? Array.Empty<PremioBotin>();
        var total = prizes.Sum(prize => (long)prize.Peso);
        if (total == 0) return null;
        var roll = new Random(semilla ^ 0x5EED).NextInt64(total);
        foreach (var prize in prizes)
        {
            roll -= prize.Peso;
            if (roll < 0) return prize.Cantidad == 0 ? null : prize;
        }
        return null;
    }
    public static int ExperienciaDelCombate(ConfigExperiencia config, bool victoria, int turnos)
    {
        var baseXp = Math.Max(0, victoria ? config.Victoria : config.Derrota);
        var turnosValidos = Math.Clamp(turnos, 0, Math.Max(0, config.TopeTurnos));
        return (int)Math.Min(int.MaxValue, baseXp + (long)Math.Max(0, config.PorTurno) * turnosValidos);
    }

    public static (int Nivel, int Experiencia, int Subidas) Aplicar(
        ConfigNiveles config, int nivel, int experiencia, int ganada)
    {
        var maximo = Math.Clamp(config.Maximo, 1, 100);
        var inicial = Math.Clamp(nivel, 1, maximo);
        nivel = inicial;
        var restante = (long)Math.Max(0, experiencia) + Math.Max(0, ganada);
        var costoBase = Math.Max(1, config.CostoBase);
        while (nivel < maximo)
        {
            var costo = (long)costoBase * nivel * nivel;
            if (restante < costo) break;
            restante -= costo;
            nivel++;
        }
        return (nivel, nivel == maximo ? 0 : (int)Math.Min(int.MaxValue, restante), nivel - inicial);
    }
}


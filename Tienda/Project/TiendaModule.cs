using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;
using Unity.Services.RemoteConfig.Model;

namespace Tienda;

/// <summary>Endpoints autoritativos de economía y combate para el módulo Tienda.</summary>
public sealed partial class TiendaModule
{
    private const string BalancesKey = "saldos";
    private const string InventoryKey = "inventario";
    private const string OperationsKey = "operaciones";
    private const string ProgressKey = "progreso";
    private const string ProfileKey = "perfil";
    private const string FightOperationsKey = "operaciones_combate";
    private const string LastFightKey = "ultimo_combate";
    private readonly IGameApiClient _api;
    private readonly ILogger<TiendaModule> _logger;

    public TiendaModule(IGameApiClient api, ILogger<TiendaModule> logger)
    {
        _api = api;
        _logger = logger;
    }

    [CloudCodeFunction("HoraDelServidor")]
    public object HoraDelServidor(IExecutionContext context) => new
    {
        horaUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
        entorno = context.EnvironmentId,
        playerId = context.PlayerId,
        version = "cloud2026-s14-v1"
    };

    /// <summary>
    /// El cliente solo puede elegir una oferta del catálogo e identificar su intento.
    /// Precio, saldo, jugador y premio se obtienen en el servidor.
    /// </summary>
    [CloudCodeFunction("ComprarHeroe")]
    public Task<ResultadoCompra> ComprarHeroe(
        IExecutionContext context, string idCompra, string idOperacion) =>
        Medir("ComprarHeroe", idOperacion, m => ComprarHeroeCore(context, idCompra, idOperacion, m), r => r.Aceptada);

    private async Task<ResultadoCompra> ComprarHeroeCore(
        IExecutionContext context, string idCompra, string idOperacion, MetricasOperacion metricas)
    {
        RequirePlayer(context);
        RequireOperationId(idOperacion);

        var state = await LoadPlayerState(context, metricas);
        var prior = state.Operations.Find(o => o.Id == idOperacion);
        if (prior != null)
        {
            if (prior.IdCompra is not null && prior.IdCompra != idCompra)
                return ResultadoCompra.Rechazo(idOperacion, "El identificador ya corresponde a otra compra.");
            var repeated = prior.Result.Clone();
            repeated.Repetida = true;
            return repeated;
        }

        metricas.LeerRemoteConfig();
        var config = await LoadRemoteConfigs(context, "catalogo_economia", "campana_evento");
        var catalog = config["catalogo_economia"]?.ToObject<CatalogoEconomia>();
        var campaign = CampanaVigente(config["campana_evento"]?.ToObject<CampanaEvento>(), DateTimeOffset.UtcNow);
        var offer = catalog?.Compras?.FirstOrDefault(c => c.Id == idCompra);
        if (offer == null)
            return ResultadoCompra.Rechazo(idOperacion, "La compra no existe en el catálogo.");
        if (offer.CuestaCantidad <= 0 || string.IsNullOrWhiteSpace(offer.CuestaMoneda) ||
            string.IsNullOrWhiteSpace(offer.EntregaItem))
            return ResultadoCompra.Rechazo(idOperacion, "La oferta del catálogo no es válida.");

        var balance = state.Balances.Monedas.FirstOrDefault(m => m.Id == offer.CuestaMoneda);
        var current = balance?.Cantidad ?? 0;
        var price = ReglasEvento.Precio(offer.CuestaCantidad, offer.EntregaItem, campaign);
        if (current < price)
            return new ResultadoCompra
            {
                IdOperacion = idOperacion, IdItem = offer.EntregaItem, Moneda = offer.CuestaMoneda,
                Precio = price, Faltante = price - current,
                Mensaje = $"Fondos insuficientes: tienes {current} {offer.CuestaMoneda} y cuesta {price}."
            };

        balance!.Cantidad -= price;
        var isHero = offer.EntregaItem.StartsWith("HEROE_", StringComparison.OrdinalIgnoreCase);
        if (!isHero)
            return ResultadoCompra.Rechazo(idOperacion, "ComprarHeroe solo acepta héroes incluidos en el catálogo.");
        var inventoryList = state.Inventory.Heroes;
        if (inventoryList.Contains(offer.EntregaItem, StringComparer.Ordinal))
            return ResultadoCompra.Rechazo(idOperacion, "El jugador ya posee este elemento.");
        for (var i = 0; i < Math.Max(1, offer.EntregaCantidad); i++)
            inventoryList.Add(offer.EntregaItem);

        var result = new ResultadoCompra
        {
            Aceptada = true,
            Repetida = false,
            IdOperacion = idOperacion,
            Mensaje = "Compra realizada.",
            SaldoResultante = balance.Cantidad,
            IdItem = offer.EntregaItem, Moneda = offer.CuestaMoneda, Precio = price
        };
        ReglasOperaciones.ConservarRecibo(state.Operations, new OperacionCompra
        {
            Id = idOperacion, IdCompra = idCompra, Result = result.Clone()
        });

        try
        {
            metricas.EscribirProtected();
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(InventoryKey, state.Inventory, state.WriteLocks),
                ProtectedItem(OperationsKey, state.Operations, state.WriteLocks)
            });
            return result;
        }
        catch (ApiException ex) when (StatusOf(ex) == HttpStatusCode.Conflict)
        {
            return ResultadoCompra.Rechazo(idOperacion, "El estado cambió en paralelo. Reintenta con el mismo idOperacion.");
        }
    }

    [CloudCodeFunction("ResolverCombate")]
    public Task<ResultadoCombate> ResolverCombate(
        IExecutionContext context, List<string> equipo, string idRival, string? idOperacion = null)
    {
        idOperacion ??= Guid.NewGuid().ToString("D");
        return Medir("ResolverCombate", idOperacion, m => ResolverCombateCore(context, equipo, idRival, idOperacion, m),
            r => r.Exito);
    }

    private async Task<ResultadoCombate> ResolverCombateCore(
        IExecutionContext context, List<string> equipo, string idRival, string idOperacion, MetricasOperacion metricas)
    {
        RequirePlayer(context);
        if (ReglasOperaciones.ErrorEquipo(equipo) is { } errorEquipo)
            throw new RechazoOperacion(errorEquipo);

        var state = await LoadPlayerState(context, metricas);
        RequireOperationId(idOperacion);
        var receipt = state.FightOperations.Find(fight => fight.Id == idOperacion);
        if (receipt != null)
        {
            if (receipt.Equipo is not null && (receipt.IdRival != idRival || !receipt.Equipo.SequenceEqual(equipo)))
                throw new RechazoOperacion("El identificador ya corresponde a otro combate.");
            var repeated = receipt.Result.Clone();
            repeated.Repetida = true;
            repeated.Mensaje = "Este combate ya se había resuelto: mismo resultado, sin volver a premiar.";
            repeated.SaldoResultante = CurrencyAmount(state.Balances, "ORO");
            return repeated;
        }

        foreach (var heroId in equipo)
            if (!state.Inventory.Heroes.Contains(heroId, StringComparer.Ordinal))
                throw new RechazoOperacion($"El jugador no posee el héroe {heroId}.");

        metricas.LeerRemoteConfig();
        var config = await LoadRemoteConfigs(context, "tabla_heroes", "rivales_npc", "progresion", "campana_evento");
        var heroTable = config["tabla_heroes"]?.ToObject<TablaHeroes>();
        var npcTable = config["rivales_npc"]?.ToObject<TablaRivales>();
        var ownTeam = equipo.Select(id => CreateHero(id, heroTable)).ToList();
        var npc = npcTable?.Rivales?.FirstOrDefault(n => n.Id == idRival);
        List<BattleHero> enemyTeam;
        int rewardGold;
        int rewardTrophies;
        int nivelRival;
        if (npc?.Equipo is { Count: > 0 })
        {
            enemyTeam = npc.Equipo.Select(CreateNpcHero).ToList();
            rewardGold = npc.RecompensaOro;
            rewardTrophies = npc.RecompensaTrofeos;
            nivelRival = npc.Nivel > 0 ? npc.Nivel : npc.Id == "guardia_real" ? 3 : npc.Id == "bandidos" ? 1 : 2;
        }
        else
        {
            if (string.Equals(context.PlayerId, idRival, StringComparison.Ordinal))
                return ResultadoCombate.Rechazo(idRival, "No puedes combatir contra tu propia defensa.");
            metricas.LeerCloudSave();
            var rival = await LoadDefense(context, idRival);
            if (rival == null)
                return ResultadoCombate.Rechazo(idRival, "El rival no existe o no publicó una defensa.");
            if (rival.Equipo == null || rival.Equipo.Count == 0)
                return ResultadoCombate.Rechazo(idRival, "El rival tiene la defensa vacía: no se puede atacar.");
            if (rival.Equipo.Count > 3 || rival.Equipo.Any(string.IsNullOrWhiteSpace)
                || rival.Equipo.Distinct(StringComparer.Ordinal).Count() != rival.Equipo.Count)
                return ResultadoCombate.Rechazo(idRival, "La defensa del rival contiene un equipo inválido.");
            var protectedInventory = await _api.CloudSaveData.GetProtectedItemsAsync(
                context, context.ServiceToken, context.ProjectId, idRival, new List<string> { InventoryKey });
            var inventory = FromValue<InventarioJugador>(protectedInventory.Data.Results.FirstOrDefault()?.Value);
            foreach (var heroId in rival.Equipo)
                if (inventory?.Heroes?.Contains(heroId, StringComparer.Ordinal) != true)
                    return ResultadoCombate.Rechazo(idRival, $"El rival declara {heroId}, que no está en su inventario.");
            if (npcTable?.Pvp == null)
                return ResultadoCombate.Rechazo(idRival, "Falta configurar los premios de combate PvP.");
            enemyTeam = rival.Equipo.Select(id =>
            {
                var hero = CreateHero(id, heroTable);
                hero.Id = "rival:" + hero.Id;
                return hero;
            }).ToList();
            rewardGold = npcTable.Pvp.RecompensaOro;
            rewardTrophies = npcTable.Pvp.RecompensaTrofeos;
            nivelRival = rival.NivelCuenta;
        }
        var campaign = CampanaVigente(config["campana_evento"]?.ToObject<CampanaEvento>(), DateTimeOffset.UtcNow);
        foreach (var hero in ownTeam) hero.Ataque = ReglasEvento.Ataque(hero.Ataque, campaign);
        var seed = Random.Shared.Next(1, int.MaxValue);
        var fight = SimuladorCombate.Simular(ownTeam, enemyTeam, seed);
        var progression = config["progresion"]?.ToObject<ConfigProgresion>() ?? new ConfigProgresion();
        var experience = ReglasProgresion.ExperienciaDelCombate(progression.Experiencia, fight.Victoria, fight.Turnos);
        state.Profile.Ganar(progression.Niveles, experience);
        state.Inventory.ProgresionHeroes ??= new Dictionary<string, NivelExperiencia>();
        var leveledHeroes = new List<string>();
        foreach (var hero in ownTeam)
        {
            if (!progression.Experiencia.CaidosGanan && !fight.Supervivientes.Contains(hero.Id)) continue;
            if (!state.Inventory.ProgresionHeroes.TryGetValue(hero.Id, out var heroProgress))
            {
                heroProgress = new NivelExperiencia();
                state.Inventory.ProgresionHeroes[hero.Id] = heroProgress;
            }
            if (heroProgress.Ganar(progression.Niveles, experience) > 0)
                leveledHeroes.Add(hero.Id);
        }
        var reward = fight.Victoria ? rewardGold : 0;
        var loot = fight.Victoria ? ReglasProgresion.TirarBotin(ReglasEvento.Botin(progression.Botin, campaign), seed) : null;
        var progress = state.Progress ?? new ProgresoJugador();
        if (fight.Victoria)
        {
            AddCurrency(state.Balances, "ORO", reward);
            if (loot?.Tipo == "moneda") AddCurrency(state.Balances, loot.Id, loot.Cantidad);
            if (loot?.Tipo == "objeto")
                for (var i = 0; i < loot.Cantidad; i++) state.Inventory.Objetos.Add(loot.Id);
            progress.Ganados++;
        }
        else
        {
            progress.Perdidos++;
        }

        progress.Trofeos = ReglasProgresion.CambioDeTrofeos(progress.Trofeos, fight.Victoria, rewardTrophies);
        var result = new ResultadoCombate
        {
            Botin = loot,
            ExperienciaGanada = experience,
            NivelCuenta = state.Profile.Nivel,
            NivelRival = nivelRival,
            HeroesQueSubieron = leveledHeroes,
            Semilla = seed,
            IdRival = idRival,
            EquipoPropio = ownTeam,
            EquipoRival = enemyTeam,
            Victoria = fight.Victoria,
            Turnos = fight.Turnos,
            BattleLog = fight.BattleLog,
            RecompensaOro = reward,
            SaldoResultante = CurrencyAmount(state.Balances, "ORO"),
            Repeticion = false,
            FechaUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
        };
        ReglasOperaciones.ConservarRecibo(state.FightOperations, new OperacionCombate
        {
            Id = idOperacion, IdRival = idRival, Equipo = equipo.ToList(), Result = result.Clone()
        });
        var snapshot = new CombateGuardado
        {
            Semilla = seed,
            IdRival = idRival,
            EquipoPropio = ownTeam,
            EquipoRival = enemyTeam,
            Resultado = result.Clone()
        };
        try
        {
            metricas.EscribirProtected();
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(ProgressKey, progress, state.WriteLocks),
                ProtectedItem(InventoryKey, state.Inventory, state.WriteLocks),
                ProtectedItem(ProfileKey, state.Profile, state.WriteLocks),
                ProtectedItem(LastFightKey, snapshot, state.WriteLocks),
                ProtectedItem(FightOperationsKey, state.FightOperations, state.WriteLocks)
            });
            metricas.PublicarRanking();
            result.PuestoEnRanking = await PublicarTrofeosAsync(context, progress.Trofeos);
            return result;
        }
        catch (ApiException ex) when (StatusOf(ex) == HttpStatusCode.Conflict)
        {
            throw new RechazoOperacion("El estado cambió durante el combate. Vuelve a consultar antes de iniciar otro.");
        }
    }

    [CloudCodeFunction("RepetirCombate")]
    public async Task<ResultadoCombate> RepetirCombate(IExecutionContext context)
    {
        RequirePlayer(context);
        var saved = await ReadProtected<CombateGuardado>(context, LastFightKey);
        if (saved?.Resultado == null || saved.EquipoPropio == null || saved.EquipoRival == null)
            throw new Exception("Todavía no hay un combate para repetir.");
        var replay = SimuladorCombate.Simular(saved.EquipoPropio, saved.EquipoRival, saved.Semilla);
        var result = saved.Resultado.Clone();
        result.BattleLog = replay.BattleLog;
        result.Turnos = replay.Turnos;
        result.Victoria = replay.Victoria;
        result.RecompensaOro = 0;
        result.SaldoResultante = CurrencyAmount((await LoadPlayerState(context)).Balances, "ORO");
        result.Repeticion = true;
        return result;
    }

    private async Task<PlayerState> LoadPlayerState(IExecutionContext context, MetricasOperacion? metricas = null)
    {
        metricas?.LeerCloudSave();
        var response = await _api.CloudSaveData.GetProtectedItemsAsync(
            context, context.ServiceToken, context.ProjectId, context.PlayerId!,
            new List<string> { BalancesKey, InventoryKey, OperationsKey, ProgressKey, FightOperationsKey, ProfileKey, LastFightKey });
        var state = new PlayerState();
        foreach (var item in response.Data.Results ?? new List<Item>())
        {
            state.WriteLocks[item.Key] = item.WriteLock;
            switch (item.Key)
            {
                case BalancesKey: state.Balances = FromValue<SaldosJugador>(item.Value) ?? new SaldosJugador(); state.HasBalances = true; break;
                case InventoryKey: state.Inventory = FromValue<InventarioJugador>(item.Value) ?? new InventarioJugador(); state.HasInventory = true; break;
                case OperationsKey: state.Operations = FromValue<List<OperacionCompra>>(item.Value) ?? new List<OperacionCompra>(); break;
                case FightOperationsKey: state.FightOperations = FromValue<List<OperacionCombate>>(item.Value) ?? new(); break;
                case ProgressKey: state.Progress = FromValue<ProgresoJugador>(item.Value); break;
                case ProfileKey: state.Profile = FromValue<PerfilProgresion>(item.Value) ?? new PerfilProgresion(); break;
            }
        }

        // Only protected data can determine the starting state of a server-authoritative player.
        if (!state.HasBalances)
        {
            metricas?.LeerRemoteConfig();
            state.Balances = await InitialBalances(context);
        }
        if (!state.HasInventory) state.Inventory = new InventarioJugador();
        state.Balances.Monedas ??= new List<MonedaSaldo>();
        state.Inventory.Heroes ??= new List<string>();
        state.Inventory.Objetos ??= new List<string>();
        state.Operations ??= new List<OperacionCompra>();
        return state;
    }

    private async Task<SaldosJugador> InitialBalances(IExecutionContext context)
    {
        var catalog = await LoadRemoteConfig<CatalogoEconomia>(context, "catalogo_economia");
        return new SaldosJugador
        {
            Monedas = catalog?.Monedas?.Select(m => new MonedaSaldo { Id = m.Id, Cantidad = m.Inicial }).ToList()
                       ?? new List<MonedaSaldo>()
        };
    }

    private async Task<T?> LoadRemoteConfig<T>(IExecutionContext context, string key) where T : class
    {
        var values = await LoadRemoteConfigs(context, key);
        return values.TryGetValue(key, out var token) ? token?.ToObject<T>() : null;
    }

    private Task<Dictionary<string, JToken?>> LoadRemoteConfigs(IExecutionContext context, params string[] keys) => LoadRemoteConfigs(context, null, keys);

    private async Task<Dictionary<string, JToken?>> LoadRemoteConfigs(IExecutionContext context, bool? nuevo, params string[] keys)
    {
        var response = nuevo.HasValue
            ? await _api.RemoteConfigSettings.AssignSettingsAsync(context, context.AccessToken,
                new SettingsDeliveryRequest(projectId: context.ProjectId, userId: context.PlayerId!,
                    environmentId: context.EnvironmentId, customUserId: context.PlayerId!, key: keys.ToList(),
                    attributes: new RequestAttributes(unity: new UnityAttributes(), app: new Dictionary<string, string>(),
                        user: new Dictionary<string, string> { ["nuevo"] = nuevo.Value ? "true" : "false" })))
            : await _api.RemoteConfigSettings.AssignSettingsGetAsync(
                context, context.AccessToken, context.ProjectId, context.EnvironmentId, null!, keys.ToList());
        var settings = response.Data?.Configs?.Settings;
        return keys.ToDictionary(k => k, k => settings != null && settings.TryGetValue(k, out var value)
            ? value is JToken token ? token : JToken.FromObject(value)
            : null);
    }

    private async Task<T?> ReadProtected<T>(IExecutionContext context, string key) where T : class
    {
        var result = await _api.CloudSaveData.GetProtectedItemsAsync(
            context, context.ServiceToken, context.ProjectId, context.PlayerId!, new List<string> { key });
        var item = result.Data.Results?.FirstOrDefault(i => i.Key == key);
        return item?.Value == null ? null : FromValue<T>(item.Value);
    }

    private async Task SaveProtectedBatch(IExecutionContext context, IEnumerable<SetItemBody> items)
    {
        var body = new SetItemBatchBody(items.ToList());
        await _api.CloudSaveData.SetProtectedItemBatchAsync(
            context, context.ServiceToken, context.ProjectId, context.PlayerId!, body);
    }

    private static SetItemBody ProtectedItem<T>(string key, T value, Dictionary<string, string?> locks) =>
        new(key, JToken.FromObject(value!), locks.TryGetValue(key, out var writeLock) ? writeLock! : null!);

    private static T? FromValue<T>(object? value) where T : class
    {
        if (value == null) return null;
        if (value is JToken token) return token.ToObject<T>();
        if (value is string text) return JsonConvert.DeserializeObject<T>(text);
        return JToken.FromObject(value).ToObject<T>();
    }

    private static BattleHero CreateHero(string inventoryId, TablaHeroes? table)
    {
        var id = inventoryId.StartsWith("HEROE_", StringComparison.OrdinalIgnoreCase)
            ? inventoryId.Substring("HEROE_".Length).ToLowerInvariant()
            : inventoryId.ToLowerInvariant();
        var stats = table?.Heroes?.FirstOrDefault(h => h.Id == id);
        if (stats == null) throw new Exception($"No hay estadísticas para {inventoryId} en tabla_heroes.");
        return new BattleHero { Id = inventoryId, Vida = stats.Vida, VidaRestante = stats.Vida,
            Ataque = stats.Ataque, Defensa = stats.Defensa, Velocidad = stats.Velocidad };
    }

    private static BattleHero CreateNpcHero(HeroeEstadisticas stats)
    {
        if (stats == null || stats.Vida <= 0)
            throw new Exception("La configuración del rival contiene un combatiente no válido.");
        return new BattleHero { Id = stats.Id, Vida = stats.Vida, VidaRestante = stats.Vida,
            Ataque = stats.Ataque, Defensa = stats.Defensa, Velocidad = stats.Velocidad };
    }

    private static void AddCurrency(SaldosJugador balances, string id, int amount)
    {
        var currency = balances.Monedas.FirstOrDefault(m => m.Id == id);
        if (currency == null)
        {
            currency = new MonedaSaldo { Id = id, Cantidad = 0 };
            balances.Monedas.Add(currency);
        }
        currency.Cantidad = checked(currency.Cantidad + amount);
    }

    private static int CurrencyAmount(SaldosJugador balances, string id) =>
        balances.Monedas.FirstOrDefault(m => m.Id == id)?.Cantidad ?? 0;

    private static void RequirePlayer(IExecutionContext context)
    {
        if (string.IsNullOrWhiteSpace(context.PlayerId))
            throw new RechazoOperacion("Se requiere una sesión de jugador autenticada.");
    }

    private static void RequireOperationId(string id)
    {
        if (!Guid.TryParse(id, out _)) throw new RechazoOperacion("idOperacion debe ser un GUID válido.");
    }

    private static HttpStatusCode? StatusOf(ApiException exception) => exception.Response?.StatusCode;

    private sealed class OperacionCombate
    {
        public string? IdRival { get; set; }
        public List<string>? Equipo { get; set; }
        public string Id { get; set; } = "";
        public ResultadoCombate Result { get; set; } = new();
    }

    private sealed class PlayerState
    {
        public PerfilProgresion Profile = new();
        public SaldosJugador Balances = new();
        public InventarioJugador Inventory = new();
        public bool HasBalances;
        public bool HasInventory;
        public List<OperacionCompra> Operations = new();
        public List<OperacionCombate> FightOperations = new();
        public ProgresoJugador? Progress;
        public Dictionary<string, string?> WriteLocks = new();
    }
}

public sealed class ResultadoCompra
{
    public bool Aceptada { get; set; }
    public bool Repetida { get; set; }
    public string IdOperacion { get; set; } = "";
    public string Mensaje { get; set; } = "";
    public string IdItem { get; set; } = "";
    public int SaldoResultante { get; set; }
    public string Moneda { get; set; } = "";
    public int Precio { get; set; }
    public int Faltante { get; set; }
    public static ResultadoCompra Rechazo(string operationId, string message) =>
        new() { Aceptada = false, Repetida = false, IdOperacion = operationId, Mensaje = message };
    public ResultadoCompra Clone() => (ResultadoCompra)MemberwiseClone();
}

public sealed class OperacionCompra { public string? IdCompra { get; set; } public string Id { get; set; } = ""; public ResultadoCompra Result { get; set; } = new(); }
public sealed class CatalogoEconomia { public List<MonedaCatalogo>? Monedas { get; set; } public List<OfertaCompra>? Compras { get; set; } }
public sealed class MonedaCatalogo { public string Id { get; set; } = ""; public int Inicial { get; set; } }
public sealed class OfertaCompra
{
    public string Id { get; set; } = ""; public string CuestaMoneda { get; set; } = "";
    public int CuestaCantidad { get; set; } public string EntregaItem { get; set; } = "";
    public int EntregaCantidad { get; set; } = 1;
}
public sealed class SaldosJugador { public int Version { get; set; } = 1; public List<MonedaSaldo> Monedas { get; set; } = new(); }
public sealed class MonedaSaldo { public string Id { get; set; } = ""; public int Cantidad { get; set; } }
public sealed class InventarioJugador
{
    public int Version { get; set; } = 1;
    public List<string> Objetos { get; set; } = new();
    public List<string> Heroes { get; set; } = new();
    public Dictionary<string, NivelExperiencia> ProgresionHeroes { get; set; } = new();
}
public sealed class TablaHeroes { public List<HeroeEstadisticas>? Heroes { get; set; } }
public sealed class HeroeEstadisticas
{
    public string Id { get; set; } = ""; public int Vida { get; set; }
    public int Ataque { get; set; } public int Defensa { get; set; } public int Velocidad { get; set; }
}
public sealed class TablaRivales
{
    public List<RivalNpc>? Rivales { get; set; }
    public RivalNpc? Pvp { get; set; }
}
public sealed class RivalNpc
{
    public int Nivel { get; set; }
    public string Id { get; set; } = ""; public string Nombre { get; set; } = "";
    public List<HeroeEstadisticas>? Equipo { get; set; } public int RecompensaOro { get; set; } public int RecompensaTrofeos { get; set; }
}
public sealed class ProgresoJugador { public int Ganados { get; set; } public int Perdidos { get; set; } public int Trofeos { get; set; } }

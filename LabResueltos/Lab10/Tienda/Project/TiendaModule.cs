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
    private const int MaxOperations = 20;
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
        playerId = context.PlayerId
    };

    /// <summary>
    /// El cliente solo puede elegir una oferta del catálogo e identificar su intento.
    /// Precio, saldo, jugador y premio se obtienen en el servidor.
    /// </summary>
    [CloudCodeFunction("ComprarHeroe")]
    public async Task<ResultadoCompra> ComprarHeroe(
        IExecutionContext context, string idCompra, string idOperacion)
    {
        RequirePlayer(context);
        RequireOperationId(idOperacion);

        var state = await LoadPlayerState(context);
        var prior = state.Operations.Find(o => o.Id == idOperacion);
        if (prior != null)
        {
            prior.Result.Repetida = true;
            return prior.Result;
        }

        var catalog = await LoadRemoteConfig<CatalogoEconomia>(context, "catalogo_economia");
        var offer = catalog?.Compras?.FirstOrDefault(c => c.Id == idCompra);
        if (offer == null)
            return ResultadoCompra.Rechazo(idOperacion, "La compra no existe en el catálogo.");
        if (offer.CuestaCantidad <= 0 || string.IsNullOrWhiteSpace(offer.CuestaMoneda) ||
            string.IsNullOrWhiteSpace(offer.EntregaItem))
            return ResultadoCompra.Rechazo(idOperacion, "La oferta del catálogo no es válida.");

        var balance = state.Balances.Monedas.FirstOrDefault(m => m.Id == offer.CuestaMoneda);
        var current = balance?.Cantidad ?? 0;
        if (current < offer.CuestaCantidad)
            return ResultadoCompra.Rechazo(idOperacion,
                $"Fondos insuficientes: tienes {current} {offer.CuestaMoneda} y cuesta {offer.CuestaCantidad}.");

        balance!.Cantidad -= offer.CuestaCantidad;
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
            IdItem = offer.EntregaItem
        };
        state.Operations.Add(new OperacionCompra { Id = idOperacion, Result = result.Clone() });
        if (state.Operations.Count > MaxOperations)
            state.Operations.RemoveRange(0, state.Operations.Count - MaxOperations);

        try
        {
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(InventoryKey, state.Inventory, state.WriteLocks),
                ProtectedItem(OperationsKey, state.Operations, state.WriteLocks)
            });
            _logger.LogInformation("Compra {Compra} aplicada al jugador {PlayerId}", idCompra, context.PlayerId);
            return result;
        }
        catch (ApiException ex) when (StatusOf(ex) == HttpStatusCode.Conflict)
        {
            return ResultadoCompra.Rechazo(idOperacion, "El estado cambió en paralelo. Reintenta con el mismo idOperacion.");
        }
    }

    [CloudCodeFunction("ResolverCombate")]
    public async Task<ResultadoCombate> ResolverCombate(
        IExecutionContext context, List<string> equipo, string idRival, string? idOperacion = null)
    {
        RequirePlayer(context);
        if (equipo == null || equipo.Count is < 1 or > 3)
            throw new Exception("El equipo debe contener entre uno y tres héroes.");
        if (equipo.Any(string.IsNullOrWhiteSpace) || equipo.Distinct(StringComparer.Ordinal).Count() != equipo.Count)
            throw new Exception("El equipo contiene identificadores vacíos o repetidos.");

        var state = await LoadPlayerState(context);
        idOperacion ??= Guid.NewGuid().ToString("D");
        RequireOperationId(idOperacion);
        var receipt = state.FightOperations.Find(fight => fight.Id == idOperacion);
        if (receipt != null)
        {
            var repeated = receipt.Result.Clone();
            repeated.Repetida = true;
            repeated.Mensaje = "Este combate ya se había resuelto: mismo resultado, sin volver a premiar.";
            repeated.SaldoResultante = CurrencyAmount(state.Balances, "ORO");
            return repeated;
        }

        foreach (var heroId in equipo)
            if (!state.Inventory.Heroes.Contains(heroId, StringComparer.Ordinal))
                throw new Exception($"El jugador no posee el héroe {heroId}.");

        var config = await LoadRemoteConfigs(context, "tabla_heroes", "rivales_npc", "progresion");
        var heroTable = config["tabla_heroes"]?.ToObject<TablaHeroes>();
        var npcTable = config["rivales_npc"]?.ToObject<TablaRivales>();
        var ownTeam = equipo.Select(id => CreateHero(id, heroTable)).ToList();
        var npc = npcTable?.Rivales?.FirstOrDefault(n => n.Id == idRival);
        List<BattleHero> enemyTeam;
        int rewardGold;
        int rewardTrophies;
        if (npc?.Equipo is { Count: > 0 })
        {
            enemyTeam = npc.Equipo.Select(CreateNpcHero).ToList();
            rewardGold = npc.RecompensaOro;
            rewardTrophies = npc.RecompensaTrofeos;
        }
        else
        {
            if (string.Equals(context.PlayerId, idRival, StringComparison.Ordinal))
                return ResultadoCombate.Rechazo(idRival, "No puedes combatir contra tu propia defensa.");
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
        }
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
        var loot = fight.Victoria ? ReglasProgresion.TirarBotin(progression.Botin, seed) : null;
        var progress = state.Progress ?? new ProgresoJugador();
        if (fight.Victoria)
        {
            AddCurrency(state.Balances, "ORO", reward);
            if (loot?.Tipo == "moneda") AddCurrency(state.Balances, loot.Id, loot.Cantidad);
            if (loot?.Tipo == "objeto")
                for (var i = 0; i < loot.Cantidad; i++) state.Inventory.Objetos.Add(loot.Id);
            progress.Ganados++;
            progress.Trofeos += rewardTrophies;
        }
        else
        {
            progress.Perdidos++;
            progress.Trofeos = Math.Max(0, progress.Trofeos - rewardTrophies / 2);
        }

        var result = new ResultadoCombate
        {
            Botin = loot,
            ExperienciaGanada = experience,
            NivelCuenta = state.Profile.Nivel,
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
        state.FightOperations.Add(new OperacionCombate { Id = idOperacion, Result = result.Clone() });
        if (state.FightOperations.Count > MaxOperations)
            state.FightOperations.RemoveAt(0);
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
            await SaveProtectedBatch(context, new[]
            {
                ProtectedItem(BalancesKey, state.Balances, state.WriteLocks),
                ProtectedItem(ProgressKey, progress, state.WriteLocks),
                ProtectedItem(InventoryKey, state.Inventory, state.WriteLocks),
                ProtectedItem(ProfileKey, state.Profile, state.WriteLocks),
                ProtectedItem(LastFightKey, snapshot, state.WriteLocks),
                ProtectedItem(FightOperationsKey, state.FightOperations, state.WriteLocks)
            });
            _logger.LogInformation("Combate {Rival} resuelto para {PlayerId}; victoria={Victoria}", idRival, context.PlayerId, fight.Victoria);
            return result;
        }
        catch (ApiException ex) when (StatusOf(ex) == HttpStatusCode.Conflict)
        {
            throw new Exception("El estado cambió durante el combate. Vuelve a consultar antes de iniciar otro.");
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

    private async Task<PlayerState> LoadPlayerState(IExecutionContext context)
    {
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
        if (!state.HasBalances) state.Balances = await InitialBalances(context);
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

    private async Task<Dictionary<string, JToken?>> LoadRemoteConfigs(IExecutionContext context, params string[] keys)
    {
        var response = await _api.RemoteConfigSettings.AssignSettingsGetAsync(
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
            throw new Exception("Se requiere una sesión de jugador autenticada.");
    }

    private static void RequireOperationId(string id)
    {
        if (!Guid.TryParse(id, out _)) throw new Exception("idOperacion debe ser un GUID válido.");
    }

    private static HttpStatusCode? StatusOf(ApiException exception) => exception.Response?.StatusCode;

    private sealed class OperacionCombate
    {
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
    public static ResultadoCompra Rechazo(string operationId, string message) =>
        new() { Aceptada = false, Repetida = false, IdOperacion = operationId, Mensaje = message };
    public ResultadoCompra Clone() => (ResultadoCompra)MemberwiseClone();
}

public sealed class OperacionCompra { public string Id { get; set; } = ""; public ResultadoCompra Result { get; set; } = new(); }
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
    public string Id { get; set; } = ""; public string Nombre { get; set; } = "";
    public List<HeroeEstadisticas>? Equipo { get; set; } public int RecompensaOro { get; set; } public int RecompensaTrofeos { get; set; }
}
public sealed class ProgresoJugador { public int Ganados { get; set; } public int Perdidos { get; set; } public int Trofeos { get; set; } }

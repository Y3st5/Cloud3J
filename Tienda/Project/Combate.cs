using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Tienda;

public sealed class BattleHero
{
    public string Id { get; set; } = ""; public int Vida { get; set; } public int VidaRestante { get; set; }
    public int Ataque { get; set; } public int Defensa { get; set; } public int Velocidad { get; set; }
}
public sealed class AccionCombate
{
    public int Turno { get; set; } public string Atacante { get; set; } = "";
    public string Objetivo { get; set; } = ""; public int Dano { get; set; } public int VidaRestante { get; set; }
}
public sealed class SimulacionCombate
{
    public HashSet<string> Supervivientes { get; set; } = new();
    public bool Victoria { get; set; } public int Turnos { get; set; }
    public List<AccionCombate> BattleLog { get; set; } = new();
}
public sealed class ResultadoCombate
{
    public int PuestoEnRanking { get; set; }
    public PremioBotin? Botin { get; set; }
    public int ExperienciaGanada { get; set; }
    public int NivelCuenta { get; set; }
    public int NivelRival { get; set; }
    public List<string> HeroesQueSubieron { get; set; } = new();
    public bool Repetida { get; set; }
    public bool Exito { get; set; } = true;
    public string Mensaje { get; set; } = "";
    public int Semilla { get; set; } public string IdRival { get; set; } = "";
    public List<BattleHero> EquipoPropio { get; set; } = new(); public List<BattleHero> EquipoRival { get; set; } = new();
    public bool Victoria { get; set; } public int Turnos { get; set; }
    public List<AccionCombate> BattleLog { get; set; } = new(); public int RecompensaOro { get; set; }
    public int SaldoResultante { get; set; } public bool Repeticion { get; set; } public string FechaUtc { get; set; } = "";
    public ResultadoCombate Clone() => JsonConvert.DeserializeObject<ResultadoCombate>(JsonConvert.SerializeObject(this))!;
    public static ResultadoCombate Rechazo(string idRival, string mensaje) =>
        new() { Exito = false, IdRival = idRival, Mensaje = mensaje };
}
public sealed class CombateGuardado
{
    public int Semilla { get; set; } public string IdRival { get; set; } = "";
    public List<BattleHero> EquipoPropio { get; set; } = new(); public List<BattleHero> EquipoRival { get; set; } = new();
    public ResultadoCombate Resultado { get; set; } = new();
}

/// <summary>Simulación pura y reproducible: sus argumentos nunca se mutan.</summary>
public static class SimuladorCombate
{
    public const int MaxTurnos = 100;

    public static SimulacionCombate Simular(
        IReadOnlyList<BattleHero> ownInput, IReadOnlyList<BattleHero> enemyInput, int seed)
    {
        var own = ownInput.Select(Clone).ToList();
        var enemy = enemyInput.Select(Clone).ToList();
        var random = new Random(seed);
        var log = new List<AccionCombate>();
        var turn = 0;
        while (turn < MaxTurnos && own.Any(IsAlive) && enemy.Any(IsAlive))
        {
            turn++;
            var order = own.Where(IsAlive).Concat(enemy.Where(IsAlive))
                .OrderByDescending(h => h.Velocidad).ToList(); // LINQ ordering is stable for ties.
            foreach (var attacker in order)
            {
                if (!IsAlive(attacker)) continue;
                var attackerIsOwn = own.Contains(attacker);
                var targets = (attackerIsOwn ? enemy : own).Where(IsAlive).ToList();
                if (targets.Count == 0) break;
                var target = targets[random.Next(targets.Count)];
                var damage = Math.Max(1, attacker.Ataque + random.Next(-2, 3) - target.Defensa);
                target.VidaRestante = Math.Max(0, target.VidaRestante - damage);
                log.Add(new AccionCombate
                {
                    Turno = turn, Atacante = attacker.Id, Objetivo = target.Id,
                    Dano = damage, VidaRestante = target.VidaRestante
                });
                if (!own.Any(IsAlive) || !enemy.Any(IsAlive)) break;
            }
        }
        var survivors = own.Where(IsAlive).Select(hero => hero.Id).ToHashSet(StringComparer.Ordinal);
        return new SimulacionCombate
        {
            Victoria = survivors.Count > 0 && !enemy.Any(IsAlive),
            Turnos = turn,
            BattleLog = log,
            Supervivientes = survivors
        };
    }

    private static bool IsAlive(BattleHero hero) => hero.VidaRestante > 0;
    private static BattleHero Clone(BattleHero hero) => new()
    {
        Id = hero.Id, Vida = hero.Vida, VidaRestante = hero.VidaRestante,
        Ataque = hero.Ataque, Defensa = hero.Defensa, Velocidad = hero.Velocidad
    };
}

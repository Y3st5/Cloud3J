using System.Collections.Generic;
using System.Linq;
using Tienda;

namespace TestProject;

public class CombatSimulationTests
{
    [Test]
    public void SameSeedAndTeamsProduceTheSameLog()
    {
        var first = SimuladorCombate.Simular(OwnTeam(), EnemyTeam(), 856593371);
        var second = SimuladorCombate.Simular(OwnTeam(), EnemyTeam(), 856593371);
        Assert.That(first.Victoria, Is.EqualTo(second.Victoria));
        Assert.That(first.Turnos, Is.EqualTo(second.Turnos));
        Assert.That(first.BattleLog.Count, Is.EqualTo(second.BattleLog.Count));
        for (var i = 0; i < first.BattleLog.Count; i++)
        {
            Assert.That(first.BattleLog[i].Turno, Is.EqualTo(second.BattleLog[i].Turno));
            Assert.That(first.BattleLog[i].Atacante, Is.EqualTo(second.BattleLog[i].Atacante));
            Assert.That(first.BattleLog[i].Objetivo, Is.EqualTo(second.BattleLog[i].Objetivo));
            Assert.That(first.BattleLog[i].Dano, Is.EqualTo(second.BattleLog[i].Dano));
            Assert.That(first.BattleLog[i].VidaRestante, Is.EqualTo(second.BattleLog[i].VidaRestante));
        }
    }

    [Test]
    public void SimulationDoesNotMutateTheInputTeams()
    {
        var own = OwnTeam();
        var enemy = EnemyTeam();
        SimuladorCombate.Simular(own, enemy, 17);
        Assert.That(own.All(h => h.VidaRestante == h.Vida), Is.True);
        Assert.That(enemy.All(h => h.VidaRestante == h.Vida), Is.True);
    }

    [Test]
    public void EveryAttackDealsAtLeastOneDamage()
    {
        var attacker = new BattleHero { Id = "slow", Vida = 10, VidaRestante = 10, Ataque = 0, Defensa = 100, Velocidad = 2 };
        var defender = new BattleHero { Id = "target", Vida = 1000, VidaRestante = 1000, Ataque = 0, Defensa = 0, Velocidad = 1 };
        var fight = SimuladorCombate.Simular(new[] { attacker }, new[] { defender }, 4);
        Assert.That(fight.BattleLog.Count, Is.GreaterThan(0));
        Assert.That(fight.BattleLog.All(a => a.Dano >= 1), Is.True);
    }

    [Test]
    public void DamageStaysWithinTheSeededRandomRange()
    {
        var attacker = new BattleHero { Id = "attacker", Vida = 100, VidaRestante = 100, Ataque = 12, Defensa = 0, Velocidad = 2 };
        var defender = new BattleHero { Id = "defender", Vida = 1000, VidaRestante = 1000, Ataque = 1, Defensa = 4, Velocidad = 1 };
        var fight = SimuladorCombate.Simular(new[] { attacker }, new[] { defender }, 856593371);
        Assert.That(fight.BattleLog.Any(a => a.Atacante == "attacker"), Is.True);
        Assert.That(fight.BattleLog.All(a => a.Atacante != "attacker" || (a.Dano >= 6 && a.Dano <= 10)), Is.True);
    }

    [Test]
    public void TurnOrderUsesStableSpeedOrdering()
    {
        var own = new[]
        {
            new BattleHero { Id = "first", Vida = 30, VidaRestante = 30, Ataque = 1, Defensa = 0, Velocidad = 20 },
            new BattleHero { Id = "second", Vida = 30, VidaRestante = 30, Ataque = 1, Defensa = 0, Velocidad = 20 }
        };
        var enemy = new[] { new BattleHero { Id = "enemy", Vida = 500, VidaRestante = 500, Ataque = 1, Defensa = 0, Velocidad = 1 } };
        var fight = SimuladorCombate.Simular(own, enemy, 123);
        Assert.That(fight.BattleLog[0].Atacante, Is.EqualTo("first"));
        Assert.That(fight.BattleLog[1].Atacante, Is.EqualTo("second"));
    }

    [Test]
    public void FightStopsAtTheTurnLimit()
    {
        var own = new[] { new BattleHero { Id = "tank-a", Vida = 10000, VidaRestante = 10000, Ataque = 1, Defensa = 100, Velocidad = 1 } };
        var enemy = new[] { new BattleHero { Id = "tank-b", Vida = 10000, VidaRestante = 10000, Ataque = 1, Defensa = 100, Velocidad = 1 } };
        var fight = SimuladorCombate.Simular(own, enemy, 1);
        Assert.That(fight.Turnos, Is.EqualTo(SimuladorCombate.MaxTurnos));
        Assert.That(fight.Victoria, Is.False);
    }

    [Test]
    public void RejectedPurchaseIsControlledAndDoesNotClaimSuccess()
    {
        var result = ResultadoCompra.Rechazo("00000000-0000-0000-0000-000000000001", "Fondos insuficientes.");
        Assert.That(result.Aceptada, Is.False);
        Assert.That(result.Repetida, Is.False);
        Assert.That(result.Mensaje, Is.EqualTo("Fondos insuficientes."));
    }

    private static List<BattleHero> OwnTeam() => new()
    {
        new BattleHero { Id = "HEROE_GUERRERO", Vida = 120, VidaRestante = 120, Ataque = 20, Defensa = 7, Velocidad = 9 },
        new BattleHero { Id = "HEROE_ARQUERA", Vida = 90, VidaRestante = 90, Ataque = 18, Defensa = 4, Velocidad = 12 }
    };

    private static List<BattleHero> EnemyTeam() => new()
    {
        new BattleHero { Id = "NPC_BANDIDO", Vida = 100, VidaRestante = 100, Ataque = 14, Defensa = 5, Velocidad = 8 }
    };
}

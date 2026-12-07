using System.Linq;
using Tienda;

namespace TestProject;

public class CombatOutcomeTests
{
    [TestCase(20, 10, true)]
    [TestCase(10, 20, false)]
    public void FasterHeroWinsWhenEitherCanDefeatTheOtherInOneHit(
        int ownSpeed, int enemySpeed, bool expectedVictory)
    {
        var fight = SimuladorCombate.Simular(
            new[] { Hero("own", ownSpeed) },
            new[] { Hero("enemy", enemySpeed) }, 28);

        Assert.That(fight.Victoria, Is.EqualTo(expectedVictory));
        Assert.That(fight.Turnos, Is.EqualTo(1));
        Assert.That(fight.BattleLog.Single().VidaRestante, Is.Zero);
    }

    [Test]
    public void OwnHeroActsFirstWhenBothSidesHaveTheSameSpeed()
    {
        var fight = SimuladorCombate.Simular(
            new[] { Hero("own", 10) }, new[] { Hero("enemy", 10) }, 28);

        Assert.That(fight.BattleLog.Single().Atacante, Is.EqualTo("own"));
    }

    [Test]
    public void EmptyOwnTeamDoesNotWinOrTakeATurn()
    {
        var fight = SimuladorCombate.Simular(
            System.Array.Empty<BattleHero>(), new[] { Hero("enemy", 10) }, 28);

        Assert.That(fight.Victoria, Is.False);
        Assert.That(fight.Turnos, Is.Zero);
        Assert.That(fight.BattleLog, Is.Empty);
    }

    [Test]
    public void DeadEnemiesAreSkipped()
    {
        var dead = Hero("dead", 30);
        dead.VidaRestante = 0;
        var fight = SimuladorCombate.Simular(
            new[] { Hero("own", 20) }, new[] { dead, Hero("enemy", 10) }, 28);

        Assert.That(fight.BattleLog.Single().Objetivo, Is.EqualTo("enemy"));
    }

    private static BattleHero Hero(string id, int speed) => new()
    {
        Id = id, Vida = 10, VidaRestante = 10, Ataque = 20, Velocidad = speed
    };
}

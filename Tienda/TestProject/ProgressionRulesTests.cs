using Tienda;
using System.Linq;

namespace TestProject;

public sealed class ProgressionRulesTests
{
    [Test]
    public void TrophyLossNeverCrossesZero()
    {
        var random = new System.Random(11);
        var trophies = 0;
        for (var match = 0; match < 10_000; match++)
        {
            var victory = random.Next(2) == 0;
            var prize = random.Next(0, 41);
            trophies = ReglasProgresion.CambioDeTrofeos(trophies, victory, prize);
            Assert.That(trophies, Is.GreaterThanOrEqualTo(0));
        }
        Assert.That(ReglasProgresion.CambioDeTrofeos(5, false, 20), Is.Zero);
        Assert.That(ReglasProgresion.CambioDeTrofeos(0, true, 5), Is.EqualTo(5));
    }
    [Test]
    public void LootIsDeterministicAndZeroQuantityHasItsOwnWeight()
    {
        var config = new ConfigBotin
        {
            Premios = new()
            {
                new() { Id = "ORO", Tipo = "moneda", Cantidad = 25, Peso = 40 },
                new() { Id = "POCION", Tipo = "objeto", Cantidad = 1, Peso = 40 },
                new() { Cantidad = 0, Peso = 20 }
            }
        };
        var seeds = Enumerable.Range(0, 4000).ToArray();
        var drops = seeds.Select(seed => ReglasProgresion.TirarBotin(config, seed)?.Id).ToArray();
        Assert.That(drops, Is.EqualTo(seeds.Select(seed => ReglasProgresion.TirarBotin(config, seed)?.Id)));
        Assert.That(drops.Count(id => id == "ORO"), Is.InRange(1450, 1750));
        Assert.That(drops.Count(id => id == "POCION"), Is.InRange(1450, 1750));
        Assert.That(drops.Count(id => id == null), Is.InRange(650, 950));
    }
    [TestCase(true, 11, 61)]
    [TestCase(false, 11, 26)]
    [TestCase(true, 100, 70)]
    public void ExperienceUsesTurnCap(bool victory, int turns, int expected)
    {
        Assert.That(ReglasProgresion.ExperienciaDelCombate(new ConfigExperiencia(), victory, turns), Is.EqualTo(expected));
    }

    [Test]
    public void OneRewardCanGrantMultipleLevels()
    {
        var result = ReglasProgresion.Aplicar(new ConfigNiveles(), 1, 90, 600);
        Assert.That(result, Is.EqualTo((3, 190, 2)));
    }

    [Test]
    public void ExperienceIsDiscardedAtTheMaximumLevel()
    {
        var result = ReglasProgresion.Aplicar(new ConfigNiveles { Maximo = 2 }, 1, 99, 10);
        Assert.That(result, Is.EqualTo((2, 0, 1)));
    }
}

using System;
using Tienda;

namespace TestProject;

public sealed class EventRulesTests
{
    [TestCase(12, 15)]
    [TestCase(13, 16)]
    public void BoostRoundsAttack(int original, int expected) =>
        Assert.That(ReglasEvento.Ataque(original, new CampanaEvento { MultiplicadorDano = 1.25m }), Is.EqualTo(expected));

    [TestCase("HEROE_MAGO", 840)]
    [TestCase("HEROE_GUERRERO", 1200)]
    public void DiscountAppliesToFeaturedHeroes(string item, int expected) =>
        Assert.That(ReglasEvento.Precio(1200, item, new CampanaEvento
        {
            DescuentoTienda = 0.3m, HeroesEspeciales = { "HEROE_MAGO" }
        }), Is.EqualTo(expected));

    [Test]
    public void ExclusiveLootPreservesBaseTable()
    {
        var original = new ConfigBotin { Premios = { new PremioBotin { Id = "ORO" } } };
        var campaign = new CampanaEvento { BotinExclusivo = { new PremioBotin { Id = "EMBLEMA_FESTIVAL" } } };
        Assert.That(ReglasEvento.Botin(original, campaign).Premios.Count, Is.EqualTo(2));
        Assert.That(original.Premios.Count, Is.EqualTo(1));
        Assert.That(ReglasEvento.Botin(original, null).Premios.Count, Is.EqualTo(1));
    }

    [Test]
    public void CampaignStartsInclusiveAndEndsExclusive()
    {
        var start = DateTimeOffset.Parse("2026-12-05T23:53:00Z");
        var campaign = new CampanaEvento { Activo = true, InicioUtc = start, FinUtc = start.AddMinutes(3) };
        Assert.That(campaign.Vigente(start.AddSeconds(-1)), Is.False);
        Assert.That(campaign.Vigente(start), Is.True);
        Assert.That(campaign.Vigente(campaign.FinUtc), Is.False);
    }
}

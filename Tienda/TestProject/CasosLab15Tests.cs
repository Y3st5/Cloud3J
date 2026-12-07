using System;
using System.Collections.Generic;
using System.Linq;
using Tienda;

namespace TestProject;

public sealed class CasosLab15Tests
{
    private static BattleHero Heroe(string id, int vida, int ataque, int defensa, int velocidad) =>
        new() { Id = id, Vida = vida, VidaRestante = vida, Ataque = ataque, Defensa = defensa, Velocidad = velocidad };

    [TestCase(true)]
    [TestCase(false)]
    public void ElPrimerGolpeLetalResuelveElCombate(bool gana)
    {
        var propio = Heroe("propio", 5, 30, 0, gana ? 10 : 1);
        var rival = Heroe("rival", 5, 30, 0, gana ? 1 : 10);
        var r = SimuladorCombate.Simular([propio], [rival], 5);
        Assert.That(r.Victoria, Is.EqualTo(gana));
        Assert.That(r.Turnos, Is.EqualTo(1));
        Assert.That(r.BattleLog.Single().VidaRestante, Is.Zero);
    }

    [Test]
    public void ElDanoMinimoEsUno()
    {
        var r = SimuladorCombate.Simular([Heroe("P", 100, 1, 100, 2)], [Heroe("R", 1, 1, 100, 1)], 15);
        Assert.That(r.BattleLog[0].Dano, Is.EqualTo(1));
        Assert.That(r.Victoria, Is.True);
    }

    [Test]
    public void DanoEnRangoYVidaNoNegativa()
    {
        var r = SimuladorCombate.Simular([Heroe("P", 200, 12, 99, 2)], [Heroe("R", 31, 1, 9, 1)], 15);
        Assert.That(r.BattleLog.Where(x => x.Atacante == "P").Select(x => x.Dano), Is.All.InRange(1, 5));
        Assert.That(r.BattleLog.Select(x => x.VidaRestante), Is.All.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void ExcluyeEnemigosAbatidosYDesempataVelocidadAPropio()
    {
        var r = SimuladorCombate.Simular(
            [Heroe("P", 100, 100, 99, 3)],
            [Heroe("R1", 1, 1, 1, 3), Heroe("R2", 1, 1, 1, 2)], 15);
        var ataques = r.BattleLog.Where(x => x.Atacante == "P").ToList();
        Assert.That(r.BattleLog[0].Atacante, Is.EqualTo("P"));
        Assert.That(ataques.Select(x => x.Objetivo), Is.EquivalentTo(new[] { "R1", "R2" }));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void EquipoVacioNoGeneraTurnos(bool propioVacio)
    {
        BattleHero[] valido = [Heroe("H", 1, 1, 1, 1)];
        var r = SimuladorCombate.Simular(propioVacio ? [] : valido, propioVacio ? valido : [], 15);
        Assert.That(r.Turnos, Is.Zero);
        Assert.That(r.BattleLog, Is.Empty);
        Assert.That(r.Victoria, Is.EqualTo(!propioVacio));
    }

    [Test]
    public void EmpateAgotaElMaximoYNoCuentaComoVictoria()
    {
        var r = SimuladorCombate.Simular([Heroe("P", 500, 1, 100, 2)], [Heroe("R", 500, 1, 100, 1)], 15);
        Assert.That(r.Turnos, Is.EqualTo(SimuladorCombate.MaxTurnos));
        Assert.That(r.Victoria, Is.False);
    }

    [TestCase(0)]
    [TestCase(4)]
    [TestCase(10)]
    public void RechazaCantidadesInvalidas(int cantidad) =>
        Assert.That(ReglasOperaciones.ErrorEquipo(Enumerable.Range(0, cantidad).Select(x => x.ToString()).ToList()),
            Does.Contain(cantidad.ToString()));

    [Test]
    public void RechazaNullDuplicadosYVacios()
    {
        Assert.That(ReglasOperaciones.ErrorEquipo(null), Is.Not.Null);
        Assert.That(ReglasOperaciones.ErrorEquipo(new[] { "a", "a" }), Is.Not.Null);
        Assert.That(ReglasOperaciones.ErrorEquipo(new[] { " " }), Is.Not.Null);
        Assert.That(ReglasOperaciones.ErrorEquipo(new[] { "a", "b" }), Is.Null);
    }

    [Test]
    public void ConservaVeinteRecibosRecientes()
    {
        var historial = new List<int>();
        for (var i = 0; i <= 20; i++)
            ReglasOperaciones.ConservarRecibo(historial, i);
        Assert.That(historial, Is.EqualTo(Enumerable.Range(1, 20)));
    }
}

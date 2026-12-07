using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("TestProject")]

namespace Tienda;

internal static class ReglasOperaciones
{
    internal const int MaxRecibos = 20;

    internal static string? ErrorEquipo(IReadOnlyCollection<string>? equipo)
    {
        if (equipo == null || equipo.Count is < 1 or > 3)
            return $"El equipo debe contener entre uno y tres héroes. Recibidos: {equipo?.Count ?? 0}.";
        if (equipo.Any(string.IsNullOrWhiteSpace) || equipo.Distinct(StringComparer.Ordinal).Count() != equipo.Count)
            return "El equipo contiene identificadores vacíos o repetidos.";
        return null;
    }

    internal static void ConservarRecibo<T>(List<T> historial, T recibo)
    {
        historial.Add(recibo);
        if (historial.Count > MaxRecibos)
            historial.RemoveRange(0, historial.Count - MaxRecibos);
    }
}

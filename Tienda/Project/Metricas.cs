using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Tienda;

public sealed partial class TiendaModule
{
    private async Task<T> Medir<T>(string operacion, string? id, Func<MetricasOperacion, Task<T>> ejecutar, Func<T, bool> aceptada)
    {
        var reloj = Stopwatch.StartNew();
        var resultado = "error";
        var metricas = new MetricasOperacion();
        try
        {
            var respuesta = await ejecutar(metricas);
            resultado = aceptada(respuesta) ? "ok" : "rechazada";
            return respuesta;
        }
        catch (RechazoOperacion)
        {
            resultado = "rechazada";
            throw;
        }
        finally
        {
            _logger.LogInformation(
                "operacion={Operacion} id={IdOperacion} resultado={Resultado} duracionMs={DuracionMs} lecturasCloudSave={LecturasCloudSave} lecturasRemoteConfig={LecturasRemoteConfig} escriturasProtected={EscriturasProtected} publicacionesRanking={PublicacionesRanking}",
                operacion, Guid.TryParse(id, out var guid) ? guid.ToString("D") : "-", resultado,
                reloj.Elapsed.TotalMilliseconds, metricas.LecturasCloudSave, metricas.LecturasRemoteConfig,
                metricas.EscriturasProtected, metricas.PublicacionesRanking);
        }
    }

    private sealed class MetricasOperacion
    {
        public int LecturasCloudSave { get; private set; }
        public int LecturasRemoteConfig { get; private set; }
        public int EscriturasProtected { get; private set; }
        public int PublicacionesRanking { get; private set; }

        public void LeerCloudSave() => LecturasCloudSave++;
        public void LeerRemoteConfig() => LecturasRemoteConfig++;
        public void EscribirProtected() => EscriturasProtected++;
        public void PublicarRanking() => PublicacionesRanking++;
    }

    private sealed class RechazoOperacion(string mensaje) : Exception(mensaje);
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;
using UnityEngine;

namespace Cloud2026.Services
{
    public sealed class EventoLiveOps : MonoBehaviour
    {
        [SerializeField, Min(1)] private float segundosEntreConsultas = 15;
        public VistaEventoCliente Vista { get; private set; }
        public event Action EventoCambio;
        private double recibidoEn;
        private CancellationTokenSource ciclo;
        private bool consultando;

        private void OnEnable() => Iniciar();
        private void OnDisable() => ciclo?.Cancel();

        public async void Iniciar()
        {
            if (ciclo != null && !ciclo.IsCancellationRequested) return;
            using var sesion = new CancellationTokenSource();
            ciclo = sesion;
            try
            {
                while (!sesion.IsCancellationRequested)
                {
                    await ActualizarAsync();
                    await Task.Delay(TimeSpan.FromSeconds(segundosEntreConsultas), sesion.Token);
                }
            }
            catch (OperationCanceledException) when (sesion.IsCancellationRequested) { }
            finally
            {
                if (ciclo == sesion) ciclo = null;
            }
        }

        public async Task ActualizarAsync()
        {
            if (consultando) return;
            consultando = true;
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized ||
                    !AuthenticationService.Instance.IsSignedIn)
                {
                    ActualizarVista(null);
                    return;
                }

                var player = AuthenticationService.Instance.PlayerId;
                var respuesta = await CloudCodeService.Instance.CallModuleEndpointAsync<VistaEventoCliente>(
                    "Tienda", "VistaEvento", null);
                if (this && isActiveAndEnabled && player == AuthenticationService.Instance.PlayerId)
                    ActualizarVista(respuesta);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[S12] VistaEvento: " + error.Message);
            }
            finally { consultando = false; }
        }

        private void ActualizarVista(VistaEventoCliente vista)
        {
            var anterior = Vista?.Campana?.Id;
            Vista = vista;
            recibidoEn = Time.realtimeSinceStartupAsDouble;
            if (!string.Equals(anterior, Vista?.Campana?.Id, StringComparison.Ordinal))
                EventoCambio?.Invoke();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus && isActiveAndEnabled) _ = ActualizarAsync();
        }

        public int PrecioMostrado(string item, int precioBase)
        {
            var campaña = Vista?.Campana;
            return Restante() > 0 && campaña?.HeroesEspeciales != null && Array.IndexOf(campaña.HeroesEspeciales, item) >= 0
                ? Math.Max(1, (int)Math.Round(precioBase * (1 - Math.Clamp(campaña.DescuentoTienda, 0, 1)),
                    MidpointRounding.AwayFromZero))
                : precioBase;
        }

        public string Contador() => TimeSpan.FromSeconds(Restante()).ToString(@"hh\:mm\:ss");

        private double Restante() => Math.Max(0, (Vista?.SegundosRestantes ?? 0) -
            (Time.realtimeSinceStartupAsDouble - recibidoEn));
    }

    [Serializable]
    public sealed class VistaEventoCliente
    {
        public CampanaEventoCliente Campana;
        public long SegundosRestantes;
        public bool Nuevo;
        public BonusEventoCliente Bonus;
    }

    [Serializable]
    public sealed class CampanaEventoCliente
    {
        public bool Activo;
        public string Id;
        public string Nombre;
        public string InicioUtc;
        public string FinUtc;
        public decimal MultiplicadorDano;
        public decimal DescuentoTienda;
        public string[] HeroesEspeciales;
        public PremioBotinCliente[] BotinExclusivo;
    }

    [Serializable]
    public sealed class BonusEventoCliente
    {
        public string Moneda;
        public int Cantidad;
    }
}

using System;
using Unity.Services.Analytics;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UnityConsent;

namespace Cloud2026.Services
{
    public static class Eventos
    {
        public const string JuegoIniciado = "juego_iniciado";
        public const string TutorialCompletado = "tutorial_completado";
        public const string PrimerCombateIniciado = "primer_combate_iniciado";
        public const string CombateIniciado = "combate_iniciado";
        public const string CombateGanado = "combate_ganado";
        public const string CombatePerdido = "combate_perdido";
        public const string TiendaAbierta = "tienda_abierta";
        public const string PersonajeComprado = "personaje_comprado";
        public const string CompraSinFondos = "compra_fallida_sin_fondos";
    }

    public static class Telemetria
    {
        private static bool juegoRegistrado;
        private static bool Autorizada => UnityServices.State == ServicesInitializationState.Initialized &&
            EndUserConsent.GetConsentState().AnalyticsIntent == ConsentStatus.Granted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ReiniciarSesion() => juegoRegistrado = false;

        public static void ElegirConsentimiento(bool aceptar)
        {
            var consentimiento = EndUserConsent.GetConsentState();
            consentimiento.AnalyticsIntent = aceptar ? ConsentStatus.Granted : ConsentStatus.Denied;
            EndUserConsent.SetConsentState(consentimiento);
            Inicio();
        }

        public static void Inicio()
        {
            if (!juegoRegistrado && Registrar(Eventos.JuegoIniciado)) juegoRegistrado = true;
        }

        public static bool Registrar(string nombre, params (string nombre, object valor)[] campos)
        {
            if (!Autorizada) return false;
            try
            {
                var evento = new CustomEvent(nombre);
                foreach (var campo in campos) evento.Add(campo.nombre, campo.valor);
                AnalyticsService.Instance.RecordEvent(evento);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log("[DVSC] " + nombre + " " + string.Join(", ", campos));
#endif
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[DVSC] " + error.Message);
                return false;
            }
        }

        public static void Combate(ResultadoCombateCliente resultado)
        {
            if (!Autorizada || resultado == null || !resultado.Exito || resultado.Repetida ||
                resultado.EquipoPropio.Count == 0) return;
            var clave = "DVSC.primerCombate." + AuthenticationService.Instance.PlayerId;
            if (!PlayerPrefs.HasKey(clave) && Registrar(Eventos.PrimerCombateIniciado))
            {
                PlayerPrefs.SetInt(clave, 1);
                PlayerPrefs.Save();
            }
            Registrar(Eventos.CombateIniciado, ("nivel_rival", resultado.NivelRival));
            Registrar(resultado.Victoria ? Eventos.CombateGanado : Eventos.CombatePerdido,
                ("heroe", resultado.EquipoPropio[0].Id), ("nivel_rival", resultado.NivelRival), ("turnos", resultado.Turnos));
        }

        public static void Compra(ResultadoCompraCliente resultado)
        {
            if (resultado == null || resultado.Repetida) return;
            if (resultado.Aceptada)
                Registrar(Eventos.PersonajeComprado, ("heroe", resultado.IdItem), ("moneda", resultado.Moneda), ("precio", resultado.Precio));
            else if (resultado.Faltante > 0)
                Registrar(Eventos.CompraSinFondos, ("heroe", resultado.IdItem), ("faltante", resultado.Faltante));
        }

        public static void Enviar()
        {
            if (Autorizada) AnalyticsService.Instance.Flush();
        }
    }
}

using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

namespace Cloud2026.Services
{
    public sealed class TiendaPanel : MonoBehaviour
    {
        private UGSEconomiaService economia;
        private bool abierta;
        private bool comprando;
        private string mensaje;
        private EventoLiveOps evento;

        private void Awake()
        {
            economia = GetComponent<UGSEconomiaService>();
            evento = GetComponent<EventoLiveOps>();
        }

        private void OnGUI()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized ||
                !AuthenticationService.Instance.IsSignedIn || !economia) return;

            if (!abierta)
            {
                if (GUI.Button(new Rect(Screen.width - 122, Screen.height - 42, 110, 30), "Tienda"))
                {
                    abierta = true;
                    Telemetria.Registrar(Eventos.TiendaAbierta, ("origen", "menu"));
                }
                return;
            }

            var ancho = Mathf.Min(310, Screen.width - 24);
            GUILayout.BeginArea(new Rect(Screen.width - ancho - 12, 12, ancho, 190), GUI.skin.box);
            GUILayout.Label("Tienda de héroes");
            if (evento?.Vista?.Campana != null)
                GUILayout.Label(evento.Vista.Campana.Nombre + " · " + evento.Contador());
            using (new BotonesCompra(comprando))
            {
                if (GUILayout.Button("Guerrero")) _ = Comprar("COMPRA_GUERRERO");
                if (GUILayout.Button("Mago")) _ = Comprar("COMPRA_MAGO");
            }
            if (!string.IsNullOrEmpty(mensaje)) GUILayout.Label(mensaje);
            if (GUILayout.Button("Cerrar")) abierta = false;
            GUILayout.EndArea();
        }

        private async Task Comprar(string oferta)
        {
            comprando = true;
            try
            {
                var resultado = await economia.ComprarEnServidorAsync(oferta);
                mensaje = resultado?.Mensaje ?? "No se pudo procesar la compra.";
            }
            finally { comprando = false; }
        }

        private readonly struct BotonesCompra : System.IDisposable
        {
            private readonly bool estadoAnterior;
            public BotonesCompra(bool bloquear)
            {
                estadoAnterior = GUI.enabled;
                GUI.enabled = estadoAnterior && !bloquear;
            }
            public void Dispose() => GUI.enabled = estadoAnterior;
        }
    }
}

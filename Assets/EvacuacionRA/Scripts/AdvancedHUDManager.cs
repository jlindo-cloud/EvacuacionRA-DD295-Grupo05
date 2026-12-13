using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EvacuacionRA
{
    /// <summary>
    /// v4 (app v2.1): HUD de emergencia con criterios de experiencia de usuario.
    ///  - Una sola instrucción grande a la vez, con ícono de dirección.
    ///  - El aviso de giro cambia toda la tarjeta a ámbar (se nota sin leer).
    ///  - Distancia restante grande, barra de progreso con marcas en cada giro.
    ///  - Estado de sensores en una etiqueta pequeña con punto de color.
    ///  - Pantalla de llegada a pantalla completa en verde.
    /// </summary>
    public class AdvancedHUDManager : MonoBehaviour
    {
        [SerializeField] private RouteProgressTracker tracker;
        [SerializeField] private InicioRutaController inicio;

        [Header("Tarjeta de navegación")]
        [SerializeField] private GameObject panelNavigationGuide;
        [SerializeField] private Image tarjeta;
        [SerializeField] private Image fondoIcono;
        [SerializeField] private Image iconoDireccion;
        [SerializeField] private TMP_Text textTramoInstruccion;
        [SerializeField] private TMP_Text textTramoNumero;
        [SerializeField] private TMP_Text textDistanciaValor;
        [SerializeField] private TMP_Text textDistanciaEtiqueta;
        [SerializeField] private Image barraProgreso;
        [SerializeField] private RectTransform contenedorMarcas;
        [SerializeField] private Sprite spriteMarca;

        [Header("Estado de sensores")]
        [SerializeField] private Image puntoSensores;
        [SerializeField] private TMP_Text textStatusSensores;

        [Header("Botones")]
        [SerializeField] private Button botonReiniciar;
        [SerializeField] private RectTransform botonLinterna;     // se sube durante la pantalla de inicio
        [SerializeField] private float linternaYInicio = 860f;
        [SerializeField] private float linternaYNavegacion = 24f;

        [Header("Llegada")]
        [SerializeField] private GameObject panelLlegada;
        [SerializeField] private TMP_Text textLlegada;
        [SerializeField] private TMP_Text textResultado;            // v2.1: tiempo frente a la meta y FPS
        [SerializeField] private RegistroSesion registro;
        [SerializeField] private Button botonFinalizar;

        [Header("Íconos")]
        [SerializeField] private Sprite iconoRecto;
        [SerializeField] private Sprite iconoGiroIzquierda;
        [SerializeField] private Sprite iconoGiroDerecha;

        [Header("Colores")]
        [SerializeField] private Color colorTarjeta = new Color(0.106f, 0.133f, 0.173f, 0.94f);   // #1B222C
        [SerializeField] private Color colorAviso = new Color(1f, 0.77f, 0f, 0.97f);               // ámbar
        [SerializeField] private Color colorVerde = new Color(0f, 1f, 0.4f);                       // #00FF66
        [SerializeField] private Color colorAlerta = new Color(1f, 0.32f, 0.32f);
        [SerializeField] private Color colorTexto = Color.white;
        [SerializeField] private Color colorTextoSecundario = new Color(0.69f, 0.75f, 0.77f);
        [SerializeField] private Color colorTextoOscuro = new Color(0.05f, 0.07f, 0.09f);

        [SerializeField] private float intervaloRefresco = 0.1f;
        [SerializeField] private float distanciaAvisoGiro = 1.5f;

        private float temporizador;
        private bool marcasCreadas;

        private void Awake()
        {
            if (botonReiniciar != null) botonReiniciar.onClick.AddListener(() => { if (inicio != null) inicio.VolverAlInicio(); });
            if (botonFinalizar != null) botonFinalizar.onClick.AddListener(() => { if (inicio != null) inicio.VolverAlInicio(); });
            if (panelNavigationGuide != null) panelNavigationGuide.SetActive(false);
            if (panelLlegada != null) panelLlegada.SetActive(false);
        }

        private void Update()
        {
            temporizador += Time.deltaTime;
            if (temporizador < intervaloRefresco) return;
            temporizador = 0f;
            if (tracker == null || !tracker.Listo || inicio == null) return;

            if (!marcasCreadas) CrearMarcas();

            bool navegando = inicio.Iniciado;
            bool llego = navegando && tracker.Llego;
            Activar(panelNavigationGuide, navegando && !llego);
            Activar(panelLlegada, llego);
            if (botonLinterna != null)
                botonLinterna.anchoredPosition = new Vector2(botonLinterna.anchoredPosition.x, navegando ? linternaYNavegacion : linternaYInicio);

            if (llego)
            {
                Escribir(textLlegada, tracker.MensajeLlegada, colorTextoOscuro);
                if (registro != null) Escribir(textResultado, registro.ResumenUltimo, colorTextoOscuro);
                return;
            }
            if (!navegando) return;

            ActualizarSensores();
            ActualizarTarjeta();
        }

        private void ActualizarTarjeta()
        {
            float dGiro = tracker.DistanciaSiguienteGiro;
            bool aviso = dGiro >= 0f && dGiro <= distanciaAvisoGiro;

            if (aviso)
            {
                string sentido = tracker.SiguienteGiroEsDerecha ? "DERECHA" : "IZQUIERDA";
                Pintar(tarjeta, colorAviso);
                Pintar(fondoIcono, new Color(0f, 0f, 0f, 0.12f));
                Icono(tracker.SiguienteGiroEsDerecha ? iconoGiroDerecha : iconoGiroIzquierda, colorTextoOscuro);
                Escribir(textTramoInstruccion, $"GIRE A LA {sentido}", colorTextoOscuro);
                Escribir(textTramoNumero, $"en {dGiro:0.0} m", colorTextoOscuro);
                Escribir(textDistanciaValor, $"{tracker.DistanciaRestante:0.0} m", colorTextoOscuro);
                Escribir(textDistanciaEtiqueta, "hasta la salida", colorTextoOscuro);
            }
            else
            {
                Pintar(tarjeta, colorTarjeta);
                Pintar(fondoIcono, new Color(colorVerde.r, colorVerde.g, colorVerde.b, 0.15f));
                Icono(iconoRecto, colorVerde);
                Escribir(textTramoInstruccion, tracker.InstruccionActual, colorTexto);
                Escribir(textTramoNumero, $"Tramo {tracker.TramoActual} de {tracker.TotalTramos}", colorTextoSecundario);
                Escribir(textDistanciaValor, $"{tracker.DistanciaRestante:0.0} m", colorTexto);
                Escribir(textDistanciaEtiqueta, "hasta la salida", colorTextoSecundario);
            }
            if (barraProgreso != null) barraProgreso.fillAmount = tracker.Progreso01;
        }

        private void ActualizarSensores()
        {
            switch (tracker.EstadoSensores)
            {
                case EstadoSeguimiento.Normal:
                    Sensores("Seguimiento normal", colorVerde);
                    break;
                case EstadoSeguimiento.Limitado:
                    Sensores(MensajeLimitado(tracker.DetalleSensores), colorAviso);
                    break;
                case EstadoSeguimiento.SinRA:
                    if (tracker.DetalleSensores == "SIN_SENSORES")
                        Sensores("Sin sensores: use el botón Paso manual", colorAviso);
                    else
                        Sensores("Modo sin RA: dirección y pasos", colorVerde);
                    break;
                case EstadoSeguimiento.NoCompatible:
                    Sensores("Este celular no es compatible con ARCore", colorAlerta);
                    break;
                default:
                    Sensores("Sin seguimiento: vuelva a la señal y pulse Reiniciar", colorAlerta);
                    break;
            }
        }

        // Textos según ARSession.notTrackingReason / ARSession.state (los calcula RouteProgressTracker)
        private static string MensajeLimitado(string detalle)
        {
            switch (detalle)
            {
                case "INSUFFICIENT_LIGHT": return "Poca luz: encienda la linterna";
                case "EXCESSIVE_MOTION": return "Movimiento brusco: avance más despacio";
                case "INSUFFICIENT_FEATURES": return "Apunte a paredes o al piso con detalles";
                case "INITIALIZING": return "Iniciando sensores...";
                case "RELOCALIZING": return "Recuperando posición...";
                case "INSTALLING": return "Instalando Servicios de Google Play para RA...";
                case "CHECKING": return "Revisando ARCore...";
                case "CAMERA_UNAVAILABLE": return "Cámara no disponible: cierre otras apps";
                default: return "Seguimiento limitado: avance despacio";
            }
        }

        private void CrearMarcas()
        {
            marcasCreadas = true;
            if (contenedorMarcas == null) return;
            foreach (float f in tracker.FraccionesPOI)
            {
                GameObject go = new GameObject("Marca_Giro", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(contenedorMarcas, false);
                RectTransform rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(f, 0f);
                rt.anchorMax = new Vector2(f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(8f, 16f);
                Image img = go.GetComponent<Image>();
                img.sprite = spriteMarca;
                img.color = Color.white;
                img.raycastTarget = false;
            }
        }

        private void Sensores(string texto, Color color)
        {
            Escribir(textStatusSensores, texto, colorTexto);
            Pintar(puntoSensores, color);
        }

        private void Icono(Sprite sprite, Color color)
        {
            if (iconoDireccion == null) return;
            if (sprite != null && iconoDireccion.sprite != sprite) iconoDireccion.sprite = sprite;
            iconoDireccion.color = color;
        }

        private static void Activar(GameObject go, bool valor)
        {
            if (go != null && go.activeSelf != valor) go.SetActive(valor);
        }

        private static void Pintar(Graphic g, Color c)
        {
            if (g != null && g.color != c) g.color = c;
        }

        private static void Escribir(TMP_Text campo, string texto, Color color)
        {
            if (campo == null) return;
            if (campo.text != texto) campo.text = texto;
            if (campo.color != color) campo.color = color;
        }
    }
}

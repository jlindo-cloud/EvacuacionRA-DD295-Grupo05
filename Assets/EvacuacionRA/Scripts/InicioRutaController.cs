using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Image = UnityEngine.UI.Image;

namespace EvacuacionRA
{
    /// <summary>
    /// Arranque SIN letrero.
    /// v3 (AR Foundation + ARCore):
    /// 1) AR Plane Manager detecta planos horizontales; un raycast desde el centro de la pantalla
    ///    (AR Raycast Manager) toma la altura del piso (debe estar al menos 0,5 m bajo el celular).
    /// 2) El usuario, parado en POI_1 y mirando a la puerta, pulsa INICIAR.
    /// 3) RutaStage se coloca en el piso, bajo el celular, orientada hacia donde mira el usuario,
    ///    y se crea un ARAnchor en ese punto; RutaStage sigue al ancla para corregir la deriva.
    /// Si el piso no se detecta en unos segundos, aparece "Iniciar igual" (altura estimada).
    /// Si el celular no es compatible con ARCore, se avisa en la pantalla de inicio y se ofrece el
    /// Modo sin RA (v3.1: plano 2D + dirección del celular + contador de pasos).
    /// </summary>
    public class InicioRutaController : MonoBehaviour
    {
        [Header("AR Foundation")]
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private Transform arCamera;
        [Tooltip("Raíz de la ruta (contiene RutaRoot y CamaraSimulada).")]
        [SerializeField] private Transform anclaRuta;
        [Tooltip("Marca verde en el piso mientras se busca (opcional).")]
        [SerializeField] private Transform reticula;

        [Header("Ruta")]
        [SerializeField] private GameObject rutaRoot;                  // se muestra solo tras anclar
        [SerializeField] private RouteProgressTracker tracker;

        [Header("UI de inicio")]
        [SerializeField] private GameObject panelInicio;
        [SerializeField] private TMP_Text textSubtitulo;               // "Laboratorio 2do piso → Escalera · 16 m"
        [SerializeField] private TMP_Text textEstadoPiso;
        [SerializeField] private Image puntoEstadoPiso;
        [SerializeField] private Button botonIniciar;
        [SerializeField] private TMP_Text textBotonIniciar;
        [SerializeField] private Button botonIniciarSinPiso;

        [Header("v3.1 · Modo sin RA")]
        [SerializeField] private ModoSinRA modoSinRA;
        [SerializeField] private Button botonModoSinRA;

        [Header("Colores")]
        [SerializeField] private Color colorListo = new Color(0f, 1f, 0.4f);           // #00FF66
        [SerializeField] private Color colorEspera = new Color(1f, 0.77f, 0f);         // ámbar
        [SerializeField] private Color colorError = new Color(1f, 0.32f, 0.32f);       // rojo
        [SerializeField] private Color colorBotonApagado = new Color(0.23f, 0.27f, 0.32f);
        [SerializeField] private Color colorTextoApagado = new Color(0.55f, 0.6f, 0.66f);
        [SerializeField] private Color colorTextoBoton = new Color(0.05f, 0.07f, 0.09f);

        [Header("Parámetros")]
        [SerializeField] private float segundosParaAlternativa = 8f;
        [Tooltip("Segundos de espera antes de avisar que la ruta (JSON) no se pudo cargar.")]
        [SerializeField] private float segundosErrorRuta = 5f;
        [Tooltip("Altura típica del celular sobre el piso cuando no se detecta el piso (m).")]
        [SerializeField] private float alturaCelularEstimada = 1.3f;
        [Tooltip("Un plano se acepta como piso si está al menos esta distancia bajo el celular (m). Evita mesas.")]
        [SerializeField] private float distanciaMinimaBajoCelular = 0.5f;
        [SerializeField] private float intervaloBusqueda = 0.1f;

        [Header("Editor")]
        [Tooltip("En Editor no hay ARCore: INICIAR coloca RutaStage directamente.")]
        [SerializeField] private bool simularEnEditor = true;

        // ---------- Estado público ----------
        public bool Iniciado { get; private set; }
        public bool PisoDetectado => pisoDetectado;
        /// <summary>Segundos desde que se abrió la pantalla de inicio hasta la primera detección del piso (-1 = aún no).</summary>
        public float SegundosHastaPiso { get; private set; } = -1f;
        /// <summary>"piso", "sin_piso" o "editor".</summary>
        public string ModoInicio { get; private set; } = "";

        // ---------- Eventos (voz, vibración y registro de pruebas) ----------
        /// <summary>modo de inicio y si fue un nuevo anclaje durante el recorrido.</summary>
        public event Action<string, bool> OnNavegacionIniciada;
        public event Action OnVueltaAlInicio;

        private enum Estado { CargandoRuta = 0, BuscandoPiso = 1, Listo = 2, ErrorRuta = 3, NoCompatible = 4, InstalandoAR = 5 }

        private readonly List<ARRaycastHit> impactos = new List<ARRaycastHit>();
        private bool pisoDetectado;
        private float alturaPiso;
        private float tiempoBuscando;
        private float temporizadorBusqueda;
        private bool subtituloListo;
        private int estadoMostrado = -1;   // evita repintar la UI cada cuadro
        private ARAnchor anclaActual;
        private int contadorAnclas;

        private bool RutaLista => tracker != null && tracker.Listo;

        private void Awake()
        {
            if (rutaRoot != null) rutaRoot.SetActive(false);
            if (reticula != null) reticula.gameObject.SetActive(false);
            if (botonIniciarSinPiso != null) botonIniciarSinPiso.gameObject.SetActive(false);
            if (botonIniciar != null) botonIniciar.onClick.AddListener(IniciarConPiso);
            if (botonIniciarSinPiso != null) botonIniciarSinPiso.onClick.AddListener(IniciarSinPiso);
            if (botonModoSinRA != null) botonModoSinRA.onClick.AddListener(IniciarModoSinRA);
        }

        private void Update()
        {
            if (!subtituloListo && RutaLista && textSubtitulo != null)
            {
                textSubtitulo.text = $"Laboratorio 2do piso  →  Escalera  ·  {tracker.DistanciaTotal:0.#} m";
                subtituloListo = true;
            }
            if (Iniciado) return;

            tiempoBuscando += Time.deltaTime;
            BuscarPiso();

            Estado estado;
            ARSessionState sesion = ARSession.state;
            if (!RutaLista) estado = tiempoBuscando > segundosErrorRuta ? Estado.ErrorRuta : Estado.CargandoRuta;
            else if (EnSimulacion()) estado = Estado.Listo;
            else if (sesion == ARSessionState.Unsupported) estado = Estado.NoCompatible;
            else if (sesion == ARSessionState.NeedsInstall || sesion == ARSessionState.Installing) estado = Estado.InstalandoAR;
            else estado = pisoDetectado ? Estado.Listo : Estado.BuscandoPiso;
            PintarEstado(estado);

            bool puedeSinPiso = RutaLista && !pisoDetectado && tiempoBuscando > segundosParaAlternativa
                                && estado != Estado.NoCompatible && estado != Estado.InstalandoAR;
            if (botonIniciarSinPiso != null && botonIniciarSinPiso.gameObject.activeSelf != puedeSinPiso)
                botonIniciarSinPiso.gameObject.SetActive(puedeSinPiso);
        }

        private void LateUpdate()
        {
            // RutaStage sigue al ancla: ARCore corrige la posición del ancla cuando mejora su mapa del lugar.
            if (Iniciado && anclaActual != null && anclaRuta != null)
                anclaRuta.SetPositionAndRotation(anclaActual.transform.position, anclaActual.transform.rotation);
        }

        // ---------- Detección del piso ----------
        private void BuscarPiso()
        {
            temporizadorBusqueda += Time.deltaTime;
            if (temporizadorBusqueda < intervaloBusqueda) return;
            temporizadorBusqueda = 0f;
            if (arCamera == null) return;

            bool encontrado = false;
            Vector3 punto = Vector3.zero;

            // 1) Raycast desde el centro de la pantalla contra planos detectados
            if (raycastManager != null && raycastManager.isActiveAndEnabled && raycastManager.subsystem != null)
            {
                Vector2 centro = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                if (raycastManager.Raycast(centro, impactos, TrackableType.PlaneWithinPolygon))
                {
                    foreach (ARRaycastHit impacto in impactos)
                    {
                        if (!EsPiso(impacto.pose.position.y)) continue;
                        ARPlane plano = impacto.trackable as ARPlane;
                        if (plano != null && plano.alignment != PlaneAlignment.HorizontalUp) continue;
                        punto = impacto.pose.position;
                        encontrado = true;
                        break;
                    }
                }
            }

            // 2) Si el centro de la pantalla no apunta a un plano, se usa el plano horizontal más bajo
            if (!encontrado && planeManager != null && planeManager.isActiveAndEnabled)
            {
                float yMin = float.MaxValue;
                foreach (ARPlane plano in planeManager.trackables)
                {
                    if (plano.alignment != PlaneAlignment.HorizontalUp || plano.trackingState != TrackingState.Tracking) continue;
                    float y = plano.transform.position.y;
                    if (EsPiso(y) && y < yMin) yMin = y;
                }
                if (yMin < float.MaxValue)
                {
                    Vector3 delante = arCamera.position + DireccionHorizontal(arCamera) * 1f;
                    punto = new Vector3(delante.x, yMin, delante.z);
                    encontrado = true;
                }
            }

            if (encontrado)
            {
                if (!pisoDetectado) SegundosHastaPiso = tiempoBuscando;
                pisoDetectado = true;
                alturaPiso = punto.y;
            }
            if (reticula != null)
            {
                if (encontrado) reticula.SetPositionAndRotation(punto + Vector3.up * 0.005f, Quaternion.identity);
                if (reticula.gameObject.activeSelf != encontrado) reticula.gameObject.SetActive(encontrado);
            }
        }

        private bool EsPiso(float y) => arCamera != null && y < arCamera.position.y - distanciaMinimaBajoCelular;

        // ---------- UI ----------
        private void PintarEstado(Estado estado)
        {
            if ((int)estado == estadoMostrado) return;
            estadoMostrado = (int)estado;
            bool listo = estado == Estado.Listo;

            if (botonIniciar != null)
            {
                botonIniciar.interactable = listo;
                Image fondo = botonIniciar.targetGraphic as Image;
                if (fondo != null) fondo.color = listo ? colorListo : colorBotonApagado;
            }
            if (textBotonIniciar != null) textBotonIniciar.color = listo ? colorTextoBoton : colorTextoApagado;

            string texto;
            Color punto;
            switch (estado)
            {
                case Estado.Listo: texto = "Piso detectado. Ya puede iniciar"; punto = colorListo; break;
                case Estado.BuscandoPiso: texto = "Buscando el piso... mueva el celular despacio"; punto = colorEspera; break;
                case Estado.ErrorRuta: texto = "No se pudo cargar la ruta. Reinstale la app"; punto = colorError; break;
                case Estado.NoCompatible: texto = "Celular sin ARCore: use el Modo sin RA"; punto = colorError; break;
                case Estado.InstalandoAR: texto = "Falta Google Play para RA: use el Modo sin RA"; punto = colorEspera; break;
                default: texto = "Cargando la ruta..."; punto = colorEspera; break;
            }
            if (textEstadoPiso != null) textEstadoPiso.text = texto;
            if (puntoEstadoPiso != null) puntoEstadoPiso.color = punto;

            // Modo sin RA: se resalta cuando la RA no está disponible en este celular
            if (botonModoSinRA != null)
            {
                bool recomendar = estado == Estado.NoCompatible || estado == Estado.InstalandoAR;
                botonModoSinRA.interactable = estado != Estado.CargandoRuta && estado != Estado.ErrorRuta;
                Image fondo = botonModoSinRA.targetGraphic as Image;
                if (fondo != null) fondo.color = recomendar ? colorListo : colorBotonApagado;
                TMP_Text t = botonModoSinRA.GetComponentInChildren<TMP_Text>();
                if (t != null) t.color = recomendar ? colorTextoBoton : Color.white;
            }
        }

        // ---------- Botones ----------
        private void IniciarConPiso()
        {
            if (!pisoDetectado && !EnSimulacion()) return;
            if (arCamera == null) return;
            float y = pisoDetectado ? alturaPiso : arCamera.position.y - alturaCelularEstimada;
            AnclarBajoElCelular(y, pisoDetectado ? "piso" : "editor");
        }

        private void IniciarSinPiso()
        {
            if (arCamera == null) return;
            Debug.LogWarning("[InicioRuta] Inicio sin piso detectado: se usa altura estimada.");
            AnclarBajoElCelular(arCamera.position.y - alturaCelularEstimada, "sin_piso");
        }

        /// <summary>v3.1 · Inicia la ruta sin RA: plano 2D, dirección del celular y pasos.</summary>
        public void IniciarModoSinRA()
        {
            if (!RutaLista || modoSinRA == null) return;
            bool esReanclaje = Iniciado;
            QuitarAnclaActual();
            if (!modoSinRA.Activar()) return;
            if (reticula != null) reticula.gameObject.SetActive(false);
            if (rutaRoot != null) rutaRoot.SetActive(false);   // sin cámara AR, las flechas 3D no se ven
            if (panelInicio != null) panelInicio.SetActive(false);
            Iniciado = true;
            ModoInicio = "sin_ra";
            tracker.IniciarNavegacion();
            Debug.Log("[InicioRuta] Modo sin RA iniciado.");
            OnNavegacionIniciada?.Invoke(ModoInicio, esReanclaje);
        }

        /// <summary>Muestra de nuevo la pantalla de inicio (botones "Reiniciar", "Finalizar" y botón atrás).</summary>
        public void VolverAlInicio()
        {
            bool estabaIniciado = Iniciado;
            Iniciado = false;
            tiempoBuscando = 0f;
            estadoMostrado = -1;
            QuitarAnclaActual();
            if (modoSinRA != null) modoSinRA.Desactivar();
            if (rutaRoot != null) rutaRoot.SetActive(false);
            if (panelInicio != null) panelInicio.SetActive(true);
            if (tracker != null) tracker.DetenerNavegacion();
            if (estabaIniciado) OnVueltaAlInicio?.Invoke();
        }

        // ---------- Anclaje ----------
        private void AnclarBajoElCelular(float yPiso, string modo)
        {
            Vector3 pos = new Vector3(arCamera.position.x, yPiso, arCamera.position.z);
            Quaternion rot = Quaternion.LookRotation(DireccionHorizontal(arCamera), Vector3.up);
            AnclarEn(pos, rot, modo);
        }

        /// <summary>Coloca RutaStage con POI_1 en 'posicion' y +Z (hacia la puerta) en la dirección de 'rotacion'.</summary>
        public void AnclarEn(Vector3 posicion, Quaternion rotacion, string modo)
        {
            if (!RutaLista)
            {
                Debug.LogWarning("[InicioRuta] La ruta aún no está cargada: no se puede iniciar.");
                return;
            }
            if (anclaRuta == null)
            {
                Debug.LogError("[InicioRuta] Falta asignar 'Ancla Ruta' (RutaStage). Vuelva a construir la escena.");
                return;
            }
            bool esReanclaje = Iniciado;

            QuitarAnclaActual();
            anclaRuta.SetPositionAndRotation(posicion, rotacion);
            if (!EnSimulacion())
            {
                contadorAnclas++;
                CrearAncla(new Pose(posicion, rotacion), contadorAnclas);
            }

            if (reticula != null) reticula.gameObject.SetActive(false);
            if (rutaRoot != null) rutaRoot.SetActive(true);
            if (panelInicio != null) panelInicio.SetActive(false);
            Iniciado = true;
            ModoInicio = modo;
            tracker.IniciarNavegacion();
            Debug.Log($"[InicioRuta] Ruta colocada en {posicion} (rumbo {rotacion.eulerAngles.y:0}°, modo {modo}).");
            OnNavegacionIniciada?.Invoke(modo, esReanclaje);
        }

        /// <summary>Crea el ARAnchor de forma asíncrona. Si falla, la ruta queda igual en su sitio (sin corrección de deriva).</summary>
        private async void CrearAncla(Pose pose, int id)
        {
            if (anchorManager == null || !anchorManager.isActiveAndEnabled || anchorManager.subsystem == null)
            {
                Debug.LogWarning("[InicioRuta] AR Anchor Manager no disponible: la ruta queda sin ancla.");
                return;
            }
            try
            {
                var resultado = await anchorManager.TryAddAnchorAsync(pose);
                if (this == null) return;
                if (!resultado.status.IsSuccess() || resultado.value == null)
                {
                    Debug.LogWarning("[InicioRuta] No se pudo crear el ancla: la ruta queda sin ancla.");
                    return;
                }
                if (id != contadorAnclas || !Iniciado)
                {
                    QuitarAncla(resultado.value);   // llegó tarde: ya hubo otro inicio o se volvió al inicio
                    return;
                }
                anclaActual = resultado.value;
                Debug.Log("[InicioRuta] Ancla creada (" + anclaActual.trackableId + ").");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[InicioRuta] Error al crear el ancla ({e.Message}): la ruta queda sin ancla.");
            }
        }

        private void QuitarAnclaActual()
        {
            if (anclaActual == null) return;
            ARAnchor vieja = anclaActual;
            anclaActual = null;
            QuitarAncla(vieja);
        }

        private void QuitarAncla(ARAnchor ancla)
        {
            if (ancla == null) return;
            bool quitada = false;
            try { if (anchorManager != null) quitada = anchorManager.TryRemoveAnchor(ancla); }
            catch (Exception e) { Debug.LogWarning($"[InicioRuta] No se pudo quitar el ancla: {e.Message}"); }
            if (!quitada && ancla != null) Destroy(ancla.gameObject);
        }

        /// <summary>Hacia dónde mira el usuario, en horizontal. Si el celular apunta casi vertical al piso,
        /// se usa el borde superior del teléfono.</summary>
        private static Vector3 DireccionHorizontal(Transform cam)
        {
            Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            if (f.sqrMagnitude < 0.01f) f = Vector3.ProjectOnPlane(cam.up, Vector3.up);
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
            return f.normalized;
        }

        private bool EnSimulacion()
        {
#if UNITY_EDITOR
            return simularEnEditor;
#else
            return false;
#endif
        }
    }
}

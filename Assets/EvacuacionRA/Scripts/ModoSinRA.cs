using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using Image = UnityEngine.UI.Image;

namespace EvacuacionRA
{
    /// <summary>
    /// v3.1 · Modo sin RA (para celulares sin ARCore).
    /// Navegación por estima de pasos (PDR) "pegada" a la ruta:
    ///  - cada paso detectado avanza 'longitudPaso' metros SOBRE la ruta, solo si el usuario camina
    ///    en la dirección del tramo (giroscopio/brújula, relativo a la dirección del inicio);
    ///  - en cada esquina la posición espera a que el usuario gire (así se corrige el error de los pasos);
    ///  - si camina en sentido contrario, retrocede; si camina de costado, no avanza.
    /// La posición estimada se entrega a RouteProgressTracker, que calcula tramo, giros y llegada igual que con RA.
    /// En pantalla: plano 2D de la ruta con la posición y una flecha grande que indica hacia dónde caminar.
    /// </summary>
    public class ModoSinRA : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private RouteProgressTracker tracker;
        [SerializeField] private ARSession arSession;        // se apaga en este modo (libera la cámara)
        [SerializeField] private GameObject panelSinRA;
        [SerializeField] private MapaRuta2D mapa;
        [SerializeField] private RectTransform flechaGuia;
        [SerializeField] private Image fondoFlecha;
        [SerializeField] private TMP_Text textGuia;
        [SerializeField] private TMP_Text textInfo;
        [SerializeField] private TMP_Text textPaso;
        [SerializeField] private Button botonMenos;
        [SerializeField] private Button botonMas;
        [SerializeField] private Button botonPasoManual;
        [SerializeField] private Button botonAlinear;

        [Header("Pasos")]
        [Tooltip("Metros por paso. Se puede cambiar en la app con − / + y queda guardado.")]
        [SerializeField] private float longitudPaso = 0.65f;
        [SerializeField] private float pasoMinimo = 0.4f;
        [SerializeField] private float pasoMaximo = 0.9f;
        [SerializeField] private float incrementoPaso = 0.05f;
        [Tooltip("Ajusta el largo del paso en cada esquina (largo real del tramo ÷ pasos dados).")]
        [SerializeField] private bool autoCalibrarPaso = true;

        [Header("Ruta")]
        [Tooltip("Distancia mínima antes/después de una esquina en la que se acepta el giro (m).")]
        [SerializeField] private float zonaEsquina = 1.5f;
        [Tooltip("En tramos largos la zona crece a esta fracción del tramo (el error de los pasos crece con la distancia).")]
        [SerializeField] private float zonaFraccionTramo = 0.3f;
        [Tooltip("Diferencia máxima (°) entre la dirección del celular y la del tramo para contar el paso.")]
        [SerializeField] private float toleranciaGrados = 55f;
        [Tooltip("Metros hacia adelante que mira la flecha guía.")]
        [SerializeField] private float distanciaMirada = 1.2f;
        [Tooltip("Hasta esta diferencia (°) la flecha dice 'Camine de frente'.")]
        [SerializeField] private float toleranciaFlecha = 30f;

        [Header("Colores")]
        [SerializeField] private Color colorAlineado = new Color(0f, 1f, 0.4f);
        [SerializeField] private Color colorGirar = new Color(1f, 0.77f, 0f);

        [Header("Editor")]
        [Tooltip("Solo en Editor: dirección simulada del celular (° horario respecto al inicio: 0 = de frente, -90 = izquierda, 90 = derecha). Use 'Paso manual' para avanzar.")]
        [SerializeField] private float rumboSimuladoEditor = 0f;

        private const string ClavePaso = "EvacuacionRA.LongitudPaso";

        public bool Activo { get; private set; }
        public int PasosContados { get; private set; }
        public float Recorrido => s;

        private SensoresSinRA sensores;
        private Transform fuente;
        private readonly List<Vector2> puntos = new List<Vector2>();
        private float[] acum = new float[0];
        private float[] anguloTramo = new float[0];
        private bool[] esEsquina = new bool[0];
        private float total;
        private float s;                    // metros recorridos sobre la ruta
        private int pasosLeidos;
        private bool tieneReferencia;
        private float rumboInicial;
        private float relPendiente;         // dirección relativa a conservar cuando cambia la referencia
        private float ultimoRel;
        private bool ultimoConDireccion;
        private int desvios;
        private int pasosTramo;             // pasos dados en el tramo actual (para calibrar el paso)
        private bool reactivarSesion;       // solo se vuelve a encender ARCore si funcionaba en este celular

        private void Awake()
        {
            if (panelSinRA != null) panelSinRA.SetActive(false);
            longitudPaso = Mathf.Clamp(PlayerPrefs.GetFloat(ClavePaso, longitudPaso), pasoMinimo, pasoMaximo);
            if (botonMenos != null) botonMenos.onClick.AddListener(() => CambiarPaso(-incrementoPaso));
            if (botonMas != null) botonMas.onClick.AddListener(() => CambiarPaso(incrementoPaso));
            if (botonPasoManual != null) botonPasoManual.onClick.AddListener(() => Avanzar(ultimoRel, !ultimoConDireccion));
            if (botonAlinear != null) botonAlinear.onClick.AddListener(Alinear);
        }

        // ================== Activar / desactivar ==================
        /// <summary>Lo llama InicioRutaController al pulsar "Modo sin RA".</summary>
        public bool Activar()
        {
            if (tracker == null || !tracker.Listo || tracker.Contenedor == null || tracker.Vertices.Count < 2)
            {
                Debug.LogWarning("[ModoSinRA] La ruta aún no está lista.");
                return false;
            }
            PrepararRuta(tracker.Vertices);

            if (fuente == null)
            {
                fuente = new GameObject("PosicionSinRA").transform;
                fuente.SetParent(tracker.Contenedor, false);
            }
            s = 0f; PasosContados = 0; pasosLeidos = 0; desvios = 0; pasosTramo = 0;
            tieneReferencia = false; relPendiente = 0f; ultimoRel = 0f;
            fuente.localPosition = Punto3(0f);

            if (sensores == null) sensores = new SensoresSinRA();
            sensores.Iniciar();
            ARSessionState estadoAR = ARSession.state;
            reactivarSesion = arSession != null && arSession.enabled &&
                              (estadoAR == ARSessionState.Ready || estadoAR == ARSessionState.SessionInitializing ||
                               estadoAR == ARSessionState.SessionTracking);
            if (arSession != null) arSession.enabled = false;   // sin ARCore no insiste en instalarlo; con ARCore ahorra batería

            tracker.UsarFuenteExterna(fuente, Detalle());
            if (panelSinRA != null) panelSinRA.SetActive(true);
            if (mapa != null) mapa.Construir(puntos);
            Activo = true;
            PintarPaso();
            Debug.Log($"[ModoSinRA] Activado · dirección: {sensores.Fuente} · paso {longitudPaso:0.00} m · ruta {total:0.0} m");
            return true;
        }

        public void Desactivar()
        {
            if (!Activo) return;
            Activo = false;
            sensores?.Detener();
            if (tracker != null) tracker.UsarFuenteExterna(null);
            if (panelSinRA != null) panelSinRA.SetActive(false);
            if (arSession != null && reactivarSesion) arSession.enabled = true;
        }

        private void OnApplicationPause(bool pausa)
        {
            if (!Activo || sensores == null) return;
            if (pausa) sensores.Detener();
            else
            {
                sensores.Iniciar();
                pasosLeidos = 0;
                tieneReferencia = false;   // la referencia del giroscopio puede cambiar: se conserva la última dirección
                relPendiente = ultimoRel;
            }
        }

        private void OnDestroy() => sensores?.Detener();

        // ================== Ciclo ==================
        private void Update()
        {
            if (!Activo) return;

            bool hayRumbo = ObtenerRumbo(out float rumbo);
            if (hayRumbo && !tieneReferencia)
            {
                rumboInicial = rumbo - relPendiente;
                tieneReferencia = true;
            }
            float rel = hayRumbo && tieneReferencia ? Mathf.DeltaAngle(rumboInicial, rumbo) : anguloTramo[Tramo(s)];
            ultimoRel = rel;
            ultimoConDireccion = hayRumbo && tieneReferencia;

            int pasosSensor = sensores != null ? sensores.Pasos : 0;
            int nuevos = Mathf.Clamp(pasosSensor - pasosLeidos, 0, 10);
            pasosLeidos = pasosSensor;
            for (int i = 0; i < nuevos; i++) Avanzar(rel, !(hayRumbo && tieneReferencia));

            fuente.localPosition = Punto3(s);
            tracker.UsarFuenteExterna(fuente, Detalle());
            PintarGuia(rel, hayRumbo && tieneReferencia);
            if (mapa != null) mapa.Actualizar(Punto(s), rel);
        }

        private bool ObtenerRumbo(out float rumbo)
        {
#if UNITY_EDITOR
            rumbo = rumboSimuladoEditor;
            return true;
#else
            rumbo = 0f;
            return sensores != null && sensores.TryRumbo(out rumbo);
#endif
        }

        private string Detalle()
        {
#if UNITY_EDITOR
            return "EDITOR";
#else
            return sensores == null || sensores.Fuente == "SIN_SENSORES" || !sensores.HayPasos ? "SIN_SENSORES" : sensores.Fuente;
#endif
        }

        // ================== Avance sobre la ruta (estima de pasos) ==================
        /// <summary>Un paso. 'sinDireccion' = no hay sensor de dirección: avanza siempre sobre la ruta.</summary>
        public void Avanzar(float rel, bool sinDireccion)
        {
            if (!Activo || total <= 0f) return;
            PasosContados++;
            float L = longitudPaso;

            if (sinDireccion)
            {
                s = Mathf.Min(total, s + L);
                return;
            }

            int i = Tramo(s);
            bool haySiguiente = i + 1 < anguloTramo.Length;
            float difActual = Mathf.Abs(Mathf.DeltaAngle(anguloTramo[i], rel));

            if (haySiguiente && esEsquina[i + 1] && acum[i + 1] - s <= Zona(i) &&
                Mathf.Abs(Mathf.DeltaAngle(anguloTramo[i + 1], rel)) <= toleranciaGrados)
            {
                // Giró en la esquina (quizá antes de lo estimado): se corrige la posición a la esquina
                CalibrarPaso(acum[i + 1] - acum[i]);
                s = Mathf.Max(s, acum[i + 1]) + longitudPaso;
                pasosTramo = 1;
            }
            else if (difActual <= toleranciaGrados)
            {
                float nuevo = s + L;
                // No pasa una esquina hasta que el usuario gire
                if (haySiguiente && esEsquina[i + 1] && nuevo > acum[i + 1]) nuevo = acum[i + 1];
                s = nuevo;
                pasosTramo++;
            }
            else if (i > 0 && esEsquina[i] && s - acum[i] <= Zona(i - 1) &&
                     Mathf.Abs(Mathf.DeltaAngle(anguloTramo[i - 1], rel)) <= toleranciaGrados)
            {
                s = acum[i];   // todavía va por el tramo anterior: espera en la esquina
                pasosTramo++;
            }
            else if (difActual >= 180f - toleranciaGrados)
            {
                s = Mathf.Max(0f, s - L);   // camina en sentido contrario
            }
            else
            {
                desvios++;     // camina de costado: no avanza
            }
            s = Mathf.Clamp(s, 0f, total);
        }

        private float Zona(int tramo) => Mathf.Max(zonaEsquina, zonaFraccionTramo * (acum[tramo + 1] - acum[tramo]));

        /// <summary>Al girar en una esquina se sabe el largo real del tramo: se ajusta el paso poco a poco.</summary>
        private void CalibrarPaso(float largoTramo)
        {
            if (!autoCalibrarPaso || pasosTramo < 4) return;
            float medido = largoTramo / pasosTramo;
            longitudPaso = Mathf.Clamp(longitudPaso + 0.3f * (medido - longitudPaso), pasoMinimo, pasoMaximo);
            PlayerPrefs.SetFloat(ClavePaso, longitudPaso);
            PintarPaso();
        }

        /// <summary>El usuario mira hacia donde sigue el pasillo y pulsa "Alinear".</summary>
        public void Alinear()
        {
            if (!Activo || !ObtenerRumbo(out float rumbo)) return;
            rumboInicial = rumbo - DireccionDeseada();
            tieneReferencia = true;
        }

        private void CambiarPaso(float delta)
        {
            longitudPaso = Mathf.Clamp(Mathf.Round((longitudPaso + delta) * 100f) / 100f, pasoMinimo, pasoMaximo);
            PlayerPrefs.SetFloat(ClavePaso, longitudPaso);
            PlayerPrefs.Save();
            PintarPaso();
        }

        // ================== UI ==================
        private void PintarGuia(float rel, bool conDireccion)
        {
            float dif = conDireccion ? Mathf.DeltaAngle(rel, DireccionDeseada()) : 0f;
            bool alineado = Mathf.Abs(dif) <= toleranciaFlecha;
            if (flechaGuia != null) flechaGuia.localEulerAngles = new Vector3(0f, 0f, -dif);
            if (fondoFlecha != null) fondoFlecha.color = alineado ? colorAlineado : colorGirar;
            if (textGuia != null)
            {
                string t;
                if (!conDireccion) t = "Siga el plano";
                else if (alineado) t = "Camine de frente";
                else if (Mathf.Abs(dif) > 150f) t = "Dé la vuelta";
                else t = dif > 0f ? "Gire a la derecha" : "Gire a la izquierda";
                textGuia.text = t;
                textGuia.color = alineado ? colorAlineado : colorGirar;
            }
            if (textInfo != null) textInfo.text = $"Pasos: {PasosContados}   ·   {s:0.0} m de {total:0.0} m";
        }

        private void PintarPaso()
        {
            if (textPaso != null) textPaso.text = $"Paso: {longitudPaso:0.00} m";
        }

        /// <summary>Hacia dónde hay que caminar (° respecto a la dirección del inicio), mirando un poco adelante.</summary>
        private float DireccionDeseada()
        {
            Vector2 v = Punto(Mathf.Min(total, s + distanciaMirada)) - Punto(s);
            if (v.sqrMagnitude < 0.0001f) return anguloTramo[anguloTramo.Length - 1];
            return Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
        }

        // ================== Geometría de la ruta ==================
        private void PrepararRuta(IReadOnlyList<Vector3> vertices)
        {
            puntos.Clear();
            foreach (Vector3 v in vertices) puntos.Add(new Vector2(v.x, v.z));
            int n = puntos.Count;
            acum = new float[n];
            anguloTramo = new float[n - 1];
            esEsquina = new bool[n];
            for (int i = 1; i < n; i++)
            {
                Vector2 d = puntos[i] - puntos[i - 1];
                acum[i] = acum[i - 1] + d.magnitude;
                anguloTramo[i - 1] = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;   // 0° = hacia la puerta, 90° = derecha
            }
            for (int i = 1; i < n - 1; i++)
                esEsquina[i] = Mathf.Abs(Mathf.DeltaAngle(anguloTramo[i - 1], anguloTramo[i])) > 30f;
            total = acum[n - 1];
        }

        private int Tramo(float distancia)
        {
            for (int i = 0; i < anguloTramo.Length - 1; i++)
                if (distancia < acum[i + 1]) return i;
            return Mathf.Max(0, anguloTramo.Length - 1);
        }

        private Vector2 Punto(float distancia)
        {
            if (puntos.Count == 0) return Vector2.zero;
            distancia = Mathf.Clamp(distancia, 0f, total);
            for (int i = 0; i < puntos.Count - 1; i++)
            {
                float largo = acum[i + 1] - acum[i];
                if (distancia <= acum[i + 1] || i == puntos.Count - 2)
                    return largo > 0f ? Vector2.Lerp(puntos[i], puntos[i + 1], (distancia - acum[i]) / largo) : puntos[i];
            }
            return puntos[puntos.Count - 1];
        }

        private Vector3 Punto3(float distancia)
        {
            Vector2 p = Punto(distancia);
            return new Vector3(p.x, 0f, p.y);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EvacuacionRA
{
    /// <summary>
    /// Cálculo de avance por waypoints (POIs del JSON): tramo, metros restantes, aviso de giro y llegada.
    /// v3 (AR Foundation): el estado de sensores viene de ARSession (ARCore), ya no de Vuforia.
    /// Solo calcula después de que InicioRutaController ancló la ruta.
    /// </summary>
    public class RouteProgressTracker : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private RouteLoader routeLoader;
        [SerializeField] private Transform arCamera;

        [Header("Parámetros (metros)")]
        [SerializeField] private float radioLlegada = 0.8f;
        [SerializeField] private float distanciaAvisoGiro = 1.5f;
        [SerializeField] private float histeresisSegmento = 0.2f;
        [SerializeField] private float intervaloActualizacion = 0.1f;
        [Tooltip("v2.1: un avance mayor que esto en una sola lectura se trata como salto falso del seguimiento.")]
        [SerializeField] private float saltoMaximo = 2f;
        [Tooltip("v2.1: si el salto se mantiene este tiempo, se acepta (el usuario realmente está ahí).")]
        [SerializeField] private float segundosConfirmarSalto = 1f;

        [Header("Pruebas en Editor")]
        [Tooltip("Solo en Editor: hijo de RutaStage que reemplaza a la cámara AR.")]
        [SerializeField] private Transform camaraSimulada;

        // ---------- Estado público ----------
        public bool Listo { get; private set; }
        public bool NavegacionIniciada { get; private set; }
        public bool RastreoActivo { get; private set; }
        public EstadoSeguimiento EstadoSensores { get; private set; } = EstadoSeguimiento.SinSeguimiento;
        public string DetalleSensores { get; private set; } = "CHECKING";
        public int TramoActual { get; private set; } = 1;
        public string InstruccionActual { get; private set; } = "";
        public string MensajeLlegada { get; private set; } = "";
        public float DistanciaTotal { get; private set; }
        public float DistanciaRestante { get; private set; }
        public float Avance => DistanciaTotal - DistanciaRestante;
        public float DistanciaSiguienteGiro { get; private set; } = -1f;
        public bool SiguienteGiroEsDerecha { get; private set; }
        public bool Llego { get; private set; }
        public float Progreso01 => DistanciaTotal > 0f ? Avance / DistanciaTotal : 0f;
        public int TotalTramos => Mathf.Max(1, vertices.Count - 1);
        /// <summary>Posición de cada POI intermedio sobre la ruta (0..1), para dibujar marcas en la barra de progreso.</summary>
        public float[] FraccionesPOI { get; private set; } = new float[0];

        // ---------- Eventos (Semana 12: voz + vibración) ----------
        public event Action<int> OnTramoCambiado;
        public event Action<bool, float> OnAproximacionGiro;   // esDerecha, metros al giro
        public event Action OnLlegada;
        public event Action<bool> OnRastreoCambiado;

        // ---------- Datos internos ----------
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> esquinas = new List<int>();
        private float[] acumulado;
        private int segmentoActual;
        private int ultimaEsquinaAvisada = -1;
        private float temporizador;
        private float avanceAceptado;
        private float tiempoEnSalto;
        private Transform fuenteExterna;          // v3.1: posición estimada por el Modo sin RA
        private string detalleFuenteExterna = "SIN_RA";

        /// <summary>v3.1: vértices de la ruta (POIs) en el marco local de RutaRoot: +Z = hacia la puerta.</summary>
        public IReadOnlyList<Vector3> Vertices => vertices;
        /// <summary>Contenedor (RutaRoot) en cuyo marco están los vértices.</summary>
        public Transform Contenedor => routeLoader != null ? routeLoader.Contenedor : null;
        public bool UsandoFuenteExterna => fuenteExterna != null;

        /// <summary>
        /// v3.1 · Modo sin RA: el avance se calcula con esta posición (hija de Contenedor) en lugar de la cámara AR.
        /// null = volver a usar la cámara AR. 'detalle' se muestra en el chip de sensores.
        /// </summary>
        public void UsarFuenteExterna(Transform fuente, string detalle = "SIN_RA")
        {
            fuenteExterna = fuente;
            detalleFuenteExterna = string.IsNullOrEmpty(detalle) ? "SIN_RA" : detalle;
        }

        private void OnEnable()
        {
            if (routeLoader != null)
            {
                if (routeLoader.RutaCargada) ConstruirRuta(routeLoader.Ruta);
                else routeLoader.OnRutaCargada += ConstruirRuta;
            }
        }

        private void OnDisable()
        {
            if (routeLoader != null) routeLoader.OnRutaCargada -= ConstruirRuta;
        }

        // ================== Construcción de la polilínea (POIs) ==================
        private void ConstruirRuta(RutaData ruta)
        {
            vertices.Clear(); esquinas.Clear();
            foreach (POIData p in ruta.pois) vertices.Add(new Vector3(p.posX, 0f, p.posZ));

            acumulado = new float[vertices.Count];
            for (int i = 1; i < vertices.Count; i++)
                acumulado[i] = acumulado[i - 1] + Vector3.Distance(vertices[i - 1], vertices[i]);
            DistanciaTotal = acumulado[vertices.Count - 1];
            FraccionesPOI = new float[Mathf.Max(0, vertices.Count - 2)];
            for (int i = 1; i < vertices.Count - 1; i++) FraccionesPOI[i - 1] = acumulado[i] / DistanciaTotal;

            // Una esquina es un POI intermedio donde cambia la dirección
            for (int k = 1; k < vertices.Count - 1; k++)
                if (Mathf.Abs(Vector3.Cross(vertices[k] - vertices[k - 1], vertices[k + 1] - vertices[k]).y) > 0.01f)
                    esquinas.Add(k);

            MensajeLlegada = ruta.pois[ruta.pois.Count - 1].instruccion;
            Listo = true;
            Reiniciar();
            Debug.Log($"[RouteProgressTracker] Ruta: {DistanciaTotal:0.00} m, {vertices.Count} POIs, {esquinas.Count} giros.");
        }

        // ================== Estado de la sesión de RA (ARCore) ==================
        private void ActualizarEstadoSesion()
        {
            EstadoSeguimiento estado;
            string detalle;
            bool activo;
            if (fuenteExterna != null)
            {
                FijarEstado(EstadoSeguimiento.SinRA, detalleFuenteExterna, true);
                return;
            }
#if UNITY_EDITOR
            if (camaraSimulada != null)
            {
                FijarEstado(EstadoSeguimiento.Normal, "NONE", true);
                return;
            }
#endif
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    estado = EstadoSeguimiento.NoCompatible; detalle = "UNSUPPORTED"; activo = false;
                    break;
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    estado = EstadoSeguimiento.Limitado; detalle = "INSTALLING"; activo = false;
                    break;
                case ARSessionState.SessionTracking:
                    activo = true;
                    detalle = Detalle(ARSession.notTrackingReason);
                    estado = detalle == "NONE" ? EstadoSeguimiento.Normal : EstadoSeguimiento.Limitado;
                    break;
                case ARSessionState.SessionInitializing:
                    activo = false;
                    detalle = Detalle(ARSession.notTrackingReason);
                    if (detalle == "NONE") detalle = NavegacionIniciada ? "RELOCALIZING" : "INITIALIZING";
                    estado = EstadoSeguimiento.Limitado;
                    break;
                case ARSessionState.CheckingAvailability:
                case ARSessionState.Ready:
                    estado = EstadoSeguimiento.Limitado; detalle = "CHECKING"; activo = false;
                    break;
                default:   // None: la sesión de RA no está corriendo
                    estado = EstadoSeguimiento.SinSeguimiento; detalle = "NONE"; activo = false;
                    break;
            }
            FijarEstado(estado, detalle, activo);
        }

        private void FijarEstado(EstadoSeguimiento estado, string detalle, bool activo)
        {
            EstadoSensores = estado;
            DetalleSensores = detalle;
            if (activo != RastreoActivo)
            {
                RastreoActivo = activo;
                OnRastreoCambiado?.Invoke(activo);
            }
        }

        /// <summary>Se compara por texto para no depender de los miembros exactos del enum en cada versión.</summary>
        private static string Detalle(NotTrackingReason razon)
        {
            switch (razon.ToString())
            {
                case "None": return "NONE";
                case "Initializing": return "INITIALIZING";
                case "Relocalizing": return "RELOCALIZING";
                case "InsufficientLight": return "INSUFFICIENT_LIGHT";
                case "InsufficientFeatures": return "INSUFFICIENT_FEATURES";
                case "ExcessiveMotion": return "EXCESSIVE_MOTION";
                case "CameraUnavailable": return "CAMERA_UNAVAILABLE";
                case "Unsupported": return "UNSUPPORTED";
                default: return razon.ToString().ToUpperInvariant();
            }
        }

        /// <summary>Lo llama InicioRutaController cada vez que ancla (o vuelve a anclar) la ruta.</summary>
        public void IniciarNavegacion()
        {
            Reiniciar();
            NavegacionIniciada = true;
        }

        /// <summary>Lo llama InicioRutaController al volver a la pantalla de inicio.</summary>
        public void DetenerNavegacion()
        {
            NavegacionIniciada = false;
            Reiniciar();
        }

        public void Reiniciar()
        {
            Llego = false;
            segmentoActual = 0;
            ultimaEsquinaAvisada = -1;
            temporizador = 0f;
            avanceAceptado = 0f;
            tiempoEnSalto = 0f;
            if (!Listo) return;
            TramoActual = 1;
            InstruccionActual = routeLoader.Ruta.pois[0].instruccion;
            DistanciaRestante = DistanciaTotal;
            DistanciaSiguienteGiro = esquinas.Count > 0 ? acumulado[esquinas[0]] : -1f;
        }

        // ================== Bucle principal ==================
        private void Update()
        {
            ActualizarEstadoSesion();
            if (!Listo || !NavegacionIniciada || Llego) return;

            Transform fuente = arCamera;
            bool rastreo = RastreoActivo;
#if UNITY_EDITOR
            if (camaraSimulada != null) { fuente = camaraSimulada; rastreo = true; }
#endif
            if (fuenteExterna != null) { fuente = fuenteExterna; rastreo = true; }
            if (!rastreo || fuente == null) return;

            temporizador += Time.deltaTime;
            if (temporizador < intervaloActualizacion) return;
            temporizador = 0f;

            Vector3 local = routeLoader.Contenedor.InverseTransformPoint(fuente.position);
            local.y = 0f;
            ActualizarProgreso(local);
        }

        private void ActualizarProgreso(Vector3 p)
        {
            int ultimoSegmento = vertices.Count - 2;

            // 1) Segmento más cercano, buscando solo el actual y los vecinos (v2.1: antes llegaba hasta +2,
            //    lo que con 3 tramos permitía "saltar" del inicio a la escalera)
            float tMejor;
            float dMejor = DistanciaASegmento(p, segmentoActual, out tMejor);
            int mejor = segmentoActual;
            for (int i = Mathf.Max(0, segmentoActual - 1); i <= Mathf.Min(ultimoSegmento, segmentoActual + 1); i++)
            {
                if (i == segmentoActual) continue;
                float d = DistanciaASegmento(p, i, out float t);
                if (d < dMejor - histeresisSegmento) { dMejor = d; tMejor = t; mejor = i; }
            }

            // 2) Avance y distancia restante por recorrido
            float avance = acumulado[mejor] + tMejor * (acumulado[mejor + 1] - acumulado[mejor]);

            // v2.1: filtro de saltos. Caminando se avanzan ~0.15 m por lectura; un salto de metros suele ser un
            // error momentáneo del seguimiento (relocalización). Se ignora salvo que se mantenga.
            if (avance - avanceAceptado > saltoMaximo)
            {
                tiempoEnSalto += intervaloActualizacion;
                if (tiempoEnSalto < segundosConfirmarSalto) return;
            }
            tiempoEnSalto = 0f;
            avanceAceptado = avance;
            segmentoActual = mejor;
            DistanciaRestante = Mathf.Max(0f, DistanciaTotal - avance);

            // 3) Tramo = segmento + 1; la instrucción es la del POI donde empieza el tramo
            int tramo = mejor + 1;
            if (tramo != TramoActual)
            {
                TramoActual = tramo;
                InstruccionActual = routeLoader.Ruta.pois[mejor].instruccion;
                OnTramoCambiado?.Invoke(tramo);
            }

            // 4) Próximo giro
            DistanciaSiguienteGiro = -1f;
            foreach (int k in esquinas)
            {
                if (acumulado[k] <= avance + 0.001f) continue;
                DistanciaSiguienteGiro = acumulado[k] - avance;
                SiguienteGiroEsDerecha = Vector3.Cross(vertices[k] - vertices[k - 1], vertices[k + 1] - vertices[k]).y > 0f;
                if (DistanciaSiguienteGiro <= distanciaAvisoGiro && ultimaEsquinaAvisada != k)
                {
                    ultimaEsquinaAvisada = k;
                    OnAproximacionGiro?.Invoke(SiguienteGiroEsDerecha, DistanciaSiguienteGiro);
                }
                break;
            }

            // 5) Llegada
            if (DistanciaRestante <= radioLlegada)
            {
                Llego = true;
                DistanciaRestante = 0f;
                OnLlegada?.Invoke();
            }
        }

        private float DistanciaASegmento(Vector3 p, int i, out float t)
        {
            Vector3 a = vertices[i], ab = vertices[i + 1] - vertices[i];
            float largo2 = ab.sqrMagnitude;
            t = largo2 > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / largo2) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!Listo || routeLoader == null || routeLoader.Contenedor == null) return;
            Transform c = routeLoader.Contenedor;
            for (int i = 0; i < vertices.Count - 1; i++)
            {
                Gizmos.color = i == segmentoActual ? Color.yellow : Color.green;
                Gizmos.DrawLine(c.TransformPoint(vertices[i]), c.TransformPoint(vertices[i + 1]));
            }
            Gizmos.color = Color.red;
            foreach (int k in esquinas) Gizmos.DrawWireSphere(c.TransformPoint(vertices[k]), 0.15f);
        }
#endif
    }
}

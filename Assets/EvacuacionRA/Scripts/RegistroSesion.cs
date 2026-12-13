using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace EvacuacionRA
{
    /// <summary>
    /// v2.1 · Registro automático de pruebas (evidencia para la rúbrica: pruebas y rendimiento).
    /// Cada recorrido (de INICIAR a la llegada, o a Reiniciar) agrega una fila a
    /// Application.persistentDataPath/registro_pruebas.csv y la escribe también en el log (adb logcat -s Unity).
    /// En Android 10: Android/data/com.grupo05.evacuacionra/files/registro_pruebas.csv (copiar por USB).
    /// Mide: tiempo del recorrido, tiempo hasta detectar el piso, avance, pérdidas de seguimiento,
    /// segundos sin seguimiento, uso de linterna y FPS promedio y mínimo (ventanas de 1 s).
    /// </summary>
    public class RegistroSesion : MonoBehaviour
    {
        [SerializeField] private InicioRutaController inicio;
        [SerializeField] private RouteProgressTracker tracker;
        [SerializeField] private AndroidFlashlightController linterna;
        [SerializeField] private string nombreArchivo = "registro_pruebas.csv";
        [Tooltip("Meta del plan de pruebas para llegar a la salida (s).")]
        [SerializeField] private float metaSegundos = 120f;

        public const string Encabezado =
            "fecha,dispositivo,version_app,modo_inicio,resultado,tiempo_recorrido_s,tiempo_hasta_piso_s," +
            "avance_m,distancia_total_m,perdidas_seguimiento,segundos_sin_seguimiento,linterna,fps_promedio,fps_minimo";

        /// <summary>Texto que muestra la pantalla de llegada.</summary>
        public string ResumenUltimo { get; private set; } = "";
        public string RutaArchivo => Path.Combine(Application.persistentDataPath, nombreArchivo);
        public int RecorridosGuardados { get; private set; }

        private bool enCurso;
        private float tInicio;
        private string modo = "";
        private int perdidas;
        private float segundosSinSeguimiento;
        private bool linternaUsada;

        private float ventana;
        private int cuadrosVentana;
        private float sumaFps;
        private int muestrasFps;
        private float fpsMin;

        private void OnEnable()
        {
            if (inicio != null)
            {
                inicio.OnNavegacionIniciada += AlIniciar;
                inicio.OnVueltaAlInicio += AlVolver;
            }
            if (tracker != null)
            {
                tracker.OnLlegada += AlLlegar;
                tracker.OnRastreoCambiado += AlCambiarRastreo;
            }
        }

        private void OnDisable()
        {
            if (inicio != null)
            {
                inicio.OnNavegacionIniciada -= AlIniciar;
                inicio.OnVueltaAlInicio -= AlVolver;
            }
            if (tracker != null)
            {
                tracker.OnLlegada -= AlLlegar;
                tracker.OnRastreoCambiado -= AlCambiarRastreo;
            }
        }

        private void AlIniciar(string modoInicio, bool esRecalibracion)
        {
            if (esRecalibracion && enCurso)
            {
                if (!modo.Contains("+reanclaje")) modo += "+reanclaje";   // la ruta se volvió a anclar durante el recorrido
                return;
            }
            enCurso = true;
            tInicio = Time.realtimeSinceStartup;
            modo = modoInicio;
            perdidas = 0;
            segundosSinSeguimiento = 0f;
            linternaUsada = linterna != null && linterna.Encendida;
            ventana = 0f; cuadrosVentana = 0; sumaFps = 0f; muestrasFps = 0; fpsMin = float.MaxValue;
            ResumenUltimo = "";
        }

        private void AlVolver()
        {
            if (enCurso) Guardar("reiniciado");
            enCurso = false;
        }

        private void AlLlegar()
        {
            if (!enCurso) return;
            Guardar("llegada");
            enCurso = false;
        }

        private void AlCambiarRastreo(bool activo)
        {
            if (enCurso && !activo) perdidas++;
        }

        private void Update()
        {
            if (!enCurso) return;
            float dt = Time.unscaledDeltaTime;

            if (tracker != null && !tracker.RastreoActivo)
                segundosSinSeguimiento += dt;
            if (linterna != null && linterna.Encendida) linternaUsada = true;

            cuadrosVentana++;
            ventana += dt;
            if (ventana >= 1f)
            {
                float fps = cuadrosVentana / ventana;
                sumaFps += fps;
                muestrasFps++;
                if (fps < fpsMin) fpsMin = fps;
                ventana = 0f;
                cuadrosVentana = 0;
            }
        }

        private void Guardar(string resultado)
        {
            float total = Time.realtimeSinceStartup - tInicio;
            float fpsProm = muestrasFps > 0 ? sumaFps / muestrasFps : (ventana > 0f ? cuadrosVentana / ventana : 0f);
            float fpsMinimo = muestrasFps > 0 ? fpsMin : fpsProm;
            float avance = tracker != null ? tracker.Avance : 0f;
            float distancia = tracker != null ? tracker.DistanciaTotal : 0f;
            float hastaPiso = inicio != null ? inicio.SegundosHastaPiso : -1f;

            string fila = string.Join(",", new[]
            {
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Limpiar(SystemInfo.deviceModel),
                Limpiar(Application.version),
                Limpiar(modo),
                resultado,
                F(total), F(hastaPiso), F(avance), F(distancia),
                perdidas.ToString(CultureInfo.InvariantCulture),
                F(segundosSinSeguimiento),
                linternaUsada ? "si" : "no",
                F(fpsProm), F(fpsMinimo)
            });

            try
            {
                if (!File.Exists(RutaArchivo)) File.WriteAllText(RutaArchivo, Encabezado + "\n");
                File.AppendAllText(RutaArchivo, fila + "\n");
                RecorridosGuardados++;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Registro] No se pudo escribir el CSV: " + e.Message);
            }
            Debug.Log("[Registro] " + fila);

            if (resultado == "llegada")
            {
                string cumple = total <= metaSegundos ? "cumple la meta" : "sobre la meta";
                ResumenUltimo = $"Tiempo: {Minutos(total)} ({cumple} de {Minutos(metaSegundos)})\n" +
                                $"FPS promedio: {fpsProm:0}  ·  Pérdidas de seguimiento: {perdidas}";
            }
        }

        private static string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        private static string Limpiar(string s) => string.IsNullOrEmpty(s) ? "-" : s.Replace(",", " ").Replace("\n", " ");
        private static string Minutos(float s)
        {
            int t = Mathf.Max(0, Mathf.RoundToInt(s));
            return $"{t / 60}:{t % 60:00}";
        }
    }
}

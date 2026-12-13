using System;
using UnityEngine;

namespace EvacuacionRA
{
    /// <summary>
    /// v3.1 · Sensores del celular para el Modo sin RA (no usa ARCore ni la cámara).
    ///  - Dirección: vector de rotación del juego (giroscopio, no lo afectan los fierros del edificio);
    ///    si no existe, vector de rotación (con brújula); si tampoco, acelerómetro + magnetómetro.
    ///  - Pasos: detector propio sobre el acelerómetro (no pide permisos de actividad física).
    /// Se leen los sensores de Android directamente (SensorManager), así no depende del Input System.
    /// Solo importa la dirección RELATIVA al inicio, por eso sirve también el giroscopio sin norte.
    /// </summary>
    public class SensoresSinRA
    {
        // Tipos de android.hardware.Sensor
        private const int TipoAcelerometro = 1;
        private const int TipoMagnetometro = 2;
        private const int TipoRotacion = 11;
        private const int TipoRotacionJuego = 15;
        private const int RetardoJuego = 1;   // SENSOR_DELAY_GAME (~50 lecturas/s)
        private const int RetardoUI = 2;      // SENSOR_DELAY_UI (~16 lecturas/s)

        /// <summary>m/s² sobre la gravedad para contar un paso (celular en la mano).</summary>
        public float UmbralPaso = 1.1f;
        /// <summary>Tiempo mínimo entre pasos (s). 0,3 s ≈ 3 pasos por segundo como máximo.</summary>
        public float IntervaloMinimoPaso = 0.3f;

        /// <summary>"GIROSCOPIO", "BRUJULA", "MAGNETOMETRO" o "SIN_SENSORES".</summary>
        public string Fuente { get; private set; } = "SIN_SENSORES";
        public bool Activo { get; private set; }
        public bool HayPasos { get; private set; }

        private readonly object candado = new object();
        private bool hayRumbo;
        private float senoRumbo, cosenoRumbo;
        private int pasos;

        // Detector de pasos (se ejecuta en el hilo de sensores de Android)
        private float magFiltrada = 9.81f, magBase = 9.81f;
        private bool sobreUmbral;
        private long ultimoPasoNs;
        // Respaldo con magnetómetro
        private readonly float[] gravedad = { 0f, 0f, 9.81f };
        private readonly float[] magnetico = new float[3];

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject gestor;
        private Oyente oyenteRumbo, oyenteAcelerometro, oyenteMagnetico;
#endif

        /// <summary>Rumbo actual en grados (sentido horario). Falso si aún no hay lectura.</summary>
        public bool TryRumbo(out float grados)
        {
            lock (candado)
            {
                grados = Mathf.Atan2(senoRumbo, cosenoRumbo) * Mathf.Rad2Deg;
                return hayRumbo;
            }
        }

        /// <summary>Pasos contados desde Iniciar().</summary>
        public int Pasos { get { lock (candado) return pasos; } }

        public void Iniciar()
        {
            if (Activo) return;
            lock (candado) { pasos = 0; hayRumbo = false; }
            sobreUmbral = false; ultimoPasoNs = 0; magFiltrada = magBase = 9.81f;
            Activo = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var actividad = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                    gestor = actividad.Call<AndroidJavaObject>("getSystemService", "sensor");
                if (gestor == null) { Fuente = "SIN_SENSORES"; return; }

                HayPasos = Registrar(TipoAcelerometro, RetardoJuego, out oyenteAcelerometro);
                if (Registrar(TipoRotacionJuego, RetardoUI, out oyenteRumbo)) Fuente = "GIROSCOPIO";
                else if (Registrar(TipoRotacion, RetardoUI, out oyenteRumbo)) Fuente = "BRUJULA";
                else if (HayPasos && Registrar(TipoMagnetometro, RetardoUI, out oyenteMagnetico)) Fuente = "MAGNETOMETRO";
                else Fuente = "SIN_SENSORES";
                Debug.Log($"[SensoresSinRA] Dirección: {Fuente} · pasos: {(HayPasos ? "acelerómetro" : "no")}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SensoresSinRA] No se pudieron iniciar los sensores: " + e.Message);
                Fuente = "SIN_SENSORES";
            }
#else
            Fuente = "SIN_SENSORES";   // en el Editor se simula desde ModoSinRA
#endif
        }

        public void Detener()
        {
            if (!Activo) return;
            Activo = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (gestor != null)
                {
                    if (oyenteRumbo != null) gestor.Call("unregisterListener", oyenteRumbo);
                    if (oyenteAcelerometro != null) gestor.Call("unregisterListener", oyenteAcelerometro);
                    if (oyenteMagnetico != null) gestor.Call("unregisterListener", oyenteMagnetico);
                    gestor.Dispose();
                }
            }
            catch (Exception e) { Debug.LogWarning("[SensoresSinRA] Al detener: " + e.Message); }
            gestor = null; oyenteRumbo = oyenteAcelerometro = oyenteMagnetico = null;
#endif
            HayPasos = false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private bool Registrar(int tipo, int retardo, out Oyente oyente)
        {
            oyente = null;
            AndroidJavaObject sensor = gestor.Call<AndroidJavaObject>("getDefaultSensor", tipo);
            if (sensor == null) return false;
            using (sensor)
            {
                var nuevo = new Oyente(this, tipo);
                if (!gestor.Call<bool>("registerListener", nuevo, sensor, retardo)) return false;
                oyente = nuevo;
                return true;
            }
        }

        /// <summary>Implementa android.hardware.SensorEventListener. Android lo llama en su propio hilo.</summary>
        private class Oyente : AndroidJavaProxy
        {
            private readonly SensoresSinRA dueno;
            private readonly int tipo;

            public Oyente(SensoresSinRA dueno, int tipo) : base("android.hardware.SensorEventListener")
            {
                this.dueno = dueno;
                this.tipo = tipo;
            }

            public void onSensorChanged(AndroidJavaObject evento)
            {
                if (evento == null) return;
                try
                {
                    float[] v = evento.Get<float[]>("values");
                    long t = evento.Get<long>("timestamp");
                    dueno.Procesar(tipo, v, t);
                }
                catch (Exception) { /* una lectura perdida no importa */ }
                finally { evento.Dispose(); }
            }

            public void onAccuracyChanged(AndroidJavaObject sensor, int precision)
            {
                sensor?.Dispose();
            }
        }
#endif

        // ================== Procesamiento (público para poder probarlo) ==================
        public void Procesar(int tipo, float[] v, long tiempoNs)
        {
            if (v == null || v.Length < 3 || !Activo) return;
            switch (tipo)
            {
                case TipoRotacionJuego:
                case TipoRotacion:
                {
                    float w = v.Length >= 4 ? v[3] : Mathf.Sqrt(Mathf.Max(0f, 1f - v[0] * v[0] - v[1] * v[1] - v[2] * v[2]));
                    if (RumboDesdeCuaternion(v[0], v[1], v[2], w, out float grados)) Suavizar(grados);
                    break;
                }
                case TipoAcelerometro:
                    DetectarPaso(v, tiempoNs);
                    for (int i = 0; i < 3; i++) gravedad[i] += 0.1f * (v[i] - gravedad[i]);
                    break;
                case TipoMagnetometro:
                {
                    for (int i = 0; i < 3; i++) magnetico[i] = v[i];
                    if (RumboDesdeGravedadYMagnetismo(gravedad, magnetico, out float grados)) Suavizar(grados);
                    break;
                }
            }
        }

        private void DetectarPaso(float[] a, long tiempoNs)
        {
            float mag = Mathf.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
            magFiltrada += 0.25f * (mag - magFiltrada);   // quita el temblor de la mano
            magBase += 0.02f * (mag - magBase);           // la gravedad (≈ 9,8) que se mueve lento
            float d = magFiltrada - magBase;
            if (!sobreUmbral && d > UmbralPaso && (tiempoNs - ultimoPasoNs) > (long)(IntervaloMinimoPaso * 1e9f))
            {
                sobreUmbral = true;
                ultimoPasoNs = tiempoNs;
                lock (candado) pasos++;
            }
            else if (sobreUmbral && d < 0f)
            {
                sobreUmbral = false;
            }
        }

        private void Suavizar(float grados)
        {
            float r = grados * Mathf.Deg2Rad;
            lock (candado)
            {
                if (!hayRumbo) { senoRumbo = Mathf.Sin(r); cosenoRumbo = Mathf.Cos(r); hayRumbo = true; return; }
                senoRumbo += 0.3f * (Mathf.Sin(r) - senoRumbo);
                cosenoRumbo += 0.3f * (Mathf.Cos(r) - cosenoRumbo);
            }
        }

        /// <summary>
        /// Rumbo (grados, horario) hacia donde apunta el celular: se suma el borde superior (eje Y) y la
        /// cámara trasera (eje -Z) proyectados en horizontal. Así sirve con el celular plano o vertical.
        /// Matriz R igual a SensorManager.getRotationMatrixFromVector (fila mayor; mundo = Este, Norte, Arriba).
        /// </summary>
        public static bool RumboDesdeCuaternion(float x, float y, float z, float w, out float grados)
        {
            float r1 = 2f * (x * y - z * w);
            float r2 = 2f * (x * z + y * w);
            float r4 = 1f - 2f * x * x - 2f * z * z;
            float r5 = 2f * (y * z - x * w);
            return RumboDesdeEjes(r1 - r2, r4 - r5, out grados);
        }

        /// <summary>Igual que SensorManager.getRotationMatrix: H = E × A, M = A × H.</summary>
        public static bool RumboDesdeGravedadYMagnetismo(float[] g, float[] e, out float grados)
        {
            grados = 0f;
            float hx = e[1] * g[2] - e[2] * g[1];
            float hy = e[2] * g[0] - e[0] * g[2];
            float hz = e[0] * g[1] - e[1] * g[0];
            float normaH = Mathf.Sqrt(hx * hx + hy * hy + hz * hz);
            float normaA = Mathf.Sqrt(g[0] * g[0] + g[1] * g[1] + g[2] * g[2]);
            if (normaH < 0.1f || normaA < 0.1f) return false;
            hx /= normaH; hy /= normaH; hz /= normaH;
            float ax = g[0] / normaA, ay = g[1] / normaA, az = g[2] / normaA;
            float my = az * hx - ax * hz;
            float mz = ax * hy - ay * hx;
            return RumboDesdeEjes(hy - hz, my - mz, out grados);
        }

        private static bool RumboDesdeEjes(float este, float norte, out float grados)
        {
            grados = Mathf.Atan2(este, norte) * Mathf.Rad2Deg;
            return este * este + norte * norte > 1e-4f;
        }
    }
}

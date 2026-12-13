using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EvacuacionRA
{
    /// <summary>
    /// v2.1 · Retroalimentación multimodal (accesibilidad, Semana 13): voz en español, vibración y tonos.
    /// El usuario no necesita mirar la pantalla todo el tiempo: cada evento importante se anuncia.
    ///  - Inicio: tono + vibración corta + "Ruta lista..."
    ///  - Aviso de giro (a 1.5 m): tono doble + vibración + "En unos pasos, gire a la ..."
    ///  - Cambio de tramo: se lee la instrucción del tramo
    ///  - Pérdida de seguimiento (más de 1.5 s): tono grave + vibración + aviso
    ///  - Llegada: melodía + vibración larga + mensaje de llegada
    /// La voz usa el TextToSpeech de Android (sin internet si el celular tiene la voz instalada).
    /// Si la voz no está disponible, quedan los tonos y la vibración. Nada de esto puede detener la app.
    /// El botón "Voz" de la pantalla de inicio la activa o desactiva (se recuerda entre sesiones).
    /// </summary>
    public class FeedbackMultimodal : MonoBehaviour
    {
        [SerializeField] private InicioRutaController inicio;
        [SerializeField] private RouteProgressTracker tracker;
        [SerializeField] private Button botonVoz;
        [SerializeField] private TMP_Text textoBotonVoz;
        [SerializeField] private bool vozActiva = true;
        [SerializeField] private bool vibracionActiva = true;
        [SerializeField] private float segundosAntesDeAvisarPerdida = 1.5f;
        [Range(0f, 1f)] [SerializeField] private float volumenTonos = 0.6f;

        private const string ClaveVoz = "EvacuacionRA.Voz";
        private AudioSource fuente;
        private AudioClip tonoInicio, tonoGiro, tonoLlegada, tonoAlerta;
        private VozAndroid voz;
        private Coroutine avisoPerdida;

        public bool VozActiva => vozActiva;

        private void Awake()
        {
            fuente = gameObject.AddComponent<AudioSource>();
            fuente.playOnAwake = false;
            fuente.spatialBlend = 0f;
            fuente.volume = volumenTonos;

            tonoInicio = CrearTono("tono_inicio", new[] { 880f, 1175f }, 0.12f);
            tonoGiro = CrearTono("tono_giro", new[] { 988f, 988f }, 0.10f);
            tonoLlegada = CrearTono("tono_llegada", new[] { 1047f, 1319f, 1568f }, 0.14f);
            tonoAlerta = CrearTono("tono_alerta", new[] { 440f, 330f }, 0.18f);

            vozActiva = PlayerPrefs.GetInt(ClaveVoz, vozActiva ? 1 : 0) == 1;
            if (botonVoz != null) botonVoz.onClick.AddListener(AlternarVoz);
            PintarBotonVoz();
        }

        private void Start()
        {
            voz = new VozAndroid();
            voz.Inicializar();
        }

        private void OnEnable()
        {
            if (inicio != null) inicio.OnNavegacionIniciada += AlIniciar;
            if (tracker != null)
            {
                tracker.OnAproximacionGiro += AlAproximarGiro;
                tracker.OnTramoCambiado += AlCambiarTramo;
                tracker.OnLlegada += AlLlegar;
                tracker.OnRastreoCambiado += AlCambiarRastreo;
            }
        }

        private void OnDisable()
        {
            if (inicio != null) inicio.OnNavegacionIniciada -= AlIniciar;
            if (tracker != null)
            {
                tracker.OnAproximacionGiro -= AlAproximarGiro;
                tracker.OnTramoCambiado -= AlCambiarTramo;
                tracker.OnLlegada -= AlLlegar;
                tracker.OnRastreoCambiado -= AlCambiarRastreo;
            }
        }

        private void OnDestroy()
        {
            voz?.Cerrar();
        }

        // ================== Eventos ==================
        private void AlIniciar(string modo, bool esRecalibracion)
        {
            Tocar(tonoInicio);
            Vibrar(80);
            if (esRecalibracion) { Hablar("Ruta corregida."); return; }
            string instruccion = tracker != null ? tracker.InstruccionActual : "";
            string guia = modo == "sin_ra" ? "Camine hacia donde indica la flecha de la pantalla." : "Siga las flechas verdes.";
            Hablar($"Ruta lista. {instruccion}. {guia}");
        }

        private void AlAproximarGiro(bool esDerecha, float metros)
        {
            Tocar(tonoGiro);
            Vibrar(200);
            Hablar(esDerecha ? "En unos pasos, gire a la derecha." : "En unos pasos, gire a la izquierda.");
        }

        private void AlCambiarTramo(int tramo)
        {
            if (tramo <= 1 || tracker == null || tracker.Llego) return;
            Hablar(tracker.InstruccionActual);
        }

        private void AlLlegar()
        {
            if (avisoPerdida != null) { StopCoroutine(avisoPerdida); avisoPerdida = null; }
            Tocar(tonoLlegada);
            Vibrar(600);
            string mensaje = tracker != null ? tracker.MensajeLlegada : "Llegó a la zona segura.";
            Hablar(mensaje + " Baje por la escalera con calma.");
        }

        private void AlCambiarRastreo(bool activo)
        {
            if (inicio == null || !inicio.Iniciado || tracker == null || tracker.Llego) return;
            if (!activo)
            {
                if (avisoPerdida == null) avisoPerdida = StartCoroutine(AvisarPerdida());
            }
            else if (avisoPerdida != null)
            {
                StopCoroutine(avisoPerdida);
                avisoPerdida = null;
            }
        }

        private IEnumerator AvisarPerdida()
        {
            // Espera un momento: el seguimiento suele recuperarse solo y no queremos alarmar por un parpadeo.
            yield return new WaitForSeconds(segundosAntesDeAvisarPerdida);
            avisoPerdida = null;
            if (inicio.Iniciado && !tracker.RastreoActivo && !tracker.Llego)
            {
                Tocar(tonoAlerta);
                Vibrar(300);
                Hablar("Perdí el seguimiento. Apunte la cámara al piso y avance despacio. Si no se recupera, vuelva a la señal y pulse Reiniciar.");
            }
        }

        // ================== Voz ==================
        public void AlternarVoz()
        {
            vozActiva = !vozActiva;
            PlayerPrefs.SetInt(ClaveVoz, vozActiva ? 1 : 0);
            PlayerPrefs.Save();
            PintarBotonVoz();
            if (vozActiva) Hablar("Voz activada.");
            else voz?.Detener();
        }

        private void PintarBotonVoz()
        {
            if (textoBotonVoz != null) textoBotonVoz.text = vozActiva ? "Voz: SÍ" : "Voz: NO";
        }

        private void Hablar(string texto)
        {
            if (!vozActiva || voz == null || string.IsNullOrEmpty(texto)) return;
            voz.Hablar(ParaVoz(texto));
        }

        /// <summary>Convierte abreviaturas del JSON a palabras que el sintetizador lea bien.</summary>
        private static string ParaVoz(string t)
        {
            return t.Replace("2do", "segundo").Replace("1er", "primer").Replace("3er", "tercer")
                    .Replace("(EXIT)", "").Replace("→", " ").Replace("¡", "").Replace("!", ".");
        }

        // ================== Tonos y vibración ==================
        private void Tocar(AudioClip clip)
        {
            if (fuente != null && clip != null) fuente.PlayOneShot(clip);
        }

        private static AudioClip CrearTono(string nombre, float[] notas, float duracionNota)
        {
            const int frecuencia = 44100;
            int porNota = Mathf.RoundToInt(frecuencia * duracionNota);
            float[] datos = new float[porNota * notas.Length];
            for (int n = 0; n < notas.Length; n++)
            {
                for (int i = 0; i < porNota; i++)
                {
                    float t = (float)i / frecuencia;
                    float ataque = Mathf.Clamp01(i / (frecuencia * 0.005f));
                    float caida = Mathf.Exp(-t * 18f);
                    datos[n * porNota + i] = Mathf.Sin(2f * Mathf.PI * notas[n] * t) * ataque * caida * 0.8f;
                }
            }
            AudioClip clip = AudioClip.Create(nombre, datos.Length, 1, frecuencia, false);
            clip.SetData(datos, 0);
            return clip;
        }

        private void Vibrar(long milisegundos)
        {
            if (!vibracionActiva) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var actividad = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var vibrador = actividad.Call<AndroidJavaObject>("getSystemService", "vibrator"))
                {
                    if (vibrador != null)
                    {
                        vibrador.Call("vibrate", milisegundos);
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Feedback] Vibración: " + e.Message);
            }
            Handheld.Vibrate();   // respaldo; además hace que Unity agregue el permiso VIBRATE
#endif
        }

        // =====================================================================
        // Text-to-Speech de Android (sin plugins: JNI directo)
        // =====================================================================
        private sealed class VozAndroid
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            private AndroidJavaObject tts;
            private volatile bool listo;
            private bool configurada;
            private IntPtr metodoSpeak = IntPtr.Zero;

            private sealed class Oyente : AndroidJavaProxy
            {
                private readonly VozAndroid voz;
                public Oyente(VozAndroid voz) : base("android.speech.tts.TextToSpeech$OnInitListener") { this.voz = voz; }
                public void onInit(int status) { voz.listo = status == 0; }   // 0 = TextToSpeech.SUCCESS
            }

            public void Inicializar()
            {
                try
                {
                    using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var actividad = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", actividad, new Oyente(this));
                    }
                }
                catch (Exception e)
                {
                    tts = null;
                    Debug.LogWarning("[Voz] TextToSpeech no disponible: " + e.Message);
                }
            }

            private void Configurar()
            {
                configurada = true;
                try
                {
                    int r;
                    using (var peru = new AndroidJavaObject("java.util.Locale", "es", "PE"))
                        r = tts.Call<int>("setLanguage", peru);
                    if (r < 0)   // LANG_MISSING_DATA (-1) o LANG_NOT_SUPPORTED (-2)
                        using (var es = new AndroidJavaObject("java.util.Locale", "es"))
                            r = tts.Call<int>("setLanguage", es);
                    if (r < 0) Debug.LogWarning("[Voz] El celular no tiene voz en español instalada.");
                    tts.Call<int>("setSpeechRate", 1.0f);

                    IntPtr clase = AndroidJNI.GetObjectClass(tts.GetRawObject());
                    metodoSpeak = AndroidJNI.GetMethodID(clase, "speak",
                        "(Ljava/lang/CharSequence;ILandroid/os/Bundle;Ljava/lang/String;)I");
                    AndroidJNI.DeleteLocalRef(clase);
                    if (AndroidJNI.ExceptionOccurred() != IntPtr.Zero) { AndroidJNI.ExceptionClear(); metodoSpeak = IntPtr.Zero; }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Voz] No se pudo configurar el idioma: " + e.Message);
                }
            }

            public void Hablar(string texto)
            {
                if (tts == null || !listo) return;
                if (!configurada) Configurar();
                if (metodoSpeak == IntPtr.Zero) return;
                IntPtr jTexto = IntPtr.Zero, jId = IntPtr.Zero;
                try
                {
                    jTexto = AndroidJNI.NewStringUTF(texto);
                    jId = AndroidJNI.NewStringUTF("evacuacion");
                    jvalue[] args = new jvalue[4];
                    args[0].l = jTexto;
                    args[1].i = 0;               // TextToSpeech.QUEUE_FLUSH: la indicación nueva reemplaza a la anterior
                    args[2].l = IntPtr.Zero;     // Bundle de parámetros: ninguno
                    args[3].l = jId;
                    AndroidJNI.CallIntMethod(tts.GetRawObject(), metodoSpeak, args);
                    if (AndroidJNI.ExceptionOccurred() != IntPtr.Zero) AndroidJNI.ExceptionClear();
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Voz] " + e.Message);
                }
                finally
                {
                    if (jTexto != IntPtr.Zero) AndroidJNI.DeleteLocalRef(jTexto);
                    if (jId != IntPtr.Zero) AndroidJNI.DeleteLocalRef(jId);
                }
            }

            public void Detener()
            {
                try { if (tts != null && listo) tts.Call<int>("stop"); } catch (Exception) { }
            }

            public void Cerrar()
            {
                try { if (tts != null) { tts.Call("shutdown"); tts.Dispose(); } } catch (Exception) { }
                tts = null;
            }
#else
            public void Inicializar() { }
            public void Hablar(string texto) { Debug.Log("[Voz] " + texto); }
            public void Detener() { }
            public void Cerrar() { }
#endif
        }
    }
}

using TMPro;
using UnityEngine;

namespace EvacuacionRA
{
    /// <summary>
    /// v2.1 · Ajustes de la app en el celular (estabilidad durante la demo):
    ///  - La pantalla no se apaga mientras la app está abierta (el usuario camina sin tocarla).
    ///  - Cuadros por segundo objetivo fijos.
    ///  - Botón "Atrás" de Android: durante el recorrido vuelve al inicio; en el inicio, dos pulsaciones cierran la app.
    /// </summary>
    public class AppConfig : MonoBehaviour
    {
        [SerializeField] private InicioRutaController inicio;
        [SerializeField] private GameObject panelAviso;
        [SerializeField] private TMP_Text textoAviso;
        [SerializeField] private int fpsObjetivo = 60;
        [SerializeField] private float segundosAviso = 2f;

        private float ultimoAtras = -10f;
        private float ocultarAvisoEn;

        private void Awake()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fpsObjetivo;
            if (panelAviso != null) panelAviso.SetActive(false);
        }

        private void Update()
        {
            if (BotonAtras())
            {
                if (inicio != null && inicio.Iniciado)
                {
                    inicio.VolverAlInicio();
                }
                else if (Time.unscaledTime - ultimoAtras < segundosAviso)
                {
                    Application.Quit();
                }
                else
                {
                    ultimoAtras = Time.unscaledTime;
                    Aviso("Pulse Atrás otra vez para salir");
                }
            }

            if (panelAviso != null && panelAviso.activeSelf && Time.unscaledTime > ocultarAvisoEn)
                panelAviso.SetActive(false);
        }

        public void Aviso(string texto)
        {
            if (panelAviso == null) return;
            if (textoAviso != null) textoAviso.text = texto;
            panelAviso.SetActive(true);
            ocultarAvisoEn = Time.unscaledTime + segundosAviso;
        }

        private static bool BotonAtras()
        {
#if ENABLE_INPUT_SYSTEM
            var teclado = UnityEngine.InputSystem.Keyboard.current;   // en Android, "Atrás" llega como Escape
            if (teclado != null && teclado.escapeKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) return true;
#endif
            return false;
        }
    }
}

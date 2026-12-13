using System;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using Image = UnityEngine.UI.Image;

namespace EvacuacionRA
{
    /// <summary>
    /// Linterna LED con estado visual en el botón (ámbar = apagada, blanco = encendida).
    /// v3 (AR Foundation): como ARCore está usando la cámara, la linterna se pide a la cámara de AR
    /// (XRCameraSubsystem.requestedCameraTorchMode, AR Foundation 6.1 o superior). Si no se puede,
    /// se intenta con CameraManager de Android (setTorchMode), que solo funciona si la cámara está libre.
    /// Va en Button_Linterna; su OnClick llama a ToggleFlashlight().
    /// </summary>
    public class AndroidFlashlightController : MonoBehaviour
    {
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private TMP_Text textoBoton;
        [SerializeField] private Image fondoBoton;
        [SerializeField] private string textoEncendida = "Apagar luz";
        [SerializeField] private string textoApagada = "Linterna";
        [SerializeField] private string textoNoDisponible = "Sin linterna";
        [SerializeField] private Color colorApagada = new Color(1f, 0.77f, 0f);    // ámbar
        [SerializeField] private Color colorEncendida = Color.white;

        public bool Encendida { get; private set; }
        private bool noDisponible;

        private void Start()
        {
            if (cameraManager == null) cameraManager = FindFirstObjectByType<ARCameraManager>();
            Pintar();
        }

        public void ToggleFlashlight()
        {
            bool nuevo = !Encendida;
            bool ok = IntentarConAR(nuevo) || IntentarConAndroid(nuevo);
            if (ok)
            {
                Encendida = nuevo;
                noDisponible = false;
            }
            else
            {
                noDisponible = true;
                Debug.LogWarning("[Linterna] Este celular no permitió cambiar la linterna mientras ARCore usa la cámara.");
            }
            Pintar();
        }

        private void Pintar()
        {
            if (textoBoton != null) textoBoton.text = Encendida ? textoEncendida : (noDisponible ? textoNoDisponible : textoApagada);
            if (fondoBoton != null) fondoBoton.color = Encendida ? colorEncendida : colorApagada;
        }

        /// <summary>Por reflexión, para compilar igual con AR Foundation 6.0 (sin API de linterna) y 6.1+.</summary>
        private bool IntentarConAR(bool encender)
        {
            try
            {
                if (cameraManager == null) return false;
                object subsistema = cameraManager.subsystem;
                if (subsistema == null) return false;
                Type tipo = subsistema.GetType();

                MethodInfo soporta = tipo.GetMethod("DoesCurrentCameraSupportTorch", Type.EmptyTypes);
                if (soporta != null && soporta.Invoke(subsistema, null) is bool admite && !admite) return false;

                PropertyInfo modo = tipo.GetProperty("requestedCameraTorchMode");
                if (modo == null || !modo.CanWrite) return false;
                modo.SetValue(subsistema, Enum.Parse(modo.PropertyType, encender ? "On" : "Off"));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Linterna] AR: {e.Message}");
                return false;
            }
        }

        private static bool IntentarConAndroid(bool encender)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var actividad = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var cameraManager = actividad.Call<AndroidJavaObject>("getSystemService", "camera"))
                {
                    string[] ids = cameraManager.Call<string[]>("getCameraIdList");
                    if (ids == null || ids.Length == 0) return false;
                    cameraManager.Call("setTorchMode", ids[0], encender);   // id 0 = cámara trasera en la mayoría de equipos
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Linterna] Android: {e.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        private void OnApplicationPause(bool pausa)
        {
            if (pausa && Encendida) ToggleFlashlight();   // no dejar la linterna encendida en segundo plano
        }
    }
}

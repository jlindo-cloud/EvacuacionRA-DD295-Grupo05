using UnityEngine;

namespace EvacuacionRA
{
    /// <summary>
    /// Ajusta este RectTransform al área segura de la pantalla (muesca, cámara frontal,
    /// barra de gestos), para que ningún botón ni texto quede tapado. Va en el contenedor "AreaSegura".
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform rt;
        private Rect ultimaArea;
        private Vector2Int ultimaPantalla;

        private void Awake()
        {
            rt = (RectTransform)transform;
            Aplicar();
        }

        private void Update()
        {
            if (Screen.safeArea != ultimaArea || ultimaPantalla.x != Screen.width || ultimaPantalla.y != Screen.height)
                Aplicar();
        }

        private void Aplicar()
        {
            ultimaArea = Screen.safeArea;
            ultimaPantalla = new Vector2Int(Screen.width, Screen.height);
            if (Screen.width <= 0 || Screen.height <= 0) return;

            Vector2 min = ultimaArea.position;
            Vector2 max = ultimaArea.position + ultimaArea.size;
            min.x /= Screen.width; min.y /= Screen.height;
            max.x /= Screen.width; max.y /= Screen.height;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}

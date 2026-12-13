using UnityEngine;

namespace EvacuacionRA
{
    /// <summary>
    /// Pulso luminoso de la flecha (canal Emission del material URP Lit).
    /// Usa MaterialPropertyBlock: no crea una copia del material por flecha.
    /// El desfase por orden de aparición crea una "ola" que avanza hacia la salida.
    /// Va en la RAÍZ del prefab de la flecha; anima todos los Renderers hijos.
    /// </summary>
    public class PulseEffect3D : MonoBehaviour
    {
        [SerializeField] private Color colorEmision = new Color(0f, 1f, 0.4f);   // #00FF66
        [SerializeField] private float intensidadMin = 0.4f;
        [SerializeField] private float intensidadMax = 2.5f;
        [SerializeField] private float velocidad = 3f;                            // radianes por segundo
        [Tooltip("Desfase entre flechas consecutivas (s). 0 = todas pulsan a la vez.")]
        [SerializeField] private float desfasePorFlecha = 0.12f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private Renderer[] renders;
        private MaterialPropertyBlock bloque;
        private float desfase;

        private void Awake()
        {
            renders = GetComponentsInChildren<Renderer>();
            bloque = new MaterialPropertyBlock();
            // El material debe tener Emission activado en el Inspector (activa la palabra clave _EMISSION)
        }

        private void OnEnable()
        {
            // Las flechas se crean en orden dentro de RutaRoot: el índice da el desfase
            desfase = transform.GetSiblingIndex() * desfasePorFlecha;
        }

        private void Update()
        {
            float t = 0.5f + 0.5f * Mathf.Sin((Time.time - desfase) * velocidad);
            float intensidad = Mathf.Lerp(intensidadMin, intensidadMax, t);
            foreach (Renderer r in renders)
            {
                r.GetPropertyBlock(bloque);
                bloque.SetColor(EmissionColorId, colorEmision * intensidad);
                r.SetPropertyBlock(bloque);
            }
        }
    }
}

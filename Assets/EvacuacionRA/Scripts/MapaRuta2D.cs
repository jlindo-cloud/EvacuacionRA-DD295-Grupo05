using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace EvacuacionRA
{
    /// <summary>
    /// v3.1 · Plano 2D de la ruta para el Modo sin RA. Se dibuja con imágenes de UI a partir de los POIs:
    /// arriba = la dirección en que el usuario miraba al iniciar (hacia la puerta).
    /// Muestra el tramo recorrido, los POIs, la salida y un marcador con la dirección del celular.
    /// </summary>
    public class MapaRuta2D : MonoBehaviour
    {
        [SerializeField] private RectTransform area;
        [SerializeField] private Sprite spriteLinea;
        [SerializeField] private Sprite spriteCirculo;
        [SerializeField] private Sprite spriteFlecha;
        [SerializeField] private Color colorRuta = new Color(1f, 1f, 1f, 0.25f);
        [SerializeField] private Color colorRecorrido = new Color(0f, 1f, 0.4f, 0.9f);
        [SerializeField] private Color colorPOI = new Color(0.69f, 0.75f, 0.77f);
        [SerializeField] private Color colorMeta = new Color(0f, 1f, 0.4f);
        [SerializeField] private Color colorUsuario = new Color(1f, 0.77f, 0f);
        [SerializeField] private float grosor = 18f;
        [SerializeField] private float margen = 70f;

        private readonly List<GameObject> creados = new List<GameObject>();
        private readonly List<Vector2> puntos = new List<Vector2>();
        private readonly List<Image> recorridos = new List<Image>();
        private float[] acum = new float[0];
        private RectTransform marcador;
        private float escala = 1f;
        private Vector2 centro;

        public void Construir(IReadOnlyList<Vector2> ruta)
        {
            if (area == null) area = (RectTransform)transform;
            foreach (GameObject go in creados) if (go != null) Destroy(go);
            creados.Clear(); recorridos.Clear(); puntos.Clear();
            if (ruta == null || ruta.Count < 2) return;
            puntos.AddRange(ruta);

            Vector2 min = puntos[0], max = puntos[0];
            foreach (Vector2 p in puntos) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            Rect r = area.rect;
            float ancho = Mathf.Max(10f, r.width - 2f * margen), alto = Mathf.Max(10f, r.height - 2f * margen);
            escala = Mathf.Min(ancho / Mathf.Max(0.5f, max.x - min.x), alto / Mathf.Max(0.5f, max.y - min.y));
            centro = (min + max) * 0.5f;

            acum = new float[puntos.Count];
            for (int i = 1; i < puntos.Count; i++) acum[i] = acum[i - 1] + Vector2.Distance(puntos[i - 1], puntos[i]);

            for (int i = 0; i < puntos.Count - 1; i++) Linea(puntos[i], puntos[i + 1], colorRuta, grosor);
            for (int i = 0; i < puntos.Count - 1; i++) recorridos.Add(Linea(puntos[i], puntos[i], colorRecorrido, grosor));
            for (int i = 1; i < puntos.Count - 1; i++) Circulo(puntos[i], 30f, colorPOI);
            Circulo(puntos[0], 34f, Color.white);
            Circulo(puntos[puntos.Count - 1], 60f, colorMeta);
            Etiqueta("INICIO", puntos[0], Color.white);
            Etiqueta("SALIDA", puntos[puntos.Count - 1], colorMeta);

            // Marcador del usuario: círculo + flecha con la dirección del celular
            marcador = NuevoNodo("Marcador_Usuario");
            marcador.sizeDelta = new Vector2(84f, 84f);
            Image halo = marcador.gameObject.AddComponent<Image>();
            halo.sprite = spriteCirculo;
            halo.color = new Color(colorUsuario.r, colorUsuario.g, colorUsuario.b, 0.3f);
            halo.raycastTarget = false;
            RectTransform flecha = NuevoNodo("Flecha", marcador);
            flecha.sizeDelta = new Vector2(60f, 60f);
            Image imgFlecha = flecha.gameObject.AddComponent<Image>();
            imgFlecha.sprite = spriteFlecha != null ? spriteFlecha : spriteCirculo;
            imgFlecha.color = colorUsuario;
            imgFlecha.preserveAspect = true;
            imgFlecha.raycastTarget = false;
            Actualizar(puntos[0], 0f);
        }

        /// <summary>posición en metros (x, z de la ruta) y dirección del celular (° horario respecto al inicio).</summary>
        public void Actualizar(Vector2 posicion, float direccionGrados)
        {
            if (marcador == null) return;
            marcador.anchoredPosition = AUI(posicion);
            marcador.localEulerAngles = new Vector3(0f, 0f, -direccionGrados);

            // Pinta el tramo recorrido hasta el punto de la ruta más cercano al marcador
            float s = DistanciaSobreRuta(posicion);
            for (int i = 0; i < recorridos.Count; i++)
            {
                float largo = acum[i + 1] - acum[i];
                float f = largo > 0f ? Mathf.Clamp01((s - acum[i]) / largo) : 0f;
                RectTransform rt = recorridos[i].rectTransform;
                rt.sizeDelta = new Vector2(Vector2.Distance(AUI(puntos[i]), AUI(puntos[i + 1])) * f, grosor);
            }
        }

        private float DistanciaSobreRuta(Vector2 p)
        {
            float mejor = float.MaxValue, s = 0f;
            for (int i = 0; i < puntos.Count - 1; i++)
            {
                Vector2 a = puntos[i], b = puntos[i + 1], ab = b - a;
                float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d = (a + ab * t - p).sqrMagnitude;
                if (d < mejor) { mejor = d; s = acum[i] + ab.magnitude * t; }
            }
            return s;
        }

        private Vector2 AUI(Vector2 p) => (p - centro) * escala;

        private Image Linea(Vector2 a, Vector2 b, Color color, float grueso)
        {
            RectTransform rt = NuevoNodo("Linea");
            rt.pivot = new Vector2(0f, 0.5f);
            Vector2 ua = AUI(a), ub = AUI(b);
            rt.anchoredPosition = ua;
            rt.sizeDelta = new Vector2(Vector2.Distance(ua, ub), grueso);
            // Para un segmento de largo 0 (recorrido vacío) se usa la dirección del tramo siguiente
            Vector2 dir = ub - ua;
            if (dir.sqrMagnitude < 0.01f)
            {
                int i = puntos.IndexOf(a);
                if (i >= 0 && i + 1 < puntos.Count) dir = AUI(puntos[i + 1]) - ua;
            }
            rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = spriteLinea;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private void Circulo(Vector2 p, float tam, Color color)
        {
            RectTransform rt = NuevoNodo("Punto");
            rt.anchoredPosition = AUI(p);
            rt.sizeDelta = new Vector2(tam, tam);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = spriteCirculo;
            img.color = color;
            img.raycastTarget = false;
        }

        private void Etiqueta(string texto, Vector2 p, Color color)
        {
            RectTransform rt = NuevoNodo("Etiqueta_" + texto);
            Vector2 ui = AUI(p);
            // Debajo del punto si hay espacio; si no, encima
            rt.anchoredPosition = ui + new Vector2(0f, ui.y < 0f ? 48f : -48f);
            rt.sizeDelta = new Vector2(220f, 44f);
            TextMeshProUGUI t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = texto;
            t.fontSize = 28;
            t.fontStyle = FontStyles.Bold;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
        }

        private RectTransform NuevoNodo(string nombre, Transform padre = null)
        {
            GameObject go = new GameObject(nombre, typeof(RectTransform));
            go.layer = gameObject.layer;
            go.transform.SetParent(padre != null ? padre : area, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            if (padre == null) creados.Add(go);
            return rt;
        }
    }
}

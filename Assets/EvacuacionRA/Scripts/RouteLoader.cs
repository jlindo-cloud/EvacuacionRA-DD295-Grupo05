using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace EvacuacionRA
{
    /// <summary>
    /// v3 (Semana 11): lee los POIs de RutaEvacuacion.json, crea un objeto por POI
    /// y genera las flechas automáticamente entre cada par de POIs, todo dentro de RutaRoot.
    /// </summary>
    public class RouteLoader : MonoBehaviour
    {
        [Header("Archivo de ruta (StreamingAssets)")]
        [SerializeField] private string nombreArchivo = "RutaEvacuacion.json";

        [Header("Destino")]
        [SerializeField] private Transform rutaRoot;                // hijo de RutaStage
        [SerializeField] private GameObject prefabFlecha;           // prefab con PulseEffect3D
        [Tooltip("Rotación extra si el modelo de la flecha no mira hacia +Z por defecto.")]
        [SerializeField] private Vector3 rotacionBasePrefab = Vector3.zero;

        [Header("Depuración")]
        [Tooltip("Muestra una esfera pequeña en cada POI (desactivar en el APK final).")]
        [SerializeField] private bool mostrarMarcadoresPOI = false;

        public RutaData Ruta { get; private set; }
        public Transform Contenedor => rutaRoot;
        public bool RutaCargada { get; private set; }
        public IReadOnlyList<Transform> POIs => pois;

        public event Action<RutaData> OnRutaCargada;

        private readonly List<Transform> pois = new List<Transform>();

        private IEnumerator Start()
        {
            string ruta = System.IO.Path.Combine(Application.streamingAssetsPath, nombreArchivo);
            if (!ruta.Contains("://")) ruta = "file://" + ruta;   // Editor/Windows; en Android ya viene "jar:file://"

            using (UnityWebRequest req = UnityWebRequest.Get(ruta))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError($"[RouteLoader] No se pudo leer {ruta}: {req.error}");
                    yield break;
                }
                Ruta = JsonUtility.FromJson<RutaData>(req.downloadHandler.text);
            }

            if (Ruta == null || Ruta.pois == null || Ruta.pois.Count < 2)
            {
                Debug.LogError("[RouteLoader] El JSON necesita al menos 2 POIs.");
                yield break;
            }

            ConstruirRuta();
            RutaCargada = true;
            OnRutaCargada?.Invoke(Ruta);
        }

        private void ConstruirRuta()
        {
            // Limpia lo que hubiera dentro de RutaRoot (POIs o flechas de prueba)
            for (int i = rutaRoot.childCount - 1; i >= 0; i--)
                Destroy(rutaRoot.GetChild(i).gameObject);
            pois.Clear();

            // 1) Un objeto vacío por POI (útil para depurar y para futuras extensiones)
            foreach (POIData p in Ruta.pois)
            {
                GameObject go = mostrarMarcadoresPOI
                    ? GameObject.CreatePrimitive(PrimitiveType.Sphere)
                    : new GameObject();
                go.name = p.id;
                go.transform.SetParent(rutaRoot, false);
                go.transform.localPosition = new Vector3(p.posX, 0f, p.posZ);
                if (mostrarMarcadoresPOI)
                {
                    go.transform.localScale = Vector3.one * 0.15f;
                    Destroy(go.GetComponent<Collider>());
                }
                pois.Add(go.transform);
            }

            // 2) Flechas entre cada par de POIs
            int total = 0;
            for (int i = 0; i < Ruta.pois.Count - 1; i++)
            {
                Vector3 a = PosicionLocal(i), b = PosicionLocal(i + 1);
                float largo = Vector3.Distance(a, b);
                if (largo < 0.01f) continue;

                int n = Mathf.Max(1, Mathf.CeilToInt(largo / Ruta.distanciaEntreFlechas - 0.0001f));
                Vector3 dir = (b - a) / largo;

                for (int k = 1; k <= n; k++)
                {
                    Vector3 pos = Vector3.Lerp(a, b, (float)k / n);
                    Vector3 mirar = dir;
                    // La flecha que cae en un POI intermedio apunta ya hacia el siguiente tramo (anticipa el giro)
                    if (k == n && i < Ruta.pois.Count - 2)
                        mirar = (PosicionLocal(i + 2) - b).normalized;

                    GameObject flecha = Instantiate(prefabFlecha, rutaRoot);
                    flecha.name = $"Flecha_T{i + 1}_{k:00}";
                    flecha.transform.localPosition = pos + Vector3.up * Ruta.alturaFlechas;
                    flecha.transform.localRotation = Quaternion.LookRotation(mirar, Vector3.up)
                                                   * Quaternion.Euler(rotacionBasePrefab);
                    total++;
                }
            }

            Debug.Log($"[RouteLoader] {Ruta.pois.Count} POIs, {total} flechas generadas.");
        }

        private Vector3 PosicionLocal(int i) => new Vector3(Ruta.pois[i].posX, 0f, Ruta.pois[i].posZ);
    }
}

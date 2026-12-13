using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Unity.XR.CoreUtils;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Image = UnityEngine.UI.Image;

namespace EvacuacionRA.EditorTools
{
    /// <summary>
    /// v3.1 (AR Foundation + ARCore, con Modo sin RA) · Arma el MVP completo con menús del Editor:
    ///   Herramientas > Evacuación RA > 1. Configurar Player Settings (Android)
    ///   Herramientas > Evacuación RA > 2. Construir escena MVP
    ///   Herramientas > Evacuación RA > 3. Revisar configuración AR
    /// </summary>
    public static class ConstruirEscenaMVP
    {
        private const string Raiz = "Assets/EvacuacionRA";
        private const string CarpetaMateriales = Raiz + "/Materials";
        private const string CarpetaPrefabs = Raiz + "/Prefabs";
        private const string CarpetaEscenas = Raiz + "/Scenes";
        private const string RutaMaterial = CarpetaMateriales + "/Mat_FlechaVerde.mat";
        private const string RutaMaterialReticula = CarpetaMateriales + "/Mat_Reticula.mat";
        private const string RutaPrefab = CarpetaPrefabs + "/Flecha3D.prefab";
        private const string RutaEscena = CarpetaEscenas + "/MVP_Evacuacion.unity";
        // v2.1: asset de la Semana 10 (flecha low-poly de 38 triángulos, punta hacia +Z, base en el piso)
        private const string RutaModeloFlecha = Raiz + "/Models/SM_FlechaEvacuacion.fbx";
        private const string RutaTexturaFlecha = Raiz + "/Textures/T_FlechaEvacuacion_Albedo.png";

        private static readonly Color Verde = new Color(0f, 1f, 0.4f);          // #00FF66

        // =====================================================================
        // 1. Player Settings
        // =====================================================================
        [MenuItem("Herramientas/Evacuación RA/1. Configurar Player Settings (Android)", false, 1)]
        public static void ConfigurarPlayerSettings()
        {
            NamedBuildTarget android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "Grupo05";
            PlayerSettings.productName = "Evacuación RA";
            PlayerSettings.bundleVersion = "3.1.0";
            PlayerSettings.Android.bundleVersionCode = 5;
            PlayerSettings.SetApplicationIdentifier(android, "com.grupo05.evacuacionra");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // ARCore pide Android 7 (API 24) como mínimo; se deja Android 10 (API 29) como en la v2.1.
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

            Intentar("Punto de entrada Activity", () =>
                PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity);   // el más estable con ARCore
            Intentar("Gráficos OpenGLES3", () =>
            {
                // Evita el "fondo de cámara negro" que algunos equipos muestran con Vulkan
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            });
            Intentar("Stripping mínimo", () =>
                PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Minimal));   // no recorta código usado por reflexión
            Intentar("Ícono", () =>
            {
                Texture2D icono = AssetDatabase.LoadAssetAtPath<Texture2D>(Raiz + "/Sprites/Icono_App.png");
                if (icono != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icono }, IconKind.Any);
            });

            int fondos = AgregarFondoARaURP();
            bool opcional = ARCoreOpcional(true);

            AssetDatabase.SaveAssets();
            Debug.Log("[EvacuacionRA] Player Settings v3.1: versión 3.1.0 (5), IL2CPP, ARM64, API mínimo 29 (Android 10), " +
                      "vertical, Activity, OpenGLES3, stripping mínimo, com.grupo05.evacuacionra.");
            string textoFondo = fondos < 0 ? "• Fondo de cámara: NO se pudo agregar (vea la Console)"
                                           : "• Fondo de cámara AR en URP: listo (" + fondos + " renderer(s) actualizados)";
            EditorUtility.DisplayDialog("Evacuación RA",
                "Player Settings listos (v3.1, AR Foundation + Modo sin RA):\n\n• Android 10+ (API 29), ARM64, IL2CPP\n• Punto de entrada: Activity\n" +
                "• Gráficos: OpenGLES3\n• Versión 3.1.0\n" + textoFondo + "\n" +
                (opcional ? "• ARCore: Opcional (la app se instala también en celulares sin ARCore)\n\n"
                          : "• FALTA: XR Plug-in Management > ARCore > Requirement = Optional\n\n") +
                (ARCoreActivo() ? "• ARCore: activo en XR Plug-in Management" :
                                  "• FALTA: active ARCore en Edit > Project Settings > XR Plug-in Management > pestaña Android") +
                "\n\nRevise la Console si alguna línea dice [EvacuacionRA] ... falló.", "OK");
        }

        private static void Intentar(string nombre, Action accion)
        {
            try { accion(); }
            catch (Exception e) { Debug.LogWarning("[EvacuacionRA] " + nombre + " falló: " + e.Message + ". Ajústelo a mano en Player Settings."); }
        }

        // =====================================================================
        // 2. Escena completa
        // =====================================================================
        [MenuItem("Herramientas/Evacuación RA/2. Construir escena MVP", false, 2)]
        public static void ConstruirEscena()
        {
            if (!TmpListo())
            {
                EditorUtility.DisplayDialog("Evacuación RA",
                    "Falta TextMeshPro.\n\nVaya a Window > TextMeshPro > Import TMP Essential Resources, " +
                    "importe y vuelva a ejecutar este menú.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            CrearCarpeta(Raiz, "Materials");
            CrearCarpeta(Raiz, "Prefabs");
            CrearCarpeta(Raiz, "Scenes");
            PrepararSprites();

            Material material = CrearMaterial();
            GameObject prefabFlecha = CrearPrefabFlecha(material);

            var escena = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(cam.gameObject);   // se reemplaza por la cámara del XR Origin

            // ---------- AR Foundation ----------
            ARSession sesion = CrearConMenu<ARSession>("GameObject/XR/AR Session");
            if (sesion == null) sesion = CrearSesionManual();
            XROrigin origin = CrearConMenu<XROrigin>("GameObject/XR/XR Origin (Mobile AR)");
            if (origin == null) origin = CrearXROriginManual();
            Camera camaraAR = origin != null ? origin.Camera : null;
            if (sesion == null || origin == null || camaraAR == null)
            {
                EditorUtility.DisplayDialog("Evacuación RA",
                    "No se pudieron crear AR Session y XR Origin.\n\n" +
                    "Revise que AR Foundation y Google ARCore XR Plugin estén instalados y vea la Console.", "OK");
                return;
            }
            sesion.gameObject.name = "AR Session";
            origin.gameObject.name = "XR Origin";
            PrepararCamara(camaraAR);
            sCameraManager = camaraAR.GetComponent<ARCameraManager>();

            ARPlaneManager planos = Agregar<ARPlaneManager>(origin.gameObject);
            planos.requestedDetectionMode = PlaneDetectionMode.Horizontal;   // solo el piso (y mesas, que se descartan por altura)
            ARRaycastManager raycast = Agregar<ARRaycastManager>(origin.gameObject);
            ARAnchorManager anclas = Agregar<ARAnchorManager>(origin.gameObject);

            Transform stage = new GameObject("RutaStage").transform;
            Transform rutaRoot = CrearVacio("RutaRoot", stage);
            Transform camaraSimulada = CrearVacio("CamaraSimulada", stage);
            Transform reticula = CrearReticula();

            // ---------- Lógica ----------
            GameObject sistema = new GameObject("SistemaNavegacion");
            RouteLoader loader = sistema.AddComponent<RouteLoader>();
            RouteProgressTracker tracker = sistema.AddComponent<RouteProgressTracker>();
            InicioRutaController inicio = sistema.AddComponent<InicioRutaController>();

            Asignar(loader, "rutaRoot", rutaRoot);
            Asignar(loader, "prefabFlecha", prefabFlecha);
            Asignar(tracker, "routeLoader", loader);
            Asignar(tracker, "arCamera", camaraAR.transform);
            Asignar(inicio, "raycastManager", raycast);
            Asignar(inicio, "planeManager", planos);
            Asignar(inicio, "anchorManager", anclas);
            Asignar(inicio, "arCamera", camaraAR.transform);
            Asignar(inicio, "anclaRuta", stage);
            Asignar(inicio, "reticula", reticula);
            Asignar(inicio, "rutaRoot", rutaRoot.gameObject);
            Asignar(inicio, "tracker", tracker);

            // ---------- v3.1: Modo sin RA (celulares sin ARCore) ----------
            ModoSinRA modoSinRA = sistema.AddComponent<ModoSinRA>();
            Asignar(modoSinRA, "tracker", tracker);
            Asignar(modoSinRA, "arSession", sesion);
            Asignar(inicio, "modoSinRA", modoSinRA);

            // ---------- Voz, vibración, registro de pruebas y ajustes de la app ----------
            FeedbackMultimodal feedback = sistema.AddComponent<FeedbackMultimodal>();
            RegistroSesion registro = sistema.AddComponent<RegistroSesion>();
            AppConfig config = sistema.AddComponent<AppConfig>();
            Asignar(feedback, "inicio", inicio);
            Asignar(feedback, "tracker", tracker);
            Asignar(registro, "inicio", inicio);
            Asignar(registro, "tracker", tracker);
            Asignar(config, "inicio", inicio);

            // ---------- UI ----------
            ConstruirUI(tracker, inicio, feedback, registro, config, modoSinRA);

            // ---------- Guardar ----------
            EditorSceneManager.MarkSceneDirty(escena);
            EditorSceneManager.SaveScene(escena, RutaEscena);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(RutaEscena, true) };
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = sistema;

            Debug.Log("[EvacuacionRA] Escena creada en " + RutaEscena + ". CamaraSimulada queda vacía en el tracker: " +
                      "asígnela solo para la prueba en Editor (" + camaraSimulada.name + ").");
            int fondos = AgregarFondoARaURP();
            EditorUtility.DisplayDialog("Evacuación RA",
                "Escena MVP (AR Foundation) creada y guardada en:\n" + RutaEscena + "\n\n" +
                (fondos < 0 ? "OJO: no se pudo agregar el fondo de cámara AR a URP (vea la Console).\n" : "") +
                (ARCoreActivo() ? "" : "OJO: ARCore no está activo en XR Plug-in Management > Android.\n") +
                "Revise la Console por advertencias (líneas [EvacuacionRA]).\n" +
                "Siguiente paso: menú 3 (Revisar configuración AR) y luego Build.", "OK");
        }

        // =====================================================================
        // 3. Revisión de la configuración AR
        // =====================================================================
        [MenuItem("Herramientas/Evacuación RA/3. Revisar configuración AR", false, 3)]
        public static void RevisarConfiguracion()
        {
            int fondos = AgregarFondoARaURP();
            bool arcore = ARCoreActivo();
            bool android = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
            bool escena = AssetDatabase.LoadAssetAtPath<SceneAsset>(RutaEscena) != null;
            bool sesion = UnityEngine.Object.FindFirstObjectByType<ARSession>() != null;
            bool origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>() != null;
            bool vulkan = Array.IndexOf(PlayerSettings.GetGraphicsAPIs(BuildTarget.Android), GraphicsDeviceType.Vulkan) >= 0;

            string Linea(bool ok, string texto) => (ok ? "✔ " : "✘ ") + texto + "\n";
            string informe =
                Linea(android, "Plataforma activa: Android (File > Build Profiles > Switch Platform)") +
                Linea(arcore, "ARCore activo (Project Settings > XR Plug-in Management > Android)") +
                Linea(fondos >= 0, "Fondo de cámara AR en URP (AR Background Renderer Feature)") +
                Linea(!vulkan, "Gráficos sin Vulkan (menú 1 deja OpenGLES3)") +
                Linea(ARCoreOpcional(true), "ARCore Requirement = Optional (para instalar en celulares sin ARCore)") +
                Linea(escena, "Escena " + RutaEscena + " creada (menú 2)") +
                Linea(sesion && origin, "Escena abierta con AR Session y XR Origin");
            Debug.Log("[EvacuacionRA] Revisión AR:\n" + informe);
            EditorUtility.DisplayDialog("Evacuación RA · Revisión AR", informe +
                "\nSi algo sale con ✘, corríjalo y vuelva a usar este menú.\n" +
                "También puede usar Project Settings > XR Plug-in Management > Project Validation > Fix All.", "OK");
        }

        // =====================================================================
        // Recursos
        // =====================================================================
        private static Material CrearMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(RutaMaterial);
            bool nuevo = mat == null;
            if (nuevo)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogWarning("[EvacuacionRA] No se encontró URP/Lit; se usa Standard. ¿El proyecto usa URP?");
                    shader = Shader.Find("Standard");
                }
                mat = new Material(shader);
            }
            mat.SetColor("_BaseColor", Verde);
            mat.SetColor("_Color", Verde);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Verde);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            // v2.1: textura de la flecha (verde con borde blanco) si está en el paquete
            Texture2D textura = AssetDatabase.LoadAssetAtPath<Texture2D>(RutaTexturaFlecha);
            if (textura != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", textura);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", textura);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetColor("_Color", Color.white);
            }
            if (nuevo) AssetDatabase.CreateAsset(mat, RutaMaterial);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CrearPrefabFlecha(Material mat)
        {
            GameObject raiz = new GameObject("Flecha3D");

            // v2.1: se usa el modelo de la Semana 10 si está; si no, la flecha de dos cubos de la v2
            ModelImporter mi = AssetImporter.GetAtPath(RutaModeloFlecha) as ModelImporter;
            if (mi != null && mi.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None;   // usa Mat_FlechaVerde
                mi.SaveAndReimport();
            }
            GameObject modelo = AssetDatabase.LoadAssetAtPath<GameObject>(RutaModeloFlecha);
            if (modelo != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelo);
                inst.name = "SM_FlechaEvacuacion";
                inst.transform.SetParent(raiz.transform, false);
                inst.transform.localPosition = Vector3.zero;
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            else
            {
                Debug.LogWarning("[EvacuacionRA] No se encontró " + RutaModeloFlecha + ": se usa la flecha de cubos.");
                Cubo("Cuerpo", raiz.transform, new Vector3(0f, 0.01f, -0.05f), Vector3.zero, new Vector3(0.10f, 0.02f, 0.25f), mat);
                Cubo("Punta", raiz.transform, new Vector3(0f, 0.01f, 0.10f), new Vector3(0f, 45f, 0f), new Vector3(0.18f, 0.02f, 0.18f), mat);
            }
            raiz.AddComponent<PulseEffect3D>();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(raiz, RutaPrefab);
            UnityEngine.Object.DestroyImmediate(raiz);
            return prefab;
        }

        private static void Cubo(string nombre, Transform padre, Vector3 pos, Vector3 rot, Vector3 escala, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nombre;
            go.transform.SetParent(padre, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = rot;
            go.transform.localScale = escala;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void PrepararSprites()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Raiz + "/Sprites" }))
            {
                string ruta = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter ti = AssetImporter.GetAtPath(ruta) as TextureImporter;
                if (ti == null) continue;
                bool redondeado = ruta.EndsWith("UI_Redondeado.png");
                Vector4 borde = redondeado ? new Vector4(26, 26, 26, 26) : Vector4.zero;
                if (ti.textureType == TextureImporterType.Sprite && ti.spriteBorder == borde) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.spriteBorder = borde;
                ti.SaveAndReimport();
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        // =====================================================================
        // UI (v2: diseño de experiencia de usuario para emergencias)
        // =====================================================================
        private static readonly Color ColTarjeta = new Color(0.106f, 0.133f, 0.173f, 0.94f);      // #1B222C
        private static readonly Color ColBotonGris = new Color(0.165f, 0.196f, 0.239f, 0.95f);    // #2A323D
        private static readonly Color ColSecundario = new Color(0.69f, 0.75f, 0.77f);            // #B0BEC5
        private static readonly Color ColOscuro = new Color(0.05f, 0.07f, 0.09f);                // #0E1116
        private static readonly Color ColAmbar = new Color(1f, 0.77f, 0f);                       // #FFC400
        private static readonly Color ColVerdeLlegada = new Color(0f, 0.784f, 0.325f, 0.96f);    // #00C853

        private static Sprite sBlanco, sRedondeado, sCirculo;
        private static ARCameraManager sCameraManager;

        private static void ConstruirUI(RouteProgressTracker tracker, InicioRutaController inicio,
                                        FeedbackMultimodal feedback, RegistroSesion registro, AppConfig config, ModoSinRA modoSinRA)
        {
            sBlanco = Cargar("UI_Blanco.png");
            sRedondeado = Cargar("UI_Redondeado.png");
            sCirculo = Cargar("UI_Circulo.png");

            // ---------- Canvas + área segura ----------
            GameObject goCanvas = new GameObject("UICanvas_Evacuacion", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            goCanvas.layer = LayerMask.NameToLayer("UI");
            goCanvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = goCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            CrearEventSystem();

            RectTransform area = Nodo("AreaSegura", goCanvas.transform);
            Estirar(area);
            area.gameObject.AddComponent<SafeAreaFitter>();

            // =================== PANTALLA 1: INICIO ===================
            RectTransform pInicio = Nodo("Panel_Inicio", area);
            Estirar(pInicio);

            RectTransform cabecera = Caja("Cabecera", pInicio, ColTarjeta, sRedondeado, 1f);
            Fijar(cabecera, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(-48, 230));
            TMP_Text titulo = Txt("Text_Titulo", cabecera, "RUTA DE EVACUACIÓN", 52, true, Color.white, TextAlignmentOptions.TopLeft);
            Fijar(titulo.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(40, -36), new Vector2(-330, 70));
            titulo.enableAutoSizing = true;   // v3.1: el título ya no se corta ("RUTA DE EVACUACI...")
            titulo.fontSizeMin = 34;
            titulo.fontSizeMax = 52;
            // v2.1: botón de voz (accesibilidad), arriba a la derecha de la cabecera
            Button botonVoz = Boton("Button_Voz", cabecera, "Voz: SÍ", 34, ColBotonGris, Color.white, out TMP_Text textoVoz);
            Fijar((RectTransform)botonVoz.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -28), new Vector2(240, 96));
            TMP_Text subtitulo = Txt("Text_Subtitulo", cabecera, "Laboratorio 2do piso  →  Escalera  ·  16 m", 34, false, ColSecundario, TextAlignmentOptions.TopLeft);
            Fijar(subtitulo.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(40, -118), new Vector2(-80, 56));

            RectTransform hoja = Caja("Hoja_Pasos", pInicio, ColTarjeta, sRedondeado, 1f);
            Fijar(hoja, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(-48, 860));
            TMP_Text tituloPasos = Txt("Text_PasosTitulo", hoja, "Antes de iniciar", 40, true, Color.white, TextAlignmentOptions.TopLeft);
            Fijar(tituloPasos.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(40, -36), new Vector2(-80, 56));
            string[] pasos = { "Párese junto a la señal de evacuación", "Mire de frente hacia la puerta", "Apunte la cámara al piso" };
            for (int i = 0; i < pasos.Length; i++)
            {
                float y = -110f - i * 112f;
                RectTransform circulo = Caja("Paso" + (i + 1) + "_Numero", hoja, Verde, sCirculo, 1f, false);
                Fijar(circulo, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, y), new Vector2(80, 80));
                TMP_Text num = Txt("Text", circulo, (i + 1).ToString(), 40, true, ColOscuro, TextAlignmentOptions.Center);
                Estirar(num.rectTransform);
                TMP_Text txt = Txt("Paso" + (i + 1) + "_Texto", hoja, pasos[i], 38, false, Color.white, TextAlignmentOptions.MidlineLeft);
                Fijar(txt.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(150, y), new Vector2(-190, 80));
            }
            RectTransform punto = Caja("Estado_Punto", hoja, ColAmbar, sCirculo, 1f, false);
            Fijar(punto, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(52, -470), new Vector2(28, 28));
            TMP_Text estado = Txt("Text_EstadoPiso", hoja, "Buscando el piso... mueva el celular despacio", 34, false, Color.white, TextAlignmentOptions.MidlineLeft);
            Fijar(estado.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(96, -456), new Vector2(-136, 56));
            estado.enableAutoSizing = true;
            estado.fontSizeMin = 24;
            estado.fontSizeMax = 34;

            Button botonIniciar = Boton("Button_Iniciar", hoja, "INICIAR", 64, new Color(0.23f, 0.27f, 0.32f), new Color(0.55f, 0.6f, 0.66f), out TMP_Text textoIniciar);
            Fijar((RectTransform)botonIniciar.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(-80, 170));
            Button botonSinPiso = Boton("Button_IniciarSinPiso", hoja, "¿No detecta el piso? Iniciar igual", 34, new Color(0, 0, 0, 0), ColAmbar, out _);
            Fijar((RectTransform)botonSinPiso.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(-80, 90));

            // v3.1: botón Modo sin RA (a la izquierda de la linterna, sobre la hoja de pasos)
            Button botonSinRA = BotonIcono("Button_ModoSinRA", pInicio, "Modo sin RA (plano y pasos)", "Icono_Recto.png", ColBotonGris, Color.white, out TMP_Text textoSinRA);
            textoSinRA.enableAutoSizing = true;
            textoSinRA.fontSizeMin = 26;
            textoSinRA.fontSizeMax = 36;
            Fijar((RectTransform)botonSinRA.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(24, 904), new Vector2(-372, 150));

            // =================== PANTALLA 2: NAVEGACIÓN ===================
            RectTransform pNav = Nodo("Panel_NavigationGuide", area);
            Estirar(pNav);

            RectTransform tarjeta = Caja("Tarjeta_Instruccion", pNav, ColTarjeta, sRedondeado, 1f);
            Fijar(tarjeta, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(-48, 500));
            RectTransform fondoIcono = Caja("Icono_Fondo", tarjeta, new Color(Verde.r, Verde.g, Verde.b, 0.15f), sRedondeado, 1f, false);
            Fijar(fondoIcono, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -32), new Vector2(200, 200));
            RectTransform icono = Caja("Icono_Direccion", fondoIcono, Verde, Cargar("Icono_Recto.png"), 1f, false, false);
            Estirar(icono, 30f);
            icono.GetComponent<Image>().preserveAspect = true;

            TMP_Text instruccion = Txt("Text_TramoInstruccion", tarjeta, "Salga del Laboratorio hacia el pasillo", 50, true, Color.white, TextAlignmentOptions.TopLeft);
            Fijar(instruccion.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(260, -36), new Vector2(-292, 130));
            instruccion.enableAutoSizing = true;
            instruccion.fontSizeMin = 36;
            instruccion.fontSizeMax = 50;
            TMP_Text numTramo = Txt("Text_TramoNumero", tarjeta, "Tramo 1 de 3", 34, false, ColSecundario, TextAlignmentOptions.TopLeft);
            Fijar(numTramo.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(260, -176), new Vector2(-292, 50));
            TMP_Text distValor = Txt("Text_DistanciaValor", tarjeta, "16.0 m", 100, true, Color.white, TextAlignmentOptions.BottomLeft);
            Fijar(distValor.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -262), new Vector2(440, 120));
            TMP_Text distEtiqueta = Txt("Text_DistanciaEtiqueta", tarjeta, "hasta la salida", 36, false, ColSecundario, TextAlignmentOptions.BottomLeft);
            Fijar(distEtiqueta.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(400, -322), new Vector2(-430, 50));

            RectTransform barraFondo = Caja("Barra_Fondo", tarjeta, new Color(1, 1, 1, 0.18f), sRedondeado, 2f, false);
            Fijar(barraFondo, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -420), new Vector2(-64, 24));
            RectTransform barra = Caja("Image_Progreso", barraFondo, Verde, sBlanco, 1f, false, false);
            Estirar(barra);
            Image imgBarra = barra.GetComponent<Image>();
            imgBarra.type = Image.Type.Filled;
            imgBarra.fillMethod = Image.FillMethod.Horizontal;
            imgBarra.fillOrigin = (int)Image.OriginHorizontal.Left;
            imgBarra.fillAmount = 0f;
            RectTransform marcas = Nodo("Marcas_Giros", barraFondo);
            Estirar(marcas);

            RectTransform chip = Caja("Chip_Sensores", pNav, new Color(ColOscuro.r, ColOscuro.g, ColOscuro.b, 0.85f), sRedondeado, 0.75f);
            Fijar(chip, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -544), new Vector2(720, 64));
            RectTransform puntoSens = Caja("Punto", chip, Verde, sCirculo, 1f, false);
            Fijar(puntoSens, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(24, 24));
            TMP_Text textSens = Txt("Text_StatusSensores", chip, "Seguimiento normal", 30, false, Color.white, TextAlignmentOptions.MidlineLeft);
            Estirar(textSens.rectTransform);
            textSens.rectTransform.offsetMin = new Vector2(64, 0);
            textSens.rectTransform.offsetMax = new Vector2(-20, 0);

            Button botonReiniciar = BotonIcono("Button_Reiniciar", pNav, "Reiniciar", "Icono_Reiniciar.png", ColBotonGris, Color.white, out _);
            Fijar((RectTransform)botonReiniciar.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(24, 24), new Vector2(300, 150));

            // =================== v3.1: MODO SIN RA (dentro de la navegación) ===================
            RectTransform pSinRA = Nodo("Panel_SinRA", pNav);
            Estirar(pSinRA);
            pSinRA.offsetMin = new Vector2(24, 198);
            pSinRA.offsetMax = new Vector2(-24, -630);

            RectTransform tarjetaMapa = Caja("Mapa_Tarjeta", pSinRA, ColTarjeta, sRedondeado, 1f, false);
            Fijar(tarjetaMapa, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(0, 560));
            TMP_Text tituloMapa = Txt("Text_MapaTitulo", tarjetaMapa, "Plano · arriba = hacia la puerta del inicio", 28, false, ColSecundario, TextAlignmentOptions.TopLeft);
            Fijar(tituloMapa.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(32, -20), new Vector2(-64, 44));
            RectTransform areaMapa = Nodo("Mapa_Area", tarjetaMapa);
            Estirar(areaMapa, 16f);
            areaMapa.offsetMax = new Vector2(-16, -64);
            MapaRuta2D mapa = tarjetaMapa.gameObject.AddComponent<MapaRuta2D>();
            Asignar(mapa, "area", areaMapa);
            Asignar(mapa, "spriteLinea", sBlanco);
            Asignar(mapa, "spriteCirculo", sCirculo);
            Asignar(mapa, "spriteFlecha", Cargar("Icono_Recto.png"));

            RectTransform tarjetaGuia = Caja("Guia_Tarjeta", pSinRA, ColTarjeta, sRedondeado, 1f, false);
            Fijar(tarjetaGuia, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(0, 470));
            RectTransform circuloGuia = Caja("Flecha_Fondo", tarjetaGuia, Verde, sCirculo, 1f, false);
            Fijar(circuloGuia, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(280, 280));
            RectTransform flechaGuia = Caja("Flecha_Guia", circuloGuia, ColOscuro, Cargar("Icono_Recto.png"), 1f, false, false);
            Estirar(flechaGuia, 50f);
            flechaGuia.GetComponent<Image>().preserveAspect = true;

            TMP_Text textGuia = Txt("Text_Guia", tarjetaGuia, "Camine de frente", 50, true, Verde, TextAlignmentOptions.TopLeft);
            Fijar(textGuia.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(340, -30), new Vector2(-370, 70));
            textGuia.enableAutoSizing = true;
            textGuia.fontSizeMin = 34;
            textGuia.fontSizeMax = 50;
            TMP_Text textInfo = Txt("Text_InfoPasos", tarjetaGuia, "Pasos: 0   ·   0.0 m de 16.0 m", 30, false, ColSecundario, TextAlignmentOptions.TopLeft);
            Fijar(textInfo.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(340, -110), new Vector2(-370, 50));

            Button botonMenos = Boton("Button_PasoMenos", tarjetaGuia, "-", 56, ColBotonGris, Color.white, out _);
            Fijar((RectTransform)botonMenos.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(340, -180), new Vector2(110, 100));
            TMP_Text textPaso = Txt("Text_Paso", tarjetaGuia, "Paso: 0.65 m", 32, true, Color.white, TextAlignmentOptions.Center);
            Fijar(textPaso.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(460, -180), new Vector2(280, 100));
            Button botonMas = Boton("Button_PasoMas", tarjetaGuia, "+", 56, ColBotonGris, Color.white, out _);
            Fijar((RectTransform)botonMas.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(750, -180), new Vector2(110, 100));

            Button botonPasoManual = Boton("Button_PasoManual", tarjetaGuia, "Paso manual", 34, ColBotonGris, Color.white, out _);
            Fijar((RectTransform)botonPasoManual.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(340, -310), new Vector2(320, 120));
            Button botonAlinear = Boton("Button_Alinear", tarjetaGuia, "Alinear", 34, ColBotonGris, Color.white, out _);
            Fijar((RectTransform)botonAlinear.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(680, -310), new Vector2(300, 120));

            Asignar(modoSinRA, "panelSinRA", pSinRA.gameObject);
            Asignar(modoSinRA, "mapa", mapa);
            Asignar(modoSinRA, "flechaGuia", flechaGuia);
            Asignar(modoSinRA, "fondoFlecha", circuloGuia.GetComponent<Image>());
            Asignar(modoSinRA, "textGuia", textGuia);
            Asignar(modoSinRA, "textInfo", textInfo);
            Asignar(modoSinRA, "textPaso", textPaso);
            Asignar(modoSinRA, "botonMenos", botonMenos);
            Asignar(modoSinRA, "botonMas", botonMas);
            Asignar(modoSinRA, "botonPasoManual", botonPasoManual);
            Asignar(modoSinRA, "botonAlinear", botonAlinear);
            pSinRA.gameObject.SetActive(false);

            // =================== LINTERNA (siempre visible) ===================
            Button botonLinterna = BotonIcono("Button_Linterna", area, "Linterna", "Icono_Linterna.png", ColAmbar, ColOscuro, out TMP_Text textoLinterna);
            RectTransform rtLinterna = (RectTransform)botonLinterna.transform;
            Fijar(rtLinterna, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 904), new Vector2(300, 150));
            AndroidFlashlightController linterna = botonLinterna.gameObject.AddComponent<AndroidFlashlightController>();
            if (sCameraManager != null) Asignar(linterna, "cameraManager", sCameraManager);
            Asignar(linterna, "textoBoton", textoLinterna);
            Asignar(linterna, "fondoBoton", botonLinterna.GetComponent<Image>());
            UnityEventTools.AddPersistentListener(botonLinterna.onClick, linterna.ToggleFlashlight);

            // =================== PANTALLA 3: LLEGADA ===================
            RectTransform pLlegada = Caja("Panel_Llegada", area, ColVerdeLlegada, sBlanco, 1f);
            Estirar(pLlegada);
            RectTransform circuloCheck = Caja("Circulo_Check", pLlegada, Color.white, sCirculo, 1f, false);
            Fijar(circuloCheck, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 380), new Vector2(320, 320));
            RectTransform check = Caja("Icono_Check", circuloCheck, new Color(0f, 0.784f, 0.325f), Cargar("Icono_Check.png"), 1f, false, false);
            Estirar(check, 60f);
            TMP_Text textLlegada = Txt("Text_Llegada", pLlegada, "¡Llegó a la zona segura!", 72, true, ColOscuro, TextAlignmentOptions.Center);
            Fijar(textLlegada.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(-120, 200));
            TMP_Text subLlegada = Txt("Text_LlegadaSub", pLlegada, "Baje por la escalera con calma y siga las indicaciones del personal.", 40, false, new Color(ColOscuro.r, ColOscuro.g, ColOscuro.b, 0.85f), TextAlignmentOptions.Center);
            Fijar(subLlegada.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -130), new Vector2(-160, 200));
            // v2.1: resultado medido (tiempo frente a la meta y FPS)
            TMP_Text textResultado = Txt("Text_Resultado", pLlegada, "", 38, true, ColOscuro, TextAlignmentOptions.Center);
            Fijar(textResultado.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -340), new Vector2(-120, 140));
            Button botonFinalizar = Boton("Button_Finalizar", pLlegada, "Finalizar", 56, Color.white, ColOscuro, out _);
            Fijar((RectTransform)botonFinalizar.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 80), new Vector2(-120, 170));

            // =================== v2.1: AVISO BREVE (botón Atrás) ===================
            RectTransform aviso = Caja("Panel_Aviso", area, new Color(ColOscuro.r, ColOscuro.g, ColOscuro.b, 0.92f), sRedondeado, 0.75f, false);
            Fijar(aviso, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 200), new Vector2(760, 100));
            TMP_Text textoAviso = Txt("Text_Aviso", aviso, "Pulse Atrás otra vez para salir", 34, false, Color.white, TextAlignmentOptions.Center);
            Estirar(textoAviso.rectTransform, 12f);

            // =================== Referencias ===================
            Asignar(inicio, "panelInicio", pInicio.gameObject);
            Asignar(inicio, "textSubtitulo", subtitulo);
            Asignar(inicio, "textEstadoPiso", estado);
            Asignar(inicio, "puntoEstadoPiso", punto.GetComponent<Image>());
            Asignar(inicio, "botonIniciar", botonIniciar);
            Asignar(inicio, "textBotonIniciar", textoIniciar);
            Asignar(inicio, "botonIniciarSinPiso", botonSinPiso);
            Asignar(inicio, "botonModoSinRA", botonSinRA);

            AdvancedHUDManager hud = goCanvas.AddComponent<AdvancedHUDManager>();
            Asignar(hud, "tracker", tracker);
            Asignar(hud, "inicio", inicio);
            Asignar(hud, "panelNavigationGuide", pNav.gameObject);
            Asignar(hud, "tarjeta", tarjeta.GetComponent<Image>());
            Asignar(hud, "fondoIcono", fondoIcono.GetComponent<Image>());
            Asignar(hud, "iconoDireccion", icono.GetComponent<Image>());
            Asignar(hud, "textTramoInstruccion", instruccion);
            Asignar(hud, "textTramoNumero", numTramo);
            Asignar(hud, "textDistanciaValor", distValor);
            Asignar(hud, "textDistanciaEtiqueta", distEtiqueta);
            Asignar(hud, "barraProgreso", imgBarra);
            Asignar(hud, "contenedorMarcas", marcas);
            Asignar(hud, "spriteMarca", sRedondeado);
            Asignar(hud, "puntoSensores", puntoSens.GetComponent<Image>());
            Asignar(hud, "textStatusSensores", textSens);
            Asignar(hud, "botonReiniciar", botonReiniciar);
            Asignar(hud, "botonLinterna", rtLinterna);
            AsignarFloat(hud, "linternaYInicio", 904f);
            AsignarFloat(hud, "linternaYNavegacion", 24f);
            Asignar(hud, "panelLlegada", pLlegada.gameObject);
            Asignar(hud, "textLlegada", textLlegada);
            Asignar(hud, "botonFinalizar", botonFinalizar);
            Asignar(hud, "textResultado", textResultado);
            Asignar(hud, "registro", registro);

            Asignar(feedback, "botonVoz", botonVoz);
            Asignar(feedback, "textoBotonVoz", textoVoz);
            Asignar(registro, "linterna", linterna);
            Asignar(config, "panelAviso", aviso.gameObject);
            Asignar(config, "textoAviso", textoAviso);
            Asignar(hud, "iconoRecto", Cargar("Icono_Recto.png"));
            Asignar(hud, "iconoGiroIzquierda", Cargar("Icono_GiroIzquierda.png"));
            Asignar(hud, "iconoGiroDerecha", Cargar("Icono_GiroDerecha.png"));
        }

        // ---------- Piezas de UI ----------
        private static Sprite Cargar(string archivo)
        {
            string ruta = Raiz + "/Sprites/" + archivo;
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ruta);
            if (sprite != null) return sprite;
            foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(ruta))
                if (obj is Sprite s) return s;
            Debug.LogWarning("[EvacuacionRA] El ícono " + ruta + " no está importado como Sprite. " +
                             "Selecciónelo, ponga Texture Type = Sprite (2D and UI), Apply, y vuelva a construir la escena.");
            return null;
        }

        private static RectTransform Nodo(string nombre, Transform padre)
        {
            GameObject go = new GameObject(nombre, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(padre, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Rectángulo con Image. 'radio' escala las esquinas del sprite redondeado (1 = 24 px; 0.6 = 40 px).</summary>
        private static RectTransform Caja(string nombre, Transform padre, Color color, Sprite sprite, float radio, bool recibeToques = true, bool rebanado = true)
        {
            RectTransform rt = Nodo(nombre, padre);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = recibeToques;
            if (sprite != null && rebanado && sprite.border.sqrMagnitude > 0f)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = Mathf.Max(0.1f, radio);   // menor que 1 = esquinas más redondas
            }
            return rt;
        }

        private static TMP_Text Txt(string nombre, Transform padre, string texto, float tamano, bool negrita, Color color, TextAlignmentOptions alineacion)
        {
            GameObject go = new GameObject(nombre, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(padre, false);
            TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
            t.text = texto;
            t.fontSize = tamano;
            t.fontStyle = negrita ? FontStyles.Bold : FontStyles.Normal;
            t.color = color;
            t.alignment = alineacion;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        private static Button Boton(string nombre, Transform padre, string etiqueta, float tamano, Color fondo, Color colorTexto, out TMP_Text texto)
        {
            RectTransform rt = Caja(nombre, padre, fondo, sRedondeado, 0.6f);
            Button b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = rt.GetComponent<Image>();
            texto = Txt("Text", rt, etiqueta, tamano, true, colorTexto, TextAlignmentOptions.Center);
            Estirar(texto.rectTransform);
            return b;
        }

        private static Button BotonIcono(string nombre, Transform padre, string etiqueta, string icono, Color fondo, Color colorFrente, out TMP_Text texto)
        {
            Button b = Boton(nombre, padre, etiqueta, 36, fondo, colorFrente, out texto);
            texto.alignment = TextAlignmentOptions.MidlineLeft;
            texto.rectTransform.offsetMin = new Vector2(108, 0);
            RectTransform ic = Caja("Icono", b.transform, colorFrente, Cargar(icono), 1f, false, false);
            Fijar(ic, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(64, 64));
            ic.GetComponent<Image>().preserveAspect = true;
            return b;
        }

        private static void Estirar(RectTransform rt, float margen = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(margen, margen);
            rt.offsetMax = new Vector2(-margen, -margen);
        }

        private static void Fijar(RectTransform rt, Vector2 anclaMin, Vector2 anclaMax, Vector2 pivote, Vector2 pos, Vector2 tamano)
        {
            rt.anchorMin = anclaMin;
            rt.anchorMax = anclaMax;
            rt.pivot = pivote;
            rt.anchoredPosition = pos;
            rt.sizeDelta = tamano;
        }

        private static void CrearEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            GameObject es = new GameObject("EventSystem", typeof(EventSystem));
            // Proyectos nuevos de Unity 6 usan el Input System; si está instalado se usa su módulo de UI
            Type moduloNuevo = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (moduloNuevo != null) es.AddComponent(moduloNuevo);
            else es.AddComponent<StandaloneInputModule>();
        }

        // =====================================================================
        // AR Foundation
        // =====================================================================
        private static T CrearConMenu<T>(string rutaMenu) where T : Component
        {
            T existente = UnityEngine.Object.FindFirstObjectByType<T>();
            if (existente != null) return existente;
            Selection.activeObject = null;
            bool ok = false;
            try { ok = EditorApplication.ExecuteMenuItem(rutaMenu); }
            catch (Exception e) { Debug.LogWarning("[EvacuacionRA] Menú '" + rutaMenu + "': " + e.Message); }
            if (!ok) Debug.LogWarning("[EvacuacionRA] No se pudo usar el menú '" + rutaMenu + "'. Se crea el objeto por código.");
            T creado = UnityEngine.Object.FindFirstObjectByType<T>();
            if (creado != null && creado.transform.parent != null) creado.transform.SetParent(null, true);
            return creado;
        }

        private static T Agregar<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        private static ARSession CrearSesionManual()
        {
            GameObject go = new GameObject("AR Session");
            ARSession sesion = go.AddComponent<ARSession>();
            Type entrada = Type.GetType("UnityEngine.XR.ARFoundation.ARInputManager, Unity.XR.ARFoundation");
            if (entrada != null) go.AddComponent(entrada);
            return sesion;
        }

        /// <summary>Respaldo si el menú GameObject > XR > XR Origin (Mobile AR) no está disponible.</summary>
        private static XROrigin CrearXROriginManual()
        {
            GameObject goOrigin = new GameObject("XR Origin");
            XROrigin origin = goOrigin.AddComponent<XROrigin>();
            GameObject offset = new GameObject("Camera Offset");
            offset.transform.SetParent(goOrigin.transform, false);
            GameObject goCam = new GameObject("Main Camera");
            goCam.tag = "MainCamera";
            goCam.transform.SetParent(offset.transform, false);
            Camera cam = goCam.AddComponent<Camera>();
            goCam.AddComponent<ARCameraManager>();
            goCam.AddComponent<ARCameraBackground>();
            // Mueve la cámara con la pose del celular. ARPoseDriver se busca por nombre por si una versión lo retira.
            Type poseDriver = Type.GetType("UnityEngine.XR.ARFoundation.ARPoseDriver, Unity.XR.ARFoundation");
            if (poseDriver != null) goCam.AddComponent(poseDriver);
            else Debug.LogWarning("[EvacuacionRA] Agregue a 'Main Camera' un Tracked Pose Driver (Input System) " +
                                  "o cree el XR Origin con GameObject > XR > XR Origin (Mobile AR).");
            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;
            return origin;
        }

        private static void PrepararCamara(Camera cam)
        {
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 40f;
            Agregar<ARCameraManager>(cam.gameObject);
            Agregar<ARCameraBackground>(cam.gameObject);
            // La cámara por defecto (con su Audio Listener) se borró arriba; sin listener no suenan los tonos.
            Agregar<AudioListener>(cam.gameObject);
        }

        /// <summary>Marca verde en el piso que sigue al punto detectado mientras se busca.</summary>
        private static Transform CrearReticula()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(RutaMaterialReticula);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, RutaMaterialReticula);
            }
            mat.SetColor("_BaseColor", Verde);
            mat.SetColor("_Color", Verde);
            EditorUtility.SetDirty(mat);

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Reticula_Piso";
            go.transform.localScale = new Vector3(0.3f, 0.002f, 0.3f);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>¿Está marcado ARCore en XR Plug-in Management para Android? (por reflexión: no depende
        /// de que el ensamblado de editor de XR Management esté referenciado)</summary>
        private static bool ARCoreActivo()
        {
            try
            {
                Type porPlataforma = Type.GetType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget, Unity.XR.Management.Editor");
                MethodInfo obtener = porPlataforma?.GetMethod("XRGeneralSettingsForBuildTarget", BindingFlags.Public | BindingFlags.Static);
                object general = obtener?.Invoke(null, new object[] { BuildTargetGroup.Android });
                object manager = general?.GetType().GetProperty("Manager")?.GetValue(general);
                if (manager == null) return false;
                if (manager.GetType().GetProperty("activeLoaders")?.GetValue(manager) is System.Collections.IEnumerable loaders)
                    foreach (object loader in loaders)
                        if (loader != null && loader.GetType().Name == "ARCoreLoader") return true;
            }
            catch (Exception e) { Debug.LogWarning("[EvacuacionRA] No se pudo leer XR Plug-in Management: " + e.Message); }
            return false;
        }

        /// <summary>
        /// v3.1 · ARCore "Optional": la app se instala y abre en celulares sin ARCore (ahí se usa el Modo sin RA).
        /// Con "Required" Google Play la oculta y Android exige instalar ARCore al abrirla. Por reflexión.
        /// </summary>
        private static bool ARCoreOpcional(bool aplicar)
        {
            try
            {
                Type tipo = Type.GetType("UnityEditor.XR.ARCore.ARCoreSettings, Unity.XR.ARCore.Editor");
                if (tipo == null) return false;
                MethodInfo obtener = tipo.GetMethod("GetOrCreateSettings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object ajustes = obtener?.Invoke(null, null);
                PropertyInfo requisito = tipo.GetProperty("requirement");
                if (ajustes == null || requisito == null) return false;
                if (requisito.GetValue(ajustes).ToString() == "Optional") return true;
                if (!aplicar) return false;
                requisito.SetValue(ajustes, Enum.Parse(requisito.PropertyType, "Optional"));
                if (ajustes is UnityEngine.Object obj) EditorUtility.SetDirty(obj);
                AssetDatabase.SaveAssets();
                Debug.Log("[EvacuacionRA] ARCore Requirement = Optional.");
                return requisito.GetValue(ajustes).ToString() == "Optional";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EvacuacionRA] No se pudo poner ARCore en Optional (" + e.Message + "). " +
                                 "Hágalo en Project Settings > XR Plug-in Management > ARCore > Requirement.");
                return false;
            }
        }

        /// <summary>
        /// Con URP, la imagen de la cámara solo se ve si cada Universal Renderer tiene el
        /// "AR Background Renderer Feature". Devuelve cuántos se actualizaron (0 = ya estaban), o -1 si falló.
        /// </summary>
        private static int AgregarFondoARaURP()
        {
            Type tipo = Type.GetType("UnityEngine.XR.ARFoundation.ARBackgroundRendererFeature, Unity.XR.ARFoundation");
            if (tipo == null)
            {
                Debug.LogWarning("[EvacuacionRA] No se encontró ARBackgroundRendererFeature. Agréguelo a mano al Universal Renderer " +
                                 "(Add Renderer Feature > AR Background Renderer Feature) o use Project Validation > Fix All.");
                return -1;
            }
            int agregados = 0;
            try
            {
                foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
                {
                    string ruta = AssetDatabase.GUIDToAssetPath(guid);
                    if (!ruta.StartsWith("Assets/")) continue;
                    ScriptableRendererData datos = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(ruta);
                    if (datos == null) continue;
                    bool tiene = false;
                    foreach (ScriptableRendererFeature f in datos.rendererFeatures)
                        if (f != null && tipo.IsInstanceOfType(f)) { tiene = true; break; }
                    if (tiene) continue;

                    ScriptableRendererFeature nueva = (ScriptableRendererFeature)ScriptableObject.CreateInstance(tipo);
                    nueva.name = "ARBackgroundRendererFeature";
                    AssetDatabase.AddObjectToAsset(nueva, datos);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(nueva, out string _, out long idLocal);
                    SerializedObject so = new SerializedObject(datos);
                    SerializedProperty lista = so.FindProperty("m_RendererFeatures");
                    SerializedProperty mapa = so.FindProperty("m_RendererFeatureMap");
                    lista.arraySize++;
                    lista.GetArrayElementAtIndex(lista.arraySize - 1).objectReferenceValue = nueva;
                    if (mapa != null)
                    {
                        mapa.arraySize++;
                        mapa.GetArrayElementAtIndex(mapa.arraySize - 1).longValue = idLocal;
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(datos);
                    agregados++;
                    Debug.Log("[EvacuacionRA] AR Background Renderer Feature agregado a " + ruta);
                }
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EvacuacionRA] No se pudo agregar el fondo AR a URP: " + e.Message);
                return -1;
            }
            return agregados;
        }

        // =====================================================================
        // Utilidades
        // =====================================================================
        private static void Asignar(UnityEngine.Object componente, string campo, UnityEngine.Object valor)
        {
            SerializedObject so = new SerializedObject(componente);
            SerializedProperty p = so.FindProperty(campo);
            if (p == null)
            {
                Debug.LogWarning("[EvacuacionRA] Campo '" + campo + "' no encontrado en " + componente.GetType().Name);
                return;
            }
            p.objectReferenceValue = valor;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AsignarFloat(UnityEngine.Object componente, string campo, float valor)
        {
            SerializedObject so = new SerializedObject(componente);
            SerializedProperty p = so.FindProperty(campo);
            if (p == null) { Debug.LogWarning("[EvacuacionRA] Campo '" + campo + "' no encontrado en " + componente.GetType().Name); return; }
            p.floatValue = valor;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform CrearVacio(string nombre, Transform padre)
        {
            Transform existente = padre.Find(nombre);
            if (existente != null) return existente;
            GameObject go = new GameObject(nombre);
            go.transform.SetParent(padre, false);
            return go.transform;
        }

        private static void CrearCarpeta(string padre, string nombre)
        {
            if (!AssetDatabase.IsValidFolder(padre + "/" + nombre)) AssetDatabase.CreateFolder(padre, nombre);
        }

        private static bool TmpListo()
        {
            try { return TMP_Settings.instance != null && TMP_Settings.defaultFontAsset != null; }
            catch { return false; }
        }

    }
}

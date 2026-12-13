# Evacuación RA · Plano de Evacuación Interactivo para Emergencias en Realidad Aumentada

App Android de **realidad aumentada** que guía a una persona desde el **Laboratorio del 2.º piso hasta la escalera de evacuación** (ruta de 16 m) con **flechas 3D verdes sobre el piso real**, avisos de giro por **voz y vibración** y una interfaz pensada para usarse con estrés y con una mano. En equipos sin ARCore ofrece un **Modo sin RA** (plano 2D, giroscopio y contador de pasos).

Proyecto 15 · Grupo 05 · DD295 Realidad Virtual y Aumentada · Universidad Autónoma del Perú · 2026-2
Integrantes: Flores Condeña, Javier · Lindo Barrientos, Jhonn Viequier · Morey Piña, Marcia Celeste · Quispe Poma, Cristian
Docente: Mg. Jesús Enrique Rodríguez Salas

> Prototipo académico para **capacitación y simulacros**. No reemplaza la señalética oficial, las indicaciones de los brigadistas ni el plan de evacuación del edificio.

![Capturas de la v3.1](docs/capturas_v31.jpg)

*a) Inicio con el piso detectado · b) Navegación con la flecha 3D sobre el piso · c) Llegada: 1:15 min, 30 FPS · d) Modo sin RA. Capturas reales en una tablet Xiaomi Pad 8.*

---

## 1. Instalar el APK

**Requisitos:** Android 10 o superior, de 64 bits.

- **Con ARCore** (realidad aumentada): el equipo debe estar en la [lista de dispositivos compatibles con ARCore](https://developers.google.com/ar/devices). En Play Store debe poder instalarse **Servicios de Google Play para RA**.
- **Sin ARCore:** la app se instala igual y ofrece el **Modo sin RA**.

1. Descargue `EvacuacionRA_v3.1.apk` desde **Releases** (columna derecha de esta página).
2. Ábralo en el equipo. Si Android lo pide, permita **Instalar apps desconocidas** para el navegador o el explorador de archivos.
3. Abra **Evacuación RA** y acepte el permiso de **cámara**. Si es compatible con ARCore y Android pide instalar o actualizar *Servicios de Google Play para RA*, acepte.

## 2. Uso

### Con realidad aumentada

| Pantalla | Qué hacer |
|---|---|
| **Inicio** | Párese junto a la señal de evacuación (POI_1), mire de frente hacia la puerta y apunte la cámara al piso. Al ver **"Piso detectado"** y la retícula verde, pulse **INICIAR**. Si a los 8 s no detecta el piso, aparece **"Iniciar igual"**. |
| **Navegación** | Camine siguiendo las flechas verdes. La tarjeta muestra el tramo, la distancia restante y la barra de progreso. No hace falta tocar nada. |
| **Aviso de giro** | A 1,5 m de cada esquina, la tarjeta se vuelve **ámbar**, el equipo vibra y la voz dice hacia dónde girar. |
| **Llegada** | Pantalla verde con el tiempo frente a la meta (2 min), los FPS y las pérdidas de seguimiento. **Finalizar** vuelve al inicio. |

### Modo sin RA (equipos sin ARCore)

En el inicio, el estado dice **"Celular sin ARCore: use el Modo sin RA"** y el botón se resalta en verde.

1. Párese en el inicio mirando a la puerta, con el equipo frente a usted, y pulse **Modo sin RA (plano y pasos)**.
2. Camine con pasos normales. Flecha **verde** = de frente; **ámbar** = gire hacia donde apunta.
3. En cada esquina, gire: el punto del plano espera en la esquina hasta que usted gire.
4. **- / +** ajustan el largo del paso (0,55–0,75 m es lo normal; desde la primera esquina se ajusta solo). **Alinear**: mire hacia donde sigue el pasillo y púlselo si la flecha se desvía. **Paso manual**: si un paso no se contó.

**Siempre disponibles:** Linterna · Reiniciar · Voz SÍ/NO · botón Atrás (vuelve al inicio; en el inicio, dos toques cierran la app).
Colores: verde = avanzar o listo · ámbar = atención o giro · rojo = sin seguimiento.

## 3. Compilar desde el código

| Requisito | Versión |
|---|---|
| Unity | 6000.3.25f1 (Unity 6.3 LTS) con Android Build Support |
| Plantilla | Universal 3D (URP) |
| Paquetes (Unity Registry) | **AR Foundation** y **Google ARCore XR Plugin** (no instale Vuforia en el mismo proyecto) |

1. Cree un proyecto **Universal 3D** en una ruta corta (por ejemplo, `C:\RVRA\EvacuacionRA_ARF`).
2. **Package Manager > Unity Registry**: instale *AR Foundation* y *Google ARCore XR Plugin*.
3. **File > Build Profiles > Android > Switch Platform**.
4. **Project Settings > XR Plug-in Management > Android**: marque **Google ARCore**. En **ARCore**, ponga **Requirement = Optional**. En **Project Validation**, pulse **Fix All**.
5. Cierre Unity y copie las carpetas `Assets/EvacuacionRA` y `Assets/StreamingAssets` de este repositorio (con sus `.meta`) dentro de `Assets/` del proyecto. Abra Unity.
6. **Window > TextMeshPro > Import TMP Essential Resources**.
7. **Herramientas > Evacuación RA > 1. Configurar Player Settings (Android)** → **2. Construir escena MVP** → **3. Revisar configuración AR** (todo con ✔).
8. **File > Build Profiles > Android > Build**.

Pruebas en el Editor (sin celular), ruta corta para casa (`Extras/RutaEvacuacion_habitacion.json`) y solución de problemas: [`Assets/EvacuacionRA/LEEME.txt`](Assets/EvacuacionRA/LEEME.txt).

## 4. Arquitectura

![Arquitectura v3.1](docs/arquitectura_v31.png)

| Capa | Componentes |
|---|---|
| AR Foundation + ARCore | AR Session, XR Origin, AR Plane Manager, AR Raycast Manager, AR Anchor Manager |
| Datos | `RutaEvacuacion.json` (4 POIs, 16 m) → `RouteLoader` → 14 flechas (`PulseEffect3D`) |
| Lógica | `InicioRutaController` (piso, ancla, inicio), `RouteProgressTracker` (tramo, distancia, giros, llegada, filtro de saltos), `ModoSinRA` + `SensoresSinRA` (pasos sobre la ruta) |
| Presentación | `AdvancedHUDManager`, `MapaRuta2D`, `FeedbackMultimodal` (voz, vibración, tonos), `AndroidFlashlightController` |
| Soporte | `RegistroSesion` (CSV de pruebas), `AppConfig`, `SafeAreaFitter`, `Editor/ConstruirEscenaMVP` |

## 5. Pruebas y resultados

| Prueba | Resultado |
|---|---|
| Recorrido de 16 m con RA en Xiaomi Pad 8 (Android 16), 13/12/2026 | **1:15 min** (meta 2:00) · **30 FPS** promedio · 3 pérdidas de seguimiento recuperadas |
| Equipos sin ARCore (nubia Neo 3 5G y otro) | La app lo detecta y ofrece el Modo sin RA |
| Lógica de navegación (`docs/verificar_tracker.py`) | 16,00 m, 14 flechas, 2 giros; los 6 puntos de control coinciden |
| Modo sin RA simulado (`docs/simular_modo_sin_ra.py`) | Con errores de dirección de hasta 15°, llega a menos de 0,8 m de la salida |

Cada recorrido se registra en `Android/data/com.grupo05.evacuacionra/files/registro_pruebas.csv`.

## 6. Documentación

- [Bitácora de versiones](CHANGELOG.md)
- [Capturas](docs/capturas/) · [Plano de la ruta](docs/Plano_Ruta.png) · [Wireflow](docs/wireflow_v21.png)
- Informe final, documento breve y video demo: entregados en el campus virtual del curso.

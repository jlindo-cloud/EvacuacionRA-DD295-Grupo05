# Bitácora de versiones · Evacuación RA

Cada versión resolvió un problema concreto encontrado en la anterior. Es la evidencia de iteración y perseverancia del proyecto.

## v3.1.0 · 13 de diciembre de 2026 · Modo sin RA para equipos sin ARCore

| Problema encontrado en la v3.0 | Solución en la 3.1 |
|---|---|
| Dos celulares del grupo (ZTE nubia Neo 3 5G y otro) no están certificados por Google para ARCore: "Sin seguimiento" y Play Store no ofrece *Servicios de Google Play para RA* | **Modo sin RA**: plano 2D de la ruta, flecha guiada por el giroscopio (o brújula) y avance con un contador de pasos sobre el acelerómetro. Cada paso avanza sobre la ruta solo si se camina en la dirección del tramo; en cada esquina espera el giro y recalibra el largo del paso |
| Al abrir en un equipo sin ARCore aparecía "Esta app requiere la versión más reciente de Servicios de Google Play para RA" | ARCore **Requirement = Optional** (menú 1) y AR Session apagada mientras se usa el Modo sin RA |
| El usuario no sabía por qué la app no iniciaba en su celular | Estado claro en el inicio: "Celular sin ARCore: use el Modo sin RA", con el botón resaltado en verde |
| El título "RUTA DE EVACUACIÓN" se cortaba | Tamaño automático del texto |
| Con pasos más largos que los estimados, la posición podía quedarse antes de la esquina (detectado en la simulación `docs/simular_modo_sin_ra.py`) | Zona de giro proporcional al tramo (30 %) y recalibración del paso en cada esquina |

**Prueba en dispositivo:** tablet Xiaomi Pad 8 (HyperOS 3.0.305.0, Android 16): ruta de 16 m en **1:15 min** (meta 2:00), **30 FPS** promedio, 3 pérdidas de seguimiento recuperadas.

## v3.0.0 · 13 de diciembre de 2026 · migración a AR Foundation

| Problema en la v2.1 | Solución en la v3.0 |
|---|---|
| Dependencia de Vuforia Engine y de su clave de licencia | **AR Foundation 6 + Google ARCore XR Plugin**: AR Plane Manager y AR Raycast Manager (piso), AR Anchor Manager (ancla), AR Session (estado del seguimiento) |
| El estado de sensores dependía de `DevicePoseBehaviour` de Vuforia | `EstadoSeguimiento` (Normal, Limitado, Sin seguimiento, No compatible) calculado con `ARSession.state` y `ARSession.notTrackingReason` |
| No se veía dónde se había detectado el piso | Retícula verde sobre el piso; solo se aceptan planos al menos 0,5 m bajo el celular (descarta mesas) |
| Íconos y botones dibujados como cuadrados: los PNG se importaban como textura | `.meta` con Texture Type = Sprite y respaldo de carga en el constructor |
| Linterna por la API de Vuforia | Linterna por la cámara de ARCore (AR Foundation 6.1+) con respaldo en la API de cámara de Android |
| La corrección con el letrero (`RecalibracionSenal`) dependía de Vuforia | Se retira; el letrero queda como punto de referencia para pararse al inicio |

## v2.1.0 · Diciembre 2026 · estabilidad, accesibilidad y medición

| Problema encontrado en la v2 | Solución en la 2.1 |
|---|---|
| Error de compilación CS0104: `Image` es ambiguo entre `UnityEngine.UI` y `Vuforia` (Vuforia 11 también define `Image`) | Alias `using Image = UnityEngine.UI.Image;` en los 4 scripts afectados |
| API mínimo 26, pero Vuforia 11 soporta Android 10 o superior: riesgo de fallo al combinar manifiestos | API mínimo 29 (Android 10) |
| Al reiniciar, el ancla se volvía a crear con el mismo nombre (Vuforia exige nombres únicos) | Nombre único por inicio, `RutaEvacuacion_N` |
| Si el ancla fallaba, la app quedaba en la pantalla de inicio | Respaldo: la ruta se coloca igual y se registra un aviso |
| Un salto falso del seguimiento cerca del inicio podía marcar "¡Llegó!" sin caminar: la búsqueda alcanzaba 2 tramos adelante, es decir, toda la ruta (detectado al ejecutar el algoritmo fuera de Unity) | La búsqueda se limita al tramo vecino y un avance de más de 2 m debe sostenerse 1 s para aceptarse |
| INICIAR podía pulsarse antes de cargar el JSON | Botón bloqueado hasta cargar la ruta; aviso si el JSON falla |
| La linterna marcaba "encendida" aunque el celular no la encendiera | Se respeta la respuesta de Vuforia |
| Sin Audio Listener: el constructor borraba la cámara por defecto | Se agrega al ARCamera |
| La pantalla se apagaba al caminar sin tocarla | `Screen.sleepTimeout = NeverSleep` |
| El botón Atrás de Android no hacía nada | Vuelve al inicio; doble toque sale |
| Cámara negra en algunos equipos con Vulkan | Solo OpenGLES3 |
| La flecha seguía siendo el placeholder de dos cubos | Se integra el asset de la Semana 10: `SM_FlechaEvacuacion` (38 triángulos, textura verde con borde blanco, pivote en la base) |
| Los avisos de giro solo eran visuales | Voz en español, vibración y tonos (accesibilidad), con botón Voz SÍ/NO |
| Las pruebas y el rendimiento no tenían datos medidos | `RegistroSesion`: CSV automático con tiempos, FPS y pérdidas de seguimiento; resultado en la pantalla de llegada |

## v2.0.0 · 1 de diciembre de 2026 · ruta medida e interfaz para emergencias

| Problema en la v1 | Solución en la v2 |
|---|---|
| Todas las señales de evacuación son iguales: el Image Target no sabe en qué lugar está | Inicio sin letrero: se detecta el piso (Ground Plane) y se ancla la ruta bajo el celular, mirando a la puerta |
| Al dejar de ver el letrero, desaparecían las flechas | Device Tracking: la ruta sigue anclada al piso durante todo el recorrido |
| Ruta y flechas puestas a mano | `RutaEvacuacion.json` con 4 POIs medidos con cinta (4 + 10 + 2 = 16 m); las 14 flechas se generan solas |
| HUD con texto pequeño y sin progreso | 4 pantallas: inicio por pasos, tarjeta de navegación con distancia y barra, aviso de giro en ámbar, llegada en verde |
| Sin mensaje de llegada | Llegada a ≤ 0.8 m de la escalera |
| Armado manual de la escena | Menú del Editor que construye la escena y los ajustes de Android |

## v1.0.0 · Octubre 2026 · Examen parcial

- Image Target del letrero (`EvacuationPlanDB`, 5 estrellas) y `EvacuationTargetHandler`: muestra las flechas con TRACKED o EXTENDED_TRACKED y vuelve a escanear si se pierde el letrero.
- Material URP Lit verde #00FF66 con emisión (resolvió el material magenta).
- Canvas 1080 × 1920 con paneles de escaneo y guiado.
- APK `PlanoEvacuacionRA_v1.apk` (ARM64, IL2CPP).

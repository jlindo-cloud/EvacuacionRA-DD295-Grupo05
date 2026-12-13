"""Port 1:1 de RouteProgressTracker.ActualizarProgreso (C#) para verificar la lógica fuera de Unity."""
import json, math
ruta = json.load(open('Assets/StreamingAssets/RutaEvacuacion.json', encoding='utf-8'))
V = [(p['posX'], p['posZ']) for p in ruta['pois']]
acc = [0.0]
for i in range(1, len(V)): acc.append(acc[-1] + math.dist(V[i-1], V[i]))
total = acc[-1]
cross = lambda a, b: a[0]*b[1] - a[1]*b[0]   # componente y de Vector3.Cross((ax,0,az),(bx,0,bz)) = az*bx - ax*bz
def cross_y(a, b): return a[1]*b[0] - a[0]*b[1]
esquinas = [k for k in range(1, len(V)-1) if abs(cross_y((V[k][0]-V[k-1][0], V[k][1]-V[k-1][1]), (V[k+1][0]-V[k][0], V[k+1][1]-V[k][1]))) > 0.01]
print(f"Ruta: {total:.2f} m, {len(V)} POIs, {len(esquinas)} giros")
# flechas (RouteLoader)
n_fl = 0
for i in range(len(V)-1):
    L = math.dist(V[i], V[i+1]); n_fl += max(1, math.ceil(L / ruta['distanciaEntreFlechas'] - 0.0001))
print("Flechas generadas:", n_fl)
def dseg(p, i):
    a = V[i]; ab = (V[i+1][0]-a[0], V[i+1][1]-a[1]); l2 = ab[0]**2 + ab[1]**2
    t = max(0, min(1, ((p[0]-a[0])*ab[0] + (p[1]-a[1])*ab[1]) / l2)) if l2 > 0 else 0
    return math.dist(p, (a[0]+ab[0]*t, a[1]+ab[1]*t)), t
estado = dict(seg=0, tramo=1, llego=False, avisado=-1, acept=0.0, tsalto=0.0)
def actualizar(p, avisos):
    ult = len(V)-2; s = estado['seg']
    dM, tM = dseg(p, s); mejor = s
    for i in range(max(0, s-1), min(ult, s+1)+1):
        if i == s: continue
        d, t = dseg(p, i)
        if d < dM - 0.2: dM, tM, mejor = d, t, i
    avance = acc[mejor] + tM*(acc[mejor+1]-acc[mejor])
    if avance - estado['acept'] > 2.0:
        estado['tsalto'] += 0.1
        if estado['tsalto'] < 1.0: return None
    estado['tsalto'] = 0.0; estado['acept'] = avance; estado['seg'] = mejor
    rest = max(0, total-avance)
    estado['tramo'] = mejor + 1
    dg, der = -1, None
    for k in esquinas:
        if acc[k] <= avance + 0.001: continue
        dg = acc[k] - avance
        der = cross_y((V[k][0]-V[k-1][0], V[k][1]-V[k-1][1]), (V[k+1][0]-V[k][0], V[k+1][1]-V[k][1])) > 0
        if dg <= 1.5 and estado['avisado'] != k: estado['avisado'] = k; avisos.append((k, der))
        break
    if rest <= 0.8: estado['llego'] = True; rest = 0
    return rest, avance/total, dg, der
# Recorrido continuo cada 10 cm (como la guía)
puntos = []
for i in range(len(V)-1):
    L = math.dist(V[i], V[i+1]); n = int(round(L/0.1))
    for k in range(n): puntos.append((V[i][0]+(V[i+1][0]-V[i][0])*k/n, V[i][1]+(V[i+1][1]-V[i][1])*k/n))
puntos.append(V[-1])
avisos = []; llegada_en = None
for idx, p in enumerate(puntos):
    res = actualizar(p, avisos)
    if res: r, pr, dg, der = res
    if estado['llego'] and llegada_en is None: llegada_en = p
print("Avisos de giro:", [("derecha" if d else "izquierda") for _, d in avisos])
print("Llegada detectada en:", llegada_en)
# Tabla de control de la guía
print("\nPosición (X,Z) -> tarjeta, distancia, barra")
estado.update(seg=0, tramo=1, llego=False, avisado=-1, acept=0.0, tsalto=0.0)
for p in [(0,0),(0,2.6),(-0.5,4),(-5,4),(-8.6,4),(-10,5.3)]:
    for _ in range(12):
        res = actualizar(p, [])
        if res: r, pr, dg, der = res
    if estado['llego']: print(p, "LLEGADA"); continue
    tarjeta = (f"ÁMBAR GIRE A LA {'DERECHA' if der else 'IZQUIERDA'} en {dg:.1f} m" if 0 <= dg <= 1.5 else f"Tramo {estado['tramo']} de 3")
    print(p, tarjeta, f"{r:.1f} m", f"{pr*100:.0f} %")
# Robustez: desvío lateral de 0.4 m en el pasillo
estado.update(seg=0, tramo=1, llego=False, avisado=-1, acept=0.0, tsalto=0.0)
for p in [(0,1),(0,3),(-0.5,4.4),(-3,4.4),(-6,3.6)]:
    for _ in range(12):
        res = actualizar(p, [])
        if res: r, pr, dg, der = res
print("Con 40 cm de desvío lateral en el pasillo, en (-6, 3.6): tramo", estado['tramo'], f"restante {r:.1f} m")
# Salto falso: de POI_1 directo a la escalera (no debe dar llegada)
estado.update(seg=0, tramo=1, llego=False, avisado=-1, acept=0.0, tsalto=0.0)
actualizar((0, 0), [])
for k in range(5): actualizar((-10, 6), [])   # salto falso de 0.5 s
print("Salto falso de 0.5 s de (0,0) a (-10,6): llegada =", estado['llego'], "· avance aceptado =", round(estado['acept'], 2), "m")
for k in range(3): actualizar((0, 0.1), [])
print("Vuelve a la posición real: llegada =", estado['llego'], "· tramo", estado['seg'] + 1)

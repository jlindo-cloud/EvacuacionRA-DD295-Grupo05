"""Simulación del Modo sin RA (port de ModoSinRA.Avanzar en C#).
Recorre la ruta de 16 m con distintos largos de paso reales y errores de dirección,
y mide a qué distancia de la salida queda la posición estimada cuando la persona llega.
Uso (desde la raíz del repositorio):  python docs/simular_modo_sin_ra.py
"""
import json, math, random

def dang(a, b):                      # Mathf.DeltaAngle(a, b)
    d = (b - a) % 360
    return d - 360 if d > 180 else d

class ModoSinRA:
    def __init__(s, pts, paso=0.65, zona=1.5, fraccion=0.3, tol=55, pmin=0.4, pmax=0.9):
        n = len(pts); s.acum = [0.0] * n; s.ang = [0.0] * (n - 1); s.esq = [False] * n
        for i in range(1, n):
            dx, dz = pts[i][0] - pts[i-1][0], pts[i][1] - pts[i-1][1]
            s.acum[i] = s.acum[i-1] + math.hypot(dx, dz)
            s.ang[i-1] = math.degrees(math.atan2(dx, dz))        # 0° = hacia la puerta, 90° = derecha
        for i in range(1, n - 1):
            s.esq[i] = abs(dang(s.ang[i-1], s.ang[i])) > 30
        s.total = s.acum[-1]; s.s = 0.0; s.L = paso; s.zona = zona; s.fr = fraccion; s.tol = tol
        s.pmin, s.pmax = pmin, pmax; s.pt = 0
    def tramo(s, d):
        for i in range(len(s.ang) - 1):
            if d < s.acum[i+1]: return i
        return len(s.ang) - 1
    def Z(s, i): return max(s.zona, s.fr * (s.acum[i+1] - s.acum[i]))
    def avanzar(s, rel):
        L = s.L; i = s.tramo(s.s); sig = i + 1 < len(s.ang); dif = abs(dang(s.ang[i], rel))
        if sig and s.esq[i+1] and s.acum[i+1] - s.s <= s.Z(i) and abs(dang(s.ang[i+1], rel)) <= s.tol:
            if s.pt >= 4:                                         # recalibra el paso en la esquina
                medido = (s.acum[i+1] - s.acum[i]) / s.pt
                s.L = min(s.pmax, max(s.pmin, s.L + 0.3 * (medido - s.L)))
            s.s = max(s.s, s.acum[i+1]) + s.L; s.pt = 1
        elif dif <= s.tol:
            nuevo = s.s + L
            if sig and s.esq[i+1] and nuevo > s.acum[i+1]: nuevo = s.acum[i+1]   # espera el giro
            s.s = nuevo; s.pt += 1
        elif i > 0 and s.esq[i] and s.s - s.acum[i] <= s.Z(i-1) and abs(dang(s.ang[i-1], rel)) <= s.tol:
            s.s = s.acum[i]; s.pt += 1
        elif dif >= 180 - s.tol:
            s.s = max(0.0, s.s - L)
        s.s = min(max(s.s, 0.0), s.total)

ruta = json.load(open('Assets/StreamingAssets/RutaEvacuacion.json', encoding='utf-8'))
P = [(p['posX'], p['posZ']) for p in ruta['pois']]
random.seed(2)
print('paso real | error dir. | error final máx. (20 recorridos)')
for paso_real in (0.45, 0.55, 0.65, 0.75, 0.85):
    for ruido in (0, 15, 25):
        peor = 0.0
        for _ in range(20):
            m = ModoSinRA(P); real = ModoSinRA(P); pos = 0.0; n = 0
            while pos < real.total and n < 300:
                m.avanzar(real.ang[real.tramo(pos)] + random.gauss(0, ruido))
                pos += paso_real * random.uniform(0.9, 1.1); n += 1
            peor = max(peor, real.total - m.s)
        print(f'  {paso_real:.2f} m  |   {ruido:2d}°     |  {peor:.2f} m' + ('  (dentro del radio de llegada 0,8 m)' if peor <= 0.8 else ''))

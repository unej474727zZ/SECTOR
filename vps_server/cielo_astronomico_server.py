#!/usr/bin/env python3
"""
Servidor Astronómico en Tiempo Real para Sector 5 — Maracay Destructible.
- Motor de efemérides reales: PyEphem (XEphem / VSOP87 / Jean Meeus) calculado desde
  La Coromoto, Maracay, Venezuela (10.2615° N, -67.6180° E, 446 m s.n.m.).
- Catálogo estelar real: Hipparcos / Yale Bright Star Catalog (1,198 estrellas reales hasta mag 4.75)
  + 18 objetos icónicos de cielo profundo (Messier / NGC).
- Endpoints (detrás de Nginx en http://162.35.32.113/maracay/sky/):
    GET /api/sky/health
    GET /api/sky/catalog
    GET /api/sky/live         (efemérides en tiempo real exacto UTC, caché 15s)
    GET /api/sky/live?unix=X  (efemérides para un instante Unix específico)
"""
import datetime
import json
import math
import os
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

import ephem

HOST = "127.0.0.1"
PORT = 8088
LAT_MARACAY = "10.2615"
LON_MARACAY = "-67.6180"
ELEV_MARACAY_M = 446.0
AU_KM = 149597870.7
RAD2DEG = 180.0 / math.pi

CATALOG_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sky_catalog_maracay.json")
_CATALOG_BYTES = b'{"source":"empty","stars":[],"dsos":[]}'
if os.path.exists(CATALOG_PATH):
    with open(CATALOG_PATH, "rb") as _f:
        _CATALOG_BYTES = _f.read()

_CACHE_LOCK = threading.Lock()
_CACHE_TS = 0.0
_CACHE_BYTES = b""

CONSTELACIONES_ES = {
    "And": "Andrómeda", "Ant": "Antlia", "Aps": "Apus", "Aqr": "Acuario", "Aql": "Águila",
    "Ara": "Altar", "Ari": "Aries", "Aur": "Auriga", "Boo": "Boyero", "Cae": "Cincel",
    "Cam": "Jirafa", "Cnc": "Cáncer", "CVn": "Lebreles", "CMa": "Can Mayor", "CMi": "Can Menor",
    "Cap": "Capricornio", "Car": "Carina", "Cas": "Casiopea", "Cen": "Centauro", "Cep": "Cefeo",
    "Cet": "Ballena", "Cha": "Camaleón", "Cir": "Compás", "Col": "Paloma", "Com": "Cabellera de Berenice",
    "CrA": "Corona Austral", "CrB": "Corona Boreal", "Crv": "Cuervo", "Crt": "Copa", "Cru": "Cruz del Sur",
    "Cyg": "Cisne", "Del": "Delfín", "Dor": "Dorado", "Dra": "Dragón", "Equ": "Caballito",
    "Eri": "Erídano", "For": "Horno", "Gem": "Géminis", "Gru": "Grulla", "Her": "Hércules",
    "Hor": "Reloj", "Hya": "Hidra", "Hyi": "Hidra Macho", "Ind": "Indio", "Lac": "Lagarto",
    "Leo": "Leo", "LMi": "León Menor", "Lep": "Liebre", "Lib": "Libra", "Lup": "Lobo",
    "Lyn": "Lince", "Lyr": "Lira", "Men": "Mesa", "Mic": "Microscopio", "Mon": "Unicornio",
    "Mus": "Mosca", "Nor": "Escuadra", "Oct": "Octante", "Oph": "Ofiuco", "Ori": "Orión",
    "Pav": "Pavo", "Peg": "Pegaso", "Per": "Perseo", "Phe": "Fénix", "Pic": "Pintor",
    "Psc": "Piscis", "PsA": "Pez Austral", "Pup": "Popa", "Pyx": "Brújula", "Ret": "Retículo",
    "Sge": "Flecha", "Sgr": "Sagitario", "Sco": "Escorpio", "Scl": "Escultor", "Sct": "Escudo",
    "Ser": "Serpiente", "Sex": "Sextante", "Tau": "Tauro", "Tel": "Telescopio", "Tri": "Triángulo",
    "TrA": "Triángulo Austral", "Tuc": "Tucán", "UMa": "Osa Mayor", "UMi": "Osa Menor",
    "Vel": "Vela", "Vir": "Virgo", "Vol": "Pez Volador", "Vul": "Zorro",
}


def calcular_cielo_utc(unix_ts: float) -> dict:
    dt = datetime.datetime.fromtimestamp(unix_ts, tz=datetime.timezone.utc)
    obs = ephem.Observer()
    obs.lat = LAT_MARACAY
    obs.lon = LON_MARACAY
    obs.elevation = ELEV_MARACAY_M
    obs.pressure = 1010.0
    obs.temp = 26.0
    obs.date = dt.strftime("%Y/%m/%d %H:%M:%S")

    lst_deg = (float(obs.sidereal_time()) * RAD2DEG) % 360.0

    cuerpos_def = [
        ("sun", "Sol", "star", ephem.Sun(), [1.0, 0.96, 0.82]),
        ("moon", "Luna", "moon", ephem.Moon(), [0.96, 0.95, 0.90]),
        ("mercury", "Mercurio", "planet", ephem.Mercury(), [0.78, 0.76, 0.74]),
        ("venus", "Venus", "planet", ephem.Venus(), [1.0, 0.97, 0.88]),
        ("mars", "Marte", "planet", ephem.Mars(), [1.0, 0.48, 0.28]),
        ("jupiter", "Júpiter", "planet", ephem.Jupiter(), [0.98, 0.88, 0.72]),
        ("saturn", "Saturno", "planet", ephem.Saturn(), [0.96, 0.84, 0.56]),
        ("uranus", "Urano", "planet", ephem.Uranus(), [0.58, 0.92, 0.98]),
        ("neptune", "Neptuno", "planet", ephem.Neptune(), [0.34, 0.56, 1.0]),
    ]

    # Precalcular longitud eclíptica solar para saber si la Luna está creciente o menguante
    sol_ref = ephem.Sun(obs)
    sol_ra = float(sol_ref.ra)

    bodies = []
    for cid, nombre, kind, obj, color in cuerpos_def:
        obj.compute(obs)
        az = (float(obj.az) * RAD2DEG) % 360.0
        alt = float(obj.alt) * RAD2DEG
        ra = (float(obj.ra) * RAD2DEG) % 360.0
        dec = float(obj.dec) * RAD2DEG
        mag = float(obj.mag)
        dist_au = float(obj.earth_distance)
        dist_km = dist_au * AU_KM
        size_arcsec = float(obj.size)
        phase_pct = float(getattr(obj, "phase", 100.0))
        con_code = ephem.constellation(obj)[0]
        con_es = CONSTELACIONES_ES.get(con_code, con_code)

        entry = {
            "id": cid,
            "name": nombre,
            "kind": kind,
            "az": round(az, 3),
            "alt": round(alt, 3),
            "ra": round(ra, 4),
            "dec": round(dec, 4),
            "mag": round(mag, 2),
            "dist_au": round(dist_au, 4),
            "dist_km": round(dist_km, 0),
            "size_arcsec": round(size_arcsec, 2),
            "phase_pct": round(phase_pct, 1),
            "con": con_es,
            "col": color,
        }

        if cid == "moon":
            d_ra = (float(obj.ra) - sol_ra) % (2.0 * math.pi)
            entry["waxing"] = d_ra < math.pi
            # Nombre de fase lunar en español
            p = phase_pct
            if p < 3.0:
                fase = "Luna Nueva"
            elif p > 97.0:
                fase = "Luna Llena"
            elif 45.0 <= p <= 55.0:
                fase = "Cuarto Creciente" if entry["waxing"] else "Cuarto Menguante"
            elif p < 45.0:
                fase = "Creciente Iluminante" if entry["waxing"] else "Menguante"
            else:
                fase = "Gibosa Creciente" if entry["waxing"] else "Gibosa Menguante"
            entry["phase_name"] = fase

        elif cid == "saturn":
            entry["ring_tilt_deg"] = round(float(getattr(obj, "earth_tilt", 0.15)) * RAD2DEG, 2)

        elif cid == "jupiter":
            lunas = []
            for lname, lobj in [("Ío", ephem.Io()), ("Europa", ephem.Europa()), ("Ganimedes", ephem.Ganymede()), ("Calisto", ephem.Callisto())]:
                lobj.compute(obs)
                lunas.append({"n": lname, "x": round(float(lobj.x), 2), "y": round(float(lobj.y), 2)})
            entry["moons"] = lunas

        bodies.append(entry)

    return {
        "ok": True,
        "engine": f"PyEphem {ephem.__version__} (VSOP87/Meeus)",
        "location": "La Coromoto, Maracay, VE",
        "lat": float(LAT_MARACAY),
        "lon": float(LON_MARACAY),
        "server_unix_utc": round(unix_ts, 2),
        "utc_iso": dt.strftime("%Y-%m-%dT%H:%M:%SZ"),
        "lst_deg": round(lst_deg, 4),
        "bodies": bodies,
    }


def obtener_live_cached() -> bytes:
    global _CACHE_TS, _CACHE_BYTES
    now = time.time()
    with _CACHE_LOCK:
        if _CACHE_BYTES and (now - _CACHE_TS) < 15.0:
            return _CACHE_BYTES
    payload = json.dumps(calcular_cielo_utc(now), separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    with _CACHE_LOCK:
        _CACHE_TS = now
        _CACHE_BYTES = payload
    return payload


class SkyHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, format, *args):
        pass

    def _send_json(self, body: bytes, status: int = 200, cache_hdr: str = "no-store"):
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", cache_hdr)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        parsed = urlparse(self.path)
        p = parsed.path.rstrip("/")

        if p in ("/api/sky/health", "/health"):
            body = json.dumps({
                "ok": True,
                "engine": f"PyEphem {ephem.__version__}",
                "catalog_bytes": len(_CATALOG_BYTES),
            }).encode("utf-8")
            self._send_json(body)
            return

        if p in ("/api/sky/catalog", "/catalog"):
            self._send_json(_CATALOG_BYTES, cache_hdr="public, max-age=86400")
            return

        if p in ("/api/sky/live", "/live"):
            qs = parse_qs(parsed.query)
            if "unix" in qs:
                try:
                    u = float(qs["unix"][0])
                    data = calcular_cielo_utc(u)
                    self._send_json(json.dumps(data, separators=(",", ":"), ensure_ascii=False).encode("utf-8"))
                    return
                except Exception:
                    pass
            self._send_json(obtener_live_cached(), cache_hdr="public, max-age=15")
            return

        self._send_json(b'{"error":"not_found"}', status=404)


def main():
    srv = ThreadingHTTPServer((HOST, PORT), SkyHandler)
    print(f"[SKY-VPS] Cielo Astronómico Maracay escuchando en http://{HOST}:{PORT} (PyEphem {ephem.__version__}, catalog={len(_CATALOG_BYTES)} B)", flush=True)
    srv.serve_forever()


if __name__ == "__main__":
    main()

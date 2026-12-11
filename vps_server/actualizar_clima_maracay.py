#!/usr/bin/env python3
"""
Servicio gratuito 24/7 para el VPS (162.35.32.113):
Consulta el clima real de La Coromoto, Maracay (Venezuela, UTC-4) usando fuentes 100% gratuitas
(Open-Meteo CC BY 4.0 sin API key + respaldo gratuito wttr.in) y guarda /var/www/html/maracay/clima.json.
Filtra el ruido numérico de llovizna traza (<0.25mm con aire seco/parcialmente despejado) que los modelos
globales generan cerca de la Cordillera de la Costa / Henri Pittier cuando en Maracay no está lloviendo.
"""
import datetime
import json
import os
import urllib.request

OUT_FILE = "/var/www/html/maracay/clima.json"
TMP_FILE = "/var/www/html/maracay/clima.json.tmp"
LAT = 10.2630
LON = -67.6198

OPEN_METEO_URL = (
    f"https://api.open-meteo.com/v1/forecast?latitude={LAT}&longitude={LON}"
    "&current=temperature_2m,relative_humidity_2m,is_day,precipitation,rain,showers,weather_code,cloud_cover,wind_speed_10m"
    "&daily=sunrise,sunset&timezone=America/Caracas&forecast_days=1"
)
WTTR_URL = "https://wttr.in/Maracay,Venezuela?format=j1"

WMO_DESC = {
    0: "Despejado",
    1: "Mayormente despejado",
    2: "Parcialmente nublado",
    3: "Nublado",
    45: "Neblina",
    48: "Niebla densa",
    51: "Llovizna ligera",
    53: "Llovizna moderada",
    55: "Llovizna densa",
    61: "Lluvia ligera",
    63: "Lluvia moderada",
    65: "Lluvia fuerte",
    80: "Chubascos ligeros",
    81: "Chubascos moderados",
    82: "Chubascos fuertes",
    95: "Tormenta eléctrica",
    96: "Tormenta con granizo",
    99: "Tormenta severa",
}


def parse_hhmm(iso_str: str, fallback: float) -> float:
    try:
        t = iso_str.split("T")[1]
        h, m = t.split(":")[:2]
        return round(int(h) + int(m) / 60.0, 3)
    except Exception:
        return fallback


def cloud_to_wmo(clouds: int) -> int:
    if clouds >= 80:
        return 3
    if clouds >= 38:
        return 2
    if clouds >= 15:
        return 1
    return 0


def fetch_open_meteo():
    req = urllib.request.Request(OPEN_METEO_URL, headers={"User-Agent": "MaracayDestructible-VPS/1.1"})
    with urllib.request.urlopen(req, timeout=12) as resp:
        raw = json.loads(resp.read().decode("utf-8"))

    cur = raw.get("current", {})
    daily = raw.get("daily", {})
    utc_offset = int(raw.get("utc_offset_seconds", -14400))
    now_utc = datetime.datetime.now(datetime.timezone.utc)
    now_local = now_utc + datetime.timedelta(seconds=utc_offset)
    hora_dec = round(now_local.hour + now_local.minute / 60.0 + now_local.second / 3600.0, 4)

    sr_list = daily.get("sunrise") or []
    ss_list = daily.get("sunset") or []
    amanecer = parse_hhmm(sr_list[0], 6.40) if sr_list else 6.40
    atardecer = parse_hhmm(ss_list[0], 18.10) if ss_list else 18.10

    wcode = int(cur.get("weather_code", 0) or 0)
    humedad = int(cur.get("relative_humidity_2m", 60) or 60)
    nubes = int(cur.get("cloud_cover", 20) or 20)
    lluvia = float(cur.get("rain", 0.0) or 0.0) + float(cur.get("showers", 0.0) or 0.0)
    precip = float(cur.get("precipitation", 0.0) or 0.0)
    lluvia_eff = round(max(lluvia, precip), 2)

    # Filtrar falso positivo de "llovizna traza" (0.05-0.20mm) del modelo numérico en aire seco/soleado
    if wcode in (51, 53) and (
        lluvia_eff < 0.25
        or (humedad < 68 and lluvia_eff < 0.45)
        or (nubes < 55 and lluvia_eff < 0.40)
    ):
        lluvia_eff = 0.0
        wcode = cloud_to_wmo(nubes)
    elif wcode in (61, 80) and lluvia_eff < 0.15 and humedad < 65:
        lluvia_eff = 0.0
        wcode = cloud_to_wmo(nubes)

    return {
        "fuente": "open-meteo-free",
        "ciudad": "La Coromoto, Maracay",
        "lat": LAT,
        "lon": LON,
        "utc_offset_sec": utc_offset,
        "server_unix_utc": int(now_utc.timestamp()),
        "hora_local_texto": now_local.strftime("%H:%M"),
        "hora_decimal": hora_dec,
        "amanecer_decimal": amanecer,
        "atardecer_decimal": atardecer,
        "temperatura_c": round(float(cur.get("temperature_2m", 28.0) or 28.0), 1),
        "humedad_pct": humedad,
        "nubosidad_pct": nubes,
        "lluvia_mm": lluvia_eff,
        "viento_kmh": round(float(cur.get("wind_speed_10m", 6.0) or 6.0), 1),
        "weather_code": wcode,
        "es_dia": bool(cur.get("is_day", 1)),
        "descripcion": WMO_DESC.get(wcode, "Variable"),
    }


def fetch_wttr_fallback():
    req = urllib.request.Request(WTTR_URL, headers={"User-Agent": "MaracayDestructible-VPS/1.1"})
    with urllib.request.urlopen(req, timeout=12) as resp:
        raw = json.loads(resp.read().decode("utf-8"))

    cur = (raw.get("current_condition") or [{}])[0]
    utc_offset = -14400
    now_utc = datetime.datetime.now(datetime.timezone.utc)
    now_local = now_utc + datetime.timedelta(seconds=utc_offset)
    hora_dec = round(now_local.hour + now_local.minute / 60.0 + now_local.second / 3600.0, 4)

    precip = float(cur.get("precipMM", 0.0) or 0.0)
    clouds = int(cur.get("cloudcover", 25) or 25)
    humedad = int(cur.get("humidity", 60) or 60)
    wcode = 61 if (precip >= 0.30 and humedad >= 68) else cloud_to_wmo(clouds)
    if wcode < 50:
        precip = 0.0

    return {
        "fuente": "wttr-free-fallback",
        "ciudad": "La Coromoto, Maracay",
        "lat": LAT,
        "lon": LON,
        "utc_offset_sec": utc_offset,
        "server_unix_utc": int(now_utc.timestamp()),
        "hora_local_texto": now_local.strftime("%H:%M"),
        "hora_decimal": hora_dec,
        "amanecer_decimal": 6.40,
        "atardecer_decimal": 18.10,
        "temperatura_c": round(float(cur.get("temp_C", 28.0) or 28.0), 1),
        "humedad_pct": humedad,
        "nubosidad_pct": clouds,
        "lluvia_mm": round(precip, 2),
        "viento_kmh": round(float(cur.get("windspeedKmph", 6.0) or 6.0), 1),
        "weather_code": wcode,
        "es_dia": 6.4 <= hora_dec <= 18.1,
        "descripcion": WMO_DESC.get(wcode, "Variable"),
    }


def main():
    try:
        out = fetch_open_meteo()
    except Exception:
        out = fetch_wttr_fallback()

    os.makedirs(os.path.dirname(OUT_FILE), exist_ok=True)
    with open(TMP_FILE, "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
    os.replace(TMP_FILE, OUT_FILE)


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""
Generador de boletines de radio de emergencia en español latino/venezolano SERIO y NATURAL
(4 voces nativas en español: Miguel, Carito, Fernando y Paola) vía ElevenLabs TTS.
Reemplaza todas las voces en assets/audio/desastres/ eliminando acentos extranjeros y tonos exagerados.
"""

import json
import math
import os
import sys
import urllib.request
import wave
import numpy as np

SR = 24000
PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "desastres")

# 4 voces 100% VENEZOLANAS nativas (William, Paez, Fabian y Kenia — cero acento mexicano ni gringo!)
VOICES = {
    "locutor":  "eXNSF50H1ACbu1UJg6Y9",  # William_VZ - Venezolano grave, serio y natural
    "bombera":  "ZGiKJUFtvYNJyFmt3PV1",  # Kenia_VZ - Venezolana clara y natural
    "unidad":   "7GaITku6xInwXWCagLU1",  # Fabian_VZ - Venezolano conversacional y firme
    "despacho": "prJ5DgAPfuJ6M9IkSWfJ",  # Paez_VZ - Venezolano maduro, sereno y creíble
}
FALLBACK_VOICE = "eXNSF50H1ACbu1UJg6Y9"

HUMAN_RADIO_CLIPS = [
    # 5 alertas base de catástrofes (ahora 100% voz nativa sobria)
    (
        "desastre_voz_meteorito.wav",
        "locutor",
        "Alerta de emergencia en Maracay. Se detectó un meteorito en trayectoria de descenso sobre el sector oeste. Busque cobertura lejos de ventanales y siga las indicaciones en pantalla.",
    ),
    (
        "desastre_voz_impacto_inminente.wav",
        "unidad",
        "Diez segundos para impacto. Aléjese del punto marcado y cubra su cabeza.",
    ),
    (
        "desastre_voz_terremoto.wav",
        "locutor",
        "Se registra un sismo de alta magnitud en Maracay con fracturas abiertas en la calzada. Aléjese de fachadas dañadas, postes eléctricos y vehículos estacionados.",
    ),
    (
        "desastre_voz_incendios.wav",
        "bombera",
        "Reporte de incendios múltiples en La Coromoto. El humo reduce la visibilidad en varias cuadras; avance en contra del viento y evite zonas con fuga de gas.",
    ),
    (
        "desastre_voz_eclipse.wav",
        "locutor",
        "Comienza la fase de totalidad del eclipse solar sobre Aragua. Se reporta descenso de temperatura y fallas intermitentes en el alumbrado público.",
    ),
    # 16 boletines variados de radio en vivo (tono sobrio, creíble, sin exageraciones)
    (
        "desastre_radio_humano_1.wav",
        "unidad",
        "Central, unidad en Avenida Bolívar. Cayó un poste de alta tensión cerca de la panadería y el paso vehicular quedó cerrado. Desvíen el tráfico hacia el parque.",
    ),
    (
        "desastre_radio_humano_2.wav",
        "bombera",
        "Central, brigada tres en La Coromoto. Evacuamos a dos residentes en la esquina norte, pero el humo sigue denso y hay cables activos sobre la acera. Solicitamos apoyo en el cuadrante.",
    ),
    (
        "desastre_radio_humano_3.wav",
        "locutor",
        "Se percibe una nueva réplica en la ciudad. Mantengan la calma, permanezcan en áreas despejadas y no intenten regresar a estructuras agrietadas.",
    ),
    (
        "desastre_radio_humano_4.wav",
        "unidad",
        "Aviso para el personal cerca de Fetraragua. Dos transformadores fallaron junto a la vía principal; rodeen la zona por los espacios abiertos hacia el estadio.",
    ),
    (
        "desastre_radio_bajas_1.wav",
        "despacho",
        "Actualización del Hospital Central de Maracay. Ingresan decenas de heridos por traumatismos y quemaduras. Se solicita despejar las avenidas principales para el paso de ambulancias.",
    ),
    (
        "desastre_radio_bajas_2.wav",
        "locutor",
        "Los equipos de rescate en Sector Cinco confirman víctimas bajo los derrumbes y continúan las labores de búsqueda. Si escuchan señales de personas atrapadas, reporten la ubicación.",
    ),
    (
        "desastre_radio_rutas_1.wav",
        "unidad",
        "Reporte vial para Calle Aragua y Calle Colón. El tramo sur está intransitable por hundimiento del asfalto. Utilicen la salida norte hacia Avenida Bolívar y la Intercomunal.",
    ),
    (
        "desastre_radio_rutas_2.wav",
        "bombera",
        "Se habilitaron puntos de resguardo en el Parque Santos Michelena y en el Estadio Hermanos Ghersi con atención médica y agua potable. Trasládense con precaución.",
    ),
    (
        "desastre_radio_situacion_1.wav",
        "locutor",
        "El servicio eléctrico permanece interrumpido en gran parte del oeste tras la falla en la subestación. Las líneas telefónicas presentan saturación; mantengan esta frecuencia activa.",
    ),
    (
        "desastre_radio_situacion_2.wav",
        "despacho",
        "Se detectó una fuga de gas en los alrededores de la grieta principal. Eviten encender motores o generar chispas cerca de la zona afectada.",
    ),
    (
        "desastre_radio_tornado.wav",
        "unidad",
        "Confirmado tornado sobre La Coromoto con daños severos en techos y viviendas. Resguárdense en estructuras firmes lejos de puertas y ventanas.",
    ),
    (
        "desastre_radio_terremoto_replicas.wav",
        "unidad",
        "Atención todas las unidades. Continúan registrándose réplicas de consideración; manténganse alejados de paredes debilitadas y balcones.",
    ),
    (
        "desastre_radio_incendios_humo.wav",
        "bombera",
        "El viento está propagando los focos de incendio entre varias cuadras. Cubran nariz y boca con un paño húmedo y evacúen en dirección contraria al humo.",
    ),
    (
        "desastre_radio_huracan.wav",
        "locutor",
        "Lluvias intensas y ráfagas fuertes afectan todo el sector. No crucen avenidas inundadas debido a alcantarillas abiertas y cables caídos bajo el agua.",
    ),
    (
        "desastre_radio_meteorito_impacto.wav",
        "unidad",
        "Impacto confirmado en el sector oeste. El cráter presenta temperaturas extremas; ningún civil debe acercarse sin equipo de protección térmica.",
    ),
    (
        "desastre_radio_meteorito_oleada.wav",
        "despacho",
        "El radar monitorea nuevos fragmentos ingresando sobre el estado Aragua. Permanezcan atentos a los avisos y eviten zonas descubiertas.",
    ),
]


def load_api_key() -> str:
    env_key = os.environ.get("ELEVENLABS_API_KEY", "").strip()
    if env_key:
        return env_key
    for cand in (os.path.join(PROJECT_DIR, ".env"), os.path.join(os.path.dirname(PROJECT_DIR), ".env")):
        if os.path.isfile(cand):
            with open(cand, "r", encoding="utf-8") as fh:
                for line in fh:
                    line = line.strip()
                    if line.startswith("ELEVENLABS_API_KEY="):
                        return line.split("=", 1)[1].strip().strip('"').strip("'")
    return ""


def process_radio(mono: np.ndarray, rol: str) -> np.ndarray:
    n = len(mono)
    fft = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    hp_hz = 165.0 if rol in ("locutor", "despacho") else 230.0
    lp_hz = 5200.0 if rol in ("locutor", "despacho") else 4300.0
    hp = 1.0 / (1.0 + (hp_hz / np.maximum(freqs, 1.0)) ** 4)
    lp = 1.0 / (1.0 + (freqs / lp_hz) ** 4)
    filtered = np.fft.irfft(fft * hp * lp, n=n)
    filtered = np.tanh(filtered * 1.08) * 0.94

    if rol in ("bombera", "unidad"):
        ck_len = int(SR * 0.032)
        t = np.arange(ck_len, dtype=np.float64) / SR
        click = (np.random.default_rng(42).normal(0, 0.05, ck_len) + np.sin(2.0 * math.pi * 1200.0 * t) * 0.05) * np.exp(-t * 58.0)
        out = np.concatenate([click, np.zeros(int(SR * 0.02), dtype=np.float64), filtered])
    else:
        out = filtered

    rms = float(np.sqrt(np.mean(out * out))) + 1e-9
    out *= min((10.0 ** (-12.5 / 20.0)) / rms, 9.0)
    peak = float(np.max(np.abs(out)))
    if peak > 0.88:
        out = np.tanh(out / 0.88) * 0.88
    return np.clip(out, -0.98, 0.98)


def generate_tts(api_key: str, text: str, rol: str) -> np.ndarray:
    vid_pref = VOICES.get(rol, FALLBACK_VOICE)
    last_err = None
    for vid in (vid_pref, FALLBACK_VOICE):
        for model_id in ("eleven_multilingual_v2", "eleven_v3"):
            url = f"https://api.elevenlabs.io/v1/text-to-speech/{vid}?output_format=pcm_{SR}"
            vs = {"stability": 0.62, "similarity_boost": 0.82}
            if model_id == "eleven_multilingual_v2":
                vs["style"] = 0.18
                vs["use_speaker_boost"] = True
            payload = json.dumps({"text": text, "model_id": model_id, "voice_settings": vs}).encode("utf-8")
            req = urllib.request.Request(
                url,
                data=payload,
                headers={"xi-api-key": api_key, "Content-Type": "application/json", "Accept": "audio/pcm"},
                method="POST",
            )
            try:
                with urllib.request.urlopen(req, timeout=60) as resp:
                    raw = resp.read()
                return np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
            except Exception as ex:
                last_err = ex
                print(f"  [fallback] voice={vid} model={model_id} -> {ex}")
    raise RuntimeError(f"TTS falló: {last_err}")


def save_wav_mono(path: str, mono: np.ndarray) -> None:
    pcm16 = (mono * 32767.0).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm16.tobytes())


def main():
    api_key = load_api_key()
    if not api_key:
        print("ERROR: ELEVENLABS_API_KEY no encontrada.", file=sys.stderr)
        sys.exit(1)
    os.makedirs(OUT_DIR, exist_ok=True)
    for fname, rol, text in HUMAN_RADIO_CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        print(f"[GEN-SERIO] {fname} ({rol}) ...")
        raw = generate_tts(api_key, text, rol)
        proc = process_radio(raw, rol)
        save_wav_mono(out_path, proc)
        print(f"  [OK] {fname} ({os.path.getsize(out_path)/1024:.1f} KB, {len(proc)/SR:.2f}s)")


if __name__ == "__main__":
    main()

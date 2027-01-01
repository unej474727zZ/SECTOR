#!/usr/bin/env python3
"""
Generador de 8 voces serias y naturales en español latino/venezolano vía ElevenLabs TTS
para la Campaña de 5 Etapas: "APOCALIPSIS EN MARACAY" (assets/audio/mision_apocalipsis/).
Usa únicamente voces nativas en español (Miguel, Fernando, Carito) con tono sobrio y directo.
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
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "mision_apocalipsis")

# Voces 100% VENEZOLANAS nativas (cero acento mexicano ni extranjero!)
VOICE_MAP = {
    "coordinador": "eXNSF50H1ACbu1UJg6Y9",  # William_VZ - Venezolano grave, calmado y firme
    "mendoza":     "prJ5DgAPfuJ6M9IkSWfJ",  # Paez_VZ - Venezolano maduro, cálido y serio
    "auxilio":     "ZGiKJUFtvYNJyFmt3PV1",  # Kenia_VZ - Venezolana clara y natural
}
FALLBACK_VOICES = ["7GaITku6xInwXWCagLU1", "eXNSF50H1ACbu1UJg6Y9", "prJ5DgAPfuJ6M9IkSWfJ"]

CLIPS = [
    (
        "apo_prologo.wav",
        "coordinador",
        "Atención en La Coromoto. El eclipse solar total oscureció el sector y se registran fallas eléctricas en las líneas principales. Mantén la calma, el suelo comienza a presentar actividad sísmica intensa.",
    ),
    (
        "apo_etapa1_abismo.wav",
        "coordinador",
        "La calzada cedió y varios vehículos cayeron al fondo, incluido el autobús de la ruta. Activa el sonar para localizar a las cuatro personas atrapadas, baja por la rampa y rescátalas antes de las réplicas.",
    ),
    (
        "apo_auxilio_abismo.wav",
        "auxilio",
        "Por favor, estamos aquí abajo. Hay escombros bloqueando la salida y no podemos subir solos. Necesitamos ayuda.",
    ),
    (
        "apo_etapa2_gas_boveda.wav",
        "mendoza",
        "Soy el doctor Mendoza, gracias por sacarnos. La última réplica rompió tres tuberías de gas en el corredor y dejó expuesta la bóveda inclinada del fondo. Cierra las tres válvulas y recupera el contenedor térmico antes de subir.",
    ),
    (
        "apo_etapa3_escape.wav",
        "coordinador",
        "Alerta prioritaria. El radar detectó un impacto de meteorito sobre el sector en cuarenta segundos. Sube de inmediato por la rampa hacia la superficie y aléjate de la zona de fractura.",
    ),
    (
        "apo_etapa4_crater.wav",
        "coordinador",
        "Impacto confirmado. El núcleo del meteorito quedó expuesto en el fondo del cráter, pero un grupo armado tomó el perímetro. Neutraliza a los seis hostiles y desciende con el contenedor térmico para asegurar el núcleo.",
    ),
    (
        "apo_etapa5_evacuacion.wav",
        "coordinador",
        "Núcleo asegurado. La emergencia se extendió a toda la ciudad. Dirígete al punto de evacuación siguiendo las flechas por las avenidas principales.",
    ),
    (
        "apo_victoria.wav",
        "coordinador",
        "Evacuación completada. El núcleo está bajo resguardo y los sobrevivientes llegaron a zona segura. Buen trabajo. Si decides continuar, el sector permanece activo en modo supervivencia.",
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


def process_audio(mono: np.ndarray, rol: str) -> np.ndarray:
    n = len(mono)
    fft = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    if rol == "auxilio":
        hp = 1.0 / (1.0 + (180.0 / np.maximum(freqs, 1.0)) ** 4)
        lp = 1.0 / (1.0 + (freqs / 5200.0) ** 4)
        filtered = np.fft.irfft(fft * hp * lp, n=n)
        d1 = int(SR * 0.11)
        d2 = int(SR * 0.23)
        out = filtered.copy()
        if n > d1:
            out[d1:] += filtered[:-d1] * 0.24
        if n > d2:
            out[d2:] += filtered[:-d2] * 0.12
    else:
        # Ecualización limpia y natural de radio VHF (cálida, inteligible, sin distorsión ni pitido molesto)
        hp = 1.0 / (1.0 + (185.0 / np.maximum(freqs, 1.0)) ** 4)
        lp = 1.0 / (1.0 + (freqs / 4600.0) ** 4)
        filtered = np.fft.irfft(fft * hp * lp, n=n)
        filtered = np.tanh(filtered * 1.08) * 0.94
        ck_len = int(SR * 0.035)
        t = np.arange(ck_len, dtype=np.float64) / SR
        click = (np.random.default_rng(17).normal(0, 0.05, ck_len) + np.sin(2.0 * math.pi * 1180.0 * t) * 0.06) * np.exp(-t * 55.0)
        out = np.concatenate([click, np.zeros(int(SR * 0.025), dtype=np.float64), filtered])

    rms = float(np.sqrt(np.mean(out * out))) + 1e-9
    target_rms = 10.0 ** (-12.5 / 20.0)
    out *= min(target_rms / rms, 9.0)
    peak = float(np.max(np.abs(out)))
    if peak > 0.88:
        out = np.tanh(out / 0.88) * 0.88
    return np.clip(out, -0.98, 0.98)


def generate_tts(api_key: str, text: str, rol: str) -> np.ndarray:
    pref = VOICE_MAP.get(rol, FALLBACK_VOICES[0])
    voices = [pref] + [v for v in FALLBACK_VOICES if v != pref]
    last_err = None
    for vid in voices:
        for model_id in ("eleven_multilingual_v2", "eleven_v3"):
            url = f"https://api.elevenlabs.io/v1/text-to-speech/{vid}?output_format=pcm_{SR}"
            vs = {
                "stability": 0.54 if rol == "auxilio" else 0.64,
                "similarity_boost": 0.82,
            }
            if model_id == "eleven_multilingual_v2":
                vs["style"] = 0.28 if rol == "auxilio" else 0.16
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
    force = "--force" in sys.argv
    for fname, rol, text in CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and not force:
            print(f"[SKIP] {fname} ya existe")
            continue
        print(f"[GEN]  {fname} ({rol}) ...")
        raw = generate_tts(api_key, text, rol)
        proc = process_audio(raw, rol)
        save_wav_mono(out_path, proc)
        kb = os.path.getsize(out_path) / 1024.0
        print(f"  [OK] {fname} ({kb:.1f} KB, {len(proc) / SR:.2f}s)")


if __name__ == "__main__":
    main()

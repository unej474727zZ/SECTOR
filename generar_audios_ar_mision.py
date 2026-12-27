#!/usr/bin/env python3
"""
Generador de voces de radio táctica en español vía ElevenLabs TTS
para la Side Quest en Modo AR: "OPERACIÓN PERÍMETRO REAL".
Genera 5 archivos WAV mono 24kHz compactos con filtro de radio militar en assets/audio/ar_mision/.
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
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "ar_mision")

VOICE_CANDIDATES = [
    "IKne3meq5aSn9XLyUdCD",  # Charlie (tactical deep)
    "pNInz6obpgDQGcFmaJgB",  # Adam (deep authoritative)
    "EXAVITQu4vr4xnSDxMaL",  # Sarah
]

RADIO_CLIPS = [
    (
        "perimetro_fase1_brecha.wav",
        "Operación Perímetro Real iniciada. Brecha dimensional abierta frente a tu posición. Defiende la Baliza durante cuarenta y cinco segundos contra los drones y arañas mecánicas.",
    ),
    (
        "perimetro_fase2_kamikaze.wav",
        "Brecha cerrada, buen trabajo. Alerta en trescientos sesenta grados: enjambre de drones kamikaze y torretas láser rodeando tu posición. Vigila las flechas del radar.",
    ),
    (
        "perimetro_fase3_asalto.wav",
        "Fase tres, asalto aéreo confirmado. Mini helicópteros artillados y drones con escudo entrando en sala. Apoyo pesado desbloqueado: usa el ataque táctico y tu armamento pesado.",
    ),
    (
        "perimetro_fase4_nodriza.wav",
        "Contacto crítico: Dron Nodriza jefe en el perímetro. Su escudo es invulnerable mientras sus tres generadores orbitales estén activos. Destruye los generadores cian primero.",
    ),
    (
        "perimetro_victoria_extraccion.wav",
        "Jefe Nodriza abatido. Perímetro asegurado y extracción completada. Excelente operación táctica.",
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


def apply_tactical_radio_filter(mono: np.ndarray) -> np.ndarray:
    n = len(mono)
    fft = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    hp = 1.0 / (1.0 + (300.0 / np.maximum(freqs, 1.0)) ** 4)
    lp = 1.0 / (1.0 + (freqs / 3600.0) ** 4)
    presence = 1.0 + 0.35 * np.exp(-((freqs - 1900.0) / 700.0) ** 2)
    filtered = np.fft.irfft(fft * hp * lp * presence, n=n)
    filtered = np.tanh(filtered * 1.35) * 0.88

    # Breve "roger chirp" militar al inicio (0.14s)
    chirp_len = int(SR * 0.14)
    t = np.arange(chirp_len, dtype=np.float64) / SR
    env = np.minimum(1.0, t * 90.0) * np.minimum(1.0, (0.14 - t) * 70.0)
    chirp = np.sin(2.0 * math.pi * (1150.0 + t * 1800.0) * t) * 0.16 * env

    pad = int(SR * 0.06)
    out = np.concatenate([chirp, np.zeros(pad, dtype=np.float64), filtered])
    rms = float(np.sqrt(np.mean(out * out))) + 1e-9
    target_rms = 10.0 ** (-12.5 / 20.0)
    out *= min(target_rms / rms, 10.0)
    peak = float(np.max(np.abs(out)))
    if peak > 0.88:
        out = np.tanh(out / 0.88) * 0.88
    return np.clip(out, -0.98, 0.98)


def generate_tts(api_key: str, text: str) -> np.ndarray:
    last_err = None
    for voice_id in VOICE_CANDIDATES:
        for model_id in ("eleven_multilingual_v2", "eleven_v3"):
            url = f"https://api.elevenlabs.io/v1/text-to-speech/{voice_id}?output_format=pcm_{SR}"
            voice_settings = {"stability": 0.44, "similarity_boost": 0.82}
            if model_id == "eleven_multilingual_v2":
                voice_settings["style"] = 0.55
                voice_settings["use_speaker_boost"] = True
            payload = json.dumps({
                "text": text,
                "model_id": model_id,
                "voice_settings": voice_settings,
            }).encode("utf-8")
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
                print(f"  [fallback] voice={voice_id} model={model_id} -> {ex}")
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
    for fname, text in RADIO_CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and not force:
            print(f"[SKIP] {fname} ya existe")
            continue
        print(f"[GEN]  {fname} ...")
        raw_mono = generate_tts(api_key, text)
        processed = apply_tactical_radio_filter(raw_mono)
        save_wav_mono(out_path, processed)
        kb = os.path.getsize(out_path) / 1024.0
        print(f"  [OK] {fname} ({kb:.1f} KB, {len(processed) / SR:.2f}s)")


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""
Generador de 8 voces tácticas y de auxilio en español vía ElevenLabs TTS
para la Campaña de 5 Etapas: "APOCALIPSIS EN MARACAY" (assets/audio/mision_apocalipsis/).
Genera WAV mono 24kHz compactos con filtro de radio de emergencia / eco subterráneo.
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

VOICE_RADIO = [
    "pNInz6obpgDQGcFmaJgB",  # Adam (deep authoritative)
    "IKne3meq5aSn9XLyUdCD",  # Charlie (tactical deep)
]
VOICE_AUXILIO = [
    "EXAVITQu4vr4xnSDxMaL",  # Sarah (urgent distress)
    "IKne3meq5aSn9XLyUdCD",
]

CLIPS = [
    (
        "apo_prologo.wav",
        "radio",
        "Atención unidad en La Coromoto. El cielo se está oscureciendo por un eclipse solar total imprevisto. Se reportan rayos reventando transformadores y pánico masivo en las calles. Mantente alerta, los sismógrafos acaban de entrar en rojo.",
    ),
    (
        "apo_etapa1_abismo.wav",
        "radio",
        "Terremoto magnitud ocho punto seis confirmado. Se abrió una grieta de veintidós metros tragándose el autobús Sector Zero y varios vehículos. Pulsa el sonar para fijar cuatro señales vitales abajo, baja por la rampa colapsada y rescata a los sobrevivientes.",
    ),
    (
        "apo_auxilio_abismo.wav",
        "auxilio",
        "¡Auxilio! ¡Por favor, estamos atrapados aquí abajo en el fondo de la grieta! ¡Hay escombros encima de nosotros, ayúdennos!",
    ),
    (
        "apo_etapa2_gas_boveda.wav",
        "radio",
        "Soy el doctor Mendoza, gracias por sacarnos. Una réplica acaba de romper tres tuberías principales de gas aquí abajo y expuso la bóveda inclinada. Cierra las tres válvulas en llamas y recupera el contenedor térmico clasificado dentro de la bóveda.",
    ),
    (
        "apo_etapa3_escape.wav",
        "radio",
        "¡Alerta roja máxima! ¡Meteorito gigante detectado en trayectoria de colisión, impacto en cuarenta segundos! ¡Sube del abismo ahora mismo por la rampa o con el gancho táctico, toma la moto arriba y aléjate hacia la zona de observación!",
    ),
    (
        "apo_etapa4_crater.wav",
        "radio",
        "Impacto confirmado, cráter gigante abierto. El núcleo del meteorito brilla en el fondo, pero comandos saqueadores acaban de rodear el perímetro para robarlo. Elimina a los hostiles y baja protegido con tu contenedor térmico para extraer el núcleo.",
    ),
    (
        "apo_etapa5_evacuacion.wav",
        "radio",
        "¡Núcleo asegurado! Apocalipsis total en todo Maracay: tornado, incendios y réplicas sin tregua. Lleva el núcleo y a los rescatados hasta la baliza verde del punto de extracción ahora mismo.",
    ),
    (
        "apo_victoria.wav",
        "radio",
        "Extracción completada con éxito. El núcleo está a salvo y los sobrevivientes fueron evacuados. Excelente trabajo, héroe de Maracay. Puedes continuar en modo Supervivencia Apocalipsis cuando quieras.",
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


def process_audio(mono: np.ndarray, estilo: str) -> np.ndarray:
    n = len(mono)
    fft = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    if estilo == "auxilio":
        hp = 1.0 / (1.0 + (220.0 / np.maximum(freqs, 1.0)) ** 4)
        lp = 1.0 / (1.0 + (freqs / 4800.0) ** 4)
        filtered = np.fft.irfft(fft * hp * lp, n=n)
        # Eco de caverna subterránea
        d1 = int(SR * 0.11)
        d2 = int(SR * 0.24)
        out = filtered.copy()
        if n > d1:
            out[d1:] += filtered[:-d1] * 0.28
        if n > d2:
            out[d2:] += filtered[:-d2] * 0.14
    else:
        hp = 1.0 / (1.0 + (290.0 / np.maximum(freqs, 1.0)) ** 4)
        lp = 1.0 / (1.0 + (freqs / 3700.0) ** 4)
        presence = 1.0 + 0.35 * np.exp(-((freqs - 1850.0) / 700.0) ** 2)
        filtered = np.fft.irfft(fft * hp * lp * presence, n=n)
        filtered = np.tanh(filtered * 1.35) * 0.88
        chirp_len = int(SR * 0.14)
        t = np.arange(chirp_len, dtype=np.float64) / SR
        env = np.minimum(1.0, t * 90.0) * np.minimum(1.0, (0.14 - t) * 70.0)
        chirp = np.sin(2.0 * math.pi * (920.0 + t * 1400.0) * t) * 0.16 * env
        pad = int(SR * 0.06)
        out = np.concatenate([chirp, np.zeros(pad, dtype=np.float64), filtered])

    rms = float(np.sqrt(np.mean(out * out))) + 1e-9
    target_rms = 10.0 ** (-12.0 / 20.0)
    out *= min(target_rms / rms, 10.0)
    peak = float(np.max(np.abs(out)))
    if peak > 0.88:
        out = np.tanh(out / 0.88) * 0.88
    return np.clip(out, -0.98, 0.98)


def generate_tts(api_key: str, text: str, estilo: str) -> np.ndarray:
    voices = VOICE_AUXILIO if estilo == "auxilio" else VOICE_RADIO
    last_err = None
    for vid in voices:
        for model_id in ("eleven_multilingual_v2", "eleven_v3"):
            url = f"https://api.elevenlabs.io/v1/text-to-speech/{vid}?output_format=pcm_{SR}"
            vs = {"stability": 0.38 if estilo == "auxilio" else 0.44, "similarity_boost": 0.82}
            if model_id == "eleven_multilingual_v2":
                vs["style"] = 0.68 if estilo == "auxilio" else 0.55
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
    for fname, estilo, text in CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and not force:
            print(f"[SKIP] {fname} ya existe")
            continue
        print(f"[GEN]  {fname} ...")
        raw = generate_tts(api_key, text, estilo)
        proc = process_audio(raw, estilo)
        save_wav_mono(out_path, proc)
        kb = os.path.getsize(out_path) / 1024.0
        print(f"  [OK] {fname} ({kb:.1f} KB, {len(proc) / SR:.2f}s)")


if __name__ == "__main__":
    main()

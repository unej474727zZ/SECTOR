#!/usr/bin/env python3
"""
Generador de impactos y explosiones realistas dedicados al Modo AR vía ElevenLabs Sound Generation API
en D:\\sector\\sector-5\\assets\\audio\\ar_impacts\\.
"""

import json
import math
import os
import sys
import urllib.request
import wave
import numpy as np

SR = 44100
PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "ar_impacts")

# (archivo, duracion_s, rms_objetivo_dbfs, techo_pico_dbfs, prompt_elevenlabs)
CLIPS = [
    (
        "ar_impact_dshk_he.wav",
        1.6,
        -11.0,
        -0.8,
        "Massive heavy 12.7mm autocannon high-explosive shell impact explosion hitting concrete wall, huge punchy low-end boom, sharp shrapnel crack and shattering concrete debris, immediate start, no silence",
    ),
    (
        "ar_impact_sniper50.wav",
        1.3,
        -11.5,
        -0.8,
        "Thunderous .50 caliber anti-materiel sniper bullet impact slamming through reinforced wall and steel, violent crack, deep shockwave thud and flying sparks debris, immediate start, no silence",
    ),
    (
        "ar_impact_rifle_heavy.wav",
        0.85,
        -12.5,
        -1.0,
        "Crisp punchy military assault rifle bullet impact smashing hard into solid brick and plaster wall indoors, sharp concrete chip burst and brief metallic ricochet ping, immediate start, no silence",
    ),
    (
        "ar_impact_pistol_smg.wav",
        0.75,
        -12.5,
        -1.0,
        "Heavy close-range .50 Desert Eagle and Magnum bullet impact striking concrete and metal surface, sharp kinetic smack, splintering debris and gritty thud, immediate start, no silence",
    ),
    (
        "ar_impact_explosion_blast.wav",
        2.3,
        -10.0,
        -0.6,
        "Huge cinematic C4 plastic explosive and RPG warhead detonation blast, massive chest-rattling sub-bass boom, roaring fireball shockwave and crashing concrete rubble debris, immediate start, no silence",
    ),
    (
        "ar_impact_chainsaw_rip.wav",
        1.1,
        -12.0,
        -1.0,
        "Aggressive heavy chainsaw teeth biting and ripping violently through hard wood and sheet metal with loud snarling grind and sharp metallic sparks, immediate start, no silence",
    ),
    (
        "ar_impact_melee_slash.wav",
        0.65,
        -12.5,
        -1.0,
        "Hard visceral tactical steel crowbar and combat blade impact smash with metallic clang and crunchy impact thud, immediate start, no silence",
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


def soft_limit(sig: np.ndarray, ceiling: float) -> np.ndarray:
    peak = float(np.max(np.abs(sig)))
    if peak <= ceiling:
        return sig
    return np.tanh(sig / ceiling) * ceiling


def master_and_save_wav(path: str, stereo: np.ndarray, target_rms_db: float, ceiling_db: float) -> None:
    sig = stereo.astype(np.float64)
    sig -= np.mean(sig, axis=0, keepdims=True)

    # Recortar silencio muerto inicial/final conservando ataque instantáneo y cola natural
    env = np.max(np.abs(sig), axis=1)
    peak_raw = float(np.max(env)) if len(env) > 0 else 0.0
    if peak_raw > 1e-6:
        idx_on = np.where(env > peak_raw * 0.015)[0]
        if len(idx_on) > 0:
            i0 = max(0, int(idx_on[0]) - int(SR * 0.005))
            i1 = min(len(sig), int(idx_on[-1]) + int(SR * 0.06))
            if i1 - i0 > int(SR * 0.12):
                sig = sig[i0:i1]

    # Micro fade-in/out limpio (evita clics)
    fi = min(int(SR * 0.003), len(sig) // 8)
    fo = min(int(SR * 0.035), len(sig) // 4)
    if fi > 1:
        sig[:fi] *= np.linspace(0.0, 1.0, fi)[:, None]
    if fo > 1:
        sig[-fo:] *= np.linspace(1.0, 0.0, fo)[:, None]

    target_rms = 10.0 ** (target_rms_db / 20.0)
    ceiling = 10.0 ** (ceiling_db / 20.0)
    mono = np.mean(sig, axis=1)
    cur_rms = float(np.sqrt(np.mean(mono ** 2)))
    if cur_rms > 1e-7:
        sig *= min(target_rms / cur_rms, 24.0)
    sig = soft_limit(sig, ceiling)

    pcm_i16 = np.round(np.clip(sig, -1.0, 1.0) * 32767.0).astype(np.int16)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm_i16.tobytes())

    dur = len(pcm_i16) / SR
    out_f = pcm_i16.astype(np.float64) / 32768.0
    rms_db = 20.0 * math.log10(max(float(np.sqrt(np.mean(out_f ** 2))), 1e-9))
    pk_db = 20.0 * math.log10(max(float(np.max(np.abs(out_f))), 1e-9))
    print(f"  [OK] {os.path.basename(path):30s} | {dur:4.2f}s | RMS {rms_db:5.1f} dBFS | PK {pk_db:4.1f} | {os.path.getsize(path)/1024:.0f} KB", flush=True)


def generate_one(api_key: str, fname: str, duration_s: float, rms_db: float, ceil_db: float, prompt: str) -> bool:
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_44100"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": 0.62,
    }).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=payload,
        headers={"xi-api-key": api_key, "Content-Type": "application/json"},
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=60) as resp:
            raw_pcm = resp.read()
        samples = np.frombuffer(raw_pcm, dtype=np.int16).astype(np.float64) / 32768.0
        if len(samples) < SR // 8:
            print(f"  [ERR] {fname}: respuesta vacía", flush=True)
            return False
        expected_mono = int(round(duration_s * SR))
        if len(samples) >= int(expected_mono * 1.45) and (len(samples) % 2 == 0):
            stereo = samples.reshape(-1, 2)
        else:
            stereo = np.column_stack((samples, samples))
        master_and_save_wav(os.path.join(OUT_DIR, fname), stereo, rms_db, ceil_db)
        return True
    except Exception as exc:
        print(f"  [ERR] {fname}: {exc}", flush=True)
        return False


def main():
    api_key = load_api_key()
    if not api_key:
        print("Falta ELEVENLABS_API_KEY en .env o entorno", file=sys.stderr)
        sys.exit(1)

    print(f"=== GENERANDO {len(CLIPS)} SFX DE IMPACTO/EXPLOSIÓN AR VÍA ELEVENLABS ===", flush=True)
    ok = 0
    for fname, dur, rms_db, ceil_db, prompt in CLIPS:
        if generate_one(api_key, fname, dur, rms_db, ceil_db, prompt):
            ok += 1
    print(f"=== COMPLETADOS {ok}/{len(CLIPS)} SFX AR ===", flush=True)
    if ok != len(CLIPS):
        sys.exit(1)


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""
Generador de SFX realistas de Parkour (saltos, flips, volteretas en concreto,
aterrizajes, trepado de bordes y empuje de obstáculos) vía ElevenLabs Sound Generation API
en D:\\sector\\sector-5\\assets\\audio\\.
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
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio")

# (archivo, duracion_s, rms_objetivo_dbfs, techo_pico_dbfs, prompt_elevenlabs)
CLIPS = [
    (
        "parkour_salto_despegue.wav",
        0.55,
        -13.5,
        -1.2,
        "Crisp realistic athletic rubber sneaker push-off jump takeoff from rooftop concrete with quick jacket cloth rustle and upward air burst, immediate start, no silence",
    ),
    (
        "parkour_flip_whoosh.wav",
        0.85,
        -12.5,
        -1.0,
        "Fast acrobatic parkour front flip spinning through midair, dynamic clothing fabric whip and clean athletic air whoosh rotation, realistic foley, immediate start, no silence",
    ),
    (
        "parkour_roll_concreto.wav",
        1.10,
        -12.5,
        -1.0,
        "Realistic parkour tactical shoulder roll across rough concrete rooftop, soft controlled palm slap, clothing tumbling friction on grit and quick sneaker plant to stand up, immediate start, no silence",
    ),
    (
        "parkour_aterrizaje_suave.wav",
        0.55,
        -13.0,
        -1.2,
        "Clean cushioned athletic parkour landing with two rubber sneakers absorbing impact softly on concrete roof surface, slight grit scuff, realistic foley, immediate start, no silence",
    ),
    (
        "parkour_aterrizaje_fuerte.wav",
        0.80,
        -11.0,
        -0.8,
        "Heavy parkour drop landing from high ledge onto rough urban concrete, strong rubber boot impact thud with dusty gravel skid and cloth snap, realistic foley, immediate start, no silence",
    ),
    (
        "parkour_trepar_borde.wav",
        0.70,
        -13.0,
        -1.0,
        "Parkour athlete slapping both hands onto concrete ledge edge, quick clothing scrape and athletic vault pull-up climb onto rooftop, realistic foley, immediate start, no silence",
    ),
    (
        "parkour_empuje_golpe.wav",
        0.55,
        -12.5,
        -1.0,
        "Short dry dull solid thump of two open palms shoving firmly against another person's jacket chest and shoulder, muffled realistic body shove impact thud, crisp close foley, immediate start, no silence",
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

    env = np.max(np.abs(sig), axis=1)
    peak_raw = float(np.max(env)) if len(env) > 0 else 0.0
    if peak_raw > 1e-6:
        idx_on = np.where(env > peak_raw * 0.015)[0]
        if len(idx_on) > 0:
            i0 = max(0, int(idx_on[0]) - int(SR * 0.005))
            i1 = min(len(sig), int(idx_on[-1]) + int(SR * 0.05))
            if i1 - i0 > int(SR * 0.12):
                sig = sig[i0:i1]

    fi = min(int(SR * 0.004), len(sig) // 8)
    fo = min(int(SR * 0.030), len(sig) // 4)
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
        "prompt_influence": 0.65,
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

    print(f"=== GENERANDO {len(CLIPS)} SFX DE PARKOUR VÍA ELEVENLABS ===", flush=True)
    ok = 0
    for fname, dur, rms_db, ceil_db, prompt in CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and os.path.getsize(out_path) > 4096:
            print(f"  [SKIP] {fname} ya existe ({os.path.getsize(out_path)/1024:.0f} KB)", flush=True)
            ok += 1
            continue
        if generate_one(api_key, fname, dur, rms_db, ceil_db, prompt):
            ok += 1
    print(f"=== COMPLETADOS {ok}/{len(CLIPS)} SFX PARKOUR ===", flush=True)
    if ok != len(CLIPS):
        sys.exit(1)


if __name__ == "__main__":
    main()

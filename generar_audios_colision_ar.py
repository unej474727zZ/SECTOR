#!/usr/bin/env python3
"""
Generador de SFX reales vía ElevenLabs Sound Generation API para el modo AR "COLISIÓN":
- Gritos de horror y pánico de multitud desesperada (varias voces + desgarro visceral + aplastamiento).
- Sonidos divertidos y dinámicos al sumar puntos (pequeño / mediano / grande jackpot) y al restar puntos / perder potencia,
  más sonido de evolución de arma al encadenar racha.
Guarda WAV mono 24kHz normalizados en D:\sector\sector-5\assets\audio\colision_ar\.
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
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "colision_ar")

# (archivo, duracion_s, rms_objetivo_dbfs, techo_pico_dbfs, prompt_elevenlabs)
CLIPS = [
    (
        "colision_grito_multitud_1.wav",
        2.8,
        -11.5,
        -0.8,
        "Terrified panicked crowd of men and women screaming loudly in sheer horror and desperation while running frantically in a chaotic stampede, raw cinematic vocal panic, immediate start, no silence",
    ),
    (
        "colision_grito_multitud_2.wav",
        2.6,
        -11.5,
        -0.8,
        "Desperate chaotic street mob shrieking and howling in absolute terror seeing gruesome carnage, overlapping frantic human horror screams and frantic running footsteps, immediate start, no silence",
    ),
    (
        "colision_grito_terror_mujer.wav",
        1.5,
        -11.0,
        -0.8,
        "Piercing blood-curdling female horror movie scream of raw terror and panic upon witnessing torn flesh, dramatic realistic vocal shriek, immediate start, no silence",
    ),
    (
        "colision_grito_terror_hombre.wav",
        1.5,
        -11.0,
        -0.8,
        "Hoarse guttural male horror scream of intense agony and frantic desperation in a chaotic battle, realistic raw voice yell, immediate start, no silence",
    ),
    (
        "colision_desgarro_carne.wav",
        1.0,
        -11.5,
        -0.8,
        "Gruesome visceral wet gore splatter and meaty chainsaw ripping violently through flesh with heavy liquid blood burst and bone crunch, horror movie foley, immediate start, no silence",
    ),
    (
        "colision_aplastamiento.wav",
        1.7,
        -11.5,
        -0.8,
        "Suffocating overwhelming mob stampede closing in with thunderous panicked footsteps, frantic overlapping horror screams and strained gasping pressure, immediate start, no silence",
    ),
    (
        "colision_pts_pequeno.wav",
        0.55,
        -12.0,
        -1.0,
        "Fun bouncy crisp arcade game point gain pop ding, cheerful bright sparkling chime blip for small score reward, crisp playful game UI sound, immediate start, no silence",
    ),
    (
        "colision_pts_mediano.wav",
        0.75,
        -11.5,
        -1.0,
        "Exciting upbeat playful arcade combo score chime with bright rising triple bell arpeggio and snappy sparkle pop for medium points bonus, fun video game reward SFX, immediate start, no silence",
    ),
    (
        "colision_pts_grande.wav",
        1.05,
        -10.5,
        -0.8,
        "Euphoric fun arcade jackpot super score celebration fanfare burst, bright triumphant energetic bells, rising synth sweep and cheerful coin shower sparkle for massive points combo, immediate start, no silence",
    ),
    (
        "colision_pts_resta.wav",
        0.80,
        -11.5,
        -1.0,
        "Funny comical descending arcade penalty sound with quirky wobbly slide whistle downward trombone fail buzz and power-down deflate for losing points, playful game UI negative feedback, immediate start, no silence",
    ),
    (
        "colision_arma_upgrade.wav",
        1.05,
        -11.0,
        -0.8,
        "High-energy video game weapon level up evolution power surge, crisp heavy metallic rifle bolt rack combined with bright rising electric overdrive fanfare chime, immediate start, no silence",
    ),
    (
        "colision_explosion_gas_1.wav",
        2.10,
        -9.5,
        -0.5,
        "Massive pressurized gasoline fuel barrel explosion detonation with punchy metallic rupture crack, huge deep cinematic fireball sub-bass boom, roaring flames and crackling flying pyrotechnic sparks debris, immediate start, no silence",
    ),
    (
        "colision_explosion_cadena.wav",
        2.40,
        -9.0,
        -0.5,
        "Colossal cascading pyrotechnic chain reaction gas tank explosion, thunderous concussive twin fuel fireball blast, soaring whistling fire sparks, intense crackling inferno roar and shockwave rumble, action movie pyrotechnics, immediate start, no silence",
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


def master_and_save_mono(path: str, mono: np.ndarray, target_rms_db: float, ceiling_db: float) -> None:
    sig = mono.astype(np.float64)
    sig -= float(np.mean(sig))

    env = np.abs(sig)
    peak_raw = float(np.max(env)) if len(env) > 0 else 0.0
    if peak_raw > 1e-6:
        idx_on = np.where(env > peak_raw * 0.015)[0]
        if len(idx_on) > 0:
            i0 = max(0, int(idx_on[0]) - int(SR * 0.005))
            i1 = min(len(sig), int(idx_on[-1]) + int(SR * 0.04))
            if i1 - i0 > int(SR * 0.12):
                sig = sig[i0:i1]

    fi = min(int(SR * 0.004), len(sig) // 8)
    fo = min(int(SR * 0.025), len(sig) // 4)
    if fi > 1:
        sig[:fi] *= np.linspace(0.0, 1.0, fi)
    if fo > 1:
        sig[-fo:] *= np.linspace(1.0, 0.0, fo)

    target_rms = 10.0 ** (target_rms_db / 20.0)
    ceiling = 10.0 ** (ceiling_db / 20.0)
    cur_rms = float(np.sqrt(np.mean(sig ** 2)))
    if cur_rms > 1e-7:
        sig *= min(target_rms / cur_rms, 22.0)
    sig = soft_limit(sig, ceiling)

    pcm_i16 = np.round(np.clip(sig, -1.0, 1.0) * 32767.0).astype(np.int16)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm_i16.tobytes())

    dur = len(pcm_i16) / SR
    out_f = pcm_i16.astype(np.float64) / 32768.0
    rms_db = 20.0 * math.log10(max(float(np.sqrt(np.mean(out_f ** 2))), 1e-9))
    pk_db = 20.0 * math.log10(max(float(np.max(np.abs(out_f))), 1e-9))
    print(f"  [OK] {os.path.basename(path):32s} | {dur:4.2f}s | RMS {rms_db:5.1f} dBFS | PK {pk_db:4.1f} | {os.path.getsize(path)/1024:.0f} KB", flush=True)


def generate_one(api_key: str, fname: str, duration_s: float, rms_db: float, ceil_db: float, prompt: str) -> bool:
    url = f"https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_{SR}"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": 0.68,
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
            mono = np.mean(samples.reshape(-1, 2), axis=1)
        else:
            mono = samples
        master_and_save_mono(os.path.join(OUT_DIR, fname), mono, rms_db, ceil_db)
        return True
    except Exception as ex:
        print(f"  [ERR] {fname}: {ex}", flush=True)
        return False


def main():
    api_key = load_api_key()
    if not api_key:
        print("ERROR: ELEVENLABS_API_KEY no encontrada.", file=sys.stderr)
        sys.exit(1)

    os.makedirs(OUT_DIR, exist_ok=True)
    force = "--force" in sys.argv
    ok_count = 0
    for fname, dur_s, rms_db, ceil_db, prompt in CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and not force:
            print(f"  [SKIP] {fname} ya existe", flush=True)
            ok_count += 1
            continue
        print(f"[GEN]  {fname} ({dur_s:.2f}s)...", flush=True)
        if generate_one(api_key, fname, dur_s, rms_db, ceil_db, prompt):
            ok_count += 1
    print(f"\nCompletados: {ok_count}/{len(CLIPS)} audios ElevenLabs en {OUT_DIR}", flush=True)
    if ok_count < len(CLIPS):
        sys.exit(1)


if __name__ == "__main__":
    main()

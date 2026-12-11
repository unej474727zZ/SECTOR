#!/usr/bin/env python3
"""
Generador y masterizador de sonidos urbanos, vehiculares y climáticos reales vía ElevenLabs Sound Generation API
para Maracay Destructible (D:\\sector\\sector-5\\assets\\audio).

Características de masterización:
- Detecta automáticamente salida PCM estéreo intercalado de ElevenLabs (pcm_44100).
- Loops continuos: recorta rampas silenciosas en extremos, crossfade de potencia constante (0.45s),
  nivelación por RMS objetivo y limitador suave tanh (evita que un pico aislado aplaste todo el audio).
- One-shots: recorta silencio muerto al inicio y al final conservando ataque/cola natural + RMS objetivo.
"""

import argparse
import json
import math
import os
import sys
import urllib.request
import wave
import numpy as np

SR = 44100
PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
AUDIO_DIR = os.path.join(PROJECT_DIR, "assets", "audio")

# (archivo, duracion_s, es_loop, rms_objetivo_dbfs, techo_pico_dbfs, prompt_elevenlabs)
CLIPS = [
    (
        "car_engine_loop.wav",
        6.0,
        True,
        -14.0,
        -1.8,
        "Steady realistic gasoline car engine running and driving smoothly on an asphalt city street, warm low-mid engine hum and subtle tire roll, clean seamless loop, no horn, no music",
    ),
    (
        "bus_engine_loop.wav",
        6.0,
        True,
        -14.5,
        -1.8,
        "Steady realistic heavy city bus diesel engine idling and driving on a street, deep diesel rumble and transmission hum, clean seamless loop, no horn, no voices",
    ),
    (
        "car_passby_street.wav",
        6.0,
        True,
        -15.0,
        -2.0,
        "Steady realistic exterior sound of an everyday sedan car rolling smoothly along an asphalt city street heard from the sidewalk, tire friction on pavement and soft exterior engine purr, constant level seamless loop, no horn, no voices",
    ),
    (
        "car_door_open.wav",
        1.4,
        False,
        -13.5,
        -1.0,
        "Crisp realistic close-up sound of a car door handle clicking, door swinging open quickly and shutting firmly with a heavy solid automotive latch thud outdoors, immediate start, no silence",
    ),
    (
        "car_engine_start.wav",
        1.8,
        False,
        -14.0,
        -1.2,
        "Realistic everyday gasoline car ignition starter cranking briefly and engine catching smoothly into warm idle outdoors, immediate start, clean recording",
    ),
    (
        "car_horn.wav",
        1.1,
        False,
        -13.0,
        -1.0,
        "Realistic everyday city car horn short double beep honk outdoors on a street, clear automotive dual-tone klaxon, immediate start",
    ),
    (
        "tire_screech.wav",
        1.5,
        False,
        -14.0,
        -1.2,
        "Realistic car tires screeching and skidding sharply on dry asphalt road during hard braking, crisp rubber squeal outdoors, immediate start",
    ),
    (
        "npc_body_thud.wav",
        1.1,
        False,
        -13.5,
        -1.0,
        "Realistic heavy thud and clothing scuff of a person pushed out of a car falling onto asphalt street, subtle grunt impact, immediate start",
    ),
    (
        "car_crash_heavy.wav",
        2.0,
        False,
        -13.0,
        -0.8,
        "Realistic car crash collision, crunching metal bodywork, bumper smash and shattering windshield glass outdoors, punchy cinematic sound effect, immediate start",
    ),
    (
        "city_traffic_ambient.wav",
        18.0,
        True,
        -19.5,
        -3.5,
        "Sunny daytime Latin American neighborhood plaza and residential street ambience outdoors, cheerful birds singing in trees, soft distant everyday neighborhood voices and footsteps far away, occasional gentle distant car passing smoothly blocks away, warm natural daytime city life recording",
    ),
    (
        "dawn_birds_maracay.wav",
        8.0,
        True,
        -17.0,
        -2.5,
        "Realistic tropical morning birds singing and chirping naturally at dawn in a quiet Venezuelan neighborhood with trees, lively peaceful early sunrise birdsong ambience, steady level seamless loop",
    ),
    (
        "rain_light_loop.wav",
        7.0,
        True,
        -17.0,
        -2.5,
        "Steady realistic light rain drizzle falling softly and continuously on city asphalt and rooftops, gentle even pitter patter, constant volume seamless loop, no thunder",
    ),
    (
        "rain_heavy_loop.wav",
        7.0,
        True,
        -15.5,
        -2.0,
        "Steady realistic heavy tropical rain downpour pouring hard on asphalt streets and metal roofs, dense continuous rainstorm ambience, constant volume seamless loop",
    ),
    (
        "thunder_storm.wav",
        4.5,
        False,
        -13.5,
        -0.8,
        "Realistic tropical thunderstorm lightning crack followed by deep rolling thunderclap echoing across a city sky, powerful natural thunder, immediate start",
    ),
]

CLIP_MAP = {c[0]: c for c in CLIPS}


def soft_limit(sig: np.ndarray, ceiling: float) -> np.ndarray:
    """Limitador suave transparente: lineal hasta 72% del techo y compresión tanh suave hasta el techo."""
    knee = ceiling * 0.72
    mag = np.abs(sig)
    over = np.maximum(0.0, mag - knee)
    span = max(ceiling - knee, 1e-6)
    limited_mag = np.where(mag <= knee, mag, knee + span * np.tanh(over / span))
    return np.sign(sig) * limited_mag


def trim_oneshot(stereo: np.ndarray, sr: int = SR) -> np.ndarray:
    """Recorta silencio muerto inicial y final manteniendo ataque y cola natural."""
    mono = np.mean(stereo, axis=1)
    win = max(1, int(sr * 0.010))
    n_win = len(mono) // win
    if n_win < 6:
        return stereo
    env = np.sqrt(np.mean(mono[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    max_env = float(np.max(env))
    if max_env < 1e-6:
        return stereo

    thresh_start = max(max_env * 0.05, 1e-4)
    thresh_end = max(max_env * 0.015, 5e-5)
    active_start = np.where(env >= thresh_start)[0]
    active_end = np.where(env >= thresh_end)[0]
    if len(active_start) == 0 or len(active_end) == 0:
        return stereo

    i0 = max(0, int(active_start[0]) * win - int(sr * 0.015))
    i1 = min(len(stereo), (int(active_end[-1]) + 1) * win + int(sr * 0.140))
    if i1 - i0 < int(sr * 0.18):
        return stereo
    return stereo[i0:i1].copy()


def trim_loop_ramps(stereo: np.ndarray, sr: int = SR) -> np.ndarray:
    """Recorta fade-in/fade-out silenciosos que ElevenLabs a veces añade al inicio/final de loops."""
    n = len(stereo)
    if n < int(sr * 3.2):
        return stereo
    mono = np.mean(stereo, axis=1)
    win = int(sr * 0.10)
    n_win = n // win
    if n_win < 12:
        return stereo
    env = np.sqrt(np.mean(mono[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    med = float(np.median(env[n_win // 5 : (4 * n_win) // 5]))
    if med < 1e-6:
        return stereo

    i0 = 0
    max_trim = n_win // 6
    while i0 < max_trim and env[i0] < med * 0.58:
        i0 += 1
    i1 = n_win
    while i1 > n_win - max_trim and env[i1 - 1] < med * 0.58:
        i1 -= 1

    start_s = i0 * win
    end_s = i1 * win
    if end_s - start_s >= int(sr * 2.5):
        return stereo[start_s:end_s].copy()
    return stereo


def make_seamless_loop(stereo: np.ndarray, xfade_s: float = 0.45, sr: int = SR) -> np.ndarray:
    """Aplica crossfade de potencia constante para que el loop sea imperceptible."""
    n = len(stereo)
    xf = min(int(sr * xfade_s), n // 4)
    if xf < 128:
        return stereo
    body = stereo[: n - xf].copy()
    tail = stereo[n - xf :]
    t = np.linspace(0.0, 1.0, xf, endpoint=False)[:, None]
    fade_in = np.sin(t * math.pi * 0.5)
    fade_out = np.cos(t * math.pi * 0.5)
    body[:xf] = body[:xf] * fade_in + tail * fade_out
    return body


def master_and_save_wav(path: str, stereo: np.ndarray, is_loop: bool, target_rms_dbfs: float, ceiling_dbfs: float, sr: int = SR):
    sig = np.array(stereo, dtype=np.float64, copy=True)
    sig -= np.mean(sig, axis=0, keepdims=True)

    if is_loop:
        sig = trim_loop_ramps(sig, sr)
        sig = make_seamless_loop(sig, xfade_s=0.45, sr=sr)
    else:
        sig = trim_oneshot(sig, sr)
        fade_in_n = min(int(sr * 0.004), len(sig) // 8)
        if fade_in_n > 1:
            sig[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n)[:, None]
        fade_out_n = min(int(sr * 0.045), len(sig) // 4)
        if fade_out_n > 1:
            fade = 0.5 * (1.0 + np.cos(np.linspace(0.0, math.pi, fade_out_n)))
            sig[-fade_out_n:] *= fade[:, None]

    # Medir RMS activo (en one-shots usar bloques activos; en loops todo el cuerpo)
    mono = np.mean(sig, axis=1)
    if is_loop:
        cur_rms = float(np.sqrt(np.mean(mono ** 2)))
    else:
        win = max(1, int(sr * 0.020))
        nw = len(mono) // win
        if nw >= 4:
            brms = np.sqrt(np.mean(mono[: nw * win].reshape(nw, win) ** 2, axis=1))
            active = brms[brms >= float(np.max(brms)) * 0.12]
            cur_rms = float(np.sqrt(np.mean(active ** 2))) if len(active) > 0 else float(np.sqrt(np.mean(mono ** 2)))
        else:
            cur_rms = float(np.sqrt(np.mean(mono ** 2)))

    target_rms = 10.0 ** (target_rms_dbfs / 20.0)
    ceiling = 10.0 ** (ceiling_dbfs / 20.0)
    if cur_rms > 1e-7:
        gain = min(target_rms / cur_rms, 32.0)  # máximo +30 dB para no levantar piso de ruido
        sig *= gain

    # Limitador suave para evitar saturación dura manteniendo dinámica natural
    sig = soft_limit(sig, ceiling)

    # Segundo ajuste fino de RMS si el limitador redujo ligeramente el nivel medio de un loop
    if is_loop:
        post_rms = float(np.sqrt(np.mean(np.mean(sig, axis=1) ** 2)))
        if post_rms > 1e-7 and post_rms < target_rms * 0.85:
            sig = soft_limit(sig * min(target_rms / post_rms, 1.8), ceiling)

    pcm_i16 = np.round(np.clip(sig, -1.0, 1.0) * 32767.0).astype(np.int16)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm_i16.tobytes())

    dur = len(pcm_i16) / sr
    out_f = pcm_i16.astype(np.float64) / 32768.0
    rms_db = 20.0 * math.log10(max(float(np.sqrt(np.mean(out_f ** 2))), 1e-9))
    pk_db = 20.0 * math.log10(max(float(np.max(np.abs(out_f))), 1e-9))
    print(f"  [OK] {os.path.basename(path):26s} | {dur:4.2f}s | RMS {rms_db:6.1f} dBFS | PK {pk_db:5.1f} | {os.path.getsize(path)/1024:.0f} KB", flush=True)


def remaster_existing_wav(fname: str) -> bool:
    if fname not in CLIP_MAP:
        return False
    _, _, is_loop, rms_db, ceil_db, _ = CLIP_MAP[fname]
    path = os.path.join(AUDIO_DIR, fname)
    if not os.path.exists(path):
        print(f"  [WARN] No existe {fname} para remasterizar", flush=True)
        return False
    with wave.open(path, "rb") as wf:
        ch = wf.getnchannels()
        sr = wf.getframerate()
        nf = wf.getnframes()
        raw = wf.readframes(nf)
    arr = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    stereo = arr.reshape(-1, 2) if ch == 2 else np.column_stack((arr, arr))
    master_and_save_wav(path, stereo, is_loop, rms_db, ceil_db, sr=sr)
    return True


def generate_one(api_key: str, fname: str, duration_s: float, is_loop: bool, rms_db: float, ceil_db: float, prompt: str) -> bool:
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_44100"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": 0.55,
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
        if len(samples) < SR // 4:
            print(f"  [ERR] {fname}: respuesta vacía", flush=True)
            return False
        expected_mono = int(round(duration_s * SR))
        if len(samples) >= int(expected_mono * 1.45) and (len(samples) % 2 == 0):
            stereo = samples.reshape(-1, 2)
        else:
            stereo = np.column_stack((samples, samples))
        master_and_save_wav(os.path.join(AUDIO_DIR, fname), stereo, is_loop, rms_db, ceil_db, sr=SR)
        return True
    except Exception as exc:
        print(f"  [ERR] {fname}: {exc}", flush=True)
        return False


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", nargs="*", help="Generar vía ElevenLabs solo los archivos listados")
    parser.add_argument("--remaster", nargs="*", help="Remasterizar en disco los WAV ya generados")
    args = parser.parse_args()

    if args.remaster:
        print("=== REMASTERIZANDO WAVS EXISTENTES DE ELEVENLABS ===", flush=True)
        for fn in args.remaster:
            remaster_existing_wav(fn)

    targets = CLIPS if not args.only else [c for c in CLIPS if c[0] in set(args.only)]
    if args.remaster and not args.only:
        return

    api_key = os.environ.get("ELEVENLABS_API_KEY", "").strip()
    if not api_key:
        print("Falta ELEVENLABS_API_KEY", file=sys.stderr)
        sys.exit(1)

    print(f"=== GENERANDO {len(targets)} AUDIOS REALES VIA ELEVENLABS ===", flush=True)
    ok = 0
    for fname, dur, is_loop, rms_db, ceil_db, prompt in targets:
        if generate_one(api_key, fname, dur, is_loop, rms_db, ceil_db, prompt):
            ok += 1
    print(f"=== COMPLETADOS {ok}/{len(targets)} AUDIOS ===", flush=True)
    if ok != len(targets):
        sys.exit(1)


if __name__ == "__main__":
    main()

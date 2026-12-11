#!/usr/bin/env python3
"""
Generador cinematográfico de efectos de audio (.wav 44.1 kHz Estéreo 16-bit PCM)
para Maracay Destructible (D:\\sector\\sector-5).

Genera:
  1. assets/audio/explosion_gasolinera.wav  (7.5s) - 4 capas secuenciales + gritos de pánico diversos:
       - 0.0s - 0.8s: Aproximación de misil (silbido Doppler descendente + zumbido aerodinámico)
       - 0.8s - 1.5s: Impacto metálico seco y penetrante + detonación con sub-bass punch
       - 1.2s - 3.5s: Reacción en cadena de 4 surtidores + cristales + metal retorciéndose + escombros + gritos
       - 3.0s - 7.5s: Rugido continuo de incendio intenso de gasolina con fade-out natural
  2. assets/audio/satelite_lanzamiento.wav   (2.4s) - Lanzamiento orbital / descarga de proyectiles
  3. assets/audio/satelite_proyectil_caida.wav (1.15s) - Caída hipersónica individual por proyectil
  4. assets/audio/satelite_explosion.wav     (4.2s) - Detonación cinética/termobárica orbital
  5. assets/audio/panico_multitud.wav        (4.6s) - Gritos diversos y estampida 3s tras explosión

Soporta opcionalmente ELEVENLABS_API_KEY desde .env o variable de entorno si se pasa --elevenlabs.
Todos los archivos salen libres de DC offset y normalizados a -0.8 dBFS (cero clipping).
"""

import argparse
import math
import os
import urllib.request
import json
import wave
import numpy as np

SR = 44100
PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
AUDIO_DIR = os.path.join(PROJECT_DIR, "assets", "audio")


# =============================================================================
# Utilidades DSP vectorizadas en NumPy (sin dependencias extra, precisión float64)
# =============================================================================

def fft_filter(sig: np.ndarray, low_hz: float = None, high_hz: float = None, slope: float = 2.0) -> np.ndarray:
    """Filtro Butterworth espectral de fase lineal vía rFFT (ultra limpio e incondicionalmente estable)."""
    n = len(sig)
    if n == 0:
        return sig
    spec = np.fft.rfft(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    gain = np.ones_like(freqs)
    if low_hz is not None and low_hz > 0.0:
        # Evitar división por cero en DC
        ratio = np.where(freqs > 1e-6, low_hz / np.maximum(freqs, 1e-6), 1e6)
        gain *= 1.0 / np.sqrt(1.0 + np.power(ratio, 2.0 * slope))
        gain[0] = 0.0
    if high_hz is not None and high_hz < SR * 0.5:
        ratio = freqs / max(high_hz, 1.0)
        gain *= 1.0 / np.sqrt(1.0 + np.power(ratio, 2.0 * slope))
    return np.fft.irfft(spec * gain, n=n)


def fft_bandpass_resonant(sig: np.ndarray, center_hz: float, q: float = 4.0) -> np.ndarray:
    """Resonador pasa-banda estilo formante/metal en el dominio de la frecuencia."""
    n = len(sig)
    spec = np.fft.rfft(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    bw = max(center_hz / max(q, 0.25), 12.0)
    dist = (freqs - center_hz) / (bw * 0.5)
    gain = 1.0 / np.sqrt(1.0 + dist * dist)
    gain[0] = 0.0
    return np.fft.irfft(spec * gain, n=n)


def colored_noise(n: int, rng: np.random.Generator, beta: float = 1.0) -> np.ndarray:
    """Ruido coloreado 1/f^beta (beta=0 blanco, beta=1 rosa, beta=2 marrón)."""
    white = rng.standard_normal(n)
    if beta == 0.0:
        return white
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    scale = np.ones_like(freqs)
    scale[1:] = np.power(freqs[1:], -beta * 0.5)
    scale[0] = 0.0
    out = np.fft.irfft(spec * scale, n=n)
    std = np.std(out)
    return out / std if std > 1e-9 else out


def pan_stereo(mono: np.ndarray, pan: float = 0.0) -> np.ndarray:
    """Panorámica constante (-1 = izq, 0 = centro, +1 = der) -> matriz (N, 2)."""
    p = float(np.clip(pan, -1.0, 1.0))
    angle = (p + 1.0) * (math.pi * 0.25)
    return np.column_stack((mono * math.cos(angle), mono * math.sin(angle)))


def pan_stereo_dynamic(mono: np.ndarray, pan_curve: np.ndarray) -> np.ndarray:
    """Panorámica dinámica en el tiempo (efecto Doppler / desplazamiento espacial)."""
    p = np.clip(pan_curve, -1.0, 1.0)
    angle = (p + 1.0) * (math.pi * 0.25)
    return np.column_stack((mono * np.cos(angle), mono * np.sin(angle)))


def add_at(dst: np.ndarray, src: np.ndarray, start_s: float, gain: float = 1.0) -> None:
    """Mezcla un clip estéreo (M, 2) sobre el búfer destino (N, 2) a partir de start_s."""
    idx = int(round(start_s * SR))
    if idx >= len(dst):
        return
    src_start = 0
    if idx < 0:
        src_start = -idx
        idx = 0
    avail = min(len(dst) - idx, len(src) - src_start)
    if avail <= 0:
        return
    dst[idx:idx + avail] += src[src_start:src_start + avail] * gain


def urban_reverb(stereo: np.ndarray, rng: np.random.Generator, wet: float = 0.26, rt60: float = 1.35) -> np.ndarray:
    """Reverberación exterior urbana realista (reflexiones tempranas entre fachadas + cola difusa estéreo)."""
    n = len(stereo)
    ir_len = int(SR * (rt60 + 0.35))
    t_ir = np.arange(ir_len, dtype=np.float64) / SR
    ir = np.zeros((ir_len, 2), dtype=np.float64)

    # Reflexiones tempranas de calle/edificios (izq/der desfasados)
    taps = [
        (0.024, 0.38, 0.22),
        (0.047, 0.20, 0.34),
        (0.079, 0.28, 0.16),
        (0.118, 0.15, 0.25),
        (0.167, 0.21, 0.18),
        (0.229, 0.12, 0.16),
        (0.310, 0.10, 0.08),
    ]
    for d_s, gl, gr in taps:
        k = int(d_s * SR)
        if k < ir_len:
            ir[k, 0] += gl
            ir[k, 1] += gr

    # Cola difusa filtrada (aire absorbe agudos en exteriores)
    decay = np.exp(-6.9 * t_ir / max(rt60, 0.2))
    tail_l = fft_filter(rng.standard_normal(ir_len), low_hz=90.0, high_hz=2600.0, slope=1.8) * decay * 0.095
    tail_r = fft_filter(rng.standard_normal(ir_len), low_hz=90.0, high_hz=2450.0, slope=1.8) * decay * 0.095
    ir[:, 0] += tail_l
    ir[:, 1] += tail_r

    fft_n = 1 << int(math.ceil(math.log2(n + ir_len)))
    out = np.zeros_like(stereo)
    for ch in range(2):
        conv = np.fft.irfft(np.fft.rfft(stereo[:, ch], n=fft_n) * np.fft.rfft(ir[:, ch], n=fft_n), n=fft_n)[:n]
        out[:, ch] = stereo[:, ch] * (1.0 - wet * 0.35) + conv * wet
    return out


def master_and_save_wav(path: str, stereo: np.ndarray, target_peak_dbfs: float = -0.8) -> dict:
    """Elimina DC offset, aplica soft-limiter transparente, normaliza pico exacto y guarda WAV 16-bit PCM."""
    sig = np.array(stereo, dtype=np.float64, copy=True)
    # 1. Eliminar DC offset y asegurar fade-out limpio al final (últimos 45ms)
    sig -= np.mean(sig, axis=0, keepdims=True)
    fade_n = min(int(SR * 0.045), len(sig) // 4)
    if fade_n > 1:
        fade = 0.5 * (1.0 + np.cos(np.linspace(0.0, math.pi, fade_n)))
        sig[-fade_n:] *= fade[:, None]

    # 2. Compresión/soft-clipping musical solo en crestas extremas para dar pegada cinematográfica sin distorsión
    rms_pre = float(np.sqrt(np.mean(sig * sig)))
    if rms_pre > 1e-9:
        drive = 0.26 / rms_pre
        drive = float(np.clip(drive, 0.45, 2.6))
        sig = np.tanh(sig * drive * 0.82)

    # 3. Normalización estricta de pico para evitar cualquier clipping
    peak = float(np.max(np.abs(sig)))
    target_lin = 10.0 ** (target_peak_dbfs / 20.0)  # -0.8 dBFS ≈ 0.912
    if peak > 1e-9:
        sig = sig * (target_lin / peak)

    # 4. Cuantización 16-bit PCM con dither TPDF sutil
    rng = np.random.default_rng(777)
    dither = (rng.random(sig.shape) - rng.random(sig.shape)) / 32768.0
    pcm_f = np.clip(sig + dither, -1.0, 1.0)
    pcm_i16 = np.round(pcm_f * 32767.0).astype(np.int16)

    clipped = int(np.sum((pcm_i16 >= 32767) | (pcm_i16 <= -32767)))
    peak_db = 20.0 * math.log10(max(float(np.max(np.abs(pcm_i16))) / 32767.0, 1e-9))
    rms_db = 20.0 * math.log10(max(float(np.sqrt(np.mean((pcm_i16 / 32767.0) ** 2))), 1e-9))

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm_i16.tobytes())

    info = {
        "path": path,
        "duration_s": len(pcm_i16) / SR,
        "peak_dbfs": peak_db,
        "rms_dbfs": rms_db,
        "clipped_samples": clipped,
        "size_kb": os.path.getsize(path) / 1024.0,
    }
    print(
        f"  [WAV OK] {os.path.basename(path)} | {info['duration_s']:.2f}s | 44.1kHz Estéreo 16-bit | "
        f"Peak: {info['peak_dbfs']:.2f} dBFS | RMS: {info['rms_dbfs']:.2f} dBFS | "
        f"Clipping: {info['clipped_samples']} | {info['size_kb']:.1f} KB",
        flush=True,
    )
    return info


# =============================================================================
# Sintetizador acústico de gritos humanos de pánico (distintos géneros y edades)
# =============================================================================

def synth_human_scream(
    rng: np.random.Generator,
    duration_s: float,
    f0_base: float,
    f0_peak: float,
    formants: tuple,
    roughness_hz: float,
    breathiness: float,
    vibrato_hz: float,
    distance_lpf: float = 5200.0,
) -> np.ndarray:
    """
    Sintetiza un grito humano realista usando excitación glotal armónica + aspereza acústica
    de grito real (modulación 35-95 Hz tipo Arnal et al.) + aire turbulento + 3 formantes vocales.
    """
    n = int(SR * duration_s)
    t = np.linspace(0.0, duration_s, n, endpoint=False)
    u = t / max(duration_s, 1e-4)

    # Contorno de tono de pánico: ataque explosivo hacia arriba, sostén tembloroso y caída ahogada
    pitch_shape = np.sin(np.pi * np.power(u, 0.62))
    jitter = fft_filter(rng.standard_normal(n), low_hz=2.0, high_hz=28.0, slope=1.5)
    jitter = jitter / (np.std(jitter) + 1e-9) * 0.028
    vibrato = np.sin(2.0 * np.pi * vibrato_hz * t + rng.uniform(0, 6.28)) * 0.032 * np.sin(np.pi * u)
    f0 = (f0_base + (f0_peak - f0_base) * pitch_shape) * (1.0 + jitter + vibrato)
    f0 = np.clip(f0, 85.0, 1400.0)

    # Excitación glotal rica en armónicos (pulso tipo Rosenberg asimétrico + subarmónico tenso)
    phase = 2.0 * np.pi * np.cumsum(f0) / SR
    glottal = (
        0.55 * np.sin(phase)
        + 0.34 * np.sin(2.0 * phase + 0.3)
        + 0.22 * np.sin(3.0 * phase + 0.7)
        + 0.14 * np.sin(4.0 * phase + 1.1)
        + 0.09 * np.sin(5.0 * phase + 1.4)
        + 0.06 * np.sin(6.0 * phase + 1.8)
    )
    # Distorsión vocal por cuerdas tensas + aspereza de grito real (AM 40-90 Hz)
    rough_mod = 1.0 + 0.36 * np.sin(2.0 * np.pi * roughness_hz * t + 1.4 * np.sin(2.0 * np.pi * 7.5 * t))
    glottal = np.tanh(glottal * 1.85) * rough_mod

    # Turbulencia de aire / respiración forzada (clave para sonar orgánico y no sintético)
    asp = fft_filter(rng.standard_normal(n), low_hz=450.0, high_hz=6200.0, slope=1.5)
    asp = asp / (np.std(asp) + 1e-9)
    source = glottal * (1.0 - breathiness) + asp * breathiness

    # Tracto vocal de 3 formantes (F1, F2, F3) con leve apertura vocálica ("¡AAAH!" -> "¡AAEGH!")
    f1, f2, f3 = formants
    s_f1 = fft_bandpass_resonant(source, f1, q=5.2) * 1.05
    s_f2 = fft_bandpass_resonant(source, f2, q=7.0) * 0.78
    s_f3 = fft_bandpass_resonant(source, f3, q=8.5) * 0.42
    # Segunda fase vocálica mezclada suavemente hacia el final del grito
    s_f1b = fft_bandpass_resonant(source, f1 * 0.86, q=5.0) * 0.95
    s_f2b = fft_bandpass_resonant(source, f2 * 1.12, q=6.5) * 0.72
    morph = np.clip((u - 0.35) / 0.55, 0.0, 1.0)
    vocal = (s_f1 + s_f2 + s_f3) * (1.0 - morph) + (s_f1b + s_f2b + s_f3) * morph

    # Envolvente de intensidad humana (ataque rápido, pico emocional, caída natural sin corte brusco)
    atk = np.minimum(1.0, t / 0.045)
    rel = np.exp(-np.maximum(0.0, u - 0.58) * 5.2)
    env = atk * rel * (1.0 - np.power(u, 8.0))
    vocal *= env

    # Atenuación atmosférica por distancia en calle
    vocal = fft_filter(vocal, low_hz=180.0, high_hz=distance_lpf, slope=1.8)
    pk = np.max(np.abs(vocal))
    return vocal / pk if pk > 1e-9 else vocal


def build_diverse_panic_screams(rng: np.random.Generator, total_s: float, offset_s: float = 0.0) -> np.ndarray:
    """Genera una mezcla espacial estéreo de gritos de pánico de hombres, mujeres, niños y adultos mayores."""
    buf = np.zeros((int(SR * total_s), 2), dtype=np.float64)

    # (inicio_s, dur_s, f0_base, f0_peak, (F1,F2,F3), roughness, breath, vib, pan, gain, dist_lpf)
    profiles = [
        # Mujer joven (grito agudo aterrado)
        (0.05, 0.92, 460, 790, (940, 2250, 3150), 68.0, 0.34, 7.6, -0.58, 0.48, 5400),
        # Hombre adulto (grito grave gutural "¡NOOO / CORRAN!")
        (0.32, 0.85, 195, 345, (700, 1320, 2500), 48.0, 0.38, 6.2, +0.52, 0.52, 4600),
        # Niño/a (grito muy agudo asustado)
        (0.72, 0.76, 610, 960, (1180, 2720, 3800), 82.0, 0.30, 8.8, -0.72, 0.40, 5800),
        # Mujer mayor (grito quebrado y tembloroso)
        (1.08, 1.05, 355, 560, (840, 1860, 2820), 56.0, 0.44, 9.4, +0.34, 0.44, 4400),
        # Joven / adolescente masculino
        (1.48, 0.82, 265, 445, (780, 1620, 2680), 60.0, 0.36, 7.1, -0.26, 0.46, 4800),
        # Segunda mujer huyendo más lejos
        (1.96, 0.98, 490, 740, (960, 2180, 3100), 72.0, 0.38, 8.0, +0.68, 0.36, 3900),
        # Segundo hombre gritando a lo lejos
        (2.42, 0.88, 180, 310, (680, 1280, 2440), 44.0, 0.42, 5.8, -0.44, 0.34, 3400),
        # Segundo niño/joven corriendo en estampida
        (2.90, 0.72, 580, 870, (1120, 2600, 3650), 78.0, 0.34, 8.5, +0.20, 0.28, 3600),
        # Grito lejano final en la avenida
        (3.38, 0.90, 420, 640, (900, 2050, 2980), 64.0, 0.45, 7.4, -0.62, 0.24, 2900),
    ]

    for (t0, dur, f0b, f0p, form, rough, br, vib, pan, g, lpf) in profiles:
        sc = synth_human_scream(rng, dur, f0b, f0p, form, rough, br, vib, distance_lpf=lpf)
        # Ligero movimiento estéreo mientras corren
        pan_t = np.linspace(pan, np.clip(pan + rng.uniform(-0.22, 0.22), -0.95, 0.95), len(sc))
        add_at(buf, pan_stereo_dynamic(sc, pan_t), offset_s + t0, gain=g)

    # Coro distante de multitud alterada (voces lejanas superpuestas con filtro de distancia)
    crowd_dur = max(0.5, total_s - offset_s - 0.4)
    cn = int(SR * crowd_dur)
    ct = np.linspace(0.0, crowd_dur, cn, endpoint=False)
    crowd_l = np.zeros(cn, dtype=np.float64)
    crowd_r = np.zeros(cn, dtype=np.float64)
    for k in range(10):
        f_mid = rng.uniform(420.0, 1450.0)
        mod = 0.5 + 0.5 * np.sin(2.0 * np.pi * rng.uniform(1.8, 5.5) * ct + rng.uniform(0, 6.28))
        raw = fft_bandpass_resonant(rng.standard_normal(cn), f_mid, q=rng.uniform(3.0, 6.5)) * mod
        p = rng.uniform(-0.85, 0.85)
        w_l = math.cos((p + 1.0) * math.pi * 0.25)
        w_r = math.sin((p + 1.0) * math.pi * 0.25)
        crowd_l += raw * w_l
        crowd_r += raw * w_r
    c_env = np.minimum(1.0, ct / 0.55) * np.exp(-np.maximum(0.0, ct - 1.2) * 0.65)
    crowd = np.column_stack((crowd_l * c_env, crowd_r * c_env))
    cpk = np.max(np.abs(crowd))
    if cpk > 1e-9:
        crowd /= cpk
    add_at(buf, crowd, offset_s + 0.25, gain=0.22)
    return buf


# =============================================================================
# 1. EXPLOSIÓN DE GASOLINERA (7.5s, 4 capas secuenciales + gritos diversos)
# =============================================================================

def generar_explosion_gasolinera() -> str:
    print("\n[1/5] Sintetizando explosion_gasolinera.wav (7.5s, 4 capas + gritos)...", flush=True)
    rng = np.random.default_rng(202605)
    total_s = 7.5
    n_total = int(SR * total_s)
    mix = np.zeros((n_total, 2), dtype=np.float64)

    # -------------------------------------------------------------------------
    # CAPA 1: 0.0s - 0.8s (Aproximación del misil: silbido Doppler + zumbido aerodinámico)
    # -------------------------------------------------------------------------
    d1 = 0.84
    n1 = int(SR * d1)
    t1 = np.linspace(0.0, d1, n1, endpoint=False)
    u1 = t1 / 0.80  # 0 -> 1 justo en t=0.80s

    # Curva Doppler descendente cinematográfica (3450 Hz -> 690 Hz con aceleración final)
    doppler_f = 660.0 + 2790.0 * np.power(np.clip(1.0 - u1, 0.0, 1.0), 1.45)
    phase_m = 2.0 * np.pi * np.cumsum(doppler_f) / SR
    whistle = (
        0.62 * np.sin(phase_m)
        + 0.28 * np.sin(phase_m * 1.98 + 0.4)
        + 0.14 * np.sin(phase_m * 3.03)
    )
    # Zumbido aerodinámico de cohete acercándose (ruido multibanda que se abre al acercarse)
    raw_air = colored_noise(n1, rng, beta=0.7)
    air_hi = fft_filter(raw_air, low_hz=1400.0, high_hz=6800.0, slope=1.8)
    air_mid = fft_filter(raw_air, low_hz=320.0, high_hz=1700.0, slope=1.8)
    air_low = fft_filter(raw_air, low_hz=90.0, high_hz=420.0, slope=1.8)
    aero = (
        air_hi * np.power(np.clip(u1, 0.0, 1.0), 1.6) * 0.85
        + air_mid * np.power(np.clip(u1, 0.0, 1.0), 1.1) * 0.95
        + air_low * np.power(np.clip(u1, 0.0, 1.0), 2.2) * 0.90
    )
    # Envolvente de aproximación: crece exponencialmente hasta 0.80s y corta seco al impactar
    env_app = (0.12 + 0.88 * np.power(np.clip(u1, 0.0, 1.0), 2.05)) * np.minimum(1.0, t1 / 0.06)
    cut_imp = np.where(t1 <= 0.80, 1.0, np.exp(-(t1 - 0.80) * 140.0))
    missile_mono = (whistle * 0.42 + aero * 0.72) * env_app * cut_imp
    pan_app = np.linspace(-0.62, 0.04, n1)
    add_at(mix, pan_stereo_dynamic(missile_mono, pan_app), 0.0, gain=0.88)

    # -------------------------------------------------------------------------
    # CAPA 2: 0.8s - 1.5s (Impacto metálico seco y penetrante + sub-bass punch)
    # -------------------------------------------------------------------------
    # 2A. Golpe metálico seco y penetrante en t = 0.80s
    dm = 0.48
    nm = int(SR * dm)
    tm = np.linspace(0.0, dm, nm, endpoint=False)
    metal_modes = [(470, 0.55, 16.0), (1135, 0.48, 22.0), (1890, 0.40, 28.0), (3140, 0.34, 36.0), (4890, 0.26, 48.0)]
    clang = np.zeros(nm, dtype=np.float64)
    for freq, amp, dec in metal_modes:
        clang += np.sin(2.0 * np.pi * freq * tm + rng.uniform(0, 6.28)) * np.exp(-tm * dec) * amp
    snap_crack = fft_filter(rng.standard_normal(nm), low_hz=900.0, high_hz=11000.0, slope=1.5) * np.exp(-tm * 62.0) * 1.45
    metal_hit = np.tanh((clang * 1.25 + snap_crack) * np.minimum(1.0, tm / 0.002))
    add_at(mix, pan_stereo(metal_hit, 0.02), 0.80, gain=0.92)

    # 2B. Detonación grave inicial con fuerte impacto de subgraves (0.815s - 1.85s)
    db0 = 1.25
    nb0 = int(SR * db0)
    tb0 = np.linspace(0.0, db0, nb0, endpoint=False)
    sub_f0 = 24.0 + 112.0 * np.exp(-tb0 * 7.8)
    sub_ph0 = 2.0 * np.pi * np.cumsum(sub_f0) / SR
    sub_punch = (np.sin(sub_ph0) * 0.88 + 0.25 * np.sin(2.0 * sub_ph0)) * np.exp(-tb0 * 2.75) * np.minimum(1.0, tb0 / 0.004)
    blast_body = fft_filter(colored_noise(nb0, rng, beta=1.35), low_hz=35.0, high_hz=1600.0, slope=1.8) * np.exp(-tb0 * 3.1)
    blast_hi = fft_filter(rng.standard_normal(nb0), low_hz=1400.0, high_hz=9500.0, slope=1.5) * np.exp(-tb0 * 14.0) * 0.65
    det0_l = np.tanh((sub_punch * 1.35 + blast_body * 1.15 + blast_hi) * 1.1)
    blast_body_r = fft_filter(colored_noise(nb0, rng, beta=1.35), low_hz=35.0, high_hz=1600.0, slope=1.8) * np.exp(-tb0 * 3.1)
    det0_r = np.tanh((sub_punch * 1.35 + blast_body_r * 1.15 + blast_hi * 0.95) * 1.1)
    add_at(mix, np.column_stack((det0_l, det0_r)), 0.815, gain=1.18)

    # -------------------------------------------------------------------------
    # CAPA 3: 1.2s - 3.5s (4 surtidores en reacción en cadena + cristales + metal + escombros)
    # -------------------------------------------------------------------------
    # 3A. Cuatro explosiones secundarias de combustible desfasadas (0.3 - 0.5s entre sí)
    pumps = [
        # (inicio_s, dur_s, pan, freq_start, gain, es_cisterna_final)
        (1.24, 1.35, -0.46, 98.0, 0.92, False),
        (1.66, 1.45, +0.38, 88.0, 0.98, False),
        (2.08, 1.55, -0.22, 82.0, 1.04, False),
        (2.55, 2.05, +0.28, 76.0, 1.24, True),  # 4to surtidor + estallido de tanque subterráneo
    ]
    for idx_p, (t_p, dur_p, pan_p, f_hi, g_p, es_final) in enumerate(pumps):
        np_s = int(SR * dur_p)
        tp = np.linspace(0.0, dur_p, np_s, endpoint=False)
        # Sub-grave de combustible + "WHOOOMP" termobárico
        fp = (21.0 if es_final else 26.0) + f_hi * np.exp(-tp * (4.6 if es_final else 6.8))
        php = 2.0 * np.pi * np.cumsum(fp) / SR
        sub_p = np.sin(php) * np.exp(-tp * (1.75 if es_final else 2.8)) * np.minimum(1.0, tp / 0.008)
        # Ruptura presurizada de combustible (oleada medio-grave)
        fb_noise = fft_filter(colored_noise(np_s, rng, beta=1.2), low_hz=55.0, high_hz=1100.0, slope=1.7)
        fb_env = np.minimum(1.0, tp / 0.045) * np.exp(-tp * (1.45 if es_final else 2.25))
        fireball_whoosh = fb_noise * fb_env * (1.28 if es_final else 1.05)
        # Estallido agudo de chapa del surtidor
        crack_p = fft_filter(rng.standard_normal(np_s), low_hz=1200.0, high_hz=8800.0, slope=1.5) * np.exp(-tp * 24.0) * 0.62
        pump_mono = np.tanh((sub_p * 1.25 + fireball_whoosh + crack_p) * 1.05)
        add_at(mix, pan_stereo(pump_mono, pan_p), t_p, gain=g_p)

    # 3B. Cristales rompiéndose y lluvia de vidrios (1.10s - 3.65s)
    dg = 2.65
    ng = int(SR * dg)
    glass_st = np.zeros((ng, 2), dtype=np.float64)
    # Ráfagas de estallido de ventanales tras cada detonación
    for g_burst_t, g_pan in [(0.05, -0.35), (0.48, +0.42), (0.94, -0.20), (1.42, +0.50)]:
        bn = int(SR * 0.24)
        bt = np.linspace(0.0, 0.24, bn, endpoint=False)
        burst = fft_filter(rng.standard_normal(bn), low_hz=3200.0, high_hz=12500.0, slope=1.8) * np.exp(-bt * 18.0)
        add_at(glass_st, pan_stereo(burst, g_pan), g_burst_t, gain=0.45)
    # 190 esquirlas cristalinas cayendo con tonos inarmónicos brillantes
    for _ in range(190):
        st_t = rng.uniform(0.02, 2.35)
        sdur = rng.uniform(0.018, 0.095)
        sn = int(SR * sdur)
        st_arr = np.linspace(0.0, sdur, sn, endpoint=False)
        f_sh = rng.uniform(2600.0, 9600.0)
        shard = (
            np.sin(2.0 * np.pi * f_sh * st_arr)
            + 0.45 * np.sin(2.0 * np.pi * f_sh * 1.414 * st_arr + 0.7)
        ) * np.exp(-st_arr * rng.uniform(35.0, 110.0))
        add_at(glass_st, pan_stereo(shard, rng.uniform(-0.92, 0.92)), st_t, gain=rng.uniform(0.035, 0.12))
    add_at(mix, glass_st, 1.05, gain=0.72)

    # 3C. Láminas de metal retorciéndose (techo canopy colapsando) y escombros cayendo (1.35s - 4.10s)
    dm2 = 2.85
    nm2 = int(SR * dm2)
    tm2 = np.linspace(0.0, dm2, nm2, endpoint=False)
    metal_st = np.zeros((nm2, 2), dtype=np.float64)
    # 4 chirridos/crujidos de acero desgarrándose y doblándose
    for s_t, f_ini, f_fin, pan_m in [
        (0.08, 720.0, 290.0, -0.42),
        (0.55, 1180.0, 480.0, +0.48),
        (1.05, 580.0, 210.0, -0.15),
        (1.48, 920.0, 340.0, +0.32),
    ]:
        dn = int(SR * 0.72)
        dt_arr = np.linspace(0.0, 0.72, dn, endpoint=False)
        fm = np.linspace(f_ini, f_fin, dn) + 65.0 * np.sin(2.0 * np.pi * 11.0 * dt_arr)
        ph_m = 2.0 * np.pi * np.cumsum(fm) / SR
        scrape_noise = fft_filter(rng.standard_normal(dn), low_hz=420.0, high_hz=3200.0, slope=1.5)
        groan = (np.sin(ph_m) * 0.55 + np.sin(ph_m * 1.618) * 0.35 + scrape_noise * 0.45)
        groan *= np.minimum(1.0, dt_arr / 0.06) * np.exp(-dt_arr * 3.2)
        add_at(metal_st, pan_stereo(groan, pan_m), s_t, gain=0.28)
    # 55 impactos de escombros pesados (láminas, concreto, columnas golpeando el asfalto)
    for _ in range(55):
        dt0 = rng.uniform(0.10, 2.50)
        dd = rng.uniform(0.06, 0.24)
        dn = int(SR * dd)
        ta = np.linspace(0.0, dd, dn, endpoint=False)
        is_metal = rng.random() < 0.48
        if is_metal:
            f0d = rng.uniform(220.0, 780.0)
            hit = (np.sin(2.0 * np.pi * f0d * ta) + 0.6 * np.sin(2.0 * np.pi * f0d * 2.13 * ta)) * np.exp(-ta * 19.0)
            hit += fft_filter(rng.standard_normal(dn), low_hz=900.0, high_hz=5500.0, slope=1.5) * np.exp(-ta * 32.0) * 0.5
        else:
            hit = fft_filter(colored_noise(dn, rng, beta=1.4), low_hz=45.0, high_hz=680.0, slope=1.8) * np.exp(-ta * 22.0)
        add_at(metal_st, pan_stereo(hit, rng.uniform(-0.88, 0.88)), dt0, gain=rng.uniform(0.10, 0.32))
    add_at(mix, metal_st, 1.32, gain=0.78)

    # (Nota: los gritos sintéticos robóticos fueron eliminados; se usan voces reales de ElevenLabs vía panico_multitud.wav)

    # -------------------------------------------------------------------------
    # CAPA 4: 3.0s - 7.5s (Rugido continuo de incendio intenso de gasolina con fade-out natural)
    # -------------------------------------------------------------------------
    fire_start = 2.55
    fire_dur = total_s - fire_start
    nf = int(SR * fire_dur)
    tf = np.linspace(0.0, fire_dur, nf, endpoint=False)

    # Envolvente de fuego: sube orgánicamente entre 2.55s-3.3s, arde feroz 3.3s-5.0s, fade out natural 5.0s-7.5s
    fire_atk = np.clip((tf) / 0.72, 0.0, 1.0) ** 1.4
    fire_rel = np.where(
        tf < 2.35,
        1.0,
        np.power(np.clip(1.0 - (tf - 2.35) / (fire_dur - 2.35), 0.0, 1.0), 1.65),
    )
    fire_env = fire_atk * fire_rel

    fire_st = np.zeros((nf, 2), dtype=np.float64)
    for ch in range(2):
        # Turbulencia de llamas (baja frecuencia 55 - 520 Hz modulada por convección)
        n_low = fft_filter(colored_noise(nf, rng, beta=1.7), low_hz=48.0, high_hz=560.0, slope=1.8)
        n_mid = fft_filter(colored_noise(nf, rng, beta=1.1), low_hz=380.0, high_hz=2100.0, slope=1.8)
        n_hi = fft_filter(rng.standard_normal(nf), low_hz=2200.0, high_hz=8200.0, slope=1.6)

        ph_off = ch * 1.37
        billow = (
            0.66
            + 0.16 * np.sin(2.0 * np.pi * 1.85 * tf + ph_off)
            + 0.11 * np.sin(2.0 * np.pi * 3.40 * tf + ph_off * 1.9)
            + 0.07 * np.sin(2.0 * np.pi * 6.10 * tf + ph_off * 0.7)
        )
        # Chisporroteo y borboteo de gasolina hirviendo (controlado sin picos bruscos en el fade-out)
        crackle_gate = (rng.random(nf) > 0.9965).astype(np.float64) * rng.uniform(0.5, 1.3, nf)
        crackle_raw = fft_filter(crackle_gate * rng.standard_normal(nf), low_hz=1800.0, high_hz=9200.0, slope=1.2)
        crackle = np.tanh(crackle_raw * 6.0) * 0.42
        fire_st[:, ch] = (n_low * 1.15 * billow + n_mid * 0.62 * billow + n_hi * 0.18 + crackle) * fire_env

    add_at(mix, fire_st, fire_start, gain=0.86)

    # Reverb urbana de La Coromoto + mastering + normalización
    mix = urban_reverb(mix, rng, wet=0.25, rt60=1.45)
    out_path = os.path.join(AUDIO_DIR, "explosion_gasolinera.wav")
    master_and_save_wav(out_path, mix, target_peak_dbfs=-0.8)
    return out_path


# =============================================================================
# 2. LANZAMIENTO DE PROYECTILES DEL SATÉLITE (2.4s)
# =============================================================================

def generar_satelite_lanzamiento() -> str:
    print("\n[2/5] Sintetizando satelite_lanzamiento.wav (2.4s)...", flush=True)
    rng = np.random.default_rng(202611)
    total_s = 2.40
    n = int(SR * total_s)
    mix = np.zeros((n, 2), dtype=np.float64)

    # A. Fijación de blanco orbital + desacople electromagnético/neumático de compuerta (0.0s - 0.45s)
    n_lock = int(SR * 0.45)
    tl = np.linspace(0.0, 0.45, n_lock, endpoint=False)
    # Dos pulsos breves de confirmación orbital + descarga capacitiva descendente
    beep1 = np.sin(2.0 * np.pi * 1320.0 * tl) * np.exp(-((tl - 0.03) / 0.018) ** 2) * 0.35
    beep2 = np.sin(2.0 * np.pi * 1760.0 * tl) * np.exp(-((tl - 0.095) / 0.020) ** 2) * 0.42
    # Golpe neumático/riel magnético al liberar salva (t = 0.15s)
    t_rel = np.maximum(0.0, tl - 0.15)
    rel_mask = (tl >= 0.15).astype(np.float64)
    rail_thump = np.sin(2.0 * np.pi * (52.0 + 185.0 * np.exp(-t_rel * 22.0)) * t_rel) * np.exp(-t_rel * 11.0) * rel_mask
    rail_clack = fft_filter(rng.standard_normal(n_lock), low_hz=800.0, high_hz=6200.0, slope=1.5) * np.exp(-t_rel * 38.0) * rel_mask * 0.9
    charge_f = 240.0 + 980.0 * np.exp(-t_rel * 5.5)
    charge_ph = 2.0 * np.pi * np.cumsum(charge_f) / SR
    rail_whine = np.sin(charge_ph) * np.exp(-t_rel * 6.5) * rel_mask * 0.45
    add_at(mix, pan_stereo(beep1 + beep2 + rail_thump * 1.15 + rail_clack + rail_whine, 0.0), 0.0, gain=0.88)

    # B. Ignición de propulsores orbitales y ruptura de barrera supersónica (0.18s - 1.35s)
    d_ign = 1.25
    n_ign = int(SR * d_ign)
    ti = np.linspace(0.0, d_ign, n_ign, endpoint=False)
    ign_sub = np.sin(2.0 * np.pi * (34.0 + 92.0 * np.exp(-ti * 6.0)) * ti) * np.exp(-ti * 2.6) * np.minimum(1.0, ti / 0.015)
    ign_roar_l = fft_filter(colored_noise(n_ign, rng, beta=1.05), low_hz=95.0, high_hz=3600.0, slope=1.7)
    ign_roar_r = fft_filter(colored_noise(n_ign, rng, beta=1.05), low_hz=95.0, high_hz=3600.0, slope=1.7)
    ign_env = np.minimum(1.0, ti / 0.06) * np.exp(-np.maximum(0.0, ti - 0.18) * 2.4)
    add_at(mix, np.column_stack((ign_sub * 0.85 + ign_roar_l * ign_env * 0.95, ign_sub * 0.85 + ign_roar_r * ign_env * 0.95)), 0.18, gain=0.92)

    # C. Descenso atmosférico hipersónico (re-entrada rasgando el aire, 0.55s - 2.38s)
    d_dive = 1.82
    n_dive = int(SR * d_dive)
    td = np.linspace(0.0, d_dive, n_dive, endpoint=False)
    ud = td / d_dive
    # Silbido cinético descendente potente (2850 Hz -> 420 Hz)
    f_dive = 410.0 + 2440.0 * np.power(1.0 - ud, 1.55)
    ph_d = 2.0 * np.pi * np.cumsum(f_dive) / SR
    shriek = (0.58 * np.sin(ph_d) + 0.28 * np.sin(ph_d * 1.505) + 0.18 * np.sin(ph_d * 2.01))
    mach_tear = fft_filter(colored_noise(n_dive, rng, beta=0.65), low_hz=450.0, high_hz=6800.0, slope=1.6)
    mach_low = fft_filter(colored_noise(n_dive, rng, beta=1.5), low_hz=70.0, high_hz=520.0, slope=1.8)
    env_d = np.minimum(1.0, td / 0.22) * (0.35 + 0.65 * np.power(ud, 0.9)) * np.exp(-np.maximum(0.0, ud - 0.86) * 18.0)
    dive_mono = (shriek * 0.44 + mach_tear * 0.62 + mach_low * 0.72) * env_d
    pan_d = np.linspace(-0.45, +0.42, n_dive)
    add_at(mix, pan_stereo_dynamic(dive_mono, pan_d), 0.55, gain=0.96)

    mix = urban_reverb(mix, rng, wet=0.18, rt60=0.95)
    out_path = os.path.join(AUDIO_DIR, "satelite_lanzamiento.wav")
    master_and_save_wav(out_path, mix, target_peak_dbfs=-0.8)
    return out_path


# =============================================================================
# 3. CAÍDA INDIVIDUAL DE CADA PROYECTIL DEL SATÉLITE (1.15s)
# =============================================================================

def generar_satelite_proyectil_caida() -> str:
    print("\n[3/5] Sintetizando satelite_proyectil_caida.wav (1.15s)...", flush=True)
    rng = np.random.default_rng(202619)
    total_s = 1.15
    n = int(SR * total_s)
    t = np.linspace(0.0, total_s, n, endpoint=False)
    u = t / total_s

    # Eyección de vaina + silbido Doppler hipersónico agresivo cayendo del cielo
    eject = np.sin(2.0 * np.pi * (85.0 + 320.0 * np.exp(-t * 28.0)) * t) * np.exp(-t * 16.0) * 0.85
    eject_click = fft_filter(rng.standard_normal(n), low_hz=1200.0, high_hz=7500.0, slope=1.5) * np.exp(-t * 48.0) * 0.75

    f_dop = 490.0 + 2700.0 * np.power(np.clip(1.0 - u, 0.0, 1.0), 1.48)
    ph = 2.0 * np.pi * np.cumsum(f_dop) / SR
    whistle = 0.55 * np.sin(ph) + 0.28 * np.sin(ph * 2.02) + 0.14 * np.sin(ph * 3.01)

    wind_hi = fft_filter(colored_noise(n, rng, beta=0.6), low_hz=900.0, high_hz=6800.0, slope=1.7)
    wind_lo = fft_filter(colored_noise(n, rng, beta=1.4), low_hz=85.0, high_hz=620.0, slope=1.7)
    dive_env = np.minimum(1.0, t / 0.08) * (0.28 + 0.72 * np.power(u, 1.25)) * np.exp(-np.maximum(0.0, u - 0.88) * 20.0)

    mono = eject + eject_click + (whistle * 0.45 + wind_hi * 0.65 + wind_lo * 0.78) * dive_env
    pan_curve = np.linspace(-0.32, 0.25, n)
    mix = pan_stereo_dynamic(mono, pan_curve)
    mix = urban_reverb(mix, rng, wet=0.14, rt60=0.65)

    out_path = os.path.join(AUDIO_DIR, "satelite_proyectil_caida.wav")
    master_and_save_wav(out_path, mix, target_peak_dbfs=-0.8)
    return out_path


# =============================================================================
# 4. EXPLOSIÓN DE PROYECTIL DEL SATÉLITE (4.2s)
# =============================================================================

def generar_satelite_explosion() -> str:
    print("\n[4/5] Sintetizando satelite_explosion.wav (4.2s)...", flush=True)
    rng = np.random.default_rng(202627)
    total_s = 4.20
    n = int(SR * total_s)
    t = np.linspace(0.0, total_s, n, endpoint=False)
    mix = np.zeros((n, 2), dtype=np.float64)

    # A. Latigazo hipersónico / frente de choque N-wave (0.00s - 0.14s)
    crack_l = fft_filter(rng.standard_normal(n), low_hz=800.0, high_hz=13500.0, slope=1.4) * np.exp(-t * 36.0) * 1.45
    crack_r = fft_filter(rng.standard_normal(n), low_hz=800.0, high_hz=13500.0, slope=1.4) * np.exp(-t * 36.0) * 1.45
    # Descarga ionizada / zumbido orbital ultra-rápido al impacto
    ion_f = 180.0 + 2600.0 * np.exp(-t * 32.0)
    ion_ph = 2.0 * np.pi * np.cumsum(ion_f) / SR
    ion_zap = np.sin(ion_ph) * np.exp(-t * 22.0) * 0.55

    # B. Martillo sísmico sub-grave (150 Hz -> 21 Hz) + segundo golpe de sobrepresión a 0.11s
    sub_f1 = 21.0 + 132.0 * np.exp(-t * 5.8)
    sub_ph1 = 2.0 * np.pi * np.cumsum(sub_f1) / SR
    sub1 = (np.sin(sub_ph1) * 0.90 + 0.28 * np.sin(2.0 * sub_ph1)) * np.exp(-t * 1.45) * np.minimum(1.0, t / 0.003)

    t2 = np.maximum(0.0, t - 0.11)
    m2 = (t >= 0.11).astype(np.float64)
    sub_f2 = 24.0 + 68.0 * np.exp(-t2 * 4.5)
    sub_ph2 = 2.0 * np.pi * np.cumsum(sub_f2) / SR
    sub2 = np.sin(sub_ph2) * np.exp(-t2 * 1.25) * np.minimum(1.0, t2 / 0.015) * m2 * 0.85

    # C. Cuerpo de detonación termobárica + onda expansiva + concreto fracturándose
    body_l = fft_filter(colored_noise(n, rng, beta=1.35), low_hz=32.0, high_hz=1900.0, slope=1.7) * np.exp(-t * 1.55)
    body_r = fft_filter(colored_noise(n, rng, beta=1.35), low_hz=32.0, high_hz=1900.0, slope=1.7) * np.exp(-t * 1.55)
    rumble_l = fft_filter(colored_noise(n, rng, beta=1.85), low_hz=28.0, high_hz=340.0, slope=1.8) * np.minimum(1.0, t / 0.12) * np.exp(-t * 0.78)
    rumble_r = fft_filter(colored_noise(n, rng, beta=1.85), low_hz=28.0, high_hz=340.0, slope=1.8) * np.minimum(1.0, t / 0.12) * np.exp(-t * 0.78)

    mix[:, 0] = np.tanh((sub1 * 1.38 + sub2 + crack_l + ion_zap + body_l * 1.12 + rumble_l * 0.95) * 1.05)
    mix[:, 1] = np.tanh((sub1 * 1.38 + sub2 + crack_r + ion_zap + body_r * 1.12 + rumble_r * 0.95) * 1.05)

    # D. Lluvia de escombros de concreto y acero derrumbándose (0.35s - 3.0s)
    for _ in range(42):
        dt0 = rng.uniform(0.32, 2.75)
        dd = rng.uniform(0.06, 0.25)
        dn = int(SR * dd)
        ta = np.linspace(0.0, dd, dn, endpoint=False)
        debris = fft_filter(colored_noise(dn, rng, beta=1.3), low_hz=60.0, high_hz=1800.0, slope=1.6) * np.exp(-ta * 19.0)
        add_at(mix, pan_stereo(debris, rng.uniform(-0.88, 0.88)), dt0, gain=rng.uniform(0.08, 0.24))

    # Eco cinemático del valle de Maracay + normalización estricta
    mix = urban_reverb(mix, rng, wet=0.30, rt60=1.85)
    out_path = os.path.join(AUDIO_DIR, "satelite_explosion.wav")
    master_and_save_wav(out_path, mix, target_peak_dbfs=-0.8)
    return out_path


# =============================================================================
# 5. ESTAMPIDA Y PÁNICO DE MULTITUD (4.6s - se dispara 3s tras explosión gasolinera)
# =============================================================================

def generar_panico_multitud() -> str:
    """
    Fallback limpio sin gritos sintéticos robóticos/de terror (solo pasos apresurados de estampida urbana).
    Para voces humanas reales de pánico urbano, ejecutar con --elevenlabs y ELEVENLABS_API_KEY.
    """
    print("\n[5/5] Generando panico_multitud.wav limpio (estampida urbana sin chicharras sintéticas)...", flush=True)
    rng = np.random.default_rng(202633)
    total_s = 3.80
    mix = np.zeros((int(SR * total_s), 2), dtype=np.float64)

    # Pasos apresurados de personas corriendo sobre acera y asfalto + murmullo urbano distante muy sutil
    for _ in range(95):
        ft0 = rng.uniform(0.04, 3.45)
        fd = rng.uniform(0.042, 0.068)
        fn = int(SR * fd)
        ft = np.linspace(0.0, fd, fn, endpoint=False)
        step = fft_filter(colored_noise(fn, rng, beta=1.25), low_hz=85.0, high_hz=1350.0, slope=1.6) * np.exp(-ft * 64.0)
        add_at(mix, pan_stereo(step, rng.uniform(-0.92, 0.92)), ft0, gain=rng.uniform(0.10, 0.24))

    # Murmullo ambiental lejano suave (sin picos agudos ni tonos sintéticos molestos)
    cn = int(SR * total_s)
    ct = np.linspace(0.0, total_s, cn, endpoint=False)
    murmur_l = fft_filter(colored_noise(cn, rng, beta=1.4), low_hz=180.0, high_hz=920.0, slope=2.0) * 0.08
    murmur_r = fft_filter(colored_noise(cn, rng, beta=1.4), low_hz=180.0, high_hz=920.0, slope=2.0) * 0.08
    env_m = np.minimum(1.0, ct / 0.35) * np.exp(-np.maximum(0.0, ct - 1.5) * 0.85)
    mix[:, 0] += murmur_l * env_m
    mix[:, 1] += murmur_r * env_m

    mix = urban_reverb(mix, rng, wet=0.20, rt60=0.85)
    out_path = os.path.join(AUDIO_DIR, "panico_multitud.wav")
    master_and_save_wav(out_path, mix, target_peak_dbfs=-3.5)
    return out_path


# =============================================================================
# Integración directa con ElevenLabs Sound Generation API (https://elevenlabs.io)
# =============================================================================

ELEVENLABS_PANIC_PROMPTS = [
    (
        "panico_multitud.wav",
        4.5,
        "Realistic outdoor city street crowd reacting in sudden alarm, natural panicked human shouts of men and women running away on asphalt, hurried footsteps, realistic movie action sound effect, no horror shrieks",
    ),
    (
        "panico_multitud_2.wav",
        4.0,
        "Natural startled civilian crowd shouting and running away on a Latin American city street after a car crash or loud bang, authentic hurried voices and footsteps outdoors, cinematic realism",
    ),
    (
        "panico_multitud_3.wav",
        4.2,
        "Urban pedestrians reacting in shock and fleeing down a street, realistic overlapping surprised voices of adults calling out to run, footsteps on pavement, natural outdoor acoustics",
    ),
]


def load_dotenv_key(cli_key: str = "") -> str:
    if cli_key and cli_key.strip():
        return cli_key.strip()
    env_key = os.environ.get("ELEVENLABS_API_KEY", "").strip()
    if env_key:
        return env_key
    for cand in (os.path.join(PROJECT_DIR, ".env"), os.path.join(os.path.dirname(PROJECT_DIR), ".env")):
        if os.path.isfile(cand):
            with open(cand, "r", encoding="utf-8", errors="ignore") as f:
                for line in f:
                    line = line.strip()
                    if line.startswith("ELEVENLABS_API_KEY="):
                        return line.split("=", 1)[1].strip().strip('"').strip("'")
    return ""


def try_elevenlabs_sfx(api_key: str, prompt: str, duration_s: float, out_wav: str, target_peak_dbfs: float = -1.2) -> bool:
    """Llama a ElevenLabs Sound Generation API (v1/sound-generation) y guarda WAV 44.1kHz Estéreo 16-bit normalizado."""
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_44100"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": 0.50,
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
        if len(samples) < SR // 2:
            return False
        # ElevenLabs Sound Generation con pcm_44100 devuelve PCM 16-bit ESTÉREO intercalado (L, R, L, R)
        expected_mono = int(round(duration_s * SR))
        if len(samples) >= int(expected_mono * 1.45) and (len(samples) % 2 == 0):
            stereo = samples.reshape(-1, 2)
        else:
            stereo = np.column_stack((samples, samples))
        master_and_save_wav(out_wav, stereo, target_peak_dbfs=target_peak_dbfs)
        return True
    except Exception as exc:
        print(f"  [ElevenLabs] Error ({exc})", flush=True)
        return False


def main():
    parser = argparse.ArgumentParser(description="Genera los WAV cinematográficos normalizados de Sector-5")
    parser.add_argument("--elevenlabs", action="store_true", help="Usar ELEVENLABS_API_KEY (de --api-key, env o .env) para voces/gritos reales")
    parser.add_argument("--only-panico", action="store_true", help="Regenerar únicamente los audios de pánico/gritos de multitud")
    parser.add_argument("--api-key", default="", help="Clave API de ElevenLabs (xi-api-key)")
    args = parser.parse_args()

    os.makedirs(AUDIO_DIR, exist_ok=True)
    print(f"=== GENERADOR DE AUDIOS CINEMATOGRÁFICOS SECTOR-5 ===", flush=True)
    print(f"Destino: {AUDIO_DIR}", flush=True)

    api_key = load_dotenv_key(args.api_key) if (args.elevenlabs or args.api_key) else ""

    if not args.only_panico:
        gas_ok = False
        if api_key:
            print("  [ElevenLabs] Generando explosion_gasolinera.wav vía API...", flush=True)
            gas_ok = try_elevenlabs_sfx(
                api_key,
                "Massive gas station explosion with four fuel pumps detonating in chain reaction, "
                "shattering glass, flying metal debris, intense gasoline fire roar, realistic action cinema sound",
                7.5,
                os.path.join(AUDIO_DIR, "explosion_gasolinera.wav"),
                target_peak_dbfs=-0.8,
            )
        if not gas_ok:
            generar_explosion_gasolinera()

        generar_satelite_lanzamiento()
        generar_satelite_proyectil_caida()
        generar_satelite_explosion()

    panico_ok = False
    if api_key:
        print("  [ElevenLabs] Generando 3 variaciones reales de pánico/multitud vía API...", flush=True)
        exitos = 0
        for fname, dur, prompt in ELEVENLABS_PANIC_PROMPTS:
            out_p = os.path.join(AUDIO_DIR, fname)
            print(f"  [ElevenLabs] Solicitando {fname} ({dur:.1f}s)...", flush=True)
            if try_elevenlabs_sfx(api_key, prompt, dur, out_p, target_peak_dbfs=-1.5):
                exitos += 1
        panico_ok = exitos > 0
    if not panico_ok:
        if args.elevenlabs:
            print("  [ElevenLabs] No se encontró ELEVENLABS_API_KEY en entorno ni en D:\\sector\\sector-5\\.env.", flush=True)
        generar_panico_multitud()

    print("\n=== PROCESO DE AUDIO FINALIZADO ===", flush=True)


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""
Generador y masterizador cinematográfico de audios tácticos para Misión 01 ("Persecución en Maracay")
en D:\\sector\\sector-5\\assets\\audio\\mision1\\.

Características:
  - Voces reales dramáticas en español vía ElevenLabs TTS (modelo `eleven_v3` con tags expresivos
    de actuación y fallback automático a `eleven_multilingual_v2` si hiciera falta).
  - Filtro de radio militar táctico (tipo PRC-152): compresión suave, pasa-banda 340-3300 Hz,
    saturación cálida moderada (preserva la emoción natural), cama sutil de estática VHF,
    micro-crujidos aleatorios, clic squelch de apertura y Roger beep corto de cierre.
  - 6 SFX cinematográficos generados con ElevenLabs Sound Generation API
    (`mision_tinnitus_pitido.wav` mezcla la capa de estruendo apagado de ElevenLabs con
    un pitido agudo realista de oído 6350 Hz + latido sordo).
  - Soporta también `--from-dir <carpeta>` para aplicar el filtro de radio a WAVs locales.
"""

import argparse
import json
import math
import os
import re
import subprocess
import sys
import tempfile
import urllib.error
import urllib.request
import wave
import numpy as np

SR = 44100
PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "mision1")

# Listas priorizadas de voces por rol (intenta voz latina de biblioteca primero; cae a voces de la cuenta si no está añadida)
VOICE_CANDIDATES = {
    "cmd": [
        "eA1KGxXkPw301wzoKzzz",  # Miguel - Deep, Neutral Latin American (shared)
        "pwS4UdlCB2X1kJ0ZnGLb",  # Fernando - Energetic Latin (shared)
        "pNInz6obpgDQGcFmaJgB",  # Adam - Dominant, Firm (account premade)
        "onwK4e9ZLuTAKqWW03F9",  # Daniel - Steady Broadcaster (account premade)
    ],
    "ally": [
        "tM9GD0dMNcbSs9LvwdjK",  # Rodrigo - Energetic Latin Spanish (shared)
        "SOYHLrjzK2X1ezoPC6cr",  # Harry - Fierce Warrior (account premade)
        "IKne3meq5aSn9XLyUdCD",  # Charlie - Deep, Confident, Energetic (account premade)
    ],
    "avatar_f": [
        "EXAVITQu4vr4xnSDxMaL",  # Sarah (account premade)
        "cgSgspJ2msm6clMCkdW9",  # Jessica (account premade)
    ],
    "avatar_m": [
        "IKne3meq5aSn9XLyUdCD",  # Charlie (account premade)
        "SOYHLrjzK2X1ezoPC6cr",  # Harry (account premade)
        "pNInz6obpgDQGcFmaJgB",  # Adam (account premade)
    ],
    "briefing_f": [
        "tMIUJmi6IZdUQ0uSyjWu",  # Mónica - Warm, approachable, professional (Peninsular Spanish female)
        "Xb7hH8MSUJpSbSDYk0k2",  # Alice - Clear, Engaging Educator (British female)
        "pFZP5JQG7iQjIQuC4Bku",  # Lily - Velvety Actress (British female)
    ],
    # 1 voz ÚNICA e independiente para cada uno de los 7 avatares (0..6)
    "avatar_0": ["E6eu2tsixmhFtXdW2ZNc", "cgSgspJ2msm6clMCkdW9"],  # Carito (adolescente venezolana natural y ágil)
    "avatar_1": ["tM9GD0dMNcbSs9LvwdjK", "TX3LPaxmHKxFdv7VOQHJ"],  # Rodrigo (male young energetic Latin)
    "avatar_2": ["SOYHLrjzK2X1ezoPC6cr", "N2lVS1w4EtoT3dr4eOWO"],  # Harry (male young fierce)
    "avatar_3": ["pNInz6obpgDQGcFmaJgB", "nPczCjzI2devNBz1zQrb"],  # Adam (male deep dominant)
    "avatar_4": ["FGY2WhTYpPnrIDTdsKH5", "bAHeimHeLsLhn6OE3MBI"],  # Laura (female young quirky)
    "avatar_5": ["EXAVITQu4vr4xnSDxMaL", "hpp4J3VqNfWAUOO0d1Us"],  # Sarah (female mature confident)
    "avatar_6": ["IKne3meq5aSn9XLyUdCD", "cjVigY5qzO86Huf0OWal"],  # Charlie (male deep tactical)
}

# (archivo, rol, semitones_sapi, texto_v3_con_tags)
RADIO_CLIPS = [
    ("radio_01_inicio_torre.wav", "cmd", -3.2,
     "[urgent] ¡Equipo Alfa, atención! El objetivo acaba de salir abajo por la avenida. ¡Baja de la torre ya y súbete a la parte trasera de la pickup!"),
    ("radio_02_persecucion_avenida.wav", "ally", -2.4,
     "[shouting] ¡Ahí va la minivan! ¡Agárrate fuerte atrás en la tolva y abre fuego contra ese vehículo, ya!"),
    ("radio_03_gasolinera.wav", "ally", -2.2,
     "[panicked, shouting] ¡Cuidado, están cruzando por la bomba de gasolina! ¡Agáchate, va a explotar todo!"),
    ("radio_04_parque.wav", "cmd", -3.4,
     "[urgent, shouting] ¡Se metieron directo al Parque Santos Michelena! ¡Atraviesa la reja, no los dejes escapar!"),
    ("radio_05_choque_desmayo.wav", "ally", -2.1,
     "[panicked, shouting] ¡Cuidado, no freno, vamos a chocar! ¡Agárrate, impacto inminente!"),
    ("radio_06_despertar_radar.wav", "cmd", -3.3,
     "[tense, urgent] ¡Despierta, soldado, responde! Se escaparon robando otro vehículo... Señal perdida, estamos escaneando el radar."),
    ("radio_07_radar_ubicados.wav", "cmd", -3.1,
     "[excited, urgent] ¡Los tengo en el radar! ¡Van por allá, hacia el oeste! ¡Aborda el minitanque Puma y sal tras ellos!"),
    ("radio_08_direccion_1.wav", "cmd", -2.8,
     "[urgent, shouting] ¡Va por allá, por allá! ¡Gira en la próxima avenida, los tienes justo delante!"),
    ("radio_09_direccion_2.wav", "ally", -2.5,
     "[shouting] ¡Por allá, siguen huyendo por la calle principal! ¡No sueltes el gatillo, dales con todo!"),
    ("radio_10_mayday_tanque.wav", "cmd", -2.0,
     "[panicked, shouting] ¡Mayday, mayday! ¡Tanque de guerra enemigo a las doce! ¡Repito, mayday, mayday, impacto frontal!"),
    ("radio_11_moto_persecucion.wav", "cmd", -3.0,
     "[urgent, shouting] ¡Voltearon el minitanque! ¡Sal de ahí rápido, agarra esa moto y persíguelos por el radar!"),
    ("radio_12_callejon_rpg.wav", "cmd", -3.2,
     "[urgent] ¡Quedaron atrapados en un callejón sin salida, no pueden pasar! ¡Saca el lanzamisiles RPG y acábalos de una vez!"),
    ("radio_13_mision_cumplida.wav", "cmd", -3.5,
     "[relieved, firm] ¡Objetivo neutralizado! Excelente trabajo en La Coromoto. Misión cumplida, equipo Alfa."),
    ("radio_14_granada.wav", "ally", -2.0,
     "[panicked, shouting] ¡Cuidado, soltaron una granada! ¡Esquívala rápido o nos voltean!"),
    ("radio_15_abordar_puma.wav", "cmd", -3.0,
     "[urgent] ¡Sigue las flechas luminosas en el pavimento hasta el minitanque Puma y súbete ya!"),
    ("radio_16_puma_av107.wav", "cmd", -2.8,
     "[urgent, shouting] ¡Siguen escapando por la Avenida ciento siete! ¡Sigue la ruta en el suelo y usa el cañón de treinta milímetros!"),
    ("radio_17_puma_acercando.wav", "ally", -2.3,
     "[excited, shouting] ¡Los tienes encima, a menos de sesenta metros! ¡No los dejes girar sin recibir fuego!"),
    ("radio_18_moto_av106.wav", "cmd", -2.9,
     "[urgent, shouting] ¡Acelera esa moto por la Avenida ciento seis! ¡Sigue las flechas del suelo, van girando hacia Calle Colón!"),
    ("radio_19_moto_cerca_callejon.wav", "ally", -2.2,
     "[urgent, shouting] ¡Están entrando al callejón sin salida por Calle Colón! ¡Casi los alcanzas, acelera al fondo!"),
    ("radio_20_bajar_moto_rpg.wav", "cmd", -2.7,
     "[urgent, shouting] ¡Bájate de la moto ahora y dispara el RPG-7 directo contra el vehículo acorralado!"),
    ("radio_21_trancado_1.wav", "ally", -2.2,
     "¡Ey! ¿Qué pasa, por qué no avanzas?! ¡Se te va la minivan, acelera!"),
    ("radio_22_trancado_2.wav", "cmd", -2.8,
     "¡Te están trancando el paso! ¡Pásales por encima, no frenes por nada!"),
    ("radio_23_lejos_minivan.wav", "ally", -2.3,
     "¡Nos estamos quedando atrás! ¡Pisa a fondo y no dejes de disparar!"),
    ("radio_24_caucho_impacto.wav", "ally", -2.1,
     "¡Le diste al caucho trasero! ¡Pierden el control, agárrate fuerte!"),
    ("radio_25_parque_profundo.wav", "cmd", -2.9,
     "¡Siguen zigzagueando por dentro del parque! ¡No sueltes esa punto cincuenta!"),
    ("radio_26_zona_residencial.wav", "cmd", -2.8,
     "¡Se metieron de lleno en la zona residencial! ¡Cuidado en las esquinas y dale duro con el cañón de treinta milímetros!"),
    ("radio_27_moto_laberinto.wav", "cmd", -2.8,
     "¡Acelera esa moto por las calles internas! ¡Sigue las flechas en el asfalto, ya los tienes encerrados!"),
    ("radio_28_callejon_trampa.wav", "ally", -2.2,
     "¡Se metieron en una calle bloqueada sin salida! ¡Casi los alcanzas, acelera al fondo!"),
    ("radio_29_ciudad_alerta.wav", "cmd", -2.8,
     "¡Siguen a toda velocidad por la avenida principal! ¡Mantén la punto cincuenta encima de esa minivan!"),
    ("radio_30_emboscada_pie.wav", "cmd", -2.9,
     "¡Atención! ¡Es una emboscada! ¡Bájate de la moto y sigue a pie, neutraliza a todos los hostiles!"),
    ("radio_31_rpg_escapa.wav", "ally", -2.1,
     "¡Todos abatidos! ¡Toma el lanzamisiles RPG, rápido, dispara que el vehículo se escapa!"),
    ("radio_32_vehiculo_relevo.wav", "cmd", -2.8,
     "¡Vehículo inutilizado! ¡Te ubicamos otro transporte justo adelante en la calle, súbete ya!"),
    ("radio_33_ruta_equivocada_1.wav", "cmd", -2.9,
     "¡Ey, te desviaste de la ruta! ¡Da la vuelta ahora y sigue las flechas luminosas en el asfalto!"),
    ("radio_34_ruta_equivocada_2.wav", "ally", -2.2,
     "¡Vas en sentido contrario, soldado! ¡Corrige el rumbo ya, el objetivo se te está alejando!"),
]

# Voces directas del avatar (SIN filtro de radio)
AVATAR_CLIPS = [
    ("avatar_f_graze_1.wav", "avatar_f", 2.0, "[startled, breathless] Damn!"),
    ("avatar_f_graze_2.wav", "avatar_f", 2.2, "[wincing, sharp gasp] Hell! That was close!"),
    ("avatar_f_graze_3.wav", "avatar_f", 1.8, "[tense, grunting] Damn it!"),
    ("avatar_f_despertar.wav", "avatar_f", 1.5, "[coughing slightly, determined, angry] Malditos... no se escaparán tan fácilmente."),
    ("avatar_m_graze_1.wav", "avatar_m", -2.5, "[startled, breathless] Damn!"),
    ("avatar_m_graze_2.wav", "avatar_m", -2.2, "[wincing, sharp gasp] Hell! That was close!"),
    ("avatar_m_graze_3.wav", "avatar_m", -2.6, "[tense, grunting] Damn it!"),
    ("avatar_m_despertar.wav", "avatar_m", -2.8, "[coughing slightly, determined, angry] Malditos... no se escaparán tan fácilmente."),
]


# Voz femenina de informe táctico (pantalla holográfica dentro de la Torre Central)
BRIEFING_CLIP = (
    "briefing_mision1.wav",
    "briefing_f",
    "[firm, focused] Atención, agente. Misión cero uno: Persecución en Maracay. "
    "Un escuadrón hostil acaba de huir en una minivan roja por la Avenida Bolívar. "
    "Al terminar este informe, sigue las flechas hacia la salida y aborda la tolva de la pickup aliada. "
    "Dispara sin descanso, esquiva las granadas en la vía y no los dejes escapar por el Parque Santos Michelena. "
    "¡Buena suerte!",
)

COPIADO_CLIPS = [
    ("avatar_f_copiado.wav", "avatar_f", 1.8, "[focused, confident] Copiado."),
    ("avatar_m_copiado.wav", "avatar_m", -2.4, "[focused, confident] Copiado."),
]


ALL_AVATAR_TEMPLATES = [
    ("copiado", "[focused, confident] Copiado."),
    ("graze_1", "[startled, breathless] ¡Damn!"),
    ("graze_2", "[wincing, sharp gasp] ¡Hell! ¡Eso estuvo cerca!"),
    ("graze_3", "[tense, grunting] ¡Damn it!"),
    ("despertar", "[coughing slightly, determined, angry] Malditos... no se escaparán tan fácilmente."),
    ("adrenalina", "¡Demonios! ¡Eso sí que es adrenalina!"),
]

ALL_AVATAR_CLIPS = [
    (f"avatar_{av_id}_{suffix}.wav", f"avatar_{av_id}", text)
    for av_id in range(7)
    for suffix, text in ALL_AVATAR_TEMPLATES
]


def apply_briefing_intercom(mono_voice: np.ndarray) -> np.ndarray:
    """Pulido sutil de intercomunicador holográfico con campanilla de apertura y tono de cierre."""
    voice = trim_silence_mono(mono_voice)
    if len(voice) < int(SR * 0.25):
        voice = mono_voice
    rms_v = float(np.sqrt(np.mean(voice ** 2)))
    if rms_v > 1e-7:
        voice = voice * (0.24 / rms_v)
    voice = dynamic_compress_soft(voice, thresh=0.25, ratio=2.4)
    voice = fft_bandpass(voice, low_hz=260.0, high_hz=6200.0, slope=2.4)
    voice = np.tanh(voice * 1.15) / np.tanh(1.15)

    # Campanilla sci-fi de dos tonos (660 Hz -> 990 Hz, 0.18s)
    ch_len = int(SR * 0.18)
    half = ch_len // 2
    t1 = np.arange(half) / SR
    t2 = np.arange(ch_len - half) / SR
    c1 = 0.22 * np.sin(2.0 * math.pi * 660.0 * t1) * np.minimum(1.0, t1 / 0.006) * np.exp(-t1 * 18.0)
    c2 = 0.22 * np.sin(2.0 * math.pi * 990.0 * t2) * np.minimum(1.0, t2 / 0.006) * np.exp(-t2 * 16.0)
    chime_open = np.concatenate([c1, c2])

    # Tono sutil de cierre (880 Hz, 0.10s)
    cl_len = int(SR * 0.10)
    tcl = np.arange(cl_len) / SR
    chime_close = 0.16 * np.sin(2.0 * math.pi * 880.0 * tcl) * np.minimum(1.0, tcl / 0.005) * np.exp(-tcl * 24.0)

    gap = np.zeros(int(SR * 0.08), dtype=np.float64)
    return np.concatenate([chime_open, gap, voice, gap, chime_close])


def strip_tags(text: str) -> str:
    return re.sub(r"\[[^\]]*\]\s*", "", text).strip()


def load_api_key(cli_key: str = "") -> str:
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


def soft_limit(sig: np.ndarray, ceiling: float) -> np.ndarray:
    knee = ceiling * 0.72
    mag = np.abs(sig)
    over = np.maximum(0.0, mag - knee)
    span = max(ceiling - knee, 1e-6)
    limited = np.where(mag <= knee, mag, knee + span * np.tanh(over / span))
    return np.sign(sig) * limited


def fft_bandpass(mono: np.ndarray, low_hz: float = None, high_hz: float = None, slope: float = 3.2) -> np.ndarray:
    n = len(mono)
    if n < 16:
        return mono
    spec = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    gain = np.ones_like(freqs)
    if low_hz is not None and low_hz > 0:
        ratio = np.where(freqs > 1e-6, low_hz / np.maximum(freqs, 1e-6), 1e6)
        gain *= 1.0 / np.sqrt(1.0 + np.power(ratio, 2.0 * slope))
        gain[0] = 0.0
    if high_hz is not None and high_hz < SR * 0.5:
        ratio = freqs / max(high_hz, 1.0)
        gain *= 1.0 / np.sqrt(1.0 + np.power(ratio, 2.0 * slope))
    return np.fft.irfft(spec * gain, n=n)


def resample_linear(mono: np.ndarray, src_sr: int, dst_sr: int) -> np.ndarray:
    if src_sr == dst_sr or len(mono) < 2:
        return mono.astype(np.float64)
    ratio = dst_sr / float(src_sr)
    out_len = max(2, int(round(len(mono) * ratio)))
    x_old = np.linspace(0.0, 1.0, len(mono), endpoint=False)
    x_new = np.linspace(0.0, 1.0, out_len, endpoint=False)
    return np.interp(x_new, x_old, mono).astype(np.float64)


def pitch_shift_speed(mono: np.ndarray, semitones: float) -> np.ndarray:
    if abs(semitones) < 0.05 or len(mono) < 16:
        return mono
    factor = 2.0 ** (semitones / 12.0)
    new_len = max(16, int(round(len(mono) / factor)))
    x_old = np.linspace(0.0, 1.0, len(mono), endpoint=False)
    x_new = np.linspace(0.0, 1.0, new_len, endpoint=False)
    return np.interp(x_new, x_old, mono).astype(np.float64)


def trim_silence_mono(mono: np.ndarray, thresh_ratio: float = 0.025, pad_s: float = 0.04) -> np.ndarray:
    peak = float(np.max(np.abs(mono))) if len(mono) else 0.0
    if peak < 1e-6:
        return mono
    idx = np.where(np.abs(mono) >= peak * thresh_ratio)[0]
    if len(idx) == 0:
        return mono
    pad = int(SR * pad_s)
    return mono[max(0, int(idx[0]) - pad): min(len(mono), int(idx[-1]) + pad)]


def trim_silence_stereo(stereo: np.ndarray, thresh_ratio: float = 0.02, pad_end_s: float = 0.14) -> np.ndarray:
    mono = np.mean(stereo, axis=1)
    peak = float(np.max(np.abs(mono))) if len(mono) else 0.0
    if peak < 1e-6:
        return stereo
    idx = np.where(np.abs(mono) >= peak * thresh_ratio)[0]
    if len(idx) == 0:
        return stereo
    i0 = max(0, int(idx[0]) - int(SR * 0.015))
    i1 = min(len(stereo), int(idx[-1]) + int(SR * pad_end_s))
    if i1 - i0 < int(SR * 0.15):
        return stereo
    return stereo[i0:i1].copy()


def normalize_and_save(path: str, stereo: np.ndarray, target_rms_dbfs: float = -11.0, ceiling_dbfs: float = -0.9):
    sig = np.array(stereo, dtype=np.float64, copy=True)
    if sig.ndim == 1:
        sig = np.column_stack((sig, sig))
    sig -= np.mean(sig, axis=0, keepdims=True)
    mono = np.mean(sig, axis=1)
    rms = float(np.sqrt(np.mean(mono ** 2)))
    if rms > 1e-7:
        target_rms = 10.0 ** (target_rms_dbfs / 20.0)
        sig *= min(target_rms / rms, 28.0)
    ceiling = 10.0 ** (ceiling_dbfs / 20.0)
    sig = soft_limit(sig, ceiling)
    pcm = np.round(np.clip(sig, -1.0, 1.0) * 32767.0).astype(np.int16)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    dur = len(pcm) / SR
    print(f"  [OK] {os.path.basename(path):34s} | {dur:4.2f}s | {os.path.getsize(path)/1024:6.1f} KB", flush=True)


def dynamic_compress_soft(mono: np.ndarray, thresh: float = 0.22, ratio: float = 3.2) -> np.ndarray:
    """Compresor RMS suave para igualar gritos y frases tensas como un limiter de radio militar real."""
    win = max(1, int(SR * 0.018))
    kernel = np.ones(win, dtype=np.float64) / win
    env = np.sqrt(np.convolve(mono * mono, kernel, mode="same") + 1e-10)
    gain = np.where(env > thresh, ((thresh + (env - thresh) / ratio) / env), 1.0)
    return mono * gain


def apply_military_radio_filter(mono_voice: np.ndarray, seed: int = 1) -> np.ndarray:
    rng = np.random.default_rng(seed)
    voice = trim_silence_mono(mono_voice)
    if len(voice) < int(SR * 0.15):
        voice = mono_voice

    rms_v = float(np.sqrt(np.mean(voice ** 2)))
    if rms_v > 1e-7:
        voice = voice * (0.23 / rms_v)

    # 1. Compresión suave + pasa-banda PRC-152 (340 Hz - 3300 Hz)
    voice = dynamic_compress_soft(voice, thresh=0.22, ratio=3.0)
    voice = fft_bandpass(voice, low_hz=340.0, high_hz=3300.0, slope=3.2)

    # 2. Saturación analógica cálida moderada (preserva emoción real de ElevenLabs)
    voice = np.tanh(voice * 1.9) / np.tanh(1.9)
    voice = fft_bandpass(voice, low_hz=330.0, high_hz=3380.0, slope=2.4)

    # 3. Cama ligera de estática VHF + micro-crujidos aleatorios de señal en movimiento
    hiss = rng.standard_normal(len(voice))
    hiss = fft_bandpass(hiss, low_hz=950.0, high_hz=3400.0, slope=2.0)
    hiss *= (0.013 / max(float(np.std(hiss)), 1e-6))

    crackle = np.zeros(len(voice), dtype=np.float64)
    n_pops = max(2, int(len(voice) / (SR * 0.85)))
    for _ in range(n_pops):
        pos = int(rng.integers(0, max(1, len(voice) - int(SR * 0.015))))
        plen = int(rng.integers(int(SR * 0.002), int(SR * 0.010)))
        burst = rng.standard_normal(plen) * np.exp(-np.arange(plen) / max(1.0, plen * 0.35))
        crackle[pos:pos + plen] += burst * float(rng.uniform(0.025, 0.065))
    crackle = fft_bandpass(crackle, low_hz=1100.0, high_hz=3600.0, slope=2.0)

    # 4. Clic real de apertura squelch al principio
    sq_open_len = int(SR * 0.048)
    t_op = np.arange(sq_open_len) / SR
    sq_open = rng.standard_normal(sq_open_len)
    sq_open = fft_bandpass(sq_open, low_hz=800.0, high_hz=3500.0, slope=2.0)
    sq_open *= (0.15 * np.exp(-t_op * 48.0)) / max(float(np.std(sq_open)), 1e-6)
    sq_open += 0.08 * np.sin(2.0 * math.pi * 1620.0 * t_op) * np.exp(-t_op * 85.0)

    # 5. Roger beep táctico corto (1180 Hz, 55 ms) + ráfaga de cierre squelch
    rb_len = int(SR * 0.055)
    t_rb = np.arange(rb_len) / SR
    env_rb = np.minimum(1.0, t_rb / 0.004) * np.minimum(1.0, (0.055 - t_rb) / 0.007)
    roger = 0.21 * np.sin(2.0 * math.pi * 1180.0 * t_rb) * env_rb

    sq_close_len = int(SR * 0.072)
    t_cl = np.arange(sq_close_len) / SR
    sq_close = rng.standard_normal(sq_close_len)
    sq_close = fft_bandpass(sq_close, low_hz=850.0, high_hz=3600.0, slope=2.0)
    sq_close *= (0.11 * np.exp(-t_cl * 30.0)) / max(float(np.std(sq_close)), 1e-6)

    gap = np.zeros(int(SR * 0.032), dtype=np.float64)
    body = voice + hiss + crackle
    return np.concatenate([sq_open, gap, body, gap, roger, np.zeros(int(SR * 0.014)), sq_close])


def read_wav_mono(path: str) -> np.ndarray:
    with wave.open(path, "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        raw = wf.readframes(wf.getnframes())
    if sw == 2:
        arr = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    elif sw == 1:
        arr = (np.frombuffer(raw, dtype=np.uint8).astype(np.float64) - 128.0) / 128.0
    else:
        arr = np.frombuffer(raw, dtype=np.int32).astype(np.float64) / 2147483648.0
    if ch > 1:
        arr = arr.reshape(-1, ch).mean(axis=1)
    return resample_linear(arr, sr, SR)


def synthesize_sapi_wav(text: str, out_wav: str, rate: int = 1) -> bool:
    escaped = strip_tags(text).replace("'", "''")
    ps_out = out_wav.replace("'", "''")
    cmd = (
        "Add-Type -AssemblyName System.Speech; "
        "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; "
        "$v = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'es*' } | Select-Object -First 1; "
        "if ($v) { $s.SelectVoice($v.VoiceInfo.Name) }; "
        f"$s.Rate = {rate}; "
        f"$s.SetOutputToWaveFile('{ps_out}'); "
        f"$s.Speak('{escaped}'); "
        "$s.Dispose();"
    )
    res = subprocess.run(["powershell", "-NoProfile", "-Command", cmd], capture_output=True, text=True)
    return res.returncode == 0 and os.path.isfile(out_wav) and os.path.getsize(out_wav) > 1000


def elevenlabs_tts_once(api_key: str, voice_id: str, model_id: str, text: str) -> np.ndarray:
    # Starter tier soporta pcm_24000 (lossless, 12 kHz bandwidth — sobrado para radio VHF 340-3300 Hz)
    tts_sr = 24000
    url = f"https://api.elevenlabs.io/v1/text-to-speech/{voice_id}?output_format=pcm_{tts_sr}"
    voice_settings = {
        "stability": 0.35 if model_id == "eleven_v3" else 0.40,
        "similarity_boost": 0.80,
    }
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
        headers={"xi-api-key": api_key, "Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        raw = resp.read()
    arr = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    if len(arr) < tts_sr // 4:
        raise RuntimeError("Respuesta vacía de ElevenLabs TTS")
    return resample_linear(arr, tts_sr, SR)


def elevenlabs_tts_smart(api_key: str, role: str, text_v3: str, resolved_voices: dict) -> tuple[np.ndarray, str]:
    """Intenta voces preferidas y eleven_v3 (con tags); cae a eleven_multilingual_v2 si alguna voz/modelo falla."""
    candidates = [resolved_voices[role]] if role in resolved_voices else list(VOICE_CANDIDATES[role])
    last_err = None
    for vid in candidates:
        for model_id in ("eleven_v3", "eleven_multilingual_v2"):
            txt = text_v3 if model_id == "eleven_v3" else strip_tags(text_v3)
            try:
                audio = elevenlabs_tts_once(api_key, vid, model_id, txt)
                resolved_voices[role] = vid
                return audio, f"{vid[:6]}:{model_id}"
            except urllib.error.HTTPError as he:
                body = he.read().decode("utf-8", errors="ignore")[:180]
                last_err = f"HTTP {he.code} {body}"
                # Si la voz no está en la cuenta (404/403), saltar directo a la siguiente voz
                if he.code in (403, 404) or "voice_not_found" in body or "not_found" in body:
                    break
            except Exception as exc:
                last_err = str(exc)
    raise RuntimeError(last_err or "No se pudo generar TTS en ElevenLabs")


def elevenlabs_sfx(api_key: str, prompt: str, duration_s: float, prompt_influence: float = 0.60) -> np.ndarray:
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_44100"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": prompt_influence,
    }).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=payload,
        headers={"xi-api-key": api_key, "Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        raw = resp.read()
    arr = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    expected_mono = int(round(duration_s * SR))
    if len(arr) >= int(expected_mono * 1.45) and (len(arr) % 2 == 0):
        return arr.reshape(-1, 2)
    return np.column_stack((arr, arr))


def synth_sfx_tinnitus_base(dur: float = 5.8) -> np.ndarray:
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(101)
    env_ring = np.minimum(1.0, t / 0.04) * np.exp(-t * 0.48)
    f1 = 6350.0 + 18.0 * np.sin(2.0 * math.pi * 0.45 * t)
    ph1 = 2.0 * math.pi * np.cumsum(f1) / SR
    ring = 0.56 * np.sin(ph1) + 0.20 * np.sin(2.0 * math.pi * 4120.0 * t)
    ring *= env_ring

    beat = (np.maximum(0.0, np.sin(2.0 * math.pi * 1.15 * t)) ** 6) * np.exp(-t * 0.42)
    thump = 0.34 * np.sin(2.0 * math.pi * 56.0 * t) * beat

    muffled = fft_bandpass(rng.standard_normal(n), low_hz=45.0, high_hz=260.0, slope=2.5)
    muffled = (muffled / max(float(np.std(muffled)), 1e-6)) * 0.12 * np.exp(-t * 0.45)
    return np.column_stack((ring * 0.96 + thump + muffled, ring + thump + muffled))


def blend_tinnitus_with_elevenlabs(el_stereo: np.ndarray) -> np.ndarray:
    """Combina el estruendo/conmoción apagado de ElevenLabs con un pitido realista agudo de oído (6350 Hz)."""
    dur = 5.8
    n = int(SR * dur)
    base = synth_sfx_tinnitus_base(dur)
    # Alinear duración de la capa ElevenLabs y filtrarla grave/apagada para efecto post-explosión bajo el agua
    el_m = np.mean(el_stereo, axis=1)
    if len(el_m) < n:
        el_m = np.pad(el_m, (0, n - len(el_m)))
    else:
        el_m = el_m[:n]
    el_lpf = fft_bandpass(el_m, low_hz=35.0, high_hz=900.0, slope=2.5)
    rms_e = float(np.sqrt(np.mean(el_lpf ** 2)))
    if rms_e > 1e-6:
        el_lpf *= (0.24 / rms_e)
    t = np.arange(n, dtype=np.float64) / SR
    el_lpf *= np.exp(-t * 0.35)
    return base * 0.78 + np.column_stack((el_lpf, el_lpf)) * 0.62


def synth_sfx_slowmo_in() -> np.ndarray:
    dur = 1.15
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(202)
    freq = 150.0 * ((32.0 / 150.0) ** (t / dur))
    ph = 2.0 * math.pi * np.cumsum(freq) / SR
    sub = 0.85 * np.sin(ph) * np.minimum(1.0, t / 0.03) * np.exp(-t * 2.1)
    whoosh = fft_bandpass(rng.standard_normal(n), low_hz=120.0, high_hz=900.0, slope=2.2)
    whoosh = (whoosh / max(float(np.std(whoosh)), 1e-6)) * 0.28 * np.exp(-t * 2.6)
    s = np.tanh((sub + whoosh) * 1.35)
    return np.column_stack((s, s))


def synth_sfx_slowmo_out() -> np.ndarray:
    dur = 0.65
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(203)
    freq = 48.0 * ((240.0 / 48.0) ** (t / dur))
    ph = 2.0 * math.pi * np.cumsum(freq) / SR
    rise = 0.55 * np.sin(ph) * np.sin((t / dur) * math.pi)
    air = fft_bandpass(rng.standard_normal(n), low_hz=300.0, high_hz=2600.0, slope=2.0)
    air = (air / max(float(np.std(air)), 1e-6)) * 0.25 * (t / dur) * np.exp(-(dur - t) * 5.0)
    s = rise + air
    return np.column_stack((s, s))


def synth_sfx_puma_autocannon() -> np.ndarray:
    dur = 0.35
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(304)
    f_body = 190.0 * np.exp(-t * 28.0) + 52.0
    punch = 0.90 * np.sin(2.0 * math.pi * np.cumsum(f_body) / SR) * np.exp(-t * 16.0)
    crack = fft_bandpass(rng.standard_normal(n), low_hz=900.0, high_hz=5800.0, slope=1.8)
    crack = (crack / max(float(np.std(crack)), 1e-6)) * 0.72 * np.exp(-t * 32.0)
    s = np.tanh((punch + crack) * 1.65)
    return np.column_stack((s, s * 0.98))


def synth_sfx_puma_flip_crash() -> np.ndarray:
    dur = 2.3
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(405)
    f_hit = 120.0 * np.exp(-t * 10.0) + 36.0
    hit = 1.0 * np.sin(2.0 * math.pi * np.cumsum(f_hit) / SR) * np.exp(-t * 4.5)
    crunch = fft_bandpass(rng.standard_normal(n), low_hz=260.0, high_hz=3200.0, slope=1.8)
    crunch = (crunch / max(float(np.std(crunch)), 1e-6)) * 0.75 * np.exp(-t * 3.8)
    s = np.tanh((hit + crunch) * 1.55)
    return np.column_stack((s, s * 0.95))


def synth_sfx_radio_squelch() -> np.ndarray:
    dur = 0.22
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(506)
    beep = 0.45 * np.sin(2.0 * math.pi * 1240.0 * t) * np.exp(-t * 18.0)
    noise = fft_bandpass(rng.standard_normal(n), low_hz=850.0, high_hz=3300.0, slope=2.0)
    noise = (noise / max(float(np.std(noise)), 1e-6)) * 0.22 * np.exp(-t * 22.0)
    s = beep + noise
    return np.column_stack((s, s))


def synth_sfx_bala_roce() -> np.ndarray:
    dur = 0.85
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(607)
    # Supersonic doppler crack + close air whiz
    f_zip = 2600.0 * np.exp(-t * 9.5) + 420.0
    zip_wave = 0.45 * np.sin(2.0 * math.pi * np.cumsum(f_zip) / SR) * np.exp(-((t - 0.16) ** 2) / 0.008)
    whiz = fft_bandpass(rng.standard_normal(n), low_hz=1200.0, high_hz=7200.0, slope=2.0)
    whiz = (whiz / max(float(np.std(whiz)), 1e-6)) * 0.65 * np.exp(-((t - 0.18) ** 2) / 0.015)
    crack = fft_bandpass(rng.standard_normal(n), low_hz=1800.0, high_hz=9000.0, slope=1.8)
    crack = (crack / max(float(np.std(crack)), 1e-6)) * 0.85 * np.exp(-t * 28.0)
    s = np.tanh((zip_wave + whiz + crack) * 1.4)
    return np.column_stack((s, s * 0.94))


def apply_avatar_voice_eq(mono_voice: np.ndarray) -> np.ndarray:
    voice = trim_silence_mono(mono_voice)
    if len(voice) < int(SR * 0.12):
        voice = mono_voice
    rms_v = float(np.sqrt(np.mean(voice ** 2)))
    if rms_v > 1e-7:
        voice = voice * (0.24 / rms_v)
    voice = dynamic_compress_soft(voice, thresh=0.28, ratio=2.2)
    voice = fft_bandpass(voice, low_hz=85.0, high_hz=11500.0, slope=2.0)
    return voice


def main():
    parser = argparse.ArgumentParser(description="Genera los WAV de radio, voces de avatar y SFX para Misión 01")
    parser.add_argument("--api-key", default="", help="ElevenLabs API Key")
    parser.add_argument("--elevenlabs", action="store_true", help="Generar voces y SFX vía ElevenLabs API")
    parser.add_argument("--tts-only", action="store_true", help="Regenerar únicamente las transmisiones de radio TTS")
    parser.add_argument("--only-missing", action="store_true", help="Generar únicamente los archivos de RADIO_CLIPS que no existan aún en assets/audio/mision1/")
    parser.add_argument("--avatar-only", action="store_true", help="Generar únicamente las 8 voces de avatar + radio_14_granada + mision_bala_roce (preserva los 19 WAVs existentes)")
    parser.add_argument("--briefing-only", action="store_true", help="Generar únicamente briefing_mision1.wav vía ElevenLabs (preserva los 29 WAVs existentes)")
    parser.add_argument("--all-avatars", action="store_true", help="Regenerar briefing_mision1.wav (Mónica/Alice) + 35 WAVs únicos (1 voz propia por avatar 0..6) y limpiar avatar_f_/avatar_m_")
    parser.add_argument("--from-dir", default="", help="Carpeta con archivos radio_*.wav locales para aplicar filtro de radio")
    args = parser.parse_args()

    os.makedirs(OUT_DIR, exist_ok=True)
    api_key = load_api_key(args.api_key) if (args.elevenlabs or args.api_key) else ""

    print("=== GENERADOR DE AUDIOS MISIÓN 01 (MODO CINEMATOGRÁFICO) ===", flush=True)
    print(f"Destino: {OUT_DIR}", flush=True)
    if args.briefing_only:
        print("Modo: Solo briefing_mision1.wav (voz limpia intercomunicador holográfico)", flush=True)
    elif args.avatar_only:
        print("Modo: Solo lote nuevo (8 voces avatar SIN filtro radio + radio_14_granada + mision_bala_roce)", flush=True)
    elif args.from_dir:
        print(f"Modo: Filtro de radio sobre audios existentes en {args.from_dir}", flush=True)
    elif api_key:
        print("Modo: ElevenLabs API (eleven_v3 + fallback multilingual_v2) + Filtro Radio PRC-152 DSP + Sound Generation SFX", flush=True)
    else:
        print("Modo: Fallback Windows SAPI (sin ELEVENLABS_API_KEY)", flush=True)

    resolved_voices = {}
    el_tts_ok = 0
    el_avatar_ok = 0
    el_sfx_ok = 0

    with tempfile.TemporaryDirectory() as tmpdir:
        if args.all_avatars:
            if not api_key:
                print("  [ERR] Falta ELEVENLABS_API_KEY", file=sys.stderr)
                sys.exit(1)
            # 1. Regenerar briefing femenino HQ (totalmente distinto a los 7 avatares)
            fname, role, text = BRIEFING_CLIP
            out_path = os.path.join(OUT_DIR, fname)
            try:
                mono_raw, tag = elevenlabs_tts_smart(api_key, role, text, resolved_voices)
                print(f"  [EL-BRIEFING] {fname} ({tag})", flush=True)
            except Exception as exc:
                print(f"  [EL-ERR] {fname}: {exc}", file=sys.stderr)
                sys.exit(1)
            polished = apply_briefing_intercom(mono_raw)
            normalize_and_save(out_path, polished, target_rms_dbfs=-10.2, ceiling_dbfs=-0.9)

            # 2. Generar las 35 voces únicas (5 clips x 7 avatares, SIN filtro de radio/intercom)
            ok_av = 0
            for c_fname, c_role, c_text in ALL_AVATAR_CLIPS:
                c_out = os.path.join(OUT_DIR, c_fname)
                try:
                    c_raw, c_tag = elevenlabs_tts_smart(api_key, c_role, c_text, resolved_voices)
                    ok_av += 1
                    print(f"  [EL-AVATAR] {c_fname:24s} ({c_tag})", flush=True)
                except Exception as exc:
                    print(f"  [EL-ERR] {c_fname}: {exc}", file=sys.stderr)
                    sys.exit(1)
                c_clean = apply_avatar_voice_eq(c_raw)
                normalize_and_save(c_out, c_clean, target_rms_dbfs=-10.2, ceiling_dbfs=-0.9)

            # 3. Limpiar archivos obsoletos avatar_f_* y avatar_m_* (y sus .import)
            eliminados = 0
            for fn in list(os.listdir(OUT_DIR)):
                if fn.startswith("avatar_f_") or fn.startswith("avatar_m_"):
                    try:
                        os.remove(os.path.join(OUT_DIR, fn))
                        eliminados += 1
                    except OSError:
                        pass

            usados = sorted({v[:6] for k, v in resolved_voices.items() if k == "briefing_f" or k.startswith("avatar_")})
            print(f"=== LISTO | EL-BRIEFING=1/1 | EL-AVATARS={ok_av}/{len(ALL_AVATAR_CLIPS)} | VOCES_DISTINTAS={len(usados)} {usados} | LIMPIADOS={eliminados} ===", flush=True)
            return

        if args.briefing_only:
            if not api_key:
                print("  [ERR] Falta ELEVENLABS_API_KEY", file=sys.stderr)
                sys.exit(1)
            fname, role, text = BRIEFING_CLIP
            out_path = os.path.join(OUT_DIR, fname)
            try:
                mono_raw, tag = elevenlabs_tts_smart(api_key, role, text, resolved_voices)
                print(f"  [EL-BRIEFING-F] {fname} ({tag})", flush=True)
            except Exception as exc:
                print(f"  [EL-ERR] {fname}: {exc}", file=sys.stderr)
                sys.exit(1)
            polished = apply_briefing_intercom(mono_raw)
            normalize_and_save(out_path, polished, target_rms_dbfs=-10.2, ceiling_dbfs=-0.9)

            for c_fname, c_role, _, c_text in COPIADO_CLIPS:
                c_out = os.path.join(OUT_DIR, c_fname)
                try:
                    c_raw, c_tag = elevenlabs_tts_smart(api_key, c_role, c_text, resolved_voices)
                    print(f"  [EL-COPIADO] {c_fname} ({c_tag})", flush=True)
                except Exception as exc:
                    print(f"  [EL-ERR] {c_fname}: {exc}", file=sys.stderr)
                    sys.exit(1)
                c_clean = apply_avatar_voice_eq(c_raw)
                normalize_and_save(c_out, c_clean, target_rms_dbfs=-10.2, ceiling_dbfs=-0.9)

            print("=== BRIEFING FEMENINO + COPIADO (F/M) GENERADOS OK ===", flush=True)
            return

        if args.avatar_only:
            # 1. 8 voces directas de avatar (sin filtro de radio)
            for i, (fname, role, semi, text) in enumerate(AVATAR_CLIPS, start=1):
                out_path = os.path.join(OUT_DIR, fname)
                mono_raw = None
                if api_key:
                    try:
                        mono_raw, tag = elevenlabs_tts_smart(api_key, role, text, resolved_voices)
                        el_avatar_ok += 1
                        print(f"  [EL-AVATAR] {fname} ({tag})", flush=True)
                    except Exception as exc:
                        print(f"  [EL-ERR] {fname}: {exc}", flush=True)
                if mono_raw is None:
                    print(f"  [ERR] No se pudo generar {fname} vía ElevenLabs", file=sys.stderr)
                    sys.exit(1)
                clean = apply_avatar_voice_eq(mono_raw)
                normalize_and_save(out_path, clean, target_rms_dbfs=-10.5, ceiling_dbfs=-0.9)

            # 2. radio_14_granada.wav (con filtro radio PRC-152)
            gran_clip = [c for c in RADIO_CLIPS if c[0] == "radio_14_granada.wav"]
            for i, (fname, role, semi, text) in enumerate(gran_clip, start=14):
                out_path = os.path.join(OUT_DIR, fname)
                mono_raw = None
                if api_key:
                    try:
                        mono_raw, tag = elevenlabs_tts_smart(api_key, role, text, resolved_voices)
                        el_tts_ok += 1
                        print(f"  [EL-RADIO] {fname} ({tag})", flush=True)
                    except Exception as exc:
                        print(f"  [EL-ERR] {fname}: {exc}", flush=True)
                if mono_raw is None:
                    print(f"  [ERR] No se pudo generar {fname} vía ElevenLabs", file=sys.stderr)
                    sys.exit(1)
                filtered = apply_military_radio_filter(mono_raw, seed=700 + i)
                normalize_and_save(out_path, filtered, target_rms_dbfs=-11.2, ceiling_dbfs=-0.9)

            # 3. mision_bala_roce.wav (ElevenLabs Sound Generation API)
            out_sfx = os.path.join(OUT_DIR, "mision_bala_roce.wav")
            stereo_sfx = None
            if api_key:
                try:
                    el_st = elevenlabs_sfx(
                        api_key,
                        "Supersonic rifle bullet whizzing dangerously close past ear in dramatic slow motion, sharp air crack and doppler zip with slight flesh graze sting, immediate start",
                        0.85,
                        prompt_influence=0.65,
                    )
                    stereo_sfx = trim_silence_stereo(el_st)
                    el_sfx_ok += 1
                    print("  [EL-SFX] mision_bala_roce.wav", flush=True)
                except Exception as exc:
                    print(f"  [EL-ERR] mision_bala_roce.wav: {exc}", flush=True)
            if stereo_sfx is None:
                print("  [ERR] No se pudo generar mision_bala_roce.wav vía ElevenLabs", file=sys.stderr)
                sys.exit(1)
            normalize_and_save(out_sfx, stereo_sfx, target_rms_dbfs=-9.5, ceiling_dbfs=-0.9)
            print(f"=== LOTE AVATAR/GRANADA COMPLETADO | EL-AVATAR={el_avatar_ok}/{len(AVATAR_CLIPS)} | EL-RADIO={el_tts_ok}/1 | EL-SFX={el_sfx_ok}/1 ===", flush=True)
            return

        generados_missing = 0
        for i, (fname, role, semi, text) in enumerate(RADIO_CLIPS, start=1):
            out_path = os.path.join(OUT_DIR, fname)
            if args.only_missing and os.path.isfile(out_path) and os.path.getsize(out_path) > 4096:
                continue
            generados_missing += 1
            mono_raw = None

            if args.from_dir:
                cand = os.path.join(args.from_dir, fname)
                if os.path.isfile(cand):
                    mono_raw = read_wav_mono(cand)

            if mono_raw is None and api_key:
                try:
                    mono_raw, tag = elevenlabs_tts_smart(api_key, role, text, resolved_voices)
                    el_tts_ok += 1
                    print(f"  [EL-TTS] {fname} ({tag})", flush=True)
                except Exception as exc:
                    print(f"  [EL-WARN] {fname}: {exc} -> usando fallback SAPI", flush=True)

            if mono_raw is None:
                raw_sapi = os.path.join(tmpdir, f"sapi_{i}.wav")
                if not synthesize_sapi_wav(text, raw_sapi, rate=1):
                    print(f"  [ERR] Falló SAPI en {fname}", file=sys.stderr)
                    sys.exit(1)
                mono_raw = pitch_shift_speed(read_wav_mono(raw_sapi), semi)

            filtered = apply_military_radio_filter(mono_raw, seed=700 + i)
            normalize_and_save(out_path, filtered, target_rms_dbfs=-11.2, ceiling_dbfs=-0.9)

    if args.only_missing:
        av_creados = 0
        if api_key:
            for c_fname, c_role, c_text in ALL_AVATAR_CLIPS:
                c_out = os.path.join(OUT_DIR, c_fname)
                if os.path.isfile(c_out) and os.path.getsize(c_out) > 4096:
                    continue
                try:
                    c_raw, c_tag = elevenlabs_tts_smart(api_key, c_role, c_text, resolved_voices)
                    if c_role == "avatar_0":
                        # Aceleración sutil natural para voz adolescente ágil (Carito) sin sonar robotizada
                        c_raw = pitch_shift_speed(c_raw, 1.35)
                    c_clean = apply_avatar_voice_eq(c_raw)
                    normalize_and_save(c_out, c_clean, target_rms_dbfs=-10.2, ceiling_dbfs=-0.9)
                    av_creados += 1
                    print(f"  [EL-AVATAR-MISS] {c_fname:28s} ({c_tag})", flush=True)
                except Exception as exc:
                    print(f"  [EL-WARN] {c_fname}: {exc}", flush=True)
        print(f"=== GENERACIÓN FALTANTES COMPLETADA | Radios={generados_missing} | Avatars={av_creados} | EL-TTS={el_tts_ok}/{generados_missing} ===", flush=True)
        return

    if args.tts_only:
        print(f"=== GENERACIÓN TTS COMPLETADA | EL-TTS={el_tts_ok}/{len(RADIO_CLIPS)} (SFX preservados) ===", flush=True)
        return

    sfx_defs = [
        ("mision_tinnitus_pitido.wav", synth_sfx_tinnitus_base,
         "Realistic muffled post-explosion shockwave ringing silence after a violent car crash, deep underwater low heartbeat pulse fading slowly", 5.8, -12.5, True),
        ("mision_slowmo_in.wav", synth_sfx_slowmo_in,
         "Cinematic action movie slow motion time warp deep sub-bass drop whoosh slowing down, Hollywood blockbuster sound effect, immediate start", 1.3, -10.5, False),
        ("mision_slowmo_out.wav", synth_sfx_slowmo_out,
         "Cinematic action movie reverse whoosh ramping back up from slow motion to normal speed, crisp air suction transition, immediate start", 0.8, -11.5, False),
        ("puma_autocannon_30mm.wav", synth_sfx_puma_autocannon,
         "Single realistic heavy 30mm military IFV autocannon gunshot outdoors on an asphalt city street, sharp punchy blast and metallic bolt clack, immediate start, no loop", 0.6, -9.5, False),
        ("puma_flip_crash.wav", synth_sfx_puma_flip_crash,
         "Massive realistic armored military vehicle slammed broadside by a heavy battle tank, violent metal crunch impact rolling over and scraping steel across asphalt road, immediate start", 2.6, -9.8, False),
        ("radio_squelch_click.wav", synth_sfx_radio_squelch,
         "Crisp realistic military tactical walkie-talkie VHF push-to-talk squelch static click and short Roger beep, immediate start", 0.5, -13.0, False),
    ]

    for fname, synth_fn, prompt, dur_s, rms_db, is_tinnitus in sfx_defs:
        out_path = os.path.join(OUT_DIR, fname)
        stereo = None
        if api_key:
            try:
                el_st = elevenlabs_sfx(api_key, prompt, dur_s, prompt_influence=0.60)
                if is_tinnitus:
                    stereo = blend_tinnitus_with_elevenlabs(el_st)
                else:
                    stereo = trim_silence_stereo(el_st)
                el_sfx_ok += 1
                print(f"  [EL-SFX] {fname}", flush=True)
            except Exception as exc:
                print(f"  [EL-WARN] {fname}: {exc} -> usando síntesis NumPy", flush=True)
        if stereo is None:
            stereo = synth_fn()
        normalize_and_save(out_path, stereo, target_rms_dbfs=rms_db, ceiling_dbfs=-0.9)

    print(f"=== GENERACIÓN COMPLETADA | EL-TTS={el_tts_ok}/{len(RADIO_CLIPS)} | EL-SFX={el_sfx_ok}/{len(sfx_defs)} ===", flush=True)


if __name__ == "__main__":
    main()

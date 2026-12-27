#!/usr/bin/env python3
"""
Generador y masterizador de sonidos cinematográficos y voces de alerta civil
para Desastres Extremos de Maracay Destructible (Sector 5) vía ElevenLabs API:
  - Sound Generation API: sirenas, terremoto, tierra abriéndose, meteorito (caída e impacto),
    incendios urbanos, eclipse solar total y caos frenético de multitud.
  - TTS API (eleven_v3 con fallback eleven_multilingual_v2) + filtro de megáfono / alerta civil.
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
OUT_DIR = os.path.join(PROJECT_DIR, "assets", "audio", "desastres")

# (archivo, duracion_s, es_loop, rms_dbfs, ceiling_dbfs, prompt_elevenlabs)
SFX_CLIPS = [
    (
        "desastre_sirena_alerta.wav",
        6.0,
        True,
        -11.5,
        -1.0,
        "Loud eerie civil defense air raid emergency disaster warning siren wailing rising and falling echoing across city streets, urgent apocalyptic atmosphere, continuous tone, no speech",
    ),
    (
        "desastre_terremoto_loop.wav",
        7.0,
        True,
        -10.5,
        -0.8,
        "Massive magnitude 8.5 earthquake deep tectonic earth sub-bass rumble, violent ground shaking, grinding rock plates, cracking concrete and rattling buildings, continuous rumbling chaos",
    ),
    (
        "desastre_grieta_tierra.wav",
        4.2,
        False,
        -10.0,
        -0.6,
        "Terrifying giant earth chasm fissure ripping open in city street, tearing asphalt, cracking bedrock, massive landslide of concrete rubble and cars collapsing deep into underground abyss, immediate start",
    ),
    (
        "desastre_meteorito_caida.wav",
        5.5,
        False,
        -10.5,
        -0.8,
        "Colossal giant meteorite screaming through Earth atmosphere, roaring hypersonic plasma fireball whoosh, intense tearing air turbulence and rising doppler shriek descending from sky, no silence",
    ),
    (
        "desastre_meteorito_impacto.wav",
        7.0,
        False,
        -9.5,
        -0.5,
        "Cataclysmic giant asteroid meteor impact explosion hitting a city, earth-shattering sub-bass boom, massive supersonic shockwave blast wave, crumbling buildings and flying fiery debris, immediate impact",
    ),
    (
        "desastre_incendio_loop.wav",
        6.0,
        True,
        -12.5,
        -1.2,
        "Intense roaring urban wildfire flames engulfing city buildings and cars, loud crackling fire, snapping timber and rushing hot wind draft, continuous steady fire loop",
    ),
    (
        "desastre_eclipse_ambiente.wav",
        7.0,
        True,
        -14.5,
        -1.8,
        "Eerie total solar eclipse atmosphere in a tropical city, sudden ominous hush, chilly wind blowing gently, night crickets suddenly starting to chirp in daytime, cinematic low cosmic drone",
    ),
    (
        "desastre_caos_multitud_1.wav",
        5.5,
        False,
        -11.5,
        -1.0,
        "Frantic terrified city crowd of men and women screaming in pure panic and desperation during an earthquake and disaster, chaotic running footsteps on asphalt, car alarms blaring in background",
    ),
    (
        "desastre_caos_multitud_2.wav",
        5.5,
        False,
        -11.5,
        -1.0,
        "Chaotic desperate people shouting and screaming in fear fleeing through city streets during an apocalyptic catastrophe, panicked cries, glass breaking and distant sirens",
    ),
    (
        "desastre_transformador_arco.wav",
        2.8,
        False,
        -10.2,
        -0.7,
        "Violent high-voltage electrical power line transformer exploding after lightning strike, loud crackling electric blue plasma arc buzz, sizzling snapped power cables and heavy metallic boom, immediate start",
    ),
]

# Voces de Alerta Civil en español (ElevenLabs TTS + filtro megáfono/radio de emergencia)
VOICE_CANDIDATES = [
    "pNInz6obpgDQGcFmaJgB",  # Adam (deep authoritative)
    "IKne3meq5aSn9XLyUdCD",  # Charlie (tactical deep)
    "EXAVITQu4vr4xnSDxMaL",  # Sarah (clear urgent female)
]

VOICE_CLIPS = [
    (
        "desastre_voz_meteorito.wav",
        "[urgent, dramatic] ¡Atención Maracay! ¡Alerta roja de Defensa Civil! ¡Se ha detectado un meteorito gigante en trayectoria directa de impacto! ¡Verifique las coordenadas en su visor holográfico y busque refugio de inmediato!",
    ),
    (
        "desastre_voz_impacto_inminente.wav",
        "[urgent, shouting] ¡Impacto inminente! ¡Diez segundos para la colisión! ¡Prepárese para la onda expansiva sobre la ciudad!",
    ),
    (
        "desastre_voz_terremoto.wav",
        "[urgent, dramatic] ¡Alerta sísmica máxima en Maracay! ¡Terremoto severo en curso! ¡Se están abriendo grietas en la tierra, aléjese de edificios, vehículos y zonas de derrumbe!",
    ),
    (
        "desastre_voz_incendios.wav",
        "[urgent] ¡Emergencia en La Coromoto! ¡Múltiples incendios urbanos fuera de control en toda la ciudad! ¡Evacúe las calles en llamas de inmediato!",
    ),
    (
        "desastre_voz_eclipse.wav",
        "[dramatic, awestruck] ¡Atención Maracay! ¡Eclipse solar total en curso! La Luna está cubriendo completamente el disco solar; la temperatura desciende y la ciudad entra en oscuridad total.",
    ),
    # === BOLETINES CONTINUOS DE RADIO DE EMERGENCIA (DEFENSA CIVIL MARACAY — MUERTOS, HERIDOS, SITUACIÓN Y RUTAS DE ESCAPE) ===
    (
        "desastre_radio_meteorito_impacto.wav",
        "[urgent, dramatic] ¡Último minuto! ¡Se confirma impacto directo de meteorito en Maracay! Se reportan edificaciones colapsadas, incendios activos y un cráter en plena vía. ¡Revise en su visor la ubicación exacta y evacúe el perímetro de inmediato!",
    ),
    (
        "desastre_radio_meteorito_oleada.wav",
        "[urgent, shouting] ¡Alerta continua de Defensa Civil Aragua! ¡Los radares confirman nuevos meteoritos entrando a la atmósfera rumbo a La Coromoto! ¡No baje la guardia, observe el cielo y manténgase en rutas despejadas!",
    ),
    (
        "desastre_radio_bajas_1.wav",
        "[urgent, dramatic] ¡Reporte oficial de Protección Civil Maracay! Los equipos de rescate confirman decenas de heridos y múltiples fallecidos en el Sector 5 de La Coromoto tras los derrumbes. Las ambulancias trabajan al límite buscando sobrevivientes bajo los escombros.",
    ),
    (
        "desastre_radio_bajas_2.wav",
        "[urgent] ¡Atención ciudadanos! El Hospital Central de Maracay y la Policlínica reportan emergencia máxima por el ingreso masivo de heridos y víctimas fatales. Se solicita despejar todas las avenidas principales para el paso de bomberos y unidades médicas.",
    ),
    (
        "desastre_radio_rutas_1.wav",
        "[urgent] ¡Rutas de escape oficiales! Si se encuentra en Calle Aragua, Calle Colón o zonas internas de La Coromoto, evacúe de inmediato hacia el Norte por la Avenida Bolívar o diríjase a espacios abiertos lejos de muros agrietados y postes eléctricos.",
    ),
    (
        "desastre_radio_rutas_2.wav",
        "[urgent] ¡Aviso de evacuación! Múltiples calles permanecen bloqueadas por vehículos volcados y escombros. Utilice la Avenida Intercomunal o el área abierta del Parque Santos Michelena como punto de concentración seguro. ¡Ayude a niños y adultos mayores!",
    ),
    (
        "desastre_radio_situacion_1.wav",
        "[urgent, dramatic] ¡Balance general de emergencia en Maracay! Apagón masivo por explosión de transformadores, múltiples incendios urbanos activos y colapso parcial de manzanas en el sector oeste. Permanezca sintonizado a esta frecuencia de emergencia.",
    ),
    (
        "desastre_radio_situacion_2.wav",
        "[urgent] ¡Transmisión ininterrumpida de Protección Civil! Se reportan fugas de gas, cables de alta tensión caídos sobre el asfalto y pánico generalizado en las calles. Aléjese de cables con chispas, vehículos en llamas y estructuras inestables.",
    ),
    (
        "desastre_radio_tornado.wav",
        "[urgent, shouting] ¡Alerta roja por Tornado EF-4 tocando tierra en La Coromoto! Vientos extremos están arrancando techos, derrumbando viviendas y lanzando vehículos por los aires. ¡No permanezca en la calle ni dentro de automóviles, busque refugio firme!",
    ),
    (
        "desastre_radio_terremoto_replicas.wav",
        "[urgent, dramatic] ¡Continúan las réplicas fuertes tras el terremoto magnitud ocho punto seis en Maracay! La falla abierta sigue tragando casas y avenidas; se reportan víctimas atrapadas y decenas de heridos. ¡Aléjese de los bordes de la grieta!",
    ),
    (
        "desastre_radio_incendios_humo.wav",
        "[urgent] ¡Cuerpo de Bomberos de Aragua en alerta máxima! El fuego se propaga entre viviendas y autos estacionados generando humo tóxico denso. Cubra nariz y boca con tela húmeda y evacúe en dirección contraria al viento.",
    ),
    (
        "desastre_radio_huracan.wav",
        "[urgent] ¡Emergencia climática en Maracay! Huracán con granizada severa e inundaciones rápidas en las avenidas. Alto riesgo de caídas, árboles derribados y descargas eléctricas. Evite cruzar calles inundadas y busque terreno elevado.",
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


def decode_pcm_to_stereo(raw_pcm: bytes, force_mono: bool = False) -> np.ndarray:
    samples = np.frombuffer(raw_pcm, dtype=np.int16).astype(np.float64) / 32768.0
    if not force_mono and len(samples) % 2 == 0 and len(samples) > 4000:
        # Verificar correlación estéreo vs mono
        even = samples[0::2]
        odd = samples[1::2]
        diff = float(np.mean(np.abs(even - odd)))
        energy = float(np.mean(np.abs(samples))) + 1e-9
        # En audio estéreo real de ElevenLabs diff/energy suele ser > 0.05 y < 0.75; en mono pcm_44100 consecutive samples have very small diff
        if diff / energy > 0.14:
            return np.stack([even, odd], axis=1)
    return np.stack([samples, samples], axis=1)


def make_seamless_loop(stereo: np.ndarray, fade_sec: float = 0.45) -> np.ndarray:
    # Recortar posibles silencios al inicio/final
    env = np.max(np.abs(stereo), axis=1)
    peak = float(np.max(env)) if len(env) > 0 else 0.0
    if peak > 1e-6:
        idx = np.where(env > peak * 0.04)[0]
        if len(idx) > SR:
            stereo = stereo[int(idx[0]):int(idx[-1]) + 1]
    xf = min(int(SR * fade_sec), len(stereo) // 4)
    if xf < 64:
        return stereo
    body = stereo[:-xf].copy()
    tail = stereo[-xf:]
    t = np.linspace(0.0, math.pi * 0.5, xf, dtype=np.float64)[:, None]
    body[:xf] = body[:xf] * np.sin(t) + tail * np.cos(t)
    return body


def apply_broadcast_filter(mono: np.ndarray) -> np.ndarray:
    """Filtro de alerta de Defensa Civil / megáfono holográfico (pasa-banda 280-3800 Hz + eco sutil + beep inicial)."""
    n = len(mono)
    fft = np.fft.rfft(mono)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    hp = 1.0 / (1.0 + (260.0 / np.maximum(freqs, 1.0)) ** 4)
    lp = 1.0 / (1.0 + (freqs / 3900.0) ** 4)
    presence = 1.0 + 0.45 * np.exp(-((freqs - 1850.0) / 750.0) ** 2)
    filtered = np.fft.irfft(fft * hp * lp * presence, n=n)

    # Saturación suave + leve reverberación de megáfono urbano
    filtered = np.tanh(filtered * 1.45) * 0.85
    delay1 = int(SR * 0.075)
    delay2 = int(SR * 0.165)
    wet = filtered.copy()
    if n > delay1:
        wet[delay1:] += filtered[:-delay1] * 0.18
    if n > delay2:
        wet[delay2:] += filtered[:-delay2] * 0.09

    # Doble tono EAS (Emergency Alert System) breve al inicio (0.36s)
    beep_len = int(SR * 0.36)
    tb = np.arange(beep_len, dtype=np.float64) / SR
    gate = ((tb < 0.14) | (tb > 0.21)).astype(np.float64)
    env_b = np.minimum(1.0, tb * 80.0) * np.minimum(1.0, (0.36 - tb) * 60.0)
    beep = (np.sin(2.0 * math.pi * 853.0 * tb) + np.sin(2.0 * math.pi * 960.0 * tb)) * 0.18 * gate * env_b

    pad = int(SR * 0.12)
    out = np.concatenate([beep, np.zeros(pad, dtype=np.float64), wet])
    return np.stack([out, out], axis=1)


def master_and_save_wav(path: str, stereo: np.ndarray, is_loop: bool, target_rms_db: float, ceiling_db: float) -> None:
    sig = stereo.astype(np.float64)
    sig -= np.mean(sig, axis=0, keepdims=True)

    if is_loop:
        sig = make_seamless_loop(sig, 0.45)
    else:
        env = np.max(np.abs(sig), axis=1)
        peak_raw = float(np.max(env)) if len(env) > 0 else 0.0
        if peak_raw > 1e-6:
            idx = np.where(env > peak_raw * 0.012)[0]
            if len(idx) > 0:
                i0 = max(0, int(idx[0]) - int(SR * 0.008))
                i1 = min(len(sig), int(idx[-1]) + int(SR * 0.08))
                sig = sig[i0:i1]

    rms = float(np.sqrt(np.mean(sig * sig))) + 1e-9
    target_rms = 10.0 ** (target_rms_db / 20.0)
    gain = min(target_rms / rms, 12.0)
    sig *= gain

    ceiling = 10.0 ** (ceiling_db / 20.0)
    sig = soft_limit(sig, ceiling)
    sig = np.clip(sig, -0.99, 0.99)

    pcm16 = (sig * 32767.0).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm16.tobytes())


def generate_sfx(api_key: str, prompt: str, duration_s: float) -> bytes:
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_44100"
    payload = json.dumps({
        "text": prompt,
        "duration_seconds": duration_s,
        "prompt_influence": 0.45,
    }).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=payload,
        headers={
            "xi-api-key": api_key,
            "Content-Type": "application/json",
            "Accept": "audio/pcm",
        },
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        return resp.read()


def generate_tts(api_key: str, text: str) -> np.ndarray:
    last_err = None
    tts_sr = 24000
    for voice_id in VOICE_CANDIDATES:
        for model_id in ("eleven_v3", "eleven_multilingual_v2"):
            clean_text = text if model_id == "eleven_v3" else text.replace("[urgent, dramatic]", "").replace("[urgent, shouting]", "").replace("[urgent]", "").replace("[dramatic, awestruck]", "").strip()
            url = f"https://api.elevenlabs.io/v1/text-to-speech/{voice_id}?output_format=pcm_{tts_sr}"
            voice_settings = {
                "stability": 0.35 if model_id == "eleven_v3" else 0.42,
                "similarity_boost": 0.80,
            }
            if model_id == "eleven_multilingual_v2":
                voice_settings["style"] = 0.65
                voice_settings["use_speaker_boost"] = True
            payload = json.dumps({
                "text": clean_text,
                "model_id": model_id,
                "voice_settings": voice_settings,
            }).encode("utf-8")
            req = urllib.request.Request(
                url,
                data=payload,
                headers={
                    "xi-api-key": api_key,
                    "Content-Type": "application/json",
                    "Accept": "audio/pcm",
                },
                method="POST",
            )
            try:
                with urllib.request.urlopen(req, timeout=60) as resp:
                    raw = resp.read()
                mono_24 = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
                n_out = int(round(len(mono_24) * SR / tts_sr))
                x_old = np.linspace(0.0, 1.0, len(mono_24), endpoint=False)
                x_new = np.linspace(0.0, 1.0, n_out, endpoint=False)
                return np.interp(x_new, x_old, mono_24)
            except Exception as ex:
                last_err = ex
                print(f"  [TTS fallback] voice={voice_id} model={model_id} -> {ex}")
    raise RuntimeError(f"TTS falló en todos los modelos/voces: {last_err}")


def main():
    api_key = load_api_key()
    if not api_key:
        print("ERROR: ELEVENLABS_API_KEY no encontrada en .env ni en entorno.", file=sys.stderr)
        sys.exit(1)

    os.makedirs(OUT_DIR, exist_ok=True)
    force = "--force" in sys.argv

    print(f"=== Generando SFX de Desastres Extremos en {OUT_DIR} ===")
    for fname, dur, is_loop, rms_db, ceil_db, prompt in SFX_CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and os.path.getsize(out_path) > 4096 and not force:
            print(f"  [SKIP] {fname} ya existe")
            continue
        print(f"  [SFX] Generando {fname} ({dur}s, loop={is_loop})...")
        raw = generate_sfx(api_key, prompt, dur)
        stereo = decode_pcm_to_stereo(raw, force_mono=False)
        master_and_save_wav(out_path, stereo, is_loop, rms_db, ceil_db)
        print(f"        OK -> {os.path.getsize(out_path) / 1024:.1f} KB")

    print(f"\n=== Generando Voces de Alerta Civil en español ===")
    for fname, text in VOICE_CLIPS:
        out_path = os.path.join(OUT_DIR, fname)
        if os.path.isfile(out_path) and os.path.getsize(out_path) > 4096 and not force:
            print(f"  [SKIP] {fname} ya existe")
            continue
        print(f"  [TTS] Generando {fname}...")
        mono = generate_tts(api_key, text)
        stereo = apply_broadcast_filter(mono)
        master_and_save_wav(out_path, stereo, False, -11.5, -0.8)
        print(f"        OK -> {os.path.getsize(out_path) / 1024:.1f} KB")

    print("\n=== TODOS LOS AUDIOS DE DESASTRES GENERADOS CON ELEVENLABS OK ===")


if __name__ == "__main__":
    main()

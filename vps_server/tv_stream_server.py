#!/usr/bin/env python3
"""
Sector 5 / Maracay Destructible - On-Demand Smart TV Streaming Relay (127.0.0.1:8087)
- Broadcast 1->N in memory: 1 single ffmpeg process per active channel (MJPEG + PCM 22050Hz mono).
- 0% CPU when nobody is watching: encoder auto-stops 12s after the last viewer disconnects.
- Channels:
    * playstation: Official PlayStation YouTube gameplay/trailers RSS feed
    * freak3d: Curated 3D animation / surreal / freak channels + /opt/sector5/tv_media/freak3d/
    * casa70: Customizable in real time via POST /api/tv/casa70/tune (any video URL, preset, or cosmic noise)
"""

import collections
import ipaddress
import json
import os
import queue
import random
import re
import shutil
import socket
import subprocess
import threading
import time
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

PORT = int(os.environ.get("SECTOR5_TV_PORT", "8087"))
BASE_DIR = os.environ.get("SECTOR5_DIR", "/opt/sector5")
YTDLP_BIN = os.environ.get("SECTOR5_YTDLP", os.path.join(BASE_DIR, "yt-dlp"))
FFMPEG_BIN = shutil.which("ffmpeg") or "/usr/bin/ffmpeg"
COOKIES_FILE = os.path.join(BASE_DIR, "yt_cookies.txt")
CHANNELS_CFG_FILE = os.path.join(BASE_DIR, "tv_channels.json")
MEDIA_DIR = os.path.join(BASE_DIR, "tv_media")
IDLE_STOP_SEC = 12.0
MAX_ACTIVE_ENCODERS = 2

DEFAULT_PLAYLIST_FEEDS = {
    "playstation": [
        ("PlayStation", "UC-2Y8dQb0S6DtpxNgAKoJKA"),
    ],
    "freak3d": [
        ("Cool 3D World", "UCzNZlJzmjomyl00ewlxHqOA"),
        ("Surreal Entertainment", "UCU-p-Tv8aKxqfsplp-cJ01w"),
        ("PAMTRI", "UCCfnQiO6moeAg5OQSHV1v3Q"),
        ("Blender Studio", "UCSMOQeBJ2RAnuFungnQOxLg"),
    ],
}

# Fuentes directas públicas (MP4/HLS sin bloqueo anti-bot, juegos PS5/Next-Gen recientes + 3D/Freak)
BUILTIN_DIRECT_PLAYLISTS = {
    "playstation": [
        {
            "title": "PS5/Next-Gen: Grand Theft Auto VI — Official Trailer 2",
            "url": "https://archive.org/download/youtube-VQRLujxTm3c/20250506%20-%20Grand%20Theft%20Auto%20VI%20Trailer%202%20%5BVQRLujxTm3c%5D.mp4",
            "seek": 2,
        },
        {
            "title": "PS5/Next-Gen: Grand Theft Auto VI — Official Trailer 1",
            "url": "https://archive.org/download/youtube-QdBZY2fkU-0/QdBZY2fkU-0.mp4",
            "seek": 2,
        },
    ],
    "freak3d": [
        {
            "title": "3D / Freak: Elephants Dream (Surreal 3D)",
            "url": "https://archive.org/download/ElephantsDream/ed_1024_512kb.mp4",
            "seek": 22,
        },
        {
            "title": "3D / Freak: Cosmos Laundromat (Blender 3D)",
            "url": "https://archive.org/download/CosmosLaundromatFirstCycle/Cosmos%20Laundromat%20-%20First%20Cycle%20%281080p%29.mp4",
            "seek": 18,
        },
        {
            "title": "3D / Freak: Sintel (Blender 3D Action)",
            "url": "https://archive.org/download/Sintel/sintel-2048-stereo_512kb.mp4",
            "seek": 25,
        },
        {
            "title": "3D / Freak: Spring (Blender Open Movie)",
            "url": "https://archive.org/download/spring_blenderopenmovie/Spring%20-%20Blender%20Open%20Movie%20-%20YouTube.mp4",
            "seek": 20,
        },
        {
            "title": "3D / Freak: Big Buck Bunny (3D Animation)",
            "url": "https://archive.org/download/BigBuckBunny_328/BigBuckBunny_512kb.mp4",
            "seek": 24,
        },
        {
            "title": "3D / Freak: Snowman Waiting for Spring (3D Music)",
            "url": "https://archive.org/download/snowman-waiting-for-spring-blender-music-animation/%E3%80%8E%E7%A7%81%E3%81%AF%E6%98%A5%E5%BE%85%E3%81%A4%E3%82%B9%E3%83%8E%E3%83%BC%E3%83%9E%E3%83%B3%E3%80%8F%20%20Snowman%20waiting%20for%20spring%20%20_%20Blender%20Music%20Animation.mp4",
            "seek": 12,
        },
    ],
}

# Catálogo oficial en vivo (Steam CDN HLS) de los títulos más recientes PS5 / Next-Gen / Ultra-realistas
STEAM_NEXTGEN_APPS = [
    (1938090, "Call of Duty: MW4", 2),
    (2406770, "Bodycam", 2),
    (1963610, "Road to Vostok", 1),
    (2344520, "Diablo IV", 1),
    (2381520, "Unrecord", 1),
    (2807960, "Battlefield 6", 2),
    (3764200, "Resident Evil Requiem (RE9)", 2),
    (3017860, "DOOM: The Dark Ages", 2),
    (1643320, "S.T.A.L.K.E.R. 2", 1),
    (3321460, "Crimson Desert", 1),
    (3489700, "Stellar Blade", 1),
    (2358720, "Black Myth: Wukong", 1),
    (2651280, "Marvel's Spider-Man 2", 1),
    (2322010, "God of War Ragnarök", 1),
    (2531310, "The Last of Us Part II Remastered", 1),
    (553850, "HELLDIVERS 2", 1),
    (1091500, "Cyberpunk 2077", 1),
    (2124490, "Silent Hill 2 Remake", 1),
    (1144200, "Ready or Not", 1),
]

DIRECT_MEDIA_EXTS = (".mp4", ".webm", ".mkv", ".mov", ".m3u8", ".ts", ".flv", ".ogv", ".avi", ".mpd")


def is_safe_public_url(raw_url: str) -> tuple[bool, str]:
    if not raw_url or len(raw_url) > 1024:
        return False, "URL vacía o demasiado larga"
    try:
        u = urlparse(raw_url.strip())
    except Exception:
        return False, "URL inválida"
    if u.scheme not in ("http", "https"):
        return False, "Solo se permiten direcciones http:// o https://"
    host = (u.hostname or "").strip().lower()
    if not host or host in ("localhost", "ip6-localhost") or host.endswith(".local"):
        return False, "Destino local bloqueado"
    try:
        infos = socket.getaddrinfo(host, u.port or (443 if u.scheme == "https" else 80), proto=socket.IPPROTO_TCP)
    except Exception:
        return False, "No se pudo resolver el dominio"
    for info in infos:
        ip_str = info[4][0]
        try:
            ip_obj = ipaddress.ip_address(ip_str)
            if (
                ip_obj.is_private
                or ip_obj.is_loopback
                or ip_obj.is_link_local
                or ip_obj.is_multicast
                or ip_obj.is_reserved
                or ip_obj.is_unspecified
            ):
                return False, "Dirección de red privada no permitida"
        except Exception:
            return False, "IP inválida"
    return True, u.geturl()


def make_status_jpeg(width: int, height: int, bg_hex: str = "0b1324") -> bytes:
    """Generates a compact clean dark-blue card JPEG via ffmpeg once for tuning standby."""
    cmd = [
        FFMPEG_BIN,
        "-nostdin",
        "-loglevel", "error",
        "-f", "lavfi",
        "-i", f"color=c=0x{bg_hex}:s={width}x{height}:d=0.1",
        "-frames:v", "1",
        "-c:v", "mjpeg",
        "-q:v", "7",
        "-f", "image2pipe",
        "pipe:1",
    ]
    try:
        out = subprocess.check_output(cmd, timeout=5)
        if out.startswith(b"\xff\xd8"):
            return out
    except Exception:
        pass
    return b""


class PlaylistCatalog:
    def __init__(self):
        self._lock = threading.Lock()
        self._cache: dict[str, tuple[float, list[dict]]] = {}
        self._bad_urls: dict[str, float] = {}
        self._steam_items: list[dict] = []
        self._steam_ts: float = 0.0
        self._steam_refreshing: bool = False

    def trigger_steam_refresh_async(self):
        with self._lock:
            if self._steam_refreshing:
                return
            if self._steam_items and (time.time() - self._steam_ts) < 21600.0:
                return
            self._steam_refreshing = True

        def _job():
            fetched: list[dict] = []
            for appid, game_label, max_v in STEAM_NEXTGEN_APPS:
                try:
                    req = urllib.request.Request(
                        f"https://store.steampowered.com/api/appdetails?appids={appid}",
                        headers={"User-Agent": "Mozilla/5.0"},
                    )
                    dd = json.loads(urllib.request.urlopen(req, timeout=5).read().decode("utf-8", "ignore"))
                    movies = dd.get(str(appid), {}).get("data", {}).get("movies", [])
                    for mv in movies[:max_v]:
                        hls_u = mv.get("hls_h264") or ""
                        if hls_u:
                            mname = str(mv.get("name") or "Official Trailer").strip()
                            fetched.append({
                                "url": hls_u,
                                "title": f"PS5/Next-Gen: {game_label} — {mname}"[:92],
                                "is_local": False,
                                "seek": 0,
                            })
                except Exception:
                    pass
            with self._lock:
                if fetched:
                    self._steam_items = fetched
                    self._steam_ts = time.time()
                    self._cache.pop("playstation", None)
                self._steam_refreshing = False
            print(f"[TV-STEAM] Catálogo Next-Gen actualizado: {len(fetched)} tráilers oficiales", flush=True)

        threading.Thread(target=_job, name="tv-steam-refresh", daemon=True).start()

    def mark_bad(self, url: str):
        with self._lock:
            self._bad_urls[url] = time.time() + 7200.0

    def is_bad(self, url: str) -> bool:
        with self._lock:
            exp = self._bad_urls.get(url, 0.0)
            if exp > time.time():
                return True
            if url in self._bad_urls:
                del self._bad_urls[url]
            return False

    def _load_custom_cfg(self) -> dict:
        if os.path.isfile(CHANNELS_CFG_FILE):
            try:
                with open(CHANNELS_CFG_FILE, "r", encoding="utf-8") as f:
                    return json.load(f)
            except Exception:
                pass
        return {}

    def get_items(self, channel_id: str) -> list[dict]:
        now = time.time()
        with self._lock:
            cached = self._cache.get(channel_id)
            if cached and (now - cached[0]) < 1800.0 and cached[1]:
                return list(cached[1])

        items: list[dict] = []

        # 1. Custom JSON entries (if operator added extra URLs)
        cfg = self._load_custom_cfg()
        for entry in cfg.get(channel_id, []):
            if isinstance(entry, str) and entry.strip():
                items.append({"url": entry.strip(), "title": entry.strip(), "is_local": False, "seek": 0})
            elif isinstance(entry, dict) and entry.get("url"):
                items.append({
                    "url": str(entry["url"]).strip(),
                    "title": str(entry.get("title") or entry["url"]).strip(),
                    "is_local": False,
                    "seek": int(entry.get("seek") or 0),
                })

        # 2. Local cached media folder (arranque instantáneo <0.4s en Minas Grill y Casa #70!)
        local_items: list[dict] = []
        folder = os.path.join(MEDIA_DIR, channel_id)
        if os.path.isdir(folder):
            for fn in sorted(os.listdir(folder)):
                if fn.lower().endswith((".mp4", ".webm", ".mkv", ".mov")):
                    full = os.path.join(folder, fn)
                    if os.path.getsize(full) < 100_000:
                        continue
                    title = re.sub(r"^\d+[\s_-]+", "", os.path.splitext(fn)[0]).replace("_", " ").replace("-", " ").strip()
                    prefix = "PS5 / Next-Gen" if channel_id == "playstation" else "3D / Freak"
                    seek_loc = 2 if channel_id == "playstation" else 14
                    local_items.append({"url": full, "title": f"{prefix}: {title}", "is_local": True, "seek": seek_loc})
        if len(local_items) > 1:
            random.shuffle(local_items)
        items.extend(local_items)

        # 3. Verified public direct MP4 + Steam CDN HLS streams (juegos PS5/Next-Gen más recientes, sin bloqueo anti-bot!)
        direct_items = [
            {"url": d["url"], "title": d["title"], "is_local": False, "seek": int(d.get("seek", 0))}
            for d in BUILTIN_DIRECT_PLAYLISTS.get(channel_id, [])
        ]
        if channel_id == "playstation":
            self.trigger_steam_refresh_async()
            with self._lock:
                steam_snap = list(self._steam_items)
            direct_items.extend(steam_snap)
        if len(direct_items) > 1:
            random.shuffle(direct_items)
        items.extend(direct_items)

        # 4. Optional YouTube RSS feeds ONLY if operator supplied yt_cookies.txt
        if os.path.isfile(COOKIES_FILE):
            feeds = DEFAULT_PLAYLIST_FEEDS.get(channel_id, [])
            rss_items: list[dict] = []
            for label, cid in feeds:
                try:
                    req = urllib.request.Request(
                        f"https://www.youtube.com/feeds/videos.xml?channel_id={cid}",
                        headers={"User-Agent": "Mozilla/5.0 (Sector5SmartTV)"},
                    )
                    xml = urllib.request.urlopen(req, timeout=8).read().decode("utf-8", "ignore")
                    entries = re.findall(r"<entry>(.*?)</entry>", xml, flags=re.S)
                    for ent in entries[:12]:
                        m_vid = re.search(r"<yt:videoId>([^<]+)</yt:videoId>", ent)
                        m_tit = re.search(r"<title>([^<]+)</title>", ent)
                        if m_vid:
                            vid = m_vid.group(1).strip()
                            tit = (m_tit.group(1).strip() if m_tit else f"{label} Video")
                            tit = tit.replace("&amp;", "&").replace("&quot;", '"').replace("&#39;", "'")
                            rss_items.append({
                                "url": f"https://www.youtube.com/watch?v={vid}",
                                "title": f"{label}: {tit}",
                                "is_local": False,
                                "seek": 0,
                            })
                except Exception as ex:
                    print(f"[TV-RSS] Error feed {label} ({cid}): {ex}", flush=True)
            if channel_id == "freak3d" and len(rss_items) > 1:
                random.shuffle(rss_items)
            items.extend(rss_items)

        with self._lock:
            self._cache[channel_id] = (now, list(items))
        return items


CATALOG = PlaylistCatalog()


def resolve_stream_source(source_url: str, fallback_title: str = "") -> tuple[str | None, str, str]:
    """
    Returns (playable_media_url, title, err_msg).
    Direct local files and direct mp4/m3u8 streams bypass yt-dlp for instant start.
    """
    src = source_url.strip()
    if os.path.isfile(src):
        return src, fallback_title or os.path.basename(src), ""

    parsed = urlparse(src)
    path_low = (parsed.path or "").lower()
    if any(path_low.endswith(ext) for ext in DIRECT_MEDIA_EXTS):
        return src, fallback_title or parsed.netloc or "Stream Directo", ""

    ytdlp = YTDLP_BIN if os.path.isfile(YTDLP_BIN) else shutil.which("yt-dlp")
    if not ytdlp:
        return None, fallback_title, "yt-dlp no instalado en VPS"

    cmd = [
        ytdlp,
        "--no-playlist",
        "--no-warnings",
        "--remote-components", "ejs:github",
        "--socket-timeout", "12",
        "-f", "18/best[height<=360][ext=mp4]/best[height<=480][protocol^=http]/best[height<=480]/best",
        "--print", "%(title)s",
        "-g",
        src,
    ]
    if os.path.isfile(COOKIES_FILE):
        cmd[1:1] = ["--cookies", COOKIES_FILE]

    env = dict(os.environ)
    env["PATH"] = "/usr/local/bin:/usr/bin:/bin:" + env.get("PATH", "")

    try:
        res = subprocess.run(cmd, capture_output=True, text=True, timeout=22, env=env)
        lines = [ln.strip() for ln in res.stdout.splitlines() if ln.strip()]
        if res.returncode == 0 and len(lines) >= 2:
            title = lines[0][:96]
            media_url = ""
            for ln in lines[1:]:
                if ln.startswith("http://") or ln.startswith("https://"):
                    media_url = ln
                    break
            if media_url:
                return media_url, title or fallback_title or "Video en Vivo", ""
        err = res.stderr.strip().splitlines()[-1] if res.stderr.strip() else "No se pudo extraer video"
        return None, fallback_title, err[:160]
    except subprocess.TimeoutExpired:
        return None, fallback_title, "Tiempo de espera agotado extrayendo URL"
    except Exception as ex:
        return None, fallback_title, str(ex)[:140]


class ChannelHub:
    def __init__(self, channel_id: str, width: int, height: int, fps: int = 12, is_casa70: bool = False):
        self.channel_id = channel_id
        self.width = width
        self.height = height
        self.fps = fps
        self.is_casa70 = is_casa70

        self.lock = threading.Lock()
        self.frame_cond = threading.Condition(self.lock)

        self.mode = "playstation" if is_casa70 else channel_id
        self.custom_url = ""
        self.tuned_by = "Sistema"
        self.current_title = "En espera"
        self.current_url = ""
        self.state = "standby"  # standby | tuning | playing | cosmic | error
        self.last_error = ""

        self.video_viewers = 0
        self.audio_listeners: set[queue.Queue] = set()
        self.last_viewer_ts = 0.0
        self.generation = 0
        self.playlist_idx = 0

        self.latest_jpeg: bytes = b""
        self.frame_seq = 0
        self.has_live_frame = False
        self._worker: threading.Thread | None = None
        self._proc: subprocess.Popen | None = None
        self._running = False

    def total_viewers(self) -> int:
        with self.lock:
            return self.video_viewers + len(self.audio_listeners)

    def get_status(self) -> dict:
        with self.lock:
            return {
                "channel": self.channel_id,
                "mode": self.mode,
                "state": self.state,
                "title": self.current_title,
                "url": self.current_url or self.custom_url,
                "custom_url": self.custom_url,
                "tuned_by": self.tuned_by,
                "viewers": self.video_viewers,
                "error": self.last_error,
                "fps": self.fps,
                "width": self.width,
                "height": self.height,
            }

    def tune(self, mode: str, url: str = "", sender: str = "Jugador") -> tuple[bool, str]:
        mode = (mode or "").strip().lower()
        if mode not in ("url", "playstation", "freak3d", "cosmic"):
            return False, "Modo no soportado"

        clean_url = ""
        if mode == "url":
            ok, res_or_err = is_safe_public_url(url)
            if not ok:
                return False, res_or_err
            clean_url = res_or_err

        with self.lock:
            self.mode = mode
            self.custom_url = clean_url
            self.tuned_by = (sender or "Jugador")[:32]
            self.last_error = ""
            self.generation += 1
            if mode == "cosmic":
                self.state = "cosmic"
                self.current_title = "Ruido Cósmico (Sin señal)"
                self.current_url = ""
            elif mode == "url":
                self.state = "tuning"
                self.current_title = "Sintonizando enlace..."
                self.current_url = clean_url
            else:
                self.state = "tuning"
                self.current_title = f"Canal {mode.upper()}"
                self.current_url = ""
            self._kill_proc_locked()
            self.has_live_frame = False
            self.latest_jpeg = b""
            self.frame_cond.notify_all()
        return True, "OK"

    def skip_next(self):
        with self.lock:
            self.playlist_idx += 1
            self.generation += 1
            self._kill_proc_locked()
            self.has_live_frame = False
            self.frame_cond.notify_all()

    def register_video_viewer(self):
        with self.lock:
            self.video_viewers += 1
            self.last_viewer_ts = time.time()
            self._ensure_worker_locked()
        enforce_max_encoders(keep_channel=self.channel_id)

    def unregister_video_viewer(self):
        with self.lock:
            self.video_viewers = max(0, self.video_viewers - 1)
            if self.video_viewers == 0 and not self.audio_listeners:
                self.last_viewer_ts = time.time()

    def register_audio_listener(self) -> queue.Queue:
        q: queue.Queue = queue.Queue(maxsize=28)
        with self.lock:
            self.audio_listeners.add(q)
            self.last_viewer_ts = time.time()
            self._ensure_worker_locked()
        enforce_max_encoders(keep_channel=self.channel_id)
        return q

    def unregister_audio_listener(self, q: queue.Queue):
        with self.lock:
            self.audio_listeners.discard(q)
            if self.video_viewers == 0 and not self.audio_listeners:
                self.last_viewer_ts = time.time()

    def force_standby(self):
        with self.lock:
            self.generation += 1
            self._kill_proc_locked()
            if self.state != "cosmic":
                self.state = "standby"

    def _ensure_worker_locked(self):
        if self._running and self._worker and self._worker.is_alive():
            return
        self._running = True
        self._worker = threading.Thread(target=self._run_loop, name=f"tv-{self.channel_id}", daemon=True)
        self._worker.start()

    def _kill_proc_locked(self):
        p = self._proc
        self._proc = None
        if p is not None:
            try:
                p.kill()
            except Exception:
                pass

    def _push_frame(self, jpeg_bytes: bytes):
        with self.frame_cond:
            self.latest_jpeg = jpeg_bytes
            self.has_live_frame = True
            self.frame_seq += 1
            self.frame_cond.notify_all()

    def _push_audio(self, pcm_bytes: bytes):
        with self.lock:
            listeners = list(self.audio_listeners)
        for q in listeners:
            try:
                q.put_nowait(pcm_bytes)
            except queue.Full:
                try:
                    q.get_nowait()
                    q.put_nowait(pcm_bytes)
                except Exception:
                    pass

    def _pick_next_source(self) -> tuple[str | None, str, str, int]:
        with self.lock:
            mode = self.mode
            custom_url = self.custom_url
            idx = self.playlist_idx

        if mode == "cosmic":
            return None, "Ruido Cósmico", "cosmic", 0

        if mode == "url":
            if not custom_url:
                return None, "Sin URL", "URL vacía", 0
            media, title, err = resolve_stream_source(custom_url, custom_url)
            if media:
                return media, title, "", 0
            return None, custom_url, err, 0

        # Playlist channel (playstation or freak3d)
        items = CATALOG.get_items(mode)
        if not items:
            return None, f"Sin señal en {mode}", "Catálogo vacío", 0

        n = len(items)
        for attempt in range(min(n, 8)):
            cand = items[(idx + attempt) % n]
            u = cand["url"]
            if CATALOG.is_bad(u):
                continue
            media, title, err = resolve_stream_source(u, cand["title"])
            if media:
                with self.lock:
                    self.playlist_idx = (idx + attempt + 1) % n
                    self.current_url = u
                return media, title or cand["title"], "", int(cand.get("seek", 0))
            CATALOG.mark_bad(u)
            print(f"[TV-{self.channel_id}] Saltando {u}: {err}", flush=True)

        return None, f"Reintentando {mode}...", "No se pudo resolver ningún video", 0

    def _run_loop(self):
        print(f"[TV-{self.channel_id}] Worker iniciado", flush=True)
        try:
            while True:
                with self.lock:
                    active_v = self.video_viewers + len(self.audio_listeners)
                    idle_elapsed = time.time() - self.last_viewer_ts
                    if active_v == 0 and idle_elapsed >= IDLE_STOP_SEC:
                        self._kill_proc_locked()
                        self.has_live_frame = False
                        self.latest_jpeg = b""
                        if self.mode != "cosmic":
                            self.state = "standby"
                        self._running = False
                        print(f"[TV-{self.channel_id}] Auto-apagado por inactividad (0 espectadores)", flush=True)
                        return
                    gen_start = self.generation
                    cur_mode = self.mode

                if cur_mode == "cosmic":
                    with self.lock:
                        self.state = "cosmic"
                        self.has_live_frame = False
                        self.latest_jpeg = b""
                    time.sleep(0.5)
                    continue

                with self.lock:
                    self.state = "tuning"

                media_url, title, err, seek_sec = self._pick_next_source()
                need_retry_sleep = False
                with self.lock:
                    if self.generation != gen_start:
                        continue
                    if not media_url:
                        self.state = "error"
                        self.has_live_frame = False
                        self.latest_jpeg = b""
                        self.last_error = err
                        self.current_title = f"Error: {err[:60]}"
                        need_retry_sleep = True
                    else:
                        self.current_title = title
                        self.last_error = ""

                if need_retry_sleep:
                    # Dormir FUERA de self.lock para jamás bloquear /api/tv/status ni /casa70/tune!
                    time.sleep(2.5)
                    continue

                ok_frames = self._stream_one_media(media_url, gen_start, seek_sec)
                if not ok_frames:
                    CATALOG.mark_bad(media_url)
                time.sleep(0.25)
        finally:
            with self.lock:
                self._kill_proc_locked()
                self._running = False

    def _stream_one_media(self, media_url: str, gen_start: int, seek_sec: int = 0) -> bool:
        audio_r, audio_w = os.pipe()
        is_http = media_url.startswith("http://") or media_url.startswith("https://")
        frames_emitted = 0

        cmd = [FFMPEG_BIN, "-nostdin", "-loglevel", "error", "-threads", "2", "-re"]
        if is_http:
            cmd += [
                "-user_agent", "Mozilla/5.0",
                "-reconnect", "1",
                "-reconnect_streamed", "1",
                "-reconnect_on_network_error", "1",
                "-reconnect_delay_max", "3",
                "-rw_timeout", "10000000",
            ]
        if seek_sec > 0 and not media_url.lower().endswith(".m3u8"):
            cmd += ["-ss", str(seek_sec)]
        vf = (
            f"fps={self.fps},"
            f"scale={self.width}:{self.height}:flags=fast_bilinear:force_original_aspect_ratio=decrease,"
            f"pad={self.width}:{self.height}:(ow-iw)/2:(oh-ih)/2:black"
        )
        cmd += [
            "-fflags", "+nobuffer+discardcorrupt",
            "-flags", "low_delay",
            "-i", media_url,
            "-map", "0:v:0",
            "-vf", vf,
            "-c:v", "mjpeg",
            "-q:v", "8",
            "-flush_packets", "1",
            "-f", "image2pipe",
            "pipe:1",
            "-map", "0:a:0?",
            "-vn",
            "-flush_packets", "1",
            "-f", "s16le",
            "-ac", "1",
            "-ar", "22050",
            f"pipe:{audio_w}",
        ]

        proc = None
        try:
            # bufsize=0 + os.read() evita el bloqueo de BufferedReader.read(16384) que retenía 3-4 frames (300-500ms) antes de soltarlos!
            proc = subprocess.Popen(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.DEVNULL,
                pass_fds=(audio_w,),
                bufsize=0,
            )
            os.close(audio_w)
            audio_w = -1

            with self.lock:
                if self.generation != gen_start:
                    proc.kill()
                    return False
                self._proc = proc
                self.state = "playing"

            def audio_reader(fd_a: int):
                try:
                    while True:
                        chunk = os.read(fd_a, 2048)
                        if not chunk:
                            break
                        self._push_audio(chunk)
                except Exception:
                    pass
                finally:
                    try:
                        os.close(fd_a)
                    except Exception:
                        pass

            at = threading.Thread(target=audio_reader, args=(audio_r,), daemon=True)
            at.start()
            audio_r = -1  # owned by audio_reader

            stdout_fd = proc.stdout.fileno() if proc.stdout else -1
            buf = bytearray()
            SOI = b"\xff\xd8"
            EOI = b"\xff\xd9"
            last_check = time.time()

            while stdout_fd >= 0:
                chunk = os.read(stdout_fd, 16384)
                if not chunk:
                    break
                buf.extend(chunk)

                while True:
                    s = buf.find(SOI)
                    if s < 0:
                        if len(buf) > 4:
                            del buf[:-2]
                        break
                    if s > 0:
                        del buf[:s]
                    e = buf.find(EOI, 2)
                    if e < 0:
                        if len(buf) > 512 * 1024:
                            buf.clear()
                        break
                    frame = bytes(buf[: e + 2])
                    del buf[: e + 2]
                    frames_emitted += 1
                    self._push_frame(frame)

                now = time.time()
                if now - last_check >= 1.0:
                    last_check = now
                    with self.lock:
                        no_viewers = (self.video_viewers == 0 and not self.audio_listeners)
                        idle_out = no_viewers and (now - self.last_viewer_ts >= IDLE_STOP_SEC)
                        if self.generation != gen_start or idle_out:
                            break
        except Exception as ex:
            print(f"[TV-{self.channel_id}] Error ffmpeg: {ex}", flush=True)
        finally:
            if audio_w >= 0:
                try:
                    os.close(audio_w)
                except Exception:
                    pass
            if audio_r >= 0:
                try:
                    os.close(audio_r)
                except Exception:
                    pass
            if proc is not None:
                try:
                    proc.kill()
                    proc.wait(timeout=2)
                except Exception:
                    pass
            with self.lock:
                if self._proc is proc:
                    self._proc = None
        return frames_emitted > 0


HUBS: dict[str, ChannelHub] = {
    "playstation": ChannelHub("playstation", width=320, height=180, fps=20, is_casa70=False),
    "freak3d": ChannelHub("freak3d", width=320, height=180, fps=20, is_casa70=False),
    "casa70": ChannelHub("casa70", width=384, height=216, fps=24, is_casa70=True),
}


def enforce_max_encoders(keep_channel: str):
    active = []
    for cid, h in HUBS.items():
        if cid == keep_channel:
            continue
        with h.lock:
            if h._proc is not None:
                active.append((h.last_viewer_ts, cid, h))
    if len(active) >= MAX_ACTIVE_ENCODERS:
        active.sort(key=lambda x: x[0])
        for _, cid, h in active[: len(active) - MAX_ACTIVE_ENCODERS + 1]:
            if h.total_viewers() == 0:
                h.force_standby()


class TvRequestHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        print(f"[{time.strftime('%H:%M:%S')}] {self.address_string()} - {fmt % args}", flush=True)

    def _send_json(self, code: int, payload: dict):
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_OPTIONS(self):
        self.send_response(204)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, POST, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type")
        self.send_header("Content-Length", "0")
        self.end_headers()

    def do_GET(self):
        parsed = urlparse(self.path)
        path = parsed.path
        qs = parse_qs(parsed.query)

        if path.endswith("/status"):
            ch = (qs.get("ch") or [""])[0].strip().lower()
            if ch and ch in HUBS:
                self._send_json(200, {"ok": True, "channel": HUBS[ch].get_status()})
                return
            self._send_json(200, {
                "ok": True,
                "channels": {cid: h.get_status() for cid, h in HUBS.items()},
                "audio_sample_rate": 22050,
                "audio_channels": 1,
            })
            return

        if path.endswith("/video"):
            ch = (qs.get("ch") or ["playstation"])[0].strip().lower()
            hub = HUBS.get(ch)
            if not hub:
                self._send_json(404, {"ok": False, "error": "Canal desconocido"})
                return

            hub.register_video_viewer()
            try:
                self.connection.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            except Exception:
                pass
            self.send_response(200)
            self.send_header("Content-Type", "multipart/x-mixed-replace; boundary=sector5frame")
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Accel-Buffering", "no")
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("Connection", "close")
            self.end_headers()
            self.close_connection = True

            last_seq = -1
            try:
                while True:
                    with hub.frame_cond:
                        if hub.frame_seq == last_seq or not hub.has_live_frame:
                            hub.frame_cond.wait(timeout=1.5)
                        frame = hub.latest_jpeg if hub.has_live_frame else b""
                        seq = hub.frame_seq
                        mode_now = hub.mode
                    if mode_now == "cosmic" or not frame:
                        continue
                    last_seq = seq
                    packet = (
                        f"--sector5frame\r\n"
                        f"Content-Type: image/jpeg\r\n"
                        f"Content-Length: {len(frame)}\r\n\r\n"
                    ).encode("ascii") + frame + b"\r\n"
                    self.wfile.write(packet)
                    self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError, OSError):
                pass
            finally:
                hub.unregister_video_viewer()
            return

        if path.endswith("/audio"):
            ch = (qs.get("ch") or ["playstation"])[0].strip().lower()
            hub = HUBS.get(ch)
            if not hub:
                self._send_json(404, {"ok": False, "error": "Canal desconocido"})
                return

            q = hub.register_audio_listener()
            try:
                self.connection.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            except Exception:
                pass
            self.send_response(200)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Accel-Buffering", "no")
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("Connection", "close")
            self.end_headers()
            self.close_connection = True

            try:
                while True:
                    try:
                        chunk = q.get(timeout=1.5)
                    except queue.Empty:
                        # Emit tiny silence heartbeat so client socket stays alive during track transition
                        chunk = b"\x00" * 1024
                    self.wfile.write(chunk)
                    self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError, OSError):
                pass
            finally:
                hub.unregister_audio_listener(q)
            return

        self._send_json(404, {"ok": False, "error": "Not found"})

    def do_POST(self):
        parsed = urlparse(self.path)
        path = parsed.path
        qs = parse_qs(parsed.query)

        length = int(self.headers.get("Content-Length") or "0")
        body_raw = self.rfile.read(min(length, 16384)) if length > 0 else b"{}"
        try:
            data = json.loads(body_raw.decode("utf-8", "ignore")) if body_raw else {}
        except Exception:
            data = {}

        if path.endswith("/casa70/tune"):
            mode = str(data.get("mode") or "url").strip().lower()
            url = str(data.get("url") or "").strip()
            sender = str(data.get("sender") or "Jugador").strip()
            ok, msg = HUBS["casa70"].tune(mode, url, sender)
            self._send_json(200 if ok else 400, {
                "ok": ok,
                "message": msg,
                "channel": HUBS["casa70"].get_status(),
            })
            return

        if path.endswith("/next"):
            ch = str(data.get("ch") or (qs.get("ch") or ["casa70"])[0]).strip().lower()
            hub = HUBS.get(ch)
            if not hub:
                self._send_json(404, {"ok": False, "error": "Canal desconocido"})
                return
            hub.skip_next()
            self._send_json(200, {"ok": True, "channel": hub.get_status()})
            return

        self._send_json(404, {"ok": False, "error": "Not found"})


if __name__ == "__main__":
    os.makedirs(os.path.join(MEDIA_DIR, "playstation"), exist_ok=True)
    os.makedirs(os.path.join(MEDIA_DIR, "freak3d"), exist_ok=True)
    CATALOG.trigger_steam_refresh_async()
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), TvRequestHandler)
    print(f"[SECTOR5-TV] Smart TV On-Demand Relay listening on 127.0.0.1:{PORT}", flush=True)
    srv.serve_forever()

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

        # 1. Local media folder (e.g. /opt/sector5/tv_media/freak3d/*.mp4)
        folder = os.path.join(MEDIA_DIR, channel_id)
        if os.path.isdir(folder):
            for fn in sorted(os.listdir(folder)):
                if fn.lower().endswith((".mp4", ".webm", ".mkv", ".mov")):
                    full = os.path.join(folder, fn)
                    title = os.path.splitext(fn)[0].replace("_", " ").replace("-", " ").strip()
                    items.append({"url": full, "title": f"[LOCAL] {title}", "is_local": True})

        # 2. Custom JSON entries (if operator added extra URLs)
        cfg = self._load_custom_cfg()
        for entry in cfg.get(channel_id, []):
            if isinstance(entry, str) and entry.strip():
                items.append({"url": entry.strip(), "title": entry.strip(), "is_local": False})
            elif isinstance(entry, dict) and entry.get("url"):
                items.append({
                    "url": str(entry["url"]).strip(),
                    "title": str(entry.get("title") or entry["url"]).strip(),
                    "is_local": False,
                })

        # 3. Live YouTube RSS feeds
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

        self.latest_jpeg: bytes = make_status_jpeg(width, height)
        self.frame_seq = 0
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
            self.frame_cond.notify_all()
        return True, "OK"

    def skip_next(self):
        with self.lock:
            self.playlist_idx += 1
            self.generation += 1
            self._kill_proc_locked()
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

    def _pick_next_source(self) -> tuple[str | None, str, str]:
        with self.lock:
            mode = self.mode
            custom_url = self.custom_url
            idx = self.playlist_idx

        if mode == "cosmic":
            return None, "Ruido Cósmico", "cosmic"

        if mode == "url":
            if not custom_url:
                return None, "Sin URL", "URL vacía"
            media, title, err = resolve_stream_source(custom_url, custom_url)
            if media:
                return media, title, ""
            return None, custom_url, err

        # Playlist channel (playstation or freak3d)
        items = CATALOG.get_items(mode)
        if not items:
            return None, f"Sin señal en {mode}", "Catálogo vacío"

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
                return media, title or cand["title"], ""
            CATALOG.mark_bad(u)
            print(f"[TV-{self.channel_id}] Saltando {u}: {err}", flush=True)

        return None, f"Reintentando {mode}...", "No se pudo resolver ningún video"

    def _run_loop(self):
        print(f"[TV-{self.channel_id}] Worker iniciado", flush=True)
        try:
            while True:
                with self.lock:
                    active_v = self.video_viewers + len(self.audio_listeners)
                    idle_elapsed = time.time() - self.last_viewer_ts
                    if active_v == 0 and idle_elapsed >= IDLE_STOP_SEC:
                        self._kill_proc_locked()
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
                    time.sleep(0.5)
                    continue

                with self.lock:
                    self.state = "tuning"

                media_url, title, err = self._pick_next_source()
                with self.lock:
                    if self.generation != gen_start:
                        continue
                    if not media_url:
                        self.state = "error"
                        self.last_error = err
                        self.current_title = f"Error: {err[:60]}"
                        time.sleep(3.0)
                        continue
                    self.current_title = title
                    self.last_error = ""

                self._stream_one_media(media_url, gen_start)
                time.sleep(0.35)
        finally:
            with self.lock:
                self._kill_proc_locked()
                self._running = False

    def _stream_one_media(self, media_url: str, gen_start: int):
        audio_r, audio_w = os.pipe()
        is_http = media_url.startswith("http://") or media_url.startswith("https://")

        cmd = ["nice", "-n", "10", FFMPEG_BIN, "-nostdin", "-loglevel", "error", "-threads", "1", "-re"]
        if is_http:
            cmd += [
                "-reconnect", "1",
                "-reconnect_streamed", "1",
                "-reconnect_on_network_error", "1",
                "-reconnect_delay_max", "3",
                "-rw_timeout", "10000000",
            ]
        vf = (
            f"scale={self.width}:{self.height}:force_original_aspect_ratio=decrease,"
            f"pad={self.width}:{self.height}:(ow-iw)/2:(oh-ih)/2:black,"
            f"fps={self.fps}"
        )
        cmd += [
            "-i", media_url,
            "-map", "0:v:0",
            "-vf", vf,
            "-c:v", "mjpeg",
            "-q:v", "7",
            "-f", "image2pipe",
            "pipe:1",
            "-map", "0:a:0?",
            "-vn",
            "-f", "s16le",
            "-ac", "1",
            "-ar", "22050",
            f"pipe:{audio_w}",
        ]

        proc = None
        try:
            proc = subprocess.Popen(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.DEVNULL,
                pass_fds=(audio_w,),
                bufsize=32768,
            )
            os.close(audio_w)
            audio_w = -1

            with self.lock:
                if self.generation != gen_start:
                    proc.kill()
                    return
                self._proc = proc
                self.state = "playing"

            def audio_reader():
                try:
                    with os.fdopen(audio_r, "rb", buffering=4096) as af:
                        while True:
                            chunk = af.read(4096)
                            if not chunk:
                                break
                            self._push_audio(chunk)
                except Exception:
                    pass

            at = threading.Thread(target=audio_reader, daemon=True)
            at.start()
            audio_r = -1  # owned by audio_reader

            buf = bytearray()
            SOI = b"\xff\xd8"
            EOI = b"\xff\xd9"
            last_check = time.time()

            while True:
                chunk = proc.stdout.read(16384) if proc.stdout else b""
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


HUBS: dict[str, ChannelHub] = {
    "playstation": ChannelHub("playstation", width=320, height=180, fps=12, is_casa70=False),
    "freak3d": ChannelHub("freak3d", width=320, height=180, fps=12, is_casa70=False),
    "casa70": ChannelHub("casa70", width=384, height=216, fps=12, is_casa70=True),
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
            self.send_response(200)
            self.send_header("Content-Type", "multipart/x-mixed-replace; boundary=sector5frame")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("Connection", "close")
            self.end_headers()
            self.close_connection = True

            last_seq = -1
            try:
                while True:
                    with hub.frame_cond:
                        if hub.frame_seq == last_seq:
                            hub.frame_cond.wait(timeout=1.5)
                        frame = hub.latest_jpeg
                        seq = hub.frame_seq
                        mode_now = hub.mode
                    if mode_now == "cosmic":
                        time.sleep(0.5)
                        continue
                    if not frame:
                        continue
                    last_seq = seq
                    header = (
                        f"--sector5frame\r\n"
                        f"Content-Type: image/jpeg\r\n"
                        f"Content-Length: {len(frame)}\r\n\r\n"
                    ).encode("ascii")
                    self.wfile.write(header)
                    self.wfile.write(frame)
                    self.wfile.write(b"\r\n")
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
            self.send_response(200)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Cache-Control", "no-store")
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
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), TvRequestHandler)
    print(f"[SECTOR5-TV] Smart TV On-Demand Relay listening on 127.0.0.1:{PORT}", flush=True)
    srv.serve_forever()

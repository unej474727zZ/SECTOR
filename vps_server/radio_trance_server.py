#!/usr/bin/env python3
"""
Sector 5 / Maracay Destructible - Live Trance Radio Relay (127.0.0.1:8085)
Streams 6 Trance variations decoded via ffmpeg to raw PCM (22050 Hz, 2ch, s16le)
so Windows & Android clients play gapless live internet radio without hiccups.
"""

import json
import os
import shutil
import subprocess
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

PORT = int(os.environ.get("SECTOR5_RADIO_PORT", "8085"))

TRANCE_CHANNELS = {
    "uplifting": {
        "label": "UPLIFTING TRANCE",
        "stations": [
            {"name": "Technolovers Uplifting Trance", "url": "https://stream.technolovers.fm/uplifting-trance?ref=radiobrowser"},
            {"name": "DFM Armin van Buuren", "url": "https://dfm.hostingradio.ru/avburren96.aacp"},
            {"name": "Play Trance Uplifting", "url": "https://streaming.playtrance.com/playtrance-uplifting-high"},
        ],
    },
    "psytrance": {
        "label": "PSYTRANCE / GOA",
        "stations": [
            {"name": "1.FM BOM Psytrance", "url": "http://strm112.1.fm/psytrance_mobile_mp3"},
            {"name": "RauteMusik Trance", "url": "https://trance-high.rautemusik.fm/?ref=radiobrowser"},
            {"name": "Psyndora Goa/Chill", "url": "http://cast.magicstreams.gr:9125/stream"},
        ],
    },
    "progressive": {
        "label": "PROGRESSIVE TRANCE",
        "stations": [
            {"name": "Technolovers Trance", "url": "https://stream.technolovers.fm/trance?ref=radiobrowser"},
            {"name": "Joint Radio Beat Trance", "url": "https://jointil.com/stream-beat"},
            {"name": "Ganorium Radio", "url": "http://stream.ganorium.com/"},
        ],
    },
    "vocal": {
        "label": "VOCAL TRANCE",
        "stations": [
            {"name": "Radioparty Vocal Trance", "url": "http://s2.radioparty.pl:8025/vocaltrance"},
            {"name": "Radio Caprice Vocal Trance", "url": "http://79.120.39.202:9031/;"},
            {"name": "Play Trance Uplifting", "url": "https://streaming.playtrance.com/playtrance-uplifting-high"},
        ],
    },
    "hardtrance": {
        "label": "TECH / HARD TRANCE",
        "stations": [
            {"name": "Skyline EFM Hard Trance", "url": "https://hard-trance.stream.laut.fm/hard-trance?pl=m3u"},
            {"name": "ADRN Hard Trance", "url": "http://abm22.com.au:8000/CONTAINER34"},
            {"name": "Truckers Rave", "url": "https://myradio24.org/eugenijus"},
        ],
    },
    "classic": {
        "label": "CLASSIC TRANCE",
        "stations": [
            {"name": "Dance Wave!", "url": "https://dancewave.online/dance.mp3"},
            {"name": "Intense Radio 256K", "url": "https://secure.live-streams.nl/main"},
            {"name": "XDDance Eurotrance", "url": "http://94.241.171.205:8000/stream"},
        ],
    },
}


class TranceRadioHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        print(f"[{time.strftime('%H:%M:%S')}] {self.address_string()} - {fmt % args}", flush=True)

    def _send_json(self, code, payload):
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_HEAD(self):
        parsed = urlparse(self.path)
        if parsed.path.endswith("/stations"):
            self.send_response(200)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        self.send_response(404)
        self.send_header("Content-Length", "0")
        self.end_headers()

    def do_GET(self):
        parsed = urlparse(self.path)
        path = parsed.path

        if path.endswith("/stations"):
            out = {}
            for cid, cinfo in TRANCE_CHANNELS.items():
                out[cid] = {
                    "label": cinfo["label"],
                    "stations": [{"name": s["name"]} for s in cinfo["stations"]],
                }
            self._send_json(200, {"style": "TRANCE", "channels": out, "sample_rate": 22050, "channels_pcm": 2})
            return

        if path.endswith("/stream"):
            qs = parse_qs(parsed.query)
            channel = (qs.get("channel") or qs.get("genre") or ["uplifting"])[0].strip().lower()
            try:
                idx = int(qs.get("idx", ["0"])[0])
            except ValueError:
                idx = 0
            if channel not in TRANCE_CHANNELS:
                self._send_json(400, {"error": "Unknown trance channel"})
                return
            ffmpeg_bin = shutil.which("ffmpeg")
            if not ffmpeg_bin:
                self._send_json(503, {"error": "ffmpeg not installed"})
                return

            stations = TRANCE_CHANNELS[channel]["stations"]
            n_st = len(stations)
            proc = None
            first_chunk = b""
            chosen_name = ""

            for attempt in range(n_st):
                st = stations[(idx + attempt) % n_st]
                cmd = [
                    ffmpeg_bin,
                    "-nostdin",
                    "-loglevel", "error",
                    "-reconnect", "1",
                    "-reconnect_streamed", "1",
                    "-reconnect_at_eof", "1",
                    "-reconnect_on_network_error", "1",
                    "-reconnect_delay_max", "3",
                    "-rw_timeout", "5000000",
                    "-user_agent", "Mozilla/5.0 (Sector5TranceRadio)",
                    "-i", st["url"],
                    "-vn",
                    "-f", "s16le",
                    "-ac", "2",
                    "-ar", "22050",
                    "pipe:1",
                ]
                try:
                    p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=8192)
                    data = p.stdout.read(4096) if p.stdout else b""
                    if data and len(data) >= 256:
                        proc = p
                        first_chunk = data
                        chosen_name = st["name"]
                        break
                    p.kill()
                    p.wait(timeout=2)
                except Exception:
                    try:
                        p.kill()
                    except Exception:
                        pass

            if not proc:
                self._send_json(502, {"error": "No live trance station reachable"})
                return

            self.send_response(200)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("X-Radio-Station", chosen_name.encode("latin-1", "ignore").decode("latin-1"))
            self.send_header("Connection", "close")
            self.end_headers()
            self.close_connection = True

            try:
                self.wfile.write(first_chunk)
                self.wfile.flush()
                while True:
                    chunk = proc.stdout.read(4096)
                    if not chunk:
                        break
                    self.wfile.write(chunk)
                    self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError, OSError):
                pass
            finally:
                try:
                    proc.kill()
                    proc.wait(timeout=2)
                except Exception:
                    pass
            return

        self._send_json(404, {"error": "Not found"})


if __name__ == "__main__":
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), TranceRadioHandler)
    print(f"[SECTOR5-RADIO] Trance Radio Relay listening on 127.0.0.1:{PORT}", flush=True)
    srv.serve_forever()

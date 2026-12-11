#!/usr/bin/env python3
"""
Monitor de logs en vivo para Maracay Destructible (Sector 5):
- Escucha PC local por HTTP en http://127.0.0.1:8765/log
- Escucha Teléfono Android por ADB (si está conectado)
- Escribe en consola (stdout) y en live_agent_console.log para la terminal del IDE.
"""

import datetime
import http.server
import json
import os
import shutil
import socketserver
import subprocess
import sys
import threading
import time

PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
LIVE_AGENT_LOG = os.path.join(PROJECT_DIR, "live_agent_console.log")
PORT = 8765

_write_lock = threading.Lock()


def emit(line: str):
    ts = datetime.datetime.now().strftime("%H:%M:%S")
    full = f"[{ts}] {line}"
    with _write_lock:
        try:
            print(full, flush=True)
        except Exception:
            pass
        try:
            with open(LIVE_AGENT_LOG, "a", encoding="utf-8") as f:
                f.write(full + "\n")
                f.flush()
        except Exception:
            pass


class LogHandler(http.server.BaseHTTPRequestHandler):
    def log_message(self, format, *args):
        return

    def do_POST(self):
        try:
            length = int(self.headers.get("Content-Length", "0"))
            raw = self.rfile.read(length).decode("utf-8", errors="replace") if length > 0 else ""
            if raw.strip():
                try:
                    data = json.loads(raw)
                    lvl = str(data.get("level", "INFO")).upper()
                    tag = str(data.get("tag", "PC"))
                    msg = str(data.get("msg", ""))
                    emit(f"[PC] [{lvl}] [{tag}] {msg}")
                except Exception:
                    emit(f"[PC] {raw.strip()}")
            self.send_response(200)
            self.end_headers()
            self.wfile.write(b"OK")
        except Exception:
            try:
                self.send_response(500)
                self.end_headers()
            except Exception:
                pass


class ReusableTCPServer(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True


def adb_watcher():
    adb = shutil.which("adb")
    if not adb:
        return
    while True:
        try:
            chk = subprocess.run([adb, "devices"], capture_output=True, text=True, timeout=5)
            lines = [l.strip() for l in chk.stdout.splitlines() if "\tdevice" in l]
            if not lines:
                time.sleep(4.0)
                continue
            proc = subprocess.Popen(
                [adb, "logcat", "-v", "raw", "godot:V", "*:S"],
                stdout=subprocess.PIPE,
                stderr=subprocess.DEVNULL,
                text=True,
                encoding="utf-8",
                errors="replace",
            )
            assert proc.stdout is not None
            for line in proc.stdout:
                s = line.strip()
                if s:
                    emit(f"[ADB] {s}")
            proc.wait()
        except Exception:
            pass
        time.sleep(3.0)


def main():
    try:
        with open(LIVE_AGENT_LOG, "a", encoding="utf-8") as f:
            pass
    except Exception:
        pass

    emit("[MONITOR] Activo — escuchando PC (:8765) + Teléfono (ADB) + VPS Live (en espera de eventos)")
    threading.Thread(target=adb_watcher, daemon=True).start()

    with ReusableTCPServer(("127.0.0.1", PORT), LogHandler) as httpd:
        httpd.serve_forever()


if __name__ == "__main__":
    main()

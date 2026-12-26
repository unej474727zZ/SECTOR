#!/usr/bin/env python3
"""
Sector 5 / Maracay Destructible - Servidor de Capturas AR Georreferenciadas (127.0.0.1:8089)
Expuesto via Nginx en http://162.35.32.113/maracay/ar_map/

Recibe paquetes ligeros {JPEG + metadatos GPS/rumbo/inclinacion} capturados en vivo desde
el Visor AR / VR Mixta del telefono (con cola offline automatica), los organiza por celda
geografica de Maracay y mantiene un indice JSONL para reconstruccion de fachadas reales y
anclaje visual del mapa.
"""

import json
import math
import os
import threading
import time
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse

PORT = int(os.environ.get("SECTOR5_ARMAP_PORT", "8089"))
DATA_ROOT = os.environ.get("SECTOR5_ARMAP_DIR", "/var/lib/sector5_ar_captures")
MAX_IMAGE_BYTES = 2 * 1024 * 1024          # 2 MB max por captura
MAX_TOTAL_DISK_BYTES = 4 * 1024 * 1024 * 1024  # 4 GB tope de seguridad

_lock = threading.Lock()
_stats = {
    "total_uploads": 0,
    "total_bytes": 0,
    "last_upload_utc": "",
    "tiles": set(),
}


def ensure_dirs():
    os.makedirs(os.path.join(DATA_ROOT, "tiles"), exist_ok=True)


def scan_existing_stats():
    ensure_dirs()
    total_files = 0
    total_bytes = 0
    tiles = set()
    tiles_dir = os.path.join(DATA_ROOT, "tiles")
    for root, _, files in os.walk(tiles_dir):
        rel = os.path.relpath(root, tiles_dir)
        for fn in files:
            fp = os.path.join(root, fn)
            try:
                sz = os.path.getsize(fp)
            except OSError:
                continue
            total_bytes += sz
            if fn.endswith(".jpg"):
                total_files += 1
                if rel != ".":
                    tiles.add(rel)
    with _lock:
        _stats["total_uploads"] = total_files
        _stats["total_bytes"] = total_bytes
        _stats["tiles"] = tiles


def compute_tile_key(lat: float, lon: float) -> str:
    if abs(lat) < 0.001 and abs(lon) < 0.001:
        return "sin_gps"
    # Celdas de ~110m x 110m (0.001 grado)
    tlat = math.floor(lat * 1000.0)
    tlon = math.floor(lon * 1000.0)
    return f"t_{tlat}_{tlon}"


def enforce_disk_quota(incoming_bytes: int):
    # Si se acerca al tope global de 4 GB, purgar las capturas mas antiguas primero
    if _stats["total_bytes"] + incoming_bytes <= MAX_TOTAL_DISK_BYTES:
        return
    tiles_dir = os.path.join(DATA_ROOT, "tiles")
    entries = []
    for root, _, files in os.walk(tiles_dir):
        for fn in files:
            if fn.endswith(".jpg"):
                fp = os.path.join(root, fn)
                try:
                    st = os.stat(fp)
                    entries.append((st.st_mtime, fp, st.st_size))
                except OSError:
                    pass
    entries.sort()
    for _, jpg_path, sz in entries:
        if _stats["total_bytes"] + incoming_bytes <= MAX_TOTAL_DISK_BYTES * 0.90:
            break
        json_path = jpg_path[:-4] + ".json"
        for p in (jpg_path, json_path):
            try:
                if os.path.exists(p):
                    s = os.path.getsize(p)
                    os.remove(p)
                    _stats["total_bytes"] = max(0, _stats["total_bytes"] - s)
            except OSError:
                pass


class ArMapHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        print(f"[AR_MAP] {self.address_string()} - {fmt % args}", flush=True)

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
        self.send_header("Access-Control-Allow-Headers", "Content-Type, X-Sector5-Meta")
        self.send_header("Content-Length", "0")
        self.end_headers()

    def do_GET(self):
        path = urlparse(self.path).path.rstrip("/")
        if path in ("", "/stats", "/health", "/api/ar_map/stats"):
            with _lock:
                payload = {
                    "ok": True,
                    "service": "sector5-armap",
                    "total_uploads": _stats["total_uploads"],
                    "total_mb": round(_stats["total_bytes"] / (1024.0 * 1024.0), 2),
                    "tiles_covered": len(_stats["tiles"]),
                    "last_upload_utc": _stats["last_upload_utc"],
                }
            self._send_json(200, payload)
            return
        self._send_json(404, {"ok": False, "error": "not_found"})

    def do_POST(self):
        path = urlparse(self.path).path.rstrip("/")
        if path not in ("/upload", "/api/ar_map/upload", ""):
            self._send_json(404, {"ok": False, "error": "not_found"})
            return

        try:
            clen = int(self.headers.get("Content-Length", "0"))
        except ValueError:
            clen = 0
        if clen <= 0 or clen > MAX_IMAGE_BYTES:
            self._send_json(400, {"ok": False, "error": "invalid_content_length", "size": clen})
            return

        img_bytes = self.rfile.read(clen)
        if len(img_bytes) < 128:
            self._send_json(400, {"ok": False, "error": "empty_image"})
            return

        meta_raw = self.headers.get("X-Sector5-Meta", "{}")
        try:
            meta = json.loads(meta_raw)
            if not isinstance(meta, dict):
                meta = {}
        except Exception:
            meta = {}

        lat = float(meta.get("lat", 0.0) or 0.0)
        lon = float(meta.get("lon", 0.0) or 0.0)
        tile = compute_tile_key(lat, lon)
        ts_utc = time.strftime("%Y%m%dT%H%M%SZ", time.gmtime())
        cap_id = f"{ts_utc}_{uuid.uuid4().hex[:8]}"

        tile_dir = os.path.join(DATA_ROOT, "tiles", tile)
        os.makedirs(tile_dir, exist_ok=True)
        jpg_path = os.path.join(tile_dir, f"{cap_id}.jpg")
        json_path = os.path.join(tile_dir, f"{cap_id}.json")
        idx_path = os.path.join(DATA_ROOT, "captures_index.jsonl")

        record = {
            "id": cap_id,
            "tile": tile,
            "received_utc": ts_utc,
            "bytes": len(img_bytes),
            "lat": lat,
            "lon": lon,
            "accuracy_m": float(meta.get("accuracy_m", 999.0) or 999.0),
            "azimuth_deg": float(meta.get("azimuth_deg", 0.0) or 0.0),
            "pitch_deg": float(meta.get("pitch_deg", 0.0) or 0.0),
            "roll_deg": float(meta.get("roll_deg", 0.0) or 0.0),
            "local_x": float(meta.get("local_x", 0.0) or 0.0),
            "local_z": float(meta.get("local_z", 0.0) or 0.0),
            "player": str(meta.get("player", ""))[:48],
            "device": str(meta.get("device", ""))[:64],
            "vr_mode": bool(meta.get("vr_mode", False)),
            "file": f"tiles/{tile}/{cap_id}.jpg",
        }

        with _lock:
            enforce_disk_quota(len(img_bytes) + 1024)
            with open(jpg_path, "wb") as fj:
                fj.write(img_bytes)
            with open(json_path, "w", encoding="utf-8") as fm:
                json.dump(record, fm, ensure_ascii=False, indent=2)
            with open(idx_path, "a", encoding="utf-8") as fi:
                fi.write(json.dumps(record, ensure_ascii=False) + "\n")
            _stats["total_uploads"] += 1
            _stats["total_bytes"] += len(img_bytes)
            _stats["last_upload_utc"] = ts_utc
            _stats["tiles"].add(tile)
            total_up = _stats["total_uploads"]

        self._send_json(200, {"ok": True, "id": cap_id, "tile": tile, "total_uploads": total_up})


def main():
    scan_existing_stats()
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), ArMapHandler)
    print(f"[AR_MAP] Escuchando en http://127.0.0.1:{PORT} | dir={DATA_ROOT} | capturas={_stats['total_uploads']}", flush=True)
    srv.serve_forever()


if __name__ == "__main__":
    main()

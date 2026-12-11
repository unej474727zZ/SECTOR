#!/usr/bin/env python3
"""
Sector 5 / Maracay Destructible - Social Chat & Ephemeral Media Server (127.0.0.1:8086)
Expuesto via Nginx en http://162.35.32.113/maracay/chat/

Caracteristicas:
- Asignacion automatica consecutiva de nombres disponibles (player_01, player_02, ...)
  cuando el jugador no elige nombre propio.
- Canales: Global, Proximidad (<= 45m), y Chats Privados 1-a-1 con invitacion a multiples jugadores.
- Adjuntos multimedia: imagenes, audio/notas de voz, videos (con miniatura ffmpeg) y documentos.
- Limite estricto por archivo: 25 MB (26,214,400 bytes).
- Auto-borrado INMEDIATO de todos los archivos del jugador al abandonar el juego (leave o timeout 45s)
  + purga de huerfanos al arrancar + cuota global maxima de seguridad para no saturar nunca el VPS.
"""

import json
import mimetypes
import os
import re
import shutil
import subprocess
import threading
import time
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, unquote, urlparse

PORT = int(os.environ.get("SECTOR5_CHAT_PORT", "8086"))
MEDIA_ROOT = os.environ.get("SECTOR5_CHAT_MEDIA_DIR", "/var/lib/sector5_chat_media")
MAX_FILE_BYTES = 25 * 1024 * 1024  # 25 MB exactos
MAX_TOTAL_DISK_BYTES = 2 * 1024 * 1024 * 1024  # 2 GB tope global de seguridad
SESSION_TIMEOUT_SEC = 45.0
PROXIMITY_RADIUS_M = 48.0
MAX_MESSAGES_PER_ROOM = 160
POLL_WAIT_MAX_SEC = 10.0

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"}
AUDIO_EXTS = {".wav", ".ogg", ".mp3", ".m4a", ".aac", ".opus"}
VIDEO_EXTS = {".mp4", ".webm", ".mov", ".mkv", ".avi", ".3gp", ".ogv"}
DOC_EXTS = {
    ".pdf", ".txt", ".md", ".csv", ".json", ".xml", ".log",
    ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
    ".odt", ".ods", ".rtf", ".zip", ".rar", ".7z", ".tar", ".gz",
}

_lock = threading.Lock()
_cond = threading.Condition(_lock)
_next_event_id = 1
_next_room_num = 1

# Estado en memoria (efimero, nunca satura disco)
_sessions = {}   # session_id -> dict
_rooms = {}      # room_id -> dict (solo privadas; 'global' y 'proximity' son virtuales)
_messages = []   # lista global acotada de mensajes con id incremental
_files = {}      # file_id -> metadata dict


def now_ts() -> float:
    return time.time()


def now_hhmm() -> str:
    # Hora Venezuela VET (UTC-4)
    t = time.gmtime(time.time() - 4 * 3600)
    return time.strftime("%H:%M", t)


def sanitize_filename(name: str) -> str:
    base = os.path.basename((name or "archivo").strip())
    base = re.sub(r"[^A-Za-z0-9._\- ]+", "_", base).strip(" .")
    if not base:
        base = "archivo.bin"
    return base[:96]


def classify_media(filename: str, hinted_kind: str = "") -> str:
    ext = os.path.splitext(filename)[1].lower()
    if hinted_kind in ("image", "audio", "video", "doc"):
        if hinted_kind == "image" and ext in IMAGE_EXTS:
            return "image"
        if hinted_kind == "audio" and ext in AUDIO_EXTS:
            return "audio"
        if hinted_kind == "video" and ext in VIDEO_EXTS:
            return "video"
        if hinted_kind == "doc":
            return "doc"
    if ext in IMAGE_EXTS:
        return "image"
    if ext in AUDIO_EXTS:
        return "audio"
    if ext in VIDEO_EXTS:
        return "video"
    return "doc"


def allocate_player_name_locked(desired: str, exclude_sid: str = "") -> str:
    used_lower = {
        s["name"].lower()
        for sid, s in _sessions.items()
        if sid != exclude_sid
    }
    clean = re.sub(r"[\r\n\t]+", " ", (desired or "")).strip()[:20]
    lower_clean = clean.lower()

    # Si no eligio nombre propio (o dejo generico Operador / AUTO / player_XX), asignar consecutivo disponible
    if not clean or lower_clean in ("operador", "auto", "player"):
        n = 1
        while True:
            cand = f"player_{n:02d}"
            if cand.lower() not in used_lower:
                return cand
            n += 1

    # Si eligio nombre propio y no esta en uso, respetarlo exactamente
    if lower_clean not in used_lower:
        return clean

    # Si ese nombre propio ya esta ocupado por otro jugador activo, desambiguar suavemente
    suffix = 2
    while True:
        cand = f"{clean[:16]}_{suffix}"
        if cand.lower() not in used_lower:
            return cand
        suffix += 1


def next_id_locked() -> int:
    global _next_event_id
    val = _next_event_id
    _next_event_id += 1
    return val


def add_message_locked(room_id: str, sender_sid: str, sender_name: str, text: str,
                       file_info: dict = None, pos=None, system: bool = False):
    msg_id = next_id_locked()
    msg = {
        "id": msg_id,
        "room_id": room_id,
        "sender_sid": sender_sid,
        "sender_name": sender_name,
        "text": (text or "")[:1200],
        "time": now_hhmm(),
        "ts": now_ts(),
        "system": system,
        "pos": pos if pos is not None else [0.0, 0.0, 0.0],
        "file": file_info,
    }
    _messages.append(msg)
    if len(_messages) > 600:
        del _messages[:-450]
    _cond.notify_all()
    return msg


def delete_file_from_disk(meta: dict):
    for key in ("path", "thumb_path"):
        p = meta.get(key)
        if p and os.path.isfile(p):
            try:
                os.remove(p)
            except OSError:
                pass


def purge_session_files_locked(sid: str) -> int:
    removed_ids = []
    for fid, meta in list(_files.items()):
        if meta.get("owner_sid") == sid:
            delete_file_from_disk(meta)
            meta["deleted"] = True
            _files.pop(fid, None)
            removed_ids.append(fid)

    # Marcar adjuntos en historial de mensajes como eliminados
    if removed_ids:
        removed_set = set(removed_ids)
        for m in _messages:
            f = m.get("file")
            if f and f.get("file_id") in removed_set:
                f["deleted"] = True
                f["thumb_url"] = ""
                f["url"] = ""

    # Borrar carpeta de la sesion si existe
    sess_dir = os.path.join(MEDIA_ROOT, sid)
    if os.path.isdir(sess_dir):
        shutil.rmtree(sess_dir, ignore_errors=True)

    return len(removed_ids)


def remove_session_locked(sid: str, reason: str = "salio"):
    sess = _sessions.pop(sid, None)
    if not sess:
        return
    name = sess.get("name", "player")
    deleted_count = purge_session_files_locked(sid)

    # Remover de salas privadas y borrar salas privadas que queden vacias
    for rid, room in list(_rooms.items()):
        if sid in room["members"]:
            room["members"].discard(sid)
            if len(room["members"]) == 0:
                _rooms.pop(rid, None)
            else:
                add_message_locked(
                    rid, "SYSTEM", "SISTEMA",
                    f"{name} abandonó el juego ({reason})." + (f" Sus {deleted_count} archivo(s) fueron eliminados." if deleted_count else ""),
                    system=True,
                )

    print(f"[CHAT] Sesion cerrada: {name} ({sid}) | motivo={reason} | archivos_borrados={deleted_count}", flush=True)
    _cond.notify_all()


def total_disk_usage_locked() -> int:
    return sum(int(m.get("size", 0)) for m in _files.values())


def serialize_room_for_session_locked(room: dict, my_sid: str) -> dict:
    members_info = []
    for msid in sorted(room["members"]):
        s = _sessions.get(msid)
        if s:
            members_info.append({"sid": msid, "name": s["name"], "avatar_id": s["avatar_id"]})
    other_names = [m["name"] for m in members_info if m["sid"] != my_sid]
    if not other_names:
        title = "Privado (solo tú)"
    elif len(other_names) == 1:
        title = other_names[0]
    else:
        title = f"{other_names[0]} +{len(other_names) - 1}"
    return {
        "room_id": room["room_id"],
        "title": title,
        "members": members_info,
        "updated_id": room.get("updated_id", 0),
    }


def serialize_players_locked() -> list:
    out = []
    for sid, s in _sessions.items():
        out.append({
            "sid": sid,
            "name": s["name"],
            "avatar_id": s["avatar_id"],
            "pos": s["pos"],
        })
    out.sort(key=lambda x: x["name"].lower())
    return out


def message_visible_to_session_locked(msg: dict, sess: dict) -> bool:
    rid = msg["room_id"]
    if rid == "global":
        return True
    if rid == "proximity":
        if msg["sender_sid"] == sess["sid"] or msg.get("system"):
            return True
        p1 = msg.get("pos") or [0.0, 0.0, 0.0]
        p2 = sess.get("pos") or [0.0, 0.0, 0.0]
        dx = float(p1[0]) - float(p2[0])
        dz = float(p1[2]) - float(p2[2])
        return (dx * dx + dz * dz) <= (PROXIMITY_RADIUS_M * PROXIMITY_RADIUS_M)
    room = _rooms.get(rid)
    if not room:
        return False
    return sess["sid"] in room["members"]


def generate_thumbnail_async(file_id: str, src_path: str, thumb_path: str, kind: str):
    if not shutil.which("ffmpeg"):
        return
    try:
        if kind == "video":
            cmd = [
                "ffmpeg", "-y", "-loglevel", "error",
                "-ss", "00:00:00.5", "-i", src_path,
                "-frames:v", "1", "-vf", "scale='min(480,iw)':-2",
                "-q:v", "6", thumb_path,
            ]
        elif kind == "image":
            cmd = [
                "ffmpeg", "-y", "-loglevel", "error",
                "-i", src_path,
                "-frames:v", "1", "-vf", "scale='min(480,iw)':-2",
                "-q:v", "5", thumb_path,
            ]
        else:
            return
        res = subprocess.run(cmd, timeout=12)
        if res.returncode == 0 and os.path.isfile(thumb_path) and os.path.getsize(thumb_path) > 0:
            with _lock:
                meta = _files.get(file_id)
                if meta and not meta.get("deleted"):
                    meta["thumb_path"] = thumb_path
                    meta["has_thumb"] = True
                    # Actualizar mensajes que referencien este file_id
                    for m in _messages:
                        f = m.get("file")
                        if f and f.get("file_id") == file_id and not f.get("deleted"):
                            f["has_thumb"] = True
                            f["thumb_url"] = f"/maracay/chat/api/files/{file_id}/thumb"
                    _cond.notify_all()
                else:
                    # El dueño ya se fue mientras ffmpeg terminaba -> borrar inmediatamente
                    try:
                        os.remove(thumb_path)
                    except OSError:
                        pass
    except Exception:
        try:
            if os.path.isfile(thumb_path):
                os.remove(thumb_path)
        except OSError:
            pass


def watchdog_loop():
    while True:
        time.sleep(10)
        cutoff = now_ts() - SESSION_TIMEOUT_SEC
        with _lock:
            expired = [sid for sid, s in _sessions.items() if s["last_seen"] < cutoff]
            for sid in expired:
                remove_session_locked(sid, reason="desconexion/timeout")
            # Limpiar carpetas huerfanas en disco
            if os.path.isdir(MEDIA_ROOT):
                active_sids = set(_sessions.keys())
                for entry in os.listdir(MEDIA_ROOT):
                    if entry not in active_sids:
                        shutil.rmtree(os.path.join(MEDIA_ROOT, entry), ignore_errors=True)


class ChatHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        return

    def send_json(self, code: int, obj: dict):
        data = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def read_json_body(self) -> dict:
        length = int(self.headers.get("Content-Length", "0") or "0")
        if length <= 0 or length > 256 * 1024:
            return {}
        raw = self.rfile.read(length)
        try:
            return json.loads(raw.decode("utf-8", errors="replace"))
        except Exception:
            return {}

    def do_GET(self):
        parsed = urlparse(self.path)
        path = parsed.path
        qs = parse_qs(parsed.query)

        if path.endswith("/api/health") or path == "/health":
            with _lock:
                disk_mb = round(total_disk_usage_locked() / (1024 * 1024), 2)
                st = os.statvfs(MEDIA_ROOT) if os.path.isdir(MEDIA_ROOT) else os.statvfs("/")
                free_gb = round((st.f_bavail * st.f_frsize) / (1024 ** 3), 2)
                self.send_json(200, {
                    "ok": True,
                    "players_online": len(_sessions),
                    "player_names": sorted(s["name"] for s in _sessions.values()),
                    "optimal_min": 8,
                    "optimal_max": 12,
                    "max_players": 12,
                    "private_rooms": len(_rooms),
                    "active_files": len(_files),
                    "media_used_mb": disk_mb,
                    "max_file_mb": 25,
                    "vps_free_gb": free_gb,
                })
            return

        if path.endswith("/api/poll"):
            sid = (qs.get("session_id") or [""])[0]
            try:
                since_id = int((qs.get("since_id") or ["0"])[0])
            except ValueError:
                since_id = 0
            try:
                wait_sec = min(POLL_WAIT_MAX_SEC, max(0.0, float((qs.get("wait") or ["6"])[0])))
            except ValueError:
                wait_sec = 6.0

            deadline = time.monotonic() + wait_sec
            with _lock:
                sess = _sessions.get(sid)
                if not sess:
                    self.send_json(404, {"error": "session_not_found"})
                    return
                sess["last_seen"] = now_ts()

                def collect_updates():
                    msgs = [
                        m for m in _messages
                        if m["id"] > since_id and message_visible_to_session_locked(m, sess)
                    ]
                    return msgs

                new_msgs = collect_updates()
                last_sig = (qs.get("sig") or [""])[0]

                def compute_sig():
                    my_rooms = [
                        serialize_room_for_session_locked(r, sid)
                        for r in _rooms.values()
                        if sid in r["members"]
                    ]
                    players = serialize_players_locked()
                    deleted_fids = [
                        m["file"]["file_id"]
                        for m in _messages
                        if m.get("file") and m["file"].get("deleted")
                    ][-40:]
                    sig_str = f"{len(players)}:{','.join(p['name'] for p in players)}|{len(my_rooms)}:{','.join(r['room_id']+':'+str(len(r['members'])) for r in my_rooms)}|{len(deleted_fids)}"
                    return my_rooms, players, deleted_fids, sig_str

                my_rooms, players, deleted_fids, sig_str = compute_sig()
                while not new_msgs and sig_str == last_sig and time.monotonic() < deadline:
                    rem = deadline - time.monotonic()
                    if rem <= 0:
                        break
                    _cond.wait(timeout=min(rem, 2.0))
                    if sid not in _sessions:
                        self.send_json(404, {"error": "session_closed"})
                        return
                    sess = _sessions[sid]
                    sess["last_seen"] = now_ts()
                    new_msgs = collect_updates()
                    my_rooms, players, deleted_fids, sig_str = compute_sig()

                max_id = since_id
                if _messages:
                    max_id = max(max_id, _messages[-1]["id"])

                self.send_json(200, {
                    "ok": True,
                    "session_id": sid,
                    "player_name": sess["name"],
                    "last_id": max_id,
                    "sig": sig_str,
                    "messages": new_msgs,
                    "players": players,
                    "private_rooms": my_rooms,
                    "deleted_files": deleted_fids,
                })
            return

        # Descargar archivo o miniatura: /api/files/<file_id> o /api/files/<file_id>/thumb
        m_file = re.search(r"/api/files/([A-Za-z0-9_-]+)(/thumb)?$", path)
        if m_file:
            fid = m_file.group(1)
            is_thumb = bool(m_file.group(2))
            with _lock:
                meta = _files.get(fid)
                if not meta or meta.get("deleted"):
                    self.send_json(410, {"error": "file_deleted_owner_left"})
                    return
                fpath = meta.get("thumb_path") if is_thumb else meta.get("path")
                if is_thumb and (not fpath or not os.path.isfile(fpath)):
                    # Si es imagen pequena sin thumb generado aun, servir original
                    if meta.get("kind") == "image" and os.path.isfile(meta.get("path", "")):
                        fpath = meta["path"]
                    else:
                        self.send_json(404, {"error": "thumb_not_ready"})
                        return
                if not fpath or not os.path.isfile(fpath):
                    self.send_json(410, {"error": "file_missing"})
                    return
                fname = meta["name"]
                ctype = "image/jpeg" if is_thumb else (meta.get("mime") or "application/octet-stream")
                fsize = os.path.getsize(fpath)

            self.send_response(200)
            self.send_header("Content-Type", ctype)
            self.send_header("Content-Length", str(fsize))
            if not is_thumb:
                self.send_header("Content-Disposition", f'inline; filename="{fname}"')
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            try:
                with open(fpath, "rb") as f:
                    while True:
                        chunk = f.read(65536)
                        if not chunk:
                            break
                        self.wfile.write(chunk)
            except OSError:
                pass
            return

        self.send_json(404, {"error": "not_found"})

    def do_POST(self):
        parsed = urlparse(self.path)
        path = parsed.path

        if path.endswith("/api/session/join"):
            body = self.read_json_body()
            desired = str(body.get("desired_name") or "")
            avatar_id = int(body.get("avatar_id") or 0)
            pos = body.get("pos") or [0.0, 0.0, 0.0]
            req_sid = re.sub(r"[^A-Za-z0-9_-]", "", str(body.get("session_id") or ""))[:36]

            with _lock:
                if req_sid and req_sid in _sessions:
                    sid = req_sid
                    sess = _sessions[sid]
                    if desired.strip():
                        sess["name"] = allocate_player_name_locked(desired, exclude_sid=sid)
                    sess["avatar_id"] = avatar_id
                    sess["pos"] = pos
                    sess["last_seen"] = now_ts()
                else:
                    sid = req_sid if len(req_sid) >= 8 else uuid.uuid4().hex[:16]
                    assigned_name = allocate_player_name_locked(desired)
                    sess = {
                        "sid": sid,
                        "name": assigned_name,
                        "avatar_id": avatar_id,
                        "pos": pos,
                        "last_seen": now_ts(),
                        "joined_at": now_ts(),
                    }
                    _sessions[sid] = sess
                    print(f"[CHAT] Jugador conectado: {assigned_name} ({sid})", flush=True)
                    _cond.notify_all()

                my_rooms = [
                    serialize_room_for_session_locked(r, sid)
                    for r in _rooms.values()
                    if sid in r["members"]
                ]
                recent = [
                    m for m in _messages[-40:]
                    if message_visible_to_session_locked(m, sess)
                ]
                last_id = _messages[-1]["id"] if _messages else 0
                self.send_json(200, {
                    "ok": True,
                    "session_id": sid,
                    "player_name": sess["name"],
                    "last_id": last_id,
                    "players": serialize_players_locked(),
                    "private_rooms": my_rooms,
                    "messages": recent,
                    "max_file_mb": 25,
                })
            return

        if path.endswith("/api/session/heartbeat"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            with _lock:
                sess = _sessions.get(sid)
                if not sess:
                    self.send_json(404, {"error": "session_not_found"})
                    return
                sess["last_seen"] = now_ts()
                if isinstance(body.get("pos"), list) and len(body["pos"]) == 3:
                    sess["pos"] = body["pos"]
                self.send_json(200, {"ok": True, "player_name": sess["name"]})
            return

        if path.endswith("/api/session/leave"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            with _lock:
                remove_session_locked(sid, reason="salio del juego")
            self.send_json(200, {"ok": True})
            return

        if path.endswith("/api/rooms/private/create"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            targets = body.get("target_sids") or []
            if isinstance(targets, str):
                targets = [targets]

            with _lock:
                sess = _sessions.get(sid)
                if not sess:
                    self.send_json(404, {"error": "session_not_found"})
                    return
                sess["last_seen"] = now_ts()
                valid_targets = [t for t in targets if t in _sessions and t != sid]
                if not valid_targets:
                    self.send_json(400, {"error": "no_valid_targets"})
                    return

                desired_set = {sid, *valid_targets}
                # Reutilizar sala privada 1-a-1 existente si coincide exactamente el conjunto
                for existing in _rooms.values():
                    if existing["members"] == desired_set:
                        self.send_json(200, {
                            "ok": True,
                            "room": serialize_room_for_session_locked(existing, sid),
                        })
                        return

                global _next_room_num
                rid = f"priv_{_next_room_num:04d}"
                _next_room_num += 1
                room = {
                    "room_id": rid,
                    "creator_sid": sid,
                    "members": set(desired_set),
                    "updated_id": next_id_locked(),
                }
                _rooms[rid] = room
                target_names = ", ".join(_sessions[t]["name"] for t in valid_targets)
                add_message_locked(
                    rid, "SYSTEM", "SISTEMA",
                    f"{sess['name']} abrió un chat privado con {target_names}. Puedes invitar más jugadores en 👥.",
                    system=True,
                )
                self.send_json(200, {
                    "ok": True,
                    "room": serialize_room_for_session_locked(room, sid),
                })
            return

        if path.endswith("/api/rooms/private/invite"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            rid = str(body.get("room_id") or "")
            target_sid = str(body.get("target_sid") or "")

            with _lock:
                sess = _sessions.get(sid)
                target = _sessions.get(target_sid)
                room = _rooms.get(rid)
                if not sess or not room or sid not in room["members"]:
                    self.send_json(403, {"error": "forbidden_or_missing_room"})
                    return
                if not target:
                    self.send_json(404, {"error": "target_offline"})
                    return
                if target_sid not in room["members"]:
                    room["members"].add(target_sid)
                    room["updated_id"] = next_id_locked()
                    add_message_locked(
                        rid, "SYSTEM", "SISTEMA",
                        f"{sess['name']} invitó a {target['name']} al chat privado.",
                        system=True,
                    )
                self.send_json(200, {
                    "ok": True,
                    "room": serialize_room_for_session_locked(room, sid),
                })
            return

        if path.endswith("/api/rooms/private/leave"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            rid = str(body.get("room_id") or "")
            with _lock:
                sess = _sessions.get(sid)
                room = _rooms.get(rid)
                if sess and room and sid in room["members"]:
                    room["members"].discard(sid)
                    room["updated_id"] = next_id_locked()
                    if len(room["members"]) == 0:
                        _rooms.pop(rid, None)
                    else:
                        add_message_locked(rid, "SYSTEM", "SISTEMA", f"{sess['name']} salió del chat privado.", system=True)
                    _cond.notify_all()
            self.send_json(200, {"ok": True})
            return

        if path.endswith("/api/messages/send"):
            body = self.read_json_body()
            sid = str(body.get("session_id") or "")
            rid = str(body.get("room_id") or "global")
            text = str(body.get("text") or "").strip()
            file_id = str(body.get("file_id") or "").strip()
            pos = body.get("pos")

            with _lock:
                sess = _sessions.get(sid)
                if not sess:
                    self.send_json(404, {"error": "session_not_found"})
                    return
                sess["last_seen"] = now_ts()
                if isinstance(pos, list) and len(pos) == 3:
                    sess["pos"] = pos

                if rid not in ("global", "proximity"):
                    room = _rooms.get(rid)
                    if not room or sid not in room["members"]:
                        self.send_json(403, {"error": "not_in_room"})
                        return

                file_payload = None
                if file_id:
                    meta = _files.get(file_id)
                    if not meta or meta.get("deleted") or meta.get("owner_sid") != sid:
                        self.send_json(400, {"error": "invalid_file_id"})
                        return
                    file_payload = {
                        "file_id": file_id,
                        "name": meta["name"],
                        "kind": meta["kind"],
                        "size": meta["size"],
                        "mime": meta["mime"],
                        "url": f"/maracay/chat/api/files/{file_id}",
                        "has_thumb": meta.get("has_thumb", False),
                        "thumb_url": f"/maracay/chat/api/files/{file_id}/thumb" if meta.get("has_thumb") else "",
                        "deleted": False,
                    }

                if not text and not file_payload:
                    self.send_json(400, {"error": "empty_message"})
                    return

                msg = add_message_locked(rid, sid, sess["name"], text, file_info=file_payload, pos=sess["pos"])
                self.send_json(200, {"ok": True, "message": msg})
            return

        if path.endswith("/api/files/upload"):
            sid = self.headers.get("X-Session-Id", "").strip()
            raw_fname = unquote(self.headers.get("X-File-Name", "archivo.bin"))
            hinted_kind = self.headers.get("X-Media-Kind", "").strip().lower()
            try:
                content_len = int(self.headers.get("Content-Length", "0") or "0")
            except ValueError:
                content_len = 0

            if content_len <= 0:
                self.send_json(400, {"error": "empty_upload"})
                return
            if content_len > MAX_FILE_BYTES:
                self.send_json(413, {"error": "file_too_large_max_25mb", "max_bytes": MAX_FILE_BYTES})
                return

            with _lock:
                sess = _sessions.get(sid)
                if not sess:
                    self.send_json(404, {"error": "session_not_found"})
                    return
                sess["last_seen"] = now_ts()
                if total_disk_usage_locked() + content_len > MAX_TOTAL_DISK_BYTES:
                    self.send_json(507, {"error": "vps_media_quota_reached"})
                    return

            fname = sanitize_filename(raw_fname)
            kind = classify_media(fname, hinted_kind)
            mime = mimetypes.guess_type(fname)[0] or "application/octet-stream"
            fid = uuid.uuid4().hex[:14]
            sess_dir = os.path.join(MEDIA_ROOT, sid)
            os.makedirs(sess_dir, exist_ok=True)
            dst_path = os.path.join(sess_dir, f"{fid}_{fname}")
            thumb_path = os.path.join(sess_dir, f"{fid}_thumb.jpg")

            written = 0
            try:
                with open(dst_path, "wb") as out:
                    remaining = content_len
                    while remaining > 0:
                        chunk = self.rfile.read(min(65536, remaining))
                        if not chunk:
                            break
                        written += len(chunk)
                        if written > MAX_FILE_BYTES:
                            out.close()
                            os.remove(dst_path)
                            self.send_json(413, {"error": "file_too_large_max_25mb"})
                            return
                        out.write(chunk)
                        remaining -= len(chunk)
            except Exception as e:
                if os.path.isfile(dst_path):
                    try:
                        os.remove(dst_path)
                    except OSError:
                        pass
                self.send_json(500, {"error": f"upload_failed: {e}"})
                return

            with _lock:
                # Re-verificar que el jugador no haya salido durante la subida
                if sid not in _sessions:
                    if os.path.isfile(dst_path):
                        try:
                            os.remove(dst_path)
                        except OSError:
                            pass
                    self.send_json(410, {"error": "session_closed_during_upload"})
                    return

                has_thumb = (kind == "image")
                meta = {
                    "file_id": fid,
                    "owner_sid": sid,
                    "name": fname,
                    "kind": kind,
                    "size": written,
                    "mime": mime,
                    "path": dst_path,
                    "thumb_path": "",
                    "has_thumb": has_thumb,
                    "deleted": False,
                    "uploaded_at": now_ts(),
                }
                _files[fid] = meta

            if kind in ("image", "video"):
                threading.Thread(
                    target=generate_thumbnail_async,
                    args=(fid, dst_path, thumb_path, kind),
                    daemon=True,
                ).start()

            print(f"[CHAT] Archivo subido: {fname} ({written/1024:.1f} KB, {kind}) por {sid}", flush=True)
            self.send_json(200, {
                "ok": True,
                "file_id": fid,
                "name": fname,
                "kind": kind,
                "size": written,
                "url": f"/maracay/chat/api/files/{fid}",
                "thumb_url": f"/maracay/chat/api/files/{fid}/thumb" if kind in ("image", "video") else "",
            })
            return

        self.send_json(404, {"error": "not_found"})


def main():
    # Purgar cualquier archivo temporal huerfano de reinicios previos
    if os.path.isdir(MEDIA_ROOT):
        shutil.rmtree(MEDIA_ROOT, ignore_errors=True)
    os.makedirs(MEDIA_ROOT, exist_ok=True)

    threading.Thread(target=watchdog_loop, daemon=True).start()
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), ChatHandler)
    print(f"[SECTOR5-CHAT] Servidor Social + Multimedia (max 25MB, auto-borrado) en 127.0.0.1:{PORT} | media={MEDIA_ROOT}", flush=True)
    srv.serve_forever()


if __name__ == "__main__":
    main()

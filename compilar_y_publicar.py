import argparse
import ctypes
import datetime
import glob
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile

# Ejecutar siempre a prioridad BAJA (IDLE + I/O background) y reservando CPU 0 y CPU 1 para Windows/ratón/DWM
def _calc_low_impact_affinity_mask() -> int:
    ncpu = os.cpu_count() or 1
    if ncpu >= 4:
        usable = max(1, min(4, ncpu // 2))
        mask = 0
        for i in range(2, min(ncpu, 2 + usable)):
            mask |= (1 << i)
        return mask
    if ncpu == 3:
        return 1 << 2
    return 1 << (ncpu - 1)


def _apply_low_impact_limits(handle=None):
    if os.name != "nt":
        return
    try:
        k32 = ctypes.windll.kernel32
        h = handle if handle is not None else k32.GetCurrentProcess()
        if handle is None:
            k32.SetPriorityClass(h, 0x00100000)  # PROCESS_MODE_BACKGROUND_BEGIN (baja CPU + I/O disco + RAM)
        else:
            k32.SetPriorityClass(h, 0x00000040)  # IDLE_PRIORITY_CLASS
        k32.SetProcessAffinityMask(h, ctypes.c_size_t(_calc_low_impact_affinity_mask()))
    except Exception:
        pass


_apply_low_impact_limits()

PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
META_FILE = os.path.join(PROJECT_DIR, "build_meta.json")
BOOT_CS = os.path.join(PROJECT_DIR, "BootUpdater.cs")
EXPORT_CFG = os.path.join(PROJECT_DIR, "export_presets.cfg")

BUILD_DIR = os.path.join(PROJECT_DIR, "build")
LIVE_LOG_FILE = os.path.join(BUILD_DIR, "compilacion_live.log")
WIN_DIR = os.path.join(BUILD_DIR, "windows")
AND_DIR = os.path.join(BUILD_DIR, "android")
WEB_DIR = os.path.join(BUILD_DIR, "web")

WIN_EXE = os.path.join(WIN_DIR, "Sector5_Maracay.exe")
WIN_ZIP = os.path.join(WEB_DIR, "Sector5_Windows.zip")
APK_FILE = os.path.join(AND_DIR, "Sector5_Maracay.apk")
PCK_FILE = os.path.join(WEB_DIR, "patch.pck")

GODOT_CANDIDATES = [
    r"D:\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe",
    r"D:\o_s_s\engine\Godot_v4.7.2-stable_mono_win64_console.exe",
]

VPS_HOST = "root@162.35.32.113"
VPS_REMOTE_DIR = "/var/www/html/maracay"
BASE_URL = "http://162.35.32.113/maracay"


def find_godot() -> str:
    for p in GODOT_CANDIDATES:
        if os.path.isfile(p):
            return p
    raise FileNotFoundError("No se encontró Godot_v4.7.2-stable_mono_win64_console.exe")


def load_meta() -> dict:
    if os.path.isfile(META_FILE):
        with open(META_FILE, "r", encoding="utf-8") as f:
            return json.load(f)
    return {
        "bin_version": 1,
        "bin_version_name": "1.0",
        "pck_version": 1,
        "changelog": "Zona Cero: La Coromoto (1,164 edificios destructibles, combate táctico, auto-updater OTA).",
    }


def save_meta(meta: dict):
    with open(META_FILE, "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2, ensure_ascii=False)


def sync_version_in_sources(meta: dict):
    bv = int(meta["bin_version"])
    bname = str(meta["bin_version_name"])
    pv = int(meta["pck_version"])

    with open(BOOT_CS, "r", encoding="utf-8") as f:
        cs = f.read()
    cs = re.sub(r"public const int LocalBinVersion = \d+;", f"public const int LocalBinVersion = {bv};", cs)
    cs = re.sub(r'public const string LocalBinVersionName = "[^"]+";', f'public const string LocalBinVersionName = "{bname}";', cs)
    cs = re.sub(r"public const int DefaultLocalPckVersion = \d+;", f"public const int DefaultLocalPckVersion = {pv};", cs)
    with open(BOOT_CS, "w", encoding="utf-8") as f:
        f.write(cs)

    with open(EXPORT_CFG, "r", encoding="utf-8") as f:
        cfg = f.read()
    cfg = re.sub(r"version/code=\d+", f"version/code={bv}", cfg)
    cfg = re.sub(r'version/name="[^"]+"', f'version/name="{bname}"', cfg)
    with open(EXPORT_CFG, "w", encoding="utf-8") as f:
        f.write(cfg)


_live_log_fp = None


class _LiveTee:
    """Duplica stdout/stderr en tiempo real al archivo compilacion_live.log (unbuffered)."""
    def __init__(self, orig_stream, log_fp):
        self._orig = orig_stream
        self._log = log_fp

    def write(self, data):
        if not data:
            return 0
        try:
            self._orig.write(data)
            self._orig.flush()
        except Exception:
            pass
        try:
            self._log.write(data)
            self._log.flush()
        except Exception:
            pass
        return len(data)

    def flush(self):
        try:
            self._orig.flush()
        except Exception:
            pass
        try:
            self._log.flush()
        except Exception:
            pass

    def isatty(self):
        return False


def init_live_log():
    global _live_log_fp
    os.makedirs(BUILD_DIR, exist_ok=True)
    _live_log_fp = open(LIVE_LOG_FILE, "w", encoding="utf-8", errors="replace", buffering=1)
    now = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    _live_log_fp.write(f"=====================================================================\n")
    _live_log_fp.write(f"[LIVE] SECTOR 5 COMPILADOR — INICIO {now}\n")
    _live_log_fp.write(f"=====================================================================\n")
    _live_log_fp.flush()
    sys.stdout = _LiveTee(sys.stdout, _live_log_fp)
    sys.stderr = _LiveTee(sys.stderr, _live_log_fp)


def run_cmd(cmd, cwd=PROJECT_DIR):
    ts = datetime.datetime.now().strftime("%H:%M:%S")
    print(f"[{ts}] >> {' '.join(cmd)}", flush=True)
    env = os.environ.copy()
    env.setdefault("MSBUILDDISABLENODEREUSE", "1")
    env.setdefault("DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER", "1")
    env.setdefault("DOTNET_PROCESSOR_COUNT", "2")
    env.setdefault("GRADLE_OPTS", "-Xmx1536m -Dorg.gradle.workers.max=1 -Dorg.gradle.daemon=false")
    cflags = 0x00000040 if os.name == "nt" else 0  # IDLE_PRIORITY_CLASS -> cero lag en ratón/UI
    proc = subprocess.Popen(
        cmd,
        cwd=cwd,
        env=env,
        creationflags=cflags,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
        encoding="utf-8",
        errors="replace",
        bufsize=1,
    )
    if os.name == "nt":
        try:
            _apply_low_impact_limits(int(proc._handle))
        except Exception:
            pass
    assert proc.stdout is not None
    for line in proc.stdout:
        print(line, end="", flush=True)
    rc = proc.wait()
    if rc != 0:
        raise RuntimeError(f"Comando falló con código {rc}: {' '.join(cmd)}")


def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def build_web_portal(meta: dict, win_mb: float, apk_mb: float, pck_mb: float, versioned_apk_name: str, apk_sha256: str, apk_bytes: int):
    now_str = datetime.datetime.now().strftime("%d/%m/%Y %H:%M")
    version_json = {
        "app_name": "Maracay Destructible — Sector 5 / La Coromoto",
        "bin_version": meta["bin_version"],
        "bin_version_name": meta["bin_version_name"],
        "pck_version": meta["pck_version"],
        "pck_url": f"{BASE_URL}/patch.pck",
        "apk_url": f"{BASE_URL}/{versioned_apk_name}",
        "apk_sha256": apk_sha256,
        "apk_bytes": apk_bytes,
        "win_url": f"{BASE_URL}/Sector5_Windows.zip",
        "last_update": now_str,
        "changelog": meta["changelog"],
    }
    with open(os.path.join(WEB_DIR, "version.json"), "w", encoding="utf-8") as f:
        json.dump(version_json, f, indent=2, ensure_ascii=False)

    short_sha = apk_sha256[:12]
    portal_dir = os.path.join(PROJECT_DIR, "web_portal")
    tpl_path = os.path.join(portal_dir, "index.html")
    media_src = os.path.join(portal_dir, "media")
    media_dst = os.path.join(WEB_DIR, "media")

    if os.path.isdir(media_src):
        os.makedirs(media_dst, exist_ok=True)
        for fn in os.listdir(media_src):
            if fn.endswith(".import"):
                continue
            sp = os.path.join(media_src, fn)
            if os.path.isfile(sp):
                shutil.copy2(sp, os.path.join(media_dst, fn))

    if os.path.isfile(tpl_path):
        import html as _html
        with open(tpl_path, "r", encoding="utf-8") as f:
            tpl = f.read()
        repls = {
            "{{BIN_VERSION_NAME}}": _html.escape(str(meta["bin_version_name"])),
            "{{BIN_VERSION}}": _html.escape(str(meta["bin_version"])),
            "{{PCK_VERSION}}": _html.escape(str(meta["pck_version"])),
            "{{WIN_MB}}": f"{win_mb:.1f}",
            "{{APK_MB}}": f"{apk_mb:.1f}",
            "{{PCK_MB}}": f"{pck_mb:.1f}",
            "{{VERSIONED_APK_NAME}}": _html.escape(versioned_apk_name),
            "{{SHORT_SHA}}": _html.escape(short_sha),
            "{{APK_SHA256}}": _html.escape(apk_sha256),
            "{{APK_BYTES}}": f"{apk_bytes:,}",
            "{{LAST_UPDATE}}": _html.escape(now_str),
            "{{CHANGELOG}}": _html.escape(str(meta["changelog"])),
        }
        html = tpl
        for k, v in repls.items():
            html = html.replace(k, v)
        with open(os.path.join(WEB_DIR, "index.html"), "w", encoding="utf-8") as f:
            f.write(html)
        return

    html = f"""<!DOCTYPE html>
<html lang="es">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Maracay Destructible — Descarga Oficial (PC & Android)</title>
  <style>
    * {{ box-sizing: border-box; margin: 0; padding: 0; }}
    body {{
      font-family: 'Segoe UI', Inter, system-ui, sans-serif;
      background: radial-gradient(circle at top, #0f172a, #050811 70%);
      color: #f1f5f9;
      min-height: 100vh;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 24px;
    }}
    .card {{
      max-width: 720px;
      width: 100%;
      background: rgba(15, 23, 42, 0.86);
      border: 1px solid rgba(56, 189, 248, 0.25);
      border-radius: 16px;
      padding: 32px;
      box-shadow: 0 24px 60px rgba(0, 0, 0, 0.55);
    }}
    .badge {{
      display: inline-block;
      background: rgba(56, 189, 248, 0.14);
      color: #38bdf8;
      padding: 4px 12px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 700;
      letter-spacing: 0.06em;
      margin-bottom: 12px;
    }}
    h1 {{ font-size: 28px; margin-bottom: 8px; }}
    p.sub {{ color: #94a3b8; margin-bottom: 22px; line-height: 1.5; }}
    .grid {{ display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 14px; margin-bottom: 22px; }}
    .btn {{
      display: block;
      text-decoration: none;
      padding: 16px 18px;
      border-radius: 12px;
      font-weight: 700;
      text-align: center;
      transition: transform 0.15s ease, opacity 0.15s ease;
    }}
    .btn:hover {{ transform: translateY(-2px); opacity: 0.94; }}
    .btn-win {{ background: linear-gradient(135deg, #2563eb, #0284c7); color: #fff; }}
    .btn-and {{ background: linear-gradient(135deg, #059669, #10b981); color: #fff; }}
    .btn small {{ display: block; font-weight: 400; opacity: 0.88; margin-top: 4px; font-size: 12px; }}
    .meta {{
      background: rgba(2, 6, 23, 0.55);
      border-radius: 10px;
      padding: 14px 16px;
      font-size: 13px;
      color: #cbd5e1;
      line-height: 1.6;
    }}
    .meta strong {{ color: #38bdf8; }}
    .tip {{
      margin-top: 10px;
      padding: 10px 12px;
      border-radius: 8px;
      background: rgba(16, 185, 129, 0.10);
      border: 1px solid rgba(16, 185, 129, 0.25);
      font-size: 12px;
      color: #a7f3d0;
    }}
  </style>
</head>
<body>
  <div class="card">
    <div class="badge">ZONA CERO: LA COROMOTO, MARACAY · AUTO-UPDATER OTA</div>
    <h1>Maracay Destructible</h1>
    <p class="sub">Shooter táctico con destrucción masiva sobre calles y edificios reales de Maracay. Tanto la versión PC como Android se auto-actualizan al iniciar desde este servidor.</p>
    <div class="grid">
      <a class="btn btn-win" href="./Sector5_Windows.zip">
        Descargar para Windows (64-bit)
        <small>v{meta['bin_version_name']} · {win_mb:.1f} MB · Perfil Dual (Compatible + Ultra Forward+)</small>
      </a>
      <a class="btn btn-and" href="./{versioned_apk_name}" download="{versioned_apk_name}">
        Descargar para Android (.APK)
        <small>v{meta['bin_version_name']} · {apk_mb:.1f} MB (arm64 · sha256 {short_sha})</small>
      </a>
    </div>
    <div class="meta">
      <div><strong>Versión App:</strong> v{meta['bin_version_name']} (bin #{meta['bin_version']}) &nbsp;|&nbsp; <strong>Parche Mapas OTA:</strong> r{meta['pck_version']} ({pck_mb:.1f} MB)</div>
      <div><strong>APK directo:</strong> {versioned_apk_name} ({apk_bytes:,} bytes)</div>
      <div><strong>Actualizado:</strong> {now_str}</div>
      <div><strong>Novedades:</strong> {meta['changelog']}</div>
      <div class="tip"><strong>Perfiles Gráficos PC (Perfil Dual):</strong> Usa <code>Sector5_Maracay.exe</code> (modo <strong>Compatible</strong>) en cualquier PC o laptop con gráfica integrada (Intel HD/UHD), o ejecuta <code>Jugar_Ultra_ForwardPlus.bat</code> en PCs con GPU dedicada (GTX/RTX/RX) para activar iluminación global SDFGI, SSAO, SSIL, Bloom HDR, niebla volumétrica y sombras 4K. Pulsa <code>[J]</code> para cambiar calidad (<code>[Shift+J]</code> alterna backend en GPUs dedicadas).</div>
      <div class="tip"><strong>Nota Android:</strong> Si una descarga anterior falló o quedó incompleta en el teléfono, borra cualquier archivo viejo <code>Sector5_Maracay.apk</code> de Descargas antes de instalar <code>{versioned_apk_name}</code>.</div>
      <div style="margin-top:8px;opacity:0.75;font-size:11px;">Datos abiertos comerciales: Google Open Buildings v3 &amp; 2.5D 2023 (CC BY 4.0) · © OpenStreetMap / Overture Maps (ODbL / CDLA-Permissive) · AWS Terrarium DEM.</div>
    </div>
  </div>
</body>
</html>
"""
    with open(os.path.join(WEB_DIR, "index.html"), "w", encoding="utf-8") as f:
        f.write(html)


def find_android_build_tools() -> str:
    base = r"C:\AndroidSDK\build-tools"
    if not os.path.isdir(base):
        raise FileNotFoundError(f"No se encontró Android build-tools en {base}")
    versions = sorted(os.listdir(base), reverse=True)
    for v in versions:
        cand = os.path.join(base, v)
        if (
            os.path.isfile(os.path.join(cand, "zipalign.exe"))
            and os.path.isfile(os.path.join(cand, "apksigner.bat"))
            and os.path.isfile(os.path.join(cand, "aapt2.exe"))
        ):
            return cand
    raise FileNotFoundError("No se encontró zipalign.exe / apksigner.bat / aapt2.exe en build-tools")


def find_debug_keystore() -> str:
    candidates = [
        os.path.expanduser(r"~\.android\debug.keystore"),
        os.path.join(os.environ.get("APPDATA", ""), r"Godot\keystores\debug.keystore"),
    ]
    for p in candidates:
        if p and os.path.isfile(p):
            return p
    raise FileNotFoundError("No se encontró debug.keystore en ~/.android ni en AppData\\Godot\\keystores")


def realign_sign_and_verify_apk(apk_path: str):
    """Re-alinea (16KB), firma con esquema v1+v2+v3 usando el mismo debug keystore y verifica el APK completo."""
    bt = find_android_build_tools()
    zipalign = os.path.join(bt, "zipalign.exe")
    apksigner = os.path.join(bt, "apksigner.bat")
    aapt2 = os.path.join(bt, "aapt2.exe")
    keystore_path = find_debug_keystore()

    tmp_aligned = apk_path + ".aligned.apk"
    idsig_path = apk_path + ".idsig"
    for tmp in (tmp_aligned, idsig_path):
        if os.path.isfile(tmp):
            os.remove(tmp)

    print(f"  [APK] Re-alineando 16KB y firmando v1+v2+v3 con {keystore_path}...")
    run_cmd([zipalign, "-f", "-P", "16", "4", apk_path, tmp_aligned])
    run_cmd([
        apksigner, "sign",
        "--ks", keystore_path,
        "--ks-key-alias", "androiddebugkey",
        "--ks-pass", "pass:android",
        "--key-pass", "pass:android",
        "--v1-signing-enabled", "true",
        "--v2-signing-enabled", "true",
        "--v3-signing-enabled", "true",
        "--out", apk_path,
        tmp_aligned,
    ])

    for tmp in (tmp_aligned, idsig_path):
        if os.path.isfile(tmp):
            os.remove(tmp)

    run_cmd([apksigner, "verify", "--verbose", "--print-certs", "--min-sdk-version", "24", apk_path])
    run_cmd([zipalign, "-c", "-P", "16", "4", apk_path])

    badging = subprocess.run([aapt2, "dump", "badging", apk_path], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if badging.returncode != 0:
        raise RuntimeError(f"aapt2 dump badging falló ({badging.returncode}): {badging.stderr}")

    with zipfile.ZipFile(apk_path, "r") as zf:
        bad_entry = zf.testzip()
        if bad_entry is not None:
            raise RuntimeError(f"Integridad ZIP del APK falló en entrada: {bad_entry}")

    final_mb = os.path.getsize(apk_path) / (1024 * 1024)
    print(f"  [APK] Verificado (firma v1+v2+v3 + 16KB align + aapt2 + testzip OK): {final_mb:.1f} MB")


def generar_lanzadores_windows():
    """Crea lanzadores duales (Compatible y Ultra Forward+ D3D12/Vulkan con fallback automático) en build/windows."""
    bat_compat = """@echo off
title Maracay Destructible - Modo COMPATIBLE (Intel HD / Laptops)
cd /d "%~dp0"
"Sector5_Maracay.exe" --rendering-method gl_compatibility
"""
    bat_ultra = """@echo off
title Maracay Destructible - Modo ULTRA (Forward+ D3D12)
cd /d "%~dp0"
echo Iniciando Maracay Destructible en MODO ULTRA Forward+ (SDFGI + SSAO + SSIL + Bloom HDR + Sombras 4K)...
echo Requiere GPU dedicada compatible con Direct3D 12 (GTX / RTX / Radeon RX / Intel Arc).
"Sector5_Maracay.exe" --rendering-method forward_plus --rendering-driver d3d12
if errorlevel 1 (
    echo.
    echo [AVISO] Esta GPU no soporto Forward+ D3D12. Abriendo automaticamente en modo COMPATIBLE...
    "Sector5_Maracay.exe" --rendering-method gl_compatibility
)
"""
    bat_vulkan = """@echo off
title Maracay Destructible - Modo ULTRA (Forward+ Vulkan)
cd /d "%~dp0"
echo Iniciando Maracay Destructible en MODO ULTRA Forward+ (Vulkan)...
"Sector5_Maracay.exe" --rendering-method forward_plus --rendering-driver vulkan
if errorlevel 1 (
    echo.
    echo [AVISO] Esta GPU no soporto Forward+ Vulkan. Abriendo automaticamente en modo COMPATIBLE...
    "Sector5_Maracay.exe" --rendering-method gl_compatibility
)
"""
    readme = """MARACAY DESTRUCTIBLE — PERFIL DUAL DE GRAFICOS (PC Windows 64-bit)
==================================================================

1) Sector5_Maracay.exe  (o Jugar_Compatible_Cualquier_PC.bat)
   - Modo COMPATIBLE (OpenGL / ANGLE): optimizado para Intel HD 4600,
     laptops con grafica integrada y maxima compatibilidad.
   - Niveles con tecla [J]: BAJO (PBR+AO) / MEDIO (Sombras) / ALTO (Sombras + FXAA).

2) Jugar_Ultra_ForwardPlus.bat  (o Jugar_Ultra_Vulkan.bat)
   - Modo ULTRA Forward+ (Direct3D 12 / Vulkan): diseñado para PCs con
     tarjeta grafica dedicada (NVIDIA GTX/RTX, AMD Radeon RX, Intel Arc).
   - Desbloquea iluminacion global en tiempo real (SDFGI), SSAO, SSIL,
     Bloom HDR, niebla volumetrica, reflejos PBR completos, sombras 4K y MSAA 4x.
   - Si tu PC no soporta Forward+, vuelve automaticamente a modo Compatible.
   - En PCs con GPU dedicada tambien puedes alternar ambos modos dentro del
     juego pulsando [Shift + J].
"""
    files = {
        "Jugar_Compatible_Cualquier_PC.bat": bat_compat,
        "Jugar_Ultra_ForwardPlus.bat": bat_ultra,
        "Jugar_Ultra_Vulkan.bat": bat_vulkan,
        "LEEME_PERFILES_GRAFICOS.txt": readme,
    }
    for name, content in files.items():
        with open(os.path.join(WIN_DIR, name), "w", encoding="utf-8", newline="\r\n") as f:
            f.write(content)


def zip_windows_build():
    generar_lanzadores_windows()
    # Limpiar posibles archivos .TMP residuales antes de empaquetar
    for root, _, files in os.walk(WIN_DIR):
        for fn in files:
            if fn.upper().endswith(".TMP"):
                try:
                    os.remove(os.path.join(root, fn))
                except OSError:
                    pass
    if os.path.isfile(WIN_ZIP):
        os.remove(WIN_ZIP)
    with zipfile.ZipFile(WIN_ZIP, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for root, _, files in os.walk(WIN_DIR):
            for fn in files:
                full = os.path.join(root, fn)
                rel = os.path.relpath(full, WIN_DIR)
                zf.write(full, rel)


def main():
    parser = argparse.ArgumentParser(description="Compila simultáneamente Windows + Android + Patch PCK y opcionalmente publica al VPS")
    parser.add_argument("--bump-bin", action="store_true", help="Incrementar versión binaria (EXE/APK)")
    parser.add_argument("--bump-pck", action="store_true", help="Incrementar versión de parche OTA (.pck)")
    parser.add_argument("--changelog", default="", help="Nota de cambios para version.json")
    parser.add_argument("--deploy", action="store_true", help="Subir builds y version.json al VPS 162.35.32.113")
    parser.add_argument("--adb", action="store_true", help="Instalar APK en teléfono conectado por ADB")
    parser.add_argument("--android-only", action="store_true", help="Compilar y publicar solo Android (.apk), conservando Windows y patch.pck actuales")
    parser.add_argument("--skip-android", action="store_true", help="Omitir recompilación de Android y reutilizar el APK ya generado y verificado")
    parser.add_argument("--server", action="store_true", help="Exportar también el Servidor Dedicado Linux (build/server/Sector5_Server.x86_64)")
    parser.add_argument("--git-push", action="store_true", help="Hacer git add, commit y push automático al repositorio GitHub (origin main)")
    args = parser.parse_args()

    godot = find_godot()
    if os.path.isdir(r"D:\dotnet"):
        os.environ["DOTNET_ROOT"] = r"D:\dotnet"
        os.environ["PATH"] = r"D:\dotnet;" + os.environ.get("PATH", "")
    if os.path.isdir(r"D:\jdk17"):
        os.environ["JAVA_HOME"] = r"D:\jdk17"
        os.environ["PATH"] = r"D:\jdk17\bin;" + os.environ.get("PATH", "")

    os.makedirs(WIN_DIR, exist_ok=True)
    os.makedirs(AND_DIR, exist_ok=True)
    os.makedirs(WEB_DIR, exist_ok=True)
    init_live_log()

    meta = load_meta()
    if args.bump_bin:
        meta["bin_version"] = int(meta["bin_version"]) + 1
        parts = str(meta["bin_version_name"]).split(".")
        minor = int(parts[1]) + 1 if len(parts) > 1 and parts[1].isdigit() else meta["bin_version"]
        meta["bin_version_name"] = f"{parts[0]}.{minor}"
        if not args.android_only or args.bump_pck:
            meta["pck_version"] = int(meta["pck_version"]) + 1
    elif args.bump_pck:
        meta["pck_version"] = int(meta["pck_version"]) + 1

    if args.changelog:
        meta["changelog"] = args.changelog

    save_meta(meta)
    sync_version_in_sources(meta)

    modo = "SOLO ANDROID" if args.android_only else "COMPILACIÓN SIMULTÁNEA"
    print(f"\n=== {modo} v{meta['bin_version_name']} (bin={meta['bin_version']}, pck=r{meta['pck_version']}) ===")

    # 0. Auditoría automática pre-compilación (mapa, esquinas, física Jolt, TV Casa #70, exclusiones y assets)
    validador = os.path.join(PROJECT_DIR, "verificar_mapa_y_escena.py")
    if os.path.isfile(validador):
        print("\n[0/4] Ejecutando auditoría automática de mapa, esquinas y física...")
        run_cmd([sys.executable, validador])

    # 1. Validar compilación C# .NET (limitado a 1 nodo MSBuild para no saturar el ratón)
    run_cmd(["dotnet", "build", "-m:1", os.path.join(PROJECT_DIR, "sector5.csproj")])

    # 2. Exportar Windows Desktop (x86_64)
    if not args.android_only:
        print("\n[1/4] Exportando Windows Desktop (.exe)...")
        run_cmd([godot, "--headless", "--path", PROJECT_DIR, "--export-release", "Windows Desktop", WIN_EXE])
        zip_windows_build()
    else:
        print("\n[1/4] Omitiendo Windows Desktop (--android-only)")

    # 3. Exportar Android APK (arm64-v8a) con Gradle oficial, re-alinear, firmar v1+v2+v3 y verificar
    versioned_apk_name = f"Sector5_Maracay_v{meta['bin_version_name']}.apk"
    and_versioned_apk = os.path.join(AND_DIR, versioned_apk_name)
    web_legacy_apk = os.path.join(WEB_DIR, "Sector5_Maracay.apk")
    web_versioned_apk = os.path.join(WEB_DIR, versioned_apk_name)

    if not args.skip_android:
        print("\n[2/4] Exportando Android (.apk) vía Gradle...")
        run_cmd([godot, "--headless", "--path", PROJECT_DIR, "--export-debug", "Android", APK_FILE])
        realign_sign_and_verify_apk(APK_FILE)

        for folder in (AND_DIR, WEB_DIR):
            for old_apk in glob.glob(os.path.join(folder, "Sector5_Maracay_v*.apk")):
                try:
                    os.remove(old_apk)
                except OSError:
                    pass

        shutil.copy2(APK_FILE, and_versioned_apk)
        shutil.copy2(APK_FILE, web_legacy_apk)
        shutil.copy2(APK_FILE, web_versioned_apk)
    else:
        print("\n[2/4] Reutilizando Android (.apk) ya compilado y verificado (--skip-android)")
        if not os.path.isfile(APK_FILE):
            raise FileNotFoundError(f"No existe APK previo para reutilizar: {APK_FILE}")
        if not os.path.isfile(and_versioned_apk):
            shutil.copy2(APK_FILE, and_versioned_apk)
        if not os.path.isfile(web_legacy_apk):
            shutil.copy2(APK_FILE, web_legacy_apk)
        if not os.path.isfile(web_versioned_apk):
            shutil.copy2(APK_FILE, web_versioned_apk)

    apk_sha256 = sha256_file(APK_FILE)
    apk_bytes = os.path.getsize(APK_FILE)

    # 4. Exportar Parche OTA (.pck) para auto-actualización de mapas/recursos
    if not args.android_only:
        print("\n[3/4] Empaquetando patch.pck OTA...")
        run_cmd([godot, "--headless", "--path", PROJECT_DIR, "--export-pack", "Windows Desktop", PCK_FILE])
    else:
        print("\n[3/4] Omitiendo patch.pck OTA (--android-only)")

    if args.server:
        server_dir = os.path.join(BUILD_DIR, "server")
        os.makedirs(server_dir, exist_ok=True)
        server_bin = os.path.join(server_dir, "Sector5_Server.x86_64")
        print("\n[SERVER] Exportando Servidor Dedicado Linux (x86_64)...")
        run_cmd([godot, "--headless", "--path", PROJECT_DIR, "--export-release", "Linux Dedicated Server", server_bin])

    win_mb = os.path.getsize(WIN_ZIP) / (1024 * 1024) if os.path.isfile(WIN_ZIP) else 0.0
    apk_mb = apk_bytes / (1024 * 1024)
    pck_mb = os.path.getsize(PCK_FILE) / (1024 * 1024) if os.path.isfile(PCK_FILE) else 0.0
    build_web_portal(meta, win_mb, apk_mb, pck_mb, versioned_apk_name, apk_sha256, apk_bytes)

    print("\n=== BUILDS GENERADOS ===")
    if not args.android_only:
        print(f"  Windows EXE: {WIN_EXE}")
        print(f"  Windows ZIP: {WIN_ZIP} ({win_mb:.1f} MB)")
        print(f"  Parche OTA : {PCK_FILE} ({pck_mb:.1f} MB)")
    print(f"  Android APK: {APK_FILE} ({apk_mb:.1f} MB, sha256={apk_sha256[:12]}...)")
    print(f"  APK Vers.  : {and_versioned_apk}")

    if args.adb and shutil.which("adb"):
        print("\n[ADB] Instalando y lanzando APK en dispositivo conectado...")
        dev_out = subprocess.run(["adb", "devices"], capture_output=True, text=True).stdout
        serials = [ln.split()[0] for ln in dev_out.splitlines()[1:] if "\tdevice" in ln]
        if not serials:
            # Auto-reconectar vía mDNS si el teléfono rotó puerto inalámbrico (evita 'device offline')
            subprocess.run(["adb", "reconnect", "offline"], capture_output=True, text=True)
            mdns = subprocess.run(["adb", "mdns", "services"], capture_output=True, text=True).stdout
            for ln in mdns.splitlines():
                if "_adb-tls-connect._tcp" in ln:
                    ep = ln.split()[-1].strip()
                    if ":" in ep:
                        subprocess.run(["adb", "connect", ep], capture_output=True, text=True)
            dev_out = subprocess.run(["adb", "devices"], capture_output=True, text=True).stdout
            serials = [ln.split()[0] for ln in dev_out.splitlines()[1:] if "\tdevice" in ln]
        adb_pfx = ["adb", "-s", serials[0]] if serials else ["adb"]
        if serials:
            print(f"  [ADB] Dispositivo objetivo: {serials[0]}")
        res_code = 0
        try:
            run_cmd([*adb_pfx, "install", "-r", "-d", APK_FILE])
        except RuntimeError:
            res_code = 1
        if res_code == 0:
            run_cmd([*adb_pfx, "shell", "am", "force-stop", "com.maracay.sector5destructible"])
            run_cmd([*adb_pfx, "shell", "monkey", "-p", "com.maracay.sector5destructible", "-c", "android.intent.category.LAUNCHER", "1"])

    if args.deploy:
        print(f"\n[4/4] Publicando al VPS ({VPS_HOST}:{VPS_REMOTE_DIR})...")
        ssh_opts = ["-o", "BatchMode=yes", "-o", "ConnectTimeout=15", "-o", "ServerAliveInterval=10", "-o", "ServerAliveCountMax=3"]
        staging_dir = f"{VPS_REMOTE_DIR}/.staging"
        run_cmd(["ssh", *ssh_opts, VPS_HOST, f"mkdir -p {staging_dir} && rm -f {staging_dir}/*"])
        files_to_upload = [
            os.path.join(WEB_DIR, "index.html"),
            os.path.join(WEB_DIR, "version.json"),
            web_versioned_apk,
        ]
        media_web_dir = os.path.join(WEB_DIR, "media")
        if os.path.isdir(media_web_dir):
            run_cmd(["ssh", *ssh_opts, VPS_HOST, f"mkdir -p {VPS_REMOTE_DIR}/media"])
            for fn in os.listdir(media_web_dir):
                mp = os.path.join(media_web_dir, fn)
                if os.path.isfile(mp):
                    run_cmd(["scp", *ssh_opts, mp, f"{VPS_HOST}:{VPS_REMOTE_DIR}/media/"])
        if not args.android_only:
            files_to_upload.extend([PCK_FILE, WIN_ZIP])
        for fpath in files_to_upload:
            fmb = os.path.getsize(fpath) / (1024 * 1024)
            print(f"  [VPS-UPLOAD] Subiendo {os.path.basename(fpath)} ({fmb:.1f} MB)...", flush=True)
            run_cmd(["scp", *ssh_opts, fpath, f"{VPS_HOST}:{staging_dir}/"])
        promote_cmd = (
            f"cp -f {staging_dir}/{versioned_apk_name} {staging_dir}/Sector5_Maracay.apk && "
            f"rm -f {VPS_REMOTE_DIR}/Sector5_Maracay_v*.apk && "
            f"mv -f {staging_dir}/* {VPS_REMOTE_DIR}/ && "
            f"rmdir {staging_dir} && "
            f"sha256sum {VPS_REMOTE_DIR}/{versioned_apk_name} {VPS_REMOTE_DIR}/Sector5_Maracay.apk"
        )
        res = subprocess.run(["ssh", *ssh_opts, VPS_HOST, promote_cmd], capture_output=True, text=True)
        print(res.stdout, end="")
        if res.returncode != 0:
            raise RuntimeError(f"Error promoviendo archivos en VPS: {res.stderr}")
        for line in res.stdout.strip().splitlines():
            remote_hash = line.split()[0].strip()
            if remote_hash != apk_sha256:
                raise RuntimeError(f"SHA256 mismatch en VPS: esperado {apk_sha256}, remoto {remote_hash}")
        print(f"  [VPS] SHA-256 verificado en vivo ({apk_sha256})")
        print(f"  ¡Publicado en vivo! -> {BASE_URL}/")

        # Subir servidor de radio Trance + servidor dedicado Linux de Sector 5 (/opt/sector5)
        server_dir = os.path.join(BUILD_DIR, "server")
        server_bin = os.path.join(server_dir, "Sector5_Server.x86_64")
        radio_srv = os.path.join(PROJECT_DIR, "vps_server", "radio_trance_server.py")
        run_cmd(["ssh", *ssh_opts, VPS_HOST, "mkdir -p /opt/sector5"])

        if os.path.isfile(radio_srv):
            run_cmd(["scp", *ssh_opts, radio_srv, f"{VPS_HOST}:/opt/sector5/radio_trance_server.py"])
            run_cmd(["ssh", *ssh_opts, VPS_HOST, "systemctl restart sector5-radio && systemctl is-active sector5-radio"])

        chat_srv = os.path.join(PROJECT_DIR, "vps_server", "chat_social_server.py")
        if os.path.isfile(chat_srv):
            run_cmd(["scp", *ssh_opts, chat_srv, f"{VPS_HOST}:/opt/sector5/chat_social_server.py"])
            run_cmd(["ssh", *ssh_opts, VPS_HOST, "systemctl restart sector5-chat && systemctl is-active sector5-chat"])

        tv_srv = os.path.join(PROJECT_DIR, "vps_server", "tv_stream_server.py")
        if os.path.isfile(tv_srv):
            run_cmd(["scp", *ssh_opts, tv_srv, f"{VPS_HOST}:/opt/sector5/tv_stream_server.py"])
            run_cmd(["ssh", *ssh_opts, VPS_HOST, "systemctl restart sector5-tv && systemctl is-active sector5-tv"])

        sky_srv = os.path.join(PROJECT_DIR, "vps_server", "cielo_astronomico_server.py")
        sky_cat = os.path.join(PROJECT_DIR, "vps_server", "sky_catalog_maracay.json")
        if os.path.isfile(sky_srv):
            files_sky = [sky_srv] + ([sky_cat] if os.path.isfile(sky_cat) else [])
            run_cmd(["scp", *ssh_opts, *files_sky, f"{VPS_HOST}:/opt/sector5/"])
            run_cmd(["ssh", *ssh_opts, VPS_HOST, "systemctl restart sector5-sky && systemctl is-active sector5-sky"])

        armap_srv = os.path.join(PROJECT_DIR, "vps_server", "ar_map_capture_server.py")
        if os.path.isfile(armap_srv):
            run_cmd(["scp", *ssh_opts, armap_srv, f"{VPS_HOST}:/opt/sector5/ar_map_capture_server.py"])
            run_cmd(["ssh", *ssh_opts, VPS_HOST, "systemctl restart sector5-armap && systemctl is-active sector5-armap"])

        if os.path.isfile(server_bin):
            print("\n[SERVER] Subiendo Servidor Dedicado Sector 5 al VPS (/opt/sector5)...")
            import tarfile
            srv_staging = "/opt/sector5/.staging"
            srv_bundle = os.path.join(server_dir, "sector5_server_bundle.tar.gz")
            srv_items = [server_bin]
            srv_pck = os.path.join(server_dir, "Sector5_Server.pck")
            if os.path.isfile(srv_pck):
                srv_items.append(srv_pck)
            srv_data = os.path.join(server_dir, "data_sector5_linuxbsd_x86_64")
            if os.path.isdir(srv_data):
                srv_items.append(srv_data)
            with tarfile.open(srv_bundle, "w:gz", compresslevel=1) as tf:
                for it in srv_items:
                    tf.add(it, arcname=os.path.basename(it))
            bmb = os.path.getsize(srv_bundle) / (1024 * 1024)
            print(f"  [VPS-UPLOAD] Subiendo paquete servidor ({bmb:.1f} MB)...", flush=True)
            run_cmd(["ssh", *ssh_opts, VPS_HOST, f"rm -rf {srv_staging} && mkdir -p {srv_staging}"])
            run_cmd(["scp", *ssh_opts, srv_bundle, f"{VPS_HOST}:{srv_staging}/sector5_server_bundle.tar.gz"])
            try:
                os.remove(srv_bundle)
            except OSError:
                pass
            srv_setup = (
                f"tar -xzf {srv_staging}/sector5_server_bundle.tar.gz -C {srv_staging} && "
                f"rm -f {srv_staging}/sector5_server_bundle.tar.gz && "
                "systemctl stop sector5-game 2>/dev/null || true; "
                f"rm -rf /opt/sector5/data_sector5_linuxbsd_x86_64 && "
                f"mv -f {srv_staging}/* /opt/sector5/ && "
                f"rmdir {srv_staging} && "
                "chmod +x /opt/sector5/Sector5_Server.x86_64 && "
                "cat << 'EOF' > /etc/systemd/system/sector5-game.service\n"
                "[Unit]\n"
                "Description=Sector 5 Maracay Dedicated ENet Game Server (UDP 7780)\n"
                "After=network.target\n\n"
                "[Service]\n"
                "Type=simple\n"
                "WorkingDirectory=/opt/sector5\n"
                "ExecStart=/opt/sector5/Sector5_Server.x86_64 --headless -- --server --port=7780\n"
                "Restart=always\n"
                "RestartSec=4\n\n"
                "[Install]\n"
                "WantedBy=multi-user.target\n"
                "EOF\n"
                "systemctl daemon-reload && "
                "systemctl enable sector5-game && "
                "systemctl restart sector5-game && "
                "sleep 2 && "
                "systemctl is-active sector5-game && "
                "ss -tulpn | grep -E '7780|8085|7777' || true"
            )
            run_cmd(["ssh", *ssh_opts, VPS_HOST, srv_setup])

    if args.git_push and shutil.which("git"):
        print("\n[GIT] Sincronizando cambios con GitHub (origin main)...")
        st = subprocess.run(["git", "status", "--porcelain"], cwd=PROJECT_DIR, capture_output=True, text=True)
        if st.returncode == 0 and st.stdout.strip():
            commit_msg = f"v{meta['bin_version_name']} (bin={meta['bin_version']}, pck=r{meta['pck_version']}): {meta['changelog'][:120]}"
            subprocess.run(["git", "add", "-A"], cwd=PROJECT_DIR, check=True)
            cm = subprocess.run(["git", "commit", "-m", commit_msg], cwd=PROJECT_DIR, capture_output=True, text=True)
            print(cm.stdout.strip() or cm.stderr.strip())
        else:
            print("  [GIT] Sin cambios locales pendientes para commit.")
        ps = subprocess.run(["git", "push", "origin", "main"], cwd=PROJECT_DIR, capture_output=True, text=True)
        if ps.returncode == 0:
            print("  [GIT] Push a GitHub completado correctamente!")
        else:
            print(f"  [GIT] Advertencia al hacer push: {ps.stderr.strip()}")


if __name__ == "__main__":
    main()

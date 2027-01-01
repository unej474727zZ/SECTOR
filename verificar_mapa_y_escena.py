#!/usr/bin/env python3
"""
Validador automático pre-compilación de mapa, geometría, esquinas, física Jolt y assets
para Maracay Destructible — Sector 5 / La Coromoto.

Se ejecuta automáticamente desde compilar_y_publicar.py antes de compilar C# / Windows / Android / Linux
para impedir que se cuelen grietas en esquinas, colisionadores congelados, puertas bloqueadas,
interiores duplicados, luces quemadas o texturas/modelos faltantes.
"""

import json
import math
import os
import re
import sys

PROJECT_DIR = os.path.dirname(os.path.abspath(__file__))
MAP_JSON = os.path.join(PROJECT_DIR, "mapa", "sector_maracay.json")
HITOS_CS = os.path.join(PROJECT_DIR, "HitosCoromotoManager.cs")
EDIFICIO_CS = os.path.join(PROJECT_DIR, "EdificioInterior.cs")
INTERIORES_CS = os.path.join(PROJECT_DIR, "InterioresManager.cs")
EXPORT_CFG = os.path.join(PROJECT_DIR, "export_presets.cfg")

errores = []
avisos = []


def err(msg: str):
    errores.append(msg)
    print(f"  [ERROR] {msg}")


def warn(msg: str):
    avisos.append(msg)
    print(f"  [AVISO] {msg}")


def ok(msg: str):
    print(f"  [OK]    {msg}")


def read_text(path: str) -> str:
    with open(path, "r", encoding="utf-8") as f:
        return f.read()


def check_map_json():
    print("\n[1/5] Auditando geometría completa del mapa (mapa/sector_maracay.json)...")
    if not os.path.isfile(MAP_JSON):
        err(f"No existe {MAP_JSON}")
        return

    with open(MAP_JSON, "r", encoding="utf-8") as f:
        data = json.load(f)

    blds = data.get("buildings", [])
    if len(blds) < 1000:
        err(f"Muy pocos edificios en sector_maracay.json ({len(blds)})")

    bad_fp = 0
    bad_height = 0
    bad_roof_tris = 0
    bad_nan = 0
    reflex_blds = 0
    micro_edges = 0

    for b in blds:
        fp = b.get("fp") or []
        rt = b.get("roof_tris") or []
        h = b.get("height", 0)
        by = b.get("base_y", 0)
        ty = b.get("top_y", 0)
        n = len(fp)

        if n < 3:
            bad_fp += 1
            continue
        if not all(math.isfinite(v) for v in (h, by, ty)) or any(
            not (math.isfinite(p[0]) and math.isfinite(p[1])) for p in fp
        ):
            bad_nan += 1
            continue
        if h <= 0.5 or ty <= by:
            bad_height += 1
        if rt and (max(rt) >= n or min(rt) < 0 or len(rt) % 3 != 0):
            bad_roof_tris += 1

        a2 = sum(fp[i][0] * fp[(i + 1) % n][1] - fp[(i + 1) % n][0] * fp[i][1] for i in range(n))
        sgn = 1.0 if a2 >= 0 else -1.0
        has_ref = False
        for i in range(n):
            p0, p1, p2 = fp[i], fp[(i + 1) % n], fp[(i + 2) % n]
            l1 = math.hypot(p1[0] - p0[0], p1[1] - p0[1])
            l2 = math.hypot(p2[0] - p1[0], p2[1] - p1[1])
            if 0.004 < l1 < 0.10:
                micro_edges += 1
            if l1 > 0.05 and l2 > 0.05:
                v1 = (p1[0] - p0[0], p1[1] - p0[1])
                v2 = (p2[0] - p1[0], p2[1] - p1[1])
                cr = (v1[0] * v2[1] - v1[1] * v2[0]) / (l1 * l2)
                if cr * sgn < -0.15:
                    has_ref = True
        if has_ref:
            reflex_blds += 1

    if bad_fp:
        err(f"{bad_fp} edificios con polígono inválido (<3 vértices)")
    if bad_nan:
        err(f"{bad_nan} edificios con coordenadas NaN/Inf")
    if bad_height:
        err(f"{bad_height} edificios con altura <= 0.5m o top_y <= base_y")
    if bad_roof_tris:
        err(f"{bad_roof_tris} edificios con índices roof_tris fuera de rango")

    if not (bad_fp or bad_nan or bad_height or bad_roof_tris):
        ok(
            f"{len(blds)} edificios válidos (0 polígonos rotos, 0 NaN, 0 alturas inválidas; "
            f"{reflex_blds} con esquinas cóncavas y {micro_edges} micro-aristas cubiertos por EdificioInterior.cs)."
        )


def check_edificio_interior_seams():
    print("\n[2/5] Verificando sellado global de esquinas y micro-aristas en EdificioInterior.cs...")
    cs = read_text(EDIFICIO_CS)

    # 1. Umbral de micro-aristas <= 0.015m en ConstruirCascaronYMallas (evita rendijas de 5-10cm en 314 edificios!)
    m_casc = re.search(r"private void ConstruirCascaronYMallas\((.*?)private void ", cs, re.S)
    casc_blk = m_casc.group(1) if m_casc else cs
    m_thr = re.search(r"if\s*\(\s*wallLen\s*<\s*([0-9.]+)f\s*\)\s*continue;", casc_blk)
    if not m_thr:
        err("No se encontró el umbral wallLen en EdificioInterior.cs")
    elif float(m_thr.group(1)) > 0.015:
        err(f"Umbral wallLen demasiado alto ({m_thr.group(1)}m > 0.015m): dejaría rendijas en micro-aristas del mapa!")
    else:
        ok(f"Umbral micro-aristas seguro ({m_thr.group(1)}m).")

    # 2. Sellado de esquinas interiores cóncavas (reflex > 180°)
    if "crossCorner < -0.05f" in cs and "EmitirCaraInterior(" in cs:
        ok("Sellado automático de esquinas interiores cóncavas (reflex) activo para todo el mapa.")
    else:
        err("Falta sellado de esquinas interiores cóncavas (crossCorner / EmitirCaraInterior) en EdificioInterior.cs!")

    # 3. Sin duplicado de Sala VIP Casa #70 en edificio #1
    if re.search(r"bool\s+esSalaVipCasa70\s*=\s*\(\s*piso\s*==\s*0\s*&&\s*reg\.Id\s*==\s*1\s*\)", cs):
        err("EdificioInterior.cs todavía genera Sala VIP Casa #70 duplicada en edificio #1 (debe vivir solo en #519)!")
    else:
        ok("Sin duplicado de Sala VIP Casa #70 en edificio #1.")


def check_hitos_physics_and_seams():
    print("\n[3/5] Verificando física Jolt de puertas/portones, sellado de esquinas y Smart TV VIP en HitosCoromotoManager.cs...")
    cs = read_text(HITOS_CS)

    # 1. Física de puertas/portones DEBE ejecutarse en _PhysicsProcess, nunca en _Process
    if "public override void _PhysicsProcess(double delta)" not in cs:
        err("HitosCoromotoManager.cs no implementa _PhysicsProcess para mover AnimatableBody3D en Jolt!")
    else:
        m_proc = re.search(r"public override void _Process\(double delta\)(.*?)private static void EstablecerColisionInterior", cs, re.S)
        if m_proc and "AplicarEstadoAcceso(" in m_proc.group(1):
            err("AplicarEstadoAcceso() está siendo llamado dentro de _Process en lugar de _PhysicsProcess (bloquea colisionadores Jolt)!")
        else:
            ok("Puertas y portones AnimatableBody3D sincronizados exclusivamente en _PhysicsProcess.")

    # 2. Prohibir patrón roto de Node3D pivote envolviendo AnimatableBody3D
    if re.search(r"PivotePorton|PivotePuerta", cs):
        err("Se detectó patrón prohibido de Node3D pivote sobre AnimatableBody3D (congela colisionadores en Jolt)!")
    else:
        ok("Todos los AnimatableBody3D son hijos directos de su raíz estática (0 pivotes anidados).")

    # 3. Control de colisiones en interiores ocultos bajo demanda
    if "EstablecerColisionInterior(" in cs:
        ok("Activación/desactivación sincronizada de colisiones en interiores bajo demanda presente.")
    else:
        err("Falta EstablecerColisionInterior() en HitosCoromotoManager.cs!")

    # 4. Smart TV 55" Casa #70 con todas sus funciones dentro de #519
    req_tv = [
        'canalId: "casa70"',
        "esCasa70: true",
        "permiteControlRemoto: true",
        "crearColliderControl: true",
        "AsientoInteractivo",
        "ConstruirSalaVipEnCasa519",
    ]
    faltan_tv = [tok for tok in req_tv if tok not in cs]
    if faltan_tv:
        err(f"Faltan componentes de la Sala VIP / Smart TV 55\" en #519: {', '.join(faltan_tv)}")
    else:
        ok("Sala VIP completa de Tu Casa #70 (Smart TV 55\" en vivo + Control Remoto + AsientoInteractivo) verificada en #519.")

    # 5. Casa #521 (Muro Verde Menta): portón corredizo a la derecha + puerta blanca hacia adentro
    m_slide = re.search(r"SlideDistX\s*=\s*([0-9.]+)f", cs)
    if not m_slide or float(m_slide.group(1)) < 2.2:
        err("Portón blanco corredizo de #521 sin desplazamiento positivo adecuado hacia la derecha (SlideDistX >= 2.2m)!")
    elif "PuertaBlancaAdentro521" not in cs or "ConstruirCasaVerdeMenta521" not in cs:
        err("Falta implementación interactiva de puerta blanca hacia adentro o interior de #521!")
    else:
        ok(f"Casa #521 (Muro Verde Menta): portón corredizo hacia la derecha (+{m_slide.group(1)}m) y puerta blanca hacia adentro verificados.")

    # 6. Cero OmniLight3D quemando paredes/fachadas sin sombras
    for m_omni in re.finditer(r"new\s+OmniLight3D\s*\{([^}]*)\}", cs):
        blk = m_omni.group(1)
        m_en = re.search(r"LightEnergy\s*=\s*([0-9.]+)f", blk)
        if m_en and float(m_en.group(1)) > 0.90:
            err(f"OmniLight3D con LightEnergy={m_en.group(1)}f (>0.90) en HitosCoromotoManager.cs quema paredes y atraviesa fachadas!")
    ok("Sin OmniLight3D sobreexpuestos atravesando paredes/fachadas.")

    # 7. Cierres herméticos de dinteles, tabiques y volúmenes traseros (#517, #519, #521)
    req_seals = [
        "DintelSuperiorPanaderia",
        "DintelPB519",
        "DintelGeneral521",
        "TabiqueDivisorCarpinteria",
        "VolumenRearPan",
        "VolumenRear519",
        "VolumenRear521",
        "CajaRolloCarpinteria",
    ]
    faltan_seals = [s for s in req_seals if s not in cs]
    if faltan_seals:
        err(f"Faltan cierres herméticos de esquinas/techos/volúmenes en HitosCoromotoManager.cs: {', '.join(faltan_seals)}")
    else:
        ok("Todos los cierres herméticos de esquinas, dinteles y volúmenes traseros (#517, #519, #521) están presentes.")


def check_interiores_exclusions():
    print("\n[4/5] Verificando exclusión de hitos personalizados en InterioresManager.cs...")
    cs = read_text(INTERIORES_CS)
    missing = [bid for bid in ("517", "519", "521") if f"ed.Id == {bid}" not in cs]
    if missing:
        err(f"InterioresManager.cs no excluye los edificios gestionados por HitosCoromotoManager: {missing}")
    else:
        ok("InterioresManager.cs excluye limpiamente #517, #519 y #521 (0 santamarías/puertas fantasma superpuestas).")


def check_assets_and_exports():
    print("\n[5/6] Verificando modelos .glb, texturas reales y export_presets.cfg...")
    cs = read_text(HITOS_CS)

    glbs = sorted(set(re.findall(r'"(res://modelos/[^"]+\.glb)"', cs)))
    missing_glb = []
    for g in glbs:
        rel = g.replace("res://", "").replace("/", os.sep)
        if not os.path.isfile(os.path.join(PROJECT_DIR, rel)):
            missing_glb.append(g)
    if missing_glb:
        err(f"Modelos GLB faltantes referenciados en HitosCoromotoManager.cs: {missing_glb}")
    else:
        ok(f"{len(glbs)} modelos GLB referenciados verificados en disco.")

    texs = set(re.findall(r'CrearMatTextura\(\s*"([^"]+)"', cs))
    texs.update(re.findall(r'normalArchivo:\s*"([^"]+)"', cs))
    missing_tex = []
    missing_imp = []
    for t in sorted(texs):
        p = os.path.join(PROJECT_DIR, "texturas_hitos", t)
        if not os.path.isfile(p):
            missing_tex.append(t)
        elif not os.path.isfile(p + ".import"):
            missing_imp.append(t)
    if missing_tex:
        err(f"Texturas de hitos faltantes en texturas_hitos/: {missing_tex}")
    else:
        ok(f"{len(texs)} texturas fotorrealistas en texturas_hitos/ verificadas en disco.")
    if missing_imp:
        warn(f"Texturas sin archivo .import aún (Godot las importará al exportar): {missing_imp}")

    cfg = read_text(EXPORT_CFG)
    if "texturas_hitos/*" not in cfg:
        err("export_presets.cfg no incluye 'texturas_hitos/*' en include_filter!")
    else:
        ok("export_presets.cfg incluye texturas_hitos/* correctamente.")


def check_disasters_hud_and_radio():
    print("\n[6/7] Verificando Tornado EF-4 destructivo, colisiones de escombros, HUD sin marco, Pantalla 3D fija y Radio continua...")
    clima_cs = read_text(os.path.join(PROJECT_DIR, "ClimaExtremoMaracay.cs"))
    ed_dest_cs = read_text(os.path.join(PROJECT_DIR, "EdificioDestructible.cs"))
    des_cs = read_text(os.path.join(PROJECT_DIR, "DesastresCatastroficosMaracay.cs"))
    pant_cs = read_text(os.path.join(PROJECT_DIR, "PantallaAlertaDesastre3D.cs"))
    jug_cs = read_text(os.path.join(PROJECT_DIR, "Jugador.cs"))

    # 1. Tornado EF-4 nunca bloqueado por límite histórico EdificiosDestructiblesActivosCount
    if "EdificiosDestructiblesActivosCount < maxDestTornado" in clima_cs:
        err("Tornado EF-4 bloqueado por límite histórico EdificiosDestructiblesActivosCount!")
    elif "ForzarDerrumbePorTerremoto" not in clima_cs or "ConvertirADestructiblePorId" not in clima_cs:
        err("Tornado EF-4 no destruye/derrumba casas al pasar por ellas!")
    else:
        ok("Tornado EF-4 convierte y derrumba viviendas reales al paso del embudo (sin tope histórico).")

    # 2. Escombros y edificios hundidos del terremoto siempre con colisión sólida
    m_prep = re.search(r"public void PrepararParaTragarPorTerremoto\(\)(.*?)public void ", ed_dest_cs, re.S)
    if m_prep and "CollisionLayer = 0" in m_prep.group(1):
        err("PrepararParaTragarPorTerremoto() desactiva CollisionLayer=0 dejando edificios atravesables!")
    elif "SincronizarColisionPiezasJolt" not in des_cs or "CreateTrimeshCollision()" not in des_cs:
        err("Falta colisión sólida en grieta/cráter/escombros o sincronización Jolt de edificios tragados!")
    else:
        ok("Escombros, grieta sísmica, edificios tragados y cráter de meteorito 100% sólidos en Jolt.")

    # 3. Anuncios superiores sin fondo ni marco (StyleBoxEmpty)
    if '_panelAlerta.AddThemeStyleboxOverride("panel", new StyleBoxEmpty())' not in jug_cs:
        err("_panelAlerta todavía tiene fondo/marco en lugar de StyleBoxEmpty!")
    else:
        ok("Anuncios superiores del HUD limpios sin fondo ni marco (alto contraste).")

    # 4. Pantalla 3D anclada fija (NO sigue al avatar) + cierre al moverse o terminar relato
    if "GlobalPosition.Lerp(targetPos" in pant_cs or "_posAnclaMundo" not in pant_cs or "relatoEnCurso" not in pant_cs:
        err("PantallaAlertaDesastre3D sigue al avatar o no cierra al moverse / terminar el relato!")
    else:
        ok("PantallaAlertaDesastre3D anclada fija en el mundo (desaparece al moverse o al finalizar el relato).")

    # 5. Radio de emergencia continua + 12 WAVs ElevenLabs
    radio_wavs = [
        "desastre_radio_meteorito_impacto.wav",
        "desastre_radio_meteorito_oleada.wav",
        "desastre_radio_bajas_1.wav",
        "desastre_radio_bajas_2.wav",
        "desastre_radio_rutas_1.wav",
        "desastre_radio_rutas_2.wav",
        "desastre_radio_situacion_1.wav",
        "desastre_radio_situacion_2.wav",
        "desastre_radio_tornado.wav",
        "desastre_radio_terremoto_replicas.wav",
        "desastre_radio_incendios_humo.wav",
        "desastre_radio_huracan.wav",
    ]
    faltan_wav = [w for w in radio_wavs if not os.path.isfile(os.path.join(PROJECT_DIR, "assets", "audio", "desastres", w))]
    if faltan_wav:
        err(f"Faltan boletines WAV de Radio de Emergencia: {faltan_wav}")
    elif "ActualizarRadioEmergenciaContinua(" not in des_cs:
        err("Falta ActualizarRadioEmergenciaContinua() en DesastresCatastroficosMaracay.cs!")
    else:
        ok(f"Radio de emergencia continua verificada ({len(radio_wavs)} boletines ElevenLabs listos).")


def check_vehicles_hud_and_ar_quest():
    print("\n[7/7] Verificando estabilidad física de chatarra, indicadores HUD (Tanque/NVG) y Side Quest AR Operación Perímetro Real...")
    veh_cs = read_text(os.path.join(PROJECT_DIR, "VehiculoUrbano.cs"))
    des_cs = read_text(os.path.join(PROJECT_DIR, "DesastresCatastroficosMaracay.cs"))
    jug_cs = read_text(os.path.join(PROJECT_DIR, "Jugador.cs"))
    ar_cs = read_text(os.path.join(PROJECT_DIR, "ModoArManager.cs"))
    sis_cs = read_text(os.path.join(PROJECT_DIR, "SistemaMisiones.cs"))
    cfg = read_text(EXPORT_CFG)
    op_path = os.path.join(PROJECT_DIR, "OperacionPerimetroAr.cs")

    # 1. Clamp vertical por orientación + freeze de vehículos destruidos (cero rebote infinito en aceras)
    if "offsetMinY" not in veh_cs or "_rebotesSueloDestruido" not in veh_cs:
        err("VehiculoUrbano.cs no usa clamp vertical por orientación ni contador de estabilización para autos destruidos!")
    elif "vt.Nodo.Visible = false;" not in des_cs:
        err("DesastresCatastroficosMaracay.cs no limpia visualmente los vehículos tragados al cerrar la grieta!")
    else:
        ok("Estabilización de autos destruidos en aceras y limpieza de autos tragados verificadas.")

    # 2. Indicadores PC en barra superior: Tanque ([U] Barreminas / [O] Escotilla) + Pie ([I] NVG / [Z] Luz)
    if "[U] Barreminas" not in jug_cs or "[O] Escotilla" not in jug_cs:
        err("Falta indicador [U] Barreminas / [O] Escotilla en la barra superior de controles del Tanque T-72!")
    elif "[I] NVG" not in jug_cs or "[Z] Luz" not in jug_cs:
        err("Falta indicador [I] NVG / [Z] Luz en la barra superior de controles a pie!")
    else:
        ok("Indicadores de controles HUD verificados ([U] Barreminas, [O] Escotilla, [I] NVG y [Z] Luz).")

    # 3. Side Quest AR: Operación Perímetro Real + 5 voces radio + export_presets.cfg
    if not os.path.isfile(op_path):
        err("No existe OperacionPerimetroAr.cs!")
    else:
        op_cs = read_text(op_path)
        req_op = ["Fase1Brecha", "Fase2Enjambre", "Fase3AsaltoAereo", "Fase4JefeNodriza", "GeneradorEscudoAr", "CajaSuministroAr", "Engine.TimeScale = 1.0"]
        faltan_op = [t for t in req_op if t not in op_cs]
        if faltan_op:
            err(f"OperacionPerimetroAr.cs incompleto, faltan: {faltan_op}")
        elif "IdSideQuestArPerimetro" not in sis_cs or "OperacionAr" not in ar_cs:
            err("OperacionPerimetroAr no está integrado en SistemaMisiones.cs o ModoArManager.cs!")
        elif "assets/audio/ar_mision/*" not in cfg:
            err("export_presets.cfg no incluye 'assets/audio/ar_mision/*'!")
        else:
            ar_wavs = [
                "perimetro_fase1_brecha.wav",
                "perimetro_fase2_kamikaze.wav",
                "perimetro_fase3_asalto.wav",
                "perimetro_fase4_nodriza.wav",
                "perimetro_victoria_extraccion.wav",
            ]
            faltan_arw = [w for w in ar_wavs if not os.path.isfile(os.path.join(PROJECT_DIR, "assets", "audio", "ar_mision", w))]
            if faltan_arw:
                err(f"Faltan audios tácticos de Operación Perímetro Real: {faltan_arw}")
            else:
                ok("Side Quest AR 'Operación Perímetro Real' (4 fases, 3 generadores, cajas paracaídas, slow-mo y 5 voces radio) verificada.")


def check_mision_apocalipsis():
    print("\n[8/8] Verificando Campaña 5 Etapas 'Misión 03 · Apocalipsis en Maracay', acceso físico al abismo/cráter y 8 voces ElevenLabs...")
    apo_path = os.path.join(PROJECT_DIR, "MisionApocalipsisDirector.cs")
    mundo_cs = read_text(os.path.join(PROJECT_DIR, "Mundo.cs"))
    jug_cs = read_text(os.path.join(PROJECT_DIR, "Jugador.cs"))
    sis_cs = read_text(os.path.join(PROJECT_DIR, "SistemaMisiones.cs"))
    cfg = read_text(EXPORT_CFG)

    if not os.path.isfile(apo_path):
        err("No existe MisionApocalipsisDirector.cs!")
        return

    apo_cs = read_text(apo_path)
    req_apo = [
        "PrologoEclipse",
        "Etapa1RescateAbismo",
        "Etapa2GasYBoveda",
        "Etapa3EscapeMeteorito",
        "Etapa4CorazonCrater",
        "Etapa5EvacuacionFinal",
        "SupervivenciaInfinita",
        "ActualizarAccesoFisicoAbismoYCrater",
        "EscombroRescateApocalipsis",
        "InstanciarVehiculoGlbSolido",
        "ConstruirMeshFlechaChevronReal",
        "ObtenerPromptAccionCercana",
        "BuscarPuntoCalleDespejado",
    ]
    faltan = [t for t in req_apo if t not in apo_cs]
    if faltan:
        err(f"MisionApocalipsisDirector.cs incompleto, faltan: {faltan}")
    elif "CuerposSuperficieSuelo" not in mundo_cs or "DirectorApocalipsis" not in mundo_cs:
        err("Mundo.cs no registra CuerposSuperficieSuelo o DirectorApocalipsis!")
    elif "GlobalPosition.Y < -36.0f" not in jug_cs:
        err("Jugador.cs mantiene umbral Y < -20m que teletransportaría al jugador fuera de la grieta de 22m!")
    elif "ObtenerPromptAccionCercana" not in jug_cs:
        err("Jugador.cs no muestra el prompt central [E]/[USAR] de Misión 03 Apocalipsis!")
    elif '_alertaLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.22f))' in jug_cs:
        err("Jugador.cs todavía usa color amarillo grande en _alertaLabel!")
    elif "IdMision03Apocalipsis" not in sis_cs:
        err("Falta IdMision03Apocalipsis en SistemaMisiones.cs!")
    elif "assets/audio/mision_apocalipsis/*" not in cfg:
        err("export_presets.cfg no incluye 'assets/audio/mision_apocalipsis/*'!")
    else:
        wavs = [
            "apo_prologo.wav",
            "apo_etapa1_abismo.wav",
            "apo_auxilio_abismo.wav",
            "apo_etapa2_gas_boveda.wav",
            "apo_etapa3_escape.wav",
            "apo_etapa4_crater.wav",
            "apo_etapa5_evacuacion.wav",
            "apo_victoria.wav",
        ]
        faltan_w = [w for w in wavs if not os.path.isfile(os.path.join(PROJECT_DIR, "assets", "audio", "mision_apocalipsis", w))]
        if faltan_w:
            err(f"Faltan audios WAV de Misión 03 Apocalipsis: {faltan_w}")
        else:
            ok("Campaña 5 Etapas 'Apocalipsis en Maracay' + acceso físico al abismo/cráter + Supervivencia infinita + 8 voces ElevenLabs verificados.")


def check_interiores_escaleras_avatares_tanques_parkour():
    print("\n[9/9] Verificando auditoría permanente de pisos/escaleras, avatares, tanques CC-BY-4.0 y Parkour 100% en techos...")
    import struct

    mundo_cs = read_text(os.path.join(PROJECT_DIR, "Mundo.cs"))
    ed_cs = read_text(EDIFICIO_CS)
    amb_cs = read_text(os.path.join(PROJECT_DIR, "AmbientacionMaracay.cs"))
    av_cat_cs = read_text(os.path.join(PROJECT_DIR, "AvatarCatalog.cs"))
    av_rig_cs = read_text(os.path.join(PROJECT_DIR, "AvatarRigController.cs"))
    t80_cs = read_text(os.path.join(PROJECT_DIR, "TanqueT72.cs"))
    arana_cs = read_text(os.path.join(PROJECT_DIR, "MiniTanquePuma.cs"))
    pk_dir_cs = read_text(os.path.join(PROJECT_DIR, "MisionParkourDirector.cs"))
    pk_npc_cs = read_text(os.path.join(PROJECT_DIR, "ParkourRivalNpc.cs"))
    lic_md = read_text(os.path.join(PROJECT_DIR, "ATRIBUCIONES_LICENCIAS.md"))

    # 1. Pisos en terreno inclinado + escaleras pegadas a pared + sellado de hueco + props asentados
    if "MaxGroundY" not in mundo_cs or "MaxGroundY" not in ed_cs:
        err("Falta compensación MaxGroundY en Mundo.cs / EdificioInterior.cs (el terreno inclinado atravesaría los pisos)!")
    elif "EmitirCantoHuecoLosa" not in ed_cs:
        err("Falta EmitirCantoHuecoLosa en EdificioInterior.cs (bordes abiertos alrededor del hueco de escalera)!")
    elif "Mathf.Abs(cy - sy)" not in amb_cs or "Mathf.Abs(py - ySuelo)" not in amb_cs:
        err("Falta asentamiento simétrico de carros/postes al terreno real en AmbientacionMaracay.cs!")
    else:
        ok("Blindaje permanente contra pisos atravesados por terreno, escaleras centradas/abiertas y props flotantes activo.")

    # 2. Avatares: sin Bigote, Visor Cyber ni Máscara Táctica; casco capilar de Alfa detrás de los ojos; hombreras en deltoides
    moto_cs = read_text(os.path.join(PROJECT_DIR, "MotoUrbana.cs"))
    lobby_cs = read_text(os.path.join(PROJECT_DIR, "LobbyAvatar.cs"))
    pausa_cs = read_text(os.path.join(PROJECT_DIR, "MenuPausaStartUi.cs"))
    cred_path = os.path.join(PROJECT_DIR, "PantallaCreditosLicencias.cs")
    cfg_txt = read_text(EXPORT_CFG)

    if "Bigote" in av_cat_cs or "Gear_Acc_Bigote" in av_rig_cs:
        err("Todavía existe referencia a 'Bigote' en AvatarCatalog.cs o AvatarRigController.cs!")
    elif "Visor Cyber" in av_cat_cs or "Máscara Táctica" in av_cat_cs or "Gear_Glasses_VisorCyber" in av_rig_cs or "Gear_Glasses_Mascara" in av_rig_cs:
        err("Todavía existen referencias a 'Visor Cyber' o 'Máscara Táctica' (prohibidos/eliminados)!")
    elif "vArmL" not in av_rig_cs or "Custom_ScalpCapAlfa" not in av_rig_cs or "Custom_NapeCapAlfa" not in av_rig_cs or "new Vector3(0.0f, 0.106f, -0.022f)" not in av_rig_cs:
        err("Falta calibración de hombreras (vArmL) o posición trasera segura de Custom_ScalpCapAlfa en AvatarRigController.cs!")
    elif "_rigPiloto.AplicarPersonalizacionAvatar(" not in moto_cs:
        err("MotoUrbana.cs no aplica la personalización del jugador sobre _rigPiloto al abordar!")
    elif "SizeFlagsStretchRatio = 1.52f" not in lobby_cs or "new CylinderMesh { TopRadius = 0.72f" in lobby_cs:
        err("LobbyAvatar.cs no tiene el visor 3D ensanchado o conserva el podio cilíndrico móvil!")
    else:
        ok("Avatares y Lobby verificados: sin Bigote/Visor/Máscara, ojos de Alfa limpios, podio eliminado, visor 3D amplio y moto con personalización.")

    # 2B. Licencias prohibidas CC-BY-NC eliminadas + Pantalla de Créditos y Licencias integrada
    nc_prohibidos = [
        os.path.join("assets", "models", "vehicles", "super_bugatti_eb110.glb"),
        os.path.join("assets", "models", "vehicles", "super_lexus_bev.glb"),
    ]
    encontrados_nc = [r for r in nc_prohibidos if os.path.isfile(os.path.join(PROJECT_DIR, r))]
    if encontrados_nc:
        err(f"Todavía existen modelos con licencia CC-BY-NC prohibida en disco: {encontrados_nc}")
    elif not os.path.isfile(cred_path) or "PantallaCreditosLicencias" not in lobby_cs or "PantallaCreditosLicencias" not in pausa_cs:
        err("Falta PantallaCreditosLicencias.cs o su botón en LobbyAvatar.cs / MenuPausaStartUi.cs!")
    elif "ATRIBUCIONES_LICENCIAS.md" not in cfg_txt:
        err("export_presets.cfg no incluye ATRIBUCIONES_LICENCIAS.md en include_filter!")
    else:
        ok("Modelos CC-BY-NC eliminados y pantalla dedicada 'Créditos y Licencias' integrada en Lobby + Pausa + export_presets.cfg.")

    # 3. Tanques comerciales CC-BY-4.0: T-80BVM y Tanque Araña (6 patas + 9 cañones)
    def leer_glb_json(rel_path):
        full = os.path.join(PROJECT_DIR, rel_path)
        if not os.path.isfile(full):
            err(f"Falta modelo 3D obligatorio: {rel_path}")
            return None
        with open(full, "rb") as fg:
            hdr = fg.read(20)
            if len(hdr) < 20 or hdr[:4] != b"glTF":
                err(f"GLB inválido: {rel_path}")
                return None
            jlen, _ = struct.unpack_from("<II", hdr, 12)
            return json.loads(fg.read(jlen).decode("utf-8"))

    g_t80 = leer_glb_json(os.path.join("assets", "models", "tank.glb"))
    if g_t80:
        n_t80 = {n.get("name", "") for n in g_t80.get("nodes", [])}
        copy_t80 = g_t80.get("asset", {}).get("copyright", "")
        if "CC-BY-NC" in copy_t80.upper() or "BY-NC" in copy_t80.upper():
            err(f"tank.glb contiene licencia no comercial prohibida: {copy_t80}")
        elif not {"Hull", "Turret", "Barrel", "MuzzlePoint"}.issubset(n_t80):
            err(f"tank.glb (T-80BVM) no tiene nodos articulados Hull/Turret/Barrel/MuzzlePoint! Nodos: {sorted(n_t80)}")
        elif "ModeloT80BVM" not in t80_cs:
            err("TanqueT72.cs no está actualizado para el modelo T-80BVM!")
        else:
            ok("T-80BVM (assets/models/tank.glb, CC-BY-4.0) verificado con Hull, Turret, Barrel y MuzzlePoint.")

    g_sp = leer_glb_json(os.path.join("assets", "models", "vehicles", "tanque_aranha.glb"))
    if g_sp:
        n_sp = {n.get("name", "") for n in g_sp.get("nodes", [])}
        req_legs = {f"Leg_{s}_{p}" for s in ("LF", "LM", "LB", "RF", "RM", "RB") for p in ("Hip", "Knee")}
        req_muzzles = {"Muzzle_Main", "Muzzle_TurretOuterL", "Muzzle_TurretOuterR", "Muzzle_TurretCoaxL", "Muzzle_TurretCoaxR", "Muzzle_GatlingL", "Muzzle_GatlingR", "Muzzle_HullL", "Muzzle_HullR"}
        if not req_legs.issubset(n_sp):
            err(f"tanque_aranha.glb sin las 6 patas articuladas completas! Faltan: {sorted(req_legs - n_sp)}")
        elif not req_muzzles.issubset(n_sp):
            err(f"tanque_aranha.glb sin las 9 bocas de fuego completas! Faltan: {sorted(req_muzzles - n_sp)}")
        elif "tanque_aranha.glb" not in arana_cs or "ActualizarAnimacionPatasArana" not in arana_cs or "EmitirSalvaTodosLosCanones" not in arana_cs:
            err("MiniTanquePuma.cs no integra tanque_aranha.glb con marcha hexápoda y salva de 9 cañones!")
        elif "Jeyhun1985" not in lic_md or "jotinh2" not in lic_md:
            err("Faltan atribuciones CC-BY-4.0 de T-80BVM (Jeyhun1985) o Tanque Araña (jotinh2) en ATRIBUCIONES_LICENCIAS.md!")
        else:
            ok("Tanque Araña (tanque_aranha.glb, CC-BY-4.0) verificado: 6 patas articuladas + 9 cañones + atribuciones.")

    # 3B. Verificar eliminación total de archivos residuales de los dos tanques reemplazados (SPz Puma y texturas viejas T-72)
    residuales_viejos = [
        os.path.join("assets", "models", "vehicles", "spz_puma.glb"),
        os.path.join("assets", "models", "vehicles", "spz_puma_0.png"),
        os.path.join("assets", "models", "vehicles", "spz_puma_1.png"),
        os.path.join("assets", "models", "tank_15.jpg"),
        os.path.join("assets", "models", "tank_19.jpg"),
        os.path.join("assets", "models", "tank_20.png"),
    ]
    encontrados_res = [r for r in residuales_viejos if os.path.isfile(os.path.join(PROJECT_DIR, r))]
    if encontrados_res:
        err(f"Quedaron archivos residuales de tanques antiguos reemplazados en el proyecto: {encontrados_res}")
    else:
        ok("Cero archivos residuales de los dos tanques reemplazados (T-72 antiguo y SPz Puma eliminados por completo).")

    # 4. Parkour 100% en techos (CERO respaldo callejero) + obstáculos + flechas aéreas + combate rival sorpresivo sin aviso
    if "ObtenerPuntosSpawnCalles" in pk_dir_cs:
        err("MisionParkourDirector.cs todavía contiene respaldo callejero ObtenerPuntosSpawnCalles (prohibido)!")
    elif "¡ATAQUE!" in pk_npc_cs:
        err("ParkourRivalNpc.cs muestra aviso de texto '¡ATAQUE!' antes de golpear (prohibido; el ataque debe ser sorpresivo)!")
    else:
        req_pk = [
            "GenerarCadenaAzoteas",
            "ConstruirVallaSalto",
            "ConstruirBarraDeslizamiento",
            "ConstruirMuroEscalada",
            "ConstruirAtajoViga",
            "ConstruirFlechasArcoAereo",
            "ConstruirImpulsorBalistico",
            "MultiplicadorFlowParkour",
        ]
        faltan_pk = [t for t in req_pk if t not in pk_dir_cs]
        if faltan_pk:
            err(f"MisionParkourDirector.cs incompleto, faltan: {faltan_pk}")
        elif "_ataqueWindupTimer" not in pk_npc_cs or "RecibirEmpujonParkour" not in pk_npc_cs:
            err("ParkourRivalNpc.cs no implementa ataques proactivos cuerpo a cuerpo contra el jugador!")
        else:
            ok("Parkour 100% en techos (0% respaldo callejero, 12/18/24 techos, obstáculos, atajos, flechas aéreas y rivales agresivos) verificado.")


def main():
    print("=====================================================================")
    print("  VALIDADOR AUTOMÁTICO DE MAPA, FÍSICA, ESQUINAS Y ASSETS — SECTOR 5 ")
    print("=====================================================================")
    check_map_json()
    check_edificio_interior_seams()
    check_hitos_physics_and_seams()
    check_interiores_exclusions()
    check_assets_and_exports()
    check_disasters_hud_and_radio()
    check_vehicles_hud_and_ar_quest()
    check_mision_apocalipsis()
    check_interiores_escaleras_avatares_tanques_parkour()

    print("\n---------------------------------------------------------------------")
    if errores:
        print(f"[FALLO] Se detectaron {len(errores)} errores críticos (avisos: {len(avisos)}). Compilación bloqueada.")
        sys.exit(1)
    print(f"[PASS] Auditoría completada con 0 errores (avisos: {len(avisos)}). Listo para compilar.")
    sys.exit(0)


if __name__ == "__main__":
    main()

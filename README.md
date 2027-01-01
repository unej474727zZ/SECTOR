<div align="center">

# 🏙️ MARACAY DESTRUCTIBLE — SECTOR 5 (La Coromoto)

**Shooter táctico 3D de mundo abierto con destrucción estructural masiva, Realidad Aumentada (AR) nativa, multijugador ENet y clima extremo sobre calles y edificios reales de Maracay, Venezuela.**

[![Godot Engine](https://img.shields.io/badge/Godot-4.7.2%20Mono%20(.NET)-478CBF?logo=godotengine&logoColor=white)](https://godotengine.org/)
[![.NET](https://img.shields.io/badge/.NET-8.0%20%7C%209.0%20(Android)-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Android APK](https://img.shields.io/github/v/release/unej474727zZ/SECTOR?label=Android%20APK%20Release&color=10b981&logo=android&logoColor=white)](https://github.com/unej474727zZ/SECTOR/releases/latest)
[![Build Android APK](https://github.com/unej474727zZ/SECTOR/actions/workflows/build-android-release.yml/badge.svg)](https://github.com/unej474727zZ/SECTOR/actions/workflows/build-android-release.yml)

<br>

![Maracay Destructible — Vista Principal](web_portal/media/shot_hero.jpg)

**[📥 Descargar Último APK (GitHub Releases)](https://github.com/unej474727zZ/SECTOR/releases/latest)** · **[🌐 Portal de Descargas PC & Android](http://162.35.32.113/maracay/)** · **[🎮 Controles PC](CONTROLES_PC.md)** · **[📜 Licencias y Atribuciones](ATRIBUCIONES_LICENCIAS.md)**

</div>

---

## 📋 Tabla de Contenidos

1. [Galería del Juego](#-galería-del-juego)
2. [Características Principales](#-características-principales)
3. [Catálogo Detallado de Modelos 3D](#-catálogo-detallado-de-modelos-3d)
   - [Avatares Jugables (7 Operadores)](#1-avatares-jugables-7-operadores)
   - [Arsenal y Modelos de Armas 3D (15 Modelos GLB / 19 Armas)](#2-arsenal-y-modelos-de-armas-3d-15-modelos-glb--19-armas)
   - [Vehículos Terrestres y Blindados (12 Modelos GLB)](#3-vehículos-terrestres-y-blindados-12-modelos-glb)
   - [Modelos Espaciales NASA (ISS)](#4-modelos-espaciales-nasa-estación-espacial-internacional)
   - [Interiores, Accesos, Corotos y Restaurante (41 Modelos CC0)](#5-interiores-accesos-corotos-y-restaurante-41-modelos-cc0)
   - [Sistema de Animaciones Humanoides](#6-sistema-de-animaciones-humanoides-assetsanimations)
4. [Origen y Arquitectura Completa de Sonidos y Audio](#-origen-y-arquitectura-completa-de-sonidos-y-audio)
5. [Texturas PBR y Shaders GLSL Personalizados](#-texturas-pbr-y-shaders-glsl-personalizados)
6. [Arquitectura del Proyecto (C#, Android AR y VPS)](#-arquitectura-del-proyecto-c-android-ar-y-vps)
7. [Controles Principales (PC)](#-controles-principales-pc)
8. [Compilación Local y CI/CD Automático (GitHub Releases)](#-compilación-local-y-cicd-automático-github-releases)
9. [Atribuciones y Licencias](#-atribuciones-y-licencias-100-uso-comercial-permitido)

---

## 📸 Galería del Juego

<table>
  <tr>
    <td width="50%">
      <img src="web_portal/media/shot_panorama_maracay.jpg" alt="Panorama de Maracay" />
      <p align="center"><em>Panorama urbano de Sector 5 / La Coromoto con huellas y alturas reales</em></p>
    </td>
    <td width="50%">
      <img src="web_portal/media/shot_explosion_calle.jpg" alt="Explosión y destrucción en calle" />
      <p align="center"><em>Destrucción estructural y reacción en cadena con física Jolt 3D</em></p>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="web_portal/media/shot_m16_ads.jpg" alt="Apuntado M16A2" />
      <p align="center"><em>Combate táctico con M16A2, apuntado y mira óptica</em></p>
    </td>
    <td width="50%">
      <img src="web_portal/media/shot_parque_moto.jpg" alt="Parque Santos Michelena y Moto" />
      <p align="center"><em>Parque Santos Michelena y conducción de Moto Urbana</em></p>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="web_portal/media/shot_estadio_colmenares.jpg" alt="Estadio José Pérez Colmenares" />
      <p align="center"><em>Estadio José Pérez Colmenares (béisbol) recreado a escala</em></p>
    </td>
    <td width="50%">
      <img src="web_portal/media/shot_estadio_ghersi.jpg" alt="Estadio Olímpico Hermanos Ghersi" />
      <p align="center"><em>Estadio Olímpico Hermanos Ghersi Páez</em></p>
    </td>
  </tr>
  <tr>
    <td colspan="2" align="center">
      <img src="web_portal/media/shot_noche_luces.jpg" alt="Maracay de noche con iluminación dinámica" width="75%" />
      <p align="center"><em>Iluminación nocturna dinámica, ciclo 24h y clima extremo</em></p>
    </td>
  </tr>
</table>

---

## 🚀 Características Principales

- **Mapa Real de Maracay (Sector 5 / La Coromoto):** Más de **1,164 edificios destructibles** construidos desde huellas reales (*Google Open Buildings v3*), alturas satelitales (*Open Buildings 2.5D*), vialidad de *OpenStreetMap / Overture Maps* y relieve real (*AWS Terrarium DEM*). Incluye **Parque Santos Michelena**, **Estadio José Pérez Colmenares** y **Estadio Hermanos Ghersi**.
- **Destrucción Física con Jolt Physics:** Fachadas, pisos, techos, vidrios rompibles, gasolineras explosivas con reacción en cadena e interiores visitables llenos de mobiliario ("corotos") reactivo.
- **Modo Realidad Aumentada / Mixta (AR / VR-Ready) Nativo en Android:** Puente Java nativo (`Sector5ArBridge.java`) usando **Camera2 HD 16:9 (640×360)** + **Sensores 9-DoF / 6-DoF** (control híbrido táctil + giroscopio para jugar de pie o sentado) + **GPS (`LocationManager`)** sin depender de ARCore, con enemigos procedurales AR, pool cero-GC para VFX/trazadoras, audio dedicado de impactos AR y captura colaborativa de mapas al VPS.
- **Hitos Fotorrealistas Reales de La Coromoto (`HitosCoromotoManager.cs`):** Reconstruidos con fotografías HDR reales rectificadas del sector (`texturas_hitos/`): **Iglesia Nuestra Señora de Coromoto** (fachada real con frontón, cruz, pendón jubilar, rampa con balaustrada y cerco perimetral), **Panadería Pastelería Charcutería La Nueva Mansión del Trigo IV, C.A.** (marquesina inclinada roja/dorada en esquina, piedra laja PBR, banner navideño, tachas peatonales y **Rigo Licorería Sports Bar**), **cuadra real de Calle Aragua junto a Casa #70** (casa 2 plantas con santamaría azul, muro verde menta con portón blanco y frente de Casa #70), **FETRARAGUA** (edificio azul/crema, Salón de Eventos y valla real), **muro desgastado con cartel "SE VENDE TERRENO"** de la parcela vecina y **casa rosada** frente a la Iglesia.
- **Misión 01 — Persecución en Maracay:** Narrativa cinematográfica con 34 transmisiones de radio militar, 7 perfiles de voz por avatar, persecución con vehículos, SPz Puma, moto y RPG.
- **Combate Completo (19 Armas + La Hora del Kung Fu):** Desde armas de fuego y lanzallamas hasta katana, motosierra, gancho táctico, dron FPV, ataque orbital satelital y combate cuerpo a cuerpo Kung Fu (`Jab → Cross → Hook`, `Hurricane Kick`, bloqueo, roll y slide).
- **Clima Extremo y Cielo Astronómico Real:** Ciclo real 24h, lluvia, tormenta eléctrica, huracán con granizo e inundación, tornado EF-4, binoculares astronómicos (`10x–45x`) y paso orbital real de la **Estación Espacial Internacional (ISS)**.
- **Multijugador & Servicios Online (VPS):** Servidor dedicado ENet (UDP 7780), voz en vivo Push-to-Talk (proximidad 3D / radio global), chat social, radio Trance en streaming, Smart TV 55" en vivo dentro de los edificios y auto-actualizador OTA (`version.json` + `patch.pck`).
- **Perfil Dual de Gráficos:** Modo **Compatible** (`GL Compatibility` optimizado para móviles Android y laptops con Intel HD) y modo **Ultra Forward+** (D3D12 / Vulkan con SDFGI, SSAO, SSIL, Bloom HDR y sombras 4K en PCs con GPU dedicada).

---

## 🧊 Catálogo Detallado de Modelos 3D

### 1. Avatares Jugables (7 Operadores)

Ubicados en `assets/models/avatars/` (`avatar_01.glb` a `avatar_07.glb`), con miniaturas `.webp` en `assets/models/avatars/thumbs/` y rig humanoide unificado compatible con toda la librería de locomoción, prone/crawl, combate Kung Fu y katana.

| Vista | ID / Archivo | Nombre | Rol Táctico | Perfil de Voz | Peso GLB |
| :---: | :--- | :--- | :--- | :--- | :---: |
| <img src="assets/models/avatars/thumbs/avatar_01.webp" width="56" /> | `avatar_01.glb` | **Operador Alfa** | Asalto Urbano | Femenino (`avatar_0_*`) | 1.69 MB |
| <img src="assets/models/avatars/thumbs/avatar_02.webp" width="56" /> | `avatar_02.glb` | **Táctico Bravo** | Infiltración | Masculino (`avatar_1_*`) | 2.47 MB |
| <img src="assets/models/avatars/thumbs/avatar_03.webp" width="56" /> | `avatar_03.glb` | **Comando Charlie** | Demoliciones | Masculino (`avatar_2_*`) | 3.33 MB |
| <img src="assets/models/avatars/thumbs/avatar_04.webp" width="56" /> | `avatar_04.glb` | **Vanguardia Delta** | Choque Pesado | Masculino (`avatar_3_*`) | 2.87 MB |
| <img src="assets/models/avatars/thumbs/avatar_05.webp" width="56" /> | `avatar_05.glb` | **Explorador Eco** | Reconocimiento | Femenino (`avatar_4_*`) | 2.61 MB |
| <img src="assets/models/avatars/thumbs/avatar_06.webp" width="56" /> | `avatar_06.glb` | **Asalto Foxtrot** | Fuerza Especial | Femenino (`avatar_5_*`) | 3.86 MB |
| <img src="assets/models/avatars/thumbs/avatar_07.webp" width="56" /> | `avatar_07.glb` | **Fuerza Golf** | Ingeniero Táctico | Masculino (`avatar_6_*`) | 1.48 MB |

---

### 2. Arsenal y Modelos de Armas 3D (15 Modelos GLB / 19 Armas)

Ubicados en `assets/models/weapons/`. Modelos optimizados con materiales limpios para 1ª y 3ª persona, apuntado ADS y compatibilidad con la mira óptica **Ojo de Pez PiP** (`mira_ojo_de_pez.gdshader`).

| Modelo 3D (`assets/models/weapons/`) | Arma / Uso en Juego | Categoría | Peso |
| :--- | :--- | :--- | :---: |
| `m16a2_clean.glb` | **Rifle M16A2** — rifle de asalto estándar con recarga y modo ADS | Rifle de Asalto | 1.66 MB |
| `desert_eagle_clean.glb` | **Desert Eagle .50** — pistola semiautomática de alto calibre | Pistola Pesada | 1.04 MB |
| `revolver_clean.glb` | **Revólver .44 Magnum** — alto daño puntual con animación de recarga | Pistola / Revólver | 4.29 MB |
| `smg_clean.glb` | **Dual SMG 9mm** — subfusiles rápidos de combate urbano cercano | Subfusil (SMG) | 422 KB |
| `sniper_50cal_clean.glb` | **Rifle Francotirador Cal. .50** — larga distancia con mira óptica Ojo de Pez PiP | Francotirador | 889 KB |
| `minigun_clean.glb` | **Minigun Rotativa** — fuego sostenido de altísima cadencia contra edificios y blindados | Arma Pesada | 762 KB |
| `twin_dshk_clean.glb` | **DShK Doble 12.7mm** — ametralladora pesada antiaérea/antimaterial con munición HE | Arma Pesada | 1.87 MB |
| `browning_m2_turret.glb` | **Torreta Browning M2 .50** — torreta pesada recogible/desplegable (`PickupTorretaM2.cs`) | Torreta / Pickup | 2.02 MB |
| `flamethrower_clean.glb` | **Lanzallamas** — ignición continua, fuego propagable y recarga de tanque | Incendiaria | 573 KB |
| `chainsaw_clean.glb` | **Motosierra Táctica** — corte cuerpo a cuerpo con chispas y motor continuo | Cuerpo a Cuerpo | 1.21 MB |
| `katana_clean.glb` | **Katana** — combos rápidos, golpe pesado, dash y bloqueo (`kf_katana_*`) | Cuerpo a Cuerpo | 2.30 MB |
| `katana_sheath_clean.glb` | **Vaina de Katana** — complemento en cadera con animaciones de desenfunde/enfunde | Accesorio | 1.65 MB |
| `knife_clean.glb` | **Cuchillo Táctico** — ataque rápido silencioso | Cuerpo a Cuerpo | 2.84 MB |
| `crowbar_clean.glb` | **Palanca (Crowbar)** — ruptura de accesos y combate cercano | Herramienta / Melee | 2.06 MB |
| `grapple_gun_clean.glb` | **Pistola Gancho Táctico** — desplazamiento vertical entre edificios y azoteas | Movilidad Táctica | 128 KB |

> El arsenal completo de **19 herramientas/armas** se complementa con explosivos tácticos (**C-4 detonable**, **granadas**), **botiquín médico**, **Dron FPV** y el **Sistema Satelital Orbital #15** (ataque aéreo y suministros), más el modo **La Hora del Kung Fu** (`K`).

---

### 3. Vehículos Terrestres y Blindados (12 Modelos GLB)

Ubicados en `assets/models/` y `assets/models/vehicles/`, con física vehicular, luces, bocina, cámara interior/exterior y colisiones contra edificios y tráfico.

| Modelo 3D | Vehículo | Rol y Características | Peso |
| :--- | :--- | :--- | :---: |
| `assets/models/tank.glb` | **Tanque T-80BVM** | Blindado principal invocable (`T`), cañón principal 125mm, MG 12.7mm, escotilla (`O`) y barreminas (`U`) (`Jeyhun1985`, `CC-BY-4.0`) | 19.76 MB |
| `assets/models/vehicles/tanque_aranha.glb` | **Tanque Araña Hexápodo** | Blindado articulado de 6 patas con 9 cañones (`MiniTanquePuma.cs`), protagonista en Misión 01 (`jotinh2`, `CC-BY-4.0`) | 730 KB |
| `assets/models/motorcycle.glb` | **Moto Urbana** | Moto ágil invocable (`Y`) con turbo, granada lateral y acrobacias (`MotoUrbana.cs`) | 150 KB |
| `assets/models/vehicles/bus_sector_zero.glb` | **Autobús Sector Zero** | Transporte urbano de Maracay con físicas pesadas (`AutobusSectorZero.cs`) | 845 KB |
| `assets/models/vehicles/car_sedan.glb` | **Sedán Urbano** | Vehículo civil conducible y de tráfico callejero | 519 KB |
| `assets/models/vehicles/car_compact.glb` | **Compacto** | Auto urbano ágil para calles estrechas | 501 KB |
| `assets/models/vehicles/car_suv.glb` | **SUV / Camioneta** | Vehículo utilitario familiar de mayor masa | 500 KB |
| `assets/models/vehicles/car_minivan.glb` | **Minivan** | Vehículo clave de persecución y tráfico en Misión 01 | 499 KB |
| `assets/models/vehicles/car_pickup.glb` | **Pickup** | Camioneta de carga urbana | 492 KB |
| `assets/models/vehicles/car_hatchback.glb` | **Hatchback** | Auto compacto deportivo de ciudad | 488 KB |
| `assets/models/vehicles/car_sport.glb` | **Deportivo** | Alta velocidad punta y aceleración | 483 KB |
| `assets/models/vehicles/car_offroad.glb` | **Todoterreno 4×4** | Suspensión elevada para escombros y parque | 438 KB |

---

### 4. Modelos Espaciales NASA (Estación Espacial Internacional)

Ubicados en `assets/models/space/` y gestionados por `EstacionEspacialIss.cs` + `BinocularesUi.cs`:

| Modelo 3D | Descripción | Peso |
| :--- | :--- | :---: |
| `assets/models/space/iss_hq_nasa.glb` | **ISS Alta Definición (NASA)** — modelo detallado visible al hacer seguimiento con los Binoculares Astronómicos (`10x–45x`, tecla `F8`) | 3.47 MB |
| `assets/models/space/iss_clon_nasa.glb` | **ISS Ligero / LOD (NASA)** — versión liviana para el paso orbital sobre Maracay (`F9`, trayectoria de 95 segundos) | 281 KB |

---

### 5. Interiores, Accesos, Corotos y Restaurante (41 Modelos CC0)

Ubicados en `modelos/interiores/` (procedentes de **Kenney Assets — Licencia CC0 1.0 Dominio Público**, gestionados por `BibliotecaInteriores.cs`, `EdificioInterior.cs` y `CorotoReactivo.cs`):

- **Accesos (`modelos/interiores/accesos/` — 4 modelos):** `porton_garaje_metalico.glb`, `puerta_blanca.glb`, `puerta_hierro_seguridad.glb`, `puerta_madera_tambor.glb`.
- **Mobiliario y "Corotos" Reactivos (`modelos/interiores/corotos/` — 18 modelos):** `caja_reactiva_grande.glb`, `caja_registradora.glb`, `cama_individual.glb`, `cama_matrimonial.glb`, `cocina_4hornillas.glb`, `escaparate_closet.glb`, `escritorio_estudio.glb`, `estante_mercancia.glb`, `fregadero_meson.glb`, `mesa_comedor.glb`, `mesita_centro.glb`, `microondas.glb`, `nevera_cocina.glb`, `silla_comedor.glb`, `sillon_individual.glb`, `sofa_3puestos.glb`, `televisor_pantalla_plana.glb` *(interactivo con Smart TV 55" en vivo)*, `televisor_viejo_crt.glb`.
- **Restaurante / Local Comercial (`modelos/interiores/restaurante/` — 19 modelos):** `barra_cocina.glb`, `bebida.glb`, `campana_extractora.glb`, `ensalada.glb`, `estufa_industrial.glb`, `fregadero_cocina.glb`, `mesa_restaurante.glb`, `nevera_industrial.glb`, `olla.glb`, `papas_fritas.glb`, `papelera.glb`, `pincho_pollo.glb`, `plato.glb`, `pollo_entero.glb`, `presa_pollo.glb`, `sarten.glb`, `silla_restaurante.glb`, `tabla_picar.glb`, `taburete_barra.glb`.

---

### 6. Sistema de Animaciones Humanoides (`assets/animations/`)

Más de 45 recursos `.res` compartidos por los 7 avatares mediante `AvatarRigController.cs`:
- **Locomoción:** `loco_idle`, `loco_walk`, `loco_jog`, `loco_run_med`, `loco_run_fast`, `loco_jump`, `loco_climb_1m`, `loco_fall_loop`, `loco_land_soft`, `loco_land_heavy`, `jump_oss`, `humanoid_combat`.
- **Cuerpo a Tierra (Prone/Crawl):** `prone_enter`, `prone_idle`, `prone_crawl`, `prone_crawl_bwd`, `prone_crawl_left`, `prone_crawl_right`, `prone_exit`.
- **Interacción Social / Sentado:** `sit_enter`, `sit_idle`, `sit_talking`, `sit_exit`.
- **Combate Kung Fu & Katana:** `kf_idle`, `kf_jab`, `kf_cross`, `kf_hook`, `kf_boxing`, `kf_kick`, `kf_block`, `kf_roll`, `kf_slide*`, `kf_taunt`, `kf_hit_chest`, `kf_hit_head`, `kf_knockback`, `kf_ninja_jump_*` y set completo de katana (`kf_katana_idle`, `a/b/c`, `heavy`, `dash`, `block`, `draw`, `sheath`).

---

## 🔊 Origen y Arquitectura Completa de Sonidos y Audio

El proyecto utiliza una **arquitectura híbrida de 5 fuentes de audio**, todas documentadas y reproducibles desde los scripts del repositorio (formato `44.1 kHz Estéreo 16-bit PCM` normalizado sin clipping):

### 1. ElevenLabs Sound Generation API — Entorno Urbano, Vehículos, Clima e Impactos AR
Generados y masterizados con los scripts Python del proyecto (con crossfade de potencia constante `0.45s` para loops, recorte de silencios y limitador suave `tanh`):

- **Script [`generar_audios_ciudad_elevenlabs.py`](generar_audios_ciudad_elevenlabs.py) → `assets/audio/`:**
  - *Tráfico y vehículos:* `car_engine_loop.wav`, `car_engine_start.wav`, `car_door_open.wav`, `car_horn.wav`, `car_passby_street.wav`, `car_crash_heavy.wav`, `tire_screech.wav`, `bus_engine_loop.wav`, `city_traffic_ambient.wav`.
  - *Clima y naturaleza de Maracay:* `dawn_birds_maracay.wav`, `rain_light_loop.wav`, `rain_heavy_loop.wav`, `thunder_storm.wav`.
  - *Armas y herramientas:* `batpod_minigun_shot.wav`, `m2_50cal_shot.wav`, `smg_9mm_shot.wav`, `flamethrower_ignite.wav`, `flamethrower_reload.wav`, `grapple_fire.wav`, `grapple_latch.wav`, `grapple_reel_loop.wav`, `grapple_retract.wav`, `saw_grind_sparks.wav`, `npc_body_thud.wav`.
- **Script [`generar_audios_ar_impactos.py`](generar_audios_ar_impactos.py) → `assets/audio/ar_impacts/` (7 archivos):**
  - Impactos y detonaciones dedicados al Modo AR: `ar_impact_chainsaw_rip.wav`, `ar_impact_dshk_he.wav`, `ar_impact_explosion_blast.wav`, `ar_impact_melee_slash.wav`, `ar_impact_pistol_smg.wav`, `ar_impact_rifle_heavy.wav`, `ar_impact_sniper50.wav`.

### 2. ElevenLabs TTS (`eleven_v3` / `eleven_multilingual_v2`) + Filtro DSP de Radio Militar PRC-152
Generados mediante **[`generar_audios_mision1.py`](generar_audios_mision1.py)** en `assets/audio/mision1/` y `assets/audio/voices/`:

- **34 Transmisiones de Radio Táctico (`radio_01_inicio_torre.wav` a `radio_34_ruta_equivocada_2.wav` + `radio_squelch_click.wav` + `briefing_mision1.wav`):** Voces dramáticas en español procesadas con filtro pasa-banda militar `340–3300 Hz`, saturación cálida, cama de estática VHF, squelch de apertura y Roger beep de cierre.
- **42 Líneas de Reacción por Avatar (`avatar_0` a `avatar_6`):** 6 clips por cada uno de los 7 avatares (`adrenalina`, `copiado`, `despertar`, `graze_1`, `graze_2`, `graze_3`) respetando género y personalidad.
- **7 Voces de Reacción Urbana (`assets/audio/voices/`):** `nice_car_avatar_01.wav` a `nice_car_avatar_07.wav`.
- **SFX Cinematográficos de Misión 01 (`assets/audio/mision1/`):** `mision_bala_roce.wav`, `mision_caucho_explosion.wav`, `mision_rebote_blindaje.wav`, `mision_slowmo_in.wav`, `mision_slowmo_out.wav`, `mision_tinnitus_pitido.wav` *(estruendo apagado + pitido 6350 Hz + latido sordo)*, `puma_autocannon_30mm.wav`, `puma_flip_crash.wav`, `m2_50cal_shot.wav`.

### 3. Síntesis Cinematográfica Multicapa en Python (DSP Procedural)
Generados mediante **[`generar_audios_cinematicos.py`](generar_audios_cinematicos.py)** (síntesis pura en Python/NumPy a 44.1 kHz 16-bit, con soporte opcional `--elevenlabs`):

- `explosion_gasolinera.wav` *(7.5s en 4 capas: silbido Doppler de misil → impacto metálico + sub-bass → reacción en cadena de 4 surtidores + cristales + escombros + gritos → incendio sostenido)*.
- `satelite_lanzamiento.wav` *(2.4s)*, `satelite_proyectil_caida.wav` *(1.15s caída hipersónica)* y `satelite_explosion.wav` *(4.2s detonación termobárica orbital)*.
- `panico_multitud.wav`, `panico_multitud_2.wav`, `panico_multitud_3.wav` *(estampida y gritos reactivos tras explosiones)*.

### 4. Efectos Base / Comunidad Freesound (`assets/audio/*.mp3` y `.wav`)
Efectos clásicos y muestras de comunidad utilizadas en vehículos, armas y pasos:
- `desert-eagle-90136.mp3`, `freesound_community-gas-torch-burn-74271.mp3`, `tiroAtiro.wav`, `reload.mp3`, `s_c_r.mp3`, `s_m_r.mp3`, `step.mp3`, `saw_motor_loop.mp3`, `motorcycle.mp3`, `helicopter_drone.mp3`, `tank-shots.mp3`, `tank-moving.mp3`, `tank-crush.mp3`.

### 5. Motor de Audio Procedural en Tiempo Real (C# — `AudioDestruccion.cs`)
Además de los archivos grabados/generados, [`AudioDestruccion.cs`](AudioDestruccion.cs) (~85 KB) sintetiza y mezcla en tiempo real impactos de concreto, rotura de vidrios, colapsos estructurales, golpes Kung Fu, silbidos y reverberación urbana sin saturar la memoria RAM en Android.

---

## 🎨 Texturas PBR y Shaders GLSL Personalizados

### Texturas PBR (`texturas_pbr/` — 22 mapas Albedo + Normal) y Hitos Reales (`texturas_hitos/` — 14 texturas)
- **Poly Haven (CC0 1.0):** `asfalto_albedo/normal.png` (`clean_asphalt`) y `corteza_albedo/normal.png` (`bark_brown_02`).
- **Materiales Urbanos y Tropicales de Maracay:** `acera_albedo/normal.png`, `fachada_friso_albedo/normal.png`, `ladrillo_albedo/normal.png`, `techo_platabanda_albedo/normal.png`, `techo_teja_albedo/normal.png`, `techo_zinc_albedo/normal.png`, `grama_albedo.png`, `suelo_normal.png`, `hojas_tropical_albedo/normal.png`, `palma_hoja_albedo/normal.png`.
- **Hitos Fotorrealistas Propios de La Coromoto (`texturas_hitos/` — 12 texturas rectificadas + 2 mapas PBR normal):** `iglesia_fachada_coromoto.png`, `fetraragua_valla.jpg`, `panaderia_toldo_frente.jpg`, `panaderia_toldo_esquina.jpg`, `panaderia_banner_jamon.jpg`, `piedra_laja_maracay_albedo.jpg` + `_normal.png`, `licoreria_rigo_valla.jpg`, `muro_se_vende_puerta.jpg`, `muro_blanco_ladrillo_albedo.jpg` + `_normal.png`, `cuadra_muro_verde_menta.jpg`, `cuadra_porton_negro.jpg`, `casa_rosada_porton_blanco.jpg`.

### Shaders Personalizados (`shaders/` — 19 archivos `.gdshader`)
- **Terreno y Arquitectura (PC + variante optimizada `_movil`):** `asfalto_maracay.gdshader`, `asfalto_maracay_movil.gdshader`, `fachada_maracay.gdshader`, `fachada_maracay_movil.gdshader`, `suelo_urbano_maracay.gdshader`, `suelo_urbano_maracay_movil.gdshader`, `ladrillo_roto.gdshader`, `follaje_maracay.gdshader`.
- **Clima Extremo:** `nubes_maracay.gdshader`, `inundacion_maracay.gdshader`, `tornado_maracay.gdshader`.
- **Táctica, Óptica y Modo AR:** `ar_camera_sky.gdshader` *(fondo de cámara AR 16:9)*, `mira_ojo_de_pez.gdshader` *(mira óptica PiP)*, `sonar_pulso.gdshader`, `vision_nocturna.gdshader`, `trauma_distorsion.gdshader`, `modo_general_holo.gdshader`.
- **UI Adaptativa:** `mapa_contraste_dinamico.gdshader`, `texto_contraste_dinamico.gdshader`.

---

## 🏗️ Arquitectura del Proyecto (C#, Android AR y VPS)

El proyecto consta de **82 scripts C# (.NET)** en la raíz, un **puente nativo Android Java** y **6 microservicios Python** para el VPS:

- **Núcleo de Mundo, Hitos Reales y Destrucción:** `Mundo.cs`, `AmbientacionMaracay.cs`, `HitosCoromotoManager.cs`, `EdificioDestructible.cs`, `EdificioInterior.cs`, `GestorDestruccion.cs`, `PiezaEstructural.cs`, `VidrioRompible.cs`, `ExplosionGasolineraVfx.cs`, `EstadiosMaracay.cs`, `ParqueSantosMichelena.cs`.
- **Jugador, Combate y Misión:** `Jugador.cs`, `AvatarCatalog.cs`, `AvatarRigController.cs`, `GestorCombate.cs`, `EfectosArmas3D.cs`, `MiraBalisticaAvanzada.cs`, `ControlesTactiles.cs`, `SistemaMisiones.cs`, `MisionPersecucionDirector.cs`, `EfectosCinematicosMision.cs`.
- **Vehículos, IA y Multitudes:** `TanqueT72.cs`, `MiniTanquePuma.cs`, `MotoUrbana.cs`, `VehiculoUrbano.cs`, `AutobusSectorZero.cs`, `GestorVehiculosUrbanos.cs`, `EnemigoIA.cs`, `EnemigoArProcedural.cs`, `CivilesPanico.cs`, `GestorMultitudProximidad.cs`.
- **Modo AR Nativo:** `ModoArManager.cs`, `ArMapaCapturaCola.cs` + puente Java en [`android_overrides/src/main/java/com/godot/game/Sector5ArBridge.java`](android_overrides/src/main/java/com/godot/game/Sector5ArBridge.java) y [`GodotApp.java`](android_overrides/src/main/java/com/godot/game/GodotApp.java).
- **Red, Social y OTA:** `BootUpdater.cs`, `RedMultijugador.cs`, `VozLiveManager.cs`, `ChatSocialManager.cs`, `RadioTranceManager.cs`, `TvStreamingManager.cs`, `TelemetriaLive.cs`.
- **Microservicios VPS (`vps_server/`):**
  - `radio_trance_server.py` — streaming de radio Trance.
  - `chat_social_server.py` — servidor de chat social en vivo.
  - `tv_stream_server.py` — transmisión para Smart TV 55" dentro de los edificios.
  - `cielo_astronomico_server.py` + `sky_catalog_maracay.json` — efemérides, estrellas e ISS sobre Maracay.
  - `actualizar_clima_maracay.py` — sincronización de clima real de Maracay.
  - `ar_map_capture_server.py` — recepción de capturas de mapa desde el Modo AR.

---

## 🎮 Controles Principales (PC)

| Acción | Tecla |
| :--- | :--- |
| Moverse / Conducir | `W` `A` `S` `D` |
| Saltar / Freno de mano | `Espacio` |
| Correr / Turbo | `Q` |
| Cuerpo a tierra (Prone) | `Alt` |
| Cambiar cámara (1ª ⇄ 3ª Persona) | `V` |
| Interactuar (vehículos, puertas, TV, ascensores) | `E` |
| Modo **FIGHT (La Hora del Kung Fu)** | `K` (`H` patada giratoria · `Ctrl` roll/slide · `U` taunt) |
| Cambiar arma / Menú Arsenal (19 armas) | `G` / `[` · `F6` |
| Recargar / Mochila Holográfica | `R` · `Tab` |
| Invocar Tanque T-72 / Moto / Dron FPV | `T` · `Y` · `F` |
| Mapa / Clima Extremo / Sonar / NVG | `M` · `N` · `X` · `I` |
| Binoculares Astronómicos / Paso ISS | `F8` · `F9` |
| Voz Push-to-Talk / Chat / Radio Trance | `Shift` · `Enter` · `F4`/`F5` |

> Consulta la guía completa en **[`CONTROLES_PC.md`](CONTROLES_PC.md)**.

---

## ⚙️ Compilación Local y CI/CD Automático (GitHub Releases)

### Compilación automática 24/7 en VPS y GitHub Actions
- **Auto-Builder 24/7 en VPS (`sector5-ci-watcher.service`):** vigila `origin main` cada 45 segundos; al detectar un `push` (incluso con la PC apagada desde Antigravity Mobile), compila el APK con Godot 4.7.2 Mono + .NET 9 + Gradle, lo firma con la misma clave de PC y actualiza el portal y la consola en vivo en **`http://162.35.32.113/maracay/ci_live.html`**.
- **GitHub Actions ([`.github/workflows/build-android-release.yml`](.github/workflows/build-android-release.yml)):** listo para compilar y publicar en **[GitHub Releases (`latest`)](https://github.com/unej474727zZ/SECTOR/releases/latest)**.

> **Nota sobre firma consistente PC ⇄ GitHub:** Si configuras el secreto `ANDROID_DEBUG_KEYSTORE_BASE64` en *Settings → Secrets and variables → Actions* con tu `debug.keystore` en Base64, los APKs generados por GitHub se instalarán encima de los compilados en tu PC sin pedir desinstalar.

### Compilación local (Windows + Android + OTA + VPS)
```powershell
python compilar_y_publicar.py --bump-bin --deploy --adb --git-push
```
*(Soporta `--android-only`, `--skip-android`, `--server` y `--changelog "..."`).*

---

## 📜 Atribuciones y Licencias (100% Uso Comercial Permitido)

- **Google Open Buildings v3 & 2.5D Temporal Dataset v1** — *CC BY 4.0* (huellas y alturas de edificios).
- **OpenStreetMap & Overture Maps Foundation** — *ODbL 1.0 / CDLA-Permissive-2.0* (red vial, calles, parques y POIs).
- **AWS Open Data Terrarium Tiles (Copernicus GLO-30 / SRTM)** — *Dominio Público / CC BY 4.0* (elevación DEM).
- **Kenney Assets** — *CC0 1.0 Dominio Público* (modelos 3D de interiores, puertas y mobiliario).
- **Poly Haven** — *CC0 1.0 Dominio Público* (texturas PBR `clean_asphalt` y `bark_brown_02`).

Ver detalle legal completo en **[`ATRIBUCIONES_LICENCIAS.md`](ATRIBUCIONES_LICENCIAS.md)**.

---
trigger: always_on
description: Regla exclusiva de D:\sector\sector-5 para aplicar automáticamente la mira óptica Ojo de Pez (PiP) a cualquier arma nueva que incluya su propia mira.
---

# Regla del Proyecto — Mira Óptica "Ojo de Pez" PiP Automática (SOLO `D:\sector\sector-5`)

Cada vez que se incorpore o habilite una **nueva arma que traiga incluida su propia mira óptica / visor telescópico** (por ejemplo rifles de francotirador, DMR, fusiles con mira ACOG/óptica integrada, etc.) en `D:\sector\sector-5`:

1. **Activación OBLIGATORIA sin preguntar:** Registrar inmediatamente esa arma en `Jugador.ObtenerConfigMiraOptica(ArmaTipo)` (`D:\sector\sector-5\Jugador.cs`) con sus parámetros de `MiraOjoDePezUi.ConfigMiraOptica` (`FovMin`, `FovActivacion`, `FuerzaOjoDePez`, `AberracionCromatica`, `RadioRelativoAlto`, `NombreOptica`).
2. **Comportamiento real obligatorio:**
   - Se dispara **automáticamente** al hacer zoom con los controles estándar existentes (rueda del mouse o `+` / `-` en PC; botón `ZOOM` o pellizco de 2 dedos en móvil) sin añadir teclas nuevas ni duplicar atajos.
   - Al activarse, la **cámara principal permanece en visión normal 1x (`75°`)** para que todo el fondo alrededor quede intacto, mientras el cristal circular de `MiraOjoDePezUi` (`shaders/mira_ojo_de_pez.gdshader`) proyecta el zoom con distorsión óptica convexa **Ojo de Pez**, aberración cromática radial, relieve ocular y retícula Mil-Dot.
3. **Solo armas con mira incluida:** NO aplicar este efecto a armas sin mira óptica incluida (pistolas, cuchillos, palancas, lanzallamas, motosierra, escopetas/fusiles sin óptica, etc.) ni interferir con la Mira Balística 3D de artillería pesada (T-72, RPG-7, Javelin ATGM).

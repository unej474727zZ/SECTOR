---
trigger: always_on
description: Regla exclusiva de D:\sector\sector-5 para mantener PantallaTransicionTecnologias.cs actualizada y bien distribuida cada vez que se agrega una nueva tecnología.
---

# Regla del Proyecto — Pantalla de Transición de Tecnologías (SOLO `D:\sector\sector-5`)

Cada vez que se agregue una **nueva tecnología, librería, runtime, motor, pipeline de animación/audio/streaming o integración técnica** en este proyecto (`D:\sector\sector-5`):

1. **Actualización INMEDIATA OBLIGATORIA:** Añadirla de inmediato al arreglo `Tecnologias` en `D:\sector\sector-5\PantallaTransicionTecnologias.cs` con su propio emblema vectorial en `DibujarEmblema(...)`.
2. **Distribución perfecta (cero huecos ni tarjetas desalineadas):** Calcular y ajustar `cols` y `rows` (o agrupar/balancear la cuadrícula) para que todas las tarjetas queden **uniformemente distribuidas de borde a borde** sin filas incompletas ni espacios vacíos, legibles tanto en PC como en Android.
3. **Alcance exclusivo:** Esta regla aplica **únicamente** al proyecto `D:\sector\sector-5` (Maracay Destructible).

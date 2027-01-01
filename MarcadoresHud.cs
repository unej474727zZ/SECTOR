using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Proyecta marcadores 2D limpios y translúcidos sobre el HUD (sin marcos, con evasión de solapamiento):
/// - Solo aparecen cuando el jugador está cerca y mirando de frente a lo que describen (ej. parado frente a El Siglo).
/// - Tecla [L] para ocultar/mostrar etiquetas (sin conflicto con [M] Mapa).
/// </summary>
public partial class MarcadoresHud : Control
{
	public bool MostrarMarcadores { get; set; } = true;

	private Camera3D _camara;
	private Mundo _mundo;
	private SenalizacionMaracay _senales;
	private double _acum = 0.0;
	private double _tiempoTotal = 0.0;
	private bool _esMovil = false;
	private bool _esGpuIntegrada = false;
	private readonly Dictionary<ulong, (double ExpiraSec, Vector3 CamPosRef, bool Visible)> _losCache = new();

	public void Inicializar(Camera3D camara, Mundo mundo, SenalizacionMaracay senales)
	{
		_camara = camara;
		_mundo = mundo;
		_senales = senales;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		Name = "MarcadoresHud";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		TelemetriaLive.Info("MARCADORES_HUD", $"Inicializado OK | Viewport={GetViewportRect().Size.X:F0}x{GetViewportRect().Size.Y:F0} | Landmarks={mundo.ObtenerLandmarks()?.Count ?? 0}");
	}

	public void EstablecerVisibilidad(bool visible)
	{
		MostrarMarcadores = visible;
		_senales?.EstablecerEtiquetasVisibles(visible);
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Visible || (_mundo?.ModoAr != null && _mundo.ModoAr.ArActivo)) return;
		_tiempoTotal += delta;
		_acum += delta;
		double intervalo = _esMovil ? 0.30 : (_esGpuIntegrada ? 0.22 : 0.10);
		if (_acum >= intervalo)
		{
			_acum = 0.0;
			QueueRedraw();
		}
	}

	private bool EstaFrenteYVisible(
		ulong cacheKey,
		Vector3 camPos,
		Vector3 camFwd,
		Vector3 puntoObjetivo,
		float maxDist,
		float minDot,
		float toleranciaEdificioPropio,
		PhysicsDirectSpaceState3D space)
	{
		Vector3 diff = puntoObjetivo - camPos;
		float dist = diff.Length();
		if (dist > maxDist || dist < 0.8f) return false;

		Vector3 dir = diff / dist;
		if (camFwd.Dot(dir) < minDot) return false;

		if (_esGpuIntegrada && dist > 45.0f) return true;

		if (space != null && dist > 6.5f)
		{
			if (cacheKey != 0 && _losCache.TryGetValue(cacheKey, out var cached))
			{
				if (_tiempoTotal <= cached.ExpiraSec && cached.CamPosRef.DistanceSquaredTo(camPos) < 6.25f)
				{
					return cached.Visible;
				}
			}

			bool visible = true;
			var q = PhysicsRayQueryParameters3D.Create(camPos + dir * 0.7f, puntoObjetivo);
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				Vector3 hitPos = hit["position"].AsVector3();
				// Aceptar si el rayo golpea la fachada del propio edificio descrito, rechazar si otro edificio bloquea la vista
				if (hitPos.DistanceTo(puntoObjetivo) > toleranciaEdificioPropio)
				{
					visible = false;
				}
			}
			if (cacheKey != 0)
			{
				if (_losCache.Count > 256) _losCache.Clear();
				_losCache[cacheKey] = (_tiempoTotal + 0.35, camPos, visible);
			}
			return visible;
		}

		return true;
	}

	public override void _Draw()
	{
		Camera3D camActiva = GetViewport()?.GetCamera3D() ?? _camara;
		if (camActiva == null || _mundo == null) return;
		// En Modo General Satélite o Modo AR, sus propios HUDs gestionan los marcadores
		if (_mundo.ModoGeneral != null && _mundo.ModoGeneral.EstaActivo) return;
		if (_mundo.ModoAr != null && _mundo.ModoAr.ArActivo) return;
		Font font = ThemeDB.FallbackFont;
		if (font == null) return;

		Vector2 tamPant = GetViewportRect().Size;
		if (tamPant.X < 10.0f || tamPant.Y < 10.0f) return;

		float escala = _esMovil
			? Mathf.Clamp(tamPant.Y / 720.0f, 1.0f, 1.65f)
			: GestorGraficosMaracay.FactorEscalaUiPc;
		float sPad = Mathf.Clamp(escala, 0.45f, 1.0f);
		int fsLugar = Mathf.Max(10, Mathf.RoundToInt(18.0f * escala));
		int fsCalle = Mathf.Max(9, Mathf.RoundToInt(15.0f * escala));

		Vector3 camPos = camActiva.GlobalPosition;
		Vector3 camFwd = -camActiva.GlobalTransform.Basis.Z;
		PhysicsDirectSpaceState3D space = camActiva.GetWorld3D()?.DirectSpaceState;
		var ocupados = new List<Rect2>();

		// 0. ECOS DE PULSO DE SONAR ("RAYOS X" A TRAVÉS DE MUROS) — siempre visibles mientras dure el escaneo
		if (_mundo.Combate != null)
		{
			int fsSonar = Mathf.RoundToInt(14.0f * escala);
			float pulse = 0.72f + 0.28f * Mathf.Sin((float)Time.GetTicksMsec() * 0.014f);
			foreach (var en in _mundo.Combate.ObtenerEnemigosVivos())
			{
				if (en == null || !IsInstanceValid(en) || en.Muerto || !en.MarcadoPorSonar) continue;
				Vector3 posE = en.GlobalPosition + Vector3.Up * 2.15f;
				if (camActiva.IsPositionBehind(posE)) continue;
				Vector2 sp = camActiva.UnprojectPosition(posE);
				float mX = 20.0f * sPad;
				float mY = 45.0f * sPad;
				if (sp.X < mX || sp.X > tamPant.X - mX || sp.Y < mY || sp.Y > tamPant.Y - mY) continue;

				float distE = camPos.DistanceTo(en.GlobalPosition);
				float sueloE = _mundo.ObtenerAlturaSuelo(en.GlobalPosition.X, en.GlobalPosition.Z);
				string nivel = en.ObtenerEtiquetaNivelAltura(sueloE);
				float fade = Mathf.Clamp(en.TiempoEcoSonar / 1.8f, 0.25f, 1.0f);

				Color colEco = en.EsSniper
					? new Color(1.0f, 0.34f, 0.88f, 0.96f * fade)
					: (en.EsPesado ? new Color(1.0f, 0.56f, 0.16f, 0.94f * fade) : new Color(0.28f, 0.92f, 1.0f, 0.94f * fade));

				// Rombo de eco sonar sobre la silueta
				float r = (en.EsSniper ? 9.5f : 7.5f) * escala * (0.92f + 0.12f * pulse);
				Vector2[] rombo =
				{
					sp + new Vector2(0, -r),
					sp + new Vector2(r, 0),
					sp + new Vector2(0, r),
					sp + new Vector2(-r, 0),
					sp + new Vector2(0, -r)
				};
				DrawPolyline(rombo, colEco, Mathf.Max(1.1f, 2.0f * sPad));
				string rol = en.EsSniper ? "SNIPER" : (en.EsPesado ? "PESADO" : "HOSTIL");
				DibujarEtiquetaLimpia(font, sp + new Vector2(0, -r - 12.0f * sPad), $"◈ {rol} · {nivel} · {distE:F0}m", fsSonar, colEco, new Color(0.02f, 0.08f, 0.14f, 0.42f * fade), ocupados, sPad);
			}
		}

		// 0B. Tanque hostil T-90M revelado por Pulso de Sonar a través de muros
		if (_mundo.Tactico != null && _mundo.Tactico.TiempoEcoTanqueHostil > 0.0f)
		{
			var tanquesSonar = _mundo.ObtenerTanques();
			if (tanquesSonar != null)
			{
				foreach (var t in tanquesSonar)
				{
					if (t == null || !IsInstanceValid(t) || !t.EsHostil || t.Destruido) continue;
					Vector3 posT = t.GlobalPosition + Vector3.Up * 3.4f;
					if (camActiva.IsPositionBehind(posT)) continue;
					Vector2 sp = camActiva.UnprojectPosition(posT);
					float mXT = 25.0f * sPad, mYT = 50.0f * sPad;
					if (sp.X < mXT || sp.X > tamPant.X - mXT || sp.Y < mYT || sp.Y > tamPant.Y - mYT) continue;
					float distT = camPos.DistanceTo(t.GlobalPosition);
					Color colT = new Color(1.0f, 0.24f, 0.20f, 0.96f);
					DibujarEtiquetaLimpia(font, sp, $"◈ T-90M BLINDADO (SONAR) · {distT:F0}m", Mathf.Max(9, Mathf.RoundToInt(15.0f * escala)), colT, new Color(0.14f, 0.02f, 0.02f, 0.46f), ocupados, sPad);
				}
			}
		}

		// 0C. POIs tácticos interactivos de barrio cercanos (Médico / Suministros / Antena Súper Radar)
		if (_mundo.Tactico != null && MostrarMarcadores)
		{
			int fsPoi = Mathf.RoundToInt(14.5f * escala);
			foreach (var poi in _mundo.Tactico.ObtenerPois())
			{
				if (poi.Cooldown > 0.05f) continue;
				float distP = camPos.DistanceTo(poi.Posicion);
				if (distP < 2.0f || distP > 82.0f) continue;
				Vector3 posP = poi.Posicion + Vector3.Up * (poi.Tipo == SistemaTacticoMaracay.TipoPoi.AntenaSuperRadar ? 6.2f : 3.2f);
				if (camActiva.IsPositionBehind(posP)) continue;
				Vector2 sp = camActiva.UnprojectPosition(posP);
				float mXP = 25.0f * sPad, mYP = 55.0f * sPad;
				if (sp.X < mXP || sp.X > tamPant.X - mXP || sp.Y < mYP || sp.Y > tamPant.Y - mYP) continue;

				Color colP = poi.Tipo switch
				{
					SistemaTacticoMaracay.TipoPoi.Medico => new Color(0.24f, 1.0f, 0.54f, 0.95f),
					SistemaTacticoMaracay.TipoPoi.TallerMecanico => new Color(0.24f, 0.86f, 1.0f, 0.96f),
					SistemaTacticoMaracay.TipoPoi.AntenaSuperRadar => new Color(0.76f, 0.52f, 1.0f, 0.96f),
					_ => new Color(1.0f, 0.86f, 0.28f, 0.94f)
				};
				string pref = poi.Tipo switch
				{
					SistemaTacticoMaracay.TipoPoi.Medico => "✚ ",
					SistemaTacticoMaracay.TipoPoi.TallerMecanico => "🔧 ",
					SistemaTacticoMaracay.TipoPoi.AntenaSuperRadar => "◎ ",
					_ => "✦ "
				};
				string extra = poi.ProgresoCaptura > 0.02f ? $" [{poi.ProgresoCaptura * 100.0f:F0}%]" : "";
				DibujarEtiquetaLimpia(font, sp, $"{pref}{poi.NombreCorto}{extra} ({distP:F0} m)", Mathf.Max(9, fsPoi), colP, new Color(0.03f, 0.06f, 0.12f, 0.34f), ocupados, sPad);
			}
		}

		if (!MostrarMarcadores) return;

		// 1. Lugares clave de La Coromoto: SOLO aparecen cuando estás cerca y mirando de frente al lugar
		var landmarks = _mundo.ObtenerLandmarks();
		if (landmarks != null)
		{
			var lmsOrdenados = new List<(float dist, Mundo.LandmarkInfo lm)>();
			foreach (var lm in landmarks)
			{
				float dist = camPos.DistanceTo(lm.Posicion);
				string nomLow = (lm.Nombre ?? "").ToLowerInvariant();
				bool esComplejoGrande = lm.Tipo == "primary" ||
										nomLow.Contains("siglo") ||
										nomLow.Contains("ali fung") ||
										nomLow.Contains("residencias") ||
										nomLow.Contains("policl") ||
										nomLow.Contains("técnica") ||
										nomLow.Contains("fetraragua") ||
										nomLow.Contains("bomba") ||
										nomLow.Contains("iglesia");
				float radioMax = esComplejoGrande ? 54.0f : 28.0f;
				if (dist > radioMax) continue;
				lmsOrdenados.Add((dist, lm));
			}
			lmsOrdenados.Sort((a, b) => a.dist.CompareTo(b.dist));

			foreach (var item in lmsOrdenados)
			{
				var lm = item.lm;
				string nomLow = (lm.Nombre ?? "").ToLowerInvariant();
				bool esComplejoGrande = lm.Tipo == "primary" ||
										nomLow.Contains("siglo") ||
										nomLow.Contains("ali fung") ||
										nomLow.Contains("residencias") ||
										nomLow.Contains("policl") ||
										nomLow.Contains("técnica") ||
										nomLow.Contains("fetraragua") ||
										nomLow.Contains("bomba") ||
										nomLow.Contains("iglesia");
				float radioMax = esComplejoGrande ? 54.0f : 28.0f;
				float tolPropio = esComplejoGrande ? 32.0f : 14.0f;

				Vector3 puntoRef = lm.Posicion + Vector3.Up * 3.0f;
				ulong lmKey = 0x100000000UL | (uint)lm.Posicion.GetHashCode();
				if (!EstaFrenteYVisible(lmKey, camPos, camFwd, puntoRef, radioMax, minDot: 0.76f, tolPropio, space)) continue;

				Vector3 posMundo = new Vector3(lm.Posicion.X, lm.Posicion.Y + (esComplejoGrande ? 8.0f : 5.5f), lm.Posicion.Z);
				if (camActiva.IsPositionBehind(posMundo)) continue;

				Vector2 sp = camActiva.UnprojectPosition(posMundo);
				float mXL = 25.0f * sPad, mYLTop = 60.0f * sPad, mYLBot = 65.0f * sPad;
				if (sp.X < mXL || sp.X > tamPant.X - mXL || sp.Y < mYLTop || sp.Y > tamPant.Y - mYLBot) continue;

				string prefijo = lm.Tipo == "home" ? "★ " : (lm.Tipo == "primary" ? "◆ " : "● ");
				Color col = lm.Tipo == "home"
					? new Color(0.36f, 1.0f, 0.65f, 0.94f)
					: (lm.Tipo == "primary" ? new Color(0.52f, 0.94f, 1.0f, 0.92f) : new Color(1.0f, 0.90f, 0.45f, 0.92f));

				string texto = $"{prefijo}{lm.Nombre} ({item.dist:F0} m)";
				DibujarEtiquetaLimpia(font, sp, texto, fsLugar, col, new Color(0.03f, 0.05f, 0.09f, 0.24f), ocupados, sPad);
			}
		}

		// 1B. Tanques T-72 estacionados y Blindado Hostil MBT (solo de frente y cerca)
		var tanques = _mundo.ObtenerTanques();
		if (tanques != null)
		{
			foreach (var t in tanques)
			{
				if (t == null || !IsInstanceValid(t) || t.Ocupado) continue;
				Vector3 posT = t.GlobalPosition + new Vector3(0, 3.2f, 0);
				if (camActiva.IsPositionBehind(posT)) continue;
				float distT = camPos.DistanceTo(t.GlobalPosition);
				float maxDistT = t.EsHostil ? 52.0f : 24.0f;
				if (distT < 2.5f || distT > maxDistT) continue;
				if (!EstaFrenteYVisible(t.GetInstanceId(), camPos, camFwd, t.GlobalPosition + Vector3.Up * 1.4f, maxDistT, minDot: 0.78f, toleranciaEdificioPropio: 7.5f, space)) continue;

				Vector2 sp = camActiva.UnprojectPosition(posT);
				float mXTq = 25.0f * sPad, mYTqTop = 60.0f * sPad, mYTqBot = 65.0f * sPad;
				if (sp.X < mXTq || sp.X > tamPant.X - mXTq || sp.Y < mYTqTop || sp.Y > tamPant.Y - mYTqBot) continue;

				string txtT = t.EsHostil
					? $"▼ T-80BVM HOSTIL [{t.ObtenerResumenEstado()}] ({distT:F0} m)"
					: (distT <= 9.0f && !t.Destruido ? $"★ T-80BVM [E] SUBIR ({distT:F0} m)" : $"◆ TANQUE T-80BVM [{t.ObtenerResumenEstado()}] ({distT:F0} m)");
				Color colT = t.EsHostil
					? new Color(1.0f, 0.28f, 0.22f, 0.98f)
					: new Color(1.0f, 0.86f, 0.26f, 0.96f);
				DibujarEtiquetaLimpia(font, sp, txtT, fsLugar, colT, new Color(0.08f, 0.03f, 0.02f, 0.34f), ocupados, sPad);
			}
		}

		// 1C. Motocicletas estacionadas (solo de frente y cerca)
		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			foreach (var m in motos)
			{
				if (m == null || !IsInstanceValid(m) || m.Ocupada || m.Destruida) continue;
				Vector3 posM = m.GlobalPosition + new Vector3(0, 2.2f, 0);
				if (camActiva.IsPositionBehind(posM)) continue;
				float distM = camPos.DistanceTo(m.GlobalPosition);
				if (distM < 1.8f || distM > 22.0f) continue;
				if (!EstaFrenteYVisible(m.GetInstanceId(), camPos, camFwd, m.GlobalPosition + Vector3.Up * 0.9f, 22.0f, minDot: 0.78f, toleranciaEdificioPropio: 5.5f, space)) continue;

				Vector2 sp = camActiva.UnprojectPosition(posM);
				float mXMt = 25.0f * sPad, mYMtTop = 60.0f * sPad, mYMtBot = 65.0f * sPad;
				if (sp.X < mXMt || sp.X > tamPant.X - mXMt || sp.Y < mYMtTop || sp.Y > tamPant.Y - mYMtBot) continue;

				int hpPct = Mathf.RoundToInt(m.SaludPorcentaje * 100.0f);
				string hpStr = hpPct < 100 ? $" [{hpPct}% HP]" : "";
				string tempStr = m.DemasiadoCalienteParaSubir
					? $" 🔥 {m.TemperaturaChasis:F0}°C (ESPERA {m.SegundosParaEnfriar:F0}s)"
					: (m.EstaSobrecalentada ? $" 🔥 {m.TemperaturaChasis:F0}°C" : "");
				string txtM = m.DemasiadoCalienteParaSubir
					? $"⚠ MOTO ARDIENDO{tempStr} ({distM:F0} m)"
					: (distM <= 7.5f ? $"★ MOTO{hpStr}{tempStr} [E] SUBIR ({distM:F0} m)" : $"◆ MOTO URBANA{hpStr}{tempStr} ({distM:F0} m)");
				Color colMoto = m.DemasiadoCalienteParaSubir
					? new Color(1.0f, 0.36f, 0.14f, 0.98f)
					: (m.EstaSobrecalentada ? new Color(1.0f, 0.72f, 0.24f, 0.96f) : new Color(0.32f, 0.94f, 1.0f, 0.96f));
				DibujarEtiquetaLimpia(font, sp, txtM, fsLugar, colMoto, new Color(0.02f, 0.08f, 0.12f, 0.34f), ocupados, sPad);
			}
		}

		// 2. Calles justo frente al jugador (dentro de 26m, mirando hacia ellas y sin pared bloqueando)
		if (_senales != null)
		{
			var rotulos = _senales.ObtenerPuntosRotulos();
			var candidatos = new List<(float distSq, SenalizacionMaracay.RotuloCallePunto rotulo, Vector2 sp)>();

			foreach (var r in rotulos)
			{
				float distSq = camPos.DistanceSquaredTo(r.Posicion);
				if (distSq < 3.5f * 3.5f || distSq > 26.0f * 26.0f) continue;

				Vector3 posCalle = r.Posicion + new Vector3(0, 0.85f, 0);
				if (camActiva.IsPositionBehind(posCalle)) continue;
				ulong rKey = 0x200000000UL | (uint)r.Posicion.GetHashCode();
				if (!EstaFrenteYVisible(rKey, camPos, camFwd, posCalle, 26.0f, minDot: 0.76f, toleranciaEdificioPropio: 5.0f, space)) continue;

				Vector2 sp = camActiva.UnprojectPosition(posCalle);
				float mXCal = 40.0f * sPad, mYCalTop = 80.0f * sPad, mYCalBot = 75.0f * sPad;
				if (sp.X < mXCal || sp.X > tamPant.X - mXCal || sp.Y < mYCalTop || sp.Y > tamPant.Y - mYCalBot) continue;

				candidatos.Add((distSq, r, sp));
			}

			candidatos.Sort((a, b) => a.distSq.CompareTo(b.distSq));

			int dibujados = 0;
			var nombresDibujados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var c in candidatos)
			{
				if (dibujados >= 2) break;
				if (!nombresDibujados.Add(c.rotulo.Nombre)) continue;

				Color col = c.rotulo.EsAvenida
					? new Color(1.0f, 0.94f, 0.44f, 0.92f)
					: new Color(0.97f, 0.99f, 1.0f, 0.90f);
				DibujarEtiquetaLimpia(font, c.sp, c.rotulo.Nombre.ToUpperInvariant(), fsCalle, col, new Color(0.04f, 0.07f, 0.14f, 0.22f), ocupados, sPad);
				dibujados++;
			}
		}
	}

	private void DibujarEtiquetaLimpia(
		Font font,
		Vector2 centro,
		string texto,
		int fontSize,
		Color colorTexto,
		Color colorFondo,
		List<Rect2> ocupados,
		float sPad = 1.0f)
	{
		Vector2 tamTxt = font.GetStringSize(texto, HorizontalAlignment.Left, -1, fontSize);
		float padX = 10.0f * sPad;
		float padY = 5.0f * sPad;
		float w = tamTxt.X + padX * 2.0f;
		float h = tamTxt.Y + padY * 2.0f;

		Rect2 rect = new Rect2(centro.X - w * 0.5f, centro.Y - h * 0.5f, w, h);

		// Evitar que los letreros se monten unos encima de otros
		for (int intento = 0; intento < 6; intento++)
		{
			bool choca = false;
			foreach (var r in ocupados)
			{
				if (rect.Intersects(r))
				{
					rect.Position = new Vector2(rect.Position.X, r.Position.Y - h - 4.0f * sPad);
					choca = true;
					break;
				}
			}
			if (!choca) break;
		}
		ocupados.Add(rect);

		// Fondo muy sutil y transparente, SIN MARCO
		DrawRect(rect, colorFondo, true);

		// Sombra nítida para máxima legibilidad sobre cielo o edificios
		Vector2 posTxt = new Vector2(rect.Position.X + padX, rect.Position.Y + padY + tamTxt.Y * 0.78f);
		float sh = Mathf.Max(0.9f, 1.5f * sPad);
		DrawString(font, posTxt + new Vector2(sh, sh), texto, HorizontalAlignment.Left, -1, fontSize, new Color(0.0f, 0.0f, 0.0f, 0.68f));
		DrawString(font, posTxt, texto, HorizontalAlignment.Left, -1, fontSize, colorTexto);
	}
}

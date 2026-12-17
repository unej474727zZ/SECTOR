using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Panel Táctico Visor VR para Motocicleta Urbana importado/adaptado desde D:\accionCity
/// (WeaponManager.js createMissileWarningUI + amenaza direccional 360° + radar de enemigos y velocidad).
/// - Visible ÚNICAMENTE mientras el piloto está montado en la moto (y oculto en Inspector 360°, Chat o Muerte).
/// - Muestra: arcos curvos laterales del visor, velocidad KM/H + barra de potencia/turbo, HP% de moto,
///   flota de motos, radar central 360° con brújula rotatoria, blips de enemigos/jugadores cercanos,
///   y alertas direccionales + tono acústico cuando te disparan o viene un proyectil/misil.
/// </summary>
public partial class PanelMotoTactico : Control
{
	private static readonly Color ColAmber = new Color(1.00f, 0.67f, 0.00f, 0.90f);
	private static readonly Color ColAmberSoft = new Color(1.00f, 0.67f, 0.00f, 0.36f);
	private static readonly Color ColAmberDim = new Color(1.00f, 0.67f, 0.00f, 0.20f);
	private static readonly Color ColDanger = new Color(1.00f, 0.23f, 0.19f, 0.96f);
	private static readonly Color ColDangerSoft = new Color(1.00f, 0.23f, 0.19f, 0.28f);
	private static readonly Color ColCyan = new Color(0.18f, 0.94f, 1.00f, 0.94f);
	private static readonly Color ColGreen = new Color(0.24f, 0.96f, 0.56f, 0.94f);
	private static readonly Color ColYellow = new Color(1.00f, 0.94f, 0.22f, 0.96f);
	private static readonly Color ColOutline = new Color(0.02f, 0.02f, 0.04f, 0.92f);

	private const float RadarMaxRangeM = 150.0f;
	private const float ProjectileMaxRangeM = 220.0f;
	private const float GunfireDecaySec = 2.25f;

	private sealed class AmenazaInfo
	{
		public Vector3 OrigenMundo;
		public string Etiqueta;
		public float TiempoRestante;
		public float DuracionMax;
		public float Intensidad;
	}

	private Jugador _jugador;
	private Mundo _mundo;
	private GestorCombate _combate;
	private GestorDestruccion _gestor;
	private bool _esMovil = false;

	private readonly List<AmenazaInfo> _amenazas = new(10);
	private readonly List<GestorDestruccion.ProyectilAmenaza> _proyBuf = new(24);
	private readonly List<(Vector2 pos, float dist, string etiqueta, Color col)> _cercanosTexto = new(8);

	private AudioStreamPlayer _beepPlayer;
	private float _beepCooldown = 0.0f;
	private float _redrawAccum = 0.0f;
	private float _tiempoAnim = 0.0f;

	public void Inicializar(Jugador jugador, Mundo mundo, GestorCombate combate, GestorDestruccion gestor)
	{
		_jugador = jugador;
		_mundo = mundo;
		_combate = combate;
		_gestor = gestor;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();

		Name = "PanelMotoTactico";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		Visible = false;

		if (_beepPlayer == null)
		{
			_beepPlayer = new AudioStreamPlayer
			{
				Name = "MotoRadarBeep",
				Stream = CrearBeepWav(),
				VolumeDb = -10.0f
			};
			AddChild(_beepPlayer);
		}
	}

	public void RegistrarDisparoEntrante(Vector3 origenMundo, string etiqueta, float intensidad = 1.0f)
	{
		if (_jugador == null || !_jugador.EnMoto || _jugador.EstaMuerto) return;
		if (!origenMundo.IsFinite()) return;

		string etqLimpia = string.IsNullOrWhiteSpace(etiqueta) ? "DISPARO" : etiqueta.Trim();
		if (etqLimpia.Length > 18) etqLimpia = etqLimpia.Substring(0, 18);

		for (int i = 0; i < _amenazas.Count; i++)
		{
			var a = _amenazas[i];
			if (a.OrigenMundo.DistanceSquaredTo(origenMundo) < 16.0f)
			{
				a.OrigenMundo = origenMundo;
				a.Etiqueta = etqLimpia;
				a.TiempoRestante = GunfireDecaySec;
				a.DuracionMax = GunfireDecaySec;
				a.Intensidad = Mathf.Max(a.Intensidad, intensidad);
				return;
			}
		}

		if (_amenazas.Count >= 10)
		{
			_amenazas.RemoveAt(0);
		}
		_amenazas.Add(new AmenazaInfo
		{
			OrigenMundo = origenMundo,
			Etiqueta = etqLimpia,
			TiempoRestante = GunfireDecaySec,
			DuracionMax = GunfireDecaySec,
			Intensidad = intensidad
		});
	}

	private static AudioStreamWav CrearBeepWav()
	{
		const int sampleRate = 22050;
		const float durSec = 0.075f;
		int samples = (int)(sampleRate * durSec);
		byte[] data = new byte[samples * 2];

		for (int i = 0; i < samples; i++)
		{
			float t = i / (float)sampleRate;
			float env = Mathf.Exp(-t * 36.0f);
			// Tono dual 1200 Hz (alarma táctica accionCity) con armónico suave
			float wave = Mathf.Sign(Mathf.Sin(Mathf.Tau * 1200.0f * t)) * 0.45f
					   + Mathf.Sin(Mathf.Tau * 1200.0f * t) * 0.55f;
			short pcm = (short)Mathf.Clamp(wave * env * 14000.0f, -32767.0f, 32767.0f);
			data[i * 2] = (byte)(pcm & 0xFF);
			data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
		}

		return new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = sampleRate,
			Stereo = false,
			Data = data
		};
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_tiempoAnim += dt;

		for (int i = _amenazas.Count - 1; i >= 0; i--)
		{
			_amenazas[i].TiempoRestante -= dt;
			if (_amenazas[i].TiempoRestante <= 0.0f)
			{
				_amenazas.RemoveAt(i);
			}
		}
		if (_beepCooldown > 0.0f)
		{
			_beepCooldown = Mathf.Max(0.0f, _beepCooldown - dt);
		}

		bool debeMostrar = _jugador != null &&
						   GodotObject.IsInstanceValid(_jugador) &&
						   _jugador.EnMoto &&
						   _jugador.MotoActual != null &&
						   GodotObject.IsInstanceValid(_jugador.MotoActual) &&
						   !_jugador.EstaMuerto &&
						   !_jugador.EnInspectorSandbox &&
						   !_jugador.EnModoGeneral &&
						   !_jugador.ChatAbierto &&
						   _jugador.ModoHudActual < 2;

		if (!debeMostrar)
		{
			if (Visible)
			{
				Visible = false;
				_amenazas.Clear();
			}
			return;
		}

		if (!Visible)
		{
			Visible = true;
			QueueRedraw();
		}

		EvaluarAlarmaSonora();

		_redrawAccum += dt;
		float interval = _esMovil ? 0.033f : 0.016f;
		if (_redrawAccum >= interval)
		{
			_redrawAccum = 0.0f;
			QueueRedraw();
		}
	}

	private void RecolectarAmenazasProyectiles(out GestorDestruccion.ProyectilAmenaza? proyInminente, out float ttaMin)
	{
		proyInminente = null;
		ttaMin = 999.0f;
		_proyBuf.Clear();

		_gestor?.RecolectarProyectilesAmenaza(_proyBuf);
		var tanques = _mundo?.ObtenerTanques();
		if (tanques != null)
		{
			foreach (var t in tanques)
			{
				if (t != null && GodotObject.IsInstanceValid(t) && !t.Destruido)
				{
					t.RecolectarProyectilesAmenaza(_proyBuf);
				}
			}
		}

		if (_proyBuf.Count == 0 || _jugador == null) return;
		Vector3 riderPos = _jugador.MotoActual != null && GodotObject.IsInstanceValid(_jugador.MotoActual)
			? _jugador.MotoActual.GlobalPosition + Vector3.Up * 0.9f
			: _jugador.GlobalPosition + Vector3.Up * 1.1f;

		foreach (var p in _proyBuf)
		{
			float spd = p.Velocidad.Length();
			if (spd < 1.0f) continue;
			Vector3 toRider = riderPos - p.Posicion;
			float dist = toRider.Length();
			if (dist > ProjectileMaxRangeM || dist < 0.4f) continue;

			float dot = (p.Velocidad / spd).Dot(toRider / dist);
			if (dot > 0.80f)
			{
				float tta = dist / spd;
				if (tta < 4.5f && tta < ttaMin)
				{
					ttaMin = tta;
					proyInminente = p;
				}
			}
		}
	}

	private void EvaluarAlarmaSonora()
	{
		if (_beepPlayer == null || _beepCooldown > 0.0f) return;

		RecolectarAmenazasProyectiles(out var proy, out float ttaMin);
		if (proy.HasValue)
		{
			_beepCooldown = Mathf.Clamp(ttaMin * 0.22f, 0.12f, 0.55f);
			if (!_beepPlayer.Playing) _beepPlayer.Play();
			return;
		}

		if (_amenazas.Count > 0)
		{
			_beepCooldown = 0.52f;
			if (!_beepPlayer.Playing) _beepPlayer.Play();
		}
	}

	private static float CalcularAnguloRelativoCamara(Vector3 origen, Vector3 destino, Basis camBasis)
	{
		Vector3 toThreat = destino - origen;
		toThreat.Y = 0.0f;
		if (toThreat.LengthSquared() < 0.0001f) return 0.0f;
		toThreat = toThreat.Normalized();

		Vector3 camFwd = -camBasis.Z;
		camFwd.Y = 0.0f;
		if (camFwd.LengthSquared() < 0.0001f) camFwd = Vector3.Forward;
		else camFwd = camFwd.Normalized();

		Vector3 camRight = camBasis.X;
		camRight.Y = 0.0f;
		if (camRight.LengthSquared() < 0.0001f) camRight = Vector3.Right;
		else camRight = camRight.Normalized();

		float dotR = toThreat.Dot(camRight);
		float dotF = toThreat.Dot(camFwd);
		return Mathf.Atan2(dotR, dotF); // 0 = frente, +PI/2 = derecha, PI = detrás
	}

	public override void _Draw()
	{
		if (!Visible || _jugador == null || _jugador.MotoActual == null) return;
		var moto = _jugador.MotoActual;
		if (!GodotObject.IsInstanceValid(moto)) return;

		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 120.0f || vp.Y < 120.0f) return;

		float escPc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		float physY = _esMovil ? vp.Y : (vp.Y / Mathf.Max(0.42f, escPc));
		float sc = Mathf.Clamp(physY / 720.0f, 0.72f, 1.15f) * escPc;
		float cx = vp.X * 0.5f;
		float cy = vp.Y * 0.43f;
		Vector2 center = new Vector2(cx, cy);

		Camera3D cam = moto.CamaraMoto ?? GetViewport()?.GetCamera3D();
		Basis camBasis = cam != null && GodotObject.IsInstanceValid(cam) ? cam.GlobalTransform.Basis : moto.GlobalTransform.Basis;
		Vector3 riderPos = moto.GlobalPosition;

		RecolectarAmenazasProyectiles(out var proyInminente, out float ttaMin);
		bool bajoAtaque = proyInminente.HasValue || _amenazas.Count > 0;
		float blinkFast = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(_tiempoAnim * 16.0f));
		float blinkSlow = 0.65f + 0.35f * (0.5f + 0.5f * Mathf.Sin(_tiempoAnim * 6.0f));

		float hpPctF = moto.SaludPorcentaje;
		int hpPct = Mathf.RoundToInt(hpPctF * 100.0f);
		int kmh = Mathf.RoundToInt(moto.VelocidadActual * 3.6f);
		Color colHp = hpPct > 55 ? ColGreen : (hpPct > 25 ? ColAmber : ColDanger);

		Font font = ThemeDB.FallbackFont;
		int fsSmall = Mathf.RoundToInt(11.0f * sc);
		int fsMed = Mathf.RoundToInt(13.0f * sc);
		int fsBig = Mathf.RoundToInt(22.0f * sc);

		// 1. ARCOS CURVOS LATERALES DEL VISOR VR (izquierda y derecha)
		float arcSpanX = 242.0f * sc;
		float arcR = 148.0f * sc;
		Color colArch = bajoAtaque ? new Color(ColDanger.R, ColDanger.G, ColDanger.B, 0.72f * blinkSlow) : new Color(ColAmber.R, ColAmber.G, ColAmber.B, 0.62f);

		// Arco izquierdo
		Vector2 leftArcC = center + new Vector2(-arcSpanX + arcR * 0.68f, 0.0f);
		DrawArc(leftArcC, arcR, Mathf.DegToRad(132.0f), Mathf.DegToRad(228.0f), 22, colArch, 2.2f * sc, true);
		DrawArc(leftArcC, arcR - 5.0f * sc, Mathf.DegToRad(142.0f), Mathf.DegToRad(218.0f), 16, ColAmberDim, 1.0f * sc, true);

		// Arco derecho
		Vector2 rightArcC = center + new Vector2(arcSpanX - arcR * 0.68f, 0.0f);
		DrawArc(rightArcC, arcR, Mathf.DegToRad(-48.0f), Mathf.DegToRad(48.0f), 22, colArch, 2.2f * sc, true);
		DrawArc(rightArcC, arcR - 5.0f * sc, Mathf.DegToRad(-38.0f), Mathf.DegToRad(38.0f), 16, ColAmberDim, 1.0f * sc, true);

		// Barra vertical de velocidad / turbo pegada al arco derecho
		float barH = 128.0f * sc;
		float barW = 6.0f * sc;
		Vector2 barPos = new Vector2(cx + arcSpanX - 18.0f * sc, cy - barH * 0.5f);
		DrawRect(new Rect2(barPos, new Vector2(barW, barH)), new Color(0.06f, 0.08f, 0.10f, 0.55f), true);
		float fillRatio = Mathf.Clamp(kmh / 185.0f, 0.0f, 1.0f);
		float fillH = barH * fillRatio;
		Color colVelBar = moto.TurboActivo ? ColCyan : ColAmber;
		if (fillH > 1.0f)
		{
			DrawRect(new Rect2(new Vector2(barPos.X, barPos.Y + barH - fillH), new Vector2(barW, fillH)), colVelBar, true);
		}
		DrawRect(new Rect2(barPos, new Vector2(barW, barH)), ColAmberSoft, false, 1.0f);

		// 2. ANILLO DE RADAR CENTRAL + RETÍCULA + BRÚJULA ROTATORIA 360°
		float outerR = 96.0f * sc;
		float innerR = 44.0f * sc;
		Color colRing = bajoAtaque ? new Color(ColDanger.R, ColDanger.G, ColDanger.B, 0.62f * blinkSlow) : ColAmberSoft;

		// Halo interior tenue al detectar ataque
		if (bajoAtaque)
		{
			DrawCircle(center, outerR, new Color(ColDanger.R, ColDanger.G, ColDanger.B, 0.08f * blinkFast));
		}

		// Anillo exterior segmentado (32 segmentos punteados)
		const int segs = 32;
		float stepRad = Mathf.Tau / segs;
		for (int i = 0; i < segs; i++)
		{
			float a0 = i * stepRad;
			float a1 = a0 + stepRad * 0.62f;
			DrawArc(center, outerR, a0, a1, 3, colRing, 1.6f * sc, true);
		}
		DrawArc(center, outerR * 0.66f, 0.0f, Mathf.Tau, 40, ColAmberDim, 1.0f * sc, true);
		DrawArc(center, innerR, 0.0f, Mathf.Tau, 32, new Color(ColAmber.R, ColAmber.G, ColAmber.B, 0.52f), 1.4f * sc, true);

		// 4 ticks cardinales en la retícula interior (como missile-radar-ring de accionCity)
		float tickLen = 9.0f * sc;
		DrawLine(center + new Vector2(-innerR, 0), center + new Vector2(-innerR + tickLen, 0), ColAmber, 1.6f * sc);
		DrawLine(center + new Vector2(innerR - tickLen, 0), center + new Vector2(innerR, 0), ColAmber, 1.6f * sc);
		DrawLine(center + new Vector2(0, -innerR), center + new Vector2(0, -innerR + tickLen), ColAmber, 1.6f * sc);
		DrawLine(center + new Vector2(0, innerR - tickLen), center + new Vector2(0, innerR), ColAmber, 1.6f * sc);

		// Cruz '+' y triángulo '▲' del piloto en el centro
		float cLen = 6.0f * sc;
		DrawLine(center - new Vector2(cLen, 0), center + new Vector2(cLen, 0), ColAmber, 1.6f * sc);
		DrawLine(center - new Vector2(0, cLen), center + new Vector2(0, cLen), ColAmber, 1.6f * sc);
		float triR = 6.0f * sc;
		DrawColoredPolygon(new[]
		{
			center + new Vector2(0.0f, -triR * 1.45f),
			center + new Vector2(triR * 0.85f, triR * 0.65f),
			center + new Vector2(-triR * 0.85f, triR * 0.65f)
		}, ColAmber);

		// Brújula rotatoria N/E/S/O sobre el perímetro
		Vector3 fwdWorld = -camBasis.Z;
		float yawCam = Mathf.Atan2(fwdWorld.X, -fwdWorld.Z);
		if (font != null)
		{
			var cardinals = new (string lbl, float worldAngle, Color col)[]
			{
				("N", 0.0f, new Color(0.84f, 0.68f, 1.0f, 0.92f)),
				("E", Mathf.Pi * 0.5f, ColAmberSoft),
				("S", Mathf.Pi, ColAmberSoft),
				("O", -Mathf.Pi * 0.5f, ColAmberSoft)
			};
			foreach (var c in cardinals)
			{
				float rel = c.worldAngle - yawCam;
				Vector2 cp = center + new Vector2(Mathf.Sin(rel), -Mathf.Cos(rel)) * (outerR + 12.0f * sc);
				Vector2 tsz = font.GetStringSize(c.lbl, HorizontalAlignment.Left, -1, fsSmall);
				DrawStringOutline(font, cp + new Vector2(-tsz.X * 0.5f, tsz.Y * 0.3f), c.lbl, HorizontalAlignment.Left, -1, fsSmall, 3, ColOutline);
				DrawString(font, cp + new Vector2(-tsz.X * 0.5f, tsz.Y * 0.3f), c.lbl, HorizontalAlignment.Left, -1, fsSmall, c.col);
			}
		}

		// 3. BLIPS DE ENEMIGOS Y JUGADORES EN EL ANILLO DEL VISOR (150m)
		int enemigosEnRango = 0;
		float distMasCercano = 9999.0f;
		_cercanosTexto.Clear();

		var npcs = _combate?.ObtenerEnemigosVivos();
		if (npcs != null)
		{
			foreach (var en in npcs)
			{
				if (en == null || !GodotObject.IsInstanceValid(en) || en.Muerto) continue;
				float d = new Vector2(en.GlobalPosition.X - riderPos.X, en.GlobalPosition.Z - riderPos.Z).Length();
				if (d < distMasCercano) distMasCercano = d;
				if (d > RadarMaxRangeM) continue;

				enemigosEnRango++;
				float ang = CalcularAnguloRelativoCamara(riderPos, en.GlobalPosition, camBasis);
				float rad = (d / RadarMaxRangeM) * (outerR * 0.88f);
				Vector2 bp = center + new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang)) * rad;
				Color bCol = en.Bando == 0 ? ColDanger : ColAmber;

				DrawCircle(bp, (en.EsSniper ? 3.8f : 2.9f) * sc + 1.0f, ColOutline);
				DrawCircle(bp, (en.EsSniper ? 3.8f : 2.9f) * sc, bCol);

				if (d < 70.0f && _cercanosTexto.Count < 4)
				{
					_cercanosTexto.Add((bp, d, en.EsSniper ? "SNP" : "", bCol));
				}
			}
		}

		// Jugadores remotos en multijugador
		var remotos = RedMultijugador.Instancia?.ObtenerRemotos();
		if (remotos != null)
		{
			foreach (var kv in remotos)
			{
				var rem = kv.Value;
				if (rem == null || !GodotObject.IsInstanceValid(rem) || rem.EstaMuerto) continue;
				float d = new Vector2(rem.GlobalPosition.X - riderPos.X, rem.GlobalPosition.Z - riderPos.Z).Length();
				if (d < distMasCercano) distMasCercano = d;
				if (d > RadarMaxRangeM) continue;

				enemigosEnRango++;
				float ang = CalcularAnguloRelativoCamara(riderPos, rem.GlobalPosition, camBasis);
				float rad = (d / RadarMaxRangeM) * (outerR * 0.88f);
				Vector2 bp = center + new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang)) * rad;
				float dr = 4.2f * sc;
				DrawColoredPolygon(new[]
				{
					bp + new Vector2(0, -dr - 1.2f), bp + new Vector2(dr + 1.2f, 0),
					bp + new Vector2(0, dr + 1.2f), bp + new Vector2(-dr - 1.2f, 0)
				}, ColOutline);
				DrawColoredPolygon(new[]
				{
					bp + new Vector2(0, -dr), bp + new Vector2(dr, 0),
					bp + new Vector2(0, dr), bp + new Vector2(-dr, 0)
				}, ColYellow);

				if (_cercanosTexto.Count < 4)
				{
					string nick = string.IsNullOrWhiteSpace(rem.Nickname) ? "PLR" : (rem.Nickname.Length > 8 ? rem.Nickname.Substring(0, 8) : rem.Nickname);
					_cercanosTexto.Add((bp, d, nick, ColYellow));
				}
			}
		}

		// Tanques T-72 (respetando regla VPS oculto)
		bool ocultarT72Vps = _jugador.EsPartidaVps;
		var tanques = _mundo?.ObtenerTanques();
		if (tanques != null)
		{
			foreach (var t in tanques)
			{
				if (t == null || !GodotObject.IsInstanceValid(t) || t.Destruido) continue;
				float d = new Vector2(t.GlobalPosition.X - riderPos.X, t.GlobalPosition.Z - riderPos.Z).Length();
				if (ocultarT72Vps && !t.EsHostil && !t.Ocupado && d > 28.0f) continue;
				if (d > RadarMaxRangeM) continue;
				if (t.EsHostil)
				{
					enemigosEnRango++;
					if (d < distMasCercano) distMasCercano = d;
				}
				float ang = CalcularAnguloRelativoCamara(riderPos, t.GlobalPosition, camBasis);
				float rad = (d / RadarMaxRangeM) * (outerR * 0.88f);
				Vector2 bp = center + new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang)) * rad;
				float sq = 4.5f * sc;
				Color tCol = t.EsHostil ? ColDanger : ColCyan;
				DrawRect(new Rect2(bp - new Vector2(sq + 1.0f, sq * 0.7f + 1.0f), new Vector2((sq + 1.0f) * 2.0f, (sq * 0.7f + 1.0f) * 2.0f)), ColOutline, true);
				DrawRect(new Rect2(bp - new Vector2(sq, sq * 0.7f), new Vector2(sq * 2.0f, sq * 1.4f)), tCol, true);
			}
		}

		if (font != null)
		{
			int fsBlip = Mathf.Max(9, Mathf.RoundToInt(9.5f * sc));
			foreach (var ct in _cercanosTexto)
			{
				string txt = string.IsNullOrEmpty(ct.etiqueta) ? $"{Mathf.RoundToInt(ct.dist)}m" : $"{ct.etiqueta} {Mathf.RoundToInt(ct.dist)}m";
				DrawStringOutline(font, ct.pos + new Vector2(5.0f * sc, 3.0f), txt, HorizontalAlignment.Left, -1, fsBlip, 2, ColOutline);
				DrawString(font, ct.pos + new Vector2(5.0f * sc, 3.0f), txt, HorizontalAlignment.Left, -1, fsBlip, ct.col);
			}
		}

		// 4. CHEVRONES Y ARCOS DE DISPAROS ENTRANTES / MISILES EN TIEMPO REAL (360°)
		AmenazaInfo amenazaPrincipal = null;
		float mejorUrgencia = -1.0f;
		foreach (var am in _amenazas)
		{
			float ang = CalcularAnguloRelativoCamara(riderPos, am.OrigenMundo, camBasis);
			float ratio = Mathf.Clamp(am.TiempoRestante / Mathf.Max(0.1f, am.DuracionMax), 0.0f, 1.0f);
			Color cAm = new Color(ColDanger.R, ColDanger.G, ColDanger.B, (0.35f + 0.65f * ratio) * blinkFast);

			// Arco direccional sobre el perímetro exterior (screen angle = ang - PI/2)
			float canvasAng = ang - Mathf.Pi * 0.5f;
			DrawArc(center, outerR + 3.0f * sc, canvasAng - 0.34f, canvasAng + 0.34f, 10, cAm, 3.8f * sc, true);

			// Chevron apuntando hacia el centro desde la dirección del atacante
			DibujarChevronAmenaza(center, outerR + 10.0f * sc, ang, 8.5f * sc, cAm);

			float urg = ratio * am.Intensidad;
			if (urg > mejorUrgencia)
			{
				mejorUrgencia = urg;
				amenazaPrincipal = am;
			}
		}

		if (proyInminente.HasValue)
		{
			float angP = CalcularAnguloRelativoCamara(riderPos, proyInminente.Value.Posicion, camBasis);
			Color cProy = new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast);
			float canvasAngP = angP - Mathf.Pi * 0.5f;
			DrawArc(center, outerR + 5.0f * sc, canvasAngP - 0.48f, canvasAngP + 0.48f, 12, cProy, 4.8f * sc, true);
			DibujarChevronAmenaza(center, outerR + 12.0f * sc, angP, 11.0f * sc, cProy);
		}

		// 5. TEXTOS TELEMÉTRICOS EN ARCOS LATERALES Y PANELES DINÁMICOS (accionCity VR Visor)
		if (font != null)
		{
			void TextHud(Vector2 pos, string txt, int fsz, Color col, HorizontalAlignment align = HorizontalAlignment.Left)
			{
				Vector2 drawPos = pos;
				if (align != HorizontalAlignment.Left)
				{
					float w = font.GetStringSize(txt, HorizontalAlignment.Left, -1, fsz).X;
					if (align == HorizontalAlignment.Right) drawPos.X -= w;
					else if (align == HorizontalAlignment.Center) drawPos.X -= w * 0.5f;
				}
				DrawStringOutline(font, drawPos, txt, HorizontalAlignment.Left, -1, fsz, 3, ColOutline);
				DrawString(font, drawPos, txt, HorizontalAlignment.Left, -1, fsz, col);
			}

			// Arco izquierdo (telemetría sistema & salud moto)
			float lxArch = cx - arcSpanX + 18.0f * sc;
			TextHud(new Vector2(lxArch, cy - 62.0f * sc), bajoAtaque ? "LOCK [ALERT]" : "LOCK [OK]", fsSmall, bajoAtaque ? ColDanger : ColAmber);
			TextHud(new Vector2(lxArch, cy - 36.0f * sc), "RADAR: ON", fsSmall, ColAmber);
			TextHud(new Vector2(lxArch, cy - 10.0f * sc), "HMD: ACT", fsSmall, ColAmber);
			TextHud(new Vector2(lxArch, cy + 20.0f * sc), moto.EnFuego ? $"MOTO {hpPct}% 🔥" : $"MOTO: {hpPct}%", fsMed, moto.EnFuego ? new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast) : colHp);
			if (moto.EnColeo)
			{
				TextHud(new Vector2(lxArch, cy + 44.0f * sc), "⚠ COLEO · TRACCIÓN", fsSmall, new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast));
			}
			else if (moto.EstaSobrecalentada)
			{
				Color colTemp = moto.DemasiadoCalienteParaSubir ? new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast) : ColAmber;
				TextHud(new Vector2(lxArch, cy + 44.0f * sc), $"TEMP: {moto.TemperaturaChasis:F0}°C 🔥", fsSmall, colTemp);
			}
			else if (moto.SuperficieActual.Tipo != AmbientacionMaracay.TipoSuperficiePeligro.Ninguna)
			{
				Color colSup = moto.SuperficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite ? ColDanger : ColCyan;
				TextHud(new Vector2(lxArch, cy + 44.0f * sc), $"PISO: {moto.SuperficieActual.Etiqueta}", fsSmall, colSup);
			}
			else if (moto.PendienteActualGrados >= 8.0f)
			{
				TextHud(new Vector2(lxArch, cy + 44.0f * sc), $"CUESTA +{moto.PendienteActualGrados:F0}°", fsSmall, ColAmber);
			}
			else if (_jugador.EsMultijugador)
			{
				TextHud(new Vector2(lxArch, cy + 44.0f * sc), $"FLOTA: {_jugador.TotalMotosFlota}", fsSmall, ColCyan);
			}

			// Arco derecho (velocímetro + caja de cambios/RPM + enemigos cercanos + cámara/faro)
			float rxArch = cx + arcSpanX - 24.0f * sc;
			Color colVel = moto.TurboActivo ? ColCyan : (kmh >= 65 ? ColAmber : ColGreen);
			TextHud(new Vector2(rxArch, cy - 64.0f * sc), $"{kmh:D3}", fsBig, colVel, HorizontalAlignment.Right);
			TextHud(new Vector2(rxArch, cy - 36.0f * sc), $"KM/H · {moto.EtiquetaMarcha}", fsSmall, colVel, HorizontalAlignment.Right);

			// Mini barra horizontal de RPM debajo de la marcha (con margen limpio para cero solapamiento)
			float rpmBarW = 92.0f * sc;
			float rpmBarH = 4.5f * sc;
			Vector2 rpmPos = new Vector2(rxArch - rpmBarW, cy - 26.0f * sc);
			DrawRect(new Rect2(rpmPos, new Vector2(rpmBarW, rpmBarH)), new Color(0.06f, 0.08f, 0.10f, 0.65f), true);
			float rpmFrac = Mathf.Clamp((moto.RpmActual - 1400.0f) / 10600.0f, 0.0f, 1.0f);
			Color colRpm = rpmFrac > 0.85f ? ColDanger : (rpmFrac > 0.65f ? ColAmber : ColCyan);
			DrawRect(new Rect2(rpmPos, new Vector2(rpmBarW * rpmFrac, rpmBarH)), colRpm, true);

			TextHud(new Vector2(rxArch, cy + 0.0f * sc), $"ENEM: {enemigosEnRango}", fsMed, enemigosEnRango > 0 ? ColYellow : ColAmber, HorizontalAlignment.Right);
			TextHud(new Vector2(rxArch, cy + 24.0f * sc), bajoAtaque ? "SYS.ALERT" : "SYS: OK", fsSmall, bajoAtaque ? new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast) : ColAmber, HorizontalAlignment.Right);
			TextHud(new Vector2(rxArch, cy + 46.0f * sc), $"{(moto.VistaPrimeraPersona ? "1P" : "3P")} · FARO {(moto.LucesEncendidas ? "ON" : "OFF")}", fsSmall, ColAmberSoft, HorizontalAlignment.Right);

			// Paneles dinámicos intermedios (entre arcos y radar, estilo accionCity)
			float lxDyn = cx - outerR - 22.0f * sc;
			float rxDyn = cx + outerR + 22.0f * sc;

			if (proyInminente.HasValue)
			{
				TextHud(new Vector2(lxDyn, cy - 18.0f * sc), "LOCK-ON ACTIVE", fsSmall, ColAmber, HorizontalAlignment.Right);
				TextHud(new Vector2(lxDyn, cy - 2.0f * sc), "CLASS: THREAT", fsSmall, ColAmber, HorizontalAlignment.Right);
				TextHud(new Vector2(lxDyn, cy + 16.0f * sc), "⚠ WARNING ⚠", fsMed, new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast), HorizontalAlignment.Right);

				TextHud(new Vector2(rxDyn, cy - 18.0f * sc), $"IMPACTO: {ttaMin:F2}s", fsMed, new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast));
				TextHud(new Vector2(rxDyn, cy - 2.0f * sc), $"TIPO: {proyInminente.Value.Etiqueta}", fsSmall, ColAmber);
				TextHud(new Vector2(rxDyn, cy + 16.0f * sc), "EVASION: RDY", fsSmall, ColAmber);
			}
			else if (amenazaPrincipal != null)
			{
				int distThreat = Mathf.RoundToInt(amenazaPrincipal.OrigenMundo.DistanceTo(riderPos));
				TextHud(new Vector2(lxDyn, cy - 18.0f * sc), "HOSTILE FIRE", fsSmall, ColAmber, HorizontalAlignment.Right);
				TextHud(new Vector2(lxDyn, cy - 2.0f * sc), $"SRC: {amenazaPrincipal.Etiqueta}", fsSmall, ColAmber, HorizontalAlignment.Right);
				TextHud(new Vector2(lxDyn, cy + 16.0f * sc), "⚠ DISPARAN ⚠", fsMed, new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast), HorizontalAlignment.Right);

				TextHud(new Vector2(rxDyn, cy - 18.0f * sc), $"FUEGO A {distThreat}m", fsMed, new Color(ColDanger.R, ColDanger.G, ColDanger.B, blinkFast));
				TextHud(new Vector2(rxDyn, cy - 2.0f * sc), $"VEL: {kmh} KM/H", fsSmall, ColAmber);
				TextHud(new Vector2(rxDyn, cy + 16.0f * sc), "FLARES: RDY", fsSmall, ColAmber);
			}
			else if (enemigosEnRango > 0 && distMasCercano < 150.0f)
			{
				TextHud(new Vector2(rxDyn, cy + 2.0f * sc), $"CONTACTO: {Mathf.RoundToInt(distMasCercano)}m", fsSmall, ColAmberSoft);
			}
		}
	}

	private void DibujarChevronAmenaza(Vector2 center, float radio, float ang, float tam, Color col)
	{
		Vector2 dirOut = new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang));
		Vector2 perp = new Vector2(-dirOut.Y, dirOut.X);
		Vector2 tip = center + dirOut * (radio - tam * 0.55f); // punta hacia el centro
		Vector2 baseA = center + dirOut * (radio + tam * 0.55f) + perp * (tam * 0.65f);
		Vector2 baseB = center + dirOut * (radio + tam * 0.55f) - perp * (tam * 0.65f);
		DrawColoredPolygon(new[] { tip + dirOut * -1.5f, baseA, baseB }, ColOutline);
		DrawColoredPolygon(new[] { tip, baseA, baseB }, col);
	}
}

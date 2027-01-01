using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Minimapa Táctico Holográfico + Mapa Grande Flotante Transparente — estilo Blanco Neón / Plateado
/// idéntico al de O_S_S / O_S_S_VR (holographic_pc_and_map.gd), adaptado a las 177 calles y 1,164 edificios
/// reales de La Coromoto, Maracay.
/// - Minimapa sin fondo ni marco arriba a la derecha: tocarlo/clickearlo (o [TAB] en PC) abre/cierra el Mapa Grande.
/// - Mapa Grande flotante con inercia 3D (MouseFilter = Ignore: nunca estorba tus acciones ni controles).
/// - Indicador de pulsación estilo Android ("Mostrar toques") al tocar el minimapa.
/// </summary>
public partial class MiniMapaRadar : Control
{
	private static readonly Color ColWhiteNeon = new Color(0.97f, 0.99f, 1.00f, 0.98f);
	private static readonly Color ColWhiteBright = new Color(1.00f, 1.00f, 1.00f, 1.00f);
	private static readonly Color ColSilver = new Color(0.84f, 0.88f, 0.94f, 0.94f);
	private static readonly Color ColGridLine = new Color(0.78f, 0.84f, 0.92f, 0.14f);
	private static readonly Color ColStreetLine = new Color(0.88f, 0.93f, 0.99f, 0.56f);
	private static readonly Color ColBldgOutline = new Color(0.88f, 0.92f, 0.98f, 0.78f);
	private static readonly Color ColBldgRuined = new Color(0.98f, 0.34f, 0.22f, 0.78f);
	private static readonly Color ColFovCone = new Color(0.96f, 0.98f, 1.00f, 0.13f);
	private static readonly Color ColEnemyRed = new Color(1.00f, 0.18f, 0.18f, 0.98f);
	private static readonly Color ColBandoBlue = new Color(0.26f, 0.84f, 1.00f, 0.98f);
	private static readonly Color ColNorthAccent = new Color(1.00f, 0.92f, 0.40f, 0.98f);
	private static readonly Color ColHomeGreen = new Color(0.28f, 1.00f, 0.54f, 0.98f);
	// Color centinela para que mapa_contraste_dinamico.gdshader genere borde negro sobre fondo oscuro y halo blanco sobre fondo claro
	private static readonly Color ColOutlineSentinel = new Color(0.01f, 0.01f, 0.01f, 0.96f);

	private const float MinimapRange = 76.0f;
	private static readonly Vector2 BigMapBaseSize = new Vector2(1240.0f, 688.0f);
	private const float BigMapRange = 175.0f;

	private Mundo _mundo;
	private Jugador _jugador;
	private GestorCombate _combate;
	private bool _esMovil;
	private bool _esGpuIntegrada;

	private Button _minimapPanel;
	private Control _minimapCanvas;
	private Button _btnBinoculares;
	private Control _btnBinocCanvas;
	private bool _hoverBinoculares = false;
	private Control _bigMapPanel;
	private Control _bigMapCanvas;
	private Control _rippleOverlay;

	public bool MapaGrandeAbierto { get; private set; } = false;
	public bool ModoSinRadar { get; private set; } = false;
	public bool SenalRadarPerdida { get; set; } = false;

	public void EstablecerModoSinRadar(bool sinRadar, bool ocultarBinoculares = false)
	{
		ModoSinRadar = sinRadar;
		if (sinRadar)
		{
			MapaGrandeAbierto = false;
			if (_bigMapPanel != null) _bigMapPanel.Visible = false;
		}
		if (_minimapPanel != null) _minimapPanel.Visible = !sinRadar;
		if (_minimapCanvas != null) _minimapCanvas.Visible = !sinRadar;
		if (_btnBinoculares != null) _btnBinoculares.Visible = !ocultarBinoculares;
		if (_btnBinocCanvas != null) _btnBinocCanvas.Visible = !ocultarBinoculares;
		_lastVpSize = Vector2.Zero;
		SincronizarLayout();
	}
	public string TextoRadarMision { get; set; } = "";
	public Vector3? ObjetivoMisionPos { get; set; }
	public Color ObjetivoMisionColor { get; set; } = new Color(1.0f, 0.22f, 0.18f, 0.98f);
	public string ObjetivoMisionEtiqueta { get; set; } = "OBJETIVO";
	public Vector3? VehiculoAliadoMisionPos { get; set; }
	public string VehiculoAliadoMisionEtiqueta { get; set; } = "VEHÍCULO";

	private Vector2 _minimapSize = new Vector2(156.0f, 156.0f);
	private Vector2 _lastVpSize = Vector2.Zero;
	private Vector2 _lastBigVpSize = Vector2.Zero;
	private float _lastPcScale = -1.0f;

	// Inercia flotante 3D para el mapa grande al caminar y girar
	private Vector2 _swayOffset = Vector2.Zero;
	private float _prevYaw = 0.0f;
	private float _prevPitch = 0.0f;
	private bool _hasPrevOrient = false;

	private double _redrawAccum = 0.0;
	private int _minimapTickDiv = 0;
	private ulong _ultimoToggleMs = 0;

	private sealed class RippleInfo
	{
		public Vector2 Pos;
		public float Time;
		public float Duration = 0.46f;
	}
	private readonly List<RippleInfo> _ripples = new();

	// Caché de siluetas reales de edificios para render ultra rápido en lote
	private readonly List<Mundo.EdificioRegistro> _edificios = new();

	public void Inicializar(Mundo mundo, Jugador jugador, GestorCombate combate)
	{
		_mundo = mundo;
		_jugador = jugador;
		_combate = combate;
		Name = "HolographicMap";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);

		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();
		_esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;

		_edificios.Clear();
		if (_mundo != null)
		{
			foreach (var ed in _mundo.ObtenerTodosLosEdificios())
			{
				if (ed?.Footprint != null && ed.Footprint.Length >= 3)
				{
					_edificios.Add(ed);
				}
			}
		}

		ConstruirUi();
		SincronizarLayout();
		EstablecerMapaGrande(false);
	}

	public Rect2 ObtenerRectMinimapa()
	{
		return _minimapPanel != null ? _minimapPanel.GetGlobalRect() : new Rect2();
	}

	public bool PuntoEnBotonBinoculares(Vector2 pos)
	{
		return _btnBinoculares != null && _btnBinoculares.Visible && _btnBinoculares.IsVisibleInTree() &&
			   _btnBinoculares.GetGlobalRect().HasPoint(pos);
	}

	public void AlternarMapaGrande(Vector2? posToque = null)
	{
		if (ModoSinRadar) return;
		ulong nowMs = Time.GetTicksMsec();
		if (nowMs - _ultimoToggleMs < 180) return;
		_ultimoToggleMs = nowMs;
		if (posToque.HasValue)
		{
			SpawnRipple(posToque.Value);
		}
		else if (_minimapPanel != null)
		{
			SpawnRipple(_minimapPanel.GlobalPosition + _minimapPanel.Size * 0.5f);
		}
		EstablecerMapaGrande(!MapaGrandeAbierto);
	}

	public void EstablecerMapaGrande(bool abierto)
	{
		MapaGrandeAbierto = abierto;
		if (_bigMapPanel != null)
		{
			_bigMapPanel.Visible = abierto;
			if (abierto)
			{
				_swayOffset = Vector2.Zero;
				_hasPrevOrient = false;
				ActualizarLayoutMapaGrande();
				_bigMapCanvas?.QueueRedraw();
			}
		}
		_minimapCanvas?.QueueRedraw();
	}

	private void ConstruirUi()
	{
		// En PC (incluyendo GPUs integradas Intel HD 4600) activamos contraste dinámico compartiendo un único ShaderMaterial;
		// en móvil se omite por ancho de banda del radar completo (ColOutlineSentinel ya da contraste).
		var shMapaDinamico = _esMovil ? null : ResourceLoader.Load<Shader>("res://shaders/mapa_contraste_dinamico.gdshader");
		var matMapaDinamico = shMapaDinamico != null ? new ShaderMaterial { Shader = shMapaDinamico } : null;

		// 1. Minimapa arriba a la derecha (Button plano sin fondo ni marco, tocable/clickeable)
		_minimapPanel = new Button
		{
			Name = "HolographicMiniMapPanel",
			Flat = true,
			Text = "",
			FocusMode = FocusModeEnum.None,
			MouseFilter = _esMovil ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop
		};
		var emptySb = new StyleBoxEmpty();
		_minimapPanel.AddThemeStyleboxOverride("normal", emptySb);
		_minimapPanel.AddThemeStyleboxOverride("hover", emptySb);
		_minimapPanel.AddThemeStyleboxOverride("pressed", emptySb);
		_minimapPanel.AddThemeStyleboxOverride("focus", emptySb);
		_minimapPanel.Pressed += () => AlternarMapaGrande();
		AddChild(_minimapPanel);

		_minimapCanvas = new Control
		{
			Name = "MiniMapCanvas",
			Position = Vector2.Zero,
			ClipContents = false,
			MouseFilter = MouseFilterEnum.Ignore,
			Material = matMapaDinamico
		};
		_minimapCanvas.Draw += DibujarMinimapa;
		_minimapPanel.AddChild(_minimapCanvas);

		// 1B. Icono de Binoculares debajo del minimapa en PC para invocar los binoculares (en móvil va en ControlesTactiles)
		if (!_esMovil)
		{
			_btnBinoculares = new Button
			{
				Name = "BtnBinocularesBajoMapa",
				Flat = true,
				Text = "",
				TooltipText = "Invocar Binoculares [F8]",
				FocusMode = FocusModeEnum.None,
				MouseFilter = MouseFilterEnum.Stop
			};
			_btnBinoculares.AddThemeStyleboxOverride("normal", emptySb);
			_btnBinoculares.AddThemeStyleboxOverride("hover", emptySb);
			_btnBinoculares.AddThemeStyleboxOverride("pressed", emptySb);
			_btnBinoculares.AddThemeStyleboxOverride("focus", emptySb);
			_btnBinoculares.MouseEntered += () => { _hoverBinoculares = true; _btnBinocCanvas?.QueueRedraw(); };
			_btnBinoculares.MouseExited += () => { _hoverBinoculares = false; _btnBinocCanvas?.QueueRedraw(); };
			_btnBinoculares.Pressed += () =>
			{
				SpawnRipple(_btnBinoculares.GlobalPosition + _btnBinoculares.Size * 0.5f);
				_jugador?.InvocarBinocularesDesdeIconoHud();
			};
			AddChild(_btnBinoculares);

			_btnBinocCanvas = new Control
			{
				Name = "IconoBinocularesCanvas",
				Position = Vector2.Zero,
				ClipContents = false,
				MouseFilter = MouseFilterEnum.Ignore,
				Material = matMapaDinamico
			};
			_btnBinocCanvas.Draw += DibujarIconoBinoculares;
			_btnBinoculares.AddChild(_btnBinocCanvas);
		}

		// 2. Mapa grande flotante y transparente (NUNCA bloquea toques, ratón ni movimiento)
		_bigMapPanel = new Control
		{
			Name = "FloatingTransparentBigMap",
			Size = BigMapBaseSize,
			MouseFilter = MouseFilterEnum.Ignore,
			Visible = false
		};
		AddChild(_bigMapPanel);

		_bigMapCanvas = new Control
		{
			Name = "BigMapCanvas",
			Position = Vector2.Zero,
			Size = BigMapBaseSize,
			ClipContents = false,
			MouseFilter = MouseFilterEnum.Ignore,
			Material = matMapaDinamico
		};
		_bigMapCanvas.Draw += DibujarMapaGrande;
		_bigMapPanel.AddChild(_bigMapCanvas);

		// 3. Indicador de pulsación estilo Android ("Mostrar toques")
		_rippleOverlay = new Control
		{
			Name = "AndroidShowTouchesOverlay",
			MouseFilter = MouseFilterEnum.Ignore,
			ZIndex = 200
		};
		_rippleOverlay.Draw += DibujarRipples;
		AddChild(_rippleOverlay);
	}

	private void SincronizarLayout()
	{
		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 100 || vp.Y < 100) return;
		float pcSc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		if (vp == _lastVpSize && Mathf.Abs(pcSc - _lastPcScale) < 0.005f) return;
		_lastVpSize = vp;
		_lastPcScale = pcSc;

		float physY = _esMovil ? vp.Y : (vp.Y / Mathf.Max(0.42f, pcSc));
		float s = Mathf.Clamp(physY / 720.0f, 0.72f, 1.55f) * pcSc;
		float side = Mathf.Round(152.0f * s);
		float pad = Mathf.Round(14.0f * s);
		_minimapSize = new Vector2(side, side);

		if (_minimapPanel != null)
		{
			_minimapPanel.Position = new Vector2(vp.X - side - pad, Mathf.Round(12.0f * s));
			_minimapPanel.Size = _minimapSize;
		}
		if (_minimapCanvas != null)
		{
			_minimapCanvas.Position = Vector2.Zero;
			_minimapCanvas.Size = _minimapSize;
		}
		if (_btnBinoculares != null)
		{
			Vector2 binSz = new Vector2(Mathf.Round(68.0f * s), Mathf.Round(48.0f * s));
			float binY = ModoSinRadar ? Mathf.Round(14.0f * s) : (Mathf.Round(12.0f * s) + side + Mathf.Round(4.0f * s));
			float binX = ModoSinRadar ? (vp.X - pad - binSz.X) : (vp.X - pad - side * 0.5f - binSz.X * 0.5f);
			_btnBinoculares.Position = new Vector2(binX, binY);
			_btnBinoculares.Size = binSz;
			if (_btnBinocCanvas != null)
			{
				_btnBinocCanvas.Position = Vector2.Zero;
				_btnBinocCanvas.Size = binSz;
			}
		}
		if (_rippleOverlay != null)
		{
			_rippleOverlay.Position = Vector2.Zero;
			_rippleOverlay.Size = vp;
		}
	}

	private void ActualizarLayoutMapaGrande()
	{
		if (_bigMapPanel == null) return;
		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 100 || vp.Y < 100) vp = new Vector2(1280, 720);

		float s = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		float marginX = _esMovil ? 22.0f : Mathf.Round(32.0f * s);
		float topMargin = _esMovil ? 66.0f : Mathf.Round(32.0f * s);
		float botMargin = _esMovil ? 56.0f : Mathf.Round(32.0f * s);
		Vector2 mapSz = new Vector2(
			Mathf.Max(300.0f, vp.X - marginX * 2.0f),
			Mathf.Max(220.0f, vp.Y - topMargin - botMargin)
		);

		if (vp != _lastBigVpSize || _bigMapPanel.Size != mapSz)
		{
			_lastBigVpSize = vp;
			_bigMapPanel.Size = mapSz;
			_bigMapPanel.Scale = Vector2.One;
			if (_bigMapCanvas != null)
			{
				_bigMapCanvas.Position = Vector2.Zero;
				_bigMapCanvas.Size = mapSz;
			}
		}

		_bigMapPanel.Position = new Vector2(marginX, topMargin) + _swayOffset;
	}

	public override void _Input(InputEvent @event)
	{
		if (_esMovil || _minimapPanel == null || !_minimapPanel.IsVisibleInTree()) return;
		if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			if (_minimapPanel.GetGlobalRect().HasPoint(mb.Position) || PuntoEnBotonBinoculares(mb.Position))
			{
				SpawnRipple(mb.Position);
			}
		}
	}

	private void SpawnRipple(Vector2 pos)
	{
		_ripples.Add(new RippleInfo { Pos = pos, Time = 0.0f, Duration = 0.46f });
		_rippleOverlay?.QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Visible) return;
		float dt = (float)delta;
		SincronizarLayout();

		if (_ripples.Count > 0)
		{
			for (int i = _ripples.Count - 1; i >= 0; i--)
			{
				_ripples[i].Time += dt;
				if (_ripples[i].Time >= _ripples[i].Duration) _ripples.RemoveAt(i);
			}
			_rippleOverlay?.QueueRedraw();
		}

		if (_btnBinoculares != null && _jugador != null && IsInstanceValid(_jugador))
		{
			bool disponible = !_jugador.EnVehiculo && !_jugador.EnModoDron && !_jugador.EnAsiento && !_jugador.EscondidoEnTanqueAgua && !_jugador.EstaMuerto;
			Color modDest = disponible ? Colors.White : new Color(1.0f, 1.0f, 1.0f, 0.45f);
			if (_btnBinoculares.Modulate != modDest) _btnBinoculares.Modulate = modDest;
		}

		if (MapaGrandeAbierto && _bigMapPanel != null && _bigMapPanel.Visible)
		{
			ActualizarInerciaFlotante(dt);
			ActualizarLayoutMapaGrande();
		}

		_redrawAccum += delta;
		double intervaloRadar = _esMovil ? 0.24 : (_esGpuIntegrada ? 0.12 : 0.06);
		if (_redrawAccum >= intervaloRadar)
		{
			_redrawAccum = 0.0;
			if (MapaGrandeAbierto && _bigMapCanvas != null && _bigMapCanvas.IsVisibleInTree())
			{
				_bigMapCanvas.QueueRedraw();
				_minimapTickDiv = (_minimapTickDiv + 1) % 3;
				if (_minimapTickDiv == 0 && _minimapCanvas != null && _minimapCanvas.IsVisibleInTree())
				{
					_minimapCanvas.QueueRedraw();
				}
			}
			else if (_minimapCanvas != null && _minimapCanvas.IsVisibleInTree())
			{
				_minimapCanvas.QueueRedraw();
			}
		}
	}

	private void ActualizarInerciaFlotante(float dt)
	{
		if (_jugador == null || !IsInstanceValid(_jugador)) return;
		float yaw = ObtenerYawJugador();
		var cam = _jugador.GetNodeOrNull<Camera3D>("Camera3D");
		float pitch = cam != null ? cam.GlobalRotation.X : 0.0f;

		if (!_hasPrevOrient)
		{
			_prevYaw = yaw;
			_prevPitch = pitch;
			_hasPrevOrient = true;
		}
		else
		{
			float dyaw = Mathf.Wrap(yaw - _prevYaw, -Mathf.Pi, Mathf.Pi);
			float dpitch = pitch - _prevPitch;
			_prevYaw = yaw;
			_prevPitch = pitch;
			_swayOffset.X = Mathf.Clamp(_swayOffset.X + dyaw * 75.0f, -24.0f, 24.0f);
			_swayOffset.Y = Mathf.Clamp(_swayOffset.Y - dpitch * 60.0f, -18.0f, 18.0f);
		}

		float bobY = Mathf.Sin((float)Time.GetTicksMsec() * 0.004f) * (_jugador.Velocity.Length() > 0.5f ? 3.0f : 1.0f);
		float decay = Mathf.Clamp(1.0f - Mathf.Exp(-9.0f * dt), 0.0f, 1.0f);
		_swayOffset = _swayOffset.Lerp(new Vector2(0.0f, bobY), decay);
	}

	private float ObtenerYawJugador()
	{
		if (_jugador == null) return 0.0f;
		Vector3 fwd = -_jugador.GlobalTransform.Basis.Z;
		return Mathf.Atan2(fwd.X, -fwd.Z);
	}

	private void DibujarRipples()
	{
		if (_rippleOverlay == null || _ripples.Count == 0) return;
		foreach (var r in _ripples)
		{
			float t = Mathf.Clamp(r.Time / r.Duration, 0.0f, 1.0f);
			float easeT = 1.0f - Mathf.Pow(1.0f - t, 2.4f);
			float alpha = 1.0f - t;
			_rippleOverlay.DrawCircle(r.Pos, Mathf.Lerp(11.0f, 22.0f, easeT), new Color(1, 1, 1, 0.42f * alpha));
			_rippleOverlay.DrawCircle(r.Pos, 5.5f, new Color(1, 1, 1, 0.85f * (1.0f - t * 0.7f)));
			_rippleOverlay.DrawArc(r.Pos, Mathf.Lerp(10.0f, 38.0f, easeT), 0.0f, Mathf.Tau, 32, new Color(0.98f, 0.99f, 1.0f, 0.92f * alpha), 2.0f, true);
		}
	}

	private void DibujarIconoBinoculares()
	{
		if (_btnBinocCanvas == null) return;
		Vector2 sz = _btnBinocCanvas.Size;
		float k = Mathf.Clamp(sz.Y / 48.0f, 0.45f, 1.40f);
		Vector2 c = new Vector2(sz.X * 0.5f, sz.Y * 0.36f);
		Color cuerpoCol = _hoverBinoculares ? ColBandoBlue : ColWhiteNeon;

		if (_hoverBinoculares)
		{
			_btnBinocCanvas.DrawRect(new Rect2(Vector2.One * (2.0f * k), sz - Vector2.One * (4.0f * k)), ColOutlineSentinel, false, Mathf.Max(1.8f, 3.0f * k));
			_btnBinocCanvas.DrawRect(new Rect2(Vector2.One * (2.0f * k), sz - Vector2.One * (4.0f * k)), ColBandoBlue, false, Mathf.Max(1.0f, 1.5f * k));
		}

		// Silueta doble de binoculares escalada proporcionalmente a sz (oculares, puente y lentes frontales)
		Vector2 eyeL = c + new Vector2(-7.5f, -7.2f) * k;
		Vector2 eyeR = c + new Vector2(7.5f, -7.2f) * k;
		Vector2 objL = c + new Vector2(-10.0f, 5.2f) * k;
		Vector2 objR = c + new Vector2(10.0f, 5.2f) * k;
		Vector2 bridgeC = c + new Vector2(0.0f, -1.0f) * k;

		// Pass 1: contorno centinela para contraste dinámico sobre cualquier fondo
		_btnBinocCanvas.DrawLine(eyeL, objL, ColOutlineSentinel, 9.2f * k, true);
		_btnBinocCanvas.DrawLine(eyeR, objR, ColOutlineSentinel, 9.2f * k, true);
		_btnBinocCanvas.DrawLine(c + new Vector2(-7.5f, -1.5f) * k, c + new Vector2(7.5f, -1.5f) * k, ColOutlineSentinel, 6.8f * k, true);
		_btnBinocCanvas.DrawCircle(bridgeC, 4.6f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(eyeL, 5.4f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(eyeR, 5.4f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(objL, 8.2f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(objR, 8.2f * k, ColOutlineSentinel);

		// Pass 2: cuerpo metálico claro + puente + lentes ópticos cian
		_btnBinocCanvas.DrawLine(eyeL, objL, cuerpoCol, 6.0f * k, true);
		_btnBinocCanvas.DrawLine(eyeR, objR, cuerpoCol, 6.0f * k, true);
		_btnBinocCanvas.DrawLine(c + new Vector2(-7.5f, -1.5f) * k, c + new Vector2(7.5f, -1.5f) * k, cuerpoCol, 3.8f * k, true);
		_btnBinocCanvas.DrawCircle(bridgeC, 2.9f * k, cuerpoCol);
		_btnBinocCanvas.DrawCircle(eyeL, 3.8f * k, cuerpoCol);
		_btnBinocCanvas.DrawCircle(eyeR, 3.8f * k, cuerpoCol);
		_btnBinocCanvas.DrawCircle(objL, 6.5f * k, cuerpoCol);
		_btnBinocCanvas.DrawCircle(objR, 6.5f * k, cuerpoCol);

		// Cristales frontales + reflejo óptico
		_btnBinocCanvas.DrawCircle(objL, 4.3f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(objR, 4.3f * k, ColOutlineSentinel);
		_btnBinocCanvas.DrawCircle(objL, 3.4f * k, ColBandoBlue);
		_btnBinocCanvas.DrawCircle(objR, 3.4f * k, ColBandoBlue);
		_btnBinocCanvas.DrawCircle(objL + new Vector2(-1.1f, -1.1f) * k, Mathf.Max(0.8f, 1.1f * k), ColWhiteBright);
		_btnBinocCanvas.DrawCircle(objR + new Vector2(-1.1f, -1.1f) * k, Mathf.Max(0.8f, 1.1f * k), ColWhiteBright);

		Font font = ThemeDB.FallbackFont;
		if (font != null)
		{
			string tag = "[F8]";
			int fs = Mathf.Max(8, Mathf.RoundToInt(11.0f * k));
			int outPx = Mathf.Max(2, Mathf.RoundToInt(3.0f * k));
			Vector2 ts = font.GetStringSize(tag, HorizontalAlignment.Left, -1, fs);
			DibujarTextoContraste(_btnBinocCanvas, font, new Vector2((sz.X - ts.X) * 0.5f, sz.Y - Mathf.Max(1.0f, 2.0f * k)), tag, fs, cuerpoCol, outPx);
		}
	}

	private void DibujarMinimapa()
	{
		if (_minimapCanvas == null || _mundo == null || _jugador == null) return;
		Vector2 sz = _minimapCanvas.Size;
		Vector2 center = sz * 0.5f;
		float m = _esMovil ? 14.0f : Mathf.Round(12.0f * Mathf.Clamp(sz.Y / 152.0f, 0.55f, 1.0f));
		Rect2 bounds = new Rect2(new Vector2(m, m), sz - new Vector2(m * 2.0f, m * 2.0f));
		float scalePx = (Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.5f) / MinimapRange;

		Vector3 pPos = _jugador.GlobalPosition;
		float pYaw = ObtenerYawJugador();

		// Minimapa sin fondo, sin marco y sin círculos (idéntico a O_S_S_VR)
		DibujarContenidoMapa(_minimapCanvas, bounds, center, pPos, pYaw, scalePx, esGrande: false);
		int fsBruj = _esMovil ? 12 : Mathf.Max(7, Mathf.RoundToInt(9.0f * Mathf.Clamp(sz.Y / 152.0f, 0.68f, 1.0f)));
		float offBruj = _esMovil ? 7.0f : m * 0.55f;
		DibujarBrujulaRotada(_minimapCanvas, center, new Vector2(sz.X * 0.5f - offBruj, sz.Y * 0.5f - offBruj), pYaw, fsBruj);
	}

	private void DibujarMapaGrande()
	{
		if (_bigMapCanvas == null || _mundo == null || _jugador == null) return;
		Vector2 sz = _bigMapCanvas.Size;
		Vector2 center = sz * 0.5f;
		float fsScale = _esMovil
			? Mathf.Clamp(GetViewportRect().Size.Y / 720.0f, 1.15f, 1.75f)
			: GestorGraficosMaracay.FactorEscalaUiPc;
		float topPad = 52.0f * fsScale;
		float botPad = 30.0f * fsScale;
		float sidePad = 18.0f * Mathf.Clamp(fsScale, 0.5f, 1.0f);
		Rect2 bounds = new Rect2(new Vector2(sidePad, topPad), sz - new Vector2(sidePad * 2.0f, topPad + botPad));
		float scalePx = (bounds.Size.Y * 0.5f) / BigMapRange;

		Vector3 pPos = _jugador.GlobalPosition;
		float pYaw = ObtenerYawJugador();

		// Línea guía frontal sutil (sin marco, sin fondo sólido y sin círculos)
		_bigMapCanvas.DrawLine(center, new Vector2(center.X, bounds.Position.Y), new Color(0.95f, 0.98f, 1.0f, 0.24f), 1.2f);

		int npcCount = DibujarContenidoMapa(_bigMapCanvas, bounds, center, pPos, pYaw, scalePx, esGrande: true);
		DibujarBrujulaRotada(_bigMapCanvas, center, new Vector2(sz.X * 0.5f - 18.0f * fsScale, sz.Y * 0.5f - 24.0f * fsScale), pYaw, Mathf.Max(8, Mathf.RoundToInt(14 * fsScale)));

		Font font = ThemeDB.FallbackFont;
		if (font != null)
		{
			int fsHdr = Mathf.Max(8, Mathf.RoundToInt(14 * fsScale));
			int fsSub = Mathf.Max(7, Mathf.RoundToInt(12 * fsScale));
			int fsFoot = Mathf.Max(7, Mathf.RoundToInt(12 * fsScale));
			int outHdr = fsScale < 0.72f ? 2 : 4;
			int outSub = fsScale < 0.72f ? 2 : 3;

			// Centrado arriba para no pisar ni las etiquetas superiores izquierdas del HUD ni el minimapa derecho
			int deg = Mathf.PosMod(Mathf.RoundToInt(Mathf.RadToDeg(pYaw)), 360);
			string dirLbl = ObtenerEtiquetaRumbo(deg);
			string sectorMapa = Mundo.ObtenerSectorEnPosicion(pPos).ToUpperInvariant();
			string hdrTxt = $"MAPA TÁCTICO {sectorMapa}  //  RUMBO {deg:D3}° {dirLbl}";
			float hdrW = font.GetStringSize(hdrTxt, HorizontalAlignment.Left, -1, fsHdr).X;
			DibujarTextoContraste(_bigMapCanvas, font, new Vector2((sz.X - hdrW) * 0.5f, 20.0f * fsScale), hdrTxt, fsHdr, ColWhiteNeon, outHdr);

			string infoDer = $"NPCs: {npcCount}   |   DERRUMBES: {_mundo.EdificiosDerrumbados}   |   CARROS VOLADOS: {_mundo.Ambientacion?.CarrosExplotados ?? 0}";
			float infoW = font.GetStringSize(infoDer, HorizontalAlignment.Left, -1, fsSub).X;
			DibujarTextoContraste(_bigMapCanvas, font, new Vector2((sz.X - infoW) * 0.5f, 38.0f * fsScale), infoDer, fsSub, ColSilver, outSub);

			// Telemetría GPS en tiempo real del Autobús Único SECTOR ZERO LA COROMOTO
			var busInfo = _mundo.Vehiculos?.Autobus;
			if (busInfo != null)
			{
				Vector3 bp3 = busInfo.PosicionActual;
				Vector2 deltaB = new Vector2(bp3.X - pPos.X, bp3.Z - pPos.Z);
				int distB = Mathf.RoundToInt(deltaB.Length());
				int degBus = Mathf.PosMod(Mathf.RoundToInt(Mathf.RadToDeg(Mathf.Atan2(deltaB.X, -deltaB.Y))), 360);
				string rumboB = ObtenerEtiquetaRumbo(degBus);
				string calleB = _mundo.ObtenerCalleCercana(bp3, 60.0f);
				string zonaB = string.IsNullOrEmpty(calleB) ? "La Coromoto" : calleB;
				string busTxt = $"BUS SECTOR ZERO [EN VIVO]: {busInfo.ObtenerEstadoMapa()}  |  {distB}m {rumboB}  |  {zonaB} (X:{(int)bp3.X} Z:{(int)bp3.Z})";
				Color colBusHdr = (busInfo.Bus != null && IsInstanceValid(busInfo.Bus) && !busInfo.Bus.Destruido)
					? new Color(1.0f, 0.88f, 0.24f, 0.98f)
					: new Color(1.0f, 0.35f, 0.26f, 0.96f);
				float busW = font.GetStringSize(busTxt, HorizontalAlignment.Left, -1, fsSub).X;
				DibujarTextoContraste(_bigMapCanvas, font, new Vector2((sz.X - busW) * 0.5f, sz.Y - 10.0f * fsScale), busTxt, fsSub, colBusHdr, outSub);
			}

			// Barra de escala 50m abajo-izquierda con respaldo de contraste
			float barM = 50.0f;
			float barPx = barM * scalePx;
			float bx = 18.0f * Mathf.Clamp(fsScale, 0.5f, 1.0f);
			float by = sz.Y - 12.0f * fsScale;
			_bigMapCanvas.DrawLine(new Vector2(bx - 1.0f, by), new Vector2(bx + barPx + 1.0f, by), ColOutlineSentinel, 4.2f);
			_bigMapCanvas.DrawLine(new Vector2(bx, by - 6.0f), new Vector2(bx, by + 3.0f), ColOutlineSentinel, 4.0f);
			_bigMapCanvas.DrawLine(new Vector2(bx + barPx, by - 6.0f), new Vector2(bx + barPx, by + 3.0f), ColOutlineSentinel, 4.0f);
			_bigMapCanvas.DrawLine(new Vector2(bx, by), new Vector2(bx + barPx, by), ColWhiteNeon, 2.0f);
			_bigMapCanvas.DrawLine(new Vector2(bx, by - 5.0f), new Vector2(bx, by + 2.0f), ColWhiteNeon, 1.8f);
			_bigMapCanvas.DrawLine(new Vector2(bx + barPx, by - 5.0f), new Vector2(bx + barPx, by + 2.0f), ColWhiteNeon, 1.8f);
			DibujarTextoContraste(_bigMapCanvas, font, new Vector2(bx, by - 9.0f * fsScale), $"{barM:F0}m", fsFoot, ColWhiteNeon, outSub);

			// Coordenadas abajo-derecha
			float msnm = _mundo.AltitudBaseMsnm + pPos.Y;
			string coordTxt = $"X:{(int)pPos.X}  Z:{(int)pPos.Z}  ALT:{msnm:F0}m";
			float coordW = font.GetStringSize(coordTxt, HorizontalAlignment.Left, -1, fsFoot).X;
			DibujarTextoContraste(_bigMapCanvas, font, new Vector2(sz.X - sidePad - coordW, sz.Y - 10.0f * fsScale), coordTxt, fsFoot, ColWhiteNeon, outSub);
		}
	}

	private int DibujarContenidoMapa(Control canvas, Rect2 bounds, Vector2 center, Vector3 pPos, float pYaw, float scalePx, bool esGrande)
	{
		Font font = esGrande ? ThemeDB.FallbackFont : null;
		int fsLbl = _esMovil
			? Mathf.RoundToInt(12 * Mathf.Clamp(GetViewportRect().Size.Y / 720.0f, 1.15f, 1.65f))
			: Mathf.Max(7, Mathf.RoundToInt(12 * GestorGraficosMaracay.FactorEscalaUiPc));
		float rotAngle = -pYaw;
		float rotC = Mathf.Cos(rotAngle);
		float rotS = Mathf.Sin(rotAngle);
		float pulse = 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.008f);
		float maxWorldR = (bounds.Size.Length() * 0.5f) / Mathf.Max(scalePx, 0.0001f);

		Vector2 Xform(float wx, float wz)
		{
			float dx = wx - pPos.X;
			float dz = wz - pPos.Z;
			float rx = dx * rotC - dz * rotS;
			float rz = dx * rotS + dz * rotC;
			return center + new Vector2(rx * scalePx, rz * scalePx);
		}

		// 1. Retícula sutil en mapa grande
		if (esGrande)
		{
			var gridSegs = new List<Vector2>(64);
			float baseGx = Mathf.Floor(pPos.X / 50.0f) * 50.0f;
			float baseGz = Mathf.Floor(pPos.Z / 50.0f) * 50.0f;
			for (int g = -5; g <= 5; g++)
			{
				float gx = baseGx + g * 50.0f;
				float gz = baseGz + g * 50.0f;
				AppendClippedSeg(gridSegs, Xform(baseGx - 260, gz), Xform(baseGx + 260, gz), bounds);
				AppendClippedSeg(gridSegs, Xform(gx, baseGz - 260), Xform(gx, baseGz + 260), bounds);
			}
			if (gridSegs.Count >= 2) canvas.DrawMultiline(gridSegs.ToArray(), ColGridLine, 1.0f);
		}

		// 2. Calles reales de La Coromoto en lote (DrawMultiline)
		var vias = _mundo.ObtenerTodasLasViasRadar();
		if (vias != null)
		{
			var streetSegs = new List<Vector2>(512);
			foreach (var pts in vias)
			{
				if (pts == null || pts.Length < 2) continue;
				for (int i = 0; i < pts.Length - 1; i++)
				{
					AppendClippedSeg(streetSegs, Xform(pts[i].X, pts[i].Y), Xform(pts[i + 1].X, pts[i + 1].Y), bounds);
				}
			}
			if (streetSegs.Count >= 2) canvas.DrawMultiline(streetSegs.ToArray(), ColStreetLine, esGrande ? 1.65f : 1.25f);
		}

		// 3. Siluetas reales de los edificios de La Coromoto en lote (usando chunks espaciales O(1) en ambos mapas!)
		var bldgSegs = new List<Vector2>(512);
		var ruinedSegs = new List<Vector2>(64);
		float maxR2 = (maxWorldR + 24.0f) * (maxWorldR + 24.0f);
		var edFuente = _mundo != null
			? _mundo.ObtenerEdificiosCercanosEnChunks(pPos, maxWorldR + 24.0f)
			: _edificios;
		foreach (var ed in edFuente)
		{
			float dx = ed.CentroXZ.X - pPos.X;
			float dz = ed.CentroXZ.Y - pPos.Z;
			if (dx * dx + dz * dz > maxR2) continue;

			var targetList = ed.Destruido ? ruinedSegs : bldgSegs;
			var fp = ed.Footprint;
			int n = fp.Length;
			for (int i = 0; i < n; i++)
			{
				Vector2 a = fp[i];
				Vector2 b = fp[(i + 1) % n];
				AppendClippedSeg(targetList, Xform(a.X, a.Y), Xform(b.X, b.Y), bounds);
			}
		}
		if (bldgSegs.Count >= 2) canvas.DrawMultiline(bldgSegs.ToArray(), ColBldgOutline, esGrande ? 1.35f : 1.05f);
		if (ruinedSegs.Count >= 2) canvas.DrawMultiline(ruinedSegs.ToArray(), ColBldgRuined, esGrande ? 1.45f : 1.15f);

		// 4. Hitos clave de Maracay (Tu Esquina, Res. Coromoto, FETRARAGUA, Ali Fung, El Siglo...)
		var landmarks = _mundo.ObtenerLandmarks();
		if (landmarks != null)
		{
			foreach (var lm in landmarks)
			{
				Vector2 mp = Xform(lm.Posicion.X, lm.Posicion.Z);
				if (!bounds.HasPoint(mp)) continue;
				Color colLm = lm.Tipo == "home" ? ColHomeGreen : (lm.Tipo == "landmark" ? ColWhiteNeon : ColNorthAccent);
				DibujarRombo(canvas, mp, esGrande ? 5.2f : 3.6f, colLm, lm.Tipo == "home");
				if (esGrande && font != null)
				{
					int distM = Mathf.RoundToInt(new Vector2(lm.Posicion.X - pPos.X, lm.Posicion.Z - pPos.Z).Length());
					DibujarTextoContraste(canvas, font, mp + new Vector2(9, 4), $"{lm.Nombre} ({distM}m)", fsLbl, colLm, 3);
				}
			}
		}

		// 4A. POIs Tácticos Clave: Hospitales (✚ verde), Talleres Compra de Autos ($ dorado, 1 por sector) y Concurso de Corte Aéreo (✂ cian)
		var pois = _mundo.Tactico?.ObtenerPois();
		if (pois != null && !SistemaMisiones.EnModoMision)
		{
			bool conduciendoAutoRobado = _jugador != null && _jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null && !_jugador.VehiculoActual.EsAutobus;
			Font fPoi = ThemeDB.FallbackFont;
			SistemaTacticoMaracay.PoiEstado chopMasCercano = null;
			float chopMejorSq = float.MaxValue;
			if (conduciendoAutoRobado)
			{
				foreach (var poi in pois)
				{
					if (poi.Tipo != SistemaTacticoMaracay.TipoPoi.CompraAutos) continue;
					float dSq = new Vector2(poi.Posicion.X - pPos.X, poi.Posicion.Z - pPos.Z).LengthSquared();
					if (dSq < chopMejorSq) { chopMejorSq = dSq; chopMasCercano = poi; }
				}
			}

			foreach (var poi in pois)
			{
				if (poi.Tipo != SistemaTacticoMaracay.TipoPoi.Medico &&
					poi.Tipo != SistemaTacticoMaracay.TipoPoi.CompraAutos &&
					poi.Tipo != SistemaTacticoMaracay.TipoPoi.ConcursoCorte) continue;
				Vector2 pp = Xform(poi.Posicion.X, poi.Posicion.Z);
				int distP = Mathf.RoundToInt(new Vector2(poi.Posicion.X - pPos.X, poi.Posicion.Z - pPos.Z).Length());
				bool esCompra = poi.Tipo == SistemaTacticoMaracay.TipoPoi.CompraAutos;
				bool esConcurso = poi.Tipo == SistemaTacticoMaracay.TipoPoi.ConcursoCorte;
				Color colPoi = esCompra
					? new Color(1.0f, 0.88f, 0.16f, 0.98f)
					: (esConcurso ? new Color(0.24f, 0.96f, 1.0f, 0.98f) : new Color(0.22f, 1.0f, 0.52f, 0.98f));
				string simPoi = esCompra ? "$" : (esConcurso ? "✂" : "+");

				if (bounds.HasPoint(pp))
				{
					float rP = esGrande ? 7.0f : 4.8f;
					if ((esCompra && conduciendoAutoRobado) || (!esCompra && !esConcurso && _jugador != null && _jugador.RequiereEnfermeria) || esConcurso)
					{
						canvas.DrawCircle(pp, rP * (1.85f + pulse * 0.65f), new Color(colPoi.R, colPoi.G, colPoi.B, 0.28f));
					}
					canvas.DrawCircle(pp, rP + 1.4f, ColOutlineSentinel);
					canvas.DrawCircle(pp, rP, colPoi);
					if (fPoi != null)
					{
						int fsSym = esGrande ? 12 : 9;
						DibujarTextoContraste(canvas, fPoi, pp + new Vector2(-fsSym * 0.30f, fsSym * 0.35f), simPoi, fsSym, Colors.Black, 1);
						if (esGrande)
						{
							DibujarTextoContraste(canvas, fPoi, pp + new Vector2(rP + 6, 4), $"{poi.NombreCorto} ({distP}m)", fsLbl, colPoi, 3);
						}
					}
				}
				else if (esCompra && conduciendoAutoRobado && poi == chopMasCercano)
				{
					// Puntero dorado en el borde del radar al Taller Clandestino MÁS CERCANO de tu sector!
					Vector2 dirC = (pp - center);
					if (dirC.LengthSquared() > 1.0f)
					{
						dirC = dirC.Normalized();
						float padC = esGrande ? 24.0f : 8.0f;
						float hxC = Mathf.Max(10.0f, bounds.Size.X * 0.5f - padC);
						float hyC = Mathf.Max(10.0f, bounds.Size.Y * 0.5f - padC);
						float txC = Mathf.Abs(dirC.X) > 1e-4f ? hxC / Mathf.Abs(dirC.X) : 1e6f;
						float tyC = Mathf.Abs(dirC.Y) > 1e-4f ? hyC / Mathf.Abs(dirC.Y) : 1e6f;
						Vector2 edgeC = center + dirC * Mathf.Min(txC, tyC);
						canvas.DrawCircle(edgeC, (esGrande ? 9.0f : 5.5f) * (1.1f + pulse * 0.3f), new Color(1.0f, 0.88f, 0.16f, 0.32f));
						if (fPoi != null)
						{
							DibujarTextoContraste(canvas, fPoi, edgeC + new Vector2(-4, 4), esGrande ? $"$ VENDER {distP}m" : "$", esGrande ? fsLbl : 11, colPoi, 3);
						}
					}
				}
			}
		}

		// 4B. Tanques T-72 (dorados) y Blindado Hostil (rojo pulsante) en La Coromoto
		// En partida VPS, el T-72 está escondido -> NO aparece en el radar hasta que alguien lo encuentre/ocupe o esté a < 28m
		bool ocultarT72Vps = _jugador != null && _jugador.EsPartidaVps;
		var tanques = _mundo.ObtenerTanques();
		if (tanques != null)
		{
			foreach (var t in tanques)
			{
				if (t == null || !IsInstanceValid(t) || t.Destruido) continue;
				if (ocultarT72Vps && !t.EsHostil && !t.Ocupado && t.GlobalPosition.DistanceTo(pPos) > 28.0f) continue;
				Vector2 tp = Xform(t.GlobalPosition.X, t.GlobalPosition.Z);
				if (!bounds.HasPoint(tp)) continue;
				Color colT = t.EsHostil
					? new Color(1.0f, 0.20f, 0.16f, 0.98f)
					: (t.Ocupado ? ColWhiteBright : new Color(1.0f, 0.84f, 0.24f, 0.98f));
				float rT = esGrande ? 6.5f : 4.5f;
				if (t.EsHostil)
				{
					canvas.DrawCircle(tp, rT * 2.1f + pulse * 2.0f, new Color(1.0f, 0.20f, 0.14f, 0.30f));
				}
				canvas.DrawRect(new Rect2(tp - new Vector2(rT + 1.4f, rT * 0.7f + 1.4f), new Vector2((rT + 1.4f) * 2.0f, (rT * 0.7f + 1.4f) * 2.0f)), ColOutlineSentinel, true);
				canvas.DrawRect(new Rect2(tp - new Vector2(rT, rT * 0.7f), new Vector2(rT * 2.0f, rT * 1.4f)), colT, true);
				if (esGrande && font != null && !t.Ocupado)
				{
					int distM = Mathf.RoundToInt(new Vector2(t.GlobalPosition.X - pPos.X, t.GlobalPosition.Z - pPos.Z).Length());
					string tag = t.EsHostil ? $"MBT HOSTIL ({distM}m)" : $"T-80BVM ({distM}m)";
					DibujarTextoContraste(canvas, font, tp + new Vector2(10, 4), tag, fsLbl, colT, 3);
				}
			}
		}

		// 4C. Motocicletas Urbanas en La Coromoto (íconos cian eléctrico)
		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			foreach (var m in motos)
			{
				if (m == null || !IsInstanceValid(m) || m.Destruida) continue;
				Vector2 mp = Xform(m.GlobalPosition.X, m.GlobalPosition.Z);
				if (!bounds.HasPoint(mp)) continue;
				Color colM = m.Ocupada ? ColWhiteBright : new Color(0.22f, 0.92f, 1.0f, 0.98f);
				float rM = esGrande ? 4.8f : 3.4f;
				canvas.DrawCircle(mp, rM + 1.4f, ColOutlineSentinel);
				canvas.DrawCircle(mp, rM, colM);
				if (esGrande && font != null && !m.Ocupada)
				{
					int distM = Mathf.RoundToInt(new Vector2(m.GlobalPosition.X - pPos.X, m.GlobalPosition.Z - pPos.Z).Length());
					DibujarTextoContraste(canvas, font, mp + new Vector2(9, 4), $"MOTO ({distM}m)", fsLbl, colM, 3);
				}
			}
		}

		// 4D. Autobús Único SECTOR ZERO LA COROMOTO — RUTA + POSICIÓN EN TIEMPO REAL SIEMPRE VISIBLE (dentro o fuera del rango!)
		var busSys = _mundo.Vehiculos?.Autobus;
		if (esGrande && AutobusSectorZero.PuntosRuta != null && AutobusSectorZero.PuntosRuta.Count >= 2)
		{
			var rutaSegs = new List<Vector2>(AutobusSectorZero.PuntosRuta.Count * 2);
			var ptsR = AutobusSectorZero.PuntosRuta;
			for (int i = 0; i < ptsR.Count; i++)
			{
				Vector2 aR = ptsR[i];
				Vector2 bR = ptsR[(i + 1) % ptsR.Count];
				AppendClippedSeg(rutaSegs, Xform(aR.X, aR.Y), Xform(bR.X, bR.Y), bounds);
			}
			if (rutaSegs.Count >= 2)
			{
				canvas.DrawMultiline(rutaSegs.ToArray(), new Color(1.0f, 0.80f, 0.16f, 0.36f), 2.4f);
			}
		}

		if (busSys?.Bus != null && IsInstanceValid(busSys.Bus))
		{
			Vector3 bp3 = busSys.Bus.GlobalPosition;
			Vector2 bp = Xform(bp3.X, bp3.Z);
			int distB = Mathf.RoundToInt(new Vector2(bp3.X - pPos.X, bp3.Z - pPos.Z).Length());
			bool destBus = busSys.Bus.Destruido;
			Color colBus = destBus
				? new Color(1.0f, 0.28f, 0.22f, 0.96f)
				: (busSys.Bus.OcupadoPorJugador
					? new Color(0.28f, 1.0f, 0.62f, 1.0f)
					: (busSys.EnHorarioServicio ? new Color(1.0f, 0.86f, 0.14f, 1.0f) : new Color(0.55f, 0.72f, 0.98f, 0.96f)));

			if (bounds.HasPoint(bp))
			{
				float rB = esGrande ? 7.6f : 5.2f;
				// Halo pulsante para localizar el autobús al instante en tiempo real
				if (!destBus)
				{
					canvas.DrawCircle(bp, rB * (1.85f + pulse * 0.55f), new Color(colBus.R, colBus.G, colBus.B, 0.24f));
				}
				canvas.DrawRect(new Rect2(bp.X - rB - 1.6f, bp.Y - rB - 1.6f, (rB + 1.6f) * 2.0f, (rB + 1.6f) * 2.0f), ColOutlineSentinel);
				canvas.DrawRect(new Rect2(bp.X - rB, bp.Y - rB, rB * 2.0f, rB * 2.0f), colBus);

				// Flecha direccional viva indicando hacia dónde avanza el autobús
				if (!destBus)
				{
					Vector3 fwdB = -busSys.Bus.GlobalTransform.Basis.Z;
					Vector2 fMap = new Vector2(fwdB.X * rotC - fwdB.Z * rotS, fwdB.X * rotS + fwdB.Z * rotC);
					if (fMap.LengthSquared() > 0.001f)
					{
						fMap = fMap.Normalized();
						Vector2 perp = new Vector2(-fMap.Y, fMap.X);
						Vector2 tip = bp + fMap * (rB + (esGrande ? 9.0f : 5.5f));
						Vector2 baseL = bp + fMap * (rB + 1.0f) - perp * (esGrande ? 4.5f : 3.0f);
						Vector2 baseR = bp + fMap * (rB + 1.0f) + perp * (esGrande ? 4.5f : 3.0f);
						canvas.DrawColoredPolygon(new[] { tip, baseL, baseR }, colBus);
					}
				}

				if (font != null)
				{
					string velTag = destBus ? "DESTRUIDO" : (busSys.EnParada ? "PARADA" : $"{busSys.VelocidadKmhActual:F0} km/h");
					string tagB = esGrande
						? $"BUS SECTOR ZERO ({distB}m · {velTag})"
						: "BUS";
					DibujarTextoContraste(canvas, font, bp + new Vector2(rB + 6, 4), tagB, esGrande ? fsLbl : Math.Max(9, fsLbl - 2), colBus, 3);
				}
			}
			else
			{
				// Fuera del rango visible -> fijar puntero direccional EN EL BORDE del mapa para ver su posición exacta en tiempo real!
				Vector2 dir = (bp - center);
				if (dir.LengthSquared() > 1.0f)
				{
					dir = dir.Normalized();
					float pad = esGrande ? 26.0f : 8.0f;
					float hx = Mathf.Max(10.0f, bounds.Size.X * 0.5f - pad);
					float hy = Mathf.Max(10.0f, bounds.Size.Y * 0.5f - pad);
					float tx = Mathf.Abs(dir.X) > 1e-4f ? hx / Mathf.Abs(dir.X) : 1e6f;
					float ty = Mathf.Abs(dir.Y) > 1e-4f ? hy / Mathf.Abs(dir.Y) : 1e6f;
					Vector2 edgePt = center + dir * Mathf.Min(tx, ty);
					Vector2 perp = new Vector2(-dir.Y, dir.X);
					float szArr = esGrande ? 11.5f : 6.0f;

					canvas.DrawCircle(edgePt, szArr * (1.25f + pulse * 0.35f), new Color(colBus.R, colBus.G, colBus.B, 0.25f));
					Vector2 tip = edgePt + dir * szArr;
					Vector2 b1 = edgePt - dir * (szArr * 0.65f) + perp * (szArr * 0.72f);
					Vector2 b2 = edgePt - dir * (szArr * 0.65f) - perp * (szArr * 0.72f);
					canvas.DrawColoredPolygon(new[] { tip + dir * 2.0f, b1 + perp * 1.8f, b2 - perp * 1.8f }, ColOutlineSentinel);
					canvas.DrawColoredPolygon(new[] { tip, b1, b2 }, colBus);

					if (esGrande && font != null)
					{
						string lblEdge = $"BUS {distB}m ({busSys.VelocidadKmhActual:F0} km/h)";
						Vector2 ts = font.GetStringSize(lblEdge, HorizontalAlignment.Left, -1, fsLbl);
						Vector2 txtPos = edgePt - dir * 16.0f - new Vector2(ts.X * 0.5f, -4.0f);
						txtPos.X = Mathf.Clamp(txtPos.X, bounds.Position.X + 8.0f, bounds.End.X - ts.X - 8.0f);
						txtPos.Y = Mathf.Clamp(txtPos.Y, bounds.Position.Y + 18.0f, bounds.End.Y - 12.0f);
						DibujarTextoContraste(canvas, font, txtPos, lblEdge, fsLbl, colBus, 3);
					}
				}
			}
		}

		// 5. NPCs autónomos (rojos vs azules) con halo pulsante
		int npcCount = 0;
		var npcs = _combate?.ObtenerEnemigosVivos();
		if (npcs != null)
		{
			foreach (var e in npcs)
			{
				if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
				npcCount++;
				Vector2 em = Xform(e.GlobalPosition.X, e.GlobalPosition.Z);
				if (!bounds.HasPoint(em)) continue;
				Color colCore = e.Bando == 0 ? ColEnemyRed : ColBandoBlue;
				Color colHalo = new Color(colCore.R, colCore.G, colCore.B, 0.28f);
				float r = esGrande ? 4.0f : 2.8f;
				canvas.DrawCircle(em, r * 2.1f + pulse * 1.4f, colHalo);
				canvas.DrawCircle(em, r + 1.2f, ColOutlineSentinel);
				canvas.DrawCircle(em, r, colCore);
			}
		}

		// 5B. Indicadores de Misión (Objetivo, Vehículo Aliado o Interferencia de Señal Perdida)
		if (SenalRadarPerdida)
		{
			float tMs = Time.GetTicksMsec() * 0.012f;
			for (int k = 0; k < 5; k++)
			{
				float yLine = bounds.Position.Y + ((tMs * 18.0f + k * 27.0f) % Mathf.Max(20.0f, bounds.Size.Y));
				canvas.DrawLine(new Vector2(bounds.Position.X, yLine), new Vector2(bounds.End.X, yLine), new Color(1.0f, 0.56f, 0.14f, 0.48f), 1.6f);
			}
			Font fS = ThemeDB.FallbackFont;
			if (fS != null)
			{
				string msgS = string.IsNullOrEmpty(TextoRadarMision) ? "SEÑAL PERDIDA" : TextoRadarMision;
				int fsS = esGrande ? Math.Max(13, fsLbl + 2) : 9;
				Vector2 tsS = fS.GetStringSize(msgS, HorizontalAlignment.Left, -1, fsS);
				DibujarTextoContraste(canvas, fS, new Vector2(center.X - tsS.X * 0.5f, bounds.Position.Y + (esGrande ? 68.0f : 26.0f)), msgS, fsS, new Color(1.0f, 0.68f, 0.20f, 0.98f), 3);
			}
		}
		else if (ObjetivoMisionPos.HasValue)
		{
			Vector3 oPos = ObjetivoMisionPos.Value;
			Vector2 op = Xform(oPos.X, oPos.Z);
			int distO = Mathf.RoundToInt(new Vector2(oPos.X - pPos.X, oPos.Z - pPos.Z).Length());
			if (bounds.HasPoint(op))
			{
				float rO = esGrande ? 8.0f : 5.2f;
				canvas.DrawCircle(op, rO * (1.8f + pulse * 0.8f), new Color(ObjetivoMisionColor.R, ObjetivoMisionColor.G, ObjetivoMisionColor.B, 0.30f));
				DibujarRombo(canvas, op, rO, ObjetivoMisionColor, true);
				if (font != null)
				{
					DibujarTextoContraste(canvas, font, op + new Vector2(rO + 6, 4), $"{ObjetivoMisionEtiqueta} ({distO}m)", fsLbl, ObjetivoMisionColor, 3);
				}
			}
			else
			{
				Vector2 dirO = (op - center);
				if (dirO.LengthSquared() > 1.0f)
				{
					dirO = dirO.Normalized();
					float padO = esGrande ? 24.0f : 8.0f;
					float hxO = Mathf.Max(10.0f, bounds.Size.X * 0.5f - padO);
					float hyO = Mathf.Max(10.0f, bounds.Size.Y * 0.5f - padO);
					float txO = Mathf.Abs(dirO.X) > 1e-4f ? hxO / Mathf.Abs(dirO.X) : 1e6f;
					float tyO = Mathf.Abs(dirO.Y) > 1e-4f ? hyO / Mathf.Abs(dirO.Y) : 1e6f;
					Vector2 edgeO = center + dirO * Mathf.Min(txO, tyO);
					Vector2 perpO = new Vector2(-dirO.Y, dirO.X);
					float szO = esGrande ? 12.0f : 6.8f;
					canvas.DrawCircle(edgeO, szO * (1.25f + pulse * 0.4f), new Color(ObjetivoMisionColor.R, ObjetivoMisionColor.G, ObjetivoMisionColor.B, 0.30f));
					Vector2 tipO = edgeO + dirO * szO;
					Vector2 b1O = edgeO - dirO * (szO * 0.65f) + perpO * (szO * 0.72f);
					Vector2 b2O = edgeO - dirO * (szO * 0.65f) - perpO * (szO * 0.72f);
					canvas.DrawColoredPolygon(new[] { tipO + dirO * 2.0f, b1O + perpO * 1.8f, b2O - perpO * 1.8f }, ColOutlineSentinel);
					canvas.DrawColoredPolygon(new[] { tipO, b1O, b2O }, ObjetivoMisionColor);
				}
			}
		}

		if (VehiculoAliadoMisionPos.HasValue)
		{
			Vector3 vPos = VehiculoAliadoMisionPos.Value;
			Vector2 vp = Xform(vPos.X, vPos.Z);
			Color colV = new Color(0.24f, 0.96f, 0.54f, 0.98f);
			if (bounds.HasPoint(vp))
			{
				DibujarRombo(canvas, vp, esGrande ? 6.5f : 4.2f, colV, true);
				if (font != null)
				{
					DibujarTextoContraste(canvas, font, vp + new Vector2(8, 4), VehiculoAliadoMisionEtiqueta, fsLbl, colV, 3);
				}
			}
		}

		// 6. Cono de visión FOV + flecha blanca neón del jugador en el centro
		float coneLen = esGrande ? 42.0f : 24.0f;
		float coneW = esGrande ? 22.0f : 12.0f;
		canvas.DrawColoredPolygon(new[]
		{
			center,
			center + new Vector2(-coneW, -coneLen),
			center + new Vector2(coneW, -coneLen)
		}, ColFovCone);

		float ps = esGrande ? 7.8f : 5.6f;
		float pso = ps + 1.8f;
		canvas.DrawColoredPolygon(new[]
		{
			center + new Vector2(0, -pso * 1.38f),
			center + new Vector2(pso * 0.90f, pso * 1.05f),
			center + new Vector2(0, pso * 0.48f),
			center + new Vector2(-pso * 0.90f, pso * 1.05f)
		}, ColOutlineSentinel);
		canvas.DrawColoredPolygon(new[]
		{
			center + new Vector2(0, -ps * 1.35f),
			center + new Vector2(ps * 0.85f, ps),
			center + new Vector2(0, ps * 0.45f),
			center + new Vector2(-ps * 0.85f, ps)
		}, ColWhiteBright);

		return npcCount;
	}

	private static void DibujarTextoContraste(Control canvas, Font font, Vector2 pos, string texto, int fontSize, Color col, int outlineSize = 3)
	{
		canvas.DrawStringOutline(font, pos, texto, HorizontalAlignment.Left, -1, fontSize, outlineSize, ColOutlineSentinel);
		canvas.DrawString(font, pos, texto, HorizontalAlignment.Left, -1, fontSize, col);
	}

	private static void DibujarRombo(Control canvas, Vector2 c, float r, Color col, bool relleno)
	{
		var pts = new[]
		{
			c + new Vector2(0, -r),
			c + new Vector2(r, 0),
			c + new Vector2(0, r),
			c + new Vector2(-r, 0),
			c + new Vector2(0, -r)
		};
		if (relleno)
		{
			float ro = r + 1.6f;
			canvas.DrawColoredPolygon(new[]
			{
				c + new Vector2(0, -ro),
				c + new Vector2(ro, 0),
				c + new Vector2(0, ro),
				c + new Vector2(-ro, 0)
			}, ColOutlineSentinel);
			canvas.DrawColoredPolygon(new[] { pts[0], pts[1], pts[2], pts[3] }, col);
		}
		else
		{
			canvas.DrawPolyline(pts, ColOutlineSentinel, 3.6f, true);
			canvas.DrawPolyline(pts, col, 1.8f, true);
		}
	}

	private static void DibujarBrujulaRotada(Control canvas, Vector2 center, Vector2 halfExt, float yaw, int fontSize)
	{
		Font font = ThemeDB.FallbackFont;
		if (font == null) return;

		(string lbl, float ang, Color col)[] dirs =
		{
			("N", -yaw, ColNorthAccent),
			("E", -yaw + Mathf.Pi * 0.5f, ColWhiteNeon),
			("S", -yaw + Mathf.Pi, ColWhiteNeon),
			("O", -yaw - Mathf.Pi * 0.5f, ColWhiteNeon)
		};

		foreach (var (lbl, ang, col) in dirs)
		{
			Vector2 d = new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang));
			float tx = Mathf.Abs(d.X) > 1e-4f ? halfExt.X / Mathf.Abs(d.X) : 1e6f;
			float ty = Mathf.Abs(d.Y) > 1e-4f ? halfExt.Y / Mathf.Abs(d.Y) : 1e6f;
			Vector2 pos = center + d * Mathf.Min(tx, ty);
			Vector2 ts = font.GetStringSize(lbl, HorizontalAlignment.Left, -1, fontSize);
			Vector2 drawPos = pos - ts * 0.5f + new Vector2(0, ts.Y * 0.72f);
			DibujarTextoContraste(canvas, font, drawPos, lbl, fontSize, col, fontSize >= 12 ? 3 : 2);
		}
	}

	private static string ObtenerEtiquetaRumbo(int deg)
	{
		if (deg >= 338 || deg < 23) return "N";
		if (deg < 68) return "NE";
		if (deg < 113) return "E";
		if (deg < 158) return "SE";
		if (deg < 203) return "S";
		if (deg < 248) return "SO";
		if (deg < 293) return "O";
		return "NO";
	}

	private static void AppendClippedSeg(List<Vector2> dst, Vector2 p0, Vector2 p1, Rect2 r)
	{
		float x0 = p0.X, y0 = p0.Y, x1 = p1.X, y1 = p1.Y;
		float dx = x1 - x0, dy = y1 - y0;
		float t0 = 0.0f, t1 = 1.0f;

		bool Clip(float p, float q)
		{
			if (Mathf.Abs(p) < 1e-6f) return q >= 0.0f;
			float t = q / p;
			if (p < 0.0f) { if (t > t1) return false; if (t > t0) t0 = t; }
			else { if (t < t0) return false; if (t < t1) t1 = t; }
			return true;
		}

		if (Clip(-dx, x0 - r.Position.X) &&
			Clip(dx, r.End.X - x0) &&
			Clip(-dy, y0 - r.Position.Y) &&
			Clip(dy, r.End.Y - y0))
		{
			dst.Add(new Vector2(x0 + t0 * dx, y0 + t0 * dy));
			dst.Add(new Vector2(x0 + t1 * dx, y0 + t1 * dy));
		}
	}
}

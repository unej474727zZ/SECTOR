using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Modo "General" / Transición Zoom de Satélite ([Z] PC / botón SAT en Android):
/// - Transición fluida cielo ↔ calle desde los ojos del jugador hasta vista táctica orbital sobre La Coromoto.
/// - Estética holográfica azulada, proyección en tiempo real de hostiles, snipers, POIs y posición propia.
/// - Permite ordenar Ataque Aéreo de Precisión ([Clic Izq]), Caída de Suministros ([Clic Der]) y Sonar ([X]),
///   más botón de regreso rápido ("▼ BAJAR A CALLE [Z]").
/// </summary>
public partial class ModoGeneralSatelite : Node3D
{
	private enum EstadoSat
	{
		Inactivo,
		Subiendo,
		Activo,
		Bajando
	}

	private sealed class AtaqueAereoPendiente
	{
		public Vector3 Objetivo;
		public MeshInstance3D AnilloAviso;
		public float TiempoRestante;
		public int BombasRestantes;
		public float IntervaloBomba;
	}

	private sealed class BombaAerea
	{
		public MeshInstance3D Nodo;
		public Vector3 Destino;
		public float Velocidad;
	}

	public bool EstaActivo => _estado != EstadoSat.Inactivo;
	public bool EnVistaSatelite => _estado == EstadoSat.Activo;
	public float CooldownAtaque => _cooldownAtaque;
	public float CooldownSuministro => _cooldownSuministro;

	private Mundo _mundo;
	private Jugador _jugador;
	private GestorCombate _combate;
	private GestorDestruccion _gestor;
	private SistemaTacticoMaracay _tactico;
	private bool _esMovil;

	private EstadoSat _estado = EstadoSat.Inactivo;
	private float _tTransicion = 0.0f;
	private const float DuracionSubida = 0.72f;
	private const float DuracionBajada = 0.58f;

	private Camera3D _camSatelite;
	private Camera3D _camAnterior;
	private Transform3D _xfOrigen;
	private Vector3 _focoXZ;
	private float _alturaOrbital = 128.0f;
	private Vector3 _puntoApuntado;
	private bool _tienePuntoApuntado = false;
	private string _calleApuntada = "";
	private Vector2 _posCursorMovil = Vector2.Zero;
	private bool _tieneCursorMovil = false;
	private readonly Dictionary<int, Vector2> _dedosSat = new();
	private float _prevPinchSat = -1.0f;

	private float _cooldownAtaque = 0.0f;
	private float _cooldownSuministro = 0.0f;
	private float _tiempoAnim = 0.0f;

	private CanvasLayer _capaUi;
	private ColorRect _overlayHolo;
	private ShaderMaterial _matHolo;
	private Control _hudSat;
	private HBoxContainer _barraComandos;
	private Button _btnBajar;
	private Button _btnAtaque;
	private Button _btnSuministro;
	private Button _btnSonarSat;

	private readonly List<AtaqueAereoPendiente> _ataques = new();
	private readonly List<BombaAerea> _bombas = new();

	public void Inicializar(Mundo mundo, Jugador jugador, GestorCombate combate, GestorDestruccion gestor, SistemaTacticoMaracay tactico)
	{
		_mundo = mundo;
		_jugador = jugador;
		_combate = combate;
		_gestor = gestor;
		_tactico = tactico;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();
		Name = "ModoGeneralSatelite";

		_camSatelite = new Camera3D
		{
			Name = "CamaraSateliteGeneral",
			Fov = 58.0f,
			Near = 0.5f,
			Far = 950.0f,
			Current = false
		};
		AddChild(_camSatelite);

		ConstruirUiSatelite();
	}

	private void ConstruirUiSatelite()
	{
		_capaUi = new CanvasLayer { Name = "CapaModoGeneral", Layer = 25, Visible = false };
		AddChild(_capaUi);

		_overlayHolo = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayHolo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		var sh = ResourceLoader.Load<Shader>("res://shaders/modo_general_holo.gdshader");
		if (sh != null)
		{
			_matHolo = new ShaderMaterial { Shader = sh };
			_matHolo.SetShaderParameter("intensidad", 0.0f);
			_overlayHolo.Material = _matHolo;
		}
		else
		{
			_overlayHolo.Color = new Color(0.06f, 0.36f, 0.62f, 0.14f);
		}
		_capaUi.AddChild(_overlayHolo);

		_hudSat = new Control { Name = "HudModoGeneral", MouseFilter = Control.MouseFilterEnum.Ignore };
		_hudSat.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_hudSat.Draw += DibujarHudSatelite;
		_capaUi.AddChild(_hudSat);

		// Barra inferior de comandos tácticos + botón de regreso rápido a la calle
		var barra = new HBoxContainer { Name = "BarraComandosSatelite", Alignment = BoxContainer.AlignmentMode.Center };
		_barraComandos = barra;
		barra.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		barra.GrowHorizontal = Control.GrowDirection.Both;
		barra.GrowVertical = Control.GrowDirection.Begin;
		barra.OffsetBottom = _esMovil ? -46 : -22;
		barra.AddThemeConstantOverride("separation", 12);

		_btnAtaque = CrearBotonSat(_esMovil ? "✦ ATAQUE AÉREO" : "✦ ATAQUE AÉREO [IZQ]", new Color(0.88f, 0.18f, 0.16f, 0.78f), new Color(1.0f, 0.45f, 0.40f, 0.95f));
		_btnAtaque.Pressed += () =>
		{
			if (_estado == EstadoSat.Activo) OrdenarAtaqueAereo(_tienePuntoApuntado ? _puntoApuntado : _focoXZ);
		};
		barra.AddChild(_btnAtaque);

		_btnSuministro = CrearBotonSat(_esMovil ? "✦ SUMINISTRO" : "✦ SUMINISTRO [DER]", new Color(0.12f, 0.68f, 0.36f, 0.78f), new Color(0.40f, 1.0f, 0.64f, 0.95f));
		_btnSuministro.Pressed += () =>
		{
			if (_estado == EstadoSat.Activo) OrdenarSuministro(_tienePuntoApuntado ? _puntoApuntado : _focoXZ);
		};
		barra.AddChild(_btnSuministro);

		_btnSonarSat = CrearBotonSat(_esMovil ? "◎ SONAR" : "◎ SONAR [X]", new Color(0.10f, 0.56f, 0.86f, 0.78f), new Color(0.42f, 0.92f, 1.0f, 0.95f));
		_btnSonarSat.Pressed += () =>
		{
			if (_estado == EstadoSat.Activo)
			{
				Vector3 pos = _tienePuntoApuntado ? _puntoApuntado : _focoXZ;
				_tactico?.ActivarPulsoSonar(pos, esSuperRadar: false);
			}
		};
		barra.AddChild(_btnSonarSat);

		_btnBajar = CrearBotonSat(_esMovil ? "▼ BAJAR A CALLE" : "▼ BAJAR A CALLE [ESC]", new Color(0.14f, 0.22f, 0.42f, 0.84f), new Color(0.62f, 0.86f, 1.0f, 0.95f));
		_btnBajar.Pressed += Desactivar;
		barra.AddChild(_btnBajar);

		_capaUi.AddChild(barra);
	}

	private Button CrearBotonSat(string texto, Color bg, Color borde)
	{
		var btn = new Button
		{
			Text = texto,
			CustomMinimumSize = new Vector2(_esMovil ? 190 : 185, _esMovil ? 58 : 42),
			FocusMode = Control.FocusModeEnum.None
		};
		btn.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 14);
		btn.AddThemeColorOverride("font_color", new Color(0.98f, 0.99f, 1.0f));
		var sb = new StyleBoxFlat
		{
			BgColor = bg,
			BorderColor = borde,
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14
		};
		var sbH = (StyleBoxFlat)sb.Duplicate();
		sbH.BgColor = new Color(bg.R, bg.G, bg.B, Mathf.Min(0.95f, bg.A + 0.18f));
		btn.AddThemeStyleboxOverride("normal", sb);
		btn.AddThemeStyleboxOverride("hover", sbH);
		btn.AddThemeStyleboxOverride("pressed", sbH);
		return btn;
	}

	public void Alternar()
	{
		if (_estado == EstadoSat.Inactivo || _estado == EstadoSat.Bajando) Activar();
		else Desactivar();
	}

	public void Activar()
	{
		if (_jugador == null || _jugador.EstaMuerto) return;
		if (_estado == EstadoSat.Subiendo || _estado == EstadoSat.Activo) return;

		_camAnterior = GetViewport()?.GetCamera3D();
		if (_camAnterior == null || _camAnterior == _camSatelite)
			_camAnterior = _jugador.GetNodeOrNull<Camera3D>("Camera3D");

		_xfOrigen = _camAnterior != null
			? _camAnterior.GlobalTransform
			: new Transform3D(Basis.Identity, _jugador.GlobalPosition + Vector3.Up * 1.6f);

		_focoXZ = new Vector3(_jugador.GlobalPosition.X, _mundo?.ObtenerAlturaSuelo(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z) ?? _jugador.GlobalPosition.Y, _jugador.GlobalPosition.Z);
		_alturaOrbital = 128.0f;
		_tTransicion = 0.0f;
		_estado = EstadoSat.Subiendo;

		_camSatelite.GlobalTransform = _xfOrigen;
		_camSatelite.Current = true;
		_capaUi.Visible = true;
		if (!_esMovil && _barraComandos != null)
		{
			float esc = GestorGraficosMaracay.FactorEscalaUiPc;
			_barraComandos.OffsetBottom = -Mathf.Round(22.0f * esc);
			_barraComandos.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(12.0f * esc)));
			Vector2 minBtn = new Vector2(Mathf.Round(185.0f * esc), Mathf.Round(42.0f * esc));
			int fsBtn = Math.Max(8, Mathf.RoundToInt(14.0f * esc));
			foreach (Button btn in new[] { _btnAtaque, _btnSuministro, _btnSonarSat, _btnBajar })
			{
				if (btn == null) continue;
				btn.CustomMinimumSize = minBtn;
				btn.AddThemeFontSizeOverride("font_size", fsBtn);
			}
		}
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;

		_dedosSat.Clear();
		_prevPinchSat = -1.0f;
		_posCursorMovil = GetViewport().GetVisibleRect().Size * 0.5f;
		_tieneCursorMovil = true;

		_gestor?.Audio?.ReproducirSateliteZoom(subir: true);
		_combate?.MostrarAlerta(_esMovil
			? "SATÉLITE ACTIVO — Arrastra para mover la mira | Pulsa ATAQUE AÉREO para disparar"
			: "SATÉLITE ACTIVO — [WASD] Mover | [Rueda] Zoom | [Izq] Ataque Aéreo | [Der] Suministro | [ESC/1-6] Bajar", 3.6f);
	}

	public void Desactivar()
	{
		if (_estado == EstadoSat.Inactivo || _estado == EstadoSat.Bajando) return;

		if (_camAnterior != null && IsInstanceValid(_camAnterior))
		{
			_xfOrigen = _camAnterior.GlobalTransform;
		}
		_tTransicion = 0.0f;
		_estado = EstadoSat.Bajando;
		_gestor?.Audio?.ReproducirSateliteZoom(subir: false);
	}

	/// <summary>
	/// Cierra la vista satelital de forma instantánea cuando el jugador muere (p. ej. bombardeo propio cercano)
	/// para que el panel de caída y botón START / [ESPACIO] aparezcan de inmediato sin quedar trabado.
	/// </summary>
	public void DesactivarInmediatoPorMuerte()
	{
		if (_estado == EstadoSat.Inactivo) return;
		_estado = EstadoSat.Inactivo;
		_tTransicion = 0.0f;
		_dedosSat.Clear();
		_prevPinchSat = -1.0f;
		if (_capaUi != null) _capaUi.Visible = false;
		if (_camSatelite != null) _camSatelite.Current = false;
		if (_camAnterior != null && IsInstanceValid(_camAnterior))
		{
			_camAnterior.Current = true;
		}
		else
		{
			var camJug = _jugador?.GetNodeOrNull<Camera3D>("Camera3D");
			if (camJug != null && IsInstanceValid(camJug)) camJug.Current = true;
		}
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	private Transform3D CalcularTransformOrbital()
	{
		// Vista cenital ligeramente inclinada (-72° pitch) para leer altura real de edificios y azoteas
		Vector3 posCam = new Vector3(_focoXZ.X, _focoXZ.Y + _alturaOrbital, _focoXZ.Z + _alturaOrbital * 0.30f);
		Vector3 look = new Vector3(_focoXZ.X, _focoXZ.Y, _focoXZ.Z);
		return Transform3D.Identity.LookingAt(look - posCam, Vector3.Up) with { Origin = posCam };
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_estado != EstadoSat.Activo) return;

		// En móvil el ratón emulado por tacto NO debe disparar jamás; solo el botón ATAQUE AÉREO dispara
		if (!_esMovil && @event is InputEventMouseButton mb && mb.Pressed)
		{
			if (mb.ButtonIndex == MouseButton.WheelUp)
			{
				_alturaOrbital = Mathf.Clamp(_alturaOrbital - 14.0f, 62.0f, 220.0f);
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.WheelDown)
			{
				_alturaOrbital = Mathf.Clamp(_alturaOrbital + 14.0f, 62.0f, 220.0f);
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.Left && _tienePuntoApuntado)
			{
				OrdenarAtaqueAereo(_puntoApuntado);
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.Right && _tienePuntoApuntado)
			{
				OrdenarSuministro(_puntoApuntado);
				GetViewport().SetInputAsHandled();
			}
		}
		else if (_esMovil && @event is InputEventScreenTouch st)
		{
			if (st.Pressed)
			{
				_dedosSat[st.Index] = st.Position;
				if (_dedosSat.Count == 2)
				{
					using var en = _dedosSat.Values.GetEnumerator();
					en.MoveNext(); Vector2 p0 = en.Current;
					en.MoveNext(); Vector2 p1 = en.Current;
					_prevPinchSat = p0.DistanceTo(p1);
				}
			}
			else
			{
				_dedosSat.Remove(st.Index);
				if (_dedosSat.Count < 2) _prevPinchSat = -1.0f;
			}
		}
		else if (_esMovil && @event is InputEventScreenDrag sd)
		{
			_dedosSat[sd.Index] = sd.Position;
			if (_dedosSat.Count >= 2)
			{
				using var en = _dedosSat.Values.GetEnumerator();
				en.MoveNext(); Vector2 p0 = en.Current;
				en.MoveNext(); Vector2 p1 = en.Current;
				float dist = p0.DistanceTo(p1);
				if (_prevPinchSat > 0.0f)
				{
					_alturaOrbital = Mathf.Clamp(_alturaOrbital - (dist - _prevPinchSat) * 0.25f, 62.0f, 220.0f);
				}
				_prevPinchSat = dist;
			}
			else
			{
				// Dirección natural de desplazamiento de la mira: adelante (arriba) mueve hacia adelante (-Z), derecha hacia +X
				float factor = _alturaOrbital * 0.0024f;
				_focoXZ.X = Mathf.Clamp(_focoXZ.X + sd.Relative.X * factor, -610.0f, 760.0f);
				_focoXZ.Z = Mathf.Clamp(_focoXZ.Z + sd.Relative.Y * factor, -540.0f, 600.0f);
			}
			_posCursorMovil = GetViewport().GetVisibleRect().Size * 0.5f;
			_tieneCursorMovil = true;
		}
	}

	public bool OrdenarAtaqueAereo(Vector3 objetivo)
	{
		if (_cooldownAtaque > 0.01f)
		{
			_combate?.MostrarAlerta($"ATAQUE AÉREO RECARGANDO ({_cooldownAtaque:F1} s)", 1.3f);
			return false;
		}

		_cooldownAtaque = (_jugador != null && _jugador.ModoSandbox) ? 2.5f : 10.0f;

		var anillo = new MeshInstance3D
		{
			Name = "ObjetivoAtaqueAereo",
			Mesh = new TorusMesh { InnerRadius = 5.4f, OuterRadius = 6.2f, Rings = 24, RingSegments = 6 },
			Position = objetivo + Vector3.Up * 0.45f,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.16f, 0.14f, 0.88f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			}
		};
		AddChild(anillo);

		_ataques.Add(new AtaqueAereoPendiente
		{
			Objetivo = objetivo,
			AnilloAviso = anillo,
			TiempoRestante = 1.05f,
			BombasRestantes = 3,
			IntervaloBomba = 0.0f
		});

		_gestor?.Audio?.ReproducirAtaqueAereo();
		RedMultijugador.Instancia?.NotificarAtaqueSatelite(objetivo);
		string calle = _mundo?.ObtenerCalleCercana(objetivo, 45.0f) ?? "La Coromoto";
		_combate?.MostrarAlerta($"⚠ ATAQUE AÉREO EN CAMINO sobre {calle} — ¡Impacto inminente!", 2.8f);
		return true;
	}

	/// <summary>
	/// Recibe un bombardeo satelital ordenado por otro jugador en red: las bombas caen con física real
	/// y pueden sorprender a cualquiera que esté en la zona de impacto sin cubrirse.
	/// </summary>
	public void RecibirAtaqueAereoRemoto(Vector3 objetivo, string atacante)
	{
		var anillo = new MeshInstance3D
		{
			Name = "ObjetivoAtaqueAereoRemoto",
			Mesh = new TorusMesh { InnerRadius = 5.4f, OuterRadius = 6.2f, Rings = 24, RingSegments = 6 },
			Position = objetivo + Vector3.Up * 0.45f,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.16f, 0.14f, 0.88f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			}
		};
		AddChild(anillo);

		_ataques.Add(new AtaqueAereoPendiente
		{
			Objetivo = objetivo,
			AnilloAviso = anillo,
			TiempoRestante = 1.05f,
			BombasRestantes = 3,
			IntervaloBomba = 0.0f
		});

		_gestor?.Audio?.ReproducirAtaqueAereo();
		if (_jugador != null && _jugador.GlobalPosition.DistanceTo(objetivo) < 42.0f)
		{
			_combate?.MostrarAlerta($"🛰 ¡ALERTA! BOMBARDEO SATELITAL DE {atacante} CERCA DE TI — ¡CORRE O CÚBRETE!", 3.2f);
		}
	}

	public bool OrdenarSuministro(Vector3 objetivo)
	{
		if (_cooldownSuministro > 0.01f)
		{
			_combate?.MostrarAlerta($"SUMINISTRO RECARGANDO ({_cooldownSuministro:F1} s)", 1.3f);
			return false;
		}
		_cooldownSuministro = (_jugador != null && _jugador.ModoSandbox) ? 3.0f : 12.0f;
		_tactico?.LanzarCajaSuministroAerea(objetivo);
		return true;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_tiempoAnim += dt;
		if (_cooldownAtaque > 0.0f) _cooldownAtaque = Mathf.Max(0.0f, _cooldownAtaque - dt);
		if (_cooldownSuministro > 0.0f) _cooldownSuministro = Mathf.Max(0.0f, _cooldownSuministro - dt);

		ActualizarAtaquesYBombas(dt);

		if (_estado == EstadoSat.Inactivo) return;

		if (_matHolo != null)
		{
			_matHolo.SetShaderParameter("tiempo", _tiempoAnim);
		}

		if (_estado == EstadoSat.Subiendo)
		{
			_tTransicion = Mathf.Min(1.0f, _tTransicion + dt / DuracionSubida);
			float s = _tTransicion * _tTransicion * (3.0f - 2.0f * _tTransicion);
			Transform3D destino = CalcularTransformOrbital();
			_camSatelite.GlobalTransform = _xfOrigen.InterpolateWith(destino, s);
			_camSatelite.Fov = Mathf.Lerp(75.0f, 58.0f, s);
			_matHolo?.SetShaderParameter("intensidad", s);

			if (_tTransicion >= 1.0f)
			{
				_estado = EstadoSat.Activo;
			}
		}
		else if (_estado == EstadoSat.Bajando)
		{
			_tTransicion = Mathf.Min(1.0f, _tTransicion + dt / DuracionBajada);
			float s = _tTransicion * _tTransicion * (3.0f - 2.0f * _tTransicion);
			Transform3D origenOrb = CalcularTransformOrbital();
			_camSatelite.GlobalTransform = origenOrb.InterpolateWith(_xfOrigen, s);
			_camSatelite.Fov = Mathf.Lerp(58.0f, 75.0f, s);
			_matHolo?.SetShaderParameter("intensidad", 1.0f - s);

			if (_tTransicion >= 1.0f)
			{
				_estado = EstadoSat.Inactivo;
				_capaUi.Visible = false;
				_camSatelite.Current = false;
				if (_camAnterior != null && IsInstanceValid(_camAnterior))
					_camAnterior.Current = true;
				if (!_esMovil && (_jugador == null || !_jugador.EstaMuerto))
					Input.MouseMode = Input.MouseModeEnum.Captured;
				return;
			}
		}
		else if (_estado == EstadoSat.Activo)
		{
			// Navegación fluida sobre La Coromoto con WASD o flechas
			Vector2 pan = Input.GetVector("mover_izquierda", "mover_derecha", "mover_adelante", "mover_atras");
			if (pan.LengthSquared() < 0.01f)
			{
				pan = new Vector2(Input.GetAxis("cam_izquierda", "cam_derecha"), Input.GetAxis("cam_arriba", "cam_abajo"));
			}
			float velPan = _alturaOrbital * 0.95f * (Input.IsActionPressed("correr") ? 1.8f : 1.0f);
			_focoXZ.X = Mathf.Clamp(_focoXZ.X + pan.X * velPan * dt, -610.0f, 760.0f);
			_focoXZ.Z = Mathf.Clamp(_focoXZ.Z + pan.Y * velPan * dt, -540.0f, 600.0f);
			_focoXZ.Y = _mundo != null ? _mundo.ObtenerAlturaSuelo(_focoXZ.X, _focoXZ.Z) : _focoXZ.Y;

			if (Input.IsActionPressed("dron_subir")) _alturaOrbital = Mathf.Clamp(_alturaOrbital + 85.0f * dt, 62.0f, 220.0f);
			if (Input.IsActionPressed("dron_bajar")) _alturaOrbital = Mathf.Clamp(_alturaOrbital - 85.0f * dt, 62.0f, 220.0f);

			_camSatelite.GlobalTransform = CalcularTransformOrbital();
			ActualizarPuntoApuntado();

			// Actualizar texto de botones con cooldowns en vivo
			if (_btnAtaque != null)
				_btnAtaque.Text = _cooldownAtaque > 0.05f ? $"ATAQUE ({_cooldownAtaque:F0}s)" : (_esMovil ? "✦ ATAQUE AÉREO" : "✦ ATAQUE AÉREO [IZQ]");
			if (_btnSuministro != null)
				_btnSuministro.Text = _cooldownSuministro > 0.05f ? $"SUMINISTRO ({_cooldownSuministro:F0}s)" : (_esMovil ? "✦ SUMINISTRO" : "✦ SUMINISTRO [DER]");
			if (_btnSonarSat != null && _tactico != null)
				_btnSonarSat.Text = _tactico.CooldownSonar > 0.05f ? $"SONAR ({_tactico.CooldownSonar:F0}s)" : (_esMovil ? "◎ SONAR" : "◎ SONAR [X]");
		}

		_hudSat?.QueueRedraw();
	}

	private void ActualizarPuntoApuntado()
	{
		Vector2 vp = GetViewport().GetVisibleRect().Size;
		Vector2 screenPos = _esMovil ? (_tieneCursorMovil ? _posCursorMovil : vp * 0.5f) : GetViewport().GetMousePosition();
		Vector3 rayOri = _camSatelite.ProjectRayOrigin(screenPos);
		Vector3 rayDir = _camSatelite.ProjectRayNormal(screenPos);

		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(rayOri, rayOri + rayDir * 600.0f);
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				_puntoApuntado = hit["position"].AsVector3();
				_tienePuntoApuntado = true;
				_calleApuntada = _mundo?.ObtenerCalleCercana(_puntoApuntado, 42.0f) ?? "La Coromoto";
				return;
			}
		}

		// Fallback plano horizontal
		if (Mathf.Abs(rayDir.Y) > 0.01f)
		{
			float t = (_focoXZ.Y - rayOri.Y) / rayDir.Y;
			if (t > 1.0f && t < 600.0f)
			{
				_puntoApuntado = rayOri + rayDir * t;
				_tienePuntoApuntado = true;
				_calleApuntada = _mundo?.ObtenerCalleCercana(_puntoApuntado, 42.0f) ?? "La Coromoto";
				return;
			}
		}
		_tienePuntoApuntado = false;
	}

	private void ActualizarAtaquesYBombas(float dt)
	{
		for (int i = _ataques.Count - 1; i >= 0; i--)
		{
			var a = _ataques[i];
			if (a.AnilloAviso != null && IsInstanceValid(a.AnilloAviso))
			{
				float s = 0.92f + 0.12f * Mathf.Sin(_tiempoAnim * 14.0f);
				a.AnilloAviso.Scale = new Vector3(s, 1.0f, s);
			}

			if (a.TiempoRestante > 0.0f)
			{
				a.TiempoRestante -= dt;
				continue;
			}

			a.IntervaloBomba -= dt;
			if (a.IntervaloBomba <= 0.0f && a.BombasRestantes > 0)
			{
				a.BombasRestantes--;
				a.IntervaloBomba = 0.28f;
				Vector3 off = a.BombasRestantes == 2
					? Vector3.Zero
					: new Vector3((float)GD.RandRange(-5.5, 5.5), 0.0f, (float)GD.RandRange(-5.5, 5.5));
				Vector3 dest = a.Objetivo + off;
				SpawnBombaAerea(dest);
			}

			if (a.BombasRestantes <= 0)
			{
				if (a.AnilloAviso != null && IsInstanceValid(a.AnilloAviso)) a.AnilloAviso.QueueFree();
				_ataques.RemoveAt(i);
			}
		}

		for (int i = _bombas.Count - 1; i >= 0; i--)
		{
			var b = _bombas[i];
			if (b.Nodo == null || !IsInstanceValid(b.Nodo))
			{
				_bombas.RemoveAt(i);
				continue;
			}

			b.Velocidad += 55.0f * dt;
			Vector3 pos = b.Nodo.GlobalPosition;
			pos.Y -= b.Velocidad * dt;
			b.Nodo.GlobalPosition = pos;

			if (pos.Y <= b.Destino.Y + 0.4f)
			{
				b.Nodo.QueueFree();
				_bombas.RemoveAt(i);
				_combate?.DesatarCaos("bombardeo satelital");
				_gestor?.DetonarExplosion(b.Destino + Vector3.Up * 0.6f, radio: 15.5f, danoMax: 340.0f, fuerzaImpulso: 26.0f, GestorDestruccion.OrigenExplosion.AtaqueSatelite);
			}
		}
	}

	private void SpawnBombaAerea(Vector3 destino)
	{
		var nodo = new MeshInstance3D
		{
			Name = "BombaAereaPrecision",
			Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.28f, Height = 2.2f, RadialSegments = 6 },
			Position = destino + Vector3.Up * 115.0f,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.56f, 0.14f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			}
		};
		AddChild(nodo);
		_bombas.Add(new BombaAerea { Nodo = nodo, Destino = destino, Velocidad = 78.0f });
		_gestor?.Audio?.ReproducirLanzamientoProyectilSatelite();
	}

	private void DibujarHudSatelite()
	{
		if (_estado == EstadoSat.Inactivo || _camSatelite == null) return;
		Font font = ThemeDB.FallbackFont;
		if (font == null) return;

		Vector2 vp = GetViewport().GetVisibleRect().Size;
		float esc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		int fs = _esMovil ? 17 : Math.Max(8, Mathf.RoundToInt(13.0f * esc));
		int fsHdr = _esMovil ? 19 : Math.Max(9, Mathf.RoundToInt(15.0f * esc));

		// Encabezado orbital superior
		string hdr = $"SATÉLITE TÁCTICO · LA COROMOTO  |  ALT: {_alturaOrbital:F0} m  |  OBJETIVO: {(_tienePuntoApuntado ? _calleApuntada : "—")}";
		Vector2 ts = font.GetStringSize(hdr, HorizontalAlignment.Left, -1, fsHdr);
		float padHdrX = 16.0f * esc;
		float padHdrY = 14.0f * esc;
		Rect2 rHdr = new Rect2((vp.X - ts.X) * 0.5f - padHdrX, 14.0f * esc, ts.X + padHdrX * 2.0f, ts.Y + padHdrY);
		_hudSat.DrawRect(rHdr, new Color(0.02f, 0.10f, 0.20f, 0.72f), true);
		_hudSat.DrawRect(rHdr, new Color(0.32f, 0.88f, 1.0f, 0.75f), false, Mathf.Max(1.0f, 1.6f * esc));
		_hudSat.DrawString(font, new Vector2(rHdr.Position.X + padHdrX, rHdr.Position.Y + ts.Y + 3.0f * esc), hdr, HorizontalAlignment.Left, -1, fsHdr, new Color(0.76f, 0.96f, 1.0f));

		// Proyectar tu posición actual en la calle
		if (_jugador != null)
		{
			DibujarMarcadorOrbital(font, _jugador.GlobalPosition + Vector3.Up * 2.0f, "★ TU POSICIÓN", new Color(0.28f, 1.0f, 0.56f), 7.5f, fs, esc);
		}

		// Proyectar POIs interactivos
		if (_tactico != null)
		{
			foreach (var p in _tactico.ObtenerPois())
			{
				Color col = p.Tipo switch
				{
					SistemaTacticoMaracay.TipoPoi.Medico => new Color(0.22f, 0.98f, 0.50f),
					SistemaTacticoMaracay.TipoPoi.TallerMecanico => new Color(0.22f, 0.86f, 1.0f),
					SistemaTacticoMaracay.TipoPoi.AntenaSuperRadar => new Color(0.76f, 0.52f, 1.0f),
					_ => new Color(1.0f, 0.84f, 0.24f)
				};
				string pref = p.Tipo switch
				{
					SistemaTacticoMaracay.TipoPoi.Medico => "✚ ",
					SistemaTacticoMaracay.TipoPoi.TallerMecanico => "🔧 ",
					SistemaTacticoMaracay.TipoPoi.AntenaSuperRadar => "◎ ",
					_ => "✦ "
				};
				string est = p.Cooldown > 0.05f ? $" ({p.Cooldown:F0}s)" : "";
				DibujarMarcadorOrbital(font, p.Posicion + Vector3.Up * 2.0f, $"{pref}{p.NombreCorto}{est}", col, 5.5f, Math.Max(7, fs - 1), esc);
			}
		}

		// Proyectar todos los hostiles y snipers en azoteas sobre la maqueta 3D
		if (_combate != null)
		{
			foreach (var e in _combate.ObtenerEnemigosVivos())
			{
				if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
				Color colE = e.EsSniper
					? new Color(1.0f, 0.34f, 0.90f)
					: (e.Bando == 0 ? new Color(1.0f, 0.24f, 0.20f) : new Color(0.28f, 0.78f, 1.0f));
				string lblE = e.EsSniper ? "▲ SNIPER (AZOTEA)" : (e.EsPesado ? "◆ PESADO" : "● HOSTIL");
				DibujarMarcadorOrbital(font, e.GlobalPosition + Vector3.Up * 2.0f, lblE, colE, e.EsSniper ? 6.5f : 4.5f, Math.Max(7, fs - 1), esc);
			}
		}

		// Puntos cardinales en bordes (cámara orbital orientada estrictamente al Norte -Z) + rosa de los vientos táctica
		DibujarBrujulaSatelite(font, vp, rHdr.End.Y, esc);

		// Retícula orbital sobre el punto apuntado del suelo
		if (_estado == EstadoSat.Activo && _tienePuntoApuntado && !_camSatelite.IsPositionBehind(_puntoApuntado))
		{
			Vector2 sp = _camSatelite.UnprojectPosition(_puntoApuntado);
			float r = (22.0f + 3.0f * Mathf.Sin(_tiempoAnim * 6.0f)) * esc;
			Color colAim = new Color(1.0f, 0.38f, 0.26f, 0.92f);
			float gRet = Mathf.Max(1.1f, 1.8f * esc);
			float arm = 8.0f * esc;
			float gap = 6.0f * esc;
			_hudSat.DrawArc(sp, r, 0, Mathf.Tau, 32, colAim, Mathf.Max(1.2f, 2.0f * esc));
			_hudSat.DrawLine(sp + new Vector2(-r - arm, 0), sp + new Vector2(-gap, 0), colAim, gRet);
			_hudSat.DrawLine(sp + new Vector2(gap, 0), sp + new Vector2(r + arm, 0), colAim, gRet);
			_hudSat.DrawLine(sp + new Vector2(0, -r - arm), sp + new Vector2(0, -gap), colAim, gRet);
			_hudSat.DrawLine(sp + new Vector2(0, gap), sp + new Vector2(0, r + arm), colAim, gRet);
		}
	}

	private void DibujarBrujulaSatelite(Font font, Vector2 vp, float hdrBottomY, float esc)
	{
		int fsEdge = _esMovil ? 22 : Math.Max(11, Mathf.RoundToInt(17.0f * esc));
		float pad = (_esMovil ? 10.0f : 7.0f) * esc;
		Color bgEdge = new Color(0.02f, 0.09f, 0.18f, 0.78f);
		Color brdCyan = new Color(0.32f, 0.88f, 1.0f, 0.80f);
		Color colNorte = new Color(1.0f, 0.86f, 0.28f);
		Color colCard = new Color(0.84f, 0.97f, 1.0f);

		void DibujarBadgeEdge(string txt, Vector2 center, bool esNorte)
		{
			Vector2 sz = font.GetStringSize(txt, HorizontalAlignment.Left, -1, fsEdge);
			float w = Mathf.Max(sz.X + pad * 2.0f, sz.Y + pad * 1.4f);
			float h = sz.Y + pad * 1.1f;
			Rect2 r = new Rect2(center.X - w * 0.5f, center.Y - h * 0.5f, w, h);
			_hudSat.DrawRect(r, bgEdge, true);
			_hudSat.DrawRect(r, esNorte ? colNorte : brdCyan, false, Mathf.Max(1.2f, 1.6f * esc));
			Vector2 pTxt = new Vector2(center.X - sz.X * 0.5f, center.Y + sz.Y * 0.34f);
			_hudSat.DrawString(font, pTxt + new Vector2(1.0f, 1.0f), txt, HorizontalAlignment.Left, -1, fsEdge, new Color(0, 0, 0, 0.85f));
			_hudSat.DrawString(font, pTxt, txt, HorizontalAlignment.Left, -1, fsEdge, esNorte ? colNorte : colCard);
		}

		float yBotBarra = _esMovil ? (vp.Y - 132.0f) : (vp.Y - Mathf.Round(96.0f * esc));
		DibujarBadgeEdge("N", new Vector2(vp.X * 0.5f, hdrBottomY + (_esMovil ? 26.0f : 20.0f * esc)), true);
		DibujarBadgeEdge("S", new Vector2(vp.X * 0.5f, yBotBarra), false);
		DibujarBadgeEdge("O", new Vector2(_esMovil ? 32.0f : 26.0f * esc, vp.Y * 0.5f), false);
		DibujarBadgeEdge("E", new Vector2(vp.X - (_esMovil ? 32.0f : 26.0f * esc), vp.Y * 0.5f), false);

		// Rosa de los vientos compacta en esquina superior derecha (N/NE/E/SE/S/SO/O/NO)
		float rRosa = (_esMovil ? 42.0f : 34.0f) * esc;
		Vector2 cRosa = new Vector2(vp.X - rRosa - (_esMovil ? 24.0f : 20.0f * esc), rRosa + (_esMovil ? 26.0f : 20.0f * esc));
		_hudSat.DrawCircle(cRosa, rRosa + 4.0f * esc, new Color(0.02f, 0.08f, 0.16f, 0.74f));
		_hudSat.DrawArc(cRosa, rRosa + 4.0f * esc, 0.0f, Mathf.Tau, 32, brdCyan, Mathf.Max(1.2f, 1.5f * esc));
		_hudSat.DrawLine(cRosa + new Vector2(-rRosa * 0.55f, 0), cRosa + new Vector2(rRosa * 0.55f, 0), new Color(0.32f, 0.88f, 1.0f, 0.55f), 1.2f);
		_hudSat.DrawLine(cRosa + new Vector2(0, -rRosa * 0.55f), cRosa + new Vector2(0, rRosa * 0.55f), new Color(0.32f, 0.88f, 1.0f, 0.55f), 1.2f);

		// Flecha dorada apuntando al Norte
		_hudSat.DrawColoredPolygon(new[]
		{
			cRosa + new Vector2(0, -rRosa * 0.62f),
			cRosa + new Vector2(-5.5f * esc, 2.0f * esc),
			cRosa + new Vector2(5.5f * esc, 2.0f * esc)
		}, colNorte);
		_hudSat.DrawColoredPolygon(new[]
		{
			cRosa + new Vector2(0, rRosa * 0.44f),
			cRosa + new Vector2(-4.5f * esc, 2.0f * esc),
			cRosa + new Vector2(4.5f * esc, 2.0f * esc)
		}, new Color(0.40f, 0.72f, 0.90f, 0.82f));

		int fsR = _esMovil ? 13 : Math.Max(8, Mathf.RoundToInt(11.0f * esc));
		int fsSubR = _esMovil ? 10 : Math.Max(7, Mathf.RoundToInt(8.5f * esc));
		(string lbl, float deg, bool ppal)[] dirs =
		{
			("N", 0f, true), ("NE", 45f, false), ("E", 90f, true), ("SE", 135f, false),
			("S", 180f, true), ("SO", 225f, false), ("O", 270f, true), ("NO", 315f, false)
		};
		foreach (var d in dirs)
		{
			float rad = Mathf.DegToRad(d.deg);
			float dist = d.ppal ? rRosa * 0.80f : rRosa * 0.84f;
			Vector2 p = cRosa + new Vector2(Mathf.Sin(rad) * dist, -Mathf.Cos(rad) * dist);
			int fSz = d.ppal ? fsR : fsSubR;
			Vector2 sz = font.GetStringSize(d.lbl, HorizontalAlignment.Left, -1, fSz);
			Color col = d.deg == 0f ? colNorte : (d.ppal ? colCard : new Color(0.55f, 0.88f, 0.98f, 0.80f));
			_hudSat.DrawString(font, new Vector2(p.X - sz.X * 0.5f, p.Y + sz.Y * 0.32f), d.lbl, HorizontalAlignment.Left, -1, fSz, col);
		}
	}

	private void DibujarMarcadorOrbital(Font font, Vector3 worldPos, string texto, Color col, float radio, int fontSize, float esc = 1.0f)
	{
		if (_camSatelite.IsPositionBehind(worldPos)) return;
		Vector2 sp = _camSatelite.UnprojectPosition(worldPos);
		Vector2 vp = GetViewport().GetVisibleRect().Size;
		float mX = 20.0f * esc, mTop = 45.0f * esc, mBot = 85.0f * esc;
		if (sp.X < mX || sp.X > vp.X - mX || sp.Y < mTop || sp.Y > vp.Y - mBot) return;

		float rEsc = radio * esc;
		_hudSat.DrawCircle(sp, rEsc, col);
		_hudSat.DrawArc(sp, rEsc + 3.0f * esc, 0, Mathf.Tau, 18, new Color(col.R, col.G, col.B, 0.55f), Mathf.Max(1.0f, 1.4f * esc));
		Vector2 posTxt = sp + new Vector2(rEsc + 7.0f * esc, 4.0f * esc);
		float sh = Mathf.Max(0.8f, 1.2f * esc);
		_hudSat.DrawString(font, posTxt + new Vector2(sh, sh), texto, HorizontalAlignment.Left, -1, fontSize, new Color(0, 0, 0, 0.85f));
		_hudSat.DrawString(font, posTxt, texto, HorizontalAlignment.Left, -1, fontSize, col);
	}
}

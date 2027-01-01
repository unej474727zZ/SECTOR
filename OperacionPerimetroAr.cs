using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// SIDE QUEST EN MODO AR: "OPERACIÓN PERÍMETRO REAL"
/// Jugable tanto SENTADO (táctil híbrido + giroscopio) como DE PIE sobre la cámara real del Moto G15 o PC.
///
/// DISEÑO VISUAL MODERNO SIN CUADROS NI LETREROS GROTESCOS:
/// - Cero Label3D gigantes sobre los enemigos, baliza, portal, generadores o cajas.
/// - HUD completamente suelto, sin fondos ni cuadros negros: telemetría flotante animada con puntos de fase pulsantes,
///   barra segmentada luminosa de Baliza, contador de combo/puntaje con animación pop y marcadores rombo/flecha dinámicos 3D→2D.
/// </summary>
public partial class OperacionPerimetroAr : Node3D
{
	public enum EstadoMisionAr
	{
		Inactiva = 0,
		Fase1Brecha = 1,
		Fase2Enjambre = 2,
		Fase3AsaltoAereo = 3,
		Fase4JefeNodriza = 4,
		SecuenciaVictoria = 5,
		Resultados = 6,
		Derrota = 7,
	}

	public partial class CajaSuministroAr : StaticBody3D
	{
		public bool Recogida { get; private set; } = false;
		public event Action<CajaSuministroAr, Vector3> AlAbrir;

		private float _ySuelo;
		private float _fase;
		private Node3D _paracaidas;
		private Node3D _cajaVisual;
		private bool _aterrizada = false;

		public void Inicializar(Vector3 posInicio, float ySuelo)
		{
			Name = "CajaSuministroAr";
			_ySuelo = ySuelo;
			_fase = (float)GD.RandRange(0.0, Mathf.Tau);
			CollisionLayer = 1;
			CollisionMask = 0;
			GlobalPosition = posInicio;

			AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(0.95f, 0.95f, 0.95f) },
				Position = new Vector3(0.0f, 0.35f, 0.0f),
			});

			_cajaVisual = new Node3D();
			AddChild(_cajaVisual);

			var matCaja = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.62f, 0.34f), Metallic = 0.35f, Roughness = 0.40f };
			var matFranja = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.88f, 0.24f) };
			_cajaVisual.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.64f, 0.48f, 0.64f) }, Position = new Vector3(0.0f, 0.26f, 0.0f), MaterialOverride = matCaja, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			_cajaVisual.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.08f, 0.68f) }, Position = new Vector3(0.0f, 0.26f, 0.0f), MaterialOverride = matFranja, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			_cajaVisual.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.50f, OuterRadius = 0.57f, Rings = 14, RingSegments = 6 },
				Position = new Vector3(0.0f, 0.06f, 0.0f),
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.32f, 1.0f, 0.58f, 0.82f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			_paracaidas = new Node3D { Position = new Vector3(0.0f, 1.45f, 0.0f) };
			AddChild(_paracaidas);
			var matTela = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.92f, 0.82f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
			_paracaidas.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.92f, Height = 0.80f, RadialSegments = 10, Rings = 5, IsHemisphere = true }, Position = new Vector3(0.0f, 0.25f, 0.0f), MaterialOverride = matTela, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			var matCuerda = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.85f, 0.88f, 0.92f) };
			Vector3[] esquinas = { new(-0.28f, 0, -0.28f), new(0.28f, 0, -0.28f), new(-0.28f, 0, 0.28f), new(0.28f, 0, 0.28f) };
			foreach (var e in esquinas)
			{
				_paracaidas.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(0.02f, 1.15f, 0.02f) },
					Position = new Vector3(e.X * 1.45f, -0.35f, e.Z * 1.45f),
					RotationDegrees = new Vector3(e.Z * 32.0f, 0.0f, -e.X * 32.0f),
					MaterialOverride = matCuerda,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}
		}

		public bool Abrir(Vector3? posImpacto = null)
		{
			if (Recogida) return false;
			Recogida = true;
			AlAbrir?.Invoke(this, posImpacto ?? (GlobalPosition + Vector3.Up * 0.45f));
			QueueFree();
			return true;
		}

		public override void _Process(double delta)
		{
			if (Recogida) return;
			float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
			_fase += dt * 2.2f;
			if (!_aterrizada)
			{
				Vector3 p = GlobalPosition;
				p.Y -= 1.55f * dt;
				p.X += Mathf.Sin(_fase) * 0.22f * dt;
				p.Z += Mathf.Cos(_fase * 0.85f) * 0.22f * dt;
				if (p.Y <= _ySuelo + 0.05f)
				{
					p.Y = _ySuelo + 0.05f;
					_aterrizada = true;
					if (_paracaidas != null) _paracaidas.Visible = false;
				}
				GlobalPosition = p;
			}
			if (_cajaVisual != null) _cajaVisual.RotateY(dt * 1.4f);
		}
	}

	public partial class GeneradorEscudoAr : StaticBody3D
	{
		public bool Destruido { get; private set; } = false;
		public float Hp { get; private set; } = 55.0f;
		public float HpMax { get; private set; } = 55.0f;
		public event Action<GeneradorEscudoAr, Vector3> AlDestruirse;

		private EnemigoArProcedural _nodriza;
		private float _angulo;
		private float _radio;
		private float _alturaRel;
		private float _flash = 0.0f;
		private Node3D _anillo;
		private MeshInstance3D _nucleo;
		private StandardMaterial3D _matNucleo;
		private MeshInstance3D _barraHp;
		private MeshInstance3D _rayoEnlace;
		private GestorDestruccion _gestor;

		public void Inicializar(EnemigoArProcedural nodriza, int indice, GestorDestruccion gestor)
		{
			Name = $"GeneradorEscudoAr_{indice + 1}";
			_nodriza = nodriza;
			_gestor = gestor;
			_angulo = indice * (Mathf.Tau / 3.0f);
			_radio = 2.45f;
			_alturaRel = (indice - 1) * 0.35f;
			CollisionLayer = 1;
			CollisionMask = 0;

			AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.72f } });

			_matNucleo = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.24f, 0.96f, 1.00f) };
			_nucleo = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.34f, Height = 0.68f, RadialSegments = 10, Rings = 6 }, MaterialOverride = _matNucleo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild(_nucleo);

			_anillo = new Node3D();
			AddChild(_anillo);
			_anillo.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.50f, Rings = 12, RingSegments = 6 },
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1.00f, 0.82f, 0.22f), Metallic = 0.75f, Roughness = 0.25f },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			_barraHp = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = Vector3.One },
				Position = new Vector3(0.0f, 0.66f, 0.0f),
				Scale = new Vector3(0.68f, 0.055f, 0.03f),
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 0.96f, 1.00f), NoDepthTest = true },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_barraHp);

			_rayoEnlace = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = Vector3.One },
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.24f, 0.96f, 1.00f, 0.76f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_rayoEnlace);
			ActualizarPosicionOrbital(0.0f);
		}

		public bool RecibirDano(float dano, Vector3 puntoImpacto)
		{
			if (Destruido) return false;
			Hp -= dano;
			_flash = 0.14f;
			_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.1f, 0.20f, 0.75f, 0.22f, new Color(0.28f, 0.96f, 1.0f, 0.95f), true);
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			if (_barraHp != null)
			{
				float r = Mathf.Clamp(Hp / Mathf.Max(1.0f, HpMax), 0.0f, 1.0f);
				_barraHp.Scale = new Vector3(Mathf.Max(0.02f, 0.68f * r), 0.055f, 0.03f);
			}
			if (Hp <= 0.0f)
			{
				Destruido = true;
				Vector3 pos = GlobalPosition;
				_gestor?.CrearPuffVfx(pos, Vector3.Up * 2.0f, 0.45f, 2.2f, 0.35f, new Color(0.32f, 0.96f, 1.0f, 0.96f), true);
				_gestor?.CrearOndaChoqueHorizontal(pos, 3.2f, 0.28f);
				_gestor?.Audio?.ReproducirExplosionAr(1.15f);
				AlDestruirse?.Invoke(this, pos);
				QueueFree();
				return true;
			}
			return false;
		}

		private void ActualizarPosicionOrbital(float dt)
		{
			if (_nodriza == null || !IsInstanceValid(_nodriza) || _nodriza.Muerto) return;
			_angulo += dt * 1.35f;
			Vector3 centro = _nodriza.GlobalPosition;
			Vector3 off = new Vector3(Mathf.Cos(_angulo) * _radio, _alturaRel + Mathf.Sin(_angulo * 2.0f) * 0.24f, Mathf.Sin(_angulo) * _radio);
			GlobalPosition = centro + off;

			if (_rayoEnlace != null)
			{
				Vector3 d = centro - GlobalPosition;
				float len = Mathf.Max(0.2f, d.Length());
				Vector3 mid = GlobalPosition + d * 0.5f;
				Vector3 dir = d / len;
				Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
				_rayoEnlace.LookAtFromPosition(mid, centro, up);
				_rayoEnlace.Scale = new Vector3(0.055f, 0.055f, len);
			}
		}

		public override void _Process(double delta)
		{
			if (Destruido) return;
			float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
			if (_nodriza == null || !IsInstanceValid(_nodriza) || _nodriza.Muerto)
			{
				Destruido = true;
				QueueFree();
				return;
			}
			ActualizarPosicionOrbital(dt);
			if (_anillo != null)
			{
				_anillo.RotateY(dt * 3.8f);
				_anillo.RotateX(dt * 2.4f);
			}
			if (_flash > 0.0f)
			{
				_flash -= dt;
				if (_matNucleo != null)
					_matNucleo.AlbedoColor = _flash > 0.0f ? Colors.White : new Color(0.24f, 0.96f, 1.00f);
			}
			Camera3D cam = GetViewport()?.GetCamera3D();
			if (cam != null && _barraHp != null)
			{
				Vector3 d = cam.GlobalPosition - _barraHp.GlobalPosition;
				if (d.LengthSquared() > 0.01f)
				{
					Vector3 up = Mathf.Abs(d.Normalized().Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
					_barraHp.LookAtFromPosition(_barraHp.GlobalPosition, cam.GlobalPosition, up);
				}
			}
		}
	}

	public EstadoMisionAr Estado { get; private set; } = EstadoMisionAr.Inactiva;
	public bool Activa => Estado != EstadoMisionAr.Inactiva;
	public IReadOnlyList<EnemigoArProcedural> EnemigosActivos => _enemigos;
	public IReadOnlyList<GeneradorEscudoAr> GeneradoresActivos => _generadores;
	public IReadOnlyList<CajaSuministroAr> CajasActivas => _cajas;
	public Vector3? PosicionBaliza => (_balizaRaiz != null && IsInstanceValid(_balizaRaiz) && _balizaRaiz.Visible) ? _balizaRaiz.GlobalPosition + Vector3.Up * 1.1f : null;

	private Mundo _mundo;
	private Jugador _jugador;
	private ModoArManager _arManager;
	private bool _esAndroid = false;

	private Vector3 _origenArena;
	private Vector3 _fwdArena = Vector3.Forward;
	private Vector3 _rightArena = Vector3.Right;

	private Node3D _balizaRaiz;
	private Node3D _balizaCristal;
	private Node3D _balizaAro;
	private MeshInstance3D _balizaBarraHp;
	private StandardMaterial3D _matBalizaBarra;
	private float _balizaHp = 180.0f;
	private float _balizaHpMax = 180.0f;
	private float _balizaFlash = 0.0f;

	private Node3D _portalRaiz;
	private Node3D _portalAroExt;
	private Node3D _portalAroInt;
	private float _portalVfxTimer = 0.0f;

	private readonly List<EnemigoArProcedural> _enemigos = new();
	private readonly List<GeneradorEscudoAr> _generadores = new();
	private readonly List<CajaSuministroAr> _cajas = new();
	private readonly Queue<TipoEnemigoAr> _colaFase = new();
	private EnemigoArProcedural _jefeNodriza;

	private float _tiempoFase = 0.0f;
	private float _tiempoTotal = 0.0f;
	private float _animTiempo = 0.0f;
	private float _scorePop = 0.0f;
	private float _timerSpawn = 0.0f;
	private int _totalFaseObjetivo = 0;
	private int _eliminadosFase = 0;
	private bool _cajaFaseLanzada = false;
	private float _overchargeTimer = 0.0f;
	private float _cooldownApoyoPesado = 0.0f;

	private int _puntuacion = 0;
	private float _puntuacionVisual = 0.0f;
	private int _comboActual = 0;
	private int _comboMaximo = 0;
	private float _timerCombo = 0.0f;
	private int _bajasTotales = 0;
	private int _disparosJugador = 0;
	private int _impactosJugador = 0;

	private float _timerSlowMoReal = 0.0f;
	private float _timerResultadoAnim = 0.0f;
	private Vector3 _posExplosionJefe = Vector3.Zero;
	private int _explosionesExtraPendientes = 0;
	private float _timerExplosionExtra = 0.0f;

	private AudioStreamPlayer _canalRadioAr;
	private readonly Dictionary<string, AudioStream> _vocesRadio = new();

	// HUD flotante SIN FONDO ni cuadros + botones micro-translúcidos + panel animado de Resultados
	private CanvasLayer _capaMision;
	private Control _overlayFlotante;
	private Button _btnApoyoPesado;
	private Button _btnAbortar;

	private PanelContainer _panelResultado;
	private Label _lblResTitulo;
	private Label _lblResRango;
	private Label _lblResDetalle;
	private Button _btnRejugar;
	private Button _btnVolverAr;
	private Button _btnSalirMundo;
	private Vector2 _ultVpSize = Vector2.Zero;

	public void Inicializar(Mundo mundo, Jugador jugador, ModoArManager arManager)
	{
		_mundo = mundo;
		_jugador = jugador;
		_arManager = arManager;
		_esAndroid = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);
		Name = "OperacionPerimetroAr";

		_canalRadioAr = new AudioStreamPlayer { Name = "CanalRadioPerimetroAr", VolumeDb = 1.0f };
		AddChild(_canalRadioAr);
		CargarVocesRadio();
		ConstruirUiMision();
	}

	private void CargarVocesRadio()
	{
		string[] claves = { "fase1_brecha", "fase2_kamikaze", "fase3_asalto", "fase4_nodriza", "victoria_extraccion" };
		foreach (string k in claves)
		{
			string path = $"res://assets/audio/ar_mision/perimetro_{k}.wav";
			if (ResourceLoader.Exists(path))
			{
				var st = ResourceLoader.Load<AudioStream>(path);
				if (st != null) _vocesRadio[k] = st;
			}
		}
	}

	private void ReproducirRadio(string clave)
	{
		if (_canalRadioAr == null || !_vocesRadio.TryGetValue(clave, out var st) || st == null) return;
		_canalRadioAr.Stop();
		_canalRadioAr.Stream = st;
		_canalRadioAr.Play();
	}

	public bool PuntoEnUi(Vector2 pos)
	{
		if (!Activa || _capaMision == null || !_capaMision.Visible) return false;
		if (_panelResultado != null && _panelResultado.Visible && _panelResultado.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_btnApoyoPesado != null && _btnApoyoPesado.Visible && _btnApoyoPesado.GetGlobalRect().Grow(8.0f).HasPoint(pos))
			return true;
		if (_btnAbortar != null && _btnAbortar.Visible && _btnAbortar.GetGlobalRect().Grow(8.0f).HasPoint(pos))
			return true;
		return false;
	}

	public void RegistrarDisparoJugador()
	{
		if (Estado >= EstadoMisionAr.Fase1Brecha && Estado <= EstadoMisionAr.Fase4JefeNodriza)
			_disparosJugador++;
	}

	public void RegistrarImpactoJugador()
	{
		if (Estado >= EstadoMisionAr.Fase1Brecha && Estado <= EstadoMisionAr.Fase4JefeNodriza)
			_impactosJugador++;
	}

	private void ConstruirUiMision()
	{
		_capaMision = new CanvasLayer { Name = "HudOperacionPerimetroAr", Layer = 96, Visible = false };
		AddChild(_capaMision);

		// 1. Lienzo flotante animado 100% libre (CERO cuadros, CERO fondos oscuros, solo luz, color y flechas dinámicas!)
		_overlayFlotante = new Control { Name = "OverlayFlotantePerimetroAr", MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayFlotante.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayFlotante.Draw += DibujarHudFlotanteAnimado;
		_capaMision.AddChild(_overlayFlotante);

		// Micro-botones sueltos sin caja pesada (solo texto vibrante + línea inferior luminosa!)
		_btnApoyoPesado = CrearBotonFlotante("⚡ APOYO", new Color(1.0f, 0.72f, 0.22f));
		_btnApoyoPesado.Visible = false;
		_btnApoyoPesado.Pressed += ActivarApoyoPesadoAr;
		_capaMision.AddChild(_btnApoyoPesado);

		_btnAbortar = CrearBotonFlotante("✕ SALIR", new Color(1.0f, 0.36f, 0.46f));
		_btnAbortar.Pressed += () => DetenerMision(silencioso: false);
		_capaMision.AddChild(_btnAbortar);

		// 2. Panel centrado translúcido elegante de Resultados / Derrota
		_panelResultado = new PanelContainer { Name = "PanelResultadosPerimetroAr", Visible = false };
		_panelResultado.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.10f, 0.76f),
			BorderColor = new Color(0.32f, 0.96f, 1.00f, 0.80f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18,
			ContentMarginLeft = 26, ContentMarginRight = 26, ContentMarginTop = 20, ContentMarginBottom = 20,
		});
		_capaMision.AddChild(_panelResultado);

		var vRes = new VBoxContainer();
		vRes.AddThemeConstantOverride("separation", 10);
		_panelResultado.AddChild(vRes);

		_lblResTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "PERÍMETRO REAL · COMPLETADA" };
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(0.38f, 0.96f, 1.0f));
		_lblResTitulo.AddThemeConstantOverride("outline_size", 3);
		_lblResTitulo.AddThemeColorOverride("font_outline_color", Colors.Black);
		vRes.AddChild(_lblResTitulo);

		_lblResRango = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "★ RANGO S ★" };
		_lblResRango.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.24f));
		_lblResRango.AddThemeConstantOverride("outline_size", 4);
		_lblResRango.AddThemeColorOverride("font_outline_color", Colors.Black);
		vRes.AddChild(_lblResRango);

		_lblResDetalle = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResDetalle.AddThemeColorOverride("font_color", Colors.White);
		vRes.AddChild(_lblResDetalle);

		var hResBtns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hResBtns.AddThemeConstantOverride("separation", 14);
		vRes.AddChild(hResBtns);

		_btnRejugar = CrearBotonFlotante("↻ REJUGAR", new Color(0.28f, 1.0f, 0.62f));
		_btnRejugar.Pressed += IniciarMision;
		hResBtns.AddChild(_btnRejugar);

		_btnVolverAr = CrearBotonFlotante("◎ AR LIBRE", new Color(0.32f, 0.90f, 1.0f));
		_btnVolverAr.Pressed += () => DetenerMision(silencioso: true);
		hResBtns.AddChild(_btnVolverAr);

		_btnSalirMundo = CrearBotonFlotante("✕ SALIR", new Color(1.0f, 0.42f, 0.48f));
		_btnSalirMundo.Pressed += () =>
		{
			DetenerMision(silencioso: true);
			_arManager?.DesactivarModoAr();
		};
		hResBtns.AddChild(_btnSalirMundo);
	}

	private static Button CrearBotonFlotante(string texto, Color colorAcento)
	{
		var b = new Button { Text = texto, FocusMode = Control.FocusModeEnum.None };
		StyleBoxFlat Mk(float bgAlpha, float borderAlpha) => new()
		{
			BgColor = new Color(colorAcento.R, colorAcento.G, colorAcento.B, bgAlpha),
			BorderColor = new Color(colorAcento.R, colorAcento.G, colorAcento.B, borderAlpha),
			BorderWidthBottom = 2,
			BorderWidthLeft = 0, BorderWidthRight = 0, BorderWidthTop = 0,
			ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4,
		};
		b.AddThemeStyleboxOverride("normal", Mk(0.0f, 0.85f));
		b.AddThemeStyleboxOverride("hover", Mk(0.16f, 1.0f));
		b.AddThemeStyleboxOverride("pressed", Mk(0.28f, 1.0f));
		b.AddThemeColorOverride("font_color", colorAcento.Lightened(0.18f));
		b.AddThemeColorOverride("font_hover_color", Colors.White);
		b.AddThemeColorOverride("font_pressed_color", Colors.White);
		b.AddThemeConstantOverride("outline_size", 3);
		b.AddThemeColorOverride("font_outline_color", new Color(0.0f, 0.0f, 0.0f, 0.88f));
		return b;
	}

	private void DibujarHudFlotanteAnimado()
	{
		if (_overlayFlotante == null || !Activa || Estado == EstadoMisionAr.Resultados || Estado == EstadoMisionAr.Derrota) return;
		Vector2 sz = _overlayFlotante.Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;

		float esc = _esAndroid
			? Mathf.Clamp(sz.Y / 540.0f, 1.35f, 2.05f)
			: Mathf.Clamp(sz.Y / 700.0f, 0.95f, 1.32f);

		// 1. TELEMETRÍA FLOTANTE SIN CAJA ARRIBA-DERECHA (con respiración suave, acentos neón y 0 rectángulo oscuro!)
		float rightEdge = sz.X - Mathf.Round(18.0f * esc);
		float floatWave = Mathf.Sin(_animTiempo * 2.4f) * (2.2f * esc);
		float yTop = Mathf.Round(16.0f * esc) + floatWave;

		int faseIdx = Estado switch
		{
			EstadoMisionAr.Fase1Brecha => 1,
			EstadoMisionAr.Fase2Enjambre => 2,
			EstadoMisionAr.Fase3AsaltoAereo => 3,
			EstadoMisionAr.Fase4JefeNodriza => 4,
			_ => 4,
		};

		(string nombreFase, string subObj, Color colFase) = Estado switch
		{
			EstadoMisionAr.Fase1Brecha => ("BRECHA DE DRONES", $"{Mathf.CeilToInt(Mathf.Max(0.0f, _tiempoFase))}s · DEFIENDE LA BALIZA", new Color(0.32f, 0.96f, 1.00f)),
			EstadoMisionAr.Fase2Enjambre => ("ENJAMBRE 360°", $"{Mathf.Max(0, _totalFaseObjetivo - _eliminadosFase)} HOSTILES RESTANTES", new Color(1.00f, 0.82f, 0.24f)),
			EstadoMisionAr.Fase3AsaltoAereo => ("ASALTO AÉREO", $"{Mathf.Max(0, _totalFaseObjetivo - _eliminadosFase)} UNIDADES PESADAS", new Color(1.00f, 0.48f, 0.24f)),
			EstadoMisionAr.Fase4JefeNodriza => ("JEFE NODRIZA", _generadores.Count > 0 ? $"DESTRUYE {_generadores.Count} GENERADORES" : "ESCUDO CAÍDO · ¡FUEGO!", new Color(1.00f, 0.30f, 0.56f)),
			_ => ("EXTRACCIÓN", "PERÍMETRO ASEGURADO", new Color(0.30f, 1.00f, 0.62f)),
		};

		void TxtDer(string txt, float y, int fs, Color col)
		{
			float w = font.GetStringSize(txt, HorizontalAlignment.Left, -1, fs).X;
			Vector2 p = new Vector2(rightEdge - w, y);
			_overlayFlotante.DrawStringOutline(font, p, txt, HorizontalAlignment.Left, -1, fs, Math.Max(3, Mathf.RoundToInt(2.6f * esc)), new Color(0.01f, 0.02f, 0.05f, 0.88f));
			_overlayFlotante.DrawString(font, p, txt, HorizontalAlignment.Left, -1, fs, col);
		}

		// Puntos animados de fase (● ● ○ ○) flotando alineados a la derecha
		float dotR = 4.2f * esc;
		float dotGap = 15.0f * esc;
		float dotY = yTop + 6.0f * esc;
		for (int i = 0; i < 4; i++)
		{
			int n = 4 - i;
			float cx = rightEdge - dotR - i * dotGap;
			bool activa = n == faseIdx;
			bool pasada = n < faseIdx;
			float pulso = activa ? (1.0f + 0.32f * Mathf.Abs(Mathf.Sin(_animTiempo * 6.0f))) : 1.0f;
			Color cd = activa ? colFase : (pasada ? new Color(0.32f, 1.0f, 0.64f, 0.92f) : new Color(0.85f, 0.92f, 1.0f, 0.32f));
			if (activa)
				_overlayFlotante.DrawCircle(new Vector2(cx, dotY), dotR * pulso * 1.9f, new Color(colFase.R, colFase.G, colFase.B, 0.28f));
			_overlayFlotante.DrawCircle(new Vector2(cx, dotY), dotR * pulso, cd);
		}

		int fsTit = Mathf.Max(14, Mathf.RoundToInt(14.5f * esc));
		int fsObj = Mathf.Max(12, Mathf.RoundToInt(12.2f * esc));
		int fsPts = Mathf.Max(15, Mathf.RoundToInt((15.5f + _scorePop * 5.0f) * esc));

		float yTit = dotY + 22.0f * esc;
		TxtDer($"0{faseIdx} · {nombreFase}", yTit, fsTit, colFase);

		// Línea de energía fina animada bajo el título
		float lineW = 148.0f * esc;
		float shimmer = 0.65f + 0.35f * Mathf.Sin(_animTiempo * 4.5f);
		_overlayFlotante.DrawLine(new Vector2(rightEdge - lineW, yTit + 5.0f * esc), new Vector2(rightEdge, yTit + 5.0f * esc), new Color(colFase.R, colFase.G, colFase.B, 0.72f * shimmer), 2.0f * esc);

		float yObj = yTit + 22.0f * esc;
		TxtDer(subObj, yObj, fsObj, new Color(0.96f, 0.99f, 1.00f));

		// Medidor segmentado luminoso flotante de la Baliza (10 micro-segmentos, 0 caja!)
		float balRatio = Mathf.Clamp(_balizaHp / Mathf.Max(1.0f, _balizaHpMax), 0.0f, 1.0f);
		float segW = 12.5f * esc;
		float segH = 4.6f * esc;
		float segGap = 3.2f * esc;
		float totalSegW = 10 * segW + 9 * segGap;
		float segY = yObj + 9.0f * esc;
		Color colBal = balRatio > 0.55f ? new Color(0.24f, 0.96f, 1.00f) : (balRatio > 0.25f ? new Color(1.00f, 0.82f, 0.20f) : new Color(1.00f, 0.24f, 0.24f));
		for (int s = 0; s < 10; s++)
		{
			float sx = (rightEdge - totalSegW) + s * (segW + segGap);
			bool lleno = (s + 0.5f) / 10.0f <= balRatio;
			Color cs = lleno ? colBal : new Color(1.0f, 1.0f, 1.0f, 0.16f);
			_overlayFlotante.DrawRect(new Rect2(sx, segY, segW, segH), cs, true);
		}
		int fsMicro = Mathf.Max(10, Mathf.RoundToInt(10.0f * esc));
		string balTxt = $"BALIZA {Mathf.RoundToInt(balRatio * 100.0f)}%";
		float wBal = font.GetStringSize(balTxt, HorizontalAlignment.Left, -1, fsMicro).X;
		Vector2 pBal = new Vector2(rightEdge - totalSegW - wBal - 8.0f * esc, segY + segH + 1.5f * esc);
		_overlayFlotante.DrawStringOutline(font, pBal, balTxt, HorizontalAlignment.Left, -1, fsMicro, 2, new Color(0, 0, 0, 0.85f));
		_overlayFlotante.DrawString(font, pBal, balTxt, HorizontalAlignment.Left, -1, fsMicro, colBal);

		// Puntaje animado + Combo vibrante flotando debajo
		float yPts = segY + segH + 22.0f * esc;
		string overTag = _overchargeTimer > 0.0f ? $" ⚡{_overchargeTimer:F0}s" : "";
		string comboTag = _comboActual >= 2 ? $"  ×{_comboActual}" : "";
		TxtDer($"{Mathf.RoundToInt(_puntuacionVisual):N0} PTS{comboTag}{overTag}", yPts, fsPts, _comboActual >= 3 ? new Color(1.0f, 0.86f, 0.22f) : new Color(0.42f, 1.0f, 0.74f));

		// 2. MARCADORES DINÁMICOS 3D→2D (rombos + flechas animadas sobre Baliza, Generadores y Cajas — 0 letras gigantes!)
		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam)) return;

		void DibujarRomboAnimado(Vector3 posMundo, Color col, string microTag, bool pulsoUrgente)
		{
			Vector3 rel = cam.GlobalTransform.AffineInverse() * posMundo;
			if (rel.Z >= -0.25f) return;
			Vector2 p2 = cam.UnprojectPosition(posMundo);
			if (p2.X < 24 || p2.X > sz.X - 24 || p2.Y < 24 || p2.Y > sz.Y - 24) return;

			float r = (pulsoUrgente ? 10.5f : 7.5f) * esc * (1.0f + 0.16f * Mathf.Sin(_animTiempo * (pulsoUrgente ? 9.0f : 4.2f)));
			float bob = Mathf.Sin(_animTiempo * 5.0f) * 4.0f * esc;
			Vector2 c = p2 + new Vector2(0, -14.0f * esc + bob);
			Vector2[] rombo = { c + new Vector2(0, -r), c + new Vector2(r, 0), c + new Vector2(0, r), c + new Vector2(-r, 0) };
			_overlayFlotante.DrawPolyline(new[] { rombo[0], rombo[1], rombo[2], rombo[3], rombo[0] }, col, 2.2f * esc);
			_overlayFlotante.DrawCircle(c, r * 0.30f, col);

			// Pequeña flecha apuntando hacia abajo (▼)
			float fy = c.Y + r + 5.0f * esc;
			_overlayFlotante.DrawColoredPolygon(new[] { new Vector2(c.X, fy + 6.0f * esc), new Vector2(c.X - 5.0f * esc, fy), new Vector2(c.X + 5.0f * esc, fy) }, col);

			if (!string.IsNullOrEmpty(microTag))
			{
				float dist = cam.GlobalPosition.DistanceTo(posMundo);
				string mt = $"{microTag} {dist:F0}m";
				float mw = font.GetStringSize(mt, HorizontalAlignment.Left, -1, fsMicro).X;
				Vector2 mp = new Vector2(c.X - mw * 0.5f, c.Y - r - 6.0f * esc);
				_overlayFlotante.DrawStringOutline(font, mp, mt, HorizontalAlignment.Left, -1, fsMicro, 2, new Color(0, 0, 0, 0.85f));
				_overlayFlotante.DrawString(font, mp, mt, HorizontalAlignment.Left, -1, fsMicro, col);
			}
		}

		if (PosicionBaliza.HasValue)
		{
			DibujarRomboAnimado(PosicionBaliza.Value + Vector3.Up * 0.7f, colBal, "", false);
		}
		for (int i = 0; i < _generadores.Count; i++)
		{
			var g = _generadores[i];
			if (g != null && IsInstanceValid(g) && !g.Destruido)
				DibujarRomboAnimado(g.GlobalPosition + Vector3.Up * 0.55f, new Color(0.26f, 0.96f, 1.0f), "⚡", true);
		}
		for (int i = 0; i < _cajas.Count; i++)
		{
			var cj = _cajas[i];
			if (cj != null && IsInstanceValid(cj) && !cj.Recogida)
				DibujarRomboAnimado(cj.GlobalPosition + Vector3.Up * 0.85f, new Color(0.36f, 1.0f, 0.58f), "📦", true);
		}
	}

	private void ActualizarLayoutUi()
	{
		var vp = GetViewport();
		if (vp == null || _panelResultado == null) return;
		Vector2 sz = vp.GetVisibleRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultVpSize = sz;

		float esc = _esAndroid
			? Mathf.Clamp(sz.Y / 540.0f, 1.35f, 2.05f)
			: Mathf.Clamp(sz.Y / 700.0f, 0.95f, 1.32f);

		int fsSub = Mathf.Max(11, Mathf.RoundToInt(11.6f * esc));
		float rightEdge = sz.X - Mathf.Round(18.0f * esc);
		float yBtns = Mathf.Round(102.0f * esc);
		float btnH = Mathf.Round(28.0f * esc);

		if (_btnAbortar != null)
		{
			float wAb = Mathf.Round(76.0f * esc);
			_btnAbortar.Position = new Vector2(rightEdge - wAb, yBtns);
			_btnAbortar.Size = new Vector2(wAb, btnH);
			_btnAbortar.AddThemeFontSizeOverride("font_size", fsSub);
		}
		if (_btnApoyoPesado != null)
		{
			float wAp = Mathf.Round(104.0f * esc);
			_btnApoyoPesado.Position = new Vector2(rightEdge - Mathf.Round(86.0f * esc) - wAp, yBtns);
			_btnApoyoPesado.Size = new Vector2(wAp, btnH);
			_btnApoyoPesado.AddThemeFontSizeOverride("font_size", fsSub);
		}

		float resW = Mathf.Clamp(440.0f * esc, 360.0f, sz.X * 0.86f);
		float resH = Mathf.Clamp(300.0f * esc, 250.0f, sz.Y * 0.80f);
		_panelResultado.Position = new Vector2((sz.X - resW) * 0.5f, (sz.Y - resH) * 0.5f);
		_panelResultado.Size = new Vector2(resW, resH);
		int fsTit = Mathf.Max(14, Mathf.RoundToInt(14.5f * esc));
		_lblResTitulo?.AddThemeFontSizeOverride("font_size", Mathf.Max(16, Mathf.RoundToInt(16.5f * esc)));
		_lblResRango?.AddThemeFontSizeOverride("font_size", Mathf.Max(28, Mathf.RoundToInt(32.0f * esc)));
		_lblResDetalle?.AddThemeFontSizeOverride("font_size", Mathf.Max(13, Mathf.RoundToInt(13.5f * esc)));
		_btnRejugar?.AddThemeFontSizeOverride("font_size", fsTit);
		_btnVolverAr?.AddThemeFontSizeOverride("font_size", fsTit);
		_btnSalirMundo?.AddThemeFontSizeOverride("font_size", fsTit);
	}

	public void IniciarMision()
	{
		if (_jugador == null || _mundo == null || _arManager == null) return;
		if (!_arManager.ArActivo) _arManager.ActivarModoAr(false);

		DetenerMision(silencioso: true);
		Engine.TimeScale = 1.0;

		Camera3D cam = GetViewport()?.GetCamera3D() ?? _jugador.CamaraPrincipal;
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		_fwdArena = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		_rightArena = new Vector3(-_fwdArena.Z, 0.0f, _fwdArena.X);
		_origenArena = new Vector3(_jugador.GlobalPosition.X, _arManager.AlturaSueloAr, _jugador.GlobalPosition.Z);

		_balizaHpMax = 180.0f;
		_balizaHp = _balizaHpMax;
		_puntuacion = 0;
		_puntuacionVisual = 0.0f;
		_scorePop = 0.0f;
		_comboActual = 0;
		_comboMaximo = 1;
		_timerCombo = 0.0f;
		_bajasTotales = 0;
		_disparosJugador = 0;
		_impactosJugador = 0;
		_tiempoTotal = 0.0f;
		_overchargeTimer = 0.0f;
		_cooldownApoyoPesado = 0.0f;
		_timerSlowMoReal = 0.0f;

		_jugador.Curar(100.0f);
		_jugador.AgregarMunicionPesada(4, 4);

		ConstruirBalizaAr(_origenArena + _fwdArena * 3.4f);
		if (_panelResultado != null) _panelResultado.Visible = false;
		if (_btnAbortar != null) _btnAbortar.Visible = true;
		if (_capaMision != null) _capaMision.Visible = true;
		ActualizarLayoutUi();

		IniciarFase1Brecha();
		TelemetriaLive.Info("AR_QUEST", "OPERACION_PERIMETRO_REAL_INICIADA");
	}

	public void DetenerMision(bool silencioso)
	{
		Engine.TimeScale = 1.0;
		bool estabaActiva = Activa;
		Estado = EstadoMisionAr.Inactiva;
		_timerSlowMoReal = 0.0f;
		_explosionesExtraPendientes = 0;
		_colaFase.Clear();
		_jefeNodriza = null;

		foreach (var e in _enemigos) if (e != null && IsInstanceValid(e)) e.QueueFree();
		_enemigos.Clear();
		foreach (var g in _generadores) if (g != null && IsInstanceValid(g)) g.QueueFree();
		_generadores.Clear();
		foreach (var c in _cajas) if (c != null && IsInstanceValid(c)) c.QueueFree();
		_cajas.Clear();

		if (_balizaRaiz != null && IsInstanceValid(_balizaRaiz)) _balizaRaiz.QueueFree();
		_balizaRaiz = null;
		if (_portalRaiz != null && IsInstanceValid(_portalRaiz)) _portalRaiz.QueueFree();
		_portalRaiz = null;
		if (_canalRadioAr != null && _canalRadioAr.Playing) _canalRadioAr.Stop();

		if (_capaMision != null) _capaMision.Visible = false;
		if (_panelResultado != null) _panelResultado.Visible = false;

		if (estabaActiva && !silencioso)
		{
			_mundo?.Combate?.MostrarAlerta("Operación Perímetro Real cancelada", 1.8f);
		}
		_arManager?.NotificarCambioOperacionPerimetro();
	}

	public override void _ExitTree()
	{
		Engine.TimeScale = 1.0;
	}

	private void ConstruirBalizaAr(Vector3 posBase)
	{
		if (_balizaRaiz != null && IsInstanceValid(_balizaRaiz)) _balizaRaiz.QueueFree();
		_balizaRaiz = new Node3D { Name = "BalizaPerimetroAr", GlobalPosition = posBase };
		AddChild(_balizaRaiz);

		var matBase = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.22f, 0.30f), Metallic = 0.72f, Roughness = 0.32f };
		var matCristal = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.24f, 0.94f, 1.00f) };
		var matHaz = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.22f, 0.92f, 1.00f, 0.22f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

		_balizaRaiz.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.40f, BottomRadius = 0.52f, Height = 0.22f, RadialSegments = 10 }, Position = new Vector3(0.0f, 0.11f, 0.0f), MaterialOverride = matBase, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_balizaCristal = new Node3D { Position = new Vector3(0.0f, 0.92f, 0.0f) };
		_balizaRaiz.AddChild(_balizaCristal);
		_balizaCristal.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.28f, 0.68f, 0.28f) }, RotationDegrees = new Vector3(16.0f, 45.0f, 16.0f), MaterialOverride = matCristal, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_balizaAro = new Node3D { Position = new Vector3(0.0f, 0.92f, 0.0f) };
		_balizaRaiz.AddChild(_balizaAro);
		_balizaAro.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.54f, OuterRadius = 0.60f, Rings = 14, RingSegments = 6 }, MaterialOverride = matCristal, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_balizaRaiz.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.18f, Height = 5.0f, RadialSegments = 8 }, Position = new Vector3(0.0f, 2.60f, 0.0f), MaterialOverride = matHaz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_matBalizaBarra = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.24f, 0.96f, 1.00f), NoDepthTest = true };
		_balizaBarraHp = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = Vector3.One },
			Position = new Vector3(0.0f, 1.62f, 0.0f),
			Scale = new Vector3(0.92f, 0.06f, 0.03f),
			MaterialOverride = _matBalizaBarra,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_balizaRaiz.AddChild(_balizaBarraHp);
	}

	private void ConstruirPortalBrecha(Vector3 posCentro)
	{
		if (_portalRaiz != null && IsInstanceValid(_portalRaiz)) _portalRaiz.QueueFree();
		_portalRaiz = new Node3D { Name = "PortalBrechaAr", GlobalPosition = posCentro };
		AddChild(_portalRaiz);

		Vector3 dirJug = (_origenArena - posCentro) with { Y = 0.0f };
		if (dirJug.LengthSquared() > 0.01f)
			_portalRaiz.Rotation = new Vector3(0.0f, Mathf.Atan2(-dirJug.X, -dirJug.Z), 0.0f);

		_portalAroExt = new Node3D();
		_portalRaiz.AddChild(_portalAroExt);
		_portalAroExt.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.42f, OuterRadius = 1.62f, Rings = 16, RingSegments = 6 },
			RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.76f, 0.24f, 1.00f, 0.90f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_portalAroInt = new Node3D();
		_portalRaiz.AddChild(_portalAroInt);
		_portalAroInt.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 1.05f, Rings = 14, RingSegments = 6 },
			RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.26f, 0.94f, 1.00f, 0.86f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_portalRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.38f, BottomRadius = 1.38f, Height = 0.05f, RadialSegments = 12 },
			RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.45f, 0.14f, 0.85f, 0.42f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void DanarBaliza(float dano, Vector3 origen)
	{
		if (!Activa || Estado == EstadoMisionAr.SecuenciaVictoria || Estado == EstadoMisionAr.Resultados || Estado == EstadoMisionAr.Derrota) return;
		_balizaHp = Mathf.Max(0.0f, _balizaHp - dano);
		_balizaFlash = 0.22f;
		if (_balizaRaiz != null && IsInstanceValid(_balizaRaiz))
		{
			_mundo?.Gestor?.CrearPuffVfx(_balizaRaiz.GlobalPosition + Vector3.Up * 0.95f, Vector3.Up * 1.4f, 0.20f, 0.80f, 0.25f, new Color(0.32f, 0.90f, 1.0f, 0.92f), true);
		}
		ActualizarVisualBaliza();
		if (_balizaHp <= 0.0f) ActivarDerrota("BALIZA DESTRUIDA");
	}

	private void ActualizarVisualBaliza()
	{
		float ratio = Mathf.Clamp(_balizaHp / Mathf.Max(1.0f, _balizaHpMax), 0.0f, 1.0f);
		if (_balizaBarraHp != null && _matBalizaBarra != null)
		{
			_balizaBarraHp.Scale = new Vector3(Mathf.Max(0.02f, 0.92f * ratio), 0.06f, 0.03f);
			_matBalizaBarra.AlbedoColor = ratio > 0.55f ? new Color(0.24f, 0.96f, 1.00f) : (ratio > 0.25f ? new Color(1.0f, 0.84f, 0.20f) : new Color(1.0f, 0.20f, 0.16f));
		}
	}

	private void LanzarCajaSuministro(float latOffset)
	{
		if (_jugador == null) return;
		Vector3 posSuelo = _origenArena + _fwdArena * 4.4f + _rightArena * latOffset;
		float ySuelo = _arManager != null ? _arManager.AlturaSueloAr : _jugador.GlobalPosition.Y;
		var caja = new CajaSuministroAr();
		AddChild(caja);
		caja.Inicializar(new Vector3(posSuelo.X, ySuelo + 7.2f, posSuelo.Z), ySuelo);
		caja.AlAbrir += (c, posImp) =>
		{
			_cajas.Remove(c);
			_jugador?.Curar(38.0f);
			_jugador?.AgregarMunicionPesada(4, 4);
			_balizaHp = Mathf.Min(_balizaHpMax, _balizaHp + _balizaHpMax * 0.35f);
			_overchargeTimer = 10.0f;
			_puntuacion += 200;
			_scorePop = 1.0f;
			ActualizarVisualBaliza();
			_mundo?.Gestor?.CrearPuffVfx(posImp, Vector3.Up * 2.0f, 0.38f, 1.85f, 0.38f, new Color(0.36f, 1.0f, 0.62f, 0.95f), true);
			_mundo?.Gestor?.CrearOndaChoqueHorizontal(posImp, 3.0f, 0.26f);
			_mundo?.Gestor?.Audio?.ReproducirBaja(true);
			_mundo?.Combate?.MostrarAlerta("📦 +38 HP · +35% Baliza · +4 RPG/C4 · ⚡SOBRECARGA", 2.4f);
		};
		_cajas.Add(caja);
		_mundo?.Combate?.MostrarAlerta("🪂 Suministro en paracaídas entrando en zona", 2.0f);
	}

	private EnemigoArProcedural SpawnearEnemigoMision(TipoEnemigoAr tipo, Vector3 pos, float ang, bool atacarBaliza = false, bool esJefe = false)
	{
		var e = new EnemigoArProcedural();
		AddChild(e);
		e.Inicializar(tipo, pos, ang, _jugador, _mundo.Combate, _mundo.Gestor);
		e.ObtenerYSueloAr = () => _arManager != null ? _arManager.AlturaSueloAr : (_jugador != null ? _jugador.GlobalPosition.Y : 0.0f);
		e.EsJefeMision = esJefe;
		if (atacarBaliza && _balizaRaiz != null && IsInstanceValid(_balizaRaiz))
		{
			e.ObtenerObjetivoPersonalizado = () => (_balizaRaiz != null && IsInstanceValid(_balizaRaiz))
				? _balizaRaiz.GlobalPosition + Vector3.Up * 0.95f
				: (_jugador.GlobalPosition + Vector3.Up * 1.25f);
			e.OrbitarObjetivoPersonalizado = true;
			e.AlDanarObjetivoPersonalizado = DanarBaliza;
		}
		e.AlMorir += (muerto, intercepcion) =>
		{
			_enemigos.Remove(muerto);
			if (!Activa) return;
			_bajasTotales++;
			_eliminadosFase++;
			_comboActual++;
			if (_comboActual > _comboMaximo) _comboMaximo = _comboActual;
			_timerCombo = 5.5f;
			_scorePop = 1.0f;

			int basePts = muerto.Tipo switch
			{
				TipoEnemigoAr.DronNodriza => 1200,
				TipoEnemigoAr.MiniHeliArtillado => 360,
				TipoEnemigoAr.DronPesado => 320,
				TipoEnemigoAr.OrbeCentinela => 260,
				TipoEnemigoAr.DronKamikaze => intercepcion ? 320 : 220,
				_ => 170,
			};
			float multCombo = 1.0f + Mathf.Min(_comboActual - 1, 8) * 0.15f;
			float multOver = _overchargeTimer > 0.0f ? 1.40f : 1.0f;
			_puntuacion += Mathf.RoundToInt(basePts * multCombo * multOver);

			if (muerto == _jefeNodriza) IniciarSecuenciaVictoria(muerto.GlobalPosition);
		};
		_enemigos.Add(e);
		return e;
	}

	private void IniciarFase1Brecha()
	{
		Estado = EstadoMisionAr.Fase1Brecha;
		_tiempoFase = 45.0f;
		_timerSpawn = 0.8f;
		_cajaFaseLanzada = false;
		_eliminadosFase = 0;
		_totalFaseObjetivo = 0;
		if (_btnApoyoPesado != null) _btnApoyoPesado.Visible = false;

		ConstruirPortalBrecha(_origenArena + _fwdArena * 7.6f + Vector3.Up * 2.4f);
		ReproducirRadio("fase1_brecha");
		_mundo?.Combate?.MostrarAlerta("01 · BRECHA DE DRONES — Defiende la Baliza 45s", 2.8f);
	}

	private void IniciarFase2Enjambre()
	{
		Estado = EstadoMisionAr.Fase2Enjambre;
		_tiempoFase = 0.0f;
		_timerSpawn = 0.5f;
		_cajaFaseLanzada = false;
		_eliminadosFase = 0;

		if (_portalRaiz != null && IsInstanceValid(_portalRaiz))
		{
			_mundo?.Gestor?.CrearOndaChoqueHorizontal(_portalRaiz.GlobalPosition, 5.0f, 0.35f);
			_portalRaiz.QueueFree();
			_portalRaiz = null;
		}
		_balizaHp = Mathf.Min(_balizaHpMax, _balizaHp + 35.0f);
		ActualizarVisualBaliza();

		_colaFase.Clear();
		TipoEnemigoAr[] oleada2 =
		{
			TipoEnemigoAr.DronKamikaze, TipoEnemigoAr.TorretaTripode,
			TipoEnemigoAr.DronKamikaze, TipoEnemigoAr.TorretaTripode,
			TipoEnemigoAr.DronKamikaze, TipoEnemigoAr.DronKamikaze,
			TipoEnemigoAr.TorretaTripode, TipoEnemigoAr.DronKamikaze,
		};
		foreach (var t in oleada2) _colaFase.Enqueue(t);
		_totalFaseObjetivo = oleada2.Length;

		ReproducirRadio("fase2_kamikaze");
		_mundo?.Combate?.MostrarAlerta("02 · ENJAMBRE KAMIKAZE 360° Y TORRETAS", 2.8f);
	}

	private void IniciarFase3AsaltoAereo()
	{
		Estado = EstadoMisionAr.Fase3AsaltoAereo;
		_tiempoFase = 0.0f;
		_timerSpawn = 0.5f;
		_cajaFaseLanzada = false;
		_eliminadosFase = 0;

		_colaFase.Clear();
		TipoEnemigoAr[] oleada3 =
		{
			TipoEnemigoAr.MiniHeliArtillado, TipoEnemigoAr.DronPesado,
			TipoEnemigoAr.OrbeCentinela, TipoEnemigoAr.MiniHeliArtillado,
			TipoEnemigoAr.DronPesado,
		};
		foreach (var t in oleada3) _colaFase.Enqueue(t);
		_totalFaseObjetivo = oleada3.Length;

		_jugador?.AgregarMunicionPesada(6, 4);
		_cooldownApoyoPesado = 0.0f;
		if (_btnApoyoPesado != null) _btnApoyoPesado.Visible = true;

		ReproducirRadio("fase3_asalto");
		_mundo?.Combate?.MostrarAlerta("03 · ASALTO AÉREO — ⚡ Apoyo Pesado disponible", 3.0f);
	}

	private void IniciarFase4JefeNodriza()
	{
		Estado = EstadoMisionAr.Fase4JefeNodriza;
		_tiempoFase = 0.0f;
		_cajaFaseLanzada = false;
		_eliminadosFase = 0;
		_totalFaseObjetivo = 1;
		_colaFase.Clear();
		if (_btnApoyoPesado != null) _btnApoyoPesado.Visible = true;

		float baseAng = Mathf.Atan2(_fwdArena.Z, _fwdArena.X);
		Vector3 posJefe = _origenArena + _fwdArena * 8.2f + Vector3.Up * 3.45f;
		_jefeNodriza = SpawnearEnemigoMision(TipoEnemigoAr.DronNodriza, posJefe, baseAng, atacarBaliza: false, esJefe: true);
		_jefeNodriza.ConfigurarEscaladoMision(1.65f, 1.25f, "JEFE NODRIZA", 1200);
		_jefeNodriza.EscudoInvulnerablePorGeneradores = true;
		_jefeNodriza.AlDesplegarKamikaze += posDrop =>
		{
			if (Estado != EstadoMisionAr.Fase4JefeNodriza) return;
			int kamsVivos = 0;
			foreach (var en in _enemigos) if (en != null && !en.Muerto && en.Tipo == TipoEnemigoAr.DronKamikaze) kamsVivos++;
			if (kamsVivos >= 2) return;
			SpawnearEnemigoMision(TipoEnemigoAr.DronKamikaze, posDrop, (float)GD.RandRange(0.0, Mathf.Tau), atacarBaliza: false);
		};

		for (int i = 0; i < 3; i++)
		{
			var gen = new GeneradorEscudoAr();
			AddChild(gen);
			gen.Inicializar(_jefeNodriza, i, _mundo.Gestor);
			gen.AlDestruirse += (g, posG) =>
			{
				_generadores.Remove(g);
				_puntuacion += 250;
				_scorePop = 1.0f;
				_comboActual++;
				if (_comboActual > _comboMaximo) _comboMaximo = _comboActual;
				_timerCombo = 5.5f;

				int rest = _generadores.Count;
				if (rest > 0)
					_mundo?.Combate?.MostrarAlerta($"⚡ Generador destruido · Quedan {rest}", 2.0f);
				else if (_jefeNodriza != null && IsInstanceValid(_jefeNodriza) && !_jefeNodriza.Muerto)
				{
					_jefeNodriza.RomperEscudoPorGeneradores();
					_mundo?.Combate?.MostrarAlerta("💥 ¡ESCUDO DEL JEFE CAÍDO — FUEGO!", 2.8f);
				}
			};
			_generadores.Add(gen);
		}

		ReproducirRadio("fase4_nodriza");
		_mundo?.Combate?.MostrarAlerta("04 · JEFE NODRIZA — Destruye los 3 generadores cian ⚡", 3.2f);
	}

	private void ActivarApoyoPesadoAr()
	{
		if (_cooldownApoyoPesado > 0.0f || _jugador == null || _mundo == null) return;
		_cooldownApoyoPesado = 16.0f;
		_jugador.AgregarMunicionPesada(3, 2);
		_jugador.EquiparArmaPesadaAr(usarTwinDshk: Estado == EstadoMisionAr.Fase3AsaltoAereo);

		Vector3 objetivo = _origenArena + _fwdArena * 7.2f + Vector3.Up * 2.5f;
		if (_generadores.Count > 0 && _generadores[0] != null && IsInstanceValid(_generadores[0]))
			objetivo = _generadores[0].GlobalPosition;
		else if (_enemigos.Count > 0 && _enemigos[0] != null && IsInstanceValid(_enemigos[0]))
			objetivo = _enemigos[0].GlobalPosition;

		_mundo.Gestor?.CrearPuffVfx(objetivo, Vector3.Up * 3.0f, 0.75f, 4.6f, 0.55f, new Color(1.0f, 0.58f, 0.14f, 0.96f), true);
		_mundo.Gestor?.CrearOndaChoqueHorizontal(objetivo, 8.5f, 0.45f);
		_mundo.Gestor?.CrearFlashLuzTemporal(objetivo, 26.0f, 14.0f, 0.35f);
		_mundo.Gestor?.Audio?.ReproducirExplosionAr(1.85f);
		AplicarExplosion(objetivo, 7.5f, 95.0f, 12.0f);
		_mundo.Combate?.MostrarAlerta("⚡ ¡APOYO PESADO IMPACTANDO!", 2.2f);
	}

	private void IniciarSecuenciaVictoria(Vector3 posJefe)
	{
		Estado = EstadoMisionAr.SecuenciaVictoria;
		_posExplosionJefe = posJefe;
		_timerSlowMoReal = 1.15f;
		_explosionesExtraPendientes = 4;
		_timerExplosionExtra = 0.14f;

		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var en = _enemigos[i];
			if (en != null && IsInstanceValid(en) && !en.Muerto) en.QueueFree();
		}
		_enemigos.Clear();

		Engine.TimeScale = 0.25;
		_mundo?.Gestor?.CrearOndaChoqueHorizontal(posJefe, 11.0f, 0.65f);
		_mundo?.Gestor?.CrearFlashLuzTemporal(posJefe, 32.0f, 18.0f, 0.48f);
		_mundo?.Gestor?.Audio?.ReproducirExplosionAr(2.2f);
		_mundo?.Combate?.MostrarAlerta("🏆 ¡PERÍMETRO ASEGURADO!", 3.0f);
		ReproducirRadio("victoria_extraccion");
	}

	private void MostrarPanelResultados(bool victoria, string motivoDerrota = "")
	{
		Engine.TimeScale = 1.0;
		Estado = victoria ? EstadoMisionAr.Resultados : EstadoMisionAr.Derrota;
		_timerResultadoAnim = 0.0f;

		float prec = _disparosJugador > 0 ? Mathf.Clamp((_impactosJugador * 100.0f) / _disparosJugador, 0.0f, 100.0f) : 100.0f;
		float balizaPct = Mathf.Clamp((_balizaHp / Mathf.Max(1.0f, _balizaHpMax)) * 100.0f, 0.0f, 100.0f);
		if (victoria) _puntuacion += Mathf.RoundToInt(balizaPct * 12.0f + prec * 8.0f);

		string rango = "C";
		Color colRango = new Color(0.86f, 0.56f, 0.34f);
		if (victoria)
		{
			if (_puntuacion >= 5600 && balizaPct >= 65.0f) { rango = "S"; colRango = new Color(1.0f, 0.88f, 0.22f); }
			else if (_puntuacion >= 4000) { rango = "A"; colRango = new Color(0.32f, 1.0f, 0.62f); }
			else if (_puntuacion >= 2600) { rango = "B"; colRango = new Color(0.38f, 0.86f, 1.0f); }
		}
		else { rango = "K.O."; colRango = new Color(1.0f, 0.28f, 0.24f); }

		int mins = (int)(_tiempoTotal / 60.0f);
		int segs = (int)(_tiempoTotal % 60.0f);

		int premioAr = victoria ? (rango switch { "S" => 1400, "A" => 1050, "B" => 750, _ => 500 }) : 150;
		Sector5SaveManager.GanarDolares(premioAr, guardar: true);

		if (_lblResTitulo != null)
			_lblResTitulo.Text = victoria ? "PERÍMETRO REAL · COMPLETADA" : $"OPERACIÓN FALLIDA · {motivoDerrota}";
		if (_lblResRango != null)
		{
			_lblResRango.Text = victoria ? $"★ RANGO {rango} · +${premioAr:N0} ★" : $"⚠ PERÍMETRO PERDIDO (+${premioAr:N0})";
			_lblResRango.AddThemeColorOverride("font_color", colRango);
		}
		if (_lblResDetalle != null)
		{
			_lblResDetalle.Text =
				$"RECOMPENSA: +${premioAr:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})  ·  {_puntuacion:N0} PTS\n" +
				$"COMBO MÁX: ×{Mathf.Max(1, _comboMaximo)}   ·   PRECISIÓN: {prec:F0}%\n" +
				$"BAJAS: {_bajasTotales}   ·   BALIZA: {balizaPct:F0}%   ·   {mins:D2}:{segs:D2}";
		}
		if (_btnApoyoPesado != null) _btnApoyoPesado.Visible = false;
		if (_btnAbortar != null) _btnAbortar.Visible = false;
		if (_panelResultado != null)
		{
			_panelResultado.Visible = true;
			_panelResultado.Modulate = new Color(1, 1, 1, 0);
		}
		ActualizarLayoutUi();
	}

	private void ActivarDerrota(string motivo)
	{
		if (Estado == EstadoMisionAr.Derrota || Estado == EstadoMisionAr.Resultados) return;
		MostrarPanelResultados(victoria: false, motivoDerrota: motivo);
	}

	public void AplicarExplosion(Vector3 centro, float radio, float danoMax, float fuerzaImpulso)
	{
		if (!Activa) return;
		float rEff = radio + 1.8f;
		float rSq = rEff * rEff;

		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var e = _enemigos[i];
			if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
			Vector3 d = e.GlobalPosition - centro;
			float dSq = d.LengthSquared();
			if (dSq > rSq) continue;
			float dist = Mathf.Sqrt(dSq);
			float falloff = Mathf.Clamp(1.0f - dist / rEff, 0.25f, 1.0f);
			Vector3 dir = dist > 0.05f ? (d / dist) : Vector3.Up;
			RegistrarImpactoJugador();
			e.RecibirDano(danoMax * (0.45f + 0.55f * falloff), centro, (dir + Vector3.Up * 0.4f).Normalized() * (fuerzaImpulso * falloff), esExplosion: true);
		}
		for (int i = _generadores.Count - 1; i >= 0; i--)
		{
			var g = _generadores[i];
			if (g == null || !IsInstanceValid(g) || g.Destruido) continue;
			if (g.GlobalPosition.DistanceSquaredTo(centro) <= rSq)
			{
				RegistrarImpactoJugador();
				g.RecibirDano(danoMax * 0.85f, centro);
			}
		}
		for (int i = _cajas.Count - 1; i >= 0; i--)
		{
			var c = _cajas[i];
			if (c != null && IsInstanceValid(c) && !c.Recogida && c.GlobalPosition.DistanceSquaredTo(centro) <= rSq)
				c.Abrir(centro);
		}
	}

	public override void _Process(double delta)
	{
		if (!Activa) return;

		double scale = Math.Max(0.05, Engine.TimeScale);
		float dtReal = Mathf.Clamp((float)(delta / scale), 0.001f, 0.08f);
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);
		_animTiempo += dtReal;
		_scorePop = Mathf.MoveToward(_scorePop, 0.0f, dtReal * 3.4f);
		_puntuacionVisual = Mathf.MoveToward(_puntuacionVisual, _puntuacion, Mathf.Max(180.0f, (_puntuacion - _puntuacionVisual) * 6.0f) * dtReal);

		var vp = GetViewport();
		if (vp != null && vp.GetVisibleRect().Size.DistanceSquaredTo(_ultVpSize) > 4.0f)
			ActualizarLayoutUi();

		if (_balizaRaiz != null && IsInstanceValid(_balizaRaiz))
		{
			_balizaCristal?.RotateY(dt * 1.9f);
			if (_balizaAro != null) { _balizaAro.RotateY(-dt * 2.5f); _balizaAro.RotateX(dt * 1.2f); }
			if (_balizaFlash > 0.0f) _balizaFlash -= dt;
			Camera3D cam = vp?.GetCamera3D();
			if (cam != null && _balizaBarraHp != null)
			{
				Vector3 d = cam.GlobalPosition - _balizaBarraHp.GlobalPosition;
				if (d.LengthSquared() > 0.01f)
				{
					Vector3 up = Mathf.Abs(d.Normalized().Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
					_balizaBarraHp.LookAtFromPosition(_balizaBarraHp.GlobalPosition, cam.GlobalPosition, up);
				}
			}
		}

		if (_portalRaiz != null && IsInstanceValid(_portalRaiz))
		{
			_portalAroExt?.RotateZ(dt * 2.1f);
			_portalAroInt?.RotateZ(-dt * 3.4f);
			_portalVfxTimer -= dt;
			if (_portalVfxTimer <= 0.0f)
			{
				_portalVfxTimer = 0.24f;
				Vector3 offP = new Vector3((float)GD.RandRange(-1.1, 1.1), (float)GD.RandRange(-1.1, 1.1), (float)GD.RandRange(-0.4, 0.4));
				_mundo?.Gestor?.CrearPuffVfx(_portalRaiz.GlobalPosition + offP, Vector3.Up * 0.6f, 0.16f, 0.65f, 0.35f, new Color(0.72f, 0.28f, 1.0f, 0.72f), true);
			}
		}

		if (_jugador != null && _cajas.Count > 0)
		{
			for (int i = _cajas.Count - 1; i >= 0; i--)
			{
				var c = _cajas[i];
				if (c == null || !IsInstanceValid(c) || c.Recogida) { _cajas.RemoveAt(i); continue; }
				if (c.GlobalPosition.DistanceSquaredTo(_jugador.GlobalPosition) <= 2.25f * 2.25f)
					c.Abrir(c.GlobalPosition + Vector3.Up * 0.4f);
			}
		}

		if (Estado == EstadoMisionAr.SecuenciaVictoria)
		{
			_timerSlowMoReal -= dtReal;
			_timerExplosionExtra -= dtReal;
			if (_explosionesExtraPendientes > 0 && _timerExplosionExtra <= 0.0f)
			{
				_explosionesExtraPendientes--;
				_timerExplosionExtra = 0.20f;
				Vector3 pEx = _posExplosionJefe + new Vector3((float)GD.RandRange(-1.8, 1.8), (float)GD.RandRange(-0.9, 1.4), (float)GD.RandRange(-1.8, 1.8));
				_mundo?.Gestor?.CrearPuffVfx(pEx, Vector3.Up * 2.5f, 0.55f, 3.2f, 0.45f, new Color(1.0f, 0.68f, 0.16f, 0.96f), true);
				_mundo?.Gestor?.Audio?.ReproducirExplosionAr(1.35f);
			}
			_overlayFlotante?.QueueRedraw();
			if (_timerSlowMoReal <= 0.0f) MostrarPanelResultados(victoria: true);
			return;
		}

		if (Estado == EstadoMisionAr.Resultados || Estado == EstadoMisionAr.Derrota)
		{
			_timerResultadoAnim = Mathf.Min(1.0f, _timerResultadoAnim + dtReal * 2.4f);
			if (_panelResultado != null) _panelResultado.Modulate = new Color(1, 1, 1, _timerResultadoAnim);
			return;
		}

		if (_jugador != null && _jugador.EstaMuerto) { ActivarDerrota("CAÍDO EN COMBATE"); return; }

		_tiempoTotal += dt;
		if (_overchargeTimer > 0.0f) _overchargeTimer = Mathf.Max(0.0f, _overchargeTimer - dt);
		if (_cooldownApoyoPesado > 0.0f) _cooldownApoyoPesado = Mathf.Max(0.0f, _cooldownApoyoPesado - dt);
		if (_timerCombo > 0.0f) { _timerCombo -= dt; if (_timerCombo <= 0.0f) _comboActual = 0; }

		for (int i = _enemigos.Count - 1; i >= 0; i--)
			if (_enemigos[i] == null || !IsInstanceValid(_enemigos[i]) || _enemigos[i].Muerto)
				_enemigos.RemoveAt(i);

		float baseAng = Mathf.Atan2(_fwdArena.Z, _fwdArena.X);

		switch (Estado)
		{
			case EstadoMisionAr.Fase1Brecha:
				_tiempoFase -= dt;
				if (!_cajaFaseLanzada && _tiempoFase <= 24.0f) { _cajaFaseLanzada = true; LanzarCajaSuministro(-1.4f); }
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _enemigos.Count < 4 && _tiempoFase > 4.0f)
				{
					_timerSpawn = _esAndroid ? 3.8f : 3.2f;
					bool esArana = (GD.Randf() < 0.36f);
					Vector3 posSp = _portalRaiz != null && IsInstanceValid(_portalRaiz)
						? _portalRaiz.GlobalPosition + new Vector3((float)GD.RandRange(-1.2, 1.2), esArana ? -2.35f : (float)GD.RandRange(-0.4, 0.6), (float)GD.RandRange(-0.6, 0.6))
						: _origenArena + _fwdArena * 7.2f + Vector3.Up * (esArana ? 0.05f : 2.3f);
					float ySueloAr = _arManager != null ? _arManager.AlturaSueloAr : _jugador.GlobalPosition.Y;
					if (esArana) posSp.Y = ySueloAr + 0.04f;
					SpawnearEnemigoMision(esArana ? TipoEnemigoAr.AranaMecanica : TipoEnemigoAr.DronTactico, posSp, baseAng + (float)GD.RandRange(-0.8, 0.8), atacarBaliza: GD.Randf() < 0.65f);
				}
				if (_tiempoFase <= 0.0f)
				{
					for (int i = _enemigos.Count - 1; i >= 0; i--)
					{
						var rez = _enemigos[i];
						if (rez != null && IsInstanceValid(rez))
						{
							_mundo?.Gestor?.CrearPuffVfx(rez.GlobalPosition, Vector3.Up * 1.4f, 0.30f, 1.4f, 0.35f, new Color(0.32f, 0.96f, 1.0f, 0.88f), true);
							rez.QueueFree();
						}
					}
					_enemigos.Clear();
					_puntuacion += 400;
					_scorePop = 1.0f;
					IniciarFase2Enjambre();
				}
				break;

			case EstadoMisionAr.Fase2Enjambre:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && _eliminadosFase >= 3) { _cajaFaseLanzada = true; LanzarCajaSuministro(1.5f); }
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _colaFase.Count > 0 && _enemigos.Count < 4)
				{
					_timerSpawn = 1.6f;
					var tipo = _colaFase.Dequeue();
					float ang = baseAng + (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
					float rad = tipo == TipoEnemigoAr.DronKamikaze ? 8.6f : 5.6f;
					float alt = tipo == TipoEnemigoAr.TorretaTripode ? 0.04f : (float)GD.RandRange(1.5, 2.5);
					float ySueloAr2 = _arManager != null ? _arManager.AlturaSueloAr : _jugador.GlobalPosition.Y;
					Vector3 pos = new Vector3(_jugador.GlobalPosition.X + Mathf.Cos(ang) * rad, ySueloAr2 + alt, _jugador.GlobalPosition.Z + Mathf.Sin(ang) * rad);
					SpawnearEnemigoMision(tipo, pos, ang, atacarBaliza: false);
				}
				if (_colaFase.Count == 0 && _enemigos.Count == 0) { _puntuacion += 500; _scorePop = 1.0f; IniciarFase3AsaltoAereo(); }
				break;

			case EstadoMisionAr.Fase3AsaltoAereo:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && _eliminadosFase >= 2) { _cajaFaseLanzada = true; LanzarCajaSuministro(0.0f); }
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _colaFase.Count > 0 && _enemigos.Count < 3)
				{
					_timerSpawn = 1.8f;
					var tipo = _colaFase.Dequeue();
					float ang = baseAng + (float)GD.RandRange(-1.4, 1.4);
					float rad = tipo == TipoEnemigoAr.MiniHeliArtillado ? 8.0f : 6.4f;
					float alt = tipo == TipoEnemigoAr.MiniHeliArtillado ? 3.25f : 2.45f;
					float ySueloAr3 = _arManager != null ? _arManager.AlturaSueloAr : _jugador.GlobalPosition.Y;
					Vector3 pos = new Vector3(_jugador.GlobalPosition.X + Mathf.Cos(ang) * rad, ySueloAr3 + alt, _jugador.GlobalPosition.Z + Mathf.Sin(ang) * rad);
					SpawnearEnemigoMision(tipo, pos, ang, atacarBaliza: false);
				}
				if (_colaFase.Count == 0 && _enemigos.Count == 0) { _puntuacion += 650; _scorePop = 1.0f; IniciarFase4JefeNodriza(); }
				break;

			case EstadoMisionAr.Fase4JefeNodriza:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && (_tiempoFase >= 14.0f || _jugador.Salud < _jugador.SaludMax * 0.60f))
				{
					_cajaFaseLanzada = true;
					LanzarCajaSuministro(-1.2f);
				}
				if (_jefeNodriza == null || !IsInstanceValid(_jefeNodriza) || _jefeNodriza.Muerto)
					IniciarSecuenciaVictoria(_origenArena + _fwdArena * 7.5f + Vector3.Up * 3.0f);
				break;
		}

		if (_btnApoyoPesado != null && _btnApoyoPesado.Visible)
		{
			_btnApoyoPesado.Disabled = _cooldownApoyoPesado > 0.0f;
			_btnApoyoPesado.Text = _cooldownApoyoPesado > 0.0f ? $"⚡ {Mathf.CeilToInt(_cooldownApoyoPesado)}s" : "⚡ APOYO";
		}
		_overlayFlotante?.QueueRedraw();
	}
}

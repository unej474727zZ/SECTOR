using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// SIDE QUEST EN MODO AR: "OPERACIÓN PERÍMETRO REAL"
/// Jugable tanto SENTADO (táctil híbrido + giroscopio) como DE PIE sobre la cámara real del Moto G15 o PC.
///
/// 4 FASES COMPLETAS:
///   1. BRECHA DE DRONES (45 s) — Portal holográfico giratorio + Baliza/Núcleo AR defendible + Drones Tácticos y Arañas + Caja de Suministros en paracaídas.
///   2. ENJAMBRE KAMIKAZE Y TORRETAS — Drones Kamikaze 360° con pitido acelerado (radar direccional) + Torretas Trípode láser + Caja de Suministros.
///   3. ASALTO AÉREO + APOYO PESADO AR — 2 Mini-Helis Cañoneros + 2 Drones Pesados con Escudo + Orbe Centinela + Botón de Apoyo Pesado / Ataque Táctico AR.
///   4. JEFE FINAL: DRON NODRIZA + EXTRACCIÓN — 3 Generadores de Escudo orbitales físicamente destructibles conectados con rayos de energía + Slow-Motion explosivo final + Panel animado de Resultados (Puntaje, Combo Máx, Precisión %, Bajas, Baliza %, Tiempo y Rango S/A/B/C).
///
/// Optimizado para Mali-G52 (45–60 FPS): mallas procedurales compartidas sin sombras, cero trabajo cuando está inactiva y restauración garantizada de Engine.TimeScale = 1.0 al salir.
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

	/// <summary>
	/// Caja táctica de suministros que desciende lentamente en paracaídas dentro del espacio real del jugador.
	/// Puede abrirse disparándole, golpeándola o acercándose a menos de 2.1m.
	/// </summary>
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

			var matCaja = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.14f, 0.56f, 0.28f),
				Metallic = 0.35f,
				Roughness = 0.42f,
			};
			var matFranja = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.88f, 0.24f),
			};
			_cajaVisual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.66f, 0.50f, 0.66f) },
				Position = new Vector3(0.0f, 0.28f, 0.0f),
				MaterialOverride = matCaja,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cajaVisual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.70f, 0.09f, 0.70f) },
				Position = new Vector3(0.0f, 0.28f, 0.0f),
				MaterialOverride = matFranja,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cajaVisual.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.52f, OuterRadius = 0.60f, Rings = 14, RingSegments = 6 },
				Position = new Vector3(0.0f, 0.06f, 0.0f),
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(0.32f, 1.0f, 0.58f, 0.82f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			// Paracaídas procedural ligero (cúpula + 4 cuerdas)
			_paracaidas = new Node3D { Position = new Vector3(0.0f, 1.45f, 0.0f) };
			AddChild(_paracaidas);
			var matTela = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.95f, 0.92f, 0.82f, 0.90f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_paracaidas.AddChild(new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.95f, Height = 0.82f, RadialSegments = 10, Rings = 5, IsHemisphere = true },
				Position = new Vector3(0.0f, 0.25f, 0.0f),
				MaterialOverride = matTela,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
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

			AddChild(new Label3D
			{
				Text = "📦 SUMINISTRO AR\n[DISPARA O ACÉRCATE]",
				Position = new Vector3(0.0f, 1.05f, 0.0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0024f,
				FontSize = 24,
				OutlineSize = 6,
				Modulate = new Color(0.45f, 1.0f, 0.62f),
				OutlineModulate = new Color(0.01f, 0.04f, 0.06f, 0.95f),
			});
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

	/// <summary>
	/// Generador de Escudo orbital del Jefe Final Dron Nodriza (3 unidades destructibles con rayo de energía visible).
	/// </summary>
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

			AddChild(new CollisionShape3D
			{
				Shape = new SphereShape3D { Radius = 0.72f },
			});

			_matNucleo = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.24f, 0.96f, 1.00f),
			};
			_nucleo = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.34f, Height = 0.68f, RadialSegments = 10, Rings = 6 },
				MaterialOverride = _matNucleo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_nucleo);

			_anillo = new Node3D();
			AddChild(_anillo);
			var matAro = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.00f, 0.82f, 0.22f),
				Metallic = 0.75f,
				Roughness = 0.25f,
			};
			_anillo.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.50f, Rings = 12, RingSegments = 6 },
				MaterialOverride = matAro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			_barraHp = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = Vector3.One },
				Position = new Vector3(0.0f, 0.72f, 0.0f),
				Scale = new Vector3(0.74f, 0.07f, 0.04f),
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(0.28f, 0.96f, 1.00f),
					NoDepthTest = true,
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_barraHp);

			AddChild(new Label3D
			{
				Text = $"⚡ GENERADOR #{indice + 1}",
				Position = new Vector3(0.0f, 0.95f, 0.0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0022f,
				FontSize = 22,
				OutlineSize = 6,
				Modulate = new Color(0.35f, 0.98f, 1.0f),
				OutlineModulate = new Color(0.01f, 0.04f, 0.08f, 0.95f),
			});

			_rayoEnlace = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = Vector3.One },
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(0.24f, 0.96f, 1.00f, 0.76f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				},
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
				_barraHp.Scale = new Vector3(Mathf.Max(0.02f, 0.74f * r), 0.07f, 0.04f);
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

	// Ancla de la arena en sala (relativa al jugador al iniciar, 100% cómoda sentado o de pie)
	private Vector3 _origenArena;
	private Vector3 _fwdArena = Vector3.Forward;
	private Vector3 _rightArena = Vector3.Right;

	// Baliza/Núcleo AR defendible + Portal holográfico Fase 1
	private Node3D _balizaRaiz;
	private Node3D _balizaCristal;
	private Node3D _balizaAro;
	private MeshInstance3D _balizaBarraHp;
	private StandardMaterial3D _matBalizaBarra;
	private Label3D _balizaLabel;
	private float _balizaHp = 180.0f;
	private float _balizaHpMax = 180.0f;
	private float _balizaFlash = 0.0f;

	private Node3D _portalRaiz;
	private Node3D _portalAroExt;
	private Node3D _portalAroInt;
	private float _portalVfxTimer = 0.0f;

	// Entidades activas de la operación
	private readonly List<EnemigoArProcedural> _enemigos = new();
	private readonly List<GeneradorEscudoAr> _generadores = new();
	private readonly List<CajaSuministroAr> _cajas = new();
	private readonly Queue<TipoEnemigoAr> _colaFase = new();
	private EnemigoArProcedural _jefeNodriza;

	// Estado de fases y métricas
	private float _tiempoFase = 0.0f;
	private float _tiempoTotal = 0.0f;
	private float _timerSpawn = 0.0f;
	private int _totalFaseObjetivo = 0;
	private int _eliminadosFase = 0;
	private bool _cajaFaseLanzada = false;
	private float _overchargeTimer = 0.0f;
	private float _cooldownApoyoPesado = 0.0f;

	// Puntaje, combo y precisión real
	private int _puntuacion = 0;
	private int _comboActual = 0;
	private int _comboMaximo = 0;
	private float _timerCombo = 0.0f;
	private int _bajasTotales = 0;
	private int _disparosJugador = 0;
	private int _impactosJugador = 0;

	// Secuencia slow-motion final (siempre restaurada usando delta sin escala)
	private float _timerSlowMoReal = 0.0f;
	private float _timerResultadoAnim = 0.0f;
	private Vector3 _posExplosionJefe = Vector3.Zero;
	private int _explosionesExtraPendientes = 0;
	private float _timerExplosionExtra = 0.0f;

	// Audio radio táctico dedicada (ElevenLabs WAV si existe)
	private AudioStreamPlayer _canalRadioAr;
	private readonly Dictionary<string, AudioStream> _vocesRadio = new();

	// HUD compacto táctico + Panel animado de Resultados / Derrota
	private CanvasLayer _capaMision;
	private PanelContainer _panelHud;
	private Label _lblFase;
	private Label _lblObjetivo;
	private ProgressBar _barBaliza;
	private Label _lblStats;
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

		_canalRadioAr = new AudioStreamPlayer
		{
			Name = "CanalRadioPerimetroAr",
			VolumeDb = 1.0f,
		};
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
		if (_panelHud != null && _panelHud.Visible && _panelHud.GetGlobalRect().Grow(8.0f).HasPoint(pos))
			return true;
		return false;
	}

	public void RegistrarDisparoJugador()
	{
		if (Estado >= EstadoMisionAr.Fase1Brecha && Estado <= EstadoMisionAr.Fase4JefeNodriza)
		{
			_disparosJugador++;
		}
	}

	public void RegistrarImpactoJugador()
	{
		if (Estado >= EstadoMisionAr.Fase1Brecha && Estado <= EstadoMisionAr.Fase4JefeNodriza)
		{
			_impactosJugador++;
		}
	}

	private void ConstruirUiMision()
	{
		_capaMision = new CanvasLayer { Name = "HudOperacionPerimetroAr", Layer = 96, Visible = false };
		AddChild(_capaMision);

		// 1. Panel táctico compacto superior-derecho (nunca tapa joystick izquierdo ni botones de fuego inferiores!)
		_panelHud = new PanelContainer { Name = "PanelHudPerimetroAr" };
		_panelHud.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.06f, 0.11f, 0.72f),
			BorderColor = new Color(0.30f, 0.96f, 1.00f, 0.85f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
		});
		_capaMision.AddChild(_panelHud);

		var vHud = new VBoxContainer();
		vHud.AddThemeConstantOverride("separation", 4);
		_panelHud.AddChild(vHud);

		_lblFase = new Label { Text = "🎖️ OPERACIÓN PERÍMETRO REAL · FASE 1/4" };
		_lblFase.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f));
		_lblFase.AddThemeConstantOverride("outline_size", 2);
		_lblFase.AddThemeColorOverride("font_outline_color", Colors.Black);
		vHud.AddChild(_lblFase);

		_lblObjetivo = new Label { Text = "Defiende la Baliza AR · 45s" };
		_lblObjetivo.AddThemeColorOverride("font_color", Colors.White);
		_lblObjetivo.AddThemeConstantOverride("outline_size", 2);
		_lblObjetivo.AddThemeColorOverride("font_outline_color", Colors.Black);
		vHud.AddChild(_lblObjetivo);

		_barBaliza = new ProgressBar
		{
			MinValue = 0,
			MaxValue = 100,
			Value = 100,
			ShowPercentage = true,
			CustomMinimumSize = new Vector2(210, 18),
		};
		_barBaliza.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.08f, 0.12f, 0.18f, 0.90f), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
		_barBaliza.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.20f, 0.88f, 1.00f, 0.95f), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
		vHud.AddChild(_barBaliza);

		_lblStats = new Label { Text = "PTS: 0 · COMBO x1 · BAJAS: 0" };
		_lblStats.AddThemeColorOverride("font_color", new Color(0.55f, 1.0f, 0.78f));
		_lblStats.AddThemeConstantOverride("outline_size", 2);
		_lblStats.AddThemeColorOverride("font_outline_color", Colors.Black);
		vHud.AddChild(_lblStats);

		var hBtns = new HBoxContainer();
		hBtns.AddThemeConstantOverride("separation", 6);
		vHud.AddChild(hBtns);

		_btnApoyoPesado = CrearBotonTactico("🚀 APOYO PESADO AR", new Color(0.92f, 0.50f, 0.10f));
		_btnApoyoPesado.Visible = false;
		_btnApoyoPesado.Pressed += ActivarApoyoPesadoAr;
		hBtns.AddChild(_btnApoyoPesado);

		_btnAbortar = CrearBotonTactico("✖ ABORTAR", new Color(0.75f, 0.16f, 0.22f));
		_btnAbortar.Pressed += () => DetenerMision(silencioso: false);
		hBtns.AddChild(_btnAbortar);

		// 2. Panel centrado animado de Resultados / Derrota
		_panelResultado = new PanelContainer { Name = "PanelResultadosPerimetroAr", Visible = false };
		_panelResultado.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.07f, 0.13f, 0.94f),
			BorderColor = new Color(1.00f, 0.84f, 0.26f, 0.96f),
			BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
		});
		_capaMision.AddChild(_panelResultado);

		var vRes = new VBoxContainer();
		vRes.AddThemeConstantOverride("separation", 10);
		_panelResultado.AddChild(vRes);

		_lblResTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "🏆 OPERACIÓN PERÍMETRO REAL COMPLETADA" };
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.28f));
		_lblResTitulo.AddThemeConstantOverride("outline_size", 3);
		_lblResTitulo.AddThemeColorOverride("font_outline_color", Colors.Black);
		vRes.AddChild(_lblResTitulo);

		_lblResRango = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "RANGO: S" };
		_lblResRango.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.65f));
		_lblResRango.AddThemeConstantOverride("outline_size", 4);
		_lblResRango.AddThemeColorOverride("font_outline_color", Colors.Black);
		vRes.AddChild(_lblResRango);

		_lblResDetalle = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResDetalle.AddThemeColorOverride("font_color", Colors.White);
		vRes.AddChild(_lblResDetalle);

		var hResBtns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hResBtns.AddThemeConstantOverride("separation", 12);
		vRes.AddChild(hResBtns);

		_btnRejugar = CrearBotonTactico("🔄 REJUGAR", new Color(0.10f, 0.62f, 0.40f));
		_btnRejugar.Pressed += IniciarMision;
		hResBtns.AddChild(_btnRejugar);

		_btnVolverAr = CrearBotonTactico("📷 AR LIBRE", new Color(0.14f, 0.52f, 0.86f));
		_btnVolverAr.Pressed += () => DetenerMision(silencioso: true);
		hResBtns.AddChild(_btnVolverAr);

		_btnSalirMundo = CrearBotonTactico("🏙️ SALIR AL MUNDO", new Color(0.68f, 0.20f, 0.24f));
		_btnSalirMundo.Pressed += () =>
		{
			DetenerMision(silencioso: true);
			_arManager?.DesactivarModoAr();
		};
		hResBtns.AddChild(_btnSalirMundo);
	}

	private static Button CrearBotonTactico(string texto, Color colorBase)
	{
		var b = new Button { Text = texto, FocusMode = Control.FocusModeEnum.None };
		StyleBoxFlat Mk(float a) => new()
		{
			BgColor = new Color(colorBase.R, colorBase.G, colorBase.B, a),
			BorderColor = colorBase.Lightened(0.35f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 5, ContentMarginBottom = 5,
		};
		b.AddThemeStyleboxOverride("normal", Mk(0.84f));
		b.AddThemeStyleboxOverride("hover", Mk(0.96f));
		b.AddThemeStyleboxOverride("pressed", Mk(1.0f));
		b.AddThemeColorOverride("font_color", Colors.White);
		return b;
	}

	private void ActualizarLayoutUi()
	{
		var vp = GetViewport();
		if (vp == null || _panelHud == null || _panelResultado == null) return;
		Vector2 sz = vp.GetVisibleRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultVpSize = sz;

		float esc = _esAndroid
			? Mathf.Clamp(sz.Y / 540.0f, 1.40f, 2.15f)
			: Mathf.Clamp(sz.Y / 700.0f, 0.95f, 1.35f);

		float hudW = Mathf.Clamp((_esAndroid ? 268.0f : 310.0f) * esc, 250.0f, sz.X * 0.44f);
		float mX = Mathf.Round(16.0f * esc);
		// Colocar arriba-derecha (debajo de los botones pequeños de AR superior-derecha o centrado-derecha, sin tapar joystick/fuego)
		float topY = Mathf.Round((_esAndroid ? 14.0f : 14.0f) * esc);
		_panelHud.Position = new Vector2(sz.X - hudW - mX, topY);
		_panelHud.CustomMinimumSize = new Vector2(hudW, 0);
		_panelHud.Size = new Vector2(hudW, _panelHud.Size.Y);

		int fsTit = Mathf.Max(13, Mathf.RoundToInt(13.0f * esc));
		int fsSub = Mathf.Max(11, Mathf.RoundToInt(11.4f * esc));
		_lblFase?.AddThemeFontSizeOverride("font_size", fsTit);
		_lblObjetivo?.AddThemeFontSizeOverride("font_size", fsSub);
		_lblStats?.AddThemeFontSizeOverride("font_size", fsSub);
		_btnApoyoPesado?.AddThemeFontSizeOverride("font_size", fsSub);
		_btnAbortar?.AddThemeFontSizeOverride("font_size", fsSub);

		float resW = Mathf.Clamp(440.0f * esc, 360.0f, sz.X * 0.86f);
		float resH = Mathf.Clamp(320.0f * esc, 260.0f, sz.Y * 0.82f);
		_panelResultado.Position = new Vector2((sz.X - resW) * 0.5f, (sz.Y - resH) * 0.5f);
		_panelResultado.Size = new Vector2(resW, resH);
		_lblResTitulo?.AddThemeFontSizeOverride("font_size", Mathf.Max(16, Mathf.RoundToInt(16.5f * esc)));
		_lblResRango?.AddThemeFontSizeOverride("font_size", Mathf.Max(26, Mathf.RoundToInt(30.0f * esc)));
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

		// Fijar el centro de la arena frente a la orientación actual (cómodo sentado o de pie!)
		Camera3D cam = GetViewport()?.GetCamera3D() ?? _jugador.CamaraPrincipal;
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		_fwdArena = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		_rightArena = new Vector3(-_fwdArena.Z, 0.0f, _fwdArena.X);
		_origenArena = _jugador.GlobalPosition;

		_balizaHpMax = 180.0f;
		_balizaHp = _balizaHpMax;
		_puntuacion = 0;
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
		if (_panelHud != null) _panelHud.Visible = true;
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
			_mundo?.Combate?.MostrarAlerta("🎖️ OPERACIÓN PERÍMETRO REAL ABORTADA · Volviendo a AR Libre", 2.0f);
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
		var matHaz = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.22f, 0.92f, 1.00f, 0.26f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};

		_balizaRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.56f, Height = 0.24f, RadialSegments = 10 },
			Position = new Vector3(0.0f, 0.12f, 0.0f),
			MaterialOverride = matBase,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_balizaCristal = new Node3D { Position = new Vector3(0.0f, 0.96f, 0.0f) };
		_balizaRaiz.AddChild(_balizaCristal);
		_balizaCristal.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.76f, 0.32f) },
			RotationDegrees = new Vector3(16.0f, 45.0f, 16.0f),
			MaterialOverride = matCristal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_balizaAro = new Node3D { Position = new Vector3(0.0f, 0.96f, 0.0f) };
		_balizaRaiz.AddChild(_balizaAro);
		_balizaAro.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.58f, OuterRadius = 0.64f, Rings = 14, RingSegments = 6 },
			MaterialOverride = matCristal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_balizaRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.22f, Height = 5.5f, RadialSegments = 8 },
			Position = new Vector3(0.0f, 2.85f, 0.0f),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_matBalizaBarra = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.24f, 0.96f, 1.00f),
			NoDepthTest = true,
		};
		_balizaBarraHp = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = Vector3.One },
			Position = new Vector3(0.0f, 1.72f, 0.0f),
			Scale = new Vector3(1.10f, 0.09f, 0.04f),
			MaterialOverride = _matBalizaBarra,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_balizaRaiz.AddChild(_balizaBarraHp);

		_balizaLabel = new Label3D
		{
			Text = "🔷 BALIZA PERÍMETRO · 100%",
			Position = new Vector3(0.0f, 2.02f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0024f,
			FontSize = 24,
			OutlineSize = 6,
			Modulate = new Color(0.42f, 0.98f, 1.0f),
			OutlineModulate = new Color(0.01f, 0.04f, 0.08f, 0.96f),
		};
		_balizaRaiz.AddChild(_balizaLabel);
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
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.76f, 0.24f, 1.00f, 0.90f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_portalAroInt = new Node3D();
		_portalRaiz.AddChild(_portalAroInt);
		_portalAroInt.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 1.05f, Rings = 14, RingSegments = 6 },
			RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.26f, 0.94f, 1.00f, 0.86f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_portalRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.38f, BottomRadius = 1.38f, Height = 0.05f, RadialSegments = 12 },
			RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.45f, 0.14f, 0.85f, 0.42f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_portalRaiz.AddChild(new Label3D
		{
			Text = "🌀 BRECHA DIMENSIONAL ACTIVA",
			Position = new Vector3(0.0f, 2.05f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0024f,
			FontSize = 24,
			OutlineSize = 6,
			Modulate = new Color(0.86f, 0.56f, 1.0f),
			OutlineModulate = new Color(0.02f, 0.02f, 0.06f, 0.95f),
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
		if (_balizaHp <= 0.0f)
		{
			ActivarDerrota("💥 LA BALIZA PERÍMETRO FUE DESTRUIDA");
		}
	}

	private void ActualizarVisualBaliza()
	{
		float ratio = Mathf.Clamp(_balizaHp / Mathf.Max(1.0f, _balizaHpMax), 0.0f, 1.0f);
		if (_barBaliza != null) _barBaliza.Value = ratio * 100.0f;
		if (_balizaBarraHp != null && _matBalizaBarra != null)
		{
			_balizaBarraHp.Scale = new Vector3(Mathf.Max(0.02f, 1.10f * ratio), 0.09f, 0.04f);
			_matBalizaBarra.AlbedoColor = ratio > 0.55f
				? new Color(0.24f, 0.96f, 1.00f)
				: (ratio > 0.25f ? new Color(1.0f, 0.84f, 0.20f) : new Color(1.0f, 0.20f, 0.16f));
		}
		if (_balizaLabel != null)
		{
			_balizaLabel.Text = $"🔷 BALIZA PERÍMETRO · {Mathf.RoundToInt(ratio * 100.0f)}%";
		}
	}

	private void LanzarCajaSuministro(float latOffset)
	{
		if (_jugador == null) return;
		Vector3 posSuelo = _origenArena + _fwdArena * 4.4f + _rightArena * latOffset;
		float ySuelo = _jugador.GlobalPosition.Y;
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
			ActualizarVisualBaliza();
			_mundo?.Gestor?.CrearPuffVfx(posImp, Vector3.Up * 2.0f, 0.38f, 1.85f, 0.38f, new Color(0.36f, 1.0f, 0.62f, 0.95f), true);
			_mundo?.Gestor?.CrearOndaChoqueHorizontal(posImp, 3.0f, 0.26f);
			_mundo?.Gestor?.Audio?.ReproducirBaja(true);
			_mundo?.Combate?.MostrarAlerta("📦 ¡SUMINISTRO AR RECOGIDO! +38 HP · +35% Baliza · +4 RPG/C4 · SOBRECARGA 10s", 2.8f);
		};
		_cajas.Add(caja);
		_mundo?.Combate?.MostrarAlerta("🪂 ¡CAJA DE SUMINISTROS EN PARACAÍDAS! Dispárale o acércate para recogerla", 2.4f);
	}

	private EnemigoArProcedural SpawnearEnemigoMision(
		TipoEnemigoAr tipo,
		Vector3 pos,
		float ang,
		bool atacarBaliza = false,
		bool esJefe = false)
	{
		var e = new EnemigoArProcedural();
		AddChild(e);
		e.Inicializar(tipo, pos, ang, _jugador, _mundo.Combate, _mundo.Gestor);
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

			if (muerto == _jefeNodriza)
			{
				IniciarSecuenciaVictoria(muerto.GlobalPosition);
			}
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
		_mundo?.Combate?.MostrarAlerta("🎖️ FASE 1/4 · BRECHA DE DRONES: ¡Defiende la Baliza AR durante 45 segundos!", 3.2f);
		ActualizarHudTexto();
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
			TipoEnemigoAr.DronKamikaze,
			TipoEnemigoAr.TorretaTripode,
			TipoEnemigoAr.DronKamikaze,
			TipoEnemigoAr.TorretaTripode,
			TipoEnemigoAr.DronKamikaze,
			TipoEnemigoAr.DronKamikaze,
			TipoEnemigoAr.TorretaTripode,
			TipoEnemigoAr.DronKamikaze,
		};
		foreach (var t in oleada2) _colaFase.Enqueue(t);
		_totalFaseObjetivo = oleada2.Length;

		ReproducirRadio("fase2_kamikaze");
		_mundo?.Combate?.MostrarAlerta("🎖️ FASE 2/4 · ENJAMBRE KAMIKAZE 360° Y TORRETAS — ¡Vigila el radar direccional!", 3.2f);
		ActualizarHudTexto();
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
			TipoEnemigoAr.MiniHeliArtillado,
			TipoEnemigoAr.DronPesado,
			TipoEnemigoAr.OrbeCentinela,
			TipoEnemigoAr.MiniHeliArtillado,
			TipoEnemigoAr.DronPesado,
		};
		foreach (var t in oleada3) _colaFase.Enqueue(t);
		_totalFaseObjetivo = oleada3.Length;

		// Desbloquear Apoyo Pesado AR (recarga RPG/C4 + botón de Ataque Táctico Aéreo)
		_jugador?.AgregarMunicionPesada(6, 4);
		_cooldownApoyoPesado = 0.0f;
		if (_btnApoyoPesado != null) _btnApoyoPesado.Visible = true;

		ReproducirRadio("fase3_asalto");
		_mundo?.Combate?.MostrarAlerta("🎖️ FASE 3/4 · ASALTO AÉREO — ¡Apoyo Pesado AR desbloqueado (RPG/DShK + Ataque Táctico)!", 3.4f);
		ActualizarHudTexto();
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
		_jefeNodriza.ConfigurarEscaladoMision(1.65f, 1.25f, "👑 JEFE NODRIZA · PERÍMETRO REAL", 1200);
		_jefeNodriza.EscudoInvulnerablePorGeneradores = true;
		_jefeNodriza.AlDesplegarKamikaze += posDrop =>
		{
			if (Estado != EstadoMisionAr.Fase4JefeNodriza) return;
			int kamsVivos = 0;
			foreach (var en in _enemigos) if (en != null && !en.Muerto && en.Tipo == TipoEnemigoAr.DronKamikaze) kamsVivos++;
			if (kamsVivos >= 2) return;
			SpawnearEnemigoMision(TipoEnemigoAr.DronKamikaze, posDrop, (float)GD.RandRange(0.0, Mathf.Tau), atacarBaliza: false);
			_mundo?.Combate?.MostrarAlerta("⚠ ¡EL JEFE NODRIZA DESPLEGÓ UN KAMIKAZE FPV!", 1.8f);
		};

		// Crear 3 Generadores de Escudo orbitales físicamente destructibles
		for (int i = 0; i < 3; i++)
		{
			var gen = new GeneradorEscudoAr();
			AddChild(gen);
			gen.Inicializar(_jefeNodriza, i, _mundo.Gestor);
			gen.AlDestruirse += (g, posG) =>
			{
				_generadores.Remove(g);
				_puntuacion += 250;
				_comboActual++;
				if (_comboActual > _comboMaximo) _comboMaximo = _comboActual;
				_timerCombo = 5.5f;

				int rest = _generadores.Count;
				if (rest > 0)
				{
					_mundo?.Combate?.MostrarAlerta($"⚡ ¡GENERADOR DESTRUIDO! Quedan {rest} generadores orbitales (+250 pts)", 2.2f);
				}
				else if (_jefeNodriza != null && IsInstanceValid(_jefeNodriza) && !_jefeNodriza.Muerto)
				{
					_jefeNodriza.RomperEscudoPorGeneradores();
					_mundo?.Combate?.MostrarAlerta("💥 ¡TODOS LOS GENERADORES CAÍDOS! ¡ESCUDO DEL JEFE NODRIZA DESTRUIDO — FUEGO A DISCRECIÓN!", 3.2f);
				}
			};
			_generadores.Add(gen);
		}

		ReproducirRadio("fase4_nodriza");
		_mundo?.Combate?.MostrarAlerta("👑 FASE 4/4 · JEFE FINAL: DRON NODRIZA — ¡Destruye sus 3 Generadores de Escudo orbitales!", 3.6f);
		ActualizarHudTexto();
	}

	private void ActivarApoyoPesadoAr()
	{
		if (_cooldownApoyoPesado > 0.0f || _jugador == null || _mundo == null) return;
		_cooldownApoyoPesado = 16.0f;

		// Recarga pesada + ataque táctico orbital dirigido al mayor peligro AR activo
		_jugador.AgregarMunicionPesada(3, 2);
		_jugador.EquiparArmaPesadaAr(usarTwinDshk: Estado == EstadoMisionAr.Fase3AsaltoAereo);

		Vector3 objetivo = _origenArena + _fwdArena * 7.2f + Vector3.Up * 2.5f;
		if (_generadores.Count > 0 && _generadores[0] != null && IsInstanceValid(_generadores[0]))
		{
			objetivo = _generadores[0].GlobalPosition;
		}
		else if (_enemigos.Count > 0 && _enemigos[0] != null && IsInstanceValid(_enemigos[0]))
		{
			objetivo = _enemigos[0].GlobalPosition;
		}

		_mundo.Gestor?.CrearPuffVfx(objetivo, Vector3.Up * 3.0f, 0.75f, 4.6f, 0.55f, new Color(1.0f, 0.58f, 0.14f, 0.96f), true);
		_mundo.Gestor?.CrearOndaChoqueHorizontal(objetivo, 8.5f, 0.45f);
		_mundo.Gestor?.CrearFlashLuzTemporal(objetivo, 26.0f, 14.0f, 0.35f);
		_mundo.Gestor?.Audio?.ReproducirExplosionAr(1.85f);
		AplicarExplosion(objetivo, 7.5f, 95.0f, 12.0f);
		_mundo.Combate?.MostrarAlerta("🚀 ¡APOYO PESADO AR IMPACTANDO! Armamento pesado equipado y munición recargada", 2.6f);
	}

	private void IniciarSecuenciaVictoria(Vector3 posJefe)
	{
		Estado = EstadoMisionAr.SecuenciaVictoria;
		_posExplosionJefe = posJefe;
		_timerSlowMoReal = 1.15f;
		_explosionesExtraPendientes = 4;
		_timerExplosionExtra = 0.14f;

		// Limpiar minions restantes para celebrar la victoria
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var en = _enemigos[i];
			if (en != null && IsInstanceValid(en) && !en.Muerto) en.RecibirDano(999.0f, en.GlobalPosition, Vector3.Up * 4.0f, true);
		}
		_enemigos.Clear();

		Engine.TimeScale = 0.25;
		_mundo?.Gestor?.CrearOndaChoqueHorizontal(posJefe, 11.0f, 0.65f);
		_mundo?.Gestor?.CrearFlashLuzTemporal(posJefe, 32.0f, 18.0f, 0.48f);
		_mundo?.Gestor?.Audio?.ReproducirExplosionAr(2.2f);
		_mundo?.Combate?.MostrarAlerta("🏆 ¡JEFE NODRIZA DESTRUIDO! EXTRACCIÓN CONFIRMADA", 3.4f);
		ReproducirRadio("victoria_extraccion");
	}

	private void MostrarPanelResultados(bool victoria, string motivoDerrota = "")
	{
		Engine.TimeScale = 1.0;
		Estado = victoria ? EstadoMisionAr.Resultados : EstadoMisionAr.Derrota;
		_timerResultadoAnim = 0.0f;

		float prec = _disparosJugador > 0 ? Mathf.Clamp((_impactosJugador * 100.0f) / _disparosJugador, 0.0f, 100.0f) : 100.0f;
		float balizaPct = Mathf.Clamp((_balizaHp / Mathf.Max(1.0f, _balizaHpMax)) * 100.0f, 0.0f, 100.0f);
		if (victoria)
		{
			_puntuacion += Mathf.RoundToInt(balizaPct * 12.0f + prec * 8.0f);
		}

		string rango = "C";
		Color colRango = new Color(0.86f, 0.56f, 0.34f);
		if (victoria)
		{
			if (_puntuacion >= 5600 && balizaPct >= 65.0f) { rango = "S"; colRango = new Color(1.0f, 0.88f, 0.22f); }
			else if (_puntuacion >= 4000) { rango = "A"; colRango = new Color(0.32f, 1.0f, 0.62f); }
			else if (_puntuacion >= 2600) { rango = "B"; colRango = new Color(0.38f, 0.86f, 1.0f); }
		}
		else
		{
			rango = "K.O.";
			colRango = new Color(1.0f, 0.28f, 0.24f);
		}

		int mins = (int)(_tiempoTotal / 60.0f);
		int segs = (int)(_tiempoTotal % 60.0f);

		if (_lblResTitulo != null)
			_lblResTitulo.Text = victoria ? "🏆 OPERACIÓN PERÍMETRO REAL · COMPLETADA" : $"✖ OPERACIÓN FALLIDA · {motivoDerrota}";
		if (_lblResRango != null)
		{
			_lblResRango.Text = victoria ? $"★ RANGO {rango} ★" : "⚠ PERÍMETRO PERDIDO";
			_lblResRango.AddThemeColorOverride("font_color", colRango);
		}
		if (_lblResDetalle != null)
		{
			_lblResDetalle.Text =
				$"PUNTUACIÓN TOTAL: {_puntuacion:N0} PTS\n" +
				$"COMBO MÁXIMO: x{Mathf.Max(1, _comboMaximo)}   ·   PRECISIÓN: {prec:F0}%\n" +
				$"BAJAS CONFIRMADAS: {_bajasTotales}   ·   BALIZA: {balizaPct:F0}%\n" +
				$"TIEMPO DE OPERACIÓN: {mins:D2}:{segs:D2}";
		}
		if (_panelHud != null) _panelHud.Visible = false;
		if (_panelResultado != null)
		{
			_panelResultado.Visible = true;
			_panelResultado.Modulate = new Color(1, 1, 1, 0);
		}
		ActualizarLayoutUi();
		TelemetriaLive.Info("AR_QUEST", $"OPERACION_FIN | win={victoria} rango={rango} pts={_puntuacion} bajas={_bajasTotales} prec={prec:F0}% baliza={balizaPct:F0}%");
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
			{
				c.Abrir(centro);
			}
		}
	}

	private void ActualizarHudTexto()
	{
		if (_lblFase == null || _lblObjetivo == null || _lblStats == null) return;
		switch (Estado)
		{
			case EstadoMisionAr.Fase1Brecha:
				_lblFase.Text = "🎖️ FASE 1/4 · BRECHA DE DRONES";
				_lblObjetivo.Text = $"Defiende la Baliza AR · {Mathf.CeilToInt(Mathf.Max(0.0f, _tiempoFase))}s restantes";
				break;
			case EstadoMisionAr.Fase2Enjambre:
				_lblFase.Text = "🎖️ FASE 2/4 · ENJAMBRE KAMIKAZE 360°";
				_lblObjetivo.Text = $"Elimina Kamikazes y Torretas · {Mathf.Max(0, _totalFaseObjetivo - _eliminadosFase)} restantes";
				break;
			case EstadoMisionAr.Fase3AsaltoAereo:
				_lblFase.Text = "🎖️ FASE 3/4 · ASALTO AÉREO";
				_lblObjetivo.Text = $"Derriba Mini-Helis y Escudos · {Mathf.Max(0, _totalFaseObjetivo - _eliminadosFase)} restantes";
				break;
			case EstadoMisionAr.Fase4JefeNodriza:
				_lblFase.Text = "👑 FASE 4/4 · JEFE DRON NODRIZA";
				_lblObjetivo.Text = _generadores.Count > 0
					? $"Destruye los {_generadores.Count} Generadores de Escudo orbitales"
					: "¡Escudo caído! Destruye al Jefe Dron Nodriza";
				break;
		}
		string overTxt = _overchargeTimer > 0.0f ? $" · ⚡x1.4 ({_overchargeTimer:F0}s)" : "";
		_lblStats.Text = $"PTS: {_puntuacion:N0} · COMBO x{Mathf.Max(1, _comboActual)} · BAJAS: {_bajasTotales}{overTxt}";
		if (_btnApoyoPesado != null && _btnApoyoPesado.Visible)
		{
			_btnApoyoPesado.Disabled = _cooldownApoyoPesado > 0.0f;
			_btnApoyoPesado.Text = _cooldownApoyoPesado > 0.0f
				? $"🚀 APOYO ({Mathf.CeilToInt(_cooldownApoyoPesado)}s)"
				: "🚀 APOYO PESADO AR";
		}
	}

	public override void _Process(double delta)
	{
		if (!Activa) return;

		double scale = Math.Max(0.05, Engine.TimeScale);
		float dtReal = Mathf.Clamp((float)(delta / scale), 0.001f, 0.08f);
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);

		var vp = GetViewport();
		if (vp != null && vp.GetVisibleRect().Size.DistanceSquaredTo(_ultVpSize) > 4.0f)
			ActualizarLayoutUi();

		// Animar Baliza AR
		if (_balizaRaiz != null && IsInstanceValid(_balizaRaiz))
		{
			_balizaCristal?.RotateY(dt * 1.9f);
			if (_balizaAro != null)
			{
				_balizaAro.RotateY(-dt * 2.5f);
				_balizaAro.RotateX(dt * 1.2f);
			}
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

		// Animar Portal de Brecha Fase 1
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

		// Recolección por proximidad de Cajas de Suministro en paracaídas
		if (_jugador != null && _cajas.Count > 0)
		{
			for (int i = _cajas.Count - 1; i >= 0; i--)
			{
				var c = _cajas[i];
				if (c == null || !IsInstanceValid(c) || c.Recogida) { _cajas.RemoveAt(i); continue; }
				if (c.GlobalPosition.DistanceSquaredTo(_jugador.GlobalPosition) <= 2.25f * 2.25f)
				{
					c.Abrir(c.GlobalPosition + Vector3.Up * 0.4f);
				}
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
			if (_timerSlowMoReal <= 0.0f)
			{
				MostrarPanelResultados(victoria: true);
			}
			return;
		}

		if (Estado == EstadoMisionAr.Resultados || Estado == EstadoMisionAr.Derrota)
		{
			_timerResultadoAnim = Mathf.Min(1.0f, _timerResultadoAnim + dtReal * 2.4f);
			if (_panelResultado != null)
				_panelResultado.Modulate = new Color(1, 1, 1, _timerResultadoAnim);
			return;
		}

		if (_jugador != null && _jugador.EstaMuerto)
		{
			ActivarDerrota("💀 OPERADOR CAÍDO EN COMBATE");
			return;
		}

		_tiempoTotal += dt;
		if (_overchargeTimer > 0.0f) _overchargeTimer = Mathf.Max(0.0f, _overchargeTimer - dt);
		if (_cooldownApoyoPesado > 0.0f) _cooldownApoyoPesado = Mathf.Max(0.0f, _cooldownApoyoPesado - dt);
		if (_timerCombo > 0.0f)
		{
			_timerCombo -= dt;
			if (_timerCombo <= 0.0f) _comboActual = 0;
		}

		// Limpiar referencias inválidas
		for (int i = _enemigos.Count - 1; i >= 0; i--)
			if (_enemigos[i] == null || !IsInstanceValid(_enemigos[i]) || _enemigos[i].Muerto)
				_enemigos.RemoveAt(i);

		float baseAng = Mathf.Atan2(_fwdArena.Z, _fwdArena.X);

		switch (Estado)
		{
			case EstadoMisionAr.Fase1Brecha:
				_tiempoFase -= dt;
				if (!_cajaFaseLanzada && _tiempoFase <= 24.0f)
				{
					_cajaFaseLanzada = true;
					LanzarCajaSuministro(-1.4f);
				}
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _enemigos.Count < 4 && _tiempoFase > 4.0f)
				{
					_timerSpawn = _esAndroid ? 3.8f : 3.2f;
					bool esArana = (GD.Randf() < 0.36f);
					Vector3 posSp = _portalRaiz != null && IsInstanceValid(_portalRaiz)
						? _portalRaiz.GlobalPosition + new Vector3((float)GD.RandRange(-1.2, 1.2), esArana ? -2.35f : (float)GD.RandRange(-0.4, 0.6), (float)GD.RandRange(-0.6, 0.6))
						: _origenArena + _fwdArena * 7.2f + Vector3.Up * (esArana ? 0.05f : 2.3f);
					if (esArana) posSp.Y = _jugador.GlobalPosition.Y + 0.04f;
					bool atacarBaliza = GD.Randf() < 0.65f;
					SpawnearEnemigoMision(esArana ? TipoEnemigoAr.AranaMecanica : TipoEnemigoAr.DronTactico, posSp, baseAng + (float)GD.RandRange(-0.8, 0.8), atacarBaliza: atacarBaliza);
				}
				if (_tiempoFase <= 0.0f)
				{
					// Brecha sellada: desintegrar rezagados de Fase 1 con pulso de cierre sin inflar bajas/combo y avanzar a Fase 2!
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
					IniciarFase2Enjambre();
				}
				break;

			case EstadoMisionAr.Fase2Enjambre:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && _eliminadosFase >= 3)
				{
					_cajaFaseLanzada = true;
					LanzarCajaSuministro(1.5f);
				}
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _colaFase.Count > 0 && _enemigos.Count < 4)
				{
					_timerSpawn = 1.6f;
					var tipo = _colaFase.Dequeue();
					float ang = baseAng + (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
					float rad = tipo == TipoEnemigoAr.DronKamikaze ? 8.6f : 5.6f;
					float alt = tipo == TipoEnemigoAr.TorretaTripode ? 0.04f : (float)GD.RandRange(1.5, 2.5);
					Vector3 pos = _jugador.GlobalPosition + new Vector3(Mathf.Cos(ang) * rad, alt, Mathf.Sin(ang) * rad);
					SpawnearEnemigoMision(tipo, pos, ang, atacarBaliza: false);
				}
				if (_colaFase.Count == 0 && _enemigos.Count == 0)
				{
					_puntuacion += 500;
					IniciarFase3AsaltoAereo();
				}
				break;

			case EstadoMisionAr.Fase3AsaltoAereo:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && _eliminadosFase >= 2)
				{
					_cajaFaseLanzada = true;
					LanzarCajaSuministro(0.0f);
				}
				_timerSpawn -= dt;
				if (_timerSpawn <= 0.0f && _colaFase.Count > 0 && _enemigos.Count < 3)
				{
					_timerSpawn = 1.8f;
					var tipo = _colaFase.Dequeue();
					float ang = baseAng + (float)GD.RandRange(-1.4, 1.4);
					float rad = tipo == TipoEnemigoAr.MiniHeliArtillado ? 8.0f : 6.4f;
					float alt = tipo == TipoEnemigoAr.MiniHeliArtillado ? 3.25f : 2.45f;
					Vector3 pos = _jugador.GlobalPosition + new Vector3(Mathf.Cos(ang) * rad, alt, Mathf.Sin(ang) * rad);
					SpawnearEnemigoMision(tipo, pos, ang, atacarBaliza: false);
				}
				if (_colaFase.Count == 0 && _enemigos.Count == 0)
				{
					_puntuacion += 650;
					IniciarFase4JefeNodriza();
				}
				break;

			case EstadoMisionAr.Fase4JefeNodriza:
				_tiempoFase += dt;
				if (!_cajaFaseLanzada && (_tiempoFase >= 14.0f || _jugador.Salud < _jugador.SaludMax * 0.60f))
				{
					_cajaFaseLanzada = true;
					LanzarCajaSuministro(-1.2f);
				}
				if (_jefeNodriza == null || !IsInstanceValid(_jefeNodriza) || _jefeNodriza.Muerto)
				{
					IniciarSecuenciaVictoria(_origenArena + _fwdArena * 7.5f + Vector3.Up * 3.0f);
				}
				break;
		}

		ActualizarHudTexto();
	}
}

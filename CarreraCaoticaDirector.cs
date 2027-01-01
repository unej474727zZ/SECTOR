using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Director completo del modo "CARRERAS CAÓTICAS" (Sector 5 · Maracay Destructible):
/// - Menú pre-carrera para elegir:
///   • 3 Superdeportivos / Deportivos (Ferrari SF90 XX Stradale, McLaren 650S GT3, Deportivo Coupé GT)
///   • 4 Sub-modos: Circuito 2 Vueltas vs IA, Circuito 3 Vueltas vs IA, Drift & Donuts 2:30, Contrarreloj
///   • Clima físico: Nieve + Granizo (por defecto), Tormenta de Nieve, Nevada, Noche Neón, Tormenta Eléctrica, Día, Huracán
///   • Nivel de Caos: Normal vs 🔥 CAOS HARD (tráfico loco, explosiones de cruce, meteoritos, sismos y barriles ardientes)
/// - Generación dinámica de rutas sobre el grafo real de calles de Maracay (con fallback limpio a avenidas verificadas).
/// - Arcos neón 3D de checkpoint + guía GPS 3D (RutaMision3D) + 3 superdeportivos IA rivales con física Jolt real.
/// - Sistema de Drift & Donuts 360° con multiplicador ×1..×8, cronómetro, velocímetro/Nitro/Agarre HUD y Podio final.
/// </summary>
public partial class CarreraCaoticaDirector : Node3D
{
	public enum EstadoCarrera
	{
		Configuracion = 0,
		CuentaRegresiva = 1,
		Corriendo = 2,
		Resultados = 3
	}

	private sealed class SupercarInfo
	{
		public string Nombre;
		public string Subtitulo;
		public VehiculoUrbano.TipoVehiculoUrbano Tipo;
		public Color Acento;
		public int Vel;
		public int Acel;
		public int Manejo;
		public int Drift;
	}

	private sealed class ClimaCarreraInfo
	{
		public int PresetId;
		public string Nombre;
		public string Resumen;
	}

	private sealed class RivalIa
	{
		public string Nombre;
		public VehiculoUrbano Veh;
		public int CheckpointIdx;
		public int Vuelta;
		public float DistSiguiente;
		public float VelocidadObjetivoBase;
		public float TimerAtasco;
		public Vector3 UltimaPos;
		public bool Finalizo;
		public float TiempoFinal;
	}

	private sealed class EventoCaosActivo
	{
		public int Tipo; // 0=Explosión cruce, 1=Meteorito, 2=Barril ardiente
		public Vector3 PosObjetivo;
		public Vector3 PosInicio;
		public Node3D Nodo;
		public float Edad;
		public float DuracionAviso;
		public bool Detonado;
	}

	private static readonly SupercarInfo[] Supercars =
	{
		new() { Nombre = "SF90 XX Stradale", Subtitulo = "1,030 HP · Híbrido V8 · Equilibrio total", Tipo = VehiculoUrbano.TipoVehiculoUrbano.SuperFerrariSF90, Acento = new Color(1.0f, 0.14f, 0.24f), Vel = 94, Acel = 92, Manejo = 92, Drift = 88 },
		new() { Nombre = "650S GT3", Subtitulo = "Aero GT3 · Máximo agarre en curva", Tipo = VehiculoUrbano.TipoVehiculoUrbano.SuperMcLaren650S, Acento = new Color(1.0f, 0.50f, 0.06f), Vel = 89, Acel = 90, Manejo = 99, Drift = 84 },
		new() { Nombre = "Deportivo Coupé GT", Subtitulo = "Tracción trasera ligera · Rey del drift callejero", Tipo = VehiculoUrbano.TipoVehiculoUrbano.Sport, Acento = new Color(0.0f, 0.90f, 1.0f), Vel = 86, Acel = 94, Manejo = 91, Drift = 96 },
	};

	private static readonly string[] SubModos =
	{
		"Circuito Callejero · 2 Vueltas (vs 3 IA)",
		"Circuito Largo · 3 Vueltas (vs 3 IA)",
		"Drift & Donuts Caótico · 2:30 min",
		"Contrarreloj Callejero · +12s / Gate",
	};

	private static readonly ClimaCarreraInfo[] ClimasCarrera =
	{
		new() { PresetId = 16, Nombre = "Nieve + Granizo", Resumen = "Nieve + granizo rebotando · Pista congelada (-56% agarre)" },
		new() { PresetId = 14, Nombre = "Tormenta de Nieve", Resumen = "Ventisca densa · Huellas de caucho · Agarre bajo" },
		new() { PresetId = 13, Nombre = "Nevada", Resumen = "Nieve suave · Rodadas visibles en el asfalto" },
		new() { PresetId = 3,  Nombre = "Noche Neón", Resumen = "Faros activos · Arcos luminosos · Máxima visibilidad" },
		new() { PresetId = 5,  Nombre = "Tormenta Eléctrica", Resumen = "Rayos 3D + lluvia + asfalto mojado" },
		new() { PresetId = 1,  Nombre = "Día Soleado", Resumen = "Agarre máximo · 100% visibilidad en Maracay" },
		new() { PresetId = 6,  Nombre = "Huracán + Inundación", Resumen = "Viento huracanado + granizo + calles inundadas" },
	};

	public EstadoCarrera Estado { get; private set; } = EstadoCarrera.Configuracion;

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil = false;
	private Random _rng = new();

	// Configuración seleccionada
	private int _autoSelIdx = 0;
	private int _subModoSelIdx = 0;
	private int _climaSelIdx = 0;
	private bool _caosHardSel = true;

	// Pista, Checkpoints y Entidades
	private RutaMision3D _rutaGuia;
	private readonly List<Vector2> _rutaPuntos = new();
	private readonly List<Vector2> _checkpoints = new();
	private bool _esCircuitoCerrado = true;
	private int _vueltasTotales = 2;

	private VehiculoUrbano _vehJugador;
	private readonly List<RivalIa> _rivales = new();
	private int _jugadorCpIdx = 0;
	private int _jugadorVuelta = 1;
	private int _posicionActual = 1;
	private float _distJugadorSig = 0.0f;
	private Vector3 _ultimoPuntoSafeJugador = Vector3.Zero;
	private float _ultimoYawSafeJugador = 0.0f;

	// Arcos 3D de Checkpoint
	private Node3D _raizEscenaCarrera;
	private Node3D _arcoActual;
	private StandardMaterial3D _matArcoActual;
	private Node3D _balizaSig;

	// Cronómetro y Drift / Donuts
	private float _countdownTimer = 0.0f;
	private int _ultimoCountdownSeg = -1;
	private float _tiempoCarrera = 0.0f;
	private float _tiempoRestante = 0.0f;
	private bool _usaCuentaAtrasTiempo = false;

	private float _driftActualPts = 0.0f;
	private float _driftTiempoCont = 0.0f;
	private float _driftGraciaTimer = 0.0f;
	private int _driftCombo = 1;
	private int _mejorCombo = 1;
	private float _driftTotalPts = 0.0f;
	private bool _driftEsDonut = false;
	private float _driftCalloutTimer = 0.0f;
	private string _driftCalloutTxt = "";
	private Color _driftCalloutCol = Colors.Cyan;

	// Caos Hard
	private float _timerProximoCaos = 6.5f;
	private float _timerTemblor = 0.0f;
	private readonly List<EventoCaosActivo> _eventosCaos = new();

	// UI Config
	private CanvasLayer _capaConfig;
	private PanelContainer _panelConfig;
	private readonly List<Button> _btnsAuto = new();
	private Label _lblAutoDesc;
	private ProgressBar _barVel, _barAcel, _barManejo, _barDrift;
	private OptionButton _optSubModo;
	private OptionButton _optClima;
	private Label _lblClimaDesc;
	private CheckButton _chkCaosHard;
	private Button _btnIniciar;
	private Button _btnLobbyCfg;

	// UI HUD en vivo
	private CanvasLayer _capaHud;
	private Label _lblHudModo;
	private Label _lblHudPos;
	private Label _lblHudVuelta;
	private Label _lblHudTiempo;
	private Label _lblHudCallout;
	private Label _lblHudVel;
	private Label _lblHudMarcha;
	private Label _lblHudAgarre;
	private ProgressBar _barHudNitro;
	private Label _lblHudDriftScore;
	private Label _lblHudDriftLive;

	// UI Resultados / Podio
	private CanvasLayer _capaRes;
	private Label _lblResTitulo;
	private Label _lblResDetalle;
	private Button _btnResRepetir;
	private Button _btnResConfig;
	private Button _btnResLobby;

	private float _acumHud = 0.0f;
	private float _animTiempo = 0.0f;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "CarreraCaoticaDirector";

		_autoSelIdx = Mathf.Clamp(SistemaMisiones.CarreraAutoIdx, 0, Supercars.Length - 1);
		_subModoSelIdx = Mathf.Clamp(SistemaMisiones.CarreraSubModoIdx, 0, SubModos.Length - 1);
		_caosHardSel = SistemaMisiones.CarreraCaosHard;
		_climaSelIdx = 0;
		for (int i = 0; i < ClimasCarrera.Length; i++)
		{
			if (ClimasCarrera[i].PresetId == SistemaMisiones.CarreraClimaPreset)
			{
				_climaSelIdx = i;
				break;
			}
		}

		_raizEscenaCarrera = new Node3D { Name = "EscenaCarreraCaotica" };
		AddChild(_raizEscenaCarrera);

		_rutaGuia = new RutaMision3D();
		AddChild(_rutaGuia);
		_rutaGuia.Inicializar(_mundo, _jugador);

		ConstruirArcosCheckpoint();
		ConstruirUiConfiguracion();
		ConstruirUiHud();
		ConstruirUiResultados();

		// Preparar escena visual inmediata de fondo con el clima seleccionado (Nieve + Granizo por defecto!)
		_jugador?.PosicionarAlRasDeCalleInicial();
		AplicarClimaSeleccionado();
		MostrarConfiguracion();
	}

	private void ConstruirArcosCheckpoint()
	{
		_matArcoActual = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.0f, 0.94f, 1.0f, 0.92f),
			EmissionEnabled = true,
			Emission = new Color(0.0f, 0.90f, 1.0f),
			EmissionEnergyMultiplier = 3.2f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};

		_arcoActual = new Node3D { Name = "ArcoCheckpointActual", Visible = false };
		var pilarMesh = new BoxMesh { Size = new Vector3(0.45f, 7.2f, 0.45f) };
		var vigaMesh = new BoxMesh { Size = new Vector3(11.4f, 0.68f, 0.55f) };
		_arcoActual.AddChild(new MeshInstance3D { Mesh = pilarMesh, Position = new Vector3(-5.5f, 3.6f, 0.0f), MaterialOverride = _matArcoActual, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoActual.AddChild(new MeshInstance3D { Mesh = pilarMesh, Position = new Vector3(5.5f, 3.6f, 0.0f), MaterialOverride = _matArcoActual, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoActual.AddChild(new MeshInstance3D { Mesh = vigaMesh, Position = new Vector3(0.0f, 7.2f, 0.0f), MaterialOverride = _matArcoActual, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		var bandaSuelo = new BoxMesh { Size = new Vector3(10.6f, 0.14f, 1.3f) };
		_arcoActual.AddChild(new MeshInstance3D { Mesh = bandaSuelo, Position = new Vector3(0.0f, 0.08f, 0.0f), MaterialOverride = _matArcoActual, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_raizEscenaCarrera.AddChild(_arcoActual);

		var matSig = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.72f, 0.14f, 0.55f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.66f, 0.10f),
			EmissionEnergyMultiplier = 2.0f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};
		_balizaSig = new MeshInstance3D
		{
			Name = "BalizaSiguienteCheckpoint",
			Mesh = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.9f, Height = 16.0f, RadialSegments = 8 },
			MaterialOverride = matSig,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_raizEscenaCarrera.AddChild(_balizaSig);
	}

	private void ConstruirUiConfiguracion()
	{
		_capaConfig = new CanvasLayer { Name = "CapaConfigCarrera", Layer = 75, Visible = false };
		AddChild(_capaConfig);

		var fondo = new ColorRect { Color = new Color(0.02f, 0.03f, 0.06f, 0.78f) };
		fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaConfig.AddChild(fondo);

		var center = new CenterContainer();
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaConfig.AddChild(center);

		int wPanel = _esMovil ? 740 : 680;
		_panelConfig = new PanelContainer { CustomMinimumSize = new Vector2(wPanel, 0) };
		_panelConfig.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.045f, 0.06f, 0.11f, 0.97f),
			BorderColor = new Color(1.0f, 0.22f, 0.34f, 0.95f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomLeft = 12,
			CornerRadiusBottomRight = 12,
			ContentMarginLeft = 18,
			ContentMarginRight = 18,
			ContentMarginTop = 14,
			ContentMarginBottom = 14
		});
		center.AddChild(_panelConfig);

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", _esMovil ? 10 : 8);
		_panelConfig.AddChild(vb);

		var lblTit = new Label
		{
			Text = "🏁  CARRERAS CAÓTICAS · MARACAY",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		lblTit.AddThemeFontSizeOverride("font_size", _esMovil ? 26 : 22);
		lblTit.AddThemeColorOverride("font_color", new Color(1.0f, 0.32f, 0.42f));
		vb.AddChild(lblTit);

		// Selector de 4 superdeportivos
		var lblCars = new Label { Text = "ELIGE TU SUPERDEPORTIVO:" };
		lblCars.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 14);
		lblCars.AddThemeColorOverride("font_color", new Color(0.42f, 0.92f, 1.0f));
		vb.AddChild(lblCars);

		var gridCars = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		gridCars.AddThemeConstantOverride("h_separation", 8);
		gridCars.AddThemeConstantOverride("v_separation", 8);
		vb.AddChild(gridCars);

		_btnsAuto.Clear();
		for (int i = 0; i < Supercars.Length; i++)
		{
			int idxCap = i;
			var sc = Supercars[i];
			var b = new Button
			{
				Text = sc.Nombre,
				CustomMinimumSize = new Vector2(0, _esMovil ? 46 : 38),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				FocusMode = Control.FocusModeEnum.None,
				ClipText = true
			};
			b.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 14);
			b.Pressed += () =>
			{
				_autoSelIdx = idxCap;
				RefrescarUiConfig();
			};
			gridCars.AddChild(b);
			_btnsAuto.Add(b);
		}

		_lblAutoDesc = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		_lblAutoDesc.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 13);
		_lblAutoDesc.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.0f));
		vb.AddChild(_lblAutoDesc);

		var gridStats = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		gridStats.AddThemeConstantOverride("h_separation", 14);
		gridStats.AddThemeConstantOverride("v_separation", 4);
		vb.AddChild(gridStats);

		ProgressBar CrearBarraStat(string titulo, Color col)
		{
			var hb = new HBoxContainer();
			hb.AddThemeConstantOverride("separation", 6);
			hb.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			var lbl = new Label { Text = titulo, CustomMinimumSize = new Vector2(72, 0) };
			lbl.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
			lbl.AddThemeColorOverride("font_color", new Color(0.80f, 0.88f, 0.96f));
			hb.AddChild(lbl);
			var pb = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 12) };
			pb.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.10f, 0.14f, 0.22f), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
			pb.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = col, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
			hb.AddChild(pb);
			gridStats.AddChild(hb);
			return pb;
		}
		_barVel = CrearBarraStat("VELOCIDAD", new Color(1.0f, 0.30f, 0.36f));
		_barAcel = CrearBarraStat("ACELER.", new Color(0.20f, 0.94f, 1.0f));
		_barManejo = CrearBarraStat("MANEJO", new Color(0.32f, 1.0f, 0.56f));
		_barDrift = CrearBarraStat("DRIFT", new Color(1.0f, 0.76f, 0.18f));

		// Sub-modo y clima
		var filaOpts = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		filaOpts.AddThemeConstantOverride("h_separation", 10);
		filaOpts.AddThemeConstantOverride("v_separation", 4);
		vb.AddChild(filaOpts);

		var lblSM = new Label { Text = "MODALIDAD:" };
		lblSM.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 13);
		lblSM.AddThemeColorOverride("font_color", new Color(0.42f, 0.92f, 1.0f));
		filaOpts.AddChild(lblSM);

		var lblCl = new Label { Text = "CLIMA EN PISTA:" };
		lblCl.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 13);
		lblCl.AddThemeColorOverride("font_color", new Color(0.42f, 0.92f, 1.0f));
		filaOpts.AddChild(lblCl);

		_optSubModo = new OptionButton { CustomMinimumSize = new Vector2(0, _esMovil ? 44 : 36), FocusMode = Control.FocusModeEnum.None };
		_optSubModo.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 13);
		for (int i = 0; i < SubModos.Length; i++) _optSubModo.AddItem(SubModos[i], i);
		_optSubModo.ItemSelected += idx => _subModoSelIdx = (int)idx;
		filaOpts.AddChild(_optSubModo);

		_optClima = new OptionButton { CustomMinimumSize = new Vector2(0, _esMovil ? 44 : 36), FocusMode = Control.FocusModeEnum.None };
		_optClima.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 13);
		for (int i = 0; i < ClimasCarrera.Length; i++) _optClima.AddItem(ClimasCarrera[i].Nombre, i);
		_optClima.ItemSelected += idx =>
		{
			_climaSelIdx = (int)idx;
			RefrescarUiConfig();
			AplicarClimaSeleccionado();
		};
		filaOpts.AddChild(_optClima);

		_lblClimaDesc = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		_lblClimaDesc.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
		_lblClimaDesc.AddThemeColorOverride("font_color", new Color(0.76f, 0.92f, 1.0f));
		vb.AddChild(_lblClimaDesc);

		_chkCaosHard = new CheckButton
		{
			Text = "🔥 CAOS HARD (Tráfico loco, explosiones de cruce, meteoritos y sismos)",
			ButtonPressed = _caosHardSel,
			FocusMode = Control.FocusModeEnum.None
		};
		_chkCaosHard.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 14);
		_chkCaosHard.AddThemeColorOverride("font_color", new Color(1.0f, 0.72f, 0.24f));
		_chkCaosHard.Toggled += on => _caosHardSel = on;
		vb.AddChild(_chkCaosHard);

		var filaCta = new HBoxContainer();
		filaCta.AddThemeConstantOverride("separation", 10);
		vb.AddChild(filaCta);

		_btnLobbyCfg = new Button
		{
			Text = "🏠 LOBBY",
			CustomMinimumSize = new Vector2(_esMovil ? 150 : 130, _esMovil ? 54 : 46),
			FocusMode = Control.FocusModeEnum.None
		};
		_btnLobbyCfg.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 15);
		_btnLobbyCfg.Pressed += () => _jugador?.VolverALobbyMovil();
		filaCta.AddChild(_btnLobbyCfg);

		_btnIniciar = new Button
		{
			Text = "🏁  ¡ARRANCAR CARRERA!",
			CustomMinimumSize = new Vector2(0, _esMovil ? 54 : 46),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			FocusMode = Control.FocusModeEnum.None
		};
		_btnIniciar.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 17);
		_btnIniciar.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.86f, 0.14f, 0.24f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 });
		_btnIniciar.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.98f, 0.24f, 0.34f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 });
		_btnIniciar.Pressed += IniciarCarrera;
		filaCta.AddChild(_btnIniciar);

		RefrescarUiConfig();
	}

	private void RefrescarUiConfig()
	{
		_autoSelIdx = Mathf.Clamp(_autoSelIdx, 0, Supercars.Length - 1);
		_subModoSelIdx = Mathf.Clamp(_subModoSelIdx, 0, SubModos.Length - 1);
		_climaSelIdx = Mathf.Clamp(_climaSelIdx, 0, ClimasCarrera.Length - 1);
		var sc = Supercars[_autoSelIdx];
		for (int i = 0; i < _btnsAuto.Count; i++)
		{
			bool sel = i == _autoSelIdx;
			Color acc = Supercars[i].Acento;
			_btnsAuto[i].AddThemeStyleboxOverride("normal", new StyleBoxFlat
			{
				BgColor = sel ? new Color(acc.R * 0.36f, acc.G * 0.36f, acc.B * 0.36f, 0.98f) : new Color(0.10f, 0.13f, 0.20f, 0.95f),
				BorderColor = sel ? acc : new Color(0.28f, 0.36f, 0.48f, 0.65f),
				BorderWidthLeft = sel ? 3 : 1,
				BorderWidthRight = sel ? 3 : 1,
				BorderWidthTop = sel ? 3 : 1,
				BorderWidthBottom = sel ? 3 : 1,
				CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7
			});
		}
		if (_lblAutoDesc != null) _lblAutoDesc.Text = $"{sc.Nombre} — {sc.Subtitulo}";
		if (_barVel != null) _barVel.Value = sc.Vel;
		if (_barAcel != null) _barAcel.Value = sc.Acel;
		if (_barManejo != null) _barManejo.Value = sc.Manejo;
		if (_barDrift != null) _barDrift.Value = sc.Drift;
		if (_optSubModo != null) _optSubModo.Selected = _subModoSelIdx;
		if (_optClima != null) _optClima.Selected = _climaSelIdx;
		if (_lblClimaDesc != null) _lblClimaDesc.Text = $"Clima: {ClimasCarrera[_climaSelIdx].Resumen}";
		if (_chkCaosHard != null) _chkCaosHard.ButtonPressed = _caosHardSel;
	}

	private void ConstruirUiHud()
	{
		_capaHud = new CanvasLayer { Name = "CapaHudCarrera", Layer = 40, Visible = false };
		AddChild(_capaHud);

		// Superior Izquierdo: Info de carrera
		var panelTop = new PanelContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Position = new Vector2(14, _esMovil ? 54 : 58)
		};
		panelTop.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.10f, 0.72f),
			BorderColor = new Color(1.0f, 0.24f, 0.36f, 0.85f),
			BorderWidthLeft = 2, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
			CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
			ContentMarginLeft = 10, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6
		});
		var vTop = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vTop.AddThemeConstantOverride("separation", 2);
		panelTop.AddChild(vTop);
		_capaHud.AddChild(panelTop);

		_lblHudModo = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudModo.AddThemeFontSizeOverride("font_size", _esMovil ? 13 : 12);
		_lblHudModo.AddThemeColorOverride("font_color", new Color(1.0f, 0.42f, 0.50f));
		vTop.AddChild(_lblHudModo);

		_lblHudPos = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudPos.AddThemeFontSizeOverride("font_size", _esMovil ? 24 : 22);
		_lblHudPos.AddThemeColorOverride("font_color", Colors.White);
		vTop.AddChild(_lblHudPos);

		_lblHudVuelta = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudVuelta.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
		_lblHudVuelta.AddThemeColorOverride("font_color", new Color(0.45f, 0.94f, 1.0f));
		vTop.AddChild(_lblHudVuelta);

		_lblHudTiempo = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudTiempo.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 16);
		_lblHudTiempo.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.30f));
		vTop.AddChild(_lblHudTiempo);

		// Centro Superior: Callout 3-2-1-GO / Drift / Caos
		_lblHudCallout = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblHudCallout.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_lblHudCallout.OffsetLeft = -320;
		_lblHudCallout.OffsetRight = 320;
		_lblHudCallout.OffsetTop = _esMovil ? 78 : 88;
		_lblHudCallout.OffsetBottom = _esMovil ? 150 : 160;
		_lblHudCallout.AddThemeFontSizeOverride("font_size", _esMovil ? 38 : 34);
		_lblHudCallout.AddThemeColorOverride("font_outline_color", Colors.Black);
		_lblHudCallout.AddThemeConstantOverride("outline_size", 6);
		_capaHud.AddChild(_lblHudCallout);

		// Panel Velocímetro + Nitro + Drift (ubicado al centro-derecha arriba en móvil para no tapar botones táctiles, o abajo-derecha en PC)
		var panelSpeed = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		if (_esMovil)
		{
			panelSpeed.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			panelSpeed.OffsetLeft = -210;
			panelSpeed.OffsetRight = -12;
			panelSpeed.OffsetTop = 104;
			panelSpeed.OffsetBottom = 250;
		}
		else
		{
			panelSpeed.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
			panelSpeed.OffsetLeft = -240;
			panelSpeed.OffsetRight = -16;
			panelSpeed.OffsetTop = -168;
			panelSpeed.OffsetBottom = -16;
		}
		panelSpeed.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.10f, 0.78f),
			BorderColor = new Color(0.0f, 0.90f, 1.0f, 0.85f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		var vSp = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vSp.AddThemeConstantOverride("separation", 3);
		panelSpeed.AddChild(vSp);
		_capaHud.AddChild(panelSpeed);

		var hVel = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vSp.AddChild(hVel);
		_lblHudVel = new Label { Text = "0 KM/H", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudVel.AddThemeFontSizeOverride("font_size", _esMovil ? 24 : 26);
		_lblHudVel.AddThemeColorOverride("font_color", Colors.White);
		hVel.AddChild(_lblHudVel);

		_lblHudMarcha = new Label { Text = "G1", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudMarcha.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 22);
		_lblHudMarcha.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.20f));
		hVel.AddChild(_lblHudMarcha);

		var lblNTit = new Label { Text = "NITRO", MouseFilter = Control.MouseFilterEnum.Ignore };
		lblNTit.AddThemeFontSizeOverride("font_size", 11);
		lblNTit.AddThemeColorOverride("font_color", new Color(0.25f, 0.94f, 1.0f));
		vSp.AddChild(lblNTit);

		_barHudNitro = new ProgressBar { MinValue = 0, MaxValue = 100, Value = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12), MouseFilter = Control.MouseFilterEnum.Ignore };
		_barHudNitro.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.08f, 0.14f, 0.22f), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
		_barHudNitro.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.0f, 0.90f, 1.0f), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
		vSp.AddChild(_barHudNitro);

		_lblHudAgarre = new Label { Text = "AGARRE: 100%", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudAgarre.AddThemeFontSizeOverride("font_size", 12);
		_lblHudAgarre.AddThemeColorOverride("font_color", new Color(0.65f, 0.96f, 0.75f));
		vSp.AddChild(_lblHudAgarre);

		_lblHudDriftScore = new Label { Text = "DRIFT: 0 PTS", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudDriftScore.AddThemeFontSizeOverride("font_size", 13);
		_lblHudDriftScore.AddThemeColorOverride("font_color", new Color(1.0f, 0.80f, 0.26f));
		vSp.AddChild(_lblHudDriftScore);

		_lblHudDriftLive = new Label { Text = "", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblHudDriftLive.AddThemeFontSizeOverride("font_size", 13);
		_lblHudDriftLive.AddThemeColorOverride("font_color", new Color(1.0f, 0.42f, 0.82f));
		vSp.AddChild(_lblHudDriftLive);
	}

	private void ConstruirUiResultados()
	{
		_capaRes = new CanvasLayer { Name = "CapaResultadosCarrera", Layer = 80, Visible = false };
		AddChild(_capaRes);

		var fondo = new ColorRect { Color = new Color(0.02f, 0.03f, 0.06f, 0.78f) };
		fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaRes.AddChild(fondo);

		var center = new CenterContainer();
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaRes.AddChild(center);

		var panel = new PanelContainer { CustomMinimumSize = new Vector2(_esMovil ? 540 : 480, 0) };
		panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.045f, 0.065f, 0.12f, 0.97f),
			BorderColor = new Color(1.0f, 0.82f, 0.24f, 0.95f),
			BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18
		});
		center.AddChild(panel);

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 12);
		panel.AddChild(vb);

		_lblResTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_lblResTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 30 : 26);
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.24f));
		vb.AddChild(_lblResTitulo);

		_lblResDetalle = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResDetalle.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 16);
		_lblResDetalle.AddThemeColorOverride("font_color", Colors.White);
		vb.AddChild(_lblResDetalle);

		_btnResRepetir = new Button { Text = "🏁  CORRER DE NUEVO", CustomMinimumSize = new Vector2(0, _esMovil ? 50 : 42), FocusMode = Control.FocusModeEnum.None };
		_btnResRepetir.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 15);
		_btnResRepetir.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.10f, 0.62f, 0.34f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 });
		_btnResRepetir.Pressed += IniciarCarrera;
		vb.AddChild(_btnResRepetir);

		_btnResConfig = new Button { Text = "🏎  CAMBIAR AUTO / MODO / CLIMA", CustomMinimumSize = new Vector2(0, _esMovil ? 48 : 40), FocusMode = Control.FocusModeEnum.None };
		_btnResConfig.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 15);
		_btnResConfig.Pressed += MostrarConfiguracion;
		vb.AddChild(_btnResConfig);

		_btnResLobby = new Button { Text = "🏠  VOLVER AL LOBBY", CustomMinimumSize = new Vector2(0, _esMovil ? 48 : 40), FocusMode = Control.FocusModeEnum.None };
		_btnResLobby.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 15);
		_btnResLobby.Pressed += () => _jugador?.VolverALobbyMovil();
		vb.AddChild(_btnResLobby);
	}

	private void AplicarClimaSeleccionado()
	{
		if (_mundo?.Clima == null) return;
		int preset = ClimasCarrera[Mathf.Clamp(_climaSelIdx, 0, ClimasCarrera.Length - 1)].PresetId;
		_mundo.Clima.AplicarPresetClimaExacto(preset);
	}

	public void AbrirMenuConfiguracionDesdePausa()
	{
		MostrarConfiguracion();
	}

	private void MostrarConfiguracion()
	{
		Estado = EstadoCarrera.Configuracion;
		LimpiarEventosCaos();
		_capaConfig.Visible = true;
		_capaHud.Visible = false;
		_capaRes.Visible = false;
		_arcoActual.Visible = false;
		_balizaSig.Visible = false;
		_rutaGuia?.EstablecerObjetivo(null, true);
		RefrescarUiConfig();
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	private void IniciarCarrera()
	{
		SistemaMisiones.CarreraAutoIdx = _autoSelIdx;
		SistemaMisiones.CarreraSubModoIdx = _subModoSelIdx;
		SistemaMisiones.CarreraClimaPreset = ClimasCarrera[_climaSelIdx].PresetId;
		SistemaMisiones.CarreraCaosHard = _caosHardSel;

		AplicarClimaSeleccionado();
		_mundo?.Vehiculos?.EstablecerPerfilCarrera(true, _caosHardSel);

		_esCircuitoCerrado = (_subModoSelIdx == 0 || _subModoSelIdx == 1);
		_vueltasTotales = _subModoSelIdx == 1 ? 3 : (_subModoSelIdx == 0 ? 2 : 1);
		_usaCuentaAtrasTiempo = (_subModoSelIdx == 2 || _subModoSelIdx == 3);
		_tiempoRestante = _subModoSelIdx == 2 ? 150.0f : (_subModoSelIdx == 3 ? 35.0f : 0.0f);
		_tiempoCarrera = 0.0f;

		_driftActualPts = 0.0f;
		_driftTiempoCont = 0.0f;
		_driftGraciaTimer = 0.0f;
		_driftCombo = 1;
		_mejorCombo = 1;
		_driftTotalPts = 0.0f;
		_driftCalloutTimer = 0.0f;
		_timerProximoCaos = _caosHardSel ? 5.5f : 999.0f;
		_timerTemblor = 0.0f;

		LimpiarEntidadesCarrera();
		ConstruirRutaCarrera();

		// Posición y rumbo inicial
		Vector2 p0 = _rutaPuntos[0];
		Vector2 p1 = _rutaPuntos[Math.Min(1, _rutaPuntos.Count - 1)];
		Vector2 dirIni = (p1 - p0);
		if (dirIni.LengthSquared() < 0.1f) dirIni = Vector2.Up; else dirIni = dirIni.Normalized();
		Vector2 rightIni = new Vector2(-dirIni.Y, dirIni.X);
		float yawIni = Mathf.Atan2(-dirIni.X, -dirIni.Y);

		// Spawn del superdeportivo del jugador
		Vector3 posJug = PosicionSuelo(p0 - rightIni * 1.4f, 0.30f);
		_ultimoPuntoSafeJugador = posJug;
		_ultimoYawSafeJugador = yawIni;

		var scJug = Supercars[_autoSelIdx];
		_vehJugador = _mundo?.Vehiculos?.SpawnearSuperdeportivoCarrera(scJug.Tipo, posJug, yawIni, esIa: false);
		if (_vehJugador != null)
		{
			_vehJugador.BloquearSalidaCarrera = true;
			_vehJugador.MontarJugadorDirectoSpawn(_jugador);
		}

		// Spawn de los 3 rivales IA con los otros 3 superdeportivos en modos Circuito
		if (_esCircuitoCerrado && _mundo?.Vehiculos != null)
		{
			Vector2[] offsets =
			{
				rightIni * 1.5f - dirIni * 1.8f,
				-rightIni * 1.4f - dirIni * 7.6f,
				rightIni * 1.5f - dirIni * 9.2f
			};
			float[] velBases = { 30.5f, 33.0f, 35.8f };
			for (int slot = 0; slot < 3; slot++)
			{
				var rivalSpec = Supercars[(slot + _autoSelIdx + 1) % Supercars.Length];
				Vector2 pR = p0 + offsets[slot];
				Vector3 posR = PosicionSuelo(pR, 0.30f);
				var vehR = _mundo.Vehiculos.SpawnearSuperdeportivoCarrera(rivalSpec.Tipo, posR, yawIni, esIa: true);
				if (vehR != null)
				{
					vehR.BloquearSalidaCarrera = true;
					_rivales.Add(new RivalIa
					{
						Nombre = $"{rivalSpec.Nombre} #{slot + 1}",
						Veh = vehR,
						CheckpointIdx = 1 % _checkpoints.Count,
						Vuelta = 1,
						VelocidadObjetivoBase = velBases[slot],
						UltimaPos = posR
					});
				}
			}
		}

		_jugadorCpIdx = 1 % _checkpoints.Count;
		_jugadorVuelta = 1;
		_posicionActual = _esCircuitoCerrado ? 1 + _rivales.Count : 1;

		ActualizarArcoVisual();
		_rutaGuia?.EstablecerPolilineaGuiaOficial(_rutaPuntos.ToArray());
		_rutaGuia?.EstablecerObjetivo(PosicionSuelo(_checkpoints[_jugadorCpIdx], 0.5f), true);

		_capaConfig.Visible = false;
		_capaRes.Visible = false;
		_capaHud.Visible = true;
		Estado = EstadoCarrera.CuentaRegresiva;
		_countdownTimer = 3.2f;
		_ultimoCountdownSeg = 4;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	private Vector3 PosicionSuelo(Vector2 xz, float extraY = 0.0f)
	{
		float y = _mundo != null ? _mundo.ObtenerAlturaSuelo(xz.X, xz.Y) : 0.0f;
		return new Vector3(xz.X, y + extraY, xz.Y);
	}

	private void LimpiarEntidadesCarrera()
	{
		LimpiarEventosCaos();
		if (_jugador != null && _jugador.EnVehiculoUrbano && _jugador.VehiculoActual == _vehJugador)
		{
			_vehJugador.DesmontarJugador();
		}
		if (_vehJugador != null && IsInstanceValid(_vehJugador)) _vehJugador.QueueFree();
		_vehJugador = null;
		foreach (var r in _rivales)
		{
			if (r.Veh != null && IsInstanceValid(r.Veh)) r.Veh.QueueFree();
		}
		_rivales.Clear();
	}

	private void LimpiarEventosCaos()
	{
		foreach (var ev in _eventosCaos)
		{
			if (ev.Nodo != null && IsInstanceValid(ev.Nodo)) ev.Nodo.QueueFree();
		}
		_eventosCaos.Clear();
	}

	private void ConstruirRutaCarrera()
	{
		_rutaPuntos.Clear();
		_checkpoints.Clear();

		// Intentar construir ruta dinámica desde el grafo de avenidas anchas de Maracay
		var vias = _mundo?.ObtenerTodasLasViasRadar();
		if (vias != null && vias.Count > 20)
		{
			var nodos = new List<Vector2>();
			var ady = new List<List<int>>();

			int ObtenerOCrearNodo(Vector2 p)
			{
				for (int i = 0; i < nodos.Count; i++)
				{
					if (nodos[i].DistanceSquaredTo(p) <= 16.0f) return i;
				}
				nodos.Add(p);
				ady.Add(new List<int>());
				return nodos.Count - 1;
			}

			foreach (var poly in vias)
			{
				if (poly == null || poly.Length < 2) continue;
				for (int i = 0; i + 1 < poly.Length; i++)
				{
					Vector2 a = poly[i], b = poly[i + 1];
					if (a.DistanceTo(b) < 10.0f) continue;
					float hw = _mundo.ObtenerHalfWidthAsfaltoTramo(a, b);
					if (hw < 2.85f) continue;
					Vector2 mid = (a + b) * 0.5f;
					Vector2 d = (b - a).Normalized();
					if (_mundo.ObbIntersectaEdificio(mid, Mathf.Atan2(-d.X, -d.Y), 1.4f, 2.2f, 0.25f)) continue;
					int ia = ObtenerOCrearNodo(a);
					int ib = ObtenerOCrearNodo(b);
					if (ia != ib)
					{
						if (!ady[ia].Contains(ib)) ady[ia].Add(ib);
						if (!ady[ib].Contains(ia)) ady[ib].Add(ia);
					}
				}
			}

			if (nodos.Count >= 18)
			{
				if (_esCircuitoCerrado)
				{
					// Buscar un ciclo largo y fluido (~8..22 aristas) sin giros bruscos
					for (int intento = 0; intento < 28; intento++)
					{
						int start = _rng.Next(nodos.Count);
						if (ady[start].Count < 2) continue;
						var visit = new List<int> { start };
						var enCamino = new HashSet<int> { start };
						int curr = start, prev = -1;
						bool cerrado = false;
						float distAcum = 0.0f;

						for (int paso = 0; paso < 30; paso++)
						{
							if (paso >= 9 && distAcum >= 780.0f && ady[curr].Contains(start))
							{
								cerrado = true;
								break;
							}
							var cands = new List<(int Id, float Score)>();
							foreach (int nb in ady[curr])
							{
								if (nb == prev || enCamino.Contains(nb)) continue;
								float score = (float)_rng.NextDouble() * 0.35f;
								if (prev >= 0)
								{
									Vector2 v1 = (nodos[curr] - nodos[prev]).Normalized();
									Vector2 v2 = (nodos[nb] - nodos[curr]).Normalized();
									float align = v1.Dot(v2);
									if (align < -0.25f) continue; // Evitar giros de 180°
									score += align * 1.2f;
								}
								if (paso >= 8 && distAcum >= 650.0f)
								{
									score += (1.0f - Mathf.Clamp(nodos[nb].DistanceTo(nodos[start]) / 600.0f, 0.0f, 1.0f)) * 1.4f;
								}
								cands.Add((nb, score));
							}
							if (cands.Count == 0) break;
							cands.Sort((x, y) => y.Score.CompareTo(x.Score));
							int next = cands[0].Id;
							distAcum += nodos[curr].DistanceTo(nodos[next]);
							prev = curr;
							curr = next;
							visit.Add(curr);
							enCamino.Add(curr);
						}

						if (cerrado && visit.Count >= 10)
						{
							foreach (int idx in visit) _rutaPuntos.Add(nodos[idx]);
							_rutaPuntos.Add(nodos[start]);
							break;
						}
					}
				}
				else
				{
					// Ruta abierta de punta a punta para Drift / Contrarreloj
					for (int intento = 0; intento < 18; intento++)
					{
						int start = _rng.Next(nodos.Count);
						if (ady[start].Count == 0) continue;
						var visit = new List<int> { start };
						var enCamino = new HashSet<int> { start };
						int curr = start, prev = -1;
						float distAcum = 0.0f;
						for (int paso = 0; paso < 32 && distAcum < 1500.0f; paso++)
						{
							var cands = new List<(int Id, float Score)>();
							foreach (int nb in ady[curr])
							{
								if (nb == prev || enCamino.Contains(nb)) continue;
								float s = (float)_rng.NextDouble() * 0.45f;
								if (prev >= 0)
								{
									float align = (nodos[curr] - nodos[prev]).Normalized().Dot((nodos[nb] - nodos[curr]).Normalized());
									if (align < -0.2f) continue;
									s += align * 1.1f;
								}
								cands.Add((nb, s));
							}
							if (cands.Count == 0) break;
							cands.Sort((x, y) => y.Score.CompareTo(x.Score));
							int next = cands[0].Id;
							distAcum += nodos[curr].DistanceTo(nodos[next]);
							prev = curr;
							curr = next;
							visit.Add(curr);
							enCamino.Add(curr);
						}
						if (distAcum >= 680.0f && visit.Count >= 8)
						{
							foreach (int idx in visit) _rutaPuntos.Add(nodos[idx]);
							break;
						}
					}
				}
			}
		}

		// Fallback seguro a las rutas verificadas de RutasMision1Catalogo si el grafo no cerró ciclo
		if (_rutaPuntos.Count < 6 && RutasMision1Catalogo.Rutas.Length > 0)
		{
			var def = RutasMision1Catalogo.Rutas[_rng.Next(RutasMision1Catalogo.Rutas.Length)];
			if (def.RutaPickup != null && def.RutaPickup.Length >= 4)
			{
				_rutaPuntos.AddRange(def.RutaPickup);
				if (_esCircuitoCerrado)
				{
					// Ida y vuelta limpia para garantizar circuito cerrado jugable
					for (int i = def.RutaPickup.Length - 2; i >= 0; i--) _rutaPuntos.Add(def.RutaPickup[i]);
				}
			}
		}

		if (_rutaPuntos.Count < 3)
		{
			_rutaPuntos.Add(new Vector2(-40, 0));
			_rutaPuntos.Add(new Vector2(80, 0));
			_rutaPuntos.Add(new Vector2(80, 120));
			_rutaPuntos.Add(new Vector2(-40, 120));
			_rutaPuntos.Add(new Vector2(-40, 0));
		}

		// Muestrear checkpoints equidistantes (~85..110 m) sobre la polilínea
		float pasoCp = _esCircuitoCerrado ? 92.0f : 98.0f;
		_checkpoints.Add(_rutaPuntos[0]);
		float acum = 0.0f;
		for (int i = 0; i + 1 < _rutaPuntos.Count; i++)
		{
			Vector2 a = _rutaPuntos[i], b = _rutaPuntos[i + 1];
			float seg = a.DistanceTo(b);
			if (seg < 0.5f) continue;
			float cursor = pasoCp - acum;
			while (cursor <= seg)
			{
				Vector2 cp = a.Lerp(b, cursor / seg);
				if (cp.DistanceTo(_checkpoints[^1]) >= 42.0f)
					_checkpoints.Add(cp);
				cursor += pasoCp;
			}
			acum = (acum + seg) % pasoCp;
		}
		if (!_esCircuitoCerrado && _rutaPuntos[^1].DistanceTo(_checkpoints[^1]) >= 35.0f)
		{
			_checkpoints.Add(_rutaPuntos[^1]);
		}
		if (_checkpoints.Count < 4)
		{
			_checkpoints.Clear();
			_checkpoints.AddRange(_rutaPuntos);
		}
	}

	private void ActualizarArcoVisual()
	{
		if (_checkpoints.Count == 0 || _arcoActual == null) return;
		int idx = Mathf.Clamp(_jugadorCpIdx, 0, _checkpoints.Count - 1);
		Vector2 cp = _checkpoints[idx];
		Vector2 cpNext = _checkpoints[(idx + 1) % _checkpoints.Count];
		Vector2 dir = (cpNext - cp);
		float yaw = dir.LengthSquared() > 0.01f ? Mathf.Atan2(-dir.X, -dir.Y) : 0.0f;

		_arcoActual.GlobalPosition = PosicionSuelo(cp, 0.0f);
		_arcoActual.GlobalRotation = new Vector3(0.0f, yaw, 0.0f);
		_arcoActual.Visible = true;

		if (_matArcoActual != null)
		{
			bool esMeta = (_jugadorVuelta >= _vueltasTotales && idx == 0) || (!_esCircuitoCerrado && idx == _checkpoints.Count - 1);
			Color c = esMeta ? new Color(0.18f, 1.0f, 0.44f, 0.96f) : new Color(0.0f, 0.92f, 1.0f, 0.92f);
			_matArcoActual.AlbedoColor = c;
			_matArcoActual.Emission = c;
		}

		if (_balizaSig != null)
		{
			int nextIdx = (idx + 1) % _checkpoints.Count;
			_balizaSig.GlobalPosition = PosicionSuelo(_checkpoints[nextIdx], 8.0f);
			_balizaSig.Visible = _esCircuitoCerrado || idx < _checkpoints.Count - 1;
		}
	}

	public void RecolocarJugadorEnPista()
	{
		if (_vehJugador == null || !IsInstanceValid(_vehJugador)) return;
		_vehJugador.RecolocarEnPista(_ultimoPuntoSafeJugador, _ultimoYawSafeJugador);
		MostrarCallout("↺ RECOLOCADO EN PISTA", new Color(0.32f, 0.94f, 1.0f), 1.4f);
	}

	private void MostrarCallout(string texto, Color col, float duracion)
	{
		_driftCalloutTxt = texto;
		_driftCalloutCol = col;
		_driftCalloutTimer = duracion;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_animTiempo += dt;

		if (Estado == EstadoCarrera.CuentaRegresiva)
		{
			_countdownTimer -= dt;
			int seg = Mathf.CeilToInt(_countdownTimer);
			if (seg != _ultimoCountdownSeg && seg > 0 && seg <= 3)
			{
				_ultimoCountdownSeg = seg;
				_mundo?.Gestor?.Audio?.ReproducirC4Beep();
			}
			_lblHudCallout.Text = seg > 0 ? $"{seg}" : "¡GO!";
			_lblHudCallout.AddThemeColorOverride("font_color", seg > 0 ? new Color(1.0f, 0.84f, 0.22f) : new Color(0.22f, 1.0f, 0.46f));

			if (_countdownTimer <= 0.0f)
			{
				Estado = EstadoCarrera.Corriendo;
				if (_vehJugador != null && IsInstanceValid(_vehJugador)) _vehJugador.BloquearSalidaCarrera = false;
				foreach (var r in _rivales)
				{
					if (r.Veh != null && IsInstanceValid(r.Veh)) r.Veh.BloquearSalidaCarrera = false;
				}
				MostrarCallout("¡ARRANCA!", new Color(0.20f, 1.0f, 0.48f), 1.2f);
			}
			ActualizarHud(dt);
			return;
		}

		if (Estado != EstadoCarrera.Corriendo) return;

		_tiempoCarrera += dt;
		if (_usaCuentaAtrasTiempo)
		{
			_tiempoRestante -= dt;
			if (_tiempoRestante <= 0.0f)
			{
				_tiempoRestante = 0.0f;
				FinalizarCarrera(victoria: _subModoSelIdx == 2, _subModoSelIdx == 2 ? "¡TIEMPO COMPLETADO!" : "⏱ SE ACABÓ EL TIEMPO");
				return;
			}
		}

		ActualizarCheckpointsJugador();
		ActualizarRivalesIa(dt);
		ActualizarDriftYDonuts(dt);
		if (_caosHardSel) ActualizarCaosHard(dt);

		if (_timerTemblor > 0.0f)
		{
			_timerTemblor -= dt;
			_jugador?.AplicarSacudida(0.26f);
		}

		// Pulso sutil del arco checkpoint
		if (_arcoActual != null && _arcoActual.Visible && _matArcoActual != null)
		{
			_matArcoActual.EmissionEnergyMultiplier = 2.6f + 0.8f * Mathf.Sin(_animTiempo * 6.0f);
		}

		_acumHud += dt;
		if (_acumHud >= (_esMovil ? 0.10f : 0.06f))
		{
			_acumHud = 0.0f;
			ActualizarHud(dt);
		}
	}

	private void ActualizarCheckpointsJugador()
	{
		if (_vehJugador == null || !IsInstanceValid(_vehJugador) || _checkpoints.Count == 0) return;

		Vector2 jXZ = new Vector2(_vehJugador.GlobalPosition.X, _vehJugador.GlobalPosition.Z);
		Vector2 cp = _checkpoints[_jugadorCpIdx];
		_distJugadorSig = jXZ.DistanceTo(cp);

		if (_distJugadorSig <= 12.5f)
		{
			_mundo?.Gestor?.Audio?.ReproducirC4Beep();
			_vehJugador.RecargarNitro(18.0f);
			_ultimoPuntoSafeJugador = PosicionSuelo(cp, 0.30f);
			Vector2 cpNext = _checkpoints[(_jugadorCpIdx + 1) % _checkpoints.Count];
			Vector2 dNext = cpNext - cp;
			if (dNext.LengthSquared() > 0.1f) _ultimoYawSafeJugador = Mathf.Atan2(-dNext.X, -dNext.Y);

			if (_subModoSelIdx == 3)
			{
				_tiempoRestante += 12.0f;
				MostrarCallout("CHECKPOINT  +12s", new Color(0.22f, 1.0f, 0.62f), 1.3f);
			}

			if (_esCircuitoCerrado)
			{
				int sig = (_jugadorCpIdx + 1) % _checkpoints.Count;
				if (_jugadorCpIdx == 0)
				{
					_jugadorVuelta++;
					if (_jugadorVuelta > _vueltasTotales)
					{
						FinalizarCarrera(victoria: _posicionActual == 1, $"META · POSICIÓN #{_posicionActual}");
						return;
					}
					MostrarCallout($"VUELTA {_jugadorVuelta} / {_vueltasTotales}", new Color(1.0f, 0.86f, 0.22f), 1.8f);
				}
				_jugadorCpIdx = sig;
			}
			else
			{
				_jugadorCpIdx++;
				if (_jugadorCpIdx >= _checkpoints.Count)
				{
					if (_subModoSelIdx == 2)
					{
						// En Drift & Donuts da la vuelta a la lista para no cortar la sesión
						_checkpoints.Reverse();
						_jugadorCpIdx = 1;
					}
					else
					{
						FinalizarCarrera(victoria: true, "¡CONTRARRELOJ COMPLETADO!");
						return;
					}
				}
			}

			ActualizarArcoVisual();
			_rutaGuia?.EstablecerObjetivo(PosicionSuelo(_checkpoints[_jugadorCpIdx], 0.5f), true);
		}
	}

	private void ActualizarRivalesIa(float dt)
	{
		if (!_esCircuitoCerrado || _rivales.Count == 0 || _checkpoints.Count == 0)
		{
			_posicionActual = 1;
			return;
		}

		float progresoJug = (_jugadorVuelta - 1) * 100000.0f + ((_jugadorCpIdx == 0 && _jugadorVuelta >= 1) ? _checkpoints.Count : _jugadorCpIdx) * 1000.0f - _distJugadorSig;
		int delante = 0;

		foreach (var r in _rivales)
		{
			if (r.Veh == null || !IsInstanceValid(r.Veh) || r.Finalizo)
			{
				if (r.Finalizo) delante++;
				continue;
			}

			Vector2 rXZ = new Vector2(r.Veh.GlobalPosition.X, r.Veh.GlobalPosition.Z);
			Vector2 cp = _checkpoints[r.CheckpointIdx];
			r.DistSiguiente = rXZ.DistanceTo(cp);

			if (r.DistSiguiente <= 14.0f)
			{
				int sig = (r.CheckpointIdx + 1) % _checkpoints.Count;
				if (r.CheckpointIdx == 0)
				{
					r.Vuelta++;
					if (r.Vuelta > _vueltasTotales)
					{
						r.Finalizo = true;
						r.TiempoFinal = _tiempoCarrera;
						delante++;
						continue;
					}
				}
				r.CheckpointIdx = sig;
				cp = _checkpoints[r.CheckpointIdx];
			}

			// Rubber-banding suave para carreras emocionantes
			float progresoR = (r.Vuelta - 1) * 100000.0f + (r.CheckpointIdx == 0 ? _checkpoints.Count : r.CheckpointIdx) * 1000.0f - r.DistSiguiente;
			if (progresoR > progresoJug) delante++;
			float deltaProg = progresoJug - progresoR;
			float ajusteVel = Mathf.Clamp(deltaProg * 0.0045f, -5.0f, 6.5f);
			bool usarNitro = deltaProg > 400.0f && r.Veh.NitroEnergia > 20.0f;
			r.Veh.AplicarPilotoSuperdeportivoIa(cp, r.VelocidadObjetivoBase + ajusteVel, usarNitro, dt);

			// Recuperación anti-atasco para IA
			if (r.Veh.GlobalPosition.DistanceSquaredTo(r.UltimaPos) < 1.0f)
			{
				r.TimerAtasco += dt;
				if (r.TimerAtasco > 4.0f)
				{
					r.TimerAtasco = 0.0f;
					int prevIdx = (r.CheckpointIdx - 1 + _checkpoints.Count) % _checkpoints.Count;
					Vector2 d = (cp - _checkpoints[prevIdx]).Normalized();
					r.Veh.RecolocarEnPista(PosicionSuelo(_checkpoints[prevIdx], 0.30f), Mathf.Atan2(-d.X, -d.Y));
				}
			}
			else
			{
				r.TimerAtasco = 0.0f;
				r.UltimaPos = r.Veh.GlobalPosition;
			}
		}

		_posicionActual = 1 + delante;
	}

	private void ActualizarDriftYDonuts(float dt)
	{
		if (_vehJugador == null || !IsInstanceValid(_vehJugador)) return;

		if (_vehJugador.PuntajeDriftTick > 0.05f)
		{
			_driftTiempoCont += dt;
			_driftGraciaTimer = 2.0f;
			_driftEsDonut = _vehJugador.HaciendoDonut;
			_driftCombo = Mathf.Clamp(1 + (int)(_driftTiempoCont / 1.4f), 1, 8);
			if (_driftCombo > _mejorCombo) _mejorCombo = _driftCombo;
			_driftActualPts += _vehJugador.PuntajeDriftTick;
		}
		else if (_driftGraciaTimer > 0.0f)
		{
			_driftGraciaTimer -= dt;
			if (_driftGraciaTimer <= 0.0f && _driftActualPts >= 40.0f)
			{
				float ganado = _driftActualPts * _driftCombo;
				_driftTotalPts += ganado;
				string etq = _driftEsDonut ? $"¡DONUT 360° ×{_driftCombo}! +{ganado:N0}" : $"¡DRIFT ×{_driftCombo}! +{ganado:N0}";
				MostrarCallout(etq, new Color(1.0f, 0.38f, 0.86f), 1.6f);
				_driftActualPts = 0.0f;
				_driftTiempoCont = 0.0f;
				_driftCombo = 1;
				_driftEsDonut = false;
			}
		}
	}

	private void ActualizarCaosHard(float dt)
	{
		_timerProximoCaos -= dt;
		if (_timerProximoCaos <= 0.0f && _vehJugador != null && IsInstanceValid(_vehJugador))
		{
			_timerProximoCaos = (float)_rng.NextDouble() * 4.0f + 6.5f;
			int tipo = _rng.Next(4);
			if (tipo == 2)
			{
				// Temblor sísmico breve
				_timerTemblor = 2.2f;
				MostrarCallout("⚠ ¡RÉPLICA SÍSMICA EN LA PISTA!", new Color(1.0f, 0.62f, 0.16f), 2.0f);
				_mundo?.Gestor?.Audio?.ReproducirTrueno(0.75f, 0.05f);
			}
			else
			{
				SpawnEventoCaosDelante(tipo);
			}
		}

		for (int i = _eventosCaos.Count - 1; i >= 0; i--)
		{
			var ev = _eventosCaos[i];
			ev.Edad += dt;
			if (ev.Tipo == 1 && !ev.Detonado && ev.Nodo != null)
			{
				// Meteorito cayendo del cielo hacia el punto objetivo
				float t = Mathf.Clamp(ev.Edad / ev.DuracionAviso, 0.0f, 1.0f);
				ev.Nodo.GlobalPosition = ev.PosInicio.Lerp(ev.PosObjetivo, t * t);
			}
			if (!ev.Detonado && ev.Edad >= ev.DuracionAviso)
			{
				ev.Detonado = true;
				_mundo?.Gestor?.DetonarExplosion(ev.PosObjetivo + Vector3.Up * 0.5f, radio: 11.0f, danoMax: 60.0f, fuerzaImpulso: 10.0f);
				_mundo?.Gestor?.CrearOndaChoqueHorizontal(ev.PosObjetivo + Vector3.Up * 0.3f, 14.0f, 0.45f);
				_mundo?.Gestor?.RegistrarZonaFuego(ev.PosObjetivo, 3.6f, 11.0f, 1.0f, "caos_carrera");
				if (ev.Nodo != null && IsInstanceValid(ev.Nodo)) ev.Nodo.QueueFree();
				ev.Nodo = null;
				_eventosCaos.RemoveAt(i);
			}
		}
	}

	private void SpawnEventoCaosDelante(int tipoRaw)
	{
		Vector3 fwd = -_vehJugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward; else fwd = fwd.Normalized();
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);
		float lado = (_rng.Next(2) == 0 ? -1.0f : 1.0f) * (float)(2.4 + _rng.NextDouble() * 2.2);
		float dist = (float)(56.0 + _rng.NextDouble() * 44.0);
		Vector3 basePos = _vehJugador.GlobalPosition + fwd * dist + right * lado;
		basePos.Y = _mundo != null ? _mundo.ObtenerAlturaSuelo(basePos.X, basePos.Z) : _vehJugador.GlobalPosition.Y;

		if (tipoRaw == 1)
		{
			// Meteorito callejero
			var met = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 1.6f, RadialSegments = 8, Rings = 6 },
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.42f, 0.08f),
					EmissionEnabled = true,
					Emission = new Color(1.0f, 0.48f, 0.12f),
					EmissionEnergyMultiplier = 4.0f,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			Vector3 inicio = basePos + Vector3.Up * 68.0f + right * 24.0f - fwd * 18.0f;
			met.GlobalPosition = inicio;
			_raizEscenaCarrera.AddChild(met);
			_eventosCaos.Add(new EventoCaosActivo { Tipo = 1, PosInicio = inicio, PosObjetivo = basePos, Nodo = met, DuracionAviso = 1.55f });
			MostrarCallout("☄ ¡METEORITO EN LA VÍA!", new Color(1.0f, 0.44f, 0.12f), 1.6f);
		}
		else
		{
			// Explosión de cruce / baliza de advertencia
			var bal = new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 2.4f, Height = 0.25f, RadialSegments = 12 },
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.20f, 0.08f, 0.72f),
					EmissionEnabled = true,
					Emission = new Color(1.0f, 0.24f, 0.08f),
					EmissionEnergyMultiplier = 3.2f,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha
				},
				GlobalPosition = basePos + Vector3.Up * 0.15f,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			_raizEscenaCarrera.AddChild(bal);
			_eventosCaos.Add(new EventoCaosActivo { Tipo = 0, PosInicio = basePos, PosObjetivo = basePos, Nodo = bal, DuracionAviso = 1.45f });
			MostrarCallout("💥 ¡EXPLOSIÓN ADELANTE!", new Color(1.0f, 0.30f, 0.18f), 1.4f);
		}
	}

	private void ActualizarHud(float dt)
	{
		if (_driftCalloutTimer > 0.0f)
		{
			_driftCalloutTimer -= dt;
			_lblHudCallout.Text = _driftCalloutTxt;
			_lblHudCallout.AddThemeColorOverride("font_color", _driftCalloutCol);
		}
		else if (Estado == EstadoCarrera.Corriendo)
		{
			_lblHudCallout.Text = "";
		}

		string caosTag = _caosHardSel ? " · 🔥 CAOS HARD" : "";
		_lblHudModo.Text = $"{ClimasCarrera[_climaSelIdx].Nombre.ToUpperInvariant()}{caosTag}";
		_lblHudPos.Text = _esCircuitoCerrado ? $"POS  {_posicionActual} / {1 + _rivales.Count}" : (_subModoSelIdx == 2 ? "DRIFT & DONUTS" : "CONTRARRELOJ");
		_lblHudVuelta.Text = _esCircuitoCerrado
			? $"VUELTA {_jugadorVuelta}/{_vueltasTotales}  ·  GATE {_jugadorCpIdx}/{_checkpoints.Count}"
			: $"GATE {_jugadorCpIdx}/{_checkpoints.Count}  ·  {_distJugadorSig:F0} m";

		float tMostrar = _usaCuentaAtrasTiempo ? _tiempoRestante : _tiempoCarrera;
		int min = (int)(tMostrar / 60.0f);
		float seg = tMostrar - min * 60.0f;
		_lblHudTiempo.Text = $"⏱ {min:D2}:{seg:05.2f}";

		if (_vehJugador != null && IsInstanceValid(_vehJugador))
		{
			_lblHudVel.Text = $"{Mathf.RoundToInt(_vehJugador.VelocidadKmh)} KM/H";
			_lblHudMarcha.Text = _vehJugador.MarchaActual == 0 ? "R" : $"G{_vehJugador.MarchaActual}";
			_barHudNitro.Value = _vehJugador.NitroEnergia;
			int agPct = Mathf.RoundToInt(_vehJugador.AgarreSuperficieActual * 100.0f);
			_lblHudAgarre.Text = $"AGARRE: {agPct}%";
			_lblHudAgarre.AddThemeColorOverride("font_color", agPct < 65 ? new Color(0.55f, 0.88f, 1.0f) : new Color(0.65f, 0.96f, 0.75f));
		}

		_lblHudDriftScore.Text = $"DRIFT: {_driftTotalPts:N0} PTS";
		if (_driftActualPts >= 10.0f)
		{
			_lblHudDriftLive.Text = _driftEsDonut ? $"DONUT ×{_driftCombo}: +{_driftActualPts * _driftCombo:N0}" : $"COMBO ×{_driftCombo}: +{_driftActualPts * _driftCombo:N0}";
		}
		else
		{
			_lblHudDriftLive.Text = "";
		}
	}

	private void FinalizarCarrera(bool victoria, string titulo)
	{
		if (_driftActualPts >= 40.0f)
		{
			_driftTotalPts += _driftActualPts * _driftCombo;
			_driftActualPts = 0.0f;
		}
		Estado = EstadoCarrera.Resultados;
		_capaHud.Visible = false;
		_arcoActual.Visible = false;
		_balizaSig.Visible = false;
		_rutaGuia?.EstablecerObjetivo(null, true);
		if (_vehJugador != null && IsInstanceValid(_vehJugador)) _vehJugador.BloquearSalidaCarrera = true;

		int min = (int)(_tiempoCarrera / 60.0f);
		float seg = _tiempoCarrera - min * 60.0f;
		_lblResTitulo.Text = victoria ? $"🏆  {titulo}" : $"🏁  {titulo}";
		_lblResDetalle.Text =
			$"Auto: {Supercars[_autoSelIdx].Nombre}\n" +
			$"Clima: {ClimasCarrera[_climaSelIdx].Nombre} · Caos: {(_caosHardSel ? "CAOS HARD" : "Normal")}\n" +
			$"Tiempo total: {min:D2}:{seg:05.2f}\n" +
			$"Puntaje Drift & Donuts: {_driftTotalPts:N0} PTS (Mejor combo ×{_mejorCombo})";

		_capaRes.Visible = true;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}
}

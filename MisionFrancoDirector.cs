using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Director completo de Misión 04 · FRANCO (Duelo en Azoteas — Solo & Online FFA / Travesía):
/// - Pre-partida con selección obligatoria de sub-modo, tiempo y clima (consenso real entre jugadores Online!).
/// - Ruta aleatoria e intrincada de punta a punta sobre el grafo real de los 2,388 edificios de Maracay.
/// - Parapetos bajos sólidos (0.84m) en techos clave para cobertura real en Prone [Alt].
/// - Regla estricta "El suelo es muerte": 0.55s de aviso mientras todos los láseres convergen + descarga simultánea.
/// - Anti-campeo en interiores (>25s quieto), tope simultáneo de láseres (3 móvil / 4 PC), 3 roles NPC (Estático/Flanqueador/Blindado).
/// - Anclajes visuales cyan del Gancho en pantalla cuando se equipa GrappleGun.
/// - Sensor de proximidad de C4 + alerta parpadeante + Micro-Cámara PiP CCTV en vivo en PC (0 costo GPU cuando no dispara).
/// - Cinemática dramática de C4 oculto al llegar el reloj a 00:00 (slow-mo + paneo al punto ciego + detonación real + tinnitus).
/// - Sin radar/minimapa, manteniendo activos Binoculares [F8], Visión Nocturna [I], bengalas visibles y brújula discreta arriba.
/// </summary>
public partial class MisionFrancoDirector : Node3D
{
	public enum EstadoPartida
	{
		Configuracion = 0,
		Jugando = 1,
		CinematicaC4 = 2,
		Resultados = 3
	}

	public enum SubModoFranco
	{
		TravesiaPuntaAPunta = 0,
		UltimoEnPieSolo = 1,
		DeathmatchOnline = 2
	}

	private sealed class ClimaOpcion
	{
		public int PresetId;
		public string Nombre;
		public string Efecto;
	}

	private static readonly ClimaOpcion[] OpcionesClima =
	{
		new() { PresetId = 1,  Nombre = "Día Soleado",        Efecto = "Viento leve (8 km/h) · Visibilidad total" },
		new() { PresetId = 2,  Nombre = "Atardecer",          Efecto = "Viento 10 km/h · Sombras largas" },
		new() { PresetId = 3,  Nombre = "Noche Despejada",    Efecto = "Viento 6 km/h · Láseres muy visibles · NVG [I]" },
		new() { PresetId = 15, Nombre = "Neblina Densa",      Efecto = "Viento 14 km/h · Visibilidad muy reducida" },
		new() { PresetId = 5,  Nombre = "Tormenta Eléctrica", Efecto = "Viento ~52 km/h · Desvío lateral + rayos" },
		new() { PresetId = 13, Nombre = "Nevada",             Efecto = "Viento 24 km/h · Nieve + huellas de todos" },
		new() { PresetId = 14, Nombre = "Tormenta de Nieve",  Efecto = "Viento ~95 km/h · Fuerte desvío + huellas + ventisca" },
		new() { PresetId = 6,  Nombre = "Huracán",            Efecto = "Viento ~115 km/h · Contraviento extremo + frenado al caminar" },
	};

	private sealed class VotoPeer
	{
		public int Submodo;
		public int ClimaPreset;
		public int NpcCount;
		public int TiempoSeg;
		public bool Listo;
	}

	public EstadoPartida Estado { get; private set; } = EstadoPartida.Configuracion;
	public SubModoFranco SubModoActual { get; private set; } = SubModoFranco.UltimoEnPieSolo;
	public int ClimaPresetActual { get; private set; } = 1;
	public int NpcCountConfig { get; private set; } = 12;
	public int TiempoConfigSeg { get; private set; } = 0; // 0 = sin límite, >0 = contrarreloj, -1 = arcade (+10s/baja)

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil = false;

	// Configuración & consenso online
	private readonly Dictionary<long, VotoPeer> _votosOnline = new();
	private bool _miVotoListo = false;
	private float _acumSyncVoto = 0.0f;

	private sealed class PuenteTrampaFranco
	{
		public StaticBody3D Cuerpo;
		public CollisionShape3D Colision;
		public Vector3 P1;
		public Vector3 P2;
		public Vector3 Mid;
		public Basis BaseOrig;
		public float Len3D;
		public float Ancho;
		public bool EsMadera;
		public bool EsPlataforma;
		public int Estado; // 0 = intacto, 1 = crujiendo, 2 = colapsado
		public float Timer;
		public Material MatPedazo;
	}

	// Ruta de azoteas & balizas
	private readonly List<Mundo.EdificioRegistro> _rutaEdificios = new();
	private int _indiceCheckpoint = 0;
	private bool _metaAlcanzada = false;
	private Node3D _raizEscenaFranco;
	private Node3D _raizBalizas;
	private Node3D _flechaMeta3D;
	private float _flechaMetaBaseY = 0.0f;
	private readonly List<PuenteTrampaFranco> _puentesTrampa = new();
	private readonly List<(RigidBody3D Cuerpo, float Vida)> _escombrosTrampa = new();
	private readonly List<EnemigoIA> _snipersActivos = new();
	private readonly HashSet<ulong> _lasersActivos = new();
	private int _totalSnipersInicial = 0;
	private int _bajasJugador = 0;
	private int _headshotsJugador = 0;
	private int _disparosJugador = 0;
	private float _tiempoRestante = 0.0f;
	private float _tiempoTranscurrido = 0.0f;
	private bool _usaTemporizador = false;
	private bool _esArcade = false;
	private int _ultimoSegundoBeep = 99;
	private float _timerAnclaRefresh = 0.0f;
	private readonly List<(Vector3 Pos, float Dist)> _anclasGancho = new();

	// Regla "El suelo es muerte" + anti-campeo interior
	private float _timerSueloExpuesto = 0.0f;
	private float _timerBeepSuelo = 0.0f;
	private bool _enAvisoSuelo = false;
	private Vector3 _ultimaPosCamp = Vector3.Zero;
	private float _timerQuietoInterior = 0.0f;

	// Sensor de proximidad C4 + Micro-Cámara PiP CCTV (PC)
	private readonly List<(int Id, Vector3 Pos, Vector3 Normal)> _c4Buf = new();
	private int _c4AlertaId = -1;
	private float _c4AlertaDist = 99.0f;
	private float _c4AlertaTimer = 0.0f;
	private float _c4BeepCooldown = 0.0f;
	private SubViewport _c4PipViewport;
	private Camera3D _c4PipCam;
	private PanelContainer _c4PipPanel;
	private TextureRect _c4PipTexRect;
	private Label _c4PipLabel;
	private float _c4PipTimer = 0.0f;

	// Cinemática C4 oculto al acabarse el tiempo
	private float _cineTimer = 0.0f;
	private double _cineUltimoSec = 0.0;
	private Camera3D _cineCam;
	private Node3D _cineC4Nodo;
	private MeshInstance3D _cineC4Led;
	private Vector3 _cineC4Pos = Vector3.Zero;
	private Vector3 _cineJugPos = Vector3.Zero;
	private bool _cineDetonado = false;
	private bool _cineBeepFinalEmitido = false;
	private string _causaFinTexto = "";
	private bool _fueVictoria = false;

	// UI Capas
	private CanvasLayer _capaConfig;
	private PanelContainer _panelConfig;
	private Label _lblSubmodoInfo;
	private OptionButton _optSubmodo;
	private OptionButton _optTiempo;
	private OptionButton _optClima;
	private Label _lblClimaEfecto;
	private HBoxContainer _filaNpcs;
	private HSlider _sliderNpcs;
	private Label _lblNpcsVal;
	private Label _lblConsenso;
	private Button _btnIniciar;
	private Button _btnSalirLobby;

	private CanvasLayer _capaHud;
	private Control _hudDraw;
	private PanelContainer _panelResultados;
	private Label _lblResTitulo;
	private Label _lblResDetalle;
	private Button _btnReintentar;
	private Button _btnReconfigurar;
	private Button _btnResLobby;

	private float _animTiempo = 0.0f;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "MisionFrancoDirector";

		NpcCountConfig = _esMovil ? 8 : 14;
		ClimaPresetActual = 1;
		SubModoActual = EsOnline() ? SubModoFranco.DeathmatchOnline : SubModoFranco.TravesiaPuntaAPunta;

		_raizEscenaFranco = new Node3D { Name = "EscenaMisionFranco" };
		AddChild(_raizEscenaFranco);

		ConstruirUiConfig();
		ConstruirUiHud();
		ConstruirC4PipCam();
		ConstruirUiResultados();

		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.FrancoVotoRecibido += OnVotoOnlineRecibido;
			RedMultijugador.Instancia.FrancoPartidaIniciada += OnPartidaOnlineIniciada;
			RedMultijugador.Instancia.FrancoBajaRecibida += OnBajaOnlineRecibida;
			RedMultijugador.Instancia.FrancoVictoriaRecibida += OnVictoriaOnlineRecibida;
		}

		_jugador.ConfigurarModoMisionFranco(true);
		_jugador.PosicionarAlRasDeCalleInicial();
		MostrarPantallaConfig();
	}

	public override void _ExitTree()
	{
		Engine.TimeScale = 1.0;
		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.FrancoVotoRecibido -= OnVotoOnlineRecibido;
			RedMultijugador.Instancia.FrancoPartidaIniciada -= OnPartidaOnlineIniciada;
			RedMultijugador.Instancia.FrancoBajaRecibida -= OnBajaOnlineRecibida;
			RedMultijugador.Instancia.FrancoVictoriaRecibida -= OnVictoriaOnlineRecibida;
		}
		if (_jugador != null && IsInstanceValid(_jugador))
		{
			_jugador.ConfigurarModoMisionFranco(false);
		}
	}

	private static bool EsOnline()
	{
		return RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo;
	}

	private long MiPeerId()
	{
		return (RedMultijugador.Instancia?.Multiplayer?.MultiplayerPeer != null)
			? RedMultijugador.Instancia.Multiplayer.GetUniqueId()
			: 1;
	}

	// =========================================================================
	// CONSTRUCCIÓN DE UI (CONFIG PRE-PARTIDA + HUD DISCRETO + PiP C4 + RESULTADOS)
	// =========================================================================
	private void ConstruirUiConfig()
	{
		_capaConfig = new CanvasLayer { Name = "FrancoConfigLayer", Layer = 16 };
		AddChild(_capaConfig);

		var backdrop = new ColorRect { Color = new Color(0.01f, 0.02f, 0.05f, 0.72f) };
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaConfig.AddChild(backdrop);

		var center = new CenterContainer();
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaConfig.AddChild(center);

		_panelConfig = new PanelContainer
		{
			CustomMinimumSize = new Vector2(_esMovil ? 500 : 530, 0)
		};
		_panelConfig.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.06f, 0.11f, 0.96f),
			BorderColor = new Color(0.95f, 0.34f, 0.24f, 0.90f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12
		});
		center.AddChild(_panelConfig);

		var v = new VBoxContainer();
		v.AddThemeConstantOverride("separation", 6);
		_panelConfig.AddChild(v);

		var lblTit = new Label { Text = "🎯 MISIÓN 04 · FRANCO — CONFIGURACIÓN DE OPERACIÓN" };
		lblTit.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 17);
		lblTit.AddThemeColorOverride("font_color", new Color(1.0f, 0.44f, 0.32f));
		v.AddChild(lblTit);

		var lblEq = new Label
		{
			Text = "EQUIPO: Sniper .50 CAL · Gancho · C4 (PiP PC) · M67 · M18 Humo · Binoculares [F8] · NVG [I]\nBLOQUEADO: Radar, Cuchillo, Fight, Satélite, Dron, Sonar [X], Vehículos y Clima en partida",
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		lblEq.AddThemeFontSizeOverride("font_size", 11);
		lblEq.AddThemeColorOverride("font_color", new Color(0.72f, 0.86f, 0.96f));
		v.AddChild(lblEq);

		// Sub-modo
		var hSub = new HBoxContainer();
		hSub.AddThemeConstantOverride("separation", 10);
		hSub.AddChild(new Label { Text = "MODO:", CustomMinimumSize = new Vector2(110, 0) });
		_optSubmodo = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_optSubmodo.AddItem("Travesía de Punta a Punta (Ruta Aleatoria)", (int)SubModoFranco.TravesiaPuntaAPunta);
		_optSubmodo.AddItem("Último en Pie · Personalizado (Solo vs NPCs)", (int)SubModoFranco.UltimoEnPieSolo);
		_optSubmodo.AddItem("Deathmatch Online · Todos contra Todos", (int)SubModoFranco.DeathmatchOnline);
		_optSubmodo.Select(EsOnline() ? 2 : 0);
		_optSubmodo.ItemSelected += (idx) =>
		{
			SubModoActual = (SubModoFranco)_optSubmodo.GetItemId((int)idx);
			_miVotoListo = false;
			ActualizarUiConfig();
			EnviarVotoOnlineSiAplica();
		};
		hSub.AddChild(_optSubmodo);
		v.AddChild(hSub);

		_lblSubmodoInfo = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		_lblSubmodoInfo.AddThemeFontSizeOverride("font_size", 12);
		_lblSubmodoInfo.AddThemeColorOverride("font_color", new Color(0.95f, 0.86f, 0.56f));
		v.AddChild(_lblSubmodoInfo);

		// Cantidad de NPCs
		_filaNpcs = new HBoxContainer();
		_filaNpcs.AddThemeConstantOverride("separation", 10);
		_filaNpcs.AddChild(new Label { Text = "FRANCOTIRADORES:", CustomMinimumSize = new Vector2(145, 0) });
		int maxNpc = _esMovil ? 18 : 40;
		_sliderNpcs = new HSlider
		{
			MinValue = 4,
			MaxValue = maxNpc,
			Step = 1,
			Value = Mathf.Clamp(NpcCountConfig, 4, maxNpc),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		_lblNpcsVal = new Label { Text = $"{NpcCountConfig} NPCs", CustomMinimumSize = new Vector2(72, 0) };
		_sliderNpcs.ValueChanged += (val) =>
		{
			NpcCountConfig = (int)val;
			_lblNpcsVal.Text = $"{NpcCountConfig} NPCs";
			_miVotoListo = false;
			EnviarVotoOnlineSiAplica();
		};
		_filaNpcs.AddChild(_sliderNpcs);
		_filaNpcs.AddChild(_lblNpcsVal);
		v.AddChild(_filaNpcs);

		// Temporizador
		var hTim = new HBoxContainer();
		hTim.AddThemeConstantOverride("separation", 10);
		hTim.AddChild(new Label { Text = "TIEMPO:", CustomMinimumSize = new Vector2(110, 0) });
		_optTiempo = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_optTiempo.AddItem("Sin límite de tiempo", 0);
		_optTiempo.AddItem("Contrarreloj 3 min (C4 oculto al 00:00)", 180);
		_optTiempo.AddItem("Contrarreloj 5 min (C4 oculto al 00:00)", 300);
		_optTiempo.AddItem("Arcade 2 min (+10s por baja · C4 al 00:00)", -1);
		_optTiempo.ItemSelected += (idx) =>
		{
			TiempoConfigSeg = _optTiempo.GetItemId((int)idx);
			_miVotoListo = false;
			EnviarVotoOnlineSiAplica();
		};
		hTim.AddChild(_optTiempo);
		v.AddChild(hTim);

		// Clima obligatorio (bloqueado durante la partida)
		var hCli = new HBoxContainer();
		hCli.AddThemeConstantOverride("separation", 10);
		hCli.AddChild(new Label { Text = "CLIMA (FIJO):", CustomMinimumSize = new Vector2(110, 0) });
		_optClima = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		for (int i = 0; i < OpcionesClima.Length; i++)
		{
			_optClima.AddItem(OpcionesClima[i].Nombre, OpcionesClima[i].PresetId);
		}
		_optClima.ItemSelected += (idx) =>
		{
			ClimaPresetActual = _optClima.GetItemId((int)idx);
			_miVotoListo = false;
			ActualizarUiConfig();
			EnviarVotoOnlineSiAplica();
		};
		hCli.AddChild(_optClima);
		v.AddChild(hCli);

		_lblClimaEfecto = new Label { AutowrapMode = TextServer.AutowrapMode.Word };
		_lblClimaEfecto.AddThemeFontSizeOverride("font_size", 12);
		_lblClimaEfecto.AddThemeColorOverride("font_color", new Color(0.54f, 0.92f, 1.0f));
		v.AddChild(_lblClimaEfecto);

		_lblConsenso = new Label { AutowrapMode = TextServer.AutowrapMode.Word, Visible = false };
		_lblConsenso.AddThemeFontSizeOverride("font_size", 12);
		_lblConsenso.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.28f));
		v.AddChild(_lblConsenso);

		var hBtns = new HBoxContainer();
		hBtns.AddThemeConstantOverride("separation", 10);
		_btnIniciar = new Button
		{
			Text = "DESPLEGAR EN AZOTEA",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 36)
		};
		_btnIniciar.AddThemeStyleboxOverride("normal", new StyleBoxFlat
		{
			BgColor = new Color(0.84f, 0.24f, 0.16f, 0.96f),
			CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7
		});
		_btnIniciar.Pressed += AlPulsarIniciarOListo;
		hBtns.AddChild(_btnIniciar);

		_btnSalirLobby = new Button { Text = "VOLVER AL LOBBY", CustomMinimumSize = new Vector2(142, 36) };
		_btnSalirLobby.Pressed += VolverAlLobby;
		hBtns.AddChild(_btnSalirLobby);
		v.AddChild(hBtns);
	}

	private void ConstruirUiHud()
	{
		_capaHud = new CanvasLayer { Name = "FrancoHudLayer", Layer = 11 };
		AddChild(_capaHud);

		_hudDraw = new Control { Name = "FrancoHudCanvas", MouseFilter = Control.MouseFilterEnum.Ignore };
		_hudDraw.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_hudDraw.Draw += DibujarHudFranco;
		_capaHud.AddChild(_hudDraw);
		_capaHud.Visible = false;
	}

	private void ConstruirC4PipCam()
	{
		if (_esMovil) return; // Micro-Cámara PiP C4 exclusiva de PC para mantener FPS altos en Android

		_c4PipViewport = new SubViewport
		{
			Name = "ViewportC4PiP",
			Size = new Vector2I(220, 140),
			OwnWorld3D = false,
			Msaa3D = Viewport.Msaa.Disabled,
			PositionalShadowAtlasSize = 0,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
		};
		AddChild(_c4PipViewport);

		_c4PipCam = new Camera3D
		{
			Name = "CamC4PiP",
			Current = true,
			Fov = 72.0f,
			Near = 0.08f,
			Far = 90.0f
		};
		_c4PipViewport.AddChild(_c4PipCam);

		_c4PipPanel = new PanelContainer
		{
			Name = "PanelC4PiP",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Position = new Vector2(18, 92)
		};
		_c4PipPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.02f, 0.03f, 0.94f),
			BorderColor = new Color(1.0f, 0.22f, 0.16f, 0.95f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
			ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4
		});
		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 2);
		_c4PipLabel = new Label { Text = "CAM C4 #1 ● REC" };
		_c4PipLabel.AddThemeFontSizeOverride("font_size", 11);
		_c4PipLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.30f, 0.24f));
		vb.AddChild(_c4PipLabel);

		_c4PipTexRect = new TextureRect
		{
			Texture = _c4PipViewport.GetTexture(),
			CustomMinimumSize = new Vector2(220, 140),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			Modulate = new Color(0.86f, 0.92f, 0.88f, 0.96f)
		};
		vb.AddChild(_c4PipTexRect);
		_c4PipPanel.AddChild(vb);
		_capaHud.AddChild(_c4PipPanel);
	}

	private void ConstruirUiResultados()
	{
		_panelResultados = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(460, 0) };
		var cc = new CenterContainer();
		cc.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		cc.AddChild(_panelResultados);
		_capaHud.AddChild(cc);

		_panelResultados.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.04f, 0.08f, 0.94f),
			BorderColor = new Color(1.0f, 0.36f, 0.22f, 0.92f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18
		});
		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 10);
		_panelResultados.AddChild(vb);

		_lblResTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_lblResTitulo.AddThemeFontSizeOverride("font_size", 22);
		vb.AddChild(_lblResTitulo);

		_lblResDetalle = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResDetalle.AddThemeFontSizeOverride("font_size", 14);
		vb.AddChild(_lblResDetalle);

		var hb = new HBoxContainer();
		hb.AddThemeConstantOverride("separation", 10);
		_btnReintentar = new Button { Text = "REINTENTAR", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
		_btnReintentar.Pressed += () => IniciarPartida(SubModoActual, ClimaPresetActual, (int)(Time.GetTicksUsec() & 0x7FFFFFFF), TiempoConfigSeg);
		hb.AddChild(_btnReintentar);

		_btnReconfigurar = new Button { Text = "CAMBIAR MODO / CLIMA", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
		_btnReconfigurar.Pressed += MostrarPantallaConfig;
		hb.AddChild(_btnReconfigurar);

		_btnResLobby = new Button { Text = "LOBBY", CustomMinimumSize = new Vector2(90, 40) };
		_btnResLobby.Pressed += VolverAlLobby;
		hb.AddChild(_btnResLobby);
		vb.AddChild(hb);
	}

	private void MostrarPantallaConfig()
	{
		Engine.TimeScale = 1.0;
		LimpiarPartida();
		Estado = EstadoPartida.Configuracion;
		_miVotoListo = false;
		if (_capaConfig != null) _capaConfig.Visible = true;
		if (_capaHud != null) _capaHud.Visible = false;
		if (_panelResultados != null) _panelResultados.Visible = false;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
		ActualizarUiConfig();
	}

	private void ActualizarUiConfig()
	{
		if (_lblSubmodoInfo != null)
		{
			_lblSubmodoInfo.Text = SubModoActual switch
			{
				SubModoFranco.TravesiaPuntaAPunta => "Ruta aleatoria intrincada entre techos (de extremo a extremo del mapa). Sigue bengalas + brújula discreta arriba o Binoculares [F8].",
				SubModoFranco.UltimoEnPieSolo => "Elimina a todos los francotiradores procedurales (Estáticos, Flanqueadores y Blindados) con duelo exacto a máximo 2 disparos.",
				_ => "Todos contra todos sin equipos. El suelo sigue siendo muerte instantánea por centinelas perimetrales."
			};
		}
		if (_filaNpcs != null)
		{
			_filaNpcs.Visible = (SubModoActual != SubModoFranco.DeathmatchOnline);
		}
		if (_lblClimaEfecto != null)
		{
			string ef = "Viento leve";
			foreach (var op in OpcionesClima)
			{
				if (op.PresetId == ClimaPresetActual) { ef = op.Efecto; break; }
			}
			_lblClimaEfecto.Text = $"EFECTO FÍSICO: {ef}";
		}
		ActualizarUiConsensoOnline();
	}

	private void EnviarVotoOnlineSiAplica()
	{
		if (!EsOnline()) return;
		long miId = MiPeerId();
		_votosOnline[miId] = new VotoPeer
		{
			Submodo = (int)SubModoActual,
			ClimaPreset = ClimaPresetActual,
			NpcCount = NpcCountConfig,
			TiempoSeg = TiempoConfigSeg,
			Listo = _miVotoListo
		};
		RedMultijugador.Instancia?.NotificarFrancoVoto((int)SubModoActual, ClimaPresetActual, NpcCountConfig, TiempoConfigSeg, _miVotoListo);
		ActualizarUiConsensoOnline();
	}

	private void ActualizarUiConsensoOnline()
	{
		if (_lblConsenso == null || _btnIniciar == null) return;
		bool online = EsOnline();
		var participantes = online ? RedMultijugador.Instancia.ObtenerListaParticipantesSala() : new List<(long, string)>();
		if (!online || participantes.Count < 2)
		{
			_lblConsenso.Visible = false;
			_btnIniciar.Text = "DESPLEGAR EN AZOTEA";
			_btnIniciar.Disabled = false;
			return;
		}

		_lblConsenso.Visible = true;
		var sb = new System.Text.StringBuilder();
		bool todosMismoClima = true;
		bool todosListos = true;
		int climaRef = ClimaPresetActual;
		foreach (var (pid, nom) in participantes)
		{
			if (_votosOnline.TryGetValue(pid, out var vp))
			{
				string nomClima = ObtenerNombreClima(vp.ClimaPreset);
				if (vp.ClimaPreset != climaRef) todosMismoClima = false;
				if (!vp.Listo) todosListos = false;
				sb.AppendLine($"• {nom}: {nomClima} [{(vp.Listo ? "LISTO" : "ELIGIENDO")}]");
			}
			else
			{
				todosMismoClima = false;
				todosListos = false;
				sb.AppendLine($"• {nom}: esperando voto de clima...");
			}
		}

		if (!todosMismoClima)
		{
			sb.Append("⚠ ACUERDO REQUERIDO: Todos deben elegir el mismo clima antes de iniciar.");
			_btnIniciar.Text = _miVotoListo ? "ESPERANDO ACUERDO..." : "CONFIRMAR MI VOTO";
		}
		else if (!todosListos)
		{
			sb.Append("✓ Mismo clima acordado. Pulsa LISTO para iniciar juntos.");
			_btnIniciar.Text = _miVotoListo ? "ESPERANDO A TODOS..." : "MARCAR LISTO";
		}
		else
		{
			sb.Append("✓ ¡Todos listos! Iniciando operación...");
			_btnIniciar.Text = "INICIAR PARTIDA";
		}
		_lblConsenso.Text = sb.ToString();
	}

	private static string ObtenerNombreClima(int presetId)
	{
		foreach (var op in OpcionesClima)
		{
			if (op.PresetId == presetId) return op.Nombre;
		}
		return "Día Soleado";
	}

	private void AlPulsarIniciarOListo()
	{
		bool online = EsOnline();
		var participantes = online ? RedMultijugador.Instancia.ObtenerListaParticipantesSala() : new List<(long, string)>();
		if (online && participantes.Count >= 2)
		{
			_miVotoListo = true;
			EnviarVotoOnlineSiAplica();
			EvaluarInicioConsensuadoOnline();
			return;
		}

		int semilla = (int)(Time.GetTicksUsec() & 0x7FFFFFFF);
		if (online)
		{
			RedMultijugador.Instancia?.NotificarFrancoIniciarPartida((int)SubModoActual, ClimaPresetActual, semilla, TiempoConfigSeg);
		}
		IniciarPartida(SubModoActual, ClimaPresetActual, semilla, TiempoConfigSeg);
	}

	private void EvaluarInicioConsensuadoOnline()
	{
		if (!EsOnline() || Estado != EstadoPartida.Configuracion) return;
		var participantes = RedMultijugador.Instancia.ObtenerListaParticipantesSala();
		if (participantes.Count < 2) return;
		int climaRef = -1;
		foreach (var (pid, _) in participantes)
		{
			if (!_votosOnline.TryGetValue(pid, out var vp) || !vp.Listo) return;
			if (climaRef < 0) climaRef = vp.ClimaPreset;
			else if (vp.ClimaPreset != climaRef) return;
		}
		if (RedMultijugador.Instancia.EsServidor)
		{
			int semilla = (int)(Time.GetTicksUsec() & 0x7FFFFFFF);
			RedMultijugador.Instancia.NotificarFrancoIniciarPartida((int)SubModoActual, climaRef, semilla, TiempoConfigSeg);
			IniciarPartida(SubModoActual, climaRef, semilla, TiempoConfigSeg);
		}
	}

	private void OnVotoOnlineRecibido(long peerId, int submodo, int climaPreset, int npcCount, int tiempoSeg, bool listo)
	{
		_votosOnline[peerId] = new VotoPeer
		{
			Submodo = submodo,
			ClimaPreset = climaPreset,
			NpcCount = npcCount,
			TiempoSeg = tiempoSeg,
			Listo = listo
		};
		ActualizarUiConsensoOnline();
		EvaluarInicioConsensuadoOnline();
	}

	private void OnPartidaOnlineIniciada(int submodo, int climaPreset, int semillaRuta, int tiempoSeg)
	{
		IniciarPartida((SubModoFranco)submodo, climaPreset, semillaRuta, tiempoSeg);
	}

	private void OnBajaOnlineRecibida(long victimaPeer, long atacantePeer, string motivo)
	{
		if (Estado != EstadoPartida.Jugando) return;
		if (atacantePeer == MiPeerId())
		{
			_bajasJugador++;
			if (_esArcade) _tiempoRestante += 10.0f;
		}
		_mundo?.Combate?.MostrarAlerta($"☠ BAJA ONLINE ({motivo})", 2.4f);
	}

	private void OnVictoriaOnlineRecibida(long ganadorPeer, string motivo)
	{
		if (Estado == EstadoPartida.Resultados) return;
		bool gane = ganadorPeer == MiPeerId();
		FinalizarPartida(gane, gane ? $"¡VICTORIA! {motivo}" : $"FIN DE RONDA · {motivo}");
	}

	private void VolverAlLobby()
	{
		Engine.TimeScale = 1.0;
		RedMultijugador.Instancia?.EstablecerSalaModoFranco(false);
		RedMultijugador.Instancia?.Desconectar();
		SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
		GetTree().ChangeSceneToFile("res://lobby_avatar.tscn");
	}

	// =========================================================================
	// INICIO Y LIMPIEZA DE PARTIDA + GRAFO ALEATORIO DE AZOTEAS
	// =========================================================================
	private void LimpiarPartida()
	{
		Engine.TimeScale = 1.0;
		if (_cineCam != null && IsInstanceValid(_cineCam)) { _cineCam.QueueFree(); _cineCam = null; }
		if (_cineC4Nodo != null && IsInstanceValid(_cineC4Nodo)) { _cineC4Nodo.QueueFree(); _cineC4Nodo = null; }
		if (_c4PipViewport != null) _c4PipViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		if (_c4PipPanel != null) _c4PipPanel.Visible = false;
		if (_raizEscenaFranco != null)
		{
			foreach (Node ch in _raizEscenaFranco.GetChildren()) ch.QueueFree();
		}
		_raizBalizas = null;
		_flechaMeta3D = null;
		_metaAlcanzada = false;
		_puentesTrampa.Clear();
		foreach (var (cuerpoE, _) in _escombrosTrampa)
		{
			if (cuerpoE != null && IsInstanceValid(cuerpoE)) cuerpoE.QueueFree();
		}
		_escombrosTrampa.Clear();
		foreach (var s in _snipersActivos)
		{
			if (s != null && IsInstanceValid(s)) s.QueueFree();
		}
		_snipersActivos.Clear();
		_lasersActivos.Clear();
		_rutaEdificios.Clear();
		_anclasGancho.Clear();
		_indiceCheckpoint = 0;
		_timerSueloExpuesto = 0.0f;
		_timerBeepSuelo = 0.0f;
		_enAvisoSuelo = false;
		_timerQuietoInterior = 0.0f;
		_c4AlertaId = -1;
		_c4AlertaTimer = 0.0f;
		_c4PipTimer = 0.0f;
	}

	private void IniciarPartida(SubModoFranco submodo, int climaPreset, int semillaRuta, int tiempoSeg)
	{
		LimpiarPartida();
		SubModoActual = submodo;
		ClimaPresetActual = climaPreset;
		TiempoConfigSeg = tiempoSeg;

		// Aplicar y BLOQUEAR clima elegido
		_mundo?.Clima?.AplicarPresetClimaExacto(climaPreset);
		_jugador.ClimaBloqueadoPorMision = true;
		_jugador.ConfigurarModoMisionFranco(true);

		// Temporizador
		_esArcade = tiempoSeg == -1;
		_usaTemporizador = tiempoSeg != 0;
		_tiempoRestante = _esArcade ? 120.0f : (tiempoSeg > 0 ? tiempoSeg : 0.0f);
		_tiempoTranscurrido = 0.0f;
		_ultimoSegundoBeep = 99;
		_bajasJugador = 0;
		_headshotsJugador = 0;
		_disparosJugador = 0;
		_cineDetonado = false;
		_cineBeepFinalEmitido = false;

		// Generar ruta aleatoria intrincada de azoteas
		GenerarRutaAzoteasAleatoria(semillaRuta);

		// Spawn en la primera azotea plana (platabanda — Mundo.cs ya incluye su parapeto de concreto de 0.92m!)
		Vector3 posSpawn = _jugador.GlobalPosition;
		float yawSpawn = 0.0f;
		if (_rutaEdificios.Count > 0)
		{
			var edIni = _rutaEdificios[0];
			posSpawn = new Vector3(edIni.CentroXZ.X, edIni.TopY + 0.02f, edIni.CentroXZ.Y);
			if (_rutaEdificios.Count > 1)
			{
				Vector2 d = _rutaEdificios[1].CentroXZ - edIni.CentroXZ;
				yawSpawn = Mathf.Atan2(-d.X, -d.Y);
			}
			// Tablas delgadas sin pasamanos apoyadas exactamente EN EL FILO SUPERIOR de los parapetos/bordes (más trampas al azar!)
			ConstruirPuentesYAndamiosAzoteas(semillaRuta);
		}
		if (SubModoActual == SubModoFranco.TravesiaPuntaAPunta)
		{
			ConstruirBalizasTravesia();
		}

		// Spawn de francotiradores procedurales
		int cantNpcs = SubModoActual == SubModoFranco.DeathmatchOnline
			? (_esMovil ? 6 : 8) // Centinelas perimetrales para ejecutar al que toque el suelo
			: Mathf.Clamp(NpcCountConfig, 4, _esMovil ? 18 : 40);
		SpawnearSnipersProcedurales(cantNpcs, new Random(semillaRuta + 911));

		_jugador.RestaurarParaReinicioFranco(posSpawn, yawSpawn);
		_ultimaPosCamp = posSpawn;

		Estado = EstadoPartida.Jugando;
		if (_capaConfig != null) _capaConfig.Visible = false;
		if (_capaHud != null) _capaHud.Visible = true;
		if (_panelResultados != null) _panelResultados.Visible = false;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;

		_mundo?.Combate?.MostrarAlerta(
			SubModoActual == SubModoFranco.TravesiaPuntaAPunta
				? $"🎯 FRANCO TRAVESÍA ({_snipersActivos.Count} NPCs · {_rutaEdificios.Count} TECHOS) · ELIMINA A TODOS PARA GANAR"
				: $"🎯 FRANCO · {_snipersActivos.Count} FRANCOTIRADORES · DUELO A 2 TIROS",
			4.0f);
	}

	private void GenerarRutaAzoteasAleatoria(int semilla)
	{
		_rutaEdificios.Clear();
		if (_mundo == null) return;
		var todos = new List<Mundo.EdificioRegistro>();
		foreach (var ed in _mundo.ObtenerTodosLosEdificios())
		{
			if (ed == null || ed.Destruido || ed.Area < 24.0f || ed.Alto < 3.0f) continue;
			todos.Add(ed);
		}
		if (todos.Count < 4) return;

		var rng = new Random(semilla);

		// Elegir extremos opuestos del mapa real
		float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
		foreach (var ed in todos)
		{
			if (ed.CentroXZ.X < minX) minX = ed.CentroXZ.X;
			if (ed.CentroXZ.X > maxX) maxX = ed.CentroXZ.X;
			if (ed.CentroXZ.Y < minZ) minZ = ed.CentroXZ.Y;
			if (ed.CentroXZ.Y > maxZ) maxZ = ed.CentroXZ.Y;
		}
		Vector2 esquinaA = rng.Next(2) == 0 ? new Vector2(minX + 80, minZ + 80) : new Vector2(minX + 80, maxZ - 80);
		Vector2 esquinaB = new Vector2(maxX - 80, esquinaA.Y < (minZ + maxZ) * 0.5f ? maxZ - 80 : minZ + 80);
		if (rng.Next(2) == 0) (esquinaA, esquinaB) = (esquinaB, esquinaA);

		int BuscarMasCercano(Vector2 pt, bool exigirPlana)
		{
			int best = -1; float bestD = float.MaxValue;
			if (exigirPlana)
			{
				// Prioridad estricta a techos planos reales (platabanda RoofStyle == 0) para que el parapeto 0.84m
				// de Prone rodee una losa 100% plana sin crestas de zinc inclinadas
				for (int i = 0; i < todos.Count; i++)
				{
					if (todos[i].RoofStyle != 0 || todos[i].Area < 34.0f) continue;
					float d = todos[i].CentroXZ.DistanceSquaredTo(pt);
					if (d < bestD) { bestD = d; best = i; }
				}
				if (best >= 0) return best;
			}
			best = 0; bestD = float.MaxValue;
			for (int i = 0; i < todos.Count; i++)
			{
				float d = todos[i].CentroXZ.DistanceSquaredTo(pt);
				if (d < bestD) { bestD = d; best = i; }
			}
			return best;
		}

		int idxInicio = BuscarMasCercano(esquinaA, true);
		int idxFin = BuscarMasCercano(esquinaB, true);

		// Construir ruta zigzagueante con puntos intermedios aleatorios y saltos dentro de alcance del gancho (<= 56m)
		var visitados = new HashSet<int> { idxInicio };
		_rutaEdificios.Add(todos[idxInicio]);

		int maxPasos = 42;
		Vector2[] metas =
		{
			todos[idxInicio].CentroXZ.Lerp(todos[idxFin].CentroXZ, 0.33f) + new Vector2(rng.Next(-220, 220), rng.Next(-180, 180)),
			todos[idxInicio].CentroXZ.Lerp(todos[idxFin].CentroXZ, 0.68f) + new Vector2(rng.Next(-220, 220), rng.Next(-180, 180)),
			todos[idxFin].CentroXZ
		};
		int metaIdx = 0;
		int curIdx = idxInicio;

		for (int paso = 0; paso < maxPasos; paso++)
		{
			var cur = todos[curIdx];
			Vector2 meta = metas[Math.Min(metaIdx, metas.Length - 1)];
			if (cur.CentroXZ.DistanceTo(meta) < 95.0f && metaIdx < metas.Length - 1) metaIdx++;
			if (curIdx == idxFin || (metaIdx == metas.Length - 1 && cur.CentroXZ.DistanceTo(todos[idxFin].CentroXZ) < 55.0f))
			{
				if (curIdx != idxFin) _rutaEdificios.Add(todos[idxFin]);
				break;
			}

			int mejorNext = -1;
			float mejorScore = float.MaxValue;
			for (int j = 0; j < todos.Count; j++)
			{
				if (visitados.Contains(j)) continue;
				var cand = todos[j];
				float d = cur.CentroXZ.DistanceTo(cand.CentroXZ);
				if (d < 16.0f || d > 58.0f) continue;
				if (cand.TopY - cur.TopY > 24.0f) continue;
				float score = cand.CentroXZ.DistanceTo(meta) + (float)rng.NextDouble() * 42.0f;
				if (cand.RoofStyle == 0) score -= 12.0f;
				if (score < mejorScore) { mejorScore = score; mejorNext = j; }
			}
			if (mejorNext < 0)
			{
				// Fallback de puente hasta 95m para jamás quedar cortado en una avenida ancha
				for (int j = 0; j < todos.Count; j++)
				{
					if (visitados.Contains(j)) continue;
					var cand = todos[j];
					float d = cur.CentroXZ.DistanceTo(cand.CentroXZ);
					if (d < 18.0f || d > 95.0f) continue;
					float score = cand.CentroXZ.DistanceTo(meta) + d * 0.5f;
					if (score < mejorScore) { mejorScore = score; mejorNext = j; }
				}
			}
			if (mejorNext < 0) break;
			visitados.Add(mejorNext);
			_rutaEdificios.Add(todos[mejorNext]);
			curIdx = mejorNext;
		}
	}

	private static void BuscarPuntosBordeMasCercanos(Mundo.EdificioRegistro edA, Mundo.EdificioRegistro edB, out Vector2 bordeA, out Vector2 bordeB, out float gap)
	{
		var ptsA = new List<Vector2>();
		var ptsB = new List<Vector2>();
		static void Recolectar(Mundo.EdificioRegistro ed, List<Vector2> dst)
		{
			var fp = ed.Footprint;
			if (fp == null || fp.Length < 3) { dst.Add(ed.CentroXZ); return; }
			for (int i = 0; i < fp.Length; i++)
			{
				Vector2 a = fp[i];
				Vector2 b = fp[(i + 1) % fp.Length];
				dst.Add(a);
				dst.Add((a + b) * 0.5f);
			}
		}
		Recolectar(edA, ptsA);
		Recolectar(edB, ptsB);

		bordeA = edA.CentroXZ;
		bordeB = edB.CentroXZ;
		float bestSq = float.MaxValue;
		for (int i = 0; i < ptsA.Count; i++)
		{
			for (int j = 0; j < ptsB.Count; j++)
			{
				float sq = ptsA[i].DistanceSquaredTo(ptsB[j]);
				if (sq < bestSq)
				{
					bestSq = sq;
					bordeA = ptsA[i];
					bordeB = ptsB[j];
				}
			}
		}
		gap = Mathf.Sqrt(bestSq);
	}

	private void ConstruirPuentesYAndamiosAzoteas(int semillaRuta)
	{
		if (_mundo == null || _raizEscenaFranco == null || _rutaEdificios.Count == 0) return;

		var rngPuentes = new Random(semillaRuta + 4099);
		var sb = new StaticBody3D { Name = "TablasYAndamiosFranco", CollisionLayer = 1, CollisionMask = 1 };
		_raizEscenaFranco.AddChild(sb);

		var matMadera = new StandardMaterial3D { AlbedoColor = new Color(0.54f, 0.36f, 0.20f), Roughness = 0.90f };
		var matMaderaPodrida = new StandardMaterial3D { AlbedoColor = new Color(0.41f, 0.27f, 0.16f), Roughness = 0.95f };
		var matMaderaOsc = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.22f, 0.12f), Roughness = 0.92f };
		var matAcero = new StandardMaterial3D { AlbedoColor = new Color(0.44f, 0.48f, 0.52f), Metallic = 0.45f, Roughness = 0.60f };
		var matAceroOxidado = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.32f, 0.24f), Metallic = 0.35f, Roughness = 0.80f };

		var paresConectados = new HashSet<long>();
		static long ClavePar(int a, int b) => a < b ? (((long)a << 32) | (uint)b) : (((long)b << 32) | (uint)a);

		static void AddBoxEn(StaticBody3D destino, Transform3D xf, Vector3 sz, Material mat, bool conColision)
		{
			destino.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = sz },
				Transform = xf,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			if (conColision)
			{
				destino.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz }, Transform = xf });
			}
		}

		// Tablón de acceso compacto por el lado INTERIOR del parapeto (sube desde el piso de la azotea hasta el filo superior)
		void AgregarSubidaAlFilo(Mundo.EdificioRegistro ed, Vector2 bordeXZ, float filoY)
		{
			float parH = filoY - ed.TopY;
			if (parH < 0.38f) return;
			Vector2 haciaCentro = ed.CentroXZ - bordeXZ;
			if (haciaCentro.LengthSquared() < 0.4f) return;
			Vector2 dirIn = haciaCentro.Normalized();
			float distPie = Mathf.Clamp(parH * 1.65f, 1.10f, Mathf.Min(1.90f, haciaCentro.Length() * 0.72f));
			Vector2 pieXZ = bordeXZ + dirIn * distPie;
			Vector2 cimaXZ = bordeXZ + dirIn * 0.16f;
			Vector3 pPie = new Vector3(pieXZ.X, ed.TopY + 0.03f, pieXZ.Y);
			Vector3 pCima = new Vector3(cimaXZ.X, filoY + 0.02f, cimaXZ.Y);
			Vector3 dR = pCima - pPie;
			float lR = dR.Length();
			if (lR < 0.5f) return;
			Vector3 dirR = dR / lR;
			Vector3 rgtR = dirR.Cross(Vector3.Up);
			rgtR = rgtR.LengthSquared() > 0.001f ? rgtR.Normalized() : Vector3.Right;
			Vector3 upR = rgtR.Cross(dirR).Normalized();
			Basis bR = new Basis(rgtR, upR, -dirR);
			AddBoxEn(sb, new Transform3D(bR, (pPie + pCima) * 0.5f), new Vector3(0.60f, 0.06f, lR + 0.08f), matMaderaOsc, true);
		}

		void ConectarAzoteas(Mundo.EdificioRegistro edA, Mundo.EdificioRegistro edB, bool esRutaPrincipal)
		{
			if (edA == null || edB == null || edA.Id == edB.Id) return;
			long key = ClavePar(edA.Id, edB.Id);
			if (!paresConectados.Add(key)) return;

			BuscarPuntosBordeMasCercanos(edA, edB, out Vector2 bordeA, out Vector2 bordeB, out float gap);
			// Altura EXACTA del filo superior del muro/parapeto (o alero) — ¡jamás atraviesa el concreto!
			float filoA = Mundo.ObtenerAlturaFiloBordeTecho(edA, bordeA);
			float filoB = Mundo.ObtenerAlturaFiloBordeTecho(edB, bordeB);

			// Apoyar ligeramente sobre el filo (0.24m hacia adentro del borde superior del parapeto)
			Vector2 inA = edA.CentroXZ - bordeA;
			Vector2 apoyoA = bordeA + (inA.Length() > 0.25f ? inA.Normalized() * 0.24f : Vector2.Zero);
			Vector2 inB = edB.CentroXZ - bordeB;
			Vector2 apoyoB = bordeB + (inB.Length() > 0.25f ? inB.Normalized() * 0.24f : Vector2.Zero);

			Vector3 pA = new Vector3(apoyoA.X, filoA + 0.035f, apoyoA.Y);
			Vector3 pB = new Vector3(apoyoB.X, filoB + 0.035f, apoyoB.Y);
			Vector3 delta = pB - pA;
			float lenHoriz = new Vector2(delta.X, delta.Z).Length();
			float absDY = Mathf.Abs(delta.Y);
			if (lenHoriz < 1.0f) return;

			float len3D = delta.Length();
			float pendiente = absDY / lenHoriz;

			// Sorteo aleatorio por partida:
			//   < 0.22 = Tabla/plancha podrida o floja (cruje 0.24s y se parte bajo tus pies!)
			//   0.22..0.31 = Ya quebrada a medias colgando desde el filo
			double rollFallo = rngPuentes.NextDouble();
			bool esTrampaColapsable = rollFallo < 0.22;
			bool esYaQuebrado = !esTrampaColapsable && rollFallo < 0.31 && len3D >= 5.0f;

			// Caso 1 y 2: Tabla delgada de madera o plancha metálica de obra SIN PASAMANOS sobre el filo superior
			if (gap <= 25.0f && absDY <= 6.2f && pendiente <= 0.60f)
			{
				AgregarSubidaAlFilo(edA, bordeA, filoA);
				AgregarSubidaAlFilo(edB, bordeB, filoB);

				Vector3 dir = delta / len3D;
				Vector3 right = dir.Cross(Vector3.Up);
				right = right.LengthSquared() > 0.001f ? right.Normalized() : Vector3.Right;
				Vector3 up = right.Cross(dir).Normalized();
				Basis bas = new Basis(right, up, -dir);
				Vector3 mid = (pA + pB) * 0.5f;

				bool esTablaMadera = gap <= 12.5f && absDY <= 3.8f;
				float ancho = esTablaMadera ? 0.62f : 0.74f;
				float grosor = esTablaMadera ? 0.06f : 0.07f;

				if (esYaQuebrado)
				{
					// Tabla/plancha ya quebrada colgando desde el filo de ambos techos
					float stubLen = Mathf.Clamp(len3D * 0.28f, 1.1f, 3.4f);
					Material matRoto = esTablaMadera ? matMaderaPodrida : matAceroOxidado;
					Basis basA = bas * Basis.FromEuler(new Vector3(Mathf.DegToRad(-24.0f), 0.0f, Mathf.DegToRad(5.0f)));
					Vector3 posA = pA + dir * (stubLen * 0.48f) - Vector3.Up * (stubLen * 0.16f);
					AddBoxEn(sb, new Transform3D(basA, posA), new Vector3(ancho, grosor, stubLen), matRoto, true);

					Basis basB = bas * Basis.FromEuler(new Vector3(Mathf.DegToRad(26.0f), 0.0f, Mathf.DegToRad(-6.0f)));
					Vector3 posB = pB - dir * (stubLen * 0.48f) - Vector3.Up * (stubLen * 0.18f);
					AddBoxEn(sb, new Transform3D(basB, posB), new Vector3(ancho, grosor, stubLen), matRoto, true);
					return;
				}

				if (esTrampaColapsable)
				{
					var trapBody = new StaticBody3D
					{
						Name = $"PuenteTrampa_{_puentesTrampa.Count}",
						CollisionLayer = 1,
						CollisionMask = 1,
						Transform = new Transform3D(bas, mid)
					};
					_raizEscenaFranco.AddChild(trapBody);

					var colTrap = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(ancho + 0.06f, grosor + 0.04f, len3D + 0.20f) } };
					trapBody.AddChild(colTrap);

					if (esTablaMadera)
					{
						AddBoxEn(trapBody, new Transform3D(Basis.Identity, new Vector3(-0.16f, 0.0f, 0.0f)), new Vector3(0.28f, grosor, len3D + 0.16f), matMaderaPodrida, false);
						AddBoxEn(trapBody, new Transform3D(Basis.Identity, new Vector3(0.16f, 0.0f, 0.0f)), new Vector3(0.28f, grosor, len3D + 0.16f), matMadera, false);
						AddBoxEn(trapBody, new Transform3D(Basis.Identity, new Vector3(0.0f, grosor * 0.55f, 0.0f)), new Vector3(ancho, 0.015f, 0.06f), matMaderaOsc, false);
					}
					else
					{
						// Plancha delgada de andamio sin pasamanos (solo perfiles metálicos por debajo)
						AddBoxEn(trapBody, Transform3D.Identity, new Vector3(ancho, grosor, len3D + 0.18f), matMaderaPodrida, false);
						AddBoxEn(trapBody, new Transform3D(Basis.Identity, new Vector3(-ancho * 0.42f, -0.065f, 0.0f)), new Vector3(0.06f, 0.08f, len3D + 0.12f), matAceroOxidado, false);
						AddBoxEn(trapBody, new Transform3D(Basis.Identity, new Vector3(ancho * 0.42f, -0.065f, 0.0f)), new Vector3(0.06f, 0.08f, len3D + 0.12f), matAceroOxidado, false);
					}

					_puentesTrampa.Add(new PuenteTrampaFranco
					{
						Cuerpo = trapBody,
						Colision = colTrap,
						P1 = pA,
						P2 = pB,
						Mid = mid,
						BaseOrig = bas,
						Len3D = len3D,
						Ancho = ancho,
						EsMadera = esTablaMadera,
						EsPlataforma = false,
						Estado = 0,
						Timer = 0.0f,
						MatPedazo = esTablaMadera ? matMaderaPodrida : matAceroOxidado
					});
					return;
				}

				if (esTablaMadera)
				{
					// Dos tablones delgados (0.62m total) apoyados sobre el filo superior, sin pasamanos
					sb.AddChild(new CollisionShape3D
					{
						Shape = new BoxShape3D { Size = new Vector3(ancho + 0.06f, grosor + 0.04f, len3D + 0.20f) },
						Transform = new Transform3D(bas, mid)
					});
					AddBoxEn(sb, new Transform3D(bas, mid - right * 0.16f), new Vector3(0.28f, grosor, len3D + 0.16f), matMadera, false);
					AddBoxEn(sb, new Transform3D(bas, mid + right * 0.16f), new Vector3(0.28f, grosor, len3D + 0.16f), matMadera, false);

					int listones = Mathf.Clamp(Mathf.RoundToInt(len3D / 2.1f), 2, 6);
					for (int k = 0; k < listones; k++)
					{
						float t = (k + 0.5f) / listones;
						Vector3 posL = pA.Lerp(pB, t) - up * 0.05f;
						AddBoxEn(sb, new Transform3D(bas, posL), new Vector3(ancho + 0.02f, 0.045f, 0.14f), matMaderaOsc, false);
					}
				}
				else
				{
					// Plancha de andamio delgada (0.74m) con dos largueros de acero SOLO por debajo — cero pasamanos!
					AddBoxEn(sb, new Transform3D(bas, mid), new Vector3(ancho, grosor, len3D + 0.20f), matMadera, true);
					AddBoxEn(sb, new Transform3D(bas, mid - right * (ancho * 0.42f) - up * 0.065f), new Vector3(0.06f, 0.08f, len3D + 0.14f), matAcero, false);
					AddBoxEn(sb, new Transform3D(bas, mid + right * (ancho * 0.42f) - up * 0.065f), new Vector3(0.06f, 0.08f, len3D + 0.14f), matAcero, false);
					int travs = Mathf.Clamp(Mathf.RoundToInt(len3D / 2.6f), 2, 9);
					for (int k = 0; k < travs; k++)
					{
						float t = (k + 0.5f) / travs;
						AddBoxEn(sb, new Transform3D(bas, pA.Lerp(pB, t) - up * 0.075f), new Vector3(ancho + 0.04f, 0.05f, 0.10f), matAcero, false);
					}
				}
			}
			else if (esRutaPrincipal)
			{
				// Caso 3: Avenida ancha → Tablón estrecho de impulso apoyado sobre el filo superior (sin pasamanos!)
				AgregarSubidaAlFilo(edA, bordeA, filoA);
				Vector2 dirXZ = (bordeB - bordeA);
				dirXZ = dirXZ.LengthSquared() > 0.01f ? dirXZ.Normalized() : Vector2.Up;
				Vector3 dir3 = new Vector3(dirXZ.X, 0.0f, dirXZ.Y);
				Vector3 r3 = dir3.Cross(Vector3.Up).Normalized();
				Basis bPlat = new Basis(r3, Vector3.Up, -dir3);
				Vector3 posPlat = new Vector3(bordeA.X, filoA + 0.035f, bordeA.Y) + dir3 * 0.65f;

				if (esTrampaColapsable)
				{
					var trapPlat = new StaticBody3D
					{
						Name = $"PlataformaTrampa_{_puentesTrampa.Count}",
						CollisionLayer = 1,
						CollisionMask = 1,
						Transform = new Transform3D(bPlat, posPlat)
					};
					_raizEscenaFranco.AddChild(trapPlat);
					var colPlat = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.72f, 0.08f, 2.20f) } };
					trapPlat.AddChild(colPlat);
					AddBoxEn(trapPlat, Transform3D.Identity, new Vector3(0.68f, 0.06f, 2.20f), matMaderaPodrida, false);

					_puentesTrampa.Add(new PuenteTrampaFranco
					{
						Cuerpo = trapPlat,
						Colision = colPlat,
						P1 = posPlat - dir3 * 1.10f,
						P2 = posPlat + dir3 * 1.10f,
						Mid = posPlat,
						BaseOrig = bPlat,
						Len3D = 2.20f,
						Ancho = 0.72f,
						EsMadera = true,
						EsPlataforma = true,
						Estado = 0,
						Timer = 0.0f,
						MatPedazo = matMaderaPodrida
					});
				}
				else
				{
					AddBoxEn(sb, new Transform3D(bPlat, posPlat), new Vector3(0.68f, 0.06f, 2.20f), matMadera, true);
				}
			}
		}

		// 1. Conectar todos los saltos consecutivos de la ruta principal de azoteas
		for (int i = 0; i < _rutaEdificios.Count - 1; i++)
		{
			ConectarAzoteas(_rutaEdificios[i], _rutaEdificios[i + 1], esRutaPrincipal: true);
		}

		// 2. Red extra de tablas hacia techos vecinos alrededor del inicio y puntos clave de la ruta
		int maxExtras = _esMovil ? 18 : 30;
		int extrasCreados = 0;
		for (int ri = 0; ri < _rutaEdificios.Count && extrasCreados < maxExtras; ri++)
		{
			if (ri > 2 && ri % 2 != 0 && ri != _rutaEdificios.Count - 1) continue;
			var edRef = _rutaEdificios[ri];
			Vector3 posRef = new Vector3(edRef.CentroXZ.X, edRef.TopY, edRef.CentroXZ.Y);
			int porTecho = ri == 0 ? 3 : 2;
			int hechosAqui = 0;
			foreach (var vec in _mundo.ObtenerEdificiosCercanosEnChunks(posRef, 36.0f))
			{
				if (vec == null || vec.Destruido || vec.Id == edRef.Id || vec.Area < 24.0f || vec.Alto < 3.0f) continue;
				if (Mathf.Abs(vec.TopY - edRef.TopY) > 4.5f) continue;
				BuscarPuntosBordeMasCercanos(edRef, vec, out _, out _, out float gVec);
				if (gVec > 18.0f) continue;
				int antes = paresConectados.Count;
				ConectarAzoteas(edRef, vec, esRutaPrincipal: false);
				if (paresConectados.Count > antes)
				{
					extrasCreados++;
					hechosAqui++;
					if (hechosAqui >= porTecho || extrasCreados >= maxExtras) break;
				}
			}
		}
	}

	private void ConstruirBalizasTravesia()
	{
		_raizBalizas = new Node3D { Name = "BalizasTravesiaFranco" };
		_raizEscenaFranco.AddChild(_raizBalizas);
		_flechaMeta3D = null;

		for (int i = 1; i < _rutaEdificios.Count; i++)
		{
			var ed = _rutaEdificios[i];
			bool esMeta = i == _rutaEdificios.Count - 1;
			Color col = esMeta ? new Color(0.20f, 1.0f, 0.50f, 0.72f) : new Color(1.0f, 0.56f, 0.14f, 0.52f);
			var nodoB = new Node3D { Name = $"Baliza_{i}", Position = new Vector3(ed.CentroXZ.X, ed.TopY, ed.CentroXZ.Y), Visible = (i == 1 || esMeta) };
			nodoB.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = esMeta ? 0.75f : 0.30f, BottomRadius = esMeta ? 1.55f : 0.62f, Height = esMeta ? 64.0f : 22.0f, RadialSegments = 8 },
				Position = new Vector3(0, esMeta ? 32.0f : 11.0f, 0),
				MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = col, Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});

			if (esMeta)
			{
				// Flecha 3D gigante verde flotando y rotando sobre la azotea META (visible a gran distancia!)
				var matMeta = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.24f, 1.0f, 0.54f) };
				_flechaMetaBaseY = 9.5f;
				_flechaMeta3D = new Node3D { Name = "FlechaMeta3D", Position = new Vector3(0.0f, _flechaMetaBaseY, 0.0f) };
				_flechaMeta3D.AddChild(new MeshInstance3D
				{
					Mesh = new CylinderMesh { TopRadius = 2.4f, BottomRadius = 0.05f, Height = 4.6f, RadialSegments = 4 },
					Position = new Vector3(0.0f, 0.0f, 0.0f),
					MaterialOverride = matMeta,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				_flechaMeta3D.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(1.1f, 3.4f, 1.1f) },
					Position = new Vector3(0.0f, 3.6f, 0.0f),
					MaterialOverride = matMeta,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				_flechaMeta3D.AddChild(new MeshInstance3D
				{
					Mesh = new TorusMesh { InnerRadius = 2.8f, OuterRadius = 3.25f, Rings = 16, RingSegments = 6 },
					Position = new Vector3(0.0f, -8.2f, 0.0f),
					MaterialOverride = matMeta,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				nodoB.AddChild(_flechaMeta3D);
			}
			else if (i + 1 < _rutaEdificios.Count)
			{
				// Flecha 3D horizontal apuntando hacia el siguiente techo de la ruta
				Vector2 dSig = _rutaEdificios[i + 1].CentroXZ - ed.CentroXZ;
				float yawSig = dSig.LengthSquared() > 0.1f ? Mathf.Atan2(-dSig.X, -dSig.Y) : 0.0f;
				var matSig = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.72f, 0.18f) };
				var pivFlecha = new Node3D { Position = new Vector3(0.0f, 4.6f, 0.0f), Rotation = new Vector3(0.0f, yawSig, 0.0f) };
				pivFlecha.AddChild(new MeshInstance3D
				{
					Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 1.15f, Height = 2.4f, RadialSegments = 4 },
					RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
					Position = new Vector3(0.0f, 0.0f, -1.2f),
					MaterialOverride = matSig,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				pivFlecha.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(0.55f, 0.45f, 2.0f) },
					Position = new Vector3(0.0f, 0.0f, 0.8f),
					MaterialOverride = matSig,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				nodoB.AddChild(pivFlecha);
			}

			_raizBalizas.AddChild(nodoB);
		}
	}

	private void SpawnearSnipersProcedurales(int cantidad, Random rng)
	{
		if (_mundo == null || _mundo.Combate == null) return;
		var todos = new List<Mundo.EdificioRegistro>();
		Vector2 refIni = _rutaEdificios.Count > 0 ? _rutaEdificios[0].CentroXZ : new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z);
		float yIni = _rutaEdificios.Count > 0 ? _rutaEdificios[0].TopY : _jugador.GlobalPosition.Y;
		int idIni = _rutaEdificios.Count > 0 ? _rutaEdificios[0].Id : -1;

		foreach (var ed in _mundo.ObtenerTodosLosEdificios())
		{
			if (ed == null || ed.Destruido || ed.Id == idIni || ed.Area < 24.0f || ed.Alto < 3.5f) continue;
			float d = ed.CentroXZ.DistanceTo(refIni);
			if (SubModoActual == SubModoFranco.UltimoEnPieSolo && (d < 26.0f || d > 195.0f)) continue;
			todos.Add(ed);
		}
		if (todos.Count == 0) return;

		// Garantizar al menos 3-4 snipers activos rodeando el sector inicial (36..140m) en techos dominantes
		// y el resto repartido en puntos altos a lo largo de la ruta!
		var usados = new HashSet<int>();
		int inicialesCercanos = Math.Min(cantidad, _esMovil ? 3 : 4);
		for (int i = 0; i < cantidad; i++)
		{
			Mundo.EdificioRegistro edSel = null;
			if (i < inicialesCercanos)
			{
				float angSec = (Mathf.Tau / Math.Max(1, inicialesCercanos)) * i + (float)rng.NextDouble() * 0.6f;
				float radSec = 52.0f + (float)rng.NextDouble() * 72.0f;
				Vector2 piv = refIni + new Vector2(Mathf.Cos(angSec), Mathf.Sin(angSec)) * radSec;
				float bestScore = float.MaxValue;
				foreach (var cand in todos)
				{
					if (usados.Contains(cand.Id)) continue;
					float dIni = cand.CentroXZ.DistanceTo(refIni);
					if (dIni < 32.0f || dIni > 155.0f) continue;
					float score = cand.CentroXZ.DistanceTo(piv) - Mathf.Clamp(cand.TopY - yIni, -4.0f, 12.0f) * 3.8f;
					if (cand.RoofStyle == 0) score -= 14.0f;
					if (score < bestScore) { bestScore = score; edSel = cand; }
				}
			}
			else if (SubModoActual == SubModoFranco.TravesiaPuntaAPunta && _rutaEdificios.Count > 2)
			{
				int idxResto = i - inicialesCercanos;
				int totalResto = Math.Max(1, cantidad - inicialesCercanos);
				int rIdx = Math.Clamp(1 + (int)((idxResto / (float)totalResto) * (_rutaEdificios.Count - 1)), 1, _rutaEdificios.Count - 1);
				Vector2 piv = _rutaEdificios[rIdx].CentroXZ + new Vector2(rng.Next(-58, 58), rng.Next(-58, 58));
				float yRef = _rutaEdificios[rIdx].TopY;
				float bestScore = float.MaxValue;
				foreach (var cand in todos)
				{
					if (usados.Contains(cand.Id)) continue;
					float score = cand.CentroXZ.DistanceTo(piv) - Mathf.Clamp(cand.TopY - yRef, -4.0f, 12.0f) * 3.2f;
					if (cand.RoofStyle == 0) score -= 10.0f;
					if (score < bestScore) { bestScore = score; edSel = cand; }
				}
			}
			if (edSel == null)
			{
				for (int tr = 0; tr < 16; tr++)
				{
					var cand = todos[rng.Next(todos.Count)];
					if (!usados.Contains(cand.Id)) { edSel = cand; break; }
				}
			}
			if (edSel == null) continue;
			usados.Add(edSel.Id);

			float roll = (float)rng.NextDouble();
			var rol = roll < 0.50f ? EnemigoIA.RolSniperFranco.Estatico
				: (roll < 0.84f ? EnemigoIA.RolSniperFranco.Flanqueador : EnemigoIA.RolSniperFranco.Blindado);

			Vector3 posS = new Vector3(edSel.CentroXZ.X, edSel.TopY + 0.02f, edSel.CentroXZ.Y);
			float radAz = Mathf.Clamp(Mathf.Min(edSel.MaxX - edSel.MinX, edSel.MaxZ - edSel.MinZ) * 0.42f, 1.5f, 18.0f);
			// Rango estrictamente dentro de la distancia visual real de edificios (jamás dispara un sniper invisible en el cielo!)
			float rangoSniperVisible = _esMovil ? 94.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 132.0f : 188.0f);
			var sniper = new EnemigoIA();
			AddChild(sniper);
			sniper.InicializarSniperAzotea(posS, edSel.Id, radAz, 1, _jugador, _mundo.Combate, _mundo.Gestor, bando: 0);
			sniper.ConfigurarSniperFranco(this, rol, rangoMax: rangoSniperVisible);
			_snipersActivos.Add(sniper);
		}
		_totalSnipersInicial = _snipersActivos.Count;
	}

	// =========================================================================
	// HOOKS PÚBLICOS DESDE EnemigoIA Y Jugador
	// =========================================================================
	public bool SolicitarPermisoLaser(EnemigoIA sniper)
	{
		if (sniper == null) return false;
		ulong id = sniper.GetInstanceId();
		if (_lasersActivos.Contains(id)) return true;
		int maxLasers = _esMovil ? 3 : 4;
		if (_lasersActivos.Count >= maxLasers) return false;
		_lasersActivos.Add(id);
		return true;
	}

	public void LiberarPermisoLaser(EnemigoIA sniper)
	{
		if (sniper == null) return;
		_lasersActivos.Remove(sniper.GetInstanceId());
	}

	/// <summary>
	/// Flanqueo corto y local: cuando un Flanqueador que YA está en combate contigo recibe daño o fallas un tiro,
	/// puede saltar SOLO a una azotea pegada de su propia manzana (&lt;= 25m) para obligarte a re-ubicarlo
	/// (JAMÁS acerca snipers lejanos desde otra zona del mapa!).
	/// </summary>
	public bool IntentarFlanquearAzoteaContigua(EnemigoIA sniper)
	{
		if (Estado != EstadoPartida.Jugando || _mundo == null || _jugador == null || !IsInstanceValid(_jugador) || sniper == null || sniper.Muerto)
			return false;

		Vector3 posS = sniper.GlobalPosition;
		Vector2 sXZ = new Vector2(posS.X, posS.Z);
		Vector2 jugXZ = new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z);

		var ocupados = new HashSet<int> { sniper.EdificioAzoteaId };
		for (int i = 0; i < _snipersActivos.Count; i++)
		{
			var o = _snipersActivos[i];
			if (o != null && IsInstanceValid(o) && !o.Muerto) ocupados.Add(o.EdificioAzoteaId);
		}

		Mundo.EdificioRegistro mejorEd = null;
		float mejorScore = float.MaxValue;
		foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(posS, 28.0f))
		{
			if (ed == null || ed.Destruido || ed.Area < 24.0f || ed.Alto < 3.5f || ocupados.Contains(ed.Id)) continue;
			// Nunca moverse al edificio donde está el jugador
			if (jugXZ.X >= ed.MinX - 3.0f && jugXZ.X <= ed.MaxX + 3.0f && jugXZ.Y >= ed.MinZ - 3.0f && jugXZ.Y <= ed.MaxZ + 3.0f) continue;

			float dSniper = ed.CentroXZ.DistanceTo(sXZ);
			if (dSniper < 8.0f || dSniper > 25.0f) continue; // Estrictamente misma manzana (<= 25m de su propio techo!)
			if (Mathf.Abs(ed.TopY - posS.Y) > 7.0f) continue;

			float dJug = ed.CentroXZ.DistanceTo(jugXZ);
			if (dJug < 20.0f) continue;

			// Preferir techo cercano de altura igual o mayor para ángulo lateral real
			float score = dSniper - Mathf.Clamp(ed.TopY - posS.Y, -4.0f, 8.0f) * 2.5f - (ed.RoofStyle == 0 ? 5.0f : 0.0f);
			if (score < mejorScore)
			{
				mejorScore = score;
				mejorEd = ed;
			}
		}

		if (mejorEd == null) return false;

		Vector3 nuevaPos = new Vector3(mejorEd.CentroXZ.X, mejorEd.TopY + 0.02f, mejorEd.CentroXZ.Y);
		float radAz = Mathf.Clamp(Mathf.Min(mejorEd.MaxX - mejorEd.MinX, mejorEd.MaxZ - mejorEd.MinZ) * 0.42f, 1.5f, 18.0f);
		_mundo.Gestor?.CrearPuffVfx(posS + Vector3.Up * 1.0f, Vector3.Up * 0.8f, 0.25f, 1.15f, 0.70f, new Color(0.75f, 0.78f, 0.82f, 0.55f), false);
		sniper.ReubicarEnAzoteaFranco(nuevaPos, mejorEd.Id, radAz, mantenerAlertaFallo: true);
		_mundo.Gestor?.CrearPuffVfx(nuevaPos + Vector3.Up * 1.0f, Vector3.Up * 0.6f, 0.22f, 0.95f, 0.55f, new Color(0.75f, 0.78f, 0.82f, 0.50f), false);
		_mundo.Combate?.MostrarAlerta("👁 ¡FLANQUEADOR SALTÓ A UNA AZOTEA CONTIGUA!", 2.1f);
		return true;
	}

	public void NotificarDisparoJugador(Vector3 origen, Vector3 dir)
	{
		if (Estado != EstadoPartida.Jugando) return;
		_disparosJugador++;
		Vector3 dN = dir.Normalized();
		for (int i = 0; i < _snipersActivos.Count; i++)
		{
			var s = _snipersActivos[i];
			if (s == null || !IsInstanceValid(s) || s.Muerto) continue;
			Vector3 toS = (s.GlobalPosition + Vector3.Up * 1.2f) - origen;
			float dist = toS.Length();
			if (dist > 225.0f || dist < 1.0f) continue;
			float dot = (toS / dist).Dot(dN);
			if (dot >= 0.965f)
			{
				// El jugador disparó hacia este sniper (si no murió en este tick, cuenta como fallo → próximo tiro del NPC letal!)
				Callable.From(() =>
				{
					if (s != null && IsInstanceValid(s) && !s.Muerto) s.NotificarFalloJugadorFranco();
				}).CallDeferred();
			}
		}
	}

	public void NotificarBajaNpc(EnemigoIA sniper, bool headshot, bool porExplosion, bool porJugador)
	{
		if (Estado != EstadoPartida.Jugando) return;
		_bajasJugador++;
		if (headshot) _headshotsJugador++;
		if (_esArcade)
		{
			_tiempoRestante += 10.0f;
			_mundo?.Combate?.MostrarAlerta("🎯 +10s POR BAJA!", 1.4f);
		}
		if (SubModoActual != SubModoFranco.DeathmatchOnline && _totalSnipersInicial > 0)
		{
			int vivos = ContarSnipersVivos();
			if (vivos <= 0)
			{
				string msgWin = SubModoActual == SubModoFranco.TravesiaPuntaAPunta
					? (_metaAlcanzada
						? "¡TRAVESÍA Y CAZA COMPLETADAS! Meta alcanzada y todos los francotiradores eliminados."
						: "¡VICTORIA ANTICIPADA! Eliminaste a todos los francotiradores antes de llegar a la meta.")
					: "¡ÚLTIMO EN PIE! Todos los francotiradores eliminados.";
				if (EsOnline()) RedMultijugador.Instancia?.NotificarFrancoVictoria(MiPeerId(), "ELIMINÓ A TODOS LOS FRANCOTIRADORES");
				FinalizarPartida(true, msgWin);
			}
		}
	}

	public void NotificarMuerteJugador(string causa)
	{
		if (Estado == EstadoPartida.CinematicaC4 || Estado == EstadoPartida.Resultados) return;
		if (EsOnline())
		{
			RedMultijugador.Instancia?.NotificarFrancoBaja(MiPeerId(), 0, causa);
		}
		FinalizarPartida(false, string.IsNullOrEmpty(causa) ? "ELIMINADO POR FRANCOTIRADOR" : causa.ToUpperInvariant());
	}

	private int ContarSnipersVivos()
	{
		int v = 0;
		for (int i = _snipersActivos.Count - 1; i >= 0; i--)
		{
			var s = _snipersActivos[i];
			if (s == null || !IsInstanceValid(s) || s.Muerto) { _snipersActivos.RemoveAt(i); continue; }
			v++;
		}
		return v;
	}

	private void FinalizarPartida(bool victoria, string motivo)
	{
		Engine.TimeScale = 1.0;
		Estado = EstadoPartida.Resultados;
		_fueVictoria = victoria;
		_causaFinTexto = motivo;
		if (_c4PipViewport != null) _c4PipViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		if (_c4PipPanel != null) _c4PipPanel.Visible = false;
		int premioFranco = victoria ? (950 + _bajasJugador * 180 + _headshotsJugador * 90) : (120 + _bajasJugador * 80);
		Sector5SaveManager.GanarDolares(premioFranco, guardar: true);
		if (_lblResTitulo != null)
		{
			_lblResTitulo.Text = victoria ? $"🏆 ¡MISIÓN COMPLETADA! (+${premioFranco:N0})" : $"☠ OPERACIÓN FALLIDA (+${premioFranco:N0})";
			_lblResTitulo.AddThemeColorOverride("font_color", victoria ? new Color(0.28f, 1.0f, 0.54f) : new Color(1.0f, 0.28f, 0.22f));
		}
		if (_lblResDetalle != null)
		{
			int mins = (int)(_tiempoTranscurrido / 60.0f);
			int segs = (int)(_tiempoTranscurrido % 60.0f);
			_lblResDetalle.Text =
				$"{motivo}\n\n" +
				$"RECOMPENSA: +${premioFranco:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})\n" +
				$"BAJAS: {_bajasJugador}  ·  HEADSHOTS: {_headshotsJugador}  ·  TIEMPO: {mins:D2}:{segs:D2}\n" +
				$"CLIMA: {ObtenerNombreClima(ClimaPresetActual)}";
		}
		if (_panelResultados != null) _panelResultados.Visible = true;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	// =========================================================================
	// LOOP PRINCIPAL (_Process)
	// =========================================================================
	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_animTiempo += dt;

		if (Estado == EstadoPartida.CinematicaC4)
		{
			ActualizarCinematicaC4();
			return;
		}
		if (Estado != EstadoPartida.Jugando || _jugador == null || !IsInstanceValid(_jugador)) return;

		_tiempoTranscurrido += dt;

		// 1. Temporizador + pitido acelerado en los últimos 8s + Cinemática C4 oculto al llegar a 00:00
		if (_usaTemporizador)
		{
			_tiempoRestante -= dt;
			if (_tiempoRestante <= 8.0f && _tiempoRestante > 0.0f)
			{
				int seg = Mathf.CeilToInt(_tiempoRestante);
				if (seg != _ultimoSegundoBeep)
				{
					_ultimoSegundoBeep = seg;
					_mundo?.Gestor?.Audio?.ReproducirC4Beep();
				}
			}
			if (_tiempoRestante <= 0.0f)
			{
				_tiempoRestante = 0.0f;
				IniciarCinematicaMuerteC4();
				return;
			}
		}

		// Animar flecha 3D gigante de la META
		if (_flechaMeta3D != null && IsInstanceValid(_flechaMeta3D))
		{
			_flechaMeta3D.RotateY(dt * 1.85f);
			_flechaMeta3D.Position = new Vector3(0.0f, _flechaMetaBaseY + Mathf.Sin(_animTiempo * 3.2f) * 1.15f, 0.0f);
		}

		// 2. Progreso de checkpoints en Travesía de Punta a Punta
		if (SubModoActual == SubModoFranco.TravesiaPuntaAPunta && _rutaEdificios.Count > 1 && !_metaAlcanzada)
		{
			var nextEd = _rutaEdificios[Math.Min(_indiceCheckpoint + 1, _rutaEdificios.Count - 1)];
			var metaEd = _rutaEdificios[_rutaEdificios.Count - 1];
			Vector2 pj2 = new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z);

			bool tocoMetaDirecto = pj2.DistanceTo(metaEd.CentroXZ) < 18.0f && _jugador.GlobalPosition.Y >= metaEd.TopY - 2.2f;
			bool tocoNext = pj2.DistanceTo(nextEd.CentroXZ) < 16.0f && _jugador.GlobalPosition.Y >= nextEd.TopY - 2.0f;

			if (tocoMetaDirecto || tocoNext)
			{
				if (tocoMetaDirecto) _indiceCheckpoint = _rutaEdificios.Count - 1;
				else _indiceCheckpoint++;

				if (_esArcade) _tiempoRestante += 20.0f;
				if (_indiceCheckpoint >= _rutaEdificios.Count - 1)
				{
					_metaAlcanzada = true;
					int vivos = ContarSnipersVivos();
					if (vivos <= 0)
					{
						if (EsOnline()) RedMultijugador.Instancia?.NotificarFrancoVictoria(MiPeerId(), "COMPLETÓ LA TRAVESÍA");
						FinalizarPartida(true, "¡TRAVESÍA COMPLETADA! Llegaste a la meta sin francotiradores pendientes.");
						return;
					}
					// Regla estricta: si llegas a la meta sin haber eliminado a los NPCs escogidos, NO ganas aún
					// (los restantes siguen en sus posiciones reales por la ciudad y debes buscarlos para ganar!)
					_mundo?.Combate?.MostrarAlerta($"⚠ ¡META ALCANZADA! FALTAN {vivos} FRANCOTIRADORES — BÚSCALOS Y ELIMÍNALOS PARA GANAR", 4.5f);
				}
				else
				{
					// Actualizar balizas visibles
					if (_raizBalizas != null)
					{
						for (int i = 0; i < _raizBalizas.GetChildCount(); i++)
						{
							var ch = _raizBalizas.GetChild<Node3D>(i);
							ch.Visible = (i + 1 == _indiceCheckpoint + 1) || (i + 1 == _rutaEdificios.Count - 1);
						}
					}
					_mundo?.Combate?.MostrarAlerta($"✓ CHECKPOINT {_indiceCheckpoint}/{_rutaEdificios.Count - 1}!", 1.8f);
				}
			}
		}

		// 2b. Verificación continua de victoria por eliminación total (en Último en Pie Y en Travesía!)
		if (SubModoActual != SubModoFranco.DeathmatchOnline && _totalSnipersInicial > 0 && ContarSnipersVivos() <= 0)
		{
			string msgWin = SubModoActual == SubModoFranco.TravesiaPuntaAPunta
				? (_metaAlcanzada
					? "¡TRAVESÍA Y CAZA COMPLETADAS! Meta alcanzada y todos los francotiradores eliminados."
					: "¡VICTORIA ANTICIPADA! Eliminaste a todos los francotiradores antes de llegar a la meta.")
				: "¡ÚLTIMO EN PIE! Todos los francotiradores eliminados.";
			if (EsOnline()) RedMultijugador.Instancia?.NotificarFrancoVictoria(MiPeerId(), "ELIMINÓ A TODOS LOS FRANCOTIRADORES");
			FinalizarPartida(true, msgWin);
			return;
		}

		// 2c. Tablas y andamios defectuosos al azar (crujido breve y colapso físico al pisarlos!)
		ActualizarPuentesTrampa(dt);

		// 3. Regla "EL SUELO ES MUERTE" (permitido entrar a casas; pisar calle abierta = ejecución simultánea)
		ActualizarReglaSueloMortal(dt);

		// 4. Anti-campeo en interiores (> 25s quieto)
		ActualizarAntiCampeoInterior(dt);

		// 5. Sensor de proximidad C4 + Micro-Cámara PiP CCTV (PC)
		ActualizarSensorC4(dt);

		// 6. Anclajes visuales cyan del Gancho cuando equipa GrappleGun
		_timerAnclaRefresh += dt;
		if (_timerAnclaRefresh >= 0.16f)
		{
			_timerAnclaRefresh = 0.0f;
			ActualizarAnclasGancho();
		}

		_hudDraw?.QueueRedraw();
	}

	private void ActualizarPuentesTrampa(float dt)
	{
		// Limpiar escombros físicos de tablas/andamios caídos tras 4.5s
		for (int i = _escombrosTrampa.Count - 1; i >= 0; i--)
		{
			var (cuerpo, vida) = _escombrosTrampa[i];
			vida -= dt;
			if (vida <= 0.0f || cuerpo == null || !IsInstanceValid(cuerpo))
			{
				if (cuerpo != null && IsInstanceValid(cuerpo)) cuerpo.QueueFree();
				_escombrosTrampa.RemoveAt(i);
			}
			else
			{
				_escombrosTrampa[i] = (cuerpo, vida);
			}
		}

		if (_puentesTrampa.Count == 0 || _jugador == null || !IsInstanceValid(_jugador) || _jugador.EstaMuerto) return;
		Vector3 posJ = _jugador.GlobalPosition;

		for (int i = 0; i < _puentesTrampa.Count; i++)
		{
			var tr = _puentesTrampa[i];
			if (tr.Estado == 2 || tr.Cuerpo == null || !IsInstanceValid(tr.Cuerpo)) continue;

			if (tr.Estado == 0)
			{
				// Detectar cuando el jugador pisa sobre el tramo vulnerable de la tabla/andamio/plataforma
				Vector3 ab = tr.P2 - tr.P1;
				float lenSq = ab.LengthSquared();
				if (lenSq < 0.25f) continue;
				float t = Mathf.Clamp((posJ - tr.P1).Dot(ab) / lenSq, 0.0f, 1.0f);
				float tMin = tr.EsPlataforma ? 0.35f : 0.14f;
				float tMax = tr.EsPlataforma ? 1.00f : 0.86f;
				if (t < tMin || t > tMax) continue;

				Vector3 cercano = tr.P1 + ab * t;
				float distXZ = new Vector2(posJ.X - cercano.X, posJ.Z - cercano.Z).Length();
				float dY = posJ.Y - cercano.Y;
				if (distXZ <= tr.Ancho * 0.65f + 0.35f && dY >= -0.35f && dY <= 0.85f && _jugador.IsOnFloor())
				{
					tr.Estado = 1;
					tr.Timer = 0.24f;
					_mundo?.Gestor?.Audio?.ReproducirPuenteCruje(tr.EsMadera, cercano);
					_jugador.AplicarSacudida(0.24f);
					_mundo?.Gestor?.CrearPuffVfx(cercano, Vector3.Down * 0.8f, 0.20f, 0.85f, 0.55f, new Color(0.68f, 0.56f, 0.42f, 0.78f), false);
					string msgTr = tr.EsMadera
						? "⚠ ¡TABLA PODRIDA — SE ROMPE!"
						: (tr.EsPlataforma ? "⚠ ¡PLATAFORMA FLOJA — CEDE!" : "⚠ ¡ANDAMIO DESCOMPUESTO — SE DESPLOMA!");
					_mundo?.Combate?.MostrarAlerta(msgTr, 1.8f);
				}
			}
			else if (tr.Estado == 1)
			{
				tr.Timer -= dt;
				// Vibración y vencimiento progresivo antes de partirse
				float prog = Mathf.Clamp(1.0f - (tr.Timer / 0.24f), 0.0f, 1.0f);
				float vib = Mathf.Sin(_animTiempo * 70.0f) * 0.04f;
				float rollRad = Mathf.DegToRad(12.0f * prog) * ((i % 2 == 0) ? 1.0f : -1.0f);
				float pitchRad = tr.EsPlataforma ? Mathf.DegToRad(-18.0f * prog) : Mathf.DegToRad(5.0f * prog);
				tr.Cuerpo.Transform = new Transform3D(
					tr.BaseOrig * Basis.FromEuler(new Vector3(pitchRad, 0.0f, rollRad)),
					tr.Mid + new Vector3(vib, -0.16f * prog, vib));

				if (tr.Timer <= 0.0f)
				{
					tr.Estado = 2;
					tr.Cuerpo.CollisionLayer = 0;
					tr.Cuerpo.CollisionMask = 0;
					if (tr.Colision != null && IsInstanceValid(tr.Colision)) tr.Colision.Disabled = true;
					tr.Cuerpo.Visible = false;

					_mundo?.Gestor?.Audio?.ReproducirPuenteColapsa(tr.EsMadera, tr.Mid);
					_jugador.AplicarSacudida(0.32f);

					// Spawnear 3 fragmentos físicos reales cayendo al vacío con rotación y polvo
					int trozos = tr.EsPlataforma ? 2 : 3;
					float largoTrozo = Mathf.Clamp(tr.Len3D / trozos, 0.9f, 3.6f);
					for (int k = 0; k < trozos; k++)
					{
						float frac = (k + 0.5f) / trozos;
						Vector3 posT = tr.P1.Lerp(tr.P2, frac);
						var rb = new RigidBody3D
						{
							Name = $"EscombroPuente_{i}_{k}",
							CollisionLayer = 0,
							CollisionMask = 1,
							Mass = tr.EsMadera ? 14.0f : 32.0f,
							GravityScale = 1.15f,
							GlobalTransform = new Transform3D(tr.BaseOrig, posT)
						};
						Vector3 szT = new Vector3(tr.Ancho * 0.72f, 0.14f, largoTrozo * 0.86f);
						rb.AddChild(new MeshInstance3D
						{
							Mesh = new BoxMesh { Size = szT },
							MaterialOverride = tr.MatPedazo,
							CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
						});
						rb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = szT } });
						AddChild(rb);
						rb.LinearVelocity = new Vector3((float)GD.RandRange(-1.8, 1.8), (float)GD.RandRange(-3.2, -1.2), (float)GD.RandRange(-1.8, 1.8));
						rb.AngularVelocity = new Vector3((float)GD.RandRange(-4.5, 4.5), (float)GD.RandRange(-2.5, 2.5), (float)GD.RandRange(-5.0, 5.0));
						_escombrosTrampa.Add((rb, 4.5f));
						_mundo?.Gestor?.CrearPuffVfx(posT, Vector3.Up * 0.6f, 0.22f, 1.1f, 0.7f, new Color(0.70f, 0.60f, 0.46f, 0.72f), false);
					}
				}
			}
		}
	}

	private bool EstaDentroDeEdificio(Vector3 pos)
	{
		if (_mundo == null) return false;
		foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(pos, 18.0f))
		{
			if (ed.Destruido) continue;
			if (pos.Y >= ed.BaseY - 0.5f && pos.Y <= ed.TopY - 0.6f &&
				pos.X >= ed.MinX && pos.X <= ed.MaxX && pos.Z >= ed.MinZ && pos.Z <= ed.MaxZ)
			{
				return true;
			}
		}
		return false;
	}

	private void ActualizarReglaSueloMortal(float dt)
	{
		if (_mundo == null || _jugador.EstaMuerto || _jugador.GrappleActivo)
		{
			_timerSueloExpuesto = 0.0f;
			_timerBeepSuelo = 0.0f;
			_enAvisoSuelo = false;
			return;
		}
		Vector3 pos = _jugador.GlobalPosition;
		float sueloY = _mundo.ObtenerAlturaSuelo(pos.X, pos.Z);
		bool enCalleAbierta = pos.Y <= sueloY + 0.90f && _jugador.IsOnFloor() && !EstaDentroDeEdificio(pos);
		if (!enCalleAbierta)
		{
			_timerSueloExpuesto = 0.0f;
			_timerBeepSuelo = 0.0f;
			_enAvisoSuelo = false;
			return;
		}

		const float MargenEjecucionSuelo = 1.30f;
		_timerSueloExpuesto += dt;
		_timerBeepSuelo -= dt;
		if (!_enAvisoSuelo)
		{
			_enAvisoSuelo = true;
			_timerBeepSuelo = 0.0f;
			_mundo.Combate?.MostrarAlerta("⚠ ¡SUELO EXPUESTO! — ¡USA EL GANCHO YA! (1.3s)", 1.4f);
		}
		if (_timerBeepSuelo <= 0.0f)
		{
			_timerBeepSuelo = Mathf.Lerp(0.26f, 0.11f, Mathf.Clamp(_timerSueloExpuesto / MargenEjecucionSuelo, 0.0f, 1.0f));
			_mundo.Gestor?.Audio?.ReproducirC4Beep();
			_jugador.AplicarSacudida(0.08f);
		}
		// Converger láseres de todos los francotiradores con vista desde el segundo 0.0
		Vector3 blanco = pos + Vector3.Up * 1.15f;
		for (int i = 0; i < _snipersActivos.Count; i++)
		{
			var s = _snipersActivos[i];
			if (s == null || !IsInstanceValid(s) || s.Muerto) continue;
			if (s.GlobalPosition.DistanceTo(pos) <= 220.0f) s.ForzarEjecucionSuelo(blanco);
		}
		if (_timerSueloExpuesto >= MargenEjecucionSuelo)
		{
			NotificarMuerteJugador("EJECUTADO EN NIVEL DEL SUELO");
			_jugador.RecibirDano(999.0f, pos + Vector3.Up * 18.0f);
		}
	}

	private void ActualizarAntiCampeoInterior(float dt)
	{
		Vector3 pos = _jugador.GlobalPosition;
		if (!EstaDentroDeEdificio(pos))
		{
			_timerQuietoInterior = 0.0f;
			_ultimaPosCamp = pos;
			return;
		}
		if (pos.DistanceSquaredTo(_ultimaPosCamp) < 1.4f * 1.4f)
		{
			_timerQuietoInterior += dt;
			if (_timerQuietoInterior >= 25.0f)
			{
				_timerQuietoInterior = 18.0f;
				_mundo?.Combate?.MostrarAlerta("⚠ ¡POSICIÓN DELATADA! MUÉVETE DE LA CASA", 2.2f);
				_mundo?.Combate?.CrearTrazadora(pos + new Vector3(38.0f, 18.0f, 38.0f), pos + Vector3.Up * 1.2f, esEnemiga: true);
				_mundo?.Gestor?.Audio?.ReproducirDisparoEnemigo(0.75f);
			}
		}
		else
		{
			_timerQuietoInterior = 0.0f;
			_ultimaPosCamp = pos;
		}
	}

	private void ActualizarSensorC4(float dt)
	{
		if (_c4BeepCooldown > 0.0f) _c4BeepCooldown -= dt;
		if (_c4AlertaTimer > 0.0f) _c4AlertaTimer -= dt;
		if (_c4PipTimer > 0.0f)
		{
			_c4PipTimer -= dt;
			if (_c4PipTimer <= 0.0f)
			{
				if (_c4PipViewport != null) _c4PipViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
				if (_c4PipPanel != null) _c4PipPanel.Visible = false;
			}
		}

		if (_mundo?.Gestor == null) return;
		_mundo.Gestor.ObtenerC4Activos(_c4Buf);
		if (_c4Buf.Count == 0) return;

		for (int i = 0; i < _c4Buf.Count; i++)
		{
			var c4 = _c4Buf[i];
			Vector3 targetPos = Vector3.Zero;
			float bestDist = 7.6f;

			for (int s = 0; s < _snipersActivos.Count; s++)
			{
				var sn = _snipersActivos[s];
				if (sn == null || !IsInstanceValid(sn) || sn.Muerto) continue;
				float d = sn.GlobalPosition.DistanceTo(c4.Pos);
				if (d < bestDist) { bestDist = d; targetPos = sn.GlobalPosition + Vector3.Up * 1.15f; }
			}
			var remotos = RedMultijugador.Instancia?.ObtenerRemotos();
			if (remotos != null)
			{
				foreach (var rm in remotos.Values)
				{
					if (rm == null || !IsInstanceValid(rm) || rm.EstaMuerto) continue;
					float d = rm.GlobalPosition.DistanceTo(c4.Pos);
					if (d < bestDist) { bestDist = d; targetPos = rm.GlobalPosition + Vector3.Up * 1.15f; }
				}
			}

			if (bestDist < 7.5f)
			{
				_c4AlertaId = c4.Id;
				_c4AlertaDist = bestDist;
				_c4AlertaTimer = 1.6f;
				if (_c4BeepCooldown <= 0.0f)
				{
					_c4BeepCooldown = 0.65f;
					_mundo.Gestor.Audio?.ReproducirC4Beep();
				}
				if (!_esMovil && _c4PipViewport != null && _c4PipCam != null && _c4PipPanel != null)
				{
					Vector2 vpSz = _hudDraw != null ? _hudDraw.GetViewportRect().Size : new Vector2(1280, 720);
					bool compacto = vpSz.Y < 600.0f;
					Vector2 pipSz = compacto ? new Vector2(176, 112) : new Vector2(220, 140);
					if (_c4PipTexRect != null) _c4PipTexRect.CustomMinimumSize = pipSz;
					float escPip = Mathf.Clamp(vpSz.Y / 720.0f, 0.72f, 1.25f);
					float pipY = (SubModoActual == SubModoFranco.TravesiaPuntaAPunta ? 136.0f : 74.0f) * escPip;
					_c4PipPanel.Position = new Vector2(Mathf.Max(12.0f, vpSz.X - pipSz.X - 24.0f), Mathf.Round(pipY));

					Vector3 camPos = c4.Pos + c4.Normal * 0.38f + Vector3.Up * 0.25f;
					Vector3 upRef = Mathf.Abs((targetPos - camPos).Normalized().Dot(Vector3.Up)) > 0.96f ? Vector3.Right : Vector3.Up;
					_c4PipCam.LookAtFromPosition(camPos, targetPos, upRef);
					_c4PipViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
					_c4PipPanel.Visible = true;
					_c4PipLabel.Text = $"CAM C4 #{c4.Id} ● REC ({bestDist:F1}m)";
					_c4PipTimer = 3.5f;
				}
				break;
			}
		}
	}

	private void ActualizarAnclasGancho()
	{
		_anclasGancho.Clear();
		if (_mundo == null || _jugador.ArmaActualIndex != (int)Jugador.ArmaTipo.GrappleGun) return;
		var cam = GetViewport()?.GetCamera3D();
		if (cam == null) return;
		Vector3 cp = cam.GlobalPosition;
		Vector3 fwd = -cam.GlobalTransform.Basis.Z;
		foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(cp, 84.0f))
		{
			if (ed.Destruido || ed.Alto < 3.0f) continue;
			// Apuntar a la cornisa/borde más cercano del edificio frente al jugador (alcance real del Gancho: 95m)
			float nearX = Mathf.Clamp(cp.X, ed.MinX, ed.MaxX);
			float nearZ = Mathf.Clamp(cp.Z, ed.MinZ, ed.MaxZ);
			Vector2 bordeXZ = new Vector2(nearX, nearZ).Lerp(ed.CentroXZ, 0.14f);
			Vector3 topP = new Vector3(bordeXZ.X, ed.TopY + 0.35f, bordeXZ.Y);
			float d = cp.DistanceTo(topP);
			if (d < 7.0f || d > 86.0f) continue;
			if ((topP - cp).Normalized().Dot(fwd) < 0.70f) continue;
			_anclasGancho.Add((topP, d));
		}
		if (_anclasGancho.Count > 4)
		{
			_anclasGancho.Sort((a, b) => a.Dist.CompareTo(b.Dist));
			_anclasGancho.RemoveRange(4, _anclasGancho.Count - 4);
		}
	}

	// =========================================================================
	// CINEMÁTICA DE MUERTE POR C4 OCULTO AL AGOTARSE EL TIEMPO
	// =========================================================================
	private void IniciarCinematicaMuerteC4()
	{
		Estado = EstadoPartida.CinematicaC4;
		_cineTimer = 0.0f;
		_cineUltimoSec = Time.GetTicksUsec() * 1e-6;
		_cineDetonado = false;
		_cineBeepFinalEmitido = false;
		_cineJugPos = _jugador.GlobalPosition;

		Vector3 back = _jugador.GlobalTransform.Basis.Z;
		back.Y = 0.0f;
		back = back.LengthSquared() > 0.01f ? back.Normalized() : Vector3.Back;
		_cineC4Pos = _cineJugPos + back * 1.15f + Vector3.Up * 0.48f;

		_cineC4Nodo = new Node3D { Name = "C4OcultoCinematica", GlobalPosition = _cineC4Pos };
		_cineC4Nodo.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.20f, 0.14f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.26f, 0.22f), Roughness = 0.72f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cineC4Led = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.055f, Height = 0.11f },
			Position = new Vector3(0.08f, 0.05f, 0.08f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.06f, 0.04f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_cineC4Nodo.AddChild(_cineC4Led);
		AddChild(_cineC4Nodo);

		_cineCam = new Camera3D { Name = "CamCinematicaC4", Fov = 58.0f, Current = true };
		AddChild(_cineCam);
		Engine.TimeScale = 0.28;
		_mundo?.Gestor?.Audio?.ReproducirC4Beep();
	}

	private void ActualizarCinematicaC4()
	{
		double nowSec = Time.GetTicksUsec() * 1e-6;
		float dtReal = Mathf.Clamp((float)(nowSec - _cineUltimoSec), 0.0f, 0.08f);
		_cineUltimoSec = nowSec;
		_cineTimer += dtReal;

		if (_cineCam == null || !IsInstanceValid(_cineCam)) return;
		Vector3 dirSide = (_cineC4Pos - _cineJugPos).Cross(Vector3.Up);
		if (dirSide.LengthSquared() < 0.01f) dirSide = Vector3.Right;
		dirSide = dirSide.Normalized();

		if (_cineTimer < 1.4f)
		{
			// Paneo dramático hacia el punto ciego donde estaba oculto el C4
			float t = _cineTimer / 1.4f;
			Vector3 posA = _cineJugPos + Vector3.Up * 2.2f + dirSide * 2.6f;
			Vector3 posB = _cineC4Pos + dirSide * 1.1f + Vector3.Up * 0.45f;
			_cineCam.LookAtFromPosition(posA.Lerp(posB, Mathf.SmoothStep(0, 1, t)), _cineC4Pos, Vector3.Up);
			if (_cineC4Led != null) _cineC4Led.Visible = ((int)(_cineTimer * 16.0f) % 2) == 0;
		}
		else if (_cineTimer < 2.2f)
		{
			// Primer plano: LED rojo fijo + pitido final
			Engine.TimeScale = 0.22;
			if (_cineC4Led != null) _cineC4Led.Visible = true;
			_cineCam.LookAtFromPosition(_cineC4Pos + dirSide * 0.72f + Vector3.Up * 0.24f, _cineC4Pos, Vector3.Up);
			if (!_cineBeepFinalEmitido)
			{
				_cineBeepFinalEmitido = true;
				_mundo?.Gestor?.Audio?.ReproducirC4Beep();
			}
		}
		else if (_cineTimer < 3.5f)
		{
			// Detonación real en Bullet-Time 0.14x desde plano bajo
			Engine.TimeScale = 0.14;
			Vector3 camFin = _cineJugPos + dirSide * 5.8f + Vector3.Up * 1.4f;
			_cineCam.LookAtFromPosition(camFin, _cineJugPos + Vector3.Up * 0.9f, Vector3.Up);
			if (!_cineDetonado)
			{
				_cineDetonado = true;
				if (_cineC4Nodo != null) _cineC4Nodo.Visible = false;
				_mundo?.Gestor?.DetonarExplosion(_cineC4Pos, 11.5f, 380.0f, 24.0f, GestorDestruccion.OrigenExplosion.C4, c4InicialEnCadena: 1);
				_jugador.AplicarSacudida(1.1f);
			}
		}
		else
		{
			Engine.TimeScale = 1.0;
			if (_cineCam != null) { _cineCam.QueueFree(); _cineCam = null; }
			if (_cineC4Nodo != null) { _cineC4Nodo.QueueFree(); _cineC4Nodo = null; }
			FinalizarPartida(false, "TIEMPO AGOTADO · C4 OCULTO DETONADO");
		}
	}

	// =========================================================================
	// DIBUJO HUD DISCRETO (SIN SOLAPAMIENTOS EN 960x500..1080p: TELEMETRÍA IZQ + BRÚJULA DER + C4 + ANCLAS)
	// =========================================================================
	private void DibujarHudFranco()
	{
		if (Estado != EstadoPartida.Jugando || _jugador == null || !IsInstanceValid(_jugador)) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;
		Vector2 sz = _hudDraw.GetViewportRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;

		float esc = _esMovil
			? Mathf.Clamp(sz.Y / 540.0f, 1.18f, 1.78f)
			: Mathf.Clamp(sz.Y / 720.0f, 0.72f, 1.25f);
		int fsTit = Mathf.Max(11, Mathf.RoundToInt(13.0f * esc));
		int fsObj = Mathf.Max(12, Mathf.RoundToInt(14.5f * esc));
		int fsSub = Mathf.Max(10, Mathf.RoundToInt(11.8f * esc));
		int outPx = Math.Max(2, Mathf.RoundToInt(2.4f * esc));

		// 1. Superior-Izquierda (debajo de las 2 líneas de GPS/controles, con margen limpio en 960x500 y 1080p!)
		float leftX = Mathf.Round(15.0f * esc);
		float yTit = _esMovil ? Mathf.Round(86.0f * esc) : Mathf.Max(62.0f, Mathf.Round(82.0f * esc));
		Color colAccent = new Color(1.0f, 0.48f, 0.30f, 0.96f);
		string lblModo = SubModoActual switch
		{
			SubModoFranco.TravesiaPuntaAPunta => "04 · FRANCO · TRAVESÍA",
			SubModoFranco.DeathmatchOnline => "04 · FRANCO · DEATHMATCH",
			_ => "04 · FRANCO · ÚLTIMO EN PIE"
		};
		_hudDraw.DrawStringOutline(font, new Vector2(leftX, yTit), lblModo, HorizontalAlignment.Left, -1, fsTit, outPx, new Color(0.01f, 0.02f, 0.05f, 0.90f));
		_hudDraw.DrawString(font, new Vector2(leftX, yTit), lblModo, HorizontalAlignment.Left, -1, fsTit, colAccent);
		_hudDraw.DrawLine(new Vector2(leftX, yTit + 4.0f * esc), new Vector2(leftX + 148.0f * esc, yTit + 4.0f * esc), new Color(colAccent.R, colAccent.G, colAccent.B, 0.65f), Mathf.Max(1.2f, 1.8f * esc));

		int vivosAhora = ContarSnipersVivos();
		string txtObj = SubModoActual == SubModoFranco.TravesiaPuntaAPunta
			? $"{(_metaAlcanzada ? "META ✓" : $"TECHOS {_indiceCheckpoint}/{Math.Max(1, _rutaEdificios.Count - 1)}")}  ·  FRANCOS {vivosAhora}/{_totalSnipersInicial}"
			: $"FRANCOS {vivosAhora}/{_totalSnipersInicial}";
		if (_usaTemporizador)
		{
			int m = (int)(_tiempoRestante / 60.0f);
			int s = (int)(_tiempoRestante % 60.0f);
			txtObj += $"  ·  {m:D2}:{s:D2}";
		}
		Color colObj = (_usaTemporizador && _tiempoRestante <= 10.0f) ? new Color(1.0f, 0.25f, 0.20f) : new Color(0.96f, 0.99f, 1.0f);
		float yObj = yTit + 18.0f * esc;
		_hudDraw.DrawStringOutline(font, new Vector2(leftX, yObj), txtObj, HorizontalAlignment.Left, -1, fsObj, outPx, new Color(0.01f, 0.02f, 0.05f, 0.92f));
		_hudDraw.DrawString(font, new Vector2(leftX, yObj), txtObj, HorizontalAlignment.Left, -1, fsObj, colObj);

		string txtSub = $"BAJAS: {_bajasJugador}";
		if (!EsOnline())
		{
			if (_jugador.FrancoBulletTimeActivo) txtSub += "  ·  ⏱ BULLET-TIME";
			else if (_jugador.FrancoBulletTimeCooldown > 0.05f) txtSub += $"  ·  BT {Mathf.CeilToInt(_jugador.FrancoBulletTimeCooldown)}s";
			else txtSub += "  ·  BT AÉREO LISTO";
		}
		float ySub = yObj + 16.0f * esc;
		_hudDraw.DrawStringOutline(font, new Vector2(leftX, ySub), txtSub, HorizontalAlignment.Left, -1, fsSub, outPx, new Color(0.01f, 0.02f, 0.05f, 0.88f));
		_hudDraw.DrawString(font, new Vector2(leftX, ySub), txtSub, HorizontalAlignment.Left, -1, fsSub, new Color(0.54f, 0.96f, 0.80f));

		// 2. Brújula táctica arriba-derecha CON PUNTOS CARDINALES N/S/E/O (debajo de Binoculares [F8])
		var cam = GetViewport()?.GetCamera3D();
		if (cam != null)
		{
			Vector3 fwd = -cam.GlobalTransform.Basis.Z; fwd.Y = 0.0f;
			fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
			Vector3 rgt = new Vector3(-fwd.Z, 0.0f, fwd.X);
			// Ángulo de cámara respecto al Norte (-Z): 0 cuando mira al Norte, +PI/2 al Este (+X)
			float camYawNorte = Mathf.Atan2(fwd.X, -fwd.Z);

			float radB = Mathf.Max(19.0f, 23.0f * esc);
			float radTxt = radB + 8.5f * esc;
			Vector2 cb = new Vector2(
				Mathf.Min(sz.X - radTxt - 12.0f, sz.X - Mathf.Round(46.0f * esc)),
				Mathf.Max(78.0f, Mathf.Round((_esMovil ? 108.0f : 98.0f) * esc)));
			_hudDraw.DrawCircle(cb, radB, new Color(0.02f, 0.03f, 0.06f, 0.78f));
			_hudDraw.DrawArc(cb, radB, 0.0f, Mathf.Tau, 28, new Color(0.85f, 0.90f, 1.0f, 0.42f), Mathf.Max(1.2f, 1.5f * esc));

			// Puntos cardinales N, E, S, O girando en tiempo real alrededor de la brújula
			int fsCard = Mathf.Max(9, Mathf.RoundToInt(10.5f * esc));
			(string Lbl, float AngBase, Color Col)[] card =
			{
				("N", 0.0f, new Color(1.0f, 0.34f, 0.24f, 0.98f)),
				("E", Mathf.Pi * 0.5f, new Color(0.92f, 0.96f, 1.0f, 0.88f)),
				("S", Mathf.Pi, new Color(0.92f, 0.96f, 1.0f, 0.88f)),
				("O", -Mathf.Pi * 0.5f, new Color(0.92f, 0.96f, 1.0f, 0.88f)),
			};
			foreach (var (lbl, angBase, colC) in card)
			{
				float aRel = angBase - camYawNorte;
				Vector2 ptC = cb + new Vector2(Mathf.Sin(aRel), -Mathf.Cos(aRel)) * radTxt;
				Vector2 tSz = font.GetStringSize(lbl, HorizontalAlignment.Left, -1, fsCard);
				Vector2 drawP = new Vector2(ptC.X - tSz.X * 0.5f, ptC.Y + tSz.Y * 0.32f);
				_hudDraw.DrawStringOutline(font, drawP, lbl, HorizontalAlignment.Left, -1, fsCard, 2, new Color(0, 0, 0, 0.94f));
				_hudDraw.DrawString(font, drawP, lbl, HorizontalAlignment.Left, -1, fsCard, colC);
			}

			if (SubModoActual == SubModoFranco.TravesiaPuntaAPunta && _rutaEdificios.Count > 1)
			{
				var metaEd = _rutaEdificios[_rutaEdificios.Count - 1];
				Vector3 posMeta = new Vector3(metaEd.CentroXZ.X, metaEd.TopY + 5.0f, metaEd.CentroXZ.Y);
				Vector3 delMeta = posMeta - cam.GlobalPosition; delMeta.Y = 0.0f;
				float distMeta = delMeta.Length();
				float angMeta = delMeta.LengthSquared() > 0.1f ? Mathf.Atan2(delMeta.Normalized().Dot(rgt), delMeta.Normalized().Dot(fwd)) : 0.0f;

				// Punto verde en el borde de la brújula marcando siempre la dirección exacta de la META
				Vector2 fMeta = new Vector2(Mathf.Sin(angMeta), -Mathf.Cos(angMeta));
				_hudDraw.DrawCircle(cb + fMeta * (radB - 2.0f), Mathf.Max(3.2f, 3.8f * esc), new Color(0.22f, 1.0f, 0.52f, 0.98f));

				// Flecha central apuntando al siguiente techo (o a la META si ya llegaste al último tramo)
				var nextEd = _metaAlcanzada ? metaEd : _rutaEdificios[Math.Min(_indiceCheckpoint + 1, _rutaEdificios.Count - 1)];
				Vector3 obj = new Vector3(nextEd.CentroXZ.X, nextEd.TopY + 2.5f, nextEd.CentroXZ.Y);
				Vector3 del = obj - cam.GlobalPosition; del.Y = 0.0f;
				float dist = del.Length();
				float ang = del.LengthSquared() > 0.1f ? Mathf.Atan2(del.Normalized().Dot(rgt), del.Normalized().Dot(fwd)) : 0.0f;
				Vector2 f2 = new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang));
				Vector2 p2 = new Vector2(-f2.Y, f2.X);
				Color cB = _metaAlcanzada ? new Color(0.24f, 1.0f, 0.52f, 0.96f) : new Color(1.0f, 0.70f, 0.22f, 0.96f);
				float aL = radB * 0.64f;
				_hudDraw.DrawColoredPolygon(new[] { cb + f2 * aL, cb - f2 * (aL * 0.50f) + p2 * (aL * 0.56f), cb - f2 * (aL * 0.18f), cb - f2 * (aL * 0.50f) - p2 * (aL * 0.56f) }, cB);

				string dTxt = _metaAlcanzada ? $"META ✓" : $"META {distMeta:F0}m";
				int fsD = Mathf.Max(10, Mathf.RoundToInt(11.0f * esc));
				float wD = font.GetStringSize(dTxt, HorizontalAlignment.Left, -1, fsD).X;
				Vector2 pD = new Vector2(cb.X - wD * 0.5f, cb.Y + radB + 22.0f * esc);
				_hudDraw.DrawStringOutline(font, pD, dTxt, HorizontalAlignment.Left, -1, fsD, outPx, new Color(0, 0, 0, 0.92f));
				_hudDraw.DrawString(font, pD, dTxt, HorizontalAlignment.Left, -1, fsD, new Color(0.26f, 1.0f, 0.56f));

				// 2b. Marcador visual en pantalla hacia la META (y siguiente techo) con flecha direccional!
				void DibujarWaypointPantalla(Vector3 mundoPos, string etiqueta, Color colWp)
				{
					Vector3 relC = cam.GlobalTransform.AffineInverse() * mundoPos;
					float dist3 = cam.GlobalPosition.DistanceTo(mundoPos);
					bool delante = relC.Z < -0.5f;
					Vector2 scr = delante ? cam.UnprojectPosition(mundoPos) : new Vector2(relC.X >= 0 ? sz.X - 36 : 36, sz.Y * 0.5f);
					float mX = 46.0f * esc, mTop = 64.0f * esc, mBot = 56.0f * esc;
					bool fuera = !delante || scr.X < mX || scr.X > sz.X - mX || scr.Y < mTop || scr.Y > sz.Y - mBot;
					if (fuera)
					{
						Vector2 cen = sz * 0.5f;
						Vector2 dir2 = delante ? (scr - cen) : new Vector2(relC.X, -relC.Y);
						if (dir2.LengthSquared() < 1.0f) dir2 = Vector2.Up;
						dir2 = dir2.Normalized();
						float tx = dir2.X > 0.001f ? (sz.X - mX - cen.X) / dir2.X : (dir2.X < -0.001f ? (mX - cen.X) / dir2.X : 99999.0f);
						float ty = dir2.Y > 0.001f ? (sz.Y - mBot - cen.Y) / dir2.Y : (dir2.Y < -0.001f ? (mTop - cen.Y) / dir2.Y : 99999.0f);
						float tMin = Mathf.Max(0.0f, Mathf.Min(tx, ty));
						scr = cen + dir2 * tMin;
						// Evitar pisar la brújula N/S/E/O de la esquina superior derecha
						if (scr.X > sz.X - 116.0f * esc && scr.Y < 168.0f * esc)
						{
							scr.Y = Mathf.Max(scr.Y, 170.0f * esc);
						}
						Vector2 prp = new Vector2(-dir2.Y, dir2.X);
						float aw = 8.0f * esc;
						_hudDraw.DrawColoredPolygon(new[] { scr + dir2 * (aw * 1.4f), scr - dir2 * (aw * 0.4f) + prp * aw, scr - dir2 * (aw * 0.4f) - prp * aw }, colWp);
					}
					else
					{
						float bob = Mathf.Sin(_animTiempo * 4.5f) * (3.0f * esc);
						Vector2 tip = scr + new Vector2(0.0f, bob);
						float aw = 7.5f * esc;
						_hudDraw.DrawColoredPolygon(new[] { tip, tip + new Vector2(-aw, -aw * 1.35f), tip + new Vector2(aw, -aw * 1.35f) }, colWp);
					}
					string txtW = $"{etiqueta} · {dist3:F0}m";
					int fsW = Mathf.Max(10, Mathf.RoundToInt(11.5f * esc));
					float wW = font.GetStringSize(txtW, HorizontalAlignment.Left, -1, fsW).X;
					Vector2 pW = new Vector2(Mathf.Clamp(scr.X - wW * 0.5f, 8.0f, sz.X - wW - 8.0f), Mathf.Clamp(scr.Y - 14.0f * esc, 56.0f, sz.Y - 22.0f));
					_hudDraw.DrawStringOutline(font, pW, txtW, HorizontalAlignment.Left, -1, fsW, 2, new Color(0, 0, 0, 0.94f));
					_hudDraw.DrawString(font, pW, txtW, HorizontalAlignment.Left, -1, fsW, colWp);
				}

				if (!_metaAlcanzada)
				{
					DibujarWaypointPantalla(posMeta, "META", new Color(0.24f, 1.0f, 0.54f, 0.96f));
					if (nextEd.Id != metaEd.Id)
					{
						DibujarWaypointPantalla(new Vector3(nextEd.CentroXZ.X, nextEd.TopY + 3.5f, nextEd.CentroXZ.Y), "RUTA", new Color(1.0f, 0.70f, 0.22f, 0.90f));
					}
				}
			}
			else
			{
				// En Último en Pie / Deathmatch: aguja pequeña hacia el Norte
				Vector2 fN = new Vector2(Mathf.Sin(-camYawNorte), -Mathf.Cos(-camYawNorte));
				Vector2 pN = new Vector2(-fN.Y, fN.X);
				float aL = radB * 0.58f;
				_hudDraw.DrawColoredPolygon(new[] { cb + fN * aL, cb + pN * (aL * 0.34f), cb - pN * (aL * 0.34f) }, new Color(1.0f, 0.34f, 0.24f, 0.94f));
				_hudDraw.DrawColoredPolygon(new[] { cb - fN * aL, cb + pN * (aL * 0.34f), cb - pN * (aL * 0.34f) }, new Color(0.88f, 0.92f, 1.0f, 0.72f));
			}
		}

		// 3. Alerta parpadeante de proximidad C4
		if (_c4AlertaTimer > 0.0f)
		{
			bool flash = ((int)(_animTiempo * 10.0f) % 2) == 0;
			string msgC4 = _esMovil
				? $"⚡ C4 #{_c4AlertaId} · BLANCO A {_c4AlertaDist:F1}m [DETONAR]"
				: $"⚡ C4 #{_c4AlertaId} · BLANCO A {_c4AlertaDist:F1}m [Clic Der] DETONAR";
			int fsC4 = Mathf.Max(12, Mathf.RoundToInt(15.0f * esc));
			float wC4 = font.GetStringSize(msgC4, HorizontalAlignment.Left, -1, fsC4).X;
			Vector2 pC4 = new Vector2(sz.X * 0.5f - wC4 * 0.5f, sz.Y * 0.78f);
			Color cC4 = flash ? new Color(1.0f, 0.24f, 0.16f) : new Color(1.0f, 0.86f, 0.22f);
			_hudDraw.DrawStringOutline(font, pC4, msgC4, HorizontalAlignment.Left, -1, fsC4, outPx + 1, new Color(0, 0, 0, 0.95f));
			_hudDraw.DrawString(font, pC4, msgC4, HorizontalAlignment.Left, -1, fsC4, cC4);
		}

		// 4. Anclajes visuales cyan del Gancho en las cornisas alcanzables (solo cuando equipa GrappleGun — NO son NPCs!)
		if (cam != null && _anclasGancho.Count > 0 && _jugador.ArmaActualIndex == (int)Jugador.ArmaTipo.GrappleGun)
		{
			Color cAnc = new Color(0.28f, 0.94f, 1.0f, 0.72f);
			float r = Mathf.Max(6.0f, 8.0f * esc);
			float tk = Mathf.Max(3.0f, 4.0f * esc);
			int fsAnc = Mathf.Max(9, Mathf.RoundToInt(10.0f * esc));
			for (int ai = 0; ai < _anclasGancho.Count; ai++)
			{
				var (posA, distA) = _anclasGancho[ai];
				Vector3 rel = cam.GlobalTransform.AffineInverse() * posA;
				if (rel.Z >= -0.5f) continue;
				Vector2 pr = cam.UnprojectPosition(posA);
				if (pr.X < 14 || pr.X > sz.X - 14 || pr.Y < 48 || pr.Y > sz.Y - 24) continue;
				_hudDraw.DrawLine(pr + new Vector2(-r, -r), pr + new Vector2(-r + tk, -r), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(-r, -r), pr + new Vector2(-r, -r + tk), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(r, -r), pr + new Vector2(r - tk, -r), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(r, -r), pr + new Vector2(r, -r + tk), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(-r, r), pr + new Vector2(-r + tk, r), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(-r, r), pr + new Vector2(-r, r - tk), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(r, r), pr + new Vector2(r - tk, r), cAnc, 1.6f);
				_hudDraw.DrawLine(pr + new Vector2(r, r), pr + new Vector2(r, r - tk), cAnc, 1.6f);
				string lblAnc = ai == 0 ? $"GANCHO {distA:F0}m" : $"{distA:F0}m";
				_hudDraw.DrawStringOutline(font, pr + new Vector2(-12.0f * esc, r + 11.0f * esc), lblAnc, HorizontalAlignment.Left, -1, fsAnc, 2, new Color(0, 0, 0, 0.85f));
				_hudDraw.DrawString(font, pr + new Vector2(-12.0f * esc, r + 11.0f * esc), lblAnc, HorizontalAlignment.Left, -1, fsAnc, cAnc);
			}
		}
	}
}

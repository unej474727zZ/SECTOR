using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Modo AR "COLISIÓN" (ultra-optimizado para 50-60 FPS reales en Moto G15 + PC):
/// - Flechas 3D volumétricas gigantes en 1 SOLO MultiMeshInstance3D (1 draw call para todo el corredor!).
/// - Charcos de sangre en 1 SOLO MultiMeshInstance3D (48 charcos en 1 draw call, cero allocs/GC!).
/// - Obstáculos escalables (~0.90m) horneados en 1 sola ArrayMesh coloreada por vértice cada uno.
/// - Spawn escalonado en cola (jamás 16 NPCs en 1 solo frame -> cero tirones!).
/// - Popups de puntos animados (+ / -) con DrawSetTransform y font_size FIJO (CERO re-rasterización de atlas de fuentes!).
/// </summary>
public partial class ColisionArDirector : Node3D
{
	public bool Activa { get; private set; } = false;
	public bool EstampidaDesatada { get; private set; } = false;
	public bool Finalizada { get; private set; } = false;

	public int PuntosTotales { get; private set; } = 0;
	public int BajasTotales { get; private set; } = 0;
	public int RachaBajas { get; private set; } = 0;
	public int MejorRacha { get; private set; } = 0;
	public int NivelArma { get; private set; } = 1; // 1..4
	public float PresionAsfixia { get; private set; } = 0.0f; // 0..100
	public float PotenciaArma { get; private set; } = 1.0f; // 0.30..1.0
	public float PuntosDemencia { get; private set; } = 0.0f; // 0..3600 (alimenta tamaño/chispas/colores y decae si paras!)
	public float FactorDemencia => Mathf.Clamp(PuntosDemencia / 2700.0f, 0.0f, 1.0f);

	private Mundo _mundo;
	private Jugador _jugador;
	private ModoArManager _arManager;
	private bool _esMovil = false;

	private Node3D _raizEscena;
	private Node3D _flecha3dFlotante;
	private Node3D _arcoMeta;

	// Recursos estáticos pre-horneados (1 draw call por MultiMesh y 1 material por vértice!)
	private static bool _recursosListos = false;
	private static ArrayMesh _meshChevron;
	private static StandardMaterial3D _matChevronMm;
	private static CylinderMesh _meshCharcoSangre;
	private static StandardMaterial3D _matCharcoSangre;
	private static StandardMaterial3D _matObsVertex;
	private static ArrayMesh[] _mallasObstaculos; // 0=Roca, 1=Bloque, 2=Caja, 3=Chatarra
	private static ArrayMesh[] _mallasTanqueGas;  // 0=Bidón Rojo 200L, 1=Tanque Cilíndrico Industrial
	private static StandardMaterial3D _matTanqueGasVertex;

	private static void AddBoxV(SurfaceTool st, Vector3 c, Vector3 sz, Color col)
	{
		Vector3 h = sz * 0.5f;
		Vector3 p000 = c + new Vector3(-h.X, -h.Y, -h.Z);
		Vector3 p100 = c + new Vector3( h.X, -h.Y, -h.Z);
		Vector3 p110 = c + new Vector3( h.X,  h.Y, -h.Z);
		Vector3 p010 = c + new Vector3(-h.X,  h.Y, -h.Z);
		Vector3 p001 = c + new Vector3(-h.X, -h.Y,  h.Z);
		Vector3 p101 = c + new Vector3( h.X, -h.Y,  h.Z);
		Vector3 p111 = c + new Vector3( h.X,  h.Y,  h.Z);
		Vector3 p011 = c + new Vector3(-h.X,  h.Y,  h.Z);
		void Q(Vector3 a, Vector3 b, Vector3 c2, Vector3 d, Vector3 n, float s)
		{
			st.SetColor(new Color(col.R * s, col.G * s, col.B * s, 1.0f));
			st.SetNormal(n);
			st.AddVertex(a); st.AddVertex(b); st.AddVertex(c2);
			st.AddVertex(a); st.AddVertex(c2); st.AddVertex(d);
		}
		Q(p000, p010, p110, p100, Vector3.Forward, 0.94f);
		Q(p101, p111, p011, p001, Vector3.Back,    0.85f);
		Q(p010, p011, p111, p110, Vector3.Up,      1.05f);
		Q(p001, p000, p100, p101, Vector3.Down,    0.70f);
		Q(p001, p011, p010, p000, Vector3.Left,    0.88f);
		Q(p100, p110, p111, p101, Vector3.Right,   0.92f);
	}

	private static void AsegurarRecursosEscena()
	{
		if (_recursosListos) return;
		_recursosListos = true;

		// 1. Malla única de Chevron 3D volumétrico (2.6m de ancho, apuntando hacia -Z local) para MultiMesh!
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			Vector3 tip = new Vector3(0.0f, 0.0f, -1.05f);
			Vector3 tipIn = new Vector3(0.0f, 0.0f, -0.32f);
			Vector3 lOut = new Vector3(-1.32f, 0.0f, 0.58f);
			Vector3 lIn = new Vector3(-0.90f, 0.0f, 0.92f);
			Vector3 rOut = new Vector3(1.32f, 0.0f, 0.58f);
			Vector3 rIn = new Vector3(0.90f, 0.0f, 0.92f);
			Vector3 hOff = new Vector3(0.0f, 0.24f, 0.0f);

			void Tri(Vector3 a, Vector3 b, Vector3 c)
			{
				st.SetColor(Colors.White);
				st.SetNormal(Vector3.Up);
				st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
			}
			// Cara superior + inferior + aleta dorsal visible desde lejos
			Tri(tip + hOff, lOut + hOff, tipIn + hOff); Tri(lOut + hOff, lIn + hOff, tipIn + hOff);
			Tri(tip + hOff, tipIn + hOff, rOut + hOff); Tri(rOut + hOff, tipIn + hOff, rIn + hOff);
			Tri(tip, tipIn, lOut); Tri(lOut, tipIn, lIn);
			Tri(tip, rOut, tipIn); Tri(rOut, rIn, tipIn);
			// Paredes frontales
			Tri(tip, lOut, tip + hOff); Tri(lOut, lOut + hOff, tip + hOff);
			Tri(tip, tip + hOff, rOut); Tri(rOut, tip + hOff, rOut + hOff);
			_meshChevron = st.Commit();
		}
		_matChevronMm = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			VertexColorUseAsAlbedo = true,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};

		// 2. Charcos de sangre en 1 MultiMesh
		_meshCharcoSangre = new CylinderMesh { TopRadius = 1.0f, BottomRadius = 1.06f, Height = 0.024f, RadialSegments = 8 };
		_matCharcoSangre = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.48f, 0.015f, 0.025f, 0.86f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};

		// 3. 4 mallas pre-horneadas de obstáculos escalables (~0.88m..0.98m) con borde superior luminoso incluido!
		_matObsVertex = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.78f };
		_mallasObstaculos = new ArrayMesh[4];
		(Vector3 tam, Color cBase, Color cBorde)[] specs =
		{
			(new Vector3(2.35f, 0.92f, 1.95f), new Color(0.32f, 0.30f, 0.28f), new Color(0.76f, 0.98f, 0.26f)),
			(new Vector3(2.85f, 0.88f, 1.35f), new Color(0.46f, 0.48f, 0.50f), new Color(1.00f, 0.80f, 0.16f)),
			(new Vector3(1.85f, 0.98f, 1.85f), new Color(0.68f, 0.34f, 0.14f), new Color(0.28f, 0.98f, 0.92f)),
			(new Vector3(2.60f, 0.90f, 1.75f), new Color(0.24f, 0.30f, 0.38f), new Color(1.00f, 0.54f, 0.18f)),
		};
		for (int t = 0; t < 4; t++)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			var (tam, cBase, cBorde) = specs[t];
			AddBoxV(st, new Vector3(0.0f, tam.Y * 0.5f, 0.0f), tam, cBase);
			if (t == 0)
			{
				AddBoxV(st, new Vector3(0.22f, tam.Y * 0.34f, 0.18f), new Vector3(tam.X * 0.84f, tam.Y * 0.68f, tam.Z * 0.84f), cBase * 0.85f);
			}
			AddBoxV(st, new Vector3(0.0f, tam.Y + 0.03f, 0.0f), new Vector3(tam.X * 0.94f, 0.06f, tam.Z * 0.94f), cBorde);
			_mallasObstaculos[t] = st.Commit();
		}

		// 4. 2 mallas pre-horneadas de Tanques de Gasolina Explosivos (rojo intenso + franjas amarillas de peligro, 1 draw call!)
		_matTanqueGasVertex = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.42f, Metallic = 0.28f };
		_mallasTanqueGas = new ArrayMesh[2];
		{
			// Variante 0: Barril / Bidón 200L de Gasolina Rojo + franjas amarillas de peligro + tapón metálico + baliza naranja
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			Color rojoGas = new Color(0.92f, 0.10f, 0.10f);
			Color rojoOsc = new Color(0.62f, 0.05f, 0.06f);
			Color amarilloPel = new Color(1.00f, 0.86f, 0.10f);
			Color negroPel = new Color(0.10f, 0.10f, 0.12f);
			Color metal = new Color(0.76f, 0.78f, 0.82f);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.84f, 1.24f, 0.84f), rojoGas);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.92f, 1.18f, 0.64f), rojoOsc);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.64f, 1.18f, 0.92f), rojoOsc);
			// Aros amarillos de peligro + etiqueta inflamable
			AddBoxV(st, new Vector3(0.0f, 0.30f, 0.0f), new Vector3(0.96f, 0.11f, 0.96f), amarilloPel);
			AddBoxV(st, new Vector3(0.0f, 0.94f, 0.0f), new Vector3(0.96f, 0.11f, 0.96f), amarilloPel);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.98f, 0.24f, 0.50f), negroPel);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.50f, 0.24f, 0.98f), negroPel);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.99f, 0.14f, 0.24f), amarilloPel);
			AddBoxV(st, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(0.24f, 0.14f, 0.99f), amarilloPel);
			// Tapa superior metálica + válvula + chispa/tapa naranja brillante visible a distancia
			AddBoxV(st, new Vector3(0.0f, 1.26f, 0.0f), new Vector3(0.88f, 0.06f, 0.88f), metal);
			AddBoxV(st, new Vector3(0.20f, 1.35f, 0.12f), new Vector3(0.16f, 0.14f, 0.16f), new Color(1.0f, 0.45f, 0.08f));
			AddBoxV(st, new Vector3(-0.20f, 1.33f, -0.14f), new Vector3(0.14f, 0.10f, 0.14f), amarilloPel);
			_mallasTanqueGas[0] = st.Commit();
		}
		{
			// Variante 1: Tanque industrial de combustible horizontal sobre patas de acero + válvula roja/amarilla
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			Color naranjaGas = new Color(0.96f, 0.22f, 0.08f);
			Color amarilloPel = new Color(1.00f, 0.88f, 0.12f);
			Color acero = new Color(0.22f, 0.24f, 0.28f);
			AddBoxV(st, new Vector3(-0.56f, 0.18f, 0.0f), new Vector3(0.18f, 0.36f, 0.78f), acero);
			AddBoxV(st, new Vector3( 0.56f, 0.18f, 0.0f), new Vector3(0.18f, 0.36f, 0.78f), acero);
			AddBoxV(st, new Vector3(0.0f, 0.74f, 0.0f), new Vector3(1.56f, 0.80f, 0.82f), naranjaGas);
			AddBoxV(st, new Vector3(0.0f, 0.74f, 0.0f), new Vector3(1.42f, 0.90f, 0.68f), naranjaGas);
			AddBoxV(st, new Vector3(-0.42f, 0.74f, 0.0f), new Vector3(0.14f, 0.94f, 0.86f), amarilloPel);
			AddBoxV(st, new Vector3( 0.42f, 0.74f, 0.0f), new Vector3(0.14f, 0.94f, 0.86f), amarilloPel);
			AddBoxV(st, new Vector3(0.0f, 1.24f, 0.0f), new Vector3(0.32f, 0.18f, 0.32f), acero);
			AddBoxV(st, new Vector3(0.0f, 1.36f, 0.0f), new Vector3(0.42f, 0.07f, 0.12f), amarilloPel);
			_mallasTanqueGas[1] = st.Commit();
		}
	}

	// Ruta dinámica
	private Vector3 _origenJugador;
	private Vector3 _dirCorredor = Vector3.Forward;
	private float _ySuelo = 0.0f;
	private const float LongitudCorredorM = 240.0f;
	private readonly List<Vector3> _checkpoints = new();
	private readonly List<(Vector3 Pos, float Radio)> _obstaculosInfo = new();
	private int _cpActualIdx = 0;
	private bool _rutaGenerada = false;

	// MultiMesh único para todas las flechas 3D del corredor + MultiMesh único para charcos de sangre!
	private MultiMesh _mmFlechas;
	private readonly List<(Vector3 Pos, float Yaw)> _flechasTransforms = new();
	private MultiMesh _mmCharcos;
	private const int MaxCharcosSangre = 48;
	private int _idxCharcoRing = 0;

	// Horda escalonada constante (cero picos de spawn, 5 carriles frontales!)
	private readonly List<ColisionArNpc> _horda = new();
	private int _maxNpcsActivos = 22;
	private int _carrilSpawnIdx = 0;
	private float _timerSpawnHorda = 0.0f;
	private float _tiempoPartida = 0.0f;
	private float _tiempoSinBaja = 0.0f;
	private float _timerPenalizacionPuntos = 0.0f;
	private float _relojAnim = 0.0f;
	private float _acumHudIdle = 0.0f;
	private float _cooldownGritoMuerte = 0.0f;
	private float _cooldownGritoMultitud = 0.0f;
	private float _cooldownSfxPuntos = 0.0f;
	private float _cooldownSfxAplastamiento = 0.0f;
	private float _cooldownDesgarro = 0.0f;
	private float _cooldownChispaSierra = 0.0f;
	private int _ultConteoAplastando = 0;
	private int _totalTanquesExplotados = 0;
	private float _flashExplosion = 0.0f;

	// Tanques de gasolina explosivos al azar con reacción en cadena y pirotecnia!
	private sealed class TanqueGasolinaInfo
	{
		public int Id;
		public StaticBody3D Nodo;
		public Vector3 Pos;
		public bool Explotado;
		public bool IgnicionActiva;
		public float FuseTimer;
		public int CadenaNivel;
		public float AcumChispa;
	}
	private readonly List<TanqueGasolinaInfo> _tanquesGas = new();
	private int _nextTanqueGasId = 1;
	private float _timerCheckTanques = 0.0f;

	// Popups animados coloridos (+ / - con DrawSetTransform y font_size FIJO -> 0 atlas thrashing!)
	private sealed class PopupPuntosAnimado
	{
		public string Texto;
		public string SubTexto;
		public Vector3 PosMundo;
		public bool AncladoPantalla;
		public Vector2 PosPantallaBase;
		public Vector2 Deriva;
		public Color ColorPrincipal;
		public Color ColorBrillo;
		public float Edad;
		public float Duracion;
		public float EscalaObjetivo;
		public float TiltRad;
		public bool EsNegativo;
		public bool EsJackpot;
	}
	private readonly List<PopupPuntosAnimado> _popups = new();

	// Pool de audio ElevenLabs
	private AudioStream _sfxGritoMult1, _sfxGritoMult2, _sfxGritoMujer, _sfxGritoHombre;
	private AudioStream _sfxDesgarro, _sfxAplastamiento;
	private AudioStream _sfxPtsPeq, _sfxPtsMed, _sfxPtsGrande, _sfxPtsResta, _sfxUpgrade;
	private AudioStream _sfxExplosionGas, _sfxExplosionCadena;

	private AudioStreamPlayer _chMult1, _chMult2, _chGritoA, _chGritoB, _chGore, _chAplast, _chPuntosA, _chPuntosB, _chUpgrade;
	private AudioStreamPlayer _chExpA, _chExpB;
	private bool _alternarMult = false, _alternarGrito = false, _alternarPuntos = false, _alternarExp = false;

	// UI
	private CanvasLayer _capaUi;
	private Control _overlayAnimado;
	private Button _btnSalirCompacto;
	private Button _btnArmaRifle;
	private Button _btnArmaSierra;
	private Button _btnArmaLlamas;
	private float _armasStripLeftX = 960.0f;
	private Vector2 _ultVpArmas = Vector2.Zero;
	private PanelContainer _panelFinal;
	private Label _lblFinalTitulo;
	private Label _lblFinalDetalle;
	private string _bannerCentral = "";
	private Color _bannerColor = Colors.White;
	private float _bannerTimer = 0.0f;
	private float _flashUpgrade = 0.0f;

	public void Inicializar(Mundo mundo, Jugador jugador, ModoArManager arManager)
	{
		AsegurarRecursosEscena();
		ColisionArNpc.AsegurarRecursos();
		_mundo = mundo;
		_jugador = jugador;
		_arManager = arManager;
		_esMovil = OS.GetName() == "Android" || OS.GetName() == "iOS";
		_maxNpcsActivos = _esMovil ? 22 : 34;
		Name = "ColisionArDirector";

		CargarAudiosElevenLabs();
		ConstruirUi();
	}

	private static AudioStream CargarWav(string ruta) =>
		ResourceLoader.Exists(ruta) ? ResourceLoader.Load<AudioStream>(ruta) : null;

	private void CargarAudiosElevenLabs()
	{
		const string b = "res://assets/audio/colision_ar/";
		_sfxGritoMult1 = CargarWav(b + "colision_grito_multitud_1.wav");
		_sfxGritoMult2 = CargarWav(b + "colision_grito_multitud_2.wav");
		_sfxGritoMujer = CargarWav(b + "colision_grito_terror_mujer.wav");
		_sfxGritoHombre = CargarWav(b + "colision_grito_terror_hombre.wav");
		_sfxDesgarro = CargarWav(b + "colision_desgarro_carne.wav");
		_sfxAplastamiento = CargarWav(b + "colision_aplastamiento.wav");
		_sfxPtsPeq = CargarWav(b + "colision_pts_pequeno.wav");
		_sfxPtsMed = CargarWav(b + "colision_pts_mediano.wav");
		_sfxPtsGrande = CargarWav(b + "colision_pts_grande.wav");
		_sfxPtsResta = CargarWav(b + "colision_pts_resta.wav");
		_sfxUpgrade = CargarWav(b + "colision_arma_upgrade.wav");
		_sfxExplosionGas = CargarWav(b + "colision_explosion_gas_1.wav");
		_sfxExplosionCadena = CargarWav(b + "colision_explosion_cadena.wav");

		AudioStreamPlayer MkCh(string nom, float volDb)
		{
			var p = new AudioStreamPlayer { Name = nom, VolumeDb = volDb };
			AddChild(p);
			return p;
		}
		_chMult1 = MkCh("ChColMult1", -4.5f);
		_chMult2 = MkCh("ChColMult2", -4.5f);
		_chGritoA = MkCh("ChColGritoA", -2.5f);
		_chGritoB = MkCh("ChColGritoB", -2.5f);
		_chGore = MkCh("ChColGore", -2.0f);
		_chAplast = MkCh("ChColAplast", -3.0f);
		_chPuntosA = MkCh("ChColPtsA", -1.5f);
		_chPuntosB = MkCh("ChColPtsB", -1.5f);
		_chUpgrade = MkCh("ChColUpgrade", -0.5f);
		_chExpA = MkCh("ChColExpA", 1.5f);
		_chExpB = MkCh("ChColExpB", 1.5f);
	}

	private void ConstruirUi()
	{
		_capaUi = new CanvasLayer { Name = "CapaColisionArUi", Layer = 97, Visible = false };
		AddChild(_capaUi);

		_overlayAnimado = new Control
		{
			Name = "OverlayColisionAnimado",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_overlayAnimado.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayAnimado.Draw += DibujarOverlayAnimado;
		_capaUi.AddChild(_overlayAnimado);

		_btnSalirCompacto = new Button
		{
			Name = "BtnSalirColisionAr",
			Text = "✖ SALIR COLISIÓN",
			FocusMode = Control.FocusModeEnum.None,
		};
		_btnSalirCompacto.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 13);
		var sbExit = new StyleBoxFlat
		{
			BgColor = new Color(0.55f, 0.08f, 0.14f, 0.86f),
			BorderColor = new Color(1.0f, 0.42f, 0.48f, 0.92f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
		};
		_btnSalirCompacto.AddThemeStyleboxOverride("normal", sbExit);
		_btnSalirCompacto.AddThemeStyleboxOverride("hover", sbExit);
		_btnSalirCompacto.AddThemeStyleboxOverride("pressed", sbExit);
		_btnSalirCompacto.Position = new Vector2(16, _esMovil ? 18 : 14);
		_btnSalirCompacto.Size = _esMovil ? new Vector2(215, 52) : new Vector2(150, 34);
		_btnSalirCompacto.Pressed += () => DetenerMision(silencioso: false);
		_capaUi.AddChild(_btnSalirCompacto);

		// 3 iconos vectoriales arriba a la derecha (al lado de las letras amarillas): Rifle, Motosierra y Lanzallamas!
		Button CrearBotonIconoArma(string nom, Jugador.ArmaTipo tipoArma)
		{
			var b = new Button
			{
				Name = nom,
				Text = "",
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			};
			var sbTransp = new StyleBoxEmpty();
			b.AddThemeStyleboxOverride("normal", sbTransp);
			b.AddThemeStyleboxOverride("hover", sbTransp);
			b.AddThemeStyleboxOverride("pressed", sbTransp);
			b.AddThemeStyleboxOverride("focus", sbTransp);
			b.Pressed += () =>
			{
				_jugador?.SeleccionarArmaColisionAr(tipoArma);
				RedibujarIconosArmas();
			};
			b.Draw += () => DibujarIconoArmaBoton(b, tipoArma);
			_capaUi.AddChild(b);
			return b;
		}
		_btnArmaRifle = CrearBotonIconoArma("BtnColArmaRifle", Jugador.ArmaTipo.M16A2);
		_btnArmaSierra = CrearBotonIconoArma("BtnColArmaSierra", Jugador.ArmaTipo.Chainsaw);
		_btnArmaLlamas = CrearBotonIconoArma("BtnColArmaLlamas", Jugador.ArmaTipo.Flamethrower);
		CallDeferred(MethodName.ActualizarLayoutArmasColision);

		_panelFinal = new PanelContainer { Name = "PanelFinalColisionAr", Visible = false };
		_panelFinal.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelFinal.OffsetLeft = _esMovil ? -280 : -235;
		_panelFinal.OffsetRight = _esMovil ? 280 : 235;
		_panelFinal.OffsetTop = _esMovil ? -195 : -170;
		_panelFinal.OffsetBottom = _esMovil ? 195 : 170;
		_panelFinal.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.02f, 0.04f, 0.94f),
			BorderColor = new Color(1.0f, 0.34f, 0.24f, 0.95f),
			BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
		});
		_capaUi.AddChild(_panelFinal);

		var vf = new VBoxContainer();
		vf.AddThemeConstantOverride("separation", 12);
		_panelFinal.AddChild(vf);

		_lblFinalTitulo = new Label { Text = "COLISIÓN", HorizontalAlignment = HorizontalAlignment.Center };
		_lblFinalTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 30 : 24);
		_lblFinalTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.24f));
		vf.AddChild(_lblFinalTitulo);

		_lblFinalDetalle = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblFinalDetalle.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 15);
		vf.AddChild(_lblFinalDetalle);

		Button MkBtnFinal(string txt, Color bg)
		{
			var b = new Button { Text = txt, CustomMinimumSize = new Vector2(0, _esMovil ? 54 : 40), FocusMode = Control.FocusModeEnum.None };
			b.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 15);
			var sb = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9 };
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = bg.Lightened(0.14f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9 });
			return b;
		}

		var bRe = MkBtnFinal("↺ OTRA ESTAMPIDA (COLISIÓN)", new Color(0.76f, 0.14f, 0.20f));
		bRe.Pressed += () => IniciarMision();
		vf.AddChild(bRe);

		var bSal = MkBtnFinal("✖ SALIR AL VISOR AR", new Color(0.18f, 0.24f, 0.34f));
		bSal.Pressed += () => DetenerMision(silencioso: false);
		vf.AddChild(bSal);
	}

	private void ActualizarLayoutArmasColision()
	{
		Vector2 sz = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280, 720);
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultVpArmas = sz;

		float esc = _esMovil ? Mathf.Clamp(sz.Y / 620.0f, 1.35f, 1.85f) : Mathf.Clamp(sz.Y / 720.0f, 0.95f, 1.35f);
		float w = Mathf.Round((_esMovil ? 68.0f : 64.0f) * esc);
		float h = Mathf.Round((_esMovil ? 54.0f : 50.0f) * esc);
		float gap = Mathf.Round(7.0f * esc);
		float marginR = Mathf.Round(14.0f * esc);
		float topY = Mathf.Round((_esMovil ? 14.0f : 10.0f) * esc);

		float totalW = w * 3.0f + gap * 2.0f;
		float x0 = sz.X - marginR - totalW;
		_armasStripLeftX = x0;

		if (_btnArmaRifle != null) { _btnArmaRifle.Position = new Vector2(x0, topY); _btnArmaRifle.Size = new Vector2(w, h); }
		if (_btnArmaSierra != null) { _btnArmaSierra.Position = new Vector2(x0 + w + gap, topY); _btnArmaSierra.Size = new Vector2(w, h); }
		if (_btnArmaLlamas != null) { _btnArmaLlamas.Position = new Vector2(x0 + (w + gap) * 2.0f, topY); _btnArmaLlamas.Size = new Vector2(w, h); }
		RedibujarIconosArmas();
	}

	private void RedibujarIconosArmas()
	{
		_btnArmaRifle?.QueueRedraw();
		_btnArmaSierra?.QueueRedraw();
		_btnArmaLlamas?.QueueRedraw();
	}

	private void DibujarIconoArmaBoton(Button b, Jugador.ArmaTipo tipo)
	{
		if (b == null) return;
		Vector2 sz = b.Size;
		if (sz.X < 16.0f || sz.Y < 16.0f) return;

		bool activa = _jugador != null && _jugador.ArmaActual == tipo;
		Color acento = tipo switch
		{
			Jugador.ArmaTipo.M16A2 => new Color(0.28f, 0.94f, 1.00f),
			Jugador.ArmaTipo.Chainsaw => new Color(1.00f, 0.84f, 0.16f),
			_ => new Color(1.00f, 0.36f, 0.12f),
		};

		float pulso = activa ? (0.85f + 0.15f * Mathf.Sin(_relojAnim * 9.0f)) : 1.0f;
		Color bg = activa
			? new Color(acento.R * 0.28f, acento.G * 0.28f, acento.B * 0.28f, 0.86f)
			: new Color(0.05f, 0.06f, 0.09f, 0.62f);
		Color bd = activa
			? new Color(acento.R, acento.G, acento.B, 0.98f * pulso)
			: new Color(acento.R, acento.G, acento.B, 0.42f);

		Rect2 r = new Rect2(Vector2.Zero, sz);
		b.DrawRect(r, bg, true);
		b.DrawRect(r, bd, false, activa ? 2.6f : 1.4f);

		// Silueta vectorial nítida de cada arma (Rifle / Motosierra / Lanzallamas)
		float cx = sz.X * 0.50f;
		float cy = sz.Y * 0.40f;
		float u = Mathf.Min(sz.X, sz.Y) * 0.017f;
		Color colIcono = activa ? Colors.White : new Color(0.82f, 0.86f, 0.92f, 0.85f);

		if (tipo == Jugador.ArmaTipo.M16A2)
		{
			// Culata + cajón + cañón + mira + cargador curvo + empuñadura
			b.DrawRect(new Rect2(cx - 21 * u, cy - 3 * u, 11 * u, 6.5f * u), colIcono, true); // culata
			b.DrawRect(new Rect2(cx - 10 * u, cy - 4 * u, 16 * u, 6.5f * u), colIcono, true); // cuerpo
			b.DrawRect(new Rect2(cx + 6 * u, cy - 2.6f * u, 15 * u, 3.2f * u), colIcono, true); // cañón
			b.DrawRect(new Rect2(cx - 6 * u, cy - 7.5f * u, 9 * u, 2.8f * u), acento, true); // asa/mira
			b.DrawRect(new Rect2(cx + 0 * u, cy + 2.5f * u, 4.2f * u, 8.5f * u), acento, true); // cargador
			b.DrawRect(new Rect2(cx - 8 * u, cy + 2.5f * u, 3.2f * u, 6.5f * u), colIcono, true); // grip
		}
		else if (tipo == Jugador.ArmaTipo.Chainsaw)
		{
			// Motor naranja/amarillo + mango superior + espada dentada
			b.DrawRect(new Rect2(cx - 19 * u, cy - 5 * u, 14 * u, 11 * u), acento, true); // cuerpo motor
			b.DrawLine(new Vector2(cx - 15 * u, cy - 5 * u), new Vector2(cx - 12 * u, cy - 9.5f * u), colIcono, 2.2f * u);
			b.DrawLine(new Vector2(cx - 12 * u, cy - 9.5f * u), new Vector2(cx - 4 * u, cy - 9.5f * u), colIcono, 2.2f * u);
			b.DrawLine(new Vector2(cx - 4 * u, cy - 9.5f * u), new Vector2(cx - 4 * u, cy - 4 * u), colIcono, 2.2f * u);
			b.DrawRect(new Rect2(cx - 5 * u, cy - 2.4f * u, 25 * u, 6.0f * u), colIcono, true); // espada
			for (int d = 0; d < 6; d++)
			{
				float tx = cx - 2 * u + d * 3.8f * u;
				b.DrawRect(new Rect2(tx, cy - 4.2f * u, 2.0f * u, 2.0f * u), acento, true);
				b.DrawRect(new Rect2(tx + 1.4f * u, cy + 3.4f * u, 2.0f * u, 2.0f * u), acento, true);
			}
		}
		else // Lanzallamas
		{
			// Tanque rojo-naranja + boquilla larga + llama viva de 2 capas!
			b.DrawRect(new Rect2(cx - 19 * u, cy - 5.5f * u, 9.5f * u, 12.0f * u), new Color(0.96f, 0.22f, 0.12f), true);
			b.DrawRect(new Rect2(cx - 9.5f * u, cy - 2.5f * u, 15.0f * u, 5.0f * u), colIcono, true);
			b.DrawRect(new Rect2(cx - 6 * u, cy + 2.5f * u, 3.2f * u, 6.0f * u), colIcono, true);
			Vector2[] llamaExt =
			{
				new(cx + 5.5f * u, cy),
				new(cx + 12.5f * u, cy - 7.5f * u),
				new(cx + 21.5f * u, cy - 1.0f * u),
				new(cx + 12.5f * u, cy + 6.5f * u),
			};
			b.DrawColoredPolygon(llamaExt, new Color(1.00f, 0.36f, 0.06f, 0.96f));
			Vector2[] llamaInt =
			{
				new(cx + 6.5f * u, cy),
				new(cx + 12.0f * u, cy - 3.8f * u),
				new(cx + 17.0f * u, cy - 0.5f * u),
				new(cx + 12.0f * u, cy + 3.4f * u),
			};
			b.DrawColoredPolygon(llamaInt, new Color(1.00f, 0.92f, 0.22f, 0.98f));
		}

		// Etiqueta clara del arma debajo del icono
		var font = ThemeDB.FallbackFont;
		if (font != null)
		{
			string lbl = tipo switch
			{
				Jugador.ArmaTipo.M16A2 => "RIFLE",
				Jugador.ArmaTipo.Chainsaw => "SIERRA",
				_ => "LLAMAS",
			};
			int fs = Mathf.Clamp(Mathf.RoundToInt(sz.Y * 0.21f), 10, 20);
			Color colTxt = activa ? new Color(1.0f, 0.96f, 0.42f) : new Color(0.88f, 0.92f, 0.98f, 0.88f);
			b.DrawStringOutline(font, new Vector2(0, sz.Y - 6.0f), lbl, HorizontalAlignment.Center, sz.X, fs, 3, new Color(0, 0, 0, 0.92f));
			b.DrawString(font, new Vector2(0, sz.Y - 6.0f), lbl, HorizontalAlignment.Center, sz.X, fs, colTxt);
		}
	}

	public bool PuntoEnUi(Vector2 pos)
	{
		if (!Activa || _capaUi == null || !_capaUi.Visible) return false;
		if (_btnSalirCompacto != null && _btnSalirCompacto.Visible && _btnSalirCompacto.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_btnArmaRifle != null && _btnArmaRifle.Visible && _btnArmaRifle.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_btnArmaSierra != null && _btnArmaSierra.Visible && _btnArmaSierra.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_btnArmaLlamas != null && _btnArmaLlamas.Visible && _btnArmaLlamas.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_panelFinal != null && _panelFinal.Visible && _panelFinal.GetGlobalRect().Grow(12.0f).HasPoint(pos))
			return true;
		return false;
	}

	public float MultiplicadorPotenciaArma(bool esSierra)
	{
		float bonusNivel = NivelArma switch
		{
			4 => esSierra ? 2.35f : 2.20f,
			3 => esSierra ? 1.85f : 1.75f,
			2 => esSierra ? 1.40f : 1.35f,
			_ => 1.00f,
		};
		return Mathf.Clamp(PotenciaArma * bonusNivel, 0.28f, 2.65f);
	}

	public float FactorCadenciaArma()
	{
		float bonusVel = NivelArma switch
		{
			4 => 1.45f,
			3 => 1.32f,
			2 => 1.18f,
			_ => 1.00f,
		};
		return Mathf.Clamp(PotenciaArma * bonusVel, 0.45f, 1.65f);
	}

	public void IniciarMision()
	{
		if (_jugador == null || _arManager == null) return;
		if (!_arManager.ArActivo) _arManager.ActivarModoAr(false);

		AsegurarRecursosEscena();
		ColisionArNpc.AsegurarRecursos();
		LimpiarEscena();

		Activa = true;
		EstampidaDesatada = false;
		Finalizada = false;
		_rutaGenerada = false;

		PuntosTotales = 0;
		BajasTotales = 0;
		RachaBajas = 0;
		MejorRacha = 0;
		NivelArma = 1;
		PresionAsfixia = 0.0f;
		PotenciaArma = 1.0f;
		PuntosDemencia = 0.0f;
		_tiempoPartida = 0.0f;
		_tiempoSinBaja = 0.0f;
		_timerPenalizacionPuntos = 0.0f;
		_timerSpawnHorda = 0.0f;
		_cooldownGritoMuerte = 0.0f;
		_cooldownGritoMultitud = 0.0f;
		_cooldownSfxPuntos = 0.0f;
		_cooldownSfxAplastamiento = 0.0f;
		_cooldownDesgarro = 0.0f;
		_cooldownChispaSierra = 0.0f;
		_ultConteoAplastando = 0;
		_totalTanquesExplotados = 0;
		_flashExplosion = 0.0f;
		_carrilSpawnIdx = 0;
		_nextTanqueGasId = 1;
		_timerCheckTanques = 0.0f;
		_idxCharcoRing = 0;
		_popups.Clear();

		_raizEscena = new Node3D { Name = "EscenaColisionAr" };
		AddChild(_raizEscena);

		_origenJugador = _jugador.GlobalPosition;
		_ySuelo = _arManager != null ? _arManager.AlturaSueloAr : (_mundo != null ? _mundo.ObtenerAlturaSuelo(_origenJugador.X, _origenJugador.Z) : _origenJugador.Y);

		// MultiMesh único de charcos de sangre (48 instancias ocultas bajo tierra hasta que se pinten -> 1 solo draw call!)
		_mmCharcos = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = _meshCharcoSangre,
			InstanceCount = MaxCharcosSangre,
		};
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), new Vector3(0, -200, 0));
		for (int i = 0; i < MaxCharcosSangre; i++) _mmCharcos.SetInstanceTransform(i, oculto);
		_raizEscena.AddChild(new MultiMeshInstance3D
		{
			Name = "CharcosSangreMM",
			Multimesh = _mmCharcos,
			MaterialOverride = _matCharcoSangre,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 512.0f,
		});

		_jugador.ConfigurarModoColisionAr(true);
		_arManager.AplicarIluminacionHorarioRealColision();

		_jugador.GlobalPosition = new Vector3(_origenJugador.X, _ySuelo + 0.04f, _origenJugador.Z);
		_jugador.Velocity = Vector3.Zero;
		_origenJugador = _jugador.GlobalPosition;

		Vector3 fwdIni = -_jugador.GlobalTransform.Basis.Z;
		fwdIni.Y = 0.0f;
		_dirCorredor = fwdIni.LengthSquared() > 0.001f ? fwdIni.Normalized() : Vector3.Forward;

		ConstruirFlecha3dFlotante();
		ActualizarLayoutArmasColision();

		// Arrancar con 6 NPCs inmediatos enfrente + 2 tanques de gasolina iniciales; el resto entra escalonado sin lag!
		for (int i = 0; i < 6; i++)
		{
			SpawnearUnNpcHorda(distMin: 15.0f, distMax: 28.0f, usarFrenteJugador: true);
		}
		Vector3 rightIni = new Vector3(-_dirCorredor.Z, 0.0f, _dirCorredor.X).Normalized();
		SpawnearTanqueGasolina(_origenJugador + _dirCorredor * 14.5f + rightIni * 2.4f, 0, 0.35f);
		SpawnearTanqueGasolina(_origenJugador + _dirCorredor * 21.0f - rightIni * 2.8f, 1, 1.15f);
		ReproducirGritoMultitud();

		MostrarBanner("💥 COLISIÓN AR — ¡CORRE CONTRA LA MULTITUD Y VOLA LOS TANQUES DE GASOLINA!", new Color(1.0f, 0.86f, 0.22f), 3.4f);
		if (_panelFinal != null) _panelFinal.Visible = false;
		if (_capaUi != null) _capaUi.Visible = true;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
		_arManager.NotificarCambioColisionAr();
	}

	public void DetenerMision(bool silencioso = false)
	{
		if (!Activa && _raizEscena == null) return;
		Activa = false;
		EstampidaDesatada = false;
		Finalizada = false;

		DetenerCanalesAudio();
		LimpiarEscena();

		if (_capaUi != null) _capaUi.Visible = false;
		if (_panelFinal != null) _panelFinal.Visible = false;
		if (_jugador != null && IsInstanceValid(_jugador))
		{
			_jugador.ConfigurarModoColisionAr(false);
		}
		_arManager?.RestaurarIluminacionNormalAr();
		_arManager?.NotificarCambioColisionAr();
		if (!silencioso)
		{
			_mundo?.Combate?.MostrarAlerta("💥 COLISIÓN AR FINALIZADA · Visor AR Libre activo", 1.8f);
		}
	}

	private void DetenerCanalesAudio()
	{
		AudioStreamPlayer[] chs = { _chMult1, _chMult2, _chGritoA, _chGritoB, _chGore, _chAplast, _chPuntosA, _chPuntosB, _chUpgrade, _chExpA, _chExpB };
		foreach (var c in chs)
		{
			if (c != null && IsInstanceValid(c) && c.Playing) c.Stop();
		}
	}

	private void LimpiarEscena()
	{
		_horda.Clear();
		_tanquesGas.Clear();
		_checkpoints.Clear();
		_obstaculosInfo.Clear();
		_flechasTransforms.Clear();
		_popups.Clear();
		_mmFlechas = null;
		_mmCharcos = null;
		_flecha3dFlotante = null;
		_arcoMeta = null;
		if (_raizEscena != null && IsInstanceValid(_raizEscena)) _raizEscena.QueueFree();
		_raizEscena = null;
	}

	private void ConstruirCorredorYObsDesdeDireccion(Vector3 dirElegida)
	{
		if (_rutaGenerada || _raizEscena == null) return;
		_rutaGenerada = true;

		dirElegida.Y = 0.0f;
		_dirCorredor = dirElegida.LengthSquared() > 0.001f ? dirElegida.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-_dirCorredor.Z, 0.0f, _dirCorredor.X).Normalized();
		Vector3 baseStart = _jugador != null ? _jugador.GlobalPosition : _origenJugador;
		float yawDir = Mathf.Atan2(-_dirCorredor.X, -_dirCorredor.Z);

		_checkpoints.Clear();
		float[] distsCp = { 55.0f, 110.0f, 165.0f, 205.0f, LongitudCorredorM };
		foreach (float dCp in distsCp)
		{
			Vector3 p = baseStart + _dirCorredor * dCp;
			_checkpoints.Add(new Vector3(p.X, _ySuelo, p.Z));
		}
		_cpActualIdx = 0;

		// 1. TODAS las flechas 3D volumétricas gigantes en 1 SOLO MultiMeshInstance3D (1 draw call total!)
		_flechasTransforms.Clear();
		for (float d = 10.0f; d < LongitudCorredorM - 6.0f; d += 11.0f)
		{
			Vector3 p = baseStart + _dirCorredor * d;
			_flechasTransforms.Add((new Vector3(p.X, _ySuelo + 0.48f, p.Z), yawDir));
		}
		_mmFlechas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = _meshChevron,
			InstanceCount = _flechasTransforms.Count,
		};
		for (int i = 0; i < _flechasTransforms.Count; i++)
		{
			var (fp, fy) = _flechasTransforms[i];
			_mmFlechas.SetInstanceTransform(i, new Transform3D(Basis.FromEuler(new Vector3(0, fy, 0)), fp));
			_mmFlechas.SetInstanceColor(i, new Color(1.0f, 0.88f, 0.18f));
		}
		_raizEscena.AddChild(new MultiMeshInstance3D
		{
			Name = "FlechasRutaColisionMM",
			Multimesh = _mmFlechas,
			MaterialOverride = _matChevronMm,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 512.0f,
		});

		// 2. Portales ligeros intermedios (CP 1..4) y Arco Monumental 🏁 META FINAL
		for (int i = 0; i < _checkpoints.Count - 1; i++)
		{
			ConstruirPortalCheckpoint(_checkpoints[i], yawDir);
		}
		ConstruirArcoMetaGigante(_checkpoints[_checkpoints.Count - 1], yawDir);

		// 3. Obstáculos escalables a media altura (~0.88m..0.98m) — 1 sola malla pre-horneada por obstáculo!
		var rng = new Random(Guid.NewGuid().GetHashCode());
		int obsIdx = 0;
		for (float d = 14.0f; d < LongitudCorredorM - 12.0f; d += (float)(13.0 + rng.NextDouble() * 4.5))
		{
			float lat = (obsIdx % 2 == 0 ? 1.0f : -1.0f) * (float)(2.0 + rng.NextDouble() * 3.6);
			Vector3 p1 = baseStart + _dirCorredor * d + right * lat;
			ConstruirObstaculoEscalable(new Vector3(p1.X, _ySuelo, p1.Z), obsIdx % 4, (float)(rng.NextDouble() * Mathf.Tau));
			obsIdx++;
		}

		// 4. Tanques de gasolina explosivos al azar (individuales + clusters en cadena para máxima pirotecnia!)
		int tanqIdx = 0;
		for (float d = 16.0f; d < LongitudCorredorM - 4.0f; d += (float)(12.5 + rng.NextDouble() * 6.5))
		{
			float lat = (float)((rng.NextDouble() * 2.0 - 1.0) * 6.5);
			Vector3 pT = baseStart + _dirCorredor * d + right * lat;
			SpawnearTanqueGasolina(new Vector3(pT.X, _ySuelo, pT.Z), tanqIdx % 2, (float)(rng.NextDouble() * Mathf.Tau));
			// 45% de probabilidad de racimo explosivo (2do bidón a 4-6m -> reacción en cadena!)
			if (rng.NextDouble() < 0.45)
			{
				float lat2 = lat + (lat >= 0 ? -1.0f : 1.0f) * (float)(3.4 + rng.NextDouble() * 2.6);
				Vector3 pT2 = baseStart + _dirCorredor * (d + (float)(2.4 + rng.NextDouble() * 3.2)) + right * lat2;
				SpawnearTanqueGasolina(new Vector3(pT2.X, _ySuelo, pT2.Z), (tanqIdx + 1) % 2, (float)(rng.NextDouble() * Mathf.Tau));
			}
			tanqIdx++;
		}
	}

	private void SpawnearTanqueGasolina(Vector3 pos, int tipo, float yaw)
	{
		if (_raizEscena == null) return;
		int t = Math.Abs(tipo) % _mallasTanqueGas.Length;
		int id = _nextTanqueGasId++;

		var sb = new StaticBody3D
		{
			Name = $"TanqueGasColision_{id}",
			Position = new Vector3(pos.X, _ySuelo, pos.Z),
			Rotation = new Vector3(0.0f, yaw, 0.0f),
			CollisionLayer = 1,
			CollisionMask = 0,
		};
		sb.SetMeta("colision_gas_tank_id", id);
		_raizEscena.AddChild(sb);

		Vector3 tamCol = t == 0 ? new Vector3(1.12f, 1.48f, 1.12f) : new Vector3(1.66f, 1.42f, 1.08f);
		sb.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = tamCol },
			Position = new Vector3(0.0f, tamCol.Y * 0.5f, 0.0f),
		});
		sb.AddChild(new MeshInstance3D
		{
			Mesh = _mallasTanqueGas[t],
			MaterialOverride = _matTanqueGasVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		_tanquesGas.Add(new TanqueGasolinaInfo
		{
			Id = id,
			Nodo = sb,
			Pos = new Vector3(pos.X, _ySuelo, pos.Z),
			Explotado = false,
			IgnicionActiva = false,
			FuseTimer = 0.0f,
			CadenaNivel = 1,
			AcumChispa = 0.0f,
		});
	}

	public void NotificarImpactoTanqueGas(int tankId, Vector3 hitPos, bool porFuegoOChispa)
	{
		if (!Activa || Finalizada) return;
		for (int i = 0; i < _tanquesGas.Count; i++)
		{
			var t = _tanquesGas[i];
			if (t.Id != tankId || t.Explotado) continue;
			if (!porFuegoOChispa)
			{
				DetonarTanqueGas(t, cadenaNivel: Math.Max(1, t.CadenaNivel));
			}
			else if (!t.IgnicionActiva)
			{
				t.IgnicionActiva = true;
				t.FuseTimer = 0.10f;
				t.CadenaNivel = Math.Max(1, t.CadenaNivel);
				CrearChispaFuegoNpc(hitPos, intensivo: true);
			}
			return;
		}
	}

	public void VerificarChispasMotosierraEnTanques(Vector3 origen, Vector3 dir)
	{
		if (!Activa || Finalizada) return;
		Vector3 d = new Vector3(dir.X, 0.0f, dir.Z);
		if (d.LengthSquared() < 0.001f) d = -_jugador.GlobalTransform.Basis.Z;
		d = d.Normalized();

		// Lluvia continua de chispas desde la punta de la espada (crece salvajemente con la demencia MK-1..MK-4!)
		EmitirChispasMotosierraDemencia(d, enCorte: false);

		if (_tanquesGas.Count == 0) return;
		float alcanceTanque = (NivelArma switch { 4 => 6.8f, 3 => 5.6f, 2 => 4.5f, _ => 3.65f }) * Mathf.Lerp(0.75f, 1.0f, PotenciaArma);
		for (int i = 0; i < _tanquesGas.Count; i++)
		{
			var t = _tanquesGas[i];
			if (t.Explotado) continue;
			Vector3 toT = t.Pos - origen;
			Vector3 flat = new Vector3(toT.X, 0.0f, toT.Z);
			float dist = flat.Length();
			if (dist <= alcanceTanque && (dist < 1.2f || (flat / dist).Dot(d) >= 0.20f))
			{
				if (_cooldownChispaSierra <= 0.0f)
				{
					_cooldownChispaSierra = 0.10f;
					CrearChispaFuegoNpc(t.Pos + Vector3.Up * 0.9f, intensivo: true);
				}
				NotificarImpactoTanqueGas(t.Id, t.Pos + Vector3.Up * 0.85f, porFuegoOChispa: true);
			}
		}
	}

	private void EmitirChispasMotosierraDemencia(Vector3 dirFwd, bool enCorte)
	{
		var g = _mundo?.Gestor;
		if (g == null || _jugador == null) return;
		Vector3 punta = _jugador.ObtenerPuntaSierraColision();
		int baseChispas = NivelArma switch { 4 => (_esMovil ? 6 : 11), 3 => (_esMovil ? 4 : 8), 2 => (_esMovil ? 3 : 5), _ => (_esMovil ? 1 : 2) };
		if (enCorte) baseChispas += _esMovil ? 2 : 4;
		int cant = Mathf.Max(1, Mathf.RoundToInt(baseChispas * Mathf.Lerp(0.35f, 1.0f, PotenciaArma)));

		for (int k = 0; k < cant; k++)
		{
			Vector3 vel = (-dirFwd * (float)GD.RandRange(1.2, 4.4))
				+ new Vector3((float)GD.RandRange(-3.8, 3.8), (float)GD.RandRange(1.4, 5.6 + NivelArma * 0.8f), (float)GD.RandRange(-3.8, 3.8));
			Color col = NivelArma >= 4
				? (k % 3 == 0 ? Colors.White : (k % 3 == 1 ? new Color(1.0f, 0.26f, 0.88f, 0.96f) : new Color(1.0f, 0.92f, 0.20f, 0.98f)))
				: (k % 2 == 0 ? new Color(1.0f, 0.94f, 0.36f, 0.98f) : new Color(1.0f, 0.54f, 0.10f, 0.96f));
			g.CrearPuffVfx(punta - dirFwd * (float)GD.RandRange(0.0, 0.65), vel, 0.08f + NivelArma * 0.025f, 0.30f + NivelArma * 0.09f, (float)GD.RandRange(0.18, 0.36), col, true);
		}
	}

	private void DetonarTanqueGas(TanqueGasolinaInfo t, int cadenaNivel)
	{
		if (t == null || t.Explotado) return;
		t.Explotado = true;
		t.IgnicionActiva = false;
		_totalTanquesExplotados++;
		Vector3 pos = t.Pos + Vector3.Up * 0.80f;
		if (t.Nodo != null && IsInstanceValid(t.Nodo))
		{
			t.Nodo.QueueFree();
			t.Nodo = null;
		}

		// 1. Pirotecnia visual masiva (onda expansiva + flash + bola de fuego multinivel + fuente de chispas doradas!)
		var g = _mundo?.Gestor;
		if (g != null)
		{
			g.CrearOndaChoqueHorizontal(t.Pos + Vector3.Up * 0.15f, 10.5f + cadenaNivel * 1.4f, 0.44f);
			g.CrearFlashLuzTemporal(pos + Vector3.Up * 0.6f, 26.0f, 14.0f, 0.34f);

			// Núcleo blanco-incandescente + bola de fuego + nube de humo + chispas pirotécnicas disparadas al cielo
			g.CrearPuffVfx(pos, Vector3.Up * 3.8f, 0.95f, 4.8f, 0.34f, new Color(1.00f, 0.96f, 0.72f, 0.98f), true);
			g.CrearPuffVfx(pos + Vector3.Up * 0.5f, Vector3.Up * 5.2f, 1.15f, 5.8f, 0.52f, new Color(1.00f, 0.46f, 0.08f, 0.96f), true);
			g.CrearPuffVfx(pos + Vector3.Up * 1.2f, Vector3.Up * 6.4f, 1.05f, 6.2f, 0.78f, new Color(0.92f, 0.16f, 0.05f, 0.88f), true);
			g.CrearPuffVfx(pos + Vector3.Up * 2.0f, Vector3.Up * 4.5f, 1.35f, 6.8f, 1.15f, new Color(0.14f, 0.12f, 0.12f, 0.72f), false);

			int nChispas = _esMovil ? 8 : 16;
			for (int k = 0; k < nChispas; k++)
			{
				float ang = (k / (float)nChispas) * Mathf.Tau + (float)GD.RandRange(-0.25, 0.25);
				float velH = (float)GD.RandRange(4.8, 12.5);
				float velY = (float)GD.RandRange(4.2, 11.8);
				Vector3 velC = new Vector3(Mathf.Cos(ang) * velH, velY, Mathf.Sin(ang) * velH);
				Color colC = (k % 3 == 0)
					? new Color(1.00f, 0.94f, 0.34f, 0.98f)
					: (k % 3 == 1 ? new Color(1.00f, 0.52f, 0.10f, 0.96f) : new Color(1.00f, 0.22f, 0.06f, 0.94f));
				g.CrearPuffVfx(pos + new Vector3(Mathf.Cos(ang) * 0.6f, 0.2f, Mathf.Sin(ang) * 0.6f), velC, 0.18f, 0.72f, (float)GD.RandRange(0.42, 0.78), colC, true);
			}

			// 2. Sonido cinematográfico en doble capa (ElevenLabs pyrotechnics + sub-bass del motor!)
			_alternarExp = !_alternarExp;
			AudioStream clipExp = (cadenaNivel >= 2 && _sfxExplosionCadena != null) ? _sfxExplosionCadena : _sfxExplosionGas;
			if (clipExp != null)
			{
				ReproducirClip(_alternarExp ? _chExpA : _chExpB, clipExp, (float)GD.RandRange(0.92, 1.08));
			}
			g.Audio?.ReproducirExplosion(1.0f, 1.25f + Mathf.Min(0.6f, cadenaNivel * 0.18f));
			if (cadenaNivel >= 2)
			{
				g.Audio?.ReproducirExplosionAr(1.95f);
			}
		}

		// Sacudida épica y destello de calor (el jugador NO muere por su propia pirotecnia en Colisión AR!)
		_flashExplosion = Mathf.Min(1.0f, _flashExplosion + 0.65f);
		_jugador?.AplicarSacudida(Mathf.Min(0.44f, 0.22f + cadenaNivel * 0.07f));

		// 3. Vaporizar y mandar a volar a todos los NPCs cercanos (radio 9.8m)
		const float radioBlast = 9.8f;
		int volados = 0;
		for (int i = 0; i < _horda.Count; i++)
		{
			var npc = _horda[i];
			if (npc == null || npc.Muerto || !IsInstanceValid(npc)) continue;
			float dist = npc.GlobalPosition.DistanceTo(t.Pos);
			if (dist > radioBlast) continue;
			float falloff = Mathf.Clamp(1.0f - (dist / radioBlast) * 0.65f, 0.35f, 1.0f);
			float dano = 560.0f * falloff;
			float fuerza = Mathf.Lerp(15.5f, 8.5f, dist / radioBlast);
			if (npc.RecibirExplosion(dano, t.Pos, fuerza)) volados++;
		}

		// 4. Reacción en cadena sobre otros tanques cercanos (11.8m)
		for (int i = 0; i < _tanquesGas.Count; i++)
		{
			var otro = _tanquesGas[i];
			if (otro.Explotado || otro.IgnicionActiva) continue;
			if (otro.Pos.DistanceTo(t.Pos) <= 11.8f)
			{
				otro.IgnicionActiva = true;
				otro.FuseTimer = (float)GD.RandRange(0.16, 0.30);
				otro.CadenaNivel = cadenaNivel + 1;
				CrearChispaFuegoNpc(otro.Pos + Vector3.Up * 0.9f, intensivo: true);
			}
		}

		// 5. Puntos jackpot pirotécnicos + subidón masivo de DEMENCIA + alivio total de asfixia!
		int bonoPiro = 280 + volados * 110 + (cadenaNivel > 1 ? cadenaNivel * 240 : 0);
		PuntosTotales += bonoPiro;
		SumarDemencia(bonoPiro * 0.95f);
		PresionAsfixia = Mathf.Max(0.0f, PresionAsfixia - 34.0f);
		PotenciaArma = Mathf.Min(1.0f, PotenciaArma + 0.35f);
		string subPiro = cadenaNivel >= 2
			? $"🔥 ¡CADENA ×{cadenaNivel}! ({volados} VOLADOS)"
			: (volados > 0 ? $"💥 ¡PIROTECNIA! ({volados} VOLADOS)" : "💥 ¡TANQUE DETONADO!");
		Color colPiro = cadenaNivel >= 2 ? new Color(1.0f, 0.28f, 0.08f) : new Color(1.0f, 0.72f, 0.12f);
		AgregarPopupPuntos($"+{bonoPiro}", subPiro, pos + Vector3.Up * 1.4f, false, colPiro, esNegativo: false, esJackpot: true, escala: cadenaNivel >= 2 ? 1.85f : 1.58f);
		ReproducirSonidoPuntos(bonoPiro);
		if (cadenaNivel >= 2)
		{
			MostrarBanner($"🔥💥 ¡REACCIÓN EN CADENA ×{cadenaNivel} — PIROTECNIA TOTAL!", new Color(1.0f, 0.56f, 0.12f), 2.2f);
		}
	}

	public void CrearChispaFuegoNpc(Vector3 pos, bool intensivo)
	{
		var g = _mundo?.Gestor;
		if (g == null) return;
		int cant = intensivo ? (_esMovil ? 3 : 6) : 1;
		for (int i = 0; i < cant; i++)
		{
			Vector3 vel = new Vector3((float)GD.RandRange(-1.8, 1.8), (float)GD.RandRange(1.6, 4.4), (float)GD.RandRange(-1.8, 1.8));
			Color col = (i % 2 == 0)
				? new Color(1.0f, 0.62f, 0.10f, 0.94f)
				: new Color(1.0f, 0.28f, 0.05f, 0.88f);
			g.CrearPuffVfx(pos, vel, intensivo ? 0.20f : 0.14f, intensivo ? 0.78f : 0.52f, intensivo ? 0.34f : 0.24f, col, true);
		}
	}

	public bool ProcesarLlamaradaHorda(Vector3 origen, Vector3 dir)
	{
		if (!Activa || Finalizada || _jugador == null) return false;
		Vector3 d = new Vector3(dir.X, 0.0f, dir.Z);
		if (d.LengthSquared() < 0.001f) d = -_jugador.GlobalTransform.Basis.Z;
		d = d.Normalized();

		float escPot = Mathf.Clamp(PotenciaArma, 0.35f, 1.0f);
		float alcance = (NivelArma switch { 4 => 27.0f, 3 => 23.0f, 2 => 19.5f, _ => 16.0f }) * Mathf.Lerp(0.68f, 1.0f, escPot);
		int maxObj = NivelArma switch { 4 => 10, 3 => 8, 2 => 7, _ => 5 };
		int quemados = 0;

		// 1. Prender y achicharrar a todos los NPCs en el cono frontal de llamas!
		for (int i = 0; i < _horda.Count && quemados < maxObj; i++)
		{
			var npc = _horda[i];
			if (npc == null || npc.Muerto || !IsInstanceValid(npc)) continue;
			Vector3 toNpc = npc.GlobalPosition - origen;
			if (Mathf.Abs(toNpc.Y) > 2.8f) continue;
			Vector3 flat = new Vector3(toNpc.X, 0.0f, toNpc.Z);
			float dist = flat.Length();
			if (dist > alcance) continue;
			if (dist > 0.8f && (flat / dist).Dot(d) < 0.72f) continue;

			Vector3 hitP = npc.GlobalPosition + Vector3.Up * (1.0f * npc.EscalaBase);
			npc.RecibirFuego(28.0f, hitP, d);
			quemados++;
		}

		// 2. Detonar instantáneamente cualquier tanque de gasolina tocado por las llamas!
		for (int i = 0; i < _tanquesGas.Count; i++)
		{
			var t = _tanquesGas[i];
			if (t.Explotado) continue;
			Vector3 flat = new Vector3(t.Pos.X - origen.X, 0.0f, t.Pos.Z - origen.Z);
			float dist = flat.Length();
			if (dist <= alcance + 1.4f && (dist < 2.6f || (flat / dist).Dot(d) >= 0.70f))
			{
				NotificarImpactoTanqueGas(t.Id, t.Pos + Vector3.Up * 0.8f, porFuegoOChispa: true);
			}
		}

		return quemados > 0;
	}

	private void ConstruirFlecha3dFlotante()
	{
		_flecha3dFlotante = new Node3D { Name = "Flecha3dGuiaJugador" };
		_raizEscena.AddChild(_flecha3dFlotante);
		_flecha3dFlotante.AddChild(new MeshInstance3D
		{
			Mesh = _meshChevron,
			Scale = new Vector3(0.45f, 0.55f, 0.45f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.24f, 1.0f, 0.52f),
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ConstruirPortalCheckpoint(Vector3 pos, float yaw)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		Color c = new Color(0.18f, 1.0f, 0.72f);
		AddBoxV(st, new Vector3(-3.0f, 2.2f, 0.0f), new Vector3(0.32f, 4.4f, 0.32f), c);
		AddBoxV(st, new Vector3( 3.0f, 2.2f, 0.0f), new Vector3(0.32f, 4.4f, 0.32f), c);
		AddBoxV(st, new Vector3( 0.0f, 4.4f, 0.0f), new Vector3(6.3f,  0.36f, 0.36f), c);
		_raizEscena.AddChild(new MeshInstance3D
		{
			Mesh = st.Commit(),
			Position = pos,
			Rotation = new Vector3(0.0f, yaw, 0.0f),
			MaterialOverride = _matChevronMm,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ConstruirArcoMetaGigante(Vector3 pos, float yaw)
	{
		_arcoMeta = new Node3D { Name = "ArcoMetaColisionAr", Position = pos, Rotation = new Vector3(0.0f, yaw, 0.0f) };
		_raizEscena.AddChild(_arcoMeta);

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		Color oro = new Color(1.0f, 0.86f, 0.14f);
		Color rojo = new Color(1.0f, 0.18f, 0.42f);
		AddBoxV(st, new Vector3(-3.4f, 2.9f, 0.0f), new Vector3(0.55f, 5.8f, 0.55f), oro);
		AddBoxV(st, new Vector3( 3.4f, 2.9f, 0.0f), new Vector3(0.55f, 5.8f, 0.55f), oro);
		AddBoxV(st, new Vector3( 0.0f, 5.85f, 0.0f), new Vector3(7.4f, 0.85f, 0.55f), rojo);
		_arcoMeta.AddChild(new MeshInstance3D
		{
			Mesh = st.Commit(),
			MaterialOverride = _matChevronMm,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_arcoMeta.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.85f, BottomRadius = 2.1f, Height = 62.0f, RadialSegments = 10 },
			Position = new Vector3(0.0f, 31.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.82f, 0.16f, 0.24f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ConstruirObstaculoEscalable(Vector3 pos, int tipo, float yaw)
	{
		int t = Math.Abs(tipo) % 4;
		Vector3 tamCol = t switch
		{
			0 => new Vector3(2.35f, 0.92f, 1.95f),
			1 => new Vector3(2.85f, 0.88f, 1.35f),
			2 => new Vector3(1.85f, 0.98f, 1.85f),
			_ => new Vector3(2.60f, 0.90f, 1.75f),
		};

		var sb = new StaticBody3D
		{
			Position = pos,
			Rotation = new Vector3(0.0f, yaw, 0.0f),
			CollisionLayer = 1,
			CollisionMask = 0,
		};
		_raizEscena.AddChild(sb);
		sb.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = tamCol },
			Position = new Vector3(0.0f, tamCol.Y * 0.5f, 0.0f),
		});
		sb.AddChild(new MeshInstance3D
		{
			Mesh = _mallasObstaculos[t],
			MaterialOverride = _matObsVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		float radAprox = Mathf.Max(tamCol.X, tamCol.Z) * 0.52f;
		_obstaculosInfo.Add((pos, radAprox));
	}

	private Vector3 ObtenerDireccionAvanceJugador()
	{
		if (_jugador == null) return _dirCorredor;
		Vector3 velH = new Vector3(_jugador.Velocity.X, 0.0f, _jugador.Velocity.Z);
		if (velH.LengthSquared() > 2.25f) return velH.Normalized();
		Vector3 camFwd = -_jugador.GlobalTransform.Basis.Z;
		camFwd.Y = 0.0f;
		if (camFwd.LengthSquared() > 0.01f) return camFwd.Normalized();
		return _dirCorredor;
	}

	private void SpawnearUnNpcHorda(float distMin, float distMax, bool usarFrenteJugador)
	{
		if (_jugador == null || _raizEscena == null) return;

		Vector3 fwd = usarFrenteJugador ? -_jugador.GlobalTransform.Basis.Z : ObtenerDireccionAvanceJugador();
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.001f) fwd = _dirCorredor;
		fwd = fwd.Normalized();
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);

		Vector3 pos;
		if (GD.Randf() < 0.92f)
		{
			// 92% frente a ti en 5 carriles amplios con buen espaciado -> océano constante viniendo de frente (incluso junto a la META!)
			float[] carriles = { -10.5f, -5.6f, 0.0f, 5.6f, 10.5f };
			float lat = carriles[_carrilSpawnIdx % carriles.Length] + (float)GD.RandRange(-1.75, 1.75);
			_carrilSpawnIdx++;
			float distFwd = (float)GD.RandRange(distMin, distMax);
			pos = _jugador.GlobalPosition + fwd * distFwd + right * lat;
		}
		else
		{
			// 8% flanqueo medio lateral (nunca por la espalda ciega)
			float angLat = (GD.Randf() < 0.5f ? -1.0f : 1.0f) * (float)GD.RandRange(0.78, 1.18);
			float dist = (float)GD.RandRange(distMin, distMax * 0.85f);
			pos = _jugador.GlobalPosition + fwd.Rotated(Vector3.Up, angLat) * dist;
		}

		float progreso = Mathf.Clamp(_tiempoPartida / 75.0f, 0.0f, 1.0f);
		float r = GD.Randf();
		ColisionArNpc.ArquetipoHorda arq;
		if (r < Mathf.Lerp(0.08f, 0.16f, progreso)) arq = ColisionArNpc.ArquetipoHorda.GiganteChoque;
		else if (r < Mathf.Lerp(0.24f, 0.36f, progreso)) arq = ColisionArNpc.ArquetipoHorda.FornidoFurioso;
		else if (r < 0.48f) arq = ColisionArNpc.ArquetipoHorda.VelocistaLoco;
		else if (r < 0.76f) arq = ColisionArNpc.ArquetipoHorda.MasaDensa;
		else arq = ColisionArNpc.ArquetipoHorda.CorredorDesesperado;

		float multDif = 1.0f + progreso * 0.45f;
		var npc = new ColisionArNpc();
		_raizEscena.AddChild(npc);
		npc.Inicializar(arq, new Vector3(pos.X, _ySuelo, pos.Z), _ySuelo, _jugador, this, _horda, _obstaculosInfo, multDif);
		_horda.Add(npc);
	}

	public void CrearChorroSangre(Vector3 pos, Vector3 dirImpacto, int gotas, bool crearCharco)
	{
		if (_mundo?.Gestor == null) return;
		Vector3 d = dirImpacto.LengthSquared() > 0.001f ? dirImpacto.Normalized() : Vector3.Up;
		int cant = _esMovil ? Mathf.Min(gotas, 5) : gotas;

		for (int i = 0; i < cant; i++)
		{
			Vector3 disp = new Vector3((float)GD.RandRange(-1.3, 1.3), (float)GD.RandRange(0.2, 2.0), (float)GD.RandRange(-1.3, 1.3));
			Vector3 vel = d * (float)GD.RandRange(1.8, 4.6) + disp;
			float rIni = (float)GD.RandRange(0.12, 0.24);
			float rFin = (float)GD.RandRange(0.46, 0.88);
			float dur = (float)GD.RandRange(0.22, 0.42);
			Color colSangre = (i % 2 == 0)
				? new Color(0.68f, 0.02f, 0.03f, 0.96f)
				: new Color(0.92f, 0.05f, 0.06f, 0.94f);
			_mundo.Gestor.CrearPuffVfx(pos + disp * 0.06f, vel, rIni, rFin, dur, colSangre, false);
		}

		// Pintar en el ring-buffer MultiMesh (CERO allocaciones / CERO QueueFree / 1 solo draw call!)
		if (crearCharco && _mmCharcos != null)
		{
			float radio = (float)GD.RandRange(0.60, 1.30);
			Transform3D tf = new Transform3D(Basis.Identity.Scaled(new Vector3(radio, 1.0f, radio)), new Vector3(pos.X, _ySuelo + 0.018f, pos.Z));
			_mmCharcos.SetInstanceTransform(_idxCharcoRing, tf);
			_idxCharcoRing = (_idxCharcoRing + 1) % MaxCharcosSangre;
		}
	}

	public bool ProcesarBarridoMotosierraHorda(Vector3 origen, Vector3 dir)
	{
		if (!Activa || Finalizada) return false;
		Vector3 d = new Vector3(dir.X, 0.0f, dir.Z);
		if (d.LengthSquared() < 0.001f) d = -_jugador.GlobalTransform.Basis.Z;
		d = d.Normalized();

		float escPotS = Mathf.Clamp(PotenciaArma, 0.35f, 1.0f);
		float alcance = (NivelArma switch { 4 => 6.6f, 3 => 5.4f, 2 => 4.3f, _ => 3.2f }) * Mathf.Lerp(0.75f, 1.0f, escPotS);
		int maxObj = NivelArma switch { 4 => 6, 3 => 5, 2 => 3, _ => 2 };
		int golpeados = 0;

		for (int i = 0; i < _horda.Count && golpeados < maxObj; i++)
		{
			var npc = _horda[i];
			if (npc == null || npc.Muerto || !IsInstanceValid(npc)) continue;
			Vector3 toNpc = npc.GlobalPosition - origen;
			if (Mathf.Abs(toNpc.Y) > 2.2f) continue;
			Vector3 flat = new Vector3(toNpc.X, 0.0f, toNpc.Z);
			float dist = flat.Length();
			if (dist > alcance) continue;
			if (dist > 0.35f && (flat / dist).Dot(d) < 0.28f) continue;

			Vector3 hitP = npc.GlobalPosition + Vector3.Up * (0.95f * npc.EscalaBase);
			npc.RecibirDano(62.0f, hitP, d, esSierra: true);
			golpeados++;
		}

		if (golpeados > 0)
		{
			EmitirChispasMotosierraDemencia(d, enCorte: true);
		}
		if (golpeados > 0 && _cooldownDesgarro <= 0.0f)
		{
			_cooldownDesgarro = 0.28f;
			ReproducirClip(_chGore, _sfxDesgarro, (float)GD.RandRange(0.92, 1.14));
		}
		return golpeados > 0;
	}

	public void NotificarImpactoNpc(Vector3 hitPos, int pts, bool esSierra, bool esFuego = false)
	{
		if (!Activa || Finalizada) return;
		int bonus = Mathf.Max(10, pts);
		PuntosTotales += bonus;
		SumarDemencia(bonus * 1.15f);
		PresionAsfixia = Mathf.Max(0.0f, PresionAsfixia - (esSierra ? 3.5f : (esFuego ? 2.4f : 1.5f)));
		PotenciaArma = Mathf.Min(1.0f, PotenciaArma + 0.035f);

		Color col = esFuego ? new Color(1.0f, 0.42f, 0.10f) : (esSierra ? new Color(1.0f, 0.62f, 0.14f) : new Color(0.24f, 0.96f, 1.0f));
		string etq = esFuego ? "🔥 ARDE!" : (esSierra ? "CORTE!" : "");
		AgregarPopupPuntos($"+{bonus}", etq, hitPos, false, col, esNegativo: false, esJackpot: false, escala: (esSierra || esFuego) ? 1.15f : 0.92f);
		ReproducirSonidoPuntos(bonus);
		if (esSierra && _cooldownDesgarro <= 0.0f)
		{
			_cooldownDesgarro = 0.30f;
			ReproducirClip(_chGore, _sfxDesgarro, (float)GD.RandRange(0.90, 1.15));
		}
	}

	public void NotificarMuerteNpc(ColisionArNpc npc, Vector3 hitPos, bool esSierra, bool esFuegoOExplosion = false)
	{
		if (!Activa || Finalizada) return;
		BajasTotales++;
		RachaBajas++;
		if (RachaBajas > MejorRacha) MejorRacha = RachaBajas;
		_tiempoSinBaja = 0.0f;

		PresionAsfixia = Mathf.Max(0.0f, PresionAsfixia - (esSierra || esFuegoOExplosion ? 14.0f : 9.5f));
		PotenciaArma = Mathf.Min(1.0f, PotenciaArma + 0.14f);

		float multRacha = 1.0f + Mathf.Min(1.5f, RachaBajas * 0.08f);
		int pts = Mathf.RoundToInt(npc.PuntosBaja * multRacha * (esSierra || esFuegoOExplosion ? 1.25f : 1.0f));
		PuntosTotales += pts;
		SumarDemencia(pts * 1.05f);

		bool esJackpot = pts >= 350 || npc.Arquetipo == ColisionArNpc.ArquetipoHorda.GiganteChoque;
		Color colPts = esFuegoOExplosion
			? new Color(1.0f, 0.44f, 0.10f)
			: (esJackpot
				? new Color(1.0f, 0.22f, 0.88f)
				: (pts >= 220 ? new Color(1.0f, 0.86f, 0.16f) : new Color(0.26f, 1.0f, 0.44f)));
		string sub = npc.Arquetipo == ColisionArNpc.ArquetipoHorda.GiganteChoque
			? (esFuegoOExplosion ? "🔥 GIGANTE INCINERADO!" : (esSierra ? "☠ GIGANTE DESPEDAZADO!" : "☠ GIGANTE CAÍDO!"))
			: (esFuegoOExplosion ? $"🔥 INCINERADO ×{RachaBajas}" : (esSierra ? $"🩸 MASACRE ×{RachaBajas}" : (RachaBajas >= 5 ? $"🔥 RACHA ×{RachaBajas}" : "")));

		AgregarPopupPuntos($"+{pts}", sub, hitPos + Vector3.Up * 0.4f, false, colPts, esNegativo: false, esJackpot: esJackpot, escala: esJackpot ? 1.62f : 1.28f);
		ReproducirSonidoPuntos(pts);

		if (_cooldownGritoMuerte <= 0.0f)
		{
			_cooldownGritoMuerte = 0.42f;
			var clipG = (GD.Randi() % 2 == 0) ? _sfxGritoMujer : _sfxGritoHombre;
			_alternarGrito = !_alternarGrito;
			ReproducirClip(_alternarGrito ? _chGritoA : _chGritoB, clipG, (float)GD.RandRange(0.88, 1.16));
		}
		if (_cooldownDesgarro <= 0.0f)
		{
			_cooldownDesgarro = 0.26f;
			ReproducirClip(_chGore, _sfxDesgarro, (float)GD.RandRange(0.88, 1.14));
		}

		EvaluarEvolucionArmas();
	}

	private void SumarDemencia(float cantidad)
	{
		_tiempoSinBaja = 0.0f;
		PuntosDemencia = Mathf.Clamp(PuntosDemencia + cantidad, 0.0f, 3600.0f);
		EvaluarEvolucionArmas();
	}

	private void EvaluarEvolucionArmas()
	{
		int nuevoNivel = PuntosDemencia >= 2600.0f ? 4 : (PuntosDemencia >= 1450.0f ? 3 : (PuntosDemencia >= 550.0f ? 2 : 1));
		if (nuevoNivel > NivelArma)
		{
			NivelArma = nuevoNivel;
			_flashUpgrade = 0.85f;
			ReproducirClip(_chUpgrade, _sfxUpgrade, 1.0f + (NivelArma - 2) * 0.08f);
			string nom = NivelArma switch
			{
				4 => "⚡ DEMENCIA MK-IV: ¡CAÑÓN GIGANTE · SIERRA LARGA · LLAMAS PLASMA ARCOÍRIS!",
				3 => "🔥 DEMENCIA MK-III: ¡RIFLE TRUENO · SIERRA ENORME · INFERNO MAGENTA!",
				_ => "⭐ DEMENCIA MK-II: ¡CAÑÓN EXTENDIDO · MÁS CHISPAS · LLAMAS CIAN!",
			};
			MostrarBanner(nom, new Color(1.0f, 0.88f, 0.20f), 3.0f);
			int bonoEvo = NivelArma * 250;
			PuntosTotales += bonoEvo;
			AgregarPopupPuntos($"+{bonoEvo}", $"DEMENCIA MK-{NivelArma}!", Vector3.Zero, true, new Color(1.0f, 0.90f, 0.18f), esNegativo: false, esJackpot: true, escala: 1.72f);
		}
		else if (nuevoNivel < NivelArma)
		{
			NivelArma = nuevoNivel;
			ReproducirClip(_chPuntosB, _sfxPtsResta, 0.92f);
			MostrarBanner($"⚠ RACHA DE DEMENCIA MERMANDO — ARMAS BAJAN A MK-{NivelArma}", new Color(1.0f, 0.30f, 0.22f), 2.1f);
		}
	}

	private void AplicarPenalizacionPuntos(int cantidad, string motivo)
	{
		int resta = Mathf.Max(15, cantidad);
		PuntosTotales = Mathf.Max(0, PuntosTotales - resta);
		AgregarPopupPuntos($"-{resta}", motivo, Vector3.Zero, true, new Color(1.0f, 0.18f, 0.22f), esNegativo: true, esJackpot: false, escala: 1.38f);
		ReproducirSonidoPuntos(-resta);
	}

	private void AgregarPopupPuntos(string texto, string subTexto, Vector3 posMundo, bool ancladoPantalla, Color col, bool esNegativo, bool esJackpot, float escala)
	{
		Vector2 sz = _overlayAnimado?.Size ?? new Vector2(1280, 720);
		Vector2 basePant = new Vector2(
			sz.X * (float)GD.RandRange(0.36, 0.64),
			sz.Y * (esNegativo ? (float)GD.RandRange(0.34, 0.44) : (float)GD.RandRange(0.28, 0.42)));

		_popups.Add(new PopupPuntosAnimado
		{
			Texto = texto,
			SubTexto = subTexto,
			PosMundo = posMundo,
			AncladoPantalla = ancladoPantalla,
			PosPantallaBase = basePant,
			Deriva = new Vector2((float)GD.RandRange(-48.0, 48.0), esNegativo ? 42.0f : (float)GD.RandRange(-110.0, -74.0)),
			ColorPrincipal = col,
			ColorBrillo = esNegativo ? new Color(1.0f, 0.55f, 0.15f) : Colors.White,
			Edad = 0.0f,
			Duracion = esJackpot ? 1.40f : 1.00f,
			EscalaObjetivo = escala,
			TiltRad = (float)GD.RandRange(-0.14, 0.14),
			EsNegativo = esNegativo,
			EsJackpot = esJackpot,
		});
		if (_popups.Count > 18) _popups.RemoveAt(0);
	}

	private void ReproducirSonidoPuntos(int delta)
	{
		if (delta < 0)
		{
			ReproducirClip(_chPuntosB, _sfxPtsResta, (float)GD.RandRange(0.94, 1.06));
			return;
		}
		if (_cooldownSfxPuntos > 0.0f && delta < 100) return;
		_cooldownSfxPuntos = 0.09f;

		AudioStream clip;
		float pitch;
		if (delta >= 350) { clip = _sfxPtsGrande; pitch = (float)GD.RandRange(0.98, 1.12); }
		else if (delta >= 100) { clip = _sfxPtsMed; pitch = Mathf.Clamp(0.96f + RachaBajas * 0.015f, 0.96f, 1.24f); }
		else { clip = _sfxPtsPeq; pitch = Mathf.Clamp(0.95f + RachaBajas * 0.02f, 0.95f, 1.32f); }
		_alternarPuntos = !_alternarPuntos;
		ReproducirClip(_alternarPuntos ? _chPuntosA : _chPuntosB, clip, pitch);
	}

	private void ReproducirGritoMultitud()
	{
		_alternarMult = !_alternarMult;
		ReproducirClip(_alternarMult ? _chMult1 : _chMult2, _alternarMult ? _sfxGritoMult1 : _sfxGritoMult2, (float)GD.RandRange(0.92, 1.08));
	}

	private static void ReproducirClip(AudioStreamPlayer ch, AudioStream clip, float pitch)
	{
		if (ch == null || clip == null || !IsInstanceValid(ch)) return;
		ch.Stream = clip;
		ch.PitchScale = Mathf.Clamp(pitch, 0.70f, 1.45f);
		ch.Play();
	}

	private void MostrarBanner(string txt, Color col, float dur)
	{
		_bannerCentral = txt;
		_bannerColor = col;
		_bannerTimer = dur;
	}

	private void TerminarPartida(bool victoria, string motivo)
	{
		if (Finalizada) return;
		Finalizada = true;
		DetenerCanalesAudio();

		if (victoria)
		{
			PuntosTotales += 1500;
			ReproducirClip(_chUpgrade, _sfxPtsGrande, 1.0f);
		}
		else
		{
			ReproducirClip(_chAplast, _sfxPtsResta, 0.88f);
		}

		if (_lblFinalTitulo != null)
		{
			_lblFinalTitulo.Text = victoria ? "🏆 ¡ATRAVESASTE LA COLISIÓN!" : "💀 APLASTADO POR LA MULTITUD";
			_lblFinalTitulo.AddThemeColorOverride("font_color", victoria ? new Color(1.0f, 0.88f, 0.22f) : new Color(1.0f, 0.26f, 0.30f));
		}
		if (_lblFinalDetalle != null)
		{
			int min = (int)(_tiempoPartida / 60.0f);
			int seg = (int)(_tiempoPartida % 60.0f);
			_lblFinalDetalle.Text = $"{motivo}\n\nPuntaje Final: {PuntosTotales:N0} pts\nBajas: {BajasTotales}  ·  Tanques Volados: {_totalTanquesExplotados}  ·  Mejor Racha: ×{MejorRacha}  ·  Arma: MK-{NivelArma}\nTiempo: {min:D2}:{seg:D2}";
		}
		if (_panelFinal != null) _panelFinal.Visible = true;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
		_overlayAnimado?.QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Activa) return;
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
		_relojAnim += dt;
		if (_cooldownGritoMuerte > 0.0f) _cooldownGritoMuerte -= dt;
		if (_cooldownGritoMultitud > 0.0f) _cooldownGritoMultitud -= dt;
		if (_cooldownSfxPuntos > 0.0f) _cooldownSfxPuntos -= dt;
		if (_cooldownSfxAplastamiento > 0.0f) _cooldownSfxAplastamiento -= dt;
		if (_cooldownDesgarro > 0.0f) _cooldownDesgarro -= dt;
		if (_cooldownChispaSierra > 0.0f) _cooldownChispaSierra -= dt;
		if (_bannerTimer > 0.0f) _bannerTimer -= dt;
		if (_flashUpgrade > 0.0f) _flashUpgrade = Mathf.Max(0.0f, _flashUpgrade - dt * 1.4f);
		if (_flashExplosion > 0.0f) _flashExplosion = Mathf.Max(0.0f, _flashExplosion - dt * 2.4f);

		Vector2 szNow = GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;
		if (szNow.DistanceSquaredTo(_ultVpArmas) > 4.0f) ActualizarLayoutArmasColision();

		for (int i = _popups.Count - 1; i >= 0; i--)
		{
			_popups[i].Edad += dt;
			if (_popups[i].Edad >= _popups[i].Duracion) _popups.RemoveAt(i);
		}

		if (Finalizada || _jugador == null || !IsInstanceValid(_jugador)) return;

		// 0. Mantener sincronía exacta con el suelo físico plano global de ModoArManager
		if (_arManager != null) _ySuelo = _arManager.AlturaSueloAr;
		if (_jugador.GlobalPosition.Y < _ySuelo - 0.12f)
		{
			_jugador.GlobalPosition = new Vector3(_jugador.GlobalPosition.X, _ySuelo + 0.04f, _jugador.GlobalPosition.Z);
			_jugador.Velocity = new Vector3(_jugador.Velocity.X, Mathf.Max(0.0f, _jugador.Velocity.Y), _jugador.Velocity.Z);
		}

		// 1. Detectar arranque en cualquier dirección elegida por el usuario
		Vector3 deltaInicio = _jugador.GlobalPosition - _origenJugador;
		deltaInicio.Y = 0.0f;
		if (!EstampidaDesatada && (deltaInicio.Length() > 0.45f || new Vector2(_jugador.Velocity.X, _jugador.Velocity.Z).Length() > 2.2f))
		{
			EstampidaDesatada = true;
			Vector3 dirArranque = new Vector3(_jugador.Velocity.X, 0.0f, _jugador.Velocity.Z);
			if (dirArranque.LengthSquared() < 0.25f) dirArranque = deltaInicio;
			if (dirArranque.LengthSquared() < 0.05f) dirArranque = -_jugador.GlobalTransform.Basis.Z;
			ConstruirCorredorYObsDesdeDireccion(dirArranque);
			MostrarBanner("🔥 ¡LA MULTITUD VIENE SIN PARAR! ÁBRETE PASO HASTA LA 🏁 META", new Color(1.0f, 0.34f, 0.24f), 2.8f);
		}

		if (EstampidaDesatada)
		{
			_tiempoPartida += dt;
			_tiempoSinBaja += dt;
		}

		if (_cooldownGritoMultitud <= 0.0f)
		{
			_cooldownGritoMultitud = (float)GD.RandRange(2.2, 3.3);
			ReproducirGritoMultitud();
		}

		// 2. Contar aplastamiento, vivos reales y reciclar rápido los que quedaron detrás para mantener multitud frontal CONSTANTE!
		Vector3 fwdAvance = ObtenerDireccionAvanceJugador();
		int aplastando = 0;
		int vivos = 0;
		for (int i = _horda.Count - 1; i >= 0; i--)
		{
			var npc = _horda[i];
			if (npc == null || !IsInstanceValid(npc))
			{
				_horda.RemoveAt(i);
				continue;
			}
			if (npc.Muerto) continue;

			Vector3 rel = npc.GlobalPosition - _jugador.GlobalPosition;
			float dist = rel.Length();
			float projFwd = rel.X * fwdAvance.X + rel.Z * fwdAvance.Z;
			bool quedoAtras = EstampidaDesatada && projFwd < -11.5f;
			if (dist > 48.0f || quedoAtras)
			{
				npc.QueueFree();
				_horda.RemoveAt(i);
				continue;
			}
			vivos++;
			float dy = _jugador.GlobalPosition.Y - npc.GlobalPosition.Y;
			if (dist <= 2.45f && dy < 0.62f) aplastando++;
		}
		_ultConteoAplastando = aplastando;

		// Spawn escalonado en cola basado SOLO en NPCs VIVOS (jamás se vacía al acercarse a la META!)
		_timerSpawnHorda += dt;
		float cadSpawn = vivos < (_maxNpcsActivos * 3) / 4 ? 0.11f : (EstampidaDesatada ? 0.14f : 0.30f);
		if (_timerSpawnHorda >= cadSpawn && vivos < _maxNpcsActivos)
		{
			_timerSpawnHorda = 0.0f;
			int lote = (vivos < (_maxNpcsActivos * 2) / 3 && _horda.Count < _maxNpcsActivos + 10) ? 2 : 1;
			for (int k = 0; k < lote && vivos < _maxNpcsActivos; k++)
			{
				SpawnearUnNpcHorda(distMin: 18.0f, distMax: 38.0f, usarFrenteJugador: !EstampidaDesatada);
				vivos++;
			}
		}

		// 2B. Procesar mechas/reacciones en cadena de tanques de gasolina y mantener tanques frescos al frente!
		int tanquesAdelante = 0;
		for (int i = _tanquesGas.Count - 1; i >= 0; i--)
		{
			var t = _tanquesGas[i];
			if (t.Explotado)
			{
				_tanquesGas.RemoveAt(i);
				continue;
			}
			if (t.IgnicionActiva)
			{
				t.FuseTimer -= dt;
				t.AcumChispa += dt;
				if (t.AcumChispa >= 0.05f)
				{
					t.AcumChispa = 0.0f;
					CrearChispaFuegoNpc(t.Pos + Vector3.Up * 1.15f, intensivo: false);
				}
				if (t.FuseTimer <= 0.0f)
				{
					DetonarTanqueGas(t, t.CadenaNivel);
					_tanquesGas.RemoveAt(i);
					continue;
				}
			}
			Vector3 relT = t.Pos - _jugador.GlobalPosition;
			float projT = relT.X * fwdAvance.X + relT.Z * fwdAvance.Z;
			if (projT > -2.0f && projT < 46.0f) tanquesAdelante++;
		}
		_timerCheckTanques += dt;
		if (EstampidaDesatada && _timerCheckTanques >= 0.85f)
		{
			_timerCheckTanques = 0.0f;
			if (tanquesAdelante < 5 && _tanquesGas.Count < 28)
			{
				Vector3 rightAv = new Vector3(-fwdAvance.Z, 0.0f, fwdAvance.X);
				float dNew = (float)GD.RandRange(20.0, 38.0);
				float latNew = (float)GD.RandRange(-7.5, 7.5);
				Vector3 posNew = _jugador.GlobalPosition + fwdAvance * dNew + rightAv * latNew;
				SpawnearTanqueGasolina(new Vector3(posNew.X, _ySuelo, posNew.Z), _nextTanqueGasId % 2, (float)GD.RandRange(0.0, Mathf.Tau));
			}
		}

		// 3. Dinámica de Demencia (crece por puntos, MERMA si paras!) vs Asfixia
		if (EstampidaDesatada)
		{
			bool ritmoLento = _tiempoSinBaja > 2.0f;
			if (ritmoLento || aplastando >= 2)
			{
				float extraTiempo = Mathf.Max(0.0f, _tiempoSinBaja - 2.0f);
				float drenajeDem = (155.0f + extraTiempo * 58.0f + aplastando * 45.0f) * dt;
				if (PuntosDemencia > 0.0f)
				{
					PuntosDemencia = Mathf.Max(0.0f, PuntosDemencia - drenajeDem);
					EvaluarEvolucionArmas();
				}
				float tasaBajaPot = (ritmoLento ? (0.11f + extraTiempo * 0.025f) : 0.0f) + aplastando * 0.05f;
				PotenciaArma = Mathf.Max(0.30f, PotenciaArma - tasaBajaPot * dt);
				if (_tiempoSinBaja > 4.2f && RachaBajas > 0)
				{
					RachaBajas = Mathf.Max(0, RachaBajas - 1);
				}
			}

			if (aplastando >= 2 || (ritmoLento && aplastando >= 1))
			{
				float incremento = (aplastando * 10.5f) + (PotenciaArma < 0.55f ? 9.0f : 0.0f);
				PresionAsfixia = Mathf.Clamp(PresionAsfixia + incremento * dt, 0.0f, 100.0f);
				_jugador.AplicarSacudida(0.05f * Mathf.Min(4, aplastando));

				if (_cooldownSfxAplastamiento <= 0.0f)
				{
					_cooldownSfxAplastamiento = 1.65f;
					ReproducirClip(_chAplast, _sfxAplastamiento, 1.0f);
				}

				_timerPenalizacionPuntos += dt;
				if (_timerPenalizacionPuntos >= 1.35f)
				{
					_timerPenalizacionPuntos = 0.0f;
					AplicarPenalizacionPuntos(35 + aplastando * 15, aplastando >= 3 ? "¡ASFIXIA!" : "¡MATA RÁPIDO!");
				}
			}
			else
			{
				PresionAsfixia = Mathf.Max(0.0f, PresionAsfixia - 8.5f * dt);
				_timerPenalizacionPuntos = Mathf.Max(0.0f, _timerPenalizacionPuntos - dt);
			}

			if (PresionAsfixia >= 100.0f)
			{
				TerminarPartida(victoria: false, motivo: "La multitud te rodeó y te aplastó. ¡Usa la Motosierra y sube a las rocas para abrirte paso!");
				return;
			}
		}

		// 4. Checkpoints y 🏁 META FINAL
		if (_rutaGenerada && _cpActualIdx < _checkpoints.Count)
		{
			Vector3 objCp = _checkpoints[_cpActualIdx];
			float distCp = new Vector2(_jugador.GlobalPosition.X - objCp.X, _jugador.GlobalPosition.Z - objCp.Z).Length();
			bool esMeta = _cpActualIdx == _checkpoints.Count - 1;
			if (distCp <= (esMeta ? 5.2f : 5.5f))
			{
				if (esMeta)
				{
					TerminarPartida(victoria: true, motivo: "¡Lograste sobrevivir a la estampida y cruzar la META entre ríos de sangre!");
					return;
				}
				_cpActualIdx++;
				int bonoCp = 400;
				PuntosTotales += bonoCp;
				SumarDemencia(320.0f);
				AgregarPopupPuntos($"+{bonoCp}", $"ZONA {_cpActualIdx}/4 SUPERADA!", objCp + Vector3.Up * 2.5f, true, new Color(0.28f, 1.0f, 0.72f), esNegativo: false, esJackpot: true, escala: 1.55f);
				ReproducirSonidoPuntos(bonoCp);
			}
		}

		// 5. Animar onda de color en el MultiMesh único de flechas 3D + flecha flotante sobre el jugador
		if (_mmFlechas != null)
		{
			for (int i = 0; i < _flechasTransforms.Count; i++)
			{
				float ola = 0.5f + 0.5f * Mathf.Sin(_relojAnim * 9.0f - i * 0.85f);
				_mmFlechas.SetInstanceColor(i, new Color(
					Mathf.Lerp(0.18f, 1.00f, ola),
					Mathf.Lerp(1.00f, 0.86f, ola),
					Mathf.Lerp(0.45f, 0.12f, ola),
					1.0f));
			}
		}

		if (_flecha3dFlotante != null && IsInstanceValid(_flecha3dFlotante))
		{
			Vector3 destino = (_rutaGenerada && _cpActualIdx < _checkpoints.Count)
				? _checkpoints[_cpActualIdx]
				: (_jugador.GlobalPosition + _dirCorredor * 30.0f);
			Vector3 dMeta = destino - _jugador.GlobalPosition;
			dMeta.Y = 0.0f;
			if (dMeta.LengthSquared() > 0.1f)
			{
				dMeta = dMeta.Normalized();
				_flecha3dFlotante.GlobalPosition = _jugador.GlobalPosition + Vector3.Up * (2.30f + Mathf.Sin(_relojAnim * 6.0f) * 0.09f) + dMeta * 1.45f;
				_flecha3dFlotante.Rotation = new Vector3(0.0f, Mathf.Atan2(-dMeta.X, -dMeta.Z), 0.0f);
			}
		}

		// Actualizar crecimiento/encogimiento 3D en vivo del cañón M16, espada Motosierra y boquilla plasma Lanzallamas!
		_jugador.ActualizarEvolucionVisualColisionAr(NivelArma, FactorDemencia, PotenciaArma, dt);

		// Redibujar HUD cada frame solo si hay popups/efectos activos; si no, a 25Hz para ahorrar CPU en Android!
		_acumHudIdle += dt;
		if (_popups.Count > 0 || PresionAsfixia > 12.0f || _flashUpgrade > 0.01f || _flashExplosion > 0.01f || _acumHudIdle >= 0.04f)
		{
			_acumHudIdle = 0.0f;
			_overlayAnimado?.QueueRedraw();
			RedibujarIconosArmas();
		}
	}

	private void DibujarTrianguloFlecha(Vector2 centro, Vector2 dir, float radio, Color col)
	{
		Vector2 d = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector2.Right;
		Vector2 perp = new Vector2(-d.Y, d.X);
		Vector2[] pts =
		{
			centro + d * (radio * 1.35f),
			centro - d * (radio * 0.70f) + perp * (radio * 0.85f),
			centro - d * (radio * 0.30f),
			centro - d * (radio * 0.70f) - perp * (radio * 0.85f),
		};
		_overlayAnimado.DrawColoredPolygon(pts, col);
	}

	private void DibujarOverlayAnimado()
	{
		if (_overlayAnimado == null) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;
		Vector2 sz = _overlayAnimado.Size;

		if (PresionAsfixia > 12.0f)
		{
			float a = Mathf.Clamp((PresionAsfixia - 12.0f) / 88.0f, 0.0f, 1.0f) * (0.34f + 0.16f * Mathf.Sin(_relojAnim * 12.0f));
			Color cV = new Color(0.88f, 0.02f, 0.06f, a);
			float bW = sz.X * 0.09f;
			float bH = sz.Y * 0.11f;
			_overlayAnimado.DrawRect(new Rect2(0, 0, sz.X, bH), cV, true);
			_overlayAnimado.DrawRect(new Rect2(0, sz.Y - bH, sz.X, bH), cV, true);
			_overlayAnimado.DrawRect(new Rect2(0, bH, bW, sz.Y - bH * 2), cV, true);
			_overlayAnimado.DrawRect(new Rect2(sz.X - bW, bH, bW, sz.Y - bH * 2), cV, true);
		}
		if (_flashUpgrade > 0.01f)
		{
			_overlayAnimado.DrawRect(new Rect2(0, 0, sz.X, sz.Y), new Color(1.0f, 0.88f, 0.24f, _flashUpgrade * 0.18f), true);
		}
		if (_flashExplosion > 0.01f)
		{
			_overlayAnimado.DrawRect(new Rect2(0, 0, sz.X, sz.Y), new Color(1.0f, 0.46f, 0.08f, _flashExplosion * 0.22f), true);
		}

		// Tamaños de fuente FIJOS (constantes durante toda la partida -> CERO re-rasterización de atlas en GPU!)
		float esc = _esMovil ? Mathf.Clamp(sz.Y / 640.0f, 1.25f, 1.80f) : 1.05f;
		int fsMain = _esMovil ? 28 : 19;
		int fsSub = _esMovil ? 21 : 14;
		float yTop = _esMovil ? 54.0f : 36.0f;

		string armaTxt = _jugador != null
			? (_jugador.ArmaActual == Jugador.ArmaTipo.Chainsaw ? "SIERRA" : (_jugador.ArmaActual == Jugador.ArmaTipo.Flamethrower ? "LLAMAS" : "M16A2"))
			: "M16A2";
		int pctPot = Mathf.RoundToInt(PotenciaArma * 100.0f);
		string l1 = $"💥 {PuntosTotales:N0} PTS · ☠ {BajasTotales} · 🔥 ×{RachaBajas} · {armaTxt} MK-{NivelArma} ({pctPot}%)";
		Color colL1 = PotenciaArma < 0.65f ? new Color(1.0f, 0.34f, 0.24f) : new Color(1.0f, 0.92f, 0.26f);

		// Letras amarillas ubicadas justo a la izquierda de los 3 iconos de arma arriba-derecha (sin chocar nunca!)
		float xMinL1 = (_btnSalirCompacto != null ? _btnSalirCompacto.Position.X + _btnSalirCompacto.Size.X : 170.0f) + 14.0f;
		float xMaxL1 = Mathf.Max(xMinL1 + 220.0f, _armasStripLeftX - 16.0f);
		float wL1 = xMaxL1 - xMinL1;
		_overlayAnimado.DrawStringOutline(font, new Vector2(xMinL1, yTop), l1, HorizontalAlignment.Right, wL1, fsMain, 5, new Color(0, 0, 0, 0.92f));
		_overlayAnimado.DrawString(font, new Vector2(xMinL1, yTop), l1, HorizontalAlignment.Right, wL1, fsMain, colL1);

		// Barra compacta de DEMENCIA justo debajo de las letras amarillas (muestra evolución y decaimiento en vivo!)
		if (PuntosDemencia > 10.0f || NivelArma > 1)
		{
			float demW = Mathf.Min(wL1, _esMovil ? 380.0f : 280.0f);
			float demH = _esMovil ? 9.0f : 6.0f;
			float demX = xMaxL1 - demW;
			float demY = yTop + (_esMovil ? 10.0f : 7.0f);
			_overlayAnimado.DrawRect(new Rect2(demX, demY, demW, demH), new Color(0.05f, 0.04f, 0.08f, 0.78f), true);
			Color colDem = NivelArma switch
			{
				4 => Color.FromHsv((_relojAnim * 0.9f) % 1.0f, 0.92f, 1.0f),
				3 => new Color(0.98f, 0.18f, 1.00f),
				2 => new Color(0.20f, 0.96f, 1.00f),
				_ => new Color(1.00f, 0.68f, 0.14f),
			};
			_overlayAnimado.DrawRect(new Rect2(demX, demY, demW * FactorDemencia, demH), colDem, true);
		}

		if (!_esMovil)
		{
			float yHint = (_btnArmaRifle != null ? _btnArmaRifle.Position.Y + _btnArmaRifle.Size.Y + 13.0f : 74.0f);
			string hintPc = "[G] Cambiar arma";
			_overlayAnimado.DrawStringOutline(font, new Vector2(_armasStripLeftX, yHint), hintPc, HorizontalAlignment.Center, sz.X - _armasStripLeftX - 14.0f, 12, 3, new Color(0, 0, 0, 0.90f));
			_overlayAnimado.DrawString(font, new Vector2(_armasStripLeftX, yHint), hintPc, HorizontalAlignment.Center, sz.X - _armasStripLeftX - 14.0f, 12, new Color(0.88f, 0.94f, 1.0f, 0.86f));
		}

		if (PresionAsfixia > 5.0f || PotenciaArma < 0.92f)
		{
			float barW = Mathf.Min(sz.X * 0.42f, 360.0f * esc);
			float barH = 10.0f * esc;
			float bx = (sz.X - barW) * 0.5f;
			float by = yTop + 14.0f * esc;
			_overlayAnimado.DrawRect(new Rect2(bx, by, barW, barH), new Color(0.08f, 0.02f, 0.04f, 0.78f), true);
			float fill = Mathf.Clamp(PresionAsfixia / 100.0f, 0.0f, 1.0f);
			_overlayAnimado.DrawRect(new Rect2(bx, by, barW * fill, barH), new Color(1.0f, 0.14f, 0.20f, 0.96f), true);
			string alTxt = PresionAsfixia > 55.0f ? $"⚠ ¡TE APLASTAN ({_ultConteoAplastando})! USA SIERRA O SUBE A UNA ROCA!" : $"POTENCIA ARMA: {pctPot}% · ¡MATA MÁS RÁPIDO!";
			_overlayAnimado.DrawStringOutline(font, new Vector2(0, by + barH + 22.0f * esc), alTxt, HorizontalAlignment.Center, sz.X, fsSub, 4, new Color(0, 0, 0, 0.92f));
			_overlayAnimado.DrawString(font, new Vector2(0, by + barH + 22.0f * esc), alTxt, HorizontalAlignment.Center, sz.X, fsSub, new Color(1.0f, 0.44f, 0.36f));
		}
		else if (!EstampidaDesatada)
		{
			string listo = "▶ ¡EMPIEZA A CORRER HACIA DONDE QUIERAS PARA DESATAR LA COLISIÓN!";
			_overlayAnimado.DrawStringOutline(font, new Vector2(0, yTop + 34.0f * esc), listo, HorizontalAlignment.Center, sz.X, fsSub, 4, new Color(0, 0, 0, 0.92f));
			_overlayAnimado.DrawString(font, new Vector2(0, yTop + 34.0f * esc), listo, HorizontalAlignment.Center, sz.X, fsSub, new Color(0.32f, 1.0f, 0.72f));
		}

		// Flecha direccional HUD hacia el objetivo / 🏁 META
		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam != null && _rutaGenerada && _cpActualIdx < _checkpoints.Count)
		{
			Vector3 posMeta = _checkpoints[_checkpoints.Count - 1] + Vector3.Up * 4.5f;
			Vector3 target = _checkpoints[_cpActualIdx] + Vector3.Up * 3.0f;
			bool esMeta = _cpActualIdx == _checkpoints.Count - 1;
			float dist = _jugador != null ? _jugador.GlobalPosition.DistanceTo(_checkpoints[_cpActualIdx]) : 0.0f;
			float distMeta = _jugador != null ? _jugador.GlobalPosition.DistanceTo(_checkpoints[_checkpoints.Count - 1]) : 0.0f;

			Color colDir = esMeta ? new Color(1.0f, 0.88f, 0.16f) : new Color(0.24f, 1.0f, 0.62f);
			bool detras = cam.IsPositionBehind(target);
			Vector2 sp = cam.UnprojectPosition(target);
			float padX = 72.0f * esc, padTop = 120.0f * esc, padBot = 95.0f * esc;
			bool enPant = !detras && sp.X >= padX && sp.X <= sz.X - padX && sp.Y >= padTop && sp.Y <= sz.Y - padBot;

			string etiq = esMeta ? $"🏁 META · {distMeta:F0}m" : $"▶ ZONA {_cpActualIdx + 1}/4 · {dist:F0}m (META {distMeta:F0}m)";
			if (enPant)
			{
				DibujarTrianguloFlecha(sp + new Vector2(0, -16 * esc), Vector2.Down, 12.0f * esc, colDir);
				_overlayAnimado.DrawStringOutline(font, sp + new Vector2(-140 * esc, -36 * esc), etiq, HorizontalAlignment.Center, 280 * esc, fsSub, 4, new Color(0, 0, 0, 0.92f));
				_overlayAnimado.DrawString(font, sp + new Vector2(-140 * esc, -36 * esc), etiq, HorizontalAlignment.Center, 280 * esc, fsSub, colDir);
			}
			else
			{
				Vector3 camRight = cam.GlobalTransform.Basis.X;
				Vector3 toT = target - cam.GlobalPosition;
				float dotR = new Vector2(camRight.X, camRight.Z).Normalized().Dot(new Vector2(toT.X, toT.Z).Normalized());
				Vector2 centro = sz * 0.5f;
				Vector2 dirS = detras ? new Vector2(dotR, 0.62f) : (sp - centro);
				if (dirS.LengthSquared() < 0.001f) dirS = Vector2.Right;
				dirS = dirS.Normalized();
				float rx = sz.X * 0.5f - padX;
				float ry = sz.Y * 0.5f - padTop;
				float sx = Mathf.Abs(dirS.X) > 0.001f ? rx / Mathf.Abs(dirS.X) : float.MaxValue;
				float sy = Mathf.Abs(dirS.Y) > 0.001f ? ry / Mathf.Abs(dirS.Y) : float.MaxValue;
				Vector2 bPos = centro + dirS * Mathf.Min(sx, sy);
				bPos.Y = Mathf.Clamp(bPos.Y, padTop, sz.Y - padBot);
				DibujarTrianguloFlecha(bPos, dirS, 15.0f * esc, colDir);
				_overlayAnimado.DrawStringOutline(font, bPos + new Vector2(-130 * esc, 28 * esc), etiq, HorizontalAlignment.Center, 260 * esc, fsSub, 4, new Color(0, 0, 0, 0.92f));
				_overlayAnimado.DrawString(font, bPos + new Vector2(-130 * esc, 28 * esc), etiq, HorizontalAlignment.Center, 260 * esc, fsSub, colDir);
			}

			if (!esMeta && !cam.IsPositionBehind(posMeta))
			{
				Vector2 spM = cam.UnprojectPosition(posMeta);
				if (spM.X > 60 && spM.X < sz.X - 60 && spM.Y > 90 && spM.Y < sz.Y - 90)
				{
					string mTxt = $"🏁 META · {distMeta:F0}m";
					_overlayAnimado.DrawStringOutline(font, spM + new Vector2(-95, 0), mTxt, HorizontalAlignment.Center, 190, fsSub, 4, new Color(0, 0, 0, 0.90f));
					_overlayAnimado.DrawString(font, spM + new Vector2(-95, 0), mTxt, HorizontalAlignment.Center, 190, fsSub, new Color(1.0f, 0.88f, 0.18f));
				}
			}
		}

		if (_bannerTimer > 0.0f && !string.IsNullOrEmpty(_bannerCentral))
		{
			float aB = Mathf.Clamp(_bannerTimer * 1.4f, 0.0f, 1.0f);
			float yB = sz.Y * 0.21f;
			_overlayAnimado.DrawStringOutline(font, new Vector2(0, yB), _bannerCentral, HorizontalAlignment.Center, sz.X, fsMain, 5, new Color(0, 0, 0, 0.92f * aB));
			_overlayAnimado.DrawString(font, new Vector2(0, yB), _bannerCentral, HorizontalAlignment.Center, sz.X, fsMain, new Color(_bannerColor.R, _bannerColor.G, _bannerColor.B, aB));
		}

		// POPUPS ANIMADOS (+ / -) ESCALADOS POR MATRIZ GPU (DrawSetTransform + font_size FIJO -> 60 FPS SIN LAG!)
		const int FsPopupFijo = 36;
		const int FsSubFijo = 16;
		for (int i = 0; i < _popups.Count; i++)
		{
			var pop = _popups[i];
			float u = Mathf.Clamp(pop.Edad / Mathf.Max(0.1f, pop.Duracion), 0.0f, 1.0f);

			Vector2 basePos = pop.PosPantallaBase;
			if (!pop.AncladoPantalla && cam != null && !cam.IsPositionBehind(pop.PosMundo))
			{
				Vector2 proj = cam.UnprojectPosition(pop.PosMundo);
				if (proj.X > 40 && proj.X < sz.X - 40 && proj.Y > 60 && proj.Y < sz.Y - 60)
					basePos = proj;
			}

			float popEsc;
			if (u < 0.18f) popEsc = Mathf.Lerp(0.35f, 1.55f, Mathf.Sin((u / 0.18f) * Mathf.Pi * 0.5f));
			else if (u < 0.38f) popEsc = Mathf.Lerp(1.55f, 1.18f, (u - 0.18f) / 0.20f);
			else popEsc = Mathf.Lerp(1.18f, 1.44f, (u - 0.38f) / 0.62f);

			float alpha = u < 0.72f ? 1.0f : Mathf.Clamp(1.0f - (u - 0.72f) / 0.28f, 0.0f, 1.0f);
			Vector2 pos = basePos + pop.Deriva * Mathf.Pow(u, 0.75f);
			if (pop.EsNegativo) pos.X += Mathf.Sin(pop.Edad * 45.0f) * (1.0f - u) * 14.0f;
			else if (pop.EsJackpot) pos.X += Mathf.Sin(pop.Edad * 24.0f) * (1.0f - u) * 6.0f;

			if (pop.EsJackpot && u < 0.55f)
			{
				float rHalo = (22.0f + u * 92.0f) * esc;
				float aHalo = (1.0f - u / 0.55f) * 0.75f;
				_overlayAnimado.DrawArc(pos + new Vector2(0, -10 * esc), rHalo, 0, Mathf.Tau, 16, new Color(pop.ColorPrincipal.R, pop.ColorPrincipal.G, pop.ColorPrincipal.B, aHalo), 3.0f * esc);
			}

			Color colTxt = pop.ColorPrincipal;
			if (pop.EsJackpot)
			{
				float pulse = 0.5f + 0.5f * Mathf.Sin(pop.Edad * 18.0f);
				colTxt = pop.ColorPrincipal.Lerp(new Color(1.0f, 0.94f, 0.20f), pulse);
			}
			colTxt.A = alpha;

			float escalaTotal = Mathf.Clamp(esc * 0.82f * pop.EscalaObjetivo * popEsc, 0.45f, 3.2f);
			float rotPop = pop.TiltRad * (1.0f - u * 0.5f);
			_overlayAnimado.DrawSetTransform(pos, rotPop, new Vector2(escalaTotal, escalaTotal));

			_overlayAnimado.DrawStringOutline(font, new Vector2(-180, 0), pop.Texto, HorizontalAlignment.Center, 360, FsPopupFijo, 5, new Color(0.02f, 0.01f, 0.03f, 0.94f * alpha));
			_overlayAnimado.DrawString(font, new Vector2(-180, 0), pop.Texto, HorizontalAlignment.Center, 360, FsPopupFijo, colTxt);

			if (!string.IsNullOrEmpty(pop.SubTexto))
			{
				Color colSub = new Color(pop.ColorBrillo.R, pop.ColorBrillo.G, pop.ColorBrillo.B, alpha);
				_overlayAnimado.DrawStringOutline(font, new Vector2(-180, 22), pop.SubTexto, HorizontalAlignment.Center, 360, FsSubFijo, 4, new Color(0, 0, 0, 0.92f * alpha));
				_overlayAnimado.DrawString(font, new Vector2(-180, 22), pop.SubTexto, HorizontalAlignment.Center, 360, FsSubFijo, colSub);
			}
		}
		_overlayAnimado.DrawSetTransform(Vector2.Zero, 0.0f, Vector2.One);
	}
}

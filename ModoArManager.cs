using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Controlador integral de Realidad Aumentada / Mixta + VR Box Passthrough + GPS Maracay + Captura Offline al VPS.
/// - Usa puente nativo Android Sector5ArBridge (Camera2 + SensorManager 9-DoF + LocationManager GPS).
/// - Oculta los 2,388 edificios estáticos y el terreno en modo AR para lograr 40-60 FPS en Moto G15.
/// - Renderiza la cámara trasera en vivo en un Quad opaco unshaded anclado al fondo de la cámara 3D
///   (100% compatible con gl_compatibility / Mali-G52 OpenGL ES 3.0, PC y doble ojo estéreo VR Box, sin fallos de sky shader).
/// - Botones táctiles AR grandes, nítidos y autoescalados al viewport (2400x1080 Moto G15 y PC).
/// - Incluye cola offline -> VPS (ArMapaCapturaCola) para recolectar fotos georreferenciadas de Maracay.
/// </summary>
public partial class ModoArManager : Node3D
{
	public bool ArActivo { get; private set; } = false;
	public bool ModoGpsReal { get; private set; } = false;
	public bool ModoVrBox { get; private set; } = false;
	public bool SueloArActivo { get; private set; } = false;
	public float AlturaSueloAr => _ySueloAr;

	private float _ySueloAr = 0.0f;
	private StaticBody3D _sueloFisicoArGlobal;

	private Mundo _mundo;
	private Jugador _jugador;
	private ArMapaCapturaCola _cola;
	private GodotObject _bridgeAndroid;
	private bool _esAndroid = false;

	// Feed de cámara trasera -> ImageTexture doble búfer -> Quad opaco unshaded en el fondo de la cámara 3D
	private Image _camImage;
	private ImageTexture _camTextureA;
	private ImageTexture _camTextureB;
	private bool _usarTexB = false;
	private int _camW = 0;
	private int _camH = 0;
	private readonly float[] _lumGrid = new float[12]; // Rejilla 4x3 de luminancia directa desde RGB (0 llamadas GetPixel!)
	private bool _lumGridLista = false;
	private bool _jpegAsyncPendiente = false;
	private float _timerJpegAsync = 0.0f;
	private float _acumGpsPoll = 0.5f;
	private float _acumOverlayAmenazas = 0.0f;
	private ImageTexture _fallbackGridTex;
	private StandardMaterial3D _matFondoCamara;
	private MeshInstance3D _quadCamPrincipal;
	private MeshInstance3D _quadCamVrIzq;
	private MeshInstance3D _quadCamVrDer;
	private DirectionalLight3D _luzAr;
	private bool _nieblaOriginal = false;
	private Godot.Environment.AmbientSource _ambSourceOriginal = Godot.Environment.AmbientSource.Color;
	private Color _ambColorOriginal = Colors.White;
	private float _ambEnergyOriginal = 0.5f;
	private int _ultimoFrameId = -1;
	private bool _tieneFrameCamara = false;
	private float _tiempoAr = 0.0f;
	private bool _hostilesArActivos = false;
	private float _timerRespawnHostilesAr = 0.0f;
	private float _acumCheckHostilesAr = 0.0f;
	private int _ultConteoHostilesUi = -1;

	// Sensores IMU y GPS leídos en vivo
	private float _azimutNorteDeg = 0.0f;
	private float _pitchDeg = 0.0f;
	private float _rollDeg = 0.0f;
	private float _yawBaseLibreDeg = 0.0f;
	private bool _yawBaseLibreCalibrado = false;
	private bool _sensorImuListo = false;
	private double _gpsLat = 10.259600;
	private double _gpsLon = -67.618725;
	private double _gpsAcc = 999.0;
	private bool _tieneGpsFix = false;
	private float _acumCapturaCheck = 0.0f;
	private float _acumUiStatus = 0.0f;
	private float _timerReintentoPermisos = 0.0f;
	private bool _esperandoPermisos = false;
	private string _ultStatusLog = "";

	// Entidades AR spawneadas (Infantería + 8 tipos procedurales 360°) + marcadores 3D GPS + Malla suelo AR opcional (invisible por defecto)
	private readonly List<EnemigoIA> _hostilesAr = new();
	private readonly List<EnemigoArProcedural> _enemigosProcAr = new();
	private readonly Queue<(TipoEnemigoAr tipo, Vector3 pos, float ang)> _colaSpawnProcAr = new();
	private float _timerColaSpawnProcAr = 0.0f;
	private int _oleadaAr = 0;
	private bool _refuerzoJefeOleadaLanzado = false;
	private AudioStreamPlayer _canalEnjambreDronesAr;
	private Control _overlayAmenazasAr;
	private MeshInstance3D _sueloTactilAr;
	private ShaderMaterial _matSueloTactilAr;
	private Vector2 _uvOffsetSueloAr = Vector2.Zero;
	private Node3D _raizMarcadoresAr;
	private readonly List<(Label3D lbl, Vector2 xz, string nombre)> _marcadoresGps3D = new();

	// HUD AR grande y legible + Overlay Estéreo VR Box (2 ojos)
	private CanvasLayer _capaHudAr;
	private PanelContainer _panelTopAr;
	private GridContainer _panelControlesAr;
	private Label _lblEstadoAr;
	private Label _lblTelemetriaAr;
	private Button _btnModoGps;
	private Button _btnVistaAr;
	private Button _btnVrBox;
	private Button _btnMapear;
	private Button _btnRecalibrar;
	private Button _btnSpawnAr;
	private Button _btnSueloAr;
	private Button _btnBiciHd;
	private Button _btnSalirAr;
	public bool ModoBiciHdActivo { get; private set; } = false;
	public OperacionPerimetroAr OperacionAr { get; private set; }
	public ColisionArDirector ColisionAr { get; private set; }
	private Button _btnPerimetroAr;
	private Button _btnColisionAr;
	private StyleBoxFlat _sbTopAr;
	private readonly Dictionary<Button, StyleBoxFlat> _sbBtnAr = new();
	private readonly Dictionary<Button, StyleBoxFlat> _sbBtnArPress = new();
	private readonly Dictionary<Control, bool> _estadoClaroUi = new();
	private readonly Dictionary<Button, bool> _estadoActivoBtn = new();
	private int _ultimoHashClaroTactil = -1;
	private string _ultTextoEstadoUi = "";
	private string _ultTextoTelemetriaUi = "";
	private float _acumContrasteUi = 0.0f;
	private Vector2 _ultViewportHud = Vector2.Zero;

	/// <summary>
	/// Actualiza la rejilla 4x3 de luminancia directamente desde el buffer RGB en C# (12 lecturas, ~0.001 ms, 0 interop C++).
	/// </summary>
	private void ActualizarRejillaLuminanciaDesdeRgb(byte[] rgb, int w, int h)
	{
		if (rgb == null || w < 4 || h < 3 || rgb.Length < w * h * 3) return;
		for (int gy = 0; gy < 3; gy++)
		{
			int py = ((gy * 2 + 1) * h) / 6;
			int row = py * w;
			for (int gx = 0; gx < 4; gx++)
			{
				int px = ((gx * 2 + 1) * w) / 8;
				int idx = (row + px) * 3;
				float lum = (0.299f * rgb[idx] + 0.587f * rgb[idx + 1] + 0.114f * rgb[idx + 2]) * (1.0f / 255.0f);
				int cell = gy * 4 + gx;
				_lumGrid[cell] = _lumGridLista ? Mathf.Lerp(_lumGrid[cell], lum, 0.35f) : lum;
			}
		}
		_lumGridLista = true;
	}

	/// <summary>
	/// Devuelve la luminancia (0=negro .. 1=blanco) detrás de un rectángulo en pantalla en O(1) sin llamar a Image.GetPixel.
	/// </summary>
	public float ObtenerLuminanciaFondoEn(Rect2 rectVp)
	{
		if (!ArActivo || !_lumGridLista) return 0.22f;
		Vector2 sz = _ultViewportHud.X > 32.0f ? _ultViewportHud : (GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero);
		if (sz.X < 32.0f || sz.Y < 32.0f) return 0.22f;

		Vector2 c = rectVp.GetCenter();
		int gx = Mathf.Clamp((int)((c.X / sz.X) * 4.0f), 0, 3);
		int gy = Mathf.Clamp((int)((c.Y / sz.Y) * 3.0f), 0, 2);
		return _lumGrid[gy * 4 + gx];
	}

	private CanvasLayer _capaVrStereo;
	private Control _contenedorVr;
	private SubViewport _vpIzq;
	private SubViewport _vpDer;
	private Camera3D _camVrIzq;
	private Camera3D _camVrDer;
	private Control _overlayOpticaVr;

	public bool PuntoEnUi(Vector2 pos)
	{
		if (!ArActivo || _capaHudAr == null || !_capaHudAr.Visible) return false;
		if (ColisionAr != null && ColisionAr.PuntoEnUi(pos))
			return true;
		if (OperacionAr != null && OperacionAr.PuntoEnUi(pos))
			return true;
		if (_btnColisionAr != null && _btnColisionAr.Visible && _btnColisionAr.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_btnPerimetroAr != null && _btnPerimetroAr.Visible && _btnPerimetroAr.GetGlobalRect().Grow(10.0f).HasPoint(pos))
			return true;
		if (_panelControlesAr != null && _panelControlesAr.Visible && _panelControlesAr.GetGlobalRect().Grow(12.0f).HasPoint(pos))
			return true;
		if (_panelTopAr != null && _panelTopAr.Visible && _panelTopAr.GetGlobalRect().Grow(8.0f).HasPoint(pos))
			return true;
		return false;
	}

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "ModoArManager";
		_esAndroid = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);

		if (_esAndroid && Engine.HasSingleton("Sector5ArBridge"))
		{
			_bridgeAndroid = Engine.GetSingleton("Sector5ArBridge");
		}

		_cola = new ArMapaCapturaCola();
		AddChild(_cola);

		// Luz diurna dedicada sin sombras para AR: garantiza armas, avatar 3P y hostiles siempre iluminados incluso de noche!
		_luzAr = new DirectionalLight3D
		{
			Name = "LuzDiurnaAr",
			LightColor = new Color(1.0f, 0.98f, 0.94f),
			LightEnergy = 1.25f,
			ShadowEnabled = false,
			RotationDegrees = new Vector3(-48.0f, -35.0f, 0.0f),
			Visible = false,
		};
		AddChild(_luzAr);

		// Audio dedicado muy suave para el zumbido del enjambre de drones/helicópteros AR (independiente del Dron FPV del jugador)
		var stDron = ResourceLoader.Exists("res://assets/audio/helicopter_drone.mp3")
			? ResourceLoader.Load<AudioStream>("res://assets/audio/helicopter_drone.mp3")
			: null;
		if (stDron is AudioStreamMP3 mp3Enj) mp3Enj.Loop = true;
		_canalEnjambreDronesAr = new AudioStreamPlayer
		{
			Name = "CanalEnjambreDronesAr",
			Stream = stDron,
			VolumeDb = -18.0f,
		};
		AddChild(_canalEnjambreDronesAr);

		ConstruirMaterialFondoCamara();
		ConstruirSueloTactilAr();
		ConstruirHudAr();
		ConstruirOverlayVrStereo();

		OperacionAr = new OperacionPerimetroAr();
		AddChild(OperacionAr);
		OperacionAr.Inicializar(_mundo, _jugador, this);

		ColisionAr = new ColisionArDirector();
		AddChild(ColisionAr);
		ColisionAr.Inicializar(_mundo, _jugador, this);
	}

	private void ConstruirMaterialFondoCamara()
	{
		// Textura fallback limpia y serena en PC (sin rejilla fuerte que maree) mientras llega el 1er frame o sin cámara Android
		const int gw = 256;
		const int gh = 144;
		var img = Image.CreateEmpty(gw, gh, false, Image.Format.Rgb8);
		for (int y = 0; y < gh; y++)
		{
			float ty = (float)y / gh;
			bool horizonte = y == gh / 2;
			for (int x = 0; x < gw; x++)
			{
				Color c = new Color(
					Mathf.Lerp(0.05f, 0.08f, ty),
					Mathf.Lerp(0.09f, 0.13f, ty),
					Mathf.Lerp(0.13f, 0.19f, ty));
				if (horizonte)
				{
					c = c.Lerp(new Color(0.24f, 0.56f, 0.60f), 0.18f);
				}
				img.SetPixel(x, y, c);
			}
		}
		_fallbackGridTex = ImageTexture.CreateFromImage(img);

		// Material 100% opaco, sin iluminación ni niebla -> 100% estable en Mali-G52 OpenGL ES 3.0 (gl_compatibility) y PC!
		_matFondoCamara = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = Colors.White,
			AlbedoTexture = _fallbackGridTex,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DisableFog = true,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
		};
	}

	private MeshInstance3D CrearQuadFondoCamara(string nombre)
	{
		return new MeshInstance3D
		{
			Name = nombre,
			Mesh = new QuadMesh { Size = Vector2.One },
			MaterialOverride = _matFondoCamara,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 4096.0f,
			Visible = false,
		};
	}

	private Camera3D ObtenerCamaraActivaAr()
	{
		Camera3D camVp = GetViewport()?.GetCamera3D();
		if (camVp != null && IsInstanceValid(camVp) && camVp != _camVrIzq && camVp != _camVrDer)
			return camVp;
		return _jugador?.CamaraPrincipal;
	}

	private void AsegurarQuadEnCamaraPrincipal()
	{
		Camera3D cam = ObtenerCamaraActivaAr();
		if (cam == null || !IsInstanceValid(cam)) return;
		if (_quadCamPrincipal == null || !IsInstanceValid(_quadCamPrincipal))
		{
			_quadCamPrincipal = CrearQuadFondoCamara("QuadFondoCamaraAr");
			cam.AddChild(_quadCamPrincipal);
		}
		else if (_quadCamPrincipal.GetParent() != cam)
		{
			_quadCamPrincipal.Reparent(cam, false);
		}
	}

	private static void AjustarQuadAFrustum(MeshInstance3D quad, Camera3D cam, float screenAspect, float zoomSurge = 1.0f, float camAspect = 0.0f)
	{
		if (quad == null || !IsInstanceValid(quad) || cam == null || !IsInstanceValid(cam)) return;
		float dist = Mathf.Clamp(cam.Far * 0.72f, 45.0f, 130.0f);
		float halfH = dist * Mathf.Tan(Mathf.DegToRad(Mathf.Clamp(cam.Fov, 25.0f, 120.0f) * 0.5f));
		float h = halfH * 2.08f * zoomSurge;
		float aspPant = Mathf.Max(0.5f, screenAspect);
		float w = h * aspPant;
		// Preservar proporción real de la cámara (cover-fit): cero estiramiento ovalado en objetos reales!
		if (camAspect > 0.5f)
		{
			if (camAspect < aspPant)
			{
				h = w / camAspect;
			}
			else
			{
				w = h * camAspect;
			}
		}
		quad.Position = new Vector3(0.0f, 0.0f, -dist);
		quad.Rotation = Vector3.Zero;
		quad.Scale = new Vector3(w, h, 1.0f);
	}

	private void ConstruirHudAr()
	{
		_capaHudAr = new CanvasLayer { Name = "HudVisorAr", Layer = 94, Visible = false };
		AddChild(_capaHudAr);

		// Radar direccional 360° de amenazas fuera de pantalla + líneas de velocidad al caminar sentado
		_overlayAmenazasAr = new Control { Name = "OverlayAmenazas360Ar", MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayAmenazasAr.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayAmenazasAr.Draw += DibujarOverlayAmenazasYVelocidadAr;
		_capaHudAr.AddChild(_overlayAmenazasAr);

		// Barra superior transparente con marco fino semitransparente y texto adaptable al fondo real
		_panelTopAr = new PanelContainer { Name = "PanelTopAr" };
		int bordeFino = _esAndroid ? 2 : 1;
		_sbTopAr = new StyleBoxFlat
		{
			BgColor = new Color(0.0f, 0.0f, 0.0f, 0.0f),
			BorderColor = new Color(0.45f, 0.96f, 1.0f, 0.55f),
			BorderWidthLeft = bordeFino, BorderWidthRight = bordeFino, BorderWidthTop = bordeFino, BorderWidthBottom = bordeFino,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 7, ContentMarginBottom = 7,
		};
		_panelTopAr.AddThemeStyleboxOverride("panel", _sbTopAr);
		_capaHudAr.AddChild(_panelTopAr);

		var vTop = new VBoxContainer();
		vTop.AddThemeConstantOverride("separation", 3);
		_panelTopAr.AddChild(vTop);

		_lblEstadoAr = new Label { Text = "📷 VISOR AR · REALIDAD MIXTA MARACAY" };
		_lblEstadoAr.AddThemeColorOverride("font_color", new Color(0.42f, 1.0f, 0.92f));
		_lblEstadoAr.AddThemeConstantOverride("outline_size", 2);
		_lblEstadoAr.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.03f, 0.06f, 0.72f));
		vTop.AddChild(_lblEstadoAr);

		_lblTelemetriaAr = new Label { Text = "IMU: calibrando | GPS: buscando | Mapa VPS: 0 cola · 0 subidas" };
		_lblTelemetriaAr.AddThemeColorOverride("font_color", new Color(0.95f, 0.99f, 1.0f));
		_lblTelemetriaAr.AddThemeConstantOverride("outline_size", 2);
		_lblTelemetriaAr.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.03f, 0.06f, 0.70f));
		vTop.AddChild(_lblTelemetriaAr);

		// Rejilla 3 columnas de botones SIN FONDO (solo marco fino semitransparente + texto de contraste dinámico)
		_panelControlesAr = new GridContainer
		{
			Name = "PanelControlesAr",
			Columns = 3,
		};
		_capaHudAr.AddChild(_panelControlesAr);

		StyleBoxFlat CrearEstiloMarcoAr(Color colBorde, float alphaBg = 0.0f, int bordePx = 1)
		{
			return new StyleBoxFlat
			{
				BgColor = new Color(colBorde.R, colBorde.G, colBorde.B, alphaBg),
				BorderColor = colBorde,
				BorderWidthLeft = bordePx, BorderWidthRight = bordePx, BorderWidthTop = bordePx, BorderWidthBottom = bordePx,
				CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
				ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6,
			};
		}

		Button CrearBtnAr(string txt, Color colBorde)
		{
			var b = new Button
			{
				Text = txt,
				FocusMode = Control.FocusModeEnum.None,
				ClipText = false,
			};
			var sbNorm = CrearEstiloMarcoAr(new Color(colBorde.R, colBorde.G, colBorde.B, 0.56f), 0.0f, bordeFino);
			var sbPress = CrearEstiloMarcoAr(new Color(colBorde.R, colBorde.G, colBorde.B, 0.90f), 0.14f, bordeFino + 1);
			_sbBtnAr[b] = sbNorm;
			_sbBtnArPress[b] = sbPress;
			b.AddThemeStyleboxOverride("normal", sbNorm);
			b.AddThemeStyleboxOverride("hover", sbPress);
			b.AddThemeStyleboxOverride("pressed", sbPress);
			b.AddThemeColorOverride("font_color", Colors.White);
			b.AddThemeColorOverride("font_hover_color", Colors.White);
			b.AddThemeColorOverride("font_pressed_color", Colors.White);
			b.AddThemeConstantOverride("outline_size", 2);
			b.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.04f, 0.08f, 0.72f));
			return b;
		}

		// Fila 1: Controles principales en sala (Hostiles ON/OFF, Vista 1ªP/3ªP, Centrar)
		_btnSpawnAr = CrearBtnAr("🎯 HOSTILES: OFF", new Color(0.88f, 0.92f, 0.98f));
		_btnSpawnAr.Pressed += AlternarHostilesAr;
		_panelControlesAr.AddChild(_btnSpawnAr);

		_btnVistaAr = CrearBtnAr("👁 VISTA: 1ªP", new Color(0.45f, 0.94f, 1.0f));
		_btnVistaAr.Pressed += AlternarVistaPersonaAr;
		_panelControlesAr.AddChild(_btnVistaAr);

		_btnRecalibrar = CrearBtnAr("🔄 CENTRAR", new Color(0.60f, 0.94f, 1.0f));
		_btnRecalibrar.Pressed += () =>
		{
			_yawBaseLibreCalibrado = false;
			_jugador?.ResetearOffsetTactilAr();
			_mundo?.Combate?.MostrarAlerta("🔄 VISTA AR RECENTRADA", 1.4f);
		};
		_panelControlesAr.AddChild(_btnRecalibrar);

		// Fila 2: GPS, VR Box, Mapear VPS
		_btnModoGps = CrearBtnAr("🧭 AR LIBRE", new Color(0.45f, 0.96f, 1.0f));
		_btnModoGps.Pressed += AlternarModoGps;
		_panelControlesAr.AddChild(_btnModoGps);

		_btnVrBox = CrearBtnAr("🥽 VR BOX: OFF", new Color(0.84f, 0.68f, 1.0f));
		_btnVrBox.Pressed += AlternarVrBox;
		_panelControlesAr.AddChild(_btnVrBox);

		_btnMapear = CrearBtnAr("📡 MAPEAR: ON", new Color(0.48f, 1.0f, 0.76f));
		_btnMapear.Pressed += AlternarCapturaVps;
		_panelControlesAr.AddChild(_btnMapear);

		// Fila 3: Salir AR + Malla de suelo (invisible por defecto para 0 mareo y máximos FPS; opcional ultra-fina)
		_btnSalirAr = CrearBtnAr("✖ SALIR AR", new Color(1.0f, 0.48f, 0.56f));
		_btnSalirAr.Pressed += () => DesactivarModoAr();
		_panelControlesAr.AddChild(_btnSalirAr);

		_btnSueloAr = CrearBtnAr("🧭 MALLA: OCULTA", new Color(0.32f, 0.96f, 0.88f));
		_btnSueloAr.Pressed += AlternarSueloAr;
		_panelControlesAr.AddChild(_btnSueloAr);

		_btnBiciHd = CrearBtnAr("🚴 BICI HD: OFF", new Color(1.0f, 0.72f, 0.24f));
		_btnBiciHd.Pressed += AlternarModoBiciHd;
		_panelControlesAr.AddChild(_btnBiciHd);

		// Banner destacado de Side Quest AR justo debajo de la rejilla 3x3
		_btnPerimetroAr = CrearBtnAr("🎖️ SIDE QUEST: OPERACIÓN PERÍMETRO REAL", new Color(1.0f, 0.84f, 0.26f));
		_btnPerimetroAr.Pressed += AlternarOperacionPerimetroAr;
		_capaHudAr.AddChild(_btnPerimetroAr);

		// Banner destacado de COLISIÓN en el menú AR
		_btnColisionAr = CrearBtnAr("💥 COLISIÓN", new Color(1.0f, 0.32f, 0.36f));
		_btnColisionAr.Pressed += AlternarColisionAr;
		_capaHudAr.AddChild(_btnColisionAr);

		CallDeferred(MethodName.ActualizarLayoutHudAr);
	}

	private void ActualizarLayoutHudAr()
	{
		var vp = GetViewport();
		if (vp == null || _panelTopAr == null || _panelControlesAr == null) return;
		Vector2 sz = vp.GetVisibleRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultViewportHud = sz;

		// En Moto G15 (2400x1080) esc ≈ 2.0 -> botones ~340x82 px con letra 25px, 100% legibles!
		// En PC (1280x720) esc ≈ 1.08 -> botones ~184x44 px con letra 14px.
		float esc = _esAndroid
			? Mathf.Clamp(sz.Y / 540.0f, 1.45f, 2.25f)
			: Mathf.Clamp(sz.Y / 680.0f, 1.0f, 1.40f);

		float mX = Mathf.Round(16.0f * esc);
		float topY = Mathf.Round(12.0f * esc);
		float topH = Mathf.Round(56.0f * esc);

		int btnW = Mathf.RoundToInt((_esAndroid ? 186.0f : 176.0f) * esc);
		int btnH = Mathf.RoundToInt((_esAndroid ? 38.0f : 36.0f) * esc);
		int fsBtn = Mathf.Max(13, Mathf.RoundToInt((_esAndroid ? 12.2f : 12.5f) * esc));
		int sep = Mathf.RoundToInt(8.0f * esc);
		float gridW = btnW * 3 + sep * 2;

		// Acotar la barra superior al ancho del bloque izquierdo (deja 100% libre arriba-derecha para MOTO, T-72, ZOOM y ARMAS!)
		float topW = Mathf.Min(sz.X * 0.56f, Mathf.Max(gridW, sz.X * 0.48f));
		_panelTopAr.Position = new Vector2(mX, topY);
		_panelTopAr.Size = new Vector2(topW, topH);
		_panelTopAr.CustomMinimumSize = new Vector2(topW, topH);

		int fsTit = Mathf.Max(13, Mathf.RoundToInt(12.6f * esc));
		int fsSub = Mathf.Max(11, Mathf.RoundToInt(10.8f * esc));
		_lblEstadoAr?.AddThemeFontSizeOverride("font_size", fsTit);
		_lblTelemetriaAr?.AddThemeFontSizeOverride("font_size", fsSub);

		_panelControlesAr.AddThemeConstantOverride("h_separation", sep);
		_panelControlesAr.AddThemeConstantOverride("v_separation", sep);

		Button[] botones = { _btnSpawnAr, _btnVistaAr, _btnRecalibrar, _btnModoGps, _btnVrBox, _btnMapear, _btnSalirAr, _btnSueloAr, _btnBiciHd };
		foreach (var b in botones)
		{
			if (b == null) continue;
			b.CustomMinimumSize = new Vector2(btnW, btnH);
			b.AddThemeFontSizeOverride("font_size", fsBtn);
		}

		// Rejilla 3x3 arriba-izquierda (libre arriba del joystick y dejando toda la mitad derecha despejada para vehículos y combate!)
		float gridY = topY + topH + Mathf.Round(10.0f * esc);
		float gridH = btnH * 3 + sep * 2;
		_panelControlesAr.Position = new Vector2(mX, gridY);
		_panelControlesAr.Size = new Vector2(gridW, gridH);

		if (_btnPerimetroAr != null)
		{
			float qH = btnH + Mathf.Round(4.0f * esc);
			_btnPerimetroAr.Position = new Vector2(mX, gridY + gridH + sep);
			_btnPerimetroAr.Size = new Vector2(gridW, qH);
			_btnPerimetroAr.CustomMinimumSize = new Vector2(gridW, qH);
			_btnPerimetroAr.AddThemeFontSizeOverride("font_size", fsBtn);
			if (_btnColisionAr != null)
			{
				_btnColisionAr.Position = new Vector2(mX, gridY + gridH + sep + qH + sep);
				_btnColisionAr.Size = new Vector2(gridW, qH);
				_btnColisionAr.CustomMinimumSize = new Vector2(gridW, qH);
				_btnColisionAr.AddThemeFontSizeOverride("font_size", fsBtn);
			}
		}
	}

	private void ConstruirOverlayVrStereo()
	{
		_capaVrStereo = new CanvasLayer { Name = "CapaVrBoxStereo", Layer = 88, Visible = false };
		AddChild(_capaVrStereo);

		_contenedorVr = new HBoxContainer { Name = "ContenedorVrOjos", MouseFilter = Control.MouseFilterEnum.Ignore };
		_contenedorVr.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_contenedorVr.AddThemeConstantOverride("separation", 0);
		_capaVrStereo.AddChild(_contenedorVr);

		SubViewport CrearOjoVr(string nombre, out Camera3D cam, out MeshInstance3D quadOjo)
		{
			var svc = new SubViewportContainer
			{
				Name = $"{nombre}_Container",
				Stretch = true,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				SizeFlagsVertical = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			var svp = new SubViewport
			{
				Name = nombre,
				HandleInputLocally = false,
				RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
				Scaling3DScale = _esAndroid ? 0.72f : 0.85f,
			};
			cam = new Camera3D
			{
				Name = $"{nombre}_Cam",
				Fov = 86.0f,
				Near = 0.08f,
				Far = 180.0f,
				Current = true,
			};
			quadOjo = CrearQuadFondoCamara($"{nombre}_FondoCam");
			cam.AddChild(quadOjo);
			svp.AddChild(cam);
			svc.AddChild(svp);
			_contenedorVr.AddChild(svc);
			return svp;
		}

		_vpIzq = CrearOjoVr("OjoVrIzq", out _camVrIzq, out _quadCamVrIzq);
		_vpDer = CrearOjoVr("OjoVrDer", out _camVrDer, out _quadCamVrDer);

		// Máscara óptica limpia VR Box (divisor central + retículas en ambos lentes)
		_overlayOpticaVr = new Control { Name = "OpticaVrOverlay", MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayOpticaVr.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayOpticaVr.Draw += DibujarOpticaVrBox;
		_capaVrStereo.AddChild(_overlayOpticaVr);
	}

	private void DibujarOpticaVrBox()
	{
		if (_overlayOpticaVr == null || !ModoVrBox) return;
		Vector2 sz = _overlayOpticaVr.Size;
		float midX = sz.X * 0.5f;
		_overlayOpticaVr.DrawRect(new Rect2(midX - 4.0f, 0.0f, 8.0f, sz.Y), new Color(0.0f, 0.0f, 0.0f, 0.96f), true);
		Color colRet = new Color(0.32f, 1.0f, 0.90f, 0.88f);
		float[] centrosX = { sz.X * 0.25f, sz.X * 0.75f };
		float cy = sz.Y * 0.5f;
		foreach (float cx in centrosX)
		{
			_overlayOpticaVr.DrawArc(new Vector2(cx, cy), 14.0f, 0, Mathf.Tau, 20, colRet, 2.2f);
			_overlayOpticaVr.DrawCircle(new Vector2(cx, cy), 3.0f, colRet);
			_overlayOpticaVr.DrawLine(new Vector2(cx - 24, cy), new Vector2(cx - 16, cy), colRet, 2.0f);
			_overlayOpticaVr.DrawLine(new Vector2(cx + 16, cy), new Vector2(cx + 24, cy), colRet, 2.0f);
			_overlayOpticaVr.DrawLine(new Vector2(cx, cy - 24), new Vector2(cx, cy - 16), colRet, 2.0f);
			_overlayOpticaVr.DrawLine(new Vector2(cx, cy + 16), new Vector2(cx, cy + 24), colRet, 2.0f);
		}
	}

	private void AsegurarSueloFisicoArGlobal(Vector3 refPos, float ySuelo)
	{
		_ySueloAr = ySuelo;
		// Retirar el suelo provisional de arranque si existía para mantener 1 solo StaticBody3D plano infinito global
		var sueloBoot = _mundo?.GetNodeOrNull<Node>("SueloArBaseFastBoot");
		if (sueloBoot != null && IsInstanceValid(sueloBoot)) sueloBoot.QueueFree();

		if (_sueloFisicoArGlobal == null || !IsInstanceValid(_sueloFisicoArGlobal))
		{
			_sueloFisicoArGlobal = new StaticBody3D
			{
				Name = "SueloFisicoArGlobal",
				CollisionLayer = 1,
				CollisionMask = 0,
			};
			_sueloFisicoArGlobal.AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(4000.0f, 2.0f, 4000.0f) },
			});
			AddChild(_sueloFisicoArGlobal);
		}
		_sueloFisicoArGlobal.GlobalPosition = new Vector3(refPos.X, _ySueloAr - 1.0f, refPos.Z);
	}

	private void LiberarSueloFisicoArGlobal()
	{
		if (_sueloFisicoArGlobal != null && IsInstanceValid(_sueloFisicoArGlobal))
		{
			_sueloFisicoArGlobal.QueueFree();
		}
		_sueloFisicoArGlobal = null;
	}

	public void ActivarModoAr(bool iniciarEnGps = false)
	{
		if (ArActivo) return;

		// Calcular altura exacta del suelo plano invisible ANTES de desactivar superficies irregulares de la ciudad
		Vector3 posIniJug = _jugador != null ? _jugador.GlobalPosition : Vector3.Zero;
		float ySueloCalc = 0.0f;
		if (_mundo != null && !_mundo.EsBootLigeroAr && _jugador != null)
		{
			ySueloCalc = _jugador.IsOnFloor()
				? posIniJug.Y
				: _mundo.ObtenerAlturaSuelo(posIniJug.X, posIniJug.Z);
		}

		ArActivo = true;
		ModoGpsReal = iniciarEnGps;
		ModoVrBox = false;
		_yawBaseLibreCalibrado = false;
		_tieneFrameCamara = false;
		_ultimoFrameId = -1;
		_camW = 0;
		_camH = 0;
		_lumGridLista = false;
		_jpegAsyncPendiente = false;
		_acumGpsPoll = 0.5f;
		_acumOverlayAmenazas = 0.0f;
		_ultStatusLog = "";
		_ultTextoEstadoUi = "";
		_ultTextoTelemetriaUi = "";
		_estadoClaroUi.Clear();
		_estadoActivoBtn.Clear();
		_ultimoHashClaroTactil = -1;
		_hostilesArActivos = false;
		_timerRespawnHostilesAr = 0.0f;
		_acumCheckHostilesAr = 0.0f;
		_ultConteoHostilesUi = -1;
		SueloArActivo = false;
		if (_sueloTactilAr != null) _sueloTactilAr.Visible = false;

		if (_matFondoCamara != null) _matFondoCamara.AlbedoTexture = _fallbackGridTex;

		// 1. Ocultar geometría pesada y colisiones irregulares de ciudad + crear suelo físico plano invisible global (4000x4000m)
		_mundo?.Combate?.LimpiarEnemigosMundoAbiertoParaAr();
		_mundo?.EstablecerModoArEntorno(true);
		AsegurarSueloFisicoArGlobal(posIniJug, ySueloCalc);
		if (_jugador != null)
		{
			_jugador.GlobalPosition = new Vector3(posIniJug.X, _ySueloAr + 0.04f, posIniJug.Z);
			_jugador.Velocity = Vector3.Zero;
		}

		// 2. Iluminación diurna AR dedicada (para que arma, manos, avatar 3P y hostiles jamás se vean negros de noche!)
		if (_mundo?.EntornoMundo?.Environment != null)
		{
			var env = _mundo.EntornoMundo.Environment;
			_nieblaOriginal = env.FogEnabled;
			_ambSourceOriginal = env.AmbientLightSource;
			_ambColorOriginal = env.AmbientLightColor;
			_ambEnergyOriginal = env.AmbientLightEnergy;
			env.FogEnabled = false;
			env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
			env.AmbientLightColor = new Color(0.96f, 0.98f, 1.0f);
			env.AmbientLightEnergy = 1.38f;
		}
		if (_luzAr != null) _luzAr.Visible = true;
		if (_mundo?.Clima != null) _mundo.Clima.PausarSkyPorAr = true;

		// 3. Habilitar modo AR a pie (1ªP inicial, alternable a 3ªP) + anclar Quad de cámara viva en la cámara 3D
		_jugador?.EstablecerModoArActivo(true);
		AsegurarQuadEnCamaraPrincipal();
		if (_quadCamPrincipal != null) _quadCamPrincipal.Visible = true;

		// 4. Arrancar puente nativo Android (Camera2 640x360 16:9 nítido + 9-DoF + GPS)
		if (_bridgeAndroid != null)
		{
			bool permCam = _bridgeAndroid.Call("hasCameraPermission").AsBool();
			if (!permCam)
			{
				_esperandoPermisos = true;
				_timerReintentoPermisos = 0.0f;
				_bridgeAndroid.Call("requestPermissions");
			}
			else
			{
				_esperandoPermisos = false;
				_bridgeAndroid.Call("startAr", 640, 360);
			}
		}

		ConstruirMarcadoresGps3D();
		ActualizarTextosBotones();
		ActualizarLayoutHudAr();
		if (_capaHudAr != null) _capaHudAr.Visible = true;

		string stIni = _bridgeAndroid != null ? _bridgeAndroid.Call("getStatusText").AsString() : "SIN_BRIDGE";
		TelemetriaLive.Info("AR", $"MODO_AR_ACTIVADO | android={_esAndroid} bridge={_bridgeAndroid != null} status={stIni} gps={ModoGpsReal}");
	}

	public void ActivarModoArConSideQuest()
	{
		if (!ArActivo) ActivarModoAr(false);
		ColisionAr?.DetenerMision(silencioso: true);
		_hostilesArActivos = false;
		LimpiarHostilesAr();
		OperacionAr?.IniciarMision();
		ActualizarTextosBotones();
	}

	public void ActivarModoArConColision()
	{
		if (!ArActivo) ActivarModoAr(false);
		OperacionAr?.DetenerMision(silencioso: true);
		_hostilesArActivos = false;
		LimpiarHostilesAr();
		ColisionAr?.IniciarMision();
		ActualizarTextosBotones();
	}

	private void AlternarColisionAr()
	{
		if (!ArActivo || ColisionAr == null) return;
		if (ColisionAr.Activa)
		{
			ColisionAr.DetenerMision(silencioso: false);
		}
		else
		{
			OperacionAr?.DetenerMision(silencioso: true);
			if (_hostilesArActivos)
			{
				_hostilesArActivos = false;
				LimpiarHostilesAr();
			}
			ColisionAr.IniciarMision();
		}
		ActualizarTextosBotones();
	}

	public void NotificarCambioColisionAr()
	{
		bool colAct = ColisionAr != null && ColisionAr.Activa;
		if (_panelTopAr != null) _panelTopAr.Visible = !colAct;
		if (_panelControlesAr != null) _panelControlesAr.Visible = !colAct;
		if (_btnPerimetroAr != null) _btnPerimetroAr.Visible = !colAct;
		if (_btnColisionAr != null) _btnColisionAr.Visible = !colAct;
		ActualizarTextosBotones();
		_overlayAmenazasAr?.QueueRedraw();
	}

	public void AplicarIluminacionHorarioRealColision()
	{
		// Horario real local para COLISIÓN AR (sin otros climas, siempre legible sobre la cámara AR)
		DateTime ahora = DateTime.Now;
		float hora = ahora.Hour + ahora.Minute / 60.0f;
		Color colAmb;
		float eneAmb;
		Color colLuz;
		float eneLuz;
		float elevDeg;

		if (hora >= 6.0f && hora < 8.5f) // Amanecer
		{
			colAmb = new Color(1.00f, 0.88f, 0.78f); eneAmb = 1.22f;
			colLuz = new Color(1.00f, 0.82f, 0.64f); eneLuz = 1.25f; elevDeg = -28.0f;
		}
		else if (hora >= 8.5f && hora < 16.5f) // Día real
		{
			colAmb = new Color(0.96f, 0.98f, 1.00f); eneAmb = 1.38f;
			colLuz = new Color(1.00f, 0.98f, 0.94f); eneLuz = 1.35f; elevDeg = -58.0f;
		}
		else if (hora >= 16.5f && hora < 19.0f) // Atardecer
		{
			colAmb = new Color(1.00f, 0.78f, 0.62f); eneAmb = 1.18f;
			colLuz = new Color(1.00f, 0.66f, 0.44f); eneLuz = 1.22f; elevDeg = -24.0f;
		}
		else // Noche real (visible y nítida en AR sin volverse negra)
		{
			colAmb = new Color(0.62f, 0.72f, 0.92f); eneAmb = 1.04f;
			colLuz = new Color(0.76f, 0.84f, 1.00f); eneLuz = 0.98f; elevDeg = -42.0f;
		}

		if (_mundo?.EntornoMundo?.Environment != null)
		{
			var env = _mundo.EntornoMundo.Environment;
			env.FogEnabled = false;
			env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
			env.AmbientLightColor = colAmb;
			env.AmbientLightEnergy = eneAmb;
		}
		if (_luzAr != null)
		{
			_luzAr.Visible = true;
			_luzAr.LightColor = colLuz;
			_luzAr.LightEnergy = eneLuz;
			_luzAr.RotationDegrees = new Vector3(elevDeg, 35.0f, 0.0f);
		}
	}

	public void RestaurarIluminacionNormalAr()
	{
		if (!ArActivo) return;
		if (_mundo?.EntornoMundo?.Environment != null)
		{
			var env = _mundo.EntornoMundo.Environment;
			env.FogEnabled = false;
			env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
			env.AmbientLightColor = new Color(0.96f, 0.98f, 1.0f);
			env.AmbientLightEnergy = 1.38f;
		}
		if (_luzAr != null)
		{
			_luzAr.Visible = true;
			_luzAr.LightColor = Colors.White;
			_luzAr.LightEnergy = 1.25f;
		}
	}

	private void AlternarOperacionPerimetroAr()
	{
		if (!ArActivo || OperacionAr == null) return;
		ColisionAr?.DetenerMision(silencioso: true);
		if (OperacionAr.Activa)
		{
			OperacionAr.DetenerMision(silencioso: false);
		}
		else
		{
			if (_hostilesArActivos)
			{
				_hostilesArActivos = false;
				LimpiarHostilesAr();
			}
			OperacionAr.IniciarMision();
		}
		ActualizarTextosBotones();
	}

	public void NotificarCambioOperacionPerimetro()
	{
		ActualizarTextosBotones();
		_overlayAmenazasAr?.QueueRedraw();
	}

	public void DesactivarModoAr(bool desdeExitTree = false)
	{
		if (!ArActivo) return;
		ColisionAr?.DetenerMision(silencioso: true);
		OperacionAr?.DetenerMision(silencioso: true);
		ArActivo = false;
		_esperandoPermisos = false;
		_hostilesArActivos = false;
		EstablecerVrBox(false);

		if (_quadCamPrincipal != null && IsInstanceValid(_quadCamPrincipal))
			_quadCamPrincipal.Visible = false;
		if (_luzAr != null) _luzAr.Visible = false;

		if (_bridgeAndroid != null)
		{
			try { _bridgeAndroid.Call("stopAr"); } catch { }
		}

		if (_mundo?.EntornoMundo?.Environment != null)
		{
			var env = _mundo.EntornoMundo.Environment;
			env.FogEnabled = _nieblaOriginal;
			env.AmbientLightSource = _ambSourceOriginal;
			env.AmbientLightColor = _ambColorOriginal;
			env.AmbientLightEnergy = _ambEnergyOriginal;
		}
		if (_mundo?.Clima != null) _mundo.Clima.PausarSkyPorAr = false;
		LiberarSueloFisicoArGlobal();
		_mundo?.EstablecerModoArEntorno(false);
		_jugador?.EstablecerModoArActivo(false);
		if (!desdeExitTree && _mundo != null && !_mundo.EsBootLigeroAr && _jugador != null && IsInstanceValid(_jugador))
		{
			_jugador.GlobalPosition = _mundo.AjustarPuntoASuperficieExacta(_jugador.GlobalPosition, 12.0f, 40.0f, 0.08f);
			_jugador.Velocity = Vector3.Zero;
		}

		LimpiarMarcadoresGps3D();
		LimpiarHostilesAr();
		SueloArActivo = false;
		if (ModoBiciHdActivo)
		{
			ModoBiciHdActivo = false;
			if (_cola != null) _cola.ModoBiciHd = false;
			DisplayServer.ScreenSetKeepOn(false);
		}
		_jpegAsyncPendiente = false;
		if (_sueloTactilAr != null) _sueloTactilAr.Visible = false;
		if (_canalEnjambreDronesAr != null && _canalEnjambreDronesAr.Playing) _canalEnjambreDronesAr.Stop();
		_overlayAmenazasAr?.QueueRedraw();
		if (_capaHudAr != null) _capaHudAr.Visible = false;
		if (SistemaMisiones.EnModoArMixta)
		{
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
		}
		TelemetriaLive.Info("AR", "MODO_AR_DESACTIVADO");
		if (!desdeExitTree && _mundo != null && _mundo.EsBootLigeroAr)
		{
			_jugador?.VolverALobbyMovil();
		}
	}

	public override void _ExitTree()
	{
		if (ArActivo) DesactivarModoAr(desdeExitTree: true);
	}

	private void AlternarModoGps()
	{
		ModoGpsReal = !ModoGpsReal;
		_yawBaseLibreCalibrado = false;
		ActualizarTextosBotones();
	}

	private void AlternarVrBox()
	{
		EstablecerVrBox(!ModoVrBox);
		ActualizarTextosBotones();
	}

	private void EstablecerVrBox(bool activo)
	{
		ModoVrBox = activo;
		if (_capaVrStereo != null) _capaVrStereo.Visible = activo;
		if (_quadCamVrIzq != null) _quadCamVrIzq.Visible = activo;
		if (_quadCamVrDer != null) _quadCamVrDer.Visible = activo;
		if (_vpIzq != null && _vpDer != null)
		{
			var w3d = GetWorld3D();
			_vpIzq.World3D = activo ? w3d : null;
			_vpDer.World3D = activo ? w3d : null;
			var upd = activo ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
			_vpIzq.RenderTargetUpdateMode = upd;
			_vpDer.RenderTargetUpdateMode = upd;
		}
		_overlayOpticaVr?.QueueRedraw();
	}

	private void AlternarCapturaVps()
	{
		if (_cola != null) _cola.CapturaActiva = !_cola.CapturaActiva;
		ActualizarTextosBotones();
	}

	private void AlternarModoBiciHd()
	{
		ModoBiciHdActivo = !ModoBiciHdActivo;
		if (_cola != null)
		{
			_cola.ModoBiciHd = ModoBiciHdActivo;
			if (ModoBiciHdActivo) _cola.CapturaActiva = true;
		}
		if (ModoBiciHdActivo)
		{
			ModoGpsReal = true; // Auto-activar GPS real para georreferenciar cada casa al pedalear!
			DisplayServer.ScreenSetKeepOn(true); // Mantener pantalla encendida manos libres en el soporte de bicicleta
			_mundo?.Combate?.MostrarAlerta("🔴 MAPEO BICI HD ACTIVADO · Fotos HD (1280×720) + GPS automáticas cada 2s · ¡A pedalear!", 3.2f);
		}
		else
		{
			DisplayServer.ScreenSetKeepOn(false);
			int nFotos = _cola?.FotosBiciSesion ?? 0;
			_mundo?.Combate?.MostrarAlerta($"🚴 MAPEO BICI HD DETENIDO ({nFotos} fotos guardadas/subiendo al VPS)", 2.6f);
		}
		ActualizarTextosBotones();
	}

	private void AlternarSueloAr()
	{
		SueloArActivo = !SueloArActivo;
		if (_sueloTactilAr != null) _sueloTactilAr.Visible = SueloArActivo;
		_mundo?.Combate?.MostrarAlerta(
			SueloArActivo ? "🧭 MALLA AR: ULTRA-FINA (hilo mínimo sin mareo)" : "🧭 MALLA AR: INVISIBLE (suelo físico activo · máx FPS)",
			1.6f);
		ActualizarTextosBotones();
	}

	private void ConstruirSueloTactilAr()
	{
		// Malla de suelo opcional: INVISIBLE por defecto; al activarse es un hilo ultra-delgado (~1px) y muy tenue
		// sin anillos, sin ondas pulsantes, sin motas flotantes ni zoom de cámara (0 mareo y mínimo fill-rate en Mali-G52).
		var sh = new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
uniform vec2 uv_offset = vec2(0.0);
uniform vec4 grid_color : source_color = vec4(0.35, 0.92, 0.88, 0.14);
uniform vec4 major_color : source_color = vec4(0.62, 0.98, 0.95, 0.24);
void fragment() {
	vec2 centered = (UV - vec2(0.5)) * 18.0;
	float dist = length(centered);
	float fade = (1.0 - smoothstep(2.5, 8.5, dist)) * smoothstep(0.6, 1.8, dist);
	if (fade <= 0.005) discard;
	vec2 p = (centered + uv_offset) * 0.5; // 1 celda cada 2m (calmada, cero parpadeo)
	vec2 g1 = abs(fract(p - 0.5) - 0.5);
	float l1 = 1.0 - smoothstep(0.004, 0.011, min(g1.x, g1.y));
	vec2 g4 = abs(fract(p * 0.25 - 0.5) - 0.5);
	float l4 = 1.0 - smoothstep(0.0025, 0.007, min(g4.x, g4.y));
	float alpha = max(l1 * grid_color.a, l4 * major_color.a) * fade;
	if (alpha <= 0.004) discard;
	ALBEDO = mix(grid_color.rgb, major_color.rgb, clamp(l4, 0.0, 1.0));
	ALPHA = alpha;
}"
		};
		_matSueloTactilAr = new ShaderMaterial { Shader = sh };
		_sueloTactilAr = new MeshInstance3D
		{
			Name = "SueloTactilHolograficoAr",
			Mesh = new PlaneMesh { Size = new Vector2(18.0f, 18.0f) },
			MaterialOverride = _matSueloTactilAr,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		AddChild(_sueloTactilAr);
	}

	private void DibujarOverlayAmenazasYVelocidadAr()
	{
		if (_overlayAmenazasAr == null || !ArActivo || ModoVrBox) return;
		Vector2 sz = _overlayAmenazasAr.Size;
		if (sz.X < 64.0f || sz.Y < 64.0f) return;
		Vector2 centro = sz * 0.5f;

		// Radar direccional 360° limpio para enemigos fuera del campo visual (AR Libre + Side Quest Operación Perímetro Real)
		bool opActiva = OperacionAr != null && OperacionAr.Activa;
		if ((!_hostilesArActivos && !opActiva) || _jugador == null) return;
		Camera3D cam = ObtenerCamaraActivaAr();
		if (cam == null || !IsInstanceValid(cam)) return;

		float radioAnillo = Mathf.Min(sz.X, sz.Y) * 0.30f;
		var font = ThemeDB.FallbackFont;
		int fs = _esAndroid ? 20 : 13;

		void DibujarFlechaAmenaza(Vector3 posMundo, Color col, bool urgente)
		{
			Vector3 rel = cam.GlobalTransform.AffineInverse() * posMundo;
			// Si está enfrente dentro del centro visible, no ensuciar con flecha redundante
			if (rel.Z < -0.25f)
			{
				Vector2 proj = cam.UnprojectPosition(posMundo);
				if (proj.X > sz.X * 0.08f && proj.X < sz.X * 0.92f && proj.Y > sz.Y * 0.08f && proj.Y < sz.Y * 0.92f)
					return;
			}

			Vector2 dir2 = new Vector2(rel.X, -rel.Y);
			if (dir2.LengthSquared() < 0.0001f) dir2 = Vector2.Down;
			dir2 = dir2.Normalized();
			Vector2 perp = new Vector2(-dir2.Y, dir2.X);

			float pulso = urgente ? (0.72f + 0.28f * Mathf.Abs(Mathf.Sin(_tiempoAr * 11.0f))) : 0.88f;
			Color c = new Color(col.R, col.G, col.B, pulso);
			float tam = (_esAndroid ? 18.0f : 11.0f) * (urgente ? 1.22f : 1.0f);

			Vector2 punta = centro + dir2 * (radioAnillo + tam);
			Vector2 baseIzq = centro + dir2 * (radioAnillo - tam * 0.45f) + perp * (tam * 0.68f);
			Vector2 baseDer = centro + dir2 * (radioAnillo - tam * 0.45f) - perp * (tam * 0.68f);
			_overlayAmenazasAr.DrawColoredPolygon(new[] { punta, baseIzq, baseDer }, c);

			if (font != null)
			{
				float distM = cam.GlobalPosition.DistanceTo(posMundo);
				string dTxt = $"{distM:F0}m";
				Vector2 posTxt = centro + dir2 * (radioAnillo - tam * 1.35f) - new Vector2(14.0f, -5.0f);
				_overlayAmenazasAr.DrawStringOutline(font, posTxt, dTxt, HorizontalAlignment.Left, -1, fs, 3, new Color(0, 0, 0, 0.80f));
				_overlayAmenazasAr.DrawString(font, posTxt, dTxt, HorizontalAlignment.Left, -1, fs, c);
			}
		}

		for (int i = 0; i < _enemigosProcAr.Count; i++)
		{
			var p = _enemigosProcAr[i];
			if (p == null || !IsInstanceValid(p) || p.Muerto || p.EnCaidaFatal) continue;
			DibujarFlechaAmenaza(p.GlobalPosition, p.ColorIndicador360, p.EsAmenazaUrgente);
		}
		for (int i = 0; i < _hostilesAr.Count; i++)
		{
			var e = _hostilesAr[i];
			if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
			DibujarFlechaAmenaza(e.GlobalPosition + Vector3.Up * 1.2f, new Color(1.0f, 0.32f, 0.24f), false);
		}
		if (opActiva)
		{
			var enesOp = OperacionAr.EnemigosActivos;
			for (int i = 0; i < enesOp.Count; i++)
			{
				var p = enesOp[i];
				if (p == null || !IsInstanceValid(p) || p.Muerto || p.EnCaidaFatal) continue;
				DibujarFlechaAmenaza(p.GlobalPosition, p.ColorIndicador360, p.EsAmenazaUrgente);
			}
			var gensOp = OperacionAr.GeneradoresActivos;
			for (int i = 0; i < gensOp.Count; i++)
			{
				var g = gensOp[i];
				if (g == null || !IsInstanceValid(g) || g.Destruido) continue;
				DibujarFlechaAmenaza(g.GlobalPosition, new Color(0.28f, 0.96f, 1.0f), true);
			}
			var cajasOp = OperacionAr.CajasActivas;
			for (int i = 0; i < cajasOp.Count; i++)
			{
				var c = cajasOp[i];
				if (c == null || !IsInstanceValid(c) || c.Recogida) continue;
				DibujarFlechaAmenaza(c.GlobalPosition + Vector3.Up * 0.4f, new Color(0.36f, 1.0f, 0.56f), false);
			}
			if (OperacionAr.PosicionBaliza.HasValue)
			{
				DibujarFlechaAmenaza(OperacionAr.PosicionBaliza.Value, new Color(0.30f, 0.82f, 1.0f), false);
			}
		}
	}

	private void AlternarVistaPersonaAr()
	{
		if (!ArActivo || _jugador == null) return;
		_jugador.AlternarVistaAr();
		ActualizarTextosBotones();
	}

	private void AlternarHostilesAr()
	{
		if (!ArActivo) return;
		if (OperacionAr != null && OperacionAr.Activa)
		{
			OperacionAr.DetenerMision(silencioso: true);
		}
		_hostilesArActivos = !_hostilesArActivos;
		_timerRespawnHostilesAr = 0.0f;
		if (_hostilesArActivos)
		{
			_oleadaAr = 0;
			SpawnearOleadaHostilesAr(esRespawn: false);
		}
		else
		{
			LimpiarHostilesAr();
			if (_canalEnjambreDronesAr != null && _canalEnjambreDronesAr.Playing) _canalEnjambreDronesAr.Stop();
			_overlayAmenazasAr?.QueueRedraw();
			_mundo?.Combate?.MostrarAlerta("🎯 HOSTILES AR: OFF", 1.6f);
		}
		ActualizarTextosBotones();
	}

	private void ActualizarTextosBotones()
	{
		static void SetTxt(Button b, string txt)
		{
			if (b != null && b.Text != txt) b.Text = txt;
		}
		SetTxt(_btnModoGps, ModoGpsReal ? "🌍 AR GPS" : "🧭 AR LIBRE");
		SetTxt(_btnVrBox, ModoVrBox ? "🥽 VR BOX: ON" : "🥽 VR BOX: OFF");
		SetTxt(_btnMapear, (_cola?.CapturaActiva ?? false) ? "📡 MAPEAR: ON" : "📡 MAPEAR: OFF");
		if (_btnVistaAr != null)
		{
			bool en3P = _jugador != null && _jugador.EnTerceraPersona;
			SetTxt(_btnVistaAr, en3P ? "👁 VISTA: 3ªP" : "👁 VISTA: 1ªP");
		}
		if (_btnSpawnAr != null)
		{
			int vivos = _hostilesAr.Count + _enemigosProcAr.Count;
			_ultConteoHostilesUi = vivos;
			SetTxt(_btnSpawnAr, _hostilesArActivos ? $"🎯 HOSTILES: ON ({vivos})" : "🎯 HOSTILES: OFF");
		}
		SetTxt(_btnSueloAr, SueloArActivo ? "🧭 MALLA: FINA" : "🧭 MALLA: OCULTA");
		int fotosBici = _cola?.FotosBiciSesion ?? 0;
		SetTxt(_btnBiciHd, ModoBiciHdActivo ? $"🔴 BICI HD ({fotosBici})" : "🚴 BICI HD: OFF");
		bool opAct = OperacionAr != null && OperacionAr.Activa;
		SetTxt(_btnPerimetroAr, opAct ? "🎖️ PERÍMETRO REAL: EN CURSO (ABORTAR)" : "🎖️ SIDE QUEST: OPERACIÓN PERÍMETRO REAL");
		bool colAct = ColisionAr != null && ColisionAr.Activa;
		SetTxt(_btnColisionAr, colAct ? "💥 COLISIÓN: EN CURSO (SALIR)" : "💥 COLISIÓN");
		ActualizarContrasteDinamicoHudAr(forzar: false);
	}

	private bool EvaluarFondoClaroConHisteresis(Control ctrl, bool forzar)
	{
		float lum = ObtenerLuminanciaFondoEn(ctrl.GetGlobalRect());
		if (forzar || !_estadoClaroUi.TryGetValue(ctrl, out bool prev))
		{
			return lum > 0.52f;
		}
		return prev ? (lum >= 0.44f) : (lum > 0.58f);
	}

	private void AplicarEstiloDinamicoBoton(Button b, bool activo, Color acentoOscuro, Color acentoClaro, bool forzar)
	{
		if (b == null || !_sbBtnAr.TryGetValue(b, out var sb)) return;
		bool fondoClaro = EvaluarFondoClaroConHisteresis(b, forzar);
		bool tieneClaro = _estadoClaroUi.TryGetValue(b, out bool prevClaro);
		bool tieneActivo = _estadoActivoBtn.TryGetValue(b, out bool prevActivo);

		// CERO mutaciones de StyleBox/ThemeOverride si el estado visual no cambió -> elimina el pico de 400ms en Android!
		if (!forzar && tieneClaro && tieneActivo && prevClaro == fondoClaro && prevActivo == activo)
			return;

		_estadoClaroUi[b] = fondoClaro;
		_estadoActivoBtn[b] = activo;

		Color colTxt = activo
			? (fondoClaro ? acentoOscuro : acentoClaro)
			: (fondoClaro ? new Color(0.06f, 0.10f, 0.16f, 0.98f) : new Color(0.96f, 0.99f, 1.00f, 0.98f));
		Color colOut = fondoClaro
			? new Color(1.00f, 1.00f, 1.00f, 0.72f)
			: new Color(0.00f, 0.00f, 0.00f, 0.76f);
		Color colBordeBase = activo
			? (fondoClaro ? acentoOscuro : acentoClaro)
			: (fondoClaro ? new Color(0.10f, 0.18f, 0.28f) : acentoClaro);
		float alphaBorde = activo ? 0.86f : 0.54f;

		sb.BgColor = new Color(0.0f, 0.0f, 0.0f, 0.0f);
		sb.BorderColor = new Color(colBordeBase.R, colBordeBase.G, colBordeBase.B, alphaBorde);
		if (_sbBtnArPress.TryGetValue(b, out var sbP))
		{
			sbP.BgColor = new Color(colBordeBase.R, colBordeBase.G, colBordeBase.B, 0.16f);
			sbP.BorderColor = new Color(colBordeBase.R, colBordeBase.G, colBordeBase.B, 0.95f);
		}
		b.AddThemeColorOverride("font_color", colTxt);
		b.AddThemeColorOverride("font_hover_color", colTxt);
		b.AddThemeColorOverride("font_pressed_color", colTxt);
		b.AddThemeColorOverride("font_outline_color", colOut);
	}

	private void ActualizarContrasteDinamicoHudAr(bool forzar = false)
	{
		if (_panelTopAr != null && _sbTopAr != null)
		{
			bool claroTop = EvaluarFondoClaroConHisteresis(_panelTopAr, forzar);
			bool tienePrevTop = _estadoClaroUi.TryGetValue(_panelTopAr, out bool prevTop);
			if (forzar || !tienePrevTop || prevTop != claroTop)
			{
				_estadoClaroUi[_panelTopAr] = claroTop;
				_sbTopAr.BgColor = new Color(0.0f, 0.0f, 0.0f, 0.0f);
				_sbTopAr.BorderColor = claroTop
					? new Color(0.04f, 0.34f, 0.46f, 0.62f)
					: new Color(0.38f, 0.96f, 1.00f, 0.56f);
				Color outTop = claroTop ? new Color(1.0f, 1.0f, 1.0f, 0.72f) : new Color(0.0f, 0.0f, 0.0f, 0.76f);
				if (_lblEstadoAr != null)
				{
					_lblEstadoAr.AddThemeColorOverride("font_color", claroTop ? new Color(0.02f, 0.32f, 0.38f) : new Color(0.42f, 1.0f, 0.94f));
					_lblEstadoAr.AddThemeColorOverride("font_outline_color", outTop);
				}
				if (_lblTelemetriaAr != null)
				{
					_lblTelemetriaAr.AddThemeColorOverride("font_color", claroTop ? new Color(0.05f, 0.08f, 0.14f) : new Color(0.95f, 0.99f, 1.0f));
					_lblTelemetriaAr.AddThemeColorOverride("font_outline_color", outTop);
				}
			}
		}

		bool en3P = _jugador != null && _jugador.EnTerceraPersona;
		bool mapOn = _cola?.CapturaActiva ?? false;
		AplicarEstiloDinamicoBoton(_btnSpawnAr, _hostilesArActivos, new Color(0.76f, 0.06f, 0.02f), new Color(1.00f, 0.88f, 0.28f), forzar);
		AplicarEstiloDinamicoBoton(_btnVistaAr, en3P, new Color(0.02f, 0.44f, 0.26f), new Color(0.45f, 1.00f, 0.78f), forzar);
		AplicarEstiloDinamicoBoton(_btnRecalibrar, false, new Color(0.06f, 0.28f, 0.46f), new Color(0.55f, 0.94f, 1.00f), forzar);
		AplicarEstiloDinamicoBoton(_btnModoGps, ModoGpsReal, new Color(0.04f, 0.36f, 0.66f), new Color(0.45f, 0.96f, 1.00f), forzar);
		AplicarEstiloDinamicoBoton(_btnVrBox, ModoVrBox, new Color(0.40f, 0.10f, 0.68f), new Color(0.86f, 0.68f, 1.00f), forzar);
		AplicarEstiloDinamicoBoton(_btnMapear, mapOn, new Color(0.02f, 0.44f, 0.26f), new Color(0.48f, 1.00f, 0.76f), forzar);
		AplicarEstiloDinamicoBoton(_btnSalirAr, true, new Color(0.72f, 0.06f, 0.12f), new Color(1.00f, 0.50f, 0.58f), forzar);
		AplicarEstiloDinamicoBoton(_btnSueloAr, SueloArActivo, new Color(0.02f, 0.46f, 0.42f), new Color(0.32f, 1.00f, 0.90f), forzar);
		AplicarEstiloDinamicoBoton(_btnBiciHd, ModoBiciHdActivo, new Color(0.78f, 0.08f, 0.04f), new Color(1.00f, 0.42f, 0.24f), forzar);
		bool opOn = OperacionAr != null && OperacionAr.Activa;
		AplicarEstiloDinamicoBoton(_btnPerimetroAr, opOn, new Color(0.72f, 0.40f, 0.02f), new Color(1.00f, 0.86f, 0.28f), forzar);
		bool colOn = ColisionAr != null && ColisionAr.Activa;
		AplicarEstiloDinamicoBoton(_btnColisionAr, colOn, new Color(0.76f, 0.06f, 0.14f), new Color(1.00f, 0.34f, 0.38f), forzar);

		// Redibujar HUD táctil SOLO si cambió la zona claro/oscuro de alguna celda de luminancia
		int hash = 0;
		for (int i = 0; i < _lumGrid.Length; i++)
		{
			if (_lumGrid[i] > 0.52f) hash |= (1 << i);
		}
		if (forzar || hash != _ultimoHashClaroTactil)
		{
			_ultimoHashClaroTactil = hash;
			_jugador?.RefrescarHudTactilAr();
		}
	}

	private void ConstruirMarcadoresGps3D()
	{
		LimpiarMarcadoresGps3D();
		_raizMarcadoresAr = new Node3D { Name = "MarcadoresGpsAr3D" };
		AddChild(_raizMarcadoresAr);

		var hitos = new (string nombre, Vector2 xz, Color col)[]
		{
			("TORRE CENTRAL",            new Vector2(-73.8f, 311.7f),  new Color(0.32f, 0.96f, 1.0f)),
			("PARQUE SANTOS MICHELENA",  new Vector2(347.8f, 49.8f),   new Color(0.38f, 1.0f, 0.58f)),
			("MINAS GRILL · EL TIUNA",   new Vector2(402.6f, 495.4f),  new Color(1.0f, 0.84f, 0.32f)),
			("BOMBA DE GASOLINA",        new Vector2(133.4f, 440.6f),  new Color(1.0f, 0.54f, 0.30f)),
			("ESTADIO COLMENARES",       new Vector2(801.3f, -99.5f),  new Color(1.0f, 0.92f, 0.36f)),
			("ESTADIO GHERSI PÁEZ",      new Vector2(712.6f, 81.8f),   new Color(0.42f, 0.92f, 1.0f)),
			("MERCADO LIBRE",            new Vector2(974.4f, -87.4f),  new Color(1.0f, 0.64f, 1.0f)),
			("CASA #70 · BASE",          new Vector2(-141.13f, -382.5f),new Color(0.45f, 1.0f, 0.72f)),
		};

		foreach (var h in hitos)
		{
			var lbl = new Label3D
			{
				Text = h.nombre,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0028f,
				FontSize = 30,
				OutlineSize = 7,
				Modulate = h.col,
				OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.94f),
			};
			_raizMarcadoresAr.AddChild(lbl);
			_marcadoresGps3D.Add((lbl, h.xz, h.nombre));
		}
	}

	private void LimpiarMarcadoresGps3D()
	{
		_marcadoresGps3D.Clear();
		if (_raizMarcadoresAr != null && IsInstanceValid(_raizMarcadoresAr)) _raizMarcadoresAr.QueueFree();
		_raizMarcadoresAr = null;
	}

	private void LimpiarHostilesAr()
	{
		foreach (var e in _hostilesAr)
		{
			if (e != null && IsInstanceValid(e)) e.QueueFree();
		}
		_hostilesAr.Clear();
		foreach (var p in _enemigosProcAr)
		{
			if (p != null && IsInstanceValid(p)) p.QueueFree();
		}
		_enemigosProcAr.Clear();
		_colaSpawnProcAr.Clear();
		_timerColaSpawnProcAr = 0.0f;
	}

	public void AplicarExplosionAEnemigosAr(Vector3 centro, float radio, float danoMax, float fuerzaImpulso)
	{
		if (!ArActivo) return;
		OperacionAr?.AplicarExplosion(centro, radio, danoMax, fuerzaImpulso);
		if (_enemigosProcAr.Count == 0) return;
		float rEff = radio + 1.8f;
		float rSq = rEff * rEff;
		for (int i = _enemigosProcAr.Count - 1; i >= 0; i--)
		{
			var e = _enemigosProcAr[i];
			if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
			Vector3 delta = e.GlobalPosition - centro;
			float dSq = delta.LengthSquared();
			if (dSq > rSq) continue;
			float dist = Mathf.Sqrt(dSq);
			float falloff = Mathf.Clamp(1.0f - (dist / rEff), 0.20f, 1.0f);
			Vector3 dir = dist > 0.05f ? (delta / dist) : Vector3.Up;
			e.RecibirDano(danoMax * (0.45f + 0.55f * falloff), centro, (dir + Vector3.Up * 0.45f).Normalized() * (fuerzaImpulso * falloff), esExplosion: true);
		}
	}

	private EnemigoArProcedural InstanciarProceduralAr(TipoEnemigoAr tipo, Vector3 pos, float ang)
	{
		var proc = new EnemigoArProcedural();
		AddChild(proc);
		proc.Inicializar(tipo, pos, ang, _jugador, _mundo.Combate, _mundo.Gestor);
		proc.ObtenerYSueloAr = () => _ySueloAr;
		if (tipo == TipoEnemigoAr.DronNodriza)
		{
			proc.AlDesplegarKamikaze += posDrop =>
			{
				if (!ArActivo || !_hostilesArActivos || _enemigosProcAr.Count >= 10) return;
				var kam = InstanciarProceduralAr(TipoEnemigoAr.DronKamikaze, posDrop, (float)GD.RandRange(0.0, Mathf.Tau));
				_enemigosProcAr.Add(kam);
				_mundo?.Combate?.MostrarAlerta("⚠ ¡LA NODRIZA SOLTÓ UN KAMIKAZE FPV!", 1.5f);
				ActualizarTextosBotones();
			};
		}
		return proc;
	}

	private void SpawnearOleadaHostilesAr(bool esRespawn)
	{
		if (!ArActivo || !_hostilesArActivos || _jugador == null || _mundo == null) return;
		DepurarHostilesArMuertos();
		_oleadaAr++;
		_refuerzoJefeOleadaLanzado = false;

		Camera3D cam = ObtenerCamaraActivaAr();
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);
		float baseAng = Mathf.Atan2(fwd.Z, fwd.X);

		// 1. Infantería en sala frente a ti
		int maxSold = _oleadaAr >= 2 ? 2 : 1;
		int faltanSold = Mathf.Clamp(maxSold - _hostilesAr.Count, 0, maxSold);
		for (int i = 0; i < faltanSold; i++)
		{
			float dist = 4.8f + i * 1.1f;
			float lat = (i == 0 ? -1.6f : 1.7f) + (float)GD.RandRange(-0.25, 0.25);
			Vector3 pos = _jugador.GlobalPosition + fwd * dist + right * lat;
			pos.Y = _ySueloAr + 0.02f;

			var ene = new EnemigoIA();
			AddChild(ene);
			ene.Inicializar(pos, i == 1 || _oleadaAr >= 2, 1, _jugador, _mundo.Combate, _mundo.Gestor, bando: 0);
			ene.ConfigurarModoAr();

			Vector3 dirJug = (_jugador.GlobalPosition - pos) with { Y = 0.0f };
			if (dirJug.LengthSquared() > 0.01f)
			{
				dirJug = dirJug.Normalized();
				ene.Rotation = new Vector3(0.0f, Mathf.Atan2(-dirJug.X, -dirJug.Z), 0.0f);
			}

			var aroSuelo = new MeshInstance3D
			{
				Name = "AroSueloAr",
				Mesh = new TorusMesh { InnerRadius = 0.50f, OuterRadius = 0.66f, Rings = 14, RingSegments = 6 },
				Position = new Vector3(0.0f, 0.07f, 0.0f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = i == 1 ? new Color(1.0f, 0.35f, 0.25f, 0.92f) : new Color(1.0f, 0.92f, 0.28f, 0.92f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				}
			};
			ene.AddChild(aroSuelo);

			var tagAr = new Label3D
			{
				Text = i == 1 ? "🎯 HOSTIL PESADO" : "🎯 HOSTIL AR",
				Position = new Vector3(0.0f, 2.30f, 0.0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0028f,
				FontSize = 28,
				OutlineSize = 7,
				Modulate = i == 1 ? new Color(1.0f, 0.56f, 0.32f) : new Color(1.0f, 0.94f, 0.35f),
				OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.96f),
			};
			ene.AddChild(tagAr);
			_hostilesAr.Add(ene);
		}

		// 2. Oleada 360° con los arquetipos procedurales (6 al inicio + refuerzo Orbe/Nodriza a mitad de oleada para ver los 8!)
		TipoEnemigoAr[] tiposIni = (_oleadaAr == 1)
			? new[]
			{
				TipoEnemigoAr.DronTactico,
				TipoEnemigoAr.DronKamikaze,
				TipoEnemigoAr.DronPesado,
				TipoEnemigoAr.TorretaTripode,
				TipoEnemigoAr.AranaMecanica,
				TipoEnemigoAr.MiniHeliArtillado,
			}
			: new[]
			{
				TipoEnemigoAr.DronTactico,
				TipoEnemigoAr.DronKamikaze,
				TipoEnemigoAr.DronPesado,
				TipoEnemigoAr.OrbeCentinela,
				TipoEnemigoAr.AranaMecanica,
				TipoEnemigoAr.MiniHeliArtillado,
				TipoEnemigoAr.DronNodriza,
			};

		for (int k = 0; k < tiposIni.Length; k++)
		{
			float ang = baseAng + (k - 1) * (Mathf.Tau / tiposIni.Length) + (float)GD.RandRange(-0.18, 0.18);
			float rad = tiposIni[k] switch
			{
				TipoEnemigoAr.DronKamikaze => 8.2f,
				TipoEnemigoAr.DronNodriza => 8.4f,
				TipoEnemigoAr.MiniHeliArtillado => 7.8f,
				TipoEnemigoAr.TorretaTripode => 5.5f,
				TipoEnemigoAr.AranaMecanica => 6.0f,
				_ => 6.4f,
			};
			float alt = (tiposIni[k] == TipoEnemigoAr.TorretaTripode || tiposIni[k] == TipoEnemigoAr.AranaMecanica)
				? 0.02f
				: (tiposIni[k] == TipoEnemigoAr.MiniHeliArtillado || tiposIni[k] == TipoEnemigoAr.DronNodriza
					? (float)GD.RandRange(2.90, 4.10)
					: (float)GD.RandRange(1.75, 3.15));
			Vector3 posProc = new Vector3(
				_jugador.GlobalPosition.X + Mathf.Cos(ang) * rad,
				_ySueloAr + alt,
				_jugador.GlobalPosition.Z + Mathf.Sin(ang) * rad);
			// Escalonar el spawn (1 por 0.10s) para evitar picos de 400-800ms al crear toda la oleada en un solo frame!
			if (k == 0)
			{
				_enemigosProcAr.Add(InstanciarProceduralAr(tiposIni[k], posProc, ang));
			}
			else
			{
				_colaSpawnProcAr.Enqueue((tiposIni[k], posProc, ang));
			}
		}
		_timerColaSpawnProcAr = 0.08f;

		ActualizarTextosBotones();
		_mundo.Combate?.MostrarAlerta(
			esRespawn
				? $"🛸 ¡OLEADA AR #{_oleadaAr}! Enjambre 360° + Jefe Nodriza"
				: "🛸 HOSTILES AR: ON · Drones, Kamikaze, Escudo, Torreta, Araña y Mini-Heli 360°!",
			2.6f);
		TelemetriaLive.Info("AR", $"HOSTILES_AR_OLEADA_{_oleadaAr} | inf={_hostilesAr.Count} proc={_enemigosProcAr.Count}");
	}

	private void DepurarHostilesArMuertos()
	{
		for (int i = _hostilesAr.Count - 1; i >= 0; i--)
		{
			if (_hostilesAr[i] == null || !IsInstanceValid(_hostilesAr[i]) || _hostilesAr[i].Muerto)
			{
				if (_hostilesAr[i] != null && IsInstanceValid(_hostilesAr[i])) _hostilesAr[i].QueueFree();
				_hostilesAr.RemoveAt(i);
			}
		}
		for (int i = _enemigosProcAr.Count - 1; i >= 0; i--)
		{
			if (_enemigosProcAr[i] == null || !IsInstanceValid(_enemigosProcAr[i]) || _enemigosProcAr[i].Muerto)
			{
				if (_enemigosProcAr[i] != null && IsInstanceValid(_enemigosProcAr[i])) _enemigosProcAr[i].QueueFree();
				_enemigosProcAr.RemoveAt(i);
			}
		}
	}

	private void MantenerHostilesArEnSala(float dt)
	{
		if (!_hostilesArActivos || _jugador == null) return;
		_acumCheckHostilesAr += dt;
		if (_acumCheckHostilesAr < 0.35f) return;
		_acumCheckHostilesAr = 0.0f;

		DepurarHostilesArMuertos();
		int totalVivos = _hostilesAr.Count + _enemigosProcAr.Count;
		if (totalVivos != _ultConteoHostilesUi)
		{
			ActualizarTextosBotones();
		}

		// En Oleada 1, al derribar 2 enemigos desplegar refuerzo especial (Orbe Centinela + Dron Nodriza) para vivir los 8 tipos!
		if (_oleadaAr == 1 && !_refuerzoJefeOleadaLanzado && _enemigosProcAr.Count <= 4)
		{
			_refuerzoJefeOleadaLanzado = true;
			Camera3D camR = ObtenerCamaraActivaAr();
			Vector3 fwdR = camR != null ? -camR.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
			fwdR.Y = 0.0f;
			fwdR = fwdR.LengthSquared() > 0.01f ? fwdR.Normalized() : Vector3.Forward;
			float angR = Mathf.Atan2(fwdR.Z, fwdR.X);

			Vector3 posOrbe = new Vector3(_jugador.GlobalPosition.X + Mathf.Cos(angR + 0.7f) * 6.0f, _ySueloAr + 2.35f, _jugador.GlobalPosition.Z + Mathf.Sin(angR + 0.7f) * 6.0f);
			Vector3 posNod = new Vector3(_jugador.GlobalPosition.X + Mathf.Cos(angR - 0.35f) * 8.2f, _ySueloAr + 3.45f, _jugador.GlobalPosition.Z + Mathf.Sin(angR - 0.35f) * 8.2f);
			_enemigosProcAr.Add(InstanciarProceduralAr(TipoEnemigoAr.OrbeCentinela, posOrbe, angR + 0.7f));
			_enemigosProcAr.Add(InstanciarProceduralAr(TipoEnemigoAr.DronNodriza, posNod, angR - 0.35f));
			_mundo?.Combate?.MostrarAlerta("👑 ¡REFUERZO AR: ORBE CENTINELA + DRON NODRIZA!", 2.4f);
			ActualizarTextosBotones();
		}

		// Zumbido sutil del enjambre aéreo cuando hay drones/helicópteros vivos en sala
		if (_canalEnjambreDronesAr != null && _canalEnjambreDronesAr.Stream != null)
		{
			int voladores = 0;
			for (int i = 0; i < _enemigosProcAr.Count; i++)
			{
				if (_enemigosProcAr[i] != null && !_enemigosProcAr[i].Muerto && _enemigosProcAr[i].EsVolador) voladores++;
			}
			if (voladores > 0)
			{
				if (!_canalEnjambreDronesAr.Playing) _canalEnjambreDronesAr.Play();
				_canalEnjambreDronesAr.VolumeDb = Mathf.Lerp(-20.0f, -13.5f, Mathf.Clamp(voladores / 5.0f, 0.0f, 1.0f));
				_canalEnjambreDronesAr.PitchScale = 1.06f + Mathf.Min(voladores, 4) * 0.03f;
			}
			else if (_canalEnjambreDronesAr.Playing)
			{
				_canalEnjambreDronesAr.Stop();
			}
		}

		if (totalVivos == 0)
		{
			_timerRespawnHostilesAr += 0.35f;
			if (_timerRespawnHostilesAr >= 2.2f)
			{
				_timerRespawnHostilesAr = 0.0f;
				SpawnearOleadaHostilesAr(esRespawn: true);
			}
			return;
		}
		_timerRespawnHostilesAr = 0.0f;

		// Si algún hostil terrestre se alejó demasiado (>14m al caminar sentado), reubicarlo suavemente al frente en sala
		Camera3D cam = ObtenerCamaraActivaAr();
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);

		for (int i = 0; i < _hostilesAr.Count; i++)
		{
			var e = _hostilesAr[i];
			float dist = e.GlobalPosition.DistanceTo(_jugador.GlobalPosition);
			if (dist > 14.0f || e.GlobalPosition.Y < _ySueloAr - 1.5f)
			{
				float lat = (i - 1) * 2.1f;
				Vector3 nuevaPos = _jugador.GlobalPosition + fwd * (5.0f + i * 0.8f) + right * lat;
				nuevaPos.Y = _ySueloAr + 0.02f;
				e.GlobalPosition = nuevaPos;
				e.Velocity = Vector3.Zero;
			}
		}
		for (int i = 0; i < _enemigosProcAr.Count; i++)
		{
			var p = _enemigosProcAr[i];
			if (p == null || !IsInstanceValid(p) || p.Muerto || p.EsVolador) continue;
			if (p.GlobalPosition.DistanceTo(_jugador.GlobalPosition) > 14.5f)
			{
				float lat = (i % 2 == 0 ? -2.2f : 2.2f);
				Vector3 np = _jugador.GlobalPosition + fwd * 6.2f + right * lat;
				np.Y = _ySueloAr + 0.02f;
				p.GlobalPosition = np;
			}
		}
	}

	private void ActualizarSueloYTreadmillAr(float dt)
	{
		if (_sueloTactilAr == null || _jugador == null) return;
		bool activo = SueloArActivo && ArActivo;
		if (_sueloTactilAr.Visible != activo) _sueloTactilAr.Visible = activo;
		if (!activo) return;

		Vector3 posJ = _jugador.GlobalPosition;
		_sueloTactilAr.GlobalPosition = new Vector3(posJ.X, _ySueloAr + 0.02f, posJ.Z);
		Vector2 nuevoOffset = new Vector2(posJ.X, posJ.Z);
		if (nuevoOffset.DistanceSquaredTo(_uvOffsetSueloAr) > 0.0001f)
		{
			_uvOffsetSueloAr = nuevoOffset;
			_matSueloTactilAr?.SetShaderParameter("uv_offset", _uvOffsetSueloAr);
		}
	}

	public override void _Process(double delta)
	{
		if (!ArActivo) return;
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);
		_tiempoAr += dt;
		_cola?.Tick(dt);

		// Suelo físico plano invisible infinito global para TODOS los modos AR (re-centrado cada 400m + bloqueo anti-caída!)
		if (_jugador != null && IsInstanceValid(_jugador))
		{
			if (_sueloFisicoArGlobal != null && IsInstanceValid(_sueloFisicoArGlobal))
			{
				Vector2 dS = new Vector2(
					_jugador.GlobalPosition.X - _sueloFisicoArGlobal.GlobalPosition.X,
					_jugador.GlobalPosition.Z - _sueloFisicoArGlobal.GlobalPosition.Z);
				if (dS.LengthSquared() > 400.0f * 400.0f)
				{
					_sueloFisicoArGlobal.GlobalPosition = new Vector3(_jugador.GlobalPosition.X, _ySueloAr - 1.0f, _jugador.GlobalPosition.Z);
				}
			}
			if (!_jugador.EnVehiculo && !_jugador.EnModoDron && _jugador.GlobalPosition.Y < _ySueloAr - 0.12f)
			{
				Vector3 pJ = _jugador.GlobalPosition;
				_jugador.GlobalPosition = new Vector3(pJ.X, _ySueloAr + 0.04f, pJ.Z);
				if (_jugador.Velocity.Y < 0.0f)
				{
					_jugador.Velocity = new Vector3(_jugador.Velocity.X, 0.0f, _jugador.Velocity.Z);
				}
			}
		}

		// Reajustar HUD si cambió el tamaño del viewport + mantener Quad anclado a la cámara activa (1ªP o 3ªP) sin zoom que maree
		var vpMain = GetViewport();
		if (vpMain != null)
		{
			Vector2 szNow = vpMain.GetVisibleRect().Size;
			if (szNow.DistanceSquaredTo(_ultViewportHud) > 4.0f) ActualizarLayoutHudAr();
			AsegurarQuadEnCamaraPrincipal();
			Camera3D camAct = ObtenerCamaraActivaAr();
			if (_quadCamPrincipal != null && camAct != null)
			{
				_quadCamPrincipal.Visible = !ModoVrBox;
				float aspect = szNow.Y > 1.0f ? szNow.X / szNow.Y : 16.0f / 9.0f;
				float camAsp = (_camW > 0 && _camH > 0) ? (_camW / (float)_camH) : 0.0f;
				AjustarQuadAFrustum(_quadCamPrincipal, camAct, aspect, 1.0f, camAsp);
			}
		}

		// Drenar cola escalonada de spawn AR (1 enemigo cada 0.10s -> 0 tirones al activar HOSTILES: ON!)
		if (_hostilesArActivos && _colaSpawnProcAr.Count > 0)
		{
			_timerColaSpawnProcAr -= dt;
			if (_timerColaSpawnProcAr <= 0.0f)
			{
				_timerColaSpawnProcAr = 0.10f;
				var item = _colaSpawnProcAr.Dequeue();
				_enemigosProcAr.Add(InstanciarProceduralAr(item.tipo, item.pos, item.ang));
				ActualizarTextosBotones();
			}
		}

		// Mantener oleada de hostiles AR visible en sala si el toggle está en ON + malla ultra-fina opcional + radar 360° (~18 Hz)
		MantenerHostilesArEnSala(dt);
		ActualizarSueloYTreadmillAr(dt);
		if (_overlayAmenazasAr != null && (_hostilesArActivos || (OperacionAr != null && OperacionAr.Activa)) && !ModoVrBox)
		{
			_acumOverlayAmenazas += dt;
			if (_acumOverlayAmenazas >= 0.055f)
			{
				_acumOverlayAmenazas = 0.0f;
				_overlayAmenazasAr.QueueRedraw();
			}
		}

		// Actualizar contraste dinámico solo cada 0.45s (y solo mutar estilos si cambia claro/oscuro real -> 0 picos de CPU!)
		_acumContrasteUi += dt;
		if (_acumContrasteUi >= 0.45f)
		{
			_acumContrasteUi = 0.0f;
			ActualizarContrasteDinamicoHudAr(forzar: false);
		}

		// 1. Reintento automático tras otorgar permiso de cámara en Android
		if (_esperandoPermisos && _bridgeAndroid != null)
		{
			_timerReintentoPermisos += dt;
			if (_timerReintentoPermisos >= 0.75f)
			{
				_timerReintentoPermisos = 0.0f;
				if (_bridgeAndroid.Call("hasCameraPermission").AsBool())
				{
					_esperandoPermisos = false;
					_bridgeAndroid.Call("startAr", 640, 360);
				}
			}
		}

		// 2. Actualizar textura viva de la cámara trasera Android con doble búfer de ImageTexture (0 stall Mali-G52!)
		if (_bridgeAndroid != null && !_esperandoPermisos)
		{
			int fid = _bridgeAndroid.Call("getFrameCounter").AsInt32();
			if (fid != _ultimoFrameId && fid > 0)
			{
				_ultimoFrameId = fid;
				byte[] rgb = _bridgeAndroid.Call("getLatestRgbFrame").AsByteArray();
				if (rgb != null && rgb.Length > 0)
				{
					if (_camW <= 0 || _camH <= 0 || rgb.Length != _camW * _camH * 3)
					{
						_camW = _bridgeAndroid.Call("getFrameWidth").AsInt32();
						_camH = _bridgeAndroid.Call("getFrameHeight").AsInt32();
					}
					int w = _camW;
					int h = _camH;
					if (w > 0 && h > 0 && rgb.Length == w * h * 3)
					{
						ActualizarRejillaLuminanciaDesdeRgb(rgb, w, h);
						if (_camImage == null || _camImage.GetWidth() != w || _camImage.GetHeight() != h)
						{
							_camImage = Image.CreateFromData(w, h, false, Image.Format.Rgb8, rgb);
							_camTextureA = ImageTexture.CreateFromImage(_camImage);
							_camTextureB = ImageTexture.CreateFromImage(_camImage);
							_usarTexB = false;
							if (_matFondoCamara != null) _matFondoCamara.AlbedoTexture = _camTextureA;
						}
						else
						{
							_camImage.SetData(w, h, false, Image.Format.Rgb8, rgb);
							_usarTexB = !_usarTexB;
							ImageTexture dstTex = _usarTexB ? _camTextureB : _camTextureA;
							dstTex.Update(_camImage);
							if (_matFondoCamara != null) _matFondoCamara.AlbedoTexture = dstTex;
						}
						if (!_tieneFrameCamara)
						{
							_tieneFrameCamara = true;
							TelemetriaLive.Info("AR", $"CAMARA_PRIMER_FRAME_OK | {w}x{h} | fid={fid}");
						}
					}
				}
			}

			// 3. Leer sensores 9-DoF / 6-DoF del Moto G15 y girar la cámara 3D de Godot al instante!
			float[] ori = _bridgeAndroid.Call("getOrientationData").AsFloat32Array();
			if (ori != null && ori.Length >= 8)
			{
				bool rotOk = ori[6] > 0.5f;
				bool gameOk = ori[7] > 0.5f;
				_sensorImuListo = rotOk || gameOk;

				float azNorte = ori[0];
				float pitchNorte = ori[1];
				float rollNorte = ori[2];
				float gYaw = ori[3];
				float gPitch = ori[4];
				float gRoll = ori[5];

				_azimutNorteDeg = rotOk ? azNorte : gYaw;
				if (ModoGpsReal && rotOk)
				{
					_pitchDeg = pitchNorte;
					_rollDeg = rollNorte;
					float yawGodot = Mathf.DegToRad(-azNorte);
					float pitchGodot = Mathf.DegToRad(Mathf.Clamp(pitchNorte, -78.0f, 78.0f));
					_jugador?.AplicarOrientacionArImu(yawGodot, pitchGodot, dt);
				}
				else if (gameOk || rotOk)
				{
					float srcYaw = gameOk ? gYaw : azNorte;
					float srcPitch = gameOk ? gPitch : pitchNorte;
					_pitchDeg = srcPitch;
					_rollDeg = gameOk ? gRoll : rollNorte;
					if (!_yawBaseLibreCalibrado)
					{
						_yawBaseLibreDeg = srcYaw;
						_yawBaseLibreCalibrado = true;
					}
					float relYawDeg = Mathf.Wrap(srcYaw - _yawBaseLibreDeg, -180.0f, 180.0f);
					float yawGodot = Mathf.DegToRad(-relYawDeg);
					float pitchGodot = Mathf.DegToRad(Mathf.Clamp(srcPitch, -78.0f, 78.0f));
					_jugador?.AplicarOrientacionArImu(yawGodot, pitchGodot, dt);
				}
			}

			// 4. Leer GPS real cada 0.5s (GPS es 1 Hz -> ahorra 95% de llamadas JNI por segundo!)
			_acumGpsPoll += dt;
			if (_acumGpsPoll >= 0.50f)
			{
				_acumGpsPoll = 0.0f;
				double[] gps = _bridgeAndroid.Call("getGpsData").AsFloat64Array();
				if (gps != null && gps.Length >= 6)
				{
					_tieneGpsFix = gps[5] > 0.5;
					if (_tieneGpsFix)
					{
						_gpsLat = gps[0];
						_gpsLon = gps[1];
						_gpsAcc = gps[2];
					}
				}
			}
			if (_tieneGpsFix && ModoGpsReal && _mundo != null && _jugador != null)
			{
				Vector2 xz = _mundo.GpsALocalXZ(_gpsLat, _gpsLon);
				if (xz.Length() < 3000.0f)
				{
					float yG = _ySueloAr + 0.04f;
					Vector3 objPos = new Vector3(xz.X, yG, xz.Y);
					_jugador.GlobalPosition = _jugador.GlobalPosition.Lerp(objPos, Mathf.Clamp(dt * 3.0f, 0.0f, 1.0f));
				}
			}

			// 5. Captura inteligente offline -> VPS 100% asíncrona (cero tirones al comprimir JPEG!)
			if (_jpegAsyncPendiente && _cola != null)
			{
				_timerJpegAsync += dt;
				byte[] jpgReady = _bridgeAndroid.Call("pollJpegSnapshot").AsByteArray();
				if (jpgReady != null && jpgReady.Length >= 256)
				{
					_jpegAsyncPendiente = false;
					_timerJpegAsync = 0.0f;
					Vector2 locXZ = _jugador != null ? new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z) : Vector2.Zero;
					_cola.EncolarCaptura(jpgReady, _gpsLat, _gpsLon, _gpsAcc, _azimutNorteDeg, _pitchDeg, _rollDeg, locXZ, ModoVrBox);
					if (ModoBiciHdActivo) ActualizarTextosBotones();
				}
				else if (_timerJpegAsync >= 4.0f)
				{
					_jpegAsyncPendiente = false;
					_timerJpegAsync = 0.0f;
				}
			}
			_acumCapturaCheck += dt;
			float intervaloCheck = ModoBiciHdActivo ? 0.35f : 0.65f;
			if (_acumCapturaCheck >= intervaloCheck && _tieneFrameCamara && _cola != null && !_jpegAsyncPendiente)
			{
				_acumCapturaCheck = 0.0f;
				Vector2 locXZ = _jugador != null ? new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z) : Vector2.Zero;
				if (_cola.DebeCapturarAhora(_gpsLat, _gpsLon, _tieneGpsFix, _azimutNorteDeg, locXZ))
				{
					_jpegAsyncPendiente = true;
					_timerJpegAsync = 0.0f;
					if (ModoBiciHdActivo)
					{
						_bridgeAndroid.Call("requestHdJpegSnapshotAsync", 84);
					}
					else
					{
						_bridgeAndroid.Call("requestJpegSnapshotAsync", 74);
					}
				}
			}
		}

		// 6. Proyectar marcadores flotantes 3D de Maracay a distancia visible (22-34m en la dirección real)
		if (_jugador != null && _marcadoresGps3D.Count > 0)
		{
			Vector3 baseJug = _jugador.GlobalPosition;
			Vector2 jugXZ = new Vector2(baseJug.X, baseJug.Z);
			for (int i = 0; i < _marcadoresGps3D.Count; i++)
			{
				var (lbl, hXZ, nom) = _marcadoresGps3D[i];
				if (lbl == null || !IsInstanceValid(lbl)) continue;
				if (lbl.Visible != ModoGpsReal) lbl.Visible = ModoGpsReal;
				if (!ModoGpsReal) continue;
				Vector2 d2 = hXZ - jugXZ;
				float distM = d2.Length();
				Vector2 dir = distM > 0.1f ? d2 / distM : Vector2.Up;
				float distProj = Mathf.Min(distM, 34.0f);
				lbl.GlobalPosition = new Vector3(baseJug.X + dir.X * distProj, baseJug.Y + 3.2f + (i % 3) * 0.7f, baseJug.Z + dir.Y * distProj);
				lbl.Text = $"◆ {nom}\n{distM:F0} m";
			}
		}

		// 7. Sincronizar las 2 cámaras estéreo VR Box (IPD = 64 mm real) + sus Quads de cámara viva
		if (ModoVrBox && _camVrIzq != null && _camVrDer != null && _jugador?.CamaraPrincipal != null)
		{
			Transform3D tfBase = _jugador.CamaraPrincipal.GlobalTransform;
			Vector3 right = tfBase.Basis.X.Normalized();
			const float halfIpd = 0.032f;
			_camVrIzq.GlobalTransform = new Transform3D(tfBase.Basis, tfBase.Origin - right * halfIpd);
			_camVrDer.GlobalTransform = new Transform3D(tfBase.Basis, tfBase.Origin + right * halfIpd);

			float eyeAspect = 1.0f;
			if (vpMain != null)
			{
				Vector2 vs = vpMain.GetVisibleRect().Size;
				if (vs.Y > 1.0f) eyeAspect = (vs.X * 0.5f) / vs.Y;
			}
			AjustarQuadAFrustum(_quadCamVrIzq, _camVrIzq, eyeAspect);
			AjustarQuadAFrustum(_quadCamVrDer, _camVrDer, eyeAspect);
		}

		// 8. Actualizar HUD de telemetría AR cada 0.50s (solo reasignar .Text cuando cambia -> cero re-shaping innecesario!)
		_acumUiStatus += dt;
		if (_acumUiStatus >= 0.50f)
		{
			_acumUiStatus = 0.0f;
			string stCam = _bridgeAndroid != null ? _bridgeAndroid.Call("getStatusText").AsString() : "SIMULADOR_PC (Cámara activa en Moto G15)";
			if (stCam != _ultStatusLog)
			{
				_ultStatusLog = stCam;
				TelemetriaLive.Info("AR", $"CAM_STATUS={stCam} | frames={_ultimoFrameId} | imu={_sensorImuListo} | gps={_tieneGpsFix}");
			}
			string modoTxt = ModoVrBox ? "🥽 VR BOX PASSTHROUGH" : (ModoGpsReal ? "🌍 AR GPS MARACAY" : "📷 AR TÁCTICO LIBRE");
			string estTxt = $"{modoTxt}  ·  {stCam}";
			if (_lblEstadoAr != null && estTxt != _ultTextoEstadoUi)
			{
				_ultTextoEstadoUi = estTxt;
				_lblEstadoAr.Text = estTxt;
			}
			if (_lblTelemetriaAr != null)
			{
				double fpsNow = Engine.GetFramesPerSecond();
				string gpsTxt = _tieneGpsFix ? $"{_gpsLat:F4}N,{_gpsLon:F4}W (±{_gpsAcc:F0}m)" : "buscando GPS";
				string telTxt = $"FPS {fpsNow:F0}  |  Rumbo {_azimutNorteDeg:F0}° · Incl {_pitchDeg:+0;-0;0}°  |  GPS: {gpsTxt}  |  VPS: {_cola?.PendientesEnCola ?? 0} cola · {_cola?.SubidasExitosasSesion ?? 0} sub";
				if (telTxt != _ultTextoTelemetriaUi)
				{
					_ultTextoTelemetriaUi = telTxt;
					_lblTelemetriaAr.Text = telTxt;
				}
			}
		}
	}
}

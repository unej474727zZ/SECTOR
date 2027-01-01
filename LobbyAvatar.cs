using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Pantalla inicial de selección de Avatar + Vista (1ª/3ª) + Modo de Juego:
/// - Jugar Solo (offline)
/// - Crear Sala (Host LAN en este teléfono o PC)
/// - Unirse a Sala LAN (descubrimiento UDP automático o IP manual)
/// - Conectar a VPS por Internet (162.35.32.113:7777)
/// Carga en 3D únicamente el avatar previsualizado en ese momento (bajo demanda).
/// </summary>
public partial class LobbyAvatar : Control
{
	private const string EscenaMundo = "res://mundo.tscn";

	private LineEdit _txtNick;
	private Button _btnVistaToggle;
	private Button _btnCreditosLobby;
	private PantallaCreditosLicencias _pantallaCreditos;
	private Label _lblAvatarNombre;
	private Label _lblAvatarRol;
	private Label _lblEstadoRed;
	private Label _lblRadioEstado;
	private Label _lblRadioVol;
	private Button _btnMicToggle;
	private Button _btnMicTest;
	private Button _btnMicCanal;
	private Button _btnMicDisp;
	private Label _lblMicEstado;
	private ProgressBar _vuMic;
	private VBoxContainer _listaSalasLan;
	private LineEdit _txtIpManual;
	private LineEdit _txtVpsHost;
	private Button _btnSolo;
	private Button _btnModoOpen;
	private Button _btnModoMisiones;
	private Button _btnModoCarreras;
	private Button _btnModoAr;
	private PanelContainer _panelMisiones;
	private PanelContainer _panelCarreras;
	private PanelContainer _panelAr;
	private Button _btnCompCarreras;
	private Button _btnCompCorte;
	private Button _btnCompParkour;
	private Label _lblCompResumen;
	private PanelContainer _panelRanurasSave;
	private readonly Button[] _botonesRanura = new Button[Sector5SaveManager.TotalRanuras];
	private Button _btnNuevaEnRanura;
	private Button _btnBorrarRanura;
	private Button _btnCuentaJugador;
	private Button _btnCuentaAdmin;
	private Label _lblSaldoLobby;
	private Button _btnArLibre;
	private Button _btnArColision;
	private Button _btnArPerimetro;
	private Label _lblArResumen;
	private VBoxContainer _listaMisiones;
	private Label _lblMisionResumen;
	private readonly Dictionary<string, Button> _botonesMision = new();
	private Button _btnHostLan;
	private Button _btnConectarVps;
	private Label _lblVpsSalaEstado;
	private Label _lblVpsCapacidad;
	private Button _btnTabJugar;
	private Button _btnTabAvatar;
	private Button _btnTabArmeria;
	private Button _btnTabRed;
	private Button _btnTabAudio;
	private VBoxContainer _tabJugarBox;
	private VBoxContainer _tabAvatarBox;
	private VBoxContainer _tabArmeriaBox;
	private VBoxContainer _tabRedBox;
	private VBoxContainer _tabAudioBox;
	private CheckButton _chkSalaFranco;
	private bool _esMovilLobby = false;
	private int _tabActivaIdx = 0;

	// Personalización Avatar + Armería 3D en visor central
	private Node3D _pivoteArmaPreview;
	private int _armeriaArmaIdx = 0;
	private Label _lblArmeriaSaldo;
	private Label _lblArmeriaArmaTit;
	private Label _lblArmeriaEstado;
	private Button _btnArmeriaComprarArma;
	private Button _btnAccSil;
	private Button _btnAccMag;
	private Button _btnAccOpt;
	private Button _btnAccCmp;
	private GridContainer _gridSkinsArmeria;
	private VBoxContainer _boxEstelasKatana;
	private readonly Dictionary<string, Label> _labelsCustomAvatar = new();
	private readonly Dictionary<string, (HSlider Slider, Label ValLbl)> _slidersCuerpoAvatar = new();
	private bool _actualizandoSlidersCuerpo = false;
	private Label _lblAvisoModular;
	private Button _btnPausaGiro;

	private CancellationTokenSource _vpsPollCts;
	private readonly ConcurrentQueue<Action> _colaUiLobby = new();
	private static readonly System.Net.Http.HttpClient _httpVps = new() { Timeout = TimeSpan.FromSeconds(3.5) };

	private readonly List<Button> _botonesAvatar = new();
	private readonly Dictionary<string, Button> _botonesRadio = new();
	private Node3D _pivotePreview;
	private Camera3D _camPreview;
	private AvatarRigController _rigPreview;
	private bool _arrastrandoPreview = false;
	private bool _panPreview = false;
	private bool _giroAutoPausado = false;
	private float _orbitYaw = 0.35f;
	private float _orbitPitch = 0.06f;
	private float _orbitDist = 2.55f;
	private Vector3 _orbitPan = Vector3.Zero;
	private readonly Dictionary<int, Vector2> _toquesPreview = new();
	private float _prevPinchDist = -1.0f;
	private Vector2 _prevPinchCenter = Vector2.Zero;
	private bool _conectandoCliente = false;
	private bool _entrandoAlMundo = false;

	public override void _Ready()
	{
		Input.MouseMode = Input.MouseModeEnum.Visible;
		GestorGraficosMaracay.RestaurarVentanaNativa(GetViewport());
		AvatarCatalog.CargarPerfil();

		if (DisplayServer.GetName() == "headless")
		{
			GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, EscenaMundo);
			return;
		}

		ConstruirUi();
		SeleccionarAvatar(AvatarCatalog.PerfilActual.AvatarId, guardar: false);

		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.SalasLanActualizadas += RefrescarListaSalasLan;
			RedMultijugador.Instancia.EstadoConexionCambiado += OnEstadoRed;
			RedMultijugador.Instancia.IniciarEscuchaLan();
		}
		if (RadioTranceManager.Instancia != null)
		{
			RadioTranceManager.Instancia.EstadoRadioCambiado += OnEstadoRadio;
		}
		if (VozLiveManager.Instancia != null)
		{
			VozLiveManager.Instancia.EstadoVozCambiado += ActualizarUiMic;
		}
		ActualizarUiRadio();
		ActualizarUiMic();
		RefrescarListaSalasLan();
		IniciarSondeoSalaVps();
		// En PC precargar el JSON del mapa en segundo plano; en móvil esperar a PantallaTransicion (evita gastar ~50 MB si entra a AR!)
		if (!OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) && !OS.HasFeature("mobile"))
		{
			try { Mundo.IniciarPrecargaMapa(); } catch { }
		}
	}

	public override void _ExitTree()
	{
		try
		{
			_vpsPollCts?.Cancel();
			_vpsPollCts?.Dispose();
			_vpsPollCts = null;
		}
		catch { }
		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.SalasLanActualizadas -= RefrescarListaSalasLan;
			RedMultijugador.Instancia.EstadoConexionCambiado -= OnEstadoRed;
			RedMultijugador.Instancia.DetenerEscuchaLan();
		}
		if (RadioTranceManager.Instancia != null)
		{
			RadioTranceManager.Instancia.EstadoRadioCambiado -= OnEstadoRadio;
		}
		if (VozLiveManager.Instancia != null)
		{
			VozLiveManager.Instancia.EstadoVozCambiado -= ActualizarUiMic;
			VozLiveManager.Instancia.EstablecerPruebaLobby(false);
		}
	}

	private void ConstruirUi()
	{
		_esMovilLobby = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		int fsTitulo = _esMovilLobby ? 30 : 25;
		int fsSec = _esMovilLobby ? 20 : 17;
		int fsBtn = _esMovilLobby ? 19 : 16;
		int fsCta = _esMovilLobby ? 24 : 20;
		int fsBody = _esMovilLobby ? 18 : 15;
		int fsSub = _esMovilLobby ? 16 : 14;
		int hBtn = _esMovilLobby ? 50 : 42;
		int hCta = _esMovilLobby ? 66 : 56;

		var fondo = new ColorRect { Color = new Color(0.025f, 0.04f, 0.07f, 1.0f) };
		fondo.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(fondo);

		var margin = new MarginContainer();
		margin.SetAnchorsPreset(LayoutPreset.FullRect);
		margin.AddThemeConstantOverride("margin_left", 16);
		margin.AddThemeConstantOverride("margin_right", 16);
		margin.AddThemeConstantOverride("margin_top", 12);
		margin.AddThemeConstantOverride("margin_bottom", 12);
		AddChild(margin);

		var rootVbox = new VBoxContainer();
		rootVbox.AddThemeConstantOverride("separation", 12);
		margin.AddChild(rootVbox);

		// Cabecera limpia, grande y legible en teléfono y PC
		var hdr = new HBoxContainer();
		hdr.AddThemeConstantOverride("separation", 14);
		rootVbox.AddChild(hdr);
		var lblTitulo = new Label
		{
			Text = $"MARACAY DESTRUCTIBLE v{BootUpdater.LocalBinVersionName}  ·  ELIGE TU AVATAR",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true
		};
		lblTitulo.AddThemeFontSizeOverride("font_size", fsTitulo);
		lblTitulo.AddThemeColorOverride("font_color", new Color(0.32f, 0.88f, 1.0f));
		hdr.AddChild(lblTitulo);

		_btnVistaToggle = CrearBotonAccion(
			AvatarCatalog.PerfilActual.VistaTerceraPersona ? "VISTA: 3ª PERSONA ⇄" : "VISTA: 1ª PERSONA ⇄",
			new Color(0.10f, 0.44f, 0.78f),
			hBtn);
		_btnVistaToggle.CustomMinimumSize = new Vector2(_esMovilLobby ? 270 : 230, hBtn);
		_btnVistaToggle.AddThemeFontSizeOverride("font_size", fsBtn);
		var sbVista = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.36f, 0.66f, 0.96f),
			BorderColor = new Color(0.32f, 0.90f, 1.0f, 0.92f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 9,
			CornerRadiusTopRight = 9,
			CornerRadiusBottomLeft = 9,
			CornerRadiusBottomRight = 9
		};
		_btnVistaToggle.AddThemeStyleboxOverride("normal", sbVista);
		_btnVistaToggle.AddThemeStyleboxOverride("hover", sbVista);
		_btnVistaToggle.AddThemeStyleboxOverride("pressed", sbVista);
		_btnVistaToggle.Pressed += () =>
		{
			AvatarCatalog.PerfilActual.VistaTerceraPersona = !AvatarCatalog.PerfilActual.VistaTerceraPersona;
			AvatarCatalog.GuardarPerfil();
			_btnVistaToggle.Text = AvatarCatalog.PerfilActual.VistaTerceraPersona ? "VISTA: 3ª PERSONA ⇄" : "VISTA: 1ª PERSONA ⇄";
		};
		hdr.AddChild(_btnVistaToggle);

		_btnCreditosLobby = CrearBotonAccion("📜 CRÉDITOS", new Color(0.18f, 0.28f, 0.44f), hBtn);
		_btnCreditosLobby.CustomMinimumSize = new Vector2(_esMovilLobby ? 168 : 148, hBtn);
		_btnCreditosLobby.AddThemeFontSizeOverride("font_size", Mathf.Max(13, fsBtn - 1));
		var sbCred = new StyleBoxFlat
		{
			BgColor = new Color(0.12f, 0.20f, 0.34f, 0.96f),
			BorderColor = new Color(0.96f, 0.80f, 0.34f, 0.88f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 9,
			CornerRadiusTopRight = 9,
			CornerRadiusBottomLeft = 9,
			CornerRadiusBottomRight = 9
		};
		_btnCreditosLobby.AddThemeStyleboxOverride("normal", sbCred);
		_btnCreditosLobby.AddThemeStyleboxOverride("hover", sbCred);
		_btnCreditosLobby.AddThemeStyleboxOverride("pressed", sbCred);
		_btnCreditosLobby.Pressed += AbrirPantallaCreditosLobby;
		hdr.AddChild(_btnCreditosLobby);

		// Cuerpo de 3 columnas: selector compacto a la izquierda, VISOR 3D AMPLIO en el centro (sin deformar avatar) y ajustes a la derecha
		var cols = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		cols.AddThemeConstantOverride("separation", 12);
		rootVbox.AddChild(cols);

		// ---- COLUMNA 1: PERFIL + 7 AVATARES EN LISTA COMPACTA (1 COLUMNA HORIZONTAL) ----
		var panelIzq = CrearPanel(new Vector2(_esMovilLobby ? 196 : 192, 0));
		panelIzq.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelIzq.SizeFlagsStretchRatio = 0.62f;
		cols.AddChild(panelIzq);

		var vIzq = new VBoxContainer();
		vIzq.AddThemeConstantOverride("separation", 8);
		panelIzq.AddChild(vIzq);

		var filaNick = new VBoxContainer();
		filaNick.AddThemeConstantOverride("separation", 4);
		vIzq.AddChild(filaNick);
		var lblN = new Label { Text = "Nombre del Operador:", VerticalAlignment = VerticalAlignment.Center };
		lblN.AddThemeFontSizeOverride("font_size", Mathf.Max(13, fsSub));
		lblN.AddThemeColorOverride("font_color", new Color(0.76f, 0.90f, 1.0f));
		filaNick.AddChild(lblN);
		_txtNick = new LineEdit
		{
			Text = AvatarCatalog.ObtenerNombreSolicitado(),
			PlaceholderText = "Tu nombre...",
			MaxLength = 20,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, _esMovilLobby ? 44 : 36)
		};
		_txtNick.AddThemeFontSizeOverride("font_size", fsBody);
		_txtNick.TextChanged += txt =>
		{
			AvatarCatalog.PerfilActual.Nickname = (txt ?? "").Trim();
			AvatarCatalog.GuardarPerfil();
		};
		filaNick.AddChild(_txtNick);

		var scrollAv = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		vIzq.AddChild(scrollAv);

		var gridAv = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridAv.AddThemeConstantOverride("separation", 7);
		scrollAv.AddChild(gridAv);

		_botonesAvatar.Clear();
		foreach (var av in AvatarCatalog.Avatares)
		{
			var btn = new Button
			{
				CustomMinimumSize = new Vector2(0, _esMovilLobby ? 68 : 58),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				ClipText = true
			};
			var mCard = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
			mCard.SetAnchorsPreset(LayoutPreset.FullRect);
			mCard.AddThemeConstantOverride("margin_left", 6);
			mCard.AddThemeConstantOverride("margin_right", 6);
			mCard.AddThemeConstantOverride("margin_top", 4);
			mCard.AddThemeConstantOverride("margin_bottom", 4);
			btn.AddChild(mCard);

			var hbCard = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			hbCard.AddThemeConstantOverride("separation", 8);
			mCard.AddChild(hbCard);

			var texRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(_esMovilLobby ? 54 : 46, _esMovilLobby ? 54 : 46),
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (ResourceLoader.Exists(av.RutaThumb))
			{
				texRect.Texture = ResourceLoader.Load<Texture2D>(av.RutaThumb);
			}
			hbCard.AddChild(texRect);

			var vbTxt = new VBoxContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			vbTxt.AddThemeConstantOverride("separation", 1);
			hbCard.AddChild(vbTxt);

			var lblAv = new Label
			{
				Text = av.Nombre,
				HorizontalAlignment = HorizontalAlignment.Left,
				MouseFilter = MouseFilterEnum.Ignore,
				ClipText = true
			};
			lblAv.AddThemeFontSizeOverride("font_size", Mathf.Max(13, fsBody - 1));
			lblAv.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.0f));
			vbTxt.AddChild(lblAv);

			var lblRolCard = new Label
			{
				Text = av.Rol,
				HorizontalAlignment = HorizontalAlignment.Left,
				MouseFilter = MouseFilterEnum.Ignore,
				ClipText = true
			};
			lblRolCard.AddThemeFontSizeOverride("font_size", Mathf.Max(11, fsSub - 2));
			lblRolCard.AddThemeColorOverride("font_color", new Color(0.56f, 0.82f, 0.96f));
			vbTxt.AddChild(lblRolCard);

			int capturedId = av.Id;
			btn.Pressed += () => SeleccionarAvatar(capturedId, guardar: true);
			gridAv.AddChild(btn);
			_botonesAvatar.Add(btn);
		}

		// ---- COLUMNA 2: VISOR 3D GIRATORIO EXTRA AMPLIO (SIN DEFORMAR ASPECTO DEL AVATAR) ----
		var panelCentro = CrearPanel(new Vector2(320, 0));
		panelCentro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelCentro.SizeFlagsStretchRatio = 1.52f;
		cols.AddChild(panelCentro);

		var vCentro = new VBoxContainer();
		vCentro.AddThemeConstantOverride("separation", 6);
		panelCentro.AddChild(vCentro);

		_lblAvatarNombre = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_lblAvatarNombre.AddThemeFontSizeOverride("font_size", _esMovilLobby ? 28 : 24);
		_lblAvatarNombre.AddThemeColorOverride("font_color", new Color(0.96f, 0.99f, 1.0f));
		vCentro.AddChild(_lblAvatarNombre);

		_lblAvatarRol = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_lblAvatarRol.AddThemeFontSizeOverride("font_size", fsBody);
		_lblAvatarRol.AddThemeColorOverride("font_color", new Color(0.55f, 0.88f, 1.0f));
		vCentro.AddChild(_lblAvatarRol);

		var svContainer = new SubViewportContainer
		{
			Stretch = true,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		svContainer.GuiInput += ev => ProcesarInputVisorPreview(ev, svContainer);
		vCentro.AddChild(svContainer);

		var sv = new SubViewport
		{
			OwnWorld3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
			Msaa3D = Viewport.Msaa.Msaa2X
		};
		svContainer.AddChild(sv);
		ConstruirEscenaPreview(sv);

		// Barra de control estilo Inspector [B]: Pausar/Girar + Zoom -/+ + Centrar
		var hCamCtrl = new HBoxContainer();
		hCamCtrl.AddThemeConstantOverride("separation", 6);
		vCentro.AddChild(hCamCtrl);

		int hCamBtn = _esMovilLobby ? 40 : 32;
		int fsCamBtn = _esMovilLobby ? 14 : 12;
		_btnPausaGiro = CrearBotonAccion("⏸ PAUSAR GIRO", new Color(0.16f, 0.36f, 0.56f), hCamBtn);
		_btnPausaGiro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnPausaGiro.AddThemeFontSizeOverride("font_size", fsCamBtn);
		_btnPausaGiro.Pressed += () =>
		{
			_giroAutoPausado = !_giroAutoPausado;
			ActualizarBotonPausaGiro();
		};
		hCamCtrl.AddChild(_btnPausaGiro);

		var btnZoomOut = CrearBotonAccion("🔍 −", new Color(0.14f, 0.22f, 0.34f), hCamBtn);
		btnZoomOut.CustomMinimumSize = new Vector2(_esMovilLobby ? 58 : 48, hCamBtn);
		btnZoomOut.AddThemeFontSizeOverride("font_size", fsCamBtn);
		btnZoomOut.Pressed += () => { _orbitDist = Mathf.Clamp(_orbitDist * 1.18f, 0.42f, 4.60f); ActualizarCamaraPreview(); };
		hCamCtrl.AddChild(btnZoomOut);

		var btnZoomIn = CrearBotonAccion("🔍 +", new Color(0.14f, 0.22f, 0.34f), hCamBtn);
		btnZoomIn.CustomMinimumSize = new Vector2(_esMovilLobby ? 58 : 48, hCamBtn);
		btnZoomIn.AddThemeFontSizeOverride("font_size", fsCamBtn);
		btnZoomIn.Pressed += () => { _orbitDist = Mathf.Clamp(_orbitDist * 0.84f, 0.42f, 4.60f); ActualizarCamaraPreview(); };
		hCamCtrl.AddChild(btnZoomIn);

		var btnResetCam = CrearBotonAccion("↺ CENTRAR", new Color(0.24f, 0.30f, 0.42f), hCamBtn);
		btnResetCam.CustomMinimumSize = new Vector2(_esMovilLobby ? 104 : 88, hCamBtn);
		btnResetCam.AddThemeFontSizeOverride("font_size", fsCamBtn);
		btnResetCam.Pressed += ResetearCamaraPreview;
		hCamCtrl.AddChild(btnResetCam);

		var lblRot = new Label
		{
			Text = _esMovilLobby
				? "↻ 1 dedo: Girar 360° libre · 2 dedos: Pellizcar Zoom y Mover"
				: "↻ Clic Izq: Girar 360° libre · Rueda: Zoom · Clic Der: Mover · 2×Clic: Centrar",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		lblRot.AddThemeFontSizeOverride("font_size", Mathf.Max(11, fsSub - 1));
		lblRot.AddThemeColorOverride("font_color", new Color(0.68f, 0.80f, 0.92f));
		vCentro.AddChild(lblRot);

		// ---- COLUMNA 3: PANEL ORGANIZADO POR 5 PESTAÑAS GRANDES Y LEGIBLES ----
		var panelDer = CrearPanel(new Vector2(290, 0));
		panelDer.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelDer.SizeFlagsStretchRatio = 1.28f;
		cols.AddChild(panelDer);

		var vDer = new VBoxContainer();
		vDer.AddThemeConstantOverride("separation", 12);
		panelDer.AddChild(vDer);

		// Barra superior de 5 pestañas limpias (JUGAR / AVATAR / ARMERÍA / RED / AUDIO)
		var gridTabs = new GridContainer { Columns = 5, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridTabs.AddThemeConstantOverride("h_separation", 5);
		gridTabs.AddThemeConstantOverride("v_separation", 6);
		vDer.AddChild(gridTabs);

		int fsTab = _esMovilLobby ? 14 : 12;
		_btnTabJugar = CrearBotonAccion("🎮 JUGAR", new Color(0.12f, 0.56f, 0.88f), hBtn);
		_btnTabJugar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabJugar.ClipText = true;
		_btnTabJugar.AddThemeFontSizeOverride("font_size", fsTab);
		_btnTabJugar.Pressed += () => CambiarPestanaDerecha(0);
		gridTabs.AddChild(_btnTabJugar);

		_btnTabAvatar = CrearBotonAccion("🎨 AVATAR", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabAvatar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabAvatar.ClipText = true;
		_btnTabAvatar.AddThemeFontSizeOverride("font_size", fsTab);
		_btnTabAvatar.Pressed += () => CambiarPestanaDerecha(1);
		gridTabs.AddChild(_btnTabAvatar);

		_btnTabArmeria = CrearBotonAccion("🔫 ARMERÍA", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabArmeria.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabArmeria.ClipText = true;
		_btnTabArmeria.AddThemeFontSizeOverride("font_size", fsTab);
		_btnTabArmeria.Pressed += () => CambiarPestanaDerecha(2);
		gridTabs.AddChild(_btnTabArmeria);

		_btnTabRed = CrearBotonAccion("🌐 RED", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabRed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabRed.ClipText = true;
		_btnTabRed.AddThemeFontSizeOverride("font_size", fsTab);
		_btnTabRed.Pressed += () => CambiarPestanaDerecha(3);
		gridTabs.AddChild(_btnTabRed);

		_btnTabAudio = CrearBotonAccion("♪ AUDIO", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabAudio.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabAudio.ClipText = true;
		_btnTabAudio.AddThemeFontSizeOverride("font_size", fsTab);
		_btnTabAudio.Pressed += () => CambiarPestanaDerecha(4);
		gridTabs.AddChild(_btnTabAudio);

		var scrollDer = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		vDer.AddChild(scrollDer);

		var stackDer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		stackDer.AddThemeConstantOverride("separation", 12);
		scrollDer.AddChild(stackDer);

		// ================= PESTAÑA 0: JUGAR (MODOS + MISIONES + INICIAR) =================
		_tabJugarBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_tabJugarBox.AddThemeConstantOverride("separation", 12);
		stackDer.AddChild(_tabJugarBox);

		var panelModo = new PanelContainer();
		panelModo.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.035f, 0.065f, 0.115f, 0.96f),
			BorderColor = new Color(0.28f, 0.80f, 1.0f, 0.60f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		});
		_tabJugarBox.AddChild(panelModo);

		var vModo = new VBoxContainer();
		vModo.AddThemeConstantOverride("separation", 10);
		panelModo.AddChild(vModo);

		var lblModoTit = new Label { Text = "ELIGE EL MODO DE JUEGO:" };
		lblModoTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblModoTit.AddThemeColorOverride("font_color", new Color(0.45f, 0.90f, 1.0f));
		vModo.AddChild(lblModoTit);

		var gridModoBtns = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridModoBtns.AddThemeConstantOverride("h_separation", 8);
		gridModoBtns.AddThemeConstantOverride("v_separation", 8);
		vModo.AddChild(gridModoBtns);

		_btnModoOpen = CrearBotonAccion("🌍 OPEN", new Color(0.10f, 0.54f, 0.82f), hBtn + 4);
		_btnModoOpen.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoOpen.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoOpen.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.MundoAbierto);
		gridModoBtns.AddChild(_btnModoOpen);

		_btnModoMisiones = CrearBotonAccion("🎯 MISIONES", new Color(0.22f, 0.30f, 0.44f), hBtn + 4);
		_btnModoMisiones.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoMisiones.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoMisiones.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.Misiones);
		gridModoBtns.AddChild(_btnModoMisiones);

		_btnModoCarreras = CrearBotonAccion("🏆 COMPETENCIAS", new Color(0.76f, 0.14f, 0.24f), hBtn + 4);
		_btnModoCarreras.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoCarreras.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoCarreras.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.CarrerasCaoticas);
		gridModoBtns.AddChild(_btnModoCarreras);

		_btnModoAr = CrearBotonAccion("📷 AR / VR", new Color(0.08f, 0.52f, 0.46f), hBtn + 4);
		_btnModoAr.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoAr.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoAr.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.VisorArMixta);
		gridModoBtns.AddChild(_btnModoAr);

		_panelAr = new PanelContainer { Visible = SistemaMisiones.EnModoArMixta };
		_panelAr.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.08f, 0.09f, 0.94f),
			BorderColor = new Color(0.24f, 0.96f, 0.84f, 0.82f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		vModo.AddChild(_panelAr);

		var vAr = new VBoxContainer();
		vAr.AddThemeConstantOverride("separation", 6);
		_panelAr.AddChild(vAr);

		_btnArColision = new Button { Text = "💥 COLISIÓN", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnArColision.AddThemeFontSizeOverride("font_size", fsBody);
		_btnArColision.Pressed += () => { SistemaMisiones.ArSubModo = 1; ActualizarUiModoJuego(); };
		vAr.AddChild(_btnArColision);

		_btnArLibre = new Button { Text = "📷 VISOR AR / VR MIXTA (LIBRE)", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnArLibre.AddThemeFontSizeOverride("font_size", fsBody);
		_btnArLibre.Pressed += () => { SistemaMisiones.ArSubModo = 0; ActualizarUiModoJuego(); };
		vAr.AddChild(_btnArLibre);

		_btnArPerimetro = new Button { Text = "🎖️ OPERACIÓN PERÍMETRO REAL (AR)", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnArPerimetro.AddThemeFontSizeOverride("font_size", fsBody);
		_btnArPerimetro.Pressed += () => { SistemaMisiones.ArSubModo = 2; ActualizarUiModoJuego(); };
		vAr.AddChild(_btnArPerimetro);

		_lblArResumen = new Label { AutowrapMode = TextServer.AutowrapMode.Word, CustomMinimumSize = new Vector2(0, 48) };
		_lblArResumen.AddThemeFontSizeOverride("font_size", fsSub);
		_lblArResumen.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.92f));
		vAr.AddChild(_lblArResumen);

		_panelCarreras = new PanelContainer { Visible = SistemaMisiones.EnModoCompetencias };
		_panelCarreras.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.075f, 0.025f, 0.045f, 0.94f),
			BorderColor = new Color(1.0f, 0.24f, 0.36f, 0.85f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10,
			ContentMarginRight = 10,
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		});
		vModo.AddChild(_panelCarreras);

		var vComp = new VBoxContainer();
		vComp.AddThemeConstantOverride("separation", 6);
		_panelCarreras.AddChild(vComp);

		_btnCompCarreras = new Button { Text = "🏁 CARRERAS CAÓTICAS EN MARACAY", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnCompCarreras.AddThemeFontSizeOverride("font_size", fsBody);
		_btnCompCarreras.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 0; ActualizarUiModoJuego(); };
		vComp.AddChild(_btnCompCarreras);

		_btnCompCorte = new Button { Text = "✂️ COMPETENCIA DE CORTE AÉREO ($)", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnCompCorte.AddThemeFontSizeOverride("font_size", fsBody);
		_btnCompCorte.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 1; ActualizarUiModoJuego(); };
		vComp.AddChild(_btnCompCorte);

		_btnCompParkour = new Button { Text = "🤸 PARKOUR EN MARACAY (VS RIVALES)", CustomMinimumSize = new Vector2(0, hBtn), ClipText = true };
		_btnCompParkour.AddThemeFontSizeOverride("font_size", fsBody);
		_btnCompParkour.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 2; ActualizarUiModoJuego(); };
		vComp.AddChild(_btnCompParkour);

		_lblCompResumen = new Label { AutowrapMode = TextServer.AutowrapMode.Word, CustomMinimumSize = new Vector2(0, 52) };
		_lblCompResumen.AddThemeFontSizeOverride("font_size", fsSub);
		_lblCompResumen.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.90f));
		vComp.AddChild(_lblCompResumen);

		_panelMisiones = new PanelContainer { Visible = SistemaMisiones.EnModoMision };
		_panelMisiones.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.055f, 0.045f, 0.02f, 0.94f),
			BorderColor = new Color(1.0f, 0.76f, 0.24f, 0.72f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10,
			ContentMarginRight = 10,
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		});
		vModo.AddChild(_panelMisiones);

		var vMis = new VBoxContainer();
		vMis.AddThemeConstantOverride("separation", 8);
		_panelMisiones.AddChild(vMis);

		_listaMisiones = new VBoxContainer();
		_listaMisiones.AddThemeConstantOverride("separation", 6);
		vMis.AddChild(_listaMisiones);

		_botonesMision.Clear();
		foreach (var m in SistemaMisiones.Catalogo)
		{
			if (m.EsCompetencia) continue; // Parkour ahora vive dentro de 🏆 COMPETENCIAS
			if (m.SoloPc && _esMovilLobby) continue;
			var btnM = new Button
			{
				Text = m.Titulo,
				Disabled = !m.Disponible,
				CustomMinimumSize = new Vector2(0, hBtn),
				ClipText = true
			};
			btnM.AddThemeFontSizeOverride("font_size", fsBody);
			string idCap = m.Id;
			btnM.Pressed += () =>
			{
				SistemaMisiones.MisionSeleccionadaId = idCap;
				ActualizarUiModoJuego();
			};
			_listaMisiones.AddChild(btnM);
			_botonesMision[m.Id] = btnM;
		}

		_lblMisionResumen = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.Word,
			CustomMinimumSize = new Vector2(0, 48)
		};
		_lblMisionResumen.AddThemeFontSizeOverride("font_size", fsSub);
		_lblMisionResumen.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.58f));
		vMis.AddChild(_lblMisionResumen);

		// Selector de Cuenta + 3 Ranuras de Guardado (Jugador de cero vs Admin todo liberado)
		Sector5SaveManager.AsegurarPerfilCuentaCargado();
		Sector5SaveManager.Cargar();
		var hCuenta = new HBoxContainer();
		hCuenta.AddThemeConstantOverride("separation", 8);
		_tabJugarBox.AddChild(hCuenta);

		_btnCuentaJugador = new Button
		{
			Text = "👤 JUGADOR (DE CERO)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, Mathf.Max(36, hBtn - 4)),
			FocusMode = FocusModeEnum.None,
		};
		_btnCuentaJugador.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsBody - 1));
		_btnCuentaJugador.Pressed += () =>
		{
			Sector5SaveManager.EstablecerModoAdmin(false);
			RefrescarCuentaYRanurasUi();
			ActualizarUiModoJuego();
			RefrescarArmeriaUi();
		};
		hCuenta.AddChild(_btnCuentaJugador);

		_btnCuentaAdmin = new Button
		{
			Text = "👑 ADMIN (TODO LIBERADO)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, Mathf.Max(36, hBtn - 4)),
			FocusMode = FocusModeEnum.None,
		};
		_btnCuentaAdmin.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsBody - 1));
		_btnCuentaAdmin.Pressed += () =>
		{
			Sector5SaveManager.EstablecerModoAdmin(true);
			RefrescarCuentaYRanurasUi();
			ActualizarUiModoJuego();
			RefrescarArmeriaUi();
		};
		hCuenta.AddChild(_btnCuentaAdmin);

		_panelRanurasSave = new PanelContainer();
		_panelRanurasSave.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.06f, 0.10f, 0.94f),
			BorderColor = new Color(0.24f, 0.78f, 0.54f, 0.65f),
			BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		_tabJugarBox.AddChild(_panelRanurasSave);

		var vSlots = new VBoxContainer();
		vSlots.AddThemeConstantOverride("separation", 6);
		_panelRanurasSave.AddChild(vSlots);

		var hSlotHdr = new HBoxContainer();
		hSlotHdr.AddThemeConstantOverride("separation", 8);
		vSlots.AddChild(hSlotHdr);
		var lblSlTit = new Label { Text = "💾 PARTIDAS GUARDADAS (3 RANURAS)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		lblSlTit.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		lblSlTit.AddThemeColorOverride("font_color", new Color(0.42f, 0.98f, 0.68f));
		hSlotHdr.AddChild(lblSlTit);
		_lblSaldoLobby = new Label { Text = "$0" };
		_lblSaldoLobby.AddThemeFontSizeOverride("font_size", Mathf.Max(13, fsBody - 1));
		_lblSaldoLobby.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.28f));
		hSlotHdr.AddChild(_lblSaldoLobby);

		for (int sl = 0; sl < Sector5SaveManager.TotalRanuras; sl++)
		{
			int slCap = sl;
			var btnSl = new Button
			{
				Text = $"RANURA {sl + 1}",
				CustomMinimumSize = new Vector2(0, _esMovilLobby ? 40 : 34),
				Alignment = HorizontalAlignment.Left,
				ClipText = true,
				FocusMode = FocusModeEnum.None,
			};
			btnSl.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
			btnSl.Pressed += () =>
			{
				Sector5SaveManager.SeleccionarRanura(slCap);
				RefrescarCuentaYRanurasUi();
				ActualizarUiModoJuego();
				RefrescarArmeriaUi();
			};
			vSlots.AddChild(btnSl);
			_botonesRanura[sl] = btnSl;
		}

		var hSlotAcc = new HBoxContainer();
		hSlotAcc.AddThemeConstantOverride("separation", 6);
		vSlots.AddChild(hSlotAcc);
		_btnNuevaEnRanura = CrearBotonAccion("✨ NUEVA EN RANURA", new Color(0.14f, 0.36f, 0.56f), _esMovilLobby ? 38 : 32);
		_btnNuevaEnRanura.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnNuevaEnRanura.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
		_btnNuevaEnRanura.Pressed += () =>
		{
			Sector5SaveManager.CargarDesdePartidaGuardada = false;
			RedMultijugador.Instancia?.IniciarSolo();
			EntrarAlMundo();
		};
		hSlotAcc.AddChild(_btnNuevaEnRanura);

		_btnBorrarRanura = CrearBotonAccion("🗑 BORRAR RANURA", new Color(0.56f, 0.16f, 0.18f), _esMovilLobby ? 38 : 32);
		_btnBorrarRanura.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnBorrarRanura.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
		_btnBorrarRanura.Pressed += () =>
		{
			Sector5SaveManager.BorrarRanura(Sector5SaveManager.RanuraActiva);
			RefrescarCuentaYRanurasUi();
			ActualizarUiModoJuego();
			RefrescarArmeriaUi();
		};
		hSlotAcc.AddChild(_btnBorrarRanura);

		_btnSolo = CrearBotonAccion("JUGAR MUNDO ABIERTO (OPEN)", new Color(0.10f, 0.56f, 0.88f), hCta);
		_btnSolo.AddThemeFontSizeOverride("font_size", fsCta);
		_btnSolo.Pressed += () =>
		{
			bool enOpen = SistemaMisiones.ModoSeleccionado == SistemaMisiones.ModoJuego.MundoAbierto;
			Sector5SaveManager.CargarDesdePartidaGuardada = enOpen && !Sector5SaveManager.EsModoAdmin && Sector5SaveManager.Datos.TienePartidaGuardada;
			RedMultijugador.Instancia?.IniciarSolo();
			EntrarAlMundo();
		};
		_tabJugarBox.AddChild(_btnSolo);

		RefrescarCuentaYRanurasUi();
		ActualizarUiModoJuego();

		var btnAccesoRed = CrearBotonAccion("🌐 MULTIJUGADOR LAN / SERVIDOR VPS ▶", new Color(0.10f, 0.48f, 0.36f), hBtn + 4);
		btnAccesoRed.AddThemeFontSizeOverride("font_size", fsBtn);
		btnAccesoRed.Pressed += () => CambiarPestanaDerecha(3);
		_tabJugarBox.AddChild(btnAccesoRed);

		// ================= PESTAÑA 1: PERSONALIZACIÓN DE AVATAR =================
		ConstruirTabPersonalizacionAvatar(stackDer, fsSec, fsBody, fsSub, hBtn);

		// ================= PESTAÑA 2: ARMERÍA 3D (SILENCIADORES, EXPANSIONES, SKINS) =================
		ConstruirTabArmeria3D(stackDer, fsSec, fsBody, fsSub, hBtn);

		// ================= PESTAÑA 1: MULTIJUGADOR LAN + VPS =================
		_tabRedBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		_tabRedBox.AddThemeConstantOverride("separation", 12);
		stackDer.AddChild(_tabRedBox);

		_chkSalaFranco = new CheckButton
		{
			Text = "🎯 SALA MISIÓN 04 · FRANCO (AZOTEAS)",
			ButtonPressed = SistemaMisiones.EnModoMision && SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdMision04Franco
		};
		_chkSalaFranco.AddThemeFontSizeOverride("font_size", fsSec);
		_chkSalaFranco.AddThemeColorOverride("font_color", new Color(1.0f, 0.80f, 0.34f));
		_tabRedBox.AddChild(_chkSalaFranco);

		_btnHostLan = CrearBotonAccion("CREAR SALA (HOST LAN WI-FI / HOTSPOT)", new Color(0.08f, 0.62f, 0.36f), hBtn + 8);
		_btnHostLan.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnHostLan.Pressed += () =>
		{
			bool esFranco = _chkSalaFranco != null && _chkSalaFranco.ButtonPressed;
			if (esFranco)
			{
				SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.Misiones;
				SistemaMisiones.MisionSeleccionadaId = SistemaMisiones.IdMision04Franco;
			}
			else
			{
				SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
			}
			if (RedMultijugador.Instancia != null && RedMultijugador.Instancia.CrearHostLan(RedMultijugador.PuertoJuegoDefault))
			{
				RedMultijugador.Instancia.EstablecerSalaModoFranco(esFranco);
				EntrarAlMundo();
			}
		};
		_tabRedBox.AddChild(_btnHostLan);

		var lblLanTit = new Label { Text = "SALAS EN TU RED WI-FI / HOTSPOT:" };
		lblLanTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblLanTit.AddThemeColorOverride("font_color", new Color(0.55f, 0.90f, 1.0f));
		_tabRedBox.AddChild(lblLanTit);

		var scrollLan = new ScrollContainer { CustomMinimumSize = new Vector2(0, _esMovilLobby ? 110 : 86) };
		_tabRedBox.AddChild(scrollLan);
		_listaSalasLan = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_listaSalasLan.AddThemeConstantOverride("separation", 8);
		scrollLan.AddChild(_listaSalasLan);

		var hManual = new HBoxContainer();
		hManual.AddThemeConstantOverride("separation", 8);
		_tabRedBox.AddChild(hManual);
		_txtIpManual = new LineEdit
		{
			Text = AvatarCatalog.PerfilActual.UltimaIpLan,
			PlaceholderText = "IP LAN manual (ej. 192.168.43.1)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, hBtn)
		};
		_txtIpManual.AddThemeFontSizeOverride("font_size", fsBody);
		hManual.AddChild(_txtIpManual);
		var btnIp = CrearBotonAccion("UNIRSE IP", new Color(0.24f, 0.44f, 0.78f), hBtn);
		btnIp.CustomMinimumSize = new Vector2(_esMovilLobby ? 150 : 130, hBtn);
		btnIp.AddThemeFontSizeOverride("font_size", fsBtn);
		btnIp.Pressed += () => ConectarCliente(_txtIpManual.Text, RedMultijugador.PuertoJuegoDefault, esVps: false);
		hManual.AddChild(btnIp);

		var lblVpsTit = new Label { Text = "SERVIDOR DEDICADO POR INTERNET (VPS):" };
		lblVpsTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblVpsTit.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.36f));
		_tabRedBox.AddChild(lblVpsTit);

		var hVps = new HBoxContainer();
		hVps.AddThemeConstantOverride("separation", 8);
		_tabRedBox.AddChild(hVps);
		_txtVpsHost = new LineEdit
		{
			Text = $"{AvatarCatalog.PerfilActual.HostVps}:{AvatarCatalog.PerfilActual.PuertoVps}",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, hBtn)
		};
		_txtVpsHost.AddThemeFontSizeOverride("font_size", fsBody);
		hVps.AddChild(_txtVpsHost);
		_btnConectarVps = CrearBotonAccion("CONECTAR VPS", new Color(0.84f, 0.44f, 0.12f), hBtn);
		_btnConectarVps.CustomMinimumSize = new Vector2(_esMovilLobby ? 190 : 165, hBtn);
		_btnConectarVps.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnConectarVps.Pressed += () =>
		{
			ParsearHostPuerto(_txtVpsHost.Text, out string host, out int port);
			AvatarCatalog.PerfilActual.HostVps = host;
			AvatarCatalog.PerfilActual.PuertoVps = port;
			AvatarCatalog.GuardarPerfil();
			ConectarCliente(host, port, esVps: true);
		};
		hVps.AddChild(_btnConectarVps);

		var panelVpsInfo = new PanelContainer();
		panelVpsInfo.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.045f, 0.06f, 0.095f, 0.94f),
			BorderColor = new Color(1.0f, 0.72f, 0.24f, 0.60f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10,
			ContentMarginRight = 10,
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		});
		_tabRedBox.AddChild(panelVpsInfo);

		var vVpsInfo = new VBoxContainer();
		vVpsInfo.AddThemeConstantOverride("separation", 4);
		panelVpsInfo.AddChild(vVpsInfo);

		_lblVpsSalaEstado = new Label
		{
			Text = "⏳ Consultando estado de la sala VPS...",
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		_lblVpsSalaEstado.AddThemeFontSizeOverride("font_size", fsBody);
		_lblVpsSalaEstado.AddThemeColorOverride("font_color", new Color(0.96f, 0.86f, 0.45f));
		vVpsInfo.AddChild(_lblVpsSalaEstado);

		_lblVpsCapacidad = new Label
		{
			Text = "Capacidad óptima VPS: 8–12 jugadores · 1 moto propia sin respawn · T-72 oculto",
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		_lblVpsCapacidad.AddThemeFontSizeOverride("font_size", fsSub);
		_lblVpsCapacidad.AddThemeColorOverride("font_color", new Color(0.86f, 0.88f, 0.92f));
		vVpsInfo.AddChild(_lblVpsCapacidad);

		// ================= PESTAÑA 2: RADIO TRANCE + MICRÓFONO EN VIVO =================
		_tabAudioBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		_tabAudioBox.AddThemeConstantOverride("separation", 12);
		stackDer.AddChild(_tabAudioBox);

		var panelRadio = new PanelContainer();
		panelRadio.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.055f, 0.115f, 0.96f),
			BorderColor = new Color(0.18f, 0.78f, 0.98f, 0.70f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		});
		_tabAudioBox.AddChild(panelRadio);

		var vRadio = new VBoxContainer();
		vRadio.AddThemeConstantOverride("separation", 8);
		panelRadio.AddChild(vRadio);

		var lblRadTit = new Label { Text = "♪ RADIO TRANCE EN VIVO · 6 CANALES" };
		lblRadTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblRadTit.AddThemeColorOverride("font_color", new Color(0.32f, 0.92f, 1.0f));
		vRadio.AddChild(lblRadTit);

		_lblRadioEstado = new Label
		{
			Text = "RADIO APAGADA · Elige tu estilo Trance",
			ClipText = true
		};
		_lblRadioEstado.AddThemeFontSizeOverride("font_size", fsBody);
		_lblRadioEstado.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.98f));
		vRadio.AddChild(_lblRadioEstado);

		var gridRadio = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridRadio.AddThemeConstantOverride("h_separation", 8);
		gridRadio.AddThemeConstantOverride("v_separation", 8);
		vRadio.AddChild(gridRadio);

		_botonesRadio.Clear();
		foreach (var ch in RadioTranceManager.Canales)
		{
			string cid = ch.Id;
			var btnCh = new Button
			{
				Text = ch.Nombre,
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				CustomMinimumSize = new Vector2(0, hBtn),
				ClipText = true
			};
			btnCh.AddThemeFontSizeOverride("font_size", fsBtn);
			btnCh.Pressed += () => RadioTranceManager.Instancia?.ReproducirCanal(cid, 0);
			gridRadio.AddChild(btnCh);
			_botonesRadio[cid] = btnCh;
		}

		var hRadCtrl = new HBoxContainer();
		hRadCtrl.AddThemeConstantOverride("separation", 8);
		vRadio.AddChild(hRadCtrl);

		var btnOff = CrearBotonAccion("OFF", new Color(0.62f, 0.16f, 0.24f), hBtn);
		btnOff.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		btnOff.AddThemeFontSizeOverride("font_size", fsBtn);
		btnOff.Pressed += () => RadioTranceManager.Instancia?.DetenerRadio();
		hRadCtrl.AddChild(btnOff);

		var btnSig = CrearBotonAccion("SIG. ▶", new Color(0.16f, 0.44f, 0.78f), hBtn);
		btnSig.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		btnSig.AddThemeFontSizeOverride("font_size", fsBtn);
		btnSig.Pressed += () => RadioTranceManager.Instancia?.SiguienteEmisora();
		hRadCtrl.AddChild(btnSig);

		var btnVolMenos = CrearBotonAccion("VOL -", new Color(0.14f, 0.22f, 0.34f), hBtn);
		btnVolMenos.CustomMinimumSize = new Vector2(82, hBtn);
		btnVolMenos.AddThemeFontSizeOverride("font_size", fsBtn);
		btnVolMenos.Pressed += () => RadioTranceManager.Instancia?.AjustarVolumen(-0.10f);
		hRadCtrl.AddChild(btnVolMenos);

		_lblRadioVol = new Label
		{
			Text = $"{Mathf.RoundToInt(AvatarCatalog.PerfilActual.RadioVolumen * 100.0f)}%",
			CustomMinimumSize = new Vector2(58, hBtn),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		_lblRadioVol.AddThemeFontSizeOverride("font_size", fsBody);
		_lblRadioVol.AddThemeColorOverride("font_color", new Color(0.86f, 0.96f, 1.0f));
		hRadCtrl.AddChild(_lblRadioVol);

		var btnVolMas = CrearBotonAccion("VOL +", new Color(0.14f, 0.22f, 0.34f), hBtn);
		btnVolMas.CustomMinimumSize = new Vector2(82, hBtn);
		btnVolMas.AddThemeFontSizeOverride("font_size", fsBtn);
		btnVolMas.Pressed += () => RadioTranceManager.Instancia?.AjustarVolumen(0.10f);
		hRadCtrl.AddChild(btnVolMas);

		// Panel Micrófono en Vivo grande y cómodo
		var panelMic = new PanelContainer();
		panelMic.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.035f, 0.08f, 0.095f, 0.96f),
			BorderColor = new Color(0.22f, 0.92f, 0.56f, 0.70f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		});
		_tabAudioBox.AddChild(panelMic);

		var vMic = new VBoxContainer();
		vMic.AddThemeConstantOverride("separation", 8);
		panelMic.AddChild(vMic);

		var lblMicTit = new Label { Text = "🎙 VOZ EN VIVO (PC: SHIFT · Móvil: MIC)" };
		lblMicTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblMicTit.AddThemeColorOverride("font_color", new Color(0.42f, 0.98f, 0.68f));
		vMic.AddChild(lblMicTit);

		var hMicBtns = new HBoxContainer();
		hMicBtns.AddThemeConstantOverride("separation", 8);
		vMic.AddChild(hMicBtns);

		_btnMicToggle = CrearBotonAccion("MIC: ON", new Color(0.10f, 0.58f, 0.34f), hBtn);
		_btnMicToggle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnMicToggle.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnMicToggle.Pressed += () =>
		{
			var vm = VozLiveManager.Instancia;
			if (vm != null) vm.EstablecerMicHabilitado(!vm.MicHabilitado, true);
		};
		hMicBtns.AddChild(_btnMicToggle);

		_btnMicCanal = CrearBotonAccion("PROX 3D", new Color(0.14f, 0.42f, 0.72f), hBtn);
		_btnMicCanal.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnMicCanal.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnMicCanal.Pressed += () => VozLiveManager.Instancia?.AlternarCanalVoz();
		hMicBtns.AddChild(_btnMicCanal);

		_btnMicTest = CrearBotonAccion("PROBAR", new Color(0.46f, 0.30f, 0.76f), hBtn);
		_btnMicTest.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnMicTest.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnMicTest.Pressed += () =>
		{
			var vm = VozLiveManager.Instancia;
			if (vm != null) vm.EstablecerPruebaLobby(!vm.ProbandoLobby);
		};
		hMicBtns.AddChild(_btnMicTest);

		if (!OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase))
		{
			_btnMicDisp = CrearBotonAccion("DISP: Default", new Color(0.16f, 0.24f, 0.36f), hBtn - 4);
			_btnMicDisp.AddThemeFontSizeOverride("font_size", fsBody);
			_btnMicDisp.ClipText = true;
			_btnMicDisp.Pressed += CiclarDispositivoMicPc;
			vMic.AddChild(_btnMicDisp);
		}

		_vuMic = new ProgressBar
		{
			MinValue = 0.0,
			MaxValue = 100.0,
			Value = 0.0,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(0, 14)
		};
		var vuBg = new StyleBoxFlat { BgColor = new Color(0.06f, 0.10f, 0.14f, 0.9f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 };
		var vuFill = new StyleBoxFlat { BgColor = new Color(0.20f, 0.96f, 0.48f, 0.95f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 };
		_vuMic.AddThemeStyleboxOverride("background", vuBg);
		_vuMic.AddThemeStyleboxOverride("fill", vuFill);
		vMic.AddChild(_vuMic);

		_lblMicEstado = new Label { Text = "Micrófono listo", ClipText = true };
		_lblMicEstado.AddThemeFontSizeOverride("font_size", fsSub);
		_lblMicEstado.AddThemeColorOverride("font_color", new Color(0.75f, 0.88f, 0.94f));
		vMic.AddChild(_lblMicEstado);

		// Pie de estado fijo debajo de las pestañas
		_lblEstadoRed = new Label
		{
			Text = "Listo. Elige tu avatar y toca JUGAR.",
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		_lblEstadoRed.AddThemeFontSizeOverride("font_size", fsBody);
		_lblEstadoRed.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 1.0f));
		vDer.AddChild(_lblEstadoRed);

		CambiarPestanaDerecha(0);
	}

	private void CambiarPestanaDerecha(int idx)
	{
		_tabActivaIdx = idx;
		if (idx == 3 && _chkSalaFranco != null && SistemaMisiones.ModoSeleccionado == SistemaMisiones.ModoJuego.Misiones && SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdMision04Franco)
		{
			_chkSalaFranco.ButtonPressed = true;
		}
		if (_tabJugarBox != null) _tabJugarBox.Visible = (idx == 0);
		if (_tabAvatarBox != null) _tabAvatarBox.Visible = (idx == 1);
		if (_tabArmeriaBox != null) _tabArmeriaBox.Visible = (idx == 2);
		if (_tabRedBox != null) _tabRedBox.Visible = (idx == 3);
		if (_tabAudioBox != null) _tabAudioBox.Visible = (idx == 4);

		void EstilarTab(Button b, bool act, Color bgOn, Color bdOn)
		{
			if (b == null) return;
			var sb = new StyleBoxFlat
			{
				BgColor = act ? bgOn : new Color(0.11f, 0.16f, 0.25f, 0.94f),
				BorderColor = act ? bdOn : new Color(0.24f, 0.34f, 0.48f, 0.55f),
				BorderWidthLeft = act ? 2 : 1,
				BorderWidthRight = act ? 2 : 1,
				BorderWidthTop = act ? 2 : 1,
				BorderWidthBottom = act ? 3 : 1,
				CornerRadiusTopLeft = 8,
				CornerRadiusTopRight = 8,
				CornerRadiusBottomLeft = 8,
				CornerRadiusBottomRight = 8
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}
		EstilarTab(_btnTabJugar, idx == 0, new Color(0.10f, 0.50f, 0.84f, 0.98f), new Color(0.42f, 0.92f, 1.0f, 0.98f));
		EstilarTab(_btnTabAvatar, idx == 1, new Color(0.68f, 0.32f, 0.82f, 0.98f), new Color(0.96f, 0.68f, 1.0f, 0.98f));
		EstilarTab(_btnTabArmeria, idx == 2, new Color(0.76f, 0.46f, 0.08f, 0.98f), new Color(1.0f, 0.86f, 0.30f, 0.98f));
		EstilarTab(_btnTabRed, idx == 3, new Color(0.10f, 0.54f, 0.36f, 0.98f), new Color(0.34f, 1.0f, 0.66f, 0.98f));
		EstilarTab(_btnTabAudio, idx == 4, new Color(0.36f, 0.26f, 0.72f, 0.98f), new Color(0.74f, 0.62f, 1.0f, 0.98f));

		ActualizarVisorCentralSegunPestana();
		if (idx == 1) RefrescarLabelsCustomAvatar();
		if (idx == 2) RefrescarArmeriaUi();
	}

	private void ActualizarVisorCentralSegunPestana()
	{
		bool enArmeria = _tabActivaIdx == 2;
		bool enAvatarTab = _tabActivaIdx == 1;
		if (_rigPreview != null && IsInstanceValid(_rigPreview))
		{
			_rigPreview.Visible = !enArmeria;
			if (!enArmeria)
			{
				_rigPreview.EstablecerModoCasual(enAvatarTab);
				if (!enAvatarTab)
				{
					_rigPreview.EquiparArma(0);
					_rigPreview.AplicarAccesoriosArmasGuardados();
				}
				_rigPreview.AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual.Custom);
			}
		}
		if (_pivoteArmaPreview != null && IsInstanceValid(_pivoteArmaPreview))
		{
			_pivoteArmaPreview.Visible = enArmeria;
			if (enArmeria) ReconstruirPreviewArma3D();
		}

		if (enArmeria)
		{
			ObtenerInfoArmaArmeria(_armeriaArmaIdx, out string titulo, out string tag);
			if (_lblAvatarNombre != null) _lblAvatarNombre.Text = $"🔫 {titulo}";
			if (_lblAvatarRol != null) _lblAvatarRol.Text = $"Armería 3D · Categoría: {tag}";
		}
		else
		{
			var info = AvatarCatalog.Obtener(AvatarCatalog.PerfilActual.AvatarId);
			if (_lblAvatarNombre != null) _lblAvatarNombre.Text = info.Nombre.ToUpperInvariant();
			if (_lblAvatarRol != null) _lblAvatarRol.Text = $"Especialidad: {info.Rol}";
		}
	}

	private void ConstruirEscenaPreview(SubViewport sv)
	{
		var env = new WorldEnvironment();
		var e = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color,
			BackgroundColor = new Color(0.045f, 0.07f, 0.12f, 1.0f),
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = new Color(0.78f, 0.86f, 0.96f),
			AmbientLightEnergy = 0.88f
		};
		env.Environment = e;
		sv.AddChild(env);

		var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-35, 35, 0), LightEnergy = 1.6f };
		sv.AddChild(sun);

		var rim = new DirectionalLight3D { RotationDegrees = new Vector3(-15, -140, 0), LightEnergy = 0.65f, LightColor = new Color(0.35f, 0.80f, 1.0f) };
		sv.AddChild(rim);

		// Sin podio cilíndrico 3D para que al rotar, acercar o mover el avatar jamás se arrastre ni estorbe un podio bajo los pies
		_camPreview = new Camera3D { Position = new Vector3(0.0f, 1.05f, -2.55f), Fov = 42.0f, Current = true, Near = 0.04f };
		sv.AddChild(_camPreview);

		_pivotePreview = new Node3D { Name = "PivotePreview" };
		sv.AddChild(_pivotePreview);

		_rigPreview = new AvatarRigController { Name = "RigPreview" };
		_pivotePreview.AddChild(_rigPreview);

		_pivoteArmaPreview = new Node3D { Name = "PivoteArmaPreview", Position = new Vector3(0.0f, 0.98f, 0.0f), Visible = false };
		_pivotePreview.AddChild(_pivoteArmaPreview);
		ActualizarCamaraPreview();
	}

	private void AbrirPantallaCreditosLobby()
	{
		if (_pantallaCreditos == null || !IsInstanceValid(_pantallaCreditos))
		{
			_pantallaCreditos = new PantallaCreditosLicencias { Name = "PantallaCreditosLobby" };
			AddChild(_pantallaCreditos);
		}
		_pantallaCreditos.Abrir();
	}

	private void ActualizarBotonPausaGiro()
	{
		if (_btnPausaGiro == null) return;
		_btnPausaGiro.Text = _giroAutoPausado ? "▶ GIRAR MODELO" : "⏸ PAUSAR GIRO";
		var sb = new StyleBoxFlat
		{
			BgColor = _giroAutoPausado ? new Color(0.76f, 0.46f, 0.08f, 0.96f) : new Color(0.16f, 0.36f, 0.56f, 0.96f),
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
		};
		_btnPausaGiro.AddThemeStyleboxOverride("normal", sb);
		_btnPausaGiro.AddThemeStyleboxOverride("hover", sb);
		_btnPausaGiro.AddThemeStyleboxOverride("pressed", sb);
	}

	private void ResetearCamaraPreview()
	{
		_orbitYaw = 0.35f;
		_orbitPitch = 0.06f;
		_orbitDist = _tabActivaIdx == 2 ? 2.15f : 2.55f;
		_orbitPan = Vector3.Zero;
		ActualizarCamaraPreview();
	}

	private void ActualizarCamaraPreview()
	{
		if (_camPreview == null || !IsInstanceValid(_camPreview)) return;
		Vector3 baseTarget = new Vector3(0.0f, 0.96f, 0.0f) + _orbitPan;
		float cosP = Mathf.Cos(_orbitPitch);
		Vector3 offset = new Vector3(
			Mathf.Sin(_orbitYaw) * cosP,
			Mathf.Sin(_orbitPitch),
			-Mathf.Cos(_orbitYaw) * cosP
		) * _orbitDist;
		_camPreview.Position = baseTarget + offset;
		_camPreview.LookAt(baseTarget, Vector3.Up);
	}

	public override void _Input(InputEvent @event)
	{
		// Garantizar liberación limpia de dedos/botones aunque se suelten fuera del rectángulo del visor
		if (@event is InputEventMouseButton mb && !mb.Pressed)
		{
			if (mb.ButtonIndex == MouseButton.Left) _arrastrandoPreview = false;
			if (mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle) _panPreview = false;
		}
		else if (@event is InputEventScreenTouch st && !st.Pressed)
		{
			_toquesPreview.Remove(st.Index);
			if (_toquesPreview.Count < 2)
			{
				_prevPinchDist = -1.0f;
				_prevPinchCenter = Vector2.Zero;
			}
		}
	}

	private void ProcesarInputVisorPreview(InputEvent ev, Control svContainer)
	{
		// 1. Gesto nativo de pellizco (trackpad / algunos Android)
		if (ev is InputEventMagnifyGesture mag)
		{
			if (mag.Factor > 0.01f)
			{
				_orbitDist = Mathf.Clamp(_orbitDist / mag.Factor, 0.42f, 4.60f);
				ActualizarCamaraPreview();
				svContainer.AcceptEvent();
			}
			return;
		}

		// 2. Multi-touch Android (1 dedo = órbita libre 360° Yaw+Pitch; 2 dedos = Pinch Zoom + Pan libre estilo [B])
		if (ev is InputEventScreenTouch st)
		{
			if (st.Pressed)
			{
				_toquesPreview[st.Index] = st.Position;
				if (_toquesPreview.Count >= 2)
				{
					using var en = _toquesPreview.Values.GetEnumerator();
					en.MoveNext(); Vector2 p0 = en.Current;
					en.MoveNext(); Vector2 p1 = en.Current;
					_prevPinchDist = p0.DistanceTo(p1);
					_prevPinchCenter = (p0 + p1) * 0.5f;
				}
			}
			else
			{
				_toquesPreview.Remove(st.Index);
				if (_toquesPreview.Count < 2)
				{
					_prevPinchDist = -1.0f;
					_prevPinchCenter = Vector2.Zero;
				}
			}
			svContainer.AcceptEvent();
			return;
		}

		if (ev is InputEventScreenDrag sd)
		{
			_toquesPreview[sd.Index] = sd.Position;
			if (_toquesPreview.Count >= 2)
			{
				using var en = _toquesPreview.Values.GetEnumerator();
				en.MoveNext(); Vector2 p0 = en.Current;
				en.MoveNext(); Vector2 p1 = en.Current;
				float dist = p0.DistanceTo(p1);
				Vector2 center = (p0 + p1) * 0.5f;
				if (_prevPinchDist > 8.0f)
				{
					float dDist = dist - _prevPinchDist;
					Vector2 dPan = center - _prevPinchCenter;
					if (Mathf.Abs(dDist) > 0.5f)
					{
						float zFac = Mathf.Clamp(1.0f - dDist * 0.0045f, 0.85f, 1.15f);
						_orbitDist = Mathf.Clamp(_orbitDist * zFac, 0.42f, 4.60f);
					}
					if (dPan.LengthSquared() > 0.25f && _camPreview != null)
					{
						float panSc = _orbitDist * 0.0020f;
						Basis cb = _camPreview.GlobalTransform.Basis;
						_orbitPan += (-cb.X * dPan.X + cb.Y * dPan.Y) * panSc;
						_orbitPan = new Vector3(Mathf.Clamp(_orbitPan.X, -0.85f, 0.85f), Mathf.Clamp(_orbitPan.Y, -0.85f, 0.90f), Mathf.Clamp(_orbitPan.Z, -0.85f, 0.85f));
					}
					ActualizarCamaraPreview();
				}
				_prevPinchDist = dist;
				_prevPinchCenter = center;
			}
			else
			{
				_orbitYaw += sd.Relative.X * 0.011f;
				_orbitPitch = Mathf.Clamp(_orbitPitch + sd.Relative.Y * 0.010f, -1.46f, 1.46f);
				ActualizarCamaraPreview();
			}
			svContainer.AcceptEvent();
			return;
		}

		// 3. Ratón PC estilo Inspector [B] (Rueda = Zoom, Clic Izq = Órbita 360° libre, Clic Der/Med = Pan, 2×Clic = Reset)
		if (ev is InputEventMouseButton mb)
		{
			if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
			{
				_orbitDist = Mathf.Clamp(_orbitDist * 0.88f, 0.42f, 4.60f);
				ActualizarCamaraPreview();
				svContainer.AcceptEvent();
			}
			else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
			{
				_orbitDist = Mathf.Clamp(_orbitDist * 1.13f, 0.42f, 4.60f);
				ActualizarCamaraPreview();
				svContainer.AcceptEvent();
			}
			else if (mb.ButtonIndex == MouseButton.Left)
			{
				if (mb.Pressed && mb.DoubleClick)
				{
					ResetearCamaraPreview();
				}
				_arrastrandoPreview = mb.Pressed;
				svContainer.AcceptEvent();
			}
			else if (mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle)
			{
				_panPreview = mb.Pressed;
				svContainer.AcceptEvent();
			}
			return;
		}

		if (ev is InputEventMouseMotion mm)
		{
			if (_arrastrandoPreview)
			{
				_orbitYaw += mm.Relative.X * 0.011f;
				_orbitPitch = Mathf.Clamp(_orbitPitch + mm.Relative.Y * 0.010f, -1.46f, 1.46f);
				ActualizarCamaraPreview();
				svContainer.AcceptEvent();
			}
			else if (_panPreview && _camPreview != null)
			{
				float panSc = _orbitDist * 0.0020f;
				Basis cb = _camPreview.GlobalTransform.Basis;
				_orbitPan += (-cb.X * mm.Relative.X + cb.Y * mm.Relative.Y) * panSc;
				_orbitPan = new Vector3(Mathf.Clamp(_orbitPan.X, -0.85f, 0.85f), Mathf.Clamp(_orbitPan.Y, -0.85f, 0.90f), Mathf.Clamp(_orbitPan.Z, -0.85f, 0.85f));
				ActualizarCamaraPreview();
				svContainer.AcceptEvent();
			}
		}
	}

	private void ReconstruirPreviewArma3D()
	{
		if (_pivoteArmaPreview == null || !IsInstanceValid(_pivoteArmaPreview)) return;
		foreach (Node c in _pivoteArmaPreview.GetChildren()) c.QueueFree();
		var mod = AvatarRigController.ConstruirPreviewArma3D(_armeriaArmaIdx);
		if (mod != null) _pivoteArmaPreview.AddChild(mod);
	}

	private void SeleccionarAvatar(int id, bool guardar)
	{
		id = Mathf.Clamp(id, 0, AvatarCatalog.Avatares.Count - 1);
		if (guardar)
		{
			AvatarCatalog.PerfilActual.AvatarId = id;
			AvatarCatalog.GuardarPerfil();
		}

		var info = AvatarCatalog.Obtener(id);
		if (_tabActivaIdx != 2)
		{
			if (_lblAvatarNombre != null) _lblAvatarNombre.Text = info.Nombre.ToUpperInvariant();
			if (_lblAvatarRol != null) _lblAvatarRol.Text = $"Especialidad: {info.Rol}";
		}

		for (int i = 0; i < _botonesAvatar.Count; i++)
		{
			var b = _botonesAvatar[i];
			bool sel = (i == id);
			var sb = new StyleBoxFlat
			{
				BgColor = sel ? new Color(0.12f, 0.28f, 0.44f, 0.95f) : new Color(0.06f, 0.09f, 0.14f, 0.90f),
				BorderColor = sel ? info.ColorAcento : new Color(0.22f, 0.30f, 0.42f, 0.65f),
				BorderWidthLeft = sel ? 3 : 1,
				BorderWidthRight = sel ? 3 : 1,
				BorderWidthTop = sel ? 3 : 1,
				BorderWidthBottom = sel ? 3 : 1,
				CornerRadiusTopLeft = 8,
				CornerRadiusTopRight = 8,
				CornerRadiusBottomLeft = 8,
				CornerRadiusBottomRight = 8
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}

		if (_rigPreview != null)
		{
			_rigPreview.CargarAvatar(id, modoPreview: true);
			_rigPreview.EstablecerModoCasual(_tabActivaIdx == 1);
			if (_tabActivaIdx != 1)
			{
				_rigPreview.EquiparArma(0);
				_rigPreview.AplicarAccesoriosArmasGuardados();
			}
			_rigPreview.AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual.Custom);
			_rigPreview.ActualizarMovimiento(Vector2.Zero, true, false, false, 0.0f, false);
		}
		RefrescarLabelsCustomAvatar();
	}

	public override void _Process(double delta)
	{
		while (_colaUiLobby.TryDequeue(out var act))
		{
			try { act?.Invoke(); } catch { }
		}
		if (_camPreview != null)
		{
			// Flechas de teclado giran el podio en la dirección natural (→ gira a la derecha, ← a la izquierda, ↑/↓ inclinan) siempre que no se esté escribiendo texto
			bool escribiendoTexto = GetViewport()?.GuiGetFocusOwner() is LineEdit;
			bool giroTeclado = false;
			if (!escribiendoTexto)
			{
				float dtCam = (float)delta;
				if (Input.IsKeyPressed(Key.Right)) { _orbitYaw += dtCam * 1.65f; giroTeclado = true; }
				if (Input.IsKeyPressed(Key.Left)) { _orbitYaw -= dtCam * 1.65f; giroTeclado = true; }
				if (Input.IsKeyPressed(Key.Up)) { _orbitPitch = Mathf.Clamp(_orbitPitch + dtCam * 1.25f, -1.46f, 1.46f); giroTeclado = true; }
				if (Input.IsKeyPressed(Key.Down)) { _orbitPitch = Mathf.Clamp(_orbitPitch - dtCam * 1.25f, -1.46f, 1.46f); giroTeclado = true; }
				if (giroTeclado) ActualizarCamaraPreview();
			}
			if (!giroTeclado && !_giroAutoPausado && !_arrastrandoPreview && !_panPreview && _toquesPreview.Count == 0)
			{
				_orbitYaw += (float)delta * 0.42f;
				ActualizarCamaraPreview();
			}
		}
		if (_vuMic != null && VozLiveManager.Instancia != null)
		{
			_vuMic.Value = VozLiveManager.Instancia.ProbandoLobby ? VozLiveManager.Instancia.NivelMic * 100.0f : 0.0f;
		}
	}

	private void CiclarDispositivoMicPc()
	{
		var vm = VozLiveManager.Instancia;
		if (vm == null) return;
		string[] devs = vm.ObtenerDispositivosEntrada();
		if (devs.Length == 0)
		{
			ActualizarUiMic();
			return;
		}
		string actual = AvatarCatalog.PerfilActual.MicDispositivo ?? "Default";
		int idx = Array.FindIndex(devs, d => d.Equals(actual, StringComparison.OrdinalIgnoreCase));
		string sig = devs[(idx + 1) % devs.Length];
		vm.AplicarDispositivoEntrada(sig, guardar: true);
		ActualizarUiMic();
	}

	private void ActualizarUiMic()
	{
		var vm = VozLiveManager.Instancia;
		if (vm == null) return;
		if (_btnMicToggle != null)
		{
			_btnMicToggle.Text = vm.MicHabilitado ? "MIC: ON" : "MIC: OFF";
			var sb = new StyleBoxFlat
			{
				BgColor = vm.MicHabilitado ? new Color(0.10f, 0.58f, 0.34f) : new Color(0.54f, 0.18f, 0.22f),
				CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6
			};
			_btnMicToggle.AddThemeStyleboxOverride("normal", sb);
			_btnMicToggle.AddThemeStyleboxOverride("hover", sb);
		}
		if (_btnMicCanal != null)
		{
			_btnMicCanal.Text = vm.CanalGlobal ? "GLOBAL" : "PROX 3D";
		}
		if (_btnMicTest != null)
		{
			_btnMicTest.Text = vm.ProbandoLobby ? "PROBANDO..." : "PROBAR";
		}
		if (_btnMicDisp != null)
		{
			string[] devs = vm.ObtenerDispositivosEntrada();
			_btnMicDisp.Text = devs.Length == 0
				? "DISP: Sin micrófono detectado"
				: $"DISP: {AvatarCatalog.PerfilActual.MicDispositivo}";
		}
		if (_lblMicEstado != null)
		{
			_lblMicEstado.Text = vm.EstadoTexto;
		}
	}

	private void RefrescarListaSalasLan()
	{
		if (_listaSalasLan == null || RedMultijugador.Instancia == null) return;
		foreach (Node c in _listaSalasLan.GetChildren()) c.QueueFree();

		var salas = RedMultijugador.Instancia.ObtenerSalasLan();
		if (salas.Count == 0)
		{
			var vacio = new Label
			{
				Text = "Buscando salas en Wi-Fi / Hotspot...",
				AutowrapMode = TextServer.AutowrapMode.Word
			};
			vacio.AddThemeFontSizeOverride("font_size", _esMovilLobby ? 17 : 15);
			vacio.AddThemeColorOverride("font_color", new Color(0.68f, 0.78f, 0.88f));
			_listaSalasLan.AddChild(vacio);
			return;
		}

		foreach (var s in salas)
		{
			var fila = new HBoxContainer();
			fila.AddThemeConstantOverride("separation", 8);
			var lbl = new Label
			{
				Text = $"{s.Sala} ({s.Ip}) [{s.Jugadores}/{s.Max}]",
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				VerticalAlignment = VerticalAlignment.Center,
				ClipText = true
			};
			lbl.AddThemeFontSizeOverride("font_size", _esMovilLobby ? 18 : 15);
			fila.AddChild(lbl);

			string ipCap = s.Ip;
			int portCap = s.Puerto > 0 ? s.Puerto : RedMultijugador.PuertoJuegoDefault;
			int hJoin = _esMovilLobby ? 44 : 38;
			var btn = CrearBotonAccion("UNIRSE", new Color(0.16f, 0.62f, 0.86f), hJoin);
			btn.CustomMinimumSize = new Vector2(_esMovilLobby ? 124 : 104, hJoin);
			btn.AddThemeFontSizeOverride("font_size", _esMovilLobby ? 17 : 15);
			btn.Pressed += () => ConectarCliente(ipCap, portCap, esVps: false);
			fila.AddChild(btn);

			_listaSalasLan.AddChild(fila);
		}
	}

	private void SeleccionarModoJuego(SistemaMisiones.ModoJuego modo)
	{
		SistemaMisiones.ModoSeleccionado = modo;
		ActualizarUiModoJuego();
	}

	private void ActualizarUiModoJuego()
	{
		bool enMis = SistemaMisiones.ModoSeleccionado == SistemaMisiones.ModoJuego.Misiones;
		bool enAr = SistemaMisiones.EnModoArMixta;
		bool enComp = SistemaMisiones.EnModoCompetencias;
		bool enOpen = !enMis && !enAr && !enComp;
		if (_panelMisiones != null) _panelMisiones.Visible = enMis;
		if (_panelCarreras != null) _panelCarreras.Visible = enComp;
		if (_panelAr != null) _panelAr.Visible = enAr;
		if (_panelRanurasSave != null) _panelRanurasSave.Visible = enOpen && !Sector5SaveManager.EsModoAdmin;

		StyleBoxFlat MkTab(bool activo, Color bgOn, Color bdOn) => new()
		{
			BgColor = activo ? bgOn : new Color(0.16f, 0.22f, 0.32f, 0.92f),
			BorderColor = activo ? bdOn : new Color(0.28f, 0.38f, 0.52f, 0.45f),
			BorderWidthLeft = activo ? 2 : 1,
			BorderWidthRight = activo ? 2 : 1,
			BorderWidthTop = activo ? 2 : 1,
			BorderWidthBottom = activo ? 2 : 1,
			CornerRadiusTopLeft = 7,
			CornerRadiusTopRight = 7,
			CornerRadiusBottomLeft = 7,
			CornerRadiusBottomRight = 7
		};
		var sbOpen = MkTab(enOpen, new Color(0.10f, 0.54f, 0.86f, 0.98f), new Color(0.42f, 0.92f, 1.0f, 0.95f));
		var sbMis = MkTab(enMis, new Color(0.76f, 0.46f, 0.08f, 0.98f), new Color(1.0f, 0.84f, 0.30f, 0.98f));
		var sbComp = MkTab(enComp, new Color(0.84f, 0.14f, 0.26f, 0.98f), new Color(1.0f, 0.52f, 0.62f, 0.98f));
		var sbAr = MkTab(enAr, new Color(0.06f, 0.60f, 0.54f, 0.98f), new Color(0.30f, 1.0f, 0.88f, 0.98f));
		if (_btnModoOpen != null)
		{
			_btnModoOpen.AddThemeStyleboxOverride("normal", sbOpen);
			_btnModoOpen.AddThemeStyleboxOverride("hover", sbOpen);
			_btnModoOpen.AddThemeStyleboxOverride("pressed", sbOpen);
		}
		if (_btnModoMisiones != null)
		{
			_btnModoMisiones.AddThemeStyleboxOverride("normal", sbMis);
			_btnModoMisiones.AddThemeStyleboxOverride("hover", sbMis);
			_btnModoMisiones.AddThemeStyleboxOverride("pressed", sbMis);
		}
		if (_btnModoCarreras != null)
		{
			_btnModoCarreras.AddThemeStyleboxOverride("normal", sbComp);
			_btnModoCarreras.AddThemeStyleboxOverride("hover", sbComp);
			_btnModoCarreras.AddThemeStyleboxOverride("pressed", sbComp);
		}
		if (_btnModoAr != null)
		{
			_btnModoAr.AddThemeStyleboxOverride("normal", sbAr);
			_btnModoAr.AddThemeStyleboxOverride("hover", sbAr);
			_btnModoAr.AddThemeStyleboxOverride("pressed", sbAr);
		}

		var sel = SistemaMisiones.ObtenerMisionSeleccionada();
		foreach (var kv in _botonesMision)
		{
			bool activo = kv.Key == sel.Id;
			kv.Value.AddThemeStyleboxOverride("normal", new StyleBoxFlat
			{
				BgColor = activo ? new Color(0.62f, 0.38f, 0.08f, 0.96f) : new Color(0.13f, 0.16f, 0.22f, 0.88f),
				BorderColor = activo ? new Color(1.0f, 0.86f, 0.32f, 0.95f) : new Color(0.32f, 0.38f, 0.46f, 0.45f),
				BorderWidthLeft = activo ? 2 : 1,
				BorderWidthRight = activo ? 2 : 1,
				BorderWidthTop = activo ? 2 : 1,
				BorderWidthBottom = activo ? 2 : 1,
				CornerRadiusTopLeft = 5,
				CornerRadiusTopRight = 5,
				CornerRadiusBottomLeft = 5,
				CornerRadiusBottomRight = 5
			});
		}

		if (_lblMisionResumen != null) _lblMisionResumen.Text = sel.Resumen;
		if (_btnSolo != null)
		{
			if (enComp)
			{
				void EstCompSub(Button b, bool on, Color bgOn, Color bdOn)
				{
					if (b == null) return;
					var sbS = MkTab(on, bgOn, bdOn);
					b.AddThemeStyleboxOverride("normal", sbS);
					b.AddThemeStyleboxOverride("hover", sbS);
					b.AddThemeStyleboxOverride("pressed", sbS);
				}
				int subC = SistemaMisiones.CompetenciaSubModo;
				EstCompSub(_btnCompCarreras, subC == 0, new Color(0.80f, 0.14f, 0.26f, 0.98f), new Color(1.0f, 0.56f, 0.64f, 0.98f));
				EstCompSub(_btnCompCorte, subC == 1, new Color(0.76f, 0.46f, 0.08f, 0.98f), new Color(1.0f, 0.88f, 0.28f, 0.98f));
				EstCompSub(_btnCompParkour, subC == 2, new Color(0.06f, 0.58f, 0.52f, 0.98f), new Color(0.34f, 1.0f, 0.88f, 0.98f));

				if (_lblCompResumen != null)
				{
					_lblCompResumen.Text = subC switch
					{
						1 => "✂️ COMPETENCIA DE CORTE AÉREO ($) — 45 s en la Arena de La Coromoto con pilas de madera apiladas: Patada Baja [H] lanza los troncos al aire, párteolos antes de caer con tu Katana Samurai [,] para llenar la Barra de Furia (0–100%) y desata la TORMENTA DE CORTES Slow-Mo [U]. Premios $200–$1,400.",
						2 => "🤸 PARKOUR EN MARACAY (VS RIVALES) — PC y Android · 100% al aire libre por azoteas verificadas: rampas neón, trampolines dorados y cajas empujables vs 2–6 rivales NPC (Amara Cyber, Amara Urban y Escuadrón). Combo Flow, Rango S/A/B/C y premios en $.",
						_ => "🏁 CARRERAS CAÓTICAS EN MARACAY — 4 Superdeportivos (Ferrari SF90 XX, McLaren 650S GT3, Lexus BEV Sport, Bugatti EB110 SS) · Circuito 2/3 Vueltas vs IA, Drift & Donuts 360° y Contrarreloj · Nieve/Granizo/Huracán y CAOS HARD.",
					};
				}

				_btnSolo.Text = subC switch
				{
					1 => "✂️ INICIAR COMPETENCIA DE CORTE AÉREO",
					2 => "🤸 INICIAR PARKOUR EN MARACAY",
					_ => "🏁 ENTRAR A CARRERAS CAÓTICAS",
				};
				Color bgCta = subC switch
				{
					1 => new Color(0.84f, 0.50f, 0.08f, 0.98f),
					2 => new Color(0.06f, 0.58f, 0.52f, 0.98f),
					_ => new Color(0.84f, 0.14f, 0.24f, 0.98f),
				};
				var sbPlayComp = new StyleBoxFlat
				{
					BgColor = bgCta,
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayComp);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = bgCta.Lightened(0.12f),
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				});
			}
			else if (enAr)
			{
				void EstArSub(Button b, bool on, Color bgOn, Color bdOn)
				{
					if (b == null) return;
					var sbS = MkTab(on, bgOn, bdOn);
					b.AddThemeStyleboxOverride("normal", sbS);
					b.AddThemeStyleboxOverride("hover", sbS);
					b.AddThemeStyleboxOverride("pressed", sbS);
				}
				int subAr = SistemaMisiones.ArSubModo;
				EstArSub(_btnArColision, subAr == 1, new Color(0.76f, 0.12f, 0.20f, 0.98f), new Color(1.0f, 0.82f, 0.24f, 0.98f));
				EstArSub(_btnArLibre, subAr == 0, new Color(0.08f, 0.50f, 0.46f, 0.98f), new Color(0.32f, 1.0f, 0.88f, 0.98f));
				EstArSub(_btnArPerimetro, subAr == 2, new Color(0.64f, 0.42f, 0.08f, 0.98f), new Color(1.0f, 0.86f, 0.30f, 0.98f));

				if (_lblArResumen != null)
				{
					_lblArResumen.Text = subAr switch
					{
						1 => "💥 COLISIÓN (AR) — Estampida sin tregua en horario real: arranca corriendo hacia donde quieras con Rifle M16A2 y Motosierra (sin cansancio), ábrete paso entre ríos de sangre, gritos de horror, rocas escalables para saltar sobre la multitud, puntos animados y evolución de armas por racha.",
						2 => "🎖️ OPERACIÓN PERÍMETRO REAL (AR) — 4 fases tácticas en Realidad Aumentada contra Brecha de Drones, Enjambre Kamikaze 360°, Asalto Aéreo y Jefe Nodriza.",
						_ => "📷 VISOR AR / VR MIXTA — Cámara real en vivo, GPS Maracay, VR Box estéreo, hostiles AR libres y captura offline al VPS.",
					};
				}

				_btnSolo.Text = subAr switch
				{
					1 => "💥 INICIAR COLISIÓN (AR)",
					2 => "🎖️ INICIAR OPERACIÓN PERÍMETRO REAL",
					_ => "📷 INICIAR VISOR AR / VR MIXTA",
				};
				Color bgArCta = subAr == 1 ? new Color(0.82f, 0.14f, 0.22f, 0.98f) : new Color(0.06f, 0.62f, 0.54f, 0.98f);
				var sbPlayAr = new StyleBoxFlat
				{
					BgColor = bgArCta,
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayAr);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = bgArCta.Lightened(0.12f),
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				});
			}
			else if (enMis)
			{
				_btnSolo.Text = $"▶ INICIAR MISIÓN {sel.Numero:D2} (OFFLINE)";
				var sbPlayMis = new StyleBoxFlat
				{
					BgColor = new Color(0.84f, 0.46f, 0.08f, 0.98f),
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayMis);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = new Color(0.92f, 0.56f, 0.14f, 0.98f),
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				});
			}
			else
			{
				bool continuarGuardada = !Sector5SaveManager.EsModoAdmin && Sector5SaveManager.Datos.TienePartidaGuardada;
				_btnSolo.Text = Sector5SaveManager.EsModoAdmin
					? "👑 JUGAR OPEN (ADMIN LIBERADO)"
					: (continuarGuardada
						? $"▶ CONTINUAR PARTIDA (RANURA {Sector5SaveManager.RanuraActiva + 1})"
						: $"🌍 INICIAR MUNDO ABIERTO (RANURA {Sector5SaveManager.RanuraActiva + 1})");
				Color bgOpen = Sector5SaveManager.EsModoAdmin
					? new Color(0.76f, 0.50f, 0.08f, 0.98f)
					: (continuarGuardada ? new Color(0.10f, 0.62f, 0.36f, 0.98f) : new Color(0.10f, 0.56f, 0.88f, 0.98f));
				var sbPlayOpen = new StyleBoxFlat
				{
					BgColor = bgOpen,
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayOpen);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = bgOpen.Lightened(0.10f),
					CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
				});
			}
		}
	}

	private void RefrescarCuentaYRanurasUi()
	{
		bool adminOn = Sector5SaveManager.EsModoAdmin;
		void EstCuenta(Button b, bool activo, Color bg)
		{
			if (b == null) return;
			var sb = new StyleBoxFlat
			{
				BgColor = activo ? bg : new Color(0.10f, 0.13f, 0.20f, 0.88f),
				BorderColor = activo ? Colors.White : new Color(0.32f, 0.42f, 0.58f, 0.65f),
				BorderWidthLeft = activo ? 2 : 1, BorderWidthRight = activo ? 2 : 1,
				BorderWidthTop = activo ? 2 : 1, BorderWidthBottom = activo ? 2 : 1,
				CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}
		EstCuenta(_btnCuentaJugador, !adminOn, new Color(0.14f, 0.52f, 0.36f, 0.95f));
		EstCuenta(_btnCuentaAdmin, adminOn, new Color(0.76f, 0.52f, 0.08f, 0.96f));

		if (_lblSaldoLobby != null) _lblSaldoLobby.Text = $"Saldo: ${Sector5SaveManager.Dolares:N0}";

		for (int i = 0; i < Sector5SaveManager.TotalRanuras; i++)
		{
			var btn = _botonesRanura[i];
			if (btn == null) continue;
			var res = Sector5SaveManager.ObtenerResumenRanura(i);
			bool sel = !adminOn && Sector5SaveManager.RanuraActiva == i;
			btn.Text = res.Ocupada
				? $"  [{i + 1}] {res.Nombre} · ${res.Dolares:N0} · {res.Sector}{(string.IsNullOrEmpty(res.Fecha) ? "" : $" ({res.Fecha})")}"
				: $"  [{i + 1}] RANURA VACÍA — Nueva partida ($0 · manos desnudas)";
			var sb = new StyleBoxFlat
			{
				BgColor = sel ? new Color(0.12f, 0.38f, 0.28f, 0.96f) : new Color(0.08f, 0.11f, 0.17f, 0.90f),
				BorderColor = sel ? new Color(0.36f, 1.0f, 0.68f, 0.95f) : new Color(0.24f, 0.32f, 0.44f, 0.55f),
				BorderWidthLeft = sel ? 2 : 1, BorderWidthRight = sel ? 2 : 1,
				BorderWidthTop = sel ? 2 : 1, BorderWidthBottom = sel ? 2 : 1,
				CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
			};
			btn.AddThemeStyleboxOverride("normal", sb);
			btn.AddThemeStyleboxOverride("hover", sb);
			btn.AddThemeStyleboxOverride("pressed", sb);
		}
		bool activaOcupada = !adminOn && Sector5SaveManager.Datos.TienePartidaGuardada;
		if (_btnNuevaEnRanura != null) _btnNuevaEnRanura.Visible = activaOcupada;
		if (_btnBorrarRanura != null) _btnBorrarRanura.Disabled = !activaOcupada && Sector5SaveManager.Dolares == 0 && Sector5SaveManager.Datos.ArmasPoseidasOpen.Count == 0;
	}

	// =========================================================================
	// PESTAÑA 1: PERSONALIZACIÓN DE AVATAR (CABELLO LARGO, ROPA, PIEL, ZAPATOS)
	// =========================================================================
	private void ConstruirTabPersonalizacionAvatar(VBoxContainer parent, int fsSec, int fsBody, int fsSub, int hBtn)
	{
		_tabAvatarBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		_tabAvatarBox.AddThemeConstantOverride("separation", 8);
		parent.AddChild(_tabAvatarBox);

		var panelAv = new PanelContainer();
		panelAv.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.045f, 0.04f, 0.10f, 0.96f),
			BorderColor = new Color(0.84f, 0.48f, 1.0f, 0.72f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		_tabAvatarBox.AddChild(panelAv);

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 6);
		panelAv.AddChild(vb);

		var lblTit = new Label { Text = "🎨 PERSONALIZA TU AVATAR EN 3D" };
		lblTit.AddThemeFontSizeOverride("font_size", fsSec);
		lblTit.AddThemeColorOverride("font_color", new Color(0.92f, 0.68f, 1.0f));
		vb.AddChild(lblTit);

		_lblAvisoModular = new Label
		{
			Text = "Todos los cambios (piel, camisa, pantalón, zapatos, cabello largo y equipo 3D) se aplican por separado en cualquiera de los 7 avatares.",
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		_lblAvisoModular.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
		_lblAvisoModular.AddThemeColorOverride("font_color", new Color(0.76f, 0.92f, 1.0f));
		vb.AddChild(_lblAvisoModular);

		int hRow = _esMovilLobby ? 40 : 32;
		void AgregarSelector(string clave, string etiqueta, Func<int> getter, Action<int> setter, int count)
		{
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 6);
			vb.AddChild(row);

			var lNom = new Label { Text = etiqueta, CustomMinimumSize = new Vector2(_esMovilLobby ? 148 : 132, 0), VerticalAlignment = VerticalAlignment.Center };
			lNom.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
			lNom.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.98f));
			row.AddChild(lNom);

			var bPrev = CrearBotonAccion("◀", new Color(0.16f, 0.24f, 0.36f), hRow);
			bPrev.CustomMinimumSize = new Vector2(40, hRow);
			bPrev.AddThemeFontSizeOverride("font_size", fsBody);
			bPrev.Pressed += () =>
			{
				setter(Mathf.PosMod(getter() - 1, count));
				AplicarYGuardarCustomAvatar();
			};
			row.AddChild(bPrev);

			var lVal = new Label
			{
				Text = "",
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				ClipText = true,
			};
			lVal.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
			lVal.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.72f));
			row.AddChild(lVal);
			_labelsCustomAvatar[clave] = lVal;

			var bNext = CrearBotonAccion("▶", new Color(0.16f, 0.24f, 0.36f), hRow);
			bNext.CustomMinimumSize = new Vector2(40, hRow);
			bNext.AddThemeFontSizeOverride("font_size", fsBody);
			bNext.Pressed += () =>
			{
				setter(Mathf.PosMod(getter() + 1, count));
				AplicarYGuardarCustomAvatar();
			};
			row.AddChild(bNext);
		}

		AgregarSelector("hair", "Cabello 3D:", () => AvatarCatalog.PerfilActual.Custom.HairIdx, v => AvatarCatalog.PerfilActual.Custom.HairIdx = v, AvatarCatalog.NombresCabello.Length);
		AgregarSelector("hair_col", "Color Cabello:", () => AvatarCatalog.PerfilActual.Custom.HairColorIdx, v => AvatarCatalog.PerfilActual.Custom.HairColorIdx = v, AvatarCatalog.PaletaCabello.Length);
		AgregarSelector("skin_col", "Tono de Piel:", () => AvatarCatalog.PerfilActual.Custom.SkinColorIdx, v => AvatarCatalog.PerfilActual.Custom.SkinColorIdx = v, AvatarCatalog.PaletaPiel.Length);
		AgregarSelector("top_col", "Color Camisa/Top:", () => AvatarCatalog.PerfilActual.Custom.TopColorIdx, v => AvatarCatalog.PerfilActual.Custom.TopColorIdx = v, AvatarCatalog.PaletaRopa.Length);
		AgregarSelector("bottom_col", "Color Pantalón:", () => AvatarCatalog.PerfilActual.Custom.BottomColorIdx, v => AvatarCatalog.PerfilActual.Custom.BottomColorIdx = v, AvatarCatalog.PaletaRopa.Length);
		AgregarSelector("shoes_col", "Color Zapatos:", () => AvatarCatalog.PerfilActual.Custom.ShoesColorIdx, v => AvatarCatalog.PerfilActual.Custom.ShoesColorIdx = v, AvatarCatalog.PaletaRopa.Length);
		AgregarSelector("hat", "Gorro / Casco:", () => AvatarCatalog.PerfilActual.Custom.HatIdx, v => AvatarCatalog.PerfilActual.Custom.HatIdx = v, AvatarCatalog.NombresGorro.Length);
		AgregarSelector("glasses", "Lentes:", () => AvatarCatalog.PerfilActual.Custom.GlassesIdx, v => AvatarCatalog.PerfilActual.Custom.GlassesIdx = v, AvatarCatalog.NombresLentes.Length);
		AgregarSelector("gear", "Espalda/Hombreras:", () => AvatarCatalog.PerfilActual.Custom.TopIdx, v => AvatarCatalog.PerfilActual.Custom.TopIdx = v, AvatarCatalog.NombresEquipamiento.Length);
		AgregarSelector("knees", "Rodilleras 3D:", () => AvatarCatalog.PerfilActual.Custom.BottomIdx, v => AvatarCatalog.PerfilActual.Custom.BottomIdx = v, AvatarCatalog.NombresRodilleras.Length);
		AgregarSelector("acc", "Accesorio Cara:", () => AvatarCatalog.PerfilActual.Custom.AccIdx, v => AvatarCatalog.PerfilActual.Custom.AccIdx = v, AvatarCatalog.NombresAccesorio.Length);
		AgregarSelector("gloves", "Guantes:", () => AvatarCatalog.PerfilActual.Custom.GlovesIdx, v => AvatarCatalog.PerfilActual.Custom.GlovesIdx = v, AvatarCatalog.NombresGuantes.Length);
		AgregarSelector("acc_col", "Color Equipo/Guantes:", () => AvatarCatalog.PerfilActual.Custom.AccColorIdx, v => AvatarCatalog.PerfilActual.Custom.AccColorIdx = v, AvatarCatalog.PaletaRopa.Length);

		// Sección de Morfología Corporal Proporcional (Pecho/Senos, Cintura/Estómago, Caderas, Trasero, Muslos, Hombros)
		var sepCuerpo = new HSeparator();
		vb.AddChild(sepCuerpo);
		var lblCuerpoTit = new Label { Text = "📏 PROPORCIONES DEL CUERPO (-100% a +100%)" };
		lblCuerpoTit.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		lblCuerpoTit.AddThemeColorOverride("font_color", new Color(0.55f, 0.94f, 1.0f));
		vb.AddChild(lblCuerpoTit);

		void AgregarSliderCuerpo(string clave, string etiqueta, Func<float> getter, Action<float> setter)
		{
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 6);
			vb.AddChild(row);

			var lNom = new Label { Text = etiqueta, CustomMinimumSize = new Vector2(_esMovilLobby ? 148 : 132, 0), VerticalAlignment = VerticalAlignment.Center };
			lNom.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
			lNom.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.98f));
			row.AddChild(lNom);

			var sl = new HSlider
			{
				MinValue = -100.0,
				MaxValue = 100.0,
				Step = 5.0,
				Value = Mathf.Round(getter() * 100.0f),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				CustomMinimumSize = new Vector2(100, _esMovilLobby ? 34 : 24),
			};
			row.AddChild(sl);

			var lVal = new Label
			{
				Text = "0%",
				CustomMinimumSize = new Vector2(48, 0),
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Center,
			};
			lVal.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
			lVal.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.72f));
			row.AddChild(lVal);

			sl.ValueChanged += val =>
			{
				if (_actualizandoSlidersCuerpo) return;
				float f = Mathf.Clamp((float)(val / 100.0), -1.0f, 1.0f);
				setter(f);
				int pct = Mathf.RoundToInt(f * 100.0f);
				lVal.Text = pct > 0 ? $"+{pct}%" : $"{pct}%";
				AplicarYGuardarCustomAvatar();
			};
			_slidersCuerpoAvatar[clave] = (sl, lVal);
		}

		AgregarSliderCuerpo("body_chest", "Pecho / Senos:", () => AvatarCatalog.PerfilActual.Custom.BodyChest, v => AvatarCatalog.PerfilActual.Custom.BodyChest = v);
		AgregarSliderCuerpo("body_waist", "Cintura / Estómago:", () => AvatarCatalog.PerfilActual.Custom.BodyWaist, v => AvatarCatalog.PerfilActual.Custom.BodyWaist = v);
		AgregarSliderCuerpo("body_hips", "Caderas:", () => AvatarCatalog.PerfilActual.Custom.BodyHips, v => AvatarCatalog.PerfilActual.Custom.BodyHips = v);
		AgregarSliderCuerpo("body_glutes", "Trasero / Glúteos:", () => AvatarCatalog.PerfilActual.Custom.BodyGlutes, v => AvatarCatalog.PerfilActual.Custom.BodyGlutes = v);
		AgregarSliderCuerpo("body_thighs", "Muslos / Piernas:", () => AvatarCatalog.PerfilActual.Custom.BodyThighs, v => AvatarCatalog.PerfilActual.Custom.BodyThighs = v);
		AgregarSliderCuerpo("body_shoulders", "Hombros / Brazos:", () => AvatarCatalog.PerfilActual.Custom.BodyShoulders, v => AvatarCatalog.PerfilActual.Custom.BodyShoulders = v);

		var hAct = new HBoxContainer();
		hAct.AddThemeConstantOverride("separation", 8);
		vb.AddChild(hAct);
		var btnRand = CrearBotonAccion("🎲 ALEATORIO", new Color(0.24f, 0.44f, 0.78f), hRow + 4);
		btnRand.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		btnRand.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		btnRand.Pressed += () =>
		{
			var c = AvatarCatalog.PerfilActual.Custom;
			var rng = new RandomNumberGenerator();
			rng.Randomize();
			c.HairIdx = rng.RandiRange(0, AvatarCatalog.NombresCabello.Length - 1);
			c.HatIdx = rng.Randf() < 0.45f ? rng.RandiRange(1, AvatarCatalog.NombresGorro.Length - 1) : 0;
			c.GlassesIdx = rng.Randf() < 0.55f ? rng.RandiRange(1, AvatarCatalog.NombresLentes.Length - 1) : 0;
			c.AccIdx = rng.Randf() < 0.35f ? rng.RandiRange(1, AvatarCatalog.NombresAccesorio.Length - 1) : 0;
			c.TopIdx = rng.RandiRange(0, AvatarCatalog.NombresEquipamiento.Length - 1);
			c.BottomIdx = rng.RandiRange(0, AvatarCatalog.NombresRodilleras.Length - 1);
			c.GlovesIdx = rng.RandiRange(0, AvatarCatalog.NombresGuantes.Length - 1);
			c.SkinColorIdx = rng.RandiRange(0, AvatarCatalog.PaletaPiel.Length - 2);
			c.HairColorIdx = rng.RandiRange(0, AvatarCatalog.PaletaCabello.Length - 1);
			c.TopColorIdx = rng.RandiRange(1, AvatarCatalog.PaletaRopa.Length - 1);
			c.BottomColorIdx = rng.RandiRange(1, AvatarCatalog.PaletaRopa.Length - 1);
			c.ShoesColorIdx = rng.RandiRange(1, AvatarCatalog.PaletaRopa.Length - 1);
			c.AccColorIdx = rng.RandiRange(1, AvatarCatalog.PaletaRopa.Length - 1);
			c.BodyChest = Mathf.Snapped(rng.RandfRange(-0.45f, 0.70f), 0.05f);
			c.BodyWaist = Mathf.Snapped(rng.RandfRange(-0.55f, 0.45f), 0.05f);
			c.BodyHips = Mathf.Snapped(rng.RandfRange(-0.35f, 0.70f), 0.05f);
			c.BodyGlutes = Mathf.Snapped(rng.RandfRange(-0.30f, 0.75f), 0.05f);
			c.BodyThighs = Mathf.Snapped(rng.RandfRange(-0.35f, 0.55f), 0.05f);
			c.BodyShoulders = Mathf.Snapped(rng.RandfRange(-0.35f, 0.55f), 0.05f);
			AplicarYGuardarCustomAvatar();
		};
		hAct.AddChild(btnRand);

		var btnResetBody = CrearBotonAccion("↺ CUERPO", new Color(0.20f, 0.38f, 0.48f), hRow + 4);
		btnResetBody.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		btnResetBody.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		btnResetBody.Pressed += () =>
		{
			var c = AvatarCatalog.PerfilActual.Custom;
			c.BodyChest = c.BodyWaist = c.BodyHips = c.BodyGlutes = c.BodyThighs = c.BodyShoulders = 0.0f;
			AplicarYGuardarCustomAvatar();
		};
		hAct.AddChild(btnResetBody);

		var btnReset = CrearBotonAccion("↺ ORIGINAL", new Color(0.46f, 0.20f, 0.24f), hRow + 4);
		btnReset.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		btnReset.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		btnReset.Pressed += () =>
		{
			AvatarCatalog.PerfilActual.Custom = new AvatarCatalog.AvatarCustomConfig();
			AplicarYGuardarCustomAvatar();
		};
		hAct.AddChild(btnReset);
		RefrescarLabelsCustomAvatar();
	}

	private void AplicarYGuardarCustomAvatar()
	{
		AvatarCatalog.GuardarPerfil();
		_rigPreview?.AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual.Custom);
		RefrescarLabelsCustomAvatar();
	}

	private void RefrescarLabelsCustomAvatar()
	{
		var c = AvatarCatalog.PerfilActual.Custom ?? new AvatarCatalog.AvatarCustomConfig();

		void SetLbl(string k, string[] arr, int idx)
		{
			if (_labelsCustomAvatar.TryGetValue(k, out var l) && l != null)
				l.Text = arr[Mathf.Clamp(idx, 0, arr.Length - 1)];
		}
		void SetPal(string k, (string Nombre, Color? Color)[] pal, int idx)
		{
			if (_labelsCustomAvatar.TryGetValue(k, out var l) && l != null)
			{
				var item = pal[Mathf.Clamp(idx, 0, pal.Length - 1)];
				l.Text = item.Nombre;
				l.AddThemeColorOverride("font_color", item.Color.HasValue ? item.Color.Value.Lerp(Colors.White, 0.25f) : new Color(0.95f, 0.96f, 1.0f));
			}
		}
		SetLbl("hair", AvatarCatalog.NombresCabello, c.HairIdx);
		SetPal("hair_col", AvatarCatalog.PaletaCabello, c.HairColorIdx);
		SetPal("skin_col", AvatarCatalog.PaletaPiel, c.SkinColorIdx);
		SetPal("top_col", AvatarCatalog.PaletaRopa, c.TopColorIdx);
		SetPal("bottom_col", AvatarCatalog.PaletaRopa, c.BottomColorIdx);
		SetPal("shoes_col", AvatarCatalog.PaletaRopa, c.ShoesColorIdx);
		SetLbl("hat", AvatarCatalog.NombresGorro, c.HatIdx);
		SetLbl("glasses", AvatarCatalog.NombresLentes, c.GlassesIdx);
		SetLbl("gear", AvatarCatalog.NombresEquipamiento, c.TopIdx);
		SetLbl("knees", AvatarCatalog.NombresRodilleras, c.BottomIdx);
		SetLbl("acc", AvatarCatalog.NombresAccesorio, c.AccIdx);
		SetLbl("gloves", AvatarCatalog.NombresGuantes, c.GlovesIdx);
		SetPal("acc_col", AvatarCatalog.PaletaRopa, c.AccColorIdx);

		_actualizandoSlidersCuerpo = true;
		void SetSl(string k, float f)
		{
			if (_slidersCuerpoAvatar.TryGetValue(k, out var pair))
			{
				int pct = Mathf.RoundToInt(Mathf.Clamp(f, -1.0f, 1.0f) * 100.0f);
				pair.Slider.Value = pct;
				pair.ValLbl.Text = pct > 0 ? $"+{pct}%" : $"{pct}%";
				pair.ValLbl.AddThemeColorOverride("font_color", pct == 0 ? new Color(0.75f, 0.80f, 0.88f) : new Color(0.45f, 1.0f, 0.78f));
			}
		}
		SetSl("body_chest", c.BodyChest);
		SetSl("body_waist", c.BodyWaist);
		SetSl("body_hips", c.BodyHips);
		SetSl("body_glutes", c.BodyGlutes);
		SetSl("body_thighs", c.BodyThighs);
		SetSl("body_shoulders", c.BodyShoulders);
		_actualizandoSlidersCuerpo = false;
	}

	// =========================================================================
	// PESTAÑA 2: ARMERÍA 3D (SILENCIADORES, EXPANSIONES, MIRA LÁSER, SKINS)
	// =========================================================================
	private static void ObtenerInfoArmaArmeria(int idx, out string titulo, out string tag)
	{
		if (idx == 19)
		{
			titulo = "KATANA SAMURAI CYBER";
			tag = "SAMURAI / CORTE";
			return;
		}
		MenuArmasHolografico.ObtenerResumenArma(idx, out _, out titulo, out tag);
	}

	private void ConstruirTabArmeria3D(VBoxContainer parent, int fsSec, int fsBody, int fsSub, int hBtn)
	{
		_tabArmeriaBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		_tabArmeriaBox.AddThemeConstantOverride("separation", 8);
		parent.AddChild(_tabArmeriaBox);

		var panelArm = new PanelContainer();
		panelArm.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.055f, 0.045f, 0.025f, 0.96f),
			BorderColor = new Color(1.0f, 0.78f, 0.22f, 0.78f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		_tabArmeriaBox.AddChild(panelArm);

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 8);
		panelArm.AddChild(vb);

		_lblArmeriaSaldo = new Label { Text = "🔫 ARMERÍA 3D · SALDO: $0" };
		_lblArmeriaSaldo.AddThemeFontSizeOverride("font_size", fsSec);
		_lblArmeriaSaldo.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.28f));
		vb.AddChild(_lblArmeriaSaldo);

		var hNav = new HBoxContainer();
		hNav.AddThemeConstantOverride("separation", 6);
		vb.AddChild(hNav);

		var btnAnt = CrearBotonAccion("◀ ANT", new Color(0.18f, 0.26f, 0.38f), hBtn - 4);
		btnAnt.CustomMinimumSize = new Vector2(82, hBtn - 4);
		btnAnt.AddThemeFontSizeOverride("font_size", fsSub);
		btnAnt.Pressed += () =>
		{
			_armeriaArmaIdx = Mathf.PosMod(_armeriaArmaIdx - 1, AvatarRigController.TotalArmas);
			RefrescarArmeriaUi();
		};
		hNav.AddChild(btnAnt);

		_lblArmeriaArmaTit = new Label
		{
			Text = "#01 M16A2",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true
		};
		_lblArmeriaArmaTit.AddThemeFontSizeOverride("font_size", fsBody);
		_lblArmeriaArmaTit.AddThemeColorOverride("font_color", Colors.White);
		hNav.AddChild(_lblArmeriaArmaTit);

		var btnSig = CrearBotonAccion("SIG ▶", new Color(0.18f, 0.26f, 0.38f), hBtn - 4);
		btnSig.CustomMinimumSize = new Vector2(82, hBtn - 4);
		btnSig.AddThemeFontSizeOverride("font_size", fsSub);
		btnSig.Pressed += () =>
		{
			_armeriaArmaIdx = Mathf.PosMod(_armeriaArmaIdx + 1, AvatarRigController.TotalArmas);
			RefrescarArmeriaUi();
		};
		hNav.AddChild(btnSig);

		_btnArmeriaComprarArma = CrearBotonAccion("💰 COMPRAR ARMA", new Color(0.12f, 0.58f, 0.34f), hBtn);
		_btnArmeriaComprarArma.AddThemeFontSizeOverride("font_size", fsBody);
		_btnArmeriaComprarArma.Pressed += () =>
		{
			Sector5SaveManager.ComprarArmaEnOpen(_armeriaArmaIdx, out string msg);
			MostrarFeedbackArmeria(msg);
			RefrescarCuentaYRanurasUi();
			RefrescarArmeriaUi();
		};
		vb.AddChild(_btnArmeriaComprarArma);

		// 4 Accesorios Tácticos (Silenciador, Cargador Ext., Mira+Láser, Compensador)
		int hAcc = _esMovilLobby ? 44 : 36;
		Button CrearBtnAcc(Sector5SaveManager.TipoAccesorioArma tipo)
		{
			var b = CrearBotonAccion("", new Color(0.16f, 0.22f, 0.32f), hAcc);
			b.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
			b.Alignment = HorizontalAlignment.Left;
			b.ClipText = true;
			b.Pressed += () =>
			{
				Sector5SaveManager.ComprarOAlternarAccesorio(_armeriaArmaIdx, tipo, out string msg);
				MostrarFeedbackArmeria(msg);
				RefrescarCuentaYRanurasUi();
				RefrescarArmeriaUi();
			};
			vb.AddChild(b);
			return b;
		}
		_btnAccSil = CrearBtnAcc(Sector5SaveManager.TipoAccesorioArma.Silenciador);
		_btnAccMag = CrearBtnAcc(Sector5SaveManager.TipoAccesorioArma.CargadorExt);
		_btnAccOpt = CrearBtnAcc(Sector5SaveManager.TipoAccesorioArma.MiraLaser);
		_btnAccCmp = CrearBtnAcc(Sector5SaveManager.TipoAccesorioArma.Compensador);

		// Estelas Katana (solo visible cuando _armeriaArmaIdx == 19)
		_boxEstelasKatana = new VBoxContainer { Visible = false };
		_boxEstelasKatana.AddThemeConstantOverride("separation", 6);
		vb.AddChild(_boxEstelasKatana);
		var lblEst = new Label { Text = $"⚔ COLOR DE ESTELA KATANA (${Sector5SaveManager.PrecioEstelaKatanaUsd} c/u · Gratis Admin):" };
		lblEst.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		lblEst.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.72f));
		_boxEstelasKatana.AddChild(lblEst);

		var gridEst = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridEst.AddThemeConstantOverride("h_separation", 6);
		gridEst.AddThemeConstantOverride("v_separation", 6);
		_boxEstelasKatana.AddChild(gridEst);
		for (int ei = 0; ei < Sector5SaveManager.EstelasKatana.Length; ei++)
		{
			int eiCap = ei;
			var est = Sector5SaveManager.EstelasKatana[ei];
			var bE = CrearBotonAccion(est.Nombre, est.Color.Darkened(0.45f), hAcc - 4);
			bE.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			bE.AddThemeFontSizeOverride("font_size", Mathf.Max(11, fsSub - 1));
			bE.Pressed += () =>
			{
				Sector5SaveManager.ComprarOEquiparEstelaKatana(eiCap, out string msg);
				MostrarFeedbackArmeria(msg);
				RefrescarCuentaYRanurasUi();
				RefrescarArmeriaUi();
			};
			gridEst.AddChild(bE);
		}

		// Skins 3D del arma (8 acabados)
		var lblSkins = new Label { Text = $"🎨 SKINS 3D DEL ARMA (${Sector5SaveManager.PrecioSkinArmaUsd} c/u · Gratis Admin):" };
		lblSkins.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub));
		lblSkins.AddThemeColorOverride("font_color", new Color(0.95f, 0.88f, 0.56f));
		vb.AddChild(lblSkins);

		_gridSkinsArmeria = new GridContainer { Columns = 4, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_gridSkinsArmeria.AddThemeConstantOverride("h_separation", 5);
		_gridSkinsArmeria.AddThemeConstantOverride("v_separation", 5);
		vb.AddChild(_gridSkinsArmeria);
		for (int si = 0; si < Sector5SaveManager.SkinsArma.Length; si++)
		{
			int siCap = si;
			var sk = Sector5SaveManager.SkinsArma[si];
			var bS = CrearBotonAccion(sk.Nombre, sk.Tinte?.Darkened(0.42f) ?? new Color(0.18f, 0.22f, 0.30f), hAcc - 4);
			bS.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			bS.ClipText = true;
			bS.AddThemeFontSizeOverride("font_size", Mathf.Max(11, fsSub - 2));
			bS.Pressed += () =>
			{
				Sector5SaveManager.ComprarOEquiparSkinArma(_armeriaArmaIdx, siCap, out string msg);
				MostrarFeedbackArmeria(msg);
				RefrescarCuentaYRanurasUi();
				RefrescarArmeriaUi();
			};
			_gridSkinsArmeria.AddChild(bS);
		}

		_lblArmeriaEstado = new Label { Text = "Gira el arma 3D deslizando en el centro · Los accesorios funcionan en partida real.", AutowrapMode = TextServer.AutowrapMode.Word };
		_lblArmeriaEstado.AddThemeFontSizeOverride("font_size", Mathf.Max(12, fsSub - 1));
		_lblArmeriaEstado.AddThemeColorOverride("font_color", new Color(0.56f, 0.96f, 0.72f));
		vb.AddChild(_lblArmeriaEstado);
	}

	private void MostrarFeedbackArmeria(string msg)
	{
		if (_lblArmeriaEstado != null)
		{
			_lblArmeriaEstado.Text = msg;
			bool esError = msg.Contains("Necesitas") || msg.Contains("Primero") || msg.Contains("faltan");
			_lblArmeriaEstado.AddThemeColorOverride("font_color", esError ? new Color(1.0f, 0.48f, 0.40f) : new Color(0.42f, 1.0f, 0.66f));
		}
	}

	private void RefrescarArmeriaUi()
	{
		if (_lblArmeriaSaldo == null) return;
		bool admin = Sector5SaveManager.EsModoAdmin;
		_lblArmeriaSaldo.Text = admin
			? $"👑 ARMERÍA ADMIN (TODO GRATIS) · SALDO: ${Sector5SaveManager.Dolares:N0}"
			: $"🔫 ARMERÍA 3D · SALDO: ${Sector5SaveManager.Dolares:N0} · RANURA {Sector5SaveManager.RanuraActiva + 1}";

		ObtenerInfoArmaArmeria(_armeriaArmaIdx, out string titulo, out string tag);
		bool posee = Sector5SaveManager.PoseeArmaEnOpen(_armeriaArmaIdx);
		_lblArmeriaArmaTit.Text = $"[{_armeriaArmaIdx + 1:D2}/20] {titulo}";
		if (_tabActivaIdx == 2)
		{
			if (_lblAvatarNombre != null) _lblAvatarNombre.Text = $"🔫 {titulo}";
			if (_lblAvatarRol != null) _lblAvatarRol.Text = $"Armería 3D · {tag} · {(posee ? "DESBLOQUEADA ✔" : $"BLOQUEADA (${Sector5SaveManager.ObtenerPrecioArma(_armeriaArmaIdx):N0})")}";
		}

		if (_btnArmeriaComprarArma != null)
		{
			_btnArmeriaComprarArma.Visible = !posee && _armeriaArmaIdx != 19;
			int pA = Sector5SaveManager.ObtenerPrecioArma(_armeriaArmaIdx);
			_btnArmeriaComprarArma.Text = $"💰 COMPRAR ARMA POR ${pA:N0}";
		}

		var cfg = Sector5SaveManager.ObtenerConfigArma(_armeriaArmaIdx);
		void ConfigAccBtn(Button b, bool admite, bool comp, bool eq, string icoNom, int precio, string efecto)
		{
			if (b == null) return;
			b.Visible = admite;
			if (!admite) return;
			string estado = eq ? "[EQUIPADO ✔]" : (comp || admin ? "[OFF · TOCA]" : $"[COMPRAR ${precio}]");
			b.Text = $"  {icoNom} {estado} — {efecto}";
			Color bg = eq ? new Color(0.12f, 0.50f, 0.30f, 0.96f) : (comp || admin ? new Color(0.16f, 0.24f, 0.36f, 0.94f) : new Color(0.24f, 0.18f, 0.10f, 0.92f));
			Color bd = eq ? new Color(0.38f, 1.0f, 0.66f) : new Color(0.45f, 0.55f, 0.70f, 0.60f);
			var sb = new StyleBoxFlat
			{
				BgColor = bg, BorderColor = bd,
				BorderWidthLeft = eq ? 2 : 1, BorderWidthRight = eq ? 2 : 1, BorderWidthTop = eq ? 2 : 1, BorderWidthBottom = eq ? 2 : 1,
				CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}
		ConfigAccBtn(_btnAccSil, Sector5SaveManager.ArmaAdmiteSilenciador(_armeriaArmaIdx), cfg.SilenciadorComprado, cfg.SilenciadorEquipado, "🔇 SILENCIADOR", Sector5SaveManager.PrecioSilenciadorUsd, "Disparo sigiloso · No alerta lejos");
		ConfigAccBtn(_btnAccMag, Sector5SaveManager.ArmaAdmiteCargadorExt(_armeriaArmaIdx), cfg.CargadorExtComprado, cfg.CargadorExtEquipado, "🔋 CARGADOR EXT.", Sector5SaveManager.PrecioCargadorExtUsd, "+50% balas por cargador");
		ConfigAccBtn(_btnAccOpt, Sector5SaveManager.ArmaAdmiteMiraLaser(_armeriaArmaIdx), cfg.MiraLaserComprada, cfg.MiraLaserEquipada, "🎯 MIRA + LÁSER", Sector5SaveManager.PrecioMiraLaserUsd, "Láser 3D · -45% dispersión");
		ConfigAccBtn(_btnAccCmp, Sector5SaveManager.ArmaAdmiteCompensador(_armeriaArmaIdx), cfg.CompensadorComprado, cfg.CompensadorEquipado, "🔥 COMPENSADOR", Sector5SaveManager.PrecioCompensadorUsd, "-40% retroceso · +12% daño");

		if (_boxEstelasKatana != null) _boxEstelasKatana.Visible = (_armeriaArmaIdx == 19);

		if (_gridSkinsArmeria != null)
		{
			for (int i = 0; i < _gridSkinsArmeria.GetChildCount() && i < Sector5SaveManager.SkinsArma.Length; i++)
			{
				if (_gridSkinsArmeria.GetChild(i) is not Button bS) continue;
				bool sel = cfg.SkinIdx == i;
				bool tiene = i == 0 || admin || cfg.SkinsCompradas.Contains(i);
				bS.Text = sel ? $"✔ {Sector5SaveManager.SkinsArma[i].Nombre}" : (tiene ? Sector5SaveManager.SkinsArma[i].Nombre : $"{Sector5SaveManager.SkinsArma[i].Nombre} $");
				var baseCol = Sector5SaveManager.SkinsArma[i].Tinte?.Darkened(0.42f) ?? new Color(0.16f, 0.22f, 0.30f);
				var sb = new StyleBoxFlat
				{
					BgColor = sel ? baseCol.Lightened(0.18f) : baseCol,
					BorderColor = sel ? new Color(1.0f, 0.88f, 0.24f) : new Color(0.35f, 0.42f, 0.52f, 0.6f),
					BorderWidthLeft = sel ? 2 : 1, BorderWidthRight = sel ? 2 : 1, BorderWidthTop = sel ? 2 : 1, BorderWidthBottom = sel ? 2 : 1,
					CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
				};
				bS.AddThemeStyleboxOverride("normal", sb);
				bS.AddThemeStyleboxOverride("hover", sb);
				bS.AddThemeStyleboxOverride("pressed", sb);
			}
		}

		if (_tabActivaIdx == 2) ReconstruirPreviewArma3D();
		_rigPreview?.AplicarAccesoriosArmasGuardados();
	}

	private void ConectarCliente(string host, int puerto, bool esVps)
	{
		if (RedMultijugador.Instancia == null) return;
		bool esFranco = _chkSalaFranco != null && _chkSalaFranco.ButtonPressed;
		if (esFranco)
		{
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.Misiones;
			SistemaMisiones.MisionSeleccionadaId = SistemaMisiones.IdMision04Franco;
			RedMultijugador.Instancia.EstablecerSalaModoFranco(true);
		}
		else
		{
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
			RedMultijugador.Instancia.EstablecerSalaModoFranco(false);
		}
		if (!esVps && !string.IsNullOrWhiteSpace(host))
		{
			AvatarCatalog.PerfilActual.UltimaIpLan = host.Trim();
			AvatarCatalog.GuardarPerfil();
		}
		_conectandoCliente = true;
		RedMultijugador.Instancia.UnirseAServidor(host, puerto, esVps);
	}

	private void OnEstadoRadio(string canal, string emisora, string estado) => ActualizarUiRadio();

	private void ActualizarUiRadio()
	{
		var rm = RadioTranceManager.Instancia;
		string activa = rm?.CanalActual ?? "";
		if (_lblRadioVol != null && rm != null)
		{
			_lblRadioVol.Text = $"{Mathf.RoundToInt(rm.Volumen * 100.0f)}%";
		}
		if (_lblRadioEstado != null)
		{
			_lblRadioEstado.Text = (rm != null && !string.IsNullOrEmpty(rm.EstadoTexto))
				? rm.EstadoTexto
				: "RADIO APAGADA · Elige tu estilo Trance";
			_lblRadioEstado.AddThemeColorOverride("font_color", string.IsNullOrEmpty(activa)
				? new Color(0.70f, 0.80f, 0.90f)
				: new Color(0.45f, 0.98f, 0.72f));
		}

		foreach (var ch in RadioTranceManager.Canales)
		{
			if (!_botonesRadio.TryGetValue(ch.Id, out var btn) || btn == null) continue;
			bool on = ch.Id == activa;
			var sb = new StyleBoxFlat
			{
				BgColor = on
					? new Color(ch.Color1.R * 0.42f, ch.Color1.G * 0.42f, ch.Color1.B * 0.42f, 0.96f)
					: new Color(ch.Color2.R * 0.14f, ch.Color2.G * 0.14f, ch.Color2.B * 0.14f, 0.88f),
				BorderColor = on ? ch.Color1 : new Color(ch.Color1.R, ch.Color1.G, ch.Color1.B, 0.45f),
				BorderWidthLeft = on ? 2 : 1,
				BorderWidthRight = on ? 2 : 1,
				BorderWidthTop = on ? 2 : 1,
				BorderWidthBottom = on ? 2 : 1,
				CornerRadiusTopLeft = 6,
				CornerRadiusTopRight = 6,
				CornerRadiusBottomLeft = 6,
				CornerRadiusBottomRight = 6
			};
			btn.AddThemeStyleboxOverride("normal", sb);
			btn.AddThemeStyleboxOverride("hover", sb);
			btn.AddThemeStyleboxOverride("pressed", sb);
		}
	}

	private void OnEstadoRed(string msg, bool ok)
	{
		if (_lblEstadoRed != null)
		{
			_lblEstadoRed.Text = msg;
			_lblEstadoRed.AddThemeColorOverride("font_color", ok
				? new Color(0.35f, 0.96f, 0.60f)
				: new Color(1.0f, 0.62f, 0.34f));
		}
		if (ok && _conectandoCliente)
		{
			_conectandoCliente = false;
			EntrarAlMundo();
		}
		else if (!ok)
		{
			_conectandoCliente = false;
		}
	}

	private void EntrarAlMundo()
	{
		if (_entrandoAlMundo) return;
		_entrandoAlMundo = true;
		VozLiveManager.Instancia?.EstablecerPruebaLobby(false);
		AvatarCatalog.PerfilActual.Nickname = (_txtNick?.Text ?? "").Trim();
		AvatarCatalog.GuardarPerfil();

		if (SistemaMisiones.EsEntradaDirectaAr)
		{
			Mundo.DescartarPrecargaMapa();
		}

		var trans = new PantallaTransicionTecnologias();
		AddChild(trans);
		trans.Iniciar(EscenaMundo);
	}

	private void IniciarSondeoSalaVps()
	{
		_vpsPollCts?.Cancel();
		_vpsPollCts?.Dispose();
		var cts = new CancellationTokenSource();
		_vpsPollCts = cts;

		Task.Run(async () =>
		{
			while (!cts.IsCancellationRequested)
			{
				try
				{
					string host = string.IsNullOrWhiteSpace(AvatarCatalog.PerfilActual?.HostVps)
						? "162.35.32.113"
						: AvatarCatalog.PerfilActual.HostVps.Trim();
					string url = $"http://{host}/maracay/chat/api/health";
					using var resp = await _httpVps.GetAsync(url, cts.Token);
					if (resp.IsSuccessStatusCode)
					{
						string json = await resp.Content.ReadAsStringAsync(cts.Token);
						using var doc = JsonDocument.Parse(json);
						var root = doc.RootElement;
						int online = root.TryGetProperty("players_online", out var pEl) ? pEl.GetInt32() : 0;
						int optMin = root.TryGetProperty("optimal_min", out var oMinEl) ? oMinEl.GetInt32() : 8;
						int optMax = root.TryGetProperty("optimal_max", out var oMaxEl) ? oMaxEl.GetInt32() : 12;
						int maxP = root.TryGetProperty("max_players", out var mEl) ? mEl.GetInt32() : 12;

						var nombres = new List<string>();
						if (root.TryGetProperty("player_names", out var nArr) && nArr.ValueKind == JsonValueKind.Array)
						{
							foreach (var item in nArr.EnumerateArray())
							{
								string nm = item.GetString();
								if (!string.IsNullOrWhiteSpace(nm)) nombres.Add(nm);
							}
						}

						string msgEstado;
						Color colEstado;
						if (online <= 0)
						{
							msgEstado = $"🟢 SALA VPS VACÍA (0/{maxP}) — ¡Entra primero!";
							colEstado = new Color(0.35f, 0.96f, 0.58f);
						}
						else if (online < maxP)
						{
							string listaNom;
							if (nombres.Count == 0) listaNom = $"{online} conectados";
							else if (nombres.Count <= 4) listaNom = string.Join(", ", nombres);
							else listaNom = string.Join(", ", nombres.GetRange(0, 4)) + $" +{nombres.Count - 4}";
							msgEstado = $"🟢 SALA VPS ACTIVA: {online}/{maxP} ({listaNom})";
							colEstado = new Color(0.32f, 0.94f, 0.96f);
						}
						else
						{
							msgEstado = $"🔴 SALA VPS LLENA ({online}/{maxP})";
							colEstado = new Color(1.0f, 0.42f, 0.34f);
						}
						string msgCap = $"Capacidad óptima VPS: {optMin}–{optMax} jugadores · 1 moto propia sin respawn (roba y acumula) · T-72 oculto";

						_colaUiLobby.Enqueue(() =>
						{
							if (_lblVpsSalaEstado != null && IsInstanceValid(_lblVpsSalaEstado))
							{
								_lblVpsSalaEstado.Text = msgEstado;
								_lblVpsSalaEstado.AddThemeColorOverride("font_color", colEstado);
							}
							if (_lblVpsCapacidad != null && IsInstanceValid(_lblVpsCapacidad))
							{
								_lblVpsCapacidad.Text = msgCap;
							}
						});
					}
					else
					{
						_colaUiLobby.Enqueue(() =>
						{
							if (_lblVpsSalaEstado != null && IsInstanceValid(_lblVpsSalaEstado))
							{
								_lblVpsSalaEstado.Text = $"🟠 VPS sin respuesta HTTP ({(int)resp.StatusCode})";
								_lblVpsSalaEstado.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.28f));
							}
						});
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch
				{
					_colaUiLobby.Enqueue(() =>
					{
						if (_lblVpsSalaEstado != null && IsInstanceValid(_lblVpsSalaEstado))
						{
							_lblVpsSalaEstado.Text = "🟠 VPS sin respuesta HTTP (revisa conexión)";
							_lblVpsSalaEstado.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.28f));
						}
					});
				}

				try { await Task.Delay(4500, cts.Token); }
				catch (OperationCanceledException) { break; }
			}
		});
	}

	private static void ParsearHostPuerto(string texto, out string host, out int port)
	{
		host = "162.35.32.113";
		port = RedMultijugador.PuertoJuegoDefault;
		if (string.IsNullOrWhiteSpace(texto)) return;
		var partes = texto.Trim().Split(':');
		if (!string.IsNullOrWhiteSpace(partes[0])) host = partes[0].Trim();
		if (partes.Length > 1 && int.TryParse(partes[1], out int p) && p > 0 && p <= 65535) port = p;
	}

	private static PanelContainer CrearPanel(Vector2 minSize)
	{
		var p = new PanelContainer { CustomMinimumSize = minSize };
		p.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.055f, 0.08f, 0.13f, 0.95f),
			BorderColor = new Color(0.20f, 0.34f, 0.52f, 0.55f),
			BorderWidthLeft = 1,
			BorderWidthRight = 1,
			BorderWidthTop = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 12,
			ContentMarginBottom = 12
		});
		return p;
	}

	private static Button CrearBotonAccion(string texto, Color bg, int height)
	{
		var b = new Button
		{
			Text = texto,
			CustomMinimumSize = new Vector2(0, height)
		};
		b.AddThemeFontSizeOverride("font_size", 17);
		var sb = new StyleBoxFlat
		{
			BgColor = bg,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8
		};
		b.AddThemeStyleboxOverride("normal", sb);
		b.AddThemeStyleboxOverride("hover", new StyleBoxFlat
		{
			BgColor = bg.Lightened(0.12f),
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8
		});
		return b;
	}
}

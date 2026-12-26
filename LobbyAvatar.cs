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
	private Button _btnModoAr;
	private PanelContainer _panelMisiones;
	private VBoxContainer _listaMisiones;
	private Label _lblMisionResumen;
	private readonly Dictionary<string, Button> _botonesMision = new();
	private Button _btnHostLan;
	private Button _btnConectarVps;
	private Label _lblVpsSalaEstado;
	private Label _lblVpsCapacidad;
	private Button _btnTabJugar;
	private Button _btnTabRed;
	private Button _btnTabAudio;
	private VBoxContainer _tabJugarBox;
	private VBoxContainer _tabRedBox;
	private VBoxContainer _tabAudioBox;
	private bool _esMovilLobby = false;

	private CancellationTokenSource _vpsPollCts;
	private readonly ConcurrentQueue<Action> _colaUiLobby = new();
	private static readonly System.Net.Http.HttpClient _httpVps = new() { Timeout = TimeSpan.FromSeconds(3.5) };

	private readonly List<Button> _botonesAvatar = new();
	private readonly Dictionary<string, Button> _botonesRadio = new();
	private Node3D _pivotePreview;
	private AvatarRigController _rigPreview;
	private bool _arrastrandoPreview = false;
	private float _yawPreview = 0.35f;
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
		// Precargar el JSON del mapa (4 MB) en segundo plano mientras el usuario elige avatar en el Lobby
		try { Mundo.IniciarPrecargaMapa(); } catch { }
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

		// Cuerpo de 3 columnas amplias y equilibradas
		var cols = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		cols.AddThemeConstantOverride("separation", 14);
		rootVbox.AddChild(cols);

		// ---- COLUMNA 1: PERFIL + 7 AVATARES EN TARJETAS GRANDES (2 COLUMNAS) ----
		var panelIzq = CrearPanel(new Vector2(260, 0));
		panelIzq.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelIzq.SizeFlagsStretchRatio = 1.08f;
		cols.AddChild(panelIzq);

		var vIzq = new VBoxContainer();
		vIzq.AddThemeConstantOverride("separation", 10);
		panelIzq.AddChild(vIzq);

		var filaNick = new HBoxContainer();
		filaNick.AddThemeConstantOverride("separation", 10);
		vIzq.AddChild(filaNick);
		var lblN = new Label { Text = "Nombre:", VerticalAlignment = VerticalAlignment.Center };
		lblN.AddThemeFontSizeOverride("font_size", fsSec);
		lblN.AddThemeColorOverride("font_color", new Color(0.84f, 0.93f, 1.0f));
		filaNick.AddChild(lblN);
		_txtNick = new LineEdit
		{
			Text = AvatarCatalog.ObtenerNombreSolicitado(),
			PlaceholderText = "Tu nombre...",
			MaxLength = 20,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, hBtn)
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

		var gridAv = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		gridAv.AddThemeConstantOverride("h_separation", 10);
		gridAv.AddThemeConstantOverride("v_separation", 10);
		scrollAv.AddChild(gridAv);

		_botonesAvatar.Clear();
		foreach (var av in AvatarCatalog.Avatares)
		{
			var btn = new Button
			{
				CustomMinimumSize = new Vector2(130, _esMovilLobby ? 168 : 146),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				ClipText = true
			};
			var mCard = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
			mCard.SetAnchorsPreset(LayoutPreset.FullRect);
			mCard.AddThemeConstantOverride("margin_left", 6);
			mCard.AddThemeConstantOverride("margin_right", 6);
			mCard.AddThemeConstantOverride("margin_top", 6);
			mCard.AddThemeConstantOverride("margin_bottom", 8);
			btn.AddChild(mCard);

			var vb = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			vb.AddThemeConstantOverride("separation", 4);
			mCard.AddChild(vb);

			var texRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(96, 96),
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (ResourceLoader.Exists(av.RutaThumb))
			{
				texRect.Texture = ResourceLoader.Load<Texture2D>(av.RutaThumb);
			}
			vb.AddChild(texRect);

			var lblAv = new Label
			{
				Text = av.Nombre,
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore,
				ClipText = true
			};
			lblAv.AddThemeFontSizeOverride("font_size", fsBody);
			lblAv.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.0f));
			vb.AddChild(lblAv);

			int capturedId = av.Id;
			btn.Pressed += () => SeleccionarAvatar(capturedId, guardar: true);
			gridAv.AddChild(btn);
			_botonesAvatar.Add(btn);
		}

		// ---- COLUMNA 2: VISOR 3D GIRATORIO AMPLIO ----
		var panelCentro = CrearPanel(new Vector2(220, 0));
		panelCentro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelCentro.SizeFlagsStretchRatio = 0.92f;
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
		svContainer.GuiInput += ev =>
		{
			if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
				_arrastrandoPreview = mb.Pressed;
			else if (ev is InputEventMouseMotion mm && _arrastrandoPreview)
				_yawPreview += mm.Relative.X * 0.012f;
			else if (ev is InputEventScreenDrag sd)
				_yawPreview += sd.Relative.X * 0.012f;
		};
		vCentro.AddChild(svContainer);

		var sv = new SubViewport
		{
			OwnWorld3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
			Msaa3D = Viewport.Msaa.Msaa2X
		};
		svContainer.AddChild(sv);
		ConstruirEscenaPreview(sv);

		var lblRot = new Label
		{
			Text = "↻ Desliza sobre el personaje para girar 360°",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		lblRot.AddThemeFontSizeOverride("font_size", fsSub);
		lblRot.AddThemeColorOverride("font_color", new Color(0.68f, 0.80f, 0.92f));
		vCentro.AddChild(lblRot);

		// ---- COLUMNA 3: PANEL ORGANIZADO POR 3 PESTAÑAS GRANDES Y LEGIBLES (JUGAR / RED-VPS / RADIO-VOZ) ----
		var panelDer = CrearPanel(new Vector2(300, 0));
		panelDer.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		panelDer.SizeFlagsStretchRatio = 1.42f;
		cols.AddChild(panelDer);

		var vDer = new VBoxContainer();
		vDer.AddThemeConstantOverride("separation", 12);
		panelDer.AddChild(vDer);

		// Barra superior de 3 pestañas amplias
		var hTabs = new HBoxContainer();
		hTabs.AddThemeConstantOverride("separation", 8);
		vDer.AddChild(hTabs);

		_btnTabJugar = CrearBotonAccion("🎮 JUGAR", new Color(0.12f, 0.56f, 0.88f), hBtn);
		_btnTabJugar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabJugar.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnTabJugar.Pressed += () => CambiarPestanaDerecha(0);
		hTabs.AddChild(_btnTabJugar);

		_btnTabRed = CrearBotonAccion("🌐 LAN / VPS", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabRed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabRed.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnTabRed.Pressed += () => CambiarPestanaDerecha(1);
		hTabs.AddChild(_btnTabRed);

		_btnTabAudio = CrearBotonAccion("♪ RADIO / VOZ", new Color(0.16f, 0.24f, 0.36f), hBtn);
		_btnTabAudio.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnTabAudio.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnTabAudio.Pressed += () => CambiarPestanaDerecha(2);
		hTabs.AddChild(_btnTabAudio);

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

		var hModoBtns = new HBoxContainer();
		hModoBtns.AddThemeConstantOverride("separation", 8);
		vModo.AddChild(hModoBtns);

		_btnModoOpen = CrearBotonAccion("🌍 OPEN", new Color(0.10f, 0.54f, 0.82f), hBtn + 4);
		_btnModoOpen.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoOpen.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoOpen.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.MundoAbierto);
		hModoBtns.AddChild(_btnModoOpen);

		_btnModoMisiones = CrearBotonAccion("🎯 MISIONES", new Color(0.22f, 0.30f, 0.44f), hBtn + 4);
		_btnModoMisiones.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoMisiones.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoMisiones.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.Misiones);
		hModoBtns.AddChild(_btnModoMisiones);

		_btnModoAr = CrearBotonAccion("📷 AR / VR", new Color(0.08f, 0.52f, 0.46f), hBtn + 4);
		_btnModoAr.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_btnModoAr.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnModoAr.Pressed += () => SeleccionarModoJuego(SistemaMisiones.ModoJuego.VisorArMixta);
		hModoBtns.AddChild(_btnModoAr);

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

		_btnSolo = CrearBotonAccion("JUGAR MUNDO ABIERTO (OPEN)", new Color(0.10f, 0.56f, 0.88f), hCta);
		_btnSolo.AddThemeFontSizeOverride("font_size", fsCta);
		_btnSolo.Pressed += () =>
		{
			RedMultijugador.Instancia?.IniciarSolo();
			EntrarAlMundo();
		};
		_tabJugarBox.AddChild(_btnSolo);
		ActualizarUiModoJuego();

		var btnAccesoRed = CrearBotonAccion("🌐 MULTIJUGADOR LAN / SERVIDOR VPS ▶", new Color(0.10f, 0.48f, 0.36f), hBtn + 4);
		btnAccesoRed.AddThemeFontSizeOverride("font_size", fsBtn);
		btnAccesoRed.Pressed += () => CambiarPestanaDerecha(1);
		_tabJugarBox.AddChild(btnAccesoRed);

		// ================= PESTAÑA 1: MULTIJUGADOR LAN + VPS =================
		_tabRedBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
		_tabRedBox.AddThemeConstantOverride("separation", 12);
		stackDer.AddChild(_tabRedBox);

		_btnHostLan = CrearBotonAccion("CREAR SALA (HOST LAN WI-FI / HOTSPOT)", new Color(0.08f, 0.62f, 0.36f), hBtn + 8);
		_btnHostLan.AddThemeFontSizeOverride("font_size", fsBtn);
		_btnHostLan.Pressed += () =>
		{
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
			if (RedMultijugador.Instancia != null && RedMultijugador.Instancia.CrearHostLan(RedMultijugador.PuertoJuegoDefault))
			{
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
		if (_tabJugarBox != null) _tabJugarBox.Visible = (idx == 0);
		if (_tabRedBox != null) _tabRedBox.Visible = (idx == 1);
		if (_tabAudioBox != null) _tabAudioBox.Visible = (idx == 2);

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
				CornerRadiusTopLeft = 9,
				CornerRadiusTopRight = 9,
				CornerRadiusBottomLeft = 9,
				CornerRadiusBottomRight = 9
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}
		EstilarTab(_btnTabJugar, idx == 0, new Color(0.10f, 0.50f, 0.84f, 0.98f), new Color(0.42f, 0.92f, 1.0f, 0.98f));
		EstilarTab(_btnTabRed, idx == 1, new Color(0.10f, 0.54f, 0.36f, 0.98f), new Color(0.34f, 1.0f, 0.66f, 0.98f));
		EstilarTab(_btnTabAudio, idx == 2, new Color(0.46f, 0.24f, 0.72f, 0.98f), new Color(0.84f, 0.56f, 1.0f, 0.98f));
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

		var piso = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.72f, BottomRadius = 0.78f, Height = 0.06f, RadialSegments = 24 },
			Position = new Vector3(0.0f, -0.03f, 0.0f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.16f, 0.24f), Metallic = 0.35f, Roughness = 0.45f }
		};
		sv.AddChild(piso);

		var cam = new Camera3D { Position = new Vector3(0.0f, 1.05f, -2.55f), Fov = 42.0f, Current = true };
		sv.AddChild(cam);
		cam.LookAt(new Vector3(0.0f, 0.96f, 0.0f), Vector3.Up);

		_pivotePreview = new Node3D { Name = "PivotePreview" };
		sv.AddChild(_pivotePreview);

		_rigPreview = new AvatarRigController { Name = "RigPreview" };
		_pivotePreview.AddChild(_rigPreview);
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
		if (_lblAvatarNombre != null) _lblAvatarNombre.Text = info.Nombre.ToUpperInvariant();
		if (_lblAvatarRol != null) _lblAvatarRol.Text = $"Especialidad: {info.Rol}";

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
			_rigPreview.EquiparArma(0); // Mostrar sosteniendo el rifle M16A2 limpio
			_rigPreview.ActualizarMovimiento(Vector2.Zero, true, false, false, 0.0f, false);
		}
	}

	public override void _Process(double delta)
	{
		while (_colaUiLobby.TryDequeue(out var act))
		{
			try { act?.Invoke(); } catch { }
		}
		if (_pivotePreview != null)
		{
			if (!_arrastrandoPreview) _yawPreview += (float)delta * 0.42f;
			_pivotePreview.Rotation = new Vector3(0.0f, _yawPreview, 0.0f);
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
		bool enMis = SistemaMisiones.EnModoMision;
		bool enAr = SistemaMisiones.EnModoArMixta;
		bool enOpen = !enMis && !enAr;
		if (_panelMisiones != null) _panelMisiones.Visible = enMis;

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
			if (enAr)
			{
				_btnSolo.Text = "📷 INICIAR VISOR AR / VR MIXTA";
				var sbPlayAr = new StyleBoxFlat
				{
					BgColor = new Color(0.06f, 0.62f, 0.54f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayAr);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = new Color(0.10f, 0.74f, 0.64f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				});
			}
			else if (enMis)
			{
				_btnSolo.Text = $"▶ INICIAR MISIÓN {sel.Numero:D2} (OFFLINE)";
				var sbPlayMis = new StyleBoxFlat
				{
					BgColor = new Color(0.84f, 0.46f, 0.08f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayMis);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = new Color(0.92f, 0.56f, 0.14f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				});
			}
			else
			{
				_btnSolo.Text = "JUGAR MUNDO ABIERTO (OPEN)";
				var sbPlayOpen = new StyleBoxFlat
				{
					BgColor = new Color(0.10f, 0.56f, 0.88f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				};
				_btnSolo.AddThemeStyleboxOverride("normal", sbPlayOpen);
				_btnSolo.AddThemeStyleboxOverride("hover", new StyleBoxFlat
				{
					BgColor = new Color(0.18f, 0.64f, 0.94f, 0.98f),
					CornerRadiusTopLeft = 8,
					CornerRadiusTopRight = 8,
					CornerRadiusBottomLeft = 8,
					CornerRadiusBottomRight = 8
				});
			}
		}
	}

	private void ConectarCliente(string host, int puerto, bool esVps)
	{
		if (RedMultijugador.Instancia == null) return;
		SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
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

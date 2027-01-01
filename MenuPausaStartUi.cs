using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Botón START permanente + Menú de Pausa global (siempre visible tanto en Misiones como en Mundo Abierto,
/// en PC y en Android). Nunca desaparece.
///   - Durante el briefing holográfico de Misión 01: omite el briefing y sale directo a la calle.
///   - Si el jugador está caído en Mundo Abierto: reaparece inmediatamente.
///   - En cualquier otro momento (Misiones o Mundo Abierto): abre/cierra el Menú de Pausa congelando el juego.
/// </summary>
public partial class MenuPausaStartUi : CanvasLayer
{
	public bool Pausado => _pausado;

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil = false;
	private bool _pausado = false;
	private Input.MouseModeEnum _mouseModeAntesPausa = Input.MouseModeEnum.Captured;

	private Button _btnStartPermanente;
	private ColorRect _fondoPausa;
	private PanelContainer _panelPausa;
	private Label _lblSubtituloPausa;
	private Label _lblResumenSave;
	private VBoxContainer _vistaPrincipal;
	private VBoxContainer _vistaMisiones;
	private VBoxContainer _vistaCompetencias;
	private readonly Dictionary<string, Button> _botonesMisionStart = new();
	private Label _lblResumenMisionStart;
	private Button _btnLanzarMisionStart;
	private Button _btnCompCarrerasStart;
	private Button _btnCompCorteStart;
	private Button _btnCompParkourStart;
	private Label _lblResumenCompStart;
	private Button _btnLanzarCompStart;
	private Button _btnContinuar;
	private Button _btnMisionesHub;
	private Button _btnCompetenciasHub;
	private Button _btnVolverOpen;
	private Button _btnGuardarPartida;
	private Button _btnReiniciarJugador;
	private Button _btnReintentarMision;
	private Button _btnAlternarAr;
	private Button _btnCreditos;
	private Button _btnLobby;
	private Button _btnSalir;
	private PantallaCreditosLicencias _pantallaCreditos;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "MenuPausaStartUi";
		Layer = 98;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		ConstruirUi();
	}

	public override void _ExitTree()
	{
		if (_pausado)
		{
			_pausado = false;
			if (GetTree() != null) GetTree().Paused = false;
		}
	}

	private void ConstruirUi()
	{
		// 1. Fondo oscurecido semitransparente para el menú de pausa (cubre toda la pantalla cuando está pausado)
		_fondoPausa = new ColorRect
		{
			Name = "FondoPausaGlobal",
			Color = new Color(0.02f, 0.035f, 0.06f, 0.64f),
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		_fondoPausa.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_fondoPausa);

		// 2. Tarjeta central del Menú de Pausa (con soporte de submenús: Principal / Misiones / Competencias / futuros modos)
		_panelPausa = new PanelContainer
		{
			Name = "PanelPausaGlobal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		_panelPausa.SetAnchorsPreset(Control.LayoutPreset.Center);
		float halfW = _esMovil ? 295.0f : 275.0f;
		float halfH = _esMovil ? 315.0f : 310.0f;
		_panelPausa.OffsetLeft = -halfW;
		_panelPausa.OffsetRight = halfW;
		_panelPausa.OffsetTop = -halfH;
		_panelPausa.OffsetBottom = halfH;
		_panelPausa.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.035f, 0.055f, 0.095f, 0.96f),
			BorderColor = new Color(0.28f, 0.90f, 1.0f, 0.92f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomLeft = 12,
			CornerRadiusBottomRight = 12,
			ContentMarginLeft = 20,
			ContentMarginRight = 20,
			ContentMarginTop = 16,
			ContentMarginBottom = 16,
		});

		var vbOuter = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		vbOuter.AddThemeConstantOverride("separation", _esMovil ? 8 : 7);
		_panelPausa.AddChild(vbOuter);

		var lblTitulo = new Label
		{
			Text = "⏸  START · MENÚ",
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		lblTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 26 : 22);
		lblTitulo.AddThemeColorOverride("font_color", new Color(0.42f, 0.94f, 1.0f));
		vbOuter.AddChild(lblTitulo);

		_lblSubtituloPausa = new Label
		{
			Text = "MARACAY DESTRUCTIBLE",
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		_lblSubtituloPausa.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
		_lblSubtituloPausa.AddThemeColorOverride("font_color", new Color(0.78f, 0.86f, 0.94f));
		vbOuter.AddChild(_lblSubtituloPausa);

		_lblResumenSave = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		_lblResumenSave.AddThemeFontSizeOverride("font_size", _esMovil ? 13 : 11);
		_lblResumenSave.AddThemeColorOverride("font_color", new Color(0.42f, 1.0f, 0.64f));
		vbOuter.AddChild(_lblResumenSave);

		var scrollBody = new ScrollContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		vbOuter.AddChild(scrollBody);

		var stackVistas = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		stackVistas.AddThemeConstantOverride("separation", 0);
		scrollBody.AddChild(stackVistas);

		_vistaPrincipal = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_vistaPrincipal.AddThemeConstantOverride("separation", _esMovil ? 10 : 8);
		stackVistas.AddChild(_vistaPrincipal);

		var vb = _vistaPrincipal;

		int btnH = _esMovil ? 48 : 39;
		int btnFs = _esMovil ? 17 : 14;

		Button CrearBotonMenu(string texto, Color bg, Color borde)
		{
			var b = new Button
			{
				Text = texto,
				CustomMinimumSize = new Vector2(0, btnH),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				ClipText = true,
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			};
			StyleBoxFlat Mk(Color cBg, Color cBo) => new()
			{
				BgColor = cBg,
				BorderColor = cBo,
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 8,
				CornerRadiusTopRight = 8,
				CornerRadiusBottomLeft = 8,
				CornerRadiusBottomRight = 8,
			};
			b.AddThemeStyleboxOverride("normal", Mk(bg, borde));
			b.AddThemeStyleboxOverride("hover", Mk(bg.Lightened(0.14f), Colors.White));
			b.AddThemeStyleboxOverride("pressed", Mk(bg.Lightened(0.24f), Colors.White));
			b.AddThemeFontSizeOverride("font_size", btnFs);
			b.AddThemeColorOverride("font_color", Colors.White);
			return b;
		}

		_btnContinuar = CrearBotonMenu("▶  CONTINUAR", new Color(0.10f, 0.56f, 0.34f, 0.92f), new Color(0.36f, 1.0f, 0.66f, 0.95f));
		_btnContinuar.Pressed += () => EstablecerPausa(false);
		vb.AddChild(_btnContinuar);

		// Fila de accesos directos dentro de START: Misiones y Competencias (y futuros modos)
		var filaModos = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		filaModos.AddThemeConstantOverride("separation", 8);
		vb.AddChild(filaModos);

		_btnMisionesHub = CrearBotonMenu("🎯  MISIONES", new Color(0.70f, 0.42f, 0.08f, 0.94f), new Color(1.0f, 0.84f, 0.32f, 0.95f));
		_btnMisionesHub.Pressed += () => MostrarSubVista(1);
		filaModos.AddChild(_btnMisionesHub);

		_btnCompetenciasHub = CrearBotonMenu("🏆  COMPETENCIAS", new Color(0.74f, 0.14f, 0.26f, 0.94f), new Color(1.0f, 0.52f, 0.62f, 0.95f));
		_btnCompetenciasHub.Pressed += () => MostrarSubVista(2);
		filaModos.AddChild(_btnCompetenciasHub);

		_btnVolverOpen = CrearBotonMenu("🌍  VOLVER A MUNDO ABIERTO (OPEN)", new Color(0.10f, 0.46f, 0.78f, 0.94f), new Color(0.42f, 0.90f, 1.0f, 0.95f));
		_btnVolverOpen.Pressed += () =>
		{
			EstablecerPausa(false);
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
			RedMultijugador.Instancia?.IniciarSolo();
			GetTree()?.ChangeSceneToFile("res://mundo.tscn");
		};
		vb.AddChild(_btnVolverOpen);

		_btnGuardarPartida = CrearBotonMenu("💾  GUARDAR PARTIDA", new Color(0.12f, 0.48f, 0.38f, 0.92f), new Color(0.38f, 1.0f, 0.72f, 0.95f));
		_btnGuardarPartida.Pressed += () =>
		{
			_jugador?.GuardarEstadoCompletoEnSave();
			string tagSl = Sector5SaveManager.EsModoAdmin ? "ADMIN" : $"RANURA {Sector5SaveManager.RanuraActiva + 1}";
			if (_btnGuardarPartida != null) _btnGuardarPartida.Text = $"✔  GUARDADO ({tagSl} · {DateTime.Now:HH:mm})";
		};
		vb.AddChild(_btnGuardarPartida);

		_btnReiniciarJugador = CrearBotonMenu("🔄  REINICIAR CUENTA JUGADOR ($0)", new Color(0.56f, 0.30f, 0.10f, 0.90f), new Color(1.0f, 0.72f, 0.34f, 0.92f));
		_btnReiniciarJugador.Pressed += () =>
		{
			Sector5SaveManager.ReiniciarCuentaJugadorDesdeCero();
			EstablecerPausa(false);
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
			GetTree()?.ChangeSceneToFile("res://mundo.tscn");
		};
		vb.AddChild(_btnReiniciarJugador);

		_btnReintentarMision = CrearBotonMenu("↺  REINTENTAR CHECKPOINT", new Color(0.16f, 0.42f, 0.72f, 0.90f), new Color(0.46f, 0.84f, 1.0f, 0.92f));
		_btnReintentarMision.Pressed += () =>
		{
			EstablecerPausa(false);
			if (SistemaMisiones.EnModoCarreras)
			{
				_mundo?.DirectorCarrera?.AbrirMenuConfiguracionDesdePausa();
			}
			else if (SistemaMisiones.EnCompetenciaCorteAereo)
			{
				_mundo?.Tactico?.IniciarConcursoCorteAereo();
			}
			else if (_mundo?.DirectorParkour != null)
			{
				_mundo.DirectorParkour.AbrirConfiguracionDesdePausa();
			}
			else
			{
				_mundo?.DirectorMision?.ReintentarMisionDesdePausa();
			}
		};
		vb.AddChild(_btnReintentarMision);

		_btnAlternarAr = CrearBotonMenu("📷  VISOR AR / VR MIXTA", new Color(0.06f, 0.52f, 0.48f, 0.92f), new Color(0.32f, 1.0f, 0.88f, 0.95f));
		_btnAlternarAr.Pressed += () =>
		{
			EstablecerPausa(false);
			if (_mundo?.ModoAr != null)
			{
				if (_mundo.ModoAr.ArActivo) _mundo.ModoAr.DesactivarModoAr();
				else _mundo.ModoAr.ActivarModoAr(false);
			}
		};
		vb.AddChild(_btnAlternarAr);

		_btnCreditos = CrearBotonMenu("📜  CRÉDITOS Y LICENCIAS", new Color(0.22f, 0.28f, 0.44f, 0.92f), new Color(0.96f, 0.80f, 0.34f, 0.92f));
		_btnCreditos.Pressed += () =>
		{
			if (_pantallaCreditos == null || !IsInstanceValid(_pantallaCreditos))
			{
				_pantallaCreditos = new PantallaCreditosLicencias { Name = "PantallaCreditosPausa" };
				AddChild(_pantallaCreditos);
			}
			_pantallaCreditos.Abrir();
		};
		vb.AddChild(_btnCreditos);

		_btnLobby = CrearBotonMenu("🏠  VOLVER AL LOBBY", new Color(0.24f, 0.28f, 0.40f, 0.90f), new Color(0.62f, 0.72f, 0.88f, 0.85f));
		_btnLobby.Pressed += () =>
		{
			EstablecerPausa(false);
			_jugador?.VolverALobbyMovil();
		};
		vb.AddChild(_btnLobby);

		_btnSalir = CrearBotonMenu("✕  SALIR DEL JUEGO", new Color(0.60f, 0.14f, 0.14f, 0.90f), new Color(1.0f, 0.44f, 0.40f, 0.90f));
		_btnSalir.Pressed += () =>
		{
			EstablecerPausa(false);
			GetTree()?.Quit();
		};
		vb.AddChild(_btnSalir);

		// Sub-vista 1: 🎯 MISIONES dentro de START
		_vistaMisiones = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
		_vistaMisiones.AddThemeConstantOverride("separation", _esMovil ? 10 : 8);
		stackVistas.AddChild(_vistaMisiones);

		var lblTitMis = new Label { Text = "🎯  SELECCIONA UNA MISIÓN", HorizontalAlignment = HorizontalAlignment.Center };
		lblTitMis.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 16);
		lblTitMis.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.36f));
		_vistaMisiones.AddChild(lblTitMis);

		_botonesMisionStart.Clear();
		foreach (var m in SistemaMisiones.Catalogo)
		{
			if (m.EsCompetencia) continue;
			if (m.SoloPc && _esMovil) continue;
			var bm = CrearBotonMenu(m.Titulo, new Color(0.16f, 0.22f, 0.32f, 0.92f), new Color(0.42f, 0.54f, 0.70f, 0.75f));
			bm.Disabled = !m.Disponible;
			string idCap = m.Id;
			bm.Pressed += () =>
			{
				SistemaMisiones.MisionSeleccionadaId = idCap;
				RefrescarSubVistaMisiones();
			};
			_vistaMisiones.AddChild(bm);
			_botonesMisionStart[m.Id] = bm;
		}

		_lblResumenMisionStart = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.Word,
			CustomMinimumSize = new Vector2(0, 54)
		};
		_lblResumenMisionStart.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
		_lblResumenMisionStart.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.64f));
		_vistaMisiones.AddChild(_lblResumenMisionStart);

		_btnLanzarMisionStart = CrearBotonMenu("▶  INICIAR MISIÓN", new Color(0.84f, 0.46f, 0.08f, 0.96f), new Color(1.0f, 0.86f, 0.36f, 0.98f));
		_btnLanzarMisionStart.Pressed += () =>
		{
			_jugador?.GuardarEstadoCompletoEnSave();
			EstablecerPausa(false);
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.Misiones;
			RedMultijugador.Instancia?.IniciarSolo();
			GetTree()?.ChangeSceneToFile("res://mundo.tscn");
		};
		_vistaMisiones.AddChild(_btnLanzarMisionStart);

		var btnVolverDeMis = CrearBotonMenu("◀  VOLVER AL MENÚ START", new Color(0.22f, 0.26f, 0.36f, 0.92f), new Color(0.56f, 0.68f, 0.84f, 0.85f));
		btnVolverDeMis.Pressed += () => MostrarSubVista(0);
		_vistaMisiones.AddChild(btnVolverDeMis);

		// Sub-vista 2: 🏆 COMPETENCIAS dentro de START
		_vistaCompetencias = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
		_vistaCompetencias.AddThemeConstantOverride("separation", _esMovil ? 10 : 8);
		stackVistas.AddChild(_vistaCompetencias);

		var lblTitComp = new Label { Text = "🏆  SELECCIONA UNA COMPETENCIA", HorizontalAlignment = HorizontalAlignment.Center };
		lblTitComp.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 16);
		lblTitComp.AddThemeColorOverride("font_color", new Color(1.0f, 0.56f, 0.66f));
		_vistaCompetencias.AddChild(lblTitComp);

		_btnCompCarrerasStart = CrearBotonMenu("🏁  CARRERAS CAÓTICAS EN MARACAY", new Color(0.22f, 0.16f, 0.24f, 0.92f), new Color(0.60f, 0.34f, 0.44f, 0.80f));
		_btnCompCarrerasStart.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 0; RefrescarSubVistaCompetencias(); };
		_vistaCompetencias.AddChild(_btnCompCarrerasStart);

		_btnCompCorteStart = CrearBotonMenu("✂️  COMPETENCIA DE CORTE AÉREO ($)", new Color(0.22f, 0.16f, 0.24f, 0.92f), new Color(0.60f, 0.34f, 0.44f, 0.80f));
		_btnCompCorteStart.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 1; RefrescarSubVistaCompetencias(); };
		_vistaCompetencias.AddChild(_btnCompCorteStart);

		_btnCompParkourStart = CrearBotonMenu("🤸  PARKOUR EN MARACAY (VS RIVALES)", new Color(0.22f, 0.16f, 0.24f, 0.92f), new Color(0.60f, 0.34f, 0.44f, 0.80f));
		_btnCompParkourStart.Pressed += () => { SistemaMisiones.CompetenciaSubModo = 2; RefrescarSubVistaCompetencias(); };
		_vistaCompetencias.AddChild(_btnCompParkourStart);

		_lblResumenCompStart = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.Word,
			CustomMinimumSize = new Vector2(0, 62)
		};
		_lblResumenCompStart.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
		_lblResumenCompStart.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.90f));
		_vistaCompetencias.AddChild(_lblResumenCompStart);

		_btnLanzarCompStart = CrearBotonMenu("▶  INICIAR COMPETENCIA", new Color(0.84f, 0.14f, 0.26f, 0.96f), new Color(1.0f, 0.56f, 0.66f, 0.98f));
		_btnLanzarCompStart.Pressed += () =>
		{
			_jugador?.GuardarEstadoCompletoEnSave();
			EstablecerPausa(false);
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.CarrerasCaoticas;
			RedMultijugador.Instancia?.IniciarSolo();
			GetTree()?.ChangeSceneToFile("res://mundo.tscn");
		};
		_vistaCompetencias.AddChild(_btnLanzarCompStart);

		var btnVolverDeComp = CrearBotonMenu("◀  VOLVER AL MENÚ START", new Color(0.22f, 0.26f, 0.36f, 0.92f), new Color(0.56f, 0.68f, 0.84f, 0.85f));
		btnVolverDeComp.Pressed += () => MostrarSubVista(0);
		_vistaCompetencias.AddChild(btnVolverDeComp);

		AddChild(_panelPausa);

		// 3. Botón START PERMANENTE (SIEMPRE visible tanto en Misiones como en Mundo Abierto, NUNCA desaparece)
		_btnStartPermanente = new Button
		{
			Name = "BtnStartPermanente",
			Text = "S T A R T",
			Visible = true,
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
		};
		_btnStartPermanente.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		float halfStartW = _esMovil ? 94.0f : 82.0f;
		float startBottom = _esMovil ? -14.0f : -18.0f;
		float startH = _esMovil ? 42.0f : 34.0f;
		_btnStartPermanente.OffsetLeft = -halfStartW;
		_btnStartPermanente.OffsetRight = halfStartW;
		_btnStartPermanente.OffsetTop = startBottom - startH;
		_btnStartPermanente.OffsetBottom = startBottom;

		StyleBoxFlat CrearMarcoStart(float bgAlpha, float bordeAlpha) => new()
		{
			BgColor = new Color(0.03f, 0.05f, 0.09f, bgAlpha),
			BorderColor = new Color(0.94f, 0.98f, 1.0f, bordeAlpha),
			BorderWidthLeft = 1,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 4,
			CornerRadiusTopRight = 4,
			CornerRadiusBottomLeft = 4,
			CornerRadiusBottomRight = 4,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 5,
			ContentMarginBottom = 5,
		};

		var sbNormal = CrearMarcoStart(0.28f, 0.62f);
		var sbHover = CrearMarcoStart(0.54f, 0.95f);
		_btnStartPermanente.AddThemeStyleboxOverride("normal", sbNormal);
		_btnStartPermanente.AddThemeStyleboxOverride("hover", sbHover);
		_btnStartPermanente.AddThemeStyleboxOverride("pressed", sbHover);
		_btnStartPermanente.AddThemeStyleboxOverride("focus", sbNormal);
		_btnStartPermanente.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 14);
		_btnStartPermanente.AddThemeColorOverride("font_color", new Color(0.96f, 0.99f, 1.0f, 0.86f));
		_btnStartPermanente.AddThemeColorOverride("font_hover_color", Colors.White);
		_btnStartPermanente.AddThemeColorOverride("font_pressed_color", Colors.White);
		_btnStartPermanente.Pressed += AlPulsarStart;
		AddChild(_btnStartPermanente);
	}

	public bool PuntoEnBotonStart(Vector2 pos)
	{
		return _btnStartPermanente != null && _btnStartPermanente.Visible && _btnStartPermanente.GetGlobalRect().Grow(8.0f).HasPoint(pos);
	}

	public bool PuntoEnUi(Vector2 pos)
	{
		if (PuntoEnBotonStart(pos)) return true;
		if (_pausado) return true;
		return false;
	}

	public void AlPulsarStart()
	{
		if (_pantallaCreditos != null && IsInstanceValid(_pantallaCreditos) && _pantallaCreditos.Abierta)
		{
			_pantallaCreditos.Cerrar();
			return;
		}
		// 1. Si está pausado, reanuda directamente
		if (_pausado)
		{
			EstablecerPausa(false);
			return;
		}
		// 2. Si el jugador cayó en Mundo Abierto, START reaparece al instante
		if (_jugador != null && IsInstanceValid(_jugador) && _jugador.EstaMuerto && !SistemaMisiones.EnModoMision)
		{
			_jugador.ReaparecerDesdeStart();
			return;
		}
		// 3. Si estamos en el briefing inicial de Misión 01, START omite el briefing y comienza afuera directo
		if (SistemaMisiones.EnModoMision && _mundo?.DirectorMision != null && _mundo.DirectorMision.BriefingActivo)
		{
			_mundo.DirectorMision.OmitirBriefingPorStart();
			return;
		}
		// 4. En cualquier momento de Misión o Mundo Abierto: actúa como botón de PAUSA!
		EstablecerPausa(true);
	}

	public void AlternarPausa()
	{
		EstablecerPausa(!_pausado);
	}

	public void EstablecerPausa(bool pausar)
	{
		if (_pausado == pausar) return;
		_pausado = pausar;

		var tree = GetTree();
		if (tree != null) tree.Paused = pausar;

		if (!pausar && _pantallaCreditos != null && IsInstanceValid(_pantallaCreditos) && _pantallaCreditos.Abierta)
		{
			_pantallaCreditos.Cerrar();
		}
		if (_fondoPausa != null) _fondoPausa.Visible = pausar;
		if (_panelPausa != null) _panelPausa.Visible = pausar;
		if (_btnStartPermanente != null)
		{
			_btnStartPermanente.Visible = true;
			_btnStartPermanente.Text = "S T A R T";
		}

		if (pausar)
		{
			MostrarSubVista(0);
			bool enCarreras = SistemaMisiones.EnModoCarreras && _mundo?.DirectorCarrera != null;
			bool enCorteComp = SistemaMisiones.EnCompetenciaCorteAereo;
			bool enParkour = SistemaMisiones.EnCompetenciaParkour && _mundo?.DirectorParkour != null;
			bool enMision = SistemaMisiones.ModoSeleccionado == SistemaMisiones.ModoJuego.Misiones && _mundo?.DirectorMision != null
				&& _mundo.DirectorMision.FaseActual != MisionPersecucionDirector.FaseMision.Inactiva
				&& _mundo.DirectorMision.FaseActual != MisionPersecucionDirector.FaseMision.Completada;
			if (_btnVolverOpen != null)
			{
				_btnVolverOpen.Visible = enMision || enCarreras || enParkour || enCorteComp || SistemaMisiones.ModoSeleccionado != SistemaMisiones.ModoJuego.MundoAbierto;
			}
			if (_lblSubtituloPausa != null)
			{
				bool enAr = _mundo?.ModoAr != null && _mundo.ModoAr.ArActivo;
				_lblSubtituloPausa.Text = enCarreras
					? "🏁 COMPETENCIA · CARRERAS CAÓTICAS"
					: (enCorteComp
						? "✂️ COMPETENCIA · CORTE AÉREO ($)"
						: (enParkour
							? "🤸 COMPETENCIA · PARKOUR EN MARACAY"
							: (enAr
								? "VISOR AR / REALIDAD MIXTA · MARACAY"
								: (enMision ? "MISIÓN 01 · PERSECUCIÓN EN MARACAY" : $"MUNDO ABIERTO · {AvatarCatalog.ObtenerNombreVisibleLocal().ToUpperInvariant()}"))));
			}
			if (_lblResumenSave != null)
			{
				string cuentaTag = Sector5SaveManager.EsModoAdmin ? "👑 ADMIN (TODO LIBERADO)" : $"👤 {AvatarCatalog.ObtenerNombreVisibleLocal().ToUpperInvariant()} · RANURA {Sector5SaveManager.RanuraActiva + 1}";
				string deudaStr = Sector5SaveManager.TieneDeudaHospital
					? $" | 🏥 Deuda -${Sector5SaveManager.DeudaHospitalUsd:N0} ({Sector5SaveManager.FormatearTiempoRestanteDeuda()})"
					: "";
				string vehStr = !string.IsNullOrEmpty(Sector5SaveManager.Datos.VehiculoPropioTipo)
					? $" · 🏍 {Sector5SaveManager.Datos.VehiculoPropioTipo}"
					: "";
				_lblResumenSave.Text = $"{cuentaTag}\n$ {Sector5SaveManager.Dolares:N0} · {Sector5SaveManager.ObtenerRangoActual()} · Armas: {Sector5SaveManager.Datos.ArmasPoseidasOpen.Count}/19{vehStr}{deudaStr}";
			}
			if (_btnGuardarPartida != null)
			{
				_btnGuardarPartida.Text = Sector5SaveManager.EsModoAdmin
					? "💾  GUARDAR PARTIDA (ADMIN)"
					: $"💾  GUARDAR PARTIDA (RANURA {Sector5SaveManager.RanuraActiva + 1})";
			}
			if (_btnReiniciarJugador != null)
			{
				_btnReiniciarJugador.Visible = !Sector5SaveManager.EsModoAdmin && !enMision && !enCarreras && !enParkour;
			}
			if (_btnReintentarMision != null)
			{
				_btnReintentarMision.Visible = enMision || enCarreras || enParkour || enCorteComp;
				_btnReintentarMision.Text = enCarreras
					? "↺  MENÚ CARRERA / CAMBIAR AUTO"
					: (enCorteComp
						? "↺  NUEVA RONDA CORTE AÉREO"
						: (enParkour ? "↺  CONFIGURAR / NUEVA RUTA PARKOUR" : "↺  REINTENTAR CHECKPOINT"));
			}
			if (_btnAlternarAr != null)
			{
				bool arOn = _mundo?.ModoAr != null && _mundo.ModoAr.ArActivo;
				_btnAlternarAr.Visible = !enMision && !enCarreras && !enParkour;
				_btnAlternarAr.Text = arOn ? "✖  SALIR DE VISOR AR" : "📷  VISOR AR / VR MIXTA";
			}
			if (!_esMovil)
			{
				_mouseModeAntesPausa = Input.MouseMode;
				Input.MouseMode = Input.MouseModeEnum.Visible;
			}
		}
		else
		{
			if (!_esMovil)
			{
				bool mantenerCursor = (_mundo?.EfectosMision != null && _mundo.EfectosMision.PanelResultadoVisible)
					|| (_jugador != null && (_jugador.MenuArmasAbierto || _jugador.MenuMochilaAbierto || _jugador.ChatAbierto));
				Input.MouseMode = mantenerCursor ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
			}
		}
	}

	private void MostrarSubVista(int vista)
	{
		if (_vistaPrincipal != null) _vistaPrincipal.Visible = (vista == 0);
		if (_vistaMisiones != null) _vistaMisiones.Visible = (vista == 1);
		if (_vistaCompetencias != null) _vistaCompetencias.Visible = (vista == 2);
		if (vista == 1) RefrescarSubVistaMisiones();
		else if (vista == 2) RefrescarSubVistaCompetencias();
	}

	private void RefrescarSubVistaMisiones()
	{
		var sel = SistemaMisiones.ObtenerMisionSeleccionada();
		foreach (var kv in _botonesMisionStart)
		{
			bool activo = kv.Key == sel.Id;
			var sb = new StyleBoxFlat
			{
				BgColor = activo ? new Color(0.68f, 0.40f, 0.08f, 0.96f) : new Color(0.14f, 0.19f, 0.28f, 0.90f),
				BorderColor = activo ? new Color(1.0f, 0.86f, 0.34f, 0.98f) : new Color(0.32f, 0.42f, 0.56f, 0.60f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
			};
			kv.Value.AddThemeStyleboxOverride("normal", sb);
			kv.Value.AddThemeStyleboxOverride("hover", sb);
			kv.Value.AddThemeStyleboxOverride("pressed", sb);
		}
		if (_lblResumenMisionStart != null) _lblResumenMisionStart.Text = sel.Resumen;
		if (_btnLanzarMisionStart != null) _btnLanzarMisionStart.Text = $"▶  INICIAR MISIÓN {sel.Numero:D2}";
	}

	private void RefrescarSubVistaCompetencias()
	{
		int subC = SistemaMisiones.CompetenciaSubModo;
		void Est(Button b, bool on, Color bgOn, Color bdOn)
		{
			if (b == null) return;
			var sb = new StyleBoxFlat
			{
				BgColor = on ? bgOn : new Color(0.14f, 0.19f, 0.28f, 0.90f),
				BorderColor = on ? bdOn : new Color(0.32f, 0.42f, 0.56f, 0.60f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8
			};
			b.AddThemeStyleboxOverride("normal", sb);
			b.AddThemeStyleboxOverride("hover", sb);
			b.AddThemeStyleboxOverride("pressed", sb);
		}
		Est(_btnCompCarrerasStart, subC == 0, new Color(0.80f, 0.14f, 0.26f, 0.98f), new Color(1.0f, 0.56f, 0.64f, 0.98f));
		Est(_btnCompCorteStart, subC == 1, new Color(0.76f, 0.46f, 0.08f, 0.98f), new Color(1.0f, 0.88f, 0.28f, 0.98f));
		Est(_btnCompParkourStart, subC == 2, new Color(0.06f, 0.58f, 0.52f, 0.98f), new Color(0.34f, 1.0f, 0.88f, 0.98f));

		if (_lblResumenCompStart != null)
		{
			_lblResumenCompStart.Text = subC switch
			{
				1 => "✂️ COMPETENCIA DE CORTE AÉREO ($) — 45 s en la Arena de La Coromoto: Patada Baja [H] lanza los troncos al aire, párteolos antes de caer con Katana Samurai [,] para llenar Furia y desatar Slow-Mo [U]. Premios $200–$1,400.",
				2 => "🤸 PARKOUR EN MARACAY (VS RIVALES) — Azoteas verificadas con rampas neón, trampolines dorados y cajas empujables vs 2–6 rivales NPC. Combo Flow, Rango S/A/B/C y premios en $.",
				_ => "🏁 CARRERAS CAÓTICAS EN MARACAY — Superdeportivos (Ferrari SF90 XX y McLaren 650S GT3) · Circuito 2/3 Vueltas vs IA, Drift & Donuts 360° y Contrarreloj · Nieve/Granizo/Huracán y CAOS HARD.",
			};
		}
		if (_btnLanzarCompStart != null)
		{
			_btnLanzarCompStart.Text = subC switch
			{
				1 => "✂️  INICIAR CORTE AÉREO",
				2 => "🤸  INICIAR PARKOUR EN MARACAY",
				_ => "🏁  INICIAR CARRERAS CAÓTICAS",
			};
		}
	}

	public override void _Process(double delta)
	{
		// Garantizar que el botón START permanezca SIEMPRE visible en Misiones y Open World
		if (_btnStartPermanente != null && !_btnStartPermanente.Visible)
		{
			_btnStartPermanente.Visible = true;
		}
	}
}

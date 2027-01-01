using Godot;
using System;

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
	private Button _btnContinuar;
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

		// 2. Tarjeta central del Menú de Pausa
		_panelPausa = new PanelContainer
		{
			Name = "PanelPausaGlobal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		_panelPausa.SetAnchorsPreset(Control.LayoutPreset.Center);
		float halfW = _esMovil ? 275.0f : 245.0f;
		float halfH = _esMovil ? 295.0f : 265.0f;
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
			ContentMarginLeft = 22,
			ContentMarginRight = 22,
			ContentMarginTop = 18,
			ContentMarginBottom = 18,
		});

		var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		vb.AddThemeConstantOverride("separation", _esMovil ? 12 : 10);
		_panelPausa.AddChild(vb);

		var lblTitulo = new Label
		{
			Text = "⏸  PAUSA",
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		lblTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 28 : 24);
		lblTitulo.AddThemeColorOverride("font_color", new Color(0.42f, 0.94f, 1.0f));
		vb.AddChild(lblTitulo);

		_lblSubtituloPausa = new Label
		{
			Text = "MARACAY DESTRUCTIBLE",
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		_lblSubtituloPausa.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 12);
		_lblSubtituloPausa.AddThemeColorOverride("font_color", new Color(0.78f, 0.86f, 0.94f));
		vb.AddChild(_lblSubtituloPausa);

		_lblResumenSave = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		_lblResumenSave.AddThemeFontSizeOverride("font_size", _esMovil ? 13 : 11);
		_lblResumenSave.AddThemeColorOverride("font_color", new Color(0.42f, 1.0f, 0.64f));
		vb.AddChild(_lblResumenSave);

		int btnH = _esMovil ? 54 : 42;
		int btnFs = _esMovil ? 18 : 15;

		Button CrearBotonMenu(string texto, Color bg, Color borde)
		{
			var b = new Button
			{
				Text = texto,
				CustomMinimumSize = new Vector2(0, btnH),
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
			bool enCarreras = SistemaMisiones.EnModoCarreras && _mundo?.DirectorCarrera != null;
			bool enCorteComp = SistemaMisiones.EnCompetenciaCorteAereo;
			bool enParkour = SistemaMisiones.EnCompetenciaParkour && _mundo?.DirectorParkour != null;
			bool enMision = SistemaMisiones.ModoSeleccionado == SistemaMisiones.ModoJuego.Misiones && _mundo?.DirectorMision != null
				&& _mundo.DirectorMision.FaseActual != MisionPersecucionDirector.FaseMision.Inactiva
				&& _mundo.DirectorMision.FaseActual != MisionPersecucionDirector.FaseMision.Completada;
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

	public override void _Process(double delta)
	{
		// Garantizar que el botón START permanezca SIEMPRE visible en Misiones y Open World
		if (_btnStartPermanente != null && !_btnStartPermanente.Visible)
		{
			_btnStartPermanente.Visible = true;
		}
	}
}

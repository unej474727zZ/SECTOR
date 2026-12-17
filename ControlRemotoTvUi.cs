using Godot;
using System;

/// <summary>
/// Control Remoto In-Game para el Smart TV de 55" de Casa #70:
/// - Permite cambiar entre PlayStation Gameplays (YouTube), 3D / Freak, Ruido Cósmico o escribir/pegar cualquier URL en tiempo real.
/// - Permite avanzar al siguiente video, ajustar volumen/silenciar y compartir el enlace al Chat del juego o directamente por WhatsApp.
/// </summary>
public partial class ControlRemotoTvUi : CanvasLayer
{
	public bool EstaAbierto { get; private set; } = false;

	private Jugador _jugador;
	private bool _esMovil = false;

	private PanelContainer _panel;
	private Label _lblCanalBadge;
	private Label _lblTitulo;
	private Label _lblUrlActual;
	private Label _lblFeedback;
	private LineEdit _txtUrl;
	private Button _btnSintonizar;
	private Button _btnMute;
	private HSlider _sliderVol;

	public void Inicializar(Jugador jugador, bool esMovil)
	{
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "CapaControlRemotoTv";
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Ready()
	{
		ConstruirUi();
		if (TvStreamingManager.Instancia != null)
		{
			TvStreamingManager.Instancia.EstadoTvCambiado += RefrescarEstado;
		}
		RefrescarEstado();
	}

	public override void _ExitTree()
	{
		if (TvStreamingManager.Instancia != null)
		{
			TvStreamingManager.Instancia.EstadoTvCambiado -= RefrescarEstado;
		}
	}

	public void Abrir()
	{
		if (_jugador != null && (_jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.EnInspectorSandbox)) return;
		EstaAbierto = true;
		_panel.Visible = true;
		if (!_esMovil && _panel != null)
		{
			Vector2 minSz = _panel.GetCombinedMinimumSize();
			_panel.PivotOffset = minSz * 0.5f;
			_panel.Scale = Vector2.One * GestorGraficosMaracay.FactorEscalaUiPc;
		}
		TvStreamingManager.Instancia?.RefrescarEstadoCasa70();
		RefrescarEstado();
		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}
	}

	public void Cerrar()
	{
		if (!EstaAbierto) return;
		EstaAbierto = false;
		_panel.Visible = false;
		_txtUrl?.ReleaseFocus();
		if (!_esMovil && _jugador != null && !_jugador.EstaMuerto && !_jugador.ChatAbierto &&
			!_jugador.EnModoGeneral && !_jugador.EnInspectorSandbox && !_jugador.MenuArmasAbierto && !_jugador.MenuMochilaAbierto)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (!EstaAbierto) return;
		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
		{
			Cerrar();
			GetViewport().SetInputAsHandled();
		}
	}

	private void ConstruirUi()
	{
		var fondo = new CenterContainer
		{
			Name = "CentroControlTv",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(fondo);

		_panel = new PanelContainer
		{
			Name = "PanelControlTv",
			Visible = false,
			CustomMinimumSize = _esMovil ? new Vector2(560, 410) : new Vector2(540, 390)
		};
		_panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.06f, 0.11f, 0.94f),
			BorderColor = new Color(0.22f, 0.80f, 1.00f, 0.78f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 14, ContentMarginBottom = 14
		});
		fondo.AddChild(_panel);

		var root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 10);
		_panel.AddChild(root);

		// Header
		var hdr = new HBoxContainer();
		hdr.AddThemeConstantOverride("separation", 8);
		root.AddChild(hdr);

		var lblTitle = new Label
		{
			Text = "📺 CONTROL REMOTO — SMART TV 55\" CASA #70",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		lblTitle.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 16);
		lblTitle.AddThemeColorOverride("font_color", new Color(0.45f, 0.92f, 1.0f));
		hdr.AddChild(lblTitle);

		var btnCerrar = CrearBtn("✕ CERRAR", new Color(0.65f, 0.18f, 0.18f), 32);
		btnCerrar.Pressed += Cerrar;
		hdr.AddChild(btnCerrar);

		// Tarjeta de estado en vivo
		var card = new PanelContainer();
		card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.12f, 0.20f, 0.90f),
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		root.AddChild(card);

		var cardVb = new VBoxContainer();
		cardVb.AddThemeConstantOverride("separation", 3);
		card.AddChild(cardVb);

		_lblCanalBadge = new Label { Text = "MODO: PLAYSTATION" };
		_lblCanalBadge.AddThemeFontSizeOverride("font_size", 12);
		_lblCanalBadge.AddThemeColorOverride("font_color", new Color(0.32f, 0.96f, 0.58f));
		cardVb.AddChild(_lblCanalBadge);

		_lblTitulo = new Label { Text = "Cargando señal...", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_lblTitulo.AddThemeFontSizeOverride("font_size", 14);
		_lblTitulo.AddThemeColorOverride("font_color", Colors.White);
		cardVb.AddChild(_lblTitulo);

		_lblUrlActual = new Label { Text = "", ClipText = true };
		_lblUrlActual.AddThemeFontSizeOverride("font_size", 11);
		_lblUrlActual.AddThemeColorOverride("font_color", new Color(0.64f, 0.78f, 0.92f));
		cardVb.AddChild(_lblUrlActual);

		// Fila de canales rápidos
		var rowCanales = new HBoxContainer();
		rowCanales.AddThemeConstantOverride("separation", 6);
		root.AddChild(rowCanales);

		var btnPs = CrearBtn("🎮 PLAYSTATION", new Color(0.10f, 0.34f, 0.78f), 36);
		btnPs.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		btnPs.Pressed += () => SintonizarPreset("playstation");
		rowCanales.AddChild(btnPs);

		var btn3d = CrearBtn("🌀 3D / FREAK", new Color(0.50f, 0.18f, 0.72f), 36);
		btn3d.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		btn3d.Pressed += () => SintonizarPreset("freak3d");
		rowCanales.AddChild(btn3d);

		var btnNext = CrearBtn("⏭ SIGUIENTE", new Color(0.18f, 0.48f, 0.42f), 36);
		btnNext.Pressed += async () =>
		{
			MostrarFeedback("Saltando al siguiente video...");
			if (TvStreamingManager.Instancia != null)
				await TvStreamingManager.Instancia.SiguienteVideoAsync("casa70");
		};
		rowCanales.AddChild(btnNext);

		var btnCosmico = CrearBtn("🌌 CÓSMICO", new Color(0.24f, 0.26f, 0.34f), 36);
		btnCosmico.Pressed += () => SintonizarPreset("cosmic");
		rowCanales.AddChild(btnCosmico);

		// Dirección URL libre en tiempo real
		var lblUrlHint = new Label { Text = "Canal libre — escribe o pega cualquier URL (YouTube, Twitch, .m3u8, MP4):" };
		lblUrlHint.AddThemeFontSizeOverride("font_size", 12);
		lblUrlHint.AddThemeColorOverride("font_color", new Color(0.78f, 0.86f, 0.96f));
		root.AddChild(lblUrlHint);

		var rowUrl = new HBoxContainer();
		rowUrl.AddThemeConstantOverride("separation", 6);
		root.AddChild(rowUrl);

		_txtUrl = new LineEdit
		{
			PlaceholderText = "https://www.youtube.com/watch?v=... o stream .m3u8",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 36)
		};
		_txtUrl.TextSubmitted += _ => SintonizarUrlEscrita();
		rowUrl.AddChild(_txtUrl);

		var btnPegar = CrearBtn("📋 PEGAR", new Color(0.24f, 0.36f, 0.52f), 36);
		btnPegar.Pressed += () =>
		{
			string clip = DisplayServer.ClipboardGet();
			if (!string.IsNullOrWhiteSpace(clip))
			{
				_txtUrl.Text = clip.Trim();
				MostrarFeedback("Enlace pegado del portapapeles.");
			}
			else
			{
				MostrarFeedback("El portapapeles está vacío.");
			}
		};
		rowUrl.AddChild(btnPegar);

		_btnSintonizar = CrearBtn("▶ VER EN TV", new Color(0.12f, 0.62f, 0.34f), 36);
		_btnSintonizar.Pressed += SintonizarUrlEscrita;
		rowUrl.AddChild(_btnSintonizar);

		// Volumen
		var rowVol = new HBoxContainer();
		rowVol.AddThemeConstantOverride("separation", 8);
		root.AddChild(rowVol);

		_btnMute = CrearBtn("🔊 SONIDO", new Color(0.18f, 0.32f, 0.46f), 32);
		_btnMute.Pressed += () => TvStreamingManager.Instancia?.AlternarSilencio();
		rowVol.AddChild(_btnMute);

		_sliderVol = new HSlider
		{
			MinValue = 0.0,
			MaxValue = 1.0,
			Step = 0.05,
			Value = TvStreamingManager.Instancia?.Volumen ?? 0.78f,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
		};
		_sliderVol.ValueChanged += v => TvStreamingManager.Instancia?.EstablecerVolumen((float)v);
		rowVol.AddChild(_sliderVol);

		// Compartir por Chat y WhatsApp
		var rowShare = new HBoxContainer();
		rowShare.AddThemeConstantOverride("separation", 8);
		root.AddChild(rowShare);

		var btnChat = CrearBtn("💬 COMPARTIR EN CHAT", new Color(0.14f, 0.48f, 0.74f), 38);
		btnChat.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		btnChat.Pressed += () =>
		{
			string urlShare = ObtenerUrlParaCompartir();
			if (!string.IsNullOrWhiteSpace(urlShare))
			{
				string tit = TvStreamingManager.Instancia?.TituloActual ?? "Smart TV Casa #70";
				ChatSocialManager.Instancia?.EnviarTexto("global", $"📺 [TV CASA #70] {tit} — {urlShare}");
				MostrarFeedback("Enlace enviado al Chat Global del juego.");
			}
			else
			{
				TvStreamingManager.Instancia?.CompartirActualEnChat("global");
				MostrarFeedback("Canal compartido en el Chat Global.");
			}
		};
		rowShare.AddChild(btnChat);

		var btnWa = CrearBtn("📱 COMPARTIR EN WHATSAPP", new Color(0.12f, 0.58f, 0.30f), 38);
		btnWa.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		btnWa.Pressed += () =>
		{
			string urlShare = ObtenerUrlParaCompartir();
			string tit = TvStreamingManager.Instancia?.TituloActual ?? "Smart TV Casa #70";
			TvStreamingManager.Instancia?.CompartirEnWhatsApp(tit, urlShare);
			MostrarFeedback("Abriendo WhatsApp con el enlace...");
		};
		rowShare.AddChild(btnWa);

		_lblFeedback = new Label { Text = "Tip: siéntate en el sofá y controla el TV en tiempo real." };
		_lblFeedback.AddThemeFontSizeOverride("font_size", 12);
		_lblFeedback.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.38f));
		root.AddChild(_lblFeedback);
	}

	private string ObtenerUrlParaCompartir()
	{
		if (_txtUrl != null && !string.IsNullOrWhiteSpace(_txtUrl.Text))
			return _txtUrl.Text.Trim();
		return TvStreamingManager.Instancia?.UrlActual ?? "";
	}

	private async void SintonizarPreset(string mode)
	{
		if (TvStreamingManager.Instancia == null) return;
		MostrarFeedback($"Cambiando Smart TV a {mode.ToUpperInvariant()}...");
		var (ok, msg) = await TvStreamingManager.Instancia.SintonizarCasa70Async(mode, "");
		MostrarFeedback(ok ? $"✔ {msg}" : $"✖ {msg}");
	}

	private async void SintonizarUrlEscrita()
	{
		if (_txtUrl == null || TvStreamingManager.Instancia == null) return;
		string url = _txtUrl.Text.Trim();
		if (string.IsNullOrWhiteSpace(url))
		{
			MostrarFeedback("Escribe o pega una URL primero (http:// o https://).");
			return;
		}
		if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
			!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			url = "https://" + url;
			_txtUrl.Text = url;
		}
		MostrarFeedback("Sintonizando dirección en el VPS...");
		var (ok, msg) = await TvStreamingManager.Instancia.SintonizarCasa70Async("url", url);
		MostrarFeedback(ok ? $"✔ {msg}" : $"✖ {msg}");
	}

	private void MostrarFeedback(string msg)
	{
		if (_lblFeedback != null && GodotObject.IsInstanceValid(_lblFeedback))
			_lblFeedback.Text = msg;
	}

	private void RefrescarEstado()
	{
		var tv = TvStreamingManager.Instancia;
		if (tv == null) return;
		if (_lblCanalBadge != null)
		{
			_lblCanalBadge.Text = $"MODO: {tv.ModoCasa70.ToUpperInvariant()}  ·  SINTONIZADO POR: {tv.SintonizadoPor}  ·  VIENDO: {tv.EspectadoresActuales}";
		}
		if (_lblTitulo != null) _lblTitulo.Text = tv.TituloActual;
		if (_lblUrlActual != null) _lblUrlActual.Text = string.IsNullOrEmpty(tv.UrlActual) ? "(Señal interna del VPS)" : tv.UrlActual;
		if (_btnMute != null) _btnMute.Text = tv.Silenciado ? "🔇 MUDO" : $"🔊 {(int)(tv.Volumen * 100)}%";
		if (_sliderVol != null) _sliderVol.SetValueNoSignal(tv.Volumen);
	}

	private static Button CrearBtn(string texto, Color bg, int alto)
	{
		var b = new Button
		{
			Text = texto,
			CustomMinimumSize = new Vector2(0, alto),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		b.AddThemeFontSizeOverride("font_size", 13);
		b.AddThemeColorOverride("font_color", Colors.White);
		var st = new StyleBoxFlat
		{
			BgColor = bg,
			CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4
		};
		var stH = (StyleBoxFlat)st.Duplicate();
		stH.BgColor = bg.Lightened(0.14f);
		b.AddThemeStyleboxOverride("normal", st);
		b.AddThemeStyleboxOverride("hover", stH);
		b.AddThemeStyleboxOverride("pressed", stH);
		return b;
	}
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Interfaz in-game de Chat Social + Chats Privados con Invitación + Multimedia (máx 25 MB) + Indicador de Voz Push-to-Talk.
/// - PC: abrir/cerrar con [Enter] (ESC cierra), hablar en vivo manteniendo [SHIFT], cambiar canal voz [F7].
/// - Android: botón táctil CHAT (con contador de no leídos) y botón táctil MIC (mantener para hablar).
/// - Se oculta por completo si el Inspector secreto está activo (al ser CanvasLayer).
/// </summary>
public partial class ChatSocialUi : CanvasLayer
{
	public bool EstaAbierto { get; private set; } = false;

	private Jugador _jugador;
	private bool _esMovil = false;
	private string _salaActiva = "global";
	private bool _viendoJugadores = false;

	// Badge flotante de voz Push-to-Talk
	private PanelContainer _badgeVoz;
	private Label _lblBadgeVoz;
	private ProgressBar _vuBadgeVoz;

	// Mini-feed flotante cuando el chat está cerrado
	private VBoxContainer _miniFeed;
	private readonly List<(PanelContainer panel, float timer)> _miniToasts = new();

	// Panel principal del chat
	private PanelContainer _panelChat;
	private Label _lblYoHeader;
	private Button _btnCanalVoz;
	private Button _btnMuteVoz;
	private Button _btnJugadores;
	private HBoxContainer _tabsBox;
	private HBoxContainer _barraPrivado;
	private Label _lblMiembrosPrivado;
	private ScrollContainer _scrollMsgs;
	private VBoxContainer _vboxMsgs;
	private ScrollContainer _scrollJugadores;
	private VBoxContainer _vboxJugadores;
	private LineEdit _txtMensaje;
	private Button _btnEnviar;
	private Button _btnNotaVoz;
	private Button _btnCancelarNota;
	private Button _btnFotoJuego;
	private Button _btnAdjuntar;
	private Label _lblEstado;

	// Visor de imagen ampliada in-game
	private PanelContainer _modalImagen;
	private TextureRect _imgModalTex;
	private string _imgModalRutaLocal = "";

	// Selector de archivos fallback Godot (si no hay diálogo nativo)
	private FileDialog _fallbackFileDialog;

	private bool _necesitaRefrescar = true;
	private bool _scrollAlFinal = false;

	public void Inicializar(Jugador jugador, bool esMovil)
	{
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "CapaChatSocial";
		Layer = 30;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Ready()
	{
		ConstruirBadgeVoz();
		ConstruirMiniFeed();
		ConstruirPanelChat();
		ConstruirModalImagen();
		ConstruirFallbackFileDialog();

		var cm = ChatSocialManager.Instancia;
		if (cm != null)
		{
			cm.DatosActualizados += OnDatosChatActualizados;
			cm.MensajeRecibido += OnMensajeRecibido;
			cm.NotificacionEstado += OnEstadoChat;
		}
		var vm = VozLiveManager.Instancia;
		if (vm != null)
		{
			vm.EstadoVozCambiado += OnEstadoVozCambiado;
		}

		ActualizarBotonesVozHeader();
		RefrescarTodo();
	}

	public override void _ExitTree()
	{
		var cm = ChatSocialManager.Instancia;
		if (cm != null)
		{
			cm.DatosActualizados -= OnDatosChatActualizados;
			cm.MensajeRecibido -= OnMensajeRecibido;
			cm.NotificacionEstado -= OnEstadoChat;
		}
		var vm = VozLiveManager.Instancia;
		if (vm != null)
		{
			vm.EstadoVozCambiado -= OnEstadoVozCambiado;
		}
	}

	public void Abrir(string salaDestino = null)
	{
		if (_jugador != null && (_jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.EnInspectorSandbox)) return;
		if (!string.IsNullOrEmpty(salaDestino)) _salaActiva = salaDestino;
		EstaAbierto = true;
		_panelChat.Visible = true;
		if (!_esMovil && _panelChat != null)
		{
			Vector2 sz = _panelChat.Size.X > 10.0f ? _panelChat.Size : new Vector2(720.0f, 570.0f);
			_panelChat.PivotOffset = sz * 0.5f;
			_panelChat.Scale = Vector2.One * GestorGraficosMaracay.FactorEscalaUiPc;
		}
		_miniFeed.Visible = false;
		ChatSocialManager.Instancia?.EstablecerEstadoUi(true, _salaActiva);

		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_txtMensaje?.GrabFocus();
		}
		_necesitaRefrescar = true;
		_scrollAlFinal = true;
	}

	public void Cerrar()
	{
		if (!EstaAbierto) return;
		EstaAbierto = false;
		_viendoJugadores = false;
		_panelChat.Visible = false;
		_modalImagen.Visible = false;
		_miniFeed.Visible = true;
		_txtMensaje?.ReleaseFocus();
		ChatSocialManager.Instancia?.EstablecerEstadoUi(false, _salaActiva);

		if (!_esMovil && _jugador != null && !_jugador.EnInspectorSandbox && !_jugador.EnModoGeneral && !_jugador.EstaMuerto)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}

	public void Alternar()
	{
		if (EstaAbierto) Cerrar();
		else Abrir();
	}

	public override void _Input(InputEvent @event)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;
		if (_jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.EnInspectorSandbox || _jugador.ControlTvAbierto) return;

		if (@event is InputEventKey key && key.Pressed && !key.Echo)
		{
			if (EstaAbierto)
			{
				if (key.Keycode == Key.Escape)
				{
					if (_modalImagen.Visible) _modalImagen.Visible = false;
					else Cerrar();
					GetViewport().SetInputAsHandled();
					return;
				}
			}
			else if (!_esMovil)
			{
				Control focus = GetViewport()?.GuiGetFocusOwner();
				if (focus is LineEdit || focus is TextEdit) return;
				if (key.Keycode == Key.Enter || key.Keycode == Key.KpEnter)
				{
					Abrir();
					GetViewport().SetInputAsHandled();
					return;
				}
			}
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;

		// Actualizar badge flotante de micrófono en vivo
		var vm = VozLiveManager.Instancia;
		if (vm != null && _badgeVoz != null)
		{
			bool mostrarVoz = vm.PttActivo || vm.GrabandoNotaVoz;
			_badgeVoz.Visible = mostrarVoz;
			if (mostrarVoz)
			{
				if (!_esMovil)
				{
					float esc = GestorGraficosMaracay.FactorEscalaUiPc;
					_badgeVoz.PivotOffset = new Vector2(_badgeVoz.Size.X > 10.0f ? _badgeVoz.Size.X * 0.5f : 150.0f, 0.0f);
					_badgeVoz.Scale = Vector2.One * esc;
					_badgeVoz.OffsetTop = 62.0f * esc;
				}
				_lblBadgeVoz.Text = vm.GrabandoNotaVoz
					? $"🔴 GRABANDO NOTA DE VOZ ({vm.DuracionNotaSeg:F1}s)"
					: (vm.CanalGlobal ? "📡 AL AIRE · RADIO GLOBAL" : "🎙 AL AIRE · PROXIMIDAD 3D");
				_vuBadgeVoz.Value = vm.NivelMic * 100.0f;
			}

			if (EstaAbierto && _btnNotaVoz != null)
			{
				_btnNotaVoz.Text = vm.GrabandoNotaVoz ? $"⏹ ENVIAR ({vm.DuracionNotaSeg:F0}s)" : "🎤 NOTA VOZ";
				if (_btnCancelarNota != null) _btnCancelarNota.Visible = vm.GrabandoNotaVoz;
			}
		}

		// Expirar mini-toasts de mensajes entrantes cuando el chat está cerrado
		for (int i = _miniToasts.Count - 1; i >= 0; i--)
		{
			var item = _miniToasts[i];
			float rem = item.timer - dt;
			if (rem <= 0.0f)
			{
				if (GodotObject.IsInstanceValid(item.panel)) item.panel.QueueFree();
				_miniToasts.RemoveAt(i);
			}
			else
			{
				_miniToasts[i] = (item.panel, rem);
			}
		}

		if (EstaAbierto && _necesitaRefrescar)
		{
			_necesitaRefrescar = false;
			RefrescarTodo();
		}

		if (EstaAbierto && _scrollAlFinal && _scrollMsgs != null)
		{
			_scrollAlFinal = false;
			var vbar = _scrollMsgs.GetVScrollBar();
			if (vbar != null) _scrollMsgs.ScrollVertical = (int)vbar.MaxValue + 400;
		}
	}

	private void OnDatosChatActualizados()
	{
		_necesitaRefrescar = true;
	}

	private void OnEstadoChat(string msg)
	{
		if (_lblEstado != null) _lblEstado.Text = msg;
	}

	private void OnEstadoVozCambiado()
	{
		ActualizarBotonesVozHeader();
	}

	private void OnMensajeRecibido(ChatSocialManager.ChatMessageInfo m)
	{
		if (EstaAbierto)
		{
			_necesitaRefrescar = true;
			if (m.RoomId == _salaActiva) _scrollAlFinal = true;
			return;
		}

		if (m.SenderSid == ChatSocialManager.Instancia?.SessionId) return;

		// Mostrar mini-toast discreto cuando el chat está cerrado
		string prefSala = m.RoomId == "global" ? "[GLB]"
			: (m.RoomId == "proximity" ? "[3D]" : "[PRIV]");
		string cuerpo = !string.IsNullOrEmpty(m.Text)
			? m.Text
			: (m.File != null ? $"📎 {m.File.Name}" : "");
		if (cuerpo.Length > 72) cuerpo = cuerpo.Substring(0, 72) + "...";

		var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		float escPc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		if (!_esMovil && _miniFeed != null)
		{
			_miniFeed.OffsetLeft = 16.0f * escPc;
			_miniFeed.OffsetRight = 420.0f * escPc;
			_miniFeed.OffsetBottom = -24.0f * escPc;
			_miniFeed.AddThemeConstantOverride("separation", Mathf.Max(2, Mathf.RoundToInt(4.0f * escPc)));
		}
		p.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = m.RoomId.StartsWith("priv_")
				? new Color(0.24f, 0.08f, 0.36f, 0.80f)
				: new Color(0.04f, 0.07f, 0.12f, 0.74f),
			BorderColor = m.RoomId.StartsWith("priv_")
				? new Color(0.84f, 0.45f, 1.0f, 0.85f)
				: new Color(0.24f, 0.84f, 1.0f, 0.55f),
			BorderWidthLeft = 2,
			CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
			ContentMarginLeft = 8.0f * escPc, ContentMarginRight = 8.0f * escPc, ContentMarginTop = 4.0f * escPc, ContentMarginBottom = 4.0f * escPc
		});
		var lbl = new Label
		{
			Text = $"{prefSala} {m.SenderName}: {cuerpo}",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(_esMovil ? 260.0f : 260.0f * escPc, 0.0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		lbl.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : Mathf.Max(7, Mathf.RoundToInt(14.0f * escPc)));
		lbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.0f));
		p.AddChild(lbl);
		_miniFeed.AddChild(p);
		_miniToasts.Add((p, 7.0f));

		while (_miniToasts.Count > 3)
		{
			var viejo = _miniToasts[0];
			if (GodotObject.IsInstanceValid(viejo.panel)) viejo.panel.QueueFree();
			_miniToasts.RemoveAt(0);
		}
	}

	private void ConstruirBadgeVoz()
	{
		_badgeVoz = new PanelContainer
		{
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_badgeVoz.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_badgeVoz.OffsetLeft = -150;
		_badgeVoz.OffsetRight = 150;
		_badgeVoz.OffsetTop = _esMovil ? 74 : 62;
		_badgeVoz.OffsetBottom = _esMovil ? 118 : 104;
		_badgeVoz.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.16f, 0.10f, 0.88f),
			BorderColor = new Color(0.24f, 1.0f, 0.52f, 0.95f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 5
		});
		var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vb.AddThemeConstantOverride("separation", 3);
		_badgeVoz.AddChild(vb);

		_lblBadgeVoz = new Label
		{
			Text = "🎙 AL AIRE",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblBadgeVoz.AddThemeFontSizeOverride("font_size", 13);
		_lblBadgeVoz.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.65f));
		vb.AddChild(_lblBadgeVoz);

		_vuBadgeVoz = new ProgressBar
		{
			MinValue = 0, MaxValue = 100, Value = 0,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(0, 6),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_vuBadgeVoz.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.05f, 0.08f, 0.10f, 0.9f) });
		_vuBadgeVoz.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.22f, 1.0f, 0.48f, 0.98f) });
		vb.AddChild(_vuBadgeVoz);
		AddChild(_badgeVoz);
	}

	private void ConstruirMiniFeed()
	{
		_miniFeed = new VBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_miniFeed.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		_miniFeed.GrowVertical = Control.GrowDirection.Begin;
		_miniFeed.OffsetLeft = 16;
		_miniFeed.OffsetRight = _esMovil ? 360 : 420;
		_miniFeed.OffsetBottom = _esMovil ? -295 : -24;
		_miniFeed.AddThemeConstantOverride("separation", 4);
		AddChild(_miniFeed);
	}

	private void ConstruirPanelChat()
	{
		_panelChat = new PanelContainer
		{
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		if (_esMovil)
		{
			_panelChat.AnchorLeft = 0.04f;
			_panelChat.AnchorRight = 0.96f;
			_panelChat.AnchorTop = 0.04f;
			_panelChat.AnchorBottom = 0.94f;
		}
		else
		{
			_panelChat.SetAnchorsPreset(Control.LayoutPreset.Center);
			_panelChat.OffsetLeft = -360;
			_panelChat.OffsetRight = 360;
			_panelChat.OffsetTop = -285;
			_panelChat.OffsetBottom = 285;
		}
		_panelChat.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.035f, 0.055f, 0.10f, 0.95f),
			BorderColor = new Color(0.22f, 0.80f, 1.0f, 0.80f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
			ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10
		});
		AddChild(_panelChat);

		var root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 7);
		_panelChat.AddChild(root);

		// 1. Cabecera
		var hdr = new HBoxContainer();
		hdr.AddThemeConstantOverride("separation", 6);
		root.AddChild(hdr);

		_lblYoHeader = new Label
		{
			Text = "CHAT SOCIAL · player_01",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ClipText = true
		};
		_lblYoHeader.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 15);
		_lblYoHeader.AddThemeColorOverride("font_color", new Color(0.36f, 0.92f, 1.0f));
		hdr.AddChild(_lblYoHeader);

		_btnCanalVoz = CrearBtn("🎙 PROX 3D", new Color(0.12f, 0.44f, 0.76f), _esMovil ? 36 : 30);
		_btnCanalVoz.Pressed += () => VozLiveManager.Instancia?.AlternarCanalVoz();
		hdr.AddChild(_btnCanalVoz);

		_btnMuteVoz = CrearBtn("🔊", new Color(0.16f, 0.46f, 0.36f), _esMovil ? 36 : 30);
		_btnMuteVoz.Pressed += () => VozLiveManager.Instancia?.AlternarSilenciarRecepcion();
		hdr.AddChild(_btnMuteVoz);

		_btnJugadores = CrearBtn("👥 JUGADORES", new Color(0.46f, 0.24f, 0.78f), _esMovil ? 36 : 30);
		_btnJugadores.Pressed += () =>
		{
			_viendoJugadores = !_viendoJugadores;
			_necesitaRefrescar = true;
		};
		hdr.AddChild(_btnJugadores);

		var btnCerrar = CrearBtn("✕", new Color(0.70f, 0.16f, 0.22f), _esMovil ? 36 : 30);
		btnCerrar.CustomMinimumSize = new Vector2(_esMovil ? 44 : 34, _esMovil ? 36 : 30);
		btnCerrar.Pressed += Cerrar;
		hdr.AddChild(btnCerrar);

		// 2. Pestañas de canales (Global, Proximidad, Privados)
		var scrollTabs = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(0, _esMovil ? 42 : 34),
			VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		root.AddChild(scrollTabs);

		_tabsBox = new HBoxContainer();
		_tabsBox.AddThemeConstantOverride("separation", 6);
		scrollTabs.AddChild(_tabsBox);

		// 2b. Barra informativa cuando estamos en un Chat Privado (participantes + invitar + salir)
		_barraPrivado = new HBoxContainer { Visible = false };
		_barraPrivado.AddThemeConstantOverride("separation", 6);
		root.AddChild(_barraPrivado);

		_lblMiembrosPrivado = new Label
		{
			Text = "Privado:",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			ClipText = true
		};
		_lblMiembrosPrivado.AddThemeFontSizeOverride("font_size", 12);
		_lblMiembrosPrivado.AddThemeColorOverride("font_color", new Color(0.88f, 0.72f, 1.0f));
		_barraPrivado.AddChild(_lblMiembrosPrivado);

		var btnInvitarMas = CrearBtn("➕ INVITAR OTRO", new Color(0.14f, 0.62f, 0.36f), 28);
		btnInvitarMas.Pressed += () =>
		{
			_viendoJugadores = true;
			_necesitaRefrescar = true;
		};
		_barraPrivado.AddChild(btnInvitarMas);

		var btnSalirPriv = CrearBtn("SALIR SALA", new Color(0.58f, 0.20f, 0.24f), 28);
		btnSalirPriv.Pressed += () =>
		{
			if (_salaActiva.StartsWith("priv_"))
			{
				ChatSocialManager.Instancia?.SalirChatPrivado(_salaActiva);
				_salaActiva = "global";
				_viendoJugadores = false;
				_necesitaRefrescar = true;
			}
		};
		_barraPrivado.AddChild(btnSalirPriv);

		// 3. Zona central: Mensajes o Lista de Jugadores/Invitaciones
		_scrollMsgs = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		root.AddChild(_scrollMsgs);

		_vboxMsgs = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_vboxMsgs.AddThemeConstantOverride("separation", 6);
		_scrollMsgs.AddChild(_vboxMsgs);

		_scrollJugadores = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false };
		root.AddChild(_scrollJugadores);

		_vboxJugadores = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_vboxJugadores.AddThemeConstantOverride("separation", 6);
		_scrollJugadores.AddChild(_vboxJugadores);

		// 4. Barra de texto + envío
		var filaInput = new HBoxContainer();
		filaInput.AddThemeConstantOverride("separation", 6);
		root.AddChild(filaInput);

		_txtMensaje = new LineEdit
		{
			PlaceholderText = "Escribe aquí (Enter para enviar)...",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, _esMovil ? 42 : 36),
			MaxLength = 900
		};
		_txtMensaje.TextSubmitted += _ => EnviarMensajeActual();
		filaInput.AddChild(_txtMensaje);

		_btnEnviar = CrearBtn("ENVIAR", new Color(0.10f, 0.56f, 0.88f), _esMovil ? 42 : 36);
		_btnEnviar.CustomMinimumSize = new Vector2(_esMovil ? 92 : 84, _esMovil ? 42 : 36);
		_btnEnviar.Pressed += EnviarMensajeActual;
		filaInput.AddChild(_btnEnviar);

		// 5. Barra multimedia (Nota Voz, Foto del Juego, Adjuntar archivo <= 25 MB)
		var filaMedia = new HBoxContainer();
		filaMedia.AddThemeConstantOverride("separation", 6);
		root.AddChild(filaMedia);

		_btnNotaVoz = CrearBtn("🎤 NOTA VOZ", new Color(0.12f, 0.54f, 0.32f), _esMovil ? 38 : 32);
		_btnNotaVoz.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		_btnNotaVoz.Pressed += AlternarGrabacionNotaVoz;
		filaMedia.AddChild(_btnNotaVoz);

		_btnCancelarNota = CrearBtn("✕ CANCELAR", new Color(0.62f, 0.16f, 0.20f), _esMovil ? 38 : 32);
		_btnCancelarNota.Visible = false;
		_btnCancelarNota.Pressed += () => VozLiveManager.Instancia?.CancelarGrabacionNotaVoz();
		filaMedia.AddChild(_btnCancelarNota);

		_btnFotoJuego = CrearBtn("📷 FOTO JUEGO", new Color(0.24f, 0.44f, 0.78f), _esMovil ? 38 : 32);
		_btnFotoJuego.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		_btnFotoJuego.Pressed += EnviarCapturaJuego;
		filaMedia.AddChild(_btnFotoJuego);

		_btnAdjuntar = CrearBtn("📎 ARCHIVO (≤25MB)", new Color(0.66f, 0.36f, 0.14f), _esMovil ? 38 : 32);
		_btnAdjuntar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		_btnAdjuntar.Pressed += AbrirSelectorArchivo;
		filaMedia.AddChild(_btnAdjuntar);

		_lblEstado = new Label
		{
			Text = "Listo · Máx 25 MB por archivo · Tus archivos se borran del VPS al salir del juego.",
			ClipText = true
		};
		_lblEstado.AddThemeFontSizeOverride("font_size", 11);
		_lblEstado.AddThemeColorOverride("font_color", new Color(0.68f, 0.80f, 0.90f));
		root.AddChild(_lblEstado);
	}

	private void ConstruirModalImagen()
	{
		_modalImagen = new PanelContainer
		{
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_modalImagen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_modalImagen.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.01f, 0.02f, 0.04f, 0.92f),
			ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 20, ContentMarginBottom = 20
		});
		AddChild(_modalImagen);

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 10);
		_modalImagen.AddChild(vb);

		var hb = new HBoxContainer();
		hb.AddThemeConstantOverride("separation", 8);
		vb.AddChild(hb);

		var sp = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		hb.AddChild(sp);

		var btnExt = CrearBtn("ABRIR EXTERNO", new Color(0.14f, 0.48f, 0.82f), 36);
		btnExt.Pressed += () =>
		{
			if (!string.IsNullOrEmpty(_imgModalRutaLocal)) OS.ShellOpen(_imgModalRutaLocal);
		};
		hb.AddChild(btnExt);

		var btnCerrarImg = CrearBtn("✕ CERRAR", new Color(0.72f, 0.18f, 0.22f), 36);
		btnCerrarImg.Pressed += () => _modalImagen.Visible = false;
		hb.AddChild(btnCerrarImg);

		_imgModalTex = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		vb.AddChild(_imgModalTex);
	}

	private void ConstruirFallbackFileDialog()
	{
		_fallbackFileDialog = new FileDialog
		{
			Title = "Seleccionar imagen, audio, video o documento (máx 25 MB)",
			FileMode = FileDialog.FileModeEnum.OpenFile,
			Access = FileDialog.AccessEnum.Filesystem,
			UseNativeDialog = true,
			MinSize = new Vector2I(560, 400)
		};
		_fallbackFileDialog.FileSelected += path =>
		{
			ChatSocialManager.Instancia?.SubirYEnviarArchivo(_salaActiva, path);
		};
		AddChild(_fallbackFileDialog);
	}

	private void ActualizarBotonesVozHeader()
	{
		var vm = VozLiveManager.Instancia;
		if (vm == null) return;
		if (_btnCanalVoz != null)
		{
			_btnCanalVoz.Text = vm.CanalGlobal ? "📡 GLOBAL" : "🎙 PROX 3D";
		}
		if (_btnMuteVoz != null)
		{
			_btnMuteVoz.Text = vm.SilenciarRecepcion ? "🔇" : "🔊";
		}
	}

	private void RefrescarTodo()
	{
		var cm = ChatSocialManager.Instancia;
		if (cm == null) return;

		_lblYoHeader.Text = $"CHAT · {cm.NombreOficial}  ({(cm.Conectado ? $"● {cm.JugadoresOnline.Count} en línea" : "conectando...")})";
		_btnJugadores.Text = _viendoJugadores ? "💬 VOLVER AL CHAT" : $"👥 JUGADORES ({cm.JugadoresOnline.Count})";

		// Validar si la sala privada activa todavía existe
		if (_salaActiva.StartsWith("priv_"))
		{
			bool existe = false;
			foreach (var r in cm.SalasPrivadas)
			{
				if (r.RoomId == _salaActiva) { existe = true; break; }
			}
			if (!existe) _salaActiva = "global";
		}

		// 1. Reconstruir pestañas de salas
		foreach (Node c in _tabsBox.GetChildren()) c.QueueFree();

		AgregarTabSala("global", "🌍 GLOBAL", cm.NoLeidosPorSala.GetValueOrDefault("global", 0), false);
		AgregarTabSala("proximity", "📍 PROXIMIDAD", cm.NoLeidosPorSala.GetValueOrDefault("proximity", 0), false);
		foreach (var pr in cm.SalasPrivadas)
		{
			AgregarTabSala(pr.RoomId, $"🔒 {pr.Title}", cm.NoLeidosPorSala.GetValueOrDefault(pr.RoomId, 0), true);
		}

		// 2. Barra de info de chat privado
		ChatSocialManager.ChatPrivateRoomInfo salaPrivActual = null;
		foreach (var pr in cm.SalasPrivadas)
		{
			if (pr.RoomId == _salaActiva) { salaPrivActual = pr; break; }
		}
		_barraPrivado.Visible = salaPrivActual != null;
		if (salaPrivActual != null)
		{
			var nombres = new List<string>();
			foreach (var mb in salaPrivActual.Members) nombres.Add(mb.Name);
			_lblMiembrosPrivado.Text = $"Privado ({nombres.Count}): {string.Join(", ", nombres)}";
		}

		// 3. Alternar vista mensajes vs jugadores/invitaciones
		_scrollMsgs.Visible = !_viendoJugadores;
		_scrollJugadores.Visible = _viendoJugadores;

		if (_viendoJugadores)
		{
			RefrescarListaJugadores(cm, salaPrivActual);
		}
		else
		{
			RefrescarMensajesSala(cm);
		}
	}

	private void AgregarTabSala(string rid, string titulo, int noLeidos, bool esPrivada)
	{
		bool sel = _salaActiva == rid && !_viendoJugadores;
		string txt = noLeidos > 0 ? $"{titulo} ({noLeidos})" : titulo;
		Color bg = sel
			? (esPrivada ? new Color(0.56f, 0.22f, 0.88f) : new Color(0.10f, 0.56f, 0.88f))
			: (noLeidos > 0 ? new Color(0.68f, 0.24f, 0.20f) : new Color(0.10f, 0.15f, 0.24f));
		var btn = CrearBtn(txt, bg, _esMovil ? 36 : 30);
		btn.Pressed += () =>
		{
			_salaActiva = rid;
			_viendoJugadores = false;
			ChatSocialManager.Instancia?.EstablecerEstadoUi(true, _salaActiva);
			_necesitaRefrescar = true;
			_scrollAlFinal = true;
		};
		_tabsBox.AddChild(btn);
	}

	private void RefrescarListaJugadores(ChatSocialManager cm, ChatSocialManager.ChatPrivateRoomInfo salaPrivActual)
	{
		foreach (Node c in _vboxJugadores.GetChildren()) c.QueueFree();

		var lblTip = new Label
		{
			Text = salaPrivActual != null
				? $"Elige un jugador para abrir chat privado o INVITARLO a '{salaPrivActual.Title}':"
				: "Jugadores conectados (toca 💬 PRIVADO para abrir un chat privado y luego invitar a más):",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		lblTip.AddThemeFontSizeOverride("font_size", 13);
		lblTip.AddThemeColorOverride("font_color", new Color(0.68f, 0.88f, 1.0f));
		_vboxJugadores.AddChild(lblTip);

		var miembrosEnPrivado = new HashSet<string>();
		if (salaPrivActual != null)
		{
			foreach (var m in salaPrivActual.Members) miembrosEnPrivado.Add(m.Sid);
		}

		int otros = 0;
		foreach (var p in cm.JugadoresOnline)
		{
			if (p.Sid == cm.SessionId) continue;
			otros++;

			var card = new PanelContainer();
			card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.07f, 0.11f, 0.18f, 0.92f),
				BorderColor = new Color(0.24f, 0.44f, 0.68f, 0.60f),
				BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
				ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6
			});
			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 8);
			card.AddChild(row);

			var lblP = new Label
			{
				Text = $"● {p.Name}",
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
			};
			lblP.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 14);
			lblP.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.0f));
			row.AddChild(lblP);

			string targetSid = p.Sid;
			var btnPriv = CrearBtn("💬 PRIVADO", new Color(0.46f, 0.22f, 0.78f), _esMovil ? 36 : 30);
			btnPriv.Pressed += () =>
			{
				cm.CrearChatPrivado(targetSid, nuevaSala =>
				{
					_salaActiva = nuevaSala.RoomId;
					_viendoJugadores = false;
					cm.EstablecerEstadoUi(true, _salaActiva);
					_necesitaRefrescar = true;
					_scrollAlFinal = true;
				});
			};
			row.AddChild(btnPriv);

			if (salaPrivActual != null && !miembrosEnPrivado.Contains(targetSid))
			{
				string ridCap = salaPrivActual.RoomId;
				var btnInv = CrearBtn("➕ INVITAR AQUÍ", new Color(0.12f, 0.60f, 0.34f), _esMovil ? 36 : 30);
				btnInv.Pressed += () =>
				{
					cm.InvitarAChatPrivado(ridCap, targetSid);
					_viendoJugadores = false;
					_necesitaRefrescar = true;
					_scrollAlFinal = true;
				};
				row.AddChild(btnInv);
			}

			_vboxJugadores.AddChild(card);
		}

		if (otros == 0)
		{
			var vacio = new Label
			{
				Text = "Aún no hay otros jugadores conectados en este momento.\nCuando otro jugador entre, aparecerá aquí automáticamente (player_02, etc.).",
				AutowrapMode = TextServer.AutowrapMode.WordSmart
			};
			vacio.AddThemeFontSizeOverride("font_size", 13);
			vacio.AddThemeColorOverride("font_color", new Color(0.68f, 0.76f, 0.86f));
			_vboxJugadores.AddChild(vacio);
		}
	}

	private void RefrescarMensajesSala(ChatSocialManager cm)
	{
		foreach (Node c in _vboxMsgs.GetChildren()) c.QueueFree();

		if (!cm.MensajesPorSala.TryGetValue(_salaActiva, out var msgs) || msgs.Count == 0)
		{
			var vacio = new Label
			{
				Text = _salaActiva == "proximity"
					? "Chat de Proximidad (<= 48m): ideal para conversar en calles, plazas, bares o antros."
					: (_salaActiva == "global"
						? "Chat Global conectado al VPS. Puedes enviar texto, notas de voz, fotos, videos y documentos (máx 25 MB)."
						: "Chat privado listo. Usa '➕ INVITAR OTRO' para agregar más jugadores a esta conversación."),
				AutowrapMode = TextServer.AutowrapMode.WordSmart
			};
			vacio.AddThemeFontSizeOverride("font_size", 13);
			vacio.AddThemeColorOverride("font_color", new Color(0.62f, 0.74f, 0.86f));
			_vboxMsgs.AddChild(vacio);
			return;
		}

		foreach (var m in msgs)
		{
			bool esMio = m.SenderSid == cm.SessionId;
			var burbuja = new PanelContainer();
			burbuja.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = m.System
					? new Color(0.18f, 0.14f, 0.06f, 0.72f)
					: (esMio ? new Color(0.08f, 0.22f, 0.36f, 0.88f) : new Color(0.08f, 0.10f, 0.16f, 0.88f)),
				BorderColor = m.System
					? new Color(1.0f, 0.76f, 0.26f, 0.55f)
					: (esMio ? new Color(0.26f, 0.82f, 1.0f, 0.55f) : new Color(0.32f, 0.40f, 0.54f, 0.45f)),
				BorderWidthLeft = 2,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
				ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 5, ContentMarginBottom = 5
			});
			var vb = new VBoxContainer();
			vb.AddThemeConstantOverride("separation", 4);
			burbuja.AddChild(vb);

			var lblHead = new Label
			{
				Text = m.System ? $"[{m.Time}] SISTEMA" : $"[{m.Time}] {m.SenderName}"
			};
			lblHead.AddThemeFontSizeOverride("font_size", 11);
			lblHead.AddThemeColorOverride("font_color", m.System
				? new Color(1.0f, 0.84f, 0.35f)
				: (esMio ? new Color(0.45f, 0.94f, 1.0f) : new Color(0.55f, 0.96f, 0.68f)));
			vb.AddChild(lblHead);

			if (!string.IsNullOrEmpty(m.Text))
			{
				var lblTxt = new Label
				{
					Text = m.Text,
					AutowrapMode = TextServer.AutowrapMode.WordSmart
				};
				lblTxt.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
				lblTxt.AddThemeColorOverride("font_color", new Color(0.96f, 0.98f, 1.0f));
				vb.AddChild(lblTxt);

				// Detectar enlaces http(s):// compartidos en el chat para verlos directo en Smart TV, navegador o reenviar por WhatsApp
				var mUrl = Regex.Match(m.Text, @"https?://[^\s<>""]+", RegexOptions.IgnoreCase);
				if (mUrl.Success)
				{
					string urlEncontrada = mUrl.Value.TrimEnd('.', ',', ';', ')', ']');
					var rowUrlAcc = new HBoxContainer();
					rowUrlAcc.AddThemeConstantOverride("separation", 6);
					vb.AddChild(rowUrlAcc);

					var btnTv = CrearBtn("📺 VER EN TV CASA #70", new Color(0.14f, 0.54f, 0.36f), _esMovil ? 32 : 26);
					btnTv.Pressed += async () =>
					{
						if (TvStreamingManager.Instancia != null)
						{
							OnEstadoChat("Sintonizando enlace en Smart TV Casa #70...");
							var (ok, msgTv) = await TvStreamingManager.Instancia.SintonizarCasa70Async("url", urlEncontrada);
							OnEstadoChat(ok ? $"📺 TV Casa #70: {msgTv}" : $"✖ {msgTv}");
						}
					};
					rowUrlAcc.AddChild(btnTv);

					var btnWeb = CrearBtn("🌐 ABRIR", new Color(0.18f, 0.44f, 0.72f), _esMovil ? 32 : 26);
					btnWeb.Pressed += () => OS.ShellOpen(urlEncontrada);
					rowUrlAcc.AddChild(btnWeb);

					var btnWa = CrearBtn("📱 WHATSAPP", new Color(0.10f, 0.56f, 0.28f), _esMovil ? 32 : 26);
					btnWa.Pressed += () => TvStreamingManager.Instancia?.CompartirEnWhatsApp($"Enlace de {m.SenderName}", urlEncontrada);
					rowUrlAcc.AddChild(btnWa);
				}
			}

			if (m.File != null)
			{
				ConstruirTarjetaAdjunto(vb, cm, m.File);
			}

			_vboxMsgs.AddChild(burbuja);
		}
	}

	private void ConstruirTarjetaAdjunto(VBoxContainer parent, ChatSocialManager cm, ChatSocialManager.ChatFileInfo file)
	{
		if (file.Deleted)
		{
			var lblDel = new Label { Text = $"🗑 Archivo '{file.Name}' eliminado (el jugador abandonó el juego)" };
			lblDel.AddThemeFontSizeOverride("font_size", 12);
			lblDel.AddThemeColorOverride("font_color", new Color(0.70f, 0.56f, 0.56f));
			parent.AddChild(lblDel);
			return;
		}

		string sizeStr = file.Size >= 1024 * 1024
			? $"{file.Size / (1024f * 1024f):F1} MB"
			: $"{Mathf.Max(1.0f, file.Size / 1024f):F0} KB";

		if (file.Kind == "image" || file.Kind == "video")
		{
			var tex = cm.ObtenerMiniaturaCache(file.FileId);
			if (tex != null)
			{
				var tr = new TextureRect
				{
					Texture = tex,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspect,
					CustomMinimumSize = new Vector2(220, 128)
				};
				parent.AddChild(tr);
			}
			else
			{
				cm.SolicitarMiniatura(file);
			}
		}

		string icono = file.Kind switch
		{
			"image" => "🖼 VER IMAGEN",
			"video" => "🎬 ABRIR VIDEO",
			"audio" => (cm.AudioReproduciendoFileId == file.FileId ? "⏹ DETENER AUDIO" : "▶ ESCUCHAR AUDIO"),
			_ => "📄 ABRIR DOCUMENTO"
		};
		Color colBtn = file.Kind switch
		{
			"image" => new Color(0.14f, 0.46f, 0.78f),
			"video" => new Color(0.58f, 0.24f, 0.78f),
			"audio" => new Color(0.12f, 0.56f, 0.34f),
			_ => new Color(0.24f, 0.38f, 0.56f)
		};

		var btnFile = CrearBtn($"{icono} · {file.Name} ({sizeStr})", colBtn, _esMovil ? 36 : 30);
		btnFile.ClipText = true;
		var fCap = file;
		btnFile.Pressed += () =>
		{
			cm.AbrirODescargarAdjunto(fCap, (imgTex, rutaLocal) =>
			{
				_imgModalTex.Texture = imgTex;
				_imgModalRutaLocal = rutaLocal;
				_modalImagen.Visible = true;
			});
		};
		parent.AddChild(btnFile);
	}

	private void EnviarMensajeActual()
	{
		if (_txtMensaje == null) return;
		string txt = _txtMensaje.Text.Trim();
		if (string.IsNullOrEmpty(txt)) return;
		_txtMensaje.Text = "";
		ChatSocialManager.Instancia?.EnviarTexto(_salaActiva, txt);
		_scrollAlFinal = true;
	}

	private void AlternarGrabacionNotaVoz()
	{
		var vm = VozLiveManager.Instancia;
		var cm = ChatSocialManager.Instancia;
		if (vm == null || cm == null) return;

		if (!vm.GrabandoNotaVoz)
		{
			if (!vm.IniciarGrabacionNotaVoz())
			{
				OnEstadoChat(vm.EstadoTexto);
			}
			else
			{
				OnEstadoChat("Grabando nota de voz... toca de nuevo para enviar.");
			}
		}
		else
		{
			byte[] wav = vm.DetenerGrabacionNotaVozWav();
			if (wav.Length > 44)
			{
				string fname = $"nota_voz_{DateTime.Now:HHmmss}.wav";
				cm.SubirYEnviarBytes(_salaActiva, wav, fname, "audio", "🎤 Nota de voz");
			}
			else
			{
				OnEstadoChat("Nota demasiado corta.");
			}
		}
	}

	private void EnviarCapturaJuego()
	{
		var cm = ChatSocialManager.Instancia;
		if (cm == null) return;

		bool estaba = _panelChat.Visible;
		_panelChat.Visible = false;
		RenderingServer.ForceDraw(false);
		try
		{
			var tex = GetViewport()?.GetTexture();
			var img = tex?.GetImage();
			if (img != null && !img.IsEmpty())
			{
				if (img.GetWidth() > 1280)
				{
					int newH = Mathf.Max(1, Mathf.RoundToInt(img.GetHeight() * (1280.0f / img.GetWidth())));
					img.Resize(1280, newH, Image.Interpolation.Bilinear);
				}
				byte[] jpg = img.SaveJpgToBuffer(0.84f);
				string fname = $"foto_maracay_{DateTime.Now:HHmmss}.jpg";
				cm.SubirYEnviarBytes(_salaActiva, jpg, fname, "image", "📷 Foto en vivo");
			}
		}
		catch (Exception ex)
		{
			OnEstadoChat($"Error capturando foto: {ex.Message}");
		}
		finally
		{
			_panelChat.Visible = estaba;
		}
	}

	private void AbrirSelectorArchivo()
	{
		string[] filters =
		{
			"*.png,*.jpg,*.jpeg,*.webp,*.mp4,*.webm,*.mov,*.mkv,*.mp3,*.wav,*.ogg,*.m4a,*.pdf,*.txt,*.docx,*.xlsx,*.zip ; Todos (Imágenes, Audio, Video, Docs)",
			"*.png,*.jpg,*.jpeg,*.webp ; Imágenes",
			"*.mp3,*.wav,*.ogg,*.m4a ; Audio",
			"*.mp4,*.webm,*.mov,*.mkv ; Videos",
			"*.pdf,*.txt,*.doc,*.docx,*.xls,*.xlsx,*.zip ; Documentos"
		};

		try
		{
			if (DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile))
			{
				var cb = Callable.From<bool, string[], int>((ok, paths, _) =>
				{
					if (ok && paths != null && paths.Length > 0 && !string.IsNullOrWhiteSpace(paths[0]))
					{
						ChatSocialManager.Instancia?.SubirYEnviarArchivo(_salaActiva, paths[0]);
					}
				});
				Error err = DisplayServer.FileDialogShow(
					"Adjuntar archivo (máx 25 MB)",
					"",
					"",
					false,
					DisplayServer.FileDialogMode.OpenFile,
					filters,
					cb);
				if (err == Error.Ok) return;
			}
		}
		catch { }

		if (_fallbackFileDialog != null)
		{
			_fallbackFileDialog.Filters = filters;
			_fallbackFileDialog.PopupCentered();
		}
	}

	private static Button CrearBtn(string texto, Color bg, int height)
	{
		var b = new Button
		{
			Text = texto,
			CustomMinimumSize = new Vector2(0, height),
			FocusMode = Control.FocusModeEnum.None
		};
		b.AddThemeFontSizeOverride("font_size", 12);
		var sb = new StyleBoxFlat
		{
			BgColor = bg,
			CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
			ContentMarginLeft = 8, ContentMarginRight = 8
		};
		b.AddThemeStyleboxOverride("normal", sb);
		b.AddThemeStyleboxOverride("hover", new StyleBoxFlat
		{
			BgColor = bg.Lightened(0.14f),
			CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
			ContentMarginLeft = 8, ContentMarginRight = 8
		});
		return b;
	}
}

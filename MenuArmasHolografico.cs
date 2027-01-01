using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Menú Holográfico Híbrido de Armas (port exacto de holographic_weapon_menu.gd de D:\o_s_s_vr):
/// - Vitrina Central Tipo Carrusel (arma activa en grande + vecinas en perspectiva + ◄ / ►).
/// - Barra Inferior de Acceso Directo a las 15 armas de Sector 5 (2 filas centradas, 1 solo toque directo).
/// - Flota delante del jugador con inercia 3D (_swayOffset) igual que el mapa grande y sin bloquear movimiento/cámara.
/// - Ripples dorados al tocar cada botón y cero doble toque por emulación mouse-from-touch en Android.
/// </summary>
public partial class MenuArmasHolografico : Control
{
	private static readonly Color ColWhiteNeon = new Color(0.97f, 0.98f, 1.00f, 0.96f);
	private static readonly Color ColWhiteBright = new Color(1.00f, 1.00f, 1.00f, 1.00f);
	private static readonly Color ColGoldMilitary = new Color(1.00f, 0.88f, 0.18f, 0.98f);
	private static readonly Color ColSilver = new Color(0.76f, 0.80f, 0.86f, 0.88f);
	private static readonly Color ColSilverDim = new Color(0.55f, 0.60f, 0.68f, 0.42f);
	private static readonly Color ColGlassBg = new Color(0.02f, 0.03f, 0.06f, 0.34f);
	private static readonly Color ColGlassCard = new Color(0.04f, 0.06f, 0.10f, 0.56f);
	private static readonly Color ColGlassActive = new Color(0.12f, 0.11f, 0.04f, 0.68f);

	private static readonly Vector2 PanelBaseSize = new Vector2(724.0f, 504.0f);
	private const int WeaponCount = 19;

	private readonly struct WeaponSpec
	{
		public readonly int Idx;
		public readonly string Short;
		public readonly string Title;
		public readonly string Sub;
		public readonly string Tag;

		public WeaponSpec(int idx, string s, string title, string sub, string tag)
		{
			Idx = idx;
			Short = s;
			Title = title;
			Sub = sub;
			Tag = tag;
		}
	}

	private static readonly WeaponSpec[] Specs =
	{
		new(0,  "M16A2",     "RIFLE DE ASALTO M16A2",          "CAL. 5.56x45mm NATO  //  AUTOMÁTICO",      "ASALTO"),
		new(1,  "DUAL .50",  "PISTOLAS DUALES DESERT EAGLE",   "CAL. .50 ACTION EXPRESS  //  AKIMBO",       "AKIMBO"),
		new(2,  "DUAL SMG",  "SUBFUSILES DUALES TÁCTICOS",     "CADENCIA ALTA  //  FUEGO DUAL AUTOMÁTICO",  "SUBFUSIL"),
		new(3,  "SNIPER .50","FRANCOTIRADOR ANTIMATERIAL .50", "CAL. 12.7x99mm  //  ÓPTICA LARGO ALCANCE",  "PRECISIÓN"),
		new(4,  "MINIGUN",   "MINIGUN ROTATORIA M134 VULCAN",  "6 CAÑONES  //  ~1100 RPM SUPRESIÓN",        "PESADA"),
		new(5,  "FLAMER",    "LANZALLAMAS TÁCTICO M2",         "COMBUSTIÓN PRESURIZADA  //  ALCANCE 14m",   "TÉRMICA"),
		new(6,  "SIERRA",    "MOTOSIERRA INDUSTRIAL CYBER",    "HOJA DENTADA  //  DEMOLICIÓN Y MELEE",     "CORTE"),
		new(7,  "TWIN DShK", "BAZUCA DOBLE TWIN DShK 12.7",    "DOBLE CAÑÓN PESADO  //  ANTI-BLINDAJE",     "ARTILLERÍA"),
		new(8,  "GANCHO",    "PISTOLA DE GANCHO TÁCTICA",      "ARPÓN DE TRACCIÓN AÉREA  //  ALCANCE 95m",  "MOVILIDAD"),
		new(9,  "RPG-7",     "LANZACOHETES ANTITANQUE RPG-7",  "OJIVA EXPLOSIVA HEAT  //  DEMOLICIÓN",      "ANTITANQUE"),
		new(10, "ATGM",      "MISIL GUIADO ATGM JAVELIN",      "ATAQUE SUPERIOR  //  FIJACIÓN DE BLANCO",   "MISIL"),
		new(11, "C-4",       "CARGA EXPLOSIVA PLÁSTICA C-4",   "ADHESIVA REMOTA  //  PAREDES Y SUELO",      "DEMOLICIÓN"),
		new(12, "M67",       "GRANADA DE FRAGMENTACIÓN M67",   "ESPOLETA TÁCTICA  //  ONDAS DE CHOQUE",     "EXPLOSIVO"),
		new(13, "RKG-3",     "GRANADA ANTITANQUE RKG-3 EM",    "CARGA HUECA DIRIGIDA  //  CONTRA BLINDADOS","AT-CARGA"),
		new(14, "SATÉLITE",  "DESIGNADOR ORBITAL SATÉLITE",    "MODO GENERAL TÁCTICO  //  ATAQUE ORBITAL",  "ORBITAL"),
		new(15, "M18 HUMO",  "GRANADA DE HUMO TÁCTICO M18",    "PANTALLA ESPESA 15m  //  26s COBERTURA",    "TÁCTICA"),
		new(16, "REVÓLVER",  "REVÓLVER MAGNUM .44",            "CAL. .44 MAGNUM  //  TAMBOR 6 TIROS",       "MAGNUM"),
		new(17, "CUCHILLO",  "CUCHILLO TÁCTICO DE COMBATE",    "ACERO FORJADO  //  COMBO RÁPIDO 3 TAJOS",   "MELEE"),
		new(18, "PALANCA",   "PALANCA INDUSTRIAL CROWBAR",     "ACERO PESADO  //  BREACHER Y DEMOLICIÓN",   "CONTUNDENTE"),
	};

	public static void ObtenerResumenArma(int wIdx, out string corto, out string titulo, out string tag)
	{
		int i = Mathf.PosMod(wIdx, Specs.Length);
		var sp = Specs[i];
		corto = sp.Short;
		titulo = sp.Title;
		tag = sp.Tag;
	}

	public static string ObtenerTeclaArma(int wIdx) => "G / F6";

	private Jugador _jugador;
	private bool _esMovil;

	public bool EstaAbierto { get; private set; } = false;

	private Control _menuPanel;
	private Control _menuCanvas;
	private Control _rippleOverlay;

	private Button _btnPrev;
	private Button _btnCardLeft;
	private Button _btnCardCenter;
	private Button _btnCardRight;
	private Button _btnNext;
	private Button _btnClose;
	private Button _btnShopMedkit;
	private Button _btnShopDrink;
	private Button _btnShopHpMax;
	private Button _btnShopEnMax;
	private Button _btnArmSil;
	private Button _btnArmMag;
	private Button _btnArmOpt;
	private Button _btnArmCmp;
	private Button _btnArmSkin;
	private readonly List<Button> _slotButtons = new();
	private readonly List<(Button Btn, Action Act)> _hitActions = new();

	private Vector2 _swayOffset = Vector2.Zero;
	private float _prevYaw = 0.0f;
	private float _prevPitch = 0.0f;
	private bool _hasPrevOrient = false;

	private float _carouselSlide = 0.0f;
	private double _redrawAccum = 0.0;
	private Vector2 _lastVpSize = Vector2.Zero;
	private float _lastPcScale = -1.0f;
	private float _panelScale = 1.0f;
	private int _lastEquippedIdx = -1;

	private sealed class RippleInfo
	{
		public Vector2 Pos;
		public float Time;
		public float Duration = 0.42f;
	}
	private readonly List<RippleInfo> _ripples = new();

	public void Inicializar(Jugador jugador)
	{
		_jugador = jugador;
		Name = "MenuArmasHolografico";
		MouseFilter = MouseFilterEnum.Ignore;
		ZIndex = 45;

		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();

		ConstruirUi();
		ConstruirRippleOverlay();
		SincronizarLayout();
		EstablecerAbierto(false);
	}

	public void SincronizarModoMovil(bool movil)
	{
		bool cambio = _esMovil != movil;
		_esMovil = movil;
		var filter = _esMovil ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
		foreach (var entry in _hitActions)
		{
			if (entry.Btn != null && GodotObject.IsInstanceValid(entry.Btn))
			{
				entry.Btn.MouseFilter = filter;
			}
		}
		if (cambio)
		{
			_lastVpSize = Vector2.Zero;
			SincronizarLayout();
		}
	}

	public void AlternarMenu() => EstablecerAbierto(!EstaAbierto);

	public void EstablecerAbierto(bool abierto)
	{
		if (abierto && _jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			if (_jugador.EnVehiculo || _jugador.EstaMuerto || _jugador.EnModoGeneral)
			{
				abierto = false;
			}
		}

		bool cambioEstado = EstaAbierto != abierto;
		EstaAbierto = abierto;
		if (_menuPanel != null)
		{
			_menuPanel.Visible = EstaAbierto;
			if (EstaAbierto)
			{
				_swayOffset = Vector2.Zero;
				_hasPrevOrient = false;
				_carouselSlide = 0.0f;
				_lastVpSize = Vector2.Zero;
				SincronizarLayout();
				ActualizarPosicionPanel();
				_menuCanvas?.QueueRedraw();
			}
		}

		if (!_esMovil && cambioEstado)
		{
			if (EstaAbierto)
			{
				Input.MouseMode = Input.MouseModeEnum.Visible;
			}
			else if (_jugador != null && GodotObject.IsInstanceValid(_jugador) &&
					 !_jugador.EstaMuerto && !_jugador.ChatAbierto && !_jugador.EnModoGeneral &&
					 !_jugador.EnInspectorSandbox && !_jugador.MenuMochilaAbierto)
			{
				Input.MouseMode = Input.MouseModeEnum.Captured;
			}
		}
	}

	public void NotificarCambioArma()
	{
		if (EstaAbierto)
		{
			_menuCanvas?.QueueRedraw();
		}
	}

	public bool PuntoEnPanel(Vector2 posGlobal)
	{
		if (!EstaAbierto || _menuPanel == null || !_menuPanel.Visible) return false;
		return _menuPanel.GetGlobalRect().HasPoint(posGlobal);
	}

	public bool IntentarPulsarEnPunto(Vector2 posGlobal)
	{
		if (!EstaAbierto || _menuPanel == null || !_menuPanel.Visible) return false;
		// Recorrer en orden inverso por prioridad de elementos superiores (ej. cerrar antes que marco)
		for (int i = _hitActions.Count - 1; i >= 0; i--)
		{
			var (btn, act) = _hitActions[i];
			if (btn == null || !GodotObject.IsInstanceValid(btn)) continue;
			if (btn.GetGlobalRect().HasPoint(posGlobal))
			{
				GenerarRipple(btn.GetGlobalRect().GetCenter());
				act?.Invoke();
				return true;
			}
		}
		return PuntoEnPanel(posGlobal);
	}

	private void ConstruirUi()
	{
		_menuPanel = new Control
		{
			Name = "FloatingWeaponArsenalPanel",
			Size = PanelBaseSize,
			MouseFilter = MouseFilterEnum.Ignore
		};
		AddChild(_menuPanel);

		_menuCanvas = new Control
		{
			Name = "ArsenalHologramCanvas",
			Position = Vector2.Zero,
			Size = PanelBaseSize,
			ClipContents = false,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_menuCanvas.Draw += DibujarArsenal;
		_menuPanel.AddChild(_menuCanvas);

		_btnPrev = CrearHitButton("BtnCarouselPrev", new Rect2(8.0f, 56.0f, 46.0f, 152.0f), () => PasoCarrusel(-1));
		_btnCardLeft = CrearHitButton("BtnCarouselLeftCard", new Rect2(60.0f, 62.0f, 142.0f, 140.0f), () => PasoCarrusel(-1));
		_btnCardCenter = CrearHitButton("BtnCarouselCenterCard", new Rect2(210.0f, 38.0f, 304.0f, 190.0f), AlPulsarCentro);
		_btnCardRight = CrearHitButton("BtnCarouselRightCard", new Rect2(522.0f, 62.0f, 142.0f, 140.0f), () => PasoCarrusel(1));
		_btnNext = CrearHitButton("BtnCarouselNext", new Rect2(670.0f, 56.0f, 46.0f, 152.0f), () => PasoCarrusel(1));

		_slotButtons.Clear();
		for (int i = 0; i < WeaponCount; i++)
		{
			int idxCopia = i;
			var sb = CrearHitButton($"BtnWeaponSlot_{i}", ObtenerRectSlot(i), () => SeleccionarArmaDirecta(idxCopia));
			_slotButtons.Add(sb);
		}

		// Barra inferior de Tienda & Mejoras ($) dentro del mismo menú [F6] (0 teclas extra!)
		_btnShopMedkit = CrearHitButton("BtnShopMedkit", ObtenerRectShop(0), () =>
		{
			if (_jugador == null) return;
			_jugador.ComprarBotiquinEnTienda(out string msg);
			MostrarAvisoShop(msg);
			_menuCanvas?.QueueRedraw();
		});
		_btnShopDrink = CrearHitButton("BtnShopDrink", ObtenerRectShop(1), () =>
		{
			if (_jugador == null) return;
			_jugador.ComprarBebidaEnergiaEnTienda(out string msg);
			MostrarAvisoShop(msg);
			_menuCanvas?.QueueRedraw();
		});
		_btnShopHpMax = CrearHitButton("BtnShopHpMax", ObtenerRectShop(2), () =>
		{
			if (_jugador == null) return;
			if (Sector5SaveManager.ComprarMejoraSalud(out string msg))
			{
				_jugador.AplicarMejorasEstadisticasGuardadas();
			}
			MostrarAvisoShop(msg);
			_menuCanvas?.QueueRedraw();
		});
		_btnShopEnMax = CrearHitButton("BtnShopEnMax", ObtenerRectShop(3), () =>
		{
			if (_jugador == null) return;
			if (Sector5SaveManager.ComprarMejoraEnergia(out string msg))
			{
				_jugador.AplicarMejorasEstadisticasGuardadas();
			}
			MostrarAvisoShop(msg);
			_menuCanvas?.QueueRedraw();
		});

		// Barra de Armería Rápida (Silenciador, Cargador Ext., Mira+Láser, Compensador, Skin) en el menú [F6]
		_btnArmSil = CrearHitButton("BtnArmSil", ObtenerRectArmeria(0), () => AccionAccesorioEnF6(Sector5SaveManager.TipoAccesorioArma.Silenciador));
		_btnArmMag = CrearHitButton("BtnArmMag", ObtenerRectArmeria(1), () => AccionAccesorioEnF6(Sector5SaveManager.TipoAccesorioArma.CargadorExt));
		_btnArmOpt = CrearHitButton("BtnArmOpt", ObtenerRectArmeria(2), () => AccionAccesorioEnF6(Sector5SaveManager.TipoAccesorioArma.MiraLaser));
		_btnArmCmp = CrearHitButton("BtnArmCmp", ObtenerRectArmeria(3), () => AccionAccesorioEnF6(Sector5SaveManager.TipoAccesorioArma.Compensador));
		_btnArmSkin = CrearHitButton("BtnArmSkin", ObtenerRectArmeria(4), CiclarSkinEnF6);

		// Cerrar en esquina superior IZQUIERDA (alejado de BINOC/CLIMA/FIGHT/ARMAS en móvil y con prioridad máxima)
		_btnClose = CrearHitButton("BtnArsenalClose", new Rect2(6.0f, 2.0f, 84.0f, 28.0f), () => EstablecerAbierto(false));
	}

	private int ObtenerArmaObjetivoArmeriaF6()
	{
		if (_jugador != null && GodotObject.IsInstanceValid(_jugador) && _jugador.EnModoKatanaFight) return 19;
		return ObtenerArmaActiva();
	}

	private void AccionAccesorioEnF6(Sector5SaveManager.TipoAccesorioArma tipo)
	{
		int w = ObtenerArmaObjetivoArmeriaF6();
		bool admite = tipo switch
		{
			Sector5SaveManager.TipoAccesorioArma.Silenciador => Sector5SaveManager.ArmaAdmiteSilenciador(w),
			Sector5SaveManager.TipoAccesorioArma.CargadorExt => Sector5SaveManager.ArmaAdmiteCargadorExt(w),
			Sector5SaveManager.TipoAccesorioArma.MiraLaser => Sector5SaveManager.ArmaAdmiteMiraLaser(w),
			_ => Sector5SaveManager.ArmaAdmiteCompensador(w),
		};
		if (!admite)
		{
			MostrarAvisoShop("Este accesorio no aplica al arma seleccionada");
			return;
		}
		if (Sector5SaveManager.ComprarOAlternarAccesorio(w, tipo, out string msg))
		{
			_jugador?.RefrescarAccesoriosArmasEnVivo();
		}
		MostrarAvisoShop(msg);
		_menuCanvas?.QueueRedraw();
	}

	private void CiclarSkinEnF6()
	{
		int w = ObtenerArmaObjetivoArmeriaF6();
		if (w == 19)
		{
			int nextE = Mathf.PosMod(Sector5SaveManager.ObtenerConfigArma(19).KatanaEstelaIdx + 1, Sector5SaveManager.EstelasKatana.Length);
			if (Sector5SaveManager.ComprarOEquiparEstelaKatana(nextE, out string msgE))
				_jugador?.RefrescarAccesoriosArmasEnVivo();
			MostrarAvisoShop(msgE);
			_menuCanvas?.QueueRedraw();
			return;
		}
		int nextS = Mathf.PosMod(Sector5SaveManager.ObtenerConfigArma(w).SkinIdx + 1, Sector5SaveManager.SkinsArma.Length);
		if (Sector5SaveManager.ComprarOEquiparSkinArma(w, nextS, out string msg))
		{
			_jugador?.RefrescarAccesoriosArmasEnVivo();
		}
		MostrarAvisoShop(msg);
		_menuCanvas?.QueueRedraw();
	}

	private static Rect2 ObtenerRectArmeria(int idx)
	{
		const float w = 136.0f;
		const float h = 34.0f;
		const float gap = 6.0f;
		float totalW = 5.0f * w + 4.0f * gap;
		float startX = (PanelBaseSize.X - totalW) * 0.5f;
		return new Rect2(startX + idx * (w + gap), 464.0f, w, h);
	}

	private string _ultimoAvisoShop = "";
	private float _timerAvisoShop = 0.0f;

	private void MostrarAvisoShop(string msg)
	{
		_ultimoAvisoShop = msg ?? "";
		_timerAvisoShop = 3.2f;
		_menuCanvas?.QueueRedraw();
	}

	private static Rect2 ObtenerRectShop(int idx)
	{
		const float w = 172.0f;
		const float h = 36.0f;
		const float gap = 6.0f;
		float totalW = 4.0f * w + 3.0f * gap;
		float startX = (PanelBaseSize.X - totalW) * 0.5f;
		return new Rect2(startX + idx * (w + gap), 422.0f, w, h);
	}

	private Button CrearHitButton(string bname, Rect2 rect, Action alPulsar)
	{
		var b = new Button
		{
			Name = bname,
			Flat = true,
			Text = "",
			FocusMode = FocusModeEnum.None,
			MouseFilter = _esMovil ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop,
			MouseDefaultCursorShape = CursorShape.PointingHand,
			Position = rect.Position,
			Size = rect.Size
		};
		var empty = new StyleBoxEmpty();
		b.AddThemeStyleboxOverride("normal", empty);
		b.AddThemeStyleboxOverride("hover", empty);
		b.AddThemeStyleboxOverride("pressed", empty);
		b.AddThemeStyleboxOverride("focus", empty);
		b.AddThemeStyleboxOverride("disabled", empty);
		b.MouseEntered += () => { if (!_esMovil) _menuCanvas?.QueueRedraw(); };
		b.MouseExited += () => { if (!_esMovil) _menuCanvas?.QueueRedraw(); };
		b.ButtonDown += () =>
		{
			if (!_esMovil) GenerarRipple(b.GetGlobalRect().GetCenter());
		};
		b.Pressed += () =>
		{
			if (!_esMovil) alPulsar?.Invoke();
		};
		_menuPanel.AddChild(b);
		_hitActions.Add((b, alPulsar));
		return b;
	}

	private static Rect2 ObtenerRectSlot(int idx)
	{
		const float slotH = 82.0f;
		if (idx < 10)
		{
			// Fila 1: 10 slots (0..9) -> ancho total = 10*67.5 + 9*4.0 = 711 px
			const float slotW = 67.5f;
			const float gap = 4.0f;
			float totalW = 10.0f * slotW + 9.0f * gap;
			float startX = (PanelBaseSize.X - totalW) * 0.5f;
			return new Rect2(startX + idx * (slotW + gap), 242.0f, slotW, slotH);
		}
		else
		{
			// Fila 2: 9 slots (10..18) -> ancho total = 9*75.0 + 8*4.5 = 711 px
			const float slotW = 75.0f;
			const float gap = 4.5f;
			int col = idx - 10;
			float totalW = 9.0f * slotW + 8.0f * gap;
			float startX = (PanelBaseSize.X - totalW) * 0.5f;
			return new Rect2(startX + col * (slotW + gap), 330.0f, slotW, slotH);
		}
	}

	private void ConstruirRippleOverlay()
	{
		_rippleOverlay = new Control
		{
			Name = "WeaponMenuTouchesOverlay",
			MouseFilter = MouseFilterEnum.Ignore,
			ZIndex = 210
		};
		_rippleOverlay.Draw += DibujarRipples;
		AddChild(_rippleOverlay);
	}

	private void GenerarRipple(Vector2 pos)
	{
		_ripples.Add(new RippleInfo { Pos = pos, Time = 0.0f, Duration = 0.42f });
		_rippleOverlay?.QueueRedraw();
	}

	private void DibujarRipples()
	{
		if (_rippleOverlay == null || _ripples.Count == 0) return;
		foreach (var r in _ripples)
		{
			float t = Mathf.Clamp(r.Time / Mathf.Max(r.Duration, 0.01f), 0.0f, 1.0f);
			float easeT = 1.0f - Mathf.Pow(1.0f - t, 2.4f);
			float alpha = 1.0f - t;
			float rScale = Mathf.Clamp(_panelScale, 1.0f, 2.2f);
			_rippleOverlay.DrawCircle(r.Pos, Mathf.Lerp(10.0f, 24.0f, easeT) * rScale, new Color(1.0f, 0.88f, 0.20f, 0.38f * alpha));
			_rippleOverlay.DrawArc(r.Pos, Mathf.Lerp(10.0f, 36.0f, easeT) * rScale, 0.0f, Mathf.Tau, 32, new Color(1.0f, 0.95f, 0.55f, 0.92f * alpha), 2.0f * rScale);
		}
	}

	private int ObtenerArmaActiva()
	{
		if (_jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			return Mathf.Clamp(_jugador.ArmaActualIndex, 0, WeaponCount - 1);
		}
		return 0;
	}

	private void PasoCarrusel(int dir)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;
		int cur = ObtenerArmaActiva();
		int nextIdx = cur;
		for (int i = 1; i <= WeaponCount; i++)
		{
			int cand = Mathf.PosMod(cur + dir * i, WeaponCount);
			if (_jugador.EsArmaPermitidaEnMision((Jugador.ArmaTipo)cand))
			{
				nextIdx = cand;
				break;
			}
		}
		_carouselSlide = dir;
		_jugador.SeleccionarArmaPorIndiceMovil(nextIdx);
		_menuCanvas?.QueueRedraw();
	}

	private void SeleccionarArmaDirecta(int targetIdx)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;
		if (!_jugador.EsArmaPermitidaEnMision((Jugador.ArmaTipo)targetIdx)) return;
		if (_jugador.EnMundoAbiertoEconomia && !_jugador.ModoSandbox && !Sector5SaveManager.PoseeArmaEnOpen(targetIdx))
		{
			if (!Sector5SaveManager.ComprarArmaEnOpen(targetIdx, out string msg))
			{
				MostrarAvisoShop(msg);
				return;
			}
			MostrarAvisoShop(msg);
		}
		int cur = ObtenerArmaActiva();
		if (targetIdx != cur)
		{
			_carouselSlide = targetIdx > cur ? 1.0f : -1.0f;
		}
		// SIEMPRE equipar (incluso si ya era el slot activo tras salir a Casual/Fight/Samurai!)
		_jugador.SeleccionarArmaPorIndiceMovil(targetIdx);
		_menuCanvas?.QueueRedraw();
		EstablecerAbierto(false);
	}

	private void AlPulsarCentro()
	{
		if (_jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			int cur = ObtenerArmaActiva();
			if (_jugador.EsArmaPermitidaEnMision((Jugador.ArmaTipo)cur))
			{
				if (_jugador.EnMundoAbiertoEconomia && !_jugador.ModoSandbox && !Sector5SaveManager.PoseeArmaEnOpen(cur))
				{
					if (!Sector5SaveManager.ComprarArmaEnOpen(cur, out string msg))
					{
						MostrarAvisoShop(msg);
						return;
					}
					MostrarAvisoShop(msg);
				}
				_jugador.SeleccionarArmaPorIndiceMovil(cur);
			}
		}
		EstablecerAbierto(false);
	}

	private void SincronizarLayout()
	{
		Vector2 vp = GetViewportRect().Size;
		if (vp.X <= 0.0f || vp.Y <= 0.0f) vp = new Vector2(1280.0f, 720.0f);
		float escPc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		if (vp == _lastVpSize && Mathf.Abs(escPc - _lastPcScale) < 0.005f) return;
		_lastVpSize = vp;
		_lastPcScale = escPc;
		Position = Vector2.Zero;
		Size = vp;

		// En PC aprovechar gran parte de la pantalla manteniendo proporción 1:1 incluso en framebuffer escalado (960x500); en móvil conservar proporción táctil
		float uiScale = _esMovil ? Mathf.Clamp(vp.Y / 720.0f, 1.0f, 2.25f) : escPc;
		float availW = _esMovil
			? Mathf.Max(360.0f, vp.X - 360.0f * uiScale)
			: Mathf.Max(300.0f, vp.X - 88.0f * escPc);
		float availH = _esMovil
			? Mathf.Max(260.0f, vp.Y - 140.0f * uiScale)
			: Mathf.Max(220.0f, vp.Y - 118.0f * escPc);
		float maxScale = _esMovil ? (1.18f * uiScale) : Mathf.Max(0.45f, 1.72f * escPc);
		_panelScale = Mathf.Clamp(Mathf.Min(availW / PanelBaseSize.X, availH / PanelBaseSize.Y), _esMovil ? 0.72f : 0.42f, maxScale);

		if (_menuPanel != null)
		{
			_menuPanel.Size = PanelBaseSize;
			_menuPanel.Scale = new Vector2(_panelScale, _panelScale);
		}
		if (_rippleOverlay != null)
		{
			_rippleOverlay.Position = Vector2.Zero;
			_rippleOverlay.Size = vp;
		}
		ActualizarPosicionPanel();
	}

	private void ActualizarPosicionPanel()
	{
		if (_menuPanel == null) return;
		Vector2 vp = _lastVpSize.X > 0.0f ? _lastVpSize : new Vector2(1280.0f, 720.0f);
		float uiScale = _esMovil ? Mathf.Clamp(vp.Y / 720.0f, 1.0f, 2.25f) : GestorGraficosMaracay.FactorEscalaUiPc;
		Vector2 visualSz = PanelBaseSize * _panelScale;
		float centroCorredorX = (vp.X - visualSz.X) * 0.5f;
		float baseY = _esMovil
			? (vp.Y - visualSz.Y) * 0.5f + 28.0f * uiScale
			: (vp.Y - visualSz.Y) * 0.5f + 8.0f * uiScale;
		float topMin = _esMovil
			? 114.0f * uiScale
			: 64.0f * uiScale;
		float maxY = Mathf.Max(topMin, vp.Y - visualSz.Y - 18.0f * uiScale);
		Vector2 basePos = new Vector2(centroCorredorX, Mathf.Clamp(baseY, topMin, maxY));
		_menuPanel.Position = basePos + (_esMovil ? _swayOffset : (_swayOffset * 0.25f * uiScale));
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		SincronizarLayout();

		if (_ripples.Count > 0)
		{
			for (int i = _ripples.Count - 1; i >= 0; i--)
			{
				_ripples[i].Time += dt;
				if (_ripples[i].Time >= _ripples[i].Duration)
				{
					_ripples.RemoveAt(i);
				}
			}
			_rippleOverlay?.QueueRedraw();
		}

		if (!EstaAbierto || _menuPanel == null || !_menuPanel.Visible) return;

		if (_jugador != null && GodotObject.IsInstanceValid(_jugador) &&
			(_jugador.EnVehiculo || _jugador.EstaMuerto || _jugador.EnModoGeneral))
		{
			EstablecerAbierto(false);
			return;
		}

		ActualizarInerciaFlotante(dt);
		ActualizarPosicionPanel();
		if (_timerAvisoShop > 0.0f)
		{
			_timerAvisoShop = Mathf.Max(0.0f, _timerAvisoShop - dt);
		}

		if (Mathf.Abs(_carouselSlide) > 0.005f)
		{
			_carouselSlide = Mathf.Lerp(_carouselSlide, 0.0f, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
		}
		else
		{
			_carouselSlide = 0.0f;
		}

		int curW = ObtenerArmaActiva();
		_redrawAccum += delta;
		if (curW != _lastEquippedIdx || Mathf.Abs(_carouselSlide) > 0.01f || _redrawAccum >= 0.08)
		{
			_lastEquippedIdx = curW;
			_redrawAccum = 0.0;
			_menuCanvas?.QueueRedraw();
		}
	}

	private void ActualizarInerciaFlotante(float dt)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;
		var vp = GetViewport();
		Camera3D cam = vp?.GetCamera3D();
		float yaw = _jugador.Rotation.Y;
		float pitch = cam != null ? cam.GlobalRotation.X : 0.0f;

		if (!_hasPrevOrient)
		{
			_prevYaw = yaw;
			_prevPitch = pitch;
			_hasPrevOrient = true;
		}
		else
		{
			float dyaw = Mathf.Wrap(yaw - _prevYaw, -Mathf.Pi, Mathf.Pi);
			float dpitch = pitch - _prevPitch;
			_prevYaw = yaw;
			_prevPitch = pitch;
			_swayOffset.X = Mathf.Clamp(_swayOffset.X + dyaw * 68.0f, -22.0f, 22.0f);
			_swayOffset.Y = Mathf.Clamp(_swayOffset.Y - dpitch * 54.0f, -16.0f, 16.0f);
		}

		float bobY = Mathf.Sin((float)Time.GetTicksMsec() * 0.005f) * (_jugador.Velocity.Length() > 0.5f ? 2.8f : 0.9f);
		float decay = Mathf.Clamp(1.0f - Mathf.Exp(-9.0f * dt), 0.0f, 1.0f);
		_swayOffset = _swayOffset.Lerp(new Vector2(0.0f, bobY), decay);
	}

	private void DibujarArsenal()
	{
		if (_menuCanvas == null) return;
		Font font = ThemeDB.FallbackFont;
		if (font == null) return;

		Vector2 sz = PanelBaseSize;
		int curIdx = ObtenerArmaActiva();
		int prevIdx = Mathf.PosMod(curIdx - 1, WeaponCount);
		int nextIdx = Mathf.PosMod(curIdx + 1, WeaponCount);
		float slidePx = _carouselSlide * 26.0f;

		// 1. Marco holográfico general ultra-transparente
		var outerRect = new Rect2(Vector2.Zero, sz);
		_menuCanvas.DrawRect(outerRect, ColGlassBg, true);
		DibujarBrackets(_menuCanvas, outerRect, 18.0f, ColWhiteNeon, 1.8f);
		_menuCanvas.DrawLine(new Vector2(14.0f, 32.0f), new Vector2(sz.X - 14.0f, 32.0f), new Color(0.95f, 0.98f, 1.0f, 0.22f), 1.0f);

		// Encabezado superior: botón [ X CERRAR ] a la izquierda + Saldo ($) y Deuda a la derecha
		var closeR = new Rect2(8.0f, 3.0f, 80.0f, 25.0f);
		_menuCanvas.DrawRect(closeR, new Color(0.58f, 0.10f, 0.12f, 0.78f), true);
		_menuCanvas.DrawRect(closeR, ColGoldMilitary, false, 1.4f);
		_menuCanvas.DrawString(font, new Vector2(16.0f, 20.0f), "[ X ] CERRAR", HorizontalAlignment.Left, -1, 10, ColWhiteBright);

		string saldoHdr = Sector5SaveManager.EsModoAdmin
			? $"👑 ADMIN (TODO LIBERADO)  //  SALDO: ${Sector5SaveManager.Dolares:N0}"
			: (Sector5SaveManager.TieneDeudaHospital
				? $"SALDO: ${Sector5SaveManager.Dolares:N0}  |  🏥 DEUDA: -${Sector5SaveManager.DeudaHospitalUsd:N0} ({Sector5SaveManager.FormatearTiempoRestanteDeuda()})"
				: $"ARSENAL & TIENDA  //  SALDO: ${Sector5SaveManager.Dolares:N0}  ·  {Sector5SaveManager.ObtenerRangoActual()}");
		Color colHdr = Sector5SaveManager.EsModoAdmin
			? ColGoldMilitary
			: (Sector5SaveManager.TieneDeudaHospital ? new Color(1.0f, 0.68f, 0.28f) : new Color(0.36f, 1.0f, 0.62f));
		_menuCanvas.DrawString(font, new Vector2(98.0f, 21.0f), _timerAvisoShop > 0.0f ? _ultimoAvisoShop : saldoHdr, HorizontalAlignment.Left, -1, 11, _timerAvisoShop > 0.0f ? ColGoldMilitary : colHdr);

		// 2. Flechas laterales del Carrusel (◄ y ►)
		DibujarFlechaCarrusel(_menuCanvas, new Rect2(8.0f, 62.0f, 44.0f, 140.0f), true);
		DibujarFlechaCarrusel(_menuCanvas, new Rect2(672.0f, 62.0f, 44.0f, 140.0f), false);

		// 3. Tarjetas vecinas en perspectiva
		var leftRect = new Rect2(60.0f + slidePx * 0.4f, 62.0f, 142.0f, 140.0f);
		var rightRect = new Rect2(522.0f + slidePx * 0.4f, 62.0f, 142.0f, 140.0f);
		DibujarTarjetaVecina(_menuCanvas, font, leftRect, prevIdx, "◄ ANT");
		DibujarTarjetaVecina(_menuCanvas, font, rightRect, nextIdx, "SIG ►");

		// 4. Vitrina Central Principal (Arma Activa en Grande)
		var centerRect = new Rect2(210.0f + slidePx, 38.0f, 304.0f, 190.0f);
		DibujarTarjetaCentral(_menuCanvas, font, centerRect, curIdx);

		// Línea divisoria hacia la barra directa de 15 armas
		_menuCanvas.DrawLine(new Vector2(14.0f, 236.0f), new Vector2(sz.X - 14.0f, 236.0f), new Color(1.0f, 0.88f, 0.20f, 0.28f), 1.0f);

		// 5. Barra Inferior de Acceso Directo a las 19 Armas (2 filas centradas)
		for (int i = 0; i < WeaponCount; i++)
		{
			Rect2 srect = ObtenerRectSlot(i);
			DibujarTarjetaSlot(_menuCanvas, font, srect, i, i == curIdx);
		}

		// 6. Barra de Tienda / Mejoras ($) al fondo
		_menuCanvas.DrawLine(new Vector2(14.0f, 416.0f), new Vector2(sz.X - 14.0f, 416.0f), new Color(0.32f, 1.0f, 0.62f, 0.34f), 1.0f);
		DibujarBotonShop(_menuCanvas, font, ObtenerRectShop(0), "✚ BOTIQUÍN", $"${Sector5SaveManager.PrecioBotiquinUsd:N0}", Sector5SaveManager.Dolares >= Sector5SaveManager.PrecioBotiquinUsd, new Color(0.14f, 0.72f, 0.42f));
		DibujarBotonShop(_menuCanvas, font, ObtenerRectShop(1), "⚡ BEBIDA +65⚡", $"${Sector5SaveManager.PrecioBebidaEnergiaUsd:N0}", Sector5SaveManager.Dolares >= Sector5SaveManager.PrecioBebidaEnergiaUsd, new Color(0.12f, 0.56f, 0.88f));
		bool hpMaxFull = Sector5SaveManager.Datos.NivelSaludMax >= Sector5SaveManager.MaxNivelSalud;
		int pHp = Sector5SaveManager.ObtenerPrecioMejoraSalud();
		DibujarBotonShop(_menuCanvas, font, ObtenerRectShop(2), hpMaxFull ? "❤ HP MÁX (200)" : $"❤ +20 HP ({Sector5SaveManager.ObtenerSaludMaxima():F0})", hpMaxFull ? "TOPE" : $"${pHp:N0}", !hpMaxFull && Sector5SaveManager.Dolares >= pHp, new Color(0.84f, 0.24f, 0.28f));
		bool enMaxFull = Sector5SaveManager.Datos.NivelEnergiaMax >= Sector5SaveManager.MaxNivelEnergia;
		int pEn = Sector5SaveManager.ObtenerPrecioMejoraEnergia();
		DibujarBotonShop(_menuCanvas, font, ObtenerRectShop(3), enMaxFull ? "⚡ EN MÁX (200)" : $"⚡ +25 EN ({Sector5SaveManager.ObtenerEnergiaMaxima():F0})", enMaxFull ? "TOPE" : $"${pEn:N0}", !enMaxFull && Sector5SaveManager.Dolares >= pEn, new Color(0.88f, 0.62f, 0.12f));

		// 7. Barra de Accesorios 3D y Skin del arma seleccionada (Armería rápida en partida)
		int wArm = ObtenerArmaObjetivoArmeriaF6();
		var cfgArm = Sector5SaveManager.ObtenerConfigArma(wArm);
		bool adminArm = Sector5SaveManager.EsModoAdmin;
		void DibAcc(int idxBtn, bool adm, bool comp, bool eq, string tit, int precio)
		{
			string sub = !adm ? "N/A" : (eq ? "✔ ACTIVO" : (comp || adminArm ? "OFF · TOCAR" : $"${precio}"));
			Color col = !adm ? new Color(0.35f, 0.38f, 0.44f) : (eq ? new Color(0.24f, 0.96f, 0.54f) : new Color(0.95f, 0.74f, 0.18f));
			DibujarBotonShop(_menuCanvas, font, ObtenerRectArmeria(idxBtn), tit, sub, adm && (eq || comp || adminArm || Sector5SaveManager.Dolares >= precio), col);
		}
		DibAcc(0, Sector5SaveManager.ArmaAdmiteSilenciador(wArm), cfgArm.SilenciadorComprado, cfgArm.SilenciadorEquipado, "🔇 SILENCIADOR", Sector5SaveManager.PrecioSilenciadorUsd);
		DibAcc(1, Sector5SaveManager.ArmaAdmiteCargadorExt(wArm), cfgArm.CargadorExtComprado, cfgArm.CargadorExtEquipado, "🔋 +50% MAG", Sector5SaveManager.PrecioCargadorExtUsd);
		DibAcc(2, Sector5SaveManager.ArmaAdmiteMiraLaser(wArm), cfgArm.MiraLaserComprada, cfgArm.MiraLaserEquipada, "🎯 MIRA+LÁSER", Sector5SaveManager.PrecioMiraLaserUsd);
		DibAcc(3, Sector5SaveManager.ArmaAdmiteCompensador(wArm), cfgArm.CompensadorComprado, cfgArm.CompensadorEquipado, "🔥 COMPENS.", Sector5SaveManager.PrecioCompensadorUsd);
		string skinSub = wArm == 19
			? Sector5SaveManager.EstelasKatana[Mathf.Clamp(cfgArm.KatanaEstelaIdx, 0, Sector5SaveManager.EstelasKatana.Length - 1)].Nombre
			: Sector5SaveManager.SkinsArma[Mathf.Clamp(cfgArm.SkinIdx, 0, Sector5SaveManager.SkinsArma.Length - 1)].Nombre;
		DibujarBotonShop(_menuCanvas, font, ObtenerRectArmeria(4), wArm == 19 ? "⚔ ESTELA ▶" : "🎨 SKIN ▶", skinSub, true, new Color(0.76f, 0.42f, 0.98f));
	}

	private static void DibujarBotonShop(Control canvas, Font font, Rect2 rect, string titulo, string precio, bool accesible, Color acento)
	{
		Color bg = accesible ? new Color(acento.R * 0.26f, acento.G * 0.26f, acento.B * 0.26f, 0.78f) : new Color(0.05f, 0.06f, 0.09f, 0.60f);
		Color bd = accesible ? acento : ColSilverDim;
		canvas.DrawRect(rect, bg, true);
		canvas.DrawRect(rect, bd, false, accesible ? 1.6f : 1.0f);
		canvas.DrawString(font, rect.Position + new Vector2(8.0f, 15.0f), titulo, HorizontalAlignment.Left, -1, 10, accesible ? ColWhiteBright : ColSilver);
		canvas.DrawString(font, rect.Position + new Vector2(8.0f, 30.0f), precio, HorizontalAlignment.Left, -1, 10, accesible ? ColGoldMilitary : new Color(0.85f, 0.42f, 0.36f, 0.85f));
	}

	private static void DibujarFlechaCarrusel(Control canvas, Rect2 rect, bool isLeft)
	{
		canvas.DrawRect(rect, ColGlassCard, true);
		DibujarBrackets(canvas, rect, 8.0f, ColGoldMilitary, 1.5f);
		Vector2 c = rect.GetCenter();
		float d = isLeft ? -1.0f : 1.0f;
		var pts = new Vector2[]
		{
			c + new Vector2(d * 8.0f, 0.0f),
			c + new Vector2(-d * 6.0f, -14.0f),
			c + new Vector2(-d * 6.0f, 14.0f)
		};
		canvas.DrawColoredPolygon(pts, ColGoldMilitary);
	}

	private void DibujarTarjetaVecina(Control canvas, Font font, Rect2 rect, int wIdx, string navHint)
	{
		var spec = Specs[wIdx];
		canvas.DrawRect(rect, new Color(0.03f, 0.04f, 0.08f, 0.42f), true);
		canvas.DrawRect(rect, ColSilverDim, false, 1.0f);
		DibujarBrackets(canvas, rect, 8.0f, ColSilver, 1.3f);

		canvas.DrawString(font, rect.Position + new Vector2(8.0f, 16.0f), $"#{wIdx + 1} {spec.Short}", HorizontalAlignment.Left, -1, 10, ColSilver);
		canvas.DrawString(font, rect.Position + new Vector2(rect.Size.X - 42.0f, 16.0f), navHint, HorizontalAlignment.Left, -1, 9, ColGoldMilitary);

		Vector2 iconCenter = rect.Position + new Vector2(rect.Size.X * 0.5f, rect.Size.Y * 0.52f);
		DibujarSiluetaArma(canvas, wIdx, iconCenter, 0.72f, ColSilver, ColGoldMilitary);

		string ammoStr = ObtenerMunicionCorta(wIdx);
		canvas.DrawString(font, rect.Position + new Vector2(8.0f, rect.Size.Y - 10.0f), ammoStr, HorizontalAlignment.Left, -1, 10, ColWhiteNeon);
	}

	private void DibujarTarjetaCentral(Control canvas, Font font, Rect2 rect, int wIdx)
	{
		var spec = Specs[wIdx];
		canvas.DrawRect(rect, ColGlassActive, true);
		canvas.DrawRect(rect.Grow(-2.0f), new Color(1.0f, 0.88f, 0.18f, 0.25f), false, 1.0f);
		DibujarBrackets(canvas, rect, 14.0f, ColGoldMilitary, 2.2f);

		canvas.DrawString(font, rect.Position + new Vector2(12.0f, 19.0f), $"SLOT [{wIdx + 1:D2}]  //  {spec.Tag}", HorizontalAlignment.Left, -1, 10, ColGoldMilitary);
		bool bloqueadaOpen = _jugador != null && GodotObject.IsInstanceValid(_jugador) && _jugador.EnMundoAbiertoEconomia && !_jugador.ModoSandbox && !Sector5SaveManager.PoseeArmaEnOpen(wIdx);
		bool armaEnMano = !bloqueadaOpen && _jugador != null && GodotObject.IsInstanceValid(_jugador) && !_jugador.EnModoCasual && !_jugador.EnModoKungFu;
		int precioC = Sector5SaveManager.ObtenerPrecioArma(wIdx);
		string badgeEstado = bloqueadaOpen ? $"[ COMPRAR ${precioC:N0} ]" : (armaEnMano ? "[ EQUIPADA ]" : "[ EQUIPAR ]");
		Color colBadge = bloqueadaOpen
			? (Sector5SaveManager.Dolares >= precioC ? new Color(0.36f, 1.0f, 0.56f) : new Color(1.0f, 0.46f, 0.42f))
			: (armaEnMano ? ColWhiteBright : ColGoldMilitary);
		canvas.DrawString(font, rect.Position + new Vector2(rect.Size.X - (bloqueadaOpen ? 124.0f : 86.0f), 19.0f), badgeEstado, HorizontalAlignment.Left, -1, 10, colBadge);

		float pulse = 1.0f + 0.025f * Mathf.Sin((float)Time.GetTicksMsec() * 0.006f);
		Vector2 iconCenter = rect.Position + new Vector2(rect.Size.X * 0.5f, rect.Size.Y * 0.45f);
		DibujarSiluetaArma(canvas, wIdx, iconCenter, 1.32f * pulse, ColWhiteBright, ColGoldMilitary);

		canvas.DrawString(font, rect.Position + new Vector2(12.0f, rect.Size.Y - 36.0f), spec.Title, HorizontalAlignment.Left, -1, 12, ColGoldMilitary);
		canvas.DrawString(font, rect.Position + new Vector2(12.0f, rect.Size.Y - 21.0f), spec.Sub, HorizontalAlignment.Left, -1, 9, ColSilver);

		string statusStr = ObtenerMunicionDetallada(wIdx);
		canvas.DrawString(font, rect.Position + new Vector2(12.0f, rect.Size.Y - 6.0f), statusStr, HorizontalAlignment.Left, -1, 9, ColWhiteNeon);
	}

	private void DibujarTarjetaSlot(Control canvas, Font font, Rect2 rect, int wIdx, bool isActive)
	{
		var spec = Specs[wIdx];
		bool isHover = !_esMovil && wIdx < _slotButtons.Count && _slotButtons[wIdx] != null && _slotButtons[wIdx].IsHovered();
		Color bg = isActive ? ColGlassActive : (isHover ? new Color(0.10f, 0.12f, 0.16f, 0.80f) : ColGlassCard);
		Color borderCol = isActive ? ColGoldMilitary : (isHover ? ColWhiteBright : ColSilverDim);
		canvas.DrawRect(rect, bg, true);
		canvas.DrawRect(rect, borderCol, false, (isActive || isHover) ? 1.8f : 1.0f);
		if (isActive || isHover)
		{
			DibujarBrackets(canvas, rect, 7.0f, isActive ? ColWhiteBright : ColGoldMilitary, 1.8f);
		}

		Color numCol = (isActive || isHover) ? ColGoldMilitary : ColSilver;
		canvas.DrawString(font, rect.Position + new Vector2(6.0f, 13.0f), $"{wIdx + 1}", HorizontalAlignment.Left, -1, 10, numCol);

		Vector2 iconC = rect.Position + new Vector2(rect.Size.X * 0.5f, 34.0f);
		Color silCol = (isActive || isHover) ? ColWhiteBright : new Color(0.88f, 0.91f, 0.96f, 0.95f);
		Color accCol = (isActive || isHover) ? ColGoldMilitary : new Color(0.95f, 0.80f, 0.25f, 0.78f);
		float iconSc = rect.Size.X < 70.0f ? 0.49f : 0.54f;
		DibujarSiluetaArma(canvas, wIdx, iconC, iconSc, silCol, accCol);

		bool bloqueadaSlot = _jugador != null && GodotObject.IsInstanceValid(_jugador) && _jugador.EnMundoAbiertoEconomia && !_jugador.ModoSandbox && !Sector5SaveManager.PoseeArmaEnOpen(wIdx);
		int precioSlot = Sector5SaveManager.ObtenerPrecioArma(wIdx);
		bool alcanzableSlot = Sector5SaveManager.Dolares >= precioSlot;
		int shortFs = rect.Size.X < 70.0f ? 9 : 10;
		canvas.DrawString(font, rect.Position + new Vector2(4.0f, rect.Size.Y - 17.0f), spec.Short, HorizontalAlignment.Left, -1, shortFs, bloqueadaSlot ? ColSilver : ((isActive || isHover) ? ColGoldMilitary : ColWhiteBright));
		string pieSlot = bloqueadaSlot ? $"${precioSlot:N0}" : ObtenerMunicionCorta(wIdx);
		Color colPie = bloqueadaSlot
			? (alcanzableSlot ? new Color(0.36f, 1.0f, 0.56f) : new Color(1.0f, 0.44f, 0.40f, 0.88f))
			: ColSilver;
		canvas.DrawString(font, rect.Position + new Vector2(4.0f, rect.Size.Y - 4.0f), pieSlot, HorizontalAlignment.Left, -1, 8, colPie);
	}

	private string ObtenerMunicionCorta(int wIdx)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return "LISTA";
		bool inf = _jugador.MunicionInfinita || _jugador.ModoSandbox;
		return wIdx switch
		{
			0 => inf ? "5.56 ∞" : $"{_jugador.BalasCargadorActual}/{_jugador.CapacidadCargadorActual}",
			1 => "DUAL ∞",
			2 => inf ? "SMG ∞" : $"{_jugador.BalasCargadorActual}/{_jugador.CapacidadCargadorActual}",
			3 => "12.7mm",
			4 => "1100RPM",
			5 => "FUEGO",
			6 => "CORTE",
			7 => "DOBLE",
			8 => _jugador.GrappleActivo ? "EN VUELO" : "95m OK",
			9 => inf ? "RPG ∞" : $"COH: {_jugador.CohetesRpgRestantes}",
			10 => "ATGM",
			11 => inf ? "C-4 ∞" : $"C4: {_jugador.C4Restantes}",
			12 => "FRAG",
			13 => "AT-HEAT",
			14 => "ORBITAL",
			15 => "HUMO ∞",
			16 => ".44 MAG",
			17 => "FILO",
			18 => "IMPACTO",
			_ => "LISTA"
		};
	}

	private string ObtenerMunicionDetallada(int wIdx)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return "ESTADO: OPERATIVA";
		if (_jugador.EstaRecargando && wIdx == 7) return "ESTADO: RECARGANDO CINTAS 12.7mm...";
		if (_jugador.EstaRecargando && (wIdx == 0 || wIdx == 2)) return "ESTADO: RECARGANDO CARGADOR...";
		bool inf = _jugador.MunicionInfinita || _jugador.ModoSandbox;
		return wIdx switch
		{
			0 => inf ? "CARGADOR: 5.56mm ILIMITADO   |   MODO: AUTOMÁTICO" : $"CARGADOR: {_jugador.BalasCargadorActual} / {_jugador.CapacidadCargadorActual} BALAS",
			1 => "PISTOLAS PESADAS .50 AE   |   DISPARO ALTERNO",
			2 => inf ? "DOBLE SUBFUSIL   |   ALTA CADENCIA ILIMITADA" : $"DOBLE SUBFUSIL: {_jugador.BalasCargadorActual} / {_jugador.CapacidadCargadorActual}",
			3 => "CAÑÓN PESADO .50 BMG   |   ALCANCE EXTREMO",
			4 => "TAMBOR ROTATIVO 6 CAÑONES   |   FUEGO CONTINUO",
			5 => "COMBUSTIÓN PRESURIZADA   |   IMPACTO EN ÁREA",
			6 => "CADENA INDUSTRIAL   |   DEMOLICIÓN CUERPO A CUERPO",
			7 => $"CINTAS DOBLES 12.7mm: {_jugador.BalasCintaDshkActual} / {_jugador.CapacidadCintaDshk}   |   DESTRUCCIÓN PESADA",
			8 => _jugador.GrappleActivo ? "GANCHO EN TRACCIÓN   |   TOCA SALTAR PARA SOLTAR" : "CABLE REFORZADO 95m   |   IMPULSO AÉREO",
			9 => inf ? "COHETES RPG-7 ILIMITADOS   |   ANTI-EDIFICIOS" : $"COHETES RPG-7 DISPONIBLES: {_jugador.CohetesRpgRestantes}",
			10 => "MISIL GUIADO TOP-ATTACK   |   BLOQUEO DE TANQUES",
			11 => inf ? "CARGAS C-4 ILIMITADAS   |   BOTÓN [C4!] DETONA" : $"CARGAS C-4 DISPONIBLES: {_jugador.C4Restantes}   |   BOTÓN [C4!] DETONA",
			12 => "GRANADA FRAGMENTARIA M67   |   LANZAMIENTO ARCO",
			13 => "GRANADA AT RKG-3   |   PERFORA BLINDAJE",
			14 => "ENLACE ORBITAL   |   TOCA PANTALLA PARA ABRIR VISTA",
			15 => "HUMO ESPESO 15m   |   OCULTA VISIÓN IA (26s)",
			16 => "TAMBOR 6 TIROS .44 MAGNUM   |   ALTO PODER DE PARADA",
			17 => "CUCHILLO TÁCTICO   |   3 TAJOS RÁPIDOS · SIGILOSO",
			18 => "PALANCA DE ACERO   |   ROMPE PUERTAS, VIDRIOS Y VEHÍCULOS",
			_ => "ESTADO: OPERATIVA"
		};
	}

	public static void DibujarSiluetaArma(Control canvas, int wIdx, Vector2 c, float sc, Color colMain, Color colAccent)
	{
		float w = sc > 0.9f ? 1.8f : 1.3f;
		switch (wIdx)
		{
			case 0: // M16A2
				canvas.DrawRect(new Rect2(c + new Vector2(-42, -5) * sc, new Vector2(22, 10) * sc), colMain, false, w);
				canvas.DrawRect(new Rect2(c + new Vector2(-20, -7) * sc, new Vector2(28, 12) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-16, -13) * sc, new Vector2(18, 6) * sc), colAccent, false, w);
				canvas.DrawRect(new Rect2(c + new Vector2(8, -5) * sc, new Vector2(24, 8) * sc), colMain, false, w);
				canvas.DrawLine(c + new Vector2(32, -2) * sc, c + new Vector2(52, -2) * sc, colMain, w * 1.3f);
				canvas.DrawLine(c + new Vector2(45, -8) * sc, c + new Vector2(45, -2) * sc, colAccent, w);
				canvas.DrawLine(c + new Vector2(-16, 5) * sc, c + new Vector2(-21, 18) * sc, colMain, w * 1.5f);
				canvas.DrawLine(c + new Vector2(-2, 5) * sc, c + new Vector2(3, 21) * sc, colAccent, w * 2.0f);
				break;

			case 1: // Dual Desert Eagle
				for (int i = 0; i < 2; i++)
				{
					Vector2 off = new Vector2(-10 + i * 20, -6 + i * 10) * sc;
					Color colP = i == 1 ? colMain : colAccent;
					canvas.DrawRect(new Rect2(c + off + new Vector2(-18, -7) * sc, new Vector2(34, 9) * sc), colP, true);
					canvas.DrawLine(c + off + new Vector2(-14, 2) * sc, c + off + new Vector2(-20, 16) * sc, colP, w * 2.2f);
					canvas.DrawRect(new Rect2(c + off + new Vector2(-6, 2) * sc, new Vector2(8, 5) * sc), colP, false, w);
				}
				break;

			case 2: // Dual SMGs
				for (int i = 0; i < 2; i++)
				{
					Vector2 off = new Vector2(-11 + i * 22, -7 + i * 11) * sc;
					Color colS = i == 1 ? colMain : colAccent;
					canvas.DrawRect(new Rect2(c + off + new Vector2(-18, -6) * sc, new Vector2(28, 9) * sc), colS, true);
					canvas.DrawLine(c + off + new Vector2(10, -2) * sc, c + off + new Vector2(22, -2) * sc, colS, w * 1.4f);
					canvas.DrawRect(new Rect2(c + off + new Vector2(-6, 3) * sc, new Vector2(6, 15) * sc), colAccent, true);
					canvas.DrawLine(c + off + new Vector2(-14, 3) * sc, c + off + new Vector2(-17, 13) * sc, colS, w * 1.8f);
				}
				break;

			case 3: // Sniper .50 Cal
				canvas.DrawRect(new Rect2(c + new Vector2(-46, -4) * sc, new Vector2(18, 10) * sc), colMain, false, w);
				canvas.DrawRect(new Rect2(c + new Vector2(-28, -5) * sc, new Vector2(32, 9) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-20, -13) * sc, new Vector2(24, 6) * sc), colAccent, false, w);
				canvas.DrawLine(c + new Vector2(4, -2) * sc, c + new Vector2(54, -2) * sc, colMain, w * 1.5f);
				canvas.DrawRect(new Rect2(c + new Vector2(48, -6) * sc, new Vector2(8, 8) * sc), colAccent, true);
				canvas.DrawLine(c + new Vector2(16, 4) * sc, c + new Vector2(22, 16) * sc, colAccent, w * 1.2f);
				break;

			case 4: // Minigun M134
				canvas.DrawRect(new Rect2(c + new Vector2(-38, -8) * sc, new Vector2(30, 18) * sc), colMain, true);
				canvas.DrawCircle(c + new Vector2(-22, 14) * sc, 9.0f * sc, colAccent);
				canvas.DrawLine(c + new Vector2(-28, -8) * sc, c + new Vector2(-18, -17) * sc, colAccent, w * 1.4f);
				foreach (float bi in new[] { -6.0f, -2.0f, 2.0f, 6.0f })
				{
					canvas.DrawLine(c + new Vector2(-8, bi) * sc, c + new Vector2(46, bi) * sc, colMain, w);
				}
				canvas.DrawRect(new Rect2(c + new Vector2(18, -9) * sc, new Vector2(5, 18) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(38, -9) * sc, new Vector2(4, 18) * sc), colAccent, true);
				break;

			case 5: // Lanzallamas
				canvas.DrawRect(new Rect2(c + new Vector2(-38, 2) * sc, new Vector2(26, 12) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-32, -7) * sc, new Vector2(44, 8) * sc), colMain, true);
				canvas.DrawLine(c + new Vector2(12, -3) * sc, c + new Vector2(30, -3) * sc, colMain, w * 1.4f);
				canvas.DrawColoredPolygon(new[]
				{
					c + new Vector2(32, -3) * sc,
					c + new Vector2(46, -13) * sc,
					c + new Vector2(54, -3) * sc,
					c + new Vector2(46, 7) * sc
				}, colAccent);
				break;

			case 6: // Motosierra
				canvas.DrawRect(new Rect2(c + new Vector2(-42, -9) * sc, new Vector2(28, 18) * sc), colAccent, true);
				canvas.DrawLine(c + new Vector2(-28, -9) * sc, c + new Vector2(-22, -18) * sc, colMain, w * 1.4f);
				canvas.DrawRect(new Rect2(c + new Vector2(-14, -5) * sc, new Vector2(58, 10) * sc), colMain, false, w * 1.4f);
				canvas.DrawArc(c + new Vector2(44, 0) * sc, 5.0f * sc, -Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, 10, colAccent, w * 1.4f);
				break;

			case 7: // Twin DShK
				canvas.DrawLine(c + new Vector2(-44, -6) * sc, c + new Vector2(46, -6) * sc, colMain, w * 1.8f);
				canvas.DrawLine(c + new Vector2(-44, 3) * sc, c + new Vector2(46, 3) * sc, colMain, w * 1.8f);
				canvas.DrawRect(new Rect2(c + new Vector2(-24, -12) * sc, new Vector2(22, 22) * sc), colAccent, false, w * 1.3f);
				canvas.DrawLine(c + new Vector2(-44, -10) * sc, c + new Vector2(-44, 9) * sc, colAccent, w * 1.6f);
				break;

			case 8: // Pistola Gancho
				canvas.DrawRect(new Rect2(c + new Vector2(-28, -6) * sc, new Vector2(26, 9) * sc), colMain, true);
				canvas.DrawLine(c + new Vector2(-20, 3) * sc, c + new Vector2(-26, 17) * sc, colMain, w * 2.0f);
				canvas.DrawLine(c + new Vector2(-2, -2) * sc, c + new Vector2(36, -2) * sc, colAccent, w * 1.3f);
				canvas.DrawLine(c + new Vector2(36, -2) * sc, c + new Vector2(24, -12) * sc, colMain, w * 1.5f);
				canvas.DrawLine(c + new Vector2(36, -2) * sc, c + new Vector2(24, 8) * sc, colMain, w * 1.5f);
				canvas.DrawLine(c + new Vector2(36, -2) * sc, c + new Vector2(44, -2) * sc, colAccent, w * 1.8f);
				break;

			case 9: // RPG-7
				canvas.DrawRect(new Rect2(c + new Vector2(-42, -5) * sc, new Vector2(72, 10) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-48, -7) * sc, new Vector2(8, 14) * sc), colAccent, true);
				canvas.DrawLine(c + new Vector2(-14, 5) * sc, c + new Vector2(-18, 17) * sc, colMain, w * 1.8f);
				canvas.DrawColoredPolygon(new[]
				{
					c + new Vector2(30, -8) * sc,
					c + new Vector2(54, 0) * sc,
					c + new Vector2(30, 8) * sc
				}, colAccent);
				break;

			case 10: // ATGM Javelin
				canvas.DrawRect(new Rect2(c + new Vector2(-42, -8) * sc, new Vector2(80, 16) * sc), colMain, false, w * 1.5f);
				canvas.DrawRect(new Rect2(c + new Vector2(-36, -4) * sc, new Vector2(68, 8) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-46, -11) * sc, new Vector2(10, 22) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(34, -11) * sc, new Vector2(10, 22) * sc), colAccent, true);
				break;

			case 11: // Mina C-4
				canvas.DrawRect(new Rect2(c + new Vector2(-22, -14) * sc, new Vector2(44, 28) * sc), colMain, false, w * 1.6f);
				canvas.DrawRect(new Rect2(c + new Vector2(-17, -9) * sc, new Vector2(34, 18) * sc), colMain, true);
				canvas.DrawCircle(c + new Vector2(8, -2) * sc, 5.0f * sc, ColDANGEROrGold(colAccent));
				break;

			case 12: // Granada M67
				canvas.DrawCircle(c + new Vector2(0, 4) * sc, 15.0f * sc, colMain);
				canvas.DrawRect(new Rect2(c + new Vector2(-5, -18) * sc, new Vector2(10, 9) * sc), colAccent, true);
				canvas.DrawLine(c + new Vector2(5, -15) * sc, c + new Vector2(16, -6) * sc, colAccent, w * 1.5f);
				break;

			case 13: // Granada RKG-3
				canvas.DrawRect(new Rect2(c + new Vector2(-8, -18) * sc, new Vector2(16, 18) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-11, 0) * sc, new Vector2(22, 6) * sc), colAccent, true);
				canvas.DrawLine(c + new Vector2(0, 6) * sc, c + new Vector2(0, 21) * sc, colMain, w * 2.2f);
				break;

			case 14: // Satélite Orbital
				canvas.DrawRect(new Rect2(c + new Vector2(-10, -10) * sc, new Vector2(20, 20) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-44, -7) * sc, new Vector2(30, 14) * sc), colMain, false, w * 1.4f);
				canvas.DrawRect(new Rect2(c + new Vector2(14, -7) * sc, new Vector2(30, 14) * sc), colMain, false, w * 1.4f);
				canvas.DrawLine(c + new Vector2(0, 10) * sc, c + new Vector2(0, 22) * sc, colAccent, w * 1.6f);
				break;

			case 15: // Granada de Humo M18
				canvas.DrawRect(new Rect2(c + new Vector2(-9, -10) * sc, new Vector2(18, 28) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-9, -4) * sc, new Vector2(18, 6) * sc), colAccent, true);
				canvas.DrawCircle(c + new Vector2(8, -19) * sc, 7.5f * sc, new Color(colAccent.R, colAccent.G, colAccent.B, 0.55f));
				canvas.DrawCircle(c + new Vector2(18, -22) * sc, 9.5f * sc, new Color(colMain.R, colMain.G, colMain.B, 0.40f));
				break;

			case 16: // Revólver Magnum .44 (cañón largo, tambor rotatorio, martillo y empuñadura curva)
				canvas.DrawRect(new Rect2(c + new Vector2(4, -9) * sc, new Vector2(36, 7) * sc), colMain, true);
				canvas.DrawRect(new Rect2(c + new Vector2(8, -2) * sc, new Vector2(26, 3) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-14, -9) * sc, new Vector2(18, 12) * sc), colAccent, true);
				canvas.DrawRect(new Rect2(c + new Vector2(-13, -7) * sc, new Vector2(16, 8) * sc), colMain, false, w * 1.1f);
				canvas.DrawLine(c + new Vector2(-14, -9) * sc, c + new Vector2(-21, -14) * sc, colAccent, w * 1.5f);
				canvas.DrawLine(c + new Vector2(-14, 1) * sc, c + new Vector2(-26, 17) * sc, colMain, w * 2.6f);
				canvas.DrawRect(new Rect2(c + new Vector2(-7, 3) * sc, new Vector2(9, 6) * sc), colMain, false, w);
				break;

			case 17: // Cuchillo Táctico Bowie (empuñadura remachada, guarda y hoja afilada con punta curva)
				// Empuñadura ergonómica
				canvas.DrawRect(new Rect2(c + new Vector2(-42, -5) * sc, new Vector2(22, 10) * sc), colAccent, true);
				canvas.DrawCircle(c + new Vector2(-36, 0) * sc, 2.0f * sc, colMain);
				canvas.DrawCircle(c + new Vector2(-26, 0) * sc, 2.0f * sc, colMain);
				// Guarda cruzada
				canvas.DrawRect(new Rect2(c + new Vector2(-20, -12) * sc, new Vector2(5, 24) * sc), colMain, true);
				// Hoja táctica Bowie con lomo recto y filo ascendente
				canvas.DrawColoredPolygon(new[]
				{
					c + new Vector2(-15, -6) * sc,
					c + new Vector2(36, -6) * sc,
					c + new Vector2(48, -2) * sc,
					c + new Vector2(30, 7) * sc,
					c + new Vector2(-15, 7) * sc
				}, colMain);
				// Acanaladura (fuller) de la hoja
				canvas.DrawLine(c + new Vector2(-10, -2) * sc, c + new Vector2(28, -2) * sc, colAccent, w * 1.2f);
				break;

			case 18: // Palanca Industrial Crowbar (barra hexagonal con gancho curvo y uña plana)
				// Cuerpo central de la barra
				canvas.DrawLine(c + new Vector2(-30, 6) * sc, c + new Vector2(26, -6) * sc, colAccent, w * 3.0f);
				// Extremo izquierdo: cincel/pata inclinada
				canvas.DrawLine(c + new Vector2(-30, 6) * sc, c + new Vector2(-46, 14) * sc, colMain, w * 2.6f);
				// Extremo derecho: cuello y gancho curvo clásico en U
				canvas.DrawLine(c + new Vector2(26, -6) * sc, c + new Vector2(36, -15) * sc, colAccent, w * 2.6f);
				canvas.DrawLine(c + new Vector2(36, -15) * sc, c + new Vector2(44, -10) * sc, colMain, w * 2.4f);
				canvas.DrawLine(c + new Vector2(44, -10) * sc, c + new Vector2(40, 2) * sc, colMain, w * 2.0f);
				// Ranura de la uña extractora
				canvas.DrawLine(c + new Vector2(37, -11) * sc, c + new Vector2(35, -3) * sc, colAccent, w * 1.1f);
				break;
		}
	}

	private static Color ColDANGEROrGold(Color fallback) => new Color(1.0f, 0.25f, 0.18f, Mathf.Max(0.85f, fallback.A));

	private static void DibujarBrackets(Control canvas, Rect2 rect, float armLen, Color col, float width)
	{
		float x0 = rect.Position.X;
		float y0 = rect.Position.Y;
		float x1 = rect.End.X;
		float y1 = rect.End.Y;
		canvas.DrawLine(new Vector2(x0, y0), new Vector2(x0 + armLen, y0), col, width);
		canvas.DrawLine(new Vector2(x0, y0), new Vector2(x0, y0 + armLen), col, width);
		canvas.DrawLine(new Vector2(x1, y0), new Vector2(x1 - armLen, y0), col, width);
		canvas.DrawLine(new Vector2(x1, y0), new Vector2(x1, y0 + armLen), col, width);
		canvas.DrawLine(new Vector2(x0, y1), new Vector2(x0 + armLen, y1), col, width);
		canvas.DrawLine(new Vector2(x0, y1), new Vector2(x0, y1 - armLen), col, width);
		canvas.DrawLine(new Vector2(x1, y1), new Vector2(x1 - armLen, y1), col, width);
		canvas.DrawLine(new Vector2(x1, y1), new Vector2(x1, y1 - armLen), col, width);
	}
}

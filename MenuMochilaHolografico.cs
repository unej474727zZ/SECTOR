using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Registro serializable en memoria de un objeto liviano (<= 2.5 kg) guardado dentro de la Mochila de 4 slots.
/// </summary>
public sealed class ItemMochila
{
	public string NombreDisplay;
	public TipoCoroto Tipo;
	public string RutaGlb;
	public int SubTipoLiviano;
	public Vector3 TamanoMetric;
	public float MasaKg;
	public float Hp;
	public float HpMax;
}

/// <summary>
/// Panel Holográfico de Mochila (4 slots, máx. 8.0 kg totales) estilo MenuArmasHolografico.
/// - Tecla única [Tab] en PC o botón MOCH en Android.
/// - Permite sacar cualquier objeto liviano directo a la mano derecha (o soltarlo al suelo).
/// - Nunca permite guardar objetos pesados (> 2.5 kg como bombonas, sillas o TVs).
/// </summary>
public partial class MenuMochilaHolografico : Control
{
	public const int MaxSlots = 4;
	public const float MaxPesoKg = 8.0f;

	private static readonly Color ColGold = new Color(1.00f, 0.88f, 0.18f, 0.98f);
	private static readonly Color ColCyan = new Color(0.38f, 0.92f, 1.00f, 0.95f);
	private static readonly Color ColGlassBg = new Color(0.02f, 0.03f, 0.06f, 0.90f);
	private static readonly Color ColCardBg = new Color(0.05f, 0.08f, 0.14f, 0.94f);
	private static readonly Color ColCardEmpty = new Color(0.03f, 0.05f, 0.10f, 0.78f);
	private static readonly Vector2 PanelBaseSize = new Vector2(780.0f, 448.0f);

	public bool EstaAbierto { get; private set; } = false;

	private Jugador _jugador;
	private bool _esMovil;
	private Control _panel;
	private Control _canvas;
	private readonly List<(Button Btn, Action Act)> _hitActions = new();
	private readonly Button[] _slotBtns = new Button[MaxSlots];
	private readonly Button[] _dropBtns = new Button[MaxSlots];
	private Button _btnCerrar;

	private Vector2 _lastVpSize = Vector2.Zero;
	private float _panelScale = 1.0f;
	private Vector2 _swayOffset = Vector2.Zero;
	private float _prevYaw = 0.0f;
	private float _prevPitch = 0.0f;
	private bool _hasPrevOrient = false;
	private double _redrawAccum = 0.0;

	public void Inicializar(Jugador jugador)
	{
		_jugador = jugador;
		Name = "MenuMochilaHolografico";
		MouseFilter = MouseFilterEnum.Ignore;
		ZIndex = 46;

		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();

		ConstruirUi();
		SincronizarLayout();
		EstablecerAbierto(false);
	}

	public void SincronizarModoMovil(bool esMovil)
	{
		_esMovil = esMovil;
		SincronizarLayout();
		_canvas?.QueueRedraw();
	}

	public void EstablecerAbierto(bool abierto)
	{
		EstaAbierto = abierto;
		Visible = abierto;
		SetProcess(abierto);
		if (abierto)
		{
			SincronizarLayout();
			_canvas?.QueueRedraw();
			if (!_esMovil)
			{
				Input.MouseMode = Input.MouseModeEnum.Visible;
			}
		}
		else if (!_esMovil && _jugador != null && !_jugador.EnInspectorSandbox && !_jugador.ChatAbierto && !_jugador.MenuArmasAbierto)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}

	public bool PuntoEnPanel(Vector2 pos)
	{
		if (!EstaAbierto || _panel == null) return false;
		return _panel.GetGlobalRect().HasPoint(pos);
	}

	public bool IntentarPulsarEnPunto(Vector2 pos)
	{
		if (!EstaAbierto) return false;
		for (int i = _hitActions.Count - 1; i >= 0; i--)
		{
			var (btn, act) = _hitActions[i];
			if (btn == null || !IsInstanceValid(btn) || !btn.Visible) continue;
			if (btn.GetGlobalRect().HasPoint(pos))
			{
				act?.Invoke();
				_canvas?.QueueRedraw();
				return true;
			}
		}
		return PuntoEnPanel(pos);
	}

	public void Refrescar()
	{
		_canvas?.QueueRedraw();
	}

	private Button CrearBotonHit(string nombre, Vector2 pos, Vector2 size, Action accion)
	{
		var btn = new Button
		{
			Name = nombre,
			Position = pos,
			Size = size,
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseFilter = _esMovil ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop,
			Text = ""
		};
		btn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
		btn.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
		btn.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		btn.Pressed += () =>
		{
			if (!EstaAbierto) return;
			accion?.Invoke();
			_canvas?.QueueRedraw();
		};
		_panel.AddChild(btn);
		_hitActions.Add((btn, accion));
		return btn;
	}

	private void ConstruirUi()
	{
		SetAnchorsPreset(LayoutPreset.FullRect);
		_panel = new Control
		{
			Name = "PanelMochila",
			Size = PanelBaseSize,
			MouseFilter = MouseFilterEnum.Ignore
		};
		AddChild(_panel);

		_canvas = new Control
		{
			Name = "CanvasMochila",
			Position = Vector2.Zero,
			Size = PanelBaseSize,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_canvas.Draw += DibujarPanel;
		_panel.AddChild(_canvas);

		_btnCerrar = CrearBotonHit("BtnCerrarMochila", new Vector2(16.0f, 14.0f), new Vector2(138.0f, 42.0f), () =>
		{
			EstablecerAbierto(false);
		});

		float cardW = 172.0f;
		float cardH = 224.0f;
		float gap = 16.0f;
		float startX = (PanelBaseSize.X - (cardW * MaxSlots + gap * (MaxSlots - 1))) * 0.5f;
		float cardY = 122.0f;

		for (int i = 0; i < MaxSlots; i++)
		{
			int idx = i;
			float x = startX + i * (cardW + gap);
			_slotBtns[i] = CrearBotonHit($"SlotMochila_{i}", new Vector2(x, cardY), new Vector2(cardW, cardH - 50.0f), () =>
			{
				_jugador?.SacarDeMochila(idx);
			});
			_dropBtns[i] = CrearBotonHit($"SoltarMochila_{i}", new Vector2(x + 9.0f, cardY + cardH - 44.0f), new Vector2(cardW - 18.0f, 38.0f), () =>
			{
				_jugador?.SoltarDesdeMochila(idx);
			});
		}
	}

	private void SincronizarLayout()
	{
		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 100.0f || vp.Y < 100.0f || _panel == null) return;
		_lastVpSize = vp;
		if (_esMovil)
		{
			float maxW = vp.X * 0.88f;
			float maxH = vp.Y * 0.76f;
			float maxScaleMovil = Mathf.Clamp(vp.Y / 660.0f, 0.95f, 1.55f);
			_panelScale = Mathf.Clamp(Mathf.Min(maxW / PanelBaseSize.X, maxH / PanelBaseSize.Y), 0.82f, maxScaleMovil);
		}
		else
		{
			// En PC mantener proporción equilibrada y limpia (~50% de pantalla, sin tapar el HUD superior ni inferior)
			float maxW = vp.X * 0.52f;
			float maxH = vp.Y * 0.50f;
			_panelScale = Mathf.Clamp(Mathf.Min(maxW / PanelBaseSize.X, maxH / PanelBaseSize.Y), 0.36f, 1.05f);
		}
		_panel.Scale = new Vector2(_panelScale, _panelScale);
		Vector2 scaled = PanelBaseSize * _panelScale;
		_panel.Position = (vp - scaled) * 0.5f + _swayOffset;

		foreach (var (btn, _) in _hitActions)
		{
			if (btn != null && IsInstanceValid(btn))
				btn.MouseFilter = _esMovil ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
		}
	}

	public override void _Process(double delta)
	{
		if (!EstaAbierto || _panel == null) return;
		float dt = (float)delta;
		Vector2 vp = GetViewportRect().Size;
		if (vp != _lastVpSize) SincronizarLayout();

		if (_jugador != null)
		{
			float yaw = _jugador.Rotation.Y;
			float pitch = _jugador.PitchCamaraActual;
			if (_hasPrevOrient)
			{
				float dy = Mathf.Wrap(yaw - _prevYaw, -Mathf.Pi, Mathf.Pi);
				float dp = pitch - _prevPitch;
				_swayOffset.X = Mathf.Clamp(_swayOffset.X + dy * 120.0f, -24.0f, 24.0f);
				_swayOffset.Y = Mathf.Clamp(_swayOffset.Y - dp * 90.0f, -18.0f, 18.0f);
			}
			_prevYaw = yaw;
			_prevPitch = pitch;
			_hasPrevOrient = true;
			_swayOffset = _swayOffset.Lerp(Vector2.Zero, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
			Vector2 scaled = PanelBaseSize * _panelScale;
			_panel.Position = (vp - scaled) * 0.5f + _swayOffset;
		}

		_redrawAccum += delta;
		if (_redrawAccum >= 0.12)
		{
			_redrawAccum = 0.0;
			_canvas?.QueueRedraw();
		}
	}

	private void DibujarPanel()
	{
		if (_canvas == null || _jugador == null) return;
		Font font = ThemeDB.FallbackFont;
		var items = _jugador.ObtenerItemsMochila();
		float pesoTotal = _jugador.PesoActualMochilaKg;

		// Fondo cristal holográfico + marco dorado/cian
		var rectBg = new Rect2(Vector2.Zero, PanelBaseSize);
		_canvas.DrawRect(rectBg, ColGlassBg, true);
		_canvas.DrawRect(rectBg, ColGold, false, 2.2f);
		_canvas.DrawRect(new Rect2(6, 6, PanelBaseSize.X - 12, PanelBaseSize.Y - 12), new Color(0.38f, 0.92f, 1.0f, 0.25f), false, 1.0f);

		// Cabecera (Botón Cerrar a la izquierda para no tropezar con botones superiores derechos del HUD móvil)
		_canvas.DrawString(font, new Vector2(170, 44), $"MOCHILA TÁCTICA  //  {items.Count}/{MaxSlots} SLOTS", HorizontalAlignment.Left, -1, 25, ColGold);

		// Botón Cerrar
		var rClose = _btnCerrar.GetRect();
		_canvas.DrawRect(rClose, new Color(0.68f, 0.14f, 0.14f, 0.88f), true);
		_canvas.DrawRect(rClose, new Color(1.0f, 0.45f, 0.35f, 0.96f), false, 1.8f);
		_canvas.DrawString(font, rClose.Position + new Vector2(14, 27), _esMovil ? "✕ CERRAR" : "CERRAR [TAB]", HorizontalAlignment.Left, -1, 16, Colors.White);

		// Barra de peso (0.0 .. 8.0 kg)
		float fracPeso = Mathf.Clamp(pesoTotal / MaxPesoKg, 0.0f, 1.0f);
		Color colBar = fracPeso >= 0.85f ? new Color(1.0f, 0.34f, 0.22f) : (fracPeso >= 0.55f ? ColGold : ColCyan);
		var rBarBg = new Rect2(22, 70, PanelBaseSize.X - 44, 32);
		_canvas.DrawRect(rBarBg, new Color(0.05f, 0.07f, 0.11f, 0.92f), true);
		_canvas.DrawRect(new Rect2(rBarBg.Position, new Vector2(rBarBg.Size.X * fracPeso, rBarBg.Size.Y)), colBar * new Color(1, 1, 1, 0.70f), true);
		_canvas.DrawRect(rBarBg, colBar, false, 1.6f);
		_canvas.DrawString(font, new Vector2(34, 92), $"PESO CARGADO: {pesoTotal:F1} / {MaxPesoKg:F1} KG  (MÁX. LIVIANOS ≤ 2.5 KG)", HorizontalAlignment.Left, -1, 16, Colors.White);

		// 4 Tarjetas de Slots
		float cardW = 172.0f;
		float cardH = 224.0f;
		float gap = 16.0f;
		float startX = (PanelBaseSize.X - (cardW * MaxSlots + gap * (MaxSlots - 1))) * 0.5f;
		float cardY = 122.0f;

		for (int i = 0; i < MaxSlots; i++)
		{
			float x = startX + i * (cardW + gap);
			var rCard = new Rect2(x, cardY, cardW, cardH);
			bool ocupado = i < items.Count;
			_canvas.DrawRect(rCard, ocupado ? ColCardBg : ColCardEmpty, true);
			_canvas.DrawRect(rCard, ocupado ? ColCyan : new Color(0.45f, 0.52f, 0.62f, 0.55f), false, ocupado ? 2.2f : 1.4f);

			_canvas.DrawString(font, new Vector2(x + 12, cardY + 26), $"SLOT {i + 1}", HorizontalAlignment.Left, -1, 15, ocupado ? ColGold : new Color(0.70f, 0.76f, 0.84f, 0.65f));

			if (ocupado)
			{
				var it = items[i];
				string icono = it.Tipo == TipoCoroto.Botiquin ? "✚ CURA" : (it.SubTipoLiviano == 1 ? "🍾 VIDRIO" : (it.SubTipoLiviano == 0 ? "🧱 LADRILLO" : (it.SubTipoLiviano == 3 ? "🔧 HERRAM" : "📦 LIVIANO")));
				_canvas.DrawString(font, new Vector2(x + 12, cardY + 58), icono, HorizontalAlignment.Left, -1, 17, ColCyan);

				string nomCorto = it.NombreDisplay.Length > 15 ? it.NombreDisplay.Substring(0, 15) : it.NombreDisplay;
				_canvas.DrawString(font, new Vector2(x + 12, cardY + 90), nomCorto, HorizontalAlignment.Left, -1, 15, Colors.White);
				_canvas.DrawString(font, new Vector2(x + 12, cardY + 120), $"{it.MasaKg:F1} kg", HorizontalAlignment.Left, -1, 18, ColGold);
				bool curaDirecta = it.Tipo == TipoCoroto.Botiquin && (_jugador.RequiereEnfermeria || _jugador.Salud < _jugador.SaludMax - 1.0f);
				string accionTxt = curaDirecta ? "[TOCA: CURAR YA]" : "[TOCA: SACAR]";
				Color colAccion = curaDirecta ? new Color(0.28f, 1.0f, 0.56f) : new Color(0.75f, 0.96f, 0.80f);
				_canvas.DrawString(font, new Vector2(x + 12, cardY + 150), accionTxt, HorizontalAlignment.Left, -1, 14, colAccion);

				// Botón SOLTAR
				var rDrop = _dropBtns[i].GetRect();
				_canvas.DrawRect(rDrop, new Color(0.56f, 0.18f, 0.14f, 0.88f), true);
				_canvas.DrawRect(rDrop, new Color(1.0f, 0.52f, 0.36f, 0.95f), false, 1.5f);
				_canvas.DrawString(font, rDrop.Position + new Vector2(44, 25), "SOLTAR", HorizontalAlignment.Left, -1, 16, Colors.White);
			}
			else
			{
				_canvas.DrawString(font, new Vector2(x + 48, cardY + 118), "VACÍO", HorizontalAlignment.Left, -1, 18, new Color(0.65f, 0.72f, 0.80f, 0.52f));
			}
		}

		// Nota de física en el pie
		_canvas.DrawString(font, new Vector2(22, PanelBaseSize.Y - 58),
			"• [E] Agarrar en mano   |   [Mantener E] Guardar liviano en mochila   |   [Izq] Lanzar   |   [Der] Soltar suave",
			HorizontalAlignment.Left, -1, 14, new Color(0.92f, 0.96f, 1.0f, 0.94f));
		_canvas.DrawString(font, new Vector2(22, PanelBaseSize.Y - 28),
			"• Bombonas de gas (18 kg), sillas, TV y cajas pesadas NO caben en mochila: solo agarre a 2 manos.",
			HorizontalAlignment.Left, -1, 14, new Color(1.0f, 0.82f, 0.40f, 0.96f));
	}
}

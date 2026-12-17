using Godot;
using System;

/// <summary>
/// Selector flotante centrado en vivo de caja de velocidades / transmisión de la motocicleta.
/// Aparece automáticamente al acercarse o invocar una moto (antes de subir, como en la vista frente a la moto)
/// y también puede reabrirse montado con [G] (o 1 toque en móvil) sin congelar la partida.
/// </summary>
public partial class SelectorTransmisionUi : Control
{
	public bool VisibleActivo => _panel != null && _panel.Visible;
	public MotoUrbana MotoObjetivo => _motoActual;
	public bool EsModoPreSubida { get; private set; } = false;

	private PanelContainer _panel;
	private Label _lblTitulo;
	private Label _lblTip;
	private MotoUrbana _motoActual;
	private Action<MotoUrbana.ModoTransmision> _onSeleccion;
	private float _tiempoAutoCierre = 0.0f;
	private bool _esMovil = false;

	public override void _Ready()
	{
		Name = "SelectorTransmisionUi";
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		ZIndex = 95;
		ConstruirUi();
	}

	private void ConstruirUi()
	{
		_panel = new PanelContainer
		{
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};

		var sb = new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.06f, 0.11f, 0.92f),
			BorderColor = new Color(0.24f, 0.88f, 1.0f, 0.94f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomLeft = 14,
			CornerRadiusBottomRight = 14,
			ContentMarginLeft = _esMovil ? 22 : 18,
			ContentMarginRight = _esMovil ? 22 : 18,
			ContentMarginTop = _esMovil ? 16 : 12,
			ContentMarginBottom = _esMovil ? 16 : 12
		};
		_panel.AddThemeStyleboxOverride("panel", sb);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", _esMovil ? 12 : 8);

		_lblTitulo = new Label
		{
			Text = "⚙ ¿CÓMO QUIERES CONDUCIR ESTA MOTO?",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_lblTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 24 : 18);
		_lblTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.28f));
		vbox.AddChild(_lblTitulo);

		var hbox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hbox.AddThemeConstantOverride("separation", _esMovil ? 14 : 10);

		hbox.AddChild(CrearBotonModo(
			"[1] AUTOMÁTICA (6V)",
			"Cambia sola 1ª–6ª según RPM\ny baja sola en cuestas",
			new Color(0.10f, 0.56f, 0.86f, 0.78f),
			MotoUrbana.ModoTransmision.Auto6Vel));

		hbox.AddChild(CrearBotonModo(
			"[2] SINCRÓNICA (6V)",
			_esMovil ? "Manual secuencial ▲ / ▼\nTorque real y corte de RPM" : "Manual [R] ▲ / [F] ▼\nTorque real y corte de RPM",
			new Color(0.86f, 0.42f, 0.10f, 0.80f),
			MotoUrbana.ModoTransmision.Manual6Vel));

		hbox.AddChild(CrearBotonModo(
			"[3] 3 MODOS",
			"Ciudad (55) · Carr. (115)\nSport (188 km/h) + Auto 6V",
			new Color(0.14f, 0.68f, 0.44f, 0.80f),
			MotoUrbana.ModoTransmision.TresModos));

		vbox.AddChild(hbox);

		_lblTip = new Label
		{
			Text = _esMovil
				? "Toca una opción para subir con esa caja"
				: "Pulsa [1], [2] o [3] para subir con esa caja · o [E] para subir directo",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_lblTip.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 13);
		_lblTip.AddThemeColorOverride("font_color", new Color(0.76f, 0.90f, 0.98f, 0.92f));
		vbox.AddChild(_lblTip);

		_panel.AddChild(vbox);
		AddChild(_panel);
	}

	private Button CrearBotonModo(string titulo, string desc, Color bg, MotoUrbana.ModoTransmision modo)
	{
		var b = new Button
		{
			Text = $"{titulo}\n{desc}",
			CustomMinimumSize = _esMovil ? new Vector2(246, 108) : new Vector2(198, 76),
			FocusMode = FocusModeEnum.None
		};
		b.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 14);
		b.AddThemeColorOverride("font_color", Colors.White);

		var sbN = new StyleBoxFlat
		{
			BgColor = bg,
			BorderColor = new Color(1.0f, 1.0f, 1.0f, 0.62f),
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10
		};
		var sbH = (StyleBoxFlat)sbN.Duplicate();
		sbH.BgColor = new Color(Mathf.Min(1.0f, bg.R + 0.16f), Mathf.Min(1.0f, bg.G + 0.16f), Mathf.Min(1.0f, bg.B + 0.16f), 0.94f);
		sbH.BorderColor = new Color(1.0f, 0.94f, 0.45f, 0.98f);

		b.AddThemeStyleboxOverride("normal", sbN);
		b.AddThemeStyleboxOverride("hover", sbH);
		b.AddThemeStyleboxOverride("pressed", sbH);
		b.Pressed += () => Elegir(modo);
		return b;
	}

	public void MostrarParaMoto(MotoUrbana moto, string contexto, Action<MotoUrbana.ModoTransmision> onSeleccion, bool preSubida = false)
	{
		_motoActual = moto;
		_onSeleccion = onSeleccion;
		EsModoPreSubida = preSubida;
		_tiempoAutoCierre = preSubida ? 14.0f : 9.5f;
		if (_lblTitulo != null)
		{
			string pref = string.IsNullOrWhiteSpace(contexto) ? "MOTO" : contexto.ToUpperInvariant();
			_lblTitulo.Text = preSubida
				? $"⚙ {pref} — ¿AUTOMÁTICA, SINCRÓNICA O 3 MODOS?"
				: $"⚙ {pref} — CAMBIAR CAJA DE VELOCIDADES";
		}
		if (_lblTip != null)
		{
			_lblTip.Text = preSubida
				? (_esMovil ? "Toca una opción para subir directo con esa caja" : "Pulsa [1], [2] o [3] para subir con esa caja · o [E] para subir ya")
				: (_esMovil ? "Toca una opción (puedes seguir manejando)" : "Pulsa [1], [2] o [3] · puedes reabrir en moto con [G]");
		}
		if (_panel != null)
		{
			_panel.Visible = true;
			CentrarPanelEnPantalla();
		}
	}

	private void CentrarPanelEnPantalla()
	{
		if (_panel == null) return;
		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 100.0f || vp.Y < 100.0f) return;
		Position = Vector2.Zero;
		Size = vp;
		float esc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		Vector2 minSz = _panel.GetCombinedMinimumSize();
		_panel.Size = minSz;
		_panel.PivotOffset = Vector2.Zero;
		_panel.Scale = Vector2.One * esc;
		Vector2 visSz = minSz * esc;
		float px = Mathf.Clamp((vp.X - visSz.X) * 0.5f, 12.0f * esc, Mathf.Max(12.0f * esc, vp.X - visSz.X - 12.0f * esc));
		// Zona superior-central limpia (debajo del borde superior, arriba del visor VR/avatar, nunca cortada en esquina!)
		float py = Mathf.Clamp(vp.Y * (_esMovil ? 0.14f : 0.12f), 16.0f * esc, Mathf.Max(16.0f * esc, vp.Y - visSz.Y - 24.0f * esc));
		_panel.Position = new Vector2(px, py);
	}

	public void Ocultar()
	{
		if (_panel != null) _panel.Visible = false;
		_motoActual = null;
		EsModoPreSubida = false;
		_tiempoAutoCierre = 0.0f;
	}

	public bool ProcesarTeclaDirecta(Key key)
	{
		if (!VisibleActivo) return false;
		if (key == Key.Key1 || key == Key.Kp1) { Elegir(MotoUrbana.ModoTransmision.Auto6Vel); return true; }
		if (key == Key.Key2 || key == Key.Kp2) { Elegir(MotoUrbana.ModoTransmision.Manual6Vel); return true; }
		if (key == Key.Key3 || key == Key.Kp3) { Elegir(MotoUrbana.ModoTransmision.TresModos); return true; }
		return false;
	}

	public bool PuntoEnSelector(Vector2 posGlobal)
	{
		return VisibleActivo && _panel != null && _panel.GetGlobalRect().HasPoint(posGlobal);
	}

	private void Elegir(MotoUrbana.ModoTransmision modo)
	{
		var moto = _motoActual;
		var cb = _onSeleccion;
		Ocultar();
		if (moto != null && GodotObject.IsInstanceValid(moto))
		{
			moto.EstablecerModoTransmision(modo);
		}
		cb?.Invoke(modo);
	}

	public override void _Process(double delta)
	{
		if (!VisibleActivo) return;
		if (_motoActual == null || !GodotObject.IsInstanceValid(_motoActual) || _motoActual.Destruida)
		{
			Ocultar();
			return;
		}
		if (!EsModoPreSubida && !_motoActual.Ocupada)
		{
			Ocultar();
			return;
		}
		CentrarPanelEnPantalla();
		_tiempoAutoCierre -= (float)delta;
		if (_tiempoAutoCierre <= 0.0f)
		{
			Ocultar();
		}
	}
}

using Godot;
using System;

/// <summary>
/// Interfaz bilingüe (Inglés + Traducción al Español) para el meme interactivo
/// "What's your name? / F*** you, Tony! / Ezekiel!" frente a Minas Grill.
/// </summary>
public partial class DialogoMemeUi : CanvasLayer
{
	public static bool EstaAbiertoGlobal { get; private set; } = false;

	private PanelContainer _panel;
	private Label _lblHablante;
	private Label _lblIngles;
	private Label _lblEspanol;
	private readonly Button[] _botones = new Button[3];
	private Button _btnCerrar;
	private Action<int> _onElegir;
	private Action _onCerrar;
	private bool _esMovil;
	private bool _opcionesActivas = false;

	public override void _Ready()
	{
		Layer = 62;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		ConstruirUi();
		Visible = false;
	}

	private void ConstruirUi()
	{
		var root = new Control
		{
			Name = "MemeRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(root);

		_panel = new PanelContainer
		{
			Name = "PanelMeme",
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_panel.AnchorLeft = _esMovil ? 0.04f : 0.16f;
		_panel.AnchorRight = _esMovil ? 0.96f : 0.84f;
		_panel.AnchorTop = _esMovil ? 0.56f : 0.64f;
		_panel.AnchorBottom = 0.96f;
		_panel.OffsetLeft = 0;
		_panel.OffsetRight = 0;
		_panel.OffsetTop = 0;
		_panel.OffsetBottom = 0;

		var sb = new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.06f, 0.10f, 0.90f),
			BorderColor = new Color(0.75f, 0.92f, 0.18f, 0.95f),
			BorderWidthTop = 2,
			BorderWidthBottom = 2,
			BorderWidthLeft = 2,
			BorderWidthRight = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 16,
			ContentMarginRight = 16,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		};
		_panel.AddThemeStyleboxOverride("panel", sb);
		root.AddChild(_panel);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 6);
		_panel.AddChild(vbox);

		var topRow = new HBoxContainer();
		vbox.AddChild(topRow);

		_lblHablante = new Label
		{
			Text = "EZEKIEL (ACERA DE ENFRENTE — AV. BOLÍVAR)",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		_lblHablante.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
		_lblHablante.AddThemeColorOverride("font_color", new Color(0.78f, 0.95f, 0.22f));
		topRow.AddChild(_lblHablante);

		_btnCerrar = new Button
		{
			Text = "✕ IGNORAR [ESC]",
			CustomMinimumSize = new Vector2(_esMovil ? 120 : 132, _esMovil ? 34 : 28)
		};
		_btnCerrar.AddThemeFontSizeOverride("font_size", _esMovil ? 13 : 12);
		_btnCerrar.Pressed += () => Cerrar(invocarCallback: true);
		topRow.AddChild(_btnCerrar);

		_lblIngles = new Label
		{
			Text = "",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_lblIngles.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 22);
		_lblIngles.AddThemeColorOverride("font_color", new Color(1.0f, 0.97f, 0.82f));
		vbox.AddChild(_lblIngles);

		_lblEspanol = new Label
		{
			Text = "",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_lblEspanol.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 16);
		_lblEspanol.AddThemeColorOverride("font_color", new Color(0.42f, 0.92f, 1.0f));
		vbox.AddChild(_lblEspanol);

		var sep = new HSeparator();
		vbox.AddChild(sep);

		for (int i = 0; i < 3; i++)
		{
			int idx = i;
			var btn = new Button
			{
				Text = "",
				Alignment = HorizontalAlignment.Left,
				CustomMinimumSize = new Vector2(0, _esMovil ? 44 : 34)
			};
			btn.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 15);
			var sbBtn = new StyleBoxFlat
			{
				BgColor = i == 0
					? new Color(0.14f, 0.24f, 0.10f, 0.92f)
					: (i == 2 ? new Color(0.32f, 0.10f, 0.10f, 0.92f) : new Color(0.10f, 0.14f, 0.22f, 0.90f)),
				BorderColor = i == 0
					? new Color(0.75f, 0.95f, 0.22f, 0.90f)
					: (i == 2 ? new Color(1.0f, 0.36f, 0.28f, 0.90f) : new Color(0.42f, 0.72f, 0.95f, 0.80f)),
				BorderWidthTop = 1,
				BorderWidthBottom = 1,
				BorderWidthLeft = 2,
				BorderWidthRight = 1,
				CornerRadiusTopLeft = 6,
				CornerRadiusTopRight = 6,
				CornerRadiusBottomLeft = 6,
				CornerRadiusBottomRight = 6,
				ContentMarginLeft = 12,
				ContentMarginRight = 10
			};
			btn.AddThemeStyleboxOverride("normal", sbBtn);
			btn.Pressed += () => Elegir(idx);
			vbox.AddChild(btn);
			_botones[i] = btn;
		}
	}

	private void AplicarEscalaPcSiCorresponde()
	{
		if (_esMovil) return;
		float esc = GestorGraficosMaracay.FactorEscalaUiPc;
		_lblHablante?.AddThemeFontSizeOverride("font_size", Mathf.Max(7, Mathf.RoundToInt(14.0f * esc)));
		_lblIngles?.AddThemeFontSizeOverride("font_size", Mathf.Max(10, Mathf.RoundToInt(22.0f * esc)));
		_lblEspanol?.AddThemeFontSizeOverride("font_size", Mathf.Max(8, Mathf.RoundToInt(16.0f * esc)));
		if (_btnCerrar != null)
		{
			_btnCerrar.CustomMinimumSize = new Vector2(132.0f * esc, 28.0f * esc);
			_btnCerrar.AddThemeFontSizeOverride("font_size", Mathf.Max(6, Mathf.RoundToInt(12.0f * esc)));
		}
		int fsBtn = Mathf.Max(8, Mathf.RoundToInt(15.0f * esc));
		for (int i = 0; i < 3; i++)
		{
			if (_botones[i] == null) continue;
			_botones[i].CustomMinimumSize = new Vector2(0.0f, 34.0f * esc);
			_botones[i].AddThemeFontSizeOverride("font_size", fsBtn);
		}
		if (_panel?.GetThemeStylebox("panel") is StyleBoxFlat sb)
		{
			sb.ContentMarginLeft = 16.0f * esc;
			sb.ContentMarginRight = 16.0f * esc;
			sb.ContentMarginTop = 10.0f * esc;
			sb.ContentMarginBottom = 10.0f * esc;
		}
	}

	public void MostrarPaso(string hablante, string ingles, string espanol, string[] opciones, Action<int> onElegir, Action onCerrar)
	{
		AplicarEscalaPcSiCorresponde();
		_lblHablante.Text = hablante;
		_lblIngles.Text = $"\"{ingles}\"";
		_lblEspanol.Text = $"ES: {espanol}";
		_onElegir = onElegir;
		_onCerrar = onCerrar;

		_opcionesActivas = opciones != null && opciones.Length > 0;
		for (int i = 0; i < 3; i++)
		{
			if (opciones != null && i < opciones.Length && !string.IsNullOrEmpty(opciones[i]))
			{
				_botones[i].Visible = true;
				_botones[i].Text = _esMovil ? opciones[i] : $"[{i + 1}]  {opciones[i]}";
			}
			else
			{
				_botones[i].Visible = false;
			}
		}

		Visible = true;
		EstaAbiertoGlobal = true;
		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}
	}

	public void MostrarSubtituloSolo(string hablante, string ingles, string espanol)
	{
		AplicarEscalaPcSiCorresponde();
		_lblHablante.Text = hablante;
		_lblIngles.Text = $"\"{ingles}\"";
		_lblEspanol.Text = $"ES: {espanol}";
		_opcionesActivas = false;
		for (int i = 0; i < 3; i++) _botones[i].Visible = false;
		Visible = true;
		EstaAbiertoGlobal = true;
	}

	private void Elegir(int idx)
	{
		if (!_opcionesActivas) return;
		_opcionesActivas = false;
		for (int i = 0; i < 3; i++) _botones[i].Visible = false;
		_onElegir?.Invoke(idx);
	}

	public void Cerrar(bool invocarCallback = false)
	{
		Visible = false;
		EstaAbiertoGlobal = false;
		_opcionesActivas = false;
		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
		if (invocarCallback) _onCerrar?.Invoke();
	}

	public override void _Input(InputEvent @event)
	{
		if (!Visible) return;
		if (@event is InputEventKey key && key.Pressed && !key.Echo)
		{
			if (key.Keycode == Key.Escape)
			{
				Cerrar(invocarCallback: true);
				GetViewport().SetInputAsHandled();
				return;
			}
			if (_opcionesActivas)
			{
				if (key.Keycode == Key.Key1 && _botones[0].Visible) { Elegir(0); GetViewport().SetInputAsHandled(); }
				else if (key.Keycode == Key.Key2 && _botones[1].Visible) { Elegir(1); GetViewport().SetInputAsHandled(); }
				else if (key.Keycode == Key.Key3 && _botones[2].Visible) { Elegir(2); GetViewport().SetInputAsHandled(); }
			}
		}
	}
}

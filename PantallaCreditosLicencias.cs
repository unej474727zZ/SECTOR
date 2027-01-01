using Godot;
using System;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Pantalla dedicada de Créditos, Licencias y Agradecimientos de terceros.
/// Accesible desde el Menú de Inicio (LobbyAvatar) y desde el Menú de Pausa (MenuPausaStartUi).
/// Lee dinámicamente res://ATRIBUCIONES_LICENCIAS.md para que cualquier modelo, animación,
/// textura o librería nueva registrada aparezca automáticamente en el juego.
/// </summary>
public partial class PantallaCreditosLicencias : CanvasLayer
{
	private const string RutaLicencias = "res://ATRIBUCIONES_LICENCIAS.md";

	public bool Abierta => _fondo != null && _fondo.Visible;

	private ColorRect _fondo;
	private PanelContainer _panel;
	private RichTextLabel _texto;
	private Button _btnCerrar;
	private bool _esMovil;
	private Action _alCerrar;

	public override void _Ready()
	{
		Layer = 115;
		ProcessMode = ProcessModeEnum.Always;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		ConstruirUi();
	}

	private void ConstruirUi()
	{
		_fondo = new ColorRect
		{
			Name = "FondoCreditosLicencias",
			Color = new Color(0.015f, 0.025f, 0.048f, 0.86f),
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		_fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_fondo);

		var margin = new MarginContainer
		{
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		int mX = _esMovil ? 24 : 72;
		int mY = _esMovil ? 20 : 38;
		margin.AddThemeConstantOverride("margin_left", mX);
		margin.AddThemeConstantOverride("margin_right", mX);
		margin.AddThemeConstantOverride("margin_top", mY);
		margin.AddThemeConstantOverride("margin_bottom", mY);
		_fondo.AddChild(margin);

		_panel = new PanelContainer
		{
			Name = "PanelCreditosLicencias",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		_panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.032f, 0.052f, 0.090f, 0.98f),
			BorderColor = new Color(0.28f, 0.90f, 1.0f, 0.92f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomLeft = 14,
			CornerRadiusBottomRight = 14,
			ContentMarginLeft = _esMovil ? 18 : 26,
			ContentMarginRight = _esMovil ? 18 : 26,
			ContentMarginTop = _esMovil ? 16 : 20,
			ContentMarginBottom = _esMovil ? 16 : 20,
		});
		margin.AddChild(_panel);

		var vb = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		vb.AddThemeConstantOverride("separation", _esMovil ? 10 : 12);
		_panel.AddChild(vb);

		var hdr = new HBoxContainer();
		hdr.AddThemeConstantOverride("separation", 12);
		vb.AddChild(hdr);

		var lblTit = new Label
		{
			Text = "📜  CRÉDITOS, LICENCIAS Y AGRADECIMIENTOS",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
		};
		lblTit.AddThemeFontSizeOverride("font_size", _esMovil ? 24 : 22);
		lblTit.AddThemeColorOverride("font_color", new Color(0.36f, 0.92f, 1.0f));
		hdr.AddChild(lblTit);

		_btnCerrar = new Button
		{
			Text = "✕  CERRAR",
			CustomMinimumSize = new Vector2(_esMovil ? 148 : 132, _esMovil ? 46 : 38),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
		};
		StyleBoxFlat MkBtn(Color bg, Color bo) => new()
		{
			BgColor = bg,
			BorderColor = bo,
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
		};
		_btnCerrar.AddThemeStyleboxOverride("normal", MkBtn(new Color(0.58f, 0.14f, 0.18f, 0.94f), new Color(1.0f, 0.46f, 0.46f, 0.95f)));
		_btnCerrar.AddThemeStyleboxOverride("hover", MkBtn(new Color(0.72f, 0.20f, 0.24f, 0.98f), Colors.White));
		_btnCerrar.AddThemeStyleboxOverride("pressed", MkBtn(new Color(0.80f, 0.24f, 0.28f, 1.0f), Colors.White));
		_btnCerrar.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 15);
		_btnCerrar.AddThemeColorOverride("font_color", Colors.White);
		_btnCerrar.Pressed += Cerrar;
		hdr.AddChild(_btnCerrar);

		var lblGracias = new Label
		{
			Text = "Gracias de corazón a todos los desarrolladores de motores, artistas 3D, animadores, músicos, creadores de texturas y comunidades de datos abiertos que hicieron posible Maracay Destructible — Sector 5.",
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		lblGracias.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
		lblGracias.AddThemeColorOverride("font_color", new Color(0.96f, 0.92f, 0.68f));
		vb.AddChild(lblGracias);

		vb.AddChild(new HSeparator());

		var panelTexto = new PanelContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
		};
		panelTexto.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.020f, 0.032f, 0.058f, 0.94f),
			BorderColor = new Color(0.18f, 0.34f, 0.50f, 0.65f),
			BorderWidthLeft = 1,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 16,
			ContentMarginRight = 16,
			ContentMarginTop = 14,
			ContentMarginBottom = 14,
		});
		vb.AddChild(panelTexto);

		_texto = new RichTextLabel
		{
			BbcodeEnabled = true,
			ScrollActive = true,
			SelectionEnabled = true,
			FitContent = false,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
		};
		_texto.AddThemeFontSizeOverride("normal_font_size", _esMovil ? 16 : 14);
		_texto.AddThemeFontSizeOverride("bold_font_size", _esMovil ? 16 : 14);
		_texto.AddThemeFontSizeOverride("italics_font_size", _esMovil ? 15 : 13);
		_texto.AddThemeColorOverride("default_color", new Color(0.88f, 0.93f, 0.98f));
		panelTexto.AddChild(_texto);

		var lblPie = new Label
		{
			Text = "Desliza o usa la rueda del ratón para leer todos los créditos y licencias.",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		lblPie.AddThemeFontSizeOverride("font_size", _esMovil ? 13 : 12);
		lblPie.AddThemeColorOverride("font_color", new Color(0.56f, 0.76f, 0.90f));
		vb.AddChild(lblPie);
	}

	public void Abrir(Action alCerrar = null)
	{
		_alCerrar = alCerrar;
		if (_fondo == null) ConstruirUi();
		RecargarContenido();
		_fondo.Visible = true;
		_texto?.ScrollToLine(0);
	}

	public void Cerrar()
	{
		if (_fondo != null) _fondo.Visible = false;
		var cb = _alCerrar;
		_alCerrar = null;
		cb?.Invoke();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!Abierta) return;
		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
		{
			Cerrar();
			GetViewport().SetInputAsHandled();
		}
	}

	private void RecargarContenido()
	{
		if (_texto == null) return;
		string md = LeerMarkdownLicencias();
		_texto.Text = ConvertirMarkdownABbcode(md);
	}

	private static string LeerMarkdownLicencias()
	{
		if (FileAccess.FileExists(RutaLicencias))
		{
			using var f = FileAccess.Open(RutaLicencias, FileAccess.ModeFlags.Read);
			if (f != null)
			{
				string txt = f.GetAsText();
				if (!string.IsNullOrWhiteSpace(txt)) return txt;
			}
		}
		return ObtenerRespaldoEmbebido();
	}

	private static string ConvertirMarkdownABbcode(string md)
	{
		if (string.IsNullOrEmpty(md)) return "";
		var sb = new StringBuilder(md.Length + 512);
		string[] lineas = md.Replace("\r\n", "\n").Split('\n');
		foreach (string raw in lineas)
		{
			string l = raw.TrimEnd();
			if (string.IsNullOrWhiteSpace(l))
			{
				sb.AppendLine();
				continue;
			}
			if (l.Trim() == "---")
			{
				sb.AppendLine("[color=#2a5070]────────────────────────────────────────────────────────────[/color]");
				continue;
			}
			string esc = EscaparBbcode(l);
			if (esc.StartsWith("### "))
			{
				sb.Append("[color=#ffd266][b]").Append(AplicarInline(esc[4..])).AppendLine("[/b][/color]");
			}
			else if (esc.StartsWith("## "))
			{
				sb.AppendLine();
				sb.Append("[color=#4be8ff][b]").Append(AplicarInline(esc[3..])).AppendLine("[/b][/color]");
			}
			else if (esc.StartsWith("# "))
			{
				sb.Append("[color=#66f2b4][b]").Append(AplicarInline(esc[2..])).AppendLine("[/b][/color]");
			}
			else if (esc.StartsWith("> "))
			{
				sb.Append("[color=#a6d8ff][i]").Append(AplicarInline(esc[2..])).AppendLine("[/i][/color]");
			}
			else if (esc.TrimStart().StartsWith("- "))
			{
				int indent = l.Length - l.TrimStart().Length;
				string pref = indent >= 2 ? "    ◦ " : "  • ";
				sb.Append(pref).AppendLine(AplicarInline(esc.TrimStart()[2..]));
			}
			else
			{
				sb.AppendLine(AplicarInline(esc));
			}
		}
		return sb.ToString();
	}

	private static string EscaparBbcode(string s) => s.Replace("[", "[lb]").Replace("]", "[rb]");

	private static string AplicarInline(string s)
	{
		// **negrita**
		s = Regex.Replace(s, @"\*\*(.+?)\*\*", "[b][color=#ffffff]$1[/color][/b]");
		// `codigo`
		s = Regex.Replace(s, @"`([^`]+)`", "[color=#88e0ff]$1[/color]");
		// *cursiva*
		s = Regex.Replace(s, @"\*([^*]+)\*", "[i]$1[/i]");
		return s;
	}

	private static string ObtenerRespaldoEmbebido() =>
@"# Créditos, Licencias y Agradecimientos — Maracay Destructible (Sector 5)

Gracias a todos los autores, equipos open-source y artistas 3D cuya obra hace posible este proyecto.

## Motor, Física y Runtime
- **Godot Engine** — Licencia MIT (Copyright © 2014-present Godot Engine contributors; © 2007-2014 Juan Linietsky, Ariel Manzur).
- **Jolt Physics** — Licencia MIT (Copyright © Jorrit Rouwe).
- **.NET Runtime / C#** — Licencia MIT (Microsoft / .NET Foundation).

## Datos Geográficos y Relieve
- **Google Open Buildings v3 y 2.5D Temporal Dataset v1** — CC BY 4.0.
- **OpenStreetMap contributors** — ODbL 1.0 · **Overture Maps Foundation** — CDLA-Permissive-2.0.
- **AWS Open Data Terrarium Tiles** — Copernicus DEM / SRTM.

## Modelos 3D, Vehículos, Armas y Animaciones (Uso Comercial Permitido)
- **Jeyhun1985** (Sketchfab, CC-BY-4.0) — T-80BVM Main Battle Tank.
- **jotinh2** (Sketchfab, CC-BY-4.0) — Tanque Aranha.
- **matisosanimation** (Sketchfab, CC-BY-4.0) — Low poly motorcycle.
- **Mateusz Woliński** (Sketchfab, CC-BY-4.0) — Willys Jeep US Army (Torreta M2).
- **Ddiaz Design** (Sketchfab, CC-BY-4.0) — 2023 Ferrari SF90 XX Stradale.
- **Dave Love SketchFab** (Sketchfab, CC-BY-4.0) — 2015 McLaren 650S GT3.
- **DJMaesen, user77, Minte Elseviers, photon, Hao, Sleepykingzzz, Max** (Sketchfab, CC-BY-4.0) — Arsenal 3D.
- **tonia.willis, rahmikarajeh, rodgercarr13601, pve771309, neutralize, gautam111nitt, FAraujo, Metora** (Sketchfab, CC-BY-4.0) — Personajes y acrobacias Parkour.
- **Synty Studios, ithappy, SainDeveloper** — Standard Unity Asset Store EULA.
- **Adobe Mixamo** — Avatares base y locomoción.
- **@Quaternius** (Universal Animation Library 1 y 2, CC0 1.0), **Kenney Assets** (CC0 1.0), **Poly Haven** (CC0 1.0) y **NASA** (Dominio Público).

## Sonidos, Efectos de Audio y Voces
- **Pixabay Sound Effects** (https://pixabay.com/sound-effects/) — Efectos de armas, fuego, vehículos y pasos (Pixabay Content License).
- **Freesound & Comunidad Freesound** (https://freesound.org/) — Muestras y efectos de sonido de comunidad (`freesound_community`, CC0 / Creative Commons).
- **ElevenLabs** (https://elevenlabs.io/) — Generación de efectos de sonido ambientales, impactos y voces tácticas.";
}

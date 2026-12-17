using Godot;
using System;

/// <summary>
/// Interfaz de Binoculares Astronómicos / Tácticos (10x - 45x) con seguimiento en vivo de la ISS:
/// - Óptica binocular doble limpia con brújula, marcas de elevación y flecha guía hacia la ISS.
/// - Al apuntar a la ISS pasando sobre Maracay, fija el objetivo y muestra telemetría orbital NASA en vivo.
/// - Incluye botón para simular un paso orbital de 95s sobre Maracay (o tecla F9 en PC).
/// </summary>
public partial class BinocularesUi : CanvasLayer
{
	public bool Activo { get; private set; } = false;
	public float FovBinocular { get; private set; } = 12.0f; // 12° (~6x) hasta 2.2° (~35x)
	public const float FovMaxBinoc = 18.0f;
	public const float FovMinBinoc = 2.0f;

	private Jugador _jugador;
	private EstacionEspacialIss _iss;
	private CieloAstronomicoMaracay _cielo;
	private bool _esMovil;
	private Control _lienzo;
	private HBoxContainer _barraBotones;
	private Button _btnSimularIss;
	private Button _btnCerrar;
	private Button _btnZoomMas;
	private Button _btnZoomMenos;

	public bool PuntoEnBarraBotones(Vector2 punto)
	{
		if (!Activo || _barraBotones == null || !IsInstanceValid(_barraBotones)) return false;
		return _barraBotones.GetGlobalRect().Grow(10.0f).HasPoint(punto);
	}

	public void Inicializar(Jugador jugador, EstacionEspacialIss iss, CieloAstronomicoMaracay cielo, bool esMovil)
	{
		_jugador = jugador;
		_iss = iss;
		_cielo = cielo;
		_esMovil = esMovil;
		Layer = 55;
		Name = "BinocularesUi";

		_lienzo = new Control
		{
			Name = "LienzoBinoculares",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lienzo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_lienzo.Draw += DibujarOptica;
		AddChild(_lienzo);

		// Botones clicables/táctiles amplios y legibles en la esquina superior derecha
		var box = new HBoxContainer
		{
			Name = "BarraBotonesBinoc",
			MouseFilter = Control.MouseFilterEnum.Pass
		};
		_barraBotones = box;
		box.AnchorLeft = 1.0f;
		box.AnchorRight = 1.0f;
		box.AnchorTop = 0.0f;
		box.AnchorBottom = 0.0f;
		box.GrowHorizontal = Control.GrowDirection.Begin;
		box.OffsetLeft = _esMovil ? -540 : -460;
		box.OffsetRight = -18;
		box.OffsetTop = 16;
		box.OffsetBottom = _esMovil ? 78 : 66;
		box.AddThemeConstantOverride("separation", 10);
		AddChild(box);

		if (_esMovil)
		{
			_btnZoomMenos = CrearBoton("−", new Color(0.12f, 0.20f, 0.30f, 0.92f), () => AjustarZoom(+3.0f));
			_btnZoomMas = CrearBoton("+", new Color(0.12f, 0.28f, 0.42f, 0.92f), () => AjustarZoom(-3.0f));
			box.AddChild(_btnZoomMenos);
			box.AddChild(_btnZoomMas);
		}

		_btnSimularIss = CrearBoton(_esMovil ? "PASO ISS" : "PASO ISS [F9]", new Color(0.10f, 0.28f, 0.36f, 0.94f), () =>
		{
			_iss?.ActivarPasoSimulado();
		});
		box.AddChild(_btnSimularIss);

		_btnCerrar = CrearBoton(_esMovil ? "✕ SALIR" : "✕ SALIR [F8]", new Color(0.46f, 0.12f, 0.14f, 0.94f), () =>
		{
			_jugador?.EstablecerBinoculares(false);
		});
		box.AddChild(_btnCerrar);

		Visible = false;
	}

	private Button CrearBoton(string texto, Color bg, Action onPress)
	{
		var b = new Button { Text = texto, CustomMinimumSize = new Vector2(_esMovil ? 72 : 56, _esMovil ? 58 : 46) };
		b.AddThemeFontSizeOverride("font_size", _esMovil ? 22 : 18);
		var sb = new StyleBoxFlat
		{
			BgColor = bg,
			BorderColor = new Color(0.38f, 0.92f, 1.0f, 0.90f),
			BorderWidthTop = 2, BorderWidthBottom = 2, BorderWidthLeft = 2, BorderWidthRight = 2,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
			ContentMarginLeft = 16, ContentMarginRight = 16
		};
		b.AddThemeStyleboxOverride("normal", sb);
		b.Pressed += onPress;
		return b;
	}

	public void EstablecerActivo(bool activo)
	{
		Activo = activo;
		Visible = activo;
		if (activo)
		{
			FovBinocular = 10.0f;
			if (!_esMovil && _barraBotones != null)
			{
				float esc = GestorGraficosMaracay.FactorEscalaUiPc;
				_barraBotones.PivotOffset = new Vector2(_barraBotones.Size.X > 1.0f ? _barraBotones.Size.X : 442.0f, 0.0f);
				_barraBotones.Scale = Vector2.One * esc;
				_barraBotones.OffsetRight = -18.0f * esc;
				_barraBotones.OffsetTop = 16.0f * esc;
			}
		}
		_lienzo?.QueueRedraw();
	}

	public void AjustarZoom(float deltaFov)
	{
		FovBinocular = Mathf.Clamp(FovBinocular + deltaFov, FovMinBinoc, FovMaxBinoc);
		_lienzo?.QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Activo) return;
		_lienzo?.QueueRedraw();
	}

	private static readonly string[] PuntosCardinales = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };

	private static string ObtenerPuntoCardinal(float azDeg)
	{
		float norm = ((azDeg % 360.0f) + 360.0f) % 360.0f;
		int idx = ((int)Mathf.Floor((norm + 22.5f) / 45.0f)) & 7;
		return PuntosCardinales[idx];
	}

	private void DibujarCintaBrujula(Font font, Vector2 vp, float camAz, float uiSc, float yCentro, float rLente)
	{
		float wTape = Mathf.Clamp(Mathf.Min(vp.X * 0.44f, rLente * 1.85f), 220.0f * uiSc, vp.X * 0.62f);
		float hTape = 30.0f * uiSc;
		float x0 = (vp.X - wTape) * 0.5f;
		float x1 = x0 + wTape;
		float midX = vp.X * 0.5f;
		float yTop = yCentro - hTape * 0.5f;
		float yBot = yCentro + hTape * 0.5f;

		_lienzo.DrawRect(new Rect2(x0, yTop, wTape, hTape), new Color(0.01f, 0.035f, 0.08f, 0.76f), true);
		Color borde = new Color(0.32f, 0.90f, 1.0f, 0.55f);
		_lienzo.DrawLine(new Vector2(x0, yTop), new Vector2(x1, yTop), borde, Mathf.Max(1.0f, 1.3f * uiSc));
		_lienzo.DrawLine(new Vector2(x0, yBot), new Vector2(x1, yBot), borde, Mathf.Max(1.0f, 1.3f * uiSc));

		// Rango angular visible en la cinta: ±65° alrededor del azimut actual
		const float rangoDeg = 65.0f;
		float pxPorDeg = (wTape * 0.5f) / rangoDeg;
		int degMin = Mathf.FloorToInt((camAz - rangoDeg) / 5.0f) * 5;
		int degMax = Mathf.CeilToInt((camAz + rangoDeg) / 5.0f) * 5;
		int fsCard = Mathf.Max(11, Mathf.RoundToInt(17.0f * uiSc));
		int fsSub = Mathf.Max(9, Mathf.RoundToInt(13.5f * uiSc));
		int fsNum = Mathf.Max(8, Mathf.RoundToInt(11.0f * uiSc));

		for (int d = degMin; d <= degMax; d += 5)
		{
			float diff = d - camAz;
			float x = midX + diff * pxPorDeg;
			if (x < x0 + 6.0f || x > x1 - 6.0f) continue;

			float normFade = 1.0f - Mathf.Clamp(Mathf.Abs(diff) / rangoDeg, 0.0f, 1.0f);
			float alpha = Mathf.Clamp(normFade * 2.2f, 0.15f, 1.0f);
			int degMod = ((d % 360) + 360) % 360;

			bool esCardPrincipal = (degMod % 90) == 0;
			bool esCardInter = (degMod % 45) == 0 && !esCardPrincipal;
			bool esQuince = (degMod % 15) == 0;

			float tickH = esCardPrincipal ? 7.0f * uiSc : (esQuince ? 5.0f * uiSc : 3.0f * uiSc);
			Color colTick = esCardPrincipal
				? (degMod == 0 ? new Color(1.0f, 0.86f, 0.28f, alpha) : new Color(0.55f, 0.96f, 1.0f, alpha))
				: new Color(0.45f, 0.82f, 0.95f, alpha * 0.72f);
			_lienzo.DrawLine(new Vector2(x, yBot - tickH), new Vector2(x, yBot), colTick, Mathf.Max(1.0f, 1.2f * uiSc));

			string lbl = degMod switch
			{
				0 => "N",
				45 => "NE",
				90 => "E",
				135 => "SE",
				180 => "S",
				225 => "SO",
				270 => "O",
				315 => "NO",
				_ => (degMod % 30 == 0) ? degMod.ToString() : null
			};
			if (lbl != null)
			{
				int fsL = esCardPrincipal ? fsCard : (esCardInter ? fsSub : fsNum);
				Color colL = degMod == 0
					? new Color(1.0f, 0.86f, 0.28f, alpha)
					: (esCardPrincipal ? new Color(0.95f, 0.99f, 1.0f, alpha) : (esCardInter ? new Color(0.55f, 0.94f, 1.0f, alpha * 0.92f) : new Color(0.68f, 0.84f, 0.94f, alpha * 0.72f)));
				Vector2 szL = font.GetStringSize(lbl, HorizontalAlignment.Left, -1, fsL);
				Vector2 posL = new Vector2(x - szL.X * 0.5f, yBot - tickH - 3.0f * uiSc);
				_lienzo.DrawString(font, posL + new Vector2(1.0f, 1.0f), lbl, HorizontalAlignment.Left, -1, fsL, new Color(0, 0, 0, 0.82f * alpha));
				_lienzo.DrawString(font, posL, lbl, HorizontalAlignment.Left, -1, fsL, colL);
			}
		}

		// Indicador central fijo (triángulo dorado superior)
		float triW = 5.5f * uiSc;
		float triH = 6.5f * uiSc;
		_lienzo.DrawColoredPolygon(new[]
		{
			new Vector2(midX, yTop + triH),
			new Vector2(midX - triW, yTop - 1.0f),
			new Vector2(midX + triW, yTop - 1.0f)
		}, new Color(1.0f, 0.86f, 0.28f, 0.96f));
	}

	private void DibujarOptica()
	{
		if (!Activo || _lienzo == null) return;
		Vector2 vp = _lienzo.Size;
		if (vp.X < 64 || vp.Y < 64) return;
		Font font = ThemeDB.FallbackFont;

		// Máscara oscura periférica + doble lente binocular circular nítida (forma de 8 real)
		float rLente = Mathf.Min(vp.X * 0.30f, vp.Y * 0.44f);
		float sepX = rLente * 0.62f;
		Vector2 cIzq = new Vector2(vp.X * 0.5f - sepX, vp.Y * 0.5f);
		Vector2 cDer = new Vector2(vp.X * 0.5f + sepX, vp.Y * 0.5f);

		Color osc = new Color(0.01f, 0.015f, 0.03f, 1.0f);
		// Relleno exterior por sectores triangulares alrededor de cada semicírculo para borde circular perfecto sin esquinas
		DibujarMascaraExteriorBinocular(vp, cIzq, cDer, rLente, osc);

		// Aros ópticos cian sutiles + cruz astronómica central
		Color cian = new Color(0.32f, 0.92f, 1.0f, 0.72f);
		float angInter = Mathf.Acos(Mathf.Clamp(sepX / Mathf.Max(1.0f, rLente), -1.0f, 1.0f));
		_lienzo.DrawArc(cIzq, rLente, angInter, Mathf.Tau - angInter, 48, cian, 2.2f);
		_lienzo.DrawArc(cDer, rLente, -Mathf.Pi + angInter, Mathf.Pi - angInter, 48, cian, 2.2f);

		Vector2 mid = vp * 0.5f;
		float uiSc = _esMovil ? Mathf.Clamp(vp.Y / 720.0f, 1.0f, 1.65f) : Mathf.Clamp(vp.Y / 720.0f, 0.45f, 1.65f);
		float cGros = Mathf.Max(1.0f, 1.4f * Mathf.Clamp(uiSc, 0.5f, 1.0f));
		_lienzo.DrawLine(mid + new Vector2(-38.0f * uiSc, 0), mid + new Vector2(-10.0f * uiSc, 0), cian, cGros);
		_lienzo.DrawLine(mid + new Vector2(10.0f * uiSc, 0), mid + new Vector2(38.0f * uiSc, 0), cian, cGros);
		_lienzo.DrawLine(mid + new Vector2(0, -32.0f * uiSc), mid + new Vector2(0, -10.0f * uiSc), cian, cGros);
		_lienzo.DrawLine(mid + new Vector2(0, 10.0f * uiSc), mid + new Vector2(0, 32.0f * uiSc), cian, cGros);

		// Zoom actual y dirección de cámara
		float aumento = 75.0f / Mathf.Max(1.5f, FovBinocular);
		var cam = GetViewport()?.GetCamera3D();
		float camAz = 0.0f, camEl = 0.0f;
		if (cam != null && IsInstanceValid(cam))
		{
			Vector3 f = -cam.GlobalTransform.Basis.Z;
			camEl = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(f.Y, -1.0f, 1.0f)));
			camAz = Mathf.RadToDeg(Mathf.Atan2(f.X, -f.Z));
			if (camAz < 0.0f) camAz += 360.0f;
		}

		int fsMinAdj = _esMovil ? 13 : Mathf.Max(7, Mathf.RoundToInt(13.0f * uiSc));
		int AjustarFuente(string txt, int fsBase, float maxAncho)
		{
			if (font == null) return fsBase;
			int fsOut = fsBase;
			Vector2 sz = font.GetStringSize(txt, HorizontalAlignment.Left, -1, fsOut);
			if (sz.X > maxAncho && sz.X > 1.0f)
			{
				fsOut = Mathf.Max(fsMinAdj, Mathf.FloorToInt(fsOut * (maxAncho / sz.X)));
			}
			return fsOut;
		}

		if (font != null)
		{
			float padSc = _esMovil ? 1.0f : Mathf.Clamp(uiSc, 0.45f, 1.2f);
			string card = ObtenerPuntoCardinal(camAz);
			string hdr = $"BINOCULARES ÓPTICOS  ·  ZOOM {aumento:F0}x  ·  AZ {camAz:F0}° {card}  ·  ELEV {camEl:F0}°";
			int fs = AjustarFuente(hdr, Mathf.RoundToInt(22.0f * uiSc), vp.X * 0.62f);
			Vector2 szH = font.GetStringSize(hdr, HorizontalAlignment.Left, -1, fs);
			float yHdr = 34.0f * uiSc;
			_lienzo.DrawRect(new Rect2((vp.X - szH.X) * 0.5f - 14.0f * padSc, yHdr - fs - 4.0f * padSc, szH.X + 28.0f * padSc, fs + 12.0f * padSc), new Color(0.01f, 0.03f, 0.07f, 0.82f), true);
			_lienzo.DrawString(font, new Vector2((vp.X - szH.X) * 0.5f, yHdr), hdr, HorizontalAlignment.Left, -1, fs, new Color(0.42f, 0.96f, 1.0f));

			float yBajoEncabezado = yHdr + 10.0f * padSc;
			// Guía clara de planetas y Luna visibles en tiempo real sobre Maracay ahora mismo
			if (_cielo != null && !string.IsNullOrEmpty(_cielo.ResumenVisiblesAhora))
			{
				string vis = _cielo.ResumenVisiblesAhora;
				int fsV = AjustarFuente(vis, Mathf.RoundToInt(17.5f * uiSc), vp.X * 0.88f);
				Vector2 szV = font.GetStringSize(vis, HorizontalAlignment.Left, -1, fsV);
				float yVis = yHdr + (fsV + 14.0f * padSc);
				_lienzo.DrawRect(new Rect2((vp.X - szV.X) * 0.5f - 12.0f * padSc, yVis - fsV - 3.0f * padSc, szV.X + 24.0f * padSc, fsV + 10.0f * padSc), new Color(0.01f, 0.03f, 0.07f, 0.78f), true);
				_lienzo.DrawString(font, new Vector2((vp.X - szV.X) * 0.5f, yVis), vis, HorizontalAlignment.Left, -1, fsV, new Color(0.92f, 0.97f, 1.0f, 0.96f));
				yBajoEncabezado = yVis + 10.0f * padSc;
			}

			// Cinta de brújula táctica con puntos cardinales (N, NE, E, SE, S, SO, O, NO)
			DibujarCintaBrujula(font, vp, camAz, uiSc, yBajoEncabezado + 18.0f * uiSc, rLente);
		}

		// Identificación automática de planetas, Luna, estrellas Hipparcos y nebulosas Messier en la mira
		if (_cielo != null && IsInstanceValid(_cielo) && cam != null && IsInstanceValid(cam))
		{
			Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
			var astro = _cielo.BuscarObjetoEnMira(camFwd, Mathf.Clamp(FovBinocular * 0.38f, 1.6f, 5.0f));
			if (astro != null)
			{
				bool detAstro = cam.IsPositionBehind(astro.PosicionWorld);
				Vector2 scrA = cam.UnprojectPosition(astro.PosicionWorld);
				if (!detAstro && scrA.X >= 36 && scrA.X <= vp.X - 36 && scrA.Y >= 36 && scrA.Y <= vp.Y - 36)
				{
					float rBox = (astro.Tipo == "Planeta" || astro.Tipo == "Luna" ? 28.0f : 20.0f) * uiSc;
					_lienzo.DrawArc(scrA, rBox, 0.0f, Mathf.Tau, 24, astro.ColorUi, 2.2f);
					if (font != null)
					{
						float padScA = _esMovil ? 1.0f : Mathf.Clamp(uiSc, 0.45f, 1.2f);
						string icono = astro.Tipo == "Planeta" ? "[PLANETA]" : (astro.Tipo == "Luna" ? "[LUNA]" : (astro.Tipo == "Estrella" ? "★" : "[CIELO PROFUNDO]"));
						string tagA = $"{icono} {astro.Nombre.ToUpperInvariant()} ({astro.Constelacion}) · Mag {astro.Magnitud:+0.0;-0.0} · {astro.DetalleExtra}";
						int fsA = AjustarFuente(tagA, Mathf.RoundToInt(20.0f * uiSc), vp.X - 40.0f);
						Vector2 szA = font.GetStringSize(tagA, HorizontalAlignment.Left, -1, fsA);
						float yAstro = vp.Y - (58.0f * uiSc);
						_lienzo.DrawRect(new Rect2((vp.X - szA.X) * 0.5f - 14.0f * padScA, yAstro - fsA - 4.0f * padScA, szA.X + 28.0f * padScA, fsA + 12.0f * padScA), new Color(0.02f, 0.04f, 0.09f, 0.88f), true);
						_lienzo.DrawString(font, new Vector2((vp.X - szA.X) * 0.5f, yAstro), tagA, HorizontalAlignment.Left, -1, fsA, astro.ColorUi);
					}
				}
			}
		}

		// Seguimiento visual + guía de la ISS en vivo
		if (_iss == null || !IsInstanceValid(_iss) || cam == null || !IsInstanceValid(cam)) return;

		string estadoIss;
		Color colEstado;
		if (_iss.VisibleSobreHorizonte)
		{
			string tagSim = _iss.ModoSimulacion ? $" [SIM {_iss.TiempoSimRestante:F0}s]" : " [EN VIVO]";
			if (_iss.ModeloMaterializado)
			{
				estadoIss = $"[ISS] FIJADA{tagSim}  ·  ALT {_iss.AltitudKm:F1} km  ·  VEL {_iss.VelocidadKmh:F0} km/h  ·  DIST {_iss.DistanciaSlantKm:F0} km  ·  AZ {_iss.AzimutDeg:F0}°  ·  ELEV {_iss.ElevacionDeg:F0}°";
				colEstado = new Color(0.32f, 1.0f, 0.58f);
			}
			else
			{
				estadoIss = $"[ISS] SOBRE MARACAY{tagSim}  ·  BUSCA EN AZ {_iss.AzimutDeg:F0}° / ELEV {_iss.ElevacionDeg:F0}°  ·  ALT {_iss.AltitudKm:F0} km";
				colEstado = new Color(1.0f, 0.92f, 0.34f);
			}

			// Proyectar indicador hacia la ISS usando la posición 3D exacta proyectada en el cielo
			Vector3 issWorldPos = _iss.PosicionProyectadaActual.LengthSquared() > 1.0f
				? _iss.PosicionProyectadaActual
				: cam.GlobalPosition + _iss.DireccionCieloWorld * Mathf.Clamp(cam.Far * 0.78f, 115.0f, 780.0f);
			bool detras = cam.IsPositionBehind(issWorldPos);
			Vector2 scr = cam.UnprojectPosition(issWorldPos);
			if (!detras && scr.X >= 40 && scr.X <= vp.X - 40 && scr.Y >= 40 && scr.Y <= vp.Y - 40)
			{
				float boxR = (_iss.ModeloMaterializado ? 34.0f : 20.0f) * uiSc;
				_lienzo.DrawRect(new Rect2(scr - new Vector2(boxR, boxR), new Vector2(boxR * 2, boxR * 2)), colEstado, false, 2.4f);
				if (font != null)
				{
					_lienzo.DrawString(font, scr + new Vector2(boxR + 8, 6), $"ISS ({_iss.AltitudKm:F0} km)", HorizontalAlignment.Left, -1, Mathf.RoundToInt(17.0f * uiSc), colEstado);
				}
			}
			else
			{
				Vector2 dirGuia = detras ? -(scr - mid) : (scr - mid);
				if (dirGuia.LengthSquared() < 1.0f) dirGuia = Vector2.Up;
				dirGuia = dirGuia.Normalized();
				Vector2 posFlecha = mid + dirGuia * (rLente * 0.84f);
				Vector2 perp = new Vector2(-dirGuia.Y, dirGuia.X);
				var tri = new Vector2[]
				{
					posFlecha + dirGuia * (18.0f * uiSc),
					posFlecha - dirGuia * (11.0f * uiSc) + perp * (11.0f * uiSc),
					posFlecha - dirGuia * (11.0f * uiSc) - perp * (11.0f * uiSc)
				};
				_lienzo.DrawColoredPolygon(tri, new Color(1.0f, 0.90f, 0.28f, 0.95f));
				if (font != null)
				{
					_lienzo.DrawString(font, posFlecha - new Vector2(30 * uiSc, -26 * uiSc), "ISS", HorizontalAlignment.Left, -1, Mathf.RoundToInt(18.0f * uiSc), new Color(1.0f, 0.94f, 0.42f));
				}
			}
		}
		else
		{
			estadoIss = $"[ISS] EN VIVO: Lat {_iss.LatitudActual:F1}° Lon {_iss.LongitudActual:F1}° · Alt {_iss.AltitudKm:F0} km · {_iss.VelocidadKmh:F0} km/h · Bajo horizonte (Elev {_iss.ElevacionDeg:F0}°) — Pulsa [F9] / PASO ISS";
			colEstado = new Color(0.82f, 0.93f, 1.0f);
		}

		if (font != null)
		{
			float padScB = _esMovil ? 1.0f : Mathf.Clamp(uiSc, 0.45f, 1.2f);
			int fsB = AjustarFuente(estadoIss, Mathf.RoundToInt(18.0f * uiSc), vp.X - 36.0f);
			Vector2 szB = font.GetStringSize(estadoIss, HorizontalAlignment.Left, -1, fsB);
			float yInfo = vp.Y - (20.0f * uiSc);
			_lienzo.DrawRect(new Rect2((vp.X - szB.X) * 0.5f - 14.0f * padScB, yInfo - fsB - 4.0f * padScB, szB.X + 28.0f * padScB, fsB + 12.0f * padScB), new Color(0.02f, 0.04f, 0.08f, 0.88f), true);
			_lienzo.DrawString(font, new Vector2((vp.X - szB.X) * 0.5f, yInfo), estadoIss, HorizontalAlignment.Left, -1, fsB, colEstado);
		}
	}

	private void DibujarMascaraExteriorBinocular(Vector2 vp, Vector2 cIzq, Vector2 cDer, float r, Color osc)
	{
		float sepX = (cDer.X - cIzq.X) * 0.5f;
		float angInter = Mathf.Acos(Mathf.Clamp(sepX / Mathf.Max(1.0f, r), -1.0f, 1.0f));
		float rOut = vp.Length();

		// Tira exterior alrededor del arco izquierdo
		DibujarAnilloExterior(cIzq, r, rOut, angInter, Mathf.Tau - angInter, 36, osc);
		// Tira exterior alrededor del arco derecho
		DibujarAnilloExterior(cDer, r, rOut, -Mathf.Pi + angInter, Mathf.Pi - angInter, 36, osc);
		// Cuñas superior e inferior del puente central entre ambos lentes
		Vector2 mid = vp * 0.5f;
		float yInter = Mathf.Sin(angInter) * r;
		var cunaSup = new Vector2[]
		{
			new Vector2(mid.X, mid.Y - yInter),
			cIzq + new Vector2(Mathf.Cos(-angInter) * r, Mathf.Sin(-angInter) * r),
			new Vector2(cIzq.X, 0),
			new Vector2(cDer.X, 0),
			cDer + new Vector2(Mathf.Cos(-Mathf.Pi + angInter) * r, Mathf.Sin(-Mathf.Pi + angInter) * r)
		};
		_lienzo.DrawColoredPolygon(cunaSup, osc);
		var cunaInf = new Vector2[]
		{
			new Vector2(mid.X, mid.Y + yInter),
			cDer + new Vector2(Mathf.Cos(Mathf.Pi - angInter) * r, Mathf.Sin(Mathf.Pi - angInter) * r),
			new Vector2(cDer.X, vp.Y),
			new Vector2(cIzq.X, vp.Y),
			cIzq + new Vector2(Mathf.Cos(angInter) * r, Mathf.Sin(angInter) * r)
		};
		_lienzo.DrawColoredPolygon(cunaInf, osc);
	}

	private void DibujarAnilloExterior(Vector2 c, float rIn, float rOut, float a0, float a1, int segs, Color col)
	{
		for (int i = 0; i < segs; i++)
		{
			float t0 = a0 + (a1 - a0) * (i / (float)segs);
			float t1 = a0 + (a1 - a0) * ((i + 1) / (float)segs);
			Vector2 d0 = new Vector2(Mathf.Cos(t0), Mathf.Sin(t0));
			Vector2 d1 = new Vector2(Mathf.Cos(t1), Mathf.Sin(t1));
			var quad = new Vector2[]
			{
				c + d0 * rIn,
				c + d1 * rIn,
				c + d1 * rOut,
				c + d0 * rOut
			};
			_lienzo.DrawColoredPolygon(quad, col);
		}
	}
}

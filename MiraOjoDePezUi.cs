using Godot;
using System;

/// <summary>
/// Sistema de Mira Óptica "Ojo de Pez" Picture-in-Picture (PiP) realista:
/// - Exclusivo para armas que incluyen su propia mira óptica (ver regla .agents/rules/mira-ojo-de-pez.md).
/// - La cámara principal del jugador conserva visión normal 1x (FOV 75°) alrededor de la mira,
///   mientras un SubViewport + Camera3D secundario renderiza la imagen ampliada dentro del cristal
///   con shader GLSL de curvatura ojo de pez, aberración cromática radial, relieve ocular y retícula Mil-Dot.
/// - Cuando no se hace zoom (1x), el SubViewport queda en UpdateMode.Disabled (0 costo de GPU/FPS).
/// </summary>
public partial class MiraOjoDePezUi : CanvasLayer
{
	public sealed class ConfigMiraOptica
	{
		public string NombreOptica { get; init; } = "OPTICS";
		public float FovMin { get; init; } = 8.0f;
		public float FovActivacion { get; init; } = 71.5f;
		public float FuerzaOjoDePez { get; init; } = 0.36f;
		public float AberracionCromatica { get; init; } = 0.010f;
		public float RadioRelativoAlto { get; init; } = 0.34f;
	}

	public bool Activa { get; private set; } = false;
	public float FovActual { get; private set; } = 75.0f;
	public float OpacidadActual { get; private set; } = 0.0f;

	private bool _esMovil = false;
	private SubViewport _subViewport;
	private Camera3D _camaraOptica;
	private ColorRect _lenteRect;
	private ShaderMaterial _matLente;
	private Control _reticulaControl;

	private ConfigMiraOptica _configActual;
	private float _multiplicadorZoom = 1.0f;
	private float _distanciaBlancoM = -1.0f;
	private float _azimutDeg = 0.0f;
	private float _vientoKmh = 0.0f;
	private float _vientoRelAng = 0.0f;
	private string _vientoTag = "";
	private Vector2 _desfaseOjoSuave = Vector2.Zero;

	public void ActualizarInfoViento(Vector3 vientoMundo, Vector3 camForward, Vector3 camRight)
	{
		float spdMs = new Vector2(vientoMundo.X, vientoMundo.Z).Length();
		_vientoKmh = spdMs * 3.6f;
		if (_vientoKmh < 8.0f)
		{
			_vientoTag = "";
			return;
		}
		Vector3 dirV = new Vector3(vientoMundo.X, 0.0f, vientoMundo.Z) / Mathf.Max(0.01f, spdMs);
		Vector3 fwdH = new Vector3(camForward.X, 0.0f, camForward.Z);
		fwdH = fwdH.LengthSquared() > 0.001f ? fwdH.Normalized() : Vector3.Forward;
		Vector3 rgtH = new Vector3(camRight.X, 0.0f, camRight.Z);
		rgtH = rgtH.LengthSquared() > 0.001f ? rgtH.Normalized() : Vector3.Right;
		float dFwd = dirV.Dot(fwdH);
		float dLat = dirV.Dot(rgtH);
		_vientoRelAng = Mathf.Atan2(dLat, dFwd);
		if (Mathf.Abs(dFwd) > 0.78f) _vientoTag = dFwd < 0.0f ? "CONTRA" : "FAVOR";
		else if (Mathf.Abs(dLat) > 0.50f) _vientoTag = dLat > 0.0f ? "LAT →" : "← LAT";
		else _vientoTag = dFwd < 0.0f ? "CONTRA" : "FAVOR";
	}
	private float _nvgNivel = 0.0f;
	private Vector2 _ultimoTamVp = Vector2.Zero;
	private float _diametroLentePx = 360.0f;

	private static readonly string[] PuntosCardinales = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };

	private static string ObtenerPuntoCardinal(float azDeg)
	{
		float norm = ((azDeg % 360.0f) + 360.0f) % 360.0f;
		int idx = ((int)Mathf.Floor((norm + 22.5f) / 45.0f)) & 7;
		return PuntosCardinales[idx];
	}

	public void Inicializar(bool esMovil)
	{
		_esMovil = esMovil;
		Name = "MiraOjoDePezUi";
		// Layer 8: por encima del mundo 3D y NVG (Layer 5), pero por debajo del HUD principal y controles táctiles (Layer 10)
		Layer = 8;

		int resLente = _esMovil ? 208 : (GestorGraficosMaracay.EsGpuIntegradaActual ? 240 : 512);
		_subViewport = new SubViewport
		{
			Name = "ViewportMiraOpticaPiP",
			Size = new Vector2I(resLente, resLente),
			OwnWorld3D = false,
			TransparentBg = false,
			Msaa3D = Viewport.Msaa.Disabled,
			PositionalShadowAtlasSize = 0,
			UseOcclusionCulling = true,
			MeshLodThreshold = _esMovil ? 3.6f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 3.2f : 1.0f),
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
		};
		AddChild(_subViewport);

		_camaraOptica = new Camera3D
		{
			Name = "CamaraMiraOpticaPiP",
			Current = true,
			Fov = 30.0f,
			Near = 0.22f,
			Far = _esMovil ? 280.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 360.0f : 1450.0f)
		};
		_subViewport.AddChild(_camaraOptica);

		_lenteRect = new ColorRect
		{
			Name = "LenteOjoDePez",
			Color = Colors.White,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		var sh = ResourceLoader.Load<Shader>("res://shaders/mira_ojo_de_pez.gdshader");
		if (sh != null)
		{
			_matLente = new ShaderMaterial { Shader = sh };
			_matLente.SetShaderParameter("tex_mira", _subViewport.GetTexture());
			_matLente.SetShaderParameter("fuerza_ojo_pez", 0.36f);
			_matLente.SetShaderParameter("aberracion", 0.010f);
			_matLente.SetShaderParameter("opacidad", 0.0f);
			_matLente.SetShaderParameter("nvg_activo", 0.0f);
			_matLente.SetShaderParameter("desfase_ojo", Vector2.Zero);
			_lenteRect.Material = _matLente;
		}
		AddChild(_lenteRect);

		_reticulaControl = new Control
		{
			Name = "ReticulaMiraOptica",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		_reticulaControl.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_reticulaControl.Draw += DibujarReticulaOptica;
		AddChild(_reticulaControl);

		Visible = false;
	}

	public void DesactivarInmediato()
	{
		Activa = false;
		OpacidadActual = 0.0f;
		FovActual = 75.0f;
		_multiplicadorZoom = 1.0f;
		_distanciaBlancoM = -1.0f;
		_desfaseOjoSuave = Vector2.Zero;
		if (_subViewport != null) _subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		if (_lenteRect != null) _lenteRect.Visible = false;
		if (_reticulaControl != null) _reticulaControl.Visible = false;
		Visible = false;
	}

	public void Actualizar(
		float dt,
		bool debeEstarActiva,
		ConfigMiraOptica config,
		Camera3D camaraPrincipal,
		Vector3 origenOpticaMundo,
		float fovObjetivo,
		float fovNormal,
		float sacudida,
		float nvgNivel,
		float distanciaBlancoM)
	{
		if (_subViewport == null || _camaraOptica == null || _lenteRect == null) return;

		_configActual = config;
		_nvgNivel = nvgNivel;
		_distanciaBlancoM = distanciaBlancoM;

		float targetOp = (debeEstarActiva && config != null && camaraPrincipal != null) ? 1.0f : 0.0f;
		OpacidadActual = Mathf.MoveToward(OpacidadActual, targetOp, dt * (targetOp > 0.5f ? 8.5f : 11.0f));
		Activa = debeEstarActiva && config != null && camaraPrincipal != null;

		if (OpacidadActual <= 0.004f)
		{
			if (Visible)
			{
				_subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
				_lenteRect.Visible = false;
				_reticulaControl.Visible = false;
				Visible = false;
			}
			FovActual = fovNormal;
			_multiplicadorZoom = 1.0f;
			return;
		}

		// Asegurar que comparte exactamente el World3D en vivo del mapa principal
		World3D mundo3D = camaraPrincipal.GetWorld3D();
		if (mundo3D != null && _subViewport.World3D != mundo3D)
		{
			_subViewport.World3D = mundo3D;
		}

		if (!Visible)
		{
			Visible = true;
			_lenteRect.Visible = true;
			_reticulaControl.Visible = true;
			FovActual = Mathf.Clamp(fovObjetivo, config.FovMin, fovNormal);
		}

		_subViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

		float fovClamp = Mathf.Clamp(fovObjetivo, config.FovMin, fovNormal);
		FovActual = Mathf.Lerp(FovActual, fovClamp, Mathf.Clamp(dt * 15.0f, 0.0f, 1.0f));
		_multiplicadorZoom = fovNormal / Mathf.Max(config.FovMin, FovActual);

		// Alinear cámara óptica con la línea exacta de tiro (evita que el avatar en 3ªP tape la mira!)
		_camaraOptica.GlobalTransform = new Transform3D(camaraPrincipal.GlobalTransform.Basis, origenOpticaMundo);
		_camaraOptica.Fov = FovActual;
		_camaraOptica.CullMask = camaraPrincipal.CullMask;
		_camaraOptica.Environment = camaraPrincipal.Environment;
		_camaraOptica.Attributes = camaraPrincipal.Attributes;
		_camaraOptica.Far = _esMovil
			? 280.0f
			: (GestorGraficosMaracay.EsGpuIntegradaActual ? 360.0f : Mathf.Max(camaraPrincipal.Far, 1450.0f));

		Vector3 fwdCam = -camaraPrincipal.GlobalTransform.Basis.Z;
		float az = Mathf.RadToDeg(Mathf.Atan2(fwdCam.X, -fwdCam.Z));
		if (az < 0.0f) az += 360.0f;
		_azimutDeg = az;

		// Escala y centrado circular perfecto del lente en pantalla (dejando el fondo periférico libre en 1x)
		Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280.0f, 720.0f);
		float radioRel = config.RadioRelativoAlto;
		float radioPx = Mathf.Clamp(Mathf.Min(vp.X * 0.36f, vp.Y * radioRel), 120.0f, vp.Y * 0.43f);
		// Al acercar zoom, el lente crece suavemente un 6% para dar sensación orgánica de acercar el ojo a la mira
		float factorAcercar = Mathf.Clamp((_multiplicadorZoom - 1.0f) / 8.0f, 0.0f, 1.0f);
		float escalaPop = Mathf.Lerp(0.88f, 1.0f, OpacidadActual) * (1.0f + factorAcercar * 0.06f);
		_diametroLentePx = radioPx * 2.0f * escalaPop;

		Vector2 tamRect = new Vector2(_diametroLentePx, _diametroLentePx);
		Vector2 posRect = (vp - tamRect) * 0.5f;
		if (_ultimoTamVp != vp || (_lenteRect.Size - tamRect).LengthSquared() > 0.25f)
		{
			_ultimoTamVp = vp;
			_lenteRect.Position = posRect;
			_lenteRect.Size = tamRect;
		}
		else
		{
			_lenteRect.Position = posRect;
		}

		// Paralaje ocular sutil con retroceso/respiración
		float tNow = Time.GetTicksMsec() * 0.001f;
		Vector2 objDesf = new Vector2(
			Mathf.Sin(tNow * 1.45f) * 0.012f,
			Mathf.Cos(tNow * 1.10f) * 0.012f - sacudida * 0.07f
		);
		_desfaseOjoSuave = _desfaseOjoSuave.Lerp(objDesf, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

		if (_matLente != null)
		{
			_matLente.SetShaderParameter("tex_mira", _subViewport.GetTexture());
			_matLente.SetShaderParameter("fuerza_ojo_pez", config.FuerzaOjoDePez);
			_matLente.SetShaderParameter("aberracion", config.AberracionCromatica);
			_matLente.SetShaderParameter("opacidad", OpacidadActual);
			_matLente.SetShaderParameter("nvg_activo", _nvgNivel);
			_matLente.SetShaderParameter("desfase_ojo", _desfaseOjoSuave);
		}

		_reticulaControl.QueueRedraw();
	}

	private void DibujarReticulaOptica()
	{
		if (OpacidadActual <= 0.01f || _reticulaControl == null) return;
		Vector2 vp = _reticulaControl.Size;
		if (vp.X < 64.0f || vp.Y < 64.0f) return;

		Vector2 c = vp * 0.5f;
		float rVidrio = _diametroLentePx * 0.5f * 0.942f;
		float a = OpacidadActual;

		Color colPoste = new Color(0.02f, 0.025f, 0.03f, 0.95f * a);
		Color colHilo = new Color(0.03f, 0.035f, 0.045f, 0.90f * a);
		Color colHiloLuz = _nvgNivel > 0.25f
			? new Color(0.32f, 1.0f, 0.45f, 0.85f * a)
			: new Color(1.0f, 0.22f, 0.16f, 0.90f * a);
		Color colAro = new Color(0.08f, 0.10f, 0.12f, 0.72f * a);

		// Hilos finos de retícula Mil-Dot de borde a borde dentro del cristal
		float rExterior = rVidrio * 0.985f;
		float rPosteInicio = rVidrio * 0.48f;
		float rGapCentro = rVidrio * 0.045f;

		// Líneas delgadas horizontales y verticales
		_reticulaControl.DrawLine(new Vector2(c.X - rExterior, c.Y), new Vector2(c.X - rGapCentro, c.Y), colHilo, 1.35f, true);
		_reticulaControl.DrawLine(new Vector2(c.X + rGapCentro, c.Y), new Vector2(c.X + rExterior, c.Y), colHilo, 1.35f, true);
		_reticulaControl.DrawLine(new Vector2(c.X, c.Y - rExterior), new Vector2(c.X, c.Y - rGapCentro), colHilo, 1.35f, true);
		_reticulaControl.DrawLine(new Vector2(c.X, c.Y + rGapCentro), new Vector2(c.X, c.Y + rExterior), colHilo, 1.35f, true);

		// Postes exteriores gruesos tipo óptica militar Mil-Dot (izquierda, derecha, abajo)
		float grosorPoste = Mathf.Clamp(rVidrio * 0.022f, 2.6f, 5.2f);
		_reticulaControl.DrawLine(new Vector2(c.X - rExterior, c.Y), new Vector2(c.X - rPosteInicio, c.Y), colPoste, grosorPoste, true);
		_reticulaControl.DrawLine(new Vector2(c.X + rPosteInicio, c.Y), new Vector2(c.X + rExterior, c.Y), colPoste, grosorPoste, true);
		_reticulaControl.DrawLine(new Vector2(c.X, c.Y + rPosteInicio), new Vector2(c.X, c.Y + rExterior), colPoste, grosorPoste, true);

		// Marcas Mil-Dot y compensación balística (BDC)
		float pasoMil = rVidrio * 0.095f;
		for (int i = 1; i <= 4; i++)
		{
			float off = pasoMil * i;
			float dotR = Mathf.Clamp(rVidrio * 0.011f, 1.8f, 2.8f);
			// Puntos horizontales
			_reticulaControl.DrawCircle(new Vector2(c.X - off, c.Y), dotR, colPoste);
			_reticulaControl.DrawCircle(new Vector2(c.X + off, c.Y), dotR, colPoste);
			// Puntos verticales superiores
			_reticulaControl.DrawCircle(new Vector2(c.X, c.Y - off), dotR, colPoste);
			// Barras BDC inferiores (más anchas cuanto mayor caída)
			float bdcW = Mathf.Lerp(rVidrio * 0.048f, rVidrio * 0.020f, (i - 1) / 3.0f);
			_reticulaControl.DrawLine(new Vector2(c.X - bdcW, c.Y + off), new Vector2(c.X + bdcW, c.Y + off), colPoste, 1.8f, true);
		}

		// Punto central iluminado (precisión láser en el centro exacto de impacto)
		_reticulaControl.DrawCircle(c, Mathf.Clamp(rVidrio * 0.014f, 2.2f, 3.4f), colHiloLuz);
		_reticulaControl.DrawCircle(c, 1.2f, new Color(1.0f, 0.94f, 0.88f, 0.95f * a));

		// Aro interior fino del vidrio
		_reticulaControl.DrawArc(c, rVidrio, 0.0f, Mathf.Tau, 64, colAro, 2.0f, true);

		// Telemetría óptica compacta + brújula cardinal dentro del cristal (zoom, distancia láser y puntos cardinales)
		Font font = ThemeDB.FallbackFont;
		if (font != null)
		{
			string nomOpt = _configActual?.NombreOptica ?? "OPTICS";
			string distTxt = _distanciaBlancoM > 0.5f ? $"{_distanciaBlancoM:F0} m" : "--- m";
			string card = ObtenerPuntoCardinal(_azimutDeg);
			string info = $"{_multiplicadorZoom:F1}x  ·  {distTxt}  ·  {_azimutDeg:F0}° {card}";
			int fs = Mathf.Clamp(Mathf.RoundToInt(rVidrio * 0.078f), _esMovil ? 11 : 8, 17);
			Vector2 sz = font.GetStringSize(info, HorizontalAlignment.Left, -1, fs);
			Vector2 posTxt = new Vector2(c.X - sz.X * 0.5f, c.Y + rVidrio * 0.83f);

			Color colInfo = _nvgNivel > 0.25f
				? new Color(0.45f, 1.0f, 0.55f, 0.95f * a)
				: new Color(0.95f, 0.98f, 1.0f, 0.94f * a);
			_reticulaControl.DrawString(font, posTxt + new Vector2(1.0f, 1.0f), info, HorizontalAlignment.Left, -1, fs, new Color(0, 0, 0, 0.88f * a));
			_reticulaControl.DrawString(font, posTxt, info, HorizontalAlignment.Left, -1, fs, colInfo);

			if (_vientoKmh >= 8.0f && !string.IsNullOrEmpty(_vientoTag))
			{
				string wInfo = $"VIENTO {_vientoKmh:F0} km/h · {_vientoTag}";
				int fsW = Mathf.Clamp(Mathf.RoundToInt(rVidrio * 0.064f), _esMovil ? 10 : 7, 14);
				Vector2 szW = font.GetStringSize(wInfo, HorizontalAlignment.Left, -1, fsW);
				Vector2 posW = new Vector2(c.X - szW.X * 0.5f, posTxt.Y - fs - 4.0f);
				Color colW = _vientoKmh >= 60.0f
					? new Color(1.0f, 0.52f, 0.24f, 0.96f * a)
					: new Color(0.72f, 0.90f, 1.0f, 0.92f * a);
				_reticulaControl.DrawString(font, posW + new Vector2(1.0f, 1.0f), wInfo, HorizontalAlignment.Left, -1, fsW, new Color(0, 0, 0, 0.88f * a));
				_reticulaControl.DrawString(font, posW, wInfo, HorizontalAlignment.Left, -1, fsW, colW);

				Vector2 cw = new Vector2(posW.X - 13.0f, posW.Y - fsW * 0.34f);
				Vector2 dv = new Vector2(Mathf.Sin(_vientoRelAng), -Mathf.Cos(_vientoRelAng));
				Vector2 pv = new Vector2(-dv.Y, dv.X);
				_reticulaControl.DrawLine(cw - dv * 6.0f, cw + dv * 6.0f, colW, 1.8f, true);
				_reticulaControl.DrawColoredPolygon(new[] { cw + dv * 7.5f, cw + dv * 1.5f + pv * 3.8f, cw + dv * 1.5f - pv * 3.8f }, colW);
			}

			int fsTop = Mathf.Clamp(Mathf.RoundToInt(rVidrio * 0.060f), _esMovil ? 10 : 7, 14);
			Vector2 szTop = font.GetStringSize(nomOpt, HorizontalAlignment.Left, -1, fsTop);
			Vector2 posTop = new Vector2(c.X - szTop.X * 0.5f, c.Y - rVidrio * 0.80f);
			_reticulaControl.DrawString(font, posTop + new Vector2(1.0f, 1.0f), nomOpt, HorizontalAlignment.Left, -1, fsTop, new Color(0, 0, 0, 0.80f * a));
			_reticulaControl.DrawString(font, posTop, nomOpt, HorizontalAlignment.Left, -1, fsTop, new Color(0.76f, 0.92f, 1.0f, 0.78f * a));

			// Cinta de brújula óptica compacta en el arco superior del lente (N, NE, E, SE, S, SO, O, NO)
			float yComp = c.Y - rVidrio * 0.62f;
			float halfW = rVidrio * 0.56f;
			float xMinC = c.X - halfW;
			float xMaxC = c.X + halfW;
			const float rangoDeg = 55.0f;
			float pxPerDeg = halfW / rangoDeg;

			Color colBaseC = _nvgNivel > 0.25f
				? new Color(0.38f, 1.0f, 0.52f, 0.65f * a)
				: new Color(0.72f, 0.92f, 1.0f, 0.62f * a);
			_reticulaControl.DrawLine(new Vector2(xMinC, yComp), new Vector2(xMaxC, yComp), colBaseC, 1.2f, true);

			int degMin = Mathf.FloorToInt((_azimutDeg - rangoDeg) / 15.0f) * 15;
			int degMax = Mathf.CeilToInt((_azimutDeg + rangoDeg) / 15.0f) * 15;
			int fsCard = Mathf.Clamp(Mathf.RoundToInt(rVidrio * 0.072f), _esMovil ? 11 : 8, 15);
			int fsInter = Mathf.Clamp(Mathf.RoundToInt(rVidrio * 0.058f), _esMovil ? 9 : 7, 12);

			for (int d = degMin; d <= degMax; d += 15)
			{
				float diff = d - _azimutDeg;
				float x = c.X + diff * pxPerDeg;
				if (x < xMinC + 4.0f || x > xMaxC - 4.0f) continue;

				float fade = Mathf.Clamp((1.0f - Mathf.Abs(diff) / rangoDeg) * 2.0f, 0.12f, 1.0f) * a;
				int dm = ((d % 360) + 360) % 360;
				bool esPpal = (dm % 90) == 0;
				bool esInter = (dm % 45) == 0 && !esPpal;
				float tickH = esPpal ? 6.0f : (esInter ? 4.5f : 3.0f);
				Color colT = dm == 0
					? new Color(1.0f, 0.86f, 0.28f, fade)
					: (_nvgNivel > 0.25f ? new Color(0.42f, 1.0f, 0.54f, fade) : new Color(0.86f, 0.96f, 1.0f, fade));
				_reticulaControl.DrawLine(new Vector2(x, yComp - tickH), new Vector2(x, yComp), colT, esPpal ? 1.6f : 1.1f, true);

				string lbl = dm switch
				{
					0 => "N", 45 => "NE", 90 => "E", 135 => "SE",
					180 => "S", 225 => "SO", 270 => "O", 315 => "NO",
					_ => null
				};
				if (lbl != null)
				{
					int fsL = esPpal ? fsCard : fsInter;
					Vector2 szL = font.GetStringSize(lbl, HorizontalAlignment.Left, -1, fsL);
					Vector2 posL = new Vector2(x - szL.X * 0.5f, yComp - tickH - 2.0f);
					_reticulaControl.DrawString(font, posL + new Vector2(1.0f, 1.0f), lbl, HorizontalAlignment.Left, -1, fsL, new Color(0, 0, 0, 0.88f * fade));
					_reticulaControl.DrawString(font, posL, lbl, HorizontalAlignment.Left, -1, fsL, colT);
				}
			}

			// Marca triangular central sobre la cinta cardinal
			Color colMarca = _nvgNivel > 0.25f
				? new Color(0.45f, 1.0f, 0.55f, 0.95f * a)
				: new Color(1.0f, 0.86f, 0.28f, 0.95f * a);
			_reticulaControl.DrawColoredPolygon(new[]
			{
				new Vector2(c.X, yComp + 1.0f),
				new Vector2(c.X - 4.0f, yComp + 6.5f),
				new Vector2(c.X + 4.0f, yComp + 6.5f)
			}, colMarca);
		}
	}
}

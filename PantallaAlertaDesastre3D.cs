using Godot;
using System;

/// <summary>
/// Pantalla holográfica 3D flotante delante del avatar para Alertas de Desastres Extremos:
/// - Muestra letras de alto contraste, gráficos animados (radar de impacto, flecha de procedencia,
///   perfil de caída del meteorito, sismógrafo en vivo, mapa de incendios, animación del eclipse solar),
///   cuenta regresiva, coordenadas GPS exactas y nombre de calle/sector.
/// - Renderiza mediante SubViewport solo cuando está visible (0 costo GPU en clima normal).
/// </summary>
public partial class PantallaAlertaDesastre3D : Node3D
{
	public enum ModoAlerta
	{
		Oculta = 0,
		Meteorito = 1,
		Terremoto = 2,
		Incendios = 3,
		Eclipse = 4,
		Apocalipsis = 5
	}

	public sealed class DatosAlerta
	{
		public ModoAlerta Modo = ModoAlerta.Oculta;
		public string Titulo = "ALERTA ROJA · DEFENSA CIVIL";
		public string Subtitulo = "MARACAY · SECTOR 5";
		public string Procedencia = "NORESTE (045°)";
		public string LugarExacto = "La Coromoto, Maracay";
		public string CoordenadasGps = "10.25960° N · 67.61872° W";
		public string LineaEstado = "🛡 ESCUDO PERSONAL DEL AVATAR ACTIVO";
		public float TiempoRestanteSeg = 0.0f;
		public float DuracionTotalSeg = 18.0f;
		public float DistanciaMetros = 0.0f;
		public float AzimutOrigenRad = 0.0f;      // De dónde viene (mundo XZ)
		public float RumboImpactoRelRad = 0.0f;   // Ángulo del impacto relativo a la mirada del jugador
		public float Intensidad01 = 1.0f;         // Progreso/intensidad (0..1)
		public int ConteoFocos = 0;               // Incendios / edificios tragados / magnitud
		public float TemperaturaC = 28.0f;
		public bool ImpactoOcurrido = false;
	}

	public DatosAlerta Datos { get; } = new();
	public bool Activa { get; private set; } = false;

	private SubViewport _vp;
	private CanvasAlertaControl _canvas;
	private Node3D _pivote;
	private MeshInstance3D _quadPantalla;
	private StandardMaterial3D _matPantalla;
	private StandardMaterial3D _matMarco;
	private float _escalaAnim = 0.0f;
	private float _tiempo = 0.0f;
	private float _acumRedraw = 0.0f;
	private bool _poseInicializada = false;

	public override void _Ready()
	{
		Name = "PantallaAlertaDesastre3D";
		Visible = false;

		_vp = new SubViewport
		{
			Name = "SubViewportAlertaDesastre",
			Size = new Vector2I(760, 440),
			TransparentBg = true,
			HandleInputLocally = false,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
		};
		AddChild(_vp);

		_canvas = new CanvasAlertaControl(this);
		_canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_vp.AddChild(_canvas);

		_pivote = new Node3D { Name = "PivoteHoloAlerta" };
		AddChild(_pivote);

		_matPantalla = new StandardMaterial3D
		{
			AlbedoTexture = _vp.GetTexture(),
			AlbedoColor = Colors.White,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
			NoDepthTest = true,
			RenderPriority = 12
		};

		const float anchoM = 1.18f;
		const float altoM = 0.68f;
		_quadPantalla = new MeshInstance3D
		{
			Name = "QuadPantallaAlerta",
			Mesh = new QuadMesh { Size = new Vector2(anchoM, altoM) },
			MaterialOverride = _matPantalla,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_pivote.AddChild(_quadPantalla);

		// Marco holográfico luminoso 3D (4 barras finas)
		_matMarco = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.24f, 0.16f, 0.92f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.28f, 0.14f),
			EmissionEnergyMultiplier = 2.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			NoDepthTest = true,
			RenderPriority = 11
		};
		var box = new BoxMesh { Size = Vector3.One };
		void AgregarBarra(string nom, Vector3 pos, Vector3 esc)
		{
			_pivote.AddChild(new MeshInstance3D
			{
				Name = nom,
				Mesh = box,
				MaterialOverride = _matMarco,
				Position = pos,
				Scale = esc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		float g = 0.014f;
		AgregarBarra("MarcoTop", new Vector3(0.0f, altoM * 0.5f + g * 0.5f, -0.004f), new Vector3(anchoM + g * 2.0f, g, 0.012f));
		AgregarBarra("MarcoBot", new Vector3(0.0f, -altoM * 0.5f - g * 0.5f, -0.004f), new Vector3(anchoM + g * 2.0f, g, 0.012f));
		AgregarBarra("MarcoIzq", new Vector3(-anchoM * 0.5f - g * 0.5f, 0.0f, -0.004f), new Vector3(g, altoM, 0.012f));
		AgregarBarra("MarcoDer", new Vector3(anchoM * 0.5f + g * 0.5f, 0.0f, -0.004f), new Vector3(g, altoM, 0.012f));
	}

	public void Mostrar(ModoAlerta modo)
	{
		Datos.Modo = modo;
		Activa = modo != ModoAlerta.Oculta;
		Visible = Activa;
		if (_vp != null)
		{
			_vp.RenderTargetUpdateMode = Activa ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
		}
		if (Activa)
		{
			_poseInicializada = false;
			_canvas?.QueueRedraw();
		}
	}

	public void Ocultar()
	{
		Mostrar(ModoAlerta.Oculta);
	}

	public void ActualizarPoseYAnimacion(float dt, Jugador jugador, Camera3D cam)
	{
		if (!Activa || cam == null || !IsInstanceValid(cam))
		{
			if (_escalaAnim > 0.01f)
			{
				_escalaAnim = Mathf.MoveToward(_escalaAnim, 0.0f, dt * 5.0f);
				if (_pivote != null) _pivote.Scale = Vector3.One * _escalaAnim;
			}
			return;
		}

		// Ocultar temporalmente si el usuario está en menús pesados (mapa grande / binoculares)
		bool ocultarPorMenu = jugador != null && IsInstanceValid(jugador) && (jugador.EnModoGeneral || jugador.EnModoAr);
		Visible = !ocultarPorMenu;
		if (ocultarPorMenu) return;

		_tiempo += dt;
		_escalaAnim = Mathf.MoveToward(_escalaAnim, 1.0f, dt * 4.2f);

		// Posicionar suavemente flotando delante del avatar/cámara (lado superior-izquierdo frontal para nunca tapar la mira ni el cielo)
		Vector3 fwd = -cam.GlobalTransform.Basis.Z;
		Vector3 right = cam.GlobalTransform.Basis.X;
		Vector3 up = cam.GlobalTransform.Basis.Y;

		bool es3P = jugador != null && IsInstanceValid(jugador) && jugador.EnTerceraPersona && !jugador.EnVehiculo && !jugador.EnModoDron;
		float dist = es3P ? 2.15f : 1.72f;
		float offX = es3P ? -0.44f : -0.34f;
		float offY = es3P ? 0.34f : 0.25f;
		float flotacion = Mathf.Sin(_tiempo * 2.8f) * 0.014f;

		Vector3 targetPos = cam.GlobalPosition + fwd * dist + right * offX + up * (offY + flotacion);
		Basis targetBasis = Basis.LookingAt(targetPos - cam.GlobalPosition, up);
		// Ligera inclinación holográfica hacia el centro visual
		targetBasis = targetBasis * Basis.FromEuler(new Vector3(0.05f, -0.18f, 0.0f));

		if (!_poseInicializada)
		{
			GlobalPosition = targetPos;
			GlobalBasis = targetBasis;
			_poseInicializada = true;
		}
		else
		{
			float k = Mathf.Clamp(dt * 11.5f, 0.0f, 1.0f);
			GlobalPosition = GlobalPosition.Lerp(targetPos, k);
			GlobalBasis = GlobalBasis.Slerp(targetBasis, k).Orthonormalized();
		}

		if (_pivote != null)
		{
			float s = 0.86f * _escalaAnim;
			_pivote.Scale = new Vector3(s, s * Mathf.Clamp(_escalaAnim * 1.15f, 0.05f, 1.0f), 1.0f);
		}

		// Color pulsante del marco 3D según desastre
		if (_matMarco != null)
		{
			float pulso = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(_tiempo * (Datos.TiempoRestanteSeg > 0.0f && Datos.TiempoRestanteSeg < 6.0f ? 12.0f : 5.2f)));
			Color colBase = Datos.Modo switch
			{
				ModoAlerta.Meteorito => new Color(1.0f, 0.16f, 0.12f),
				ModoAlerta.Terremoto => new Color(1.0f, 0.45f, 0.10f),
				ModoAlerta.Incendios => new Color(1.0f, 0.52f, 0.08f),
				ModoAlerta.Eclipse => new Color(0.32f, 0.86f, 1.0f),
				_ => new Color(1.0f, 0.12f, 0.22f)
			};
			_matMarco.AlbedoColor = new Color(colBase.R, colBase.G, colBase.B, 0.88f);
			_matMarco.Emission = colBase;
			_matMarco.EmissionEnergyMultiplier = 1.4f + pulso * 2.2f;
		}

		// Redibujar canvas animado a ~24 FPS (súper fluido y ultra ligero en CPU)
		_acumRedraw += dt;
		if (_acumRedraw >= 0.042f)
		{
			_acumRedraw = 0.0f;
			_canvas?.QueueRedraw();
		}
	}

	private sealed partial class CanvasAlertaControl : Control
	{
		private readonly PantallaAlertaDesastre3D _owner;

		public CanvasAlertaControl(PantallaAlertaDesastre3D owner)
		{
			_owner = owner;
		}

		public override void _Draw()
		{
			var d = _owner.Datos;
			float t = _owner._tiempo;
			Vector2 sz = Size;
			if (sz.X < 100.0f || sz.Y < 100.0f) return;

			var font = ThemeDB.FallbackFont;
			bool urgente = d.Modo == ModoAlerta.Meteorito && !d.ImpactoOcurrido && d.TiempoRestanteSeg < 6.0f;
			float flash = 0.5f + 0.5f * Mathf.Sin(t * (urgente ? 15.0f : 6.0f));

			Color acento = d.Modo switch
			{
				ModoAlerta.Meteorito => new Color(1.0f, 0.22f, 0.16f),
				ModoAlerta.Terremoto => new Color(1.0f, 0.56f, 0.14f),
				ModoAlerta.Incendios => new Color(1.0f, 0.46f, 0.10f),
				ModoAlerta.Eclipse => new Color(0.35f, 0.88f, 1.0f),
				_ => new Color(1.0f, 0.18f, 0.30f)
			};

			// 1. Fondo holográfico oscuro translúcido + cuadrícula + scanline animada
			DrawRect(new Rect2(0, 0, sz.X, sz.Y), new Color(0.02f, 0.04f, 0.08f, 0.86f), true);
			for (float gx = 24; gx < sz.X; gx += 38)
				DrawLine(new Vector2(gx, 56), new Vector2(gx, sz.Y - 34), new Color(acento.R, acento.G, acento.B, 0.07f), 1.0f);
			for (float gy = 68; gy < sz.Y - 34; gy += 34)
				DrawLine(new Vector2(10, gy), new Vector2(sz.X - 10, gy), new Color(acento.R, acento.G, acento.B, 0.07f), 1.0f);

			float scanY = 58.0f + ((t * 145.0f) % (sz.Y - 96.0f));
			DrawRect(new Rect2(0, scanY, sz.X, 4.0f), new Color(acento.R, acento.G, acento.B, 0.16f), true);

			// 2. Barra superior de Alerta con franjas diagonales animadas
			DrawRect(new Rect2(0, 0, sz.X, 56), new Color(acento.R * 0.45f, acento.G * 0.22f, acento.B * 0.22f, 0.94f), true);
			float stripeShift = (t * 48.0f) % 28.0f;
			for (float sx = -28.0f + stripeShift; sx < sz.X + 28.0f; sx += 28.0f)
			{
				Vector2[] poly =
				{
					new Vector2(sx, 0), new Vector2(sx + 12, 0),
					new Vector2(sx + 2, 10), new Vector2(sx - 10, 10)
				};
				DrawColoredPolygon(poly, new Color(acento.R, acento.G, acento.B, 0.55f + 0.35f * flash));
			}
			DrawLine(new Vector2(0, 56), new Vector2(sz.X, 56), acento, 2.5f);

			// Ícono sirena / alerta animado a la izquierda del encabezado
			Vector2 iconC = new Vector2(32, 33);
			DrawCircle(iconC, 13.0f + flash * 3.5f, new Color(acento.R, acento.G, acento.B, 0.28f));
			DrawArc(iconC, 12.0f, 0, Mathf.Tau, 20, acento, 2.4f);
			DrawString(font, new Vector2(26, 40), "!", HorizontalAlignment.Left, -1, 22, Colors.White);

			DrawString(font, new Vector2(56, 35), d.Titulo, HorizontalAlignment.Left, sz.X - 70, 22, Colors.White);
			DrawString(font, new Vector2(56, 51), d.Subtitulo, HorizontalAlignment.Left, sz.X - 70, 13, new Color(0.95f, 0.95f, 0.90f, 0.90f));

			// 3. PANEL IZQUIERDO: Visualizaciones gráficas animadas ("imágenes + animaciones")
			Rect2 panelVis = new Rect2(14, 68, 290, 326);
			DrawRect(panelVis, new Color(0.01f, 0.03f, 0.06f, 0.78f), true);
			DrawRect(panelVis, new Color(acento.R, acento.G, acento.B, 0.55f), false, 2.0f);

			if (d.Modo == ModoAlerta.Meteorito || d.Modo == ModoAlerta.Apocalipsis)
			{
				DibujarGraficoMeteorito(font, panelVis, d, t, acento, flash);
			}
			else if (d.Modo == ModoAlerta.Terremoto)
			{
				DibujarGraficoTerremoto(font, panelVis, d, t, acento);
			}
			else if (d.Modo == ModoAlerta.Incendios)
			{
				DibujarGraficoIncendios(font, panelVis, d, t, acento);
			}
			else if (d.Modo == ModoAlerta.Eclipse)
			{
				DibujarGraficoEclipse(font, panelVis, d, t, acento);
			}

			// 4. PANEL DERECHO: Cuenta regresiva, procedencia, lugar exacto y coordenadas GPS
			float rx = 318.0f;
			float rw = sz.X - rx - 14.0f;

			// Caja principal de cuenta regresiva / estado crítico
			Rect2 boxTimer = new Rect2(rx, 68, rw, 94);
			Color bgTimer = urgente
				? new Color(0.42f + 0.25f * flash, 0.05f, 0.05f, 0.92f)
				: new Color(0.08f, 0.06f, 0.10f, 0.88f);
			DrawRect(boxTimer, bgTimer, true);
			DrawRect(boxTimer, acento, false, 2.2f);

			string lblArriba;
			string lblGrande;
			if (d.Modo == ModoAlerta.Meteorito || (d.Modo == ModoAlerta.Apocalipsis && d.TiempoRestanteSeg > 0.0f))
			{
				lblArriba = d.ImpactoOcurrido ? "ESTADO DE COLISIÓN" : "CUENTA REGRESIVA PARA IMPACTO";
				lblGrande = d.ImpactoOcurrido ? "IMPACTO CONFIRMADO" : $"T - {d.TiempoRestanteSeg:00.0} s";
			}
			else if (d.Modo == ModoAlerta.Terremoto)
			{
				lblArriba = "ACTIVIDAD SÍSMICA EN MARACAY";
				lblGrande = $"MAGNITUD 8.6 Mw";
			}
			else if (d.Modo == ModoAlerta.Incendios)
			{
				lblArriba = "FOCOS ACTIVOS EN LA CIUDAD";
				lblGrande = $"{d.ConteoFocos} INCENDIOS";
			}
			else if (d.Modo == ModoAlerta.Eclipse)
			{
				lblArriba = "OCULTACIÓN DEL DISCO SOLAR";
				lblGrande = d.Intensidad01 >= 0.96f ? "100% TOTALIDAD" : $"{d.Intensidad01 * 100.0f:F1}% PARCIAL";
			}
			else
			{
				lblArriba = "NIVEL DE CATÁSTROFE";
				lblGrande = "APOCALIPSIS TOTAL";
			}

			DrawString(font, new Vector2(rx + 14, 92), lblArriba, HorizontalAlignment.Left, rw - 24, 13, new Color(1.0f, 0.85f, 0.65f));
			DrawString(font, new Vector2(rx + 14, 134), lblGrande, HorizontalAlignment.Left, rw - 24, 34, urgente ? new Color(1.0f, 0.92f, 0.35f) : Colors.White);

			// Barra de progreso animada dentro de la caja
			float prog = d.Modo == ModoAlerta.Meteorito && d.DuracionTotalSeg > 0.1f
				? Mathf.Clamp(1.0f - d.TiempoRestanteSeg / d.DuracionTotalSeg, 0.0f, 1.0f)
				: Mathf.Clamp(d.Intensidad01, 0.0f, 1.0f);
			DrawRect(new Rect2(rx + 14, 146, rw - 28, 8), new Color(0.18f, 0.22f, 0.28f, 0.9f), true);
			DrawRect(new Rect2(rx + 14, 146, (rw - 28) * prog, 8), acento, true);

			// Tarjetas de telemetría exacta
			void DibujarDato(float y, string clave, string valor, Color colVal)
			{
				DrawRect(new Rect2(rx, y, rw, 50), new Color(0.04f, 0.07f, 0.12f, 0.82f), true);
				DrawLine(new Vector2(rx, y), new Vector2(rx, y + 50), acento, 3.5f);
				DrawString(font, new Vector2(rx + 12, y + 18), clave, HorizontalAlignment.Left, rw - 20, 12, new Color(0.65f, 0.84f, 0.96f));
				DrawString(font, new Vector2(rx + 12, y + 40), valor, HorizontalAlignment.Left, rw - 20, 17, colVal);
			}

			DibujarDato(172, "PROCEDENCIA / DIRECCIÓN", d.Procedencia, new Color(1.0f, 0.88f, 0.45f));
			DibujarDato(228, "LUGAR EXACTO DE IMPACTO / ZONA", $"{d.LugarExacto} ({d.DistanciaMetros:F0} m)", Colors.White);
			DibujarDato(284, "COORDENADAS GPS EXACTAS", d.CoordenadasGps, new Color(0.42f, 1.0f, 0.84f));
			DibujarDato(340, "ESTADO DEL AVATAR · PROTOCOLO", d.LineaEstado, new Color(0.55f, 0.95f, 1.0f));

			// 5. Pie de pantalla con audio / sirena activa
			DrawRect(new Rect2(0, sz.Y - 34, sz.X, 34), new Color(0.03f, 0.05f, 0.09f, 0.95f), true);
			DrawLine(new Vector2(0, sz.Y - 34), new Vector2(sz.X, sz.Y - 34), new Color(acento.R, acento.G, acento.B, 0.65f), 1.5f);
			// Barras de ecualizador de audio animadas
			for (int b = 0; b < 8; b++)
			{
				float hBar = 4.0f + Mathf.Abs(Mathf.Sin(t * (9.0f + b * 2.1f) + b)) * 16.0f;
				DrawRect(new Rect2(14 + b * 7, sz.Y - 8 - hBar, 4, hBar), acento, true);
			}
			DrawString(font, new Vector2(82, sz.Y - 11), "🔊 TRANSMISIÓN DE EMERGENCIA ACTIVA · MARACAY SECTOR 5 · [N] CAMBIAR CLIMA", HorizontalAlignment.Left, sz.X - 96, 13, new Color(0.92f, 0.96f, 1.0f, 0.92f));
		}

		private void DibujarGraficoMeteorito(Font font, Rect2 r, DatosAlerta d, float t, Color acento, float flash)
		{
			// Mitad superior: Radar táctico de impacto con dirección de llegada animada
			Vector2 c = new Vector2(r.Position.X + r.Size.X * 0.5f, r.Position.Y + 108.0f);
			float rad = 82.0f;

			DrawCircle(c, rad, new Color(0.03f, 0.08f, 0.12f, 0.92f));
			DrawArc(c, rad, 0, Mathf.Tau, 32, new Color(acento.R, acento.G, acento.B, 0.65f), 1.8f);
			DrawArc(c, rad * 0.62f, 0, Mathf.Tau, 24, new Color(acento.R, acento.G, acento.B, 0.30f), 1.2f);
			DrawArc(c, rad * 0.30f, 0, Mathf.Tau, 20, new Color(acento.R, acento.G, acento.B, 0.30f), 1.2f);
			DrawLine(c + new Vector2(-rad, 0), c + new Vector2(rad, 0), new Color(0.3f, 0.7f, 0.8f, 0.25f), 1.0f);
			DrawLine(c + new Vector2(0, -rad), c + new Vector2(0, rad), new Color(0.3f, 0.7f, 0.8f, 0.25f), 1.0f);

			// Barrido giratorio del radar
			float sweep = t * 2.8f;
			DrawLine(c, c + new Vector2(Mathf.Cos(sweep), Mathf.Sin(sweep)) * rad, new Color(0.35f, 1.0f, 0.75f, 0.75f), 2.0f);

			// Zona de impacto relativa a la mirada del jugador (arriba = al frente)
			float angImp = d.RumboImpactoRelRad - Mathf.Pi * 0.5f;
			float distNorm = Mathf.Clamp(d.DistanciaMetros / 140.0f, 0.18f, 0.75f);
			Vector2 pImp = c + new Vector2(Mathf.Cos(angImp), Mathf.Sin(angImp)) * (rad * distNorm);

			// Onda roja pulsante sobre el punto de impacto
			float onda = (t * 1.4f) % 1.0f;
			DrawCircle(pImp, 8.0f + onda * 26.0f, new Color(1.0f, 0.22f, 0.12f, (1.0f - onda) * 0.55f));
			DrawCircle(pImp, 6.0f, new Color(1.0f, 0.30f, 0.15f, 0.95f));

			// Flecha animada del meteorito entrando hacia el punto de impacto
			float angOrig = d.AzimutOrigenRad - Mathf.Pi * 0.5f;
			Vector2 pBorde = c + new Vector2(Mathf.Cos(angOrig), Mathf.Sin(angOrig)) * (rad * 0.94f);
			DrawLine(pBorde, pImp, new Color(1.0f, 0.65f, 0.18f, 0.85f), 2.5f);
			float fracMet = d.DuracionTotalSeg > 0.1f ? Mathf.Clamp(1.0f - d.TiempoRestanteSeg / d.DuracionTotalSeg, 0.0f, 1.0f) : 0.5f;
			Vector2 pMet = pBorde.Lerp(pImp, fracMet);
			DrawCircle(pMet, 7.0f, new Color(1.0f, 0.92f, 0.45f));
			DrawCircle(pMet, 12.0f, new Color(1.0f, 0.42f, 0.10f, 0.45f + 0.3f * flash));

			// Triángulo del jugador en el centro
			Vector2[] triJug = { c + new Vector2(0, -8), c + new Vector2(-6, 6), c + new Vector2(6, 6) };
			DrawColoredPolygon(triJug, new Color(0.28f, 1.0f, 0.82f));
			DrawString(font, new Vector2(c.X - 6, r.Position.Y + 20), "N", HorizontalAlignment.Left, -1, 13, new Color(0.75f, 0.92f, 1.0f));

			// Mitad inferior: Perfil animado de caída del meteorito hacia los edificios de Maracay
			float py0 = r.Position.Y + 206.0f;
			float py1 = r.Position.Y + r.Size.Y - 12.0f;
			DrawLine(new Vector2(r.Position.X + 10, py0), new Vector2(r.Position.X + r.Size.X - 10, py0), new Color(acento.R, acento.G, acento.B, 0.35f), 1.2f);
			DrawString(font, new Vector2(r.Position.X + 12, py0 + 16), "PERFIL DE CAÍDA · VEL 18.4 km/s", HorizontalAlignment.Left, r.Size.X - 20, 11, new Color(1.0f, 0.82f, 0.55f));

			// Silueta de edificios de Maracay en la base
			float groundY = py1 - 6.0f;
			DrawLine(new Vector2(r.Position.X + 12, groundY), new Vector2(r.Position.X + r.Size.X - 12, groundY), new Color(0.55f, 0.65f, 0.72f), 2.0f);
			float[] hBlds = { 24, 38, 18, 46, 28, 34, 22, 40, 20, 30 };
			for (int i = 0; i < hBlds.Length; i++)
			{
				float bx = r.Position.X + 18 + i * 25;
				DrawRect(new Rect2(bx, groundY - hBlds[i], 18, hBlds[i]), new Color(0.18f, 0.26f, 0.34f, 0.9f), true);
			}

			// Bola de fuego descendiendo en tiempo real
			Vector2 startM = new Vector2(r.Position.X + 32, py0 + 26);
			Vector2 endM = new Vector2(r.Position.X + r.Size.X - 48, groundY - 6);
			Vector2 curM = startM.Lerp(endM, fracMet);
			Vector2 tailM = curM + (startM - endM).Normalized() * 44.0f;
			DrawLine(tailM, curM, new Color(1.0f, 0.36f, 0.08f, 0.85f), 7.0f);
			DrawLine(tailM.Lerp(curM, 0.45f), curM, new Color(1.0f, 0.90f, 0.42f, 0.95f), 3.5f);
			DrawCircle(curM, 8.5f, new Color(1.0f, 0.96f, 0.78f));
		}

		private void DibujarGraficoTerremoto(Font font, Rect2 r, DatosAlerta d, float t, Color acento)
		{
			DrawString(font, new Vector2(r.Position.X + 12, r.Position.Y + 22), "SISMÓGRAFO EN VIVO · ONDAS P/S", HorizontalAlignment.Left, r.Size.X - 20, 12, new Color(1.0f, 0.82f, 0.45f));

			// 3 trazas sísmicas animadas
			for (int ch = 0; ch < 3; ch++)
			{
				float cy = r.Position.Y + 56.0f + ch * 42.0f;
				DrawLine(new Vector2(r.Position.X + 10, cy), new Vector2(r.Position.X + r.Size.X - 10, cy), new Color(1.0f, 0.5f, 0.2f, 0.20f), 1.0f);
				Vector2 prev = new Vector2(r.Position.X + 12, cy);
				for (int i = 1; i <= 52; i++)
				{
					float u = i / 52.0f;
					float x = r.Position.X + 12.0f + u * (r.Size.X - 24.0f);
					float amp = (10.0f + 10.0f * d.Intensidad01) * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * 3.5f + u * 5.0f + ch)));
					float y = cy + Mathf.Sin(u * 42.0f - t * (16.0f + ch * 4.0f)) * amp * Mathf.Cos(u * 13.0f + t * 7.0f);
					Vector2 cur = new Vector2(x, y);
					DrawLine(prev, cur, ch == 1 ? new Color(1.0f, 0.28f, 0.16f) : acento, 2.0f);
					prev = cur;
				}
			}

			// Diagrama animado de grieta tragándose un edificio y un auto
			float gy = r.Position.Y + 230.0f;
			DrawString(font, new Vector2(r.Position.X + 12, gy - 16), "FALLA ABIERTA · HUNDIMIENTO ACTIVO", HorizontalAlignment.Left, r.Size.X - 20, 11, new Color(1.0f, 0.62f, 0.35f));
			float openW = 28.0f + 36.0f * d.Intensidad01;
			float midX = r.Position.X + r.Size.X * 0.5f;
			DrawRect(new Rect2(r.Position.X + 12, gy, (midX - openW * 0.5f) - (r.Position.X + 12), 78), new Color(0.24f, 0.20f, 0.16f), true);
			DrawRect(new Rect2(midX + openW * 0.5f, gy, (r.Position.X + r.Size.X - 12) - (midX + openW * 0.5f), 78), new Color(0.24f, 0.20f, 0.16f), true);

			// Edificio inclinándose hacia la grieta
			float sink = (t * 0.35f) % 1.0f;
			Vector2 bBase = new Vector2(midX - 6.0f, gy + 14.0f + sink * 36.0f);
			Vector2[] bPoly =
			{
				bBase + new Vector2(-18, -32), bBase + new Vector2(18, -22),
				bBase + new Vector2(8, 16), bBase + new Vector2(-28, 6)
			};
			DrawColoredPolygon(bPoly, new Color(0.65f, 0.58f, 0.50f, 0.92f));
			DrawLine(new Vector2(midX - openW * 0.5f, gy), new Vector2(midX - 8, gy + 76), new Color(1.0f, 0.38f, 0.12f), 2.2f);
			DrawLine(new Vector2(midX + openW * 0.5f, gy), new Vector2(midX + 8, gy + 76), new Color(1.0f, 0.38f, 0.12f), 2.2f);
		}

		private void DibujarGraficoIncendios(Font font, Rect2 r, DatosAlerta d, float t, Color acento)
		{
			DrawString(font, new Vector2(r.Position.X + 12, r.Position.Y + 22), "MAPA TÉRMICO · FOCOS URBANOS", HorizontalAlignment.Left, r.Size.X - 20, 12, new Color(1.0f, 0.80f, 0.40f));

			// Mapa cuadriculado con llamas pulsantes
			for (int i = 0; i < 9; i++)
			{
				float fx = r.Position.X + 46 + (i % 3) * 96 + Mathf.Sin(i * 2.3f) * 18;
				float fy = r.Position.Y + 76 + (i / 3) * 84 + Mathf.Cos(i * 1.9f) * 14;
				float p = 0.7f + 0.3f * Mathf.Sin(t * (7.0f + i) + i);
				DrawCircle(new Vector2(fx, fy), 26.0f * p, new Color(1.0f, 0.25f, 0.05f, 0.24f));
				DrawCircle(new Vector2(fx, fy), 12.0f * p, new Color(1.0f, 0.58f, 0.10f, 0.78f));
				DrawCircle(new Vector2(fx, fy - 4.0f), 5.5f * p, new Color(1.0f, 0.95f, 0.55f, 0.95f));
			}
		}

		private void DibujarGraficoEclipse(Font font, Rect2 r, DatosAlerta d, float t, Color acento)
		{
			DrawString(font, new Vector2(r.Position.X + 12, r.Position.Y + 22), "TELEMETRÍA ASTRONÓMICA · ECLIPSE", HorizontalAlignment.Left, r.Size.X - 20, 12, new Color(0.68f, 0.94f, 1.0f));
			Vector2 c = new Vector2(r.Position.X + r.Size.X * 0.5f, r.Position.Y + 148.0f);
			float radSol = 54.0f;

			// Estrellas en el fondo
			for (int i = 0; i < 18; i++)
			{
				float sx = r.Position.X + 18 + ((i * 67) % 254);
				float sy = r.Position.Y + 40 + ((i * 53) % 210);
				DrawCircle(new Vector2(sx, sy), 1.5f, new Color(0.85f, 0.92f, 1.0f, 0.35f + 0.55f * d.Intensidad01));
			}

			// Corona solar flameante
			float coro = Mathf.Clamp(d.Intensidad01, 0.0f, 1.0f);
			for (int k = 0; k < 24; k++)
			{
				float ang = k * (Mathf.Tau / 24.0f) + t * 0.25f;
				float len = radSol + (16.0f + 24.0f * coro) * (0.75f + 0.25f * Mathf.Sin(t * 4.0f + k * 1.7f));
				DrawLine(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radSol, c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len, new Color(0.82f, 0.94f, 1.0f, 0.20f + 0.55f * coro), 2.6f);
			}
			DrawCircle(c, radSol + 8.0f, new Color(1.0f, 0.88f, 0.65f, 0.25f + 0.35f * coro));
			DrawCircle(c, radSol, new Color(1.0f, 0.95f, 0.72f));

			// Disco lunar deslizándose sobre el Sol
			float offLuna = Mathf.Lerp(radSol * 1.85f, 0.0f, coro);
			Vector2 cLuna = c + new Vector2(offLuna, -offLuna * 0.22f);
			DrawCircle(cLuna, radSol - 1.0f, new Color(0.02f, 0.03f, 0.06f));
			DrawArc(c, radSol, 0, Mathf.Tau, 32, new Color(0.95f, 0.97f, 1.0f, 0.45f + 0.50f * coro), 2.2f);

			// Anillo de Diamante cerca de la totalidad (0.82..0.97)
			if (coro > 0.78f && coro < 0.98f)
			{
				Vector2 pDiam = c + new Vector2(-radSol * 0.88f, radSol * 0.36f);
				DrawCircle(pDiam, 14.0f, new Color(0.95f, 0.98f, 1.0f, 0.90f));
				DrawLine(pDiam + new Vector2(-24, 0), pDiam + new Vector2(24, 0), Colors.White, 2.2f);
				DrawLine(pDiam + new Vector2(0, -24), pDiam + new Vector2(0, 24), Colors.White, 2.2f);
			}

			DrawString(font, new Vector2(r.Position.X + 16, r.Position.Y + 266), $"TEMP: {d.TemperaturaC:F1} °C  (DESCENSO TÉRMICO)", HorizontalAlignment.Left, r.Size.X - 24, 13, new Color(0.55f, 0.92f, 1.0f));
			DrawString(font, new Vector2(r.Position.X + 16, r.Position.Y + 290), "LUCES URBANAS: AUTO · GRILLOS: ACTIVOS", HorizontalAlignment.Left, r.Size.X - 24, 12, new Color(0.95f, 0.85f, 0.55f));
		}
	}
}

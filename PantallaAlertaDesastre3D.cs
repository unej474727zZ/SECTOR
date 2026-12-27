using Godot;
using System;

/// <summary>
/// Pantalla holográfica 3D de Alertas de Desastres Extremos (ANCLADA FIJA EN EL MUNDO — JAMÁS sigue al avatar ni al dron):
/// - Al activarse se despliega fija justo delante de donde está parado el avatar/cámara.
/// - Si el jugador se mueve (a pie, vehículo o dron), desaparece de inmediato.
/// - Si el jugador permanece quieto escuchando, desaparece automáticamente en cuanto termina el relato de voz/radio.
/// - En impactos de meteorito muestra el lugar exacto, coordenadas GPS, flecha direccional y ruta paso a paso ("cómo llegar").
/// - Renderiza mediante SubViewport solo mientras está activa (0 costo GPU cuando está oculta).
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
		public string RutaComoLlegar = "";
		public string CoordenadasGps = "10.25960° N · 67.61872° W";
		public string LineaEstado = "🛡 ESCUDO PERSONAL DEL AVATAR ACTIVO";
		public float TiempoRestanteSeg = 0.0f;
		public float DuracionTotalSeg = 18.0f;
		public float DistanciaMetros = 0.0f;
		public float AzimutOrigenRad = 0.0f;      // De dónde viene (mundo XZ)
		public float RumboImpactoRelRad = 0.0f;   // Ángulo del impacto relativo a la mirada al desplegar
		public float Intensidad01 = 1.0f;
		public int ConteoFocos = 0;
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

	// Anclaje fijo en mundo (NO sigue al avatar!) + detección estricta de movimiento y fin de relato
	private bool _anclada = false;
	private Vector3 _posAnclaMundo = Vector3.Zero;
	private Basis _basisAnclaMundo = Basis.Identity;
	private Vector3 _posActorAlAnclar = Vector3.Zero;
	private float _tiempoAnclada = 0.0f;
	private float _duracionFallbackSeg = 12.0f;
	private bool _vioRelatoHablando = false;
	private float _tiempoSilencioTrasRelato = 0.0f;
	private bool _cerrando = false;

	public override void _Ready()
	{
		Name = "PantallaAlertaDesastre3D";
		Visible = false;

		_vp = new SubViewport
		{
			Name = "SubViewportAlertaDesastre",
			Size = new Vector2I(780, 460),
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

		const float anchoM = 1.22f;
		const float altoM = 0.72f;
		_quadPantalla = new MeshInstance3D
		{
			Name = "QuadPantallaAlerta",
			Mesh = new QuadMesh { Size = new Vector2(anchoM, altoM) },
			MaterialOverride = _matPantalla,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_pivote.AddChild(_quadPantalla);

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

	public void Mostrar(ModoAlerta modo, float duracionRelatoFallback = 12.0f)
	{
		Datos.Modo = modo;
		Activa = modo != ModoAlerta.Oculta;
		_cerrando = false;
		Visible = Activa;
		if (_vp != null)
		{
			_vp.RenderTargetUpdateMode = Activa ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
		}
		if (Activa)
		{
			_anclada = false;
			_tiempoAnclada = 0.0f;
			_vioRelatoHablando = false;
			_tiempoSilencioTrasRelato = 0.0f;
			_duracionFallbackSeg = Mathf.Clamp(duracionRelatoFallback, 6.0f, 20.0f);
			_escalaAnim = 0.05f;
			_canvas?.QueueRedraw();
		}
	}

	public void Ocultar()
	{
		Datos.Modo = ModoAlerta.Oculta;
		Activa = false;
		_cerrando = false;
		_anclada = false;
		_escalaAnim = 0.0f;
		Visible = false;
		if (_vp != null) _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
	}

	private void IniciarCierreSuave()
	{
		if (!Activa || _cerrando) return;
		_cerrando = true;
	}

	public void ActualizarPoseYAnimacion(float dt, Jugador jugador, Camera3D cam, bool relatoEnCurso)
	{
		if (!Activa || cam == null || !IsInstanceValid(cam))
		{
			if (Visible) Ocultar();
			return;
		}

		// Ocultar si el jugador abre mapa general o modo AR
		bool ocultarPorMenu = jugador != null && IsInstanceValid(jugador) && (jugador.EnModoGeneral || jugador.EnModoAr);
		if (ocultarPorMenu)
		{
			Visible = false;
			return;
		}
		Visible = true;

		_tiempo += dt;

		// Posición actual del actor (avatar a pie/vehículo o cámara del dron)
		Vector3 posActor = (jugador != null && IsInstanceValid(jugador) && !jugador.EnModoDron)
			? jugador.GlobalPosition
			: cam.GlobalPosition;

		// 1. ANCLAR UNA SOLA VEZ EN EL MUNDO DELANTE DEL AVATAR/CÁMARA (JAMÁS persigue ni sigue al jugador!)
		if (!_anclada)
		{
			Vector3 fwd = -cam.GlobalTransform.Basis.Z;
			Vector3 right = cam.GlobalTransform.Basis.X;
			Vector3 up = cam.GlobalTransform.Basis.Y;

			bool es3P = jugador != null && IsInstanceValid(jugador) && jugador.EnTerceraPersona && !jugador.EnVehiculo && !jugador.EnModoDron;
			float dist = es3P ? 2.25f : 1.78f;
			float offX = es3P ? -0.34f : -0.24f;
			float offY = es3P ? 0.34f : 0.22f;

			_posAnclaMundo = cam.GlobalPosition + fwd * dist + right * offX + up * offY;
			_basisAnclaMundo = Basis.LookingAt(_posAnclaMundo - cam.GlobalPosition, Vector3.Up)
				* Basis.FromEuler(new Vector3(0.04f, -0.12f, 0.0f));
			_posActorAlAnclar = posActor;
			_tiempoAnclada = 0.0f;
			_anclada = true;

			GlobalPosition = _posAnclaMundo;
			GlobalBasis = _basisAnclaMundo;
		}
		else
		{
			// Mantener la pantalla FIJA en el punto del mundo donde apareció (solo levitación sutil de 1 cm)
			float flotacion = Mathf.Sin(_tiempo * 2.6f) * 0.012f;
			GlobalPosition = _posAnclaMundo + Vector3.Up * flotacion;
			GlobalBasis = _basisAnclaMundo;
		}

		_tiempoAnclada += dt;

		// 2. REGLA ESTRICTA DE DESAPARICIÓN:
		//    (A) Si el avatar/dron SE MUEVE (incluso sin haber terminado el relato) -> DESAPARECE AL INSTANTE!
		//    (B) Si se queda quieto y EL RELATO TERMINA -> DESAPARECE AL INSTANTE!
		if (!_cerrando)
		{
			float distMov = posActor.DistanceTo(_posActorAlAnclar);
			bool movTeclado = _tiempoAnclada >= 0.32f && (
				Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.A) ||
				Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.D) ||
				Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.Down) ||
				Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.Right));

			if (distMov > 0.72f || (_tiempoAnclada >= 0.22f && distMov > 0.32f) || movTeclado)
			{
				IniciarCierreSuave();
			}
			else
			{
				if (relatoEnCurso)
				{
					_vioRelatoHablando = true;
					_tiempoSilencioTrasRelato = 0.0f;
				}
				else if (_vioRelatoHablando)
				{
					_tiempoSilencioTrasRelato += dt;
					if (_tiempoSilencioTrasRelato >= 0.55f)
					{
						IniciarCierreSuave();
					}
				}
				else if (_tiempoAnclada >= _duracionFallbackSeg)
				{
					IniciarCierreSuave();
				}
			}
		}

		// 3. Animación de apertura o cierre rápido (0.18s)
		if (_cerrando)
		{
			_escalaAnim = Mathf.MoveToward(_escalaAnim, 0.0f, dt * 6.5f);
			if (_pivote != null)
			{
				float s = 0.86f * _escalaAnim;
				_pivote.Scale = new Vector3(s, s * Mathf.Clamp(_escalaAnim * 1.15f, 0.02f, 1.0f), 1.0f);
			}
			if (_escalaAnim <= 0.02f)
			{
				Ocultar();
			}
			return;
		}

		_escalaAnim = Mathf.MoveToward(_escalaAnim, 1.0f, dt * 5.4f);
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
				ModoAlerta.Meteorito => Datos.ImpactoOcurrido ? new Color(1.0f, 0.55f, 0.10f) : new Color(1.0f, 0.16f, 0.12f),
				ModoAlerta.Terremoto => new Color(1.0f, 0.45f, 0.10f),
				ModoAlerta.Incendios => new Color(1.0f, 0.52f, 0.08f),
				ModoAlerta.Eclipse => new Color(0.32f, 0.86f, 1.0f),
				_ => new Color(1.0f, 0.12f, 0.22f)
			};
			_matMarco.AlbedoColor = new Color(colBase.R, colBase.G, colBase.B, 0.88f);
			_matMarco.Emission = colBase;
			_matMarco.EmissionEnergyMultiplier = 1.4f + pulso * 2.2f;
		}

		_acumRedraw += dt;
		if (_acumRedraw >= 0.045f)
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
				ModoAlerta.Meteorito => d.ImpactoOcurrido ? new Color(1.0f, 0.58f, 0.14f) : new Color(1.0f, 0.22f, 0.16f),
				ModoAlerta.Terremoto => new Color(1.0f, 0.56f, 0.14f),
				ModoAlerta.Incendios => new Color(1.0f, 0.46f, 0.10f),
				ModoAlerta.Eclipse => new Color(0.35f, 0.88f, 1.0f),
				_ => new Color(1.0f, 0.18f, 0.30f)
			};

			// 1. Fondo holográfico oscuro translúcido + cuadrícula + scanline animada
			DrawRect(new Rect2(0, 0, sz.X, sz.Y), new Color(0.02f, 0.04f, 0.08f, 0.88f), true);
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

			Vector2 iconC = new Vector2(32, 33);
			DrawCircle(iconC, 13.0f + flash * 3.5f, new Color(acento.R, acento.G, acento.B, 0.28f));
			DrawArc(iconC, 12.0f, 0, Mathf.Tau, 20, acento, 2.4f);
			DrawString(font, new Vector2(26, 40), "!", HorizontalAlignment.Left, -1, 22, Colors.White);

			DrawString(font, new Vector2(56, 35), d.Titulo, HorizontalAlignment.Left, sz.X - 70, 22, Colors.White);
			DrawString(font, new Vector2(56, 51), d.Subtitulo, HorizontalAlignment.Left, sz.X - 70, 13, new Color(0.95f, 0.95f, 0.90f, 0.90f));

			// 3. PANEL IZQUIERDO: Visualizaciones gráficas animadas (Radar + ruta directa al cráter / sismógrafo / fuego / eclipse)
			Rect2 panelVis = new Rect2(14, 68, 294, 344);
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

			// 4. PANEL DERECHO: Cuenta regresiva / impacto, lugar exacto, cómo llegar y GPS
			float rx = 322.0f;
			float rw = sz.X - rx - 14.0f;

			Rect2 boxTimer = new Rect2(rx, 68, rw, 94);
			Color bgTimer = urgente
				? new Color(0.42f + 0.25f * flash, 0.05f, 0.05f, 0.92f)
				: new Color(0.08f, 0.06f, 0.10f, 0.88f);
			DrawRect(boxTimer, bgTimer, true);
			DrawRect(boxTimer, acento, false, 2.2f);

			string lblArriba;
			string lblGrande;
			if (d.Modo == ModoAlerta.Meteorito || (d.Modo == ModoAlerta.Apocalipsis && (d.TiempoRestanteSeg > 0.0f || d.ImpactoOcurrido)))
			{
				lblArriba = d.ImpactoOcurrido ? "IMPACTO CONFIRMADO · UBICACIÓN DEL CRÁTER" : "CUENTA REGRESIVA PARA IMPACTO";
				lblGrande = d.ImpactoOcurrido ? $"CRÁTER A {d.DistanciaMetros:F0} m" : $"T - {d.TiempoRestanteSeg:00.0} s";
			}
			else if (d.Modo == ModoAlerta.Terremoto)
			{
				lblArriba = "ACTIVIDAD SÍSMICA EN MARACAY";
				lblGrande = "MAGNITUD 8.6 Mw";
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

			float prog = d.Modo == ModoAlerta.Meteorito && d.DuracionTotalSeg > 0.1f
				? (d.ImpactoOcurrido ? 1.0f : Mathf.Clamp(1.0f - d.TiempoRestanteSeg / d.DuracionTotalSeg, 0.0f, 1.0f))
				: Mathf.Clamp(d.Intensidad01, 0.0f, 1.0f);
			DrawRect(new Rect2(rx + 14, 146, rw - 28, 8), new Color(0.18f, 0.22f, 0.28f, 0.9f), true);
			DrawRect(new Rect2(rx + 14, 146, (rw - 28) * prog, 8), acento, true);

			void DibujarDato(float y, string clave, string valor, Color colVal)
			{
				DrawRect(new Rect2(rx, y, rw, 54), new Color(0.04f, 0.07f, 0.12f, 0.84f), true);
				DrawLine(new Vector2(rx, y), new Vector2(rx, y + 54), acento, 3.5f);
				DrawString(font, new Vector2(rx + 12, y + 18), clave, HorizontalAlignment.Left, rw - 20, 12, new Color(0.65f, 0.84f, 0.96f));
				DrawString(font, new Vector2(rx + 12, y + 41), valor, HorizontalAlignment.Left, rw - 20, 16, colVal);
			}

			if (d.Modo == ModoAlerta.Meteorito && d.ImpactoOcurrido)
			{
				DibujarDato(172, "LUGAR EXACTO DONDE CAYÓ", $"{d.LugarExacto} ({d.DistanciaMetros:F0} m)", new Color(1.0f, 0.88f, 0.42f));
				DibujarDato(232, "CÓMO LLEGAR DESDE TU POSICIÓN", string.IsNullOrEmpty(d.RutaComoLlegar) ? d.Procedencia : d.RutaComoLlegar, new Color(0.42f, 1.0f, 0.62f));
				DibujarDato(292, "COORDENADAS GPS DEL CRÁTER", d.CoordenadasGps, new Color(0.42f, 1.0f, 0.88f));
				DibujarDato(352, "ESTADO DE LA ZONA · DEFENSA CIVIL", d.LineaEstado, new Color(0.95f, 0.96f, 1.0f));
			}
			else
			{
				DibujarDato(172, "PROCEDENCIA / DIRECCIÓN", d.Procedencia, new Color(1.0f, 0.88f, 0.45f));
				DibujarDato(232, "LUGAR EXACTO DE IMPACTO / ZONA", $"{d.LugarExacto} ({d.DistanciaMetros:F0} m)", Colors.White);
				DibujarDato(292, "COORDENADAS GPS EXACTAS", d.CoordenadasGps, new Color(0.42f, 1.0f, 0.84f));
				DibujarDato(352, "ESTADO DEL AVATAR · PROTOCOLO", d.LineaEstado, new Color(0.55f, 0.95f, 1.0f));
			}

			// 5. Pie de pantalla con audio / aviso de autocierre al moverse
			DrawRect(new Rect2(0, sz.Y - 34, sz.X, 34), new Color(0.03f, 0.05f, 0.09f, 0.95f), true);
			DrawLine(new Vector2(0, sz.Y - 34), new Vector2(sz.X, sz.Y - 34), new Color(acento.R, acento.G, acento.B, 0.65f), 1.5f);
			for (int b = 0; b < 8; b++)
			{
				float hBar = 4.0f + Mathf.Abs(Mathf.Sin(t * (9.0f + b * 2.1f) + b)) * 16.0f;
				DrawRect(new Rect2(14 + b * 7, sz.Y - 8 - hBar, 4, hBar), acento, true);
			}
			DrawString(font, new Vector2(82, sz.Y - 11), "🔊 RADIO DEFENSA CIVIL ACTIVA · MUÉVETE PARA CERRAR ESTE VISOR", HorizontalAlignment.Left, sz.X - 96, 13, new Color(0.92f, 0.96f, 1.0f, 0.92f));
		}

		private void DibujarGraficoMeteorito(Font font, Rect2 r, DatosAlerta d, float t, Color acento, float flash)
		{
			Vector2 c = new Vector2(r.Position.X + r.Size.X * 0.5f, r.Position.Y + 112.0f);
			float rad = 84.0f;

			DrawCircle(c, rad, new Color(0.03f, 0.08f, 0.12f, 0.92f));
			DrawArc(c, rad, 0, Mathf.Tau, 32, new Color(acento.R, acento.G, acento.B, 0.65f), 1.8f);
			DrawArc(c, rad * 0.62f, 0, Mathf.Tau, 24, new Color(acento.R, acento.G, acento.B, 0.30f), 1.2f);
			DrawArc(c, rad * 0.30f, 0, Mathf.Tau, 20, new Color(acento.R, acento.G, acento.B, 0.30f), 1.2f);
			DrawLine(c + new Vector2(-rad, 0), c + new Vector2(rad, 0), new Color(0.3f, 0.7f, 0.8f, 0.25f), 1.0f);
			DrawLine(c + new Vector2(0, -rad), c + new Vector2(0, rad), new Color(0.3f, 0.7f, 0.8f, 0.25f), 1.0f);

			float sweep = t * 2.8f;
			DrawLine(c, c + new Vector2(Mathf.Cos(sweep), Mathf.Sin(sweep)) * rad, new Color(0.35f, 1.0f, 0.75f, 0.75f), 2.0f);

			float angImp = d.RumboImpactoRelRad - Mathf.Pi * 0.5f;
			float distNorm = Mathf.Clamp(d.DistanciaMetros / 145.0f, 0.22f, 0.78f);
			Vector2 pImp = c + new Vector2(Mathf.Cos(angImp), Mathf.Sin(angImp)) * (rad * distNorm);

			float onda = (t * 1.4f) % 1.0f;
			DrawCircle(pImp, 8.0f + onda * 26.0f, new Color(1.0f, 0.26f, 0.12f, (1.0f - onda) * 0.55f));
			DrawCircle(pImp, 7.0f, new Color(1.0f, 0.34f, 0.12f, 0.98f));

			if (d.ImpactoOcurrido)
			{
				// Flecha verde neón de RUTA DIRECTA desde el jugador hasta el punto exacto del cráter!
				Vector2 dirRuta = (pImp - c).Normalized();
				Vector2 perpRuta = new Vector2(-dirRuta.Y, dirRuta.X);
				Vector2 pFinFlecha = pImp - dirRuta * 10.0f;
				DrawLine(c + dirRuta * 10.0f, pFinFlecha, new Color(0.30f, 1.0f, 0.58f, 0.95f), 3.6f);
				Vector2[] punta =
				{
					pImp - dirRuta * 6.0f,
					pFinFlecha - dirRuta * 10.0f + perpRuta * 7.5f,
					pFinFlecha - dirRuta * 10.0f - perpRuta * 7.5f
				};
				DrawColoredPolygon(punta, new Color(0.35f, 1.0f, 0.65f));
			}
			else
			{
				// Trayectoria entrante del meteorito en el cielo
				float angOrig = d.AzimutOrigenRad - Mathf.Pi * 0.5f;
				Vector2 pBorde = c + new Vector2(Mathf.Cos(angOrig), Mathf.Sin(angOrig)) * (rad * 0.94f);
				DrawLine(pBorde, pImp, new Color(1.0f, 0.65f, 0.18f, 0.85f), 2.5f);
				float fracMet = d.DuracionTotalSeg > 0.1f ? Mathf.Clamp(1.0f - d.TiempoRestanteSeg / d.DuracionTotalSeg, 0.0f, 1.0f) : 0.5f;
				Vector2 pMet = pBorde.Lerp(pImp, fracMet);
				DrawCircle(pMet, 7.0f, new Color(1.0f, 0.92f, 0.45f));
				DrawCircle(pMet, 12.0f, new Color(1.0f, 0.42f, 0.10f, 0.45f + 0.3f * flash));
			}

			// Triángulo del jugador en el centro
			Vector2[] triJug = { c + new Vector2(0, -8), c + new Vector2(-6, 6), c + new Vector2(6, 6) };
			DrawColoredPolygon(triJug, new Color(0.28f, 1.0f, 0.82f));
			DrawString(font, new Vector2(c.X - 24, r.Position.Y + 20), "FRENTE", HorizontalAlignment.Left, -1, 11, new Color(0.75f, 0.92f, 1.0f));

			// Mitad inferior: Perfil de caída o diagrama de cráter + distancia
			float py0 = r.Position.Y + 214.0f;
			float py1 = r.Position.Y + r.Size.Y - 12.0f;
			DrawLine(new Vector2(r.Position.X + 10, py0), new Vector2(r.Position.X + r.Size.X - 10, py0), new Color(acento.R, acento.G, acento.B, 0.35f), 1.2f);
			DrawString(font, new Vector2(r.Position.X + 12, py0 + 18),
				d.ImpactoOcurrido ? $"CRÁTER ACTIVO · RUTA DIRECTA ({d.DistanciaMetros:F0} m)" : "PERFIL DE CAÍDA · VEL 18.4 km/s",
				HorizontalAlignment.Left, r.Size.X - 20, 11,
				d.ImpactoOcurrido ? new Color(0.45f, 1.0f, 0.65f) : new Color(1.0f, 0.82f, 0.55f));

			float groundY = py1 - 6.0f;
			DrawLine(new Vector2(r.Position.X + 12, groundY), new Vector2(r.Position.X + r.Size.X - 12, groundY), new Color(0.55f, 0.65f, 0.72f), 2.0f);
			float[] hBlds = { 24, 38, 18, 46, 28, 34, 22, 40, 20, 30 };
			for (int i = 0; i < hBlds.Length; i++)
			{
				float bx = r.Position.X + 18 + i * 25;
				DrawRect(new Rect2(bx, groundY - hBlds[i], 18, hBlds[i]), new Color(0.18f, 0.26f, 0.34f, 0.9f), true);
			}

			if (d.ImpactoOcurrido)
			{
				Vector2 craterPt = new Vector2(r.Position.X + r.Size.X - 58, groundY - 4);
				DrawCircle(craterPt, 24.0f + flash * 8.0f, new Color(1.0f, 0.38f, 0.08f, 0.38f));
				DrawCircle(craterPt, 12.0f, new Color(1.0f, 0.75f, 0.22f, 0.90f));
			}
			else
			{
				float fracMet = d.DuracionTotalSeg > 0.1f ? Mathf.Clamp(1.0f - d.TiempoRestanteSeg / d.DuracionTotalSeg, 0.0f, 1.0f) : 0.5f;
				Vector2 startM = new Vector2(r.Position.X + 32, py0 + 28);
				Vector2 endM = new Vector2(r.Position.X + r.Size.X - 48, groundY - 6);
				Vector2 curM = startM.Lerp(endM, fracMet);
				Vector2 tailM = curM + (startM - endM).Normalized() * 44.0f;
				DrawLine(tailM, curM, new Color(1.0f, 0.36f, 0.08f, 0.85f), 7.0f);
				DrawLine(tailM.Lerp(curM, 0.45f), curM, new Color(1.0f, 0.90f, 0.42f, 0.95f), 3.5f);
				DrawCircle(curM, 8.5f, new Color(1.0f, 0.96f, 0.78f));
			}
		}

		private void DibujarGraficoTerremoto(Font font, Rect2 r, DatosAlerta d, float t, Color acento)
		{
			DrawString(font, new Vector2(r.Position.X + 12, r.Position.Y + 22), "SISMÓGRAFO EN VIVO · ONDAS P/S", HorizontalAlignment.Left, r.Size.X - 20, 12, new Color(1.0f, 0.82f, 0.45f));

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

			float gy = r.Position.Y + 236.0f;
			DrawString(font, new Vector2(r.Position.X + 12, gy - 16), "FALLA ABIERTA · HUNDIMIENTO ACTIVO", HorizontalAlignment.Left, r.Size.X - 20, 11, new Color(1.0f, 0.62f, 0.35f));
			float openW = 28.0f + 36.0f * d.Intensidad01;
			float midX = r.Position.X + r.Size.X * 0.5f;
			DrawRect(new Rect2(r.Position.X + 12, gy, (midX - openW * 0.5f) - (r.Position.X + 12), 78), new Color(0.24f, 0.20f, 0.16f), true);
			DrawRect(new Rect2(midX + openW * 0.5f, gy, (r.Position.X + r.Size.X - 12) - (midX + openW * 0.5f), 78), new Color(0.24f, 0.20f, 0.16f), true);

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

			for (int i = 0; i < 18; i++)
			{
				float sx = r.Position.X + 18 + ((i * 67) % 254);
				float sy = r.Position.Y + 40 + ((i * 53) % 210);
				DrawCircle(new Vector2(sx, sy), 1.5f, new Color(0.85f, 0.92f, 1.0f, 0.35f + 0.55f * d.Intensidad01));
			}

			float coro = Mathf.Clamp(d.Intensidad01, 0.0f, 1.0f);
			for (int k = 0; k < 24; k++)
			{
				float ang = k * (Mathf.Tau / 24.0f) + t * 0.25f;
				float len = radSol + (16.0f + 24.0f * coro) * (0.75f + 0.25f * Mathf.Sin(t * 4.0f + k * 1.7f));
				DrawLine(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radSol, c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len, new Color(0.82f, 0.94f, 1.0f, 0.20f + 0.55f * coro), 2.6f);
			}
			DrawCircle(c, radSol + 8.0f, new Color(1.0f, 0.88f, 0.65f, 0.25f + 0.35f * coro));
			DrawCircle(c, radSol, new Color(1.0f, 0.95f, 0.72f));

			float offLuna = Mathf.Lerp(radSol * 1.85f, 0.0f, coro);
			Vector2 cLuna = c + new Vector2(offLuna, -offLuna * 0.22f);
			DrawCircle(cLuna, radSol - 1.0f, new Color(0.02f, 0.03f, 0.06f));
			DrawArc(c, radSol, 0, Mathf.Tau, 32, new Color(0.95f, 0.97f, 1.0f, 0.45f + 0.50f * coro), 2.2f);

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

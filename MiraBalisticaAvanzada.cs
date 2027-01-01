using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Mira Balística Avanzada (Sistema de Control de Tiro en tiempo real).
/// Se activa EXCLUSIVAMENTE en artillería pesada:
///   1. Dentro del Tanque T-72 (cañón 125mm: v=120 m/s, g=4.5 m/s², radio 14.5m, daño ~520)
///   2. Equipando RPG-7 (cohete HEAT: v=52 m/s, g=3.8 m/s², radio 8.0m, daño ~245)
///   3. Equipando Javelin ATGM (Top-Attack: ascenso +32m a 44 m/s y picada a 64 m/s, radio 11.2m, daño ~540)
///
/// Dibuja simultáneamente:
/// - Parábola / arco real 3D (1 solo draw call con ImmediateMesh en cinta orientada a cámara) + anillo del radio real de explosión.
/// - Retícula proyectada del punto REAL de impacto en pantalla (con línea guía desde la mira central e indicador si sale del zoom).
/// - Tarjeta táctica en vivo con coordenadas GPS, calle, distancia, tiempo de vuelo, daño aproximado y blanco/obstrucción.
/// </summary>
public partial class MiraBalisticaAvanzada : Control
{
	private enum ModoBalistico
	{
		Ninguno,
		Tanque125mm,
		Rpg7,
		JavelinAtgm
	}

	private Jugador _jugador;
	private Mundo _mundo;
	private GestorCombate _combate;
	private GestorDestruccion _gestor;
	private bool _esMovil = false;

	// Renderizado 3D en un único draw call (parábola + anillo de impacto + cruz 3D)
	private MeshInstance3D _nodoMesh3D;
	private ImmediateMesh _malla3D;
	private StandardMaterial3D _mat3D;
	private bool _superficieIniciada = false;

	// Buffers prealocados (cero GC por frame)
	private readonly List<Vector3> _puntos = new(96);
	private readonly Godot.Collections.Array<Rid> _excl = new();
	private PhysicsRayQueryParameters3D _rayQuery;

	// Estado de la simulación actual
	private ModoBalistico _modoActual = ModoBalistico.Ninguno;
	private bool _activo = false;
	private bool _impactoValido = false;
	private bool _impactoEnSuperficie = false;
	private bool _obstruido = false;
	private bool _esBlancoCritico = false;
	private bool _esBlancoExplosivo = false;
	private bool _esGasolinera = false;

	private Vector3 _puntoImpacto = Vector3.Zero;
	private Vector3 _normalImpacto = Vector3.Up;
	private float _distanciaImpacto = 0.0f;
	private float _tiempoVuelo = 0.0f;
	private float _caidaVertical = 0.0f;
	private float _radioExplosion = 14.5f;
	private float _danoBase = 520.0f;
	private int _hostilesEnRadio = 0;

	private string _tituloArma = "";
	private string _textoCoords = "";
	private string _textoCalle = "";
	private string _textoDano = "";
	private string _textoBlanco = "";

	// Proyección 2D en tiempo real (recalculada cada frame visual para suavidad total al mover/girar)
	private Vector2 _posImpacto2D = Vector2.Zero;
	private bool _impactoEnPantalla = false;
	private bool _impactoDetras = false;
	private float _faseAnim = 0.0f;
	private float _acumSim = 0.0f;
	private float _acumMetaTexto = 0.0f;

	private Font _fuente;
	private VBoxContainer _contenedorTexto;
	private Label _lblL1;
	private Label _lblL2;
	private Label _lblL3;
	private Label _lblL4;
	private Vector2 _anclaTexto2D = Vector2.Zero;
	private float _ultimaEscalaPc = -1.0f;

	private void AplicarEscalaPc(float esc)
	{
		if (_esMovil || _contenedorTexto == null) return;
		if (Mathf.Abs(esc - _ultimaEscalaPc) <= 0.005f) return;
		_ultimaEscalaPc = esc;

		int outSz = esc < 0.64f ? 2 : (esc < 0.86f ? 3 : 4);
		_contenedorTexto.AddThemeConstantOverride("separation", Math.Max(1, Mathf.RoundToInt(2.0f * esc)));
		_lblL1?.AddThemeFontSizeOverride("font_size", Math.Max(10, Mathf.RoundToInt(22.0f * esc)));
		_lblL2?.AddThemeFontSizeOverride("font_size", Math.Max(9, Mathf.RoundToInt(19.0f * esc)));
		_lblL3?.AddThemeFontSizeOverride("font_size", Math.Max(10, Mathf.RoundToInt(20.0f * esc)));
		_lblL4?.AddThemeFontSizeOverride("font_size", Math.Max(9, Mathf.RoundToInt(19.0f * esc)));
		_lblL1?.AddThemeConstantOverride("outline_size", outSz);
		_lblL2?.AddThemeConstantOverride("outline_size", outSz);
		_lblL3?.AddThemeConstantOverride("outline_size", outSz);
		_lblL4?.AddThemeConstantOverride("outline_size", outSz);
	}

	public void Configurar(Jugador jugador, Mundo mundo, GestorCombate combate, GestorDestruccion gestor, bool esMovil)
	{
		_jugador = jugador;
		_mundo = mundo;
		_combate = combate;
		_gestor = gestor;
		_esMovil = esMovil;
		CrearMalla3D();
		CrearEtiquetasFlotantes();
	}

	private void CrearEtiquetasFlotantes()
	{
		if (_contenedorTexto != null && GodotObject.IsInstanceValid(_contenedorTexto)) return;

		// Contraste dinámico compartido en PC (incluyendo Intel HD 4600) y móvil usando el BackBufferCopy único del HUD.
		var shContraste = ResourceLoader.Load<Shader>("res://shaders/texto_contraste_dinamico.gdshader");
		var matContraste = shContraste != null ? new ShaderMaterial { Shader = shContraste } : null;

		_contenedorTexto = new VBoxContainer
		{
			Name = "TextoBalisticoFlotante",
			MouseFilter = MouseFilterEnum.Ignore,
			Visible = false
		};
		_contenedorTexto.AddThemeConstantOverride("separation", _esMovil ? 3 : 2);

		Label CrearLinea(int tamPc, int tamMovil)
		{
			var lbl = new Label
			{
				MouseFilter = MouseFilterEnum.Ignore,
				HorizontalAlignment = HorizontalAlignment.Left
			};
			lbl.AddThemeFontSizeOverride("font_size", _esMovil ? tamMovil : tamPc);
			lbl.AddThemeConstantOverride("outline_size", 4);
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.96f));
			if (matContraste != null)
			{
				lbl.Material = matContraste;
			}
			else
			{
				lbl.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.45f));
				lbl.AddThemeConstantOverride("shadow_offset_x", 1);
				lbl.AddThemeConstantOverride("shadow_offset_y", 1);
			}
			_contenedorTexto.AddChild(lbl);
			return lbl;
		}

		_lblL1 = CrearLinea(22, 24);
		_lblL2 = CrearLinea(19, 21);
		_lblL3 = CrearLinea(20, 22);
		_lblL4 = CrearLinea(19, 21);
		AddChild(_contenedorTexto);
	}

	public override void _Ready()
	{
		Name = "MiraBalisticaAvanzada";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		_fuente = ThemeDB.FallbackFont;
		_rayQuery = new PhysicsRayQueryParameters3D();
	}

	public override void _ExitTree()
	{
		if (_nodoMesh3D != null && GodotObject.IsInstanceValid(_nodoMesh3D))
		{
			_nodoMesh3D.QueueFree();
		}
	}

	private void CrearMalla3D()
	{
		if (_mundo == null || (_nodoMesh3D != null && GodotObject.IsInstanceValid(_nodoMesh3D))) return;

		_malla3D = new ImmediateMesh();
		_mat3D = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			VertexColorUseAsAlbedo = true,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			NoDepthTest = false,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
		_nodoMesh3D = new MeshInstance3D
		{
			Name = "TrayectoriaBalistica3D",
			Mesh = _malla3D,
			MaterialOverride = _mat3D,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_mundo.AddChild(_nodoMesh3D);
	}

	public bool EstaActiva => _activo;

	private ModoBalistico DeterminarModoActivo()
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return ModoBalistico.Ninguno;
		if (_jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.EnModoCasual || _jugador.EnModoKungFu || _jugador.BinocularesActivos) return ModoBalistico.Ninguno;
		if (_jugador.EnTanque) return ModoBalistico.Tanque125mm;
		if (_jugador.EnVehiculo) return ModoBalistico.Ninguno;
		if (_jugador.ArmaActualEsRpg) return ModoBalistico.Rpg7;
		if (_jugador.ArmaActualEsAtgm) return ModoBalistico.JavelinAtgm;
		return ModoBalistico.Ninguno;
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		ModoBalistico modo = DeterminarModoActivo();

		if (modo == ModoBalistico.Ninguno)
		{
			if (_activo)
			{
				_activo = false;
				_modoActual = ModoBalistico.Ninguno;
				if (_nodoMesh3D != null && GodotObject.IsInstanceValid(_nodoMesh3D))
				{
					_nodoMesh3D.Visible = false;
				}
				if (_contenedorTexto != null && GodotObject.IsInstanceValid(_contenedorTexto))
				{
					_contenedorTexto.Visible = false;
				}
				QueueRedraw();
			}
			return;
		}

		bool cambioModo = modo != _modoActual || !_activo;
		_modoActual = modo;
		_activo = true;

		// Frecuencia de simulación: 30 Hz en móvil (cada tick físico) y ~45-60 Hz en PC
		_acumSim += dt;
		float intervalo = _esMovil ? 0.030f : 0.015f;
		if (!cambioModo && _acumSim < intervalo) return;
		_acumSim = 0.0f;

		var space = _mundo?.GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam == null) return;

		SimularTrayectoria(modo, space, cam, dt);
		ReconstruirMalla3D(cam);
	}

	public override void _Process(double delta)
	{
		if (!_activo) return;
		_faseAnim = (_faseAnim + (float)delta * 2.6f) % 1.0f;

		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam != null && _impactoValido)
		{
			_impactoDetras = cam.IsPositionBehind(_puntoImpacto);
			if (!_impactoDetras)
			{
				_posImpacto2D = cam.UnprojectPosition(_puntoImpacto);
				Vector2 vp = GetViewportRect().Size;
				_impactoEnPantalla = _posImpacto2D.X >= 14.0f && _posImpacto2D.X <= vp.X - 14.0f
								  && _posImpacto2D.Y >= 14.0f && _posImpacto2D.Y <= vp.Y - 14.0f;
			}
			else
			{
				_impactoEnPantalla = false;
			}
		}
		else
		{
			_impactoEnPantalla = false;
		}

		ActualizarEtiquetasFlotantes();
		QueueRedraw();
	}

	private void ActualizarEtiquetasFlotantes()
	{
		if (_contenedorTexto == null || !GodotObject.IsInstanceValid(_contenedorTexto)) return;
		if (!_activo || !_impactoValido)
		{
			_contenedorTexto.Visible = false;
			return;
		}

		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 80.0f || vp.Y < 80.0f)
		{
			_contenedorTexto.Visible = false;
			return;
		}

		float esc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		AplicarEscalaPc(esc);

		Vector2 centroPantalla = vp * 0.5f;
		if (_impactoEnPantalla && !_impactoDetras)
		{
			_anclaTexto2D = _posImpacto2D;
		}
		else
		{
			Vector2 dirFuera = _impactoDetras ? Vector2.Down : (_posImpacto2D - centroPantalla);
			if (dirFuera.LengthSquared() < 1.0f) dirFuera = Vector2.Down;
			dirFuera = dirFuera.Normalized();
			float mX = _esMovil ? 150.0f : 64.0f * esc;
			float mY = _esMovil ? 130.0f : 72.0f * esc;
			_anclaTexto2D = new Vector2(
				Mathf.Clamp(centroPantalla.X + dirFuera.X * (vp.X * 0.42f), mX, vp.X - mX),
				Mathf.Clamp(centroPantalla.Y + dirFuera.Y * (vp.Y * 0.42f), mY, vp.Y - mY)
			);
		}

		Color col = ObtenerColorTactico();
		Color colCoord = new Color(0.92f, 0.97f, 1.0f, 1.0f);
		Color colDano = new Color(1.0f, 0.94f, 0.30f, 1.0f);
		Color colBlanco = (_obstruido || _esBlancoCritico || _esBlancoExplosivo) ? col : new Color(0.94f, 0.98f, 0.95f, 1.0f);

		// En móvil (sin hint_screen_texture para mantener FPS altos): adaptar tinta/borde dinámicamente según día claro vs noche
		if (_esMovil || GestorGraficosMaracay.EsGpuIntegradaActual)
		{
			bool esDiaClaro = !(_mundo?.Clima?.LucesAutomaticasActivas ?? false);
			Color bordeMovil = esDiaClaro ? new Color(0.98f, 0.99f, 1.0f, 0.96f) : new Color(0.01f, 0.01f, 0.02f, 0.96f);
			if (esDiaClaro)
			{
				col = new Color(col.R * 0.45f, col.G * 0.42f, col.B * 0.45f, 1.0f);
				colCoord = new Color(0.05f, 0.08f, 0.16f, 1.0f);
				colDano = new Color(0.55f, 0.14f, 0.02f, 1.0f);
				colBlanco = (_obstruido || _esBlancoCritico || _esBlancoExplosivo) ? col : new Color(0.06f, 0.10f, 0.14f, 1.0f);
			}
			_lblL1.AddThemeColorOverride("font_outline_color", bordeMovil);
			_lblL2.AddThemeColorOverride("font_outline_color", bordeMovil);
			_lblL3.AddThemeColorOverride("font_outline_color", bordeMovil);
			_lblL4.AddThemeColorOverride("font_outline_color", bordeMovil);
		}

		_lblL1.Text = $"{_tituloArma}  ·  {_distanciaImpacto:F0} m  ·  {_tiempoVuelo:F1}s";
		_lblL2.Text = string.IsNullOrEmpty(_textoCalle) ? $"GPS: {_textoCoords}" : $"{_textoCoords}  ·  {_textoCalle}";
		_lblL3.Text = _textoDano;
		_lblL4.Text = _textoBlanco;

		_lblL1.AddThemeColorOverride("font_color", col);
		_lblL2.AddThemeColorOverride("font_color", colCoord);
		_lblL3.AddThemeColorOverride("font_color", colDano);
		_lblL4.AddThemeColorOverride("font_color", colBlanco);

		Vector2 tam = _contenedorTexto.GetCombinedMinimumSize();
		float boxW = Mathf.Max(220.0f * esc, tam.X);
		float boxH = Mathf.Max(88.0f * esc, tam.Y);

		bool ponerAIzquierda = _anclaTexto2D.X > vp.X * 0.54f;
		float sepX = 24.0f * esc;
		float ox = ponerAIzquierda ? (_anclaTexto2D.X - boxW - sepX) : (_anclaTexto2D.X + sepX);
		float oy = _anclaTexto2D.Y - boxH * 0.44f;

		float minX = _esMovil ? 150.0f : 18.0f * esc;
		float maxX = vp.X - boxW - (_esMovil ? 150.0f : 18.0f * esc);
		float minY = _esMovil ? 116.0f : 120.0f * esc;
		float maxY = vp.Y - boxH - (_esMovil ? 142.0f : 70.0f * esc);
		if (maxX < minX) { minX = 12.0f * esc; maxX = Mathf.Max(12.0f * esc, vp.X - boxW - 12.0f * esc); }
		if (maxY < minY) { minY = 64.0f * esc; maxY = Mathf.Max(64.0f * esc, vp.Y - boxH - 20.0f * esc); }

		_contenedorTexto.Position = new Vector2(Mathf.Clamp(ox, minX, maxX), Mathf.Clamp(oy, minY, maxY));
		_contenedorTexto.Visible = true;
	}

	private void SimularTrayectoria(ModoBalistico modo, PhysicsDirectSpaceState3D space, Camera3D cam, float dtAcum)
	{
		_puntos.Clear();
		_excl.Clear();
		_excl.Add(_jugador.GetRid());

		_impactoValido = false;
		_impactoEnSuperficie = false;
		_obstruido = false;
		_esBlancoCritico = false;
		_esBlancoExplosivo = false;
		_esGasolinera = false;
		_normalImpacto = Vector3.Up;
		_hostilesEnRadio = 0;

		Node colliderImpacto = null;
		Vector3 origenDisparo = Vector3.Zero;
		Vector3 dirDisparo = Vector3.Forward;

		// Paso físico exacto del motor para coincidencia milimétrica con la trayectoria real
		float dtPhys = 1.0f / Mathf.Max(20.0f, (float)Engine.PhysicsTicksPerSecond);

		if (modo == ModoBalistico.Tanque125mm)
		{
			var tanq = _jugador.TanqueActual;
			if (tanq == null || !GodotObject.IsInstanceValid(tanq)) return;
			if (!tanq.ObtenerDatosBalisticosCanon(out Vector3 baseTorreta, out Vector3 bocaOrigen, out Vector3 dirCanon, out _))
			{
				return;
			}

			_excl.Add(tanq.GetRid());
			origenDisparo = bocaOrigen;
			dirDisparo = dirCanon;
			_radioExplosion = 14.5f;
			_danoBase = 520.0f;
			_tituloArma = "T-80BVM 125mm HEAT";

			// Mismo chequeo de boca de cañón que DispararCanon125mm()
			_rayQuery.From = baseTorreta;
			_rayQuery.To = bocaOrigen;
			_rayQuery.Exclude = _excl;
			var hitBoca = space.IntersectRay(_rayQuery);
			if (hitBoca.Count > 0)
			{
				_puntoImpacto = hitBoca["position"].AsVector3();
				_normalImpacto = hitBoca["normal"].AsVector3();
				colliderImpacto = hitBoca["collider"].Obj as Node;
				_puntos.Add(baseTorreta);
				_puntos.Add(_puntoImpacto);
				_tiempoVuelo = 0.02f;
				_distanciaImpacto = baseTorreta.DistanceTo(_puntoImpacto);
				_caidaVertical = 0.0f;
				_impactoValido = true;
				_impactoEnSuperficie = true;
				_obstruido = true;
			}
			else
			{
				SimularParabolaExacta(space, bocaOrigen, dirCanon * 120.0f, gravedad: 4.5f, vidaMax: 3.2f, dtPhys, out colliderImpacto);
			}
		}
		else if (modo == ModoBalistico.Rpg7)
		{
			Vector3 dir = -cam.GlobalTransform.Basis.Z.Normalized();
			Vector3 origen = cam.GlobalPosition + dir * 1.0f + cam.GlobalTransform.Basis.X * 0.20f - Vector3.Up * 0.12f;
			origenDisparo = origen;
			dirDisparo = dir;
			_radioExplosion = 8.8f;
			_danoBase = 340.0f;
			_tituloArma = "RPG-7 HEAT";

			SimularParabolaExacta(space, origen, dir * 52.0f, gravedad: 3.8f, vidaMax: 4.5f, dtPhys, out colliderImpacto);
		}
		else if (modo == ModoBalistico.JavelinAtgm)
		{
			Vector3 dir = -cam.GlobalTransform.Basis.Z.Normalized();
			Vector3 oriRay = cam.GlobalPosition;
			Vector3 obj = oriRay + dir * 120.0f;
			_rayQuery.From = oriRay;
			_rayQuery.To = oriRay + dir * 380.0f;
			_rayQuery.Exclude = _excl;
			var hitLock = space.IntersectRay(_rayQuery);
			if (hitLock.Count > 0)
			{
				if (hitLock["collider"].Obj is TanqueT72 tanqLock)
					obj = tanqLock.GlobalPosition + Vector3.Up * 2.25f;
				else
					obj = hitLock["position"].AsVector3();
			}

			Vector3 origen = cam.GlobalPosition + dir * 1.1f + cam.GlobalTransform.Basis.X * 0.22f;
			origenDisparo = origen;
			dirDisparo = dir;
			_radioExplosion = 11.2f;
			_danoBase = 540.0f;
			_tituloArma = "JAVELIN ATGM";

			SimularAtgmExacto(space, origen, dir, obj, dtPhys, out colliderImpacto);
		}

		if (!_impactoValido) return;

		// Detectar obstrucción temprana para T-72 y RPG-7 (ej: poste/muro/techo pegado frente al tubo mientras apuntas lejos)
		if (modo != ModoBalistico.JavelinAtgm && !_obstruido && _distanciaImpacto < 14.0f)
		{
			Vector3 camDir = -cam.GlobalTransform.Basis.Z;
			_rayQuery.From = cam.GlobalPosition + camDir * 2.0f;
			_rayQuery.To = cam.GlobalPosition + camDir * 120.0f;
			_rayQuery.Exclude = _excl;
			var hitCam = space.IntersectRay(_rayQuery);
			float distCam = hitCam.Count > 0 ? cam.GlobalPosition.DistanceTo(hitCam["position"].AsVector3()) : 120.0f;
			if (distCam > _distanciaImpacto + 12.0f)
			{
				_obstruido = true;
			}
		}

		// Calcular caída vertical respecto a la línea recta de disparo en ese mismo rango
		Vector3 lineaRecta = origenDisparo + dirDisparo * _distanciaImpacto;
		_caidaVertical = Mathf.Max(0.0f, lineaRecta.Y - _puntoImpacto.Y);

		// Actualizar textos de coordenadas, calle, blanco y estimación de daño (~10-15 Hz para cero allocs innecesarias)
		_acumMetaTexto += Mathf.Max(dtAcum, 0.03f);
		if (_acumMetaTexto >= 0.06f || string.IsNullOrEmpty(_textoCoords))
		{
			_acumMetaTexto = 0.0f;
			ActualizarTelemetriaImpacto(colliderImpacto);
		}
	}

	private void SimularParabolaExacta(
		PhysicsDirectSpaceState3D space,
		Vector3 origen,
		Vector3 velInicial,
		float gravedad,
		float vidaMax,
		float dtPhys,
		out Node colliderHit)
	{
		colliderHit = null;
		Vector3 pos = origen;
		Vector3 vel = velInicial;
		float tiempo = 0.0f;

		_puntos.Add(pos);

		// Calcular subpasos dinámicamente para cubrir el 100% de vidaMax (4.5s RPG / 3.2s T-72)
		// tanto a 60 Hz (PC) como a 30 Hz (móvil), manteniendo exactitud 1:1 con los ticks físicos reales
		int totalTicks = Mathf.CeilToInt(vidaMax / dtPhys);
		int maxSegmentos = _esMovil ? 36 : 54;
		int subPasosPorRayo = Mathf.Max(1, Mathf.CeilToInt((float)totalTicks / maxSegmentos));

		for (int seg = 0; seg < maxSegmentos + 4 && tiempo < vidaMax; seg++)
		{
			Vector3 posInicioSeg = pos;
			float dtSegReal = 0.0f;
			for (int s = 0; s < subPasosPorRayo && tiempo < vidaMax; s++)
			{
				float paso = Mathf.Min(dtPhys, vidaMax - tiempo);
				tiempo += paso;
				dtSegReal += paso;
				vel += Vector3.Down * gravedad * paso;
				pos += vel * paso;
			}

			_rayQuery.From = posInicioSeg;
			_rayQuery.To = pos;
			_rayQuery.Exclude = _excl;
			var hit = space.IntersectRay(_rayQuery);
			if (hit.Count > 0)
			{
				Vector3 hp = hit["position"].AsVector3();
				float segLen = posInicioSeg.DistanceTo(pos);
				float frac = segLen > 0.001f
					? Mathf.Clamp(posInicioSeg.DistanceTo(hp) / segLen, 0.0f, 1.0f)
					: 1.0f;
				_tiempoVuelo = Mathf.Max(0.02f, tiempo - dtSegReal * (1.0f - frac));
				_puntoImpacto = hp;
				_normalImpacto = hit["normal"].AsVector3();
				colliderHit = hit["collider"].Obj as Node;
				_puntos.Add(hp);
				_distanciaImpacto = origen.DistanceTo(hp);
				_impactoValido = true;
				_impactoEnSuperficie = true;
				return;
			}

			_puntos.Add(pos);
		}

		// Llegó al límite real de alcance en aire abierto (ej. apuntando al cielo)
		_puntoImpacto = pos;
		_normalImpacto = Vector3.Up;
		_tiempoVuelo = tiempo;
		_distanciaImpacto = origen.DistanceTo(pos);
		_impactoValido = true;
		_impactoEnSuperficie = false;
	}

	private void SimularAtgmExacto(
		PhysicsDirectSpaceState3D space,
		Vector3 origen,
		Vector3 dirCam,
		Vector3 objetivo,
		float dtPhys,
		out Node colliderHit)
	{
		colliderHit = null;
		Vector3 pos = origen;
		Vector3 vel = (dirCam.Normalized() + Vector3.Up * 0.85f).Normalized() * 42.0f;
		Vector3 apex = objetivo + Vector3.Up * 32.0f;
		bool enPicada = false;
		float edad = 0.0f;
		const float vidaMax = 8.5f;

		_puntos.Add(pos);

		int totalTicks = Mathf.CeilToInt(vidaMax / dtPhys);
		int maxSegmentos = _esMovil ? 44 : 68;
		int subPasosPorRayo = Mathf.Max(1, Mathf.CeilToInt((float)totalTicks / maxSegmentos));

		for (int seg = 0; seg < maxSegmentos + 4 && edad < vidaMax; seg++)
		{
			Vector3 posInicioSeg = pos;
			bool llegoObjetivo = false;

			for (int s = 0; s < subPasosPorRayo && edad < vidaMax; s++)
			{
				float paso = Mathf.Min(dtPhys, vidaMax - edad);
				edad += paso;

				Vector3 targetActual = enPicada ? objetivo : apex;
				if (!enPicada && (new Vector2(pos.X - objetivo.X, pos.Z - objetivo.Z).Length() < 12.0f || edad >= 0.95f))
				{
					enPicada = true;
					targetActual = objetivo;
				}

				Vector3 dirDeseada = (targetActual - pos).Normalized();
				float speed = enPicada ? 64.0f : 44.0f;
				vel = vel.Normalized().Lerp(dirDeseada, Mathf.Clamp(paso * 8.5f, 0.0f, 1.0f)).Normalized() * speed;
				pos += vel * paso;

				if (pos.DistanceSquaredTo(objetivo) < 2.2f * 2.2f)
				{
					llegoObjetivo = true;
					break;
				}
			}

			_rayQuery.From = posInicioSeg;
			_rayQuery.To = pos;
			_rayQuery.Exclude = _excl;
			var hit = space.IntersectRay(_rayQuery);
			if (hit.Count > 0)
			{
				Vector3 hp = hit["position"].AsVector3();
				_puntoImpacto = hp;
				_normalImpacto = hit["normal"].AsVector3();
				colliderHit = hit["collider"].Obj as Node;
				_puntos.Add(hp);
				_tiempoVuelo = edad;
				_distanciaImpacto = origen.DistanceTo(hp);
				_impactoValido = true;
				_impactoEnSuperficie = true;
				// Si un techo/edificio intermedio intercepta el misil lejos de donde fijamos blanco
				if (hp.DistanceTo(objetivo) > 6.5f)
				{
					_obstruido = true;
				}
				return;
			}

			_puntos.Add(pos);

			if (llegoObjetivo)
			{
				_puntoImpacto = objetivo;
				_normalImpacto = Vector3.Up;
				_tiempoVuelo = edad;
				_distanciaImpacto = origen.DistanceTo(objetivo);
				_impactoValido = true;
				_impactoEnSuperficie = true;
				return;
			}
		}

		_puntoImpacto = pos;
		_normalImpacto = Vector3.Up;
		_tiempoVuelo = edad;
		_distanciaImpacto = origen.DistanceTo(pos);
		_impactoValido = true;
		_impactoEnSuperficie = false;
	}

	private void ActualizarTelemetriaImpacto(Node col)
	{
		// 1. Coordenadas GPS reales y calle del punto de impacto
		if (_mundo != null)
		{
			var (lat, lon) = _mundo.LocalXZAGps(_puntoImpacto.X, _puntoImpacto.Z);
			string latStr = $"{Math.Abs(lat):F5}°{(lat >= 0 ? "N" : "S")}";
			string lonStr = $"{Math.Abs(lon):F5}°{(lon >= 0 ? "E" : "W")}";
			_textoCoords = $"{latStr}, {lonStr}";
			string calle = _mundo.ObtenerCalleCercana(_puntoImpacto, 36.0f);
			_textoCalle = string.IsNullOrEmpty(calle) ? "Sector 5 · La Coromoto" : calle;
		}
		else
		{
			_textoCoords = $"X:{_puntoImpacto.X:F0} Z:{_puntoImpacto.Z:F0}";
			_textoCalle = "";
		}

		// 2. Contar hostiles (infantería + tanques enemigos) dentro del radio real de explosión
		float radioSq = _radioExplosion * _radioExplosion;
		int hostiles = 0;
		bool tanqueHostilEnRadio = false;
		if (_combate != null)
		{
			var npcs = _combate.ObtenerEnemigosVivos();
			for (int i = 0; i < npcs.Count; i++)
			{
				var en = npcs[i];
				if (en != null && GodotObject.IsInstanceValid(en) && !en.Muerto &&
					en.GlobalPosition.DistanceSquaredTo(_puntoImpacto) <= radioSq)
				{
					hostiles++;
				}
			}
		}
		if (_mundo != null)
		{
			var tanques = _mundo.ObtenerTanques();
			for (int i = 0; i < tanques.Count; i++)
			{
				var t = tanques[i];
				if (t != null && GodotObject.IsInstanceValid(t) && !t.Destruido && t.EsHostil &&
					(t.GlobalPosition + Vector3.Up * 1.3f).DistanceSquaredTo(_puntoImpacto) <= Mathf.Max(radioSq, 6.2f * 6.2f))
				{
					hostiles++;
					tanqueHostilEnRadio = true;
				}
			}
		}
		_hostilesEnRadio = hostiles;

		// 3. Clasificar blanco exacto y daño estimado
		string blanco = "TERRENO / CALLE";
		if (col is TanqueT72 tanqHit)
		{
			_esBlancoCritico = tanqHit.EsHostil;
			blanco = tanqHit.EsHostil ? $"BLANCO: T-90M HOSTIL (HP {tanqHit.Salud:F0})" : "⚠ TANQUE ALIADO";
		}
		else if (col is EnemigoIA enHit && !enHit.Muerto)
		{
			_esBlancoCritico = true;
			blanco = enHit.EsSniper ? "BLANCO: SNIPER HOSTIL" : "BLANCO: HOSTIL";
		}
		else if (col != null && (col.HasMeta("is_surtidor_gasolina") || col.HasMeta("is_estructura_gasolinera")))
		{
			_esBlancoExplosivo = true;
			_esGasolinera = true;
			blanco = "E/S GASOLINA — ¡ESTALLIDO COLOSAL!";
		}
		else if (col != null && col.HasMeta("is_carros_ambient"))
		{
			_esBlancoExplosivo = true;
			blanco = "VEHÍCULO (REACCIÓN EXPLOSIVA)";
		}
		else if (col is CorotoReactivo cor && cor.Tipo == TipoCoroto.BombonaGas)
		{
			_esBlancoExplosivo = true;
			blanco = "BOMBONA DE GAS (EXPLOSIVO)";
		}
		else if (col is PiezaEstructural pz && !pz.Destruida)
		{
			var edReg = pz.EdificioPadre?.Registro;
			string nomEd = (edReg != null && !string.IsNullOrEmpty(edReg.Nombre)) ? edReg.Nombre : $"Estructura #{edReg?.Id ?? 0:D4}";
			blanco = $"{nomEd} (Piso {pz.Piso + 1})";
		}
		else if (col != null && (col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id")) && _mundo != null)
		{
			var ed = col.HasMeta("interior_building_id")
				? _mundo.ObtenerEdificioPorId((int)col.GetMeta("interior_building_id"))
				: _mundo.BuscarEdificioEnPunto(_puntoImpacto, _normalImpacto);
			if (ed != null)
			{
				blanco = ed.Clase == "muro_perimetral"
					? "Muro Perimetral"
					: (!string.IsNullOrEmpty(ed.Nombre) ? $"{ed.Nombre} ({ed.Pisos}P)" : $"Estructura #{ed.Id:D4} ({ed.Pisos}P)");
			}
			else blanco = "ESTRUCTURA DESTRUCTIBLE";
		}
		else if (col != null && col.HasMeta("is_estadio_destructible"))
		{
			blanco = col.HasMeta("estadio_nombre") ? ((string)col.GetMeta("estadio_nombre")).ToUpperInvariant() : "ESTADIO DESTRUCTIBLE";
		}
		else if (col != null && col.HasMeta("is_postes_ambient")) blanco = "POSTE DE ALUMBRADO";
		else if (col != null && col.HasMeta("is_arboles_ambient")) blanco = "ÁRBOL / OBSTÁCULO";
		else if (col != null && col.HasMeta("is_semaforos_ambient")) blanco = "SEMÁFORO VIAL";
		else if (col != null && (col.HasMeta("is_tanques_techo_ambient") || col.HasMeta("tanque_agua_dinamico_id"))) blanco = "TANQUE DE AGUA";
		else if (col == null) blanco = "ALCANCE MÁXIMO (AIRE)";

		if (tanqueHostilEnRadio) _esBlancoCritico = true;
		if (_hostilesEnRadio > 0) _esBlancoCritico = true;

		if (_obstruido)
		{
			_textoBlanco = $"⚠ OBSTRUIDO: {blanco}";
		}
		else if (_hostilesEnRadio > 0 && !_esGasolinera && !(col is TanqueT72) && !(col is EnemigoIA))
		{
			_textoBlanco = $"{blanco} · {_hostilesEnRadio} HOSTIL{(_hostilesEnRadio > 1 ? "ES" : "")} EN RADIO";
		}
		else
		{
			_textoBlanco = blanco;
		}

		// 4. Daño estimado realista
		if (_esGasolinera)
		{
			_textoDano = $"DAÑO ~{_danoBase:F0} → COLOSAL 720+ · R 38m";
		}
		else if (_modoActual == ModoBalistico.JavelinAtgm && tanqueHostilEnRadio)
		{
			_textoDano = $"DAÑO ~{_danoBase:F0} TOP-ATTACK · R {_radioExplosion:F1}m";
		}
		else
		{
			string extraCaida = _modoActual != ModoBalistico.JavelinAtgm && _caidaVertical >= 0.4f
				? $" · CAÍDA -{_caidaVertical:F1}m"
				: "";
			_textoDano = $"DAÑO ~{_danoBase:F0} · R {_radioExplosion:F1}m{extraCaida}";
		}
	}

	private Color ObtenerColorTactico()
	{
		if (_obstruido) return new Color(1.0f, 0.54f, 0.12f, 0.96f);         // Ámbar alerta obstrucción
		if (_esBlancoCritico) return new Color(1.0f, 0.24f, 0.20f, 0.96f);   // Rojo blanco hostil
		if (_esBlancoExplosivo) return new Color(1.0f, 0.62f, 0.16f, 0.96f); // Naranja explosivo / gasolinera
		if (_modoActual == ModoBalistico.JavelinAtgm) return new Color(0.32f, 0.92f, 1.0f, 0.94f); // Cian guiado ATGM
		return new Color(0.20f, 0.96f, 0.62f, 0.94f);                        // Verde esmeralda balístico
	}

	private void ReconstruirMalla3D(Camera3D cam)
	{
		if (_nodoMesh3D == null || !GodotObject.IsInstanceValid(_nodoMesh3D) || _malla3D == null) return;
		if (!_impactoValido || _puntos.Count < 2)
		{
			_nodoMesh3D.Visible = false;
			return;
		}

		Color baseCol = ObtenerColorTactico();
		Vector3 camPos = cam.GlobalPosition;

		// Compensar exactamente el FOV de la cámara para que con ZOOM 4.7x la curva y anillos se vean igual de finos y limpios
		float fovRad = Mathf.DegToRad(Mathf.Clamp(cam.Fov, 10.0f, 100.0f));
		float fovScale = Mathf.Clamp(Mathf.Tan(fovRad * 0.5f) / Mathf.Tan(Mathf.DegToRad(37.5f)), 0.16f, 1.35f);
		// Al hacer zoom fuerte, ocultar los primeros metros pegados al lente para evitar franjas gigantes en primer plano
		float distMinCam = Mathf.Lerp(10.5f, 2.8f, Mathf.Clamp((fovScale - 0.16f) / 0.84f, 0.0f, 1.0f));

		_malla3D.ClearSurfaces();
		_superficieIniciada = false;

		// 1. Parábola / Arco 3D como cinta fina segmentada orientada a cámara
		int nPts = _puntos.Count;
		float longAcum = 0.0f;
		float largoPatron = _modoActual == ModoBalistico.JavelinAtgm ? 5.0f : 3.6f;

		for (int i = 0; i < nPts - 1; i++)
		{
			Vector3 a = _puntos[i];
			Vector3 b = _puntos[i + 1];
			float segLen = a.DistanceTo(b);
			if (segLen < 0.05f) continue;

			float distA = camPos.DistanceTo(a);
			float distB = camPos.DistanceTo(b);
			// Omitir segmentos completamente pegados al lente (salvo si el impacto obstruido es ahí mismo)
			if (distB < distMinCam && i < nPts - 2 && !_obstruido)
			{
				longAcum += segLen;
				continue;
			}
			if (distA < distMinCam && distB > distMinCam && !_obstruido)
			{
				float fClip = Mathf.Clamp((distMinCam - distA) / Mathf.Max(0.01f, distB - distA), 0.0f, 0.92f);
				a = a.Lerp(b, fClip);
				segLen = a.DistanceTo(b);
				if (segLen < 0.05f) { longAcum += segLen; continue; }
			}

			// Patrón discontinuo animado fluyendo desde el arma hacia el punto de impacto
			float faseSeg = ((longAcum / largoPatron) - _faseAnim) % 1.0f;
			if (faseSeg < 0.0f) faseSeg += 1.0f;
			longAcum += segLen;

			if (faseSeg > 0.62f && i < nPts - 2) continue;

			Vector3 mid = (a + b) * 0.5f;
			float distCam = camPos.DistanceTo(mid);
			float ancho = Mathf.Clamp(distCam * 0.0028f * fovScale, 0.018f, 0.22f);

			Vector3 dirSeg = (b - a) / Mathf.Max(0.001f, segLen);
			Vector3 aCam = (camPos - mid).Normalized();
			Vector3 perp = dirSeg.Cross(aCam);
			if (perp.LengthSquared() < 0.0001f) perp = Vector3.Right;
			else perp = perp.Normalized() * ancho;

			float t = (float)i / Mathf.Max(1, nPts - 1);
			float alpha = _impactoEnSuperficie
				? Mathf.Lerp(0.32f, 0.90f, t)
				: Mathf.Lerp(0.35f, 0.08f, t);
			Color cQuad = new Color(baseCol.R, baseCol.G, baseCol.B, alpha);

			EmitirQuad(a - perp, a + perp, b + perp, b - perp, cQuad);
		}

		// 2. Anillo 3D del radio REAL de explosión + diana interior SOLO si realmente impacta una superficie (nunca flotando en cielo vacío)
		if (_impactoEnSuperficie)
		{
			Vector3 normal = _normalImpacto.LengthSquared() > 0.01f ? _normalImpacto.Normalized() : Vector3.Up;
			Vector3 refUp = Mathf.Abs(normal.Dot(Vector3.Up)) > 0.92f ? Vector3.Forward : Vector3.Up;
			Vector3 tangX = normal.Cross(refUp).Normalized();
			Vector3 tangZ = normal.Cross(tangX).Normalized();
			Vector3 centro = _puntoImpacto + normal * 0.16f;

			float distImpCam = camPos.DistanceTo(centro);
			float grosorAnillo = Mathf.Clamp(distImpCam * 0.0038f * fovScale, 0.045f, 0.36f);

			// Anillo exterior: radio real de explosión (14.5m T-72, 8m RPG, 11.2m ATGM)
			float radioVisual = _esGasolinera ? 26.0f : _radioExplosion;
			Color colAnilloExt = new Color(baseCol.R, baseCol.G, baseCol.B, 0.56f);
			EmitirAnillo3D(centro, tangX, tangZ, radioVisual, grosorAnillo, _esMovil ? 24 : 32, colAnilloExt);

			// Anillo interior de precisión (zona letal / impacto directo)
			float radioInt = Mathf.Clamp(distImpCam * 0.012f * fovScale, 0.40f, 1.85f);
			Color colAnilloInt = new Color(baseCol.R, baseCol.G, baseCol.B, 0.94f);
			EmitirAnillo3D(centro + normal * 0.04f, tangX, tangZ, radioInt, grosorAnillo * 0.72f, 16, colAnilloInt);

			// Cruz central 3D en el punto exacto de impacto
			float brazo = radioInt * 1.45f;
			float gCruz = grosorAnillo * 0.55f;
			Vector3 cTop = centro + normal * 0.06f;
			EmitirQuad(
				cTop - tangX * brazo - tangZ * gCruz,
				cTop - tangX * brazo + tangZ * gCruz,
				cTop + tangX * brazo + tangZ * gCruz,
				cTop + tangX * brazo - tangZ * gCruz,
				colAnilloInt);
			EmitirQuad(
				cTop - tangZ * brazo - tangX * gCruz,
				cTop - tangZ * brazo + tangX * gCruz,
				cTop + tangZ * brazo + tangX * gCruz,
				cTop + tangZ * brazo - tangX * gCruz,
				colAnilloInt);
		}

		if (_superficieIniciada)
		{
			_malla3D.SurfaceEnd();
			_superficieIniciada = false;
			_nodoMesh3D.Visible = true;
		}
		else
		{
			_nodoMesh3D.Visible = false;
		}
	}

	private void EmitirAnillo3D(Vector3 centro, Vector3 tangX, Vector3 tangZ, float radio, float grosor, int segs, Color col)
	{
		float rIn = Mathf.Max(0.05f, radio - grosor * 0.5f);
		float rOut = radio + grosor * 0.5f;
		for (int i = 0; i < segs; i++)
		{
			float a0 = (Mathf.Tau * i) / segs;
			float a1 = (Mathf.Tau * (i + 1)) / segs;
			Vector3 d0 = tangX * Mathf.Cos(a0) + tangZ * Mathf.Sin(a0);
			Vector3 d1 = tangX * Mathf.Cos(a1) + tangZ * Mathf.Sin(a1);
			EmitirQuad(centro + d0 * rIn, centro + d0 * rOut, centro + d1 * rOut, centro + d1 * rIn, col);
		}
	}

	private void EmitirQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color col)
	{
		if (!_superficieIniciada)
		{
			_malla3D.SurfaceBegin(Mesh.PrimitiveType.Triangles);
			_superficieIniciada = true;
		}
		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v0);
		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v1);
		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v2);

		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v0);
		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v2);
		_malla3D.SurfaceSetColor(col);
		_malla3D.SurfaceAddVertex(v3);
	}

	public override void _Draw()
	{
		if (!_activo || !_impactoValido || _fuente == null) return;

		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 80.0f || vp.Y < 80.0f) return;

		float esc = _esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;
		Vector2 centroPantalla = vp * 0.5f;
		Color col = ObtenerColorTactico();
		Color sombra = new Color(0.0f, 0.0f, 0.0f, 0.78f);

		// 1. Marcador proyectado del punto REAL de impacto en el HUD
		if (_impactoEnPantalla && !_impactoDetras)
		{
			Vector2 p = _posImpacto2D;
			float distCentro = centroPantalla.DistanceTo(p);

			// Línea guía punteada desde la mira central hacia el punto real de caída cuando hay desvío/caída
			if (distCentro > 12.0f * esc)
			{
				Vector2 dirLine = (p - centroPantalla) / distCentro;
				float paso = 9.0f * esc;
				float seg = 4.5f * esc;
				float fin = distCentro - 13.0f * esc;
				for (float d = 11.0f * esc; d < fin; d += paso)
				{
					Vector2 s0 = centroPantalla + dirLine * d;
					Vector2 s1 = centroPantalla + dirLine * Mathf.Min(d + seg, fin);
					DrawLine(s0 + Vector2.One, s1 + Vector2.One, sombra, Mathf.Max(1.3f, 2.0f * esc));
					DrawLine(s0, s1, new Color(col.R, col.G, col.B, 0.65f), Mathf.Max(1.0f, 1.4f * esc));
				}
			}

			// Rombo táctico balístico + mira interior en el punto REAL de impacto
			float r = _esMovil ? 13.0f : 10.5f * esc;
			Vector2[] rombo =
			{
				p + new Vector2(0, -r),
				p + new Vector2(r, 0),
				p + new Vector2(0, r),
				p + new Vector2(-r, 0),
				p + new Vector2(0, -r)
			};
			Vector2[] romboSombra =
			{
				rombo[0] + Vector2.One, rombo[1] + Vector2.One, rombo[2] + Vector2.One, rombo[3] + Vector2.One, rombo[4] + Vector2.One
			};
			DrawPolyline(romboSombra, sombra, _esMovil ? 3.2f : Mathf.Max(1.5f, 2.6f * esc));
			DrawPolyline(rombo, col, _esMovil ? 2.2f : Mathf.Max(1.1f, 1.8f * esc));

			// 4 marcas exteriores de precisión y punto central exacto
			float tickA = r + 3.0f * esc;
			float tickB = r + (_esMovil ? 8.5f : 6.5f * esc);
			float gTick = Mathf.Max(1.1f, 1.8f * esc);
			DrawLine(p + new Vector2(-tickA, 0), p + new Vector2(-tickB, 0), col, gTick);
			DrawLine(p + new Vector2(tickA, 0), p + new Vector2(tickB, 0), col, gTick);
			DrawLine(p + new Vector2(0, -tickA), p + new Vector2(0, -tickB), col, gTick);
			DrawLine(p + new Vector2(0, tickA), p + new Vector2(0, tickB), col, gTick);
			DrawCircle(p, _esMovil ? 2.8f : Mathf.Max(1.3f, 2.3f * esc), col);
		}
		else
		{
			// El punto real de impacto cae fuera del encuadre (muy común con ZOOM 4.6x a larga distancia):
			// mostrar indicador en el borde indicando hacia dónde ajustar la elevación
			Vector2 dirFuera = _impactoDetras
				? Vector2.Down
				: (_posImpacto2D - centroPantalla);
			if (dirFuera.LengthSquared() < 1.0f) dirFuera = Vector2.Down;
			dirFuera = dirFuera.Normalized();

			float margenX = _esMovil ? 150.0f : 64.0f * esc;
			float margenY = _esMovil ? 130.0f : 72.0f * esc;
			Vector2 borde = new Vector2(
				Mathf.Clamp(centroPantalla.X + dirFuera.X * (vp.X * 0.42f), margenX, vp.X - margenX),
				Mathf.Clamp(centroPantalla.Y + dirFuera.Y * (vp.Y * 0.42f), margenY, vp.Y - margenY)
			);

			// Flecha direccional de advertencia
			Vector2 perp = new Vector2(-dirFuera.Y, dirFuera.X);
			Vector2 punta = borde + dirFuera * (12.0f * esc);
			Vector2 izq = borde - dirFuera * (6.0f * esc) + perp * (9.0f * esc);
			Vector2 der = borde - dirFuera * (6.0f * esc) - perp * (9.0f * esc);
			DrawColoredPolygon(new[] { punta + Vector2.One, izq + Vector2.One, der + Vector2.One }, sombra);
			DrawColoredPolygon(new[] { punta, izq, der }, col);

			string aviso = dirFuera.Y > 0.35f ? "▼ IMPACTO ABAJO (ELEVA MIRA)" : "▲ IMPACTO FUERA DE ZOOM";
			int fsAviso = _esMovil ? 22 : Mathf.Max(10, Mathf.RoundToInt(20.0f * esc));
			Vector2 offAviso = new Vector2(-155.0f * esc, -18.0f * esc);
			DrawStringOutline(_fuente, borde + offAviso, aviso, HorizontalAlignment.Left, -1, fsAviso, Math.Max(2, Mathf.RoundToInt(4.0f * esc)), sombra);
			DrawString(_fuente, borde + offAviso, aviso, HorizontalAlignment.Left, -1, fsAviso, col);
		}
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// CAMPAÑA 5 ETAPAS + SUPERVIVENCIA: "MISIÓN 03 · APOCALIPSIS EN MARACAY"
///   · Prólogo (15 s) — El Cielo se Oscurece (Eclipse Solar Total + rayos + pánico en calle abierta).
///   · Etapa 1 — Rescate en el Abismo (Grieta hermética a -11.2m, rampa colapsada, bus_sector_zero.glb y carros volcados
///     CON COLISIONADOR SÓLIDO, 4 sobrevivientes SÓLIDOS con Sonar [X], escombros rompibles con [E] o Palanca).
///   · Etapa 2 — 3 Válvulas de Gas SÓLIDAS en corredor 100% despejado + Bóveda 35° SÓLIDA (Contenedor Térmico).
///   · Etapa 3 — Escape del Abismo · Meteorito 40s (Moto de escape arriba + réplicas + Cráter Gigante).
///   · Etapa 4 — Corazón del Cráter (6 comandos saqueadores + extracción del Núcleo del Meteorito).
///   · Etapa 5 — Evacuación Final en Apocalipsis Total con ruta GPS 3D (RutaMision3D) al Parque Santos Michelena / Estadio Ghersi + Supervivencia infinita.
///
/// GUÍA VISUAL REAL Y CLARA:
///   - Camino de FLECHAS 3D CHEVRON LUMINOSAS (>>>) desde los pies del jugador hasta el objetivo actual (baja la rampa,
///     te lleva a cada sobreviviente, luego a cada válvula de gas, luego a la bóveda, luego sube a la moto y en Etapa 5 usa RutaMision3D por calles!).
///   - Brújula-Flecha direccional grande y fluida arriba-centro girando en 360° hacia el objetivo actual + flecha ▼ animada sobre el blanco.
///   - Aviso central claro [E] / [USAR] al acercarte a cada sobreviviente, escombro, válvula, contenedor o núcleo.
/// </summary>
public partial class MisionApocalipsisDirector : Node3D
{
	public enum EtapaApocalipsis
	{
		Inactiva = 0,
		PrologoEclipse = 1,
		Etapa1RescateAbismo = 2,
		Etapa2GasYBoveda = 3,
		Etapa3EscapeMeteorito = 4,
		Etapa4CorazonCrater = 5,
		Etapa5EvacuacionFinal = 6,
		Resultados = 7,
		SupervivenciaInfinita = 8,
	}

	public partial class EscombroRescateApocalipsis : StaticBody3D
	{
		public bool Roto { get; private set; } = false;
		public event Action<EscombroRescateApocalipsis> AlRomper;
		private float _hp = 35.0f;

		public void Inicializar(Vector3 pos, float yawRad)
		{
			Name = "EscombroRescateApo";
			CollisionLayer = 1;
			CollisionMask = 1;
			GlobalPosition = pos;
			Rotation = new Vector3(0.0f, yawRad, 0.0f);

			AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.55f, 1.05f, 0.85f) }, Position = new Vector3(0.0f, 0.52f, 0.0f) });
			var mat = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.43f, 0.39f), Roughness = 0.92f };
			var matAviso = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.56f, 0.16f) };
			AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.48f, 0.88f, 0.78f) }, Position = new Vector3(0.0f, 0.44f, 0.0f), RotationDegrees = new Vector3(7.0f, 5.0f, -10.0f), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.84f, 0.56f, 0.66f) }, Position = new Vector3(0.38f, 0.32f, 0.14f), RotationDegrees = new Vector3(-11.0f, 16.0f, 12.0f), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.72f, OuterRadius = 0.80f, Rings = 12, RingSegments = 5 }, Position = new Vector3(0.0f, 0.08f, 0.0f), MaterialOverride = matAviso, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}

		public bool RecibirGolpe(float dano)
		{
			if (Roto) return false;
			_hp -= dano;
			if (_hp <= 0.0f) { Romper(); return true; }
			return false;
		}

		public void Romper()
		{
			if (Roto) return;
			Roto = true;
			AlRomper?.Invoke(this);
			QueueFree();
		}
	}

	private sealed class SobrevivienteAbismo
	{
		public int Id;
		public string Nombre;
		public bool EsCientifico;
		public StaticBody3D Cuerpo;
		public AvatarRigController Rig;
		public Node3D BrazoIzq;
		public Node3D BrazoDer;
		public MeshInstance3D AroSonar;
		public EscombroRescateApocalipsis EscombroBloqueo;
		public Vector3 Pos;
		public bool Rescatado;
		public bool ReveladoSonar;
	}

	private sealed class ValvulaGasAbismo
	{
		public int Id;
		public StaticBody3D Cuerpo;
		public Node3D Volante;
		public MeshInstance3D Llama;
		public MeshInstance3D HazLuz;
		public Vector3 Pos;
		public bool Cerrada;
		public float AcumVfx;
	}

	private sealed class EmergenciaSupervivencia
	{
		public int Id;
		public bool EsCaja;
		public StaticBody3D Cuerpo;
		public AvatarRigController Rig;
		public Node3D BrazoIzq;
		public Node3D BrazoDer;
		public MeshInstance3D AroHalo;
		public Vector3 Pos;
		public bool Resuelta;
	}

	public EtapaApocalipsis Etapa { get; private set; } = EtapaApocalipsis.Inactiva;
	public bool Activa => Etapa != EtapaApocalipsis.Inactiva;
	public bool EstaHablandoRadio => _canalRadio != null && _canalRadio.Playing;
	public bool TieneContenedorTermico { get; private set; } = false;
	public bool TieneNucleoMeteorito { get; private set; } = false;

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil = false;

	// Sistema de FLECHAS 3D reales en el suelo (camino local dinámico + RutaMision3D A* por calles!)
	private const int MaxFlechasCamino3D = 18;
	private MeshInstance3D[] _flechasCamino3D;
	private StandardMaterial3D[] _matsFlechas3D;
	private RutaMision3D _rutaCallesGps;

	// Objetivo principal activo en este instante (compartido por flechas 3D, brújula HUD y radar!)
	private Vector3? _objetivoGuiaActual;
	private string _nombreGuiaActual = "";
	private string _instruccionGuiaActual = "";
	private Color _colorGuiaActual = new Color(0.28f, 0.96f, 1.0f);
	private bool _objetivoEnAbismoActual = false;

	// Geometría del abismo unificado y hermético (profundidad única -11.2m)
	private Node3D _raizEscenaAbismo;
	private Vector3 _posRampaEntrada;
	private Vector3 _posFondoAbismo;
	private Vector3 _dirAbismo = Vector3.Forward;
	private Vector3 _rightAbismo = Vector3.Right;
	private float _ySuperficieAbismo = 0.0f;
	private float _yFondoAbismo = -11.2f;

	// Elementos interactivos de campaña
	private readonly List<SobrevivienteAbismo> _sobrevivientes = new();
	private readonly List<ValvulaGasAbismo> _valvulasGas = new();
	private Node3D _bovedaRaiz;
	private StaticBody3D _contenedorTermicoNodo;
	private Vector3 _posContenedorTermico;
	private bool _contenedorRecogido = false;

	// Etapa 3 & 4: Meteorito, Cráter y Comandos Saqueadores
	private Vector3 _posObjetivoMeteorito;
	private StaticBody3D _nucleoCraterNodo;
	private Node3D _nucleoCristal;
	private Vector3 _posNucleoCrater;
	private bool _nucleoExtraido = false;
	private readonly List<EnemigoIA> _comandosCrater = new();
	private int _comandosAbatidos = 0;
	private int _totalComandosCrater = 6;
	private bool _alertaNucleoDesbloqueado = false;
	private float _timerEscombrosReplica = 0.0f;
	private bool _motoEscapeSpawneada = false;
	private bool _meteoritoAceleradoAlSalir = false;

	// Etapa 5: Evacuación Final
	private Node3D _balizaEvacuacionRaiz;
	private Vector3 _posEvacuacion;
	private string _nombreEvacuacion = "Parque Santos Michelena";

	// Modo Supervivencia Apocalipsis infinito
	private readonly List<EmergenciaSupervivencia> _emergenciasInf = new();
	private float _timerNuevaEmergencia = 0.0f;
	private int _rescatesInfinitos = 0;

	// Tiempos, animaciones y estado
	private float _tiempoEtapa = 0.0f;
	private float _tiempoTotal = 0.0f;
	private float _animTiempo = 0.0f;
	private float _scorePop = 0.0f;
	private float _puntuacionVisual = 0.0f;
	private float _timerAuxilioAudio = 0.0f;
	private float _timerChispaCable = 0.0f;
	private float _timerRayoPrologo = 0.0f;
	private int _puntuacion = 0;
	private int _sobrevivientesRescatados = 0;
	private int _valvulasCerradas = 0;
	private bool _eclipseDisparadoPrologo = false;
	private bool _excepcionSueloActiva = false;

	// Audio radio ElevenLabs dedicado
	private AudioStreamPlayer _canalRadio;
	private AudioStreamPlayer3D _canalAuxilio3D;
	private readonly Dictionary<string, AudioStream> _voces = new();

	// HUD flotante moderno (SIN cajas negras, SIN amarillo feo) + Brújula-Flecha direccional + Waypoints 3D→2D
	private CanvasLayer _capaHud;
	private Control _overlayDinamico;
	private PanelContainer _panelResultados;
	private Label _lblResTit;
	private Label _lblResRango;
	private Label _lblResStats;
	private Vector2 _ultVpSize = Vector2.Zero;
	private float _animResultados = 0.0f;

	private readonly List<Vector3> _puntosCablesAbismo = new();

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);
		Name = "MisionApocalipsisDirector";

		_canalRadio = new AudioStreamPlayer { Name = "CanalRadioApocalipsis", VolumeDb = 1.0f };
		AddChild(_canalRadio);

		_canalAuxilio3D = new AudioStreamPlayer3D { Name = "CanalAuxilioAbismo3D", MaxDistance = 42.0f, UnitSize = 6.5f, VolumeDb = 1.5f };
		AddChild(_canalAuxilio3D);

		_rutaCallesGps = new RutaMision3D();
		AddChild(_rutaCallesGps);
		_rutaCallesGps.Inicializar(mundo, jugador);

		CrearPoolFlechas3DReales();
		CargarVoces();
		ConstruirHud();
		CallDeferred(MethodName.IniciarCampana);
	}

	private static ArrayMesh ConstruirMeshFlechaChevronReal()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		void AgregarChevron(float zOff, float ancho, float largo, float grosor)
		{
			Vector3 punta = new Vector3(0.0f, 0.0f, zOff - largo * 0.58f);
			Vector3 alaIzq = new Vector3(-ancho * 0.5f, 0.0f, zOff + largo * 0.44f);
			Vector3 alaDer = new Vector3(ancho * 0.5f, 0.0f, zOff + largo * 0.44f);
			Vector3 intCen = new Vector3(0.0f, 0.0f, zOff + largo * 0.04f);
			Vector3 intIzq = new Vector3(-ancho * 0.5f + grosor, 0.0f, zOff + largo * 0.44f);
			Vector3 intDer = new Vector3(ancho * 0.5f - grosor, 0.0f, zOff + largo * 0.44f);

			st.AddVertex(punta); st.AddVertex(alaIzq); st.AddVertex(intIzq);
			st.AddVertex(punta); st.AddVertex(intIzq); st.AddVertex(intCen);
			st.AddVertex(punta); st.AddVertex(intCen); st.AddVertex(intDer);
			st.AddVertex(punta); st.AddVertex(intDer); st.AddVertex(alaDer);

			// Aleta central elevada para leer la flecha incluso en ángulo rasante
			Vector3 vTop = new Vector3(0.0f, 0.34f, zOff - largo * 0.18f);
			Vector3 vBaseF = new Vector3(0.0f, 0.0f, zOff - largo * 0.52f);
			Vector3 vBaseB = new Vector3(0.0f, 0.0f, zOff + largo * 0.10f);
			st.AddVertex(vBaseF); st.AddVertex(vTop); st.AddVertex(vBaseB);
		}

		AgregarChevron(-0.42f, 1.55f, 1.18f, 0.38f);
		AgregarChevron(0.44f, 1.24f, 0.90f, 0.30f);
		st.GenerateNormals();
		return st.Commit();
	}

	private void CrearPoolFlechas3DReales()
	{
		var mesh = ConstruirMeshFlechaChevronReal();
		_flechasCamino3D = new MeshInstance3D[MaxFlechasCamino3D];
		_matsFlechas3D = new StandardMaterial3D[MaxFlechasCamino3D];
		for (int i = 0; i < MaxFlechasCamino3D; i++)
		{
			var mat = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.28f, 0.96f, 1.0f, 0.92f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			var mi = new MeshInstance3D
			{
				Name = $"FlechaGuiaApo_{i}",
				Mesh = mesh,
				MaterialOverride = mat,
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(mi);
			_flechasCamino3D[i] = mi;
			_matsFlechas3D[i] = mat;
		}
	}

	private void OcultarFlechas3DLocales()
	{
		if (_flechasCamino3D == null) return;
		for (int i = 0; i < _flechasCamino3D.Length; i++)
			if (_flechasCamino3D[i] != null) _flechasCamino3D[i].Visible = false;
	}

	/// <summary>
	/// Construye la polilínea 3D estrictamente hacia adelante desde los pies del jugador hasta el objetivo,
	/// usando la proyección longitudinal en la rampa para que NUNCA doble hacia atrás ni bajando ni subiendo.
	/// </summary>
	private List<Vector3> ConstruirRutaLocalConRampa(Vector3 posJ, Vector3 dest)
	{
		var pts = new List<Vector3>(4) { posJ };
		bool abismoAbierto = _raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo) &&
			Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito;

		if (abismoAbierto)
		{
			Vector3 relJ = posJ - _posRampaEntrada;
			float alongJ = relJ.Dot(_dirAbismo);
			float latJ = Mathf.Abs(relJ.Dot(_rightAbismo));
			bool enRampa = alongJ >= -1.2f && alongJ <= 26.5f && latJ <= 7.8f;
			bool arribaEnCalle = !enRampa && posJ.Y >= _ySuperficieAbismo - 2.2f;
			bool abajoEnFondo = !enRampa && posJ.Y < _ySuperficieAbismo - 2.2f;

			if (_objetivoEnAbismoActual)
			{
				if (arribaEnCalle)
				{
					pts.Add(_posRampaEntrada + Vector3.Up * 0.18f);
					pts.Add(_posFondoAbismo + Vector3.Up * 0.18f);
				}
				else if (enRampa && alongJ < 24.0f)
				{
					pts.Add(_posFondoAbismo + Vector3.Up * 0.18f);
				}
			}
			else
			{
				if (abajoEnFondo)
				{
					if (alongJ > 27.5f) pts.Add(_posFondoAbismo + Vector3.Up * 0.18f);
					pts.Add(_posRampaEntrada + Vector3.Up * 0.18f);
				}
				else if (enRampa && alongJ > 1.0f)
				{
					pts.Add(_posRampaEntrada + Vector3.Up * 0.18f);
				}
			}
		}

		if (pts[pts.Count - 1].DistanceSquaredTo(dest) > 1.0f)
			pts.Add(dest);
		return pts;
	}

	private bool SegmentoSuperficieLibreDeCasas(Vector3 a, Vector3 b)
	{
		if (_mundo == null) return true;
		Vector2 a2 = new Vector2(a.X, a.Z);
		Vector2 b2 = new Vector2(b.X, b.Z);
		float len = a2.DistanceTo(b2);
		if (len < 0.5f) return _mundo.EstaLibreDeOtrosEdificios(a2.X, a2.Y, -1, 0.9f);
		int pasos = Mathf.Clamp(Mathf.CeilToInt(len / 2.0f), 2, 24);
		for (int i = 1; i < pasos; i++)
		{
			Vector2 p = a2.Lerp(b2, (float)i / pasos);
			if (!_mundo.EstaLibreDeOtrosEdificios(p.X, p.Y, -1, 0.95f))
				return false;
		}
		return true;
	}

	/// <summary>
	/// Coloca una cadena viva de flechas chevron 3D (>>>) desde los pies del jugador hasta el objetivo activo,
	/// bajando o subiendo la rampa del abismo siempre hacia adelante!
	/// En superficie SIEMPRE usa RutaMision3D (calles A*) para no atravesar JAMÁS ninguna casa.
	/// </summary>
	private void ActualizarFlechas3DLocales()
	{
		if (_flechasCamino3D == null || _jugador == null || !_objetivoGuiaActual.HasValue)
		{
			OcultarFlechas3DLocales();
			_rutaCallesGps?.EstablecerObjetivo(null, true);
			return;
		}

		// En superficie (Etapa 3 ya en la calle, Etapa 4, Etapa 5 y Supervivencia):
		// Usar SIEMPRE RutaMision3D por calles reales salvo que el blanco esté a <10m en línea visual 100% libre de casas!
		bool jugArribaEnCalle = _jugador.GlobalPosition.Y >= _ySuperficieAbismo - 2.2f;
		float distObjSq = _jugador.GlobalPosition.DistanceSquaredTo(_objetivoGuiaActual.Value);
		bool lineaDirectaLimpia = distObjSq <= 10.0f * 10.0f && SegmentoSuperficieLibreDeCasas(_jugador.GlobalPosition, _objetivoGuiaActual.Value);
		bool usarGpsCalles =
			Etapa == EtapaApocalipsis.Etapa5EvacuacionFinal ||
			Etapa == EtapaApocalipsis.SupervivenciaInfinita ||
			((Etapa == EtapaApocalipsis.Etapa3EscapeMeteorito || Etapa == EtapaApocalipsis.Etapa4CorazonCrater) && jugArribaEnCalle && !_objetivoEnAbismoActual && !lineaDirectaLimpia);

		if (usarGpsCalles)
		{
			OcultarFlechas3DLocales();
			bool esAliado = Etapa != EtapaApocalipsis.Etapa3EscapeMeteorito && Etapa != EtapaApocalipsis.Etapa4CorazonCrater;
			_rutaCallesGps?.EstablecerObjetivo(_objetivoGuiaActual.Value, esAliado: esAliado);
			return;
		}
		_rutaCallesGps?.EstablecerObjetivo(null, true);

		var pts = ConstruirRutaLocalConRampa(_jugador.GlobalPosition, _objetivoGuiaActual.Value);

		// Distribuir flechas 3D cada 3.2m a lo largo de la polilínea empezando a 2.2m del jugador
		const float paso = 3.2f;
		float acumulado = 0.0f;
		float siguiente = 2.2f;
		int idx = 0;

		for (int s = 0; s < pts.Count - 1 && idx < MaxFlechasCamino3D; s++)
		{
			Vector3 a = pts[s];
			Vector3 b = pts[s + 1];
			Vector3 ab = b - a;
			float segLen = ab.Length();
			if (segLen < 0.25f) continue;
			Vector3 dir = ab / segLen;

			while (siguiente <= acumulado + segLen - 0.8f && idx < MaxFlechasCamino3D)
			{
				float dLocal = siguiente - acumulado;
				Vector3 p = a + dir * dLocal;
				p.Y += 0.20f;

				// Jamás dibujar una flecha local dentro ni debajo de una casa en superficie!
				if (p.Y >= _ySuperficieAbismo - 1.5f && _mundo != null && !_mundo.EstaLibreDeOtrosEdificios(p.X, p.Z, -1, 0.95f))
				{
					siguiente += paso;
					continue;
				}

				var fl = _flechasCamino3D[idx];
				fl.Visible = true;
				Vector3 mira = p + dir;
				Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
				fl.LookAtFromPosition(p, mira, up);

				float onda = 0.55f + 0.45f * Mathf.Sin(_animTiempo * 6.5f - idx * 0.65f);
				fl.Scale = Vector3.One * (0.72f + 0.24f * onda);
				_matsFlechas3D[idx].AlbedoColor = new Color(_colorGuiaActual.R, _colorGuiaActual.G, _colorGuiaActual.B, 0.50f + 0.48f * onda);

				idx++;
				siguiente += paso;
			}
			acumulado += segLen;
		}
		for (int i = idx; i < MaxFlechasCamino3D; i++)
			_flechasCamino3D[i].Visible = false;
	}

	private void CargarVoces()
	{
		string[] claves = { "prologo", "etapa1_abismo", "auxilio_abismo", "etapa2_gas_boveda", "etapa3_escape", "etapa4_crater", "etapa5_evacuacion", "victoria" };
		foreach (string k in claves)
		{
			string path = $"res://assets/audio/mision_apocalipsis/apo_{k}.wav";
			if (ResourceLoader.Exists(path))
			{
				var st = ResourceLoader.Load<AudioStream>(path);
				if (st != null) _voces[k] = st;
			}
		}
	}

	private float ReproducirVoz(string clave)
	{
		// Candado absoluto: SIEMPRE cortar cualquier otra voz de radio o auxilio antes de hablar (cero mezcla de dos voces!)
		_mundo?.Gestor?.Audio?.DetenerVozDesastre();
		if (_mundo?.Gestor?.Audio != null) _mundo.Gestor.Audio.BloquearVozDesastrePorMision = true;
		if (_canalAuxilio3D != null && _canalAuxilio3D.Playing) _canalAuxilio3D.Stop();
		if (_canalRadio == null || !_voces.TryGetValue(clave, out var st) || st == null) return 9.0f;
		_canalRadio.Stop();
		_canalRadio.Stream = st;
		_canalRadio.Play();
		return (float)st.GetLength();
	}

	private void ConstruirHud()
	{
		_capaHud = new CanvasLayer { Name = "HudMisionApocalipsis", Layer = 92, Visible = true };
		AddChild(_capaHud);

		_overlayDinamico = new Control { Name = "OverlayWaypointsApocalipsis", MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayDinamico.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayDinamico.Draw += DibujarHudYWaypointsDinamicos;
		_capaHud.AddChild(_overlayDinamico);

		_panelResultados = new PanelContainer { Name = "PanelResultadosApocalipsis", Visible = false };
		_panelResultados.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.10f, 0.82f),
			BorderColor = new Color(0.32f, 0.96f, 1.00f, 0.86f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18,
			ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 20, ContentMarginBottom = 20,
		});
		_capaHud.AddChild(_panelResultados);

		var vr = new VBoxContainer();
		vr.AddThemeConstantOverride("separation", 10);
		_panelResultados.AddChild(vr);

		_lblResTit = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "APOCALIPSIS EN MARACAY · COMPLETADA" };
		_lblResTit.AddThemeColorOverride("font_color", new Color(0.38f, 0.96f, 1.0f));
		_lblResTit.AddThemeConstantOverride("outline_size", 3);
		_lblResTit.AddThemeColorOverride("font_outline_color", Colors.Black);
		vr.AddChild(_lblResTit);

		_lblResRango = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "★ RANGO S ★" };
		_lblResRango.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.65f));
		_lblResRango.AddThemeConstantOverride("outline_size", 4);
		_lblResRango.AddThemeColorOverride("font_outline_color", Colors.Black);
		vr.AddChild(_lblResRango);

		_lblResStats = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResStats.AddThemeColorOverride("font_color", Colors.White);
		vr.AddChild(_lblResStats);

		var hb = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hb.AddThemeConstantOverride("separation", 12);
		vr.AddChild(hb);

		Button MkBtn(string txt, Color col)
		{
			var b = new Button { Text = txt, FocusMode = Control.FocusModeEnum.None };
			StyleBoxFlat St(float a, float ba) => new()
			{
				BgColor = new Color(col.R, col.G, col.B, a),
				BorderColor = new Color(col.R, col.G, col.B, ba),
				BorderWidthBottom = 2, BorderWidthLeft = 0, BorderWidthRight = 0, BorderWidthTop = 0,
				ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6,
			};
			b.AddThemeStyleboxOverride("normal", St(0.10f, 0.88f));
			b.AddThemeStyleboxOverride("hover", St(0.24f, 1.0f));
			b.AddThemeStyleboxOverride("pressed", St(0.35f, 1.0f));
			b.AddThemeColorOverride("font_color", col.Lightened(0.20f));
			b.AddThemeColorOverride("font_hover_color", Colors.White);
			return b;
		}

		var btnSurv = MkBtn("🔥 SUPERVIVENCIA INFINITA", new Color(1.0f, 0.56f, 0.16f));
		btnSurv.Pressed += IniciarSupervivenciaInfinita;
		hb.AddChild(btnSurv);

		var btnRep = MkBtn("↻ REJUGAR", new Color(0.28f, 1.0f, 0.62f));
		btnRep.Pressed += IniciarCampana;
		hb.AddChild(btnRep);

		var btnLob = MkBtn("✕ LOBBY", new Color(0.45f, 0.82f, 1.0f));
		btnLob.Pressed += () => _jugador?.VolverALobbyMovil();
		hb.AddChild(btnLob);
	}

	private void ActualizarLayoutHud()
	{
		var vp = GetViewport();
		if (vp == null || _panelResultados == null) return;
		Vector2 sz = vp.GetVisibleRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultVpSize = sz;

		float esc = _esMovil
			? Mathf.Clamp(sz.Y / 540.0f, 1.35f, 2.05f)
			: Mathf.Clamp(sz.Y / 720.0f, 0.92f, 1.32f);

		float rw = Mathf.Clamp(470.0f * esc, 380.0f, sz.X * 0.88f);
		float rh = Mathf.Clamp(310.0f * esc, 250.0f, sz.Y * 0.82f);
		_panelResultados.Position = new Vector2((sz.X - rw) * 0.5f, (sz.Y - rh) * 0.5f);
		_panelResultados.Size = new Vector2(rw, rh);
		_lblResTit?.AddThemeFontSizeOverride("font_size", Mathf.Max(16, Mathf.RoundToInt(16.0f * esc)));
		_lblResRango?.AddThemeFontSizeOverride("font_size", Mathf.Max(26, Mathf.RoundToInt(30.0f * esc)));
		_lblResStats?.AddThemeFontSizeOverride("font_size", Mathf.Max(13, Mathf.RoundToInt(13.2f * esc)));
	}

	// =========================================================================
	// HUD MODERNO FLOTANTE + BRÚJULA-FLECHA PRINCIPAL 360° + FLECHAS ▼ EN PANTALLA
	// =========================================================================
	private void DibujarHudYWaypointsDinamicos()
	{
		if (_overlayDinamico == null || !Activa || Etapa == EtapaApocalipsis.Resultados) return;
		Vector2 sz = _overlayDinamico.Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;

		float esc = _esMovil
			? Mathf.Clamp(sz.Y / 540.0f, 1.30f, 1.92f)
			: Mathf.Clamp(sz.Y / 720.0f, 0.95f, 1.32f);

		// 1. TELEMETRÍA FLOTANTE LIBRE ARRIBA-IZQUIERDA (cero cajas, cero amarillo feo!)
		float leftX = Mathf.Round(16.0f * esc);
		float floatWave = Mathf.Sin(_animTiempo * 2.2f) * (1.8f * esc);
		float yBase = Mathf.Round((_esMovil ? 82.0f : 78.0f) * esc) + floatWave;

		int etapaIdx = Etapa switch
		{
			EtapaApocalipsis.PrologoEclipse => 0,
			EtapaApocalipsis.Etapa1RescateAbismo => 1,
			EtapaApocalipsis.Etapa2GasYBoveda => 2,
			EtapaApocalipsis.Etapa3EscapeMeteorito => 3,
			EtapaApocalipsis.Etapa4CorazonCrater => 4,
			EtapaApocalipsis.Etapa5EvacuacionFinal => 5,
			_ => 5,
		};

		var des = _mundo?.Clima?.Extremo?.Desastres;
		float restMet = des != null && des.MeteoritoEnCuentaRegresiva ? des.MeteoritoTiempoRestante : Mathf.Max(0.0f, _tiempoEtapa);
		bool enAbismo = _jugador != null && _jugador.GlobalPosition.Y < _ySuperficieAbismo - 2.2f;
		int vivosCmd = Math.Max(0, _totalComandosCrater - _comandosAbatidos);
		float distEv = _jugador != null ? _jugador.GlobalPosition.DistanceTo(_posEvacuacion) : 0.0f;

		(string tit, string sub, Color col) = Etapa switch
		{
			EtapaApocalipsis.PrologoEclipse => ("PRÓLOGO · ECLIPSE TOTAL", $"Terremoto en {Mathf.CeilToInt(Mathf.Max(0, _tiempoEtapa))}s", new Color(0.76f, 0.56f, 1.00f)),
			EtapaApocalipsis.Etapa1RescateAbismo => ("01 · RESCATE EN EL ABISMO", $"Rescatados {_sobrevivientesRescatados}/4 · Sigue las flechas", new Color(0.32f, 1.00f, 0.62f)),
			EtapaApocalipsis.Etapa2GasYBoveda => ("02 · VÁLVULAS Y BÓVEDA 35°", $"Válvulas {_valvulasCerradas}/3 · Contenedor {(_contenedorRecogido ? "LISTO ✓" : "PENDIENTE")}", new Color(1.00f, 0.54f, 0.24f)),
			EtapaApocalipsis.Etapa3EscapeMeteorito => ("03 · ESCAPE Y METEORITO", enAbismo ? $"Sube por la rampa YA · {restMet:F0}s" : $"Impacto en {restMet:F0}s · Moto opcional [E]", new Color(1.00f, 0.34f, 0.30f)),
			EtapaApocalipsis.Etapa4CorazonCrater => ("04 · CORAZÓN DEL CRÁTER", vivosCmd > 0 ? $"Elimina comandos: {vivosCmd}/{_totalComandosCrater} ([G/F6] arma)" : "Baja al cráter y pulsa [E] en el Núcleo", new Color(0.34f, 0.94f, 1.00f)),
			EtapaApocalipsis.Etapa5EvacuacionFinal => ("05 · EVACUACIÓN FINAL", $"{_nombreEvacuacion} · {distEv:F0} m", new Color(0.28f, 1.00f, 0.64f)),
			_ => ("SUPERVIVENCIA APOCALIPSIS", $"Rescates y cajas: {_rescatesInfinitos}", new Color(0.38f, 0.94f, 1.00f)),
		};

		float dotR = 3.8f * esc;
		float dotGap = 13.5f * esc;
		for (int i = 1; i <= 5; i++)
		{
			float cx = leftX + dotR + (i - 1) * dotGap;
			bool act = i == etapaIdx;
			bool done = i < etapaIdx;
			float pulso = act ? (1.0f + 0.32f * Mathf.Abs(Mathf.Sin(_animTiempo * 5.8f))) : 1.0f;
			Color cd = act ? col : (done ? new Color(0.32f, 1.0f, 0.62f, 0.92f) : new Color(0.90f, 0.95f, 1.0f, 0.28f));
			if (act) _overlayDinamico.DrawCircle(new Vector2(cx, yBase), dotR * pulso * 1.9f, new Color(col.R, col.G, col.B, 0.28f));
			_overlayDinamico.DrawCircle(new Vector2(cx, yBase), dotR * pulso, cd);
		}

		int fsT = Mathf.Max(13, Mathf.RoundToInt(13.8f * esc));
		int fsS = Mathf.Max(11, Mathf.RoundToInt(11.8f * esc));
		int fsP = Mathf.Max(12, Mathf.RoundToInt((12.4f + _scorePop * 4.0f) * esc));
		int outPx = Math.Max(2, Mathf.RoundToInt(2.2f * esc));

		void TxtIzq(string t, float y, int fs, Color c)
		{
			Vector2 p = new Vector2(leftX, y);
			_overlayDinamico.DrawStringOutline(font, p, t, HorizontalAlignment.Left, -1, fs, outPx, new Color(0.01f, 0.02f, 0.05f, 0.88f));
			_overlayDinamico.DrawString(font, p, t, HorizontalAlignment.Left, -1, fs, c);
		}

		float yT = yBase + 20.0f * esc;
		TxtIzq(tit, yT, fsT, col);
		float shimmer = 0.65f + 0.35f * Mathf.Sin(_animTiempo * 4.2f);
		_overlayDinamico.DrawLine(new Vector2(leftX, yT + 4.5f * esc), new Vector2(leftX + 148.0f * esc, yT + 4.5f * esc), new Color(col.R, col.G, col.B, 0.72f * shimmer), 2.0f * esc);
		TxtIzq(sub, yT + 19.5f * esc, fsS, new Color(0.96f, 0.99f, 1.00f));
		TxtIzq($"{Mathf.RoundToInt(_puntuacionVisual):N0} PTS", yT + 36.5f * esc, fsP, new Color(0.45f, 1.0f, 0.78f));

		// Prólogo: cuenta regresiva clara arriba-centro SIN flechas falsas dando vueltas hasta que se abra la falla real!
		if (Etapa == EtapaApocalipsis.PrologoEclipse)
		{
			int segsProl = Mathf.CeilToInt(Mathf.Max(0.0f, _tiempoEtapa));
			string lin1 = $"ECLIPSE TOTAL  ·  SISMO EN {segsProl} s";
			string lin2 = "Quédate en la calle abierta — la falla sísmica se abrirá frente a ti";
			int fsP1 = Mathf.Max(14, Mathf.RoundToInt(15.0f * esc));
			int fsP2 = Mathf.Max(12, Mathf.RoundToInt(12.6f * esc));
			float yP = Mathf.Round((_esMovil ? 92.0f : 88.0f) * esc);
			float wP1 = font.GetStringSize(lin1, HorizontalAlignment.Left, -1, fsP1).X;
			float wP2 = font.GetStringSize(lin2, HorizontalAlignment.Left, -1, fsP2).X;
			Vector2 pP1 = new Vector2(sz.X * 0.5f - wP1 * 0.5f, yP);
			Vector2 pP2 = new Vector2(sz.X * 0.5f - wP2 * 0.5f, yP + 20.0f * esc);
			_overlayDinamico.DrawStringOutline(font, pP1, lin1, HorizontalAlignment.Left, -1, fsP1, 4, new Color(0, 0, 0, 0.96f));
			_overlayDinamico.DrawString(font, pP1, lin1, HorizontalAlignment.Left, -1, fsP1, new Color(0.84f, 0.68f, 1.0f));
			_overlayDinamico.DrawStringOutline(font, pP2, lin2, HorizontalAlignment.Left, -1, fsP2, 4, new Color(0, 0, 0, 0.96f));
			_overlayDinamico.DrawString(font, pP2, lin2, HorizontalAlignment.Left, -1, fsP2, Colors.White);
			return;
		}

		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam) || !_objetivoGuiaActual.HasValue) return;

		Vector3 posObj = _objetivoGuiaActual.Value;
		Vector3 posBrujula = posObj;
		if (_rutaCallesGps != null && _rutaCallesGps.RutaActiva && _rutaCallesGps.SiguientePuntoGuiaMundo.HasValue)
		{
			// Sincronizar 100% la brújula 360° con el siguiente giro real sobre la calle (jamás contra paredes!)
			posBrujula = _rutaCallesGps.SiguientePuntoGuiaMundo.Value;
		}
		else if (_jugador != null && Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito)
		{
			var rutaPaso = ConstruirRutaLocalConRampa(_jugador.GlobalPosition, posObj);
			if (rutaPaso.Count >= 2 && _jugador.GlobalPosition.DistanceSquaredTo(rutaPaso[1]) > 2.25f)
				posBrujula = rutaPaso[1];
		}
		float distObj = (_rutaCallesGps != null && _rutaCallesGps.RutaActiva && _rutaCallesGps.DistanciaRutaMetros > 1.0f)
			? _rutaCallesGps.DistanciaRutaMetros
			: (_jugador != null ? _jugador.GlobalPosition.DistanceTo(posObj) : cam.GlobalPosition.DistanceTo(posObj));

		// 2. FLECHA-BRÚJULA PRINCIPAL GRANDE ARRIBA-CENTRO (gira suavemente 360° siguiendo el paso exacto de la rampa/objetivo!)
		Vector3 fwdCam = -cam.GlobalTransform.Basis.Z;
		fwdCam.Y = 0.0f;
		if (fwdCam.LengthSquared() < 0.001f) fwdCam = Vector3.Forward;
		fwdCam = fwdCam.Normalized();
		Vector3 rightCam = new Vector3(-fwdCam.Z, 0.0f, fwdCam.X);
		Vector3 deltaXZ = posBrujula - cam.GlobalPosition;
		deltaXZ.Y = 0.0f;
		float angRel = 0.0f;
		if (deltaXZ.LengthSquared() > 0.05f)
		{
			Vector3 dirObj = deltaXZ.Normalized();
			angRel = Mathf.Atan2(dirObj.Dot(rightCam), dirObj.Dot(fwdCam));
		}

		Vector2 cBr = new Vector2(sz.X * 0.5f, Mathf.Round((_esMovil ? 88.0f : 84.0f) * esc));
		float rBr = 15.5f * esc;
		float pulsoBr = 1.0f + 0.10f * Mathf.Sin(_animTiempo * 7.0f);
		Color cGu = _colorGuiaActual;

		// Anillo halo fino transparente (arriba-centro bien despejado de la mira y de la cabeza del avatar!)
		_overlayDinamico.DrawArc(cBr, rBr * 1.15f, 0, Mathf.Tau, 24, new Color(cGu.R, cGu.G, cGu.B, 0.42f), 1.8f * esc);

		// Flecha vector grande girada en angRel (0 = hacia arriba / directo adelante!)
		Vector2 fwd2 = new Vector2(Mathf.Sin(angRel), -Mathf.Cos(angRel));
		Vector2 perp2 = new Vector2(-fwd2.Y, fwd2.X);
		float sA = rBr * 0.96f * pulsoBr;
		Vector2 tip = cBr + fwd2 * sA;
		Vector2 leftW = cBr - fwd2 * (sA * 0.52f) + perp2 * (sA * 0.68f);
		Vector2 midTail = cBr - fwd2 * (sA * 0.16f);
		Vector2 rightW = cBr - fwd2 * (sA * 0.52f) - perp2 * (sA * 0.68f);
		_overlayDinamico.DrawColoredPolygon(new[] { tip, leftW, midTail, rightW }, cGu);
		_overlayDinamico.DrawPolyline(new[] { tip, leftW, midTail, rightW, tip }, new Color(0.01f, 0.02f, 0.05f, 0.92f), 2.0f * esc);

		// Línea 1: Objetivo + distancia ("ESTADIO HERMANOS GHERSI · 320 m") con contorno nítido legible sobre cielo claro!
		string cue = $"{_nombreGuiaActual}  ·  {distObj:F0} m";
		int fsCue = Mathf.Max(13, Mathf.RoundToInt(13.8f * esc));
		float wCue = font.GetStringSize(cue, HorizontalAlignment.Left, -1, fsCue).X;
		Vector2 pCue = new Vector2(cBr.X - wCue * 0.5f, cBr.Y + rBr + 17.0f * esc);
		_overlayDinamico.DrawStringOutline(font, pCue, cue, HorizontalAlignment.Left, -1, fsCue, 4, new Color(0, 0, 0, 0.96f));
		_overlayDinamico.DrawString(font, pCue, cue, HorizontalAlignment.Left, -1, fsCue, cGu);

		// Línea 2: Instrucción EXACTA y directa de qué hacer ahora mismo (alto contraste legible en cualquier fondo!)
		if (!string.IsNullOrEmpty(_instruccionGuiaActual))
		{
			int fsIns = Mathf.Max(12, Mathf.RoundToInt(12.6f * esc));
			float wIns = font.GetStringSize(_instruccionGuiaActual, HorizontalAlignment.Left, -1, fsIns).X;
			Vector2 pIns = new Vector2(cBr.X - wIns * 0.5f, pCue.Y + 18.0f * esc);
			_overlayDinamico.DrawStringOutline(font, pIns, _instruccionGuiaActual, HorizontalAlignment.Left, -1, fsIns, 4, new Color(0, 0, 0, 0.96f));
			_overlayDinamico.DrawString(font, pIns, _instruccionGuiaActual, HorizontalAlignment.Left, -1, fsIns, Colors.White);
		}

		// 3. FLECHA ▼ SOBRE EL OBJETIVO EN 3D: SOLO mostrar cuando está cerca (<= 48m) y visible (jamás flotando detrás de edificios a 800m contradiciendo la ruta de calle!)
		bool mostrarMarcadorDirecto = distObj >= 5.5f && distObj <= 48.0f && !(_rutaCallesGps != null && _rutaCallesGps.RutaActiva && distObj > 28.0f);
		if (!mostrarMarcadorDirecto) return;

		Vector3 rel = cam.GlobalTransform.AffineInverse() * (posObj + Vector3.Up * 2.15f);
		bool enfrente = rel.Z < -0.25f;
		Vector2 proj = enfrente ? cam.UnprojectPosition(posObj + Vector3.Up * 2.15f) : Vector2.Zero;
		bool enPant = enfrente && proj.X > sz.X * 0.06f && proj.X < sz.X * 0.94f && proj.Y > sz.Y * 0.08f && proj.Y < sz.Y * 0.88f;

		if (enPant)
		{
			float bob = Mathf.Sin(_animTiempo * 6.0f) * 7.0f * esc;
			Vector2 pt = proj + new Vector2(0.0f, -14.0f * esc + bob);
			float wF = 14.0f * esc;
			float hF = 16.0f * esc;
			Vector2[] tri = { pt + new Vector2(0, hF), pt + new Vector2(-wF, 0), pt + new Vector2(wF, 0) };
			_overlayDinamico.DrawColoredPolygon(tri, cGu);
			_overlayDinamico.DrawPolyline(new[] { tri[0], tri[1], tri[2], tri[0] }, new Color(0, 0, 0, 0.88f), 2.2f * esc);
			// Segundo chevron superior estilo GPS
			Vector2 pt2 = pt + new Vector2(0, -10.0f * esc);
			_overlayDinamico.DrawPolyline(new[] { pt2 + new Vector2(-wF * 0.72f, 0), pt2 + new Vector2(0, hF * 0.55f), pt2 + new Vector2(wF * 0.72f, 0) }, new Color(cGu.R, cGu.G, cGu.B, 0.80f), 3.0f * esc);
		}
		else
		{
			Vector2 dir2 = new Vector2(rel.X, -rel.Y);
			if (dir2.LengthSquared() < 0.0001f) dir2 = Vector2.Down;
			dir2 = dir2.Normalized();
			Vector2 perpE = new Vector2(-dir2.Y, dir2.X);
			Vector2 ancla = sz * 0.5f + new Vector2(dir2.X * sz.X * 0.40f, dir2.Y * sz.Y * 0.36f);
			float tE = 18.0f * esc * pulsoBr;
			Vector2[] triE = { ancla + dir2 * tE, ancla - dir2 * (tE * 0.5f) + perpE * (tE * 0.72f), ancla - dir2 * (tE * 0.5f) - perpE * (tE * 0.72f) };
			_overlayDinamico.DrawColoredPolygon(triE, cGu);
			_overlayDinamico.DrawPolyline(new[] { triE[0], triE[1], triE[2], triE[0] }, new Color(0, 0, 0, 0.88f), 2.2f * esc);
		}
	}

	private void LimpiarEscenaMision()
	{
		_sobrevivientes.Clear();
		_valvulasGas.Clear();
		_puntosCablesAbismo.Clear();
		OcultarFlechas3DLocales();
		_rutaCallesGps?.EstablecerObjetivo(null, true);
		foreach (var c in _comandosCrater) if (c != null && IsInstanceValid(c)) c.QueueFree();
		_comandosCrater.Clear();
		foreach (var em in _emergenciasInf) if (em.Cuerpo != null && IsInstanceValid(em.Cuerpo)) em.Cuerpo.QueueFree();
		_emergenciasInf.Clear();
		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo)) _raizEscenaAbismo.QueueFree();
		_raizEscenaAbismo = null;
		if (_bovedaRaiz != null && IsInstanceValid(_bovedaRaiz)) _bovedaRaiz.QueueFree();
		_bovedaRaiz = null;
		if (_nucleoCraterNodo != null && IsInstanceValid(_nucleoCraterNodo)) _nucleoCraterNodo.QueueFree();
		_nucleoCraterNodo = null;
		if (_balizaEvacuacionRaiz != null && IsInstanceValid(_balizaEvacuacionRaiz)) _balizaEvacuacionRaiz.QueueFree();
		_balizaEvacuacionRaiz = null;
		if (_mundo?.Clima?.Extremo?.Desastres != null)
		{
			_mundo.Clima.Extremo.Desastres.PausarRespawnMeteoritoPorMision = false;
			_mundo.Clima.Extremo.Desastres.ModoMisionAbismoLimpio = false;
			_mundo.Clima.Extremo.Desastres.SilenciarRadioGenericaPorMision = false;
		}
		if (_mundo?.Gestor?.Audio != null) _mundo.Gestor.Audio.BloquearVozDesastrePorMision = false;
		if (_jugador?.RadarActual != null)
		{
			_jugador.RadarActual.ObjetivoMisionPos = null;
			_jugador.RadarActual.VehiculoAliadoMisionPos = null;
			_jugador.RadarActual.TextoRadarMision = "";
		}
		EstablecerExcepcionSuelo(false);
	}

	public override void _ExitTree()
	{
		EstablecerExcepcionSuelo(false);
		if (_mundo?.Clima?.Extremo?.Desastres != null)
		{
			_mundo.Clima.Extremo.Desastres.ModoMisionAbismoLimpio = false;
			_mundo.Clima.Extremo.Desastres.SilenciarRadioGenericaPorMision = false;
			_mundo.Clima.Extremo.Desastres.PausarRespawnMeteoritoPorMision = false;
		}
		if (_mundo?.Gestor?.Audio != null) _mundo.Gestor.Audio.BloquearVozDesastrePorMision = false;
	}

	private void EstablecerExcepcionSuelo(bool atravesarSuelo)
	{
		if (_excepcionSueloActiva == atravesarSuelo || _jugador == null || !IsInstanceValid(_jugador) || _mundo == null) return;
		_excepcionSueloActiva = atravesarSuelo;
		var suelos = _mundo.CuerposSuperficieSuelo;
		for (int i = 0; i < suelos.Count; i++)
		{
			var s = suelos[i];
			if (s == null || !IsInstanceValid(s)) continue;
			if (atravesarSuelo) _jugador.AddCollisionExceptionWith(s);
			else _jugador.RemoveCollisionExceptionWith(s);
		}
	}

	private void ActualizarAccesoFisicoAbismoYCrater()
	{
		if (_jugador == null || _mundo == null || _jugador.EnVehiculo)
		{
			EstablecerExcepcionSuelo(false);
			return;
		}
		Vector3 pj = _jugador.GlobalPosition;
		bool sobreAbertura = false;

		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo) &&
			Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito)
		{
			Vector3 rel = pj - _posRampaEntrada;
			float along = rel.Dot(_dirAbismo);
			float lat = Mathf.Abs(rel.Dot(_rightAbismo));
			if (along >= -0.4f && along <= 68.5f && lat <= 7.8f)
				sobreAbertura = true;
			if (pj.Y < _yFondoAbismo - 6.0f)
			{
				_jugador.GlobalPosition = _posFondoAbismo + _dirAbismo * 4.0f + Vector3.Up * 0.04f;
				_jugador.Velocity = Vector3.Zero;
			}
		}

		var des = _mundo.Clima?.Extremo?.Desastres;
		if (!sobreAbertura && des != null && des.CraterActivo)
		{
			Vector2 dC = new Vector2(pj.X - des.CraterCentro.X, pj.Z - des.CraterCentro.Z);
			if (dC.Length() <= Mathf.Max(11.5f, des.CraterRadio - 0.6f))
				sobreAbertura = true;
			// Red de seguridad en el cráter: JAMÁS caer al vacío ni ser teletransportado a otro lado del mapa!
			if (dC.Length() <= des.CraterRadio + 5.0f && pj.Y < des.CraterCentro.Y - 6.8f)
			{
				_jugador.GlobalPosition = new Vector3(des.CraterCentro.X - 2.2f, des.CraterCentro.Y - 3.6f, des.CraterCentro.Z);
				_jugador.Velocity = Vector3.Zero;
			}
		}

		if (!sobreAbertura)
		{
			float sy = _mundo.ObtenerAlturaSuelo(pj.X, pj.Z);
			if (pj.Y < sy - 0.75f) sobreAbertura = true;
		}
		EstablecerExcepcionSuelo(sobreAbertura);
	}

	public void IniciarCampana()
	{
		if (_mundo == null || _jugador == null) return;
		LimpiarEscenaMision();
		if (_panelResultados != null) _panelResultados.Visible = false;
		ActualizarLayoutHud();

		_puntuacion = 0;
		_puntuacionVisual = 0.0f;
		_scorePop = 0.0f;
		_tiempoTotal = 0.0f;
		_sobrevivientesRescatados = 0;
		_valvulasCerradas = 0;
		_comandosAbatidos = 0;
		_contenedorRecogido = false;
		_nucleoExtraido = false;
		_motoEscapeSpawneada = false;
		_meteoritoAceleradoAlSalir = false;
		TieneContenedorTermico = false;
		TieneNucleoMeteorito = false;
		_eclipseDisparadoPrologo = false;

		// SIEMPRE arrancar en calle abierta y despejada (JAMÁS atrapado dentro de una casa como #10380!)
		Vector3? posCalle = _mundo.BuscarPuntoCalleDespejado(new Vector3(-74.0f, 0.0f, 152.0f), 0.0f, 75.0f, 4.5f)
			?? _mundo.BuscarPuntoCalleDespejado(_jugador.GlobalPosition, 0.0f, 110.0f, 4.2f);
		Vector3 posIni = posCalle ?? new Vector3(-74.0f, _mundo.ObtenerAlturaSuelo(-74.0f, 152.0f), 152.0f);
		posIni.Y = _mundo.ObtenerAlturaSuelo(posIni.X, posIni.Z) + 0.02f;
		_jugador.GlobalPosition = posIni;
		_jugador.Velocity = Vector3.Zero;

		// Pre-calcular la dirección despejada de la grieta y orientar la vista del jugador hacia allá
		_dirAbismo = ElegirDireccionMasDespejada(posIni);
		_rightAbismo = new Vector3(-_dirAbismo.Z, 0.0f, _dirAbismo.X);
		_jugador.Rotation = new Vector3(0.0f, Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z), 0.0f);

		_jugador.Curar(100.0f);
		_jugador.AgregarMunicionPesada(6, 6);
		_jugador.ArmasBloqueadasPorMision = false;

		_mundo.Clima?.EstablecerHoraMisionCinematica(13.5f, true);
		_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Ninguno, esSorpresivo: false);
		if (_mundo.Clima?.Extremo?.Desastres != null)
		{
			_mundo.Clima.Extremo.Desastres.SilenciarRadioGenericaPorMision = true;
			_mundo.Clima.Extremo.Desastres.ModoMisionAbismoLimpio = true;
		}
		if (_mundo.Gestor?.Audio != null)
		{
			_mundo.Gestor.Audio.DetenerVozDesastre();
			_mundo.Gestor.Audio.BloquearVozDesastrePorMision = true;
		}

		Etapa = EtapaApocalipsis.PrologoEclipse;
		_tiempoEtapa = 8.0f;
		_timerRayoPrologo = 2.6f;

		// NO mostrar flechas ni brújula durante el prólogo (evita caminar en círculos antes de que se abra la falla real!)
		_objetivoGuiaActual = null;
		_nombreGuiaActual = "";
		_instruccionGuiaActual = "";
		_colorGuiaActual = new Color(0.76f, 0.56f, 1.0f);
		_objetivoEnAbismoActual = false;
		OcultarFlechas3DLocales();
		_rutaCallesGps?.EstablecerObjetivo(null, true);

		Vector3 puntoRefPrologo = posIni + _dirAbismo * 13.0f;
		puntoRefPrologo.Y = _mundo.ObtenerAlturaSuelo(puntoRefPrologo.X, puntoRefPrologo.Z);

		float dur = ReproducirVoz("prologo");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Eclipse,
			"PRÓLOGO · EL CIELO SE OSCURECE",
			"CAMPAÑA APOCALIPSIS EN MARACAY (5 ETAPAS)",
			"ECLIPSE SOLAR TOTAL EN LA COROMOTO",
			puntoRefPrologo,
			"Mantente en la calle abierta: la falla sísmica se abrirá frente a ti en pocos segundos.",
			Mathf.Min(dur, 7.5f));
		TelemetriaLive.Info("MISION_APO", $"CAMPANA_APOCALIPSIS_INICIADA en calle ({posIni.X:F1}, {posIni.Z:F1})");
	}

	private void MostrarPantallaHolografica(PantallaAlertaDesastre3D.ModoAlerta modo, string titulo, string subtitulo, string procedencia, Vector3 posObjetivo, string rutaTexto, float duracionSeg)
	{
		var pant = _mundo?.Clima?.Extremo?.Desastres?.PantallaAlerta;
		if (pant == null || _mundo == null || _jugador == null) return;

		var (lat, lon) = _mundo.LocalXZAGps(posObjetivo.X, posObjetivo.Z);
		float dist = _jugador.GlobalPosition.DistanceTo(posObjetivo);
		string calle = _mundo.ObtenerCalleCercana(posObjetivo, 75.0f);
		if (string.IsNullOrEmpty(calle)) calle = "La Coromoto · Sector 5";

		pant.Datos.Titulo = titulo;
		pant.Datos.Subtitulo = subtitulo;
		pant.Datos.Procedencia = procedencia;
		pant.Datos.LugarExacto = $"{calle} ({dist:F0} m)";
		pant.Datos.RutaComoLlegar = rutaTexto;
		pant.Datos.CoordenadasGps = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";
		pant.Datos.DistanciaMetros = dist;
		pant.Datos.LineaEstado = $"ETAPA {Math.Max(1, (int)Etapa - 1)}/5 · PTS {_puntuacion:N0}";
		pant.Mostrar(modo, Mathf.Clamp(duracionSeg, 7.0f, 13.0f));
	}

	private Vector3 ElegirDireccionMasDespejada(Vector3 origen)
	{
		Vector3 mejorDir = Vector3.Forward;
		if (_mundo == null) return mejorDir;
		int mejorConteo = int.MaxValue;
		var edificios = _mundo.ObtenerEdificiosCercanosEnChunks(origen, 96.0f);
		for (int k = 0; k < 12; k++)
		{
			float ang = k * (Mathf.Tau / 12.0f);
			Vector3 d = new Vector3(Mathf.Cos(ang), 0.0f, Mathf.Sin(ang));
			Vector3 r = new Vector3(-d.Z, 0.0f, d.X);
			Vector3 pIni = origen + d * 12.0f;
			int hits = 0;
			foreach (var ed in edificios)
			{
				if (ed == null || ed.Destruido) continue;
				Vector3 rel = new Vector3(ed.CentroXZ.X - pIni.X, 0.0f, ed.CentroXZ.Y - pIni.Z);
				float along = rel.Dot(d);
				float lat = Mathf.Abs(rel.Dot(r));
				if (along >= -4.0f && along <= 74.0f && lat <= 13.0f) hits++;
			}
			if (hits < mejorConteo)
			{
				mejorConteo = hits;
				mejorDir = d;
				if (hits == 0) break;
			}
		}
		return mejorDir;
	}

	// =========================================================================
	// ETAPA 1 — RESCATE EN EL ABISMO (TODO SÓLIDO: BUS, CARROS Y 4 SOBREVIVIENTES)
	// =========================================================================
	private void IniciarEtapa1RescateAbismo()
	{
		Etapa = EtapaApocalipsis.Etapa1RescateAbismo;
		_tiempoEtapa = 0.0f;
		_sobrevivientesRescatados = 0;
		_timerAuxilioAudio = 8.0f;

		var des = _mundo.Clima?.Extremo?.Desastres;
		if (des != null)
		{
			des.ModoMisionAbismoLimpio = true;
			des.SilenciarRadioGenericaPorMision = true;
		}
		_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Terremoto, esSorpresivo: false);

		_dirAbismo = ElegirDireccionMasDespejada(_jugador.GlobalPosition);
		_rightAbismo = new Vector3(-_dirAbismo.Z, 0.0f, _dirAbismo.X);

		_posRampaEntrada = _jugador.GlobalPosition + _dirAbismo * 13.0f;
		_ySuperficieAbismo = _mundo.ObtenerAlturaSuelo(_posRampaEntrada.X, _posRampaEntrada.Z);
		_posRampaEntrada.Y = _ySuperficieAbismo;
		_yFondoAbismo = _ySuperficieAbismo - 11.2f;
		_posFondoAbismo = _posRampaEntrada + _dirAbismo * 26.0f;
		_posFondoAbismo.Y = _yFondoAbismo;

		Vector2 segA = new Vector2(_posRampaEntrada.X - _dirAbismo.X * 0.4f, _posRampaEntrada.Z - _dirAbismo.Z * 0.4f);
		Vector2 segB = new Vector2(_posRampaEntrada.X + _dirAbismo.X * 70.0f, _posRampaEntrada.Z + _dirAbismo.Z * 70.0f);
		des?.AbrirFallaEnSegmentoMision(segA, segB, 8.6f, 11.2f, _ySuperficieAbismo);

		ConstruirEscenarioAbismoTransitable();
		SpawnearCuatroSobrevivientesAbismo();

		float dur = ReproducirVoz("etapa1_abismo");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Terremoto,
			"ETAPA 1/5 · RESCATE EN EL ABISMO",
			"TERREMOTO M 8.6 — FALLA ABIERTA",
			"4 SEÑALES VITALES DETECTADAS ABAJO",
			_posFondoAbismo,
			"Sigue las flechas 3D hacia abajo por la rampa y rescata a los 4 sobrevivientes con [E] o Palanca.",
			dur);
	}

	private StaticBody3D InstanciarVehiculoGlbSolido(string nombre, string resPath, Vector3 pos, Vector3 rotDeg, Vector3 tamColision, Vector3 offsetColision)
	{
		var cuerpo = new StaticBody3D
		{
			Name = nombre,
			GlobalPosition = pos,
			RotationDegrees = rotDeg,
			CollisionLayer = 1,
			CollisionMask = 1,
		};
		cuerpo.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = tamColision },
			Position = offsetColision,
		});
		if (ResourceLoader.Exists(resPath))
		{
			var scn = ResourceLoader.Load<PackedScene>(resPath);
			if (scn != null)
			{
				var inst = scn.Instantiate<Node3D>();
				DesactivarSombrasRecursivo(inst);
				cuerpo.AddChild(inst);
			}
		}
		_raizEscenaAbismo.AddChild(cuerpo);
		return cuerpo;
	}

	private static void DesactivarSombrasRecursivo(Node nodo)
	{
		if (nodo is GeometryInstance3D g) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (Node ch in nodo.GetChildren()) DesactivarSombrasRecursivo(ch);
	}

	private void ConstruirEscenarioAbismoTransitable()
	{
		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo)) _raizEscenaAbismo.QueueFree();
		_raizEscenaAbismo = new Node3D { Name = "EscenarioAbismoMision03" };
		AddChild(_raizEscenaAbismo);

		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		float yawDeg = Mathf.RadToDeg(yaw);
		var matAsfalto = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.18f, 0.20f), Roughness = 0.90f };
		var matPisoSolido = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.19f, 0.18f), Roughness = 0.94f };
		var matFaro = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.96f, 0.75f) };

		void AgregarBloqueSolido(string nom, Vector3 pos, Vector3 rotDeg, Vector3 sz, Material mat)
		{
			var sb = new StaticBody3D { Name = nom, GlobalPosition = pos, RotationDegrees = rotDeg, CollisionLayer = 1, CollisionMask = 1 };
			sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = sz }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz } });
			_raizEscenaAbismo.AddChild(sb);
		}

		// 1. Plataforma de entrada firme + Rampa ancha de asfalto colapsado (0 escalón, 0 caída antes de la rampa)
		AgregarBloqueSolido("EntradaRampaSolida", _posRampaEntrada - _dirAbismo * 1.35f + Vector3.Down * 0.28f, new Vector3(0.0f, yawDeg, 0.0f), new Vector3(9.2f, 0.60f, 4.2f), matAsfalto);
		Vector3 midRampa = (_posRampaEntrada + _posFondoAbismo) * 0.5f + Vector3.Down * 0.35f;
		float pitchRampaDeg = -Mathf.RadToDeg(Mathf.Atan2(_ySuperficieAbismo - _yFondoAbismo, 26.0f));
		AgregarBloqueSolido("RampaColapsadaAbismo", midRampa, new Vector3(pitchRampaDeg, yawDeg, 0.0f), new Vector3(9.0f, 0.90f, 29.0f), matAsfalto);

		// 2. Piso firme y continuo a -11.2m de pared a pared
		Vector3 centroFondo = _posFondoAbismo + _dirAbismo * 21.0f;
		AgregarBloqueSolido("SueloAbismoPrincipal", centroFondo + Vector3.Down * 0.45f, new Vector3(0, yawDeg, 0), new Vector3(17.5f, 1.0f, 48.0f), matPisoSolido);

		// 3. Cables chispeando en los acantilados laterales
		for (int lado = -1; lado <= 1; lado += 2)
		{
			for (int k = 0; k < 3; k++)
			{
				Vector3 pCable = _posFondoAbismo + _dirAbismo * (6.0f + k * 12.0f) + _rightAbismo * (lado * 6.8f) + Vector3.Up * (3.2f + (k % 2) * 1.4f);
				_puntosCablesAbismo.Add(pCable);
			}
		}

		// 4. Autobús REAL Sector Zero (bus_sector_zero.glb) CON COLISIONADOR SÓLIDO EXACTO (3.07x3.31x10.39, jamás traspasable!)
		Vector3 posBus = _posFondoAbismo + _dirAbismo * 8.5f - _rightAbismo * 5.2f + Vector3.Up * 0.25f;
		InstanciarVehiculoGlbSolido("AutobusSectorZeroSolido", "res://assets/models/vehicles/bus_sector_zero.glb", posBus, new Vector3(10.0f, yawDeg + 18.0f, -20.0f), new Vector3(3.07f, 3.31f, 10.39f), new Vector3(0.0f, 1.65f, 0.0f));

		// 5. Dos carros REALES volcados CON COLISIONADOR SÓLIDO EXACTO y faros encendidos
		Vector3 pAuto1 = _posFondoAbismo + _dirAbismo * 16.0f + _rightAbismo * 5.2f + Vector3.Up * 0.95f;
		Vector3 pAuto2 = _posFondoAbismo + _dirAbismo * 26.5f - _rightAbismo * 5.2f + Vector3.Up * 0.95f;
		InstanciarVehiculoGlbSolido("AutoVolcado1Solido", "res://assets/models/vehicles/car_sedan.glb", pAuto1, new Vector3(8.0f, yawDeg - 35.0f, 165.0f), new Vector3(1.94f, 1.34f, 4.36f), new Vector3(0.0f, 0.67f, 0.0f));
		InstanciarVehiculoGlbSolido("AutoVolcado2Solido", "res://assets/models/vehicles/car_suv.glb", pAuto2, new Vector3(-6.0f, yawDeg + 142.0f, 172.0f), new Vector3(2.07f, 1.73f, 4.61f), new Vector3(0.0f, 0.86f, 0.0f));

		foreach (var pAuto in new[] { pAuto1, pAuto2 })
		{
			_raizEscenaAbismo.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 5 }, GlobalPosition = pAuto + Vector3.Up * 0.25f, MaterialOverride = matFaro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}
		_raizEscenaAbismo.AddChild(new OmniLight3D { GlobalPosition = _posFondoAbismo + _dirAbismo * 18.0f + Vector3.Up * 3.8f, LightColor = new Color(1.0f, 0.90f, 0.72f), LightEnergy = 1.65f, OmniRange = 28.0f, ShadowEnabled = false });
	}

	/// <summary>
	/// Construye un sobreviviente humano REAL 3D animado (AvatarRigController con avatar_01..07.glb, sin armas)
	/// con fallback humanoide articulado completo (cero rectángulos/bloques), aro luminoso y etiqueta flotante.
	/// </summary>
	private void InstanciarSobrevivienteHumano3D(
		StaticBody3D cuerpo,
		int indiceVariante,
		string etiqueta,
		Color colorAcento,
		float yAro,
		bool conBalizaAlta,
		out AvatarRigController rigOut,
		out Node3D bIzqFallback,
		out Node3D bDerFallback,
		out MeshInstance3D aroOut)
	{
		rigOut = null;
		bIzqFallback = null;
		bDerFallback = null;

		int totalAv = Math.Max(1, AvatarCatalog.Avatares.Count);
		int avJug = AvatarCatalog.PerfilActual?.AvatarId ?? 0;
		int paso = Math.Max(1, totalAv - 1);
		int avId = (avJug + 1 + (Math.Abs(indiceVariante) % paso)) % totalAv;

		var rig = new AvatarRigController { Name = $"AvatarSobreviviente_{indiceVariante}" };
		cuerpo.AddChild(rig);
		bool okRig = rig.CargarAvatar(avId, modoPreview: false, cargarArmas: false);
		if (okRig)
		{
			rig.EstablecerModoPrimeraPersona(false);
			rig.EstablecerModoCasual(true);
			rig.ActualizarMovimiento(Vector2.Zero, true, false, false, 0.0f, false);
			rig.EstablecerLodDistancia(_esMovil ? 32.0f : 14.0f);
			if (_esMovil) DesactivarSombrasRecursivo(rig);
			rigOut = rig;
		}
		else
		{
			rig.QueueFree();
			// Fallback humanoide articulado detallado (2 piernas, zapatos, torso, cabeza, cabello y brazos saludando)
			var matCamisa = new StandardMaterial3D { AlbedoColor = colorAcento.Lerp(Colors.White, 0.18f), Roughness = 0.72f };
			var matPant = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.24f, 0.36f), Roughness = 0.85f };
			var matZapato = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.10f, 0.12f), Roughness = 0.80f };
			var matPiel = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.58f, 0.44f), Roughness = 0.75f };
			var matPelo = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.10f, 0.08f), Roughness = 0.85f };

			cuerpo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.08f, Height = 0.76f, RadialSegments = 8 }, Position = new Vector3(-0.11f, 0.42f, 0), MaterialOverride = matPant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.08f, Height = 0.76f, RadialSegments = 8 }, Position = new Vector3(0.11f, 0.42f, 0), MaterialOverride = matPant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.10f, 0.24f) }, Position = new Vector3(-0.11f, 0.05f, -0.04f), MaterialOverride = matZapato, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.10f, 0.24f) }, Position = new Vector3(0.11f, 0.05f, -0.04f), MaterialOverride = matZapato, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.62f, 0.24f) }, Position = new Vector3(0, 1.12f, 0), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.145f, Height = 0.30f, RadialSegments = 10, Rings = 6 }, Position = new Vector3(0, 1.60f, 0), MaterialOverride = matPiel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.152f, Height = 0.16f, RadialSegments = 10, Rings = 5 }, Position = new Vector3(0, 1.69f, 0.01f), MaterialOverride = matPelo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

			bIzqFallback = new Node3D { Position = new Vector3(-0.27f, 1.38f, 0) };
			bIzqFallback.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.050f, Height = 0.56f, RadialSegments = 8 }, Position = new Vector3(0, 0.24f, 0), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(bIzqFallback);

			bDerFallback = new Node3D { Position = new Vector3(0.27f, 1.38f, 0) };
			bDerFallback.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.050f, Height = 0.56f, RadialSegments = 8 }, Position = new Vector3(0, 0.24f, 0), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(bDerFallback);
		}

		aroOut = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = conBalizaAlta ? 0.88f : 0.68f, OuterRadius = conBalizaAlta ? 1.08f : 0.78f, Rings = 16, RingSegments = 6 },
			Position = new Vector3(0.0f, yAro, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(colorAcento.R, colorAcento.G, colorAcento.B, 0.90f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		cuerpo.AddChild(aroOut);

		if (conBalizaAlta)
		{
			cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.54f, Height = 68.0f, RadialSegments = 10 },
				Position = new Vector3(0.0f, 34.0f, 0.0f),
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(colorAcento.R, colorAcento.G, colorAcento.B, 0.46f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		if (!string.IsNullOrEmpty(etiqueta))
		{
			cuerpo.AddChild(new Label3D
			{
				Text = etiqueta,
				Position = new Vector3(0.0f, 2.22f, 0.0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 32,
				PixelSize = 0.0052f,
				Modulate = colorAcento.Lightened(0.20f),
				OutlineSize = 7,
				OutlineModulate = Colors.Black,
				VisibilityRangeEnd = conBalizaAlta ? 68.0f : 38.0f,
			});
		}
	}

	/// <summary>
	/// Construye una Caja Táctica de Suministros Médicos detallada (paleta elevada, baúl blindado, tapa metálica,
	/// correas de acero, emblema de cruz médica y baliza cian alta sobre el agua).
	/// </summary>
	private void AgregarVisualCajaSuministros3D(StaticBody3D cuerpo, out MeshInstance3D aroOut)
	{
		Color colCian = new Color(0.32f, 0.96f, 1.0f);
		var matPaleta = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.19f, 0.22f), Roughness = 0.88f };
		var matCuerpo = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.29f, 0.25f), Metallic = 0.25f, Roughness = 0.58f };
		var matTapa = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.20f, 0.24f), Metallic = 0.45f, Roughness = 0.42f };
		var matCorrea = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.12f, 0.14f), Metallic = 0.70f, Roughness = 0.35f };
		var matBlanco = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.97f, 0.99f), Roughness = 0.45f };
		var matCruz = new StandardMaterial3D { AlbedoColor = new Color(0.94f, 0.18f, 0.18f), Roughness = 0.40f };
		var matLed = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = colCian };

		// Base elevada para sobresalir limpiamente del agua de inundación
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.10f, 0.28f, 0.80f) }, Position = new Vector3(0, 0.14f, 0), MaterialOverride = matPaleta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Baúl táctico reforzado + tapa biselada
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.98f, 0.56f, 0.68f) }, Position = new Vector3(0, 0.56f, 0), MaterialOverride = matCuerpo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.04f, 0.12f, 0.74f) }, Position = new Vector3(0, 0.89f, 0), MaterialOverride = matTapa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Correas metálicas laterales
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.68f, 0.75f) }, Position = new Vector3(-0.30f, 0.60f, 0), MaterialOverride = matCorrea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.68f, 0.75f) }, Position = new Vector3(0.30f, 0.60f, 0), MaterialOverride = matCorrea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Emblema médico superior (placa blanca + cruz roja)
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.02f, 0.34f) }, Position = new Vector3(0, 0.96f, 0), MaterialOverride = matBlanco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.03f, 0.07f) }, Position = new Vector3(0, 0.97f, 0), MaterialOverride = matCruz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.07f, 0.03f, 0.24f) }, Position = new Vector3(0, 0.97f, 0), MaterialOverride = matCruz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Barra LED frontal y trasera
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.05f, 0.04f) }, Position = new Vector3(0, 0.78f, -0.35f), MaterialOverride = matLed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.05f, 0.04f) }, Position = new Vector3(0, 0.78f, 0.35f), MaterialOverride = matLed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		aroOut = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 1.08f, Rings = 16, RingSegments = 6 },
			Position = new Vector3(0.0f, 0.58f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(colCian.R, colCian.G, colCian.B, 0.90f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		cuerpo.AddChild(aroOut);

		cuerpo.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.54f, Height = 68.0f, RadialSegments = 10 },
			Position = new Vector3(0.0f, 34.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(colCian.R, colCian.G, colCian.B, 0.46f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});

		string btnUseC = _esMovil ? "[USAR]" : "[E]";
		cuerpo.AddChild(new Label3D
		{
			Text = $"CAJA DE SUMINISTROS · {btnUseC}",
			Position = new Vector3(0.0f, 1.62f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 32,
			PixelSize = 0.0052f,
			Modulate = colCian.Lightened(0.18f),
			OutlineSize = 7,
			OutlineModulate = Colors.Black,
			VisibilityRangeEnd = 68.0f,
		});
	}

	private void SpawnearCuatroSobrevivientesAbismo()
	{
		var datos = new (string nombre, bool cientifico, float distAdelante, float lat, bool conEscombro)[]
		{
			("Sobreviviente #1", false, 6.5f, -1.6f, false),
			("Sobreviviente #2", false, 14.5f, 1.8f, true),
			("Sobreviviente #3", false, 22.5f, -1.8f, true),
			("Dr. Mendoza", true, 30.5f, 0.6f, false),
		};

		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		float yawMirandoRampa = Mathf.Atan2(_dirAbismo.X, _dirAbismo.Z);
		string btnUse = _esMovil ? "[USAR]" : "[E]";
		for (int i = 0; i < datos.Length; i++)
		{
			var d = datos[i];
			Vector3 pos = _posFondoAbismo + _dirAbismo * d.distAdelante + _rightAbismo * d.lat;
			pos.Y = _yFondoAbismo;

			// StaticBody3D SÓLIDO con CapsuleShape3D -> jamás se atraviesan los NPCs!
			var cuerpo = new StaticBody3D
			{
				Name = $"SobrevivienteAbismo_{i + 1}",
				GlobalPosition = pos,
				Rotation = new Vector3(0.0f, yawMirandoRampa, 0.0f),
				CollisionLayer = 1,
				CollisionMask = 1,
			};
			cuerpo.AddChild(new CollisionShape3D
			{
				Shape = new CapsuleShape3D { Radius = 0.42f, Height = 1.78f },
				Position = new Vector3(0.0f, 0.90f, 0.0f),
			});
			_raizEscenaAbismo.AddChild(cuerpo);

			Color colAcento = d.cientifico ? new Color(0.28f, 0.96f, 1.0f) : new Color(0.32f, 1.0f, 0.56f);
			InstanciarSobrevivienteHumano3D(
				cuerpo,
				indiceVariante: i,
				etiqueta: $"{d.nombre.ToUpperInvariant()} · {btnUse}",
				colorAcento: colAcento,
				yAro: 0.08f,
				conBalizaAlta: false,
				out var rigSob,
				out var bIzq,
				out var bDer,
				out var aro);

			EscombroRescateApocalipsis esc = null;
			if (d.conEscombro)
			{
				esc = new EscombroRescateApocalipsis();
				_raizEscenaAbismo.AddChild(esc);
				esc.Inicializar(pos - _dirAbismo * 1.15f, yaw);
				esc.AlRomper += _ =>
				{
					_mundo?.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.8f, 0.45f, 2.0f, 0.45f, new Color(0.65f, 0.60f, 0.55f, 0.88f), false);
					_mundo?.Gestor?.Audio?.ReproducirDerrumbe(0.55f);
				};
			}

			_sobrevivientes.Add(new SobrevivienteAbismo { Id = i + 1, Nombre = d.nombre, EsCientifico = d.cientifico, Cuerpo = cuerpo, Rig = rigSob, BrazoIzq = bIzq, BrazoDer = bDer, AroSonar = aro, EscombroBloqueo = esc, Pos = pos });
		}
	}

	// =========================================================================
	// ETAPA 2 — 3 VÁLVULAS DE GAS SÓLIDAS + BÓVEDA 35° SÓLIDA
	// =========================================================================
	private void IniciarEtapa2GasYBoveda()
	{
		Etapa = EtapaApocalipsis.Etapa2GasYBoveda;
		if (_jugador != null) _jugador.RegistrarCheckpointMision(_jugador.GlobalPosition, _jugador.Rotation.Y, "Etapa 2 · Válvulas y Bóveda");
		_tiempoEtapa = 0.0f;
		_valvulasCerradas = 0;
		_contenedorRecogido = false;
		if (_canalAuxilio3D != null && _canalAuxilio3D.Playing) _canalAuxilio3D.Stop();

		_jugador?.AplicarSacudida(0.85f);
		_mundo?.Gestor?.Audio?.ReproducirGrietaTierra();

		var offsetsValv = new (float dist, float lat)[] { (9.0f, 2.4f), (18.5f, -2.4f), (28.0f, 2.4f) };
		var matTubo = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.78f, 0.14f), Metallic = 0.65f, Roughness = 0.32f };
		var matVolante = new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.16f, 0.14f), Metallic = 0.55f, Roughness = 0.30f };
		var matLlama = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.52f, 0.10f, 0.90f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
		var matHazGas = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.50f, 0.12f, 0.24f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

		for (int i = 0; i < offsetsValv.Length; i++)
		{
			Vector3 pos = _posFondoAbismo + _dirAbismo * offsetsValv[i].dist + _rightAbismo * offsetsValv[i].lat;
			pos.Y = _yFondoAbismo;
			var cuerpoV = new StaticBody3D { Name = $"ValvulaGas_{i + 1}", GlobalPosition = pos, CollisionLayer = 1, CollisionMask = 1 };
			cuerpoV.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.42f, Height = 1.5f }, Position = new Vector3(0, 0.75f, 0) });
			_raizEscenaAbismo.AddChild(cuerpoV);

			cuerpoV.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.26f, Height = 1.4f, RadialSegments = 8 }, Position = new Vector3(0, 0.7f, 0), MaterialOverride = matTubo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			var vol = new Node3D { Position = new Vector3(0, 1.38f, 0) };
			vol.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.32f, Rings = 12, RingSegments = 6 }, MaterialOverride = matVolante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpoV.AddChild(vol);

			var llama = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.44f, Height = 2.6f, RadialSegments = 8 }, Position = new Vector3(0, 2.6f, 0), MaterialOverride = matLlama, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			cuerpoV.AddChild(llama);

			var haz = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.22f, Height = 10.5f, RadialSegments = 8 }, Position = new Vector3(0, 5.25f, 0), MaterialOverride = matHazGas, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			cuerpoV.AddChild(haz);

			_valvulasGas.Add(new ValvulaGasAbismo { Id = i + 1, Cuerpo = cuerpoV, Volante = vol, Llama = llama, HazLuz = haz, Pos = pos });
		}

		// Bóveda Enterrada 35° CON PAREDES SÓLIDAS + Contenedor Térmico Clasificado SÓLIDO
		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		Vector3 posBov = _posFondoAbismo + _dirAbismo * 36.0f;
		posBov.Y = _yFondoAbismo;
		_bovedaRaiz = new Node3D { Name = "BovedaEnterrada35", GlobalPosition = posBov, RotationDegrees = new Vector3(0, Mathf.RadToDeg(yaw), 0) };
		AddChild(_bovedaRaiz);

		var matBov = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.36f), Metallic = 0.42f, Roughness = 0.62f };
		var marcoInclinado = new StaticBody3D { RotationDegrees = new Vector3(0, 0, 35.0f), Position = new Vector3(0, 1.8f, 0), CollisionLayer = 1, CollisionMask = 1 };
		_bovedaRaiz.AddChild(marcoInclinado);

		void AddParedBov(Vector3 posLoc, Vector3 sz)
		{
			marcoInclinado.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = sz }, Position = posLoc, MaterialOverride = matBov, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			marcoInclinado.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz }, Position = posLoc });
		}
		AddParedBov(new Vector3(0, 2.2f, 0), new Vector3(6.2f, 0.45f, 5.4f));
		AddParedBov(new Vector3(-2.9f, 0, 0), new Vector3(0.45f, 4.4f, 5.4f));
		AddParedBov(new Vector3(2.9f, 0, 0), new Vector3(0.45f, 4.4f, 5.4f));
		AddParedBov(new Vector3(0, 0, -2.5f), new Vector3(6.2f, 4.4f, 0.45f));

		_posContenedorTermico = posBov + Vector3.Up * 0.55f;
		_contenedorTermicoNodo = new StaticBody3D { Name = "ContenedorTermicoClasificado", GlobalPosition = _posContenedorTermico, CollisionLayer = 1, CollisionMask = 1 };
		_contenedorTermicoNodo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.0f, 0.72f, 0.72f) } });
		AddChild(_contenedorTermicoNodo);
		_contenedorTermicoNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.95f, 0.68f, 0.68f) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.48f, 0.78f), Metallic = 0.65f, Roughness = 0.28f }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_contenedorTermicoNodo.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.65f, OuterRadius = 0.74f, Rings = 14, RingSegments = 6 }, Position = new Vector3(0, -0.35f, 0), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 0.96f, 1.0f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_contenedorTermicoNodo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.20f, Height = 10.0f, RadialSegments = 8 }, Position = new Vector3(0, 5.0f, 0), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.26f, 0.96f, 1.0f, 0.26f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		float dur = ReproducirVoz("etapa2_gas_boveda");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Incendios,
			"ETAPA 2/5 · FUGAS DE GAS Y BÓVEDA 35°",
			"DR. MENDOZA: ¡CIERRA LAS 3 VÁLVULAS Y TOMA EL CONTENEDOR!",
			"FUGAS EN EL CORREDOR DEL ABISMO",
			_posContenedorTermico,
			"Sigue las flechas 3D hacia cada válvula de gas [E] y luego a la Bóveda inclinada 35°.",
			dur);
	}

	// =========================================================================
	// ETAPA 3 — ESCAPE DEL ABISMO · METEORITO 40s
	// =========================================================================
	private void IniciarEtapa3EscapeMeteorito()
	{
		Etapa = EtapaApocalipsis.Etapa3EscapeMeteorito;
		if (_jugador != null) _jugador.RegistrarCheckpointMision(_jugador.GlobalPosition, _jugador.Rotation.Y, "Etapa 3 · Escape del Abismo");
		_tiempoEtapa = 40.0f;
		_timerEscombrosReplica = 1.6f;
		_meteoritoAceleradoAlSalir = false;

		if (!_motoEscapeSpawneada)
		{
			_motoEscapeSpawneada = true;
			Vector3 refMoto = _posRampaEntrada - _dirAbismo * 4.5f + _rightAbismo * 2.6f;
			Vector3 posMoto = _mundo.EstaLibreDeOtrosEdificios(refMoto.X, refMoto.Z, -1, 1.8f)
				? refMoto
				: (_mundo.BuscarPuntoCalleDespejado(_posRampaEntrada - _dirAbismo * 4.0f, 2.0f, 24.0f, 2.0f) ?? refMoto);
			posMoto.Y = _mundo.ObtenerAlturaSuelo(posMoto.X, posMoto.Z);
			float yawEscape = Mathf.Atan2(_dirAbismo.X, _dirAbismo.Z);
			_mundo.SpawnearMotoMision(posMoto, yawEscape);
			if (_jugador?.RadarActual != null)
			{
				_jugador.RadarActual.VehiculoAliadoMisionPos = posMoto;
				_jugador.RadarActual.VehiculoAliadoMisionEtiqueta = "MOTO";
			}
		}

		// Elegir punto de impacto SIEMPRE en calle despejada (55..92m, JAMÁS sobre una casa!)
		Vector3 refMet = _posRampaEntrada - _dirAbismo * 72.0f + _rightAbismo * 16.0f;
		Vector3? calleMet = _mundo.BuscarPuntoCalleDespejado(refMet, 52.0f, 115.0f, 5.5f)
			?? _mundo.BuscarPuntoCalleDespejado(_posRampaEntrada, 55.0f, 125.0f, 4.5f);
		_posObjetivoMeteorito = calleMet ?? refMet;
		_posObjetivoMeteorito.Y = _mundo.ObtenerAlturaSuelo(_posObjetivoMeteorito.X, _posObjetivoMeteorito.Z);

		var des = _mundo?.Clima?.Extremo?.Desastres;
		_mundo?.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Meteorito, esSorpresivo: false);
		if (des != null)
		{
			des.PausarRespawnMeteoritoPorMision = true;
			des.SilenciarRadioGenericaPorMision = true;
			des.LanzarMeteoritoMision(40.0f, _posObjetivoMeteorito);
		}

		ReproducirVoz("etapa3_escape");
	}

	// =========================================================================
	// ETAPA 4 — CORAZÓN DEL CRÁTER (6 Comandos Saqueadores + Núcleo)
	// =========================================================================
	private void IniciarEtapa4CorazonCrater()
	{
		Etapa = EtapaApocalipsis.Etapa4CorazonCrater;
		if (_jugador != null) _jugador.RegistrarCheckpointMision(_jugador.GlobalPosition, _jugador.Rotation.Y, "Etapa 4 · Corazón del Cráter");
		_tiempoEtapa = 0.0f;
		_comandosAbatidos = 0;
		_alertaNucleoDesbloqueado = false;
		_nucleoExtraido = false;

		var des = _mundo?.Clima?.Extremo?.Desastres;
		Vector3 centroCrater = (des != null && des.CraterActivo) ? des.CraterCentro : _posObjetivoMeteorito;
		float ySueloC = _mundo.ObtenerAlturaSuelo(centroCrater.X, centroCrater.Z);
		// Posar el Núcleo interactivo DIRECTO sobre el fondo plano sólido del cráter (-4.2m), libre de la roca!
		_posNucleoCrater = new Vector3(centroCrater.X - 1.8f, ySueloC - 4.2f, centroCrater.Z);

		_nucleoCraterNodo = new StaticBody3D { Name = "NucleoMeteoritoMision03", GlobalPosition = _posNucleoCrater, CollisionLayer = 1, CollisionMask = 1 };
		_nucleoCraterNodo.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.78f }, Position = new Vector3(0, 1.15f, 0) });
		AddChild(_nucleoCraterNodo);

		_nucleoCristal = new Node3D { Position = new Vector3(0, 1.15f, 0) };
		_nucleoCraterNodo.AddChild(_nucleoCristal);
		_nucleoCristal.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.72f, Height = 1.44f, RadialSegments = 12, Rings = 8 }, MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.56f, 0.16f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_nucleoCraterNodo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.45f, Height = 26.0f, RadialSegments = 8 }, Position = new Vector3(0, 13.0f, 0), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.54f, 0.16f, 0.30f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_comandosCrater.Clear();
		_totalComandosCrater = 6;
		for (int i = 0; i < _totalComandosCrater; i++)
		{
			float ang = i * (Mathf.Tau / _totalComandosCrater);
			float rad = 18.0f + (i % 2) * 4.5f;
			Vector3 candE = new Vector3(centroCrater.X + Mathf.Cos(ang) * rad, ySueloC, centroCrater.Z + Mathf.Sin(ang) * rad);
			if (!_mundo.EstaLibreDeOtrosEdificios(candE.X, candE.Z, -1, 1.4f))
			{
				candE = _mundo.BuscarPuntoCalleDespejado(candE, 0.0f, 24.0f, 1.6f) ?? new Vector3(centroCrater.X + Mathf.Cos(ang) * 11.0f, ySueloC, centroCrater.Z + Mathf.Sin(ang) * 11.0f);
			}
			candE.Y = _mundo.ObtenerAlturaSuelo(candE.X, candE.Z) + 0.02f;

			var ene = new EnemigoIA();
			AddChild(ene);
			ene.Inicializar(candE, pesado: (i % 3 == 0), oleada: 2, _jugador, _mundo.Combate, _mundo.Gestor, bando: 0);
			_comandosCrater.Add(ene);
		}

		float dur = ReproducirVoz("etapa4_crater");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Meteorito,
			"ETAPA 4/5 · CORAZÓN DEL CRÁTER",
			"COMANDOS SAQUEADORES EN EL BORDE",
			"CONTENEDOR TÉRMICO ACTIVO",
			_posNucleoCrater,
			"Elimina a los 6 comandos saqueadores y baja al fondo del cráter para extraer el Núcleo [E].",
			dur);
	}

	// =========================================================================
	// ETAPA 5 — EVACUACIÓN FINAL EN APOCALIPSIS TOTAL
	// =========================================================================
	private void IniciarEtapa5EvacuacionFinal()
	{
		Etapa = EtapaApocalipsis.Etapa5EvacuacionFinal;
		if (_jugador != null) _jugador.RegistrarCheckpointMision(_jugador.GlobalPosition, _jugador.Rotation.Y, "Etapa 5 · Evacuación Final");
		_tiempoEtapa = 0.0f;

		var des = _mundo?.Clima?.Extremo?.Desastres;
		if (des != null)
		{
			des.PausarRespawnMeteoritoPorMision = false;
			des.ModoMisionAbismoLimpio = false;
			des.SilenciarRadioGenericaPorMision = true; // Se libera automáticamente cuando termine el audio de Etapa 5!
		}
		if (_mundo?.Gestor?.Audio != null)
		{
			_mundo.Gestor.Audio.DetenerVozDesastre();
			_mundo.Gestor.Audio.BloquearVozDesastrePorMision = true;
		}
		_mundo?.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal, esSorpresivo: false);

		// Elegir punto de evacuación MÁS CERCANO directamente en el acceso vial del Parque/Estadio (100% conectado al grafo A*!)
		Vector2 xzParque = new Vector2(266.0f, 34.5f);   // Acceso calle principal Parque Santos Michelena
		Vector2 xzEstadio = new Vector2(756.0f, 167.0f); // Acceso calle principal Estadio Hermanos Ghersi
		Vector2 posJ2 = new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z);
		bool usarParque = posJ2.DistanceSquaredTo(xzParque) <= posJ2.DistanceSquaredTo(xzEstadio);
		_nombreEvacuacion = usarParque ? "Parque Santos Michelena" : "Estadio Hermanos Ghersi";
		Vector2 xzEv = usarParque ? xzParque : xzEstadio;
		float yEv = _mundo.ObtenerAlturaSuelo(xzEv.X, xzEv.Y);
		_posEvacuacion = new Vector3(xzEv.X, yEv, xzEv.Y);

		// Desplegar moto justo al borde del cráter (a 12-18m) para salida rápida inmediata!
		Vector3 refMotoEv = _posNucleoCrater + Vector3.Right * 14.0f;
		Vector3 posMotoEv = _mundo.BuscarPuntoCalleDespejado(_posNucleoCrater, 10.0f, 30.0f, 1.8f) ?? refMotoEv;
		posMotoEv.Y = _mundo.ObtenerAlturaSuelo(posMotoEv.X, posMotoEv.Z);
		_mundo.SpawnearMotoMision(posMotoEv, 0.0f);
		if (_jugador?.RadarActual != null)
		{
			_jugador.RadarActual.VehiculoAliadoMisionPos = posMotoEv;
			_jugador.RadarActual.VehiculoAliadoMisionEtiqueta = "MOTO";
		}

		_balizaEvacuacionRaiz = new Node3D { Name = "BalizaEvacuacionApocalipsis", GlobalPosition = _posEvacuacion };
		AddChild(_balizaEvacuacionRaiz);

		_balizaEvacuacionRaiz.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.4f, BottomRadius = 8.5f, Height = 160.0f, RadialSegments = 14, CapTop = false, CapBottom = false }, Position = new Vector3(0, 80.0f, 0), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.18f, 1.0f, 0.52f, 0.34f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_balizaEvacuacionRaiz.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 11.2f, OuterRadius = 12.0f, Rings = 20, RingSegments = 6 }, Position = new Vector3(0, 0.25f, 0), MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 1.0f, 0.56f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		float dur = ReproducirVoz("etapa5_evacuacion");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Apocalipsis,
			"ETAPA 5/5 · EVACUACIÓN FINAL",
			"APOCALIPSIS TOTAL EN MARACAY",
			$"EXTRACCIÓN: {_nombreEvacuacion.ToUpperInvariant()}",
			_posEvacuacion,
			$"Sigue las flechas GPS verdes hasta {_nombreEvacuacion} con el Núcleo asegurado.",
			dur);
	}

	private void CompletarEvacuacion()
	{
		Etapa = EtapaApocalipsis.Resultados;
		_animResultados = 0.0f;
		_puntuacion += 1500;
		OcultarFlechas3DLocales();
		_rutaCallesGps?.EstablecerObjetivo(null, true);

		string rango = _puntuacion >= 5200 ? "S" : (_puntuacion >= 4000 ? "A" : (_puntuacion >= 2800 ? "B" : "C"));
		Color colR = rango == "S" ? new Color(0.38f, 0.96f, 1.0f) : (rango == "A" ? new Color(0.32f, 1.0f, 0.62f) : new Color(0.62f, 0.86f, 1.0f));
		int mins = (int)(_tiempoTotal / 60.0f);
		int segs = (int)(_tiempoTotal % 60.0f);
		int premioApo = rango switch { "S" => 2200, "A" => 1700, "B" => 1250, _ => 850 };
		Sector5SaveManager.GanarDolares(premioApo, guardar: true);

		if (_lblResRango != null) { _lblResRango.Text = $"★ RANGO {rango} · +${premioApo:N0} ★"; _lblResRango.AddThemeColorOverride("font_color", colR); }
		if (_lblResStats != null)
		{
			_lblResStats.Text =
				$"RECOMPENSA: +${premioApo:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})  ·  {_puntuacion:N0} PTS\n" +
				$"RESCATADOS: {_sobrevivientesRescatados}/4  ·  VÁLVULAS: {_valvulasCerradas}/3  ·  COMANDOS: {_comandosAbatidos}/{_totalComandosCrater}\n" +
				$"EXTRACCIÓN: {_nombreEvacuacion}  ·  {mins:D2}:{segs:D2}";
		}
		if (_panelResultados != null) { _panelResultados.Visible = true; _panelResultados.Modulate = new Color(1, 1, 1, 0); }
		ActualizarLayoutHud();
		ReproducirVoz("victoria");
		_mundo?.Gestor?.Audio?.ReproducirBaja(true);
	}

	private void IniciarSupervivenciaInfinita()
	{
		Etapa = EtapaApocalipsis.SupervivenciaInfinita;
		if (_panelResultados != null) _panelResultados.Visible = false;
		_timerNuevaEmergencia = 0.5f;
		_rescatesInfinitos = 0;
	}

	private void SpawnearEmergenciaSupervivencia()
	{
		if (_jugador == null || _mundo == null) return;
		bool esCaja = GD.Randf() < 0.40f;

		// SIEMPRE aparecer sobre una calle abierta verificada y conectada al GPS (JAMÁS detrás o dentro de casas!)
		Vector3? posCalle = null;
		for (int intento = 0; intento < 10; intento++)
		{
			float ang = (float)GD.RandRange(0.0, Mathf.Tau);
			float distDeseada = (float)GD.RandRange(42.0, 92.0);
			Vector3 refAl = _jugador.GlobalPosition + new Vector3(Mathf.Cos(ang) * distDeseada, 0.0f, Mathf.Sin(ang) * distDeseada);
			var cand = _mundo.BuscarPuntoCalleDespejado(refAl, 0.0f, 36.0f, 3.0f);
			if (!cand.HasValue) continue;
			float dJug = _jugador.GlobalPosition.DistanceTo(cand.Value);
			if (dJug < 28.0f || dJug > 118.0f) continue;
			bool muyCercaOtra = false;
			foreach (var ex in _emergenciasInf)
			{
				if (!ex.Resuelta && ex.Pos.DistanceSquaredTo(cand.Value) < 24.0f * 24.0f) { muyCercaOtra = true; break; }
			}
			if (!muyCercaOtra) { posCalle = cand.Value; break; }
		}
		posCalle ??= _mundo.BuscarPuntoCalleDespejado(_jugador.GlobalPosition, 30.0f, 120.0f, 2.6f)
			?? _mundo.BuscarPuntoCalleDespejado(_jugador.GlobalPosition, 16.0f, 180.0f, 2.0f);
		if (!posCalle.HasValue) return;

		Vector3 pos = posCalle.Value;
		pos.Y = _mundo.ObtenerAlturaSuelo(pos.X, pos.Z);

		Vector3 dirJug = _jugador.GlobalPosition - pos;
		dirJug.Y = 0.0f;
		float yawMirando = dirJug.LengthSquared() > 0.04f ? Mathf.Atan2(-dirJug.X, -dirJug.Z) : 0.0f;

		var cuerpo = new StaticBody3D
		{
			Name = esCaja ? "CajaPerdidaApocalipsis" : "SobrevivienteInfinitoApo",
			GlobalPosition = pos,
			Rotation = new Vector3(0.0f, yawMirando, 0.0f),
			CollisionLayer = 1,
			CollisionMask = 1,
		};
		cuerpo.AddChild(new CollisionShape3D
		{
			Shape = esCaja
				? (Shape3D)new BoxShape3D { Size = new Vector3(1.10f, 1.00f, 0.80f) }
				: new CapsuleShape3D { Radius = 0.44f, Height = 1.78f },
			Position = new Vector3(0.0f, esCaja ? 0.50f : 0.90f, 0.0f),
		});
		AddChild(cuerpo);

		int emId = _rescatesInfinitos + _emergenciasInf.Count + 1;
		AvatarRigController rigSob = null;
		Node3D bIzq = null;
		Node3D bDer = null;
		MeshInstance3D aroHalo = null;

		if (esCaja)
		{
			AgregarVisualCajaSuministros3D(cuerpo, out aroHalo);
		}
		else
		{
			string btnUseS = _esMovil ? "[USAR]" : "[E]";
			InstanciarSobrevivienteHumano3D(
				cuerpo,
				indiceVariante: emId + 2,
				etiqueta: $"SOBREVIVIENTE · {btnUseS}",
				colorAcento: new Color(0.30f, 1.0f, 0.58f),
				yAro: 0.58f,
				conBalizaAlta: true,
				out rigSob,
				out bIzq,
				out bDer,
				out aroHalo);
		}

		_emergenciasInf.Add(new EmergenciaSupervivencia
		{
			Id = emId,
			EsCaja = esCaja,
			Cuerpo = cuerpo,
			Rig = rigSob,
			BrazoIzq = bIzq,
			BrazoDer = bDer,
			AroHalo = aroHalo,
			Pos = pos,
		});

		string calle = _mundo.ObtenerCalleCercana(pos, 55.0f);
		float distM = _jugador.GlobalPosition.DistanceTo(pos);
		string lugar = string.IsNullOrEmpty(calle) ? $"a {distM:F0} m" : $"en {calle} ({distM:F0} m)";
		_mundo.Combate?.MostrarAlerta(
			esCaja ? $"📦 Caja de suministros localizada {lugar}" : $"🆘 Sobreviviente pidiendo rescate {lugar}",
			3.2f);
	}

	// =========================================================================
	// INTERACCIONES ([E] / USAR + PROMPTS CENTRALES CLAROS + SONAR [X])
	// =========================================================================
	public void NotificarPulsoSonar()
	{
		if (!Activa || Etapa != EtapaApocalipsis.Etapa1RescateAbismo) return;
		int pend = 0;
		foreach (var s in _sobrevivientes)
		{
			if (s.Rescatado) continue;
			s.ReveladoSonar = true;
			pend++;
			if (s.AroSonar != null) s.AroSonar.Scale = Vector3.One * 1.45f;
		}
		if (pend > 0) _mundo?.Combate?.MostrarAlerta($"Sonar: {pend} señales vitales activas en el abismo", 2.2f);
	}

	/// <summary>
	/// Texto central claro para PC y móvil (aparece en _objetivoLabel al acercarse al objetivo!).
	/// </summary>
	public string ObtenerPromptAccionCercana(Vector3 posJug)
	{
		if (!Activa) return "";
		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				if (posJug.DistanceSquaredTo(s.Pos) <= 4.4f * 4.4f)
				{
					bool bloq = s.EscombroBloqueo != null && IsInstanceValid(s.EscombroBloqueo) && !s.EscombroBloqueo.Roto;
					return bloq
						? $"[E] DESPEJAR ESCOMBRO DE {s.Nombre.ToUpperInvariant()} (o usa Palanca)"
						: $"[E] RESCATAR A {s.Nombre.ToUpperInvariant()}";
				}
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa2GasYBoveda)
		{
			foreach (var v in _valvulasGas)
				if (!v.Cerrada && posJug.DistanceSquaredTo(v.Pos) <= 4.6f * 4.6f)
					return $"[E] CERRAR VÁLVULA DE GAS #{v.Id}";
			if (!_contenedorRecogido && posJug.DistanceSquaredTo(_posContenedorTermico) <= 4.6f * 4.6f)
				return "[E] RECOGER CONTENEDOR TÉRMICO CLASIFICADO";
		}
		else if (Etapa == EtapaApocalipsis.Etapa4CorazonCrater)
		{
			if (!_nucleoExtraido && posJug.DistanceSquaredTo(_posNucleoCrater) <= 5.0f * 5.0f)
				return _comandosAbatidos < _totalComandosCrater
					? $"ELIMINA LOS {_totalComandosCrater - _comandosAbatidos} COMANDOS ANTES DE EXTRAER EL NÚCLEO"
					: "[E] EXTRAER NÚCLEO DEL METEORITO";
		}
		else if (Etapa == EtapaApocalipsis.SupervivenciaInfinita)
		{
			foreach (var em in _emergenciasInf)
				if (!em.Resuelta && posJug.DistanceSquaredTo(em.Pos) <= 4.6f * 4.6f)
					return em.EsCaja ? "[E] RECUPERAR CAJA DE SUMINISTROS" : "[E] RESCATAR SOBREVIVIENTE";
		}
		return "";
	}

	public string ObtenerEtiquetaInteraccionCercana(Vector3 posJug)
	{
		if (!Activa) return "";
		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				if (posJug.DistanceSquaredTo(s.Pos) <= 4.4f * 4.4f)
				{
					bool bloq = s.EscombroBloqueo != null && IsInstanceValid(s.EscombroBloqueo) && !s.EscombroBloqueo.Roto;
					return bloq ? "DESPEJAR" : "RESCATAR";
				}
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa2GasYBoveda)
		{
			foreach (var v in _valvulasGas)
				if (!v.Cerrada && posJug.DistanceSquaredTo(v.Pos) <= 4.6f * 4.6f)
					return $"GAS #{v.Id}";
			if (!_contenedorRecogido && posJug.DistanceSquaredTo(_posContenedorTermico) <= 4.6f * 4.6f)
				return "CONTENEDOR";
		}
		else if (Etapa == EtapaApocalipsis.Etapa4CorazonCrater)
		{
			if (!_nucleoExtraido && posJug.DistanceSquaredTo(_posNucleoCrater) <= 5.0f * 5.0f)
				return "NÚCLEO";
		}
		else if (Etapa == EtapaApocalipsis.SupervivenciaInfinita)
		{
			foreach (var em in _emergenciasInf)
				if (!em.Resuelta && posJug.DistanceSquaredTo(em.Pos) <= 4.6f * 4.6f)
					return em.EsCaja ? "CAJA" : "RESCATAR";
		}
		return "";
	}

	public bool IntentarInteractuarCercano(Vector3 posJug)
	{
		if (!Activa) return false;
		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				if (posJug.DistanceSquaredTo(s.Pos) <= 4.5f * 4.5f)
				{
					if (s.EscombroBloqueo != null && IsInstanceValid(s.EscombroBloqueo) && !s.EscombroBloqueo.Roto)
					{
						s.EscombroBloqueo.Romper();
						return true;
					}
					s.Rescatado = true;
					_sobrevivientesRescatados++;
					_puntuacion += 350;
					_scorePop = 1.0f;
					_mundo?.Gestor?.CrearPuffVfx(s.Pos + Vector3.Up, Vector3.Up * 1.8f, 0.35f, 1.6f, 0.4f, new Color(0.32f, 1.0f, 0.56f, 0.92f), true);
					_mundo?.Gestor?.Audio?.ReproducirBaja(true);
					if (s.Cuerpo != null && IsInstanceValid(s.Cuerpo)) s.Cuerpo.QueueFree();
					_mundo?.Combate?.MostrarAlerta($"✅ {s.Nombre} rescatado ({_sobrevivientesRescatados}/4)", 2.2f);
					if (_sobrevivientesRescatados >= _sobrevivientes.Count) IniciarEtapa2GasYBoveda();
					return true;
				}
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa2GasYBoveda)
		{
			foreach (var v in _valvulasGas)
			{
				if (!v.Cerrada && posJug.DistanceSquaredTo(v.Pos) <= 4.6f * 4.6f)
				{
					v.Cerrada = true;
					_valvulasCerradas++;
					_puntuacion += 250;
					_scorePop = 1.0f;
					if (v.Llama != null) v.Llama.Visible = false;
					if (v.HazLuz != null) v.HazLuz.Visible = false;
					_mundo?.Gestor?.CrearPuffVfx(v.Pos + Vector3.Up * 1.4f, Vector3.Up * 2.2f, 0.35f, 1.6f, 0.55f, new Color(0.85f, 0.90f, 0.95f, 0.72f), false);
					_mundo?.Gestor?.Audio?.ReproducirBaja(false);
					_mundo?.Combate?.MostrarAlerta($"✅ Válvula #{v.Id} cerrada ({_valvulasCerradas}/3)", 2.0f);
					VerificarFinEtapa2();
					return true;
				}
			}
			if (!_contenedorRecogido && posJug.DistanceSquaredTo(_posContenedorTermico) <= 4.6f * 4.6f)
			{
				_contenedorRecogido = true;
				TieneContenedorTermico = true;
				_puntuacion += 500;
				_scorePop = 1.0f;
				_jugador?.Curar(60.0f);
				_jugador?.AgregarMunicionPesada(6, 6);
				if (_contenedorTermicoNodo != null && IsInstanceValid(_contenedorTermicoNodo)) _contenedorTermicoNodo.QueueFree();
				_mundo?.Gestor?.Audio?.ReproducirBaja(true);
				_mundo?.Combate?.MostrarAlerta("✅ Contenedor Térmico asegurado (+60 HP · +6 RPG/C4)", 2.6f);
				VerificarFinEtapa2();
				return true;
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa4CorazonCrater)
		{
			if (!_nucleoExtraido && posJug.DistanceSquaredTo(_posNucleoCrater) <= 5.0f * 5.0f)
			{
				if (_comandosAbatidos < _totalComandosCrater) return true;
				_nucleoExtraido = true;
				TieneNucleoMeteorito = true;
				_puntuacion += 800;
				_scorePop = 1.0f;
				if (_nucleoCraterNodo != null && IsInstanceValid(_nucleoCraterNodo)) _nucleoCraterNodo.QueueFree();
				_mundo?.Gestor?.CrearOndaChoqueHorizontal(_posNucleoCrater + Vector3.Up, 6.0f, 0.42f);
				_mundo?.Gestor?.Audio?.ReproducirBaja(true);
				_mundo?.Combate?.MostrarAlerta("✅ Núcleo del Meteorito asegurado", 2.6f);
				IniciarEtapa5EvacuacionFinal();
				return true;
			}
		}
		else if (Etapa == EtapaApocalipsis.SupervivenciaInfinita)
		{
			foreach (var em in _emergenciasInf)
			{
				if (!em.Resuelta && posJug.DistanceSquaredTo(em.Pos) <= 4.6f * 4.6f)
				{
					em.Resuelta = true;
					_rescatesInfinitos++;
					_puntuacion += em.EsCaja ? 300 : 450;
					_scorePop = 1.0f;
					_jugador?.Curar(35.0f);
					_jugador?.AgregarMunicionPesada(3, 3);
					if (em.Cuerpo != null && IsInstanceValid(em.Cuerpo)) em.Cuerpo.QueueFree();
					_mundo?.Gestor?.Audio?.ReproducirBaja(true);
					_mundo?.Combate?.MostrarAlerta(
						em.EsCaja ? "✅ Caja de suministros recuperada (+300 pts · +35 HP)" : "✅ Sobreviviente rescatado (+450 pts · +35 HP)",
						2.6f);
					int quedanInf = 0;
					foreach (var o in _emergenciasInf) if (!o.Resuelta) quedanInf++;
					if (quedanInf == 0) _timerNuevaEmergencia = Mathf.Min(_timerNuevaEmergencia, 2.2f);
					return true;
				}
			}
		}
		return false;
	}

	private void VerificarFinEtapa2()
	{
		if (_valvulasCerradas >= _valvulasGas.Count && _contenedorRecogido)
			IniciarEtapa3EscapeMeteorito();
	}

	public override void _Process(double delta)
	{
		if (!Activa || _jugador == null || _mundo == null) return;
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);
		_animTiempo += dt;
		_scorePop = Mathf.MoveToward(_scorePop, 0.0f, dt * 3.4f);
		_puntuacionVisual = Mathf.MoveToward(_puntuacionVisual, _puntuacion, Mathf.Max(180.0f, (_puntuacion - _puntuacionVisual) * 6.0f) * dt);

		var vp = GetViewport();
		if (vp != null && vp.GetVisibleRect().Size.DistanceSquaredTo(_ultVpSize) > 4.0f)
			ActualizarLayoutHud();

		if (Etapa == EtapaApocalipsis.Resultados)
		{
			_animResultados = Mathf.Min(1.0f, _animResultados + dt * 2.4f);
			if (_panelResultados != null) _panelResultados.Modulate = new Color(1, 1, 1, _animResultados);
			return;
		}

		_tiempoTotal += dt;
		ActualizarAccesoFisicoAbismoYCrater();

		// Mantener candado exclusivo de radio: JAMÁS permitir dos voces sonando al mismo tiempo!
		bool debeBloquearRadioGen = (Etapa >= EtapaApocalipsis.PrologoEclipse && Etapa <= EtapaApocalipsis.Etapa4CorazonCrater) || EstaHablandoRadio;
		if (_mundo.Gestor?.Audio != null)
		{
			_mundo.Gestor.Audio.BloquearVozDesastrePorMision = debeBloquearRadioGen;
			if (debeBloquearRadioGen) _mundo.Gestor.Audio.DetenerVozDesastre();
		}
		if (_mundo.Clima?.Extremo?.Desastres != null)
		{
			_mundo.Clima.Extremo.Desastres.SilenciarRadioGenericaPorMision = debeBloquearRadioGen;
		}

		if (Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito && _puntosCablesAbismo.Count > 0)
		{
			_timerChispaCable -= dt;
			if (_timerChispaCable <= 0.0f)
			{
				_timerChispaCable = _esMovil ? 0.65f : 0.35f;
				Vector3 pc = _puntosCablesAbismo[GD.RandRange(0, _puntosCablesAbismo.Count - 1)];
				_mundo.Gestor?.CrearPuffVfx(pc, Vector3.Down * 1.4f, 0.14f, 0.65f, 0.25f, new Color(0.32f, 0.84f, 1.0f, 0.92f), true);
			}
		}

		switch (Etapa)
		{
			case EtapaApocalipsis.PrologoEclipse:
				_tiempoEtapa -= dt;
				_objetivoGuiaActual = null;
				_nombreGuiaActual = "";
				_instruccionGuiaActual = "";
				if (!_eclipseDisparadoPrologo && _tiempoEtapa <= 6.5f)
				{
					_eclipseDisparadoPrologo = true;
					_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.EclipseTotal, esSorpresivo: false);
					_mundo.Ambientacion?.NotificarExplosionACiviles(_jugador.GlobalPosition, 110.0f);
				}
				_timerRayoPrologo -= dt;
				if (_timerRayoPrologo <= 0.0f)
				{
					_timerRayoPrologo = 3.2f;
					Vector3 pRayo = _jugador.GlobalPosition + new Vector3((float)GD.RandRange(-28, 28), 6.0f, (float)GD.RandRange(-28, 28));
					_mundo.Clima?.Extremo?.InyectarFlashExterno(0.95f);
					_mundo.Gestor?.CrearPuffVfx(pRayo, Vector3.Up * 2.5f, 0.6f, 3.2f, 0.45f, new Color(0.45f, 0.82f, 1.0f, 0.95f), true);
					_mundo.Gestor?.Audio?.ReproducirTransformadorArco(_jugador.GlobalPosition.DistanceTo(pRayo));
				}
				if (_tiempoEtapa <= 0.0f) IniciarEtapa1RescateAbismo();
				break;

			case EtapaApocalipsis.Etapa1RescateAbismo:
				_timerAuxilioAudio -= dt;
				SobrevivienteAbismo siguienteSob = null;
				foreach (var s in _sobrevivientes)
				{
					if (s.Rescatado) continue;
					if (s.BrazoIzq != null && s.BrazoDer != null)
					{
						float w = Mathf.Sin(_tiempoTotal * 6.5f + s.Id) * 0.42f;
						s.BrazoIzq.Rotation = new Vector3(0, 0, 0.35f + w);
						s.BrazoDer.Rotation = new Vector3(0, 0, -0.35f - w);
					}
					if (s.Cuerpo != null && IsInstanceValid(s.Cuerpo))
					{
						Vector3 dj = _jugador.GlobalPosition - s.Pos;
						dj.Y = 0.0f;
						float distS = dj.Length();
						if (distS > 0.35f && distS < 28.0f)
						{
							float yawObj = Mathf.Atan2(-dj.X, -dj.Z);
							s.Cuerpo.Rotation = new Vector3(0.0f, Mathf.LerpAngle(s.Cuerpo.Rotation.Y, yawObj, dt * 4.5f), 0.0f);
						}
						if (s.Rig != null && IsInstanceValid(s.Rig))
							s.Rig.EstablecerLodDistancia(_esMovil ? Mathf.Max(distS, 32.0f) : distS);
					}
					if (s.AroSonar != null && IsInstanceValid(s.AroSonar))
					{
						float pAro = 1.0f + 0.10f * Mathf.Sin(_animTiempo * 4.6f + s.Id);
						s.AroSonar.Scale = new Vector3(pAro, 1.0f, pAro);
					}
					siguienteSob ??= s; // Orden estricto #1 -> #2 -> #3 -> Dr. Mendoza (#4)
				}
				if (siguienteSob != null)
				{
					bool jugEnCalleE1 = _jugador.GlobalPosition.Y >= _ySuperficieAbismo - 2.2f;
					bool bloqEsc = siguienteSob.EscombroBloqueo != null && IsInstanceValid(siguienteSob.EscombroBloqueo) && !siguienteSob.EscombroBloqueo.Roto;
					string btnUse = _esMovil ? "[USAR]" : "[E]";
					_objetivoGuiaActual = siguienteSob.Pos;
					_nombreGuiaActual = siguienteSob.Nombre.ToUpperInvariant();
					_instruccionGuiaActual = jugEnCalleE1
						? "Baja por la rampa al abismo para rescatar a los 4 sobrevivientes"
						: (bloqEsc
							? $"Acércate y pulsa {btnUse} para romper escombro y rescatar"
							: $"Acércate a {siguienteSob.Nombre} y pulsa {btnUse} para rescatarlo");
					_colorGuiaActual = siguienteSob.EsCientifico ? new Color(0.32f, 0.96f, 1.0f) : new Color(0.32f, 1.0f, 0.58f);
					_objetivoEnAbismoActual = true;
					float distSigSq = _jugador.GlobalPosition.DistanceSquaredTo(siguienteSob.Pos);
					if (_timerAuxilioAudio <= 0.0f && distSigSq < 38.0f * 38.0f && !(_canalRadio?.Playing ?? false) && _voces.TryGetValue("auxilio_abismo", out var stAux))
					{
						_timerAuxilioAudio = (float)GD.RandRange(26.0, 36.0);
						_canalAuxilio3D.GlobalPosition = siguienteSob.Pos + Vector3.Up * 1.5f;
						_canalAuxilio3D.Stream = stAux;
						_canalAuxilio3D.Play();
					}
				}
				break;

			case EtapaApocalipsis.Etapa2GasYBoveda:
				ValvulaGasAbismo proxValv = null;
				foreach (var v in _valvulasGas)
				{
					if (v.Cerrada) continue;
					v.AcumVfx += dt;
					if (v.AcumVfx >= 0.24f)
					{
						v.AcumVfx = 0.0f;
						_mundo.Gestor?.CrearPuffVfx(v.Pos + Vector3.Up * 2.2f, Vector3.Up * 3.4f, 0.30f, 1.35f, 0.45f, new Color(1.0f, 0.46f, 0.08f, 0.86f), true);
					}
					proxValv ??= v; // Orden estricto Válvula #1 -> #2 -> #3 -> Bóveda 35°
				}
				if (!_contenedorRecogido && _contenedorTermicoNodo != null && IsInstanceValid(_contenedorTermicoNodo))
					_contenedorTermicoNodo.RotateY(dt * 1.6f);
				if (proxValv != null)
				{
					string btnUse2 = _esMovil ? "[USAR]" : "[E]";
					_objetivoGuiaActual = proxValv.Pos;
					_nombreGuiaActual = $"VÁLVULA DE GAS #{proxValv.Id}";
					_instruccionGuiaActual = $"Acércate al tubo en llamas y pulsa {btnUse2} para cerrar la fuga";
					_colorGuiaActual = new Color(1.0f, 0.52f, 0.16f);
					_objetivoEnAbismoActual = true;
				}
				else if (!_contenedorRecogido)
				{
					string btnUse2 = _esMovil ? "[USAR]" : "[E]";
					_objetivoGuiaActual = _posContenedorTermico;
					_nombreGuiaActual = "CONTENEDOR TÉRMICO";
					_instruccionGuiaActual = $"Entra a la Bóveda 35° y pulsa {btnUse2} para recoger el Contenedor";
					_colorGuiaActual = new Color(0.28f, 0.96f, 1.0f);
					_objetivoEnAbismoActual = true;
				}
				break;

			case EtapaApocalipsis.Etapa3EscapeMeteorito:
				var des3 = _mundo.Clima?.Extremo?.Desastres;
				_tiempoEtapa = Mathf.Max(0.0f, _tiempoEtapa - dt);
				_timerEscombrosReplica -= dt;
				if (_timerEscombrosReplica <= 0.0f && _jugador.GlobalPosition.Y < _ySuperficieAbismo - 2.0f)
				{
					_timerEscombrosReplica = 1.4f;
					Vector3 pEsc = _jugador.GlobalPosition + _dirAbismo * (float)GD.RandRange(-6, 6) + _rightAbismo * (float)GD.RandRange(-4, 4) + Vector3.Up * 7.5f;
					_mundo.Gestor?.CrearPuffVfx(pEsc, Vector3.Down * 8.0f, 0.35f, 1.8f, 0.65f, new Color(0.42f, 0.38f, 0.34f, 0.78f), false);
					_jugador.AplicarSacudida(0.32f);
				}
				bool enAb = _jugador.GlobalPosition.Y < _ySuperficieAbismo - 2.2f;
				// Apenas sales del abismo por la rampa, acelerar caída del meteorito a 5.5s para eliminar esperas muertas!
				if (!enAb && !_meteoritoAceleradoAlSalir)
				{
					_meteoritoAceleradoAlSalir = true;
					des3?.AcelerarMeteoritoA(5.5f);
					if (_tiempoEtapa > 5.5f) _tiempoEtapa = 5.5f;
					_mundo.Combate?.MostrarAlerta("¡Saliste del abismo! Meteorito cayendo en 5s — prepárate para la Etapa 4", 3.0f);
				}
				float rest3 = des3 != null && des3.MeteoritoEnCuentaRegresiva ? des3.MeteoritoTiempoRestante : _tiempoEtapa;
				_objetivoGuiaActual = enAb ? _posRampaEntrada : _posObjetivoMeteorito;
				_nombreGuiaActual = enAb ? "SALIR DEL ABISMO" : "ZONA DEL METEORITO";
				string btnMoto3 = _esMovil ? "[USAR]" : "[E]";
				_instruccionGuiaActual = enAb
					? $"¡SUBE POR LA RAMPA YA! Escapa del abismo ({rest3:F0}s)"
					: $"¡Meteorito cayendo en {rest3:F0}s! Sigue la calle (Moto opcional {btnMoto3})";
				_colorGuiaActual = enAb ? new Color(0.36f, 0.96f, 1.0f) : new Color(1.0f, 0.42f, 0.28f);
				_objetivoEnAbismoActual = false;
				if (des3 != null && des3.MeteoritoImpactado) { _puntuacion += 500; _scorePop = 1.0f; IniciarEtapa4CorazonCrater(); }
				break;

			case EtapaApocalipsis.Etapa4CorazonCrater:
				int vivos = 0;
				EnemigoIA proxEne = null;
				float bestE = float.MaxValue;
				for (int i = 0; i < _comandosCrater.Count; i++)
				{
					var e = _comandosCrater[i];
					if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
					vivos++;
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(e.GlobalPosition);
					if (dSq < bestE) { bestE = dSq; proxEne = e; }
				}
				_comandosAbatidos = _totalComandosCrater - vivos;
				if (_nucleoCristal != null && IsInstanceValid(_nucleoCristal)) _nucleoCristal.RotateY(dt * 2.2f);
				_objetivoEnAbismoActual = false;
				if (proxEne != null)
				{
					_objetivoGuiaActual = proxEne.GlobalPosition;
					_nombreGuiaActual = $"COMANDO HOSTIL ({vivos}/{_totalComandosCrater})";
					if (_jugador.EnModoCasual)
						_instruccionGuiaActual = _esMovil
							? "¡Toca ARMAS, equipa un fusil y elimina a los comandos!"
							: "¡EQUIPA ARMA con [G] o [F6] y dispara [Clic Izq] a los comandos!";
					else
						_instruccionGuiaActual = _esMovil
							? $"¡Dispara y elimina a los {vivos} comandos para despejar el cráter!"
							: $"¡Dispara [Clic Izq] y abate a los {vivos} comandos del cráter!";
					_colorGuiaActual = new Color(1.0f, 0.34f, 0.28f);
				}
				else
				{
					string btnUse4 = _esMovil ? "[USAR]" : "[E]";
					if (!_alertaNucleoDesbloqueado)
					{
						_alertaNucleoDesbloqueado = true;
						_mundo.Combate?.MostrarAlerta($"✅ 6/6 COMANDOS ELIMINADOS — Baja al fondo del cráter y pulsa {btnUse4} en el Núcleo", 4.8f);
					}
					_objetivoGuiaActual = _posNucleoCrater;
					_nombreGuiaActual = "NÚCLEO DEL CRÁTER";
					_instruccionGuiaActual = $"COMANDOS ELIMINADOS ✓ — Baja al cráter y pulsa {btnUse4} en la esfera brillante";
					_colorGuiaActual = new Color(0.36f, 0.96f, 1.0f);
				}
				break;

			case EtapaApocalipsis.Etapa5EvacuacionFinal:
				float distEv = _jugador.GlobalPosition.DistanceTo(_posEvacuacion);
				_objetivoGuiaActual = _posEvacuacion;
				_nombreGuiaActual = _nombreEvacuacion.ToUpperInvariant();
				if (distEv <= 45.0f)
					_instruccionGuiaActual = "¡LLEGASTE! Entra al rayo verde para completar la evacuación";
				else if (!_jugador.EnVehiculo)
					_instruccionGuiaActual = _esMovil
						? $"Toca [MOTO] y sigue las flechas por la calle hasta {_nombreEvacuacion}"
						: $"Pulsa [Y] para llamar tu Moto y sigue las flechas por la calle hasta {_nombreEvacuacion}";
				else
					_instruccionGuiaActual = $"Conduce siguiendo las flechas por la calle hasta {_nombreEvacuacion}";
				_colorGuiaActual = new Color(0.18f, 1.0f, 0.48f);
				_objetivoEnAbismoActual = false;
				if (distEv <= 14.5f) CompletarEvacuacion();
				break;

			case EtapaApocalipsis.SupervivenciaInfinita:
				_timerNuevaEmergencia -= dt;
				int actInf = 0;
				EmergenciaSupervivencia proxInf = null;
				float bestInf = float.MaxValue;
				for (int i = _emergenciasInf.Count - 1; i >= 0; i--)
				{
					var em = _emergenciasInf[i];
					if (em.Resuelta) { _emergenciasInf.RemoveAt(i); continue; }
					actInf++;
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(em.Pos);
					float distE = Mathf.Sqrt(dSq);
					if (em.AroHalo != null && IsInstanceValid(em.AroHalo))
					{
						float pulsoH = 1.0f + 0.14f * Mathf.Sin(_animTiempo * 5.0f + em.Id);
						em.AroHalo.Scale = new Vector3(pulsoH, 1.0f, pulsoH);
					}
					if (!em.EsCaja && em.Cuerpo != null && IsInstanceValid(em.Cuerpo))
					{
						Vector3 djInf = _jugador.GlobalPosition - em.Pos;
						djInf.Y = 0.0f;
						if (djInf.LengthSquared() > 0.16f && distE < 42.0f)
						{
							float yawInf = Mathf.Atan2(-djInf.X, -djInf.Z);
							em.Cuerpo.Rotation = new Vector3(0.0f, Mathf.LerpAngle(em.Cuerpo.Rotation.Y, yawInf, dt * 4.0f), 0.0f);
						}
						if (em.Rig != null && IsInstanceValid(em.Rig))
							em.Rig.EstablecerLodDistancia(_esMovil ? Mathf.Max(distE, 32.0f) : distE);
						if (em.BrazoIzq != null && em.BrazoDer != null)
						{
							float wInf = Mathf.Sin(_tiempoTotal * 6.5f + em.Id) * 0.42f;
							em.BrazoIzq.Rotation = new Vector3(0, 0, 0.35f + wInf);
							em.BrazoDer.Rotation = new Vector3(0, 0, -0.35f - wInf);
						}
					}
					if (dSq < bestInf) { bestInf = dSq; proxInf = em; }
				}
				if (_timerNuevaEmergencia <= 0.0f && actInf < 3) { _timerNuevaEmergencia = 26.0f; SpawnearEmergenciaSupervivencia(); }
				_objetivoEnAbismoActual = false;
				if (proxInf != null)
				{
					string btnUseS = _esMovil ? "[USAR]" : "[E]";
					_objetivoGuiaActual = proxInf.Pos;
					_nombreGuiaActual = proxInf.EsCaja ? "CAJA PERDIDA" : "SOBREVIVIENTE";
					_instruccionGuiaActual = $"Sigue las flechas por la calle y pulsa {btnUseS} al llegar";
					_colorGuiaActual = proxInf.EsCaja ? new Color(0.36f, 0.94f, 1.0f) : new Color(0.32f, 1.0f, 0.58f);
				}
				else
				{
					_objetivoGuiaActual = null;
					_instruccionGuiaActual = "";
				}
				break;
		}

		ActualizarFlechas3DLocales();

		if (_jugador.RadarActual != null)
		{
			_jugador.RadarActual.ObjetivoMisionPos = _objetivoGuiaActual;
			_jugador.RadarActual.ObjetivoMisionEtiqueta = _nombreGuiaActual;
			_jugador.RadarActual.ObjetivoMisionColor = _colorGuiaActual;
		}
		_overlayDinamico?.QueueRedraw();
	}
}
